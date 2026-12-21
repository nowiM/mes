using Dapper;
using MesServer.Data;

namespace MesServer.Tests;

/// <summary>[Fact] that is skipped when MES_TEST_DB is not set.</summary>
public sealed class DbFactAttribute : FactAttribute
{
    public DbFactAttribute()
    {
        if (TestDb.ConnectionString is null)
            Skip = "MES_TEST_DB is not set";
    }
}

[CollectionDefinition("Db", DisableParallelization = true)]
public class DbCollection { }

public sealed class DbTheoryAttribute : TheoryAttribute
{
    public DbTheoryAttribute()
    {
        if (TestDb.ConnectionString is null)
            Skip = "MES_TEST_DB is not set";
    }
}

public static class TestDb
{
    public static string? ConnectionString => Environment.GetEnvironmentVariable("MES_TEST_DB");

    static readonly string[] Tables =
    {
        "equipment_reading", "equipment_status", "code_master", "admin_user",
        "production_plan", "equipment_setting", "user_session",
    };

    /// <summary>Drops all 7 tables so DbInitializer recreates them from schema.sql.</summary>
    public static async Task<Db> ResetAsync()
    {
        var db = new Db(ConnectionString ?? throw new InvalidOperationException("MES_TEST_DB is not set"));
        await using var conn = await db.OpenAsync();
        foreach (var t in Tables)
            await conn.ExecuteAsync($"DROP TABLE IF EXISTS {t}");
        return db;
    }
}
