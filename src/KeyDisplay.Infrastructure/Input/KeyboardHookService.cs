using System.Runtime.InteropServices;
using KeyDisplay.Core.Config;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Input;

/// <summary>键盘原始事件（钩子线程派发，订阅方须自行转 UI 线程且保持轻量）。</summary>
public readonly record struct RawKeyEvent(int Vk, bool IsDown, bool DownIsSys, bool Injected, long Tick);

/// <summary>WH_KEYBOARD_LL 全局键盘钩子服务；可选承载强制英文标点拦截。</summary>
public sealed class KeyboardHookService : IDisposable
{
    private readonly HookThread _thread;
    private readonly PunctuationInterceptor _punctuation = new();

    public event Action<RawKeyEvent>? KeyEvent;

    public bool IsAlive => _thread.IsInstalled;

    public KeyboardHookService()
    {
        _thread = new HookThread(NativeImports.WH_KEYBOARD_LL, "KeyDisplay-Hook-Keyboard")
        {
            OnRawEvent = HandleRaw
        };
    }

    /// <summary>发布打字辅助配置（UI 线程调用；钩子线程无锁读取）。</summary>
    public void SetTypingOptions(TypingSettings settings)
    {
        _punctuation.SetOptions(settings);
        _thread.PollIntervalMs = settings.ForceEnglishPunctuation ? 1 : 10;
    }

    /// <summary>鼠标点击后复位组词态启发式（UI 线程调用）。</summary>
    public void NotifyPointerActivity() => _punctuation.NotifyPointerActivity();

    private bool HandleRaw(int nCodeRaw, IntPtr wParam, IntPtr lParam)
    {
        int msg = wParam.ToInt32();
        bool isDown = msg is NativeImports.WM_KEYDOWN or NativeImports.WM_SYSKEYDOWN;
        if (msg is not (NativeImports.WM_KEYDOWN or NativeImports.WM_KEYUP
                        or NativeImports.WM_SYSKEYDOWN or NativeImports.WM_SYSKEYUP))
            return false;

        var data = Marshal.PtrToStructure<NativeImports.KBDLLHOOKSTRUCT>(lParam);
        bool injected = (data.Flags & NativeImports.LLKHF_INJECTED) != 0;
        int vk = (int)data.VkCode;

        // 显示事件始终上报物理键（即使随后被吞）；注入事件由 AppController 按注入标记忽略。
        KeyEvent?.Invoke(new RawKeyEvent(
            vk,
            isDown,
            msg is NativeImports.WM_SYSKEYDOWN or NativeImports.WM_SYSKEYUP,
            injected,
            Environment.TickCount64));

        try
        {
            return _punctuation.Intercept(vk, isDown, injected);
        }
        catch (Exception ex)
        {
            _punctuation.OnError(ex);
            return false; // 失败安全：异常时放行原键
        }
    }

    public void Dispose() => _thread.Dispose();
}
