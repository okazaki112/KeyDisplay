# 托盘生命周期取证：关设置窗→进程存活→托盘注册成功路径
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root "src\KeyDisplay.App\bin\Debug\net10.0-windows\KeyDisplay.exe"

Get-Process KeyDisplay -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class Life {
    public delegate bool E(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(E cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    public static IntPtr FindSettings(uint pid) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            GetWindowThreadProcessId(h, out uint p);
            if (p == pid) { var sb = new StringBuilder(256); GetWindowTextW(h, sb, 256);
                if (sb.ToString().Contains("\u8BBE\u7F6E")) { found = h; return false; } }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static IntPtr FindOverlay(uint pid) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            GetWindowThreadProcessId(h, out uint p);
            if (p == pid) { var sb = new StringBuilder(256); GetWindowTextW(h, sb, 256);
                if (sb.ToString() == "KeyDisplay-Overlay") { found = h; return false; } }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
"@

$p = Start-Process $exe -ArgumentList "/settings" -PassThru
Start-Sleep 6
$pid1 = [uint32]$p.Id
$settings = [Life]::FindSettings($pid1)
$overlay = [Life]::FindOverlay($pid1)
Write-Host "settings_hwnd=$settings overlay_hwnd=$overlay"
if ($settings -eq [IntPtr]::Zero) { Stop-Process -Id $p.Id -Force; throw "设置窗未出现" }

# 关闭设置窗（WM_CLOSE → Closing 守卫）
[void][Life]::PostMessageW($settings, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
Start-Sleep 3

if (Get-Process -Id $p.Id -ErrorAction SilentlyContinue) {
    Write-Host "PROC_ALIVE_AFTER_SETTINGS_CLOSE ✓"
} else {
    Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
    throw "关闭设置窗后进程退出（托盘驻留失效）"
}

# 覆盖层仍在
$overlay2 = [Life]::FindOverlay($pid1)
if ($overlay2 -eq [IntPtr]::Zero) { throw "覆盖层消失" }
Write-Host "OVERLAY_STILL_PRESENT ✓"

$log = "$env:LOCALAPPDATA\KeyDisplay\logs\selflog.txt"
$recent = Get-Content $log -Tail 12 -Encoding utf8
$trayFail = $recent | Where-Object { $_ -match "托盘不可用" }
if ($trayFail) { Write-Host "TRAY_REGISTER_FAILED（设置窗关闭应弹退出询问）: $trayFail" }
else { Write-Host "TRAY_OK_PATH ✓" }

Stop-Process -Id $p.Id -Force
Write-Host "LIFE_E2E_PASS"
