using System.Runtime.InteropServices;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Input;

/// <summary>键盘原始事件（钩子线程派发，订阅方须自行转 UI 线程且保持轻量）。</summary>
public readonly record struct RawKeyEvent(int Vk, bool IsDown, bool DownIsSys, bool Injected, long Tick);

/// <summary>WH_KEYBOARD_LL 全局键盘钩子服务。</summary>
public sealed class KeyboardHookService : IDisposable
{
    private readonly HookThread _thread;

    public event Action<RawKeyEvent>? KeyEvent;

    public bool IsAlive => _thread.IsInstalled;

    public KeyboardHookService()
    {
        _thread = new HookThread(NativeImports.WH_KEYBOARD_LL, "KeyDisplay-Hook-Keyboard")
        {
            OnRawEvent = HandleRaw
        };
    }

    private bool HandleRaw(int nCodeRaw, IntPtr wParam, IntPtr lParam)
    {
        int msg = wParam.ToInt32();
        bool isDown = msg is NativeImports.WM_KEYDOWN or NativeImports.WM_SYSKEYDOWN;
        if (msg is not (NativeImports.WM_KEYDOWN or NativeImports.WM_KEYUP
                        or NativeImports.WM_SYSKEYDOWN or NativeImports.WM_SYSKEYUP))
            return false;

        var data = Marshal.PtrToStructure<NativeImports.KBDLLHOOKSTRUCT>(lParam);
        KeyEvent?.Invoke(new RawKeyEvent(
            (int)data.VkCode,
            isDown,
            msg is NativeImports.WM_SYSKEYDOWN or NativeImports.WM_SYSKEYUP,
            (data.Flags & NativeImports.LLKHF_INJECTED) != 0,
            Environment.TickCount64));
        return false; // LL 钩子只观察永不吞输入
    }

    public void Dispose() => _thread.Dispose();
}
