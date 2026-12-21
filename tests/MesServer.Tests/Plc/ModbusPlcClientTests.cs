extern alias FakePlcHost;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using FakePlc.Core;
using FakePlcHost::FakePlc;
using MesServer.Plc;

namespace MesServer.Tests.Plc;

public class ModbusPlcClientTests : IDisposable
{
    private static readonly TimeSpan Timeout2s = TimeSpan.FromSeconds(2);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mes-plc-client-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _disposables = new();

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime Now { get; } = now;
    }

    /// <summary>OS가 고른 빈 포트(다른 테스트 어셈블리와 병렬 실행돼도 충돌 없음).</summary>
    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private (ModbusHost host, PlcEngine engine, int port) StartHost()
    {
        var clock = new FixedClock(new DateTime(2026, 1, 1, 10, 0, 0));
        var store = new PlcStore(_dir);
        var engine = new PlcEngine(clock, store.LoadPlan(), store.LoadSettings());
        int port = FreePort();
        var host = new ModbusHost(engine, store, clock, port, Timeout.InfiniteTimeSpan);
        host.Start();
        _disposables.Add(host);
        return (host, engine, port);
    }

    public void Dispose()
    {
        for (int i = _disposables.Count - 1; i >= 0; i--) _disposables[i].Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public async Task Read_returns_snapshot_from_host()
    {
        var (host, _, port) = StartHost();
        host.TickOnce();
        var client = new ModbusPlcClient("127.0.0.1", port, Timeout2s);

        var r = await client.ReadAsync(CancellationToken.None);

        Assert.Equal(new PlcReading(1, 1, 2, 1, true, 60, 60, 5000), r);
    }

    [Fact]
    public async Task WritePlan_then_host_plan_matches()
    {
        var (_, engine, port) = StartHost();
        var client = new ModbusPlcClient("127.0.0.1", port, Timeout2s);
        var plan = new[]
        {
            new PlanRow(0, 9 * 60, 4, 100),
            new PlanRow(9 * 60, 11 * 60, 3, 200),
            new PlanRow(11 * 60, 1440, 2, 300),
        };

        await client.WritePlanAsync(plan, CancellationToken.None);

        Assert.Equal(plan, engine.Plan);
        var r = await client.ReadAsync(CancellationToken.None);
        Assert.Equal(3, r.CurrentProduct);
        Assert.Equal(200, r.TargetQty);
    }

    [Fact]
    public async Task WriteSettings_then_host_settings_match()
    {
        var (_, engine, port) = StartHost();
        var client = new ModbusPlcClient("127.0.0.1", port, Timeout2s);
        var settings = new PlcSettings(3, 7, 2, 90);

        await client.WriteSettingsAsync(settings, CancellationToken.None);

        Assert.Equal(settings, engine.Settings);
        Assert.Equal(90, (await client.ReadAsync(CancellationToken.None)).TargetSpm);
    }

    [Fact]
    public async Task WriteSettings_rejected_by_host_throws_PlcCommException_response_error()
    {
        var (_, engine, port) = StartHost();
        var client = new ModbusPlcClient("127.0.0.1", port, Timeout2s);
        var before = engine.Settings;

        var ex = await Assert.ThrowsAsync<PlcCommException>(
            () => client.WriteSettingsAsync(new PlcSettings(0, 5, 1, 60), CancellationToken.None));

        Assert.Equal(PlcCommFailure.ResponseError, ex.Kind);
        Assert.Equal(before, engine.Settings);
    }

    [Fact]
    public async Task Read_when_nothing_listening_throws_PlcCommException_connect_failure()
    {
        // Windows 는 거부된 연결을 약 2초간 재시도한 뒤 실패를 알리므로 넉넉한 타임아웃을 준다.
        var client = new ModbusPlcClient("127.0.0.1", FreePort(), TimeSpan.FromSeconds(10));

        var ex = await Assert.ThrowsAsync<PlcCommException>(() => client.ReadAsync(CancellationToken.None));

        Assert.Equal(PlcCommFailure.ConnectFailure, ex.Kind);
        Assert.False(string.IsNullOrWhiteSpace(ex.Reason));
    }

    [Fact] // [RF-3]
    public async Task Read_times_out_within_timeout()
    {
        // 연결은 받지만 아무 응답도 하지 않는 TCP 리스너.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accepted = new List<TcpClient>();
        using var stop = new CancellationTokenSource();
        var acceptLoop = Task.Run(async () =>
        {
            try { while (true) accepted.Add(await listener.AcceptTcpClientAsync(stop.Token)); }
            catch (OperationCanceledException) { }
            catch (SocketException) { }
        });
        try
        {
            var client = new ModbusPlcClient("127.0.0.1", port, TimeSpan.FromMilliseconds(500));
            var sw = Stopwatch.StartNew();

            var ex = await Assert.ThrowsAsync<PlcCommException>(() => client.ReadAsync(CancellationToken.None));

            sw.Stop();
            Assert.Equal(PlcCommFailure.Timeout, ex.Kind);
            Assert.InRange(sw.ElapsedMilliseconds, 400, 2000);
        }
        finally
        {
            stop.Cancel();
            listener.Stop();
            await acceptLoop;
            foreach (var c in accepted) c.Dispose();
        }
    }

    [Fact]
    public async Task Caller_cancellation_propagates_as_OperationCanceledException()
    {
        var (_, _, port) = StartHost();
        var client = new ModbusPlcClient("127.0.0.1", port, Timeout2s);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ReadAsync(cts.Token));
    }

    [Fact]
    public void Client_has_no_method_that_writes_outside_plan_and_settings()
    {
        var names = typeof(IPlcClient).GetMethods().Select(m => m.Name).OrderBy(n => n).ToArray();

        Assert.Equal(new[] { "ReadAsync", "WritePlanAsync", "WriteSettingsAsync" }, names);
    }
}
