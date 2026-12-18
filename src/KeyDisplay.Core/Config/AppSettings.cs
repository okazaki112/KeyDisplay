using System.Text.Json.Serialization;
using KeyDisplay.Core.Input;

namespace KeyDisplay.Core.Config;

public enum DisplayPolicy
{
    /// <summary>显示所有按键。</summary>
    AllKeys = 0,
    /// <summary>只显示组合键/鼠标动作（对齐 Keyviz 默认）。</summary>
    ShortcutsOnly = 1,
}

public enum OverlayMode
{
    Badges = 0,
    KeyboardMap = 1,
    Both = 2,
}

public enum ScreenAnchor
{
    TopLeft = 0, TopCenter = 1, TopRight = 2,
    LeftCenter = 3, Center = 4, RightCenter = 5,
    BottomLeft = 6, BottomCenter = 7, BottomRight = 8
}

/// <summary>过滤策略：显示范围、忽略清单、前台应用排除、全屏自动暂停。</summary>
public sealed class FilterSettings
{
    public DisplayPolicy Policy { get; set; } = DisplayPolicy.ShortcutsOnly;
    /// <summary>组合文本忽略清单（不区分大小写，如 "win+l"）。</summary>
    public List<string> IgnoreCombos { get; set; } = [];
    /// <summary>前台进程名排除清单（不区分大小写，不含 .exe）。</summary>
    public List<string> ExcludeApps { get; set; } = [];
    /// <summary>前台应用为全屏窗口时自动暂停显示。</summary>
    public bool PauseOnFullscreen { get; set; } = false;
}

/// <summary>行为参数。</summary>
public sealed class BehaviorSettings
{
    public OverlayMode Mode { get; set; } = OverlayMode.Badges;
    /// <summary>徽章跟随光标（false=固定位置）。</summary>
    public bool FollowCursor { get; set; } = false;
    /// <summary>徽章停留时长（ms）。</summary>
    public int HoldMs { get; set; } = 1800;
    /// <summary>淡出时长（ms）。</summary>
    public int FadeMs { get; set; } = 350;
    /// <summary>同时显示的历史条数。</summary>
    public int HistoryCount { get; set; } = 5;
    /// <summary>显示修饰键单独轻点（如只按 Esc 前的 Ctrl）。</summary>
    public bool ShowModifierTap { get; set; } = true;
    /// <summary>长按重复出徽章。</summary>
    public bool ShowKeyRepeat { get; set; } = false;
    public bool ShowMouseClicks { get; set; } = true;
    /// <summary>点击涟漪（光标处的圆圈动画）是否显示；与点击徽章独立。</summary>
    public bool ShowClickRipple { get; set; } = true;
    /// <summary>滚轮徽章（滚轮↑/↓ 标签）是否显示。</summary>
    public bool ShowMouseWheel { get; set; } = true;
    /// <summary>滚轮动画（光标旁方向箭头）是否显示；与滚轮徽章独立，可只开其一。</summary>
    public bool ShowWheelAnimation { get; set; } = true;
    public bool ShowMouseDrag { get; set; } = true;
    /// <summary>键盘视图：true=完整布局（含编辑区+数字键盘），false=紧凑。</summary>
    public bool MapFullLayout { get; set; } = true;
}

/// <summary>外观参数（颜色一律 #AARRGGBB 或 #RRGGBB 十六进制字符串，确定性可测）。</summary>
public sealed class AppearanceSettings
{
    public string PresetId { get; set; } = "midnight";
    public string ModBg { get; set; } = "#FF3B4358";
    public string ModFg { get; set; } = "#FFFFFFFF";
    public string NormalBg { get; set; } = "#FF1C1F29";
    public string NormalFg { get; set; } = "#FFF3F5FF";
    public string BorderColor { get; set; } = "#33FFFFFF";
    public double FontSize { get; set; } = 24;
    public string FontFamily { get; set; } = "Microsoft YaHei UI";
    public double BadgePadding { get; set; } = 10;
    public double BadgeCorner { get; set; } = 8;
    public double BorderThickness { get; set; } = 1;
    public double BadgeGap { get; set; } = 6;
    public double MinBadgeWidth { get; set; } = 34;
    /// <summary>徽章整体不透明度（0-100）。</summary>
    public int OpacityPercent { get; set; } = 92;
}

/// <summary>布局定位。</summary>
public sealed class LayoutSettings
{
    /// <summary>显示器索引（0=主屏）。</summary>
    public int MonitorIndex { get; set; } = 0;
    public ScreenAnchor Anchor { get; set; } = ScreenAnchor.BottomCenter;
    /// <summary>距边缘像素。</summary>
    public double MarginH { get; set; } = 0;
    public double MarginV { get; set; } = 90;
    /// <summary>覆盖层整体缩放（%）。</summary>
    public int ScalePercent { get; set; } = 100;
    /// <summary>键盘视图宽度（占屏幕宽百分比，仅 KeyboardMap/Both 生效）。</summary>
    public int MapWidthPercent { get; set; } = 55;

    // ── 键盘视图独立布局（默认继承徽章的常用值，旧配置反序列化不破坏）──
    /// <summary>键盘视图独立锚点；null = 跟随徽章 Anchor。</summary>
    public ScreenAnchor? MapAnchor { get; set; } = null;
    /// <summary>键盘视图独立水平边距；null = 跟随 MarginH。</summary>
    public double? MapMarginH { get; set; } = null;
    /// <summary>键盘视图独立垂直边距；null = 跟随 MarginV。</summary>
    public double? MapMarginV { get; set; } = null;
    /// <summary>键盘视图独立缩放（%）；null = 跟随 ScalePercent。</summary>
    public int? MapScalePercent { get; set; } = null;
    /// <summary>键盘视图独立不透明度（%）；null = 跟随徽章 OpacityPercent。</summary>
    public int? MapOpacityPercent { get; set; } = null;
}

/// <summary>系统集成（JSON 名保持 system；C# 属性避开 System 命名空间歧义）。</summary>
public sealed class IntegrationSettings
{
    public bool AutoStart { get; set; } = false;
    /// <summary>暂停/恢复全局热键。</summary>
    public string PauseHotkey { get; set; } = "Ctrl+Alt+B";
    /// <summary>开机静默启动（不弹提示）。</summary>
    public bool SilentStart { get; set; } = false;
}

/// <summary>打字辅助：强制英文标点（拦截主键盘标点键并注入 ASCII 标点）。</summary>
public sealed class TypingSettings
{
    /// <summary>强制全局英文标点开关；默认关闭。</summary>
    public bool ForceEnglishPunctuation { get; set; } = false;
    /// <summary>输入法组词中不转换（兼容开关；默认 false=先空格提交候选再注入英文标点）。</summary>
    public bool SkipDuringImeComposition { get; set; } = false;
    /// <summary>不转换的前台进程名（不含 .exe，不区分大小写）。</summary>
    public List<string> ExcludeApps { get; set; } = [];
    /// <summary>
    /// 永远放行的物理虚拟键码（vk）：这些键不参与强制英文标点，交给输入法/系统原样处理。
    /// 按物理键而非输出字符语义——同一 vk 的所有 Shift 状态一并放行。
    /// 默认空列表＝保持原有行为。
    /// </summary>
    public List<int> ExcludedKeys { get; set; } = [];
}

/// <summary>配置根。单一事实源，UI/Infra 全部从这里取值。</summary>
public sealed class AppSettings
{
    [JsonPropertyOrder(-1)]
    public int SchemaVersion { get; set; } = 2;

    /// <summary>v1.0.6：新手引导已完成/跳过。首次手动启动时未置位则自动弹引导。</summary>
    public bool GuideShown { get; set; } = false;

    public BehaviorSettings Behavior { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();
    public FilterSettings Filter { get; set; } = new();
    [JsonPropertyName("system")]
    public IntegrationSettings Integration { get; set; } = new();
    [JsonPropertyName("typing")]
    public TypingSettings Typing { get; set; } = new();

    public static AppSettings CreateDefault() => new();

    /// <summary>把越界/损坏值钳回合法域或默认值（加载后必调；纯函数可测）。</summary>
    public void ClampValues()
    {
        Behavior.HoldMs = ClampOr(Behavior.HoldMs, 300, 15000, 1800);
        Behavior.FadeMs = ClampOr(Behavior.FadeMs, 80, 2000, 350);
        Behavior.HistoryCount = ClampOr(Behavior.HistoryCount, 1, 20, 5);

        Appearance.FontSize = ClampOr(Appearance.FontSize, 12, 96, 24);
        Appearance.BadgePadding = ClampOr(Appearance.BadgePadding, 0, 40, 10);
        Appearance.BadgeCorner = ClampOr(Appearance.BadgeCorner, 0, 40, 8);
        Appearance.BorderThickness = ClampOr(Appearance.BorderThickness, 0, 8, 1);
        Appearance.BadgeGap = ClampOr(Appearance.BadgeGap, 0, 40, 6);
        Appearance.MinBadgeWidth = ClampOr(Appearance.MinBadgeWidth, 0, 200, 34);
        Appearance.OpacityPercent = ClampOr(Appearance.OpacityPercent, 10, 100, 92);

        Layout.MonitorIndex = ClampOr(Layout.MonitorIndex, 0, 15, 0);
        Layout.MarginH = ClampOr(Layout.MarginH, 0, 4000, 0);
        Layout.MarginV = ClampOr(Layout.MarginV, 0, 4000, 90);
        Layout.ScalePercent = ClampOr(Layout.ScalePercent, 40, 300, 100);
        Layout.MapWidthPercent = ClampOr(Layout.MapWidthPercent, 20, 100, 55);
        // 键盘视图独立布局：null 表示跟随徽章；非 null 时钳到合法域，非法则清空回落
        if (Layout.MapAnchor is { } ma && !Enum.IsDefined(ma)) Layout.MapAnchor = null;
        if (Layout.MapMarginH is { } mh && (mh < 0 || mh > 4000)) Layout.MapMarginH = null;
        if (Layout.MapMarginV is { } mv && (mv < 0 || mv > 4000)) Layout.MapMarginV = null;
        if (Layout.MapScalePercent is { } ms && (ms < 20 || ms > 300)) Layout.MapScalePercent = null;
        if (Layout.MapOpacityPercent is { } mo && (mo < 10 || mo > 100)) Layout.MapOpacityPercent = null;

        if (!Enum.IsDefined(Behavior.Mode)) Behavior.Mode = OverlayMode.Badges;
        if (!Enum.IsDefined(Layout.Anchor)) Layout.Anchor = ScreenAnchor.BottomCenter;
        if (!Enum.IsDefined(Filter.Policy)) Filter.Policy = DisplayPolicy.ShortcutsOnly;

        Appearance.PresetId = string.IsNullOrWhiteSpace(Appearance.PresetId) ? "midnight" : Appearance.PresetId.Trim();
        if (string.IsNullOrWhiteSpace(Appearance.FontFamily)) Appearance.FontFamily = "Microsoft YaHei UI";

        Filter.IgnoreCombos = CleanList(Filter.IgnoreCombos);
        Filter.ExcludeApps = CleanList(Filter.ExcludeApps);
        Typing.ExcludeApps = CleanList(Typing.ExcludeApps);
        Typing.ExcludedKeys = CleanVks(Typing.ExcludedKeys);
        if (string.IsNullOrWhiteSpace(Integration.PauseHotkey)) Integration.PauseHotkey = "Ctrl+Alt+B";
        return;
    }

    // 本地函数不能重载，抬为类级工具
    private static int ClampOr(int v, int min, int max, int dflt) => v < min || v > max ? dflt : v;
    private static double ClampOr(double v, double min, double max, double dflt) => v < min || v > max ? dflt : v;

    /// <summary>清洗 vk 列表：仅保留可转换的标点/数字键，去重，保持输入顺序。</summary>
    private static List<int> CleanVks(List<int> src)
    {
        var seen = new HashSet<int>();
        var result = new List<int>(src.Count);
        foreach (int vk in src)
        {
            if (PunctuationKeyMap.IsConvertibleVk(vk) && seen.Add(vk)) result.Add(vk);
        }
        return result;
    }

    private static List<string> CleanList(List<string> src)
    {
        var outList = new List<string>(src.Count);
        foreach (var item in src)
        {
            if (string.IsNullOrWhiteSpace(item)) continue;
            var t = item.Trim();
            bool dup = false;
            foreach (var s in outList)
            {
                if (string.Equals(s, t, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
            }
            if (!dup) outList.Add(t);
        }
        return outList;
    }

    /// <summary>
    /// 1.0.5 性能：手写深拷贝替代 JSON 往返。
    /// 旧实现每次 LivePreview 序列化+反序列化 ~4.2KB/次；此处只分配 7 个小对象。
    /// </summary>
    public AppSettings Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        GuideShown = GuideShown,
        Behavior = new BehaviorSettings
        {
            Mode = Behavior.Mode, FollowCursor = Behavior.FollowCursor,
            HoldMs = Behavior.HoldMs, FadeMs = Behavior.FadeMs,
            HistoryCount = Behavior.HistoryCount, ShowModifierTap = Behavior.ShowModifierTap,
            ShowKeyRepeat = Behavior.ShowKeyRepeat, ShowMouseClicks = Behavior.ShowMouseClicks,
            ShowClickRipple = Behavior.ShowClickRipple,
            ShowMouseWheel = Behavior.ShowMouseWheel, ShowWheelAnimation = Behavior.ShowWheelAnimation,
            ShowMouseDrag = Behavior.ShowMouseDrag,
            MapFullLayout = Behavior.MapFullLayout,
        },
        Appearance = new AppearanceSettings
        {
            PresetId = Appearance.PresetId, ModBg = Appearance.ModBg, ModFg = Appearance.ModFg,
            NormalBg = Appearance.NormalBg, NormalFg = Appearance.NormalFg,
            BorderColor = Appearance.BorderColor, FontSize = Appearance.FontSize,
            FontFamily = Appearance.FontFamily, BadgePadding = Appearance.BadgePadding,
            BadgeCorner = Appearance.BadgeCorner, BorderThickness = Appearance.BorderThickness,
            BadgeGap = Appearance.BadgeGap, MinBadgeWidth = Appearance.MinBadgeWidth,
            OpacityPercent = Appearance.OpacityPercent,
        },
        Layout = new LayoutSettings
        {
            MonitorIndex = Layout.MonitorIndex, Anchor = Layout.Anchor,
            MarginH = Layout.MarginH, MarginV = Layout.MarginV,
            ScalePercent = Layout.ScalePercent, MapWidthPercent = Layout.MapWidthPercent,
            MapAnchor = Layout.MapAnchor, MapMarginH = Layout.MapMarginH,
            MapMarginV = Layout.MapMarginV, MapScalePercent = Layout.MapScalePercent,
            MapOpacityPercent = Layout.MapOpacityPercent,
        },
        Filter = new FilterSettings
        {
            Policy = Filter.Policy, PauseOnFullscreen = Filter.PauseOnFullscreen,
            IgnoreCombos = [.. Filter.IgnoreCombos], ExcludeApps = [.. Filter.ExcludeApps],
        },
        Integration = new IntegrationSettings
        {
            AutoStart = Integration.AutoStart, PauseHotkey = Integration.PauseHotkey,
            SilentStart = Integration.SilentStart,
        },
        Typing = new TypingSettings
        {
            ForceEnglishPunctuation = Typing.ForceEnglishPunctuation,
            SkipDuringImeComposition = Typing.SkipDuringImeComposition,
            ExcludeApps = [.. Typing.ExcludeApps],
            ExcludedKeys = [.. Typing.ExcludedKeys],
        },
    };
}
