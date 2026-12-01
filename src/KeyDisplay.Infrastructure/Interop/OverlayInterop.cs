using System.Runtime.InteropServices;

namespace KeyDisplay.Infrastructure.Interop;

/// <summary>App/UI 层可用的最小 Win32 门面（避免暴露 internal 声明全集）。</summary>
public static class OverlayInterop
{
    /// <summary>置为鼠标穿透+分层+工具窗（录屏可见、点击可达下层）。</summary>
    public static void MakeClickThrough(IntPtr hwnd)
    {
        int ex = Win32.NativeImports.GetWindowLongPtrW(hwnd, Win32.NativeImports.GWL_EXSTYLE).ToInt32();
        Win32.NativeImports.SetWindowLongPtrW(hwnd, Win32.NativeImports.GWL_EXSTYLE,
            new IntPtr(unchecked(ex | (int)(Win32.NativeImports.WS_EX_TRANSPARENT
                                           | Win32.NativeImports.WS_EX_LAYERED
                                           | Win32.NativeImports.WS_EX_TOOLWINDOW))));
    }

    public static void MoveWindowPhysical(IntPtr hwnd, int x, int y, int width, int height)
    {
        Win32.NativeImports.MoveWindow(hwnd, x, y, width, height, true);
    }

    public static (int X, int Y) GetCursorPhysical()
    {
        if (Win32.NativeImports.GetCursorPos(out var p))
            return (p.X, p.Y);
        return (0, 0);
    }
}
