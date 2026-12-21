using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;

namespace MesServer.Polling;

/// <summary>
/// 주기(기본 10초)마다 PLC를 읽어 DB에 저장하고 통신 상태를 갱신한다(SVR-002, 004~007).
/// 읽기마다 주기보다 짧은 제한 시간을 걸어 응답 없는 PLC가 다음 주기를 밀지 않게 한다 [RF-3].
/// 끊김→정상 전이(서버 시작 후 첫 성공 포함) 뒤에는 재전송을 성공할 때까지 성공 폴링마다 시도한다.
/// </summary>
public class PollingWorker : BackgroundService
{
    public static readonly TimeSpan DefaultPeriod = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan DefaultReadTimeout = TimeSpan.FromSeconds(3);

    private readonly IPlcClient _plc;
    private readonly CommState _state;
    private readonly ReadingRepository _readings;
    private readonly Resync _resync;
    private readonly IMesLog _log;
    private readonly Func<DateTime> _now;
    private readonly TimeSpan _period;
    private readonly TimeSpan _readTimeout;
    private bool _resyncPending;

    public PollingWorker(IPlcClient plc, CommState state, ReadingRepository readings, Resync resync, IMesLog log,
        Func<DateTime> now, TimeSpan? period = null, TimeSpan? readTimeout = null)
    {
        _period = period ?? DefaultPeriod;
        _readTimeout = readTimeout ?? DefaultReadTimeout;
        if (_period <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(period));
        if (_readTimeout <= TimeSpan.Zero || _readTimeout >= _period)
            throw new ArgumentOutOfRangeException(nameof(readTimeout), "읽기 제한 시간은 0보다 크고 주기보다 짧아야 한다.");
        _plc = plc;
        _state = state;
        _readings = readings;
        _resync = resync;
        _log = log;
        _now = now;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_period);
        try
        {
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // 루프는 호스트 종료 말고는 멈추지 않는다.
                    _log.Write(LogKind.Collector, $"폴링 오류 원인={ex.Message.ReplaceLineEndings(" ")}");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>폴링 한 번: 읽기 → 저장 → 상태 → 로그 → (필요하면) 재전송.</summary>
    internal async Task RunOnceAsync(CancellationToken ct)
    {
        PlcReading r;
        try
        {
            r = await PlcCall.RunAsync(_plc.ReadAsync, _readTimeout, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _state.OnFailure();
            _log.Write(LogKind.Collector, $"폴링 실패 원인={PlcCall.Reason(ex).ReplaceLineEndings(" ")} 연속={_state.ConsecutiveFailures}");
            return;
        }

        var at = _now();
        try
        {
            await _readings.InsertAsync(at, r);
        }
        catch (Exception ex)
        {
            // 통신은 됐지만 저장 실패: 상태는 건드리지 않고 재전송도 하지 않는다.
            _log.Write(LogKind.Collector, $"DB 저장 실패 원인={ex.Message.ReplaceLineEndings(" ")}");
            return;
        }

        if (_state.OnSuccess(r, at)) _resyncPending = true;
        _log.Write(LogKind.Collector,
            $"폴링 성공 설비={r.Equipment} 현재={r.CurrentProduct} 다음={r.NextProduct} 수량={r.Qty}/{r.TargetQty} 가동={(r.Running ? 1 : 0)}");

        if (_resyncPending && await _resync.RunAsync(ct))
            _resyncPending = false;
    }
}
