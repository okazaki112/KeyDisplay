using System.Runtime.InteropServices;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Interop;

/// <summary>显示器信息（物理像素 + 有效 DPI；PerMonitorV2 进程下坐标即物理）。公开字段不带 Win32 类型。</summary>
public sealed record MonitorInfo(int Index, int X, int Y, int Width, int Height, int DpiX, int DpiY, bool IsPrimary);

/// <summary>显示器枚举（物理像素 + 有效 DPI；PerMonitorV2 进程下坐标即物理）。</summary>
public static class MonitorService
{
    public const int MonitorFromWindowNearest = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    public static IReadOnlyList<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        bool Callback(IntPtr hMon, IntPtr hdc, ref NativeImports.RECT unused, IntPtr data)
        {
            _ = hdc; _ = unused; _ = data;
            var mi = new NativeImports.MONITORINFO { cbSize = Marshal.SizeOf<NativeImports.MONITORINFO>() };
            if (!NativeImports.GetMonitorInfo(hMon, ref mi))
                return true;
            int dx = 96, dy = 96;
            try
            {
                if (NativeImports.GetDpiForMonitor(hMon, NativeImports.MDT_EFFECTIVE_DPI, out uint mx, out uint my) == 0)
                {
                    dx = (int)mx;
                    dy = (int)my;
                }
            }
            catch (DllNotFoundException)
            {
                // shcore 不可用（极老系统）回落 96dpi：显性降级，非静默
            }
            list.Add(new MonitorInfo(list.Count, mi.RcMonitor.Left, mi.RcMonitor.Top,
                mi.RcMonitor.Right - mi.RcMonitor.Left, mi.RcMonitor.Bottom - mi.RcMonitor.Top, dx, dy,
                (mi.DwFlags & NativeImports.MONITORINFOF_PRIMARY) != 0));
            return true;
        }
        var dlg = new NativeImports.MonitorEnumProc(Callback);

        if (!NativeImports.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, dlg, IntPtr.Zero))
            list.Add(FallbackPrimary());
        return list;
    }

    /// <summary>取指定索引显示器；越界回落主屏（索引 0）。</summary>
    public static MonitorInfo GetOrDefault(int index)
    {
        var all = Enumerate();
        foreach (var m in all)
            if (m.Index == index) return m;
        return all.Count > 0 ? all[0] : FallbackPrimary();
    }

    public static MonitorInfo GetNearest(IntPtr hwnd)
    {
        IntPtr hMon = MonitorFromWindow(hwnd, MonitorFromWindowNearest);
        var mi = new NativeImports.MONITORINFO { cbSize = Marshal.SizeOf<NativeImports.MONITORINFO>() };
        if (hMon != IntPtr.Zero && NativeImports.GetMonitorInfo(hMon, ref mi))
        {
            int dx = 96, dy = 96;
            if (NativeImports.GetDpiForMonitor(hMon, NativeImports.MDT_EFFECTIVE_DPI, out uint mx, out uint my) == 0)
            {
                dx = (int)mx;
                dy = (int)my;
            }
            return new MonitorInfo(-1, mi.RcMonitor.Left, mi.RcMonitor.Top,
                mi.RcMonitor.Right - mi.RcMonitor.Left, mi.RcMonitor.Bottom - mi.RcMonitor.Top, dx, dy,
                (mi.DwFlags & NativeImports.MONITORINFOF_PRIMARY) != 0);
        }
        return FallbackPrimary();
    }

    private static MonitorInfo FallbackPrimary() => new(0, 0, 0, 1920, 1080, 96, 96, true);
}
