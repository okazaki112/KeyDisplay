using System.Diagnostics;
using KeyDisplay.Infrastructure.Diagnostics;
using Microsoft.Win32;

namespace KeyDisplay.Infrastructure.Integration;

/// <summary>开机自启：HKCU Run 键值（免管理员）。exe 移动后 Enable 会刷新路径。</summary>
public static class AutoStartRegistry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "KeyDisplay";

    public static bool IsEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch (Exception ex)
        {
            SelfLog.Error("AutoStart", "读取失败", ex);
            return false;
        }
    }

    public static bool SetEnabled(bool enable)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true)
                ?? throw new InvalidOperationException("无法打开 Run 子键");
            if (enable)
            {
                string exe = Environment.ProcessPath
                    ?? Process.GetCurrentProcess().MainModule?.FileName
                    ?? "KeyDisplay.exe";
                key.SetValue(ValueName, "\"" + exe + "\" /quiet", RegistryValueKind.String);
            }
            else
            {
                if (key.GetValue(ValueName) is not null)
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex)
        {
            SelfLog.Error("AutoStart", "设置失败", ex);
            return false;
        }
    }
}
