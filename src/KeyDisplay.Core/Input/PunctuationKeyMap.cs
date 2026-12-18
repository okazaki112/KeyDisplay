namespace KeyDisplay.Core.Input;

/// <summary>
/// 强制英文标点：主键盘标点/符号键的 VK + Shift → ASCII 映射（US 布局口径）。
/// 纯函数、无平台状态；不覆盖字母、空格、小键盘与无 Shift 数字。
/// </summary>
public static class PunctuationKeyMap
{
    /// <summary>是否为主键盘标点/符号键（不含 Shift+数字行；供组合态启发式判定用）。</summary>
    public static bool IsPunctuationKey(int vk) => vk is
        VKey.Oem1 or VKey.OemPlus or VKey.OemComma or VKey.OemMinus or VKey.OemPeriod
        or VKey.Oem2 or VKey.Oem3 or VKey.Oem4 or VKey.Oem5 or VKey.Oem6 or VKey.Oem7
        or VKey.Oem102;

    /// <summary>是否为本模块可转换的按键（标点键 + Shift+数字行）；供排除表清洗与候选枚举。</summary>
    public static bool IsConvertibleVk(int vk) => IsPunctuationKey(vk) || vk is >= 0x30 and <= 0x39;

    /// <summary>全部可转换 vk，按 US 键盘顺序；供设置页预设「全部」候选。</summary>
    public static IReadOnlyList<int> AllConvertibleVks { get; } = new[]
    {
        0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39,
        VKey.OemMinus, VKey.OemPlus, VKey.Oem4, VKey.Oem6, VKey.Oem5,
        VKey.Oem1, VKey.Oem7, VKey.OemComma, VKey.OemPeriod, VKey.Oem2,
        VKey.Oem3, VKey.Oem102,
    };

    /// <summary>常见翻页键预设：= - [ ] , .（覆盖主流中文输入法翻页键位）。</summary>
    public static IReadOnlyList<int> CommonPagingVks { get; } = new[]
    {
        VKey.OemPlus, VKey.OemMinus, VKey.Oem4, VKey.Oem6, VKey.OemComma, VKey.OemPeriod,
    };

    /// <summary>取按键在 US 布局的显示标签（无 Shift 态），供设置页列表呈现。</summary>
    public static string GetKeyLabel(int vk) => vk switch
    {
        VKey.Oem1 => ";", VKey.OemPlus => "=", VKey.OemComma => ",", VKey.OemMinus => "-",
        VKey.OemPeriod => ".", VKey.Oem2 => "/", VKey.Oem3 => "`", VKey.Oem4 => "[",
        VKey.Oem5 => "\\", VKey.Oem6 => "]", VKey.Oem7 => "'", VKey.Oem102 => "\\",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        _ => $"VK({vk:X2})",
    };

    /// <summary>
    /// 取该键在 US 布局下的 ASCII 标点；Shift+数字行映射为 !@#$%^&*()，无 Shift 数字不映射。
    /// </summary>
    public static bool TryGetAscii(int vk, bool shift, out char ascii)
    {
        ascii = '\0';
        if (shift && vk is >= 0x30 and <= 0x39)
        {
            ascii = vk switch
            {
                0x30 => ')', // 0
                0x31 => '!', // 1
                0x32 => '@', // 2
                0x33 => '#', // 3
                0x34 => '$', // 4
                0x35 => '%', // 5
                0x36 => '^', // 6
                0x37 => '&', // 7
                0x38 => '*', // 8
                0x39 => '(', // 9
                _ => '\0',
            };
            return true;
        }

        switch (vk)
        {
            case VKey.Oem3: ascii = shift ? '~' : '`'; return true;
            case VKey.OemMinus: ascii = shift ? '_' : '-'; return true;
            case VKey.OemPlus: ascii = shift ? '+' : '='; return true;
            case VKey.Oem4: ascii = shift ? '{' : '['; return true;
            case VKey.Oem6: ascii = shift ? '}' : ']'; return true;
            case VKey.Oem5: ascii = shift ? '|' : '\\'; return true;
            case VKey.Oem102: ascii = shift ? '|' : '\\'; return true;
            case VKey.Oem1: ascii = shift ? ':' : ';'; return true;
            case VKey.Oem7: ascii = shift ? '"' : '\''; return true;
            case VKey.OemComma: ascii = shift ? '<' : ','; return true;
            case VKey.OemPeriod: ascii = shift ? '>' : '.'; return true;
            case VKey.Oem2: ascii = shift ? '?' : '/'; return true;
            default: return false;
        }
    }
}
