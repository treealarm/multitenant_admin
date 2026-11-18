using Npgsql;

namespace DbAdmin
{
  public class DBProvisioningService : IDBProvisioningService
  {
    private readonly string _masterConnectionString;
    private readonly string _postgresUser;
    private readonly string _postgresPassword;

    private readonly string _pgHost;
    private readonly int _pgPort;
    private readonly string _pgDB;

    public DBProvisioningService()
    {
      _pgHost = Environment.GetEnvironmentVariable("POSTGRES_HOST") ?? "localhost";
      var portStr = Environment.GetEnvironmentVariable("POSTGRES_PORT") ?? "5432";
      if (!int.TryParse(portStr, out _pgPort))
        _pgPort = 5432;
      _postgresUser = Environment.GetEnvironmentVariable("POSTGRES_USER") ?? "keycloak";
      _postgresPassword = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD") ?? "password";
      _pgDB = Environment.GetEnvironmentVariable("POSTGRES_DB") ?? "postgres";
      

      // MASTER DB — для команд создания БД
      _masterConnectionString = new NpgsqlConnectionStringBuilder
      {
        Host = _pgHost,
        Port = _pgPort,
        Username = _postgresUser,
        Password = _postgresPassword,
        Database = _pgDB
      }.ConnectionString;
    }

    // A tenant database is created empty: its schema belongs to the service that owns it. The
    // Square schema these scripts used to stamp into every new database moved to ta_vms's VmsMap,
    // which migrates ta_map itself.
    public Task<bool> CreateDbAsync(string dbName) => CreateDatabaseAsync(dbName);

    private async Task<bool> CreateDatabaseAsync(string dbName)
    {
      await using var conn = new NpgsqlConnection(_masterConnectionString);
      await conn.OpenAsync();

      // Проверяем, существует ли база
      await using var checkCmd = conn.CreateCommand();
      checkCmd.CommandText = "SELECT 1 FROM pg_database WHERE datname = @dbName";
      checkCmd.Parameters.AddWithValue("dbName", dbName);

      var exists = await checkCmd.ExecuteScalarAsync();
      if (exists != null)
      {
        Console.WriteLine($"Database {dbName} already exists, skipping creation.");
        return true;
      }

      // Создаём базу
      await using var cmd = conn.CreateCommand();
      cmd.CommandText = $"CREATE DATABASE \"{dbName}\"";
      await cmd.ExecuteNonQueryAsync();

      Console.WriteLine($"Database {dbName} created");
      return true;
    }


    public async Task DropDatabaseAsync(string dbName)
    {
      await using var conn = new NpgsqlConnection(_masterConnectionString);
      await conn.OpenAsync();

      // Завершаем все активные подключения к базе
      await using (var cmd = conn.CreateCommand())
      {
        cmd.CommandText = $@"
                SELECT pg_terminate_backend(pid) 
                FROM pg_stat_activity 
                WHERE datname = @dbName AND pid <> pg_backend_pid();";
        cmd.Parameters.AddWithValue("dbName", dbName);
        await cmd.ExecuteNonQueryAsync();
      }

      // Удаляем базу, если существует
      await using (var cmd = conn.CreateCommand())
      {
        cmd.CommandText = $"DROP DATABASE IF EXISTS \"{dbName}\"";
        await cmd.ExecuteNonQueryAsync();
      }

      Console.WriteLine($"Database {dbName} dropped.");
    }
  }
}
