namespace KeyDisplay.Core.Config;

/// <summary>内置外观预设（四方向×三套，原创配色）。</summary>
public sealed record StylePreset(string Id, string DisplayName, AppearanceSettings Value);

/// <summary>
/// 12 套预设，按用户确认的四方向分组：
/// 现代暗色（obsidian/graphite/abyss）· 玻璃拟态（frost/smoke/clear）·
/// 扁平极简（paper/ink/signal）· 游戏像素（arcade/crt/terminal）。
/// </summary>
public static class StylePresets
{
    // ── 现代暗色：深底 + 高饱和强调色，录屏对比度高 ──
    public static readonly StylePreset Obsidian = new("obsidian", "曜石", new AppearanceSettings
    {
        PresetId = "obsidian",
        ModBg = "#FF2F6BFF", ModFg = "#FFFFFFFF",
        NormalBg = "#FF141821", NormalFg = "#FFE8EDF7",
        BorderColor = "#4DFFFFFF", BorderThickness = 1,
        FontSize = 24, BadgePadding = 10, BadgeCorner = 8, BadgeGap = 6, OpacityPercent = 92,
    });

    public static readonly StylePreset Graphite = new("graphite", "石墨", new AppearanceSettings
    {
        PresetId = "graphite",
        ModBg = "#FF4B5563", ModFg = "#FFFFFFFF",
        NormalBg = "#FF1F2430", NormalFg = "#FFF3F5FF",
        BorderColor = "#66FFFFFF", BorderThickness = 1,
        FontSize = 24, BadgePadding = 10, BadgeCorner = 10, BadgeGap = 6, OpacityPercent = 92,
    });

    public static readonly StylePreset Abyss = new("abyss", "深渊", new AppearanceSettings
    {
        PresetId = "abyss",
        ModBg = "#FF0EA5A4", ModFg = "#FF04212B",
        NormalBg = "#FF08131F", NormalFg = "#FF7DD3FC",
        BorderColor = "#4D22D3EE", BorderThickness = 1,
        FontSize = 25, BadgePadding = 11, BadgeCorner = 12, BadgeGap = 7, OpacityPercent = 90,
    });

    // ── 玻璃拟态：半透明底 + 柔光描边，层次靠 alpha ──
    public static readonly StylePreset Frost = new("frost", "霜玻璃", new AppearanceSettings
    {
        PresetId = "frost",
        ModBg = "#665B7CE8", ModFg = "#FFFFFFFF",
        NormalBg = "#33101828", NormalFg = "#FFEAF2FF",
        BorderColor = "#99FFFFFF", BorderThickness = 1,
        FontSize = 24, BadgePadding = 12, BadgeCorner = 14, BadgeGap = 8, OpacityPercent = 86,
    });

    public static readonly StylePreset Smoke = new("smoke", "烟霞", new AppearanceSettings
    {
        PresetId = "smoke",
        ModBg = "#8C7C3AED", ModFg = "#FFFFFFFF",
        NormalBg = "#3D1E1B33", NormalFg = "#FFF5F0FF",
        BorderColor = "#B3FFFFFF", BorderThickness = 1,
        FontSize = 24, BadgePadding = 12, BadgeCorner = 16, BadgeGap = 8, OpacityPercent = 84,
    });

    public static readonly StylePreset Clear = new("clear", "澄澈", new AppearanceSettings
    {
        PresetId = "clear",
        ModBg = "#990F766E", ModFg = "#FFFFFFFF",
        NormalBg = "#26090E14", NormalFg = "#FFECFEFF",
        BorderColor = "#CCFFFFFF", BorderThickness = 2,
        FontSize = 23, BadgePadding = 13, BadgeCorner = 18, BadgeGap = 8, OpacityPercent = 80,
    });

    // ── 扁平极简：纯色块、无框或细框、强对比 ──
    public static readonly StylePreset Paper = new("paper", "纸白", new AppearanceSettings
    {
        PresetId = "paper",
        ModBg = "#FF1E2430", ModFg = "#FFFFFFFF",
        NormalBg = "#FFFFFFFF", NormalFg = "#FF1E2430",
        BorderColor = "#FFD6DBE3", BorderThickness = 1,
        FontSize = 24, BadgePadding = 10, BadgeCorner = 6, BadgeGap = 6, OpacityPercent = 96,
    });

    public static readonly StylePreset Ink = new("ink", "墨迹", new AppearanceSettings
    {
        PresetId = "ink",
        ModBg = "#00000000", ModFg = "#FFFFFFFF",
        NormalBg = "#00000000", NormalFg = "#FFFFFFFF",
        BorderColor = "#FFFFFFFF", BorderThickness = 2,
        FontSize = 24, BadgePadding = 10, BadgeCorner = 4, BadgeGap = 6, OpacityPercent = 90,
    });

    public static readonly StylePreset Signal = new("signal", "信号", new AppearanceSettings
    {
        PresetId = "signal",
        ModBg = "#FFE8590C", ModFg = "#FF1A1206",
        NormalBg = "#FFFFFFFF", NormalFg = "#FF111827",
        BorderColor = "#FFE8590C", BorderThickness = 2,
        FontSize = 25, BadgePadding = 10, BadgeCorner = 2, BadgeGap = 5, OpacityPercent = 96,
    });

    // ── 游戏像素：CRT 荧光、街机高饱和 ──
    public static readonly StylePreset Arcade = new("arcade", "街机", new AppearanceSettings
    {
        PresetId = "arcade",
        ModBg = "#FFFF2D78", ModFg = "#FF1A0010",
        NormalBg = "#FF12061F", NormalFg = "#FF39FF14",
        BorderColor = "#FFFF2D78", BorderThickness = 2,
        FontSize = 26, BadgePadding = 12, BadgeCorner = 4, BadgeGap = 8, OpacityPercent = 94,
    });

    public static readonly StylePreset Crt = new("crt", "CRT", new AppearanceSettings
    {
        PresetId = "crt",
        ModBg = "#FF33FF00", ModFg = "#FF001A00",
        NormalBg = "#FF000000", NormalFg = "#FF33FF00",
        BorderColor = "#8033FF00", BorderThickness = 1,
        FontSize = 25, BadgePadding = 11, BadgeCorner = 2, BadgeGap = 6, OpacityPercent = 88,
    });

    public static readonly StylePreset Terminal = new("terminal", "终端", new AppearanceSettings
    {
        PresetId = "terminal",
        ModBg = "#FFFFB000", ModFg = "#FF1A1000",
        NormalBg = "#FF0C0C0C", NormalFg = "#FFFFB000",
        BorderColor = "#80FFB000", BorderThickness = 1,
        FontSize = 24, BadgePadding = 10, BadgeCorner = 3, BadgeGap = 5, OpacityPercent = 90,
    });

    public static IReadOnlyList<StylePreset> All { get; } =
    [
        Obsidian, Graphite, Abyss,
        Frost, Smoke, Clear,
        Paper, Ink, Signal,
        Arcade, Crt, Terminal,
    ];

    /// <summary>旧预设 ID 别名 → 新预设，兼容既有 settings.json 与单测引用。</summary>
    private static readonly Dictionary<string, string> LegacyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["midnight"] = "obsidian",   // 极夜 → 曜石
        ["daybreak"] = "frost",      // 晨雾 → 霜玻璃
        ["outline"] = "ink",         // 线稿 → 墨迹
        ["neon"] = "arcade",         // 霓虹 → 街机
    };

    /// <summary>v1.0.6：把配置里的预设 id 解析为现行 canonical id（旧别名归一，未知回落 obsidian）。</summary>
    public static string ResolveId(string? id)
    {
        string key = id?.Trim() ?? "";
        if (LegacyAliases.TryGetValue(key, out var mapped)) key = mapped;
        foreach (var p in All)
            if (string.Equals(p.Id, key, StringComparison.OrdinalIgnoreCase))
                return p.Id;
        return Obsidian.Id;
    }

    /// <summary>
    /// 按 id 取预设并克隆（含旧 ID 别名；未知 id 回落，不抛错）。
    /// 回落语义保持 "midnight" —— 这是 AppSettings 默认值与既有单测的契约。
    /// </summary>
    public static AppearanceSettings CloneById(string? id)
    {
        string key = id?.Trim() ?? "";
        if (LegacyAliases.TryGetValue(key, out var mapped)) key = mapped;
        foreach (var p in All)
            if (string.Equals(p.Id, key, StringComparison.OrdinalIgnoreCase))
                return Clone(p.Value);
        var fallback = Clone(Obsidian.Value);
        fallback.PresetId = "midnight";
        return fallback;
    }

    private static AppearanceSettings Clone(AppearanceSettings src) => new()
    {
        PresetId = src.PresetId, ModBg = src.ModBg, ModFg = src.ModFg,
        NormalBg = src.NormalBg, NormalFg = src.NormalFg, BorderColor = src.BorderColor,
        FontSize = src.FontSize, FontFamily = src.FontFamily,
        BadgePadding = src.BadgePadding, BadgeCorner = src.BadgeCorner,
        BorderThickness = src.BorderThickness, BadgeGap = src.BadgeGap,
        MinBadgeWidth = src.MinBadgeWidth, OpacityPercent = src.OpacityPercent,
    };
}
