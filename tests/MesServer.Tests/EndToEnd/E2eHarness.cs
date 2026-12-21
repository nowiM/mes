extern alias FakePlcHost;

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Dapper;
using FakePlc.Core;
using FakePlcHost::FakePlc;
using MesServer.Data;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MesServer.Tests.EndToEnd;

/// <summary>
/// E2E 조립 헬퍼: 실제 ModbusHost(127.0.0.1:15021, 시계 10:00 고정) + 폴링 켠 서버(주기 200ms) + 테스트 DB.
/// StartPlc는 매번 빈 저장소를 써서 기본 계획으로 시작한다(재전송 검증용).
/// </summary>
public sealed class E2eHarness : IAsyncDisposable
{
    public const int PlcPort = 15021;
    const string User = "e2e", Password = "e2e-pw";

    sealed class FixedClock(DateTime now) : IClock { public DateTime Now { get; } = now; }

    readonly List<string> _dirs = new();
    readonly FixedClock _clock = new(new DateTime(2026, 1, 1, 10, 0, 0)); // 기본 계획 09~12시 = 제품 1
    ModbusHost? _host;
    WebApplicationFactory<Program>? _factory;

    public HttpClient Client { get; private set; } = null!;
    public Db Db { get; private set; } = null!;
    public PlcEngine Engine { get; private set; } = null!;

    public static async Task<E2eHarness> StartAsync()
    {
        var h = new E2eHarness();
        try
        {
            h.StartPlc();
            h.Db = await TestDb.ResetAsync();
            h._factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            {
                b.UseMesTestSettings(pollingEnabled: true);
                b.UseSetting("Plc:Host", "127.0.0.1");
                b.UseSetting("Plc:Port", PlcPort.ToString());
                b.UseSetting("Plc:TimeoutMs", "100");
                b.UseSetting("Polling:PeriodMs", "200");
                b.UseSetting("Polling:ReadTimeoutMs", "100");
            });
            h.Client = h._factory.CreateClient(); // 쿠키를 자동으로 유지
            await using var c = await h.Db.OpenAsync();
            await c.ExecuteAsync("INSERT INTO admin_user(user_id, password) VALUES (@User, @Password)", new { User, Password });
            return h;
        }
        catch
        {
            await h.DisposeAsync();
            throw;
        }
    }

    public void StartPlc()
    {
        EnsurePortFree();
        var dir = Path.Combine(Path.GetTempPath(), "mes-e2e-" + Guid.NewGuid().ToString("N"));
        _dirs.Add(dir);
        var store = new PlcStore(dir);
        Engine = new PlcEngine(_clock, store.LoadPlan(), store.LoadSettings());
        _host = new ModbusHost(Engine, store, _clock, PlcPort, Timeout.InfiniteTimeSpan);
        _host.Start();
    }

    public void StopPlc()
    {
        _host?.Dispose();
        _host = null;
    }

    static void EnsurePortFree()
    {
        try
        {
            var l = new TcpListener(IPAddress.Loopback, PlcPort);
            l.Start();
            l.Stop();
        }
        catch (SocketException ex)
        {
            throw new InvalidOperationException(
                $"E2E 테스트용 포트 {PlcPort}가 이미 사용 중입니다. 해당 프로세스를 종료한 뒤 다시 실행하세요.", ex);
        }
    }

    public async Task LoginAsync()
    {
        var r = await Client.PostAsJsonAsync("/api/auth/login", new { id = User, pw = Password });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    /// <summary>조건이 참이 될 때까지 최대 5초(50ms 간격) 기다린다. 못 맞추면 실패.</summary>
    public static async Task WaitUntilAsync(Func<Task<bool>> condition, string what = "condition")
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            if (await condition()) return;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"5초 안에 조건을 만족하지 못했습니다: {what}");
            await Task.Delay(50);
        }
    }

    public async Task<JsonElement> WaitForLatestAsync(Func<JsonElement, bool> predicate)
    {
        JsonElement last = default;
        await WaitUntilAsync(async () =>
        {
            var r = await Client.GetAsync("/api/equipment/latest");
            if (r.StatusCode != HttpStatusCode.OK) return false;
            last = (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();
            try { return predicate(last); }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) { return false; } // null 값 등
        }, "latest");
        return last;
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        _factory?.Dispose();
        StopPlc();
        foreach (var d in _dirs)
            try { Directory.Delete(d, true); } catch (IOException) { }
    }
}
