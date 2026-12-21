using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dapper;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Tests.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesServer.Tests.Endpoints;

[Collection("Db")]
public class CodeEndpointTests : IAsyncLifetime
{
    readonly FakeLog _log = new();
    WebApplicationFactory<Program> _factory = null!;
    HttpClient _client = null!;
    Db _db = null!;
    string _session = null!;

    public async Task InitializeAsync()
    {
        _db = await TestDb.ResetAsync();
        _factory = Build(null);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await using (var c = await _db.OpenAsync())
            await c.ExecuteAsync("INSERT INTO admin_user(user_id, password) VALUES ('admin','pw1234')");
        var r = await _client.PostAsJsonAsync("/api/auth/login", new { id = "admin", pw = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        _session = r.Headers.GetValues("Set-Cookie").First(x => x.StartsWith("mes_session=")).Split(';')[0]["mes_session=".Length..];
    }

    WebApplicationFactory<Program> Build(Action<IServiceCollection>? extra) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Mes", TestDb.ConnectionString!);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IMesLog>();
                s.AddSingleton<IMesLog>(_log);
                extra?.Invoke(s);
            });
        });

    public Task DisposeAsync() { _client.Dispose(); _factory.Dispose(); return Task.CompletedTask; }

    Task<HttpResponseMessage> Send(HttpMethod m, string url, string? json = null, bool auth = true, HttpClient? client = null)
    {
        var req = new HttpRequestMessage(m, url);
        if (auth) req.Headers.Add("Cookie", $"mes_session={_session}");
        if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return (client ?? _client).SendAsync(req);
    }

    static async Task<JsonElement> Body(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();

    [DbFact]
    public async Task Post_creates_201()
    {
        var r = await Send(HttpMethod.Post, "/api/codes", """{"codeType":"PRODUCT","codeValue":100,"name":"NE FR '","partNo":"PN-0100"}""");
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var j = await Body(r);
        Assert.Equal("PRODUCT", j.GetProperty("codeType").GetString());
        Assert.Equal(100, j.GetProperty("codeValue").GetInt32());
        Assert.Equal("NE FR '", j.GetProperty("name").GetString());
        Assert.Equal("PN-0100", j.GetProperty("partNo").GetString());
        await using var c = await _db.OpenAsync();
        Assert.Equal("PN-0100", await c.ExecuteScalarAsync<string>("SELECT part_no FROM code_master WHERE code_type='PRODUCT' AND code_value=100"));
    }

    [DbFact]
    public async Task Post_duplicate_409()
    {
        var body = """{"codeType":"PRODUCT","codeValue":100,"name":"a"}""";
        Assert.Equal(HttpStatusCode.Created, (await Send(HttpMethod.Post, "/api/codes", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, "/api/codes", body)).StatusCode);
    }

    [DbFact]
    public async Task Post_code_zero_400()
    {
        var r = await Send(HttpMethod.Post, "/api/codes", """{"codeType":"PRODUCT","codeValue":0,"name":"a"}""");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Body(r)).GetProperty("message").GetString()));
    }

    [DbFact]
    public async Task Post_without_name_allowed()
    {
        var r = await Send(HttpMethod.Post, "/api/codes", """{"codeType":"PRODUCT","codeValue":101}""");
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var j = await Body(r);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("name").ValueKind);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("partNo").ValueKind);
    }

    [DbFact]
    public async Task Post_invalid_type_400()
    {
        foreach (var body in new[]
        {
            """{"codeType":"OTHER","codeValue":5}""",
            """{"codeType":"product","codeValue":5}""",
            """{"codeValue":5}""",
            """{"codeType":"PRODUCT"}""",
            """{"codeType":"PRODUCT","codeValue":70000}""",
            """{"codeType":"PRODUCT","codeValue":-1}""",
            """{"codeType":"PRODUCT","codeValue":"x"}""",
            "{not json",
            """{"codeType":"PRODUCT","codeValue":5,"name":"%s"}""".Replace("%s", new string('a', 101)),
            """{"codeType":"PRODUCT","codeValue":5,"partNo":"%s"}""".Replace("%s", new string('a', 51)),
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, "/api/codes", body)).StatusCode);
    }

    [DbFact]
    public async Task Equipment_partno_is_stored_as_null()
    {
        var r = await Send(HttpMethod.Post, "/api/codes", """{"codeType":"EQUIPMENT","codeValue":2,"name":"X","partNo":"PN-9"}""");
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Body(r)).GetProperty("partNo").ValueKind);
    }

    [DbFact]
    public async Task Put_updates_name_and_partno_ignores_type_value_change()
    {
        await Send(HttpMethod.Post, "/api/codes", """{"codeType":"PRODUCT","codeValue":100,"name":"a","partNo":"P1"}""");
        var r = await Send(HttpMethod.Put, "/api/codes/PRODUCT/100", """{"codeType":"EQUIPMENT","codeValue":200,"name":"b","partNo":"P2"}""");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Body(r);
        Assert.Equal("PRODUCT", j.GetProperty("codeType").GetString());
        Assert.Equal(100, j.GetProperty("codeValue").GetInt32());
        Assert.Equal("b", j.GetProperty("name").GetString());
        Assert.Equal("P2", j.GetProperty("partNo").GetString());
        await using var c = await _db.OpenAsync();
        Assert.Equal(0, await c.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM code_master WHERE code_value=200"));
        Assert.Equal("b", await c.ExecuteScalarAsync<string>("SELECT name FROM code_master WHERE code_type='PRODUCT' AND code_value=100"));
    }

    [DbFact]
    public async Task Put_invalid_400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, "/api/codes/OTHER/1", """{"name":"b"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, "/api/codes/PRODUCT/0", """{"name":"b"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, "/api/codes/PRODUCT/1", "{bad")).StatusCode);
    }

    [DbFact]
    public async Task Put_missing_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Put, "/api/codes/PRODUCT/999", """{"name":"b"}""")).StatusCode);
    }

    [DbFact]
    public async Task Delete_204_then_404()
    {
        await Send(HttpMethod.Post, "/api/codes", """{"codeType":"PRODUCT","codeValue":100,"name":"a"}""");
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, "/api/codes/PRODUCT/100")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, "/api/codes/PRODUCT/100")).StatusCode);
    }

    [DbFact]
    public async Task Get_filters_by_type()
    {
        var all = await Body(await Send(HttpMethod.Get, "/api/codes"));
        Assert.Contains(all.EnumerateArray(), e => e.GetProperty("codeType").GetString() == "EQUIPMENT");
        Assert.Contains(all.EnumerateArray(), e => e.GetProperty("codeType").GetString() == "PRODUCT");

        var r = await Send(HttpMethod.Get, "/api/codes?type=PRODUCT");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var items = (await Body(r)).EnumerateArray().ToList();
        Assert.NotEmpty(items);
        Assert.All(items, e => Assert.Equal("PRODUCT", e.GetProperty("codeType").GetString()));
        Assert.Equal("NE FR DR INR", items[0].GetProperty("name").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, "/api/codes?type=OTHER")).StatusCode);
    }

    [DbFact]
    public async Task All_endpoints_401_without_session()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/codes", auth: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "/api/codes", "{}", auth: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Put, "/api/codes/PRODUCT/1", "{}", auth: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Delete, "/api/codes/PRODUCT/1", auth: false)).StatusCode);
    }

    [DbFact]
    public async Task Unexpected_db_error_returns_500_and_writes_api_log_with_function_name()
    {
        const string bad = "Server=127.0.0.1;Port=1;Database=x;User=x;Password=x;Connection Timeout=2";
        using var f = Build(s =>
        {
            s.RemoveAll<CodeRepository>();
            s.AddSingleton(new CodeRepository(new Db(bad)));
        });
        using var client = f.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var r = await Send(HttpMethod.Get, "/api/codes", client: client);
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        var text = await r.Content.ReadAsStringAsync();
        Assert.DoesNotContain("   at ", text);
        var line = Assert.Single(_log.Messages(LogKind.Api), m => m.Contains("함수=GetCodes"));
        Assert.StartsWith("API 실패 ", line);
        Assert.Contains("원인=", line);
    }
}
