using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using FirebirdSql.Data.FirebirdClient;
using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;

namespace FirebirdTickets.Data.Repositories;

/// <summary>
/// Repositorio directo TCP/IP contra bases de datos Firebird remotas (WMDBSPC.GDB y PWAREHOUSE.FDB).
/// Ejecuta operaciones CRUD completas sin depender de la base SQLite de la aplicación principal.
/// </summary>
public sealed partial class FirebirdTicketRepository : IFirebirdTicketRepository
{
    private const int DefaultCommandTimeoutSec = 15;

    static FirebirdTicketRepository()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static string BuildConnectionString(FirebirdEndpointConfig endpoint, int timeoutSec = 8, bool pooling = true)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool isWmdbspc = endpoint.SchemaKind == FirebirdSchemaKind.Wmdbspc;
        FbConnectionStringBuilder csb = new()
        {
            DataSource = endpoint.ServidorIp.Trim(),
            Port = endpoint.Puerto <= 0 ? 3050 : endpoint.Puerto,
            Database = NormalizeDatabasePath(endpoint.RutaArchivo),
            UserID = string.IsNullOrWhiteSpace(endpoint.Usuario) ? "SYSDBA" : endpoint.Usuario.Trim(),
            Password = endpoint.Password,
            Dialect = isWmdbspc ? (byte)1 : (byte)3,
            Charset = isWmdbspc ? "WIN1252" : "NONE",
            ConnectionTimeout = timeoutSec,
            ConnectionLifeTime = 120,
            Pooling = pooling
        };
        return csb.ToString();
    }

    public static string NormalizeDatabasePath(string rawPath)
    {
        string trimmed = (rawPath ?? string.Empty).Trim();
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) || trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            int idx = trimmed.IndexOf("BDWM", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return @"C:\" + trimmed[idx..].Replace('/', '\\');
            }
        }

        int colonIdx = trimmed.IndexOf(":\\", StringComparison.Ordinal);
        if (colonIdx > 1 && char.IsLetter(trimmed[colonIdx - 1]))
        {
            return char.ToUpperInvariant(trimmed[colonIdx - 1]) + trimmed[colonIdx..];
        }

        return trimmed;
    }

    public async Task<ConnectionProbeResult> TestConnectionAsync(
        FirebirdEndpointConfig endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        Stopwatch sw = Stopwatch.StartNew();

        try
        {
            bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
            if (!tcpOk)
            {
                return new ConnectionProbeResult(
                    false,
                    (int)sw.ElapsedMilliseconds,
                    0,
                    0,
                    0,
                    1,
                    "-",
                    $"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}. Verifique conectividad o servicio Firebird.");
            }

            await using FbConnection conn = new(BuildConnectionString(endpoint));
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

            int tables = (int)await ExecuteLongScalarAsync(
                conn,
                tx,
                "SELECT COUNT(*) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$VIEW_BLR IS NULL",
                ct).ConfigureAwait(false);

            long pesajesCount = 0;
            long transitoCount = 0;
            string dateBounds = "Sin registros";

            if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
            {
                pesajesCount = await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES", ct).ConfigureAwait(false);
                await using FbCommand statCmd = new("SELECT MIN(FECHA), MAX(FECHA) FROM PESAJES", conn, tx);
                await using FbDataReader rd = await statCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (await rd.ReadAsync(ct).ConfigureAwait(false) && !rd.IsDBNull(0) && !rd.IsDBNull(1))
                {
                    dateBounds = $"{Convert.ToDateTime(rd.GetValue(0), CultureInfo.InvariantCulture):dd/MM/yyyy} -> {Convert.ToDateTime(rd.GetValue(1), CultureInfo.InvariantCulture):dd/MM/yyyy}";
                }
            }
            else
            {
                pesajesCount = await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES", ct).ConfigureAwait(false);
                transitoCount = await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO", ct).ConfigureAwait(false);
                await using FbCommand statCmd = new("SELECT MIN(FECHAING), MAX(FECHAING) FROM DBPESAJES WHERE COALESCE(ANULADO, '0') <> '1'", conn, tx);
                await using FbDataReader rd = await statCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                if (await rd.ReadAsync(ct).ConfigureAwait(false) && !rd.IsDBNull(0) && !rd.IsDBNull(1))
                {
                    dateBounds = $"{Convert.ToDateTime(rd.GetValue(0), CultureInfo.InvariantCulture):dd/MM/yyyy} -> {Convert.ToDateTime(rd.GetValue(1), CultureInfo.InvariantCulture):dd/MM/yyyy}";
                }
            }

            FolioCounters counters = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            sw.Stop();

            return new ConnectionProbeResult(
                true,
                (int)sw.ElapsedMilliseconds,
                tables,
                pesajesCount,
                transitoCount,
                counters.NextFolio,
                dateBounds,
                $"Conectado a {endpoint.Nombre} ({sw.ElapsedMilliseconds} ms) · {tables} tablas · {pesajesCount:N0} pesajes · {transitoCount:N0} en tránsito · Próximo Folio: {counters.NextFolio}.");
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ConnectionProbeResult(false, (int)sw.ElapsedMilliseconds, 0, 0, 0, 1, "-", $"Error Firebird: {ex.Message}");
        }
    }

    public async Task<FolioSnapshot> GetFolioSnapshotAsync(
        FirebirdEndpointConfig endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        string epDesc = $"{endpoint.ServidorIp}:{endpoint.Puerto} · {NormalizeDatabasePath(endpoint.RutaArchivo)}";
        string schemaLabel = endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse ? "PWAREHOUSE.FDB" : "WMDBSPC.GDB";

        try
        {
            bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
            if (!tcpOk)
            {
                return new FolioSnapshot(false, epDesc, schemaLabel, 0, 0, 0, 1, $"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}.");
            }

            await using FbConnection conn = new(BuildConnectionString(endpoint));
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
            FolioCounters counters = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            string msg = endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse
                ? $"PWAREHOUSE.FDB · MAX(IDPSJ)={counters.MaxPesajeFolio} · PARAMETROS.IDPSJ={counters.CounterRawValue} · Siguiente libre: {counters.NextFolio}"
                : $"WMDBSPC.GDB · MAX(DBPESAJES)={counters.MaxPesajeFolio} · Tránsito MAX={counters.MaxTransitoFolio} · DBFOLIOS={counters.CounterRawValue} · Siguiente libre: {counters.NextFolio}";

            return new FolioSnapshot(
                true,
                epDesc,
                counters.SchemaName,
                counters.MaxPesajeFolio,
                counters.MaxTransitoFolio,
                counters.CounterRawValue,
                counters.NextFolio,
                msg);
        }
        catch (Exception ex)
        {
            return new FolioSnapshot(false, epDesc, schemaLabel, 0, 0, 0, 1, $"Error leyendo folios Firebird: {ex.Message}");
        }
    }

    private sealed record FolioCounters(string SchemaName, long MaxPesajeFolio, long MaxTransitoFolio, long CounterRawValue, long NextFolio);

    private static async Task<FolioCounters> ReadRemoteFolioCountersAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        CancellationToken ct)
    {
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            long maxPes = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(IDPSJ), 0) FROM PESAJES", ct).ConfigureAwait(false);
            long maxIt = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(IDPSJ), 0) FROM PESAJES_ITEMS", ct).ConfigureAwait(false);
            long paramId = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(IDPSJ, 0) FROM PARAMETROS", ct).ConfigureAwait(false);
            long maxAll = Math.Max(maxPes, Math.Max(maxIt, paramId));
            return new FolioCounters("PWAREHOUSE.FDB", maxPes, 0, paramId, maxAll + 1);
        }

        long maxDbPes = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(FLPESAJE), 0) FROM DBPESAJES", ct).ConfigureAwait(false);
        long maxTrans = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(FLPESAJE), 0) FROM DBTRANSITO", ct).ConfigureAwait(false);
        long dbFolios = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(FLPESAJE, 0) FROM DBFOLIOS", ct).ConfigureAwait(false);
        long next = Math.Max(dbFolios > 0 ? dbFolios : 1, Math.Max(maxDbPes, maxTrans) + 1);
        return new FolioCounters("WMDBSPC.GDB", maxDbPes, maxTrans, dbFolios, next);
    }

    private static async Task<bool> ProbeTcpAsync(string host, int port, int timeoutMs, CancellationToken ct)
    {
        try
        {
            using TcpClient client = new();
            using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            await client.ConnectAsync(host.Trim(), port <= 0 ? 3050 : port, cts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static TimeOnly ParseFlexibleTime(object? val)
    {
        switch (val)
        {
            case null or DBNull:
                return new TimeOnly(8, 0);
            case TimeOnly to:
                return to;
            case TimeSpan ts:
                return TimeOnly.FromTimeSpan(TimeSpan.FromTicks(Math.Clamp(ts.Ticks, 0, TimeSpan.TicksPerDay - 1)));
            case DateTime dt:
                return TimeOnly.FromDateTime(dt);
        }

        string s = val.ToString()?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(s))
        {
            return new TimeOnly(8, 0);
        }

        if (TimeOnly.TryParse(s, CultureInfo.InvariantCulture, out TimeOnly t))
        {
            return t;
        }

        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime parsed))
        {
            return TimeOnly.FromDateTime(parsed);
        }

        return new TimeOnly(8, 0);
    }

    private static string DecodeFirebirdText(object? value)
    {
        if (value is null or DBNull)
        {
            return string.Empty;
        }

        if (value is byte[] bytes)
        {
            return Encoding.GetEncoding(1252).GetString(bytes).TrimEnd('\0', ' ', '\r', '\n');
        }

        return (value.ToString() ?? string.Empty).Trim();
    }

    private static FbCommand CreateCommand(FbConnection conn, FbTransaction? tx, string sql, int timeoutSec = DefaultCommandTimeoutSec)
    {
        return new FbCommand(sql, conn, tx)
        {
            CommandTimeout = timeoutSec
        };
    }

    private static void AddIntParam(FbCommand cmd, string name, int value)
    {
        FbParameter p = cmd.Parameters.Add(name, FbDbType.Integer);
        p.Value = value;
    }

    private static void AddSmallIntParam(FbCommand cmd, string name, short value)
    {
        FbParameter p = cmd.Parameters.Add(name, FbDbType.SmallInt);
        p.Value = value;
    }

    private static void AddTimestampParam(FbCommand cmd, string name, DateTime? value)
    {
        FbParameter p = cmd.Parameters.Add(name, FbDbType.TimeStamp);
        p.Value = value.HasValue ? value.Value : DBNull.Value;
    }

    private static void AddVarCharParam(FbCommand cmd, string name, int maxBytes, string? value, bool nullIfEmpty = false)
    {
        string truncated = ChileanIdentifiers.TruncateByWin1252Bytes(value, maxBytes);
        FbParameter p = cmd.Parameters.Add(name, FbDbType.VarChar, maxBytes);
        p.Value = nullIfEmpty && string.IsNullOrEmpty(truncated) ? DBNull.Value : truncated;
    }

    private static async Task<long> ExecuteLongScalarAsync(FbConnection conn, FbTransaction tx, string sql, CancellationToken ct)
    {
        await using FbCommand cmd = CreateCommand(conn, tx, sql);
        object? val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return val is null or DBNull ? 0L : Convert.ToInt64(val, CultureInfo.InvariantCulture);
    }

    private static async Task<long> ExecuteNullableFirstLongAsync(FbConnection conn, FbTransaction tx, string sql, CancellationToken ct)
    {
        await using FbCommand cmd = CreateCommand(conn, tx, sql);
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await rd.ReadAsync(ct).ConfigureAwait(false) && !rd.IsDBNull(0))
        {
            return Convert.ToInt64(rd.GetValue(0), CultureInfo.InvariantCulture);
        }

        return 0L;
    }

    private static async Task<short?> ExecuteNullableSmallIntWithParamAsync(
        FbConnection conn,
        FbTransaction tx,
        string sql,
        string paramName,
        int paramValue,
        CancellationToken ct)
    {
        await using FbCommand cmd = CreateCommand(conn, tx, sql);
        AddIntParam(cmd, paramName, paramValue);
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await rd.ReadAsync(ct).ConfigureAwait(false) && !rd.IsDBNull(0))
        {
            return Convert.ToInt16(rd.GetValue(0), CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static async Task<long> ExecuteLongScalarWithParamAsync(
        FbConnection conn,
        FbTransaction tx,
        string sql,
        string paramName,
        object paramValue,
        CancellationToken ct)
    {
        await using FbCommand cmd = CreateCommand(conn, tx, sql);
        cmd.Parameters.AddWithValue(paramName, paramValue);
        object? val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return val is null or DBNull ? 0L : Convert.ToInt64(val, CultureInfo.InvariantCulture);
    }
}
