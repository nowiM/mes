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
builder.Services.AddSingleton<IPlcClient>(sp =>
{
    var c = sp.GetRequiredService<IConfiguration>();
    return new ModbusPlcClient(
        c["Plc:Host"] ?? "127.0.0.1",
        c.GetValue("Plc:Port", 502),
        TimeSpan.FromMilliseconds(c.GetValue("Plc:TimeoutMs", 3000)));
});

var app = builder.Build();

await app.Services.GetRequiredService<DbInitializer>().InitializeAsync();

app.UseMiddleware<SessionMiddleware>();
app.MapAuthEndpoints();
app.MapLatestEndpoints();
app.MapCodeEndpoints();
app.MapPlanEndpoints();
app.MapSettingEndpoints();

app.Run();

public partial class Program { }
