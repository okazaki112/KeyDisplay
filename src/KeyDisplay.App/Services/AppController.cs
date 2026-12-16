using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KeyDisplay.Core.Combos;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Filter;
using KeyDisplay.Core.Hotkey;
using KeyDisplay.Infrastructure.Input;
using KeyDisplay.Infrastructure.Integration;
using KeyDisplay.Infrastructure.Interop;

namespace KeyDisplay.App;

/// <summary>
/// 编排器：钩子(钩子线程) → 投递UI线程 → ComboEngine/过滤/键盘视图/特效层 → 覆盖层。
/// 单线程状态机（引擎与覆盖层都只在 UI 线程动），钩子线程零重活。
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly Dispatcher _ui;
    private AppSettings _settings;
    private KeyboardHookService? _keyboard;
    private MouseHookService? _mouse;
    private ComboEngine? _engine;
    private readonly ForegroundInfo _foreground = new();
    private HwndSource? _source;        // 覆盖层消息源
    private HwndSource? _hostSource;    // 专用隐藏消息窗（托盘/全局热键宿主，与覆盖层解耦）
    private (int X, int Y)? _lastSample;
    private System.Windows.Threading.DispatcherTimer? _followTimer;
    private System.Windows.Threading.DispatcherTimer? _trayRetryTimer;
    private int _trayRetryRound;
    private int _taskbarCreatedMsg;     // RegisterWindowMessage("TaskbarCreated")
    private int _mouseDownCount;
    private bool _autoBlocked; // v1.0.11 F13：全屏/排除应用造成的自动阻断
    private System.Windows.Threading.DispatcherTimer? _suppressionTimer;
    private bool _hostInitialized; // v1.0.10 F05：宿主窗/托盘/热键一次性初始化门
    private bool _disposed;

    /// <summary>托盘图标当前是否可见（调用过成功 Show 且未丢失）。设置窗据此决定关闭行为。</summary>
    public bool TrayAdded { get; private set; }

    /// <summary>隐藏宿主窗是否就绪（ContentRendered 后）。未就绪时禁止热键注册尝试，防启动竞态风暴。</summary>
    public bool HostReady { get; private set; }

    /// <summary>
    /// 仅当环境变量 KEYDISPLAY_DEBUG_INJECTED=1 时把注入键当作真实键（自动化测试专用）。
    /// 默认关闭：生产环境模拟/远程按键一律不显示（隐私设计约束）。
    /// </summary>
    private static readonly bool AllowInjectedDebug =
        Environment.GetEnvironmentVariable("KEYDISPLAY_DEBUG_INJECTED") == "1";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessageW(string message);

    /// <summary>托盘注册：失败自动重试 4 轮（explorer 启动竞态），每轮 1.5s。</summary>
    private void ShowTrayWithRetry()
    {
        if (_disposed) return;
        _trayRetryTimer?.Stop();
        _trayRetryRound = 0; // v1.0.10 F06：每次启动轮次从 0 开始，不继承残留
        if (TryShowTray()) return;
        _trayRetryTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _trayRetryTimer.Tick += (_, _) =>
        {
            if (_disposed) { _trayRetryTimer!.Stop(); return; }
            if (++_trayRetryRound >= 4) { _trayRetryTimer!.Stop(); return; }
            if (TryShowTray()) _trayRetryTimer!.Stop();
        };
        _trayRetryTimer.Start();
    }

    private bool TryShowTray()
    {
        if (_disposed) return false;
        bool ok = Tray.Show(CreateTrayIcon());
        Tray.SetTip(TipText());
        TrayAdded = ok;
        if (ok && _trayRetryRound > 0)
            Infrastructure.Diagnostics.SelfLog.Info("Tray", $"第 {_trayRetryRound + 1} 轮重试注册成功");
        return ok;
    }

    /// <summary>设置窗关闭时提示"仍在托盘运行"（仅当托盘可用且本会话未提示过）。</summary>
    private bool _stillRunningHintShown;
    public void NotifyStillRunning()
    {
        if (_stillRunningHintShown || !TrayAdded) return;
        _stillRunningHintShown = true;
        Tray.ShowBalloon("键显 KeyDisplay 仍在运行",
            $"托盘图标可打开设置/暂停（Win11 若无图标：设置→个性化→任务栏→其他系统托盘图标）。热键 {ActiveHotkeyText} 暂停/恢复。");
    }

    public OverlayWindow Overlay { get; } = new();
    public TrayIconService Tray { get; } = new();
    public GlobalHotkeyService Hotkey { get; } = new();
    /// <summary>v1.0.7 I02：实际生效的热键（可能与配置值不同，因自动降级链）。</summary>
    public string ActiveHotkeyText { get; private set; }

    public bool Paused { get; private set; }
    /// <summary>v1.0.11 F13：手动暂停 + 全屏/排除应用自动阻断的统一判定。</summary>
    public bool IsSuppressed => Paused || _autoBlocked;
    public event Action<bool>? PauseChanged;
    public event Action<string, bool>? HotkeyStateChanged; // (描述, 成功)
    /// <summary>v1.0.6：组合键真实上屏后触发（新手引导据此确认可见反馈；含鼠标动作）。</summary>
    public event Action<KeyCombo>? ComboDisplayed;
    public AppSettings Settings => _settings;

    public AppController(AppSettings settings)
    {
        _settings = settings;
        ActiveHotkeyText = settings.Integration.PauseHotkey;
        _ui = Dispatcher.CurrentDispatcher;
    }

    /// <summary>v1.0.10 F05：宿主窗/托盘/热键的一次性初始化，带重入门。</summary>
    private void OnOverlayContentRendered(object? sender, EventArgs e)
    {
        if (_hostInitialized || _disposed) return;
        _hostInitialized = true;
        var hwnd = new WindowInteropHelper(Overlay).Handle;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);

        // 托盘与热键挂专用隐藏消息窗：不依赖覆盖层窗口状态，且规避 WPF 窗口样式对
        // Shell_NotifyIcon 的干扰（实测本机 GUID/uID 路径挂覆盖层 hwnd 均失败）
        var hostParams = new HwndSourceParameters("KeyDisplay-Host", 0, 0)
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP：不可见、不进任务栏/Alt+Tab
        };
        _hostSource = new HwndSource(hostParams);
        _hostSource.AddHook(WndProc);
        Hotkey.Attach(_hostSource.Handle);
        Tray.Attach(_hostSource.Handle);
        ShowTrayWithRetry();
        TryRegisterHotkey();
        HostReady = true; // 必须最后置位：此前 UpdateSettings 的热键重注册分支被门住
    }

    public void Start()
    {
        // v1.0.10 F01：热键注册成功后必须有人消费事件——此前 HotkeyPressed 无订阅者，
        // 按热键只触发事件不暂停。订阅放在 Start 最前，保证任何注册路径都接得上。
        Hotkey.HotkeyPressed += OnHotkeyPressed;
        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");
        Overlay.ApplySettings(_settings);
        // v1.0.10 F05：订阅必须在 Show() 之前，否则首帧先渲染完成会整段跳过初始化，
        // 导致 HostReady 永远为 false、托盘/热键全部不注册。
        Overlay.ContentRendered += OnOverlayContentRendered;
        Overlay.Show();

        _engine = BuildEngine();
        _engine.ComboProduced += OnComboProduced;

        _keyboard = new KeyboardHookService();
        _keyboard.SetTypingOptions(_settings.Typing);
        _keyboard.KeyEvent += e => _ui.BeginInvoke(() => HandleKey(e));

        _mouse = new MouseHookService();
        _mouse.ButtonEvent += e => _ui.BeginInvoke(() => HandleMouseButton(e));
        _mouse.WheelEvent += e => _ui.BeginInvoke(() => HandleWheel(e));
        _mouse.CursorSampleEvent += e => _ui.BeginInvoke(() =>
        {
            Overlay.SetFollowCursor(e.X, e.Y);
            // v1.0.7 O07：跟随模式由 30ms 轮询作为唯一位移基准源，钩子样本只更新显示坐标，
            // 不再覆盖 _lastSample，避免拖拽距离被双源交替清零/重复累计。
            if (_followTimer?.IsEnabled == true) return;
            // v1.0.11 F12：改用 AppController 单一按下计数，不再信钩子层的 AnyButtonDown
            if (_mouseDownCount > 0 && _lastSample is (int px, int py))
                FeedDragDistance(e.X - px, e.Y - py, e.Tick);
            _lastSample = (e.X, e.Y);
        });

        // 跟随/拖拽的保底数据源：UI 线程 30ms 轮询 GetCursorPos。
        // 实测本机 GUI 进程中 LL 钩子不派发 WM_MOUSEMOVE（控制台进程正常，系统级怪癖），
        // 轮询方案与钩子事件并存、互为备份，谁先到都只更新同一锚点。
        _followTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _followTimer.Tick += (_, _) =>
        {
            var (x, y) = OverlayInterop.GetCursorPhysical();
            Overlay.SetFollowCursor(x, y);
            if (_mouseDownCount > 0 && _lastSample is (int px, int py))
                FeedDragDistance(x - px, y - py, Environment.TickCount64);
            _lastSample = (x, y);
        };
        SyncFollowTimer();

        // v1.0.11 F13：低频轮询前台，没有键盘/鼠标输入时也能及时进入/离开全屏阻断。
        _suppressionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _suppressionTimer.Tick += (_, _) => { if (!_disposed) ShouldBlock(); };
        _suppressionTimer.Start();
    }

    /// <summary>1.0.5：光标轮询只在跟随模式开启且未暂停时运行，避免 33 次 P/Invoke/s 空转。</summary>
    private void SyncFollowTimer()
    {
        if (_followTimer is null) return;
        bool need = _settings.Behavior.FollowCursor && !IsSuppressed; // v1.0.11 F13：自动阻断时也停轮询
        if (need && !_followTimer.IsEnabled) _followTimer.Start();
        else if (!need && _followTimer.IsEnabled) _followTimer.Stop();
    }

    private ComboEngine BuildEngine() => new(new EngineFlags
    {
        ShowModifierTap = _settings.Behavior.ShowModifierTap,
        ShowKeyRepeat = _settings.Behavior.ShowKeyRepeat,
        ShowMouseClicks = _settings.Behavior.ShowMouseClicks,
        ShowMouseWheel = _settings.Behavior.ShowMouseWheel,
        ShowMouseDrag = _settings.Behavior.ShowMouseDrag,
    });

    // ── 事件处理（UI 线程）──

    private bool ShouldBlock()
    {
        if (Paused) return true;
        _foreground.Refresh();
        var f = _settings.Filter;
        bool blocked = (!string.IsNullOrEmpty(_foreground.ProcessName) &&
                        ComboFilter.IsAppExcluded(_foreground.ProcessName!, f.ExcludeApps))
                       || (f.PauseOnFullscreen && _foreground.IsFullscreen);
        // v1.0.11 F13：自动阻断与手动暂停走同一套状态切换，不能再只拦输入不清屏。
        if (blocked != _autoBlocked)
        {
            _autoBlocked = blocked;
            ApplySuppressionState();
        }
        return _autoBlocked;
    }

    /// <summary>v1.0.11 F13：暂停/自动阻断的统一副作用——清屏、停轮询、重置引擎与拖拽瞬态。</summary>
    private void ApplySuppressionState()
    {
        bool suppressed = IsSuppressed;
        Overlay.SetVisible(!suppressed);
        SyncFollowTimer();
        _engine?.Reset();
        ResetTransientMouseState();
        Tray.SetTip(TipText());
    }

    private void HandleKey(RawKeyEvent e)
    {
        if (ShouldBlock())
        {
            Overlay.MapReset();
            return;
        }
        if (_engine is null) return;
        bool inj = AllowInjectedDebug ? false : e.Injected;
        if (e.IsDown)
        {
            _engine.KeyDown(e.Vk, inj, e.Tick);
            if (!inj) Overlay.MapSetKey(e.Vk, true);
        }
        else
        {
            _engine.KeyUp(e.Vk, e.Tick);
            if (!inj) Overlay.MapSetKey(e.Vk, false);
        }
    }

    private void FeedDragDistance(int dx, int dy, long tick)
    {
        int dist = (int)Math.Round(Math.Sqrt((double)dx * dx + dy * dy));
        if (dist > 0)
            _engine?.MouseMoveDelta(dist, tick);
    }

    private void HandleMouseButton(RawMouseButtonEvent e)
    {
        bool inj = AllowInjectedDebug ? false : e.Injected;
        if (!inj) _keyboard?.NotifyPointerActivity(); // 点击通常已提交组词，复位组词态启发式
        // v1.0.11 F12：按下计数先更新，且不受 ShouldBlock 阻断。
        // 旧实现暂停/全屏期间抬键直接 return，计数残留 >0，恢复后每帧误判为拖拽；
        // 注入事件也不参与计数，与钩子层彻底解耦。
        if (!inj)
        {
            if (e.IsDown) _mouseDownCount++;
            else if (_mouseDownCount > 0) _mouseDownCount--;
        }
        if (ShouldBlock()) return;
        if (e.IsDown)
        {
            _engine?.MouseDown(e.Button, inj, e.Tick);
            // v1.0.10 F10：点击涟漪与点击徽章分开，圈圈由 ShowClickRipple 单独控制
            if (!inj && _settings.Behavior.ShowClickRipple)
                Overlay.ShowClickRipple(e.X, e.Y, e.Button);
        }
        else
        {
            _engine?.MouseUp(e.Button, e.Tick);
            Overlay.SetFollowCursor(e.X, e.Y);
        }
    }

    /// <summary>v1.0.11 F12：清掉拖拽派生的瞬态状态，避免跨暂停/重建引擎后首帧大位移。</summary>
    private void ResetTransientMouseState()
    {
        _mouseDownCount = 0;
        _lastSample = null;
    }

    private void HandleWheel(RawWheelEvent e)
    {
        if (ShouldBlock()) return;
        bool inj = AllowInjectedDebug ? false : e.Injected;
        // v1.0.10 F08：徽章与动画共用引擎的节流判定，快速滚动不会「箭头刷屏、徽章稀疏」。
        // 引擎返回 true = 本次通过节流；徽章是否产出的开关 ShowMouseWheel 在引擎内部判定。
        bool passedThrottle = !inj && (_engine?.MouseWheel(e.Delta, inj, e.Tick) ?? false);
        if (passedThrottle && _settings.Behavior.ShowWheelAnimation)
            Overlay.ShowWheelTick(e.X, e.Y, e.IsHorizontal, e.Delta);
    }

    private void OnComboProduced(KeyCombo combo)
    {
        if (IsSuppressed) return; // v1.0.11 F13：自动阻断同样不入屏
        // v1.0.10 F07：把显式开关传给过滤层，避免 ShortcutsOnly 把它们无条件吞掉
        if (!ComboFilter.ShouldDisplay(combo, _settings.Filter, IsSuppressed, _foreground.ProcessName,
                _settings.Behavior.ShowModifierTap, _settings.Behavior.ShowKeyRepeat))
            return;
        Overlay.AddCombo(combo);
        ComboDisplayed?.Invoke(combo);
    }

    /// <summary>设置页"预览"：注入一条样例组合（绕过滤，验证样式/动画）。</summary>
    public void ShowSample()
    {
        var tokens = new List<ComboToken>
        {
            new(0x11, "Ctrl", ComboTokenKind.Modifier),
            new(0x12, "Alt", ComboTokenKind.Modifier),
            new(0x4B, "K", ComboTokenKind.Key),
        };
        Overlay.AddCombo(new KeyCombo { Id = long.MinValue, Tokens = tokens, Origin = ComboOrigin.KeyPress, Tick = 0 });
        Overlay.ShowClickRipple(400, 400, MouseButton.Left);
    }

    /// <summary>/preview 自测模式：周期重放样例（共 ~10s），供外部截屏取证。</summary>
    public void PreviewRequested()
    {
        int rounds = 0;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        t.Tick += (_, _) =>
        {
            ShowSample();
            if (++rounds >= 7) t.Stop();
        };
        t.Start();
    }

    // ── 系统能力 ──

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0303) // WM_HOTKEY
        {
            if (Hotkey.Dispatch(wParam))
                handled = true;
        }
        else if (_taskbarCreatedMsg != 0 && msg == _taskbarCreatedMsg)
        {
            // v1.0.11 F14：广播会同时到覆盖层窗和隐藏宿主窗，只让宿主窗处理一次
            if (_hostSource is null || hwnd != _hostSource.Handle) return IntPtr.Zero;
            // explorer 重启：NotifyIcon 内部自找回，这里只同步状态与日志
            Infrastructure.Diagnostics.SelfLog.Info("Tray", "收到 TaskbarCreated（NotifyIcon 自处理）");
            TrayAdded = Tray.IsVisible;
        }
        return IntPtr.Zero;
    }

    /// <summary>v1.0.10 F01：全局热键按下 → 与托盘菜单走同一条暂停/恢复路径。</summary>
    private void OnHotkeyPressed()
    {
        if (_disposed) return;
        TogglePause();
    }

    public void TogglePause()
    {
        Paused = !Paused;
        ApplySuppressionState(); // v1.0.11 F13：与全屏/排除应用阻断共用同一套收起逻辑
        Infrastructure.Diagnostics.SelfLog.Info("Ctrl", $"显示状态切换 → Paused={Paused}");
        PauseChanged?.Invoke(Paused);
    }

    private string TipText() =>
        $"键显 KeyDisplay — {(Paused ? "已暂停" : _autoBlocked ? "全屏/排除应用暂停" : "运行中")}（{_settings.Behavior.Mode switch { OverlayMode.KeyboardMap => "键盘视图", OverlayMode.Both => "徽章+键盘", _ => "徽章"}}）";

    private void TryRegisterHotkey()
    {
        // 主热键失败自动降级候选链（第三方软件/驱动占用是常态，keyviz 同款策略）
        string[] chain = [_settings.Integration.PauseHotkey, "Ctrl+Alt+K", "Ctrl+Alt+Shift+F9", "Ctrl+Alt+Shift+D"];
        foreach (string text in chain)
        {
            if (!HotkeyParser.TryParse(text, out var spec, out _))
                continue;
            if (Hotkey.TryRegister(spec))
            {
                ActiveHotkeyText = text;
                Infrastructure.Diagnostics.SelfLog.Info("Ctrl", $"热键注册成功：{text}{(text == _settings.Integration.PauseHotkey ? "" : "（自动降级，可在设置页改）")}");
                HotkeyStateChanged?.Invoke(text, true);
                return;
            }
        }
        ActiveHotkeyText = _settings.Integration.PauseHotkey;
        Infrastructure.Diagnostics.SelfLog.Info("Ctrl", "热键注册全部失败（含降级链），仅托盘/设置可用");
        HotkeyStateChanged?.Invoke(_settings.Integration.PauseHotkey, false);
    }

    public bool IsHotkeyValid(string text) => HotkeyParser.TryParse(text, out _, out _);

    /// <summary>设置页"取当前前台"快捷输入。</summary>
    public string? GetForegroundProcessHint()
    {
        _foreground.Refresh();
        return _foreground.ProcessName;
    }

    public void UpdateSettings(AppSettings next)
    {
        string oldHotkey = _settings.Integration.PauseHotkey;
        bool flagsChanged = EngineFlagsOf(next) != EngineFlagsOf(_settings) ||
                            next.Integration.PauseHotkey != oldHotkey;
        // v1.0.10 F03：GuideShown 是一次性事实，实时预览草稿不得回滚；
        // 设置窗用旧 Clone 调 LivePreview 时，这个字段仍以 controller 当前值为准。
        next.GuideShown = _settings.GuideShown;
        _settings = next;
        _keyboard?.SetTypingOptions(next.Typing); // 强制英文标点：即时生效（开关/排除应用）
        Overlay.ApplySettings(next);
        SyncFollowTimer(); // 1.0.5：跟随开关变化时启停轮询
        if (flagsChanged && _engine is not null)
        {
            _engine.ComboProduced -= OnComboProduced;
            _engine = BuildEngine();
            _engine.ComboProduced += OnComboProduced;
            ResetTransientMouseState(); // v1.0.11 F12：引擎重建后旧锚点/按下计数不再可用
        }
        // 打磨#1：仅热键文本变化才重注册（滑块实时预览每帧都调本方法）；
        // 宿主未就绪（启动竞态）一律跳过，由 ContentRendered 统一首注册；
        // 注册失败不逐帧重试（防风暴），用户可在设置页『应用』手动重试
        if (HostReady && next.Integration.PauseHotkey != oldHotkey)
            TryRegisterHotkey();
        ShouldBlock(); // v1.0.11 F13：过滤/全屏开关变化时立即重估自动阻断状态
        Tray.SetTip(TipText());
    }

    private static EngineFlags EngineFlagsOf(AppSettings s) => new()
    {
        ShowModifierTap = s.Behavior.ShowModifierTap,
        ShowKeyRepeat = s.Behavior.ShowKeyRepeat,
        ShowMouseClicks = s.Behavior.ShowMouseClicks,
        ShowMouseWheel = s.Behavior.ShowMouseWheel,
        ShowMouseDrag = s.Behavior.ShowMouseDrag,
    };

    private static IntPtr CreateTrayIcon()
    {
        // 首选随应用输出的 app.ico（IconGen 代码绘制，多尺寸），失败回落系统应用图标并落日志
        string icoPath = System.IO.Path.Combine(AppContext.BaseDirectory, "app.ico");
        if (System.IO.File.Exists(icoPath))
        {
            IntPtr h = NativeIconLoader.LoadIconFromFile(icoPath, 32, 32);
            if (h != IntPtr.Zero) return h;
            Infrastructure.Diagnostics.SelfLog.Error("Tray", "app.ico 存在但加载失败，回退系统图标");
        }
        else
        {
            Infrastructure.Diagnostics.SelfLog.Error("Tray", "app.ico 未随应用输出，回退系统图标");
        }
        return NativeIconLoader.LoadApplicationIcon();
    }

    /// <summary>常规启动气泡：告知驻留托盘与热键，避免用户找不到入口。</summary>
    public void NotifyStarted()
    {
        _ui.BeginInvoke(new Action(async () =>
        {
            await Task.Delay(1200); // 等托盘注册稳定
            Tray.ShowBalloon("键显 KeyDisplay 已启动",
                $"托盘可设置/暂停；热键 {ActiveHotkeyText} 暂停/恢复显示");
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _trayRetryTimer?.Stop(); // v1.0.10 F06：退出后不许重试定时器复活托盘图标
        Overlay.ContentRendered -= OnOverlayContentRendered;
        _keyboard?.Dispose();
        _mouse?.Dispose();
        Hotkey.HotkeyPressed -= OnHotkeyPressed;
        Hotkey.Dispose();
        Tray.Dispose();
        _source?.RemoveHook(WndProc);
        _hostSource?.Dispose();
        _followTimer?.Stop();
        _suppressionTimer?.Stop(); // v1.0.11 F13
        try { Overlay.Close(); }
        catch (Exception ex)
        {
            Infrastructure.Diagnostics.SelfLog.Error("Shutdown", "关闭覆盖层异常", ex);
        }
    }
}
