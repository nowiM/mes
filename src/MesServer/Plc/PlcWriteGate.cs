namespace MesServer.Plc;

/// <summary>
/// PLC 쓰기 경로(계획 PUT, 설정 PUT, 재전송)를 한 번에 하나씩만 돌게 하는 문.
/// "검증→PLC 쓰기→DB 저장"과 "DB 읽기→PLC 쓰기"가 서로 끼어들어 PLC와 DB가 어긋나는 것을 막는다.
/// </summary>
public sealed class PlcWriteGate
{
    private readonly SemaphoreSlim _sem = new(1, 1);

    public async Task<IDisposable> EnterAsync(CancellationToken ct = default)
    {
        await _sem.WaitAsync(ct);
        return new Releaser(_sem);
    }

    private sealed class Releaser : IDisposable
    {
        private SemaphoreSlim? _sem;
        public Releaser(SemaphoreSlim sem) => _sem = sem;
        public void Dispose() => Interlocked.Exchange(ref _sem, null)?.Release();
    }
}
