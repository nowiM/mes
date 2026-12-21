using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;

namespace MesServer.Polling;

/// <summary>서버 시작·통신 복구 때 DB의 계획 → 설정 순으로 PLC에 다시 쓴다(SVR-022).</summary>
public class Resync
{
    private const ushort EquipmentCode = 1;

    private readonly IPlcClient _plc;
    private readonly PlanRepository _plans;
    private readonly SettingRepository _settings;
    private readonly IMesLog _log;
    private readonly TimeSpan _timeout;
    private readonly PlcWriteGate _gate;

    public Resync(IPlcClient plc, PlanRepository plans, SettingRepository settings, IMesLog log, TimeSpan? timeout = null, PlcWriteGate? gate = null)
    {
        _plc = plc;
        _plans = plans;
        _settings = settings;
        _log = log;
        _timeout = timeout ?? PollingWorker.DefaultReadTimeout;
        _gate = gate ?? new PlcWriteGate();
    }

    /// <summary>모두 성공하면 true. 실패하면 원인을 로그에 남기고 false(호출자가 다음 성공 폴링에서 다시 시도).</summary>
    public async Task<bool> RunAsync(CancellationToken ct = default)
    {
        try
        {
            using var _ = await _gate.EnterAsync(ct);
            var plan = await _plans.GetAsync();
            await PlcCall.RunAsync(t => _plc.WritePlanAsync(plan, t), _timeout, ct);
            var s = await _settings.GetAsync(EquipmentCode);
            await PlcCall.RunAsync(t => _plc.WriteSettingsAsync(s, t), _timeout, ct);
            _log.Write(LogKind.Collector, $"재전송 성공 행수={plan.Count} N={s.N} M={s.M} K={s.K} 목표SPM={s.TargetSpm}");
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Write(LogKind.Collector, $"재전송 실패 원인={PlcCall.Reason(ex).ReplaceLineEndings(" ")}");
            return false;
        }
    }
}

/// <summary>PLC 호출 하나에 제한 시간을 건다. 호출이 토큰을 무시해도 제한 시간이 지나면 기다리지 않는다.</summary>
internal static class PlcCall
{
    public const string TimeoutReason = "타임아웃";

    public static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> call, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        Task<T> task;
        try
        {
            task = call(cts.Token);
            return await task.WaitAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && cts.IsCancellationRequested)
        {
            throw new TimeoutException(TimeoutReason);
        }
    }

    public static Task RunAsync(Func<CancellationToken, Task> call, TimeSpan timeout, CancellationToken ct) =>
        RunAsync(async t => { await call(t); return true; }, timeout, ct);

    /// <summary>로그용 원인 문장: PlcCommException이면 Reason, 아니면 메시지.</summary>
    public static string Reason(Exception ex) => ex is PlcCommException p ? p.Reason : ex.Message;
}
