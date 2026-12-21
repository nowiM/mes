using System.Diagnostics;
using Dapper;
using FakePlc.Core;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Polling;
using MesServer.Tests.Auth;

namespace MesServer.Tests.Polling;

/// <summary>호출 순서를 기록하는 가짜 PLC. 읽기 동작은 큐에서 하나씩 꺼내고, 비면 Default를 쓴다.</summary>
public sealed class FakePlcClient : IPlcClient
{
    public static readonly PlcReading Sample = new(1, 1, 2, 120, true, 60, 60, 5000);

    readonly object _gate = new();
    readonly Queue<Func<CancellationToken, Task<PlcReading>>> _reads = new();
    readonly List<string> _calls = new();
    readonly Stopwatch _sw = Stopwatch.StartNew();

    public Func<CancellationToken, Task<PlcReading>> Default { get; set; } = _ => Task.FromResult(Sample);
    public Queue<Exception?> PlanResults { get; } = new();
    public Queue<Exception?> SettingResults { get; } = new();
    public List<IReadOnlyList<PlanRow>> Plans { get; } = new();
    public List<PlcSettings> Settings { get; } = new();
    public List<TimeSpan> ReadStarts { get; } = new();

    public string[] Calls { get { lock (_gate) return _calls.ToArray(); } }
    public int ReadCount { get { lock (_gate) return ReadStarts.Count; } }
    public TimeSpan[] ReadStartTimes { get { lock (_gate) return ReadStarts.ToArray(); } }

    public FakePlcClient Then(Func<CancellationToken, Task<PlcReading>> read) { lock (_gate) _reads.Enqueue(read); return this; }
    public FakePlcClient ThenOk(PlcReading? r = null) => Then(_ => Task.FromResult(r ?? Sample));
    public FakePlcClient ThenFail(Exception ex) => Then(_ => Task.FromException<PlcReading>(ex));

    public Task<PlcReading> ReadAsync(CancellationToken ct)
    {
        Func<CancellationToken, Task<PlcReading>> f;
        lock (_gate)
        {
            _calls.Add("Read");
            ReadStarts.Add(_sw.Elapsed);
            f = _reads.Count > 0 ? _reads.Dequeue() : Default;
        }
        return f(ct);
    }

    public Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct)
    {
        Exception? ex;
        lock (_gate) { _calls.Add("WritePlan"); Plans.Add(rows); ex = PlanResults.Count > 0 ? PlanResults.Dequeue() : null; }
        return ex is null ? Task.CompletedTask : Task.FromException(ex);
    }

    public Task WriteSettingsAsync(PlcSettings s, CancellationToken ct)
    {
        Exception? ex;
        lock (_gate) { _calls.Add("WriteSettings"); Settings.Add(s); ex = SettingResults.Count > 0 ? SettingResults.Dequeue() : null; }
        return ex is null ? Task.CompletedTask : Task.FromException(ex);
    }

    public static async Task<PlcReading> Hang(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("unreachable");
    }
}

[Collection("Db")]
public class PollingWorkerTests : IAsyncLifetime
{
    static readonly DateTime T0 = new(2026, 12, 21, 10, 0, 10);
    const string SuccessLine = "폴링 성공 설비=1 현재=1 다음=2 수량=120/5000 가동=1";
    const string ResyncOk = "재전송 성공 행수=6 N=1 M=5 K=1 목표SPM=60";

    readonly FakePlcClient _plc = new();
    readonly FakeLog _log = new();
    readonly CommState _state = new();
    DateTime _now = T0;
    Db _db = null!;

    public async Task InitializeAsync()
    {
        _db = await TestDb.ResetAsync();
        await new DbInitializer(_db).InitializeAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    PollingWorker Worker(TimeSpan? period = null, TimeSpan? readTimeout = null)
    {
        var resync = new Resync(_plc, new PlanRepository(_db), new SettingRepository(_db), _log, readTimeout);
        return new PollingWorker(_plc, _state, new ReadingRepository(_db), resync, _log, () => _now, period, readTimeout);
    }

    string[] Collector => _log.Messages(LogKind.Collector);

    async Task<int> Count(string table)
    {
        await using var c = await _db.OpenAsync();
        return await c.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table}");
    }

    static async Task WaitUntil(Func<bool> cond, int timeoutMs = 5000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("condition not met in time");
            await Task.Delay(10);
        }
    }

    [DbFact]
    public async Task Success_inserts_reading_and_upserts_status_and_logs()
    {
        var w = Worker();
        await w.RunOnceAsync(CancellationToken.None);
        _now = T0.AddSeconds(10);
        await w.RunOnceAsync(CancellationToken.None); // 같은 값이어도 다시 INSERT

        Assert.Equal(2, await Count("equipment_reading"));
        Assert.Equal(1, await Count("equipment_status"));
        await using var c = await _db.OpenAsync();
        var row = await c.QueryFirstAsync<(DateTime At, int Eq, int Cur, int Next, int Qty, int Target, bool Run, int Spm, int TSpm)>(
            @"SELECT received_at, equipment_code, current_product_code, next_product_code, production_qty, target_qty,
                     running, current_spm, target_spm FROM equipment_reading ORDER BY id");
        Assert.Equal((T0, 1, 1, 2, 120, 5000, true, 60, 60), row);
        Assert.Equal(T0.AddSeconds(10), await new ReadingRepository(_db).GetLastReceivedAtAsync(1));
        Assert.Null(await new ReadingRepository(_db).GetLastReceivedAtAsync(2));

        Assert.Equal(new[] { SuccessLine, SuccessLine }, Collector.Where(m => m.StartsWith("폴링 성공")));
        Assert.False(_state.IsDown);
        Assert.Equal(FakePlcClient.Sample, _state.LastReading);
        Assert.Equal(T0.AddSeconds(10), _state.LastReceivedAt);
    }

    [DbFact]
    public async Task Failure_writes_nothing_to_db_and_logs_reason_with_consecutive_count()
    {
        _plc.ThenFail(new PlcCommException(PlcCommFailure.ConnectFailure, "연결 실패: 127.0.0.1:502 (ConnectionRefused)"))
            .ThenFail(new InvalidOperationException("예상 못한 오류"));
        var w = Worker();
        await w.RunOnceAsync(CancellationToken.None);
        await w.RunOnceAsync(CancellationToken.None);

        Assert.Equal(0, await Count("equipment_reading"));
        Assert.Equal(0, await Count("equipment_status"));
        Assert.Equal(new[]
        {
            "폴링 실패 원인=연결 실패: 127.0.0.1:502 (ConnectionRefused) 연속=1",
            "폴링 실패 원인=예상 못한 오류 연속=2",
        }, Collector);
        Assert.Equal(2, _state.ConsecutiveFailures);
        Assert.True(_state.IsDown);
        Assert.Equal(new[] { "Read", "Read" }, _plc.Calls);
    }

    [DbFact]
    public async Task Db_failure_logs_reason_and_leaves_state_untouched()
    {
        await using (var c = await _db.OpenAsync())
            await c.ExecuteAsync("DROP TABLE equipment_reading");
        var w = Worker();
        await w.RunOnceAsync(CancellationToken.None);

        var line = Assert.Single(Collector);
        Assert.StartsWith("DB 저장 실패 원인=", line);
        Assert.True(_state.IsDown);
        Assert.Equal(0, _state.ConsecutiveFailures);
        Assert.Null(_state.LastReading);
        Assert.Equal(new[] { "Read" }, _plc.Calls); // 재전송 없음
        Assert.Equal(0, await Count("equipment_status")); // 같은 트랜잭션
    }

    [DbFact]
    public async Task Keeps_polling_after_failure()
    {
        _plc.ThenFail(new PlcCommException(PlcCommFailure.ConnectFailure, "연결 실패"))
            .ThenFail(new Exception("아무 예외"));
        var w = Worker(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(50));
        await w.StartAsync(CancellationToken.None);
        await WaitUntil(() => Collector.Contains(SuccessLine));
        await w.StopAsync(CancellationToken.None);

        Assert.True(_plc.ReadCount >= 3);
        Assert.Equal("폴링 실패 원인=연결 실패 연속=1", Collector[0]);
        Assert.Equal("폴링 실패 원인=아무 예외 연속=2", Collector[1]);
        Assert.Equal(SuccessLine, Collector[2]);
    }

    [DbFact]
    public async Task Resync_on_first_success_after_start_writes_plan_then_settings_in_order()
    {
        var w = Worker();
        await w.RunOnceAsync(CancellationToken.None);

        Assert.Equal(new[] { "Read", "WritePlan", "WriteSettings" }, _plc.Calls);
        Assert.Equal(DefaultPlan.Rows, Assert.Single(_plc.Plans));
        Assert.Equal(PlcSettings.Default, Assert.Single(_plc.Settings));
        Assert.Equal(new[] { SuccessLine, ResyncOk }, Collector);

        await w.RunOnceAsync(CancellationToken.None); // 정상→정상: 재전송 없음
        Assert.Equal(new[] { "Read", "WritePlan", "WriteSettings", "Read" }, _plc.Calls);
    }

    [DbFact]
    public async Task Resync_after_recovery_from_down()
    {
        var w = Worker();
        await w.RunOnceAsync(CancellationToken.None); // 첫 성공 → 재전송 1

        for (int i = 0; i < 9; i++) _plc.ThenFail(new PlcCommException("연결 실패"));
        _plc.ThenOk();
        for (int i = 0; i < 10; i++) await w.RunOnceAsync(CancellationToken.None); // 9회 실패는 정상 유지 → 재전송 없음
        Assert.Single(_plc.Plans);

        for (int i = 0; i < 10; i++) _plc.ThenFail(new PlcCommException("연결 실패"));
        _plc.ThenOk();
        for (int i = 0; i < 10; i++) await w.RunOnceAsync(CancellationToken.None);
        Assert.True(_state.IsDown);
        Assert.Contains("폴링 실패 원인=연결 실패 연속=10", Collector);
        await w.RunOnceAsync(CancellationToken.None); // 끊김→정상 → 재전송 2

        Assert.False(_state.IsDown);
        Assert.Equal(2, _plc.Plans.Count);
        Assert.Equal(2, _plc.Settings.Count);
        Assert.Equal(new[] { "Read", "WritePlan", "WriteSettings" }, _plc.Calls[^3..]);
        Assert.Equal(2, Collector.Count(m => m == ResyncOk));
    }

    [DbFact]
    public async Task Resync_failure_retries_on_next_successful_poll()
    {
        _plc.PlanResults.Enqueue(new PlcCommException(PlcCommFailure.ConnectFailure, "연결 실패: 거부"));
        _plc.PlanResults.Enqueue(null);
        _plc.SettingResults.Enqueue(new TimeoutException("설정 응답 없음"));
        var w = Worker();

        await w.RunOnceAsync(CancellationToken.None); // 계획 쓰기 실패 → 설정은 쓰지 않음
        Assert.Equal(new[] { "Read", "WritePlan" }, _plc.Calls);
        Assert.Equal("재전송 실패 원인=연결 실패: 거부", Collector[^1]);

        await w.RunOnceAsync(CancellationToken.None); // 계획 성공, 설정 실패 → 플래그 유지
        Assert.Equal(new[] { "Read", "WritePlan", "Read", "WritePlan", "WriteSettings" }, _plc.Calls);
        Assert.Equal("재전송 실패 원인=설정 응답 없음", Collector[^1]);

        await w.RunOnceAsync(CancellationToken.None); // 다시 시도 → 성공
        Assert.Equal(ResyncOk, Collector[^1]);
        Assert.Equal(3, _plc.Plans.Count);
        Assert.Equal(2, _plc.Settings.Count);

        await w.RunOnceAsync(CancellationToken.None); // 성공 후에는 재전송 없음
        Assert.Equal("Read", _plc.Calls[^1]);
        Assert.Equal(3, _plc.Plans.Count);
        Assert.Equal(4, Collector.Count(m => m == SuccessLine)); // 재전송 실패와 무관하게 폴링은 성공
    }

    [DbFact] // [RF-3]
    public async Task Hanging_plc_does_not_delay_next_cycle()
    {
        _plc.Default = FakePlcClient.Hang; // 취소 토큰이 올 때까지 끝나지 않음
        var period = TimeSpan.FromMilliseconds(200);
        var w = Worker(period, TimeSpan.FromMilliseconds(80));
        await w.StartAsync(CancellationToken.None);
        await WaitUntil(() => _plc.ReadCount >= 4);
        var sw = Stopwatch.StartNew();
        await w.StopAsync(CancellationToken.None);
        Assert.True(sw.ElapsedMilliseconds < 1000, $"stop took {sw.ElapsedMilliseconds}ms");

        var starts = _plc.ReadStartTimes;
        for (int i = 1; i < 4; i++)
        {
            var gap = starts[i] - starts[i - 1];
            Assert.True(gap < period + TimeSpan.FromMilliseconds(150), $"gap {i} = {gap.TotalMilliseconds}ms");
        }
        Assert.Equal("폴링 실패 원인=타임아웃 연속=1", Collector[0]);
        Assert.Equal("폴링 실패 원인=타임아웃 연속=2", Collector[1]);
        Assert.Equal(0, await Count("equipment_reading"));
    }

    [DbFact] // [RF-3] 토큰을 무시하고 멈춘 읽기도 주기를 밀지 않는다
    public async Task Read_ignoring_token_still_times_out()
    {
        var never = new TaskCompletionSource<PlcReading>();
        _plc.Default = _ => never.Task;
        var w = Worker(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(80));
        await w.StartAsync(CancellationToken.None);
        await WaitUntil(() => _plc.ReadCount >= 3);
        await w.StopAsync(CancellationToken.None);

        Assert.Equal("폴링 실패 원인=타임아웃 연속=1", Collector[0]);
    }

    [DbFact]
    public void Read_timeout_must_be_shorter_than_period()
    {
        var db = new Db("Server=unused");
        Assert.Throws<ArgumentOutOfRangeException>(() => new PollingWorker(
            _plc, _state, new ReadingRepository(db),
            new Resync(_plc, new PlanRepository(db), new SettingRepository(db), _log),
            _log, () => _now, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)));
    }
}
