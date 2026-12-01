# UIA 从 Shell_TrayWnd 句柄枚举通知区域（取证托盘图标实况）
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;using System.Runtime.InteropServices;
public static class W { [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowW(string c,string t); }
"@
$hwnd = [W]::FindWindowW("Shell_TrayWnd", $null)
if ($hwnd -eq [IntPtr]::Zero) { Write-Output "NO_TASKBAR_HWND"; exit 1 }
$tb = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
Write-Output ("taskbar name: " + $tb.Current.Name)

# 全量收集 Button 名称
$condBtn = [System.Windows.Automation.PropertyCondition]::new(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
    [System.Windows.Automation.ControlType]::Button)
$buttons = $tb.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condBtn)
Write-Output ("buttons=" + $buttons.Count)
foreach ($b in $buttons) {
    Write-Output ("  [" + $b.Current.Name + "]")
}
