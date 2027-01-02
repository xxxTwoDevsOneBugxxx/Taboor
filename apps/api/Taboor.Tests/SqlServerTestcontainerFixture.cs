using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Respawn;
using Respawn.Graph;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Infrastructure.DB;
using Testcontainers.MsSql;
using Xunit;

namespace Taboor.Tests;

[CollectionDefinition("SqlServerShard1")]
public sealed class SqlServerShard1Collection : ICollectionFixture<SqlServerShard1Fixture>
{
}

[CollectionDefinition("SqlServerShard2")]
public sealed class SqlServerShard2Collection : ICollectionFixture<SqlServerShard2Fixture>
{
}

[CollectionDefinition("SqlServerShard3")]
public sealed class SqlServerShard3Collection : ICollectionFixture<SqlServerShard3Fixture>
{
}

[CollectionDefinition("SqlServerShard4")]
public sealed class SqlServerShard4Collection : ICollectionFixture<SqlServerShard4Fixture>
{
}

public sealed class SqlServerShard1Fixture() : SqlServerShardFixtureBase(1);
public sealed class SqlServerShard2Fixture() : SqlServerShardFixtureBase(2);
public sealed class SqlServerShard3Fixture() : SqlServerShardFixtureBase(3);
public sealed class SqlServerShard4Fixture() : SqlServerShardFixtureBase(4);

public abstract class SqlServerShardFixtureBase(int shardId) : IAsyncLifetime
{
    public Task InitializeAsync() => SqlServerTestcontainerFixture.InitializeShardAsync(shardId);
    public Task DisposeAsync() => SqlServerTestcontainerFixture.DisposeShardAsync(shardId);
}

public sealed class SqlServerShardRuntime(
    int shardId,
    string databaseName,
    string connectionString,
    WebApplicationFactory<Program> sharedHost,
    Respawner respawner,
    string restoreSeedSql)
{
    public int ShardId { get; } = shardId;
    public string DatabaseName { get; } = databaseName;
    public string ConnectionString { get; } = connectionString;
    public WebApplicationFactory<Program> SharedHost { get; } = sharedHost;
    public Respawner Respawner { get; } = respawner;
    public string RestoreSeedSql { get; } = restoreSeedSql;
}

public static class SqlServerTestcontainerFixture
{
    private const string SqlServerImage = "mcr.microsoft.com/mssql/server:2022-latest";

    private static readonly SemaphoreSlim ContainerLock = new(1, 1);
    private static readonly ConcurrentDictionary<int, SqlServerShardRuntime> Shards = new();
    private static MsSqlContainer? _container;
    private static string? _activeConnectionString;

    public static string ContainerConnectionString =>
        _activeConnectionString
        ?? throw new InvalidOperationException(
            "SQL Server Testcontainer has not been started. Ensure the test class belongs to [Collection(\"SqlServerShard1..4\")].");

    public static SqlServerShardRuntime GetShard(int shardId) =>
        Shards.TryGetValue(shardId, out var shard)
            ? shard
            : throw new InvalidOperationException(
                $"SQL Server shard {shardId} has not been initialized. Ensure the test class belongs to [Collection(\"SqlServerShard{shardId}\")].");

    public static void ResetShardHostCaches(int shardId)
    {
        if (GetShard(shardId).SharedHost.Services.GetService<IMemoryCache>() is MemoryCache memoryCache)
        {
            memoryCache.Clear();
        }
    }

    private sealed class SharedSqlServerHostFactory(string connectionString, bool skipStartupDbInitialization)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString,
                    ["Testing:SkipStartupDbInitialization"] = skipStartupDbInitialization ? "true" : "false",
                    ["HistoryRetention:StartupDelaySeconds"] = "86400",
                    ["JWT:Key"] = "IntegrationTestSuperSecretJwtKey_1234567890_Taboor!",
                    ["JWT:Issuer"] = "https://taboor.test",
                    ["JWT:Audience"] = "https://taboor.test",
                    ["JWT:AccessTokenExpiryMinutes"] = "15",
                    ["Dashboard:Origin"] = "https://localhost:3000"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.RemoveAll<ApplicationDbContext>();

                services.AddDbContext<ApplicationDbContext>(options =>
                {
                    options.UseSqlServer(connectionString);
                });

                var backgroundServicesToDisable = services
                    .Where(d => d.ServiceType == typeof(IHostedService) && ShouldDisableBackgroundService(d))
                    .ToList();

                foreach (var descriptor in backgroundServicesToDisable)
                {
                    services.Remove(descriptor);
                }
            });
        }

        private static bool ShouldDisableBackgroundService(ServiceDescriptor descriptor)
        {
            if (descriptor.ImplementationFactory is not null)
            {
                return true;
            }

            var name = descriptor.ImplementationType?.Name;
            return name is "SubscriptionLifecycleBackgroundService"
                or "FeatureExpirationBackgroundService"
                or "SupportScheduledOperationsService"
                or "PlatformOperationsBackgroundService";
        }
    }

    private static async Task EnsureContainerStartedAsync()
    {
        if (_activeConnectionString is not null)
        {
            return;
        }

        await ContainerLock.WaitAsync();
        try
        {
            if (_activeConnectionString is not null)
            {
                return;
            }

            var container = new MsSqlBuilder(SqlServerImage).Build();
            await container.StartAsync();
            _container = container;
            _activeConnectionString = container.GetConnectionString();
        }
        finally
        {
            ContainerLock.Release();
        }
    }

    public static string BuildConnectionString(string databaseName, bool multipleActiveResultSets = true)
    {
        var builder = new SqlConnectionStringBuilder(ContainerConnectionString)
        {
            InitialCatalog = databaseName,
            MultipleActiveResultSets = multipleActiveResultSets,
            TrustServerCertificate = true
        };
        return builder.ConnectionString;
    }

    public static async Task CreateDatabaseAsync(string databaseName, CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(BuildConnectionString("master", multipleActiveResultSets: false));
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"CREATE DATABASE [{databaseName}];";
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task DropDatabaseAsync(string databaseName, CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(BuildConnectionString("master", multipleActiveResultSets: false));
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            IF DB_ID(N'{databaseName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{databaseName}];
            END
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task ResetShardDatabaseAsync(int shardId, CancellationToken ct = default)
    {
        var shard = GetShard(shardId);

        await using var conn = new SqlConnection(shard.ConnectionString);
        await conn.OpenAsync(ct);
        await shard.Respawner.ResetAsync(conn);

        await using var restoreCmd = conn.CreateCommand();
        restoreCmd.CommandText = shard.RestoreSeedSql;
        await restoreCmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task InitializeShardAsync(int shardId)
    {
        await EnsureContainerStartedAsync();

        var dbName = $"Taboor_Test_Shard_{shardId}";
        var connStr = BuildConnectionString(dbName, multipleActiveResultSets: true);
        await CreateDatabaseAsync(dbName);

        await using (var bootstrap = new SharedSqlServerHostFactory(connStr, skipStartupDbInitialization: false))
        {
            using var _ = bootstrap.CreateClient();
            using var scope = bootstrap.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IBillingSettingsService>().GetAuthoritativeAsync();
        }

        var host = new SharedSqlServerHostFactory(connStr, skipStartupDbInitialization: true);
        using (var _ = host.CreateClient()) { }

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        var restoreSeedSql = await BuildSeedBackupAndRestoreSqlAsync(conn);
        var respawner = await Respawner.CreateAsync(conn, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            SchemasToInclude = ["dbo"],
            TablesToIgnore =
            [
                new Table("__EFMigrationsHistory"),
                new Table("SystemCacheVersions")
            ]
        });

        Shards[shardId] = new SqlServerShardRuntime(shardId, dbName, connStr, host, respawner, restoreSeedSql);
    }

    private static async Task<string> BuildSeedBackupAndRestoreSqlAsync(SqlConnection conn)
    {
        await using (var createSchemaCmd = conn.CreateCommand())
        {
            createSchemaCmd.CommandText = "CREATE SCHEMA [_testseed];";
            await createSchemaCmd.ExecuteNonQueryAsync();
        }

        var seededTables = new List<string>();
        await using (var tablesCmd = conn.CreateCommand())
        {
            tablesCmd.CommandText = """
                SELECT t.name
                FROM sys.tables t
                INNER JOIN sys.partitions p ON t.object_id = p.object_id AND p.index_id IN (0, 1)
                WHERE SCHEMA_NAME(t.schema_id) = 'dbo'
                  AND t.name NOT IN ('__EFMigrationsHistory', 'SystemCacheVersions')
                GROUP BY t.name
                HAVING SUM(p.rows) > 0
                ORDER BY t.name;
                """;
            await using var reader = await tablesCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                seededTables.Add(reader.GetString(0));
            }
        }

        var tableMeta = new List<(string Name, string ColumnList, bool HasIdentity)>(seededTables.Count);
        foreach (var table in seededTables)
        {
            await using (var copyCmd = conn.CreateCommand())
            {
                copyCmd.CommandText = $"SELECT * INTO [_testseed].[{table}] FROM [dbo].[{table}];";
                await copyCmd.ExecuteNonQueryAsync();
            }

            var columns = new List<string>();
            var hasIdentity = false;
            await using (var colsCmd = conn.CreateCommand())
            {
                colsCmd.CommandText = $"""
                    SELECT c.name, c.is_identity
                    FROM sys.columns c
                    WHERE c.object_id = OBJECT_ID(N'[dbo].[{table}]')
                      AND c.is_computed = 0
                      AND c.system_type_id <> 189
                    ORDER BY c.column_id;
                    """;
                await using var reader = await colsCmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    columns.Add($"[{reader.GetString(0)}]");
                    if (reader.GetBoolean(1))
                    {
                        hasIdentity = true;
                    }
                }
            }

            if (columns.Count > 0)
            {
                tableMeta.Add((table, string.Join(", ", columns), hasIdentity));
            }
        }

        var sql = new StringBuilder();
        foreach (var (table, _, _) in tableMeta)
        {
            sql.AppendLine($"ALTER TABLE [dbo].[{table}] NOCHECK CONSTRAINT ALL;");
        }

        foreach (var (table, columnList, hasIdentity) in tableMeta)
        {
            if (hasIdentity)
            {
                sql.AppendLine($"SET IDENTITY_INSERT [dbo].[{table}] ON;");
            }

            sql.AppendLine($"INSERT INTO [dbo].[{table}] ({columnList}) SELECT {columnList} FROM [_testseed].[{table}];");

            if (hasIdentity)
            {
                sql.AppendLine($"SET IDENTITY_INSERT [dbo].[{table}] OFF;");
            }
        }

        foreach (var (table, _, _) in tableMeta)
        {
            sql.AppendLine($"ALTER TABLE [dbo].[{table}] WITH CHECK CHECK CONSTRAINT ALL;");
        }

        return sql.ToString();
    }

    public static async Task DisposeShardAsync(int shardId)
    {
        if (!Shards.TryRemove(shardId, out var shard))
        {
            return;
        }

        await shard.SharedHost.DisposeAsync();

        try
        {
            await DropDatabaseAsync(shard.DatabaseName);
        }
        catch
        {
            // Best-effort cleanup; Ryuk removes the shared container on process exit.
        }
    }
}
