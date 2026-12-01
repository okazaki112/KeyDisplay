using KeyDisplay.Core.Combos;
using KeyDisplay.Core.Config;

namespace KeyDisplay.Core.Filter;

/// <summary>
/// 展示过滤决策（纯函数，逐条可测）：
/// 范围优先级 = 暂停 > 应用排除 > 策略 > 忽略清单。
/// </summary>
public static class ComboFilter
{
    /// <summary>
    /// v1.0.10 F07：ShortcutsOnly 与显式显示开关联动。
    /// 旧实现无条件丢弃 ModifierTap/裸键重复，导致「修饰键单按」「长按重复」两个开关在默认策略下永远无效。
    /// 后两个参数有默认值，保持旧调用方/测试的契约不变。
    /// </summary>
    public static bool ShouldDisplay(KeyCombo combo, FilterSettings filter, bool paused, string? foregroundProcessName,
        bool showModifierTap = false, bool showKeyRepeat = false)
    {
        if (paused) return false;
        if (combo is null) return false;

        if (!string.IsNullOrEmpty(foregroundProcessName) && IsAppExcluded(foregroundProcessName!, filter.ExcludeApps))
            return false;

        if (filter.Policy == DisplayPolicy.ShortcutsOnly)
        {
            if (combo.Origin == ComboOrigin.KeyPress && !combo.HasModifier)
                return false;
            if (combo.Origin == ComboOrigin.KeyRepeat && !combo.HasModifier && !showKeyRepeat)
                return false;
            if (combo.Origin == ComboOrigin.ModifierTap && !showModifierTap)
                return false;
        }

        return !IsIgnored(combo.GetNormalizedText(), filter.IgnoreCombos);
    }

    public static bool IsAppExcluded(string processName, IReadOnlyList<string> excludeApps)
    {
        foreach (var app in excludeApps)
        {
            if (string.IsNullOrWhiteSpace(app)) continue;
            string a = app.Trim();
            if (a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                a = a[..^4];
            if (string.Equals(a, processName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>忽略清单匹配：条目支持 "ctrl+k" 组合文本或单键 "f13"。</summary>
    public static bool IsIgnored(string normalizedComboText, IReadOnlyList<string> ignoreList)
    {
        foreach (var entry in ignoreList)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            if (string.Equals(Normalize(entry), normalizedComboText, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    public static string Normalize(string comboText)
    {
        string s = comboText.Trim().ToLowerInvariant().Replace('＋', '+').Replace(" ", "");
        while (s.Contains("++", StringComparison.Ordinal))
            s = s.Replace("++", "+");
        return s.Trim('+');
    }
}
