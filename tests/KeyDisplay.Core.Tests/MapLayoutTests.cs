using KeyDisplay.Core.Config;
using Xunit;

namespace KeyDisplay.Core.Tests;

public class MapLayoutTests
{
    [Fact]
    public void MapLayoutDefaults_FollowBadge()
    {
        var s = AppSettings.CreateDefault();
        Assert.Null(s.Layout.MapAnchor);
        Assert.Null(s.Layout.MapMarginH);
        Assert.Null(s.Layout.MapMarginV);
        Assert.Null(s.Layout.MapScalePercent);
        Assert.Null(s.Layout.MapOpacityPercent);
    }

    [Fact]
    public void ClampValues_InvalidMapFields_ResetToNull()
    {
        var s = AppSettings.CreateDefault();
        s.Layout.MapAnchor = (ScreenAnchor)99;
        s.Layout.MapMarginH = -1;
        s.Layout.MapMarginV = 99999;
        s.Layout.MapScalePercent = 1;
        s.Layout.MapOpacityPercent = 5;
        s.ClampValues();
        Assert.Null(s.Layout.MapAnchor);
        Assert.Null(s.Layout.MapMarginH);
        Assert.Null(s.Layout.MapMarginV);
        Assert.Null(s.Layout.MapScalePercent);
        Assert.Null(s.Layout.MapOpacityPercent);
    }

    /// <summary>v1.0.6：键盘视图独立缩放下限开放到 20%（边界正负样例）。</summary>
    [Fact]
    public void ClampValues_MapScale_Boundary20_Kept_19_Reset()
    {
        var s = AppSettings.CreateDefault();
        s.Layout.MapScalePercent = 20;
        s.ClampValues();
        Assert.Equal(20, s.Layout.MapScalePercent);
        s.Layout.MapScalePercent = 19;
        s.ClampValues();
        Assert.Null(s.Layout.MapScalePercent);
    }

    [Fact]
    public void ClampValues_ValidMapFields_Preserved()
    {
        var s = AppSettings.CreateDefault();
        s.Layout.MapAnchor = ScreenAnchor.TopRight;
        s.Layout.MapMarginH = 120;
        s.Layout.MapMarginV = 45;
        s.Layout.MapScalePercent = 150;
        s.Layout.MapOpacityPercent = 55;
        s.ClampValues();
        Assert.Equal(ScreenAnchor.TopRight, s.Layout.MapAnchor);
        Assert.Equal(120, s.Layout.MapMarginH);
        Assert.Equal(45, s.Layout.MapMarginV);
        Assert.Equal(150, s.Layout.MapScalePercent);
        Assert.Equal(55, s.Layout.MapOpacityPercent);
    }

    /// <summary>用户报告：每次打开设置窗键盘布局被重置。此测试锁定配置往返链不丢字段。</summary>
    [Fact]
    public void MapLayout_SurvivesCloneAndJsonRoundTrip()
    {
        var s = AppSettings.CreateDefault();
        s.Layout.MapAnchor = ScreenAnchor.TopLeft;
        s.Layout.MapMarginH = 88;
        s.Layout.MapMarginV = 33;
        s.Layout.MapScalePercent = 175;
        s.Layout.MapOpacityPercent = 44;

        // LivePreview / UpdateSettings 使用 Clone()
        var cloned = s.Clone();
        Assert.Equal(ScreenAnchor.TopLeft, cloned.Layout.MapAnchor);
        Assert.Equal(88, cloned.Layout.MapMarginH);
        Assert.Equal(33, cloned.Layout.MapMarginV);
        Assert.Equal(175, cloned.Layout.MapScalePercent);
        Assert.Equal(44, cloned.Layout.MapOpacityPercent);

        // 保存 / 重开走 JSON 持久化
        string json = System.Text.Json.JsonSerializer.Serialize(cloned);
        var reloaded = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
        reloaded.ClampValues();
        Assert.Equal(ScreenAnchor.TopLeft, reloaded.Layout.MapAnchor);
        Assert.Equal(88, reloaded.Layout.MapMarginH);
        Assert.Equal(33, reloaded.Layout.MapMarginV);
        Assert.Equal(175, reloaded.Layout.MapScalePercent);
        Assert.Equal(44, reloaded.Layout.MapOpacityPercent);
    }
}
