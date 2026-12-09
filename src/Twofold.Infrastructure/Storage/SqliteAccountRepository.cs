using System.Globalization;
using Microsoft.Data.Sqlite;
using Twofold.Core.Models;
using Twofold.Infrastructure.Security;

namespace Twofold.Infrastructure.Storage;

public sealed class SqliteAccountRepository
{
    private readonly string _connectionString;
    private readonly string _databasePath;
    private bool _initialized;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public SqliteAccountRepository(string? baseDirectory = null)
    {
        string root = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Twofold");

        StoragePermissions.EnsureSecureDirectory(root);
        _databasePath = Path.Combine(root, "twofold.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public string DatabasePath => _databasePath;

    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        if (_initialized)
            return;

        await _initLock.WaitAsync(ct);
        try
        {
            if (_initialized)
                return;

            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
                await pragma.ExecuteNonQueryAsync(ct);
            }

            await ApplyMigrationsAsync(conn, ct);
            StoragePermissions.ApplyUserOnlyAcl(_databasePath, isDirectory: false);
            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    private static async Task ApplyMigrationsAsync(SqliteConnection conn, CancellationToken ct)
    {
        await using (var createMigrations = conn.CreateCommand())
        {
            createMigrations.CommandText = """
                CREATE TABLE IF NOT EXISTS SchemaMigrations (
                    Version INTEGER PRIMARY KEY,
                    AppliedAt TEXT NOT NULL
                );
                """;
            await createMigrations.ExecuteNonQueryAsync(ct);
        }

        int currentVersion = 0;
        await using (var getVer = conn.CreateCommand())
        {
            getVer.CommandText = "SELECT COALESCE(MAX(Version), 0) FROM SchemaMigrations;";
            var scalar = await getVer.ExecuteScalarAsync(ct);
            if (scalar is long l)
                currentVersion = (int)l;
        }

        if (currentVersion < 1)
        {
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS Accounts (
                    Id TEXT PRIMARY KEY,
                    Issuer TEXT NOT NULL,
                    Label TEXT NOT NULL,
                    SecretRef TEXT NOT NULL UNIQUE,
                    Algorithm TEXT NOT NULL,
                    Digits INTEGER NOT NULL,
                    Period INTEGER NOT NULL,
                    Type TEXT NOT NULL,
                    Counter INTEGER NOT NULL DEFAULT 0,
                    SortOrder INTEGER NOT NULL DEFAULT 0,
                    CreatedAt TEXT NOT NULL,
                    UpdatedAt TEXT NOT NULL
                );

                CREATE INDEX IF NOT EXISTS IX_Accounts_SortOrder ON Accounts(SortOrder, CreatedAt);

                CREATE TABLE IF NOT EXISTS Settings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );

                INSERT INTO SchemaMigrations (Version, AppliedAt) VALUES (1, $now);
                """;
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            await cmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
    }

    public async Task<IReadOnlyList<OTPAccount>> GetAllAsync(CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        var list = new List<OTPAccount>();

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Issuer, Label, SecretRef, Algorithm, Digits, Period, Type, Counter, SortOrder, CreatedAt, UpdatedAt
            FROM Accounts
            ORDER BY SortOrder ASC, CreatedAt ASC;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(MapAccount(reader));
        }
        return list;
    }

    public async Task<OTPAccount?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Issuer, Label, SecretRef, Algorithm, Digits, Period, Type, Counter, SortOrder, CreatedAt, UpdatedAt
            FROM Accounts
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapAccount(reader) : null;
    }

    public async Task<bool> ExistsDuplicateAsync(string issuer, string label, OTPType type, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(1)
            FROM Accounts
            WHERE LOWER(Issuer) = LOWER($issuer)
              AND LOWER(Label) = LOWER($label)
              AND Type = $type;
            """;
        cmd.Parameters.AddWithValue("$issuer", issuer.Trim());
        cmd.Parameters.AddWithValue("$label", label.Trim());
        cmd.Parameters.AddWithValue("$type", type.ToCanonicalString());

        var count = (long)(await cmd.ExecuteScalarAsync(ct) ?? 0L);
        return count > 0;
    }

    public async Task InsertAsync(OTPAccount account, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
        await InsertInternalAsync(conn, tx, account, ct);
        await tx.CommitAsync(ct);
    }

    public async Task UpdateAsync(OTPAccount account, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Accounts
            SET Issuer = $issuer,
                Label = $label,
                Algorithm = $alg,
                Digits = $digits,
                Period = $period,
                Type = $type,
                Counter = $counter,
                SortOrder = $sort,
                UpdatedAt = $updated
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", account.Id.ToString());
        cmd.Parameters.AddWithValue("$issuer", account.Issuer);
        cmd.Parameters.AddWithValue("$label", account.Label);
        cmd.Parameters.AddWithValue("$alg", account.Algorithm.ToCanonicalString());
        cmd.Parameters.AddWithValue("$digits", account.Digits);
        cmd.Parameters.AddWithValue("$period", account.Period);
        cmd.Parameters.AddWithValue("$type", account.Type.ToCanonicalString());
        cmd.Parameters.AddWithValue("$counter", (long)account.Counter);
        cmd.Parameters.AddWithValue("$sort", account.SortOrder);
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<ulong> IncrementHotpCounterAsync(Guid accountId, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        await using var updateCmd = conn.CreateCommand();
        updateCmd.Transaction = tx;
        updateCmd.CommandText = """
            UPDATE Accounts
            SET Counter = Counter + 1,
                UpdatedAt = $updated
            WHERE Id = $id;
            SELECT Counter FROM Accounts WHERE Id = $id;
            """;
        updateCmd.Parameters.AddWithValue("$id", accountId.ToString());
        updateCmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));

        var scalar = await updateCmd.ExecuteScalarAsync(ct);
        await tx.CommitAsync(ct);
        return scalar is long l ? (ulong)l : 0;
    }

    public async Task DeleteAsync(Guid accountId, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Accounts WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", accountId.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateSortOrderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        for (int i = 0; i < orderedIds.Count; i++)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Accounts SET SortOrder = $sort WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$sort", i);
            cmd.Parameters.AddWithValue("$id", orderedIds[i].ToString());
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    public async Task<string?> GetSettingAsync(string key, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM Settings WHERE Key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    public async Task SetSettingAsync(string key, string value, CancellationToken ct = default)
    {
        await EnsureInitializedAsync(ct);
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Settings (Key, Value) VALUES ($key, $val)
            ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$val", value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertInternalAsync(SqliteConnection conn, SqliteTransaction tx, OTPAccount account, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO Accounts (Id, Issuer, Label, SecretRef, Algorithm, Digits, Period, Type, Counter, SortOrder, CreatedAt, UpdatedAt)
            VALUES ($id, $issuer, $label, $secretRef, $alg, $digits, $period, $type, $counter, $sort, $created, $updated);
            """;
        cmd.Parameters.AddWithValue("$id", account.Id.ToString());
        cmd.Parameters.AddWithValue("$issuer", account.Issuer);
        cmd.Parameters.AddWithValue("$label", account.Label);
        cmd.Parameters.AddWithValue("$secretRef", account.SecretRef);
        cmd.Parameters.AddWithValue("$alg", account.Algorithm.ToCanonicalString());
        cmd.Parameters.AddWithValue("$digits", account.Digits);
        cmd.Parameters.AddWithValue("$period", account.Period);
        cmd.Parameters.AddWithValue("$type", account.Type.ToCanonicalString());
        cmd.Parameters.AddWithValue("$counter", (long)account.Counter);
        cmd.Parameters.AddWithValue("$sort", account.SortOrder);
        cmd.Parameters.AddWithValue("$created", account.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", account.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static OTPAccount MapAccount(SqliteDataReader reader)
    {
        var id = Guid.Parse(reader.GetString(0));
        string issuer = reader.GetString(1);
        string label = reader.GetString(2);
        string secretRef = reader.GetString(3);
        OTPAlgorithmExtensions.TryParse(reader.GetString(4), out var algorithm);
        int digits = reader.GetInt32(5);
        int period = reader.GetInt32(6);
        OTPTypeExtensions.TryParse(reader.GetString(7), out var type);
        ulong counter = (ulong)Math.Max(0, reader.GetInt64(8));
        int sortOrder = reader.GetInt32(9);
        var createdAt = DateTimeOffset.Parse(reader.GetString(10), CultureInfo.InvariantCulture);
        var updatedAt = DateTimeOffset.Parse(reader.GetString(11), CultureInfo.InvariantCulture);

        return new OTPAccount
        {
            Id = id,
            Issuer = issuer,
            Label = label,
            SecretRef = secretRef,
            Algorithm = algorithm,
            Digits = digits,
            Period = period,
            Type = type,
            Counter = counter,
            SortOrder = sortOrder,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }
}
