using System.Diagnostics;
using System.IO;

namespace KeyDisplay.Infrastructure.Diagnostics;

/// <summary>
/// 生产诊断日志（零吞错纪律）：钩子/注册/IO 异常一律落盘 + 内存计数，
/// 禁止空 catch。路径 %LOCALAPPDATA%\KeyDisplay\logs\selflog.txt，200KB 滚动。
/// </summary>
public static class SelfLog
{
    private static readonly object Gate = new();
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyDisplay", "logs");
    private static readonly string FilePath = Path.Combine(Dir, "selflog.txt");
    private const long MaxBytes = 200_000;
    private static long _seq;

    /// <summary>已记录的异常/事件数（供 UI 健康提示取数）。</summary>
    public static long IssueCount => Interlocked.Read(ref _seq);

    public static void Error(string area, string message, Exception? ex = null)
    {
        Interlocked.Increment(ref _seq);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > MaxBytes)
                    fi.MoveTo(FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{area}] {message}{(ex is null ? "" : " | " + ex.GetType().Name + ": " + ex.Message)}{Environment.NewLine}");
            }
        }
        catch (Exception logEx)
        {
            // 日志本身失败无路可去：退化为 Debug 输出（不静默丢失）
            Debug.WriteLine("[SelfLog-failed] " + logEx.Message);
        }
    }

    public static void Info(string area, string message) => Error(area, message);
}
