using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KeyDisplay.Core.Config;
using KeyDisplay.Infrastructure.Diagnostics;
using KeyDisplay.Infrastructure.Integration;
using KeyDisplay.Infrastructure.Persistence;

namespace KeyDisplay.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\KeyDisplay.SingleInstance.v1";
    private Mutex? _singleInstance;
    /// <summary>v1.0.10 F04：只有真正持有单实例锁时才释放；第二实例不得触碰。</summary>
    private bool _ownsSingleInstance;
    private AppController? _controller;
    private ConfigStore? _store;
    private SettingsWindow? _settingsWindow;
    private GuideWindow? _guideWindow;
    private int _interactiveWindows;
    internal ContextMenu? TrayMenu { get; private set; }

    private void PushInteractiveWindow()
    {
        if (++_interactiveWindows == 1) _controller?.Overlay.SetTopmostSuspended(true);
    }

    private void PopInteractiveWindow()
    {
        if (_interactiveWindows > 0 && --_interactiveWindows == 0)
            _controller?.Overlay.SetTopmostSuspended(false);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 托盘应用生命周期铁律：窗口关闭≠退出，只有显式 Shutdown（托盘菜单/设置页退出）才结束
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isNew);
        if (!isNew)
        {
            // v1.0.10 F04：安装包用 taskkill /F，崩溃也会留下 abandoned 锁。
            // 必须 WaitOne(0) 区分「真有第二实例」与「上次异常退出留下的锁」。
            bool acquired;
            try { acquired = _singleInstance.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; } // 接管遗弃锁，视同启动成功
            if (!acquired)
            {
                MessageBox.Show("键显 KeyDisplay 已在运行（见系统托盘）。", "键显 KeyDisplay",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
        }
        _ownsSingleInstance = true;

        DispatcherUnhandledException += (_, args) =>
        {
            SelfLog.Error("Dispatcher", "未处理异常（已拦截保持运行）", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            SelfLog.Error("AppDomain", "致命异常", args.ExceptionObject as Exception);

        bool quietArg = e.Args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
        bool preview = e.Args.Any(a => a.Equals("/preview", StringComparison.OrdinalIgnoreCase));
        bool guide = e.Args.Any(a => a.Equals("/guide", StringComparison.OrdinalIgnoreCase));
        bool portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "data", "settings.json"));
        _store = new ConfigStore(portable);
        var settings = _store.Load();
        settings.ClampValues();
        // v1.0.7 I01：设置页「启动时静默」必须真正影响手动双击启动，否则是无效开关。
        bool quiet = quietArg || settings.Integration.SilentStart;

        _controller = new AppController(settings);
        _controller.Start();
        _controller.PauseChanged += paused =>
        {
            RebuildTrayMenu();
            // v1.0.7 O20：覆盖层暂停后完全不可见，必须用可行动提示区分「暂停」与「退出」。
            _controller.Tray.ShowBalloon("键显 KeyDisplay 已" + (paused ? "暂停" : "恢复"),
                paused ? "屏幕显示已收起；按 " + _controller.ActiveHotkeyText + " 或托盘菜单可恢复。" : "屏幕显示已恢复。");
        };
        _controller.HotkeyStateChanged += (text, ok) =>
        {
            if (!ok) _controller.Tray.ShowBalloon("暂停热键注册失败",
                "所有候选热键都被占用，请用托盘菜单暂停/恢复，或在设置页改用其他组合键。");
            else if (!string.Equals(text, settings.Integration.PauseHotkey, StringComparison.OrdinalIgnoreCase))
                _controller.Tray.ShowBalloon("暂停热键已自动降级",
                    "「" + settings.Integration.PauseHotkey + "」被占用，实际生效的是「" + text + "」。");
        };
        _controller.Tray.TrayMouse += OnTrayMouse;

        if (preview)
            _controller.PreviewRequested(); // 渲染一条样例组合，供截屏取证

        if (!quiet)
        {
            // v1.0.6：首次手动启动先进新手引导（完成/跳过即落盘 GuideShown，不再重复）；
            // 其余维持原行为——手动启动必弹设置窗，托盘异常时用户仍有明确入口与退出路径。
            if (guide || !settings.GuideShown) ShowGuide();
            else ShowSettings();
        }
        else
        {
            _controller.NotifyStarted();
        }
    }

    private void OnTrayMouse(int mouseMsg)
    {
        // 左键弹托盘菜单（含状态/设置/暂停/退出），双击直达设置
        switch (mouseMsg)
        {
            case Win32TrayMessages.LeftUp:
            case Win32TrayMessages.RightUp:
                OpenTrayMenu();
                break;
        }
    }

    private static class Win32TrayMessages
    {
        public const int LeftUp = 0x0202;
        public const int LeftDbl = 0x0203;
        public const int RightUp = 0x0205;
    }

    private void OpenTrayMenu()
    {
        TrayMenu = BuildTrayMenu();
        TrayMenu.PlacementTarget = _controller?.Overlay;
        TrayMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        TrayMenu.IsOpen = true;
    }

    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu { FontFamily = (FontFamily)FindResource("AppFont") };
        bool paused = _controller?.Paused == true;
        bool suppressed = _controller?.IsSuppressed == true; // v1.0.11 F13：自动阻断也显示为已收起

        var status = new MenuItem
        {
            Header = suppressed ? (paused ? "状态：已暂停" : "状态：全屏/排除应用暂停") : "状态：显示中",
            IsEnabled = false,
            // v1.0.7 I10：状态项明确不可点，避免用户反复尝试
            Foreground = (Brush)FindResource("InkSecondaryBrush"),
            FontStyle = FontStyles.Italic,
            ToolTip = "当前状态由托盘图标提示与热键控制",
        };
        menu.Items.Add(status);
        menu.Items.Add(new Separator());

        var pause = new MenuItem { Header = paused ? "恢复显示" : "暂停显示" };
        pause.Click += (_, _) => _controller?.TogglePause();
        menu.Items.Add(pause);

        var punctuation = new MenuItem
        {
            Header = "强制英文标点",
            IsCheckable = true,
            IsChecked = _controller?.Settings.Typing.ForceEnglishPunctuation == true,
            ToolTip = "中文输入法下把主键盘标点输出为英文标点（点击立即切换并保存）",
        };
        punctuation.Click += (_, _) => ToggleForceEnglishPunctuation();
        menu.Items.Add(punctuation);

        var settings = new MenuItem { Header = "设置…" };
        settings.Click += (_, _) => ShowSettings();
        menu.Items.Add(settings);

        var guideItem = new MenuItem { Header = "新手引导…" };
        guideItem.Click += (_, _) => ShowGuide();
        menu.Items.Add(guideItem);

        var sample = new MenuItem { Header = "预览效果" };
        sample.Click += (_, _) => _controller?.ShowSample();
        menu.Items.Add(sample);

        menu.Items.Add(new Separator());
        var exit = new MenuItem { Header = "退出" };
        exit.Click += (_, _) => Shutdown();
        menu.Items.Add(exit);
        return menu;
    }

    private void RebuildTrayMenu() { /* 菜单在每次弹出时重建，无需缓存失效 */ }

    /// <summary>托盘快捷开关：立即生效并落盘（紧急关闭入口）。</summary>
    private void ToggleForceEnglishPunctuation()
    {
        if (_controller is null || _store is null) return;
        var next = _controller.Settings.Clone();
        next.Typing.ForceEnglishPunctuation = !next.Typing.ForceEnglishPunctuation;
        try
        {
            _store.Save(next);
        }
        catch (Exception ex)
        {
            SelfLog.Error("Typing", "保存强制英文标点开关失败", ex);
        }
        _controller.UpdateSettings(next);
        _controller.Tray.ShowBalloon("强制英文标点",
            next.Typing.ForceEnglishPunctuation ? "已开启：中文输入法下标点将输出英文标点。" : "已关闭：恢复输入法原有标点。");
    }

    public void ShowSettings()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.Activate();
            return;
        }
        // v1.0.7 O22：设置窗打开期间覆盖层让出置顶，避免穿透层盖住可交互内容。
        PushInteractiveWindow();
        _settingsWindow = new SettingsWindow(_controller!, _store!);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            PopInteractiveWindow();
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// <summary>v1.0.8 F01：引导只自动弹一次；完成/跳过/点 X 都算看过，托盘菜单仍可手动重看。</summary>
    public void ShowGuide()
    {
        if (_guideWindow is { IsLoaded: true })
        {
            _guideWindow.Activate();
            return;
        }
        PushInteractiveWindow();
        var window = new GuideWindow(_controller!, _store!);
        _guideWindow = window;
        window.Closed += (_, _) =>
        {
            _guideWindow = null;
            PopInteractiveWindow();
            MarkGuideSeen();
            if (window.GuideSkipped)
                Dispatcher.BeginInvoke(new Action(ShowSettings));
        };
        window.Show();
        window.Activate();
    }

    /// <summary>
    /// v1.0.8 F01：落盘「引导已看过」。引导窗在关闭前也会调用，避免「完成并去设置」时
    /// 设置窗先克隆到旧草稿、随后保存又把 GuideShown 写回 false。
    /// </summary>
    internal void MarkGuideSeen()
    {
        if (_controller is null || _store is null || _controller.Settings.GuideShown) return;
        _controller.Settings.GuideShown = true;
        try { _store.Save(_controller.Settings); }
        catch (Exception ex) { SelfLog.Error("Guide", "引导已看标记落盘失败", ex); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            // v1.0.10 F03：退出兜底必须以「已落盘配置」为准。
            // 此前用 _controller.Settings（会被设置窗实时预览污染），导致用户放弃的改动仍写进注册表。
            if (_controller is not null && _store is not null)
                AutoStartRegistry.SetEnabled(_store.Load().Integration.AutoStart);
            _controller?.Dispose();
            if (_ownsSingleInstance)
            {
                _singleInstance?.ReleaseMutex();
                _ownsSingleInstance = false;
            }
            _singleInstance?.Close();
        }
        catch (Exception ex)
        {
            SelfLog.Error("Shutdown", "退出清理异常", ex);
        }
        base.OnExit(e);
    }
}
