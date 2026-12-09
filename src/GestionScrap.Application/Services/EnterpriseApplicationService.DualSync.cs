using System.Globalization;
using GestionScrap.Application.DTOs;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;

namespace GestionScrap.Application.Services;

public sealed partial class EnterpriseApplicationService
{
    private FirebirdPlantaEndpoint? ResolveEndpoint(Planta planta) =>
        _settings?.FirebirdEndpoints.FirstOrDefault(e => e.Planta == planta);

    public async Task<long> ResolveNextSynchronizedFolioAsync(Planta planta, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);
        long sqliteNext = await _repo.GetNextFolioAsync(planta, ct).ConfigureAwait(false);
        FirebirdPlantaEndpoint? endpoint = ResolveEndpoint(planta);
        if (_firebirdSync is null || endpoint is null)
        {
            return sqliteNext;
        }

        FirebirdFolioSnapshot fbSnap = await _firebirdSync.GetRemoteFolioSnapshotAsync(endpoint, ct).ConfigureAwait(false);
        return fbSnap.Reachable
            ? Math.Max(sqliteNext, fbSnap.NextRecommendedFolio)
            : sqliteNext;
    }

    public async Task<PesajePreCreatePreviewDto> PreviewPesajeWithDualProbeAsync(
        PesajeRegistroRequestDto req,
        FirebirdWriteOperation operation,
        long? existingPesajeId = null,
        int? segundaMedicionKg = null,
        DateOnly? fechaSalida = null,
        TimeOnly? horaSalida = null,
        string? observacion2Paso = null,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.GestionarPesajesOperaciones);
        if (operation is FirebirdWriteOperation.UpdateExisting || req.AjusteManualAutorizado || req.AutorizacionExcepcionTolerancia)
        {
            _auth.EnsurePermission(PermisoSistema.AutorizarAnularPesajesInventario);
        }

        List<FirebirdPreflightCheckItem> checks = [];
        Planta planta = req.Planta;
        long sqliteNext = await _repo.GetNextFolioAsync(planta, ct).ConfigureAwait(false);
        long sqliteMax = Math.Max(0, sqliteNext - 1);

        FirebirdPlantaEndpoint? endpoint = ResolveEndpoint(planta);
        bool fbConfigured = _firebirdSync is not null && endpoint is not null;
        FirebirdFolioSnapshot? fbSnap = fbConfigured && req.SincronizarConFirebird
            ? await _firebirdSync!.GetRemoteFolioSnapshotAsync(endpoint!, ct).ConfigureAwait(false)
            : null;
        long fbMax = fbSnap is { Reachable: true } ? Math.Max(fbSnap.MaxPesajeFolio, fbSnap.MaxTransitoFolio) : 0;
        long fbNext = fbSnap is { Reachable: true } ? fbSnap.NextRecommendedFolio : 0;

        Pesaje? existing = existingPesajeId.HasValue
            ? await _repo.GetPesajeByIdAsync(existingPesajeId.Value, ct).ConfigureAwait(false)
            : null;

        long targetFolio = operation switch
        {
            FirebirdWriteOperation.CompletePendingTwoStep or FirebirdWriteOperation.UpdateExisting or FirebirdWriteOperation.AnnulExisting
                when existing is not null => existing.Folio,
            _ => req.Folio > 0
                ? req.Folio
                : Math.Max(sqliteNext, fbSnap is { Reachable: true } ? fbSnap.NextRecommendedFolio : sqliteNext)
        };

        (Pesaje proposed, Cliente? ent, Producto? mat, InventoryImpactResult impact, WeightDiscrepancyResult? disc, string tolResumen) =
            await PrepareCandidatePesajeForPreviewOrCommitAsync(
                req, operation, existing, targetFolio, segundaMedicionKg, fechaSalida, horaSalida, observacion2Paso, ct).ConfigureAwait(false);

        checks.Add(new FirebirdPreflightCheckItem(
            "Reglas de Negocio y Pesos",
            "WeighingRules + Tolerancia",
            true,
            disc is { RequiereAutorizacion: true } && !req.AutorizacionExcepcionTolerancia,
            $"Bruto {proposed.PesoBruto:N0} · Tara {proposed.PesoTara:N0} · Neto {proposed.PesoNeto:N0} {proposed.UnidadMedida} · {tolResumen}"));

        bool sqliteFolioFree = operation is not (FirebirdWriteOperation.CreateCompleted or FirebirdWriteOperation.CreatePendingTwoStep)
            || await _repo.IsFolioAvailableAsync(planta, targetFolio, existingPesajeId, ct).ConfigureAwait(false);

        checks.Add(new FirebirdPreflightCheckItem(
            "Sincronización Folio SQLite",
            $"SQLite ({planta.ToShortTitle()})",
            sqliteFolioFree,
            false,
            sqliteFolioFree
                ? $"Actual MAX={sqliteMax}, Siguiente={sqliteNext}, Asignado={targetFolio} (Post={targetFolio + 1})."
                : $"COLISIÓN: El Folio {targetFolio} ya existe en SQLite ({planta.ToShortTitle()})."));

        bool sqliteDryOk = false;
        try
        {
            bool reverseExisting = operation == FirebirdWriteOperation.UpdateExisting
                && (!impact.AfectaInventario || impact.CantidadFirmadaKg == 0);
            TipoMovimientoInventario? postTipo = impact.AfectaInventario && proposed.Estado == EstadoPesaje.Confirmado
                ? impact.TipoMovimiento
                : null;
            long postKg = postTipo.HasValue ? impact.CantidadFirmadaKg : 0;

            await _repo.DryRunPesajeWithInventoryRollbackAsync(
                proposed,
                Actor,
                "DRY_RUN_PREVIEW",
                proposed.MotivoAjusteOAnulacion,
                reverseExisting,
                postTipo,
                postKg,
                ct).ConfigureAwait(false);
            sqliteDryOk = true;
            checks.Add(new FirebirdPreflightCheckItem(
                "Prueba SQLite (INSERT/UPDATE + ROLLBACK)",
                "SQLite WAL + Libro Mayor",
                true,
                false,
                $"Transacción SQLite + inventario ({FormatImpactText(impact, proposed.Estado)}) probada y revertida limpiamente."));
        }
        catch (Exception ex)
        {
            checks.Add(new FirebirdPreflightCheckItem(
                "Prueba SQLite (INSERT/UPDATE + ROLLBACK)",
                "SQLite WAL",
                false,
                false,
                $"Error en prueba SQLite: {ex.Message}"));
        }

        FirebirdDryRunResult? fbDry = null;
        if (fbConfigured && req.SincronizarConFirebird)
        {
            fbDry = await _firebirdSync!.DryRunPesajeSyncAsync(endpoint!, proposed, ent, mat, operation, Actor, ct).ConfigureAwait(false);
            checks.AddRange(fbDry.Checks);
        }
        else if (!fbConfigured)
        {
            checks.Add(new FirebirdPreflightCheckItem(
                "Sincronización Firebird",
                "Sin endpoint configurado",
                true,
                true,
                "Entorno sin endpoint Firebird configurado; se guardará en SQLite."));
        }
        else
        {
            checks.Add(new FirebirdPreflightCheckItem(
                "Sincronización Firebird",
                $"{endpoint!.ServidorIp}:{endpoint.Puerto}",
                true,
                true,
                "Sincronización Firebird desactivada manualmente por el usuario para este registro (solo SQLite)."));
        }

        TicketDisplayOptions activeOpts = GetTicketDisplayOptions();
        TicketPesajePdfModel ticketModel = _scrapApp is not null
            ? await _scrapApp.BuildTicketPdfModelAsync(proposed, activeOpts, ct).ConfigureAwait(false)
            : BuildFallbackTicketModel(proposed, ent, mat, activeOpts);

        bool collision = !sqliteFolioFree || (fbDry?.FolioCollisionInFirebird ?? false);
        bool fbConnected = fbDry?.FirebirdReachable ?? false;
        bool fbDryOk = fbDry?.Success ?? false;
        bool readyDual = sqliteDryOk && sqliteFolioFree && (!fbConfigured || !req.SincronizarConFirebird || fbDryOk);

        string targetTable = operation == FirebirdWriteOperation.CreatePendingTwoStep && planta != Planta.Talcahuano
            ? "DBTRANSITO"
            : planta == Planta.Talcahuano ? "PESAJES + PESAJES_ITEMS" : "DBPESAJES";

        string fbResumen = fbConfigured
            ? $"{endpoint!.ServidorIp}:{endpoint.Puerto} · {Firebird.FirebirdNormalizeDisplay(endpoint.RutaArchivo)}"
            : "No configurado (Solo SQLite)";

        string summaryMsg = readyDual
            ? (req.SincronizarConFirebird && fbConfigured
                ? $"Prueba exitosa en SQLite y Firebird. Listo para grabar Folio {targetFolio} en ambas bases (Post: {targetFolio + 1})."
                : $"Prueba SQLite exitosa. Listo para grabar Folio {targetFolio} en SQLite.")
            : $"Revisar advertencias/errores antes de confirmar (SQLite OK={sqliteDryOk}, Firebird OK={fbDryOk}).";

        return new PesajePreCreatePreviewDto(
            proposed,
            ticketModel,
            sqliteMax,
            sqliteNext,
            fbMax,
            fbNext,
            targetFolio,
            targetFolio + 1,
            collision,
            sqliteDryOk,
            fbConfigured,
            fbConnected,
            fbDryOk,
            readyDual,
            fbResumen,
            targetTable,
            FormatImpactText(impact, proposed.Estado),
            tolResumen,
            checks,
            summaryMsg);
    }

    public async Task<PesajeDualSyncResultDto> RegistrarPesajeCompletoWithSyncAsync(
        PesajeRegistroRequestDto req,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.GestionarPesajesOperaciones);
        if (req.Id > 0)
        {
            throw new ArgumentException("Para editar un pesaje ya registrado utilice ModificarPesajeAutorizadoAsync.");
        }

        if (req.AjusteManualAutorizado || req.AutorizacionExcepcionTolerancia)
        {
            _auth.EnsurePermission(PermisoSistema.AutorizarAnularPesajesInventario);
        }

        await DualSyncLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            (Producto mat, Vehiculo veh, Cliente? ent, TipoPesajeConfig? cfg, string grupoMat) =
                await ValidateAndResolveWeighingReferencesAsync(req, ct).ConfigureAwait(false);

            WeighingCalculationResult calc = WeighingRules.ValidateAndCalculateSingleStep(
                req.PesoBruto,
                req.PesoTara,
                req.PesoNetoManual,
                req.AjusteManualAutorizado,
                req.MotivoAjuste,
                req.UnidadMedida,
                mat.UnidadMedida);

            int? pesoEsperado = req.PesoEsperadoKg;
            if (!pesoEsperado.HasValue && req.OperacionId.HasValue)
            {
                OperacionComercial? op = await _repo.GetOperacionByIdAsync(req.OperacionId.Value, ct).ConfigureAwait(false);
                if (op is not null && op.CantidadEsperadaKg > 0 && op.CantidadEsperadaKg <= int.MaxValue)
                {
                    pesoEsperado = (int)op.CantidadEsperadaKg;
                }
            }

            WeightDiscrepancyResult disc = WeighingRules.EvaluateWeightDiscrepancy(calc.PesoNeto, pesoEsperado, mat.ToleranciaDiferenciaPct);
            EstadoPesaje estado = disc.RequiereAutorizacion && !req.AutorizacionExcepcionTolerancia
                ? EstadoPesaje.PendienteAutorizacion
                : EstadoPesaje.Confirmado;

            TipoPesaje tipo = cfg?.TipoBase ?? req.TipoPesaje;
            string motivoFinal = disc.RequiereAutorizacion && !req.AutorizacionExcepcionTolerancia
                ? disc.Resumen
                : req.MotivoAjuste.Trim();

            long assignedFolio = await AllocateSynchronizedFolioLockedAsync(req.Planta, req.Folio, ct).ConfigureAwait(false);
            string assignedFolioCode = string.IsNullOrWhiteSpace(req.FolioCodigo)
                ? assignedFolio.ToString(CultureInfo.InvariantCulture)
                : req.FolioCodigo.Trim();

            Pesaje entity = BuildPesajeEntity(
                req,
                tipo,
                mat,
                veh,
                ent,
                cfg,
                grupoMat,
                calc.PesoBruto,
                calc.PesoTara,
                calc.PesoNeto,
                calc.UnidadMedida,
                estado,
                primeraKg: calc.PesoBruto,
                primeraUtc: DateTime.UtcNow,
                segundaKg: calc.PesoTara,
                segundaUtc: DateTime.UtcNow,
                pesoEsperado: pesoEsperado,
                ajusteManual: calc.UsoAjusteManualAutorizado,
                motivo: motivoFinal,
                existingFolio: assignedFolio,
                existingFolioCodigo: assignedFolioCode);

            InventoryImpactResult impact = estado == EstadoPesaje.Confirmado
                ? WeighingRules.ResolveInventoryImpact(tipo, cfg, calc.PesoNeto)
                : new InventoryImpactResult(false, TipoMovimientoInventario.Entrada, 0);

            FirebirdPesajeSyncResult? fbResult = null;
            (Pesaje saved, _) = await _repo.SavePesajeWithInventoryAtomicAsync(
                entity,
                Actor,
                "PESAJE_CREAR_COMPLETO",
                motivoFinal,
                reverseExistingInventory: false,
                postTipo: impact.AfectaInventario ? impact.TipoMovimiento : null,
                postCantidadFirmadaKg: impact.AfectaInventario ? impact.CantidadFirmadaKg : 0,
                beforeCommitAsync: async (savedSqlite, token) =>
                {
                    fbResult = await TrySyncToFirebirdBeforeCommitAsync(
                        savedSqlite,
                        ent,
                        mat,
                        FirebirdWriteOperation.CreateCompleted,
                        requireSync: req.SincronizarConFirebird,
                        token).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false);

            long nextSqlite = await _repo.GetNextFolioAsync(saved.Planta, ct).ConfigureAwait(false);
            long nextFb = fbResult?.SyncedToFirebird == true ? fbResult.FirebirdNextFolioAfter : nextSqlite;
            await RecordPostCommitFirebirdAuditAsync(saved, fbResult, ct).ConfigureAwait(false);

            string msg = fbResult?.SyncedToFirebird == true
                ? $"Pesaje Folio {saved.FolioDisplay} creado y sincronizado en SQLite + Firebird ({fbResult.TargetTable}). Siguiente folio: SQLite={nextSqlite} / Firebird={nextFb}."
                : $"Pesaje Folio {saved.FolioDisplay} guardado en SQLite (siguiente folio: {nextSqlite}).";

            return new PesajeDualSyncResultDto(saved, fbResult, nextSqlite, nextFb, msg);
        }
        finally
        {
            DualSyncLock.Release();
        }
    }

    public async Task<PesajeDualSyncResultDto> IniciarPesajeDosMedicionesWithSyncAsync(
        PesajeRegistroRequestDto req,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.GestionarPesajesOperaciones);
        if (req.Id > 0)
        {
            throw new ArgumentException("Para modificar un pesaje existente utilice el flujo autorizado correspondiente.");
        }

        await DualSyncLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            (Producto mat, Vehiculo veh, Cliente? ent, TipoPesajeConfig? cfg, string grupoMat) =
                await ValidateAndResolveWeighingReferencesAsync(req, ct).ConfigureAwait(false);

            int primeraMedicion = req.PrimeraMedicionKg ?? req.PesoBruto;
            string unit = WeighingRules.ValidateFirstMeasurement(primeraMedicion, req.UnidadMedida, mat.UnidadMedida);
            TipoPesaje tipo = cfg?.TipoBase ?? (req.TipoPesaje == TipoPesaje.RecepcionCarga ? TipoPesaje.EntradaSalida : req.TipoPesaje);

            int? pesoEsperado = req.PesoEsperadoKg;
            if (!pesoEsperado.HasValue && req.OperacionId.HasValue)
            {
                OperacionComercial? op = await _repo.GetOperacionByIdAsync(req.OperacionId.Value, ct).ConfigureAwait(false);
                if (op is not null && op.CantidadEsperadaKg > 0 && op.CantidadEsperadaKg <= int.MaxValue)
                {
                    pesoEsperado = (int)op.CantidadEsperadaKg;
                }
            }

            long assignedFolio = await AllocateSynchronizedFolioLockedAsync(req.Planta, req.Folio, ct).ConfigureAwait(false);
            string assignedFolioCode = string.IsNullOrWhiteSpace(req.FolioCodigo)
                ? assignedFolio.ToString(CultureInfo.InvariantCulture)
                : req.FolioCodigo.Trim();

            Pesaje pending = BuildPesajeEntity(
                req,
                tipo,
                mat,
                veh,
                ent,
                cfg,
                grupoMat,
                pesoBruto: primeraMedicion,
                pesoTara: 0,
                pesoNeto: 0,
                unidad: unit,
                estado: EstadoPesaje.PendienteSegundaMedicion,
                primeraKg: primeraMedicion,
                primeraUtc: DateTime.UtcNow,
                segundaKg: null,
                segundaUtc: null,
                pesoEsperado: pesoEsperado,
                ajusteManual: false,
                motivo: "1ª medición registrada; pendiente de 2ª medición para calcular peso neto.",
                existingFolio: assignedFolio,
                existingFolioCodigo: assignedFolioCode);

            FirebirdPesajeSyncResult? fbResult = null;
            Pesaje saved = await _repo.SavePesajeIndustrialAsync(
                pending,
                Actor,
                "PESAJE_INICIAR_1RA_MEDICION",
                "Registro de primera medición.",
                beforeCommitAsync: async (savedSqlite, token) =>
                {
                    fbResult = await TrySyncToFirebirdBeforeCommitAsync(
                        savedSqlite,
                        ent,
                        mat,
                        FirebirdWriteOperation.CreatePendingTwoStep,
                        requireSync: req.SincronizarConFirebird,
                        token).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false);

            long nextSqlite = await _repo.GetNextFolioAsync(saved.Planta, ct).ConfigureAwait(false);
            long nextFb = fbResult?.SyncedToFirebird == true ? fbResult.FirebirdNextFolioAfter : nextSqlite;
            await RecordPostCommitFirebirdAuditAsync(saved, fbResult, ct).ConfigureAwait(false);

            string msg = fbResult?.SyncedToFirebird == true
                ? $"1ª medición Folio {saved.FolioDisplay} iniciada en SQLite + Firebird ({fbResult.TargetTable}). Siguiente folio: SQLite={nextSqlite} / Firebird={nextFb}."
                : $"1ª medición Folio {saved.FolioDisplay} iniciada en SQLite (siguiente folio: {nextSqlite}).";

            return new PesajeDualSyncResultDto(saved, fbResult, nextSqlite, nextFb, msg);
        }
        finally
        {
            DualSyncLock.Release();
        }
    }

    public async Task<PesajeDualSyncResultDto> CompletarSegundaMedicionWithSyncAsync(
        long pesajeId,
        int segundaMedicionKg,
        DateOnly fechaSalida,
        TimeOnly horaSalida,
        string? observacion = null,
        bool autorizacionExcepcionTolerancia = false,
        bool sincronizarConFirebird = true,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.GestionarPesajesOperaciones);
        if (autorizacionExcepcionTolerancia)
        {
            _auth.EnsurePermission(PermisoSistema.AutorizarAnularPesajesInventario);
        }

        await DualSyncLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Pesaje existing = await _repo.GetPesajeByIdAsync(pesajeId, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"No se encontró el pesaje #{pesajeId}.");

            if (existing.Estado == EstadoPesaje.Anulado)
            {
                throw new InvalidOperationException("No se puede completar la segunda medición de un pesaje anulado.");
            }

            if (existing.Estado != EstadoPesaje.PendienteSegundaMedicion)
            {
                throw new InvalidOperationException($"El pesaje Folio {existing.FolioDisplay} ya fue cerrado (estado actual: {existing.EstadoDisplay}). No se permiten mediciones duplicadas.");
            }

            int primeraKg = existing.PrimeraMedicionKg ?? existing.PesoBruto;
            DateTime primeraUtc = existing.PrimeraMedicionUtc ?? DateTime.UtcNow;

            Producto? mat = await _repo.GetMaterialByCodigoAsync(existing.CodProducto, ct).ConfigureAwait(false);
            WeighingCalculationResult calc = WeighingRules.ResolveTwoStepMeasurements(
                primeraKg,
                segundaMedicionKg,
                existing.UnidadMedida,
                mat?.UnidadMedida);

            double tol = mat?.ToleranciaDiferenciaPct ?? 5.0;
            WeightDiscrepancyResult disc = WeighingRules.EvaluateWeightDiscrepancy(calc.PesoNeto, existing.PesoEsperadoKg, tol);
            EstadoPesaje newState = disc.RequiereAutorizacion && !autorizacionExcepcionTolerancia
                ? EstadoPesaje.PendienteAutorizacion
                : EstadoPesaje.Confirmado;

            TipoPesajeConfig? cfg = existing.TipoPesajeConfigId.HasValue
                ? (await _repo.GetTiposPesajeConfigAsync(ct: ct).ConfigureAwait(false)).FirstOrDefault(t => t.Id == existing.TipoPesajeConfigId.Value)
                : null;

            string mergedObs = string.IsNullOrWhiteSpace(observacion)
                ? existing.Observacion
                : string.IsNullOrWhiteSpace(existing.Observacion) ? observacion.Trim() : $"{existing.Observacion} | {observacion.Trim()}";

            Pesaje completed = new()
            {
                Id = existing.Id,
                Folio = existing.Folio,
                FolioCodigo = existing.FolioCodigo,
                Planta = existing.Planta,
                TipoPesaje = existing.TipoPesaje,
                Patente = existing.Patente,
                Acoplado = existing.Acoplado,
                PesoBruto = calc.PesoBruto,
                PesoTara = calc.PesoTara,
                PesoNeto = calc.PesoNeto,
                UnidadMedida = calc.UnidadMedida,
                CodProducto = existing.CodProducto,
                NomProducto = existing.NomProducto,
                RutCliente = existing.RutCliente,
                NomCliente = existing.NomCliente,
                Origen = existing.Origen,
                Destino = existing.Destino,
                GuiaDespacho = existing.GuiaDespacho,
                Chofer = existing.Chofer,
                Transportista = existing.Transportista,
                FechaIngreso = existing.FechaIngreso,
                HoraIngreso = existing.HoraIngreso,
                FechaSalida = fechaSalida,
                HoraSalida = new TimeOnly(horaSalida.Hour, horaSalida.Minute),
                Observacion = mergedObs,
                GrupoMaterial = existing.GrupoMaterial,
                EsTraslado = existing.EsTraslado,
                CiudadCliente = existing.CiudadCliente,
                Bascula = existing.Bascula,
                Operador = existing.Operador,
                Estado = newState,
                TipoPesajeConfigId = existing.TipoPesajeConfigId,
                OperacionId = existing.OperacionId,
                VehiculoId = existing.VehiculoId,
                PrimeraMedicionKg = primeraKg,
                PrimeraMedicionUtc = primeraUtc,
                SegundaMedicionKg = segundaMedicionKg,
                SegundaMedicionUtc = DateTime.UtcNow,
                PesoEsperadoKg = existing.PesoEsperadoKg,
                AjusteManualAutorizado = existing.AjusteManualAutorizado,
                MotivoAjusteOAnulacion = disc.RequiereAutorizacion && !autorizacionExcepcionTolerancia ? disc.Resumen : "2ª medición completada."
            };

            InventoryImpactResult impact = newState == EstadoPesaje.Confirmado
                ? WeighingRules.ResolveInventoryImpact(completed.TipoPesaje, cfg, completed.PesoNeto)
                : new InventoryImpactResult(false, TipoMovimientoInventario.Entrada, 0);

            Cliente? ent = string.IsNullOrWhiteSpace(completed.RutCliente)
                ? null
                : await _repo.GetEntidadByRutAsync(completed.RutCliente, ct).ConfigureAwait(false);

            FirebirdPesajeSyncResult? fbResult = null;
            (Pesaje saved, _) = await _repo.SavePesajeWithInventoryAtomicAsync(
                completed,
                Actor,
                "PESAJE_COMPLETAR_2DA_MEDICION",
                completed.MotivoAjusteOAnulacion,
                reverseExistingInventory: false,
                postTipo: impact.AfectaInventario ? impact.TipoMovimiento : null,
                postCantidadFirmadaKg: impact.AfectaInventario ? impact.CantidadFirmadaKg : 0,
                beforeCommitAsync: async (savedSqlite, token) =>
                {
                    fbResult = await TrySyncToFirebirdBeforeCommitAsync(
                        savedSqlite,
                        ent,
                        mat,
                        FirebirdWriteOperation.CompletePendingTwoStep,
                        requireSync: sincronizarConFirebird,
                        token).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false);

            long nextSqlite = await _repo.GetNextFolioAsync(saved.Planta, ct).ConfigureAwait(false);
            long nextFb = fbResult?.SyncedToFirebird == true ? fbResult.FirebirdNextFolioAfter : nextSqlite;
            await RecordPostCommitFirebirdAuditAsync(saved, fbResult, ct).ConfigureAwait(false);

            string msg = fbResult?.SyncedToFirebird == true
                ? $"2ª medición Folio {saved.FolioDisplay} completada en SQLite + Firebird ({fbResult.TargetTable}). Siguiente folio: SQLite={nextSqlite} / Firebird={nextFb}."
                : $"2ª medición Folio {saved.FolioDisplay} completada en SQLite (Neto {saved.PesoNeto:N0} {saved.UnidadMedida}).";

            return new PesajeDualSyncResultDto(saved, fbResult, nextSqlite, nextFb, msg);
        }
        finally
        {
            DualSyncLock.Release();
        }
    }

    private async Task<long> AllocateSynchronizedFolioLockedAsync(Planta planta, long requestedFolio, CancellationToken ct)
    {
        if (requestedFolio > 0)
        {
            return requestedFolio;
        }

        long sqliteNext = await _repo.GetNextFolioAsync(planta, ct).ConfigureAwait(false);
        FirebirdPlantaEndpoint? endpoint = ResolveEndpoint(planta);
        if (_firebirdSync is null || endpoint is null)
        {
            return sqliteNext;
        }

        FirebirdFolioSnapshot snap = await _firebirdSync.GetRemoteFolioSnapshotAsync(endpoint, ct).ConfigureAwait(false);
        return snap.Reachable
            ? Math.Max(sqliteNext, snap.NextRecommendedFolio)
            : sqliteNext;
    }

    private async Task<FirebirdPesajeSyncResult?> TrySyncToFirebirdBeforeCommitAsync(
        Pesaje savedSqlite,
        Cliente? ent,
        Producto? mat,
        FirebirdWriteOperation operation,
        bool requireSync,
        CancellationToken ct)
    {
        if (!requireSync)
        {
            return null;
        }

        FirebirdPlantaEndpoint? endpoint = ResolveEndpoint(savedSqlite.Planta);
        if (_firebirdSync is null || endpoint is null)
        {
            return null;
        }

        try
        {
            return await _firebirdSync.SyncPesajeAsync(
                endpoint, savedSqlite, ent, mat, operation, Actor, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!requireSync)
        {
            _logger.Log(
                DiagnosticLogLevel.Warning,
                nameof(EnterpriseApplicationService),
                $"Sincronización secundaria Firebird no aplicada para Folio {savedSqlite.FolioDisplay}: {ex.Message}",
                context: $"{endpoint.ServidorIp}:{endpoint.Puerto}");
            return null;
        }
    }

    private async Task RecordPostCommitFirebirdAuditAsync(Pesaje saved, FirebirdPesajeSyncResult? fbRes, CancellationToken ct)
    {
        if (fbRes?.SyncedToFirebird != true)
        {
            return;
        }

        await _scrapRepo.AddAuditLogAsync(new AuditLogEntry
        {
            Usuario = Actor,
            Accion = "FIREBIRD_SYNC_PESAJE",
            Entidad = "FIREBIRD",
            RegistroId = saved.FolioDisplay,
            Detalle = fbRes.Message
        }, ct).ConfigureAwait(false);
    }

    private static TicketPesajePdfModel BuildFallbackTicketModel(
        Pesaje pesaje,
        Cliente? cli,
        Producto? prod,
        TicketDisplayOptions? options = null)
    {
        string folioTexto = !string.IsNullOrWhiteSpace(pesaje.FolioCodigo)
            ? pesaje.FolioCodigo.Trim()
            : pesaje.Folio.ToString("D6", CultureInfo.InvariantCulture);
        string plantaHeader = pesaje.Planta switch
        {
            Planta.Placilla => $"VIRGINIA BRAVO 655 · PLACILLA | RUT: {Domain.AppMetadata.CompanyRut}",
            Planta.Santiago => $"VIRGINIA BRAVO 655 BOD. VICKY (PLACILLA 2) | RUT: {Domain.AppMetadata.CompanyRut}",
            Planta.Talcahuano => $"PLANTA TALCAHUANO | RUT: {Domain.AppMetadata.CompanyRut}",
            _ => $"PLANTA {pesaje.Planta.ToShortTitle().ToUpperInvariant()} | RUT: {Domain.AppMetadata.CompanyRut}"
        };
        string clienteTexto = string.IsNullOrWhiteSpace(pesaje.RutCliente)
            ? (string.IsNullOrWhiteSpace(cli?.RazonSocial ?? pesaje.NomCliente) ? "Entidad no especificada" : (cli?.RazonSocial ?? pesaje.NomCliente))
            : $"{pesaje.RutCliente.Trim()} - {(cli?.RazonSocial ?? pesaje.NomCliente)}";
        string productoTexto = string.IsNullOrWhiteSpace(pesaje.CodProducto)
            ? pesaje.NomProducto
            : $"{pesaje.CodProducto.Trim()} - {(prod?.NombreVisible ?? pesaje.NomProducto)}";
        string choferTexto = string.IsNullOrWhiteSpace(pesaje.Chofer) ? "-" : pesaje.Chofer.Trim();
        string emitido = DateTime.Now.ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);

        return new TicketPesajePdfModel(
            pesaje.Id,
            pesaje.Folio,
            folioTexto,
            pesaje.TipoPesajeDisplay.ToUpperInvariant(),
            Domain.AppMetadata.CompanyName.ToUpperInvariant(),
            plantaHeader,
            pesaje.EstadoDisplay,
            pesaje.Estado == EstadoPesaje.Anulado,
            pesaje.Estado == EstadoPesaje.PendienteSegundaMedicion,
            string.IsNullOrWhiteSpace(pesaje.Acoplado) ? pesaje.Patente : $"{pesaje.Patente} / {pesaje.Acoplado}",
            clienteTexto,
            productoTexto,
            choferTexto,
            "-",
            string.IsNullOrWhiteSpace(pesaje.GuiaDespacho) ? "-" : pesaje.GuiaDespacho,
            pesaje.Planta.ToShortTitle(),
            string.IsNullOrWhiteSpace(pesaje.Bascula) ? "Báscula Principal" : pesaje.Bascula,
            pesaje.OperacionId.HasValue ? $"Orden #{pesaje.OperacionId.Value}" : "-",
            pesaje.PesoBruto,
            pesaje.PesoTara,
            pesaje.PesoNeto,
            pesaje.UnidadMedida,
            pesaje.PrimeraMedicionKg,
            $"{pesaje.FechaIngreso:dd-MM-yyyy} {pesaje.HoraIngreso:HH:mm}",
            string.IsNullOrWhiteSpace(pesaje.Operador) ? "OPERADOR" : pesaje.Operador.ToUpperInvariant(),
            pesaje.Estado == EstadoPesaje.PendienteSegundaMedicion ? "Pendiente 2ª medición" : $"{pesaje.FechaSalida:dd-MM-yyyy} {pesaje.HoraSalida:HH:mm}",
            string.IsNullOrWhiteSpace(pesaje.Operador) ? "OPERADOR" : pesaje.Operador.ToUpperInvariant(),
            string.IsNullOrWhiteSpace(pesaje.Observacion) ? "Sin observaciones registradas." : pesaje.Observacion,
            emitido,
            $"{Domain.AppMetadata.ProductName} {Domain.AppMetadata.ShortVersion} - N° Folio: {folioTexto} (Vista Previa)",
            options?.Clone() ?? TicketDisplayOptions.CreateAllVisible());
    }

    private async Task<(
        Pesaje Proposed,
        Cliente? Entidad,
        Producto? Material,
        InventoryImpactResult Impact,
        WeightDiscrepancyResult? Discrepancy,
        string ToleranceSummary)>
        PrepareCandidatePesajeForPreviewOrCommitAsync(
            PesajeRegistroRequestDto req,
            FirebirdWriteOperation operation,
            Pesaje? existing,
            long targetFolio,
            int? segundaMedicionKg,
            DateOnly? fechaSalida,
            TimeOnly? horaSalida,
            string? observacion2Paso,
            CancellationToken ct)
    {
        if (operation == FirebirdWriteOperation.CompletePendingTwoStep)
        {
            if (existing is null)
            {
                throw new InvalidOperationException("No se encontró el pesaje pendiente de 2ª medición.");
            }

            if (existing.Estado == EstadoPesaje.Anulado)
            {
                throw new InvalidOperationException("No se puede completar la 2ª medición de un pesaje anulado.");
            }

            int primeraKg = existing.PrimeraMedicionKg ?? existing.PesoBruto;
            int segKg = segundaMedicionKg ?? throw new ArgumentException("Debe indicar el peso de la 2ª medición.");
            Producto? mat2 = await _repo.GetMaterialByCodigoAsync(existing.CodProducto, ct).ConfigureAwait(false);
            Cliente? ent2 = string.IsNullOrWhiteSpace(existing.RutCliente)
                ? null
                : await _repo.GetEntidadByRutAsync(existing.RutCliente, ct).ConfigureAwait(false);
            WeighingCalculationResult calc2 = WeighingRules.ResolveTwoStepMeasurements(
                primeraKg, segKg, existing.UnidadMedida, mat2?.UnidadMedida);
            double tol2 = mat2?.ToleranciaDiferenciaPct ?? 5.0;
            WeightDiscrepancyResult disc2 = WeighingRules.EvaluateWeightDiscrepancy(calc2.PesoNeto, existing.PesoEsperadoKg, tol2);
            EstadoPesaje est2 = disc2.RequiereAutorizacion && !req.AutorizacionExcepcionTolerancia
                ? EstadoPesaje.PendienteAutorizacion
                : EstadoPesaje.Confirmado;
            TipoPesajeConfig? cfg2 = existing.TipoPesajeConfigId.HasValue
                ? (await _repo.GetTiposPesajeConfigAsync(ct: ct).ConfigureAwait(false)).FirstOrDefault(t => t.Id == existing.TipoPesajeConfigId.Value)
                : null;
            InventoryImpactResult imp2 = est2 == EstadoPesaje.Confirmado
                ? WeighingRules.ResolveInventoryImpact(existing.TipoPesaje, cfg2, calc2.PesoNeto)
                : new InventoryImpactResult(false, TipoMovimientoInventario.Entrada, 0);

            string mergedObs = string.IsNullOrWhiteSpace(observacion2Paso)
                ? existing.Observacion
                : string.IsNullOrWhiteSpace(existing.Observacion) ? observacion2Paso.Trim() : $"{existing.Observacion} | {observacion2Paso.Trim()}";

            DateOnly fSal = fechaSalida ?? DateOnly.FromDateTime(DateTime.Today);
            TimeOnly hSalRaw = horaSalida ?? TimeOnly.FromDateTime(DateTime.Now);
            TimeOnly hSal = new(hSalRaw.Hour, hSalRaw.Minute);

            Pesaje comp = new()
            {
                Id = existing.Id,
                Folio = existing.Folio,
                FolioCodigo = existing.FolioCodigo,
                Planta = existing.Planta,
                TipoPesaje = existing.TipoPesaje,
                Patente = existing.Patente,
                Acoplado = existing.Acoplado,
                PesoBruto = calc2.PesoBruto,
                PesoTara = calc2.PesoTara,
                PesoNeto = calc2.PesoNeto,
                UnidadMedida = calc2.UnidadMedida,
                CodProducto = existing.CodProducto,
                NomProducto = existing.NomProducto,
                RutCliente = existing.RutCliente,
                NomCliente = existing.NomCliente,
                Origen = existing.Origen,
                Destino = existing.Destino,
                GuiaDespacho = existing.GuiaDespacho,
                Chofer = existing.Chofer,
                Transportista = existing.Transportista,
                FechaIngreso = existing.FechaIngreso,
                HoraIngreso = existing.HoraIngreso,
                FechaSalida = fSal,
                HoraSalida = hSal,
                Observacion = mergedObs,
                GrupoMaterial = existing.GrupoMaterial,
                EsTraslado = existing.EsTraslado,
                CiudadCliente = existing.CiudadCliente,
                Bascula = existing.Bascula,
                Operador = existing.Operador,
                Estado = est2,
                TipoPesajeConfigId = existing.TipoPesajeConfigId,
                OperacionId = existing.OperacionId,
                VehiculoId = existing.VehiculoId,
                PrimeraMedicionKg = primeraKg,
                PrimeraMedicionUtc = existing.PrimeraMedicionUtc,
                SegundaMedicionKg = segKg,
                SegundaMedicionUtc = DateTime.UtcNow,
                PesoEsperadoKg = existing.PesoEsperadoKg,
                AjusteManualAutorizado = existing.AjusteManualAutorizado,
                MotivoAjusteOAnulacion = disc2.RequiereAutorizacion && !req.AutorizacionExcepcionTolerancia ? disc2.Resumen : "2ª medición completada."
            };
            return (comp, ent2, mat2, imp2, disc2, disc2.Resumen);
        }

        (Producto mat, Vehiculo veh, Cliente? ent, TipoPesajeConfig? cfg, string grupoMat) =
            await ValidateAndResolveWeighingReferencesAsync(req, ct).ConfigureAwait(false);

        int? pesoEsperado = req.PesoEsperadoKg ?? existing?.PesoEsperadoKg;
        if (!pesoEsperado.HasValue && req.OperacionId.HasValue)
        {
            OperacionComercial? op = await _repo.GetOperacionByIdAsync(req.OperacionId.Value, ct).ConfigureAwait(false);
            if (op is not null && op.CantidadEsperadaKg > 0 && op.CantidadEsperadaKg <= int.MaxValue)
            {
                pesoEsperado = (int)op.CantidadEsperadaKg;
            }
        }

        string folioCode = string.IsNullOrWhiteSpace(req.FolioCodigo)
            ? targetFolio.ToString(CultureInfo.InvariantCulture)
            : req.FolioCodigo.Trim();

        if (operation == FirebirdWriteOperation.CreatePendingTwoStep)
        {
            int m1 = req.PrimeraMedicionKg ?? req.PesoBruto;
            string unit1 = WeighingRules.ValidateFirstMeasurement(m1, req.UnidadMedida, mat.UnidadMedida);
            TipoPesaje tipo1 = cfg?.TipoBase ?? (req.TipoPesaje == TipoPesaje.RecepcionCarga ? TipoPesaje.EntradaSalida : req.TipoPesaje);
            Pesaje pend = BuildPesajeEntity(
                req, tipo1, mat, veh, ent, cfg, grupoMat,
                pesoBruto: m1, pesoTara: 0, pesoNeto: 0, unidad: unit1,
                estado: EstadoPesaje.PendienteSegundaMedicion,
                primeraKg: m1, primeraUtc: DateTime.UtcNow,
                segundaKg: null, segundaUtc: null,
                pesoEsperado: pesoEsperado, ajusteManual: false,
                motivo: "1ª medición registrada; pendiente de 2ª medición para calcular peso neto.",
                existingId: existing?.Id ?? 0,
                existingFolio: targetFolio,
                existingFolioCodigo: folioCode);
            return (pend, ent, mat, new InventoryImpactResult(false, TipoMovimientoInventario.Entrada, 0), null, "Pendiente de 2ª medición (sin impacto hasta cierre).");
        }

        WeighingCalculationResult calc = WeighingRules.ValidateAndCalculateSingleStep(
            req.PesoBruto,
            req.PesoTara,
            req.PesoNetoManual,
            req.AjusteManualAutorizado,
            req.MotivoAjuste,
            req.UnidadMedida,
            mat.UnidadMedida);

        WeightDiscrepancyResult disc = WeighingRules.EvaluateWeightDiscrepancy(calc.PesoNeto, pesoEsperado, mat.ToleranciaDiferenciaPct);
        EstadoPesaje est = disc.RequiereAutorizacion && !req.AutorizacionExcepcionTolerancia
            ? EstadoPesaje.PendienteAutorizacion
            : EstadoPesaje.Confirmado;
        TipoPesaje tipo = cfg?.TipoBase ?? req.TipoPesaje;
        string motivo = disc.RequiereAutorizacion && !req.AutorizacionExcepcionTolerancia
            ? disc.Resumen
            : req.MotivoAjuste.Trim();

        Pesaje candidate = BuildPesajeEntity(
            req, tipo, mat, veh, ent, cfg, grupoMat,
            calc.PesoBruto, calc.PesoTara, calc.PesoNeto, calc.UnidadMedida,
            est,
            primeraKg: existing?.PrimeraMedicionKg ?? calc.PesoBruto,
            primeraUtc: existing?.PrimeraMedicionUtc ?? DateTime.UtcNow,
            segundaKg: existing?.SegundaMedicionKg ?? calc.PesoTara,
            segundaUtc: existing?.SegundaMedicionUtc ?? DateTime.UtcNow,
            pesoEsperado: pesoEsperado,
            ajusteManual: calc.UsoAjusteManualAutorizado,
            motivo: motivo,
            existingId: existing?.Id ?? 0,
            existingFolio: targetFolio,
            existingFolioCodigo: folioCode);

        InventoryImpactResult impact = est == EstadoPesaje.Confirmado
            ? WeighingRules.ResolveInventoryImpact(tipo, cfg, calc.PesoNeto)
            : new InventoryImpactResult(false, TipoMovimientoInventario.Entrada, 0);

        return (candidate, ent, mat, impact, disc, disc.Resumen);
    }

    private static string FormatImpactText(InventoryImpactResult impact, EstadoPesaje estado)
    {
        if (estado == EstadoPesaje.PendienteSegundaMedicion)
        {
            return "Sin impacto aún (Pendiente 2ª medición)";
        }

        if (estado == EstadoPesaje.PendienteAutorizacion)
        {
            return "Sin impacto aún (Pendiente Autorización por tolerancia)";
        }

        if (!impact.AfectaInventario || impact.CantidadFirmadaKg == 0)
        {
            return "Movimiento Neutro (sin cambio de stock)";
        }

        string sign = impact.CantidadFirmadaKg > 0 ? "+" : string.Empty;
        return string.Create(EsCl, $"{impact.TipoMovimiento.ToDisplayName()}: {sign}{impact.CantidadFirmadaKg:N0} Kg");
    }

    private static class Firebird
    {
        public static string FirebirdNormalizeDisplay(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            return rawPath.Trim();
        }
    }
}
