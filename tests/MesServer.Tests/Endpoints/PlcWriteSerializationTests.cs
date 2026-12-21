using System.Net;
using System.Net.Http.Json;
using System.Text;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Polling;
using MesServer.Tests.Auth;
using FakePlc.Core;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesServer.Tests.Endpoints;

/// <summary>첫 계획 쓰기만 풀어 줄 때까지 붙잡아 두는 PLC. 쓰기 시작 순서와 내용을 기록한다.</summary>
public sealed class BlockingFirstWritePlc : IPlcClient
{
    readonly object _lock = new();
    int _calls;
    public List<IReadOnlyList<PlanRow>> PlanWrites { get; } = new();
    public TaskCompletionSource FirstEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource SecondEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<PlcReading> ReadAsync(CancellationToken ct) => throw new NotSupportedException();
    public Task WriteSettingsAsync(PlcSettings s, CancellationToken ct) => Task.CompletedTask;

    public async Task WritePlanAsync(IReadOnlyList<PlanRow> rows, CancellationToken ct)
    {
        int n;
        lock (_lock)
        {
            n = ++_calls;
            PlanWrites.Add(rows.ToList());
        }
        if (n == 1)
        {
            FirstEntered.TrySetResult();
            await ReleaseFirst.Task;
        }
        else if (n == 2) SecondEntered.TrySetResult();
    }
}

[Collection("Db")]
public class PlcWriteSerializationTests : IAsyncLifetime
{
    readonly BlockingFirstWritePlc _plc = new();
    WebApplicationFactory<Program> _factory = null!;
    HttpClient _client = null!;
    Db _db = null!;
    string _session = null!;

    public async Task InitializeAsync()
    {
        _db = await TestDb.ResetAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseMesTestSettings();
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IMesLog>();
                s.AddSingleton<IMesLog>(new FakeLog());
                s.RemoveAll<IPlcClient>();
                s.AddSingleton<IPlcClient>(_plc);
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await using (var c = await _db.OpenAsync())
        {
            await Dapper.SqlMapper.ExecuteAsync(c, "INSERT INTO admin_user(user_id, password) VALUES ('admin','pw1234')");
            foreach (var v in new[] { 1, 2 })
                await Dapper.SqlMapper.ExecuteAsync(c, "INSERT IGNORE INTO code_master(code_type, code_value, name) VALUES ('PRODUCT', @v, @n)", new { v, n = $"P{v}" });
        }
        var r = await _client.PostAsJsonAsync("/api/auth/login", new { id = "admin", pw = "pw1234" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        _session = r.Headers.GetValues("Set-Cookie").First(x => x.StartsWith("mes_session=")).Split(';')[0]["mes_session=".Length..];
    }

    public Task DisposeAsync() { _client.Dispose(); _factory.Dispose(); return Task.CompletedTask; }

    [DbFact]
    public async Task Resync_during_plan_put_waits_and_writes_the_new_plan()
    {
        var req = new HttpRequestMessage(HttpMethod.Put, "/api/plan")
        {
            Content = new StringContent("""[{"start":"09:00","end":"10:00","productCode":1,"targetQty":300}]""", Encoding.UTF8, "application/json"),
        };
        req.Headers.Add("Cookie", $"mes_session={_session}");
        var put = _client.SendAsync(req);
        await _plc.FirstEntered.Task; // PUT has written the new plan to the PLC and is blocked there

        var resync = _factory.Services.GetRequiredService<Resync>();
        var resyncTask = resync.RunAsync();

        // Ungated, Resync would start its (old-plan) PLC write now. Gated, it must not start until the PUT is done.
        var started = await Task.WhenAny(_plc.SecondEntered.Task, Task.Delay(1000));
        Assert.NotSame(_plc.SecondEntered.Task, started);

        _plc.ReleaseFirst.SetResult();
        Assert.Equal(HttpStatusCode.OK, (await put).StatusCode);
        Assert.True(await resyncTask);

        var dbPlan = await new PlanRepository(_db).GetAsync();
        Assert.Equal(2, _plc.PlanWrites.Count);
        Assert.Equal(dbPlan, _plc.PlanWrites[^1]);
        Assert.Equal(new[] { new PlanRow(540, 600, 1, 300) }, dbPlan);
    }
}
