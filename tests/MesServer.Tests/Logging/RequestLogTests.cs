using System.Net;
using System.Text.Json;
using MesServer.Endpoints;
using MesServer.Logging;
using MesServer.Polling;
using MesServer.Tests.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace MesServer.Tests.Logging;

/// <summary>
/// 테스트 전용 파이프라인 확장: 맨 앞에서 클라이언트 IP·포트를 고정하고(TestServer는 비워 둔다),
/// 앱 파이프라인 뒤에 느린 엔드포인트와 예외를 던지는 엔드포인트를 붙인다(운영 코드에는 없음).
/// </summary>
sealed class TestPipeline : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (ctx, n) =>
        {
            ctx.Connection.RemoteIpAddress = IPAddress.Parse("192.168.0.10");
            ctx.Connection.RemotePort = 51234;
            await n(ctx);
        });
        next(app);
        app.UseRouting();
        app.UseEndpoints(e =>
        {
            e.MapGet("/test/slow", async (HttpContext ctx) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ctx.RequestAborted);
                return "done";
            }).WithName("TestSlow");
            e.MapGet("/test/throw", string () => throw new InvalidOperationException("테스트 오류")).WithName("TestThrow");
        });
    };
}

[Collection("Db")]
public class RequestLogTests : IAsyncLifetime
{
    const string Remote = "192.168.0.10:51234";
    readonly FakeLog _log = new();

    public async Task InitializeAsync()
    {
        if (TestDb.ConnectionString is not null) await TestDb.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    WebApplicationFactory<Program> Build(bool polling = false) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseMesTestSettings(polling);
            b.UseSetting("Plc:Port", "1"); // 폴링을 켠 테스트에서도 실제 장비에 붙지 않게
            b.UseSetting("Plc:TimeoutMs", "200");
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IMesLog>();
                s.AddSingleton<IMesLog>(_log);
                s.AddSingleton<IStartupFilter, TestPipeline>();
            });
        });

    async Task WaitUntil(Func<bool> cond, string what)
    {
        for (var i = 0; i < 100; i++)
        {
            if (cond()) return;
            await Task.Delay(50);
        }
        Assert.Fail($"timed out waiting for: {what}");
    }

    [DbFact]
    public async Task Request_logs_ip_port_method_path()
    {
        using var f = Build();
        using var client = f.CreateClient();
        var r = await client.GetAsync("/api/equipment/latest?x=1");
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode); // 401도 기록된다
        await client.PostAsync("/api/auth/login", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));

        var lines = _log.Messages(LogKind.Client);
        Assert.Contains($"{Remote} GET /api/equipment/latest", lines);
        Assert.Contains($"{Remote} POST /api/auth/login", lines);
    }

    [DbFact]
    public async Task Client_abort_during_request_logs_disconnect_line()
    {
        using var f = Build();
        using var client = f.CreateClient();
        using var cts = new CancellationTokenSource();
        var pending = client.GetAsync("/test/slow", cts.Token);
        await WaitUntil(() => _log.Messages(LogKind.Client).Contains($"{Remote} GET /test/slow"), "request line");
        await Task.Delay(100);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);

        await WaitUntil(() => _log.Messages(LogKind.Client).Contains($"{Remote} 연결 끊김(요청 처리 중)"), "disconnect line");
        Assert.Empty(_log.Messages(LogKind.Api));
    }

    [DbFact]
    public async Task Unhandled_exception_returns_500_and_api_log_has_function_name_and_reason()
    {
        using var f = Build();
        using var client = f.CreateClient();
        var r = await client.GetAsync("/test/throw");
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal(500, doc.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(new[] { "API 실패 함수=TestThrow 원인=테스트 오류" }, _log.Messages(LogKind.Api));
        Assert.Contains($"{Remote} GET /test/throw", _log.Messages(LogKind.Client));
    }

    [DbFact]
    public async Task Process_log_has_start_and_stop_lines()
    {
        var f = Build();
        f.CreateClient().Dispose(); // 호스트 시작
        await WaitUntil(() => _log.Messages(LogKind.Process).Length > 0, "start line");
        Assert.Equal(new[] { "서버 시작" }, _log.Messages(LogKind.Process));

        await f.DisposeAsync(); // 호스트 중지
        Assert.Equal(new[] { "서버 시작", "서버 종료" }, _log.Messages(LogKind.Process));
    }

    [DbFact]
    public void Polling_worker_is_registered_only_when_enabled()
    {
        using (var off = Build(polling: false))
            Assert.Empty(off.Services.GetServices<IHostedService>().OfType<PollingWorker>());
        using (var on = Build(polling: true))
            Assert.Single(on.Services.GetServices<IHostedService>().OfType<PollingWorker>());
    }

    static EndpointFilterInvocationContext FilterContext(CancellationToken aborted) =>
        new DefaultEndpointFilterInvocationContext(new DefaultHttpContext { RequestAborted = aborted });

    [Fact]
    public async Task ApiFailureFilter_rethrows_cancellation_when_client_aborted()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var filter = new ApiFailureFilter();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await filter.InvokeAsync(FilterContext(cts.Token), _ => throw new OperationCanceledException(cts.Token)));
    }

    [Fact]
    public async Task ApiFailureFilter_rethrows_bad_request()
    {
        var filter = new ApiFailureFilter();
        await Assert.ThrowsAsync<BadHttpRequestException>(async () =>
            await filter.InvokeAsync(FilterContext(CancellationToken.None), _ => throw new BadHttpRequestException("bad")));
    }
}
