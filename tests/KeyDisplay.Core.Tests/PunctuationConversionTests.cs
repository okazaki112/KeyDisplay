using System.Text.Json;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Input;
using Xunit;

namespace KeyDisplay.Core.Tests;

public class PunctuationKeyMapTests
{
    [Theory]
    [InlineData(VKey.Oem1, ';', ':')]
    [InlineData(VKey.OemPlus, '=', '+')]
    [InlineData(VKey.OemComma, ',', '<')]
    [InlineData(VKey.OemMinus, '-', '_')]
    [InlineData(VKey.OemPeriod, '.', '>')]
    [InlineData(VKey.Oem2, '/', '?')]
    [InlineData(VKey.Oem3, '`', '~')]
    [InlineData(VKey.Oem4, '[', '{')]
    [InlineData(VKey.Oem5, '\\', '|')]
    [InlineData(VKey.Oem6, ']', '}')]
    [InlineData(VKey.Oem7, '\'', '"')]
    [InlineData(VKey.Oem102, '\\', '|')]
    public void TryGetAscii_MapsPunctuationKeys_BothShiftStates(int vk, char plain, char shifted)
    {
        Assert.True(PunctuationKeyMap.TryGetAscii(vk, false, out char a));
        Assert.Equal(plain, a);
        Assert.True(PunctuationKeyMap.TryGetAscii(vk, true, out char b));
        Assert.Equal(shifted, b);
    }

    [Theory]
    [InlineData(0x30, ')')]
    [InlineData(0x31, '!')]
    [InlineData(0x32, '@')]
    [InlineData(0x33, '#')]
    [InlineData(0x34, '$')]
    [InlineData(0x35, '%')]
    [InlineData(0x36, '^')]
    [InlineData(0x37, '&')]
    [InlineData(0x38, '*')]
    [InlineData(0x39, '(')]
    public void TryGetAscii_ShiftedDigits_MapToSymbols(int vk, char expected)
    {
        Assert.True(PunctuationKeyMap.TryGetAscii(vk, true, out char a));
        Assert.Equal(expected, a);
        Assert.False(PunctuationKeyMap.TryGetAscii(vk, false, out _)); // 无 Shift 数字不拦
    }

    [Theory]
    [InlineData(0x41)] // A
    [InlineData(0x5A)] // Z
    [InlineData(VKey.Space)]
    [InlineData(VKey.Enter)]
    [InlineData(VKey.Numpad0)]
    [InlineData(VKey.Decimal)]
    [InlineData(VKey.Add)]
    public void TryGetAscii_NonPunctuation_ReturnsFalse(int vk)
    {
        Assert.False(PunctuationKeyMap.TryGetAscii(vk, false, out _));
        Assert.False(PunctuationKeyMap.TryGetAscii(vk, true, out _));
    }

    [Fact]
    public void IsPunctuationKey_TrueOnlyForMainBlockPunctuation()
    {
        Assert.True(PunctuationKeyMap.IsPunctuationKey(VKey.OemComma));
        Assert.True(PunctuationKeyMap.IsPunctuationKey(VKey.Oem102));
        Assert.False(PunctuationKeyMap.IsPunctuationKey(0x31)); // 数字行
        Assert.False(PunctuationKeyMap.IsPunctuationKey(VKey.K));
    }

    [Fact]
    public void ExcludedKeySets_AreConvertibleAndLabeled()
    {
        Assert.True(PunctuationKeyMap.IsConvertibleVk(VKey.OemPlus));
        Assert.True(PunctuationKeyMap.IsConvertibleVk(0x31));
        Assert.False(PunctuationKeyMap.IsConvertibleVk(VKey.K));
        Assert.Equal(22, PunctuationKeyMap.AllConvertibleVks.Count);
        Assert.Equal(PunctuationKeyMap.AllConvertibleVks.Count, PunctuationKeyMap.AllConvertibleVks.Distinct().Count());
        Assert.Equal("=", PunctuationKeyMap.GetKeyLabel(VKey.OemPlus));
        Assert.Equal("1", PunctuationKeyMap.GetKeyLabel(0x31));
        Assert.All(PunctuationKeyMap.CommonPagingVks, vk => Assert.Contains(vk, PunctuationKeyMap.AllConvertibleVks));
        Assert.Equal(6, PunctuationKeyMap.CommonPagingVks.Count);
    }
}

public class PunctuationConversionPolicyTests
{
    private static PunctuationConversionContext Ctx(
        bool enabled = true, bool injected = false, bool shift = false,
        bool ctrl = false, bool alt = false, bool win = false,
        bool layout = true, bool targetElevated = false, bool selfElevated = false,
        bool excluded = false, bool composing = false, bool skipComposing = false,
        bool keyExcluded = false) => new()
    {
        Enabled = enabled, Injected = injected, Shift = shift,
        Ctrl = ctrl, Alt = alt, Win = win,
        LayoutSupported = layout, TargetElevated = targetElevated,
        CurrentProcessElevated = selfElevated, Excluded = excluded,
        ComposingLikely = composing, SkipDuringComposition = skipComposing,
        KeyExcluded = keyExcluded,
    };

    [Fact]
    public void Inject_WhenEnabledAndPlainPunctuation()
    {
        var p = new PunctuationConversionPolicy();
        var d = p.OnKeyDown(VKey.OemComma, Ctx(), out char ch);
        Assert.Equal(PunctuationDecision.Inject, d);
        Assert.Equal(',', ch);
    }

    [Fact]
    public void Shift_MapsToShiftedAscii()
    {
        var p = new PunctuationConversionPolicy();
        var d = p.OnKeyDown(VKey.OemComma, Ctx(shift: true), out char ch);
        Assert.Equal(PunctuationDecision.Inject, d);
        Assert.Equal('<', ch);
    }

    [Fact]
    public void Injected_PassThrough()
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemComma, Ctx(injected: true), out _));
    }

    [Fact]
    public void Disabled_PassThrough_ButSwallowedKeyStaysSwallowed()
    {
        var p = new PunctuationConversionPolicy();
        p.ConfirmInjected(VKey.OemComma);
        Assert.Equal(PunctuationDecision.SwallowOnly, p.OnKeyDown(VKey.OemComma, Ctx(enabled: false), out _));
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemPeriod, Ctx(enabled: false), out _));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void ModifierCombos_PassThrough(bool ctrl, bool alt, bool win)
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.Pass,
            p.OnKeyDown(VKey.OemComma, Ctx(ctrl: ctrl, alt: alt, win: win), out _));
    }

    [Fact]
    public void EnvironmentGates_PassThrough()
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemComma, Ctx(layout: false), out _));
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemComma, Ctx(excluded: true), out _));
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemComma, Ctx(targetElevated: true), out _));
        // 双方都提权时仍可注入
        Assert.Equal(PunctuationDecision.Inject, p.OnKeyDown(VKey.OemComma, Ctx(targetElevated: true, selfElevated: true), out _));
    }

    [Fact]
    public void Composing_CommitsThenInjects_UnlessSkipEnabled()
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.CommitAndInject,
            p.OnKeyDown(VKey.OemComma, Ctx(composing: true), out char ch));
        Assert.Equal(',', ch);
        Assert.Equal(PunctuationDecision.Pass,
            p.OnKeyDown(VKey.OemComma, Ctx(composing: true, skipComposing: true), out _));
        // 组词中 Shift+标点无法用 Shift+Space 提交，放行交给输入法
        Assert.Equal(PunctuationDecision.Pass,
            p.OnKeyDown(VKey.OemComma, Ctx(composing: true, shift: true), out _));
    }

    [Fact]
    public void Repeat_WhileSwallowed_DoesNotCommitAgain()
    {
        var p = new PunctuationConversionPolicy();
        p.ConfirmInjected(VKey.OemComma);
        var d = p.OnKeyDown(VKey.OemComma, Ctx(composing: true, shift: true), out char ch);
        Assert.Equal(PunctuationDecision.Inject, d);
        Assert.Equal('<', ch);
        // 已吞键在条件失效时只能吞掉，不能漏给目标
        Assert.Equal(PunctuationDecision.SwallowOnly, p.OnKeyDown(VKey.OemComma, Ctx(ctrl: true), out _));
    }

    [Fact]
    public void KeyUp_SwallowsOnce_ThenPasses()
    {
        var p = new PunctuationConversionPolicy();
        p.ConfirmInjected(VKey.OemComma);
        Assert.True(p.OnKeyUp(VKey.OemComma));
        Assert.False(p.OnKeyUp(VKey.OemComma));
        Assert.False(p.OnKeyUp(VKey.OemPeriod));
    }

    [Fact]
    public void UnconfirmedInjection_FallsBackToPassAndUpPasses()
    {
        var p = new PunctuationConversionPolicy();
        // 注入失败时不 Confirm：up 不被吞，下一次 down 仍按首次处理（组词中仍先提交）
        Assert.Equal(PunctuationDecision.Inject, p.OnKeyDown(VKey.OemComma, Ctx(), out _));
        Assert.False(p.OnKeyUp(VKey.OemComma));
        Assert.Equal(PunctuationDecision.CommitAndInject, p.OnKeyDown(VKey.OemComma, Ctx(composing: true), out _));
        // 已吞键的重复 down 在组词中不再重复提交；Shift 映射照常生效
        p.ConfirmInjected(VKey.OemComma);
        Assert.Equal(PunctuationDecision.Inject, p.OnKeyDown(VKey.OemComma, Ctx(composing: true, shift: true), out char ch));
        Assert.Equal('<', ch);
    }

    [Fact]
    public void KeyExcluded_PassesBothShiftStates()
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemPlus, Ctx(keyExcluded: true), out _));
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.OemPlus, Ctx(shift: true, keyExcluded: true), out _));
        // 非排除键仍正常转换，证明排除是按键级而非全局关闭
        Assert.Equal(PunctuationDecision.Inject, p.OnKeyDown(VKey.OemComma, Ctx(), out char ch));
        Assert.Equal(',', ch);
    }

    [Fact]
    public void KeyExcluded_UnmappedDigitStillPasses()
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(0x31, Ctx(shift: true, keyExcluded: true), out _));
    }

    [Fact]
    public void UnmappedKey_PassThrough()
    {
        var p = new PunctuationConversionPolicy();
        Assert.Equal(PunctuationDecision.Pass, p.OnKeyDown(VKey.K, Ctx(), out char ch));
        Assert.Equal('\0', ch);
    }

    [Fact]
    public void Reset_ClearsSwallowed()
    {
        var p = new PunctuationConversionPolicy();
        p.ConfirmInjected(VKey.OemComma);
        p.Reset();
        Assert.Equal(0, p.SwallowedCount);
        Assert.False(p.OnKeyUp(VKey.OemComma));
    }
}

public class TypingSettingsTests
{
    [Fact]
    public void Defaults_AreOffAndEmpty()
    {
        var s = AppSettings.CreateDefault();
        Assert.False(s.Typing.ForceEnglishPunctuation);
        Assert.False(s.Typing.SkipDuringImeComposition);
        Assert.Empty(s.Typing.ExcludeApps);
    }

    [Fact]
    public void Clone_CopiesTyping_DeepList()
    {
        var s = AppSettings.CreateDefault();
        s.Typing.ForceEnglishPunctuation = true;
        s.Typing.SkipDuringImeComposition = true;
        s.Typing.ExcludeApps.Add("game");
        var c = s.Clone();
        Assert.True(c.Typing.ForceEnglishPunctuation);
        Assert.True(c.Typing.SkipDuringImeComposition);
        c.Typing.ExcludeApps.Add("other");
        Assert.Single(s.Typing.ExcludeApps);
    }

    [Fact]
    public void JsonRoundTrip_PreservesTyping()
    {
        var s = AppSettings.CreateDefault();
        s.Typing.ForceEnglishPunctuation = true;
        s.Typing.SkipDuringImeComposition = true;
        s.Typing.ExcludeApps.Add("notepad");
        string json = JsonSerializer.Serialize(s);
        var back = JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.True(back.Typing.ForceEnglishPunctuation);
        Assert.True(back.Typing.SkipDuringImeComposition);
        Assert.Contains("notepad", back.Typing.ExcludeApps);
        Assert.Equal(json, JsonSerializer.Serialize(back));
    }

    [Fact]
    public void LegacyJson_WithoutTyping_UsesDefaults()
    {
        var back = JsonSerializer.Deserialize<AppSettings>("{\"SchemaVersion\":2}")!;
        Assert.NotNull(back.Typing);
        Assert.False(back.Typing.ForceEnglishPunctuation);
        Assert.Empty(back.Typing.ExcludeApps);
    }

    [Fact]
    public void ClampValues_CleansTypingExcludeApps()
    {
        var s = AppSettings.CreateDefault();
        s.Typing.ExcludeApps.AddRange(["", "  Game  ", "game", "  "]);
        s.ClampValues();
        Assert.Single(s.Typing.ExcludeApps);
        Assert.Equal("Game", s.Typing.ExcludeApps[0]);
    }

    [Fact]
    public void ClampValues_CleansExcludedKeys()
    {
        var s = AppSettings.CreateDefault();
        s.Typing.ExcludedKeys.AddRange([VKey.OemPlus, 0x31, VKey.OemPlus, VKey.K, 9999]);
        s.ClampValues();
        Assert.Equal([VKey.OemPlus, 0x31], s.Typing.ExcludedKeys);
    }

    [Fact]
    public void Clone_CopiesExcludedKeys_Deeply()
    {
        var s = AppSettings.CreateDefault();
        s.Typing.ExcludedKeys.Add(VKey.OemPlus);
        var c = s.Clone();
        Assert.Equal([VKey.OemPlus], c.Typing.ExcludedKeys);
        c.Typing.ExcludedKeys.Add(VKey.OemComma);
        Assert.Single(s.Typing.ExcludedKeys);
    }

    [Fact]
    public void JsonRoundTrip_PreservesExcludedKeys()
    {
        var s = AppSettings.CreateDefault();
        s.Typing.ExcludedKeys.AddRange([VKey.OemPlus, 0x31]);
        string json = JsonSerializer.Serialize(s);
        var back = JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.Equal([VKey.OemPlus, 0x31], back.Typing.ExcludedKeys);
    }

    [Fact]
    public void LegacyJson_WithoutExcludedKeys_UsesEmpty()
    {
        var back = JsonSerializer.Deserialize<AppSettings>("{\"SchemaVersion\":2}")!;
        Assert.NotNull(back.Typing.ExcludedKeys);
        Assert.Empty(back.Typing.ExcludedKeys);
    }
}
