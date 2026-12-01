using System.Windows.Forms;

namespace KeyDisplay.Infrastructure.Integration;

/// <summary>
/// 系统托盘：WinForms NotifyIcon 成熟实现。
/// 背景：手写 Shell_NotifyIconW  marshaling 在本机 Explorer（含清 UDC 缓存+重启后）
/// 仍返回 TRUE 但不渲染图标、NIF_INFO 气泡失败——不再与系统实现博弈，
/// 改用 20 年实战验证的 NotifyIcon（自带 TaskbarCreated 找回与 ShowBalloonTip）。
/// 接口保持与旧手写版兼容：Attach/Show/SetTip/ShowBalloon/ReaddIfLost/Dispose/TrayMouse。
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private NotifyIcon? _icon;
    private string _tip = "键显 KeyDisplay";

    /// <summary>左/右/双击（传回 MouseButtons 数值，语义同旧 WM_ 消息号映射由调用方处理）。</summary>
    public event Action<MouseButtons>? TrayMouseButton;

    /// <summary>兼容旧签名（WM_ 消息号：0x0202 左键起、0x0205 右键起）。</summary>
    public event Action<int>? TrayMouse;

    public bool IsVisible { get; private set; }

    /// <summary>NotifyIcon 自管宿主窗口，此参数仅保留接口兼容。</summary>
    public void Attach(IntPtr hwnd)
    {
        _ = hwnd;
        if (_icon is null)
        {
            _icon = new NotifyIcon
            {
                Text = _tip,
                Visible = false,
            };
            _icon.MouseUp += (_, e) =>
            {
                TrayMouseButton?.Invoke(e.Button);
                TrayMouse?.Invoke(e.Button switch
                {
                    MouseButtons.Left => e.Clicks >= 2 ? 0x0203 : 0x0202,
                    MouseButtons.Right => 0x0205,
                    _ => 0,
                });
            };
        }
    }

    /// <summary>显示图标。hIcon 由 UI 层生成（句柄所有权仍在调用方，本类不销毁）。</summary>
    public bool Show(IntPtr hIcon)
    {
        if (_icon is null) Attach(IntPtr.Zero);
        if (_icon is null) return false;
        try
        {
            if (hIcon != IntPtr.Zero)
                _icon.Icon = System.Drawing.Icon.FromHandle(hIcon);
            _icon.Visible = true;
            IsVisible = true;
            return true;
        }
        catch (Exception ex)
        {
            Diagnostics.SelfLog.Error("Tray", "NotifyIcon 显示失败", ex);
            IsVisible = false;
            return false;
        }
    }

    public void SetTip(string tip)
    {
        _tip = tip;
        if (_icon is null) return;
        // NotifyIcon.Text 上限 127 字符（旧版 63），截断保险
        _icon.Text = tip.Length > 120 ? tip[..120] : tip;
    }

    /// <summary>气泡通知。失败落日志不打断主流程。</summary>
    public void ShowBalloon(string title, string text)
    {
        if (_icon is null or { Visible: false }) return;
        try
        {
            _icon.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Diagnostics.SelfLog.Error("Tray", "气泡通知发送失败（不影响主功能）", ex);
        }
    }

    /// <summary>NotifyIcon 内部已处理 explorer 重启找回；保留接口，返回当前可见性。</summary>
    public bool ReaddIfLost() => IsVisible;

    /// <summary>兼容旧消息分发接口：NotifyIcon 自己收消息，此调用恒 false。</summary>
    public bool Dispatch(IntPtr wParam, IntPtr lParam)
    {
        _ = wParam; _ = lParam;
        return false;
    }

    public void Dispose()
    {
        if (_icon is null) return;
        try
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
        catch (Exception ex)
        {
            Diagnostics.SelfLog.Error("Tray", "释放图标异常", ex);
        }
        _icon = null;
        IsVisible = false;
    }
}
