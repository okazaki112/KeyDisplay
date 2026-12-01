using System.Linq;
using KeyDisplay.Core.Input;

namespace KeyDisplay.Core.Combos;

/// <summary>ComboEngine 行为开关（纯值）。</summary>
public sealed record EngineFlags
{
    /// <summary>修饰键单独轻点是否出徽章（如只按 Esc 前的 Ctrl）。</summary>
    public bool ShowModifierTap { get; init; } = true;
    /// <summary>长按自动-repeat 是否重复出徽章（false=首次按下出一次）。</summary>
    public bool ShowKeyRepeat { get; init; } = false;
    /// <summary>拖拽判定阈值（tick 内累计移动距离，像素由调用方保证同一坐标系）。</summary>
    public int DragThresholdUnits { get; init; } = 24;
    /// <summary>滚轮节流窗口（同向滚动在此期间只保留一条）。</summary>
    public long WheelThrottleTicks { get; init; } = 250;
    /// <summary>拖拽期间抬起鼠标是否不再补发单击徽章（单击徽章在按下瞬间已发）。</summary>
    public bool ShowMouseClicks { get; init; } = true;
    public bool ShowMouseWheel { get; init; } = true;
    public bool ShowMouseDrag { get; init; } = true;
}

/// <summary>
/// 组合键装配状态机：把原始键鼠事件折算成 <see cref="KeyCombo"/>。
/// 纯逻辑：时钟与注入标记由调用方传入；过滤出的注入事件（模拟按键/远程输入）直接忽略。
/// </summary>
public sealed class ComboEngine
{
    private readonly EngineFlags _flags;
    private readonly HashSet<int> _pressedModifiers = new();   // 归一化 vk
    private readonly HashSet<int> _dirtyModifiers = new();     // 本窗口内曾参与过组合的修饰键
    private readonly HashSet<int> _pressedKeys = new();        // 非修饰键
    private readonly Dictionary<MouseButton, long> _buttons = new();
    private readonly Dictionary<MouseButton, int> _dragAccum = new();
    private readonly Dictionary<MouseButton, bool> _dragEmitted = new();
    private long _nextId = 1;
    private int _lastWheelSign;
    private long _lastWheelTick = -1000; // 防 TickCount 减法溢出（见 MouseHookService 同款教训）

    public ComboEngine(EngineFlags? flags = null)
    {
        _flags = flags ?? new EngineFlags();
    }

    /// <summary>组合产出回调（在调用线程同步触发）。</summary>
    public event Action<KeyCombo>? ComboProduced;

    public int PressedKeyCount => _pressedKeys.Count;
    public int PressedModifierCount => _pressedModifiers.Count;

    // ── 键盘 ──

    public void KeyDown(int vk, bool injected, long tick)
    {
        if (injected) return; // 注入键不显示（隐私与自激防线）
        int norm = VKey.Normalize(vk);

        if (KeyCatalog.IsModifier(norm))
        {
            if (!_pressedModifiers.Add(norm))
                return; // 修饰键 auto-repeat：忽略
            _dirtyModifiers.Remove(norm);
            return;
        }

        bool isRepeat = !_pressedKeys.Add(norm);
        // v1.0.10 F08：未上屏的重复不应把修饰键标脏（脏=已出现在可见组合里）
        if (isRepeat && !_flags.ShowKeyRepeat)
            return;

        Emit(isRepeat ? ComboOrigin.KeyRepeat : ComboOrigin.KeyPress,
            new ComboToken(norm, KeyCatalog.GetName(norm), ComboTokenKind.Key), tick);
    }

    public void KeyUp(int vk, long tick)
    {
        int norm = VKey.Normalize(vk);

        if (KeyCatalog.IsModifier(norm))
        {
            bool wasPressed = _pressedModifiers.Remove(norm);
            bool wasDirty = _dirtyModifiers.Contains(norm);
            _dirtyModifiers.Remove(norm);
            if (wasPressed && wasDirty == false && _pressedKeys.Count == 0 && _flags.ShowModifierTap)
            {
                Emit(ComboOrigin.ModifierTap,
                    new ComboToken(norm, KeyCatalog.GetName(norm), ComboTokenKind.Modifier), tick);
            }
            return;
        }

        _pressedKeys.Remove(norm);
    }

    public void Reset()
    {
        _pressedModifiers.Clear();
        _dirtyModifiers.Clear();
        _pressedKeys.Clear();
        _buttons.Clear();
        _dragAccum.Clear();
        _dragEmitted.Clear();
        _lastWheelSign = 0;
        _lastWheelTick = -1000;
    }

    // ── 鼠标 ──

    public void MouseDown(MouseButton button, bool injected, long tick)
    {
        if (injected) return;
        _buttons[button] = tick;
        _dragAccum[button] = 0;
        _dragEmitted[button] = false;
        if (!_flags.ShowMouseClicks) return; // v1.0.10 F08：关掉点击徽章就不该影响修饰键单按
        Emit(ComboOrigin.MouseClick,
            new ComboToken((int)button, MouseButtonNames.Get(button), ComboTokenKind.Mouse), tick);
    }

    public void MouseUp(MouseButton button, long tick)
    {
        _buttons.Remove(button);
        _dragAccum.Remove(button);
        _dragEmitted.Remove(button);
        _ = tick;
    }

    /// <summary>按住状态下的累计位移（调用方只在有按下键且超过采样阈值时转发，控制频率）。</summary>
    public void MouseMoveDelta(int distanceUnits, long tick)
    {
        if (!_flags.ShowMouseDrag) return;
        foreach (var btn in _buttons.Keys.ToList())
        {
            if (_dragEmitted.GetValueOrDefault(btn)) continue;
            int accum = _dragAccum.GetValueOrDefault(btn) + distanceUnits;
            _dragAccum[btn] = accum;
            if (accum < _flags.DragThresholdUnits) continue;
            _dragEmitted[btn] = true;
            Emit(ComboOrigin.MouseDrag,
                new ComboToken((int)btn, MouseButtonNames.Get(btn) + "拖拽", ComboTokenKind.Mouse), tick);
        }
    }

    /// <summary>
    /// 滚轮。delta&gt;0 向上。同向节流窗口内合并。
    /// v1.0.10 F08：返回本次是否通过节流，供动画与徽章共用同一个节流窗口；
    /// 返回 true 不代表一定产出徽章（徽章可能被 ShowMouseWheel 关闭）。
    /// </summary>
    public bool MouseWheel(int delta, bool injected, long tick)
    {
        if (injected || delta == 0) return false;
        int sign = Math.Sign(delta);
        if (sign == _lastWheelSign && tick - _lastWheelTick <= _flags.WheelThrottleTicks && _flags.WheelThrottleTicks > 0)
            return false;
        _lastWheelSign = sign;
        _lastWheelTick = tick;
        if (!_flags.ShowMouseWheel) return true;
        Emit(ComboOrigin.MouseWheel,
            new ComboToken(sign, sign > 0 ? "滚轮↑" : "滚轮↓", ComboTokenKind.Mouse), tick);
        return true;
    }

    // ── 内部 ──

    private void MarkModifiersDirty()
    {
        foreach (var m in _pressedModifiers)
            _dirtyModifiers.Add(m);
    }

    private void Emit(ComboOrigin origin, ComboToken actionToken, long tick)
    {
        // v1.0.10 F08：只有真正上屏的组合才标脏，所有产出点统一走这里
        MarkModifiersDirty();
        var tokens = new List<ComboToken>(4);
        // 修饰键按 Ctrl→Alt→Shift→Win 固定顺序排列
        foreach (var m in _pressedModifiers.OrderBy(KeyCatalog.ModifierRank))
            tokens.Add(new ComboToken(m, KeyCatalog.GetName(m), ComboTokenKind.Modifier));
        tokens.Add(actionToken);

        ComboProduced?.Invoke(new KeyCombo
        {
            Id = _nextId++,
            Tokens = tokens,
            Origin = origin,
            Tick = tick,
        });
    }
}
