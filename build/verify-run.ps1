# 真跑取证：启动 KeyDisplay → 注入 Ctrl+K → 截底部条带对比像素差
# 依赖：KEYDISPLAY_DEBUG_INJECTED=1（否则注入键按设计被过滤）
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

$exe = Join-Path $PSScriptRoot "..\src\KeyDisplay.App\bin\Debug\net10.0-windows\KeyDisplay.exe"
if (-not (Test-Path $exe)) { throw "exe 不存在: $exe" }

Get-Process KeyDisplay -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

$env:KEYDISPLAY_DEBUG_INJECTED = "1"
$proc = Start-Process -FilePath $exe -ArgumentList "/quiet" -PassThru
Start-Sleep -Seconds 3

# 1) 覆盖层窗口存在性 + 扩展样式（穿透）验证
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public static class WinApi {
    public delegate bool EWndProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EWndProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int idx);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);

    public static IntPtr FindByTitle(uint pid, string title)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            GetWindowThreadProcessId(h, out uint p);
            if (p == pid) {
                var sb = new StringBuilder(256);
                GetWindowTextW(h, sb, 256);
                if (sb.ToString() == title) { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
"@
$hwnd = [IntPtr]::Zero
for ($try = 0; $try -lt 20; $try++) {
    $hwnd = [WinApi]::FindByTitle([uint32]$proc.Id, "KeyDisplay-Overlay")
    if ($hwnd -ne [IntPtr]::Zero) { break }
    Start-Sleep -Milliseconds 1000
}
if ($hwnd -eq [IntPtr]::Zero) { $proc.Kill(); throw "覆盖层窗口未找到（20s 超时）" }
$ex = [WinApi]::GetWindowLong($hwnd, -20)
[bool]$isTransparent = ($ex -band 0x20) -ne 0
Write-Host ("OVERLAY hwnd={0} visible={1} WS_EX_TRANSPARENT={2}" -f $hwnd, [WinApi]::IsWindowVisible($hwnd), $isTransparent)

$bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
function Shot([string]$path) {
    $bmp = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($bounds.X, $bounds.Y, 0, 0, $bmp.Size)
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

$before = Join-Path $PSScriptRoot "cap_before.png"
$after  = Join-Path $PSScriptRoot "cap_after.png"
Shot $before

# 2) 按住 Ctrl → 按 K → 放 K → 放 Ctrl（正确组合时序）
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Keys {
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    public static void Down(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); }
    public static void Up(byte vk) { keybd_event(vk, 0, 2, UIntPtr.Zero); }
}
"@
[Keys]::Down(0xA2); Start-Sleep -Milliseconds 80
[Keys]::Down(0x4B); Start-Sleep -Milliseconds 80
[Keys]::Up(0x4B);   Start-Sleep -Milliseconds 80
[Keys]::Up(0xA2)
# 鼠标：中心点击（涟漪+左键徽章）
Add-Type @"
using System;using System.Runtime.InteropServices;
public static class Mi2 {
  [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx,dy; public uint data,flags,time; public UIntPtr extra; }
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
}
"@
[void][Mi2]::SetCursorPos(960, 500); Start-Sleep -Milliseconds 150
[Mi2]::mouse_event(0x08,0,0,0,[UIntPtr]::Zero)  # LBUTTONDOWN
Start-Sleep -Milliseconds 120
[Mi2]::mouse_event(0x10,0,0,0,[UIntPtr]::Zero)  # LBUTTONUP
Start-Sleep -Milliseconds 400
Shot $after

# 3) 像素差分：底部条带（徽章）+ 中心条带（点击涟漪/左键徽章）
$a = New-Object System.Drawing.Bitmap($after)
$b = New-Object System.Drawing.Bitmap($before)
function DiffBand([int]$y0,[int]$y1) {
    $d = 0
    for ($y = $y0; $y -lt $y1; $y += 2) {
        for ($x = [Math]::Floor($bounds.Width/2 - 300); $x -lt [Math]::Floor($bounds.Width/2 + 300); $x += 2) {
            $ca = $a.GetPixel($x,$y); $cb = $b.GetPixel($x,$y)
            if ([Math]::Abs($ca.R-$cb.R) + [Math]::Abs($ca.G-$cb.G) + [Math]::Abs($ca.B-$cb.B) -gt 60) { $d++ }
        }
    }
    return $d
}
$diffBottom = DiffBand ($bounds.Height - 260) $bounds.Height
$diffCenter = DiffBand 380 620
$diff = $diffBottom + $diffCenter
$a.Dispose(); $b.Dispose()
Write-Host ("DIFF_BOTTOM={0} DIFF_CENTER={1}" -f $diffBottom, $diffCenter)

# 4) 进程健康：内存
$proc.Refresh()
Write-Host ("PROC_MEM_MB={0:N1}" -f ($proc.WorkingSet64/1MB))

Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
if ($diff -lt 30) { throw "底部条带无显著变化：徽章未渲染（DIFF=$diff）" }
Write-Host "E2E_PASS"
Remove-Item $before, $after -Force -ErrorAction SilentlyContinue
