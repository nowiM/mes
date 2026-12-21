using MesServer.Logging;
using Xunit;

namespace MesServer.Tests.Logging;

public class LogQueueTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mes-log-" + Guid.NewGuid().ToString("N"));

    public LogQueueTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Path_(string date, string file) => Path.Combine(_root, "log", date, file);

    [Fact]
    public void Writes_line_with_timestamp_prefix()
    {
        var q = new LogQueue(_root, () => new DateTime(2026, 12, 21, 10, 0, 10));
        q.Write(LogKind.Collector, "폴링 성공 설비=1 현재=1 다음=2 수량=120/5000 가동=1");
        q.Dispose();
        var lines = File.ReadAllLines(Path_("2026-12-21", "collector.txt"));
        Assert.Equal(new[] { "[2026-12-21 10:00:10] 폴링 성공 설비=1 현재=1 다음=2 수량=120/5000 가동=1" }, lines);
    }

    [Fact]
    public void Separates_files_by_kind()
    {
        var q = new LogQueue(_root, () => new DateTime(2026, 12, 21, 10, 0, 0));
        q.Write(LogKind.Collector, "c");
        q.Write(LogKind.Api, "a");
        q.Write(LogKind.Client, "k");
        q.Write(LogKind.Process, "p");
        q.Dispose();
        Assert.Equal("[2026-12-21 10:00:00] c", File.ReadAllText(Path_("2026-12-21", "collector.txt")).Trim());
        Assert.Equal("[2026-12-21 10:00:00] a", File.ReadAllText(Path_("2026-12-21", "api.txt")).Trim());
        Assert.Equal("[2026-12-21 10:00:00] k", File.ReadAllText(Path_("2026-12-21", "client.txt")).Trim());
        Assert.Equal("[2026-12-21 10:00:00] p", File.ReadAllText(Path_("2026-12-21", "process.txt")).Trim());
    }

    [Fact]
    public void Uses_date_folder_of_log_time()
    {
        var t = new DateTime(2026, 12, 21, 23, 59, 59);
        var q = new LogQueue(_root, () => t);
        q.Write(LogKind.Api, "before");
        t = new DateTime(2026, 12, 22, 0, 0, 1);
        q.Write(LogKind.Api, "after");
        q.Dispose();
        Assert.Equal("[2026-12-21 23:59:59] before", File.ReadAllText(Path_("2026-12-21", "api.txt")).Trim());
        Assert.Equal("[2026-12-22 00:00:01] after", File.ReadAllText(Path_("2026-12-22", "api.txt")).Trim());
    }

    [Fact]
    public void Preserves_order_from_many_threads()
    {
        var q = new LogQueue(_root, () => new DateTime(2026, 12, 21, 10, 0, 0));
        var threads = Enumerable.Range(0, 8).Select(t => new Thread(() =>
        {
            for (int i = 0; i < 100; i++) q.Write(LogKind.Collector, $"t{t} n{i}");
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        q.Dispose();
        var lines = File.ReadAllLines(Path_("2026-12-21", "collector.txt"));
        Assert.Equal(800, lines.Length);
        for (int t = 0; t < 8; t++)
        {
            var mine = lines.Where(l => l.Contains($" t{t} n")).Select(l => int.Parse(l[(l.LastIndexOf('n') + 1)..])).ToList();
            Assert.Equal(Enumerable.Range(0, 100), mine);
        }
    }

    [Fact]
    public void Dispose_flushes_pending_lines()
    {
        var q = new LogQueue(_root, () => new DateTime(2026, 12, 21, 10, 0, 0));
        for (int i = 0; i < 500; i++) q.Write(LogKind.Process, $"line {i}");
        q.Dispose();
        Assert.Equal(500, File.ReadAllLines(Path_("2026-12-21", "process.txt")).Length);
    }

    [Fact]
    public void Write_after_dispose_is_ignored()
    {
        var q = new LogQueue(_root, () => new DateTime(2026, 12, 21, 10, 0, 0));
        q.Write(LogKind.Process, "before");
        q.Dispose();
        var ex = Record.Exception(() => q.Write(LogKind.Process, "late"));
        Assert.Null(ex);
        Assert.Equal(new[] { "[2026-12-21 10:00:00] before" }, File.ReadAllLines(Path_("2026-12-21", "process.txt")));
    }
}
