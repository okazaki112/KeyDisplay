using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KeyDisplay.Infrastructure.Diagnostics;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Interop;

/// <summary>前台窗口信息（应用排除过滤与全屏暂停判定用）。带 400ms 缓存，钩子线程可安全轮询。</summary>
public sealed class ForegroundInfo
{
    private readonly object _gate = new();
    private string? _cachedProcessName;
    private bool _cachedFullscreen;
    private long _cachedAt = long.MinValue;
    private const long CacheMs = 400;

    public string? ProcessName
    {
        get
        {
            Refresh();
            return _cachedProcessName;
        }
    }

    public bool IsFullscreen
    {
        get
        {
            Refresh();
            return _cachedFullscreen;
        }
    }

    /// <summary>前台进程被用户强杀窗口等瞬态时不崩溃，返回 null 即“无法判定=不排除”。</summary>
    public void Refresh()
    {
        long now = Environment.TickCount64;
        lock (_gate)
        {
            if (now - _cachedAt < CacheMs) return;
            _cachedAt = now;
            try
            {
                IntPtr hwnd = NativeImports.GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                {
                    _cachedProcessName = null;
                    _cachedFullscreen = false;
                    return;
                }
                NativeImports.GetWindowThreadProcessId(hwnd, out uint pid);
                _cachedProcessName = pid == 0 ? null : QueryProcessName(pid);
                _cachedFullscreen = DetectFullscreen(hwnd);
            }
            catch (Exception ex)
            {
                SelfLog.Error("ForegroundInfo", "探测失败", ex);
                _cachedProcessName = null;
                _cachedFullscreen = false;
            }
        }
    }

    private static string? QueryProcessName(uint pid)
    {
        IntPtr h = IntPtr.Zero;
        try
        {
            h = NativeImports.OpenProcess(NativeImports.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            var sb = new StringBuilder(1024);
            uint size = 1024;
            if (!NativeImports.QueryFullProcessImageNameW(h, 0, sb, ref size)) return null;
            string? name = Path.GetFileNameWithoutExtension(sb.ToString());
            return string.IsNullOrEmpty(name) ? null : name;
        }
        finally
        {
            if (h != IntPtr.Zero) NativeImports.CloseHandle(h);
        }
    }

    private static bool DetectFullscreen(IntPtr hwnd)
    {
        if (!NativeImports.GetWindowRect(hwnd, out NativeImports.RECT wr)) return false;
        MonitorInfo m = MonitorService.GetNearest(hwnd);
        return wr.Left <= m.X && wr.Top <= m.Y && wr.Right >= m.X + m.Width && wr.Bottom >= m.Y + m.Height;
    }
}
