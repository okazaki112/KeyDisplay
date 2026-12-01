using KeyDisplay.Core.Combos;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Filter;
using KeyDisplay.Core.Input;
using Xunit;

namespace KeyDisplay.Core.Tests;

public class ComboFilterTests
{
    private static KeyCombo Make(ComboOrigin origin, bool hasMod, string text)
    {
        var tokens = new List<ComboToken>();
        if (hasMod) tokens.Add(new ComboToken(VKey.Control, "Ctrl", ComboTokenKind.Modifier));
        tokens.Add(new ComboToken(0x4B, text, ComboTokenKind.Key));
        return new KeyCombo { Id = 1, Tokens = tokens, Origin = origin, Tick = 0 };
    }

    [Fact]
    public void ShortcutsOnly_HidesBareKey_ShowsCombo()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.ShortcutsOnly };
        Assert.False(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, false, "K"), f, false, null));
        Assert.True(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, true, "K"), f, false, null));
    }

    [Fact]
    public void ShortcutsOnly_HidesModifierTap()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.ShortcutsOnly };
        var tap = new KeyCombo
        {
            Id = 1, Tick = 0, Origin = ComboOrigin.ModifierTap,
            Tokens = [new ComboToken(VKey.Control, "Ctrl", ComboTokenKind.Modifier)],
        };
        Assert.False(ComboFilter.ShouldDisplay(tap, f, false, null));
    }

    [Fact]
    public void ShortcutsOnly_ExplicitSwitches_AreHonored()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.ShortcutsOnly };
        var tap = new KeyCombo
        {
            Id = 1, Tick = 0, Origin = ComboOrigin.ModifierTap,
            Tokens = [new ComboToken(VKey.Control, "Ctrl", ComboTokenKind.Modifier)],
        };
        // v1.0.10 F07：显示开关打开时，ShortcutsOnly 不再无条件吞掉
        Assert.True(ComboFilter.ShouldDisplay(tap, f, false, null, showModifierTap: true));
        Assert.False(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyRepeat, false, "K"), f, false, null));
        Assert.True(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyRepeat, false, "K"), f, false, null, showKeyRepeat: true));
    }

    [Fact]
    public void AllKeys_ShowsBoth()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.AllKeys };
        Assert.True(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, false, "K"), f, false, null));
        Assert.True(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, true, "K"), f, false, null));
    }

    [Fact]
    public void paused_AlwaysFalse()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.AllKeys };
        Assert.False(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, true, "K"), f, true, null));
    }

    [Fact]
    public void IgnoreList_MatchesCaseInsensitiveAndTrims()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.AllKeys, IgnoreCombos = [" Ctrl+K ", "win+l"] };
        Assert.True(ComboFilter.IsIgnored("ctrl+k", f.IgnoreCombos));
        Assert.True(ComboFilter.IsIgnored("win+l", f.IgnoreCombos));
        Assert.False(ComboFilter.IsIgnored("ctrl+j", f.IgnoreCombos));
    }

    [Fact]
    public void AppExclusion_HandlesExeSuffix_AndNull()
    {
        var f = new FilterSettings { Policy = DisplayPolicy.AllKeys, ExcludeApps = ["GenshinImpact.exe"] };
        Assert.True(ComboFilter.IsAppExcluded("GenshinImpact", f.ExcludeApps));
        Assert.False(ComboFilter.IsAppExcluded("chrome", f.ExcludeApps));
        Assert.True(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, true, "K"), f, false, null)); // null 前台=不排除
        Assert.False(ComboFilter.ShouldDisplay(Make(ComboOrigin.KeyPress, true, "K"), f, false, "GenshinImpact"));
    }

    [Fact]
    public void Normalize_FullwidthPlusAndSpaces()
    {
        Assert.Equal("ctrl+alt+del", ComboFilter.Normalize("Ctrl + Alt＋Del "));
        // 全角＋与多余空格都应被折叠
        Assert.Equal("win+l", ComboFilter.Normalize(" Win＋L "));
    }
}

public class KeyCatalogTests
{
    [Theory]
    [InlineData(VKey.K, "K")]
    [InlineData(VKey.Space, "空格")]
    [InlineData(VKey.Enter, "回车")]
    [InlineData(VKey.LControl, "Ctrl")]
    [InlineData(VKey.RControl, "Ctrl")]
    [InlineData(VKey.Escape, "Esc")]
    [InlineData(VKey.F1, "F1")]
    [InlineData(0x41, "A")]
    [InlineData(VKey.Numpad0, "0")]
    [InlineData(VKey.Numpad9, "9")]
    [InlineData(VKey.Left, "←")]
    [InlineData(VKey.Up, "↑")]
    [InlineData(VKey.Right, "→")]
    [InlineData(VKey.Down, "↓")]
    public void GetName_ReturnsExpected(int vk, string expected) =>
        Assert.Equal(expected, KeyCatalog.GetName(vk));

    [Fact]
    public void GetName_UnknownKey_IsHexPlaceholder_AndNonEmpty()
    {
        string name = KeyCatalog.GetName(0x03);
        Assert.False(string.IsNullOrEmpty(name));
        Assert.StartsWith("键", name);
    }

    [Theory]
    [InlineData("ctrl", VKey.Control)]
    [InlineData("F9", 0x78)]
    [InlineData("f1", VKey.F1)]
    [InlineData("空格", VKey.Space)]
    [InlineData("WIN", VKey.LWin)]
    [InlineData("esc", VKey.Escape)]
    public void TryNameToVk_Resolves(string name, int expected)
    {
        Assert.True(KeyCatalog.TryNameToVk(name, out int vk));
        Assert.Equal(expected, vk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("不存在的键名xyz")]
    public void TryNameToVk_RejectsBad(string name) =>
        Assert.False(KeyCatalog.TryNameToVk(name, out _));

    [Fact]
    public void ModifierRank_OrderCtrlAltShiftWin()
    {
        Assert.True(KeyCatalog.ModifierRank(VKey.Control) < KeyCatalog.ModifierRank(VKey.Menu));
        Assert.True(KeyCatalog.ModifierRank(VKey.Menu) < KeyCatalog.ModifierRank(VKey.Shift));
        Assert.True(KeyCatalog.ModifierRank(VKey.Shift) < KeyCatalog.ModifierRank(VKey.LWin));
    }
}
