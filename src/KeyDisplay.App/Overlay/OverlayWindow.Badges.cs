using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KeyDisplay.Core.Combos;
using KeyDisplay.Core.Config;

namespace KeyDisplay.App;

/// <summary>
/// 徽章层：组合键 → 键帽徽章（修饰键着色、入场/滞留/淡出动画、历史上限）。
/// 固定模式挂在 BadgePanel（锚点摆放）；跟随模式挂 FollowCanvas（光标旁，越界翻转）。
/// </summary>
public partial class OverlayWindow
{
    private readonly List<BadgeHandle> _badges = [];
    // 1.0.5 性能：徽章外层容器池化，避免每次组合 new Border + 6 个画刷/变换对象
    private readonly Stack<Border> _badgeShellPool = new();
    private double _cursorDipX = double.NaN;
    private double _cursorDipY = double.NaN;

    /// <summary>光标物理坐标 → DIP 缓存（跟随模式定位用）。</summary>
    public void SetFollowCursor(int physX, int physY)
    {
        var p = PhysicalToDip(physX, physY);
        _cursorDipX = p.X;
        _cursorDipY = p.Y;
        if (_behavior.FollowCursor) RepositionFollowBadges();
    }

    /// <summary>v1.0.7 O02：跟随徽章随光标重排，并按生成顺序纵向错开，避免连续组合叠成一团。</summary>
    private void RepositionFollowBadges()
    {
        int index = 0;
        foreach (var handle in _badges)
        {
            if (!handle.Follow || handle.Leaving) continue;
            PositionNearCursor(handle.Visual, index++);
        }
    }

    private int RepositionFollowBadgesCount() => _badges.Count(b => b.Follow && !b.Leaving);

    private sealed class BadgeHandle(Border visual, bool follow)
    {
        public Border Visual { get; } = visual;
        public bool Follow { get; } = follow;
        public long ExpiresAt { get; set; } // 1.0.5：单定时器扫描替代每徽章一个 DispatcherTimer
        public bool Leaving { get; set; }
    }

    // 1.0.5 性能：旧实现每徽章 new DispatcherTimer（上限 22 并发），
    // 改为单定时器 + 到期时间戳扫描；定时器实例恒为 1。
    private readonly DispatcherTimer _expiryTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private bool _expiryTimerStarted;

    private void EnsureExpiryTimer()
    {
        if (_expiryTimerStarted) return;
        _expiryTimer.Tick += (_, _) =>
        {
            if (_badges.Count == 0) { _expiryTimer.Stop(); _expiryTimerStarted = false; return; }
            long now = Environment.TickCount64;
            // 用索引倒序遍历：AnimateOutAndRemove 会标记 Leaving 但不立即移除集合
            for (int i = _badges.Count - 1; i >= 0; i--)
            {
                var b = _badges[i];
                if (b.Leaving || b.ExpiresAt == 0 || now < b.ExpiresAt) continue;
                b.ExpiresAt = 0;
                AnimateOutAndRemove(b);
            }
        };
        _expiryTimer.Start();
        _expiryTimerStarted = true;
    }

    public void AddCombo(KeyCombo combo)
    {
        if (!IsOverlayVisible) return;

        // v1.0.7 O01：跟随模式下全部徽章（含鼠标动作）都画到 FollowCanvas，
        // 原先鼠标徽章留在被 Hidden 的 BadgePanel 中，等于 100% 不可见。
        bool follow = _behavior.FollowCursor && _behavior.Mode is OverlayMode.Badges or OverlayMode.Both;

        BadgeHandle handle;
        if (follow && !double.IsNaN(_cursorDipX))
        {
            var badge = AcquireBadgeShell(combo);
            FollowCanvas.Children.Add(badge);
            PositionNearCursor(badge, RepositionFollowBadgesCount());
            handle = new BadgeHandle(badge, true);
        }
        else if (follow)
        {
            // 尚无光标采样：先放锚定栈，下一次采样起再走跟随
            var badge = AcquireBadgeShell(combo);
            BadgePanel.Children.Add(badge);
            handle = new BadgeHandle(badge, false);
        }
        else
        {
            var badge = AcquireBadgeShell(combo);
            BadgePanel.Children.Add(badge);
            handle = new BadgeHandle(badge, false);
        }

        _badges.Add(handle);
        AnimateEnter(handle.Visual);

        int limit = Math.Clamp(_behavior.HistoryCount, 1, 20);
        int active = _badges.Count(b => !b.Leaving);
        while (active > limit)
        {
            RemoveOldest();
            active--;
        }

        handle.ExpiresAt = Environment.TickCount64 + Math.Clamp(_behavior.HoldMs, 300, 15000);
        EnsureExpiryTimer();
    }

    private Border AcquireBadgeShell(KeyCombo combo)
    {
        var a = _appearance;
        bool modOnly = combo.Origin == ComboOrigin.ModifierTap;

        // 分色键帽：修饰键用 ModBg/ModFg，普通键用 NormalBg/NormalFg。
        var strip = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < combo.Tokens.Count; i++)
        {
            if (i > 0)
                strip.Children.Add(new TextBlock
                {
                    Text = "+",
                    FontFamily = SafeFont(a.FontFamily),
                    FontSize = a.FontSize * 0.72,
                    Foreground = ParseBrush("#FFE6E9EE"), // v1.0.7 O03：固定浅色分隔符，对齐不透明背板
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(3, 0, 3, 0),
                });
            var token = combo.Tokens[i];
            bool isMod = token.IsModifier;
            strip.Children.Add(new Border
            {
                Child = new TextBlock
                {
                    Text = token.Display,
                    FontFamily = SafeFont(a.FontFamily),
                    FontSize = a.FontSize,
                    FontWeight = isMod ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = ParseBrush(isMod ? a.ModFg : a.NormalFg),
                },
                CornerRadius = new CornerRadius(Math.Max(2, a.BadgeCorner * 0.6)),
                Padding = new Thickness(a.BadgePadding * 0.5, a.BadgePadding * 0.35, a.BadgePadding * 0.5, a.BadgePadding * 0.35),
                Background = VisibleChipBackground(isMod ? a.ModBg : a.NormalBg),
                BorderBrush = ParseBrush(a.BorderColor, 0xFF),
                BorderThickness = new Thickness(a.BorderThickness),
                MinWidth = a.MinBadgeWidth * 0.6,
            });
        }

        // 1.0.5 性能：外层容器（Border + Tag + RenderTransform + 4 属性）从池复用。
        // 内部 strip 因 token 数动态仍重建，但只占小部分分配。
        Border badge;
        if (_badgeShellPool.Count > 0)
        {
            badge = _badgeShellPool.Pop();
            badge.Opacity = 1;
            badge.Visibility = Visibility.Visible;
            badge.RenderTransform = new TranslateTransform(); // AnimateEnter 留下的 TransformGroup 必须清掉，否则二次入场不可见
        }
        else
        {
            badge = new Border
            {
                RenderTransformOrigin = new Point(0.5, 0.2),
                RenderTransform = new TranslateTransform(),
            };
        }
        badge.Child = strip;
        badge.CornerRadius = new CornerRadius(a.BadgeCorner);
        badge.Padding = new Thickness(a.BadgePadding * 0.4, a.BadgePadding * 0.3, a.BadgePadding * 0.4, a.BadgePadding * 0.3);
        badge.Margin = new Thickness(0, 0, a.BadgeGap, a.BadgeGap);
        // v1.0.7 O03：半透明实底，保证浅色桌面上键帽/分隔符仍有可读背景。
        badge.Background = ParseBrush("#CC141A24");
        badge.BorderBrush = ParseBrush(a.BorderColor, 0x40);
        badge.BorderThickness = new Thickness(Math.Max(0.5, a.BorderThickness * 0.5));
        badge.Tag = Math.Clamp(a.OpacityPercent, 10, 100) / 100.0; // 存稳态不透明度，动画结束后回写
        if (badge.RenderTransform is TranslateTransform tt) { tt.X = 0; tt.Y = 0; }
        return badge;
    }

    private void PositionNearCursor(FrameworkElement badge, int index = 0)
    {
        const double gap = 26;
        badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = badge.DesiredSize.Width, h = badge.DesiredSize.Height;
        double cursorX = double.IsNaN(_cursorDipX) ? 0 : _cursorDipX;
        double cursorY = double.IsNaN(_cursorDipY) ? 0 : _cursorDipY;
        double x = cursorX + gap, y = cursorY + gap + index * (h + 8);
        if (x + w > RootGrid.ActualWidth - 8) x = cursorX - w - gap;
        if (y + h > RootGrid.ActualHeight - 8) y = cursorY - h - gap - index * (h + 8);
        // v1.0.7 O06：跨屏时坐标可能为负或超出当前覆盖层，钳进可见区而不是钉在左上角。
        x = Math.Clamp(x, 8, Math.Max(8, RootGrid.ActualWidth - w - 8));
        y = Math.Clamp(y, 8, Math.Max(8, RootGrid.ActualHeight - h - 8));
        Canvas.SetLeft(badge, x);
        Canvas.SetTop(badge, y);
    }

    // 打磨#3：缓动对象静态复用（高频打字时不再每徽章 new 四个）
    private static readonly EasingFunctionBase EaseOutCubic = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly EasingFunctionBase EaseInCubic = new CubicEase { EasingMode = EasingMode.EaseIn };
    private static readonly EasingFunctionBase EaseOutBack = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.55 };
    private static readonly EasingFunctionBase EaseOutCircle = new CircleEase { EasingMode = EasingMode.EaseOut };

    private static void AnimateEnter(FrameworkElement el)
    {
        var border = (Border)el;
        double steady = border.Tag is double d ? d : 0.95;
        var translate = (TranslateTransform)border.RenderTransform;
        var scale = new ScaleTransform(0.86, 0.86);
        var group = new TransformGroup();
        group.Children.Add(translate);
        group.Children.Add(scale);
        border.RenderTransform = group;

        var fade = new DoubleAnimation(0, steady, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = EaseOutCubic,
        };
        var slide = new DoubleAnimation(26, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = EaseOutBack,
        };
        var scaleX = new DoubleAnimation(0.86, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = EaseOutCircle,
        };
        var scaleY = new DoubleAnimation(0.86, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = EaseOutCircle,
        };
        border.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, slide);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    private void AnimateOutAndRemove(BadgeHandle handle)
    {
        if (handle.Leaving) return;
        handle.Leaving = true;
        int ms = Math.Clamp(_behavior.FadeMs, 80, 2000);
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = EaseInCubic,
        };
        anim.Completed += (_, _) => RemoveHandle(handle);
        handle.Visual.BeginAnimation(UIElement.OpacityProperty, anim);
    }

    private void RemoveHandle(BadgeHandle handle)
    {
        handle.ExpiresAt = 0;
        handle.Visual.BeginAnimation(UIElement.OpacityProperty, null); // 清除动画，池化后可重新入场
        if (handle.Follow) FollowCanvas.Children.Remove(handle.Visual);
        else BadgePanel.Children.Remove(handle.Visual);
        _badges.Remove(handle);
        // v1.0.7 O05：入池前归零，避免复用首帧先显示上一枚的稳态不透明度再闪回 0。
        handle.Visual.Opacity = 0;
        if (_badgeShellPool.Count < 24) _badgeShellPool.Push(handle.Visual); // 上限防止无限增长
    }

    private void RemoveOldest()
    {
        // v1.0.7 O04：超限也走淡出，不再瞬时移除导致整栈跳变。
        foreach (var b in _badges)
        {
            if (b.Leaving) continue;
            AnimateOutAndRemove(b);
            return;
        }
    }

    private void ClearBadges()
    {
        foreach (var b in _badges.ToList())
            RemoveHandle(b);
        _badges.Clear();
    }

    // ── 颜色与字体工具（对全部 UI 复用）──

    internal static FontFamily SafeFont(string family)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(family))
                return new FontFamily(family);
        }
        catch
        {
            // 非法字体串：回落雅黑（落日志由调用方设置页先行校验兜底，此处保证渲染不炸）
        }
        return new FontFamily("Microsoft YaHei UI");
    }

    // 1.0.5 性能：缓存并冻结画刷。旧实现每次调用 new SolidColorBrush，
    // 键盘视图每键重刷 7~10 次、徽章每组合 5 次——热路径持续分配。
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, byte), Brush> BrushCache = new();

    /// <summary>v1.0.7 O03：全透明/近透明预设键帽在徽章层用中性深底兜底，避免浅色桌面上白字消失。</summary>
    private static Brush VisibleChipBackground(string hex)
    {
        if (ParseBrush(hex) is SolidColorBrush { Color.A: >= 0x40 } opaque) return opaque;
        return ParseBrush("#FF202632");
    }

    internal static Brush ParseBrush(string hex, byte defaultAlpha = 0xFF)
    {
        string key = hex ?? "";
        if (BrushCache.TryGetValue((key, defaultAlpha), out var cached)) return cached;
        Brush brush;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(key.Trim());
            brush = new SolidColorBrush(c);
        }
        catch
        {
            brush = new SolidColorBrush(Color.FromArgb(defaultAlpha, 28, 31, 41)); // 失败回中性深色：覆盖层永不因坏颜色崩
        }
        brush.Freeze(); // 冻结后 WPF 无需每帧检查可变性；调用方均只读使用
        return BrushCache.GetOrAdd((key, defaultAlpha), brush);
    }
}
