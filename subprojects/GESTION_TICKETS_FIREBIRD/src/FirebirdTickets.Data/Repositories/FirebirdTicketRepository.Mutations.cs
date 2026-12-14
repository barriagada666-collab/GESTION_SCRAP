using System.Data;
using System.Globalization;
using System.Text;
using FirebirdSql.Data.FirebirdClient;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;

namespace FirebirdTickets.Data.Repositories;

public sealed partial class FirebirdTicketRepository
{
    public async Task<DryRunExecutionResult> DryRunSaveTicketAsync(
        FirebirdEndpointConfig endpoint,
        TicketDraftInput draft,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(draft);

        List<string> validationErrors = TicketTemplateCloner.ValidateDraft(draft);
        string schemaName = endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse ? "PWAREHOUSE.FDB" : "WMDBSPC.GDB";
        string targetTable = ResolveTargetTableName(endpoint.SchemaKind, draft);
        List<DryRunCheckItem> checks = [];

        if (validationErrors.Count > 0)
        {
            foreach (string err in validationErrors)
            {
                checks.Add(new DryRunCheckItem("Validación de Negocio", "Formulario", false, false, err));
            }

            return new DryRunExecutionResult(false, true, schemaName, targetTable, draft.Folio, 0, 1, false, false, false, checks, validationErrors[0]);
        }

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            checks.Add(new DryRunCheckItem("Conectividad TCP Firebird", endpoint.EndpointSummary, false, false, $"Sin respuesta en {endpoint.ServidorIp}:{endpoint.Puerto}."));
            return new DryRunExecutionResult(false, false, schemaName, targetTable, draft.Folio, 0, 1, false, false, false, checks, $"Sin conexión TCP a {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        checks.Add(new DryRunCheckItem("Sesión TCP Firebird", endpoint.EndpointSummary, true, false, $"Conectado a {NormalizeDatabasePath(endpoint.RutaArchivo)}."));

        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
        try
        {
            bool schemaOk = await VerifyRequiredTablesTxAsync(conn, tx, endpoint.SchemaKind, checks, ct).ConfigureAwait(false);
            if (!schemaOk)
            {
                await tx.RollbackAsync(ct).ConfigureAwait(false);
                return new DryRunExecutionResult(false, true, schemaName, targetTable, draft.Folio, 0, 1, false, false, false, checks, $"Esquema incompleto en {schemaName}.");
            }

            FolioCounters counters = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
            bool exists = await CheckFolioExistsTxAsync(conn, tx, endpoint.SchemaKind, draft.Folio, ct).ConfigureAwait(false);
            bool isCreate = draft.WriteMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit;
            bool blockingConflict = (isCreate && exists) || (!isCreate && !exists);

            checks.Add(new DryRunCheckItem(
                "Control de Folio Firebird",
                endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse ? "PESAJES / PARAMETROS" : "DBPESAJES / DBTRANSITO / DBFOLIOS",
                !blockingConflict,
                false,
                isCreate
                    ? (exists
                        ? $"COLISIÓN: El Folio {draft.Folio} ya existe en Firebird (Siguiente libre real: {counters.NextFolio})."
                        : $"Folio {draft.Folio} libre (Counter actual={counters.CounterRawValue}, Siguiente tras grabar={(draft.AdvanceFolioCounterOnCreate ? Math.Max(counters.NextFolio, draft.Folio + 1) : counters.CounterRawValue)}).")
                    : (!exists
                        ? $"No existe el Folio {draft.Folio} para modificar en Firebird."
                        : $"Folio {draft.Folio} localizado en Firebird listo para actualización.")));

            bool cliOk = await CheckClienteExistsTxAsync(conn, tx, endpoint.SchemaKind, draft.RutCliente, ct).ConfigureAwait(false);
            bool prodOk = await CheckProductoExistsTxAsync(conn, tx, endpoint.SchemaKind, draft.CodigoProducto, ct).ConfigureAwait(false);
            checks.Add(new DryRunCheckItem(
                "Catálogos Remotos",
                endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse ? "CLI_PROV / PRODUCTOS" : "DBCLIENTES / DBPRODUCTOS",
                true,
                !cliOk || !prodOk,
                $"Cliente: {(string.IsNullOrWhiteSpace(draft.RutCliente) ? "Omitido" : cliOk ? "EXISTE" : "Se creará en transacción")} · Producto '{draft.CodigoProducto}': {(prodOk ? "EXISTE" : "Se creará en transacción")}."));

            if (blockingConflict)
            {
                await tx.RollbackAsync(ct).ConfigureAwait(false);
                return new DryRunExecutionResult(false, true, schemaName, targetTable, draft.Folio, counters.CounterRawValue, counters.NextFolio, exists, cliOk, prodOk, checks, checks[2].Detalle);
            }

            if (draft.SyncCatalogsIfMissing)
            {
                await UpsertCatalogsTxAsync(conn, tx, endpoint.SchemaKind, draft, ct).ConfigureAwait(false);
            }

            string appliedTbl = await ApplyDraftMutationTxAsync(conn, tx, endpoint.SchemaKind, draft, ct).ConfigureAwait(false);
            long projectedNext = await ApplyOrProjectCounterTxAsync(conn, tx, endpoint.SchemaKind, draft, simulateOnly: false, ct).ConfigureAwait(false);

            // REGLA CRÍTICA: Dry-Run SIEMPRE hace ROLLBACK para dejar 0 filas modificadas en producción.
            await tx.RollbackAsync(ct).ConfigureAwait(false);

            checks.Add(new DryRunCheckItem(
                "Prueba Real SQL + ROLLBACK",
                appliedTbl,
                true,
                false,
                $"INSERT/UPDATE/DBFOLIOS ejecutado y revertido sin confirmar cambios (0 filas escritas)."));

            return new DryRunExecutionResult(
                true,
                true,
                schemaName,
                appliedTbl,
                draft.Folio,
                counters.CounterRawValue,
                projectedNext,
                exists,
                cliOk,
                prodOk,
                checks,
                $"Dry-Run OK en {schemaName} ({appliedTbl}): Folio {draft.Folio} verificado y revertido limpiamente.");
        }
        catch (Exception ex)
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            checks.Add(new DryRunCheckItem("Prueba Real SQL + ROLLBACK", targetTable, false, false, ex.Message));
            return new DryRunExecutionResult(false, true, schemaName, targetTable, draft.Folio, 0, 1, false, false, false, checks, $"Error en prueba Firebird: {ex.Message}");
        }
    }

    public async Task<TicketOperationResult> SaveTicketAsync(
        FirebirdEndpointConfig endpoint,
        TicketDraftInput draft,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(draft);

        List<string> validationErrors = TicketTemplateCloner.ValidateDraft(draft);
        if (validationErrors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", validationErrors));
        }

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"No hay conexión TCP con Firebird en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            bool isCreate = draft.WriteMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit;
            bool exists = await CheckFolioExistsTxAsync(conn, tx, endpoint.SchemaKind, draft.Folio, ct).ConfigureAwait(false);
            if (isCreate && exists)
            {
                FolioCounters cur = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
                throw new InvalidOperationException($"El Folio {draft.Folio} ya existe en Firebird. Próximo libre sugerido: {cur.NextFolio}.");
            }

            if (!isCreate && !exists)
            {
                throw new InvalidOperationException($"No se encontró el Folio {draft.Folio} en Firebird para modificar.");
            }

            if (draft.SyncCatalogsIfMissing)
            {
                await UpsertCatalogsTxAsync(conn, tx, endpoint.SchemaKind, draft, ct).ConfigureAwait(false);
            }

            string targetTbl = await ApplyDraftMutationTxAsync(conn, tx, endpoint.SchemaKind, draft, ct).ConfigureAwait(false);
            long nextCounter = await ApplyOrProjectCounterTxAsync(conn, tx, endpoint.SchemaKind, draft, simulateOnly: false, ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);

            TicketStorageLocation preferredLoc = draft.WriteMode == TicketWriteMode.CreateInTransit
                ? TicketStorageLocation.DbTransito
                : endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse
                    ? TicketStorageLocation.Pwarehouse
                    : TicketStorageLocation.DbPesajes;

            TicketPesajeRecord? saved = await GetTicketByFolioAsync(endpoint, draft.Folio, preferredLoc, ct).ConfigureAwait(false);
            string bdResumen = endpoint.DatabaseSummary;
            string actionTxt = draft.WriteMode switch
            {
                TicketWriteMode.CreateCompleted when draft.ModelSourceFolio.HasValue =>
                    $"Ticket Folio {draft.Folio} creado a partir del modelo Folio {draft.ModelSourceFolio.Value} en BD {bdResumen} ({targetTbl})",
                TicketWriteMode.CreateCompleted =>
                    $"Ticket Folio {draft.Folio} creado en BD {bdResumen} ({targetTbl})",
                TicketWriteMode.CreateInTransit when draft.ModelSourceFolio.HasValue =>
                    $"1ª Medición Folio {draft.Folio} creada a partir del modelo Folio {draft.ModelSourceFolio.Value} en BD {bdResumen} ({targetTbl})",
                TicketWriteMode.CreateInTransit =>
                    $"1ª Medición Folio {draft.Folio} registrada en BD {bdResumen} ({targetTbl})",
                TicketWriteMode.CompleteTransitToPesajes =>
                    $"2ª Medición completada para Folio {draft.Folio} en BD {bdResumen} ({targetTbl})",
                _ => $"Ticket Folio {draft.Folio} actualizado en BD {bdResumen} ({targetTbl})"
            };

            return new TicketOperationResult(
                true,
                draft.Folio,
                nextCounter,
                targetTbl,
                saved,
                $"{actionTxt} · Siguiente correlativo Firebird: {nextCounter}.",
                draft.ModelSourceFolio,
                bdResumen);
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    public async Task<TicketOperationResult> SetAnnulledAsync(
        FirebirdEndpointConfig endpoint,
        long folio,
        TicketStorageLocation storage,
        bool annulled,
        string reason,
        short operatorId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            string targetTbl;
            if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
            {
                short stHead = annulled ? (short)9 : (short)1;
                string stItem = annulled ? "A" : "";
                await using (FbCommand c1 = new("UPDATE PESAJES SET ESTADO = @st WHERE IDPSJ = @id", conn, tx))
                {
                    c1.Parameters.AddWithValue("@st", stHead);
                    c1.Parameters.AddWithValue("@id", folio);
                    await c1.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                await using (FbCommand c2 = new("UPDATE PESAJES_ITEMS SET ESTADO = @st WHERE IDPSJ = @id", conn, tx))
                {
                    c2.Parameters.AddWithValue("@st", stItem);
                    c2.Parameters.AddWithValue("@id", folio);
                    await c2.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                targetTbl = "PESAJES + PESAJES_ITEMS";
            }
            else
            {
                int folioInt = checked((int)folio);
                short fbUser = operatorId > 0 ? operatorId : await ResolveFirstWmdbspcUserIdTxAsync(conn, tx, ct).ConfigureAwait(false);

                if (annulled && storage == TicketStorageLocation.DbTransito)
                {
                    BasculaHeaderInfo b = await ReadBasculaHeaderTxAsync(conn, tx, FirebirdSchemaKind.Wmdbspc, ct).ConfigureAwait(false);
                    TicketPesajeRecord? trRec = await GetWmdbspcTransitoByFolioTxAsync(conn, tx, endpoint.Plant, b, folio, ct).ConfigureAwait(false);
                    if (trRec is not null)
                    {
                        TicketDraftInput annulDraft = TicketTemplateCloner.BuildDraftForEdit(trRec, completeTransit: true);
                        annulDraft.Anulado = true;
                        annulDraft.Observacion2 = ChileanIdentifiers.TruncateByUtf8Bytes(reason, 50);
                        annulDraft.UsuarioOperadorId = fbUser;
                        await ApplyWmdbspcMutationTxAsync(conn, tx, annulDraft, ct).ConfigureAwait(false);
                    }
                }
                else
                {
                    await using FbCommand upd = CreateCommand(conn, tx, """
                        UPDATE DBPESAJES
                           SET ANULADO = @an,
                               NETO = CASE WHEN @an = '1' THEN 0 ELSE ABS(COALESCE(BRUTO, 0) - COALESCE(TARA, 0)) END,
                               ESTADOMOP = COALESCE(NULLIF(TRIM(ESTADOMOP), ''), '0'),
                               FECHAMOD = @fmod,
                               HORAMOD = @hmod,
                               USUAMOD = @us,
                               USUADEL = @udel,
                               OBSERVA2 = @obs2
                         WHERE FLPESAJE = @fl
                        """);
                    AddVarCharParam(upd, "@an", 1, annulled ? "1" : "0");
                    AddTimestampParam(upd, "@fmod", DateTime.Today);
                    AddVarCharParam(upd, "@hmod", 5, DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture));
                    AddSmallIntParam(upd, "@us", fbUser);
                    AddSmallIntParam(upd, "@udel", annulled ? fbUser : (short)0);
                    AddVarCharParam(upd, "@obs2", 50, reason);
                    AddIntParam(upd, "@fl", folioInt);
                    await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }

                targetTbl = "DBPESAJES";
            }

            FolioCounters counters = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            TicketPesajeRecord? updated = await GetTicketByFolioAsync(endpoint, folio, null, ct).ConfigureAwait(false);
            string verb = annulled ? "anulado" : "reactivado";
            return new TicketOperationResult(
                true,
                folio,
                counters.NextFolio,
                targetTbl,
                updated,
                $"Ticket Folio {folio} {verb} correctamente en {endpoint.DatabaseSummary} ({targetTbl}).",
                null,
                endpoint.DatabaseSummary);
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    public async Task<TicketOperationResult> DeleteTicketPermanentlyAsync(
        FirebirdEndpointConfig endpoint,
        long folio,
        bool adjustCounterIfLast,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            string targetTbl;
            if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
            {
                await using (FbCommand c1 = new("DELETE FROM PESAJES_ITEMS WHERE IDPSJ = @id", conn, tx))
                {
                    c1.Parameters.AddWithValue("@id", folio);
                    await c1.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                await using (FbCommand c2 = new("DELETE FROM PESAJES WHERE IDPSJ = @id", conn, tx))
                {
                    c2.Parameters.AddWithValue("@id", folio);
                    await c2.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                targetTbl = "PESAJES + PESAJES_ITEMS";

                if (adjustCounterIfLast)
                {
                    long maxRem = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(IDPSJ), 0) FROM PESAJES", ct).ConfigureAwait(false);
                    long curParam = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(IDPSJ, 0) FROM PARAMETROS", ct).ConfigureAwait(false);
                    if (curParam == folio && maxRem < folio)
                    {
                        await using FbCommand upd = new("UPDATE PARAMETROS SET IDPSJ = @val", conn, tx);
                        upd.Parameters.AddWithValue("@val", checked((int)maxRem));
                        await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                    }
                }
            }
            else
            {
                int folioInt = checked((int)folio);
                int rowsTr;
                int rowsPes;
                await using (FbCommand c1 = new("DELETE FROM DBTRANSITO WHERE FLPESAJE = @fl", conn, tx))
                {
                    c1.Parameters.AddWithValue("@fl", folioInt);
                    rowsTr = await c1.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                await using (FbCommand c2 = new("DELETE FROM DBPESAJES WHERE FLPESAJE = @fl", conn, tx))
                {
                    c2.Parameters.AddWithValue("@fl", folioInt);
                    rowsPes = await c2.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                targetTbl = rowsTr > 0 && rowsPes == 0 ? "DBTRANSITO" : "DBPESAJES";

                if (adjustCounterIfLast)
                {
                    long maxP = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(FLPESAJE), 0) FROM DBPESAJES", ct).ConfigureAwait(false);
                    long maxT = await ExecuteLongScalarAsync(conn, tx, "SELECT COALESCE(MAX(FLPESAJE), 0) FROM DBTRANSITO", ct).ConfigureAwait(false);
                    long maxRem = Math.Max(maxP, maxT);
                    long curFol = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(FLPESAJE, 0) FROM DBFOLIOS", ct).ConfigureAwait(false);
                    long desiredNext = Math.Max(1, maxRem + 1);
                    if (curFol == folio + 1 && desiredNext <= curFol)
                    {
                        await using FbCommand upd = new("UPDATE DBFOLIOS SET FLPESAJE = @fl", conn, tx);
                        upd.Parameters.AddWithValue("@fl", checked((int)desiredNext));
                        await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                    }
                }
            }

            FolioCounters countersAfter = await ReadRemoteFolioCountersAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            return new TicketOperationResult(
                true,
                folio,
                countersAfter.NextFolio,
                targetTbl,
                null,
                $"Folio {folio} eliminado permanentemente de {endpoint.DatabaseSummary} ({targetTbl}). Próximo folio libre: {countersAfter.NextFolio}.",
                null,
                endpoint.DatabaseSummary);
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    public async Task<CatalogClienteItem> UpsertClienteAsync(
        FirebirdEndpointConfig endpoint,
        CatalogClienteItem cliente,
        short operatorId,
        bool createOnly = false,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(cliente);

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            CatalogClienteItem saved = await UpsertClienteTxAsync(conn, tx, endpoint.SchemaKind, cliente, operatorId, createOnly, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return saved;
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    public async Task DeleteClienteAsync(
        FirebirdEndpointConfig endpoint,
        string rutRaw,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        string body = ChileanIdentifiers.ExtractRutBody(rutRaw);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new ArgumentException("Indique un RUT válido para eliminar.");
        }

        string formatted = ChileanIdentifiers.FormatRutWithDv(body);
        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin respuesta TCP en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
            {
                string rutThno = ChileanIdentifiers.TruncateByUtf8Bytes(formatted, 14);
                long refs = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES_ITEMS WHERE TRIM(RUT) = @r", "@r", rutThno, ct).ConfigureAwait(false);
                if (refs > 0)
                {
                    throw new InvalidOperationException($"No es posible eliminar al cliente {formatted} porque registra {refs} movimiento(s) de pesaje en Firebird.");
                }

                await using FbCommand del = new("DELETE FROM CLI_PROV WHERE TRIM(RUT) = @r", conn, tx);
                del.Parameters.AddWithValue("@r", rutThno);
                await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
            else
            {
                string rutBody = ChileanIdentifiers.TruncateByWin1252Bytes(body, 10);
                long refsP = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES WHERE CLIENTE = @r", "@r", rutBody, ct).ConfigureAwait(false);
                long refsT = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO WHERE CLIENTE = @r", "@r", rutBody, ct).ConfigureAwait(false);
                long totalRefs = refsP + refsT;
                if (totalRefs > 0)
                {
                    throw new InvalidOperationException($"No es posible eliminar al cliente {formatted} porque posee {totalRefs} ticket(s) asociados en Firebird ({refsP} en DBPESAJES, {refsT} en DBTRANSITO).");
                }

                await using FbCommand del = CreateCommand(conn, tx, "DELETE FROM DBCLIENTES WHERE RUT = @r");
                AddVarCharParam(del, "@r", 10, rutBody);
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

    public async Task UpsertQuickCatalogAsync(
        FirebirdEndpointConfig endpoint,
        CatalogClienteItem? cliente,
        CatalogProductoItem? producto,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        try
        {
            short fbUser = endpoint.SchemaKind == FirebirdSchemaKind.Wmdbspc
                ? await ResolveFirstWmdbspcUserIdTxAsync(conn, tx, ct).ConfigureAwait(false)
                : (short)0;

            if (cliente is not null && !string.IsNullOrWhiteSpace(cliente.RutSinDv))
            {
                await UpsertClienteTxAsync(conn, tx, endpoint.SchemaKind, cliente, fbUser, createOnly: false, ct).ConfigureAwait(false);
            }

            if (producto is not null && !string.IsNullOrWhiteSpace(producto.Codigo))
            {
                if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
                {
                    string cod = ChileanIdentifiers.TruncateByUtf8Bytes(producto.Codigo.Trim().ToUpperInvariant(), 14);
                    long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PRODUCTOS WHERE TRIM(CDGPRODUCTO) = @c", "@c", cod, ct).ConfigureAwait(false);
                    string sql = has == 0
                        ? "INSERT INTO PRODUCTOS(CDGPRODUCTO, GTIN14, PRODUCTO, UNIDAD) VALUES (@c, 'N', @p, @u)"
                        : "UPDATE PRODUCTOS SET PRODUCTO = @p, UNIDAD = @u WHERE TRIM(CDGPRODUCTO) = @c";
                    await using FbCommand cmd = new(sql, conn, tx);
                    cmd.Parameters.AddWithValue("@c", cod);
                    cmd.Parameters.AddWithValue("@p", ChileanIdentifiers.TruncateByUtf8Bytes(producto.Descripcion, 50));
                    cmd.Parameters.AddWithValue("@u", ChileanIdentifiers.TruncateByUtf8Bytes(producto.Unidad, 10));
                    await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                else
                {
                    string cod = ChileanIdentifiers.TruncateByWin1252Bytes(producto.Codigo.Trim().ToUpperInvariant(), 10);
                    long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPRODUCTOS WHERE PRODUCTO = @c", "@c", cod, ct).ConfigureAwait(false);
                    string sql = has == 0
                        ? "INSERT INTO DBPRODUCTOS(PRODUCTO, DESCRIP, USUAING, USUAMOD) VALUES (@c, @d, @us, 0)"
                        : "UPDATE DBPRODUCTOS SET DESCRIP = @d, USUAMOD = @us WHERE PRODUCTO = @c";
                    await using FbCommand cmd = CreateCommand(conn, tx, sql);
                    AddVarCharParam(cmd, "@c", 10, cod);
                    AddVarCharParam(cmd, "@d", 40, producto.Descripcion);
                    AddSmallIntParam(cmd, "@us", fbUser);
                    await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
            }

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* Best effort */ }
            throw;
        }
    }

    private static async Task<CatalogClienteItem> UpsertClienteTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        CatalogClienteItem cliente,
        short operatorId,
        bool createOnly,
        CancellationToken ct)
    {
        (bool valid, string body, string dv, string formatted, string errMsg) = ChileanIdentifiers.ValidateRut(cliente.RutSinDv, cliente.Digito);
        if (!valid)
        {
            throw new ArgumentException(errMsg);
        }

        string nombreRaw = cliente.Nombre.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(nombreRaw))
        {
            throw new ArgumentException("El Nombre o Razón Social del cliente es obligatorio.");
        }

        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            string rutThno = ChileanIdentifiers.TruncateByUtf8Bytes(formatted, 14);
            string nomThno = ChileanIdentifiers.TruncateByUtf8Bytes(nombreRaw, 50);
            long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM CLI_PROV WHERE TRIM(RUT) = @r", "@r", rutThno, ct).ConfigureAwait(false);
            if (createOnly && has > 0)
            {
                throw new InvalidOperationException($"Ya existe un cliente registrado en CLI_PROV con RUT {rutThno}.");
            }

            string sql = has == 0 ? "INSERT INTO CLI_PROV(RUT, NOMBRE) VALUES (@r, @n)" : "UPDATE CLI_PROV SET NOMBRE = @n WHERE TRIM(RUT) = @r";
            await using FbCommand cmd = new(sql, conn, tx);
            cmd.Parameters.AddWithValue("@r", rutThno);
            cmd.Parameters.AddWithValue("@n", nomThno);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

            return new CatalogClienteItem(body, dv, rutThno, nomThno, cliente.Direccion.Trim(), "Talcahuano");
        }

        short fbUser = operatorId > 0 ? operatorId : await ResolveFirstWmdbspcUserIdTxAsync(conn, tx, ct).ConfigureAwait(false);
        string rutBody = ChileanIdentifiers.TruncateByWin1252Bytes(body, 10);
        string dvShort = ChileanIdentifiers.TruncateByWin1252Bytes(dv, 1);
        string nom = ChileanIdentifiers.TruncateByWin1252Bytes(nombreRaw, 40);
        string dir = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Direccion.Trim().ToUpperInvariant(), 40);
        string gir = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Giro.Trim().ToUpperInvariant(), 30);
        string com = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Comuna.Trim().ToUpperInvariant(), 40);
        string ciu = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Ciudad.Trim().ToUpperInvariant(), 20);
        string tel = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Telefono.Trim(), 20);
        string fax = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Fax.Trim(), 20);
        string cas = ChileanIdentifiers.TruncateByWin1252Bytes(cliente.Casilla.Trim(), 20);

        long hasW = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBCLIENTES WHERE RUT = @r", "@r", rutBody, ct).ConfigureAwait(false);
        if (createOnly && hasW > 0)
        {
            throw new InvalidOperationException($"Ya existe un cliente registrado en DBCLIENTES con RUT {rutBody}-{dvShort}.");
        }

        string sqlW = hasW == 0
            ? """
              INSERT INTO DBCLIENTES(RUT, DIGITO, NOMBRE, DIRECCION, GIRO, COMUNA, CIUDAD, TELEFONO, FAX, CASILLA, USUAING, USUAMOD)
              VALUES (@r, @d, @n, @dir, @gir, @com, @ciu, @tel, @fax, @cas, @us, 0)
              """
            : """
              UPDATE DBCLIENTES
                 SET DIGITO = @d, NOMBRE = @n, DIRECCION = @dir, GIRO = @gir,
                     COMUNA = @com, CIUDAD = @ciu, TELEFONO = @tel, FAX = @fax, CASILLA = @cas, USUAMOD = @us
               WHERE RUT = @r
              """;
        await using FbCommand cmdW = CreateCommand(conn, tx, sqlW);
        AddVarCharParam(cmdW, "@r", 10, rutBody);
        AddVarCharParam(cmdW, "@d", 1, dvShort);
        AddVarCharParam(cmdW, "@n", 40, nom);
        AddVarCharParam(cmdW, "@dir", 40, dir);
        AddVarCharParam(cmdW, "@gir", 30, gir);
        AddVarCharParam(cmdW, "@com", 40, com);
        AddVarCharParam(cmdW, "@ciu", 20, ciu);
        AddVarCharParam(cmdW, "@tel", 20, tel);
        AddVarCharParam(cmdW, "@fax", 20, fax);
        AddVarCharParam(cmdW, "@cas", 20, cas);
        AddSmallIntParam(cmdW, "@us", fbUser);
        await cmdW.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        return new CatalogClienteItem(rutBody, dvShort, $"{rutBody}-{dvShort}", nom, dir, ciu, gir, com, tel, fax, cas, hasW == 0 ? fbUser : cliente.UsuaIng, hasW == 0 ? (short)0 : fbUser);
    }

    private static string ResolveTargetTableName(FirebirdSchemaKind schemaKind, TicketDraftInput draft)
    {
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            return "PESAJES + PESAJES_ITEMS";
        }

        if (draft.WriteMode == TicketWriteMode.CreateInTransit ||
            (draft.WriteMode == TicketWriteMode.UpdateExisting && draft.OriginalLocation == TicketStorageLocation.DbTransito))
        {
            return "DBTRANSITO";
        }

        return "DBPESAJES";
    }

    private static async Task<bool> VerifyRequiredTablesTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        List<DryRunCheckItem> checks,
        CancellationToken ct)
    {
        string[] req = schemaKind == FirebirdSchemaKind.Pwarehouse
            ? ["PESAJES", "PESAJES_ITEMS", "CLI_PROV", "PRODUCTOS", "PARAMETROS"]
            : ["DBPESAJES", "DBTRANSITO", "DBFOLIOS", "DBCLIENTES", "DBPRODUCTOS"];

        HashSet<string> existing = new(StringComparer.OrdinalIgnoreCase);
        await using (FbCommand cmd = new("SELECT TRIM(RDB$RELATION_NAME) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0", conn, tx))
        await using (FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await rd.ReadAsync(ct).ConfigureAwait(false))
            {
                if (!rd.IsDBNull(0)) existing.Add(rd.GetString(0).Trim());
            }
        }

        string[] missing = [.. req.Where(t => !existing.Contains(t))];
        checks.Add(new DryRunCheckItem(
            "Verificación de Tablas",
            string.Join(", ", req),
            missing.Length == 0,
            false,
            missing.Length == 0 ? $"Esquema completo ({req.Length}/{req.Length} tablas)." : $"Faltan tablas: {string.Join(", ", missing)}."));
        return missing.Length == 0;
    }

    private static async Task<bool> CheckFolioExistsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        long folio,
        CancellationToken ct)
    {
        if (folio <= 0) return false;
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            long a = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES WHERE IDPSJ = @fl", "@fl", folio, ct).ConfigureAwait(false);
            long b = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES_ITEMS WHERE IDPSJ = @fl", "@fl", folio, ct).ConfigureAwait(false);
            return a > 0 || b > 0;
        }

        int flInt = checked((int)folio);
        long c1 = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES WHERE FLPESAJE = @fl", "@fl", flInt, ct).ConfigureAwait(false);
        long c2 = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO WHERE FLPESAJE = @fl", "@fl", flInt, ct).ConfigureAwait(false);
        return c1 > 0 || c2 > 0;
    }

    private static async Task<bool> CheckClienteExistsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        string rutRaw,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rutRaw)) return true;
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            string r = ChileanIdentifiers.TruncateByUtf8Bytes(ChileanIdentifiers.FormatRutWithDv(rutRaw), 14);
            return await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM CLI_PROV WHERE TRIM(RUT) = @r", "@r", r, ct).ConfigureAwait(false) > 0;
        }

        string body = ChileanIdentifiers.TruncateByUtf8Bytes(ChileanIdentifiers.ExtractRutBody(rutRaw), 10);
        return await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBCLIENTES WHERE TRIM(RUT) = @r", "@r", body, ct).ConfigureAwait(false) > 0;
    }

    private static async Task<bool> CheckProductoExistsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        string codRaw,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(codRaw)) return false;
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            string c = ChileanIdentifiers.TruncateByUtf8Bytes(codRaw.Trim().ToUpperInvariant(), 14);
            return await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PRODUCTOS WHERE TRIM(CDGPRODUCTO) = @c", "@c", c, ct).ConfigureAwait(false) > 0;
        }

        string cw = ChileanIdentifiers.TruncateByUtf8Bytes(codRaw.Trim().ToUpperInvariant(), 10);
        return await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPRODUCTOS WHERE TRIM(PRODUCTO) = @c", "@c", cw, ct).ConfigureAwait(false) > 0;
    }

    private static async Task UpsertCatalogsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        TicketDraftInput draft,
        CancellationToken ct)
    {
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            string rutFmt = ChileanIdentifiers.TruncateByUtf8Bytes(ChileanIdentifiers.FormatRutWithDv(draft.RutCliente), 14);
            if (!string.IsNullOrWhiteSpace(rutFmt))
            {
                long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM CLI_PROV WHERE TRIM(RUT) = @r", "@r", rutFmt, ct).ConfigureAwait(false);
                if (has == 0)
                {
                    await using FbCommand ins = new("INSERT INTO CLI_PROV(RUT, NOMBRE) VALUES (@r, @n)", conn, tx);
                    ins.Parameters.AddWithValue("@r", rutFmt);
                    ins.Parameters.AddWithValue("@n", ChileanIdentifiers.TruncateByUtf8Bytes(string.IsNullOrWhiteSpace(draft.NombreCliente) ? rutFmt : draft.NombreCliente, 50));
                    await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
            }

            string cod = ChileanIdentifiers.TruncateByUtf8Bytes(draft.CodigoProducto.Trim().ToUpperInvariant(), 14);
            if (!string.IsNullOrWhiteSpace(cod))
            {
                long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PRODUCTOS WHERE TRIM(CDGPRODUCTO) = @c", "@c", cod, ct).ConfigureAwait(false);
                if (has == 0)
                {
                    await using FbCommand ins = new("INSERT INTO PRODUCTOS(CDGPRODUCTO, GTIN14, PRODUCTO, UNIDAD) VALUES (@c, 'N', @p, 'KG')", conn, tx);
                    ins.Parameters.AddWithValue("@c", cod);
                    ins.Parameters.AddWithValue("@p", ChileanIdentifiers.TruncateByUtf8Bytes(string.IsNullOrWhiteSpace(draft.NombreProducto) ? cod : draft.NombreProducto, 50));
                    await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
            }
            return;
        }

        short fbUser = draft.UsuarioOperadorId > 0 ? draft.UsuarioOperadorId : await ResolveFirstWmdbspcUserIdTxAsync(conn, tx, ct).ConfigureAwait(false);
        string body = ChileanIdentifiers.TruncateByWin1252Bytes(ChileanIdentifiers.ExtractRutBody(draft.RutCliente), 10);
        if (!string.IsNullOrWhiteSpace(body))
        {
            long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBCLIENTES WHERE RUT = @r", "@r", body, ct).ConfigureAwait(false);
            if (has == 0)
            {
                string dv = ChileanIdentifiers.ComputeRutDv(body);
                await using FbCommand ins = CreateCommand(conn, tx, """
                    INSERT INTO DBCLIENTES(RUT, DIGITO, NOMBRE, DIRECCION, GIRO, COMUNA, CIUDAD, TELEFONO, USUAING, USUAMOD)
                    VALUES (@r, @d, @n, '', '', '', '', '', @us, 0)
                    """);
                AddVarCharParam(ins, "@r", 10, body);
                AddVarCharParam(ins, "@d", 1, dv);
                AddVarCharParam(ins, "@n", 40, string.IsNullOrWhiteSpace(draft.NombreCliente) ? body : draft.NombreCliente);
                AddSmallIntParam(ins, "@us", fbUser);
                await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        string codW = ChileanIdentifiers.TruncateByWin1252Bytes(draft.CodigoProducto.Trim().ToUpperInvariant(), 10);
        if (!string.IsNullOrWhiteSpace(codW))
        {
            long has = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPRODUCTOS WHERE PRODUCTO = @c", "@c", codW, ct).ConfigureAwait(false);
            if (has == 0)
            {
                await using FbCommand ins = CreateCommand(conn, tx, "INSERT INTO DBPRODUCTOS(PRODUCTO, DESCRIP, USUAING, USUAMOD) VALUES (@c, @d, @us, 0)");
                AddVarCharParam(ins, "@c", 10, codW);
                AddVarCharParam(ins, "@d", 40, string.IsNullOrWhiteSpace(draft.NombreProducto) ? codW : draft.NombreProducto);
                AddSmallIntParam(ins, "@us", fbUser);
                await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        string transpCode = ChileanIdentifiers.TruncateByWin1252Bytes(draft.CodigoTransportista, 10);
        if (!string.IsNullOrWhiteSpace(transpCode))
        {
            long hasTr = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSP WHERE TRANSP = @t", "@t", transpCode, ct).ConfigureAwait(false);
            if (hasTr == 0 && !string.IsNullOrWhiteSpace(draft.NombreTransportista))
            {
                await using FbCommand insTr = CreateCommand(conn, tx, "INSERT INTO DBTRANSP(TRANSP, DIGITO, NOMBRE, DIRECCION, CIUDAD, TELEFONO, USUAING, USUAMOD) VALUES (@t, @d, @n, '', '', '', @us, 0)");
                AddVarCharParam(insTr, "@t", 10, transpCode);
                AddVarCharParam(insTr, "@d", 1, ChileanIdentifiers.ComputeRutDv(transpCode));
                AddVarCharParam(insTr, "@n", 35, draft.NombreTransportista);
                AddSmallIntParam(insTr, "@us", fbUser);
                await insTr.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        string choferCode = ChileanIdentifiers.TruncateByWin1252Bytes(draft.CodigoChofer, 12);
        if (!string.IsNullOrWhiteSpace(choferCode))
        {
            long hasCh = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBCHOFERES WHERE CHOFER = @c", "@c", choferCode, ct).ConfigureAwait(false);
            if (hasCh == 0 && !string.IsNullOrWhiteSpace(draft.NombreChofer))
            {
                await using FbCommand insCh = CreateCommand(conn, tx, "INSERT INTO DBCHOFERES(CHOFER, DIGITO, NOMBRE, USUAING, USUAMOD) VALUES (@c, @d, @n, @us, 0)");
                AddVarCharParam(insCh, "@c", 12, choferCode);
                AddVarCharParam(insCh, "@d", 1, ChileanIdentifiers.ComputeRutDv(choferCode));
                AddVarCharParam(insCh, "@n", 35, draft.NombreChofer);
                AddSmallIntParam(insCh, "@us", fbUser);
                await insCh.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }
    }

    private static async Task<string> ApplyDraftMutationTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        TicketDraftInput draft,
        CancellationToken ct)
    {
        return schemaKind == FirebirdSchemaKind.Pwarehouse
            ? await ApplyPwarehouseMutationTxAsync(conn, tx, draft, ct).ConfigureAwait(false)
            : await ApplyWmdbspcMutationTxAsync(conn, tx, draft, ct).ConfigureAwait(false);
    }

    private static async Task<string> ApplyWmdbspcMutationTxAsync(
        FbConnection conn,
        FbTransaction tx,
        TicketDraftInput draft,
        CancellationToken ct)
    {
        int folioInt = checked((int)draft.Folio);
        short fbUser = draft.UsuarioOperadorId > 0 ? draft.UsuarioOperadorId : await ResolveFirstWmdbspcUserIdTxAsync(conn, tx, ct).ConfigureAwait(false);
        string pat = ChileanIdentifiers.TruncateByWin1252Bytes(ChileanIdentifiers.NormalizePlate(draft.Patente), 8);
        string aco = ChileanIdentifiers.TruncateByWin1252Bytes(ChileanIdentifiers.NormalizePlate(draft.Acoplado), 8);
        string prod = ChileanIdentifiers.TruncateByWin1252Bytes(draft.CodigoProducto.Trim().ToUpperInvariant(), 10);
        string cli = ChileanIdentifiers.TruncateByWin1252Bytes(ChileanIdentifiers.ExtractRutBody(draft.RutCliente), 10);
        string origen = await ResolveLookupCodeTxAsync(conn, tx, "DBORIGEN", "ORIGEN", "DESCRIP", draft.CodigoOrigen, draft.DescripcionOrigen, 10, ct).ConfigureAwait(false);
        string destino = await ResolveLookupCodeTxAsync(conn, tx, "DBDESTINOS", "DESTINO", "DESCRIP", draft.CodigoDestino, draft.DescripcionDestino, 10, ct).ConfigureAwait(false);
        string transp = ChileanIdentifiers.TruncateByWin1252Bytes(draft.CodigoTransportista, 10);
        string chofer = ChileanIdentifiers.TruncateByWin1252Bytes(draft.CodigoChofer, 12);
        string guia = ChileanIdentifiers.TruncateByWin1252Bytes(draft.GuiaDespacho, 50);
        int netoinf = Math.Max(0, draft.NetoInformadoKg);
        string obs1 = ChileanIdentifiers.TruncateByWin1252Bytes(
            ChileanIdentifiers.BuildObservacionWithFardos(draft.Observacion1, draft.GuiaDespacho, draft.CantidadFardos),
            50);
        string obs2 = ChileanIdentifiers.TruncateByWin1252Bytes(draft.Observacion2, 50);
        short tp = checked((short)Math.Clamp(draft.TipoPesajeCodigo, 1, 9));
        DateTime fIng = draft.FechaIngreso.ToDateTime(TimeOnly.MinValue);
        string hIng = draft.HoraIngreso.ToString("HH:mm", CultureInfo.InvariantCulture);
        DateTime fSal = draft.FechaSalida.ToDateTime(TimeOnly.MinValue);
        string hSal = draft.HoraSalida.ToString("HH:mm", CultureInfo.InvariantCulture);
        DateTime fMod = DateTime.Today;
        string hMod = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);

        bool writeToTransito = draft.WriteMode == TicketWriteMode.CreateInTransit ||
                               (draft.WriteMode == TicketWriteMode.UpdateExisting && draft.OriginalLocation == TicketStorageLocation.DbTransito);

        if (writeToTransito)
        {
            long existsTr = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO WHERE FLPESAJE = @fl", "@fl", folioInt, ct).ConfigureAwait(false);
            string sqlTr = existsTr == 0
                ? """
                  INSERT INTO DBTRANSITO(
                      FLPESAJE, PATENTE, ACOPLADO, PRODUCTO, CLIENTE, ORIGEN, DESTINO, GDESPACHO,
                      NETOINF, FECHAING, HORAING, BRUTO, TARA, TMOP, LARGO, MAXBRUTO,
                      CHOFER, OBSERVA1, TRANSP, TPESAJE, SAVEDTOSERVER, USUAING, TRASPASO)
                  VALUES(
                      @fl, @pat, @aco, @prod, @cli, @ori, @des, @guia,
                      @netoinf, @fing, @hing, @bruto, @tara, 0, 0, 0,
                      @chofer, @obs1, @transp, @tp, NULL, @us, NULL)
                  """
                : """
                  UPDATE DBTRANSITO
                     SET PATENTE = @pat, ACOPLADO = @aco, PRODUCTO = @prod, CLIENTE = @cli,
                         ORIGEN = @ori, DESTINO = @des, GDESPACHO = @guia, NETOINF = @netoinf,
                         FECHAING = @fing, HORAING = @hing, BRUTO = @bruto, TARA = @tara,
                         CHOFER = @chofer, OBSERVA1 = @obs1, TRANSP = @transp, TPESAJE = @tp, USUAING = @us
                   WHERE FLPESAJE = @fl
                  """;

            await using FbCommand cmdT = CreateCommand(conn, tx, sqlTr);
            AddIntParam(cmdT, "@fl", folioInt);
            AddVarCharParam(cmdT, "@pat", 8, pat);
            AddVarCharParam(cmdT, "@aco", 8, aco);
            AddVarCharParam(cmdT, "@prod", 10, prod);
            AddVarCharParam(cmdT, "@cli", 10, cli);
            AddVarCharParam(cmdT, "@ori", 10, origen);
            AddVarCharParam(cmdT, "@des", 10, destino);
            AddVarCharParam(cmdT, "@guia", 50, guia);
            AddIntParam(cmdT, "@netoinf", netoinf);
            AddTimestampParam(cmdT, "@fing", fIng);
            AddVarCharParam(cmdT, "@hing", 5, hIng);
            AddIntParam(cmdT, "@bruto", draft.PesoBrutoKg);
            AddIntParam(cmdT, "@tara", draft.PesoTaraKg);
            AddVarCharParam(cmdT, "@chofer", 12, chofer);
            AddVarCharParam(cmdT, "@obs1", 50, obs1);
            AddVarCharParam(cmdT, "@transp", 10, transp);
            AddSmallIntParam(cmdT, "@tp", tp);
            AddSmallIntParam(cmdT, "@us", fbUser);
            await cmdT.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return "DBTRANSITO";
        }

        short usuaIng = fbUser;
        if (draft.WriteMode == TicketWriteMode.CompleteTransitToPesajes ||
            (draft.WriteMode == TicketWriteMode.UpdateExisting && draft.OriginalLocation == TicketStorageLocation.DbPesajes))
        {
            short? existingTrUser = await ExecuteNullableSmallIntWithParamAsync(conn, tx, "SELECT FIRST 1 USUAING FROM DBTRANSITO WHERE FLPESAJE = @fl", "@fl", folioInt, ct).ConfigureAwait(false);
            if (existingTrUser is > 0)
            {
                usuaIng = existingTrUser.Value;
            }

            await using FbCommand delTr = CreateCommand(conn, tx, "DELETE FROM DBTRANSITO WHERE FLPESAJE = @fl");
            AddIntParam(delTr, "@fl", folioInt);
            await delTr.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        int finalNeto = draft.Anulado
            ? 0
            : (draft.PesoNetoKg > 0 ? draft.PesoNetoKg : Math.Abs(draft.PesoBrutoKg - draft.PesoTaraKg));
        string anuladoFlag = draft.Anulado ? "1" : "0";
        short usuaDel = draft.Anulado ? fbUser : (short)0;
        long existsPes = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM DBPESAJES WHERE FLPESAJE = @fl", "@fl", folioInt, ct).ConfigureAwait(false);

        if (existsPes == 0)
        {
            const string sqlInsPes = """
                INSERT INTO DBPESAJES(
                    FLPESAJE, PATENTE, ACOPLADO, FLPESAJEMOP, PRODUCTO, CLIENTE, ORIGEN, DESTINO, GDESPACHO, NETOINF,
                    FECHAING, HORAING, FECHASAL, HORASAL, FECHAMOD, HORAMOD,
                    BRUTO, TARA, NETO, TMOP, LARGO, MAXBRUTO, ESTADOMOP,
                    CHOFER, TRASPASO, OBSERVA1, OBSERVA2, TRANSP, TARAREG, TPESAJE, SAVEDTOSERVER,
                    USUAING, USUASAL, USUAMOD, USUADEL, ANULADO)
                VALUES(
                    @fl, @pat, @aco, 0, @prod, @cli, @ori, @des, @guia, @netoinf,
                    @fing, @hing, @fsal, @hsal, NULL, NULL,
                    @bruto, @tara, @neto, 0, 0, 0, '0',
                    @chofer, NULL, @obs1, @obs2, @transp, NULL, @tp, NULL,
                    @uing, @usal, 0, @udel, @anul)
                """;
            await using FbCommand cmdIns = CreateCommand(conn, tx, sqlInsPes);
            AddIntParam(cmdIns, "@fl", folioInt);
            AddVarCharParam(cmdIns, "@pat", 8, pat);
            AddVarCharParam(cmdIns, "@aco", 8, aco);
            AddVarCharParam(cmdIns, "@prod", 10, prod);
            AddVarCharParam(cmdIns, "@cli", 10, cli);
            AddVarCharParam(cmdIns, "@ori", 10, origen);
            AddVarCharParam(cmdIns, "@des", 10, destino);
            AddVarCharParam(cmdIns, "@guia", 50, guia);
            AddIntParam(cmdIns, "@netoinf", netoinf);
            AddTimestampParam(cmdIns, "@fing", fIng);
            AddVarCharParam(cmdIns, "@hing", 5, hIng);
            AddTimestampParam(cmdIns, "@fsal", fSal);
            AddVarCharParam(cmdIns, "@hsal", 5, hSal);
            AddIntParam(cmdIns, "@bruto", draft.PesoBrutoKg);
            AddIntParam(cmdIns, "@tara", draft.PesoTaraKg);
            AddIntParam(cmdIns, "@neto", finalNeto);
            AddVarCharParam(cmdIns, "@chofer", 12, chofer);
            AddVarCharParam(cmdIns, "@obs1", 50, obs1);
            AddVarCharParam(cmdIns, "@obs2", 50, obs2);
            AddVarCharParam(cmdIns, "@transp", 10, transp);
            AddSmallIntParam(cmdIns, "@tp", tp);
            AddSmallIntParam(cmdIns, "@uing", usuaIng);
            AddSmallIntParam(cmdIns, "@usal", fbUser);
            AddSmallIntParam(cmdIns, "@udel", usuaDel);
            AddVarCharParam(cmdIns, "@anul", 1, anuladoFlag);
            await cmdIns.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        else
        {
            const string sqlUpdPes = """
                UPDATE DBPESAJES
                   SET PATENTE = @pat, ACOPLADO = @aco, PRODUCTO = @prod, CLIENTE = @cli,
                       ORIGEN = @ori, DESTINO = @des, GDESPACHO = @guia, NETOINF = @netoinf,
                       FECHAING = @fing, HORAING = @hing, FECHASAL = @fsal, HORASAL = @hsal,
                       FECHAMOD = @fmod, HORAMOD = @hmod,
                       BRUTO = @bruto, TARA = @tara, NETO = @neto,
                       ESTADOMOP = COALESCE(NULLIF(TRIM(ESTADOMOP), ''), '0'),
                       CHOFER = @chofer, OBSERVA1 = @obs1, OBSERVA2 = @obs2, TRANSP = @transp,
                       TPESAJE = @tp,
                       USUASAL = CASE WHEN COALESCE(USUASAL, 0) > 0 THEN USUASAL ELSE @usal END,
                       USUAMOD = @umod,
                       USUADEL = @udel,
                       ANULADO = @anul
                 WHERE FLPESAJE = @fl
                """;
            await using FbCommand cmdUpd = CreateCommand(conn, tx, sqlUpdPes);
            AddVarCharParam(cmdUpd, "@pat", 8, pat);
            AddVarCharParam(cmdUpd, "@aco", 8, aco);
            AddVarCharParam(cmdUpd, "@prod", 10, prod);
            AddVarCharParam(cmdUpd, "@cli", 10, cli);
            AddVarCharParam(cmdUpd, "@ori", 10, origen);
            AddVarCharParam(cmdUpd, "@des", 10, destino);
            AddVarCharParam(cmdUpd, "@guia", 50, guia);
            AddIntParam(cmdUpd, "@netoinf", netoinf);
            AddTimestampParam(cmdUpd, "@fing", fIng);
            AddVarCharParam(cmdUpd, "@hing", 5, hIng);
            AddTimestampParam(cmdUpd, "@fsal", fSal);
            AddVarCharParam(cmdUpd, "@hsal", 5, hSal);
            AddTimestampParam(cmdUpd, "@fmod", fMod);
            AddVarCharParam(cmdUpd, "@hmod", 5, hMod);
            AddIntParam(cmdUpd, "@bruto", draft.PesoBrutoKg);
            AddIntParam(cmdUpd, "@tara", draft.PesoTaraKg);
            AddIntParam(cmdUpd, "@neto", finalNeto);
            AddVarCharParam(cmdUpd, "@chofer", 12, chofer);
            AddVarCharParam(cmdUpd, "@obs1", 50, obs1);
            AddVarCharParam(cmdUpd, "@obs2", 50, obs2);
            AddVarCharParam(cmdUpd, "@transp", 10, transp);
            AddSmallIntParam(cmdUpd, "@tp", tp);
            AddSmallIntParam(cmdUpd, "@usal", fbUser);
            AddSmallIntParam(cmdUpd, "@umod", fbUser);
            AddSmallIntParam(cmdUpd, "@udel", usuaDel);
            AddVarCharParam(cmdUpd, "@anul", 1, anuladoFlag);
            AddIntParam(cmdUpd, "@fl", folioInt);
            await cmdUpd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        return "DBPESAJES";
    }

    private static async Task<string> ApplyPwarehouseMutationTxAsync(
        FbConnection conn,
        FbTransaction tx,
        TicketDraftInput draft,
        CancellationToken ct)
    {
        long idpsj = draft.Folio;
        short estHead = (short)(draft.Anulado ? 9 : draft.WriteMode == TicketWriteMode.CreateInTransit ? 0 : 1);
        string estItem = draft.Anulado ? "A" : "";
        string pat = ChileanIdentifiers.TruncateByUtf8Bytes(ChileanIdentifiers.FormatPlateDisplay(draft.Patente), 7);
        string tipo = draft.TipoPesajeCodigo == 2 ? "D" : "R";
        string usr = ChileanIdentifiers.TruncateByUtf8Bytes(string.IsNullOrWhiteSpace(draft.OperadorNombre) ? "OP" : draft.OperadorNombre, 6);
        string cond = ChileanIdentifiers.TruncateByUtf8Bytes(string.IsNullOrWhiteSpace(draft.NombreChofer) ? draft.CodigoChofer : draft.NombreChofer, 50);
        DateTime dtOut = draft.FechaSalida.ToDateTime(draft.HoraSalida);
        DateTime dtIn = draft.FechaIngreso.ToDateTime(draft.HoraIngreso);
        string rutFmt = ChileanIdentifiers.TruncateByUtf8Bytes(ChileanIdentifiers.FormatRutWithDv(draft.RutCliente), 14);
        string codProd = ChileanIdentifiers.TruncateByUtf8Bytes(draft.CodigoProducto.Trim().ToUpperInvariant(), 14);
        string guia = ChileanIdentifiers.TruncateByUtf8Bytes(draft.GuiaDespacho, 10);
        int finalNeto = draft.PesoNetoKg > 0 ? draft.PesoNetoKg : Math.Abs(draft.PesoBrutoKg - draft.PesoTaraKg);
        string obsCombined = ChileanIdentifiers.BuildObservacionWithFardos(draft.Observacion1, draft.GuiaDespacho, draft.CantidadFardos);

        long hasHead = await ExecuteLongScalarWithParamAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES WHERE IDPSJ = @id", "@id", idpsj, ct).ConfigureAwait(false);
        string sqlHead = hasHead == 0
            ? "INSERT INTO PESAJES(IDPSJ, TOTALNETO, TIPO, USR, PATENTE, CONDUCTOR, ESTADO, FECHA, ENCARGADOPESAJE) VALUES(@id, @net, @tp, @usr, @pat, @cond, @est, @fch, @enc)"
            : "UPDATE PESAJES SET TOTALNETO = @net, TIPO = @tp, USR = @usr, PATENTE = @pat, CONDUCTOR = @cond, ESTADO = @est, FECHA = @fch WHERE IDPSJ = @id";

        await using (FbCommand cmdH = new(sqlHead, conn, tx))
        {
            cmdH.Parameters.AddWithValue("@id", idpsj);
            cmdH.Parameters.AddWithValue("@net", (decimal)finalNeto);
            cmdH.Parameters.AddWithValue("@tp", tipo);
            cmdH.Parameters.AddWithValue("@usr", usr);
            cmdH.Parameters.AddWithValue("@pat", pat);
            cmdH.Parameters.AddWithValue("@cond", cond);
            cmdH.Parameters.AddWithValue("@est", estHead);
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
        cmdI.Parameters.AddWithValue("@br", (decimal)draft.PesoBrutoKg);
        cmdI.Parameters.Add("@obs", FbDbType.Binary).Value = Encoding.GetEncoding(1252).GetBytes(obsCombined);
        cmdI.Parameters.AddWithValue("@est", estItem);
        await cmdI.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return "PESAJES + PESAJES_ITEMS";
    }

    private static async Task<long> ApplyOrProjectCounterTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        TicketDraftInput draft,
        bool simulateOnly,
        CancellationToken ct)
    {
        bool isCreate = draft.WriteMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit;
        if (!isCreate || !draft.AdvanceFolioCounterOnCreate)
        {
            FolioCounters current = await ReadRemoteFolioCountersAsync(conn, tx, schemaKind, ct).ConfigureAwait(false);
            return current.NextFolio;
        }

        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            long cur = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(IDPSJ, 0) FROM PARAMETROS", ct).ConfigureAwait(false);
            if (!simulateOnly && cur < draft.Folio)
            {
                await using FbCommand u = new("UPDATE PARAMETROS SET IDPSJ = @fl WHERE COALESCE(IDPSJ, 0) < @fl", conn, tx);
                u.Parameters.AddWithValue("@fl", checked((int)draft.Folio));
                await u.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            return Math.Max(cur, draft.Folio) + 1;
        }

        long nextRequired = draft.Folio + 1;
        int nextInt = checked((int)nextRequired);
        long rows = await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM DBFOLIOS", ct).ConfigureAwait(false);
        if (rows == 0)
        {
            if (!simulateOnly)
            {
                await using FbCommand ins = new("INSERT INTO DBFOLIOS(FLPESAJE, FLPESAJEMOP, FLUSUARIO) VALUES (@fl, 1, 1)", conn, tx);
                ins.Parameters.AddWithValue("@fl", nextInt);
                await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            return nextRequired;
        }

        long curFol = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(FLPESAJE, 0) FROM DBFOLIOS", ct).ConfigureAwait(false);
        if (!simulateOnly && curFol < nextRequired)
        {
            await using FbCommand upd = new("UPDATE DBFOLIOS SET FLPESAJE = @fl WHERE COALESCE(FLPESAJE, 0) < @fl", conn, tx);
            upd.Parameters.AddWithValue("@fl", nextInt);
            await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        return Math.Max(curFol, nextRequired);
    }

    private static async Task<short> ResolveFirstWmdbspcUserIdTxAsync(FbConnection conn, FbTransaction tx, CancellationToken ct)
    {
        long id = await ExecuteNullableFirstLongAsync(conn, tx, "SELECT FIRST 1 COALESCE(USUARIO, 0) FROM DBUSUARIOS WHERE COALESCE(ACTIVO, '1') = '1' ORDER BY USUARIO", ct).ConfigureAwait(false);
        return checked((short)Math.Max(0, id));
    }

    private static async Task<string> ResolveLookupCodeTxAsync(
        FbConnection conn,
        FbTransaction tx,
        string tableName,
        string keyCol,
        string descCol,
        string rawCode,
        string rawDesc,
        int maxBytes,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(rawCode))
        {
            return ChileanIdentifiers.TruncateByWin1252Bytes(rawCode.Trim(), maxBytes);
        }

        if (string.IsNullOrWhiteSpace(rawDesc))
        {
            return string.Empty;
        }

        string sql = $"SELECT FIRST 1 TRIM({keyCol}) FROM {tableName} WHERE UPPER(TRIM({descCol})) = @v";
        await using FbCommand cmd = CreateCommand(conn, tx, sql);
        AddVarCharParam(cmd, "@v", 60, rawDesc.Trim().ToUpperInvariant());
        object? res = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return res is not null and not DBNull
            ? ChileanIdentifiers.TruncateByWin1252Bytes(res.ToString(), maxBytes)
            : ChileanIdentifiers.TruncateByWin1252Bytes(rawDesc, maxBytes);
    }
}
