using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KeyDisplay.Core.Combos;
using KeyDisplay.Core.Config;
using KeyDisplay.Infrastructure.Integration;
using KeyDisplay.Infrastructure.Persistence;

namespace KeyDisplay.App;

/// <summary>
/// v1.0.6 新手引导：五步实时操作窗。
/// 设计原则：每一步的操作直接作用在运行中的覆盖层上（真按键/真换色/真挪位/真热键），不放静态截图。
/// 数据流同设置窗：改动 → controller.UpdateSettings 即时预览；引导内每次点击即落盘（所见即所得）。
/// </summary>
public partial class GuideWindow : Window
{
    private readonly AppController _c;
    private readonly ConfigStore _store;
    private int _step = 1;
    private bool _step1Unlocked;
    /// <summary>v1.0.10 F02：区分「代码同步选中态」与「用户点击锚点」，避免进第3步就误写盘。</summary>
    private bool _syncingAnchor;
    /// <summary>v1.0.10 F03：初始化期间的 IsChecked 赋值不应触发 Persist。</summary>
    private bool _loading = true;
    private readonly Dictionary<string, Button> _presetCards = [];
    private readonly Dictionary<ScreenAnchor, RadioButton> _anchorButtons = [];
    private readonly Dictionary<string, TextBlock> _presetChecks = [];
    private bool _completed;
    private bool _skipped;

    /// <summary>v1.0.8 F01：完成/跳过只决定后续是否直达设置窗；三者都会落 GuideShown。</summary>
    public bool GuideCompleted => _completed;
    public bool GuideSkipped => _skipped;

    /// <summary>引导第2步的四个代表预设（四个审美方向各取其一）。</summary>
    private static readonly string[] GuidePresets = ["obsidian", "frost", "paper", "arcade"];

    private static readonly (ScreenAnchor Anchor, string Name)[] AnchorNames =
    [
        (ScreenAnchor.TopLeft, "左上"), (ScreenAnchor.TopCenter, "上中"), (ScreenAnchor.TopRight, "右上"),
        (ScreenAnchor.LeftCenter, "左中"), (ScreenAnchor.Center, "居中"), (ScreenAnchor.RightCenter, "右中"),
        (ScreenAnchor.BottomLeft, "左下"), (ScreenAnchor.BottomCenter, "下中"), (ScreenAnchor.BottomRight, "右下"),
    ];

    public GuideWindow(AppController controller, ConfigStore store)
    {
        _c = controller;
        _store = store;
        InitializeComponent();
        BuildPresetCards();
        BuildAnchorGrid();
        // v1.0.7 O13：显示真实生效热键，不再把配置值当成「工作正常」的证据。
        HotkeyValue.Text = "暂停热键：" + _c.ActiveHotkeyText;
        if (!string.Equals(_c.ActiveHotkeyText, _c.Settings.Integration.PauseHotkey, StringComparison.OrdinalIgnoreCase))
            HotkeyValue.Text += "（原键被占用，已自动降级）";
        FollowBox.IsChecked = _c.Settings.Behavior.FollowCursor;
        AutoStartBox.IsChecked = _c.Settings.Integration.AutoStart;
        RefreshPauseChip(_c.Paused);

        _c.ComboDisplayed += OnComboDisplayed;
        _c.PauseChanged += RefreshPauseChip;
        _c.HotkeyStateChanged += OnHotkeyStateChanged;
        Closed += (_, _) =>
        {
            _c.ComboDisplayed -= OnComboDisplayed;
            _c.PauseChanged -= RefreshPauseChip;
            _c.HotkeyStateChanged -= OnHotkeyStateChanged;
            MarkSeen(); // 点 X 也算看过，避免下次启动又弹
        };
        ShowStep(1);
        _loading = false;
    }

    // ── 步骤切换 ──

    private void ShowStep(int n)
    {
        _step = n;
        UIElement[] panels = [StepPanel1, StepPanel2, StepPanel3, StepPanel4, StepPanel5];
        for (int i = 0; i < panels.Length; i++)
            panels[i].Visibility = i == n - 1 ? Visibility.Visible : Visibility.Collapsed;
        StepCounter.Text = $"第 {n} / 5 步";
        BtnBack.Visibility = n == 1 ? Visibility.Collapsed : Visibility.Visible;
        BtnSkip.Visibility = n == 5 ? Visibility.Collapsed : Visibility.Visible;
        BtnNext.Visibility = n == 5 ? Visibility.Collapsed : Visibility.Visible;
        if (n == 1) BtnNext.IsEnabled = _step1Unlocked;
        if (n == 3) MarkAnchorSelected();
    }

    private void OnNextClick(object sender, RoutedEventArgs e) { if (_step < 5) ShowStep(_step + 1); }
    private void OnBackClick(object sender, RoutedEventArgs e) { if (_step > 1) ShowStep(_step - 1); }
    private void OnSkipClick(object sender, RoutedEventArgs e) { _skipped = true; MarkSeen(); Close(); }

    /// <summary>v1.0.8 F01：关闭前立即落盘，杜绝与随后打开的设置窗草稿竞态。</summary>
    private void MarkSeen()
    {
        if (Application.Current is App app) app.MarkGuideSeen();
    }

    // ── Step1：真实按键解锁 ──

    private void OnComboDisplayed(KeyCombo combo)
    {
        if (_step != 1 || _step1Unlocked) return;
        _step1Unlocked = true;
        KeyPressStatus.Text = "✓ 看到了：" + combo.GetText(" + ") + " 已经显示在屏幕上 —— 下一步挑个风格";
        KeyPressStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x8A, 0x3E));
        BtnNext.IsEnabled = true;
    }

    private void OnSampleClick(object sender, RoutedEventArgs e)
    {
        _c.ShowSample();
        // v1.0.7 O18：点击后在引导内给出确定性反馈，不再「点了像没反应」。
        SampleStatus.Text = "已播放示意效果（约 2 秒）。若被本窗口遮挡，先把窗口移开再点一次。";
    }

    /// <summary>v1.0.7 O16：当前前台被排除/全屏暂停时给明确兜底，不把用户困在第 1 步。</summary>
    private void OnManualUnlock(object sender, RoutedEventArgs e)
    {
        _step1Unlocked = true;
        KeyPressStatus.Text = "已跳过按键确认 —— 用示意效果可以继续，随时可从托盘重看引导。";
        KeyPressStatus.Foreground = (Brush)FindResource("InkBrush");
        BtnNext.IsEnabled = true;
        BtnManualUnlock.Visibility = Visibility.Collapsed;
    }

    private void OnHotkeyStateChanged(string text, bool ok)
    {
        HotkeyValue.Text = ok ? "暂停热键：" + text : "暂停热键：注册失败，请用托盘菜单暂停/恢复";
    }

    // ── Step2：预设风格 ──

    private void BuildPresetCards()
    {
        foreach (string id in GuidePresets)
        {
            var p = StylePresets.All.First(x => x.Id == id);
            var inner = StylePresets.CloneById(p.Id);
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var chips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            chips.Children.Add(MakeChip("Ctrl", inner, true));
            chips.Children.Add(MakeChip("K", inner, false));
            sp.Children.Add(chips);
            sp.Children.Add(new TextBlock
            {
                Text = p.DisplayName,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
            });
            var hostGrid = new Grid();
            hostGrid.Children.Add(sp);
            var check = new TextBlock
            {
                Text = "✓", FontSize = 15, FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("FocusBrush"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed,
            };
            hostGrid.Children.Add(check);
            // v1.0.7 O15：改用 Button，键盘可达且 UIA 能读到「应用风格：×」名称。
            var card = new Button
            {
                Background = (Brush)FindResource("CardBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 14, 10, 12),
                Margin = new Thickness(0, 0, 12, 0),
                Cursor = Cursors.Hand,
                FocusVisualStyle = (Style)FindResource("KeyboardFocusVisual"),
                Content = hostGrid,
                Template = MakeGuideCardTemplate(),
            };
            System.Windows.Automation.AutomationProperties.SetName(card, "应用风格：" + p.DisplayName);
            string pid = p.Id;
            card.Click += (_, _) => ApplyGuidePreset(pid);
            _presetCards[pid] = card;
            _presetChecks[pid] = check;
            PresetHost.Children.Add(card);
        }
        MarkPresetSelectedState();
    }

    private static ControlTemplate MakeGuideCardTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border)) { Name = "bd" };
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
        bd.AppendChild(presenter);
        var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focused.Setters.Add(new Setter(Border.BorderBrushProperty, Application.Current.FindResource("FocusBrush")) { TargetName = "bd" });
        t.Triggers.Add(focused);
        t.VisualTree = bd;
        return t;
    }

    private Border MakeChip(string text, AppearanceSettings a, bool modifier) => new()
    {
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(9, 5, 9, 5),
        Margin = new Thickness(0, 0, 6, 0),
        Background = OverlayWindow.ParseBrush(modifier ? a.ModBg : a.NormalBg),
        BorderBrush = OverlayWindow.ParseBrush(a.BorderColor),
        BorderThickness = new Thickness(Math.Max(1, a.BorderThickness)),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = OverlayWindow.ParseBrush(modifier ? a.ModFg : a.NormalFg),
        },
    };

    private void ApplyGuidePreset(string id)
    {
        var src = StylePresets.CloneById(id);
        var a = _c.Settings.Appearance;
        a.PresetId = src.PresetId; a.ModBg = src.ModBg; a.ModFg = src.ModFg;
        a.NormalBg = src.NormalBg; a.NormalFg = src.NormalFg; a.BorderColor = src.BorderColor;
        a.FontSize = src.FontSize; a.FontFamily = src.FontFamily; a.BadgePadding = src.BadgePadding;
        a.BadgeCorner = src.BadgeCorner; a.BorderThickness = src.BorderThickness; a.BadgeGap = src.BadgeGap;
        a.MinBadgeWidth = src.MinBadgeWidth; a.OpacityPercent = src.OpacityPercent;
        MarkPresetSelectedState();
        Persist();
        _c.ShowSample();
        PresetNote.Text = "已应用：" + StylePresets.All.First(x => x.Id == id).DisplayName + " —— 屏幕上的显示已同步换色，继续下一步。";
    }

    private void MarkPresetSelectedState()
    {
        string current = _c.Settings.Appearance.PresetId;
        foreach (string id in GuidePresets)
        {
            bool selected = StylePresets.ResolveId(current) == id;
            _presetCards[id].BorderBrush = selected
                ? (Brush)FindResource("AccentBrush")
                : (Brush)FindResource("CardBorderBrush");
            _presetCards[id].BorderThickness = new Thickness(selected ? 2 : 1);
            _presetChecks[id].Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ── Step3：位置九宫格 ──

    private void BuildAnchorGrid()
    {
        foreach (var (anchor, name) in AnchorNames)
        {
            var rb = new RadioButton
            {
                GroupName = "guide-anchor",
                Tag = anchor,
                Margin = new Thickness(4),
                Content = name,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 14,
            };
            rb.Checked += (_, _) =>
            {
                if (_loading || _step != 3 || _syncingAnchor) return; // 同步初值不打扰，只有用户点击才落盘
                _c.Settings.Layout.Anchor = anchor;
                Persist();
                _c.ShowSample();
                AnchorNote.Text = "已挪到「" + name + "」—— 再敲个键确认位置顺眼。";
            };
            _anchorButtons[anchor] = rb;
            AnchorHost.Children.Add(rb);
        }
    }

    private void MarkAnchorSelected()
    {
        var cur = _c.Settings.Layout.Anchor;
        if (!_anchorButtons.TryGetValue(cur, out var rb)) return;
        _syncingAnchor = true;
        try { rb.IsChecked = true; }
        finally { _syncingAnchor = false; }
    }

    private void OnFollowChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool follow = FollowBox.IsChecked == true;
        _c.Settings.Behavior.FollowCursor = follow;
        Persist();
        AnchorNote.Text = follow
            ? "跟随光标已开启 —— 显示区会贴着鼠标走（九宫格留作关闭跟随后的停靠位）。"
            : "跟随已关闭 —— 显示区回到九宫格选择的停靠位。";
    }

    // ── Step4：托盘与热键 ──

    private void RefreshPauseChip(bool paused)
    {
        PauseChip.Text = paused ? "● 已暂停 —— 再按一次恢复" : "● 显示中 —— 按 " + _c.ActiveHotkeyText + " 可暂停";
    }

    private void OnTogglePauseClick(object sender, RoutedEventArgs e) => _c.TogglePause();

    // ── Step5：开机自启与出口 ──

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = AutoStartBox.IsChecked == true;
        _c.Settings.Integration.AutoStart = on;
        try { AutoStartRegistry.SetEnabled(on); }
        catch (Exception ex) { Infrastructure.Diagnostics.SelfLog.Error("Guide", "自启注册失败", ex); }
        Persist();
    }

    private void OnFinishClick(object sender, RoutedEventArgs e) { _completed = true; MarkSeen(); Close(); }

    private void OnFinishToSettingsClick(object sender, RoutedEventArgs e)
    {
        _completed = true;
        MarkSeen(); // 必须先于 ShowSettings：设置窗在构造时克隆 controller.Settings
        Close();
        if (Application.Current is App app) app.ShowSettings();
    }

    /// <summary>引导内改动即时写盘 + 推送覆盖层（与设置窗“先草稿后保存”不同：所见即所得的引导要求点了就生效）。</summary>
    private void Persist()
    {
        var s = _c.Settings;
        s.ClampValues();
        _store.Save(s);
        _c.UpdateSettings(s.Clone());
    }
}
