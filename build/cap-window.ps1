# 截取指定标题窗口为 PNG（PrintWindow，不受遮挡影响）
param(
    [string]$Title = "键显 · 设置",
    [string]$Out = "shot.png"
)
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class Cap {
    public delegate bool EWndProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EWndProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdcBlt, uint flags);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L,T,R,B; }
    public static IntPtr Find(string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h,l)=>{ var sb=new StringBuilder(256); GetWindowTextW(h,sb,256);
            if (sb.ToString()==title) { found=h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
}
"@
$h = [Cap]::Find($Title)
if ($h -eq [IntPtr]::Zero) { throw "窗口未找到: $Title" }
$r = New-Object Cap+RECT
[void][Cap]::GetWindowRect($h, [ref]$r)
$w = $r.R - $r.L; $hh = $r.B - $r.T
if ($w -le 0 -or $hh -le 0) { throw "窗口尺寸异常 ${w}x${hh}" }
$bmp = New-Object System.Drawing.Bitmap($w, $hh)
$pg = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $pg.GetHdc()
[void][Cap]::PrintWindow($h, $hdc, 2)  # PW_RENDERFULLCONTENT
$pg.ReleaseHdc($hdc)
$pg.Dispose()
# $Out 支持绝对路径；相对路径按脚本目录解析
$outFull = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $PSScriptRoot $Out }
$bmp.Save($outFull, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
"saved: $outFull (${w}x${hh})"
