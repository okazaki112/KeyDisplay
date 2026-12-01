using System.Text.Json;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Hotkey;
using KeyDisplay.Core.KeyboardMap;
using Xunit;

namespace KeyDisplay.Core.Tests;

public class AppSettingsTests
{
    [Fact]
    public void ClampValues_ResetsOutOfRange()
    {
        var s = new AppSettings();
        s.Behavior.HoldMs = 99999;
        s.Behavior.FadeMs = -5;
        s.Behavior.HistoryCount = 0;
        s.Appearance.FontSize = 999;
        s.Layout.MonitorIndex = -3;
        s.Layout.ScalePercent = 4;
        s.Behavior.Mode = (OverlayMode)42;
        s.ClampValues();
        Assert.Equal(1800, s.Behavior.HoldMs);
        Assert.Equal(350, s.Behavior.FadeMs);
        Assert.Equal(5, s.Behavior.HistoryCount);
        Assert.Equal(24, s.Appearance.FontSize);
        Assert.Equal(0, s.Layout.MonitorIndex);
        Assert.Equal(100, s.Layout.ScalePercent);
        Assert.Equal(OverlayMode.Badges, s.Behavior.Mode);
    }

    [Fact]
    public void ClampValues_KeepsValidValues()
    {
        var s = new AppSettings { Behavior = { HoldMs = 3000, HistoryCount = 12 } };
        s.ClampValues();
        Assert.Equal(3000, s.Behavior.HoldMs);
        Assert.Equal(12, s.Behavior.HistoryCount);
    }

    [Fact]
    public void ClampValues_CleansLists()
    {
        var s = new AppSettings();
        s.Filter.IgnoreCombos.AddRange(["", "  win+l  ", "WIN+L", "ctrl+f1", "   "]);
        s.Filter.ExcludeApps.Add("game.exe");
        s.ClampValues();
        Assert.Equal(2, s.Filter.IgnoreCombos.Count); // 空项剔除 + 大小写去重
        Assert.Equal("win+l", s.Filter.IgnoreCombos[0]);
        Assert.Single(s.Filter.ExcludeApps);
        Assert.Equal("game.exe", s.Filter.ExcludeApps[0]); // 保留原样，过滤时再归一
    }

    [Fact]
    public void JsonRoundTrip_PreservesValues()
    {
        var s = AppSettings.CreateDefault();
        s.Behavior.Mode = OverlayMode.Both;
        s.Appearance.NormalBg = "#12345678";
        s.Filter.ExcludeApps.Add("notepad");
        string json = JsonSerializer.Serialize(s);
        var back = JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.Equal(OverlayMode.Both, back.Behavior.Mode);
        Assert.Equal("#12345678", back.Appearance.NormalBg);
        Assert.Equal(s.Integration.PauseHotkey, back.Integration.PauseHotkey);
        Assert.Contains("notepad", back.Filter.ExcludeApps);
        Assert.Equal(json, JsonSerializer.Serialize(back)); // 二次序列化一致（防丢字段假通过）
    }

    [Fact]
    public void Clone_IsDeepAndIndependent()
    {
        var s = AppSettings.CreateDefault();
        var c = s.Clone();
        c.Behavior.HoldMs = 7777;
        c.Filter.IgnoreCombos.Add("x+y");
        Assert.NotEqual(7777, s.Behavior.HoldMs);
        Assert.Empty(s.Filter.IgnoreCombos);
    }

    [Fact]
    public void WheelAnimation_And_WheelBadge_AreIndependent()
    {
        var s = AppSettings.CreateDefault();
        Assert.True(s.Behavior.ShowWheelAnimation);
        Assert.True(s.Behavior.ShowMouseWheel);

        // 只开动画、关掉徽章：Clone（实时预览链路）与 JSON（落盘链路）都不能丢字段
        s.Behavior.ShowMouseWheel = false;
        var c = s.Clone();
        Assert.True(c.Behavior.ShowWheelAnimation);
        Assert.False(c.Behavior.ShowMouseWheel);
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!;
        Assert.True(back.Behavior.ShowWheelAnimation);
        Assert.False(back.Behavior.ShowMouseWheel);
    }

    [Fact]
    public void ClickRipple_And_ClickBadge_AreIndependent()
    {
        var s = AppSettings.CreateDefault();
        Assert.True(s.Behavior.ShowClickRipple);
        s.Behavior.ShowClickRipple = false;
        var c = s.Clone();
        Assert.False(c.Behavior.ShowClickRipple);
        Assert.True(c.Behavior.ShowMouseClicks);
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!;
        Assert.False(back.Behavior.ShowClickRipple);
        Assert.True(back.Behavior.ShowMouseClicks);
    }
}

public class StylePresetsTests
{
    [Fact]
    public void AllPresets_HaveUniqueIds_AndColorsHex()
    {
        var ids = new HashSet<string>();
        foreach (var p in StylePresets.All)
        {
            Assert.True(ids.Add(p.Id), "预设 id 重复: " + p.Id);
            foreach (var hex in new[] { p.Value.ModBg, p.Value.ModFg, p.Value.NormalBg, p.Value.NormalFg, p.Value.BorderColor })
                Assert.Matches(@"^#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?$", hex);
        }
    }

    [Fact]
    public void CloneById_Unknown_FallsBackMidnight()
    {
        var a = StylePresets.CloneById("no-such-preset");
        Assert.Equal("midnight", a.PresetId);
        var b = StylePresets.CloneById(null);
        Assert.Equal("midnight", b.PresetId);
    }

    [Fact]
    public void CloneById_ReturnsIndependentCopy()
    {
        var x = StylePresets.CloneById("neon");
        x.FontSize = 1;
        var y = StylePresets.CloneById("neon");
        Assert.NotEqual(1, y.FontSize);
    }

    [Fact]
    public void AllPresets_Twelve_AndWithinClampBounds()
    {
        Assert.Equal(12, StylePresets.All.Count);
        foreach (var p in StylePresets.All)
        {
            var a = p.Value;
            Assert.InRange(a.FontSize, 12, 96);
            Assert.InRange(a.BadgePadding, 0, 40);
            Assert.InRange(a.BadgeCorner, 0, 40);
            Assert.InRange(a.BorderThickness, 0, 8);
            Assert.InRange(a.BadgeGap, 0, 40);
            Assert.InRange(a.OpacityPercent, 10, 100);
            Assert.False(string.IsNullOrWhiteSpace(p.DisplayName), $"预设 {p.Id} 缺显示名");
        }
    }

    [Theory]
    [InlineData("midnight", "obsidian")]
    [InlineData("daybreak", "frost")]
    [InlineData("outline", "ink")]
    [InlineData("neon", "arcade")]
    public void LegacyIds_MapToNewPresetValues(string legacyId, string newId)
    {
        var legacy = StylePresets.CloneById(legacyId);
        var newer = StylePresets.CloneById(newId);
        Assert.Equal(newer.ModBg, legacy.ModBg);
        Assert.Equal(newer.NormalBg, legacy.NormalBg);
        Assert.Equal(newer.FontSize, legacy.FontSize);
    }

    [Fact]
    public void FourDirections_AllRepresented()
    {
        // 四方向各 3 套：暗色(obsidian/graphite/abyss)、玻璃(frost/smoke/clear)、
        // 扁平(paper/ink/signal)、像素(arcade/crt/terminal)
        var ids = StylePresets.All.Select(p => p.Id).ToHashSet();
        Assert.All(new[] { "obsidian", "graphite", "abyss", "frost", "smoke", "clear",
                           "paper", "ink", "signal", "arcade", "crt", "terminal" },
                   id => Assert.Contains(id, ids));
    }

    // 分色键帽渲染后真正生效的两组配色：ModFg 落在 ModBg 上、NormalFg 落在 NormalBg 上。
    // 旧版把 ModFg 落在 NormalBg 上导致 5 套预设对比度 ≈1.0（不可读）。
    [Fact]
    public void KeycapTextContrast_AtLeast3()
    {
        foreach (var p in StylePresets.All)
        {
            Assert.True(Contrast(p.Value.ModFg, p.Value.ModBg) >= 3.0,
                $"{p.Id}: 修饰键文字与底色对比度不足");
            Assert.True(Contrast(p.Value.NormalFg, p.Value.NormalBg) >= 3.0,
                $"{p.Id}: 常规键文字与底色对比度不足");
        }
    }

    private static double Contrast(string fg, string bg)
    {
        static double Lum(string hex)
        {
            string h = hex.TrimStart('#');
            int i = h.Length == 8 ? 2 : 0;
            double r = Convert.ToInt32(h.Substring(i, 2), 16) / 255.0;
            double g = Convert.ToInt32(h.Substring(i + 2, 2), 16) / 255.0;
            double b = Convert.ToInt32(h.Substring(i + 4, 2), 16) / 255.0;
            static double F(double c) => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            return 0.2126 * F(r) + 0.7152 * F(g) + 0.0722 * F(b);
        }
        double a = Lum(fg), b2 = Lum(bg);
        return (Math.Max(a, b2) + 0.05) / (Math.Min(a, b2) + 0.05);
    }
}

public class HotkeyParserTests
{
    [Fact]
    public void Parse_CtrlAltF9()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+F9", out var spec, out string? err));
        Assert.Null(err);
        Assert.Equal(0x78, spec.Vk);
        Assert.Equal(HotkeyMods.Alt | HotkeyMods.Control, spec.Mods);
        Assert.Equal("Ctrl+Alt+F9", spec.ToString());
    }

    [Theory]
    [InlineData("K", "无修饰不可注册")]                       // 仅动作键
    [InlineData("Ctrl+", "尾段空")]
    [InlineData("Ctrl+Alt+Shift+Win+K", "全修饰合法→应通过?见下")] // 此例走 Valid 分支单独断言
    [InlineData("F9+F10", "双动作键")]
    [InlineData("nope+K", "未知键名")]
    [InlineData("", "空串")]
    public void Parse_RejectsInvalid(string text, string why)
    {
        _ = why;
        bool ok = HotkeyParser.TryParse(text, out _, out string? err);
        if (text == "Ctrl+Alt+Shift+Win+K")
        {
            Assert.True(ok); // 唯一合法例外
            return;
        }
        Assert.False(ok);
        Assert.NotNull(err);
    }

    [Fact]
    public void Parse_WinOnly_Rejected()
    {
        Assert.False(HotkeyParser.TryParse("Win+E", out _, out string? err));
        Assert.NotNull(err);
    }

    [Fact]
    public void Roundtrip_AllDefaults()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+F9", out var spec, out _));
        Assert.True(HotkeyParser.TryParse(spec.ToString(), out var again, out _));
        Assert.Equal(spec, again);
    }
}

public class KeyboardLayoutTests
{
    [Theory]
    [InlineData(KeyboardLayoutKind.Compact)]
    [InlineData(KeyboardLayoutKind.Full)]
    public void Cells_NoOverlapInSameLayer(KeyboardLayoutKind kind)
    {
        var cells = KeyboardLayoutModel.GetCells(kind);
        const double eps = 0.001;
        for (int i = 0; i < cells.Count; i++)
        {
            Assert.False(string.IsNullOrEmpty(cells[i].Label), "存在空标签键");
            Assert.InRange(cells[i].W, 1, 8);
            for (int j = i + 1; j < cells.Count; j++)
            {
                var a = cells[i];
                var b = cells[j];
                bool overlap = a.X < b.Right - eps && b.X < a.Right - eps && a.Y < b.Bottom - eps && b.Y < a.Bottom - eps;
                Assert.False(overlap, $"{a.Label}({a.X},{a.Y}) 与 {b.Label}({b.X},{b.Y}) 重叠");
            }
        }
    }

    [Fact]
    public void Compact_HasCoreKeys()
    {
        var cellVks = KeyboardLayoutModel.GetCells(KeyboardLayoutKind.Compact).Select(c => c.Vk).ToHashSet();
        foreach (int vk in new[] { 0x41, 0x5A, 0x30, 0x39, 0x20, 0x0D, 0x1B, 0x70 /*F1*/, 0xA2, 0xA5 })
            Assert.Contains(vk, cellVks);
    }

    [Fact]
    public void Full_Extends_Compact()
    {
        var c = KeyboardLayoutModel.GetCells(KeyboardLayoutKind.Compact);
        var f = KeyboardLayoutModel.GetCells(KeyboardLayoutKind.Full);
        Assert.True(f.Count > c.Count);
        foreach (var cell in c)
            Assert.Contains(cell, f);
        int numCount = f.Count(x => x.Vk is >= 0x60 and <= 0x69);
        Assert.Equal(10, numCount); // 完整含小键盘 0-9
    }

    [Fact]
    public void Extent_Reasonable()
    {
        (double w, double h) = KeyboardLayoutModel.GetExtent(KeyboardLayoutKind.Compact);
        Assert.InRange(w, 14, 16);
        Assert.InRange(h, 6, 8);
    }
}
