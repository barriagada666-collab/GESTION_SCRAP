using System.Data;
using System.Globalization;
using System.Text;
using FirebirdSql.Data.FirebirdClient;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.ValueObjects;

namespace GestionScrap.Infrastructure.Firebird;

public sealed partial class FirebirdSyncService
{
    public async Task<FirebirdFolioSnapshot> GetRemoteFolioSnapshotAsync(
        FirebirdPlantaEndpoint endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        string epDesc = $"{endpoint.ServidorIp}:{endpoint.Puerto} · {endpoint.RutaArchivo}";

        try
        {
            bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
            if (!tcpOk)
            {
                return new FirebirdFolioSnapshot(
                    false,
                    epDesc,
                    endpoint.Planta == Planta.Talcahuano ? "PWAREHOUSE.FDB" : "WMDBSPC.GDB",
                    0,
                    0,
                    0,
                    1,
                    $"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}.");
            }

            await using FbConnection conn = new(BuildConnectionString(endpoint));
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

            FolioCounters counters = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.Planta, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            string msg = endpoint.Planta == Planta.Talcahuano
                ? $"Talcahuano PWAREHOUSE.FDB: MAX(IDPSJ)={counters.MaxPesajeFolio}, PARAMETROS={counters.CounterRawValue}, Siguiente={counters.NextFolio}."
                : $"Firebird WMDBSPC.GDB ({endpoint.Planta.ToShortTitle()}): MAX(DBPESAJES)={counters.MaxPesajeFolio}, Tránsito={counters.MaxTransitoFolio}, DBFOLIOS={counters.CounterRawValue}, Siguiente={counters.NextFolio}.";

            return new FirebirdFolioSnapshot(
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
            return new FirebirdFolioSnapshot(
                false,
                epDesc,
                endpoint.Planta == Planta.Talcahuano ? "PWAREHOUSE.FDB" : "WMDBSPC.GDB",
                0,
                0,
                0,
                1,
                $"Error consultando folios Firebird: {ex.Message}");
        }
    }

    public async Task<FirebirdDryRunResult> DryRunPesajeSyncAsync(
        FirebirdPlantaEndpoint endpoint,
        Pesaje pesaje,
        Cliente? cliente,
        Producto? producto,
        FirebirdWriteOperation operation,
        string actor,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(pesaje);

        List<FirebirdPreflightCheckItem> checks = [];
        string schemaName = endpoint.Planta == Planta.Talcahuano ? "PWAREHOUSE.FDB" : "WMDBSPC.GDB";
        string destinoStr = $"Firebird {endpoint.ServidorIp}:{endpoint.Puerto} ({endpoint.Planta.ToShortTitle()})";

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            checks.Add(new FirebirdPreflightCheckItem(
                "Conectividad TCP Firebird",
                destinoStr,
                false,
                false,
                $"No hay respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}."));

            return new FirebirdDryRunResult(
                false,
                false,
                schemaName,
                0,
                1,
                false,
                false,
                false,
                false,
                checks,
                $"No fue posible conectar con Firebird ({endpoint.ServidorIp}:{endpoint.Puerto}).");
        }

        try
        {
            await using FbConnection conn = new(BuildConnectionString(endpoint));
            await conn.OpenAsync(ct).ConfigureAwait(false);

            checks.Add(new FirebirdPreflightCheckItem(
                "Conexión Firebird Activa",
                destinoStr,
                true,
                false,
                $"Conectado a {NormalizeDatabasePath(endpoint.RutaArchivo)} (Dialect 3)."));

            await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
            try
            {
                bool tablesOk = await VerifyRequiredTablesAsync(conn, tx, endpoint.Planta, checks, ct).ConfigureAwait(false);
                if (!tablesOk)
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                    return new FirebirdDryRunResult(
                        false,
                        true,
                        schemaName,
                        0,
                        1,
                        false,
                        false,
                        false,
                        false,
                        checks,
                        $"Esquema Firebird incompleto en {schemaName}.");
                }

                FolioCounters counters = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.Planta, ct).ConfigureAwait(false);
                bool isNewRecord = operation is FirebirdWriteOperation.CreateCompleted or FirebirdWriteOperation.CreatePendingTwoStep;
                bool existsInFb = await CheckFolioExistsInFirebirdAsync(conn, tx, endpoint.Planta, pesaje.Folio, ct).ConfigureAwait(false);
                bool collision = isNewRecord && existsInFb;

                checks.Add(new FirebirdPreflightCheckItem(
                    "Control de Folio en Firebird",
                    "DBFOLIOS / PARAMETROS",
                    !collision,
                    false,
                    collision
                        ? $"COLISIÓN: El Folio {pesaje.Folio} ya existe en Firebird (Siguiente libre: {counters.NextFolio})."
                        : $"Folio proyectado {pesaje.Folio} libre (MAX Firebird={counters.MaxPesajeFolio}, Siguiente={counters.NextFolio}, Post={pesaje.Folio + 1})."));

                bool cliExists = await CheckClienteExistsAsync(conn, tx, endpoint.Planta, pesaje.RutCliente, ct).ConfigureAwait(false);
                bool prodExists = await CheckProductoExistsAsync(conn, tx, endpoint.Planta, pesaje.CodProducto, ct).ConfigureAwait(false);

                checks.Add(new FirebirdPreflightCheckItem(
                    "Catálogos Remotos Firebird",
                    endpoint.Planta == Planta.Talcahuano ? "CLI_PROV / PRODUCTOS" : "DBCLIENTES / DBPRODUCTOS",
                    true,
                    !cliExists || !prodExists,
                    $"Cliente: {(string.IsNullOrWhiteSpace(pesaje.RutCliente) ? "N/A" : cliExists ? "EXISTE" : "Se creará en Firebird")} · Material '{pesaje.CodProducto}': {(prodExists ? "EXISTE" : "Se creará en Firebird")}."));

                if (collision)
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                    return new FirebirdDryRunResult(
                        false,
                        true,
                        schemaName,
                        counters.MaxPesajeFolio,
                        counters.NextFolio,
                        true,
                        cliExists,
                        prodExists,
                        false,
                        checks,
                        $"El Folio {pesaje.Folio} ya está ocupado en Firebird.");
                }

                // Ejecutar prueba transaccional REAL con ROLLBACK inmediato (sin modificar DBFOLIOS/PARAMETROS)
                await UpsertCatalogsTxAsync(conn, tx, endpoint.Planta, pesaje, cliente, producto, actor, ct).ConfigureAwait(false);
                string targetTbl = await ApplyPesajeStatementTxAsync(conn, tx, endpoint.Planta, pesaje, operation, actor, ct).ConfigureAwait(false);
                await tx.RollbackAsync(ct).ConfigureAwait(false);

                checks.Add(new FirebirdPreflightCheckItem(
                    "Prueba de Escritura Firebird (ROLLBACK)",
                    targetTbl,
                    true,
                    false,
                    $"Prueba INSERT/UPDATE + catálogos ejecutada y revertida limpiamente (0 filas confirmadas)."));

                return new FirebirdDryRunResult(
                    true,
                    true,
                    schemaName,
                    counters.MaxPesajeFolio,
                    counters.NextFolio,
                    false,
                    cliExists,
                    prodExists,
                    true,
                    checks,
                    $"Prueba Firebird exitosa ({schemaName}, Folio {pesaje.Folio}, tabla {targetTbl}).");
            }
            catch (Exception ex)
            {
                try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
                checks.Add(new FirebirdPreflightCheckItem(
                    "Prueba de Escritura Firebird (ROLLBACK)",
                    schemaName,
                    false,
                    false,
                    $"Error en prueba transaccional Firebird: {ex.Message}"));

                return new FirebirdDryRunResult(
                    false,
                    true,
                    schemaName,
                    0,
                    1,
                    false,
                    false,
                    false,
                    false,
                    checks,
                    $"Error al probar escritura en Firebird: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            checks.Add(new FirebirdPreflightCheckItem(
                "Apertura Sesión Firebird",
                destinoStr,
                false,
                false,
                ex.Message));

            return new FirebirdDryRunResult(
                false,
                false,
                schemaName,
                0,
                1,
                false,
                false,
                false,
                false,
                checks,
                $"No se pudo abrir la base Firebird: {ex.Message}");
        }
    }

    public async Task<FirebirdPesajeSyncResult> SyncPesajeAsync(
        FirebirdPlantaEndpoint endpoint,
        Pesaje pesaje,
        Cliente? cliente,
        Producto? producto,
        FirebirdWriteOperation operation,
        string actor,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(pesaje);

        if (pesaje.Folio <= 0)
        {
            throw new ArgumentException("El pesaje debe tener un Folio asignado positivo antes de sincronizar con Firebird.");
        }

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException(
                $"No hay conectividad TCP con Firebird en {endpoint.ServidorIp}:{endpoint.Puerto} para la planta {endpoint.Planta.ToShortTitle()}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            if (operation is FirebirdWriteOperation.CreateCompleted or FirebirdWriteOperation.CreatePendingTwoStep)
            {
                bool exists = await CheckFolioExistsInFirebirdAsync(conn, tx, endpoint.Planta, pesaje.Folio, ct).ConfigureAwait(false);
                if (exists)
                {
                    throw new InvalidOperationException(
                        $"El Folio {pesaje.Folio} ya existe en Firebird ({endpoint.Planta.ToShortTitle()}). Ejecute nuevamente la vista previa para asignar el siguiente folio libre.");
                }
            }

            await UpsertCatalogsTxAsync(conn, tx, endpoint.Planta, pesaje, cliente, producto, actor, ct).ConfigureAwait(false);
            string targetTable = await ApplyPesajeStatementTxAsync(conn, tx, endpoint.Planta, pesaje, operation, actor, ct).ConfigureAwait(false);
            long nextAfter = await AdvanceRemoteFolioCounterTxAsync(conn, tx, endpoint.Planta, pesaje.Folio, ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);

            return new FirebirdPesajeSyncResult(
                true,
                true,
                false,
                pesaje.Folio,
                nextAfter,
                targetTable,
                $"Pesaje Folio {pesaje.Folio} aplicado en Firebird ({targetTable}, siguiente folio: {nextAfter}).");
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Rollback limpio */ }
            throw;
        }
    }

    private sealed record FolioCounters(string SchemaName, long MaxPesajeFolio, long MaxTransitoFolio, long CounterRawValue, long NextFolio);

    private static async Task<FolioCounters> ReadRemoteFolioCountersAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        CancellationToken ct)
    {
        if (planta == Planta.Talcahuano)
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

    private static async Task<bool> VerifyRequiredTablesAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        List<FirebirdPreflightCheckItem> checks,
        CancellationToken ct)
    {
        string[] required = planta == Planta.Talcahuano
            ? ["PESAJES", "PESAJES_ITEMS", "CLI_PROV", "PRODUCTOS", "PARAMETROS"]
            : ["DBPESAJES", "DBTRANSITO", "DBFOLIOS", "DBCLIENTES", "DBPRODUCTOS"];

        HashSet<string> existing = new(StringComparer.OrdinalIgnoreCase);
        await using (FbCommand cmd = new("SELECT TRIM(RDB$RELATION_NAME) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0", conn, tx))
        await using (FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await rd.ReadAsync(ct).ConfigureAwait(false))
            {
                if (!rd.IsDBNull(0))
                {
                    existing.Add(rd.GetString(0).Trim());
                }
            }
        }

        string[] missing = [.. required.Where(t => !existing.Contains(t))];
        checks.Add(new FirebirdPreflightCheckItem(
            "Validación Tablas Firebird",
            string.Join(", ", required),
            missing.Length == 0,
            false,
            missing.Length == 0
                ? $"Todas las tablas requeridas ({required.Length}/{required.Length}) presentes."
                : $"Faltan tablas requeridas en Firebird: {string.Join(", ", missing)}."));
        return missing.Length == 0;
    }

    private static async Task<bool> CheckFolioExistsInFirebirdAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        long folio,
        CancellationToken ct)
    {
        if (folio <= 0)
        {
            return false;
        }

        if (planta == Planta.Talcahuano)
        {
            long c1 = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES WHERE IDPSJ = @fl", "@fl", folio, ct).ConfigureAwait(false);
            long c2 = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES_ITEMS WHERE IDPSJ = @fl", "@fl", folio, ct).ConfigureAwait(false);
            return c1 > 0 || c2 > 0;
        }

        long cp = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES WHERE FLPESAJE = @fl", "@fl", checked((int)folio), ct).ConfigureAwait(false);
        long ctCount = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO WHERE FLPESAJE = @fl", "@fl", checked((int)folio), ct).ConfigureAwait(false);
        return cp > 0 || ctCount > 0;
    }

    private static async Task<bool> CheckClienteExistsAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        string rutRaw,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rutRaw))
        {
            return true;
        }

        if (planta == Planta.Talcahuano)
        {
            string formatted = ResolveTalcahuanoRut(rutRaw);
            long c = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM CLI_PROV WHERE TRIM(RUT) = @r", "@r", formatted, ct).ConfigureAwait(false);
            return c > 0;
        }

        string body = ResolveWmdbspcRutBody(rutRaw);
        long cw = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBCLIENTES WHERE TRIM(RUT) = @r", "@r", body, ct).ConfigureAwait(false);
        return cw > 0;
    }

    private static async Task<bool> CheckProductoExistsAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        string codProducto,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(codProducto))
        {
            return false;
        }

        if (planta == Planta.Talcahuano)
        {
            string cod = TruncateByUtf8Bytes(codProducto.Trim().ToUpperInvariant(), 14);
            long c = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PRODUCTOS WHERE TRIM(CDGPRODUCTO) = @c", "@c", cod, ct).ConfigureAwait(false);
            return c > 0;
        }

        string codW = TruncateByUtf8Bytes(codProducto.Trim().ToUpperInvariant(), 10);
        long cw = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPRODUCTOS WHERE TRIM(PRODUCTO) = @c", "@c", codW, ct).ConfigureAwait(false);
        return cw > 0;
    }

    private static async Task UpsertCatalogsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        Pesaje pesaje,
        Cliente? cliente,
        Producto? producto,
        string actor,
        CancellationToken ct)
    {
        if (planta == Planta.Talcahuano)
        {
            string rutThno = ResolveTalcahuanoRut(cliente?.RutFormateado ?? pesaje.RutCliente);
            if (!string.IsNullOrWhiteSpace(rutThno))
            {
                await UpsertClienteInFirebirdTxAsync(conn, tx, planta, cliente ?? new Cliente
                {
                    Rut = RutChileno.NormalizeBody(rutThno),
                    Digito = RutChileno.ComputeDv(RutChileno.NormalizeBody(rutThno)),
                    Nombre = pesaje.NomCliente,
                    RazonSocial = pesaje.NomCliente,
                    Ciudad = pesaje.CiudadCliente ?? string.Empty
                }, updateIfExists: false, actor, ct).ConfigureAwait(false);
            }

            string codThno = TruncateByUtf8Bytes((producto?.Codigo ?? pesaje.CodProducto).Trim().ToUpperInvariant(), 14);
            if (!string.IsNullOrWhiteSpace(codThno))
            {
                long hasProd = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PRODUCTOS WHERE TRIM(CDGPRODUCTO) = @c", "@c", codThno, ct).ConfigureAwait(false);
                if (hasProd == 0)
                {
                    await using FbCommand insP = new("INSERT INTO PRODUCTOS(CDGPRODUCTO, GTIN14, PRODUCTO, UNIDAD) VALUES (@c, 'N', @p, @u)", conn, tx);
                    insP.Parameters.AddWithValue("@c", codThno);
                    insP.Parameters.AddWithValue("@p", TruncateByUtf8Bytes(producto?.NombreVisible ?? pesaje.NomProducto, 50));
                    insP.Parameters.AddWithValue("@u", TruncateByUtf8Bytes(producto?.UnidadMedida ?? pesaje.UnidadMedida, 10));
                    await insP.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
            }
            return;
        }

        short fbUser = await ResolveWmdbspcUserIdTxAsync(conn, tx, actor, ct).ConfigureAwait(false);
        string rutBody = ResolveWmdbspcRutBody(cliente?.Rut ?? pesaje.RutCliente);
        if (!string.IsNullOrWhiteSpace(rutBody))
        {
            await UpsertClienteInFirebirdTxAsync(conn, tx, planta, cliente ?? new Cliente
            {
                Rut = rutBody,
                Digito = RutChileno.ComputeDv(rutBody),
                Nombre = pesaje.NomCliente,
                RazonSocial = pesaje.NomCliente,
                Ciudad = pesaje.CiudadCliente ?? string.Empty
            }, updateIfExists: false, actor, ct).ConfigureAwait(false);
        }

        string codProd = TruncateByUtf8Bytes((producto?.Codigo ?? pesaje.CodProducto).Trim().ToUpperInvariant(), 10);
        if (!string.IsNullOrWhiteSpace(codProd))
        {
            long hasProd = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPRODUCTOS WHERE TRIM(PRODUCTO) = @c", "@c", codProd, ct).ConfigureAwait(false);
            if (hasProd == 0)
            {
                string desc = string.IsNullOrWhiteSpace(producto?.NombreVisible) ? pesaje.NomProducto : producto.NombreVisible;
                await using FbCommand insP = new("INSERT INTO DBPRODUCTOS(PRODUCTO, DESCRIP, USUAING, USUAMOD) VALUES (@c, @d, @us, 0)", conn, tx);
                insP.Parameters.AddWithValue("@c", codProd);
                insP.Parameters.AddWithValue("@d", TruncateByUtf8Bytes(desc, 40));
                insP.Parameters.AddWithValue("@us", fbUser);
                await insP.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }
    }

    public async Task SyncClienteDirectAsync(
        FirebirdPlantaEndpoint endpoint,
        Cliente cliente,
        string actor,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(cliente);
        if (!await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"Sin respuesta TCP de Firebird en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            await UpsertClienteInFirebirdTxAsync(conn, tx, endpoint.Planta, cliente, updateIfExists: true, actor, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    public async Task DeleteClienteDirectIfUnusedAsync(
        FirebirdPlantaEndpoint endpoint,
        string rutRaw,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"Sin respuesta TCP de Firebird en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            if (endpoint.Planta == Planta.Talcahuano)
            {
                string formatted = ResolveTalcahuanoRut(rutRaw);
                if (string.IsNullOrWhiteSpace(formatted))
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                    return;
                }

                long refs = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES_ITEMS WHERE TRIM(RUT) = @r", "@r", formatted, ct).ConfigureAwait(false);
                if (refs > 0)
                {
                    throw new InvalidOperationException($"El cliente {formatted} tiene {refs} registro(s) en Firebird Talcahuano y no puede eliminarse.");
                }

                await using FbCommand del = new("DELETE FROM CLI_PROV WHERE TRIM(RUT) = @r", conn, tx);
                del.Parameters.AddWithValue("@r", formatted);
                await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            else
            {
                string rutBody = ResolveWmdbspcRutBody(rutRaw);
                if (string.IsNullOrWhiteSpace(rutBody))
                {
                    await tx.RollbackAsync(ct).ConfigureAwait(false);
                    return;
                }

                long rP = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES WHERE TRIM(CLIENTE) = @r", "@r", rutBody, ct).ConfigureAwait(false);
                long rT = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO WHERE TRIM(CLIENTE) = @r", "@r", rutBody, ct).ConfigureAwait(false);
                if (rP + rT > 0)
                {
                    throw new InvalidOperationException($"El cliente RUT {rutBody} posee {rP + rT} pesaje(s)/tránsito(s) en Firebird y no puede eliminarse.");
                }

                await using FbCommand del = new("DELETE FROM DBCLIENTES WHERE TRIM(RUT) = @r", conn, tx);
                del.Parameters.AddWithValue("@r", rutBody);
                await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    private static async Task UpsertClienteInFirebirdTxAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        Cliente cliente,
        bool updateIfExists,
        string actor,
        CancellationToken ct)
    {
        if (planta == Planta.Talcahuano)
        {
            string rutThno = ResolveTalcahuanoRut(cliente.RutFormateado);
            if (string.IsNullOrWhiteSpace(rutThno)) return;

            string nomThno = TruncateByUtf8Bytes((string.IsNullOrWhiteSpace(cliente.RazonSocial) ? cliente.Nombre : cliente.RazonSocial).ToUpperInvariant(), 50);
            long hasCli = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM CLI_PROV WHERE TRIM(RUT) = @r", "@r", rutThno, ct).ConfigureAwait(false);
            if (hasCli == 0)
            {
                await using FbCommand insC = new("INSERT INTO CLI_PROV(RUT, NOMBRE) VALUES (@r, @n)", conn, tx);
                insC.Parameters.AddWithValue("@r", rutThno);
                insC.Parameters.AddWithValue("@n", nomThno);
                await insC.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            else if (updateIfExists)
            {
                await using FbCommand updC = new("UPDATE CLI_PROV SET NOMBRE = @n WHERE TRIM(RUT) = @r", conn, tx);
                updC.Parameters.AddWithValue("@r", rutThno);
                updC.Parameters.AddWithValue("@n", nomThno);
                await updC.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            return;
        }

        short fbUser = await ResolveWmdbspcUserIdTxAsync(conn, tx, actor, ct).ConfigureAwait(false);
        string rutBody = ResolveWmdbspcRutBody(cliente.Rut);
        if (string.IsNullOrWhiteSpace(rutBody)) return;

        string dv = !string.IsNullOrWhiteSpace(cliente.Digito)
            ? cliente.Digito.Trim()[..1]
            : RutChileno.ComputeDv(rutBody);
        string nomCli = (string.IsNullOrWhiteSpace(cliente.RazonSocial) ? cliente.Nombre : cliente.RazonSocial).ToUpperInvariant();
        long hasW = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBCLIENTES WHERE TRIM(RUT) = @r", "@r", rutBody, ct).ConfigureAwait(false);
        if (hasW == 0 || updateIfExists)
        {
            string sql = hasW == 0
                ? """
                  INSERT INTO DBCLIENTES(RUT, DIGITO, NOMBRE, DIRECCION, GIRO, COMUNA, CIUDAD, TELEFONO, FAX, CASILLA, USUAING, USUAMOD)
                  VALUES (@r, @d, @n, @dir, @gir, @com, @ciu, @tel, @fax, @cas, @us, 0)
                  """
                : """
                  UPDATE DBCLIENTES
                     SET DIGITO = @d, NOMBRE = @n, DIRECCION = @dir, GIRO = @gir,
                         COMUNA = @com, CIUDAD = @ciu, TELEFONO = @tel, FAX = @fax, CASILLA = @cas, USUAMOD = @us
                   WHERE TRIM(RUT) = @r
                  """;
            await using FbCommand cmd = new(sql, conn, tx);
            cmd.Parameters.AddWithValue("@r", rutBody);
            cmd.Parameters.AddWithValue("@d", TruncateByUtf8Bytes(dv, 1));
            cmd.Parameters.AddWithValue("@n", TruncateByUtf8Bytes(nomCli, 40));
            cmd.Parameters.AddWithValue("@dir", TruncateByUtf8Bytes(cliente.Direccion.ToUpperInvariant(), 40));
            cmd.Parameters.AddWithValue("@gir", TruncateByUtf8Bytes(cliente.Giro.ToUpperInvariant(), 30));
            cmd.Parameters.AddWithValue("@com", TruncateByUtf8Bytes(cliente.Comuna.ToUpperInvariant(), 40));
            cmd.Parameters.AddWithValue("@ciu", TruncateByUtf8Bytes(cliente.Ciudad.ToUpperInvariant(), 20));
            cmd.Parameters.AddWithValue("@tel", TruncateByUtf8Bytes(cliente.Telefono, 20));
            cmd.Parameters.AddWithValue("@fax", TruncateByUtf8Bytes(cliente.Fax, 20));
            cmd.Parameters.AddWithValue("@cas", TruncateByUtf8Bytes(cliente.Casilla, 20));
            cmd.Parameters.AddWithValue("@us", fbUser);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
    }

    private static async Task<string> ApplyPesajeStatementTxAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        Pesaje pesaje,
        FirebirdWriteOperation operation,
        string actor,
        CancellationToken ct)
    {
        if (planta == Planta.Talcahuano)
        {
            return await ApplyTalcahuanoStatementTxAsync(conn, tx, pesaje, operation, actor, ct).ConfigureAwait(false);
        }

        return await ApplyWmdbspcStatementTxAsync(conn, tx, pesaje, operation, actor, ct).ConfigureAwait(false);
    }

    private static async Task<string> ApplyWmdbspcStatementTxAsync(
        FbConnection conn,
        FbTransaction tx,
        Pesaje pesaje,
        FirebirdWriteOperation operation,
        string actor,
        CancellationToken ct)
    {
        int folioInt = checked((int)pesaje.Folio);
        short fbUser = await ResolveWmdbspcUserIdTxAsync(conn, tx, actor, ct).ConfigureAwait(false);
        string pat = TruncateByUtf8Bytes(PatenteChilena.Normalize(pesaje.Patente), 8);
        string aco = TruncateByUtf8Bytes(PatenteChilena.Normalize(pesaje.Acoplado), 8);
        string codProd = TruncateByUtf8Bytes(pesaje.CodProducto.Trim().ToUpperInvariant(), 10);
        string cliRut = ResolveWmdbspcRutBody(pesaje.RutCliente);
        string origen = await ResolveLookupCodeTxAsync(conn, tx, "DBORIGEN", "ORIGEN", "DESCRIP", pesaje.Origen, 10, ct).ConfigureAwait(false);
        string destino = await ResolveLookupCodeTxAsync(conn, tx, "DBDESTINOS", "DESTINO", "DESCRIP", pesaje.Destino, 10, ct).ConfigureAwait(false);
        string transp = await ResolveLookupCodeTxAsync(conn, tx, "DBTRANSP", "TRANSP", "NOMBRE", pesaje.Transportista, 10, ct).ConfigureAwait(false);
        string guia = TruncateByUtf8Bytes(pesaje.GuiaDespacho.Trim(), 50);
        string chofer = TruncateByUtf8Bytes(pesaje.Chofer.Trim(), 12);
        (string obs1, string obs2) = SplitObservations(pesaje.Observacion);
        short tpesaje = MapWmdbspcTipoPesaje(pesaje.TipoPesaje);
        DateTime fIng = pesaje.FechaIngreso.ToDateTime(TimeOnly.MinValue);
        string hIng = pesaje.HoraIngreso.ToString("HH:mm", CultureInfo.InvariantCulture);
        DateTime fSal = pesaje.FechaSalida.ToDateTime(TimeOnly.MinValue);
        string hSal = pesaje.HoraSalida.ToString("HH:mm", CultureInfo.InvariantCulture);
        DateTime fMod = DateTime.Today;
        string hMod = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        string anulado = pesaje.Estado == EstadoPesaje.Anulado ? "1" : "0";

        if (operation == FirebirdWriteOperation.AnnulExisting)
        {
            await using (FbCommand delTr = new("DELETE FROM DBTRANSITO WHERE FLPESAJE = @fl", conn, tx))
            {
                delTr.Parameters.AddWithValue("@fl", folioInt);
                await delTr.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await using FbCommand updAnul = new("""
                UPDATE DBPESAJES
                   SET ANULADO = '1',
                       FECHAMOD = @fmod,
                       HORAMOD = @hmod,
                       USUADEL = @us,
                       USUAMOD = @us,
                       OBSERVA2 = @obs2
                 WHERE FLPESAJE = @fl
                """, conn, tx);
            updAnul.Parameters.AddWithValue("@fl", folioInt);
            updAnul.Parameters.AddWithValue("@fmod", fMod);
            updAnul.Parameters.AddWithValue("@hmod", hMod);
            updAnul.Parameters.AddWithValue("@us", fbUser);
            updAnul.Parameters.AddWithValue("@obs2", TruncateByUtf8Bytes(pesaje.MotivoAjusteOAnulacion, 50));
            await updAnul.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return "DBPESAJES";
        }

        if (operation == FirebirdWriteOperation.CreatePendingTwoStep)
        {
            long existsTrans = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO WHERE FLPESAJE = @fl", "@fl", folioInt, ct).ConfigureAwait(false);
            string sqlTrans = existsTrans == 0
                ? """
                  INSERT INTO DBTRANSITO(
                      FLPESAJE, PATENTE, ACOPLADO, PRODUCTO, CLIENTE, ORIGEN, DESTINO, GDESPACHO,
                      NETOINF, FECHAING, HORAING, BRUTO, TARA, TMOP, LARGO, MAXBRUTO,
                      CHOFER, OBSERVA1, TRANSP, TPESAJE, SAVEDTOSERVER, USUAING, TRASPASO)
                  VALUES(
                      @fl, @pat, @aco, @prod, @cli, @ori, @des, @guia,
                      @netoinf, @fing, @hing, @bruto, @tara, 0, 0, 0,
                      @chofer, @obs1, @transp, @tp, '1', @us, '0')
                  """
                : """
                  UPDATE DBTRANSITO
                     SET PATENTE = @pat, ACOPLADO = @aco, PRODUCTO = @prod, CLIENTE = @cli,
                         ORIGEN = @ori, DESTINO = @des, GDESPACHO = @guia, NETOINF = @netoinf,
                         FECHAING = @fing, HORAING = @hing, BRUTO = @bruto, TARA = @tara,
                         CHOFER = @chofer, OBSERVA1 = @obs1, TRANSP = @transp, TPESAJE = @tp, USUAING = @us
                   WHERE FLPESAJE = @fl
                  """;

            await using FbCommand cmdT = new(sqlTrans, conn, tx);
            cmdT.Parameters.AddWithValue("@fl", folioInt);
            cmdT.Parameters.AddWithValue("@pat", pat);
            cmdT.Parameters.AddWithValue("@aco", aco);
            cmdT.Parameters.AddWithValue("@prod", codProd);
            cmdT.Parameters.AddWithValue("@cli", cliRut);
            cmdT.Parameters.AddWithValue("@ori", origen);
            cmdT.Parameters.AddWithValue("@des", destino);
            cmdT.Parameters.AddWithValue("@guia", guia);
            cmdT.Parameters.AddWithValue("@netoinf", pesaje.PesoEsperadoKg ?? 0);
            cmdT.Parameters.AddWithValue("@fing", fIng);
            cmdT.Parameters.AddWithValue("@hing", hIng);
            cmdT.Parameters.AddWithValue("@bruto", pesaje.PesoBruto);
            cmdT.Parameters.AddWithValue("@tara", pesaje.PesoTara);
            cmdT.Parameters.AddWithValue("@chofer", chofer);
            cmdT.Parameters.AddWithValue("@obs1", obs1);
            cmdT.Parameters.AddWithValue("@transp", transp);
            cmdT.Parameters.AddWithValue("@tp", tpesaje);
            cmdT.Parameters.AddWithValue("@us", fbUser);
            await cmdT.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return "DBTRANSITO";
        }

        if (operation == FirebirdWriteOperation.CompletePendingTwoStep)
        {
            await using FbCommand delTr = new("DELETE FROM DBTRANSITO WHERE FLPESAJE = @fl", conn, tx);
            delTr.Parameters.AddWithValue("@fl", folioInt);
            await delTr.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        long existsPes = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES WHERE FLPESAJE = @fl", "@fl", folioInt, ct).ConfigureAwait(false);
        string sqlPes = existsPes == 0
            ? """
              INSERT INTO DBPESAJES(
                  FLPESAJE, PATENTE, ACOPLADO, FLPESAJEMOP, PRODUCTO, CLIENTE, ORIGEN, DESTINO, GDESPACHO, NETOINF,
                  FECHAING, HORAING, FECHASAL, HORASAL, FECHAMOD, HORAMOD,
                  BRUTO, TARA, NETO, TMOP, LARGO, MAXBRUTO, ESTADOMOP,
                  CHOFER, TRASPASO, OBSERVA1, OBSERVA2, TRANSP, TARAREG, TPESAJE, SAVEDTOSERVER,
                  USUAING, USUASAL, USUAMOD, USUADEL, ANULADO)
              VALUES(
                  @fl, @pat, @aco, 0, @prod, @cli, @ori, @des, @guia, @netoinf,
                  @fing, @hing, @fsal, @hsal, @fmod, @hmod,
                  @bruto, @tara, @neto, 0, 0, 0, '',
                  @chofer, '0', @obs1, @obs2, @transp, '0', @tp, '1',
                  @us, @us, @us, 0, @anul)
              """
            : """
              UPDATE DBPESAJES
                 SET PATENTE = @pat, ACOPLADO = @aco, PRODUCTO = @prod, CLIENTE = @cli,
                     ORIGEN = @ori, DESTINO = @des, GDESPACHO = @guia, NETOINF = @netoinf,
                     FECHAING = @fing, HORAING = @hing, FECHASAL = @fsal, HORASAL = @hsal,
                     FECHAMOD = @fmod, HORAMOD = @hmod,
                     BRUTO = @bruto, TARA = @tara, NETO = @neto,
                     CHOFER = @chofer, OBSERVA1 = @obs1, OBSERVA2 = @obs2, TRANSP = @transp,
                     TPESAJE = @tp, USUAMOD = @us, ANULADO = @anul
               WHERE FLPESAJE = @fl
              """;

        await using FbCommand cmdP = new(sqlPes, conn, tx);
        cmdP.Parameters.AddWithValue("@fl", folioInt);
        cmdP.Parameters.AddWithValue("@pat", pat);
        cmdP.Parameters.AddWithValue("@aco", aco);
        cmdP.Parameters.AddWithValue("@prod", codProd);
        cmdP.Parameters.AddWithValue("@cli", cliRut);
        cmdP.Parameters.AddWithValue("@ori", origen);
        cmdP.Parameters.AddWithValue("@des", destino);
        cmdP.Parameters.AddWithValue("@guia", guia);
        cmdP.Parameters.AddWithValue("@netoinf", pesaje.PesoEsperadoKg ?? 0);
        cmdP.Parameters.AddWithValue("@fing", fIng);
        cmdP.Parameters.AddWithValue("@hing", hIng);
        cmdP.Parameters.AddWithValue("@fsal", fSal);
        cmdP.Parameters.AddWithValue("@hsal", hSal);
        cmdP.Parameters.AddWithValue("@fmod", fMod);
        cmdP.Parameters.AddWithValue("@hmod", hMod);
        cmdP.Parameters.AddWithValue("@bruto", pesaje.PesoBruto);
        cmdP.Parameters.AddWithValue("@tara", pesaje.PesoTara);
        cmdP.Parameters.AddWithValue("@neto", pesaje.PesoNeto);
        cmdP.Parameters.AddWithValue("@chofer", chofer);
        cmdP.Parameters.AddWithValue("@obs1", obs1);
        cmdP.Parameters.AddWithValue("@obs2", obs2);
        cmdP.Parameters.AddWithValue("@transp", transp);
        cmdP.Parameters.AddWithValue("@tp", tpesaje);
        cmdP.Parameters.AddWithValue("@us", fbUser);
        cmdP.Parameters.AddWithValue("@anul", anulado);
        await cmdP.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return "DBPESAJES";
    }

    private static async Task<string> ApplyTalcahuanoStatementTxAsync(
        FbConnection conn,
        FbTransaction tx,
        Pesaje pesaje,
        FirebirdWriteOperation operation,
        string actor,
        CancellationToken ct)
    {
        long idpsj = pesaje.Folio;
        short estadoHead = (short)(pesaje.Estado switch
        {
            EstadoPesaje.Anulado => 9,
            EstadoPesaje.PendienteSegundaMedicion => 0,
            _ => 1
        });
        string estadoItem = pesaje.Estado == EstadoPesaje.Anulado ? "A" : "";
        string pat = TruncateByUtf8Bytes(PatenteChilena.FormatDisplay(pesaje.Patente), 7);
        string tipo = pesaje.TipoPesaje.EsSalidaInventario() ? "D" : "R";
        string usr = TruncateByUtf8Bytes(string.IsNullOrWhiteSpace(pesaje.Operador) ? actor : pesaje.Operador, 6);
        string cond = TruncateByUtf8Bytes(pesaje.Chofer.Trim(), 50);
        DateTime dtOut = pesaje.FechaSalida.ToDateTime(pesaje.HoraSalida);
        DateTime dtIn = pesaje.FechaIngreso.ToDateTime(pesaje.HoraIngreso);
        string rutFmt = ResolveTalcahuanoRut(pesaje.RutCliente);
        string codProd = TruncateByUtf8Bytes(pesaje.CodProducto.Trim().ToUpperInvariant(), 14);
        string guia = TruncateByUtf8Bytes(pesaje.GuiaDespacho.Trim(), 10);

        if (operation == FirebirdWriteOperation.AnnulExisting)
        {
            await using FbCommand uHead = new("UPDATE PESAJES SET ESTADO = 9 WHERE IDPSJ = @id", conn, tx);
            uHead.Parameters.AddWithValue("@id", idpsj);
            await uHead.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

            await using FbCommand uItem = new("UPDATE PESAJES_ITEMS SET ESTADO = 'A' WHERE IDPSJ = @id", conn, tx);
            uItem.Parameters.AddWithValue("@id", idpsj);
            await uItem.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return "PESAJES + PESAJES_ITEMS";
        }

        long hasHead = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES WHERE IDPSJ = @id", "@id", idpsj, ct).ConfigureAwait(false);
        string sqlHead = hasHead == 0
            ? "INSERT INTO PESAJES(IDPSJ, TOTALNETO, TIPO, USR, PATENTE, CONDUCTOR, ESTADO, FECHA, ENCARGADOPESAJE) VALUES(@id, @net, @tp, @usr, @pat, @cond, @est, @fch, @enc)"
            : "UPDATE PESAJES SET TOTALNETO = @net, TIPO = @tp, USR = @usr, PATENTE = @pat, CONDUCTOR = @cond, ESTADO = @est, FECHA = @fch WHERE IDPSJ = @id";

        await using (FbCommand cmdH = new(sqlHead, conn, tx))
        {
            cmdH.Parameters.AddWithValue("@id", idpsj);
            cmdH.Parameters.AddWithValue("@net", (decimal)pesaje.PesoNeto);
            cmdH.Parameters.AddWithValue("@tp", tipo);
            cmdH.Parameters.AddWithValue("@usr", usr);
            cmdH.Parameters.AddWithValue("@pat", pat);
            cmdH.Parameters.AddWithValue("@cond", cond);
            cmdH.Parameters.AddWithValue("@est", estadoHead);
            cmdH.Parameters.AddWithValue("@fch", dtOut);
            cmdH.Parameters.AddWithValue("@enc", usr);
            await cmdH.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        long hasItem = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES_ITEMS WHERE IDPSJ = @id AND ITEM = 1", "@id", idpsj, ct).ConfigureAwait(false);
        string sqlItem = hasItem == 0
            ? """
              INSERT INTO PESAJES_ITEMS(IDPSJ, ITEM, FECHA, RUT, CDGDIRECCION, CDGPRODUCTO, CANTIDAD, GUIA, BRUTO, OBSERVACIONES, ESTADO, UNIDAD)
              VALUES(@id, 1, @fch, @rut, '', @prod, 1, @guia, @br, @obs, @est, 'kg')
              """
            : """
              UPDATE PESAJES_ITEMS
                 SET FECHA = @fch, RUT = @rut, CDGPRODUCTO = @prod, GUIA = @guia,
                     BRUTO = @br, OBSERVACIONES = @obs, ESTADO = @est
               WHERE IDPSJ = @id AND ITEM = 1
              """;

        await using FbCommand cmdI = new(sqlItem, conn, tx);
        cmdI.Parameters.AddWithValue("@id", idpsj);
        cmdI.Parameters.AddWithValue("@fch", dtIn);
        cmdI.Parameters.AddWithValue("@rut", rutFmt);
        cmdI.Parameters.AddWithValue("@prod", codProd);
        cmdI.Parameters.AddWithValue("@guia", guia);
        cmdI.Parameters.AddWithValue("@br", (decimal)pesaje.PesoBruto);
        cmdI.Parameters.Add("@obs", FbDbType.Binary).Value = Encoding.GetEncoding(1252).GetBytes(pesaje.Observacion.Trim());
        cmdI.Parameters.AddWithValue("@est", estadoItem);
        await cmdI.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        return "PESAJES + PESAJES_ITEMS";
    }

    private static async Task<long> AdvanceRemoteFolioCounterTxAsync(
        FbConnection conn,
        FbTransaction tx,
        Planta planta,
        long folioWritten,
        CancellationToken ct)
    {
        if (planta == Planta.Talcahuano)
        {
            long cur = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(IDPSJ, 0) FROM PARAMETROS", ct).ConfigureAwait(false);
            if (cur < folioWritten)
            {
                await using FbCommand u = new("UPDATE PARAMETROS SET IDPSJ = @fl WHERE COALESCE(IDPSJ, 0) < @fl", conn, tx);
                u.Parameters.AddWithValue("@fl", folioWritten);
                await u.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                return folioWritten + 1;
            }

            return cur + 1;
        }

        long nextRequired = folioWritten + 1;
        int nextRequiredInt = checked((int)nextRequired);
        long rowCount = await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM DBFOLIOS", ct).ConfigureAwait(false);
        if (rowCount == 0)
        {
            await using FbCommand ins = new("INSERT INTO DBFOLIOS(FLPESAJE, FLPESAJEMOP, FLUSUARIO) VALUES (@fl, 1, 1)", conn, tx);
            ins.Parameters.AddWithValue("@fl", nextRequiredInt);
            await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return nextRequired;
        }

        long curFol = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(FLPESAJE, 0) FROM DBFOLIOS", ct).ConfigureAwait(false);
        if (curFol < nextRequired)
        {
            await using FbCommand upd = new("UPDATE DBFOLIOS SET FLPESAJE = @fl WHERE COALESCE(FLPESAJE, 0) < @fl", conn, tx);
            upd.Parameters.AddWithValue("@fl", nextRequiredInt);
            await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return nextRequired;
        }

        return curFol;
    }

    private static async Task<short> ResolveWmdbspcUserIdTxAsync(
        FbConnection conn,
        FbTransaction tx,
        string actor,
        CancellationToken ct)
    {
        string needle = (actor ?? string.Empty).Trim().ToUpperInvariant();
        await using FbCommand cmd = new("SELECT USUARIO, COALESCE(UPPER(TRIM(NOMBRE)), ''), COALESCE(UPPER(TRIM(CARGO)), '') FROM DBUSUARIOS WHERE ACTIVO = '1' OR ACTIVO IS NULL", conn, tx);
        short fallback = 0;
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await rd.ReadAsync(ct).ConfigureAwait(false))
        {
            short id = rd.IsDBNull(0) ? (short)0 : Convert.ToInt16(rd.GetValue(0), CultureInfo.InvariantCulture);
            if (fallback == 0 && id > 0)
            {
                fallback = id;
            }

            string nombre = rd.IsDBNull(1) ? string.Empty : rd.GetString(1);
            if (!string.IsNullOrEmpty(needle) && (nombre.Contains(needle, StringComparison.Ordinal) || (needle == "BARRIAGADA" && nombre.Contains("ARRIAGADA", StringComparison.Ordinal))))
            {
                return id;
            }
        }

        return fallback;
    }

    private static async Task<string> ResolveLookupCodeTxAsync(
        FbConnection conn,
        FbTransaction tx,
        string tableName,
        string keyCol,
        string descCol,
        string rawValue,
        int maxBytes,
        CancellationToken ct)
    {
        string trimmed = (rawValue ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        string sql = $"SELECT FIRST 1 TRIM({keyCol}) FROM {tableName} WHERE UPPER(TRIM({keyCol})) = @v OR UPPER(TRIM({descCol})) = @v";
        await using FbCommand cmd = new(sql, conn, tx);
        cmd.Parameters.AddWithValue("@v", trimmed.ToUpperInvariant());
        object? res = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        if (res is not null and not DBNull)
        {
            string found = res.ToString()?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(found))
            {
                return TruncateByUtf8Bytes(found, maxBytes);
            }
        }

        return TruncateByUtf8Bytes(trimmed, maxBytes);
    }

    private static string ResolveWmdbspcRutBody(string raw)
    {
        string body = RutChileno.NormalizeBody(raw);
        if (!string.IsNullOrEmpty(body))
        {
            return TruncateByUtf8Bytes(body, 10);
        }

        return TruncateByUtf8Bytes(RutChileno.Clean(raw), 10);
    }

    private static string ResolveTalcahuanoRut(string raw)
    {
        string clean = RutChileno.Clean(raw);
        if (string.IsNullOrWhiteSpace(clean))
        {
            return string.Empty;
        }

        string body = RutChileno.NormalizeBody(clean);
        if (!string.IsNullOrEmpty(body))
        {
            string dv = RutChileno.ComputeDv(body);
            return TruncateByUtf8Bytes($"{body}-{dv}", 14);
        }

        return TruncateByUtf8Bytes(clean, 14);
    }

    private static short MapWmdbspcTipoPesaje(TipoPesaje tipo)
    {
        if (tipo == TipoPesaje.MovimientoInterno)
        {
            return 3;
        }

        return tipo.EsSalidaInventario() ? (short)2 : (short)1;
    }

    private static (string Obs1, string Obs2) SplitObservations(string raw)
    {
        string clean = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return (string.Empty, string.Empty);
        }

        string o1 = TruncateByUtf8Bytes(clean, 50);
        if (o1.Length >= clean.Length)
        {
            return (o1, string.Empty);
        }

        string rest = clean[o1.Length..].TrimStart();
        string o2 = TruncateByUtf8Bytes(rest, 50);
        return (o1, o2);
    }

    private static string TruncateByUtf8Bytes(string? value, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(value) || maxBytes <= 0)
        {
            return string.Empty;
        }

        string trimmed = value.Trim();
        if (Encoding.UTF8.GetByteCount(trimmed) <= maxBytes)
        {
            return trimmed;
        }

        StringBuilder sb = new(trimmed.Length);
        int bytes = 0;
        foreach (Rune rune in trimmed.EnumerateRunes())
        {
            int runeBytes = rune.Utf8SequenceLength;
            if (bytes + runeBytes > maxBytes)
            {
                break;
            }

            sb.Append(rune);
            bytes += runeBytes;
        }

        return sb.ToString().TrimEnd();
    }

    private static async Task<long> ExecuteLongScalarAsync(FbConnection conn, FbTransaction tx, string sql, CancellationToken ct)
    {
        await using FbCommand cmd = new(sql, conn, tx);
        object? val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return val is null or DBNull ? 0L : Convert.ToInt64(val, CultureInfo.InvariantCulture);
    }

    private static async Task<long> ExecuteNullableFirstLongAsync(FbConnection conn, FbTransaction tx, string sql, CancellationToken ct)
    {
        await using FbCommand cmd = new(sql, conn, tx);
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await rd.ReadAsync(ct).ConfigureAwait(false) && !rd.IsDBNull(0))
        {
            return Convert.ToInt64(rd.GetValue(0), CultureInfo.InvariantCulture);
        }

        return 0L;
    }

    private static async Task<long> ExecuteLongScalarWithParamAsync(
        FbConnection conn,
        FbTransaction tx,
        string sql,
        string paramName,
        object paramValue,
        CancellationToken ct)
    {
        await using FbCommand cmd = new(sql, conn, tx);
        cmd.Parameters.AddWithValue(paramName, paramValue);
        object? val = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return val is null or DBNull ? 0L : Convert.ToInt64(val, CultureInfo.InvariantCulture);
    }
}
