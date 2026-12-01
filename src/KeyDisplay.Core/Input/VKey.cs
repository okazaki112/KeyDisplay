namespace KeyDisplay.Core.Input;

/// <summary>
/// Win32 虚拟键码常量（数值即 VK_*，仅常量、无平台依赖）。
/// 参考 Microsoft "Virtual-Key Codes (WinUser.h)" 文档抄录常用集。
/// </summary>
public static class VKey
{
    public const int Back = 0x08;
    public const int Tab = 0x09;
    public const int Clear = 0x0C;
    public const int Enter = 0x0D;
    public const int Shift = 0x10;
    public const int Control = 0x11;
    public const int Menu = 0x12;       // Alt
    public const int Pause = 0x13;
    public const int Capital = 0x14;    // CapsLock
    public const int Kana = 0x15;
    public const int Junja = 0x17;
    public const int Final = 0x18;
    public const int Kanji = 0x19;
    public const int Escape = 0x1B;
    public const int Convert = 0x1C;
    public const int NonConvert = 0x1D;
    public const int Accept = 0x1E;
    public const int ModeChange = 0x1F;
    public const int Space = 0x20;
    public const int Prior = 0x21;      // Page Up
    public const int Next = 0x22;       // Page Down
    public const int End = 0x23;
    public const int Home = 0x24;
    public const int Left = 0x25;
    public const int Up = 0x26;
    public const int Right = 0x27;
    public const int Down = 0x28;
    public const int Select = 0x29;
    public const int Print = 0x2A;
    public const int Execute = 0x2B;
    public const int Snapshot = 0x2C;   // PrintScreen
    public const int Insert = 0x2D;
    public const int Delete = 0x2E;
    public const int Help = 0x2F;
    public const int LWin = 0x5B;
    public const int RWin = 0x5C;
    public const int Apps = 0x5D;
    public const int Sleep = 0x5F;
    public const int Numpad0 = 0x60;
    public const int Numpad9 = 0x69;
    public const int Multiply = 0x6A;
    public const int Add = 0x6B;
    public const int Separator = 0x6C;
    public const int Subtract = 0x6D;
    public const int Decimal = 0x6E;
    public const int Divide = 0x6F;
    public const int F1 = 0x70;
    public const int F12 = 0x7B;
    public const int F13 = 0x7C;
    public const int F24 = 0x87;
    public const int NumLock = 0x90;
    public const int Scroll = 0x91;
    public const int LShift = 0xA0;
    public const int RShift = 0xA1;
    public const int LControl = 0xA2;
    public const int RControl = 0xA3;
    public const int LMenu = 0xA4;
    public const int RMenu = 0xA5;
    public const int BrowserBack = 0xA6;
    public const int BrowserForward = 0xA7;
    public const int BrowserRefresh = 0xA8;
    public const int BrowserStop = 0xA9;
    public const int BrowserSearch = 0xAA;
    public const int BrowserFavorites = 0xAB;
    public const int BrowserHome = 0xAC;
    public const int VolumeMute = 0xAD;
    public const int VolumeDown = 0xAE;
    public const int VolumeUp = 0xAF;
    public const int MediaNextTrack = 0xB0;
    public const int MediaPrevTrack = 0xB1;
    public const int MediaStop = 0xB2;
    public const int MediaPlayPause = 0xB3;
    public const int LaunchMail = 0xB4;
    public const int LaunchMedia = 0xB5;
    public const int LaunchApp1 = 0xB6;
    public const int LaunchApp2 = 0xB7;
    public const int Oem1 = 0xBA;       // ;:
    public const int OemPlus = 0xBB;    // +*
    public const int OemComma = 0xBC;   // ,<
    public const int OemMinus = 0xBD;   // -_
    public const int OemPeriod = 0xBE;  // .>
    public const int Oem2 = 0xBF;       // /?
    public const int Oem3 = 0xC0;       // `~
    public const int Oem4 = 0xDB;       // [{
    public const int Oem5 = 0xDC;       // \|
    public const int Oem6 = 0xDD;       // ]}
    public const int Oem7 = 0xDE;       // '"
    public const int Oem8 = 0xDF;
    public const int Oem102 = 0xE2;     // \| (ISO)
    public const int ImeProcessed = 0xE5;

    // 常用字母快捷常量（A-Z 即 0x41-0x5A，VK 与 ASCII 大写对齐）
    public const int A = 0x41;
    public const int B = 0x42;
    public const int C = 0x43;
    public const int D = 0x44;
    public const int E = 0x45;
    public const int F = 0x46;
    public const int G = 0x47;
    public const int H = 0x48;
    public const int I = 0x49;
    public const int J = 0x4A;
    public const int K = 0x4B;
    public const int L = 0x4C;
    public const int M = 0x4D;
    public const int N = 0x4E;
    public const int O = 0x4F;
    public const int P = 0x50;
    public const int Q = 0x51;
    public const int R = 0x52;
    public const int S = 0x53;
    public const int T = 0x54;
    public const int U = 0x55;
    public const int V = 0x56;
    public const int W = 0x57;
    public const int X = 0x58;
    public const int Y = 0x59;
    public const int Z = 0x5A;

    /// <summary>修饰键（含 Win）的左右合并归一化。</summary>
    public static int Normalize(int vk) => vk switch
    {
        LShift or RShift => Shift,
        LControl or RControl => Control,
        LMenu or RMenu => Menu,
        LWin or RWin => LWin,
        _ => vk,
    };

    public static bool IsModifier(int vk) =>
        vk is Shift or Control or Menu or LWin or RWin or LShift or RShift or LControl or RControl or LMenu or RMenu or Apps;
}
