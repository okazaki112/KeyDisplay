using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Input;
using KeyDisplay.Core.KeyboardMap;

namespace KeyDisplay.App;

/// <summary>
/// NohBoard 式全键盘视图：Core 布局模型驱动，物理按下即高亮。
/// 视图直连物理状态（不套徽章过滤）；应用排除/暂停时由控制器 ResetAll。
/// </summary>
public sealed class KeyboardMapControl : Canvas
{
    private readonly Dictionary<KeyCell, Border> _cells = new();
    private KeyboardLayoutKind _kind = (KeyboardLayoutKind)(-1);
    private AppearanceSettings _appearance = new();
    private double _unit = 40;

    public KeyboardMapControl()
    {
        IsHitTestVisible = false;
    }

    public void Configure(AppearanceSettings appearance, BehaviorSettings behavior)
    {
        _appearance = appearance;
        var wantKind = behavior.MapFullLayout ? KeyboardLayoutKind.Full : KeyboardLayoutKind.Compact;
        if (wantKind != _kind)
        {
            _kind = wantKind;
            Rebuild();
        }
        ApplyCellStyles();
        LayoutCells();
    }

    private void Rebuild()
    {
        Children.Clear();
        _cells.Clear();
        foreach (var cell in KeyboardLayoutModel.GetCells(_kind))
        {
            var text = new TextBlock
            {
                // v1.0.7 O12：与徽章走同一套键名口径（KeyCatalog），不再 ↑/上 两套叫法。
                Text = DisplayLabel(cell),
                FontFamily = OverlayWindow.SafeFont(_appearance.FontFamily),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var border = new Border
            {
                Child = text,
            };
            _cells[cell] = border;
            Children.Add(border);
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        LayoutCells();
    }

    private void LayoutCells()
    {
        if (_cells.Count == 0 || ActualWidth <= 0) return;
        (double wUnits, double hUnits) = KeyboardLayoutModel.GetExtent(_kind);
        _unit = ActualWidth / wUnits;

        foreach (var (cell, border) in _cells)
        {
            Canvas.SetLeft(border, cell.X * _unit);
            Canvas.SetTop(border, cell.Y * _unit);
            double inset = _unit * 0.11;
            border.Width = Math.Max(1, cell.W * _unit - inset);
            border.Height = Math.Max(1, cell.H * _unit - inset);
            border.CornerRadius = new CornerRadius(Math.Max(3, _unit * 0.14));
            if (border.Child is TextBlock t)
            {
                // v1.0.7 O11：长标签自动降字号，避免「回车/空格/Shift」溢出键帽。
                double ratio = t.Text.Length >= 4 ? 0.2 : t.Text.Length == 3 ? 0.24 : 0.3;
                t.FontSize = Math.Clamp(_unit * ratio, 9, 26);
            }
        }
        if (hUnits > 0)
            Height = hUnits * _unit;
    }

    /// <summary>v1.0.10 F11：键名与 KeyCatalog.GetName 对齐；方向键沿用布局模型的箭头符号。</summary>
    private static string DisplayLabel(KeyCell cell) => cell.Vk switch
    {
        0x08 => "退格", 0x14 => "大写", 0x2D => "Insert", 0x2E => "Delete", 0x90 => "数字锁",
        _ => cell.Label,
    };

    public void SetKeyState(int vk, bool down)
    {
        bool any = false;
        foreach (var (cell, border) in _cells)
        {
            if (cell.Vk != vk) continue;
            border.Tag = down;
            any = true;
        }
        if (any)
            ApplyCellStyles();
    }

    public void ResetAll()
    {
        foreach (var border in _cells.Values)
            border.Tag = false;
        ApplyCellStyles();
    }

    private void ApplyCellStyles()
    {
        var a = _appearance;
        Brush idleBg = Tint(a.NormalBg, 0xA0);
        Brush idleModBg = Tint(a.ModBg, 0x78);
        Brush idleFg = Tint(a.NormalFg, 0xC8);
        Brush idleModFg = Tint(a.ModFg, 0xD8);
        Brush pressedBg = OverlayWindow.ParseBrush(a.ModBg);
        Brush pressedFg = OverlayWindow.ParseBrush(a.ModFg);
        Brush borderBrush = OverlayWindow.ParseBrush(a.BorderColor);

        // 1.0.5 性能：Thickness 提到循环外，旧实现每键 new 一次（~100 键/重刷）
        var keyThickness = new Thickness(Math.Max(0.75, a.BorderThickness * 0.6));
        foreach (var (cell, border) in _cells)
        {
            bool isMod = KeyCatalog.IsModifier(cell.Vk);
            bool pressed = border.Tag as bool? == true;
            border.Background = pressed ? pressedBg : (isMod ? idleModBg : idleBg);
            border.BorderBrush = borderBrush;
            border.BorderThickness = keyThickness;
            if (border.Child is TextBlock t)
            {
                t.Foreground = pressed ? pressedFg : (isMod ? idleModFg : idleFg);
                t.FontWeight = pressed ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }

    // 1.0.5 性能：Tint 结果缓存 + 冻结（旧实现每次重刷 new 4 个画刷）
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, byte), Brush> TintCache = new();

    private static Brush Tint(string hex, byte alpha)
    {
        if (TintCache.TryGetValue((hex, alpha), out var cached)) return cached;
        var b = OverlayWindow.ParseBrush(hex);
        Brush result;
        if (b is SolidColorBrush sc)
        {
            Color c = sc.Color;
            // 半透明确保键盘图浮在任意桌面背景上可读：过淡原色提升到 alpha
            byte a2 = c.A >= 0x40 ? c.A : alpha;
            result = new SolidColorBrush(Color.FromArgb(a2, c.R, c.G, c.B));
        }
        else result = b;
        result.Freeze();
        return TintCache.GetOrAdd((hex, alpha), result);
    }
}
