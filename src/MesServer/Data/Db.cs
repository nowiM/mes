using MySqlConnector;

namespace MesServer.Data;

public class Db
{
    private readonly string _connectionString;

    public Db(string connectionString) => _connectionString = connectionString;

    public async Task<MySqlConnection> OpenAsync()
    {
        var conn = new MySqlConnection(_connectionString);
        await conn.OpenAsync();
        return conn;
    }
}
