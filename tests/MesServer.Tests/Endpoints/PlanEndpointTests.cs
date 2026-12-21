using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using FakePlc.Core;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net.Http.Json;

namespace MesServer.Tests.Endpoints;

public sealed class FakePlcClient : IPlcClient
{
    public List<IReadOnlyList<PlanRow>> PlanWrites { get; } = new();
    public Exception? Fail { get; set; }
    public Task<PlcReading> ReadAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task WriteSettingsAsync(PlcSettings s, CancellationToken ct) => throw new NotSupportedException();
    public Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct)
    {
        PlanWrites.Add(rows.ToList());
        return Fail is null ? Task.CompletedTask : Task.FromException(Fail);
    }
}

[Collection("Db")]
public class PlanEndpointTests : IAsyncLifetime
{
    readonly FakeLog _log = new();
    readonly FakePlcClient _plc = new();
    WebApplicationFactory<Program> _factory = null!;
    HttpClient _client = null!;
    Db _db = null!;
    string _session = null!;

    const string DefaultJson = """
    [{"start":"09:00","end":"12:00","productCode":1,"targetQty":5000},
     {"start":"12:00","end":"13:00","productCode":0,"targetQty":0},
     {"start":"13:00","end":"17:00","productCode":2,"targetQty":6000},
     {"start":"17:00","end":"18:00","productCode":0,"targetQty":0},
     {"start":"18:00","end":"24:00","productCode":3,"targetQty":10000},
     {"start":"24:00","end":"09:00","productCode":4,"targetQty":20000}]
    """;

    public async Task InitializeAsync()
    {
        _db = await TestDb.ResetAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Mes", TestDb.ConnectionString!);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IMesLog>();
                s.AddSingleton<IMesLog>(_log);
                s.RemoveAll<IPlcClient>();
                s.AddSingleton<IPlcClient>(_plc);
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await using (var c = await _db.OpenAsync())
        {
            await c.ExecuteAsync("INSERT INTO admin_user(user_id, password) VALUES ('admin','pw1234')");
            foreach (var v in new[] { 1, 2, 3, 4 })
                await c.ExecuteAsync("INSERT IGNORE INTO code_master(code_type, code_value, name) VALUES ('PRODUCT', @v, @n)", new { v, n = $"P{v}" });
        }
        var r = await _client.PostAsJsonAsync("/api/auth/login", new { id = "admin", pw = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        _session = r.Headers.GetValues("Set-Cookie").First(x => x.StartsWith("mes_session=")).Split(';')[0]["mes_session=".Length..];
    }

    public Task DisposeAsync() { _client.Dispose(); _factory.Dispose(); return Task.CompletedTask; }

    Task<HttpResponseMessage> Send(HttpMethod m, string json = "", bool auth = true)
    {
        var req = new HttpRequestMessage(m, "/api/plan");
        if (auth) req.Headers.Add("Cookie", $"mes_session={_session}");
        if (m != HttpMethod.Get) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return _client.SendAsync(req);
    }

    static async Task<JsonElement> Body(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();

    async Task SeedDbPlan()
    {
        await new PlanRepository(_db).ReplaceAsync(new[] { new PlanRow(60, 120, 1, 50) }, new DateTime(2026, 1, 1));
    }

    [DbFact]
    public async Task Put_valid_writes_plc_then_replaces_db_and_logs_success()
    {
        var r = await Send(HttpMethod.Put, """[{"start":"13:00","end":"14:00","productCode":2,"targetQty":300},{"start":"09:00","end":"10:00","productCode":0,"targetQty":55}]""");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var expected = new[] { new PlanRow(540, 600, 0, 0), new PlanRow(780, 840, 2, 300) };
        Assert.Equal(expected, Assert.Single(_plc.PlanWrites));
        Assert.Equal(expected, await new PlanRepository(_db).GetAsync());
        Assert.Contains("계획 쓰기 성공 행수=2", _log.Messages(LogKind.Collector));
        var j = await Body(r);
        Assert.Equal(2, j.GetArrayLength());
        Assert.Equal("09:00", j[0].GetProperty("start").GetString());
        Assert.Equal(300, j[1].GetProperty("targetQty").GetInt32());
    }

    [DbFact]
    public async Task Put_invalid_400_plc_not_called_db_unchanged()
    {
        await SeedDbPlan();
        var r = await Send(HttpMethod.Put, """[{"start":"10:00","end":"09:00","productCode":1,"targetQty":10}]""");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        var j = await Body(r);
        Assert.False(string.IsNullOrEmpty(j.GetProperty("message").GetString()));
        Assert.Equal(1, j.GetProperty("errors")[0].GetProperty("rowNo").GetInt32());
        Assert.Empty(_plc.PlanWrites);
        Assert.Equal(new[] { new PlanRow(60, 120, 1, 50) }, await new PlanRepository(_db).GetAsync());
    }

    [DbFact]
    public async Task Put_plc_down_503_db_unchanged_and_logs_failure_reason()
    {
        await SeedDbPlan();
        _plc.Fail = new PlcCommException(PlcCommFailure.ConnectFailure, "연결 실패");
        var r = await Send(HttpMethod.Put, DefaultJson);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Body(r)).GetProperty("message").GetString()));
        Assert.Equal(new[] { new PlanRow(60, 120, 1, 50) }, await new PlanRepository(_db).GetAsync());
        Assert.Contains("계획 쓰기 실패 원인=연결 실패", _log.Messages(LogKind.Collector));
    }

    [DbFact]
    public async Task Put_db_failure_after_plc_success_returns_500_and_logs_api_failure()
    {
        await using (var c = await _db.OpenAsync()) await c.ExecuteAsync("DROP TABLE production_plan");
        var r = await Send(HttpMethod.Put, DefaultJson);
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Single(_plc.PlanWrites);
        Assert.Contains(_log.Messages(LogKind.Api), m => m.StartsWith("API 실패 함수=SavePlan 원인="));
    }

    [DbFact]
    public async Task Get_returns_db_plan_even_when_plc_down()
    {
        _plc.Fail = new PlcCommException("down");
        await new PlanRepository(_db).ReplaceAsync(new[] { new PlanRow(1080, 1440, 3, 10), new PlanRow(0, 540, 4, 20) }, new DateTime(2026, 1, 1));
        var r = await Send(HttpMethod.Get);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Body(r);
        Assert.Equal(2, j.GetArrayLength());
        Assert.Equal("00:00", j[0].GetProperty("start").GetString());
        Assert.Equal("09:00", j[0].GetProperty("end").GetString());
        Assert.Equal("18:00", j[1].GetProperty("start").GetString());
        Assert.Equal("24:00", j[1].GetProperty("end").GetString());
        Assert.Equal(3, j[1].GetProperty("productCode").GetInt32());
        Assert.Equal(10, j[1].GetProperty("targetQty").GetInt32());
    }

    [DbFact]
    public async Task Put_default_plan_with_24h_start_accepted()
    {
        var r = await Send(HttpMethod.Put, DefaultJson);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var saved = await new PlanRepository(_db).GetAsync();
        Assert.Equal(6, saved.Count);
        Assert.Contains(new PlanRow(0, 540, 4, 20000), saved);
        Assert.Contains("계획 쓰기 성공 행수=6", _log.Messages(LogKind.Collector));
    }

    [DbFact]
    public async Task Put_malformed_body_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, "{not json")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, """{"rows":[]}""")).StatusCode);
        Assert.Empty(_plc.PlanWrites);
    }

    [DbFact]
    public async Task Without_session_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, auth: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Put, DefaultJson, auth: false)).StatusCode);
    }
}
