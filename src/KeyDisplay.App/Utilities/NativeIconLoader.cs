using System.Runtime.InteropServices;

namespace KeyDisplay.App;

/// <summary>托盘 HICON 获取：文件（多尺寸 PNG 载荷 ICO）或系统应用图标。</summary>
public static class NativeIconLoader
{
    private const int ImageIcon = 1;
    private const uint LrLoadFromFile = 0x00000010;
    private const uint LrShared = 0x00000040;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, int type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr LoadIconW(IntPtr hInst, IntPtr lpIconName);

    private static readonly IntPtr IdiApplication = new(32512);

    public static IntPtr LoadIconFromFile(string path, int w, int h) =>
        LoadImageW(IntPtr.Zero, path, ImageIcon, w, h, LrLoadFromFile | LrShared);

    public static IntPtr LoadApplicationIcon() => LoadIconW(IntPtr.Zero, IdiApplication);
}
