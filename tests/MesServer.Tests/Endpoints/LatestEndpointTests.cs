using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Polling;
using MesServer.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesServer.Tests.Endpoints;

[Collection("Db")]
public class LatestEndpointTests : IAsyncLifetime
{
    static readonly DateTime T = new(2026, 12, 21, 10, 0, 10);

    readonly FakeLog _log = new();
    WebApplicationFactory<Program> _factory = null!;
    HttpClient _client = null!;
    CommState _state = null!;
    string _session = null!;

    public async Task InitializeAsync()
    {
        var db = await TestDb.ResetAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Mes", TestDb.ConnectionString!);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<Func<DateTime>>();
                s.AddSingleton<Func<DateTime>>(() => T);
                s.RemoveAll<IMesLog>();
                s.AddSingleton<IMesLog>(_log);
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        _state = _factory.Services.GetRequiredService<CommState>();
        await using (var c = await db.OpenAsync())
            await c.ExecuteAsync("INSERT INTO admin_user(user_id, password) VALUES ('admin','pw1234')");
        var r = await _client.PostAsJsonAsync("/api/auth/login", new { id = "admin", pw = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        _session = r.Headers.GetValues("Set-Cookie").First(x => x.StartsWith("mes_session=")).Split(';')[0]["mes_session=".Length..];
    }

    public Task DisposeAsync() { _client.Dispose(); _factory.Dispose(); return Task.CompletedTask; }

    async Task<HttpResponseMessage> Get(bool auth = true)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/equipment/latest");
        if (auth) req.Headers.Add("Cookie", $"mes_session={_session}");
        return await _client.SendAsync(req);
    }

    async Task<JsonElement> GetJson()
    {
        var r = await Get();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    [DbFact]
    public async Task Normal_returns_names_and_values()
    {
        _state.OnSuccess(new PlcReading(1, 1, 2, 1230, true, 60, 60, 5000), T);
        var j = await GetJson();
        Assert.Equal("1500T", j.GetProperty("equipmentName").GetString());
        Assert.Equal("NE FR DR INR", j.GetProperty("currentProductName").GetString());
        Assert.Equal("NE RR DR INR", j.GetProperty("nextProductName").GetString());
        Assert.Equal(1230, j.GetProperty("productionQty").GetInt32());
        Assert.Equal(5000, j.GetProperty("targetQty").GetInt32());
        Assert.True(j.GetProperty("running").GetBoolean());
        Assert.Equal(60, j.GetProperty("currentSpm").GetInt32());
        Assert.Equal(60, j.GetProperty("targetSpm").GetInt32());
        Assert.Equal("OK", j.GetProperty("commStatus").GetString());
        Assert.Equal("2026-12-21T10:00:10", j.GetProperty("lastReceivedAt").GetString());
    }

    [DbFact]
    public async Task Current_product_zero_returns_null_name_qty_target()
    {
        _state.OnSuccess(new PlcReading(1, 0, 2, 77, true, 45, 60, 5000), T);
        var j = await GetJson();
        Assert.Equal(JsonValueKind.Null, j.GetProperty("currentProductName").ValueKind);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("productionQty").ValueKind);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("targetQty").ValueKind);
        Assert.False(j.GetProperty("running").GetBoolean());
        Assert.Equal(45, j.GetProperty("currentSpm").GetInt32());
        Assert.Equal("NE RR DR INR", j.GetProperty("nextProductName").GetString());
    }

    [DbFact]
    public async Task Next_product_zero_returns_null()
    {
        _state.OnSuccess(new PlcReading(1, 1, 0, 10, true, 60, 60, 5000), T);
        var j = await GetJson();
        Assert.Equal(JsonValueKind.Null, j.GetProperty("nextProductName").ValueKind);
        Assert.Equal("NE FR DR INR", j.GetProperty("currentProductName").GetString());
    }

    [DbFact]
    public async Task Unregistered_code_returns_미등록_7()
    {
        _state.OnSuccess(new PlcReading(1, 7, 2, 10, true, 60, 60, 5000), T);
        var j = await GetJson();
        Assert.Equal("미등록(7)", j.GetProperty("currentProductName").GetString());
    }

    [DbFact]
    public async Task Before_first_reception_all_null_and_DOWN()
    {
        var j = await GetJson();
        foreach (var n in new[] { "equipmentName", "currentProductName", "nextProductName", "productionQty",
                                  "targetQty", "running", "currentSpm", "targetSpm", "lastReceivedAt" })
            Assert.Equal(JsonValueKind.Null, j.GetProperty(n).ValueKind);
        Assert.Equal("DOWN", j.GetProperty("commStatus").GetString());
    }

    [DbFact]
    public async Task Down_after_10_failures_returns_last_values_with_DOWN()
    {
        _state.OnSuccess(new PlcReading(1, 1, 2, 1230, true, 60, 60, 5000), T);
        for (int i = 0; i < 10; i++) _state.OnFailure();
        var j = await GetJson();
        Assert.Equal("DOWN", j.GetProperty("commStatus").GetString());
        Assert.Equal(1230, j.GetProperty("productionQty").GetInt32());
        Assert.Equal("NE FR DR INR", j.GetProperty("currentProductName").GetString());
    }

    [DbFact]
    public async Task Unauthenticated_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(auth: false)).StatusCode);
    }
}
