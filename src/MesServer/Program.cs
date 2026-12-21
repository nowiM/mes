using MesServer.Data;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Mes")
    ?? throw new InvalidOperationException("ConnectionStrings:Mes is not configured.");
builder.Services.AddSingleton(new Db(connectionString));
builder.Services.AddSingleton<DbInitializer>();

var app = builder.Build();

await app.Services.GetRequiredService<DbInitializer>().InitializeAsync();

app.Run();

public partial class Program { }
