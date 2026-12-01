using System.Text.Json;
using KeyDisplay.Core.Config;
using Xunit;

namespace KeyDisplay.Core.Tests;

/// <summary>v1.0.6 新手引导相关 Core 契约：GuideShown 持久化语义 + 预设 id 归一。</summary>
public class GuideStateTests
{
    [Fact]
    public void Default_GuideShown_IsFalse_SoFirstLaunchTriggers()
    {
        Assert.False(AppSettings.CreateDefault().GuideShown);
    }

    [Fact]
    public void GuideShown_Survives_Clone_And_JsonRoundTrip()
    {
        var s = AppSettings.CreateDefault();
        s.GuideShown = true;
        Assert.True(s.Clone().GuideShown);
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!;
        Assert.True(back.GuideShown);
    }

    /// <summary>负样例：升级前的旧 settings.json 没有该字段，必须默认未引导（首启补弹一次）。</summary>
    [Fact]
    public void OldConfig_Without_GuideShown_Field_Defaults_To_False()
    {
        var back = JsonSerializer.Deserialize<AppSettings>("{\"SchemaVersion\":1}")!;
        Assert.False(back.GuideShown);
    }

    [Theory]
    [InlineData("midnight", "obsidian")]
    [InlineData("DAYBREAK", "frost")]
    [InlineData("outline", "ink")]
    [InlineData("neon", "arcade")]
    [InlineData("obsidian", "obsidian")]
    [InlineData("whatever", "obsidian")] // 未知 id 回落，不抛错
    [InlineData("", "obsidian")]
    [InlineData(null, "obsidian")]
    public void ResolveId_Normalizes_Legacy_And_Unknown(string? input, string expect)
        => Assert.Equal(expect, StylePresets.ResolveId(input));
}
