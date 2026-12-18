namespace KeyDisplay.Core.Input;

/// <summary>标点转换的按键决策（纯值）。</summary>
public enum PunctuationDecision
{
    /// <summary>放行原键。</summary>
    Pass = 0,
    /// <summary>吞掉原键但不注入（已吞过 down 的键在关闭/条件失效时保持配对，避免目标出现孤立按键）。</summary>
    SwallowOnly = 1,
    /// <summary>注入 ASCII 标点并吞掉原键。</summary>
    Inject = 2,
    /// <summary>先发空格提交输入法组词，再注入 ASCII 标点并吞掉原键。</summary>
    CommitAndInject = 3,
}

/// <summary>一次按键的转换上下文（由钩子层探测后填入，纯数据）。</summary>
public readonly record struct PunctuationConversionContext
{
    public bool Enabled { get; init; }
    public bool Injected { get; init; }
    public bool Shift { get; init; }
    public bool Ctrl { get; init; }
    public bool Alt { get; init; }
    public bool Win { get; init; }
    public bool LayoutSupported { get; init; }
    public bool TargetElevated { get; init; }
    public bool CurrentProcessElevated { get; init; }
    public bool Excluded { get; init; }
    /// <summary>输入法组词中（钩子层按 IME 开启状态 + 键序启发式判定）。</summary>
    public bool ComposingLikely { get; init; }
    /// <summary>兼容开关：组词中直接放行（交给输入法，可能输出中文标点）。</summary>
    public bool SkipDuringComposition { get; init; }
    /// <summary>该物理键被用户列入排除表：永不转换，放行原键。</summary>
    public bool KeyExcluded { get; init; }
}

/// <summary>
/// 强制英文标点的按键状态机（纯逻辑、可单测）：
/// 决定每个标点键是放行、吞掉还是注入；维护已吞 down 的键集合以保证 up 配对。
/// 注入动作由调用方执行，成功后再 ConfirmInjected 登记。
/// </summary>
public sealed class PunctuationConversionPolicy
{
    private readonly HashSet<int> _swallowed = new();

    public int SwallowedCount => _swallowed.Count;

    public bool IsSwallowed(int vk) => _swallowed.Contains(vk);

    /// <summary>按键按下决策。仅当返回 Inject/CommitAndInject 时 ascii 有效。</summary>
    public PunctuationDecision OnKeyDown(int vk, in PunctuationConversionContext ctx, out char ascii)
    {
        ascii = '\0';
        if (ctx.Injected) return PunctuationDecision.Pass;

        bool already = _swallowed.Contains(vk);
        if (!ctx.Enabled)
            return already ? PunctuationDecision.SwallowOnly : PunctuationDecision.Pass;

        bool canConvert = !ctx.KeyExcluded
                          && !ctx.Ctrl && !ctx.Alt && !ctx.Win
                          && ctx.LayoutSupported
                          && !ctx.Excluded
                          && !(ctx.TargetElevated && !ctx.CurrentProcessElevated)
                          && PunctuationKeyMap.TryGetAscii(vk, ctx.Shift, out ascii);
        if (!canConvert)
            return already ? PunctuationDecision.SwallowOnly : PunctuationDecision.Pass;

        // 长按重复：已吞过 down 的键继续按当前 Shift 映射注入，但不再重复提交组词。
        if (already) return PunctuationDecision.Inject;

        if (ctx.ComposingLikely)
        {
            if (ctx.SkipDuringComposition) return PunctuationDecision.Pass;
            // 组词中按住 Shift 时无法用空格提交候选（Shift+Space 被输入法占用），放行交给输入法提交
            if (ctx.Shift) return PunctuationDecision.Pass;
            return PunctuationDecision.CommitAndInject;
        }

        return PunctuationDecision.Inject;
    }

    /// <summary>注入成功后登记该键：后续重复 down 继续转换，up 将被吞掉。</summary>
    public void ConfirmInjected(int vk) => _swallowed.Add(vk);

    /// <summary>按键抬起：返回 true 表示该 up 应被吞掉。</summary>
    public bool OnKeyUp(int vk) => _swallowed.Remove(vk);

    public void Reset() => _swallowed.Clear();
}
