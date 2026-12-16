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
