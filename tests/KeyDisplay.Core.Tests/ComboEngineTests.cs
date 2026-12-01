using KeyDisplay.Core.Combos;
using KeyDisplay.Core.Input;
using Xunit;

namespace KeyDisplay.Core.Tests;

public class ComboEngineTests
{
    private static (ComboEngine engine, List<KeyCombo> output) New(EngineFlags? flags = null)
    {
        var e = new ComboEngine(flags);
        var list = new List<KeyCombo>();
        e.ComboProduced += list.Add;
        return (e, list);
    }

    [Fact]
    public void CtrlK_ProducesSingleCombo_WithModifierOrder()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LControl, false, 0);
        e.KeyDown(VKey.K, false, 10);
        Assert.Single(outList);
        Assert.Equal("Ctrl+K", outList[0].GetText());
        Assert.Equal(ComboOrigin.KeyPress, outList[0].Origin);
        e.KeyUp(VKey.K, 20);
        e.KeyUp(VKey.LControl, 30);
        Assert.Single(outList); // 修饰键抬起不补发（曾参与组合）
    }

    [Fact]
    public void Modifiers_SortedByCanonicalOrder_RegardlessOfPressOrder()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LWin, false, 0);
        e.KeyDown(VKey.LShift, false, 1);
        e.KeyDown(VKey.LMenu, false, 2);
        e.KeyDown(VKey.LControl, false, 3);
        e.KeyDown(VKey.S, false, 4);
        Assert.Equal("Ctrl+Alt+Shift+Win+S", outList[^1].GetText());
    }

    [Fact]
    public void BareKey_StillProduced_FilterIsSeparateConcern()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.A, false, 0);
        Assert.Single(outList);
        Assert.Equal("A", outList[0].GetText());
        Assert.False(outList[0].HasModifier);
    }

    [Fact]
    public void AutoRepeat_Suppressed_ByDefault()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.A, false, 0);
        e.KeyDown(VKey.A, false, 33);
        e.KeyDown(VKey.A, false, 66);
        Assert.Single(outList);
    }

    [Fact]
    public void AutoRepeat_EmitsWhenEnabled()
    {
        var (e, outList) = New(new EngineFlags { ShowKeyRepeat = true });
        e.KeyDown(VKey.A, false, 0);
        e.KeyDown(VKey.A, false, 33);
        Assert.Equal(2, outList.Count);
        Assert.Equal(ComboOrigin.KeyRepeat, outList[1].Origin);
    }

    [Fact]
    public void RePressSameKey_AfterRelease_EmitsAgain()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.A, false, 0);
        e.KeyUp(VKey.A, 10);
        e.KeyDown(VKey.A, false, 20);
        Assert.Equal(2, outList.Count);
    }

    [Fact]
    public void ModifierTap_EmitsOnRelease()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LControl, false, 0);
        Assert.Empty(outList);
        e.KeyUp(VKey.LControl, 10);
        Assert.Single(outList);
        Assert.Equal("Ctrl", outList[0].GetText());
        Assert.Equal(ComboOrigin.ModifierTap, outList[0].Origin);
    }

    [Fact]
    public void ModifierTap_SuppressedWhenDisabled()
    {
        var (e, outList) = New(new EngineFlags { ShowModifierTap = false });
        e.KeyDown(VKey.LControl, false, 0);
        e.KeyUp(VKey.LControl, 10);
        Assert.Empty(outList);
    }

    // 负样例：注入事件（模拟按键/远程输入）不得产生任何展示
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InjectedEvents_NeverProduce(bool injected)
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LControl, injected, 0);
        e.KeyDown(VKey.K, injected, 10);
        e.MouseWheel(120, injected, 20);
        e.MouseDown(MouseButton.Left, injected, 30);
        Assert.Equal(injected ? 0 : 3, outList.Count); // 非注入：Ctrl+K、滚轮、左键各一条
    }

    [Fact]
    public void CtrlClick_ComboCombinesModifierAndMouse()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LControl, false, 0);
        e.MouseDown(MouseButton.Left, false, 10);
        Assert.Equal("Ctrl+左键", outList[^1].GetText());
    }

    [Fact]
    public void WheelBadge_Off_DoesNotAffectClickBadge()
    {
        var (e, outList) = New(new EngineFlags { ShowMouseWheel = false });
        e.MouseWheel(120, false, 0);
        Assert.Empty(outList);
        e.MouseDown(MouseButton.Left, false, 10);
        Assert.Single(outList);
        Assert.Equal("左键", outList[0].GetText());
    }

    [Fact]
    public void Wheel_ThrottleResult_WorksEvenWhenBadgeDisabled()
    {
        // v1.0.10 F08：动画与徽章共用节流结果；关徽章不能让动画失去节流
        var (e, outList) = New(new EngineFlags { ShowMouseWheel = false });
        Assert.True(e.MouseWheel(120, false, 0));
        Assert.False(e.MouseWheel(120, false, 100));   // 节流窗口内
        Assert.True(e.MouseWheel(120, false, 400));   // 窗口后
        Assert.Empty(outList);
    }

    [Fact]
    public void Wheel_ThrottlesSameDirection()
    {
        var (e, outList) = New();
        e.MouseWheel(120, false, 0);
        e.MouseWheel(120, false, 100);   // 节流窗口内
        e.MouseWheel(120, false, 400);   // 窗口后
        e.MouseWheel(-120, false, 450);  // 变向立即
        Assert.Equal(3, outList.Count);
        Assert.Equal("滚轮↑", outList[0].Tokens[0].Display);
        Assert.Equal("滚轮↓", outList[^1].Tokens[0].Display);
    }

    [Fact]
    public void Drag_EmitsOncePastThreshold()
    {
        var (e, outList) = New();
        e.MouseDown(MouseButton.Left, false, 0);              // 出"左键"
        e.MouseMoveDelta(10, 20);
        e.MouseMoveDelta(10, 30);                            // 累计 20 <24
        Assert.Single(outList);
        e.MouseMoveDelta(10, 40);                            // 24 → 出"左键拖拽"
        Assert.Equal(2, outList.Count);
        Assert.Equal(ComboOrigin.MouseDrag, outList[1].Origin);
        e.MouseMoveDelta(50, 60);                            // 同一次拖拽不再重复
        Assert.Equal(2, outList.Count);
        e.MouseUp(MouseButton.Left, 80);
        e.MouseDown(MouseButton.Left, false, 90);
        Assert.Equal(3, outList.Count);                      // 新按下重新可拖
    }

    [Fact]
    public void Ids_AreMonotonic()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.A, false, 0);
        e.KeyUp(VKey.A, 1);
        e.KeyDown(VKey.B, false, 2);
        Assert.True(outList[1].Id > outList[0].Id);
    }

    [Fact]
    public void Reset_ClearsAllState()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LControl, false, 0);
        e.Reset();
        e.KeyDown(VKey.K, false, 10);
        Assert.Equal("K", outList[0].GetText()); // 无 Ctrl 前缀
    }

    [Fact]
    public void BothShifts_KeepSingleLogicalModifier()
    {
        var (e, outList) = New();
        e.KeyDown(VKey.LShift, false, 0);
        e.KeyDown(VKey.RShift, false, 1);
        e.KeyDown(VKey.Tab, false, 2);
        Assert.Equal("Shift+Tab", outList[^1].GetText()); // 归一化后不出现两个 Shift
    }
}
