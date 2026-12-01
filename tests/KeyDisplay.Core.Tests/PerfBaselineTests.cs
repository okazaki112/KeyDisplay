using System.Diagnostics;
using KeyDisplay.Core.Config;
using Xunit;
using Xunit.Abstractions;

namespace KeyDisplay.Core.Tests;

/// <summary>
/// 1.0.5 性能基线探针：量化 Clone / 配置操作的对象分配。
/// 结果写入 qa/perf/baseline.json，供优化前后对比。零新依赖。
/// </summary>
public class PerfBaselineTests
{
    private readonly ITestOutputHelper _out;
    public PerfBaselineTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Measure_Clone_JsonRoundTrip()
    {
        var s = AppSettings.CreateDefault();
        s.Layout.MapAnchor = ScreenAnchor.TopLeft;
        s.Layout.MapOpacityPercent = 55;
        s.Filter.IgnoreCombos.AddRange(["ctrl+a", "win+l", "alt+f4"]);

        // 预热
        for (int i = 0; i < 50; i++) _ = s.Clone();

        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long before = GC.GetTotalAllocatedBytes(precise: true);
        int gc0 = GC.CollectionCount(0);
        const int N = 1000;
        for (int i = 0; i < N; i++) _ = s.Clone();
        long bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
        int gcDelta = GC.CollectionCount(0) - gc0;

        double per = bytes / (double)N;
        _out.WriteLine($"Clone: {per:F0} bytes/op, GC0 delta={gcDelta}");
        PerfProbe.Record("Clone_JsonRoundTrip", per, gcDelta);
        Assert.True(per > 0);
    }

    [Fact]
    public void Measure_ClampValues()
    {
        var s = AppSettings.CreateDefault();
        for (int i = 0; i < 50; i++) s.ClampValues();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long before = GC.GetTotalAllocatedBytes(precise: true);
        const int N = 5000;
        for (int i = 0; i < N; i++) s.ClampValues();
        double per = (GC.GetTotalAllocatedBytes(precise: true) - before) / (double)N;
        _out.WriteLine($"ClampValues: {per:F0} bytes/op");
        PerfProbe.Record("ClampValues", per, 0);
        Assert.True(per > 0);
    }
}

/// <summary>把探针结果追加到 qa/perf/measurements.json（线程安全）。</summary>
internal static class PerfProbe
{
    private static readonly object Gate = new();
    internal static void Record(string name, double bytesPerOp, int gc0Delta)
    {
        lock (Gate)
        {
            string dir = Path.Combine(FindRoot(), "qa", "perf");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "measurements.json");
            // 默认写 adhoc：全量 dotnet test 不应覆盖 before/after 基线。
            // 只有显式 PERF_PHASE=before / after / final 才写入对应阶段。
            string phase = Environment.GetEnvironmentVariable("PERF_PHASE") ?? "adhoc";
            var list = File.Exists(path)
                ? System.Text.Json.JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path)) ?? []
                : [];
            list.RemoveAll(e => e.Phase == phase && e.Name == name);
            list.Add(new Entry { Phase = phase, Name = name, BytesPerOp = bytesPerOp, Gc0Delta = gc0Delta });
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(list, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "KeyDisplay.sln"))
               && !File.Exists(Path.Combine(d.FullName, "KeyDisplay.slnx"))) d = d.Parent;
        return d?.FullName ?? AppContext.BaseDirectory;
    }

    internal sealed class Entry
    {
        public string Phase { get; set; } = "";
        public string Name { get; set; } = "";
        public double BytesPerOp { get; set; }
        public int Gc0Delta { get; set; }
    }
}
