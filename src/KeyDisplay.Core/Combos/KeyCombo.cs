namespace KeyDisplay.Core.Combos;

/// <summary>组合键中的一个令牌（一个修饰键或一个动作键/鼠标动作）。</summary>
public sealed record ComboToken(int Code, string Display, ComboTokenKind Kind)
{
    public bool IsModifier => Kind == ComboTokenKind.Modifier;
}

public enum ComboTokenKind
{
    Modifier,
    Key,
    Mouse,
}

public enum MouseButton
{
    Left = 0,
    Right = 1,
    Middle = 2,
    X1 = 3,
    X2 = 4,
}

public static class MouseButtonNames
{
    public static string Get(MouseButton b) => b switch
    {
        MouseButton.Left => "左键",
        MouseButton.Right => "右键",
        MouseButton.Middle => "中键",
        MouseButton.X1 => "侧键1",
        MouseButton.X2 => "侧键2",
        _ => "鼠标",
    };
}

public enum ComboOrigin
{
    /// <summary>普通键（含修饰组合）按下。</summary>
    KeyPress,
    /// <summary>修饰键单独轻点（按下后未组合其他键即抬起）。</summary>
    ModifierTap,
    /// <summary>鼠标单击。</summary>
    MouseClick,
    /// <summary>鼠标滚轮。</summary>
    MouseWheel,
    /// <summary>鼠标拖拽（按住并移动超阈值）。</summary>
    MouseDrag,
    /// <summary>按键长按重复（可选展示）。</summary>
    KeyRepeat,
}

/// <summary>一次完整的键鼠动作展示单元。</summary>
public sealed record KeyCombo
{
    public required long Id { get; init; }
    public required IReadOnlyList<ComboToken> Tokens { get; init; }
    public required ComboOrigin Origin { get; init; }
    /// <summary>引擎内部时间刻度（来自事件注入方，不读系统时钟，保证确定性可测）。</summary>
    public required long Tick { get; init; }

    public bool HasModifier
    {
        get
        {
            foreach (var t in Tokens)
                if (t.IsModifier) return true;
            return false;
        }
    }

    public string GetText(string separator = "+")
    {
        var sb = new System.Text.StringBuilder();
        foreach (var t in Tokens)
        {
            if (sb.Length > 0) sb.Append(separator);
            sb.Append(t.Display);
        }
        return sb.ToString();
    }

    /// <summary>过滤用规范化文本：小写、+ 连接。</summary>
    public string GetNormalizedText() => GetText("+").ToLowerInvariant();
}
