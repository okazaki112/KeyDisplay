using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Input;
using KeyDisplay.Infrastructure.Integration;
using KeyDisplay.Infrastructure.Persistence;
using KeyDisplay.Infrastructure.Interop;

namespace KeyDisplay.App;

/// <summary>
/// 设置窗：无绑定框架的显式控件树（每个控件直接读写 _draft 并推送预览）。
/// 数据流：控件变更 → _draft → ClampValues 副本 → controller.UpdateSettings（实时预览）。
/// 『保存』才写盘 + 同步自启。UI 规范：正文 ≥14 号、雅黑、亮色卡片风。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppController _c;
    private readonly ConfigStore _store;
    private AppSettings _draft;
    private readonly List<Action> _refreshers = [];
    private readonly Dictionary<string, Button> _presetCards = [];
    private readonly List<RadioButton> _anchorButtons = [];
    private readonly List<RadioButton> _mapAnchorButtons = [];
    private readonly Dictionary<string, TextBlock> _presetChecks = [];
    private readonly Dictionary<ScreenAnchor, TextBlock> _anchorChecks = [];
    private readonly Dictionary<ScreenAnchor, TextBlock> _mapAnchorChecks = [];
    private bool _loading;
    private string? _hoverPreset;
    private bool _exitRequested;
    private bool _discardConfirmed;
    private string _savedState = "";

    private static readonly (string Hex, string Name)[] Palette =
    [
        ("#FF1C1F29", "墨黑"), ("#FF2B2F3A", "石青"), ("#FF3B4358", "黛蓝"), ("#FF0B7285", "孔雀"),
        ("#FF1D5BFF", "电蓝"), ("#FF7A2BE3", "幽紫"), ("#FFE8590C", "暖橙"), ("#FFF08C00", "琥珀"),
        ("#FF2B8A3E", "松绿"), ("#FF0F7B6C", "竹青"), ("#FFC92A4A", "石榴"), ("#FF862E9C", "紫檀"),
        ("#FFFFFFFF", "素白"), ("#FFF7F8FB", "云灰白"), ("#FFE3E6EB", "雾灰"), ("#FF5A6270", "烟灰"),
        ("#FF000000", "纯黑"), ("#19FFFFFF", "玻璃白25"), ("#33FFFFFF", "玻璃白50"), ("#66FFFFFF", "玻璃白"),
        ("#4D000000", "纱黑30"), ("#99000000", "纱黑60"), ("#00000000", "全透明"), ("#FFF3F5FF", "月白"),
    ];

    public SettingsWindow(AppController controller, ConfigStore store)
    {
        _c = controller;
        _store = store;
        _draft = controller.Settings.Clone();
        InitializeComponent();
        // 品牌图标：与托盘/安装包共用 app.ico（随输出复制的 Content）
        try
        {
            string ico = System.IO.Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (System.IO.File.Exists(ico))
                BrandIcon.Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(ico));
        }
        catch { /* 图标缺失时保留空 Image，不影响设置功能 */ }
        BuildAll();
        LoadValues();
        _savedState = SnapshotDraft();
        Title = "键显 · 设置";
        Closing += OnClosingGuard;
    }

    /// <summary>v1.0.7 S03/S05：以序列化快照判定草稿是否改动，避免为每个控件单独维护脏标记。</summary>
    private string SnapshotDraft()
    {
        CollectDraftFromSimple();
        return JsonSerializer.Serialize(_draft);
    }

    private bool HasUnsavedChanges => SnapshotDraft() != _savedState;

    private void RefreshDirtyTitle() =>
        Title = HasUnsavedChanges ? "键显 · 设置 *" : "键显 · 设置";

    /// <summary>返回 false 表示用户选择取消，关闭/退出必须中止。</summary>
    private bool ConfirmUnsavedChanges()
    {
        if (!HasUnsavedChanges || _discardConfirmed) return true;
        var ans = MessageBox.Show(this,
            "当前设置有未保存的改动。\n\n是＝保存并关闭；否＝放弃改动；取消＝返回继续编辑。",
            "键显 · 设置", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (ans == MessageBoxResult.Cancel) return false;
        if (ans == MessageBoxResult.Yes) OnSave(this, new RoutedEventArgs());
        else if (ans == MessageBoxResult.No)
        {
            // 放弃草稿：把控制器从实时预览态恢复为已保存配置，避免输入改写/显示预览残留
            try
            {
                var saved = _store.Load();
                saved.ClampValues();
                _c.UpdateSettings(saved);
            }
            catch (Exception ex)
            {
                Infrastructure.Diagnostics.SelfLog.Error("Settings", "放弃改动恢复配置失败", ex);
            }
        }
        _discardConfirmed = true;
        return true;
    }

    private void OnClosingGuard(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!ConfirmUnsavedChanges())
        {
            e.Cancel = true;
            return;
        }
        // 托盘可用：正常关闭，程序驻留托盘（弹一次气泡指路）
        if (_c.TrayAdded || _exitRequested)
        {
            if (!_exitRequested) _c.NotifyStillRunning();
            return;
        }
        // 托盘注册失败：给用户逃生口，避免"关了设置窗就再也找不回入口"
        var ans = MessageBox.Show(this,
            "托盘图标当前不可用（日志已记录）。\n\n是＝退出程序并停止显示；否＝只关闭设置窗，程序继续在后台运行。",
            "键显 KeyDisplay", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ans == MessageBoxResult.Yes)
        {
            _exitRequested = true;
            Application.Current.Shutdown();
        }
    }

    private void OnExitApp(object sender, RoutedEventArgs e)
    {
        if (!ConfirmUnsavedChanges()) return;
        _exitRequested = true;
        Application.Current.Shutdown();
    }

    /// <summary>v1.0.7 S12：窗口尺寸按当前显示工作区收敛，避免高 DPI 下底部按钮落到屏幕外。</summary>
    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        var area = System.Windows.SystemParameters.WorkArea;
        double scale;
        try { scale = VisualTreeHelper.GetDpi(this).DpiScaleX; }
        catch { scale = 1; }
        if (scale <= 0) scale = 1;
        double maxW = area.Width / scale - 24, maxH = area.Height / scale - 24;
        if (Width > maxW) Width = Math.Max(MinWidth, maxW);
        if (Height > maxH) Height = Math.Max(MinHeight, maxH);
    }

    // ═══ 构建 ═══

    private void BuildAll()
    {
        BuildPresetCards();
        BuildColorRows();
        BuildAppearanceSizeRows();
        BuildModeCards();
        BuildBehaviorRows();
        BuildBehaviorToggles();
        BuildAnchorGrid();
        BuildLayoutRows();
        BuildMapLayout();
        BuildExcludedKeyPicker();
        BuildListsFromDraft();

        VersionText.Text = "键显 KeyDisplay v" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");
        ConfigPathText.Text = "配置文件：" + _store.FilePath;
    }

    private void BuildPresetCards()
    {
        foreach (var p in StylePresets.All)
        {
            // v1.0.7 S01：用 Button 承载卡片——原生可 Tab、Enter/Space、UIA 可读名称；
            // 自定义模板只负责视觉，不再用 Border+鼠标事件模拟按钮。
            var card = new Button
            {
                BorderThickness = new Thickness(2),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                Background = Brushes.White,
                Margin = new Thickness(0, 0, 10, 8),
                Padding = new Thickness(8, 7, 8, 7),
                Cursor = Cursors.Hand,
                Tag = p.Id,
                Template = MakePresetCardTemplate(),
            };
            var sp = new StackPanel();
            // 分色预览：与实际徽章渲染一致——修饰键用 ModBg/ModFg，普通键用 NormalBg/NormalFg。
            // 统一底衬会让深色 ModFg（深渊/街机/CRT/终端）落在深底上不可见——DEF-C-007 根因。
            var preview = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var modChip = MakeChip("Ctrl", p.Value.ModBg, p.Value.ModFg, p.Value.BorderColor, p.Value.BorderThickness);
            var plus = new TextBlock { Text = "+", FontSize = 12, Foreground = Brushes.White,
                                       VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6,0,6,0) };
            var keyChip = MakeChip("K", p.Value.NormalBg, p.Value.NormalFg, p.Value.BorderColor, p.Value.BorderThickness);
            preview.Children.Add(modChip); preview.Children.Add(plus); preview.Children.Add(keyChip);
            var desk = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Background = new LinearGradientBrush(
                    Color.FromRgb(0x6B, 0x74, 0x80), Color.FromRgb(0x35, 0x3B, 0x44), 45),
            };
            desk.Child = preview;
            sp.Children.Add(desk);
            sp.Children.Add(new TextBlock { Text = p.DisplayName, Margin = new Thickness(2, 5, 0, 0), FontSize = 14, FontWeight = FontWeights.SemiBold });
            // v1.0.7 S14：勾选标记提供非颜色选中线索（色觉障碍用户可辨）。
            var grid = new Grid();
            grid.Children.Add(sp);
            var check = new TextBlock
            {
                Text = "✓", FontSize = 15, FontWeight = FontWeights.Bold,
                Foreground = (Brush)FindResource("FocusBrush"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 4, 0),
                Visibility = Visibility.Collapsed,
            };
            grid.Children.Add(check);
            card.Content = grid;
            string id = p.Id;
            card.FocusVisualStyle = (Style)FindResource("KeyboardFocusVisual");
            System.Windows.Automation.AutomationProperties.SetName(card, "应用预设：" + p.DisplayName);
            card.Click += (_, _) => ApplyPreset(id);
            card.MouseEnter += (_, _) => { _hoverPreset = id; ApplyPresetVisualState(id); };
            card.MouseLeave += (_, _) => { _hoverPreset = null; ApplyPresetVisualState(id); };
            _presetCards[p.Id] = card;
            _presetChecks[p.Id] = check;
            // 4 列布局：每行末列（索引 3/7/11）去掉右边距，避免末列挤压
            if ((PresetStrip.Children.Count + 1) % 4 == 0) card.Margin = new Thickness(0);
            PresetStrip.Children.Add(card);
        }
    }

    /// <summary>预设卡模板：保留视觉的同时让 Button 的 Background/BorderBrush 触发器生效。</summary>
    private static ControlTemplate MakePresetCardTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border)) { Name = "bd" };
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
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

    /// <summary>预设卡片用的单个键帽预览：背景/前景/边框完全按预设值渲染，确保任意配色可见。</summary>
    private static Border MakeChip(string text, string bgHex, string fgHex, string borderHex, double borderThickness)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 4, 8, 4),
            Background = OverlayWindow.ParseBrush(bgHex),
            BorderBrush = OverlayWindow.ParseBrush(borderHex),
            BorderThickness = new Thickness(Math.Max(1, borderThickness)),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = OverlayWindow.ParseBrush(fgHex),
            },
        };
    }

    private void ApplyPreset(string id)
    {
        var src = StylePresets.CloneById(id);
        var a = _draft.Appearance;
        a.PresetId = src.PresetId; a.ModBg = src.ModBg; a.ModFg = src.ModFg;
        a.NormalBg = src.NormalBg; a.NormalFg = src.NormalFg; a.BorderColor = src.BorderColor;
        a.FontSize = src.FontSize; a.FontFamily = src.FontFamily; a.BadgePadding = src.BadgePadding;
        a.BadgeCorner = src.BadgeCorner; a.BorderThickness = src.BorderThickness; a.BadgeGap = src.BadgeGap;
        a.MinBadgeWidth = src.MinBadgeWidth; a.OpacityPercent = src.OpacityPercent;
        _loading = true;
        LoadValues();
        _loading = false;
        LivePreview();
        MarkPresetSelected();
        RefreshDirtyTitle();
        SetStatus("已应用预设：" + StylePresets.All.First(x => x.Id == id).DisplayName + "（细节仍可微调）");
    }

    private void MarkPresetSelected()
    {
        // v1.0.7 S14：完整匹配所有外观字段，避免改了字号仍显示「选中预设」的误判。
        foreach (var p in StylePresets.All)
        {
            var c = StylePresets.CloneById(p.Id);
            var a = _draft.Appearance;
            bool match = c.ModBg == a.ModBg && c.ModFg == a.ModFg && c.NormalBg == a.NormalBg
                         && c.NormalFg == a.NormalFg && c.BorderColor == a.BorderColor
                         && c.FontSize == a.FontSize && c.FontFamily == a.FontFamily
                         && c.BadgePadding == a.BadgePadding && c.BadgeCorner == a.BadgeCorner
                         && c.BorderThickness == a.BorderThickness && c.BadgeGap == a.BadgeGap
                         && c.MinBadgeWidth == a.MinBadgeWidth && c.OpacityPercent == a.OpacityPercent;
            _presetChecks[p.Id].Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            ApplyPresetVisualState(p.Id);
        }
    }

    /// <summary>v1.0.7 S21：选中/悬停给出不同视觉反馈，卡片可点性不再只靠手型光标。</summary>
    private void ApplyPresetVisualState(string id)
    {
        var card = _presetCards[id];
        bool selected = _presetChecks[id].Visibility == Visibility.Visible;
        bool hover = _hoverPreset == id;
        card.BorderBrush = selected ? (Brush)FindResource("AccentBrush")
            : hover ? (Brush)FindResource("FocusBrush") : (Brush)FindResource("CardBorderBrush");
        card.BorderThickness = new Thickness(selected ? 2 : 1);
        card.Background = hover && !selected
            ? new SolidColorBrush(Color.FromRgb(0xF6, 0xF8, 0xFB)) : Brushes.White;
    }

    private void BuildColorRows()
    {
        AddColorRow("修饰键底色", () => _draft.Appearance.ModBg, v => _draft.Appearance.ModBg = v);
        AddColorRow("修饰键文字", () => _draft.Appearance.ModFg, v => _draft.Appearance.ModFg = v);
        AddColorRow("常规键底色", () => _draft.Appearance.NormalBg, v => _draft.Appearance.NormalBg = v);
        AddColorRow("常规键文字", () => _draft.Appearance.NormalFg, v => _draft.Appearance.NormalFg = v);
        AddColorRow("边框色", () => _draft.Appearance.BorderColor, v => _draft.Appearance.BorderColor = v);
    }

    private void AddColorRow(string label, Func<string> get, Action<string> set)
    {
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        var txt = new TextBlock { Text = label, Style = (Style)FindResource("SettingLabel") };
        Grid.SetColumn(txt, 0);
        var box = new TextBox { Text = get(), VerticalAlignment = VerticalAlignment.Center, MaxLength = 9,
                                ToolTip = "支持 #RRGGBB 或 #AARRGGBB" };
        Grid.SetColumn(box, 1);

        // 色块即入口：单击打开该行专属色盘，选色即应用；色码框保留为高级选项。
        var face = new Border
        {
            Width = 44, Height = 24, CornerRadius = new CornerRadius(6),
            Background = OverlayWindow.ParseBrush(get()),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
        };
        var swatch = new Button
        {
            Content = face, Width = 54, Height = 32, Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "点击打开色盘选色",
        };
        Grid.SetColumn(swatch, 2);

        var picker = BuildColorPicker(label, get, hex =>
        {
            box.Text = hex;
            face.Background = OverlayWindow.ParseBrush(hex);
            set(hex);
            LivePreview();
            SetStatus(label + " 已改为 " + hex + "（未保存；点保存写入配置）");
        });
        var popup = new Popup
        {
            Placement = PlacementMode.Bottom, PlacementTarget = swatch,
            StaysOpen = false, AllowsTransparency = true, Child = picker,
        };
        swatch.Click += (_, _) =>
        {
            popup.IsOpen = true;
            picker.Focus(); // v1.0.7 S16：打开色盘后焦点进入，Tab/方向键可直接微调
        };

        box.TextChanged += (_, _) =>
        {
            if (IsValidHex(box.Text))
            {
                box.BorderBrush = (Brush)FindResource("CardBorderBrush");
                box.ToolTip = "支持 #RRGGBB 或 #AARRGGBB";
                face.Background = OverlayWindow.ParseBrush(box.Text.Trim());
                set(box.Text.Trim());
                LivePreview();
                RefreshDirtyTitle();
            }
            else
            {
                // v1.0.7 S06：非法色码必须就地报错，不能静默维持旧值。
                box.BorderBrush = Brushes.Firebrick;
                box.ToolTip = "色码无效：请输入 #RRGGBB 或 #AARRGGBB（十六进制）";
                SetStatus("色码无效：" + label + " 未改变，请输入 #RRGGBB 或 #AARRGGBB");
            }
        };
        _refreshers.Add(() =>
        {
            box.Text = get();
            face.Background = OverlayWindow.ParseBrush(get());
        });
        row.Children.Add(txt); row.Children.Add(box); row.Children.Add(swatch);
        ColorRows.Children.Add(row);
    }

    /// <summary>键盘视图独立布局：九宫格锚点 + 边距/缩放滑块；null 表示跟随徽章。</summary>
    private void BuildMapLayout()
    {
        for (int i = 0; i <= 8; i++)
        {
            var anchor = (ScreenAnchor)i;
            var rb = new RadioButton { GroupName = "map-anchor", Tag = anchor, Margin = new Thickness(5) };
            rb.ToolTip = "键盘视图锚点：" + AnchorName(anchor);
            System.Windows.Automation.AutomationProperties.SetName(rb, "键盘视图锚点：" + AnchorName(anchor));
            rb.FocusVisualStyle = (Style)FindResource("KeyboardFocusVisual");
            rb.Template = BuildAnchorRadioTemplate();
            var host = new Border
            {
                Height = 46, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent,
                BorderBrush = (Brush)FindResource("CardBorderBrush"), BorderThickness = new Thickness(1),
            };
            var dot = new Border
            {
                Width = 26, Height = 10, CornerRadius = new CornerRadius(3),
                Background = (Brush)FindResource("AccentBrush"), Margin = new Thickness(5),
                HorizontalAlignment = (HorizontalAlignment)((i % 3) switch { 0 => 0, 1 => 1, _ => 2 }),
                VerticalAlignment = (VerticalAlignment)(i / 3),
            };
            host.Child = dot;
            var check = MakeAnchorCheck();
            var grid = new Grid { Children = { host, check } };
            rb.Content = grid;
            _mapAnchorChecks[anchor] = check;
            rb.Checked += (_, _) =>
            {
                check.Visibility = Visibility.Visible; // v1.0.7：选中态必须可见，不受加载标记影响
                if (_loading) return;
                _draft.Layout.MapAnchor = anchor;
                LivePreview();
                SetStatus("键盘视图锚点已改为「" + AnchorName(anchor) + "」（未保存）");
                RefreshDirtyTitle();
            };
            rb.Unchecked += (_, _) => check.Visibility = Visibility.Collapsed;
            _mapAnchorButtons.Add(rb);
            MapAnchorGrid.Children.Add(rb);
        }
        AddSliderRow(MapLayoutRows, "独立水平边距", 0, 4000,
            () => (int)(_draft.Layout.MapMarginH ?? _draft.Layout.MarginH),
            v => _draft.Layout.MapMarginH = v, v => ((int)v).ToString() + " px");
        AddSliderRow(MapLayoutRows, "独立垂直边距", 0, 4000,
            () => (int)(_draft.Layout.MapMarginV ?? _draft.Layout.MarginV),
            v => _draft.Layout.MapMarginV = v, v => ((int)v).ToString() + " px");
        AddSliderRow(MapLayoutRows, "键盘视图独立缩放", 20, 300,
            () => _draft.Layout.MapScalePercent ?? _draft.Layout.ScalePercent,
            v => _draft.Layout.MapScalePercent = (int)v, v => ((int)v).ToString() + "%");
        AddSliderRow(MapLayoutRows, "键盘视图不透明度（外观项）", 10, 100,
            () => _draft.Layout.MapOpacityPercent ?? _draft.Appearance.OpacityPercent,
            v => _draft.Layout.MapOpacityPercent = (int)v, v => ((int)v).ToString() + "%");
        // 宽度是键盘视图绝对属性，不属于"跟随徽章"继承组，放卡片独立区（不受 IsEnabled 影响）
        AddSliderRow(MapWidthHost, "键盘视图宽度", 20, 100,
            () => _draft.Layout.MapWidthPercent, v => _draft.Layout.MapWidthPercent = (int)v, v => ((int)v).ToString() + "%");
    }

    private void OnMapFollowChanged(object sender, RoutedEventArgs e)
    {
        // XAML 的 IsChecked="True" 在 InitializeComponent 期间触发本事件，
        // 此时 MapAnchorGrid/MapLayoutRows 尚未实例化——空引用守卫不可省。
        if (_loading || MapAnchorGrid is null || MapLayoutRows is null || _draft is null) return;
        bool follow = MapFollowBadge.IsChecked == true;
        MapAnchorGrid.IsEnabled = !follow;
        MapLayoutRows.IsEnabled = !follow;
        MapAnchorGrid.Opacity = follow ? 0.55 : 1; // v1.0.7：禁用态可见，避免「点了没反应」
        MapLayoutRows.Opacity = follow ? 0.55 : 1;
        if (follow)
        {
            _draft.Layout.MapAnchor = null;
            _draft.Layout.MapMarginH = null;
            _draft.Layout.MapMarginV = null;
            _draft.Layout.MapScalePercent = null;
            _draft.Layout.MapOpacityPercent = null;
        }
        else
        {
            _draft.Layout.MapAnchor = _draft.Layout.Anchor;
            _draft.Layout.MapMarginH = _draft.Layout.MarginH;
            _draft.Layout.MapMarginV = _draft.Layout.MarginV;
            _draft.Layout.MapScalePercent = _draft.Layout.ScalePercent;
            _draft.Layout.MapOpacityPercent = _draft.Appearance.OpacityPercent;
            if ((int)_draft.Layout.MapAnchor.Value >= 0 && (int)_draft.Layout.MapAnchor.Value <= 8)
                _mapAnchorButtons[(int)_draft.Layout.MapAnchor.Value].IsChecked = true;
        }
        LivePreview();
    }

    /// <summary>自绘色盘：24 快捷色格 + HSV 二维拾色区 + 色相条 + alpha 条，选色即时回调。</summary>
    private static Border BuildColorPicker(string label, Func<string> get, Action<string> onPick)
    {
        var root = new Border
        {
            Background = Brushes.White, BorderBrush = (Brush)Application.Current.FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Width = 330,
            Focusable = true, FocusVisualStyle = (Style)Application.Current.FindResource("KeyboardFocusVisual"),
        };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label + " · 色盘", FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, 0, 0, 8) });

        // 24 快捷色格
        var grid = new WrapPanel();
        foreach (var (hex, name) in Palette)
        {
            var cell = new Button { Width = 46, Height = 34, Margin = new Thickness(2), ToolTip = name + " " + hex };
            var opaque = OverlayWindow.ParseBrush(hex) as SolidColorBrush;
            var face = new Border
            {
                Width = 38, Height = 26,
                Background = new SolidColorBrush(Color.FromArgb(0xFF, opaque?.Color.R ?? 0, opaque?.Color.G ?? 0, opaque?.Color.B ?? 0)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x74, 0x80)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
            };
            cell.Content = face;
            string captured = hex;
            cell.Click += (_, _) => onPick(captured);
            grid.Children.Add(cell);
        }
        sp.Children.Add(grid);
        sp.Children.Add(new Separator { Margin = new Thickness(0, 10, 0, 8), Background = Brushes.LightGray });

        // 初始色 → HSV
        var cur = OverlayWindow.ParseBrush(get()) as SolidColorBrush;
        byte alpha = cur?.Color.A ?? 0xFF;
        byte r0 = cur?.Color.R ?? 0x1C, g0 = cur?.Color.G ?? 0x1F, b0 = cur?.Color.B ?? 0x29;
        RgbToHsv(r0, g0, b0, out double h, out double s, out double v);
        if (s < 0.01) s = 1.0; // 灰色无饱和度时默认给满，便于拾色

        const int SW = 280, SH = 160, HW = 280, HH = 16, AW = 280, AH = 12;
        var satVal = new Image { Width = SW, Height = SH, Stretch = Stretch.Fill, Cursor = Cursors.Hand };
        satVal.Source = BuildSatValBitmap(SW, SH, h);
        var hueBar = new Image { Width = HW, Height = HH, Stretch = Stretch.Fill, Cursor = Cursors.Hand, Margin = new Thickness(0, 8, 0, 0) };
        hueBar.Source = BuildHueBitmap(HW, HH);
        var alphaBar = new Image { Width = AW, Height = AH, Stretch = Stretch.Fill, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 0) };
        alphaBar.Source = BuildAlphaBitmap(AW, AH, r0, g0, b0);

        // 十字光标
        var cursor = new Border
        {
            Width = 12, Height = 12, CornerRadius = new CornerRadius(6),
            BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Background = Brushes.Transparent, IsHitTestVisible = false,
        };
        var satHost = new Grid { Width = SW, Height = SH, Focusable = true,
                                 FocusVisualStyle = (Style)Application.Current.FindResource("KeyboardFocusVisual") };
        System.Windows.Automation.AutomationProperties.SetName(satHost, label + " 色盘：左右键调饱和度，上下键调明度");
        satHost.Children.Add(satVal);
        satHost.Children.Add(cursor);
        Canvas.SetLeft(cursor, s * SW - 6);
        Canvas.SetTop(cursor, (1 - v) * SH - 6);
        cursor.HorizontalAlignment = HorizontalAlignment.Left;
        cursor.VerticalAlignment = VerticalAlignment.Top;
        cursor.Margin = new Thickness(s * SW - 6, (1 - v) * SH - 6, 0, 0);

        // 性能优化 1.0.5：S/V 拖动（最高频）只移动光标，不重绘任何位图。
        // 旧实现每次 MouseMove 重绘 280×160 = 4.5 万次 HSV 转换 + 179KB，60Hz≈10MB/s。
        void Emit(bool redrawSatVal = false)
        {
            HsvToRgb(h, s, v, out byte rr, out byte gg, out byte bb);
            onPick("#" + alpha.ToString("X2") + rr.ToString("X2") + gg.ToString("X2") + bb.ToString("X2"));
            if (redrawSatVal) satVal.Source = BuildSatValBitmap(SW, SH, h);
            alphaBar.Source = BuildAlphaBitmap(AW, AH, rr, gg, bb);
            cursor.Margin = new Thickness(s * SW - 6, (1 - v) * SH - 6, 0, 0);
        }

        bool dragging = false;
        void PickSatVal(object sender, MouseEventArgs e)
        {
            var pt = e.GetPosition(satHost);
            s = Math.Clamp(pt.X / SW, 0, 1);
            v = Math.Clamp(1 - pt.Y / SH, 0, 1);
            Emit();
        }
        satHost.MouseDown += (_, e) => { dragging = true; satHost.CaptureMouse(); PickSatVal(satHost, e); };
        satHost.MouseMove += (_, e) => { if (dragging) PickSatVal(satHost, e); };
        satHost.MouseUp += (_, _) => { dragging = false; satHost.ReleaseMouseCapture(); };
        // v1.0.7 S16：色盘二维区支持方向键连续微调（PageUp/Down 大步长）。
        satHost.KeyDown += (_, e) =>
        {
            double step = e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.02;
            switch (e.Key)
            {
                case Key.Left: s = Math.Clamp(s - step, 0, 1); break;
                case Key.Right: s = Math.Clamp(s + step, 0, 1); break;
                case Key.Up: v = Math.Clamp(v + step, 0, 1); break;
                case Key.Down: v = Math.Clamp(v - step, 0, 1); break;
                default: return;
            }
            Emit(); e.Handled = true;
        };

        bool hueDrag = false;
        void PickHue(object sender, MouseEventArgs e)
        {
            double nh = Math.Clamp(e.GetPosition(hueBar).X / HW, 0, 1) * 360;
            if (Math.Abs(nh - h) < 0.5) return; // 亚像素抖动不重绘
            h = nh;
            Emit(redrawSatVal: true);
        }
        hueBar.Focusable = true;
        hueBar.FocusVisualStyle = (Style)Application.Current.FindResource("KeyboardFocusVisual");
        System.Windows.Automation.AutomationProperties.SetName(hueBar, label + " 色相：左右键调整");
        hueBar.MouseDown += (_, e) => { hueDrag = true; hueBar.CaptureMouse(); PickHue(hueBar, e); };
        hueBar.MouseMove += (_, e) => { if (hueDrag) PickHue(hueBar, e); };
        hueBar.MouseUp += (_, _) => { hueDrag = false; hueBar.ReleaseMouseCapture(); };
        hueBar.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right)) return;
            h = (h + (e.Key == Key.Right ? 5 : 355)) % 360;
            Emit(redrawSatVal: true); e.Handled = true;
        };

        bool alphaDrag = false;
        void PickAlpha(object sender, MouseEventArgs e)
        {
            alpha = (byte)Math.Clamp(e.GetPosition(alphaBar).X / AW * 255, 0, 255);
            Emit();
        }
        alphaBar.Focusable = true;
        alphaBar.FocusVisualStyle = (Style)Application.Current.FindResource("KeyboardFocusVisual");
        System.Windows.Automation.AutomationProperties.SetName(alphaBar, label + " 透明度：左右键调整");
        alphaBar.MouseDown += (_, e) => { alphaDrag = true; alphaBar.CaptureMouse(); PickAlpha(alphaBar, e); };
        alphaBar.MouseMove += (_, e) => { if (alphaDrag) PickAlpha(alphaBar, e); };
        alphaBar.MouseUp += (_, _) => { alphaDrag = false; alphaBar.ReleaseMouseCapture(); };
        alphaBar.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right)) return;
            alpha = (byte)Math.Clamp(alpha + (e.Key == Key.Right ? 8 : -8), 0, 255);
            Emit(); e.Handled = true;
        };

        sp.Children.Add(satHost);
        sp.Children.Add(hueBar);
        sp.Children.Add(alphaBar);
        root.Child = sp;
        return root;
    }

    private static WriteableBitmap BuildSatValBitmap(int w, int h, double hue)
    {
        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        int stride = w * 4;
        byte[] buf = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            double v = 1 - y / (double)(h - 1);
            for (int x = 0; x < w; x++)
            {
                double ss = x / (double)(w - 1);
                HsvToRgb(hue, ss, v, out byte r, out byte g, out byte b);
                int o = y * stride + x * 4;
                buf[o] = b; buf[o + 1] = g; buf[o + 2] = r; buf[o + 3] = 255;
            }
        }
        bmp.WritePixels(new Int32Rect(0, 0, w, h), buf, stride, 0);
        bmp.Freeze();
        return bmp;
    }

    private static WriteableBitmap BuildHueBitmap(int w, int h)
    {
        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        int stride = w * 4;
        byte[] buf = new byte[stride * h];
        for (int x = 0; x < w; x++)
        {
            HsvToRgb(x / (double)(w - 1) * 360, 1, 1, out byte r, out byte g, out byte b);
            for (int y = 0; y < h; y++)
            {
                int o = y * stride + x * 4;
                buf[o] = b; buf[o + 1] = g; buf[o + 2] = r; buf[o + 3] = 255;
            }
        }
        bmp.WritePixels(new Int32Rect(0, 0, w, h), buf, stride, 0);
        bmp.Freeze();
        return bmp;
    }

    private static WriteableBitmap BuildAlphaBitmap(int w, int h, byte r, byte g, byte b)
    {
        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        int stride = w * 4;
        byte[] buf = new byte[stride * h];
        for (int x = 0; x < w; x++)
        {
            byte a = (byte)(x / (double)(w - 1) * 255);
            for (int y = 0; y < h; y++)
            {
                int o = y * stride + x * 4;
                buf[o] = b; buf[o + 1] = g; buf[o + 2] = r; buf[o + 3] = a;
            }
        }
        bmp.WritePixels(new Int32Rect(0, 0, w, h), buf, stride, 0);
        bmp.Freeze();
        return bmp;
    }

    private static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
    {
        h = ((h % 360) + 360) % 360 / 60;
        int i = (int)Math.Floor(h);
        double f = h - i, p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
        (double R, double G, double B) = i switch
        {
            0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t),
            3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q),
        };
        r = (byte)Math.Round(R * 255); g = (byte)Math.Round(G * 255); b = (byte)Math.Round(B * 255);
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        double rr = r / 255.0, gg = g / 255.0, bb = b / 255.0;
        double max = Math.Max(rr, Math.Max(gg, bb)), min = Math.Min(rr, Math.Min(gg, bb)), d = max - min;
        v = max;
        s = max <= 0 ? 0 : d / max;
        if (d <= 0) { h = 0; return; }
        h = max == rr ? (gg - bb) / d * 60 : max == gg ? (bb - rr) / d * 60 + 120 : (rr - gg) / d * 60 + 240;
        if (h < 0) h += 360;
    }

    private static bool IsValidHex(string? s)
    {
        s = s?.Trim() ?? "";
        if (s.Length is not (7 or 9) || s[0] != '#') return false;
        for (int i = 1; i < s.Length; i++)
            if (!Uri.IsHexDigit(s[i])) return false;
        return true;
    }

    private void BuildAppearanceSizeRows()
    {
        // v1.0.7 S13：范围与 AppSettings.ClampValues 的合法域逐项对齐，避免显示值与真实值偏离。
        AddSliderRow(AppearanceSizeRows, "字号", 12, 96, () => _draft.Appearance.FontSize, v => _draft.Appearance.FontSize = v, v => ((int)v).ToString() + " px");
        AddSliderRow(AppearanceSizeRows, "键帽内边距", 0, 40, () => _draft.Appearance.BadgePadding, v => _draft.Appearance.BadgePadding = v, v => ((int)v).ToString() + " px");
        AddSliderRow(AppearanceSizeRows, "圆角", 0, 40, () => _draft.Appearance.BadgeCorner, v => _draft.Appearance.BadgeCorner = v, v => ((int)v).ToString() + " px");
        AddSliderRow(AppearanceSizeRows, "边框粗细", 0, 8, () => _draft.Appearance.BorderThickness, v => _draft.Appearance.BorderThickness = v, v => v.ToString("0.#") + " px");
        AddSliderRow(AppearanceSizeRows, "键帽间距", 0, 40, () => _draft.Appearance.BadgeGap, v => _draft.Appearance.BadgeGap = v, v => ((int)v).ToString() + " px");
        AddSliderRow(AppearanceSizeRows, "徽章不透明度", 10, 100, () => _draft.Appearance.OpacityPercent, v => _draft.Appearance.OpacityPercent = (int)v, v => ((int)v).ToString() + "%");

        var fontRow = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        fontRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        fontRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = new TextBlock { Text = "字体", Style = (Style)FindResource("SettingLabel") };
        var fontBox = new ComboBox();
        foreach (var f in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "黑体", "楷体", "Consolas", "Segoe UI" })
            fontBox.Items.Add(f);
        fontBox.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            _draft.Appearance.FontFamily = fontBox.SelectedItem as string ?? "Microsoft YaHei UI";
            LivePreview();
        };
        _refreshers.Add(() => fontBox.SelectedItem = _draft.Appearance.FontFamily);
        Grid.SetColumn(fontBox, 1);
        fontRow.Children.Add(label); fontRow.Children.Add(fontBox);
        AppearanceSizeRows.Children.Add(fontRow);
    }

    private void BuildModeCards()
    {
        AddModeCard("徽章流", "键帽逐个成帽，历史淡出", OverlayMode.Badges);
        AddModeCard("键盘视图", "整屏键盘高亮按键", OverlayMode.KeyboardMap);
        AddModeCard("两者同开", "键帽在上，键盘视图在下", OverlayMode.Both);
        return;

        void AddModeCard(string title, string desc, OverlayMode mode)
        {
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 16 });
            head.Children.Add(new TextBlock { Text = desc, Style = (Style)FindResource("HintText"), FontSize = 13, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });

            var rb = new RadioButton
            {
                GroupName = "mode",
                Tag = mode,
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand,
                Content = head,
                Template = MakeCardTemplate(),
            };
            rb.FocusVisualStyle = (Style)FindResource("KeyboardFocusVisual");
            System.Windows.Automation.AutomationProperties.SetName(rb, "显示模式：" + title);
            rb.Checked += (_, _) =>
            {
                if (_loading) return;
                _draft.Behavior.Mode = mode;
                LivePreview();
            };
            _refreshers.Add(() => rb.IsChecked = _draft.Behavior.Mode == mode);
            ModeStrip.Children.Add(rb);
        }

        ControlTemplate MakeCardTemplate()
        {
            var t = new ControlTemplate(typeof(RadioButton));
            var border = new FrameworkElementFactory(typeof(Border)) { Name = "bd" };
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            border.SetValue(Border.BackgroundProperty, Brushes.White);
            border.SetValue(Border.BorderBrushProperty, FindResource("CardBorderBrush"));
            border.SetValue(Border.PaddingProperty, new Thickness(12, 10, 12, 10));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            border.AppendChild(presenter);
            var checkedTrigger = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, FindResource("AccentBrush")) { TargetName = "bd" });
            checkedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, FindResource("AccentSoftBrush")) { TargetName = "bd" });
            t.Triggers.Add(checkedTrigger);
            var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, FindResource("FocusBrush")) { TargetName = "bd" });
            focused.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(3)) { TargetName = "bd" });
            t.Triggers.Add(focused);
            t.VisualTree = border;
            return t;
        }
    }

    private void BuildBehaviorRows()
    {
        AddSliderRow(BehaviorRows, "停留时长", 3, 150, () => _draft.Behavior.HoldMs / 100.0, v => _draft.Behavior.HoldMs = (int)Math.Round(v * 100), v => (v * 0.1).ToString("0.#") + " s");
        // v1.0.7 S10：显示值必须与写入值一致（旧实现 (int)3.5*100=300ms，实际 350ms）。
        AddSliderRow(BehaviorRows, "淡出时长", 1, 20, () => _draft.Behavior.FadeMs / 100.0, v => _draft.Behavior.FadeMs = (int)Math.Round(v * 100), v => Math.Round(v * 100).ToString("0") + " ms");
        AddSliderRow(BehaviorRows, "历史条数", 1, 20, () => _draft.Behavior.HistoryCount, v => _draft.Behavior.HistoryCount = (int)v, v => ((int)v).ToString());
    }

    private void BuildBehaviorToggles()
    {
        AddToggle(BehaviorToggles, "徽章跟随光标", () => _draft.Behavior.FollowCursor, v => _draft.Behavior.FollowCursor = v);
        AddToggle(BehaviorToggles, "修饰键单按也显示（如只按 Ctrl/Alt）", () => _draft.Behavior.ShowModifierTap, v => _draft.Behavior.ShowModifierTap = v);
        AddToggle(BehaviorToggles, "长按重复出徽章", () => _draft.Behavior.ShowKeyRepeat, v => _draft.Behavior.ShowKeyRepeat = v);
        AddToggle(BehaviorToggles, "鼠标点击徽章", () => _draft.Behavior.ShowMouseClicks, v => _draft.Behavior.ShowMouseClicks = v);
        AddToggle(BehaviorToggles, "点击涟漪（光标处的圈）", () => _draft.Behavior.ShowClickRipple, v => _draft.Behavior.ShowClickRipple = v);
        // v1.0.9：滚轮徽章与滚轮动画分开，可只开动画不显示「滚轮↑/↓」标签
        AddToggle(BehaviorToggles, "滚轮徽章（滚轮↑/↓ 标签）", () => _draft.Behavior.ShowMouseWheel, v => _draft.Behavior.ShowMouseWheel = v);
        AddToggle(BehaviorToggles, "滚轮动画（光标旁方向箭头）", () => _draft.Behavior.ShowWheelAnimation, v => _draft.Behavior.ShowWheelAnimation = v);
        AddToggle(BehaviorToggles, "拖拽徽章", () => _draft.Behavior.ShowMouseDrag, v => _draft.Behavior.ShowMouseDrag = v);
    }

    private void BuildAnchorGrid()
    {
        for (int i = 0; i <= 8; i++)
        {
            var anchor = (ScreenAnchor)i;
            var rb = new RadioButton { GroupName = "anchor", Tag = anchor, Margin = new Thickness(5) };
            rb.ToolTip = "徽章锚点：" + AnchorName(anchor);
            System.Windows.Automation.AutomationProperties.SetName(rb, "徽章锚点：" + AnchorName(anchor));
            rb.FocusVisualStyle = (Style)FindResource("KeyboardFocusVisual");
            var host = new Border
            {
                Height = 66,
                CornerRadius = new CornerRadius(8),
                Background = Brushes.Transparent, // 透明以透出模板选中态 AccentSoftBrush
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
            };
            var dot = new Border
            {
                Width = 30, Height = 12,
                CornerRadius = new CornerRadius(3),
                Background = (Brush)FindResource("AccentBrush"),
                Margin = new Thickness(6),
                HorizontalAlignment = (HorizontalAlignment)((i % 3) switch { 0 => 0, 1 => 1, _ => 2 }),
                VerticalAlignment = (VerticalAlignment)(i / 3),
            };
            host.Child = dot;
            var check = MakeAnchorCheck();
            var grid = new Grid();
            grid.Children.Add(host);
            grid.Children.Add(check);
            rb.Content = grid;
            rb.Template = CompactRadioTemplate();
            _anchorChecks[anchor] = check;
            rb.Checked += (_, _) =>
            {
                check.Visibility = Visibility.Visible; // v1.0.7：选中态即时可见
                if (_loading) return;
                _draft.Layout.Anchor = anchor;
                LivePreview();
                SetStatus("徽章锚点已改为「" + AnchorName(anchor) + "」（未保存）");
                RefreshDirtyTitle();
            };
            rb.Unchecked += (_, _) => check.Visibility = Visibility.Collapsed;
            _anchorButtons.Add(rb);
            AnchorGrid.Children.Add(rb);
        }
        static ControlTemplate CompactRadioTemplate() => BuildAnchorRadioTemplate();
    }

    /// <summary>九宫格锚点按钮模板：选中时强调色底 + 加粗边框，鼠标悬停浅灰底。</summary>
    private static ControlTemplate BuildAnchorRadioTemplate()
    {
        var t = new ControlTemplate(typeof(RadioButton));
        var border = new FrameworkElementFactory(typeof(Border)) { Name = "bd" };
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        border.SetValue(Border.BackgroundProperty, Brushes.White);
        border.SetValue(Border.BorderBrushProperty, Application.Current.FindResource("CardBorderBrush"));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty,
            new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA))) { TargetName = "bd" });
        t.Triggers.Add(hover);

        var checkedOn = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        checkedOn.Setters.Add(new Setter(Border.BackgroundProperty, Application.Current.FindResource("AccentSoftBrush")) { TargetName = "bd" });
        checkedOn.Setters.Add(new Setter(Border.BorderBrushProperty, Application.Current.FindResource("AccentBrush")) { TargetName = "bd" });
        checkedOn.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(3)) { TargetName = "bd" });
        t.Triggers.Add(checkedOn);

        var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focused.Setters.Add(new Setter(Border.BorderBrushProperty, Application.Current.FindResource("FocusBrush")) { TargetName = "bd" });
        focused.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(3)) { TargetName = "bd" });
        t.Triggers.Add(focused);

        t.VisualTree = border;
        return t;
    }

    /// <summary>v1.0.7：九宫格选中态除底色外再加勾选符号，颜色不是唯一线索。</summary>
    private TextBlock MakeAnchorCheck() => new()
    {
        Text = "✓", FontSize = 15, FontWeight = FontWeights.Bold,
        Foreground = (Brush)FindResource("FocusBrush"),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 0, 4, 0),
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
    };

    private static string AnchorName(ScreenAnchor anchor) => anchor switch
    {
        ScreenAnchor.TopLeft => "左上", ScreenAnchor.TopCenter => "上中", ScreenAnchor.TopRight => "右上",
        ScreenAnchor.LeftCenter => "左中", ScreenAnchor.Center => "居中", ScreenAnchor.RightCenter => "右中",
        ScreenAnchor.BottomLeft => "左下", ScreenAnchor.BottomCenter => "下中", ScreenAnchor.BottomRight => "右下",
        _ => anchor.ToString(),
    };

    private void BuildLayoutRows()
    {
        // 显示器
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var monitor = new ComboBox();
        int i = 0;
        foreach (var m in MonitorService.Enumerate())
        {
            monitor.Items.Add($"显示器 {i + 1}（{m.Width}×{m.Height}{(m.IsPrimary ? " · 主屏" : "")}）");
            i++;
        }
        if (monitor.Items.Count > 0) monitor.SelectedIndex = 0;
        monitor.SelectionChanged += (_, _) =>
        {
            if (!_loading && monitor.SelectedIndex >= 0)
            {
                _draft.Layout.MonitorIndex = monitor.SelectedIndex;
                LivePreview();
            }
        };
        _refreshers.Add(() => monitor.SelectedIndex = Math.Min(Math.Max(0, _draft.Layout.MonitorIndex), Math.Max(0, monitor.Items.Count - 1)));
        var label = new TextBlock { Text = "所在显示器", Style = (Style)FindResource("SettingLabel") };
        Grid.SetColumn(monitor, 1);
        row.Children.Add(label); row.Children.Add(monitor);
        LayoutRows.Children.Add(row);

        AddSliderRow(LayoutRows, "水平边距", 0, 4000, () => (int)_draft.Layout.MarginH, v => _draft.Layout.MarginH = v, v => ((int)v).ToString() + " px");
        AddSliderRow(LayoutRows, "垂直边距", 0, 4000, () => (int)_draft.Layout.MarginV, v => _draft.Layout.MarginV = v, v => ((int)v).ToString() + " px");
        AddSliderRow(LayoutRows, "徽章缩放", 40, 300, () => _draft.Layout.ScalePercent, v => _draft.Layout.ScalePercent = (int)v, v => ((int)v).ToString() + "%");
    }

    /// <summary>排除键下拉候选：一次构建，选项 Tag 存物理 vk。</summary>
    private void BuildExcludedKeyPicker()
    {
        ExcludedKeyPicker.Items.Clear();
        foreach (int vk in PunctuationKeyMap.AllConvertibleVks)
        {
            ExcludedKeyPicker.Items.Add(new ComboBoxItem
            {
                Content = PunctuationKeyMap.GetKeyLabel(vk),
                Tag = vk,
            });
        }
        if (ExcludedKeyPicker.Items.Count > 0) ExcludedKeyPicker.SelectedIndex = 0;
    }

    private void BuildListsFromDraft()
    {
        IgnoreList.Items.Clear();
        AppList.Items.Clear();
        TypingAppList.Items.Clear();
        ExcludedKeyList.Items.Clear();
        foreach (var s in _draft.Filter.IgnoreCombos) IgnoreList.Items.Add(s);
        foreach (var s in _draft.Filter.ExcludeApps) AppList.Items.Add(s);
        foreach (var s in _draft.Typing.ExcludeApps) TypingAppList.Items.Add(s);
        foreach (int vk in _draft.Typing.ExcludedKeys)
            ExcludedKeyList.Items.Add(new ListBoxItem { Content = PunctuationKeyMap.GetKeyLabel(vk), Tag = vk });
        UpdateListEmptyHints();
    }

    /// <summary>列表空态提示：空列表显示引导文字，非空时隐藏。</summary>
    private void UpdateListEmptyHints()
    {
        IgnoreEmptyHint.Visibility = IgnoreList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AppEmptyHint.Visibility = AppList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TypingAppEmptyHint.Visibility = TypingAppList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ExcludedKeyEmptyHint.Visibility = ExcludedKeyList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── 行工厂 ──

    private void AddSliderRow(StackPanel host, string label, double min, double max,
        Func<double> get, Action<double> set, Func<double, string> fmt)
    {
        var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

        var txt = new TextBlock { Text = label, Style = (Style)FindResource("SettingLabel") };
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = 1,
                                  LargeChange = Math.Max(5, (max - min) / 20), VerticalAlignment = VerticalAlignment.Center,
                                  FocusVisualStyle = (Style)FindResource("KeyboardFocusVisual") };
        var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), MinWidth = 54, Foreground = (Brush)FindResource("InkSecondaryBrush") };
        slider.ValueChanged += (_, _) =>
        {
            value.Text = fmt(slider.Value);
            if (_loading) return;
            set(slider.Value);
            LivePreview();
        };
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(txt); row.Children.Add(slider); row.Children.Add(value);
        _refreshers.Add(() =>
        {
            // v1.0.7：恢复进入时的加载标记，不能无条件置 false——
            // 旧实现让 LoadValues 后续 refresher/开关事件在 _loading=false 下触发，打开设置窗就改草稿。
            bool wasLoading = _loading;
            _loading = true;
            try
            {
                slider.Value = Math.Clamp(get(), min, max);
                value.Text = fmt(slider.Value);
            }
            finally { _loading = wasLoading; }
        });
        host.Children.Add(row);
    }

    private void AddToggle(StackPanel host, string label, Func<bool> get, Action<bool> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        // v1.0.7 S17：与 XAML 中的开关统一为「左标签 + 右开关」。
        var labelBlock = new TextBlock { Text = label, Style = (Style)FindResource("SettingLabel"), MinWidth = 150 };
        var toggle = new ToggleButton { Style = (Style)FindResource("SwitchToggle"), VerticalAlignment = VerticalAlignment.Center };
        toggle.Checked += (_, _) => { if (!_loading) { set(true); LivePreview(); SetStatus(label + " 已开启（未保存）"); RefreshDirtyTitle(); } };
        toggle.Unchecked += (_, _) => { if (!_loading) { set(false); LivePreview(); SetStatus(label + " 已关闭（未保存）"); RefreshDirtyTitle(); } };
        _refreshers.Add(() => toggle.IsChecked = get());
        row.Children.Add(labelBlock);
        row.Children.Add(toggle);
        host.Children.Add(row);
    }

    // ═══ 载入 / 预览 / 保存 ═══

    private void LoadValues()
    {
        // 加载期间屏蔽全部控件事件：IsChecked= 赋值会触发 Checked/Unchecked，
        // 其中 OnMapFollowChanged 在 follow=true 时会清空独立布局字段——
        // 这正是「每次打开设置窗，键盘布局被重置」的根因。
        _loading = true;
        try
        {
        // 简单控件
        PolicyShortcut.IsChecked = _draft.Filter.Policy == DisplayPolicy.ShortcutsOnly;
        PolicyAll.IsChecked = _draft.Filter.Policy == DisplayPolicy.AllKeys;
        PauseFullscreen.IsChecked = _draft.Filter.PauseOnFullscreen;
        MapFullLayoutBox.IsChecked = _draft.Behavior.MapFullLayout;
        AutoStartBox.IsChecked = _draft.Integration.AutoStart;
        SilentBox.IsChecked = _draft.Integration.SilentStart;
        ForceEnglishPunctuationBox.IsChecked = _draft.Typing.ForceEnglishPunctuation;
        SkipDuringImeCompositionBox.IsChecked = _draft.Typing.SkipDuringImeComposition;
        HotkeyBox.Text = _draft.Integration.PauseHotkey;
        if ((int)_draft.Layout.Anchor is >= 0 and <= 8)
            _anchorButtons[(int)_draft.Layout.Anchor].IsChecked = true;
        bool follow = _draft.Layout.MapAnchor is null && _draft.Layout.MapMarginH is null
                      && _draft.Layout.MapMarginV is null && _draft.Layout.MapScalePercent is null
                      && _draft.Layout.MapOpacityPercent is null;
        MapFollowBadge.IsChecked = follow;
        MapAnchorGrid.IsEnabled = !follow;
        MapLayoutRows.IsEnabled = !follow;
        MapAnchorGrid.Opacity = follow ? 0.55 : 1;
        MapLayoutRows.Opacity = follow ? 0.55 : 1;
        int mapAnchor = (int)(_draft.Layout.MapAnchor ?? _draft.Layout.Anchor);
        if (mapAnchor >= 0 && mapAnchor <= 8) _mapAnchorButtons[mapAnchor].IsChecked = true;
        foreach (var r in _refreshers) r();
        MarkPresetSelected();
        UpdateHeaderPreview();
        UpdateHotkeyHint();
        }
        finally { _loading = false; }
    }

    private void UpdateHeaderPreview()
    {
        // v1.0.6 修复：旧实现整卡单底+混排文字，纸白等「ModFg 与 NormalBg 同亮」的预设会白字白底隐形。
        // 现与覆盖层真实徽章同构：修饰键/常规键各自独立键帽（各自的底色+文字色），分隔符落在卡底中灰上。
        var a = _draft.Appearance;
        var host = PreviewBadgeHost;
        host.Children.Clear();
        host.Children.Add(MakeHeaderChip("Ctrl", a.ModBg, a.ModFg, a));
        host.Children.Add(MakeHeaderSep(a));
        host.Children.Add(MakeHeaderChip("Alt", a.ModBg, a.ModFg, a));
        host.Children.Add(MakeHeaderSep(a));
        host.Children.Add(MakeHeaderChip("K", a.NormalBg, a.NormalFg, a));
    }

    private Border MakeHeaderChip(string text, string bgHex, string fgHex, AppearanceSettings a) => new()
    {
        CornerRadius = new CornerRadius(a.BadgeCorner),
        Padding = new Thickness(10, 4, 10, 5),
        Background = OverlayWindow.ParseBrush(bgHex),
        BorderBrush = OverlayWindow.ParseBrush(a.BorderColor),
        BorderThickness = new Thickness(Math.Max(1, a.BorderThickness)),
        Child = new TextBlock
        {
            Text = text,
            FontSize = Math.Max(14, a.FontSize * 0.7),
            FontFamily = OverlayWindow.SafeFont(a.FontFamily),
            FontWeight = FontWeights.SemiBold,
            Foreground = OverlayWindow.ParseBrush(fgHex),
        },
    };

    private static TextBlock MakeHeaderSep(AppearanceSettings a) => new()
    {
        Text = " + ",
        FontSize = Math.Max(12, a.FontSize * 0.55),
        Foreground = OverlayWindow.ParseBrush(a.NormalFg, 0xCC),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(1, 0, 1, 0),
    };

    private void UpdateHotkeyHint() =>
        HotkeyHint.Text = _draft.Integration.PauseHotkey + " 暂停/恢复";

    private void LivePreview()
    {
        var snap = _draft.Clone();
        snap.ClampValues();
        _c.UpdateSettings(snap);
        UpdateHeaderPreview();
        MarkPresetSelected();
    }

    private void CollectDraftFromSimple()
    {
        _draft.Filter.Policy = PolicyAll.IsChecked == true ? DisplayPolicy.AllKeys : DisplayPolicy.ShortcutsOnly;
        _draft.Filter.PauseOnFullscreen = PauseFullscreen.IsChecked == true;
        _draft.Behavior.MapFullLayout = MapFullLayoutBox.IsChecked == true;
        _draft.Integration.AutoStart = AutoStartBox.IsChecked == true;
        _draft.Integration.SilentStart = SilentBox.IsChecked == true;
        _draft.Integration.PauseHotkey = string.IsNullOrWhiteSpace(HotkeyBox.Text) ? _draft.Integration.PauseHotkey : HotkeyBox.Text.Trim();
        _draft.Filter.IgnoreCombos = IgnoreList.Items.Cast<object>().Select(o => o.ToString()!).ToList();
        _draft.Filter.ExcludeApps = AppList.Items.Cast<object>().Select(o => o.ToString()!).ToList();
        _draft.Typing.ForceEnglishPunctuation = ForceEnglishPunctuationBox.IsChecked == true;
        _draft.Typing.SkipDuringImeComposition = SkipDuringImeCompositionBox.IsChecked == true;
        _draft.Typing.ExcludeApps = TypingAppList.Items.Cast<object>().Select(o => o.ToString()!).ToList();
        _draft.Typing.ExcludedKeys = ExcludedKeyList.Items.Cast<ListBoxItem>()
            .Select(i => (int)i.Tag).Distinct().ToList();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        CollectDraftFromSimple();
        _draft.ClampValues();
        // v1.0.10 F03：引导标记是「已看过」的一次性事实，权威源是已落盘配置，
        // 不看 controller 的实时预览态，也不看可能过期的草稿。
        _draft.GuideShown = _store.Load().GuideShown;
        try
        {
            _store.Save(_draft);
            var snap = _draft.Clone();
            snap.ClampValues();
            _c.UpdateSettings(snap);
            AutoStartRegistry.SetEnabled(_draft.Integration.AutoStart);
            _savedState = SnapshotDraft();
            _discardConfirmed = false;
            RefreshDirtyTitle();
            SetStatus("已保存 ✓ " + DateTime.Now.ToString("HH:mm:ss"));
        }
        catch (Exception ex)
        {
            // v1.0.7 S07：保存是核心事务，失败必须可见且可行动。
            Infrastructure.Diagnostics.SelfLog.Error("Settings", "保存配置失败: " + ex.Message);
            SetStatus("保存失败：" + ex.Message);
            MessageBox.Show(this, "保存失败，设置未写入。\n\n" + ex.Message + "\n\n请检查配置文件目录权限或磁盘空间。",
                "键显 · 保存失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>v1.0.7 S05：放弃未保存草稿，与破坏性的「恢复默认」明确区分。</summary>
    private void OnRevertDraft(object sender, RoutedEventArgs e)
    {
        if (!HasUnsavedChanges) { SetStatus("当前没有未保存的改动"); return; }
        var ans = MessageBox.Show(this, "放弃本次未保存的改动，回到上次保存的设置？",
            "还原未保存改动", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (ans != MessageBoxResult.Yes) return;
        _draft = _store.Load();
        _draft.ClampValues();
        LoadValues();
        BuildListsFromDraft();
        _c.UpdateSettings(_draft.Clone());
        _discardConfirmed = false;
        RefreshDirtyTitle();
        SetStatus("已还原到上次保存的设置");
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        var ans = MessageBox.Show(this,
            "把所有设置恢复为默认值？\n\n当前草稿改动将丢失；需再点『保存』才会写入配置。",
            "恢复默认", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (ans != MessageBoxResult.Yes) return;
        _draft = AppSettings.CreateDefault();
        _draft.GuideShown = _store.Load().GuideShown; // v1.0.10 F03：恢复默认不应重新触发新手引导
        LoadValues();
        BuildListsFromDraft();
        _c.UpdateSettings(_draft.Clone());
        RefreshDirtyTitle();
        SetStatus("已恢复默认（未保存；点『保存』写入）");
    }

    /// <summary>
    /// 预览：注入覆盖层样例 + 顶部预览卡播放动画并临时显示「预览中…」。
    /// 覆盖层样例可能被设置窗遮挡，顶部即时反馈确保用户看得见。
    /// </summary>
    private void OnPreview(object sender, RoutedEventArgs e)
    {
        _c.ShowSample();
        // 确定性文字反馈（动画在部分截图工具下不可见，文字是静态可验证的）
        PreviewBadgeHost.Children.Clear();
        PreviewBadgeHost.Children.Add(new TextBlock
        {
            Text = "预览中…",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = System.Windows.Media.Brushes.White,
        });
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1200),
        };
        timer.Tick += (_, _) =>
        {
            UpdateHeaderPreview();
            timer.Stop();
        };
        timer.Start();
        var anim = new System.Windows.Media.Animation.Storyboard();

        double orig = 1.0, peak = 1.18;
        var scale = new System.Windows.Media.Animation.DoubleAnimation(orig, peak,
            TimeSpan.FromMilliseconds(120));
        scale.AutoReverse = true;
        scale.RepeatBehavior = new System.Windows.Media.Animation.RepeatBehavior(2);
        System.Windows.Media.Animation.Storyboard.SetTarget(scale, PreviewBadgeCard);
        System.Windows.Media.Animation.Storyboard.SetTargetProperty(scale,
            new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleX)"));
        anim.Children.Add(scale);

        var scaleY = new System.Windows.Media.Animation.DoubleAnimation(orig, peak,
            TimeSpan.FromMilliseconds(120));
        scaleY.AutoReverse = true;
        scaleY.RepeatBehavior = new System.Windows.Media.Animation.RepeatBehavior(2);
        System.Windows.Media.Animation.Storyboard.SetTarget(scaleY, PreviewBadgeCard);
        System.Windows.Media.Animation.Storyboard.SetTargetProperty(scaleY,
            new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
        anim.Children.Add(scaleY);
        PreviewBadgeCard.RenderTransform = new ScaleTransform(1, 1);
        anim.Begin(PreviewBadgeCard);
        SetStatus("已播放样例 Ctrl + Alt + K（约 2 秒，仅一次）。顶部卡片有反馈；移开窗口可看覆盖层实际效果。");
    }

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag }) return;
        if (PanelAppearance is null) return; // InitializeComponent 早期触发守卫
        PanelAppearance.Visibility = tag == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        PanelBehavior.Visibility = tag == "behavior" ? Visibility.Visible : Visibility.Collapsed;
        PanelLayout.Visibility = tag == "layout" ? Visibility.Visible : Visibility.Collapsed;
        PanelFilter.Visibility = tag == "filter" ? Visibility.Visible : Visibility.Collapsed;
        PanelTyping.Visibility = tag == "typing" ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = tag == "system" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAnyChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        CollectDraftFromSimple();
        LivePreview();
        RefreshDirtyTitle();
        SetStatus("设置已预览到屏幕，尚未写入配置（点『保存』生效于下次启动）");
    }

    // ── 列表编辑 ──

    private void OnAddIgnore(object sender, RoutedEventArgs e) => AddEntry(IgnoreInput, IgnoreList, v =>
    {
        _draft.Filter.IgnoreCombos.Add(v);
        _c.ShowSample();
    });

    private void OnRemoveIgnore(object sender, RoutedEventArgs e) => RemoveEntry(IgnoreList, _draft.Filter.IgnoreCombos);

    private void OnAddApp(object sender, RoutedEventArgs e) => AddEntry(AppInput, AppList, v => _draft.Filter.ExcludeApps.Add(v));

    private void OnRemoveApp(object sender, RoutedEventArgs e) => RemoveEntry(AppList, _draft.Filter.ExcludeApps);

    private void OnAddTypingApp(object sender, RoutedEventArgs e) => AddEntry(TypingAppInput, TypingAppList, v => _draft.Typing.ExcludeApps.Add(v));

    private void OnRemoveTypingApp(object sender, RoutedEventArgs e) => RemoveEntry(TypingAppList, _draft.Typing.ExcludeApps);

    private void OnGrabTypingForeground(object sender, RoutedEventArgs e)
    {
        string? name = _c.GetForegroundProcessHint();
        if (string.IsNullOrEmpty(name))
            SetStatus("取不到前台进程");
        else
            TypingAppInput.Text = name;
    }

    private void OnTypingAppInputKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnAddTypingApp(sender, new RoutedEventArgs());
    }

    // ── 排除的按键 ──
    private bool AddExcludedVk(int vk, string label)
    {
        if (ExcludedKeyList.Items.Cast<ListBoxItem>().Any(i => (int)i.Tag == vk)) return false;
        ExcludedKeyList.Items.Add(new ListBoxItem { Content = label, Tag = vk });
        UpdateListEmptyHints();
        LivePreview();
        RefreshDirtyTitle();
        return true;
    }

    private void OnAddExcludedKey(object sender, RoutedEventArgs e)
    {
        if (ExcludedKeyPicker.SelectedItem is not ComboBoxItem item || item.Tag is not int vk) return;
        string label = PunctuationKeyMap.GetKeyLabel(vk);
        SetStatus(AddExcludedVk(vk, label) ? "已放行按键：" + label + "（含其 Shift 态）" : "该按键已在放行列表");
    }

    private void OnRemoveExcludedKey(object sender, RoutedEventArgs e)
    {
        if (ExcludedKeyList.SelectedItem is not ListBoxItem item) { SetStatus("请先选中要移除的按键"); return; }
        ExcludedKeyList.Items.Remove(item);
        UpdateListEmptyHints();
        LivePreview();
        RefreshDirtyTitle();
        SetStatus("已移除放行按键");
    }

    private void OnPresetPagingKeys(object sender, RoutedEventArgs e)
    {
        int added = PunctuationKeyMap.CommonPagingVks.Count(vk => AddExcludedVk(vk, PunctuationKeyMap.GetKeyLabel(vk)));
        SetStatus(added > 0 ? $"已加入 {added} 个常见翻页键：= - [ ] , ." : "常见翻页键均已在放行列表");
    }

    private void OnPresetAllKeys(object sender, RoutedEventArgs e)
    {
        int added = PunctuationKeyMap.AllConvertibleVks.Count(vk => AddExcludedVk(vk, PunctuationKeyMap.GetKeyLabel(vk)));
        SetStatus(added > 0 ? $"已放行 {added} 个可转换按键" : "全部可转换按键均已在放行列表");
    }

    private void OnClearExcludedKeys(object sender, RoutedEventArgs e)
    {
        ExcludedKeyList.Items.Clear();
        UpdateListEmptyHints();
        LivePreview();
        RefreshDirtyTitle();
        SetStatus("已清空排除按键");
    }

    private void OnGrabForeground(object sender, RoutedEventArgs e)
    {
        string? name = _c.GetForegroundProcessHint();
        if (string.IsNullOrEmpty(name))
            SetStatus("取不到前台进程");
        else
            AppInput.Text = name;
    }

    private void OnIgnoreInputKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnAddIgnore(sender, new RoutedEventArgs());
    }

    private void OnAppInputKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnAddApp(sender, new RoutedEventArgs());
    }

    private void AddEntry(TextBox input, ListBox list, Action<string> commit)
    {
        string v = input.Text.Trim();
        if (v.Length == 0) return;
        bool dup = list.Items.Cast<object>().Any(o => string.Equals(o.ToString(), v, StringComparison.OrdinalIgnoreCase));
        if (dup) { SetStatus("已存在：" + v); return; }
        commit(v);
        list.Items.Add(v);
        input.Clear();
        UpdateListEmptyHints();
        SetStatus("已添加：" + v + "（保存后生效持久化，现在已参与预览判定）");
        LivePreview();
        RefreshDirtyTitle();
    }

    private void RemoveEntry(ListBox list, List<string> source)
    {
        if (list.SelectedItem is not string s)
        {
            SetStatus("请先选中要移除的条目");
            return;
        }
        list.Items.Remove(s);
        source.RemoveAll(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase));
        UpdateListEmptyHints();
        SetStatus("已移除：" + s);
        LivePreview();
        RefreshDirtyTitle();
    }

    // ── 热键 / 调色板 / 杂项 ──

    /// <summary>热键输入即时格式校验：不必点「应用」就知道格式是否合法。</summary>
    private void OnHotkeyTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || HotkeyStatus is null || HotkeyBox is null) return;
        string text = HotkeyBox.Text.Trim();
        if (text.Length == 0)
        {
            HotkeyStatus.Text = "";
            return;
        }
        bool valid = Core.Hotkey.HotkeyParser.TryParse(text, out _, out string? err);
        HotkeyStatus.Text = valid ? "格式正确 · 点应用生效" : "✗ " + err;
        HotkeyStatus.Foreground = valid ? Brushes.SeaGreen : Brushes.Firebrick;
    }

    private void OnApplyHotkey(object sender, RoutedEventArgs e)
    {
        string text = HotkeyBox.Text.Trim();
        if (Core.Hotkey.HotkeyParser.TryParse(text, out var spec, out string? err))
        {
            if (spec.ToString() != text)
            {
                HotkeyBox.Text = spec.ToString();
                text = spec.ToString();
            }
            _draft.Integration.PauseHotkey = text;
            var snap = _draft.Clone();
            _c.UpdateSettings(snap);
            bool ok = _c.Hotkey.IsRegistered;
            string actual = _c.ActiveHotkeyText;
            // v1.0.7 I02：降级必须显示真实生效键，不能只说「已注册」。
            if (ok && !string.Equals(actual, text, StringComparison.OrdinalIgnoreCase))
            {
                HotkeyStatus.Text = "⚠ " + text + " 被占用，已改用 " + actual + "（可回系统页改键）";
                HotkeyStatus.Foreground = Brushes.DarkOrange;
            }
            else
            {
                HotkeyStatus.Text = ok ? "✓ " + actual + " 已生效" : "✗ 所有候选热键都被占用，请用托盘菜单暂停/恢复";
                HotkeyStatus.Foreground = ok ? Brushes.SeaGreen : Brushes.Firebrick;
            }
            UpdateHotkeyHint();
            RefreshDirtyTitle();
        }
        else
        {
            HotkeyStatus.Text = "✗ " + err;
            HotkeyStatus.Foreground = Brushes.Firebrick;
        }
    }

    /// <summary>v1.0.6：重看新手引导（同托盘菜单入口，单例复用）。</summary>
    private void OnReplayGuide(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app) app.ShowGuide();
    }

    private void OnOpenConfigDir(object sender, RoutedEventArgs e) =>
        OpenDir(Path.GetDirectoryName(_store.FilePath) ?? ".");

    private void OnOpenLogDir(object sender, RoutedEventArgs e)
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyDisplay", "logs");
        Directory.CreateDirectory(dir);
        OpenDir(dir);
    }

    private static void OpenDir(string dir)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DiagnosticsProbe.Log("Settings", "打开目录失败: " + ex.Message);
        }
    }

    private static class DiagnosticsProbe
    {
        public static void Log(string area, string msg)
        {
            Infrastructure.Diagnostics.SelfLog.Error(area, msg);
        }
    }

    private void SetStatus(string text) => StatusText.Text = text;
}
