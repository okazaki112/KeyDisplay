using KeyDisplay.Core.Input;

namespace KeyDisplay.Core.Hotkey;

/// <summary>
/// 全局热键描述。Flag 值与 Win32 MOD_* 常量一致（ALT=1 CONTROL=2 SHIFT=4 WIN=8），
/// Core 不依赖平台，Infra 直接强转使用。
/// </summary>
public readonly record struct HotkeySpec(HotkeyMods Mods, int Vk)
{
    public bool HasAnyStandardMod => (Mods & (HotkeyMods.Alt | HotkeyMods.Control | HotkeyMods.Shift)) != 0;

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Mods.HasFlag(HotkeyMods.Control)) parts.Add("Ctrl");
        if (Mods.HasFlag(HotkeyMods.Alt)) parts.Add("Alt");
        if (Mods.HasFlag(HotkeyMods.Shift)) parts.Add("Shift");
        if (Mods.HasFlag(HotkeyMods.Win)) parts.Add("Win");
        parts.Add(KeyCatalog.GetName(Vk));
        return string.Join("+", parts);
    }
}

[Flags]
public enum HotkeyMods
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>"Ctrl+Alt+K" ⇄ <see cref="HotkeySpec"/> 纯解析（可测，非法输入返回原因）。</summary>
public static class HotkeyParser
{
    /// <summary>
    /// 解析失败情形：空、未知键名、无动作键、重复修饰键、
    /// 仅 Win 修饰（与系统开始菜单冲突，RegisterHotKey 实际不可用）。
    /// </summary>
    public static bool TryParse(string text, out HotkeySpec spec, out string? error)
    {
        spec = default;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "热键为空";
            return false;
        }

        HotkeyMods mods = HotkeyMods.None;
        int vk = 0;
        int keyCount = 0;

        foreach (var raw in text.Split('+', '＋'))
        {
            string part = raw.Trim();
            if (part.Length == 0)
            {
                error = "含有空的键位段";
                return false;
            }
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    mods |= HotkeyMods.Control; continue;
                case "alt":
                    mods |= HotkeyMods.Alt; continue;
                case "shift":
                    mods |= HotkeyMods.Shift; continue;
                case "win" or "meta" or "super":
                    mods |= HotkeyMods.Win; continue;
            }
            if (!KeyCatalog.TryNameToVk(part, out int parsedVk))
            {
                error = $"未知键名 “{part}”";
                return false;
            }
            if (vk != 0)
            {
                error = "只允许一个动作键";
                return false;
            }
            vk = parsedVk;
            keyCount++;
        }

        if (keyCount == 0 || vk == 0)
        {
            error = "缺少动作键（如 K、F9、Space）";
            return false;
        }
        var candidate = new HotkeySpec(mods, vk);
        if (!candidate.HasAnyStandardMod && !mods.HasFlag(HotkeyMods.Win))
        {
            error = "至少需要一个 Ctrl/Alt/Shift/Win 修饰键";
            return false;
        }
        if (!candidate.HasAnyStandardMod)
        {
            error = "仅 Win 修饰的热键与系统冲突，请再加以至少一个 Ctrl/Alt/Shift";
            return false;
        }
        spec = candidate;
        return true;
    }
}
