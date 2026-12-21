using System.Diagnostics;
using System.Net.Sockets;
using FakePlc.Core;
using NModbus;

namespace MesServer.Plc;

/// <summary>
/// NModbus TCP 마스터(unit id 1). 호출마다 새 TCP 연결 → 요청 → 해제하므로 끊긴 연결이 남지 않는다.
/// 타임아웃은 연결+요청 전체에 걸린다: 내부 타임아웃이면 <see cref="PlcCommException"/>(Timeout),
/// 호출자 토큰이 취소되면 <see cref="OperationCanceledException"/>을 그대로 던진다.
/// </summary>
public sealed class ModbusPlcClient : IPlcClient
{
    private const byte UnitId = 1;
    private const ushort SnapshotLength = 8; // 0~7

    private static readonly ModbusFactory Factory = new();

    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _timeout;

    public ModbusPlcClient(string host, int port, TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        _host = host;
        _port = port;
        _timeout = timeout;
    }

    public async Task<PlcReading> ReadAsync(CancellationToken ct)
    {
        var r = await RunAsync(m => m.ReadHoldingRegistersAsync(UnitId, Reg.Equipment, SnapshotLength), ct);
        if (r.Length != SnapshotLength)
            throw new PlcCommException(PlcCommFailure.ResponseError, $"응답 오류: 레지스터 {r.Length}칸 수신(8칸 필요)");
        return new PlcReading(
            r[Reg.Equipment], r[Reg.CurrentProduct], r[Reg.NextProduct], r[Reg.Qty],
            r[Reg.Running] != 0, r[Reg.CurrentSpm], r[Reg.TargetSpm], r[Reg.TargetQty]);
    }

    /// <summary>주소 100부터 73칸을 FC16 한 번으로 쓴다.</summary>
    public Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct)
    {
        var block = PlanCodec.Encode(rows);
        return RunAsync(async m =>
        {
            await m.WriteMultipleRegistersAsync(UnitId, Reg.PlanCount, block);
            return true;
        }, ct);
    }

    /// <summary>6번(목표 SPM) 1칸, 이어서 200~202(N, M, K) 3칸을 각각 FC16으로 쓴다.</summary>
    public Task WriteSettingsAsync(PlcSettings s, CancellationToken ct) =>
        RunAsync(async m =>
        {
            await m.WriteMultipleRegistersAsync(UnitId, Reg.TargetSpm, new[] { s.TargetSpm });
            await m.WriteMultipleRegistersAsync(UnitId, Reg.N, new[] { s.N, s.M, s.K });
            return true;
        }, ct);

    private async Task<T> RunAsync<T>(Func<IModbusMaster, Task<T>> op, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();
        using var timeoutCts = new CancellationTokenSource(_timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        using var tcp = new TcpClient();

        try
        {
            await tcp.ConnectAsync(_host, _port, linked.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new PlcCommException(PlcCommFailure.Timeout, $"타임아웃: {_timeout.TotalMilliseconds:0}ms 안에 연결되지 않음");
        }
        catch (SocketException ex)
        {
            throw new PlcCommException(PlcCommFailure.ConnectFailure, $"연결 실패: {_host}:{_port} ({ex.SocketErrorCode})", ex);
        }

        // 스트림 자체의 송수신 제한도 남은 시간으로 둔다(응답 없는 상대에 스레드가 묶이지 않게).
        int remainingMs = Math.Max(1, (int)(_timeout - sw.Elapsed).TotalMilliseconds);
        tcp.ReceiveTimeout = remainingMs;
        tcp.SendTimeout = remainingMs;
        using var master = Factory.CreateMaster(tcp);
        master.Transport.ReadTimeout = remainingMs;
        master.Transport.WriteTimeout = remainingMs;
        master.Transport.Retries = 0;

        Task<T> opTask;
        try
        {
            opTask = op(master);
        }
        catch (Exception ex)
        {
            throw Classify(ex, ct);
        }

        var cancelled = Task.Delay(Timeout.Infinite, linked.Token);
        if (await Task.WhenAny(opTask, cancelled) != opTask)
        {
            // 버려지는 요청: 소켓을 닫아 끝내고 예외는 관찰만 한다.
            tcp.Dispose();
            _ = opTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            ct.ThrowIfCancellationRequested();
            throw new PlcCommException(PlcCommFailure.Timeout, $"타임아웃: {_timeout.TotalMilliseconds:0}ms 안에 응답 없음");
        }

        try
        {
            return await opTask;
        }
        catch (Exception ex)
        {
            throw Classify(ex, ct);
        }
    }

    private Exception Classify(Exception ex, CancellationToken ct)
    {
        if (ex is OperationCanceledException && ct.IsCancellationRequested) return ex;
        if (ex is SlaveException se)
            return new PlcCommException(PlcCommFailure.ResponseError, $"응답 오류: Modbus 예외 코드 {se.SlaveExceptionCode}", ex);
        if (IsTimeout(ex))
            return new PlcCommException(PlcCommFailure.Timeout, $"타임아웃: {_timeout.TotalMilliseconds:0}ms 안에 응답 없음", ex);
        return new PlcCommException(PlcCommFailure.ResponseError, $"응답 오류: {ex.Message}", ex);
    }

    private static bool IsTimeout(Exception ex)
    {
        for (Exception? e = ex; e != null; e = e.InnerException)
            if (e is TimeoutException || e is SocketException { SocketErrorCode: SocketError.TimedOut })
                return true;
        return false;
    }
}
