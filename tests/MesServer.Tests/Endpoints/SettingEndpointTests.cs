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

public sealed class FakeSettingPlcClient : IPlcClient
{
    public List<PlcSettings> SettingWrites { get; } = new();
    public Exception? Fail { get; set; }
    public Task<PlcReading> ReadAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct) => throw new NotSupportedException();
    public Task WriteSettingsAsync(PlcSettings s, CancellationToken ct)
    {
        SettingWrites.Add(s);
        return Fail is null ? Task.CompletedTask : Task.FromException(Fail);
    }
}

[Collection("Db")]
public class SettingEndpointTests : IAsyncLifetime
{
    readonly FakeLog _log = new();
    readonly FakeSettingPlcClient _plc = new();
    WebApplicationFactory<Program> _factory = null!;
    HttpClient _client = null!;
    Db _db = null!;
    string _session = null!;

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
            await c.ExecuteAsync("INSERT INTO admin_user(user_id, password) VALUES ('admin','pw1234')");
        var r = await _client.PostAsJsonAsync("/api/auth/login", new { id = "admin", pw = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        _session = r.Headers.GetValues("Set-Cookie").First(x => x.StartsWith("mes_session=")).Split(';')[0]["mes_session=".Length..];
    }

    public Task DisposeAsync() { _client.Dispose(); _factory.Dispose(); return Task.CompletedTask; }

    Task<HttpResponseMessage> Send(HttpMethod m, string json = "", bool auth = true)
    {
        var req = new HttpRequestMessage(m, "/api/settings");
        if (auth) req.Headers.Add("Cookie", $"mes_session={_session}");
        if (m != HttpMethod.Get) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return _client.SendAsync(req);
    }

    static async Task<JsonElement> Body(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();

    Task<PlcSettings> Db1() => new SettingRepository(_db).GetAsync(1);

    [DbFact]
    public async Task Put_valid_writes_plc_then_db_and_logs_success()
    {
        var r = await Send(HttpMethod.Put, """{"n":2,"m":10,"k":3,"targetSpm":120}""");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var expected = new PlcSettings(2, 10, 3, 120);
        Assert.Equal(expected, Assert.Single(_plc.SettingWrites));
        Assert.Equal(expected, await Db1());
        Assert.Contains("설정 쓰기 성공 N=2 M=10 K=3 목표SPM=120", _log.Messages(LogKind.Collector));
        var j = await Body(r);
        Assert.Equal(2, j.GetProperty("n").GetInt32());
        Assert.Equal(10, j.GetProperty("m").GetInt32());
        Assert.Equal(3, j.GetProperty("k").GetInt32());
        Assert.Equal(120, j.GetProperty("targetSpm").GetInt32());
    }

    [DbTheory]
    [InlineData("""{"n":0,"m":5,"k":1,"targetSpm":60}""")]
    [InlineData("""{"n":1,"m":1441,"k":1,"targetSpm":60}""")]
    [InlineData("""{"n":1,"m":5,"k":1,"targetSpm":60001}""")]
    [InlineData("""{"m":5,"k":1,"targetSpm":60}""")]
    [InlineData("""{"n":null,"m":5,"k":1,"targetSpm":60}""")]
    [InlineData("""{"n":1.5,"m":5,"k":1,"targetSpm":60}""")]
    [InlineData("""{"n":"1","m":5,"k":1,"targetSpm":60}""")]
    [InlineData("""{"n":99999999999,"m":5,"k":1,"targetSpm":60}""")]
    [InlineData("{not json")]
    [InlineData("[1,2,3,4]")]
    public async Task Put_invalid_400_plc_not_called_db_unchanged(string body)
    {
        var r = await Send(HttpMethod.Put, body);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Body(r)).GetProperty("message").GetString()));
        Assert.Empty(_plc.SettingWrites);
        Assert.Equal(new PlcSettings(1, 5, 1, 60), await Db1());
    }

    [DbFact]
    public async Task Put_out_of_range_400_has_error_messages()
    {
        var r = await Send(HttpMethod.Put, """{"n":0,"m":5,"k":1,"targetSpm":60}""");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        var errs = (await Body(r)).GetProperty("errors");
        Assert.Equal(1, errs.GetArrayLength());
        Assert.Contains("N", errs[0].GetString());
        Assert.Empty(_plc.SettingWrites);
    }

    [DbFact]
    public async Task Put_plc_down_503_db_unchanged()
    {
        _plc.Fail = new PlcCommException(PlcCommFailure.ConnectFailure, "연결 실패");
        var r = await Send(HttpMethod.Put, """{"n":2,"m":10,"k":3,"targetSpm":120}""");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Body(r)).GetProperty("message").GetString()));
        Assert.Single(_plc.SettingWrites);
        Assert.Equal(new PlcSettings(1, 5, 1, 60), await Db1());
        Assert.Contains("설정 쓰기 실패 원인=연결 실패", _log.Messages(LogKind.Collector));
    }

    [DbFact]
    public async Task Get_returns_defaults_1_5_1_60_when_initialized()
    {
        var r = await Send(HttpMethod.Get);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Body(r);
        Assert.Equal(1, j.GetProperty("n").GetInt32());
        Assert.Equal(5, j.GetProperty("m").GetInt32());
        Assert.Equal(1, j.GetProperty("k").GetInt32());
        Assert.Equal(60, j.GetProperty("targetSpm").GetInt32());
    }

    [DbFact]
    public async Task Get_works_when_plc_down()
    {
        _plc.Fail = new PlcCommException("down");
        var r = await Send(HttpMethod.Get);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Empty(_plc.SettingWrites);
    }

    [DbFact]
    public async Task Without_session_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, auth: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Put, "{}", auth: false)).StatusCode);
    }
}
