using System.Collections.Frozen;

namespace KeyDisplay.Core.Input;

public enum KeyCategory
{
    Modifier,
    Edit,        // Tab/Enter/Esc/Backspace/Space...
    Navigation,  // 方向、Home/End、PgUp/PgDn
    Function,
    Numpad,
    Locks,
    Media,
    Punctuation,
    Alphanumeric,
    Other,
}

/// <summary>
/// 键码 → 显示名/类别 的静态目录。中文键名优先；
/// 刻意不用 ToUnicode，避免输入法与 Shift 状态污染显示结果（确定性）。
/// </summary>
public static class KeyCatalog
{
    /// <summary>修饰键显示顺序：Ctrl → Alt → Shift → Win。</summary>
    public static int ModifierRank(int vk) => VKey.Normalize(vk) switch
    {
        VKey.Control => 0,
        VKey.Menu => 1,
        VKey.Shift => 2,
        VKey.LWin => 3,
        _ => int.MaxValue,
    };

    public static bool IsModifier(int vk) => VKey.IsModifier(vk);

    public static string GetName(int vk)
    {
        int norm = VKey.Normalize(vk);
        if (Names.TryGetValue(norm, out string? name))
            return name;
        // F13-F24 连续段
        if (norm >= VKey.F13 && norm <= VKey.F24)
            return "F" + (norm - VKey.F12 + 12);
        // v1.0.10 F11：小键盘 0-9 只显示数字本身，不再带 Num 前缀
        if (norm >= VKey.Numpad0 && norm <= VKey.Numpad9)
            return (norm - VKey.Numpad0).ToString();
        // 字母 A-Z
        if (norm >= 0x41 && norm <= 0x5A)
            return ((char)norm).ToString();
        // 数字 0-9（主键盘行）
        if (norm >= 0x30 && norm <= 0x39)
            return ((char)norm).ToString();
        if (norm >= VKey.F1 && norm <= VKey.F12)
            return "F" + (norm - VKey.F1 + 1);
        return "键" + norm.ToString("X2");
    }

    /// <summary>名字（不区分大小写）→（归一化 vk 或修饰 vk）的反查，供热键配置解析。</summary>
    public static bool TryNameToVk(string name, out int vk)
    {
        vk = 0;
        if (string.IsNullOrWhiteSpace(name))
            return false;
        return ReverseMap.TryGetValue(name.Trim().ToLowerInvariant(), out vk);
    }

    public static KeyCategory GetCategory(int vk)
    {
        int norm = VKey.Normalize(vk);
        if (IsModifier(vk)) return KeyCategory.Modifier;
        if (Categories.TryGetValue(norm, out var c)) return c;
        if (norm is >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39) return KeyCategory.Alphanumeric;
        if (norm is >= VKey.F1 and <= VKey.F24) return KeyCategory.Function;
        if (norm is >= VKey.Numpad0 and <= VKey.Numpad9) return KeyCategory.Numpad;
        return KeyCategory.Other;
    }

    // ── 键名表（覆盖 LL 钩子可见的全部常用键）──
    private static readonly FrozenDictionary<int, string> Names = new Dictionary<int, string>
    {
        [VKey.Back] = "退格",
        [VKey.Tab] = "Tab",
        [VKey.Clear] = "Clear",
        [VKey.Enter] = "回车",
        [VKey.Shift] = "Shift",
        [VKey.Control] = "Ctrl",
        [VKey.Menu] = "Alt",
        [VKey.Pause] = "暂停",
        [VKey.Capital] = "大写",
        [VKey.Kana] = "假名",
        [VKey.Junja] = "Junja",
        [VKey.Final] = "Final",
        [VKey.Kanji] = "汉日",
        [VKey.Escape] = "Esc",
        [VKey.Convert] = "转换",
        [VKey.NonConvert] = "不转换",
        [VKey.Accept] = "Accept",
        [VKey.ModeChange] = "输入模式",
        [VKey.Space] = "空格",
        [VKey.Prior] = "PgUp",
        [VKey.Next] = "PgDn",
        [VKey.End] = "End",
        [VKey.Home] = "Home",
        // v1.0.10 F11：方向键统一用箭头符号，徽章/键盘视图/忽略清单同一口径
        [VKey.Left] = "←",
        [VKey.Up] = "↑",
        [VKey.Right] = "→",
        [VKey.Down] = "↓",
        [VKey.Snapshot] = "PrtSc",
        [VKey.Insert] = "Insert",
        [VKey.Delete] = "Delete",
        [VKey.Help] = "Help",
        [VKey.LWin] = "Win",
        [VKey.Apps] = "菜单",
        [VKey.Sleep] = "Sleep",
        [VKey.Multiply] = "Num*",
        [VKey.Add] = "Num+",
        [VKey.Separator] = "Num,",
        [VKey.Subtract] = "Num-",
        [VKey.Decimal] = "Num.",
        [VKey.Divide] = "Num/",
        [VKey.NumLock] = "数字锁",
        [VKey.Scroll] = "滚动锁",
        [VKey.BrowserBack] = "浏览器后退",
        [VKey.BrowserForward] = "浏览器前进",
        [VKey.BrowserRefresh] = "刷新",
        [VKey.BrowserStop] = "停止",
        [VKey.BrowserSearch] = "搜索",
        [VKey.BrowserFavorites] = "收藏",
        [VKey.BrowserHome] = "主页",
        [VKey.VolumeMute] = "静音",
        [VKey.VolumeDown] = "音量-",
        [VKey.VolumeUp] = "音量+",
        [VKey.MediaNextTrack] = "下一曲",
        [VKey.MediaPrevTrack] = "上一曲",
        [VKey.MediaStop] = "停止播放",
        [VKey.MediaPlayPause] = "播放/暂停",
        [VKey.LaunchMail] = "邮件",
        [VKey.LaunchMedia] = "媒体",
        [VKey.LaunchApp1] = "应用1",
        [VKey.LaunchApp2] = "应用2",
        [VKey.Oem1] = ";",
        [VKey.OemPlus] = "=",
        [VKey.OemComma] = ",",
        [VKey.OemMinus] = "-",
        [VKey.OemPeriod] = ".",
        [VKey.Oem2] = "/",
        [VKey.Oem3] = "`",
        [VKey.Oem4] = "[",
        [VKey.Oem5] = "\\",
        [VKey.Oem6] = "]",
        [VKey.Oem7] = "'",
        [VKey.Oem8] = "Oem8",
        [VKey.Oem102] = "<",
        [VKey.ImeProcessed] = "IME",
    }.ToFrozenDictionary(static kv => kv.Key, static kv => kv.Value);

    private static readonly FrozenDictionary<int, KeyCategory> Categories = new Dictionary<int, KeyCategory>
    {
        [VKey.Back] = KeyCategory.Edit,
        [VKey.Tab] = KeyCategory.Edit,
        [VKey.Enter] = KeyCategory.Edit,
        [VKey.Escape] = KeyCategory.Edit,
        [VKey.Space] = KeyCategory.Edit,
        [VKey.Insert] = KeyCategory.Edit,
        [VKey.Delete] = KeyCategory.Edit,
        [VKey.Left] = KeyCategory.Navigation,
        [VKey.Up] = KeyCategory.Navigation,
        [VKey.Right] = KeyCategory.Navigation,
        [VKey.Down] = KeyCategory.Navigation,
        [VKey.Home] = KeyCategory.Navigation,
        [VKey.End] = KeyCategory.Navigation,
        [VKey.Prior] = KeyCategory.Navigation,
        [VKey.Next] = KeyCategory.Navigation,
        [VKey.Capital] = KeyCategory.Locks,
        [VKey.NumLock] = KeyCategory.Locks,
        [VKey.Scroll] = KeyCategory.Locks,
        [VKey.VolumeMute] = KeyCategory.Media,
        [VKey.VolumeDown] = KeyCategory.Media,
        [VKey.VolumeUp] = KeyCategory.Media,
        [VKey.MediaNextTrack] = KeyCategory.Media,
        [VKey.MediaPrevTrack] = KeyCategory.Media,
        [VKey.MediaStop] = KeyCategory.Media,
        [VKey.MediaPlayPause] = KeyCategory.Media,
        [VKey.Oem1] = KeyCategory.Punctuation,
        [VKey.OemPlus] = KeyCategory.Punctuation,
        [VKey.OemComma] = KeyCategory.Punctuation,
        [VKey.OemMinus] = KeyCategory.Punctuation,
        [VKey.OemPeriod] = KeyCategory.Punctuation,
        [VKey.Oem2] = KeyCategory.Punctuation,
        [VKey.Oem3] = KeyCategory.Punctuation,
        [VKey.Oem4] = KeyCategory.Punctuation,
        [VKey.Oem5] = KeyCategory.Punctuation,
        [VKey.Oem6] = KeyCategory.Punctuation,
        [VKey.Oem7] = KeyCategory.Punctuation,
        [VKey.Oem102] = KeyCategory.Punctuation,
        [VKey.Snapshot] = KeyCategory.Other,
        [VKey.Apps] = KeyCategory.Other,
        [VKey.LWin] = KeyCategory.Modifier,
        [VKey.Multiply] = KeyCategory.Numpad,
        [VKey.Add] = KeyCategory.Numpad,
        [VKey.Subtract] = KeyCategory.Numpad,
        [VKey.Decimal] = KeyCategory.Numpad,
        [VKey.Divide] = KeyCategory.Numpad,
    }.ToFrozenDictionary(static kv => kv.Key, static kv => kv.Value);

    // 依赖 Names，必须声明在 Names 初始化之后（静态字段按声明序初始化）
    private static readonly Dictionary<string, int> ReverseMap = BuildReverse();

    private static Dictionary<string, int> BuildReverse()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = VKey.Control, ["control"] = VKey.Control,
            ["alt"] = VKey.Menu,
            ["shift"] = VKey.Shift,
            ["win"] = VKey.LWin, ["meta"] = VKey.LWin, ["super"] = VKey.LWin,
        };
        foreach (var (vk, name) in Names)
        {
            int norm = VKey.Normalize(vk);
            d.TryAdd(name.ToLowerInvariant(), norm);
        }
        for (char c = 'A'; c <= 'Z'; c++) d.TryAdd(c.ToString(), c);
        for (int i = 0; i <= 9; i++) d.TryAdd(i.ToString(), 0x30 + i);
        for (int i = 1; i <= 24; i++) d.TryAdd("f" + i, 0x6F + i);       // F1=0x70
        for (int i = 0; i <= 9; i++) d.TryAdd("num" + i, 0x60 + i);      // 小键盘 0-9
        d.TryAdd("num+", VKey.Add);
        d.TryAdd("num-", VKey.Subtract);
        d.TryAdd("num*", VKey.Multiply);
        d.TryAdd("num/", VKey.Divide);
        d.TryAdd("num.", VKey.Decimal);
        d.TryAdd("pgup", VKey.Prior);
        d.TryAdd("pgdn", VKey.Next);
        d.TryAdd("pagedown", VKey.Next);
        d.TryAdd("pageup", VKey.Prior);
        d.TryAdd("back", VKey.Back);
        d.TryAdd("space", VKey.Space);
        d.TryAdd("numlock", VKey.NumLock);
        d.TryAdd("printscreen", VKey.Snapshot);
        d.TryAdd("prtsc", VKey.Snapshot);
        return d;
    }
}
