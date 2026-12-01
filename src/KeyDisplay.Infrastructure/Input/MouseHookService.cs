using System.Runtime.InteropServices;
using KeyDisplay.Core.Combos;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Input;

public readonly record struct RawMouseButtonEvent(MouseButton Button, bool IsDown, int X, int Y, bool Injected, long Tick);

public readonly record struct RawWheelEvent(bool IsHorizontal, int Delta, int X, int Y, bool Injected, long Tick);

/// <summary>光标采样事件（≤30ms 一次，供跟随模式显示；按下状态由 AppController 单一维护）。</summary>
public readonly record struct CursorSample(int X, int Y, long Tick);

/// <summary>WH_MOUSE_LL 全局鼠标钩子服务。</summary>
public sealed class MouseHookService : IDisposable
{
    private readonly HookThread _thread;
    // v1.0.11 F12：不再在钩子层维护「有键按下」——注入/暂停/侧键规则与 UI 层不一致，
    // 唯一权威是 AppController._mouseDownCount。这里只做位置采样。
    // 不能用 long.MinValue 初始化：TickCount64 - MinValue 溢出为负会永久吞掉采样
    private long _lastSampleTick = -1000;

    public event Action<RawMouseButtonEvent>? ButtonEvent;
    public event Action<RawWheelEvent>? WheelEvent;
    public event Action<CursorSample>? CursorSampleEvent;

    public bool IsAlive => _thread.IsInstalled;

    public MouseHookService()
    {
        _thread = new HookThread(NativeImports.WH_MOUSE_LL, "KeyDisplay-Hook-Mouse")
        {
            OnRawEvent = HandleRaw
        };
    }

    private bool HandleRaw(int nCodeRaw, IntPtr wParam, IntPtr lParam)
    {
        int msg = wParam.ToInt32();
        var data = Marshal.PtrToStructure<NativeImports.MSLLHOOKSTRUCT>(lParam);
        bool injected = (data.Flags & NativeImports.LLMHF_INJECTED) != 0;
        long tick = Environment.TickCount64;

        switch (msg)
        {
            case NativeImports.WM_LBUTTONDOWN:
            case NativeImports.WM_RBUTTONDOWN:
            case NativeImports.WM_MBUTTONDOWN:
            {
                ButtonEvent?.Invoke(new RawMouseButtonEvent(
                    msg == NativeImports.WM_LBUTTONDOWN ? MouseButton.Left
                        : msg == NativeImports.WM_RBUTTONDOWN ? MouseButton.Right : MouseButton.Middle,
                    true, data.Pt.X, data.Pt.Y, injected, tick));
                return false;
            }
            case NativeImports.WM_LBUTTONUP:
            case NativeImports.WM_RBUTTONUP:
            case NativeImports.WM_MBUTTONUP:
            {
                ButtonEvent?.Invoke(new RawMouseButtonEvent(
                    msg == NativeImports.WM_LBUTTONUP ? MouseButton.Left
                        : msg == NativeImports.WM_RBUTTONUP ? MouseButton.Right : MouseButton.Middle,
                    false, data.Pt.X, data.Pt.Y, injected, tick));
                return false;
            }
            case NativeImports.WM_XBUTTONDOWN:
            case NativeImports.WM_XBUTTONUP:
            {
                int hi = unchecked((short)((data.MouseData >> 16) & 0xFFFF));
                ButtonEvent?.Invoke(new RawMouseButtonEvent(
                    hi == 1 ? MouseButton.X1 : MouseButton.X2,
                    msg == NativeImports.WM_XBUTTONDOWN, data.Pt.X, data.Pt.Y, injected, tick));
                return false;
            }
            case NativeImports.WM_MOUSEWHEEL:
            case NativeImports.WM_MOUSEHWHEEL:
            {
                int delta = unchecked((short)((data.MouseData >> 16) & 0xFFFF));
                WheelEvent?.Invoke(new RawWheelEvent(
                    msg == NativeImports.WM_MOUSEHWHEEL, delta, data.Pt.X, data.Pt.Y, injected, tick));
                return false;
            }
            case NativeImports.WM_MOUSEMOVE:
            {
                // 采样节流：跟随/拖拽都只需要低频位置
                if (tick - _lastSampleTick < 30) return false;
                _lastSampleTick = tick;
                CursorSampleEvent?.Invoke(new CursorSample(data.Pt.X, data.Pt.Y, tick));
                return false;
            }
            default:
                return false;
        }
    }

    public void Dispose() => _thread.Dispose();
}
