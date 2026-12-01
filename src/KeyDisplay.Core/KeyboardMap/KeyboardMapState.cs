namespace KeyDisplay.Core.KeyboardMap;

/// <summary>
/// 键盘视图按下状态（纯状态容器）。
/// 注意：视图直接反映物理按住状态（含无修饰普通键），与徽章流的过滤策略互不影响。
/// </summary>
public sealed class KeyboardMapState
{
    private readonly HashSet<int> _pressed = [];

    public event Action? Changed;

    public bool IsPressed(int vk) => _pressed.Contains(vk);

    public void Down(int vk, bool injected)
    {
        if (injected) return;
        if (_pressed.Add(vk))
            Changed?.Invoke();
    }

    public void Up(int vk)
    {
        if (_pressed.Remove(vk))
            Changed?.Invoke();
    }

    public void Reset()
    {
        if (_pressed.Count == 0) return;
        _pressed.Clear();
        Changed?.Invoke();
    }
}
