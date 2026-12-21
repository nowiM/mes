using System.Collections.Concurrent;
using System.Text;

namespace MesServer.Logging;

public sealed class LogQueue : IMesLog, IDisposable
{
    private readonly string _rootDir;
    private readonly Func<DateTime> _now;
    private readonly BlockingCollection<(LogKind Kind, DateTime Time, string Message)> _queue = new();
    private readonly Thread _thread;
    private int _disposed;

    public LogQueue(string rootDir, Func<DateTime> now)
    {
        _rootDir = rootDir;
        _now = now;
        _thread = new Thread(Run) { IsBackground = true, Name = "MesLogWriter" };
        _thread.Start();
    }

    public void Write(LogKind kind, string message)
    {
        var time = _now();
        try { _queue.Add((kind, time, message)); }
        catch (ObjectDisposedException) { /* Dispose 뒤 늦은 쓰기(종료 중)는 무시 */ }
        catch (InvalidOperationException) { /* CompleteAdding 뒤 쓰기는 무시 */ }
    }

    private void Run()
    {
        foreach (var (kind, time, message) in _queue.GetConsumingEnumerable())
        {
            try
            {
                var dir = Path.Combine(_rootDir, "log", time.ToString("yyyy-MM-dd"));
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, kind.ToString().ToLowerInvariant() + ".txt");
                File.AppendAllText(file, $"[{time:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}", new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // 로그 기록 실패가 로그 스레드를 죽이지 않게 한다.
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _queue.CompleteAdding();
        _thread.Join();
        _queue.Dispose();
    }
}
