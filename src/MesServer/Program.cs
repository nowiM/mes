using MesServer.Auth;
using MesServer.Data;
using MesServer.Endpoints;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Polling;
using MesServer.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Mes")
    ?? throw new InvalidOperationException("ConnectionStrings:Mes is not configured.");
builder.Services.AddSingleton(new Db(connectionString));
builder.Services.AddSingleton<DbInitializer>();

builder.Services.AddSingleton<Func<DateTime>>(() => DateTime.Now);
// LogQueue is IDisposable; the container disposes it on shutdown.
builder.Services.AddSingleton<IMesLog>(sp =>
    new LogQueue(sp.GetRequiredService<IHostEnvironment>().ContentRootPath, sp.GetRequiredService<Func<DateTime>>()));
builder.Services.AddSingleton<UserRepository>();
builder.Services.AddSingleton<SessionRepository>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<CommState>();
builder.Services.AddSingleton<CodeRepository>();
builder.Services.AddSingleton<CodeNameResolver>();
builder.Services.AddSingleton<ReadingRepository>();
builder.Services.AddSingleton<PlanRepository>();
builder.Services.AddSingleton<SettingRepository>();
builder.Services.AddSingleton<PlcWriteGate>();
builder.Services.AddSingleton<IPlcClient>(sp =>
{
    var c = sp.GetRequiredService<IConfiguration>();
    return new ModbusPlcClient(
        c["Plc:Host"] ?? "127.0.0.1",
        c.GetValue("Plc:Port", 502),
        TimeSpan.FromMilliseconds(c.GetValue("Plc:TimeoutMs", 3000)));
});

// 폴링: 주기·읽기 제한 시간은 ms 단위(Polling:PeriodMs 기본 10000, Polling:ReadTimeoutMs 기본 3000).
var pollingPeriod = TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Polling:PeriodMs", 10000));
var pollingReadTimeout = TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Polling:ReadTimeoutMs", 3000));
builder.Services.AddSingleton(sp => new Resync(
    sp.GetRequiredService<IPlcClient>(), sp.GetRequiredService<PlanRepository>(),
    sp.GetRequiredService<SettingRepository>(), sp.GetRequiredService<IMesLog>(), pollingReadTimeout,
    sp.GetRequiredService<PlcWriteGate>()));
if (builder.Configuration.GetValue("Polling:Enabled", true))
{
    builder.Services.AddHostedService(sp => new PollingWorker(
        sp.GetRequiredService<IPlcClient>(), sp.GetRequiredService<CommState>(),
        sp.GetRequiredService<ReadingRepository>(), sp.GetRequiredService<Resync>(),
        sp.GetRequiredService<IMesLog>(), sp.GetRequiredService<Func<DateTime>>(),
        pollingPeriod, pollingReadTimeout));
}

var app = builder.Build();

await app.Services.GetRequiredService<DbInitializer>().InitializeAsync();

// 프로세스 로그(SVR-014). ApplicationStopping은 컨테이너가 LogQueue를 Dispose(남은 줄 기록)하기 전에 발동한다.
var processLog = app.Services.GetRequiredService<IMesLog>();
app.Lifetime.ApplicationStarted.Register(() => processLog.Write(LogKind.Process, "서버 시작"));
app.Lifetime.ApplicationStopping.Register(() => processLog.Write(LogKind.Process, "서버 종료"));

app.UseMiddleware<RequestLogMiddleware>(); // 맨 앞: 401·로그인 요청도 기록
app.UseMiddleware<SessionMiddleware>();
app.MapAuthEndpoints();
app.MapLatestEndpoints();
app.MapCodeEndpoints();
app.MapPlanEndpoints();
app.MapSettingEndpoints();

app.Run();

public partial class Program { }
