using System.Diagnostics;
using KeyDisplay.Infrastructure.Diagnostics;
using KeyDisplay.Infrastructure.Win32;

namespace KeyDisplay.Infrastructure.Input;

/// <summary>
/// 低级钩子宿主线程：独立线程 + PeekMessage 泵（LL 钩子回调在该线程执行，
/// 必须快进快出，回调内绝不做重活——重活由订阅方投递 UI 线程）。
/// </summary>
internal sealed class HookThread : IDisposable
{
    private readonly int _hookId;
    private readonly NativeImports.LowLevelHookProc _proc; // 字段持有，防 GC 回收原生回调
    private readonly Thread _worker;
    private readonly ManualResetEventSlim _installedSignal = new(false);
    private volatile bool _stopRequested;
    private IntPtr _hookHandle;
    private bool _installFailed;

    /// <summary>回调入口（在钩子线程执行）。返回值 true=吞掉该事件（不再 CallNextHookEx）。</summary>
    public Func<int, IntPtr, IntPtr, bool>? OnRawEvent { get; set; }

    /// <summary>消息泵轮询间隔（ms）：默认 10；开启输入改写时降到 1 以降低钩子派发延迟。</summary>
    public volatile int PollIntervalMs = 10;

    public bool IsInstalled { get; private set; }
    public string ThreadName { get; }

    public HookThread(int hookId, string threadName)
    {
        _hookId = hookId;
        ThreadName = threadName;
        _proc = HookCallback;
        _worker = new Thread(Run) { IsBackground = true, Name = threadName };
        _worker.Start();
        if (!_installedSignal.Wait(TimeSpan.FromSeconds(3)))
        {
            _installFailed = true;
        }
        else if (_installFailed)
        {
            throw new InvalidOperationException(threadName + " 安装失败");
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                if (OnRawEvent?.Invoke(nCode, wParam, lParam) == true)
                    return (IntPtr)1; // 吞掉事件：不再交给后续钩子/目标窗口
            }
            catch (Exception ex)
            {
                SelfLog.Error(ThreadName, "回调处理异常", ex); // 零吞错：落盘并继续放行
            }
        }
        return NativeImports.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private void Run()
    {
        try
        {
            _hookHandle = NativeImports.SetWindowsHookExW(
                _hookId, _proc, NativeImports.GetModuleHandleW(null), 0);
            if (_hookHandle == IntPtr.Zero)
            {
                _installFailed = true;
                SelfLog.Error(ThreadName, "SetWindowsHookEx 返回 0，钩子未安装");
                return;
            }
            IsInstalled = true;
        }
        finally
        {
            _installedSignal.Set();
        }
        if (_installFailed) return;

        // 消息泵：保证钩子回调被派发；20ms 轮询以便停止响应及时
        try
        {
            while (!_stopRequested)
            {
                if (NativeImports.PeekMessageW(out _, IntPtr.Zero, 0, 0, NativeImports.PM_REMOVE))
                    continue; // LL 钩子不经 DispatchMessage，消费即走；线程消息一并排空
                Thread.Sleep(PollIntervalMs);
            }
        }
        catch (Exception ex)
        {
            SelfLog.Error(ThreadName, "消息泵异常退出", ex);
        }
        finally
        {
            try
            {
                if (_hookHandle != IntPtr.Zero)
                    NativeImports.UnhookWindowsHookEx(_hookHandle);
            }
            catch (Exception ex)
            {
                SelfLog.Error(ThreadName, "卸载钩子失败", ex);
            }
            IsInstalled = false;
        }
    }

    public void Dispose()
    {
        _stopRequested = true;
        try
        {
            _worker.Join(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
        }
        _installedSignal.Dispose();
    }
}
