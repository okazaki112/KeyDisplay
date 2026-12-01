using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KeyDisplay.Core.Config;
using KeyDisplay.Infrastructure.Diagnostics;
using KeyDisplay.Infrastructure.Interop;

namespace KeyDisplay.App;

/// <summary>
/// 透明置顶可穿透覆盖层。布局模型：
/// 固定模式 = 内容栈按九宫格锚点摆放；跟随模式 = 徽章直接画到 FollowCanvas（光标旁）。
/// 键盘视图始终锚定摆放，宽度按 MapWidthPercent 缩放。
/// </summary>
public partial class OverlayWindow : Window
{
    private AppearanceSettings _appearance = new();
    private BehaviorSettings _behavior = new();
    private LayoutSettings _layout = new();
    private MonitorInfo _monitor = MonitorService.GetOrDefault(0);
    private double _dpiScale = 1.0;
    private DispatcherTimer? _topmostTimer;
    /// <summary>v1.0.7 O22：设置窗/引导打开期间挂起置顶补位，避免覆盖层压在可交互窗口之上。</summary>
    private bool _topmostSuspended;
    /// <summary>v1.0.11 F15：跨帧清屏的代次令牌，恢复后丢弃挂起的清理回调。</summary>
    private int _clearGeneration;

    public bool IsOverlayVisible { get; private set; } = true;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        ContentRendered += OnFirstContentRendered;
    }

    /// <summary>
    /// v1.0.8 F02：首帧拿到真实 HWND 后重新铺满目标显示器，再按九宫格放内容。
    /// ApplySettings 在 Show() 之前执行，当时 HWND 为 0，PlaceOnMonitor 只能静默跳过；
    /// 若不在这里补一次，启动后窗口仍是 WPF 按内容算出的小尺寸，右下锚点会落在屏幕左上附近。
    /// </summary>
    private void OnFirstContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnFirstContentRendered;
        InvalidatePosition();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        // 鼠标穿透 + 分层 + 工具窗（不进 Alt+Tab，也不被自动化误点）
        OverlayInterop.MakeClickThrough(hwnd);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        // 分辨率/缩放变化时重摆覆盖层
        SystemicrosoftEventsWire();
        // 部分程序会抢置顶：周期补位（3s，成本≈0）
        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _topmostTimer.Tick += (_, _) => ReassertTopmost();
        _topmostTimer.Start();
        // v1.0.7 O08：首帧拿到实际宽度后重算键盘视图宽度，避免被锁死在 320px。
        // v1.0.8 F02：改为整窗重定位 + 重排锚点，确保锚点相对整屏而非内容小窗。
        Dispatcher.BeginInvoke(InvalidatePosition);
    }

    private void SystemicrosoftEventsWire()
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Closed += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            _topmostTimer?.Stop(); // v1.0.11 F15：关闭后不再对已释放窗口做置顶切换
        };
    }

    /// <summary>v1.0.11 F15：Topmost 的唯一写入口，最终值只由可见性与挂起状态决定。</summary>
    private void UpdateTopmost()
    {
        bool should = IsOverlayVisible && !_topmostSuspended;
        if (Topmost != should) Topmost = should;
    }

    /// <summary>对抗其他程序抢 z-order：先降位再由 UpdateTopmost 统一升回。</summary>
    private void ReassertTopmost()
    {
        if (!IsOverlayVisible || _topmostSuspended) return;
        if (!Topmost) { UpdateTopmost(); return; }
        Topmost = false;
        UpdateTopmost();
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        try
        {
            Dispatcher.Invoke(() => PlaceOnMonitor());
            ApplyAnchorLayout();
        }
        catch (Exception ex)
        {
            SelfLog.Error("Overlay", "分辨率变化重摆失败", ex);
        }
    }

    /// <summary>物理像素覆盖所选显示器（MoveWindow 精确控制，绕开 WPF DIP 取整误差）。</summary>
    public void PlaceOnMonitor()
    {
        try
        {
            _monitor = MonitorService.GetOrDefault(_layout.MonitorIndex);
            _dpiScale = Math.Max(1, _monitor.DpiX) / 96.0;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                OverlayInterop.MoveWindowPhysical(hwnd, _monitor.X, _monitor.Y, _monitor.Width, _monitor.Height);
        }
        catch (Exception ex)
        {
            SelfLog.Error("Overlay", "定位显示器失败", ex);
        }
    }

    // ── 设置应用 ──

    public void ApplySettings(AppSettings s)
    {
        _appearance = s.Appearance;
        _behavior = s.Behavior;
        _layout = s.Layout;

        double zoom = Math.Clamp(s.Layout.ScalePercent, 40, 300) / 100.0 * (_dpiScale / _dpiScale); // 缩放只作用内容
        ContentStack.LayoutTransform = new ScaleTransform(zoom, zoom);

        UpdateModeVisibility(s.Behavior.Mode);
        PlaceOnMonitor();          // v1.0.7 O08：先确定显示器与 DPI，再用显示器宽度计算键盘视图
        ApplyAnchorLayout();
    }

    private void UpdateModeVisibility(OverlayMode mode)
    {
        BadgePanel.Visibility = mode is OverlayMode.Badges or OverlayMode.Both ? Visibility.Visible : Visibility.Hidden;
        FollowCanvas.Visibility = BadgePanel.Visibility;
        MapHost.Visibility = mode is OverlayMode.KeyboardMap or OverlayMode.Both ? Visibility.Visible : Visibility.Collapsed;
        if (MapHost.Visibility == Visibility.Visible)
            EnsureMapControl();
    }

    private void ApplyAnchorLayout()
    {
        var (h, v) = AnchorToAlignment(_layout.Anchor);
        ContentStackHost.HorizontalAlignment = h;
        ContentStackHost.VerticalAlignment = v;

        double mh = Math.Max(0, _layout.MarginH);
        double mv = Math.Max(0, _layout.MarginV);
        ContentStackHost.Margin = h switch
        {
            HorizontalAlignment.Left => new Thickness(mh, 0, 0, 0),
            HorizontalAlignment.Right => new Thickness(0, 0, mh, 0),
            _ => new Thickness(0),
        };
        if (v == VerticalAlignment.Top)
            ContentStackHost.Margin = new Thickness(ContentStackHost.Margin.Left, mv, ContentStackHost.Margin.Right, 0);
        else if (v == VerticalAlignment.Bottom)
            ContentStackHost.Margin = new Thickness(ContentStackHost.Margin.Left, 0, ContentStackHost.Margin.Right, mv);

        // 键盘视图：独立锚点/边距/缩放；null 字段继承徽章设置（旧配置兼容）
        // v1.0.7 O09：两者同开且未单独指定位置时，键盘视图默认停靠上方，避免与徽章完全重叠。
        bool bothDefault = _behavior.Mode == OverlayMode.Both
                           && _layout.MapAnchor is null && _layout.MapMarginH is null && _layout.MapMarginV is null;
        var (khAlign, kvAlign) = bothDefault
            ? AnchorToAlignment(ScreenAnchor.TopCenter)
            : AnchorToAlignment(_layout.MapAnchor ?? _layout.Anchor);
        MapHost.HorizontalAlignment = khAlign;
        MapHost.VerticalAlignment = kvAlign;
        double kmh = Math.Max(0, bothDefault ? 0 : (_layout.MapMarginH ?? _layout.MarginH));
        double kmv = Math.Max(0, bothDefault ? 24 : (_layout.MapMarginV ?? _layout.MarginV));
        MapHost.Margin = khAlign switch
        {
            HorizontalAlignment.Left => new Thickness(kmh, 0, 0, 0),
            HorizontalAlignment.Right => new Thickness(0, 0, kmh, 0),
            _ => new Thickness(0),
        };
        if (kvAlign == VerticalAlignment.Top)
            MapHost.Margin = new Thickness(MapHost.Margin.Left, kmv, MapHost.Margin.Right, 0);
        else if (kvAlign == VerticalAlignment.Bottom)
            MapHost.Margin = new Thickness(MapHost.Margin.Left, 0, MapHost.Margin.Right, kmv);

        double mapZoom = Math.Clamp(_layout.MapScalePercent ?? _layout.ScalePercent, 20, 300) / 100.0;
        MapHost.LayoutTransform = new ScaleTransform(mapZoom, mapZoom);
        // 键盘视图独立不透明度：子级 Opacity 通道，不与窗级暂停透明度冲突
        double mapOpacity = Math.Clamp(_layout.MapOpacityPercent ?? _appearance.OpacityPercent, 10, 100) / 100.0;
        MapHost.Opacity = mapOpacity;

        // 键盘视图宽度（DIP）
        double available = RootGrid.ActualWidth > 0 ? RootGrid.ActualWidth : _monitor.Width / Math.Max(1, _dpiScale);
        double widthDip = Math.Max(320, available * Math.Clamp(_layout.MapWidthPercent, 20, 100) / 100.0);
        if (_mapControl is not null)
            _mapControl.Width = widthDip;

        // 跟随模式下不占锚定栈：隐藏锚定徽章面板（避免双份）
        BadgePanel.Visibility = _behavior.FollowCursor
            ? Visibility.Hidden
            : (_behavior.Mode is OverlayMode.Badges or OverlayMode.Both ? Visibility.Visible : Visibility.Hidden);
    }

    private static (HorizontalAlignment, VerticalAlignment) AnchorToAlignment(ScreenAnchor anchor) => anchor switch
    {
        ScreenAnchor.TopLeft => (HorizontalAlignment.Left, VerticalAlignment.Top),
        ScreenAnchor.TopCenter => (HorizontalAlignment.Center, VerticalAlignment.Top),
        ScreenAnchor.TopRight => (HorizontalAlignment.Right, VerticalAlignment.Top),
        ScreenAnchor.LeftCenter => (HorizontalAlignment.Left, VerticalAlignment.Center),
        ScreenAnchor.Center => (HorizontalAlignment.Center, VerticalAlignment.Center),
        ScreenAnchor.RightCenter => (HorizontalAlignment.Right, VerticalAlignment.Center),
        ScreenAnchor.BottomLeft => (HorizontalAlignment.Left, VerticalAlignment.Bottom),
        ScreenAnchor.BottomCenter => (HorizontalAlignment.Center, VerticalAlignment.Bottom),
        ScreenAnchor.BottomRight => (HorizontalAlignment.Right, VerticalAlignment.Bottom),
        _ => (HorizontalAlignment.Center, VerticalAlignment.Bottom),
    };

    public void InvalidatePosition()
    {
        if (PresentationSource.FromVisual(this) is null) return;
        PlaceOnMonitor();
        ApplyAnchorLayout();
    }

    /// <summary>v1.0.7 O22：交互式窗口打开期间让出 z-order，关闭后恢复置顶。</summary>
    public void SetTopmostSuspended(bool suspended)
    {
        _topmostSuspended = suspended;
        UpdateTopmost();
    }

    /// <summary>暂停时清空并冻结展示（恢复后自然重新积累）。</summary>
    public void SetVisible(bool visible)
    {
        IsOverlayVisible = visible;
        if (!visible)
            ClearAll();
        else
            _clearGeneration++; // v1.0.11 F15：恢复后丢弃尚未执行的清屏回调
        Opacity = visible ? 1 : 0;
        IsHitTestVisible = false;
        UpdateTopmost(); // v1.0.11 F15：暂停的不可见窗口不再保持置顶
    }

    public void ClearAll()
    {
        int gen = ++_clearGeneration;
        ClearBadges();
        ClearRipples();
        Dispatcher.BeginInvoke(() =>
        {
            // v1.0.11 F15：若这期间已恢复显示并新增徽章，不能把新内容一起清掉
            if (gen != _clearGeneration) return;
            FollowCanvas.Children.Clear();
            MapClearHighlight();
        });
    }

    private double ZoomFactor() => Math.Clamp(_layout.ScalePercent, 40, 300) / 100.0;

    // 物理像素 → 窗口内部 DIP 坐标
    private Point PhysicalToDip(int x, int y) =>
        new((x - _monitor.X) / _dpiScale, (y - _monitor.Y) / _dpiScale);

    public Rect WindowDipBounds => new(0, 0, RootGrid.ActualWidth, RootGrid.ActualHeight);
}
