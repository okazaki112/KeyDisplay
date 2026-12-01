using KeyDisplay.Core.Hotkey;
using KeyDisplay.Infrastructure.Diagnostics;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Integration;

/// <summary>
/// 全局暂停热键：注册在调用方提供的隐藏窗口句柄上（HwndSource），
/// 由调用方把 WM_HOTKEY WParam 交回 Dispatch。注册失败不抛错但落日志并返回 false。
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0xBA00;

    private IntPtr _hwnd;
    private HotkeySpec _current;
    private bool _registered;
    private bool _noAttachLogged;

    public event Action? HotkeyPressed;

    public HotkeySpec Current => _current;
    public bool IsRegistered => _registered;

    public void Attach(IntPtr hwnd) => _hwnd = hwnd;

    public bool TryRegister(HotkeySpec spec)
    {
        Unregister();
        if (_hwnd == IntPtr.Zero)
        {
            if (!_noAttachLogged)
            {
                _noAttachLogged = true;
                SelfLog.Error("Hotkey", "尚未 Attach 窗口句柄（后续同类失败静默合并）");
            }
            return false;
        }
        uint mods = (uint)spec.Mods | NativeImports.MOD_NOREPEAT; // HotkeyMods 位值与 MOD_* 对齐
        bool ok = NativeImports.RegisterHotKey(_hwnd, HotkeyId, mods, (uint)spec.Vk);
        if (!ok)
        {
            int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            SelfLog.Error("Hotkey", $"注册 {spec} 失败 Win32Error={err}");
            _registered = false;
            return false;
        }
        _current = spec;
        _registered = true;
        return true;
    }

    public void Unregister()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            if (!NativeImports.UnregisterHotKey(_hwnd, HotkeyId))
                SelfLog.Error("Hotkey", "注销失败（可能已被系统回收）");
            _registered = false;
        }
    }

    /// <summary>隐藏窗口 WndProc 调用：命中则触发事件并置 handled。</summary>
    public bool Dispatch(IntPtr wParam)
    {
        if (!_registered || wParam.ToInt32() != HotkeyId) return false;
        HotkeyPressed?.Invoke();
        return true;
    }

    public void Dispose() => Unregister();
}
