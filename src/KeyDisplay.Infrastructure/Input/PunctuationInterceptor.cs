using System.Runtime.InteropServices;
using System.Text;
using KeyDisplay.Core.Config;
using KeyDisplay.Core.Filter;
using KeyDisplay.Core.Input;
using KeyDisplay.Infrastructure.Diagnostics;
using KeyDisplay.Infrastructure.Win32;
using INPUT = KeyDisplay.Infrastructure.Win32.NativeImports.INPUT;
using INPUTUNION = KeyDisplay.Infrastructure.Win32.NativeImports.INPUTUNION;
using KEYBDINPUT = KeyDisplay.Infrastructure.Win32.NativeImports.KEYBDINPUT;

namespace KeyDisplay.Infrastructure.Input;

/// <summary>
/// 强制英文标点的 Win32 侧：在键盘 LL 钩子回调内决策并注入 ASCII 标点。
/// 仅钩子线程调用 Intercept；配置经不可变快照从 UI 线程发布（Volatile）。
/// 组词态没有跨进程 IMM32 可靠信号（ImmGetContext 跨进程返回 0），改用
/// 「IME 开启（IMC_GETOPENSTATUS）+ 键序启发式」判定；组词中先注入空格提交候选再注入标点。
/// </summary>
internal sealed class PunctuationInterceptor
{
    private sealed record Options(bool Enabled, bool SkipDuringComposition, string[] ExcludeApps, HashSet<int> ExcludedKeys);

    private static readonly Options Disabled = new(false, false, [], []);

    /// <summary>自动化测试专用（与 AppController.AllowInjectedDebug 同口径）：把注入键当作真实按键处理。</summary>
    private static readonly bool TreatInjectedAsReal =
        Environment.GetEnvironmentVariable("KEYDISPLAY_DEBUG_INJECTED") == "1";

    private const long ForegroundCacheMs = 300;
    private const long ImeOpenCacheMs = 150;
    private const long FailLogIntervalMs = 5000;
    private const uint InputKeyboard = 1;
    private const uint KeyEventFKeyUp = 0x0002;
    private const uint KeyEventFUnicode = 0x0004;
    private static readonly IntPtr InjectionSignature = (IntPtr)0x4B445055;

    private readonly PunctuationConversionPolicy _policy = new();
    private readonly bool _selfElevated;
    private Options _options = Disabled;
    private volatile bool _pointerActivity;
    private volatile bool _invalidateForeground;

    // 以下字段仅钩子线程读写
    private IntPtr _fgHwnd;
    private long _fgCheckedAt = long.MinValue;
    private bool _fgLayoutOk;
    private bool _fgElevated;
    private bool _fgExcluded;
    private bool _composingLikely;
    private IntPtr _imeQueryHwnd;
    private long _imeQueryAt = long.MinValue;
    private bool _imeOpen;
    private long _lastFailLogTick = long.MinValue;
    // 修饰键按下状态：钩子线程按事件维护（比 GetAsyncKeyState 更可靠，兼容批量注入的 Shift+标点）
    private readonly bool[] _modDown = new bool[256];

    public PunctuationInterceptor()
    {
        _selfElevated = IsCurrentProcessElevated();
        foreach (int vk in ModifierVks) _modDown[vk] = IsDown(vk);
    }

    private static readonly int[] ModifierVks =
    [
        0x10, 0xA0, 0xA1, // Shift / LShift / RShift
        0x11, 0xA2, 0xA3, // Ctrl / LCtrl / RCtrl
        0x12, 0xA4, 0xA5, // Alt / LAlt / RAlt
        0x5B, 0x5C,       // LWin / RWin
    ];

    private static bool IsModifierVk(int vk) => vk is
        0x10 or 0xA0 or 0xA1 or 0x11 or 0xA2 or 0xA3 or 0x12 or 0xA4 or 0xA5 or 0x5B or 0x5C;

    /// <summary>从 UI 线程发布配置快照；钩子线程无锁读取。</summary>
    public void SetOptions(TypingSettings settings)
    {
        Volatile.Write(ref _options, new Options(
            settings.ForceEnglishPunctuation,
            settings.SkipDuringImeComposition,
            settings.ExcludeApps.ToArray(),
            settings.ExcludedKeys.ToHashSet()));
        _invalidateForeground = true;
        if (!settings.ForceEnglishPunctuation) _composingLikely = false;
    }

    /// <summary>鼠标点击后由 UI 线程通知：组词通常已随失焦/点击提交，复位启发式。</summary>
    public void NotifyPointerActivity() => _pointerActivity = true;

    /// <summary>钩子线程入口：返回 true=吞掉该按键事件（不传给后续钩子/目标）。</summary>
    public bool Intercept(int vk, bool isDown, bool injected)
    {
        if (injected && !TreatInjectedAsReal) return false;

        if (IsModifierVk(vk)) _modDown[vk] = isDown;

        var opt = Volatile.Read(ref _options);
        if (!isDown) return _policy.OnKeyUp(vk);

        if (!opt.Enabled)
        {
            _composingLikely = false;
            return _policy.IsSwallowed(vk);
        }

        if (_pointerActivity)
        {
            _pointerActivity = false;
            _composingLikely = false;
        }

        IntPtr fg = NativeImports.GetForegroundWindow();
        RefreshForeground(opt, fg, out bool layoutOk, out bool elevated, out bool excluded, out bool fgChanged);
        if (fgChanged) _composingLikely = false;

        bool shift = _modDown[0x10] || _modDown[0xA0] || _modDown[0xA1];
        bool ctrl = _modDown[0x11] || _modDown[0xA2] || _modDown[0xA3];
        bool alt = _modDown[0x12] || _modDown[0xA4] || _modDown[0xA5];
        bool win = _modDown[0x5B] || _modDown[0x5C];

        bool isPunct = PunctuationKeyMap.IsPunctuationKey(vk) || (shift && vk is >= 0x30 and <= 0x39);
        bool isLetter = vk is >= 0x41 and <= 0x5A;

        // 组词态启发式：IME 开启时字母键开启组词；修饰/组合内编辑键保持；其余提交/选择键结束。
        if (ctrl || alt || win)
            _composingLikely = false;
        else if (isLetter)
        {
            if (IsImeOpen(fg)) _composingLikely = true;
        }
        else if (isPunct)
        {
            // 标点键用当前组词态做决策，处理完后再复位
        }
        else if (vk is VKey.Back or VKey.Left or VKey.Right or VKey.Up or VKey.Down
                 or VKey.Home or VKey.End or VKey.Prior or VKey.Next or VKey.Insert or VKey.Delete
                 or VKey.Shift or VKey.LShift or VKey.RShift
                 or VKey.Control or VKey.LControl or VKey.RControl
                 or VKey.Menu or VKey.LMenu or VKey.RMenu
                 or VKey.LWin or VKey.RWin)
        {
            // 保持当前状态
        }
        else
        {
            _composingLikely = false;
        }

        var ctx = new PunctuationConversionContext
        {
            Enabled = true,
            Injected = false,
            Shift = shift,
            Ctrl = ctrl,
            Alt = alt,
            Win = win,
            LayoutSupported = layoutOk,
            TargetElevated = elevated,
            CurrentProcessElevated = _selfElevated,
            Excluded = excluded,
            ComposingLikely = _composingLikely,
            SkipDuringComposition = opt.SkipDuringComposition,
            KeyExcluded = opt.ExcludedKeys.Contains(vk),
        };
        var decision = _policy.OnKeyDown(vk, ctx, out char ascii);
        if (isPunct && !(ctrl || alt || win)) _composingLikely = false;

        switch (decision)
        {
            case PunctuationDecision.Pass:
                return false;
            case PunctuationDecision.SwallowOnly:
                return true;
            default:
            {
                bool wasSwallowed = _policy.IsSwallowed(vk);
                bool ok = decision != PunctuationDecision.CommitAndInject || SendSpaceCommit();
                if (ok && SendUnicodeChar(ascii))
                {
                    _policy.ConfirmInjected(vk);
                    return true;
                }
                LogFailure("SendInput 注入失败（已放行原键）");
                return wasSwallowed;
            }
        }
    }

    public void OnError(Exception ex)
    {
        LogFailure("拦截处理异常（已放行原键）：" + ex.Message);
    }

    // ── 前台环境缓存（仅钩子线程）──

    private void RefreshForeground(Options opt, IntPtr fg, out bool layoutOk, out bool elevated, out bool excluded, out bool fgChanged)
    {
        long now = Environment.TickCount64;
        bool invalid = _invalidateForeground;
        if (invalid) _invalidateForeground = false;
        fgChanged = fg != _fgHwnd;
        if (!fgChanged && !invalid && now - _fgCheckedAt < ForegroundCacheMs)
        {
            layoutOk = _fgLayoutOk;
            elevated = _fgElevated;
            excluded = _fgExcluded;
            return;
        }

        _fgHwnd = fg;
        _fgCheckedAt = now;
        _fgLayoutOk = false;
        _fgElevated = false;
        _fgExcluded = false;

        if (fg == IntPtr.Zero)
        {
            layoutOk = false; elevated = false; excluded = false;
            return;
        }

        uint tid = NativeImports.GetWindowThreadProcessId(fg, out uint pid);
        IntPtr hkl = NativeImports.GetKeyboardLayout(tid);
        ushort langId = (ushort)((long)hkl & 0xFFFF);
        // US 布局及其衍生：en-US / zh-CN / zh-TW / zh-HK / zh-SG
        _fgLayoutOk = langId is 0x0409 or 0x0804 or 0x0404 or 0x0C04 or 0x1004;

        string? procName = QueryProcessName(pid);
        _fgExcluded = !string.IsNullOrEmpty(procName) && ComboFilter.IsAppExcluded(procName!, opt.ExcludeApps);
        _fgElevated = !_selfElevated && IsProcessElevated(pid);

        layoutOk = _fgLayoutOk;
        elevated = _fgElevated;
        excluded = _fgExcluded;
    }

    private bool IsImeOpen(IntPtr fg)
    {
        if (fg == IntPtr.Zero) return false;
        long now = Environment.TickCount64;
        if (fg == _imeQueryHwnd && now - _imeQueryAt < ImeOpenCacheMs) return _imeOpen;

        _imeQueryHwnd = fg;
        _imeQueryAt = now;
        _imeOpen = false;
        IntPtr imeWnd = NativeImports.ImmGetDefaultIMEWnd(fg);
        if (imeWnd == IntPtr.Zero) return false;
        IntPtr ok = NativeImports.SendMessageTimeoutW(
            imeWnd, NativeImports.WM_IME_CONTROL, (IntPtr)NativeImports.IMC_GETOPENSTATUS, IntPtr.Zero,
            NativeImports.SMTO_ABORTIFHUNG, 30, out IntPtr result);
        if (ok != IntPtr.Zero) _imeOpen = result != IntPtr.Zero;
        return _imeOpen;
    }

    private static bool IsDown(int vk) => (NativeImports.GetAsyncKeyState(vk) & 0x8000) != 0;

    // ── 注入 ──

    private static unsafe bool SendUnicodeChar(char ch)
    {
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT
        {
            type = InputKeyboard,
            u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KeyEventFUnicode, time = 0, dwExtraInfo = InjectionSignature } },
        };
        inputs[1] = new INPUT
        {
            type = InputKeyboard,
            u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KeyEventFUnicode | KeyEventFKeyUp, time = 0, dwExtraInfo = InjectionSignature } },
        };
        return NativeImports.SendInput(2, inputs, sizeof(INPUT)) == 2;
    }

    private static unsafe bool SendSpaceCommit()
    {
        ushort vk = (ushort)NativeImports.VK_SPACE;
        ushort scan = (ushort)NativeImports.MapVirtualKeyW(vk, 0);
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT
        {
            type = InputKeyboard,
            u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = 0, time = 0, dwExtraInfo = InjectionSignature } },
        };
        inputs[1] = new INPUT
        {
            type = InputKeyboard,
            u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = KeyEventFKeyUp, time = 0, dwExtraInfo = InjectionSignature } },
        };
        return NativeImports.SendInput(2, inputs, sizeof(INPUT)) == 2;
    }

    // ── 进程/提权辅助 ──

    private static string? QueryProcessName(uint pid)
    {
        if (pid == 0) return null;
        IntPtr h = IntPtr.Zero;
        try
        {
            h = NativeImports.OpenProcess(NativeImports.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            var sb = new StringBuilder(512);
            uint size = 512;
            if (!NativeImports.QueryFullProcessImageNameW(h, 0, sb, ref size)) return null;
            string? name = Path.GetFileNameWithoutExtension(sb.ToString());
            return string.IsNullOrEmpty(name) ? null : name;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (h != IntPtr.Zero) NativeImports.CloseHandle(h);
        }
    }

    private static bool IsProcessElevated(uint pid)
    {
        if (pid == 0) return false;
        IntPtr h = IntPtr.Zero, token = IntPtr.Zero;
        try
        {
            h = NativeImports.OpenProcess(NativeImports.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            if (!NativeImports.OpenProcessToken(h, NativeImports.TOKEN_QUERY, out token)) return false;
            return IsTokenElevated(token);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (token != IntPtr.Zero) NativeImports.CloseHandle(token);
            if (h != IntPtr.Zero) NativeImports.CloseHandle(h);
        }
    }

    private static bool IsCurrentProcessElevated()
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!NativeImports.OpenProcessToken(NativeImports.GetCurrentProcess(), NativeImports.TOKEN_QUERY, out token)) return false;
            return IsTokenElevated(token);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (token != IntPtr.Zero) NativeImports.CloseHandle(token);
        }
    }

    private static bool IsTokenElevated(IntPtr token)
    {
        uint size = (uint)Marshal.SizeOf<NativeImports.TOKEN_ELEVATION>();
        return NativeImports.GetTokenInformation(token, NativeImports.TokenElevation, out var elev, size, out _)
               && elev.TokenIsElevated != 0;
    }

    private void LogFailure(string message)
    {
        long now = Environment.TickCount64;
        if (now - _lastFailLogTick < FailLogIntervalMs) return;
        _lastFailLogTick = now;
        SelfLog.Error("Punct", message);
    }
}
