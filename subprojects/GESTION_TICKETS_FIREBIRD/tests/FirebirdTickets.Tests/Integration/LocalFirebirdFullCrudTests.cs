using System.Globalization;
using System.Net.Sockets;
using System.Text;
using FirebirdSql.Data.FirebirdClient;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Data.Repositories;

namespace FirebirdTickets.Tests.Integration;

/// <summary>
/// Pruebas reales CRUD completas contra bases Firebird temporales aisladas en localhost
/// replicando los esquemas exactos WMDBSPC.GDB (Santiago/Placilla) y PWAREHOUSE.FDB (Talcahuano).
/// Nunca escribe filas en los servidores de producción 192.168.2.56.
/// </summary>
public sealed class LocalFirebirdFullCrudTests
{
    private readonly FirebirdTicketRepository _repo = new();

    [Fact]
    public async Task WmdbspcSchema_FullCrudLifecycle_CloneDryRunCreateTransitCompleteUpdateAnnulDelete()
    {
        if (!await CanCreateLocalDatabaseAsync())
        {
            return;
        }

        string dbPath = Path.Combine(Path.GetTempPath(), $"ftd_wmdbspc_{Guid.NewGuid():N}.fdb");
        FirebirdEndpointConfig ep = CreateLocalEndpoint(dbPath, PlantKind.Santiago, FirebirdSchemaKind.Wmdbspc);

        try
        {
            await CreateAndSeedWmdbspcAsync(ep);

            // 1. Read catalog + Folio 2740 model
            PlantCatalogBundle catalogs = await _repo.LoadCatalogBundleAsync(ep);
            Assert.NotEmpty(catalogs.Clientes);
            Assert.Equal("VIRGINIA BRAVO 655 BOD. VICKY", catalogs.BasculaHeader.DireccionBascula);

            TicketPesajeRecord? model2740 = await _repo.GetTicketByFolioAsync(ep, 2740);
            Assert.NotNull(model2740);
            Assert.Equal("CHHW80", model2740!.Patente);
            Assert.Equal(51, model2740.CantidadFardos);
            Assert.Equal("1333023", model2740.GuiaDespacho);

            FolioSnapshot snap0 = await _repo.GetFolioSnapshotAsync(ep);
            Assert.True(snap0.Reachable);
            Assert.Equal(2741, snap0.NextAvailableFolio);

            // 2. Clone Folio 2740 -> Dry-Run MUST rollback and leave DBFOLIOS = 2741
            TicketDraftInput cloneDraft = TicketTemplateCloner.BuildDraftFromModel(model2740, snap0.NextAvailableFolio);
            cloneDraft.CantidadFardos = 62;
            cloneDraft.PesoBrutoKg = 31500;
            cloneDraft.PesoTaraKg = 14500;
            cloneDraft.PesoNetoKg = 17000;

            DryRunExecutionResult dryRes = await _repo.DryRunSaveTicketAsync(ep, cloneDraft);
            Assert.True(dryRes.Passed);
            Assert.Equal(2742, dryRes.CounterSiguienteProyectado);
            Assert.Null(await _repo.GetTicketByFolioAsync(ep, 2741));
            Assert.Equal(2741, (await _repo.GetFolioSnapshotAsync(ep)).CounterRawValue);

            // 3. Real CREATE from cloned model -> saves 2741 & increments DBFOLIOS to 2742
            TicketOperationResult createRes = await _repo.SaveTicketAsync(ep, cloneDraft);
            Assert.True(createRes.Success);
            Assert.Equal(2741, createRes.FolioAfectado);
            Assert.Equal(2742, createRes.NuevoCounterFolio);
            Assert.Equal(2740, createRes.ModelSourceFolio);
            Assert.Contains(ep.DatabaseFileName, createRes.SummaryMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("2740", createRes.SummaryMessage, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(createRes.DatabaseSummary));
            Assert.NotNull(createRes.SavedTicket);
            Assert.Equal(17000, createRes.SavedTicket!.PesoNetoKg);
            Assert.Equal(62, createRes.SavedTicket.CantidadFardos);

            // 4. Create 1ª medición en DBTRANSITO (Folio 2742) -> advances DBFOLIOS to 2743
            TicketDraftInput transitDraft = TicketTemplateCloner.BuildBlankDraft(2742, catalogs, inTransit: true);
            transitDraft.Patente = "KS9052";
            transitDraft.RutCliente = "89201400";
            transitDraft.NombreCliente = "ENV. IMPRESOS CORDILLERA SPA";
            transitDraft.CodigoProducto = "5300000009";
            transitDraft.NombreProducto = "SCRAP MIX SUPERMERCADO";
            transitDraft.PesoBrutoKg = 24000;

            TicketOperationResult transitRes = await _repo.SaveTicketAsync(ep, transitDraft);
            Assert.Equal("DBTRANSITO", transitRes.TargetTable);
            Assert.Equal(2743, transitRes.NuevoCounterFolio);
            Assert.Equal(TicketStorageLocation.DbTransito, transitRes.SavedTicket!.StorageLocation);

            // 5. Complete 2ª medición (DBTRANSITO -> DBPESAJES)
            TicketDraftInput completeDraft = TicketTemplateCloner.BuildDraftForEdit(transitRes.SavedTicket, completeTransit: true);
            completeDraft.PesoTaraKg = 11200;
            completeDraft.PesoNetoKg = 12800;
            TicketOperationResult completeRes = await _repo.SaveTicketAsync(ep, completeDraft);
            Assert.Equal("DBPESAJES", completeRes.TargetTable);
            Assert.Equal(12800, completeRes.SavedTicket!.PesoNetoKg);
            Assert.Equal(TicketStorageLocation.DbPesajes, completeRes.SavedTicket.StorageLocation);

            // 6. Annul and reactivate
            TicketOperationResult annulRes = await _repo.SetAnnulledAsync(ep, 2742, TicketStorageLocation.DbPesajes, true, "Prueba anulacion", 14);
            Assert.True(annulRes.SavedTicket!.Anulado);

            TicketOperationResult reactRes = await _repo.SetAnnulledAsync(ep, 2742, TicketStorageLocation.DbPesajes, false, "Reactivado", 14);
            Assert.False(reactRes.SavedTicket!.Anulado);

            // 7. Permanent Delete with counter adjustment back to 2742
            TicketOperationResult delRes = await _repo.DeleteTicketPermanentlyAsync(ep, 2742, adjustCounterIfLast: true);
            Assert.True(delRes.Success);
            Assert.Equal(2742, delRes.NuevoCounterFolio);
            Assert.Null(await _repo.GetTicketByFolioAsync(ep, 2742));

            // 8. Quick search & filter checks
            IReadOnlyList<TicketPesajeRecord> search = await _repo.SearchTicketsAsync(ep, new TicketFilterCriteria { SearchText = "2741", MaxRows = 50 });
            Assert.Single(search);

            // 9. Daily Movement KPI counts for today (Recepcion, Movimiento Interno, Despacho)
            DateOnly hoy = DateOnly.FromDateTime(DateTime.Today);
            TicketDraftInput hoyRec = TicketTemplateCloner.BuildBlankDraft(2743, catalogs, false);
            hoyRec.Patente = "BBBB11"; hoyRec.TipoPesajeCodigo = 1; hoyRec.CodigoProducto = "5300000009"; hoyRec.NombreProducto = "SCRAP MIX SUPERMERCADO";
            hoyRec.FechaIngreso = hoy; hoyRec.FechaSalida = hoy;
            hoyRec.PesoBrutoKg = 10000; hoyRec.PesoTaraKg = 4000; hoyRec.PesoNetoKg = 6000;
            await _repo.SaveTicketAsync(ep, hoyRec);

            TicketDraftInput hoyDesp = TicketTemplateCloner.BuildBlankDraft(2744, catalogs, false);
            hoyDesp.Patente = "CCCC22"; hoyDesp.TipoPesajeCodigo = 2; hoyDesp.CodigoProducto = "5300000009"; hoyDesp.NombreProducto = "SCRAP MIX SUPERMERCADO";
            hoyDesp.FechaIngreso = hoy; hoyDesp.FechaSalida = hoy;
            hoyDesp.PesoBrutoKg = 11000; hoyDesp.PesoTaraKg = 5000; hoyDesp.PesoNetoKg = 6000;
            await _repo.SaveTicketAsync(ep, hoyDesp);

            TicketDraftInput hoyMov = TicketTemplateCloner.BuildBlankDraft(2745, catalogs, false);
            hoyMov.Patente = "DDDD33"; hoyMov.TipoPesajeCodigo = 3; hoyMov.CodigoProducto = "5300000009"; hoyMov.NombreProducto = "SCRAP MIX SUPERMERCADO";
            hoyMov.FechaIngreso = hoy; hoyMov.FechaSalida = hoy;
            hoyMov.PesoBrutoKg = 9000; hoyMov.PesoTaraKg = 4000; hoyMov.PesoNetoKg = 5000;
            await _repo.SaveTicketAsync(ep, hoyMov);

            DailyTicketKpiSummary kpiHoy = await _repo.GetDailyKpiSummaryAsync(ep, hoy);
            Assert.True(kpiHoy.HoyRecepcionCount >= 1);
            Assert.True(kpiHoy.HoyDespachoCount >= 1);
            Assert.True(kpiHoy.HoyMovimientoInternoCount >= 1);

            // 10. Full DBCLIENTES CRUD (Create -> Read -> Update -> Block Delete if used -> Delete clean)
            CatalogClienteItem nuevoCli = await _repo.UpsertClienteAsync(ep, new CatalogClienteItem(
                "76218764", "7", "76218764-7", "TRANSPORTES PRUEBA CRUD SPA",
                "AV. INDUSTRIAL 1234", "PLACILLA", "RECICLAJE INDUSTRIAL", "PLACILLA",
                "+56 32 2550000", "+56 32 2550001", "CASILLA 99"), operatorId: 14, createOnly: true);
            Assert.Equal("76218764-7", nuevoCli.RutCompleto);
            Assert.Equal("RECICLAJE INDUSTRIAL", nuevoCli.Giro);
            Assert.Equal("+56 32 2550001", nuevoCli.Fax);

            CatalogClienteItem updCli = await _repo.UpsertClienteAsync(ep, nuevoCli with { Ciudad = "VALPARAISO", Telefono = "+56 32 2999999" }, operatorId: 14);
            Assert.Equal("VALPARAISO", updCli.Ciudad);
            Assert.Single(await _repo.GetClientesAsync(ep, "76218764"));

            // Client referenced by existing ticket 2740 MUST be blocked from delete
            await Assert.ThrowsAsync<InvalidOperationException>(() => _repo.DeleteClienteAsync(ep, "89201400"));

            // Unreferenced new client CAN be deleted cleanly
            await _repo.DeleteClienteAsync(ep, "76218764");
            Assert.Empty(await _repo.GetClientesAsync(ep, "76218764"));
        }
        finally
        {
            CleanupDatabase(ep);
        }
    }

    [Fact]
    public async Task PwarehouseSchema_FullCrudLifecycle_TalcahuanoWorksEndToEnd()
    {
        if (!await CanCreateLocalDatabaseAsync())
        {
            return;
        }

        string dbPath = Path.Combine(Path.GetTempPath(), $"ftd_thno_{Guid.NewGuid():N}.fdb");
        FirebirdEndpointConfig ep = CreateLocalEndpoint(dbPath, PlantKind.Talcahuano, FirebirdSchemaKind.Pwarehouse);

        try
        {
            await CreateAndSeedPwarehouseAsync(ep);

            TicketPesajeRecord? thnoModel = await _repo.GetTicketByFolioAsync(ep, 1041);
            Assert.NotNull(thnoModel);
            Assert.Equal(2803, thnoModel!.PesoNetoKg);

            TicketDraftInput draft = TicketTemplateCloner.BuildDraftFromModel(thnoModel, 1042);
            draft.PesoBrutoKg = 16000;
            draft.PesoTaraKg = 9000;
            draft.PesoNetoKg = 7000;
            draft.Observacion1 = "CARGA TALCAHUANO DESDE MODELO";

            DryRunExecutionResult dry = await _repo.DryRunSaveTicketAsync(ep, draft);
            Assert.True(dry.Passed);
            Assert.Null(await _repo.GetTicketByFolioAsync(ep, 1042));

            TicketOperationResult created = await _repo.SaveTicketAsync(ep, draft);
            Assert.True(created.Success);
            Assert.Equal(7000, created.SavedTicket!.PesoNetoKg);
            Assert.Equal(1043, created.NuevoCounterFolio);

            await _repo.SetAnnulledAsync(ep, 1042, TicketStorageLocation.Pwarehouse, true, "Anulacion THNO", 0);
            Assert.True((await _repo.GetTicketByFolioAsync(ep, 1042))!.Anulado);

            TicketOperationResult deleted = await _repo.DeleteTicketPermanentlyAsync(ep, 1042, adjustCounterIfLast: true);
            Assert.Equal(1042, deleted.NuevoCounterFolio);
            Assert.Null(await _repo.GetTicketByFolioAsync(ep, 1042));
        }
        finally
        {
            CleanupDatabase(ep);
        }
    }

    [Fact]
    public async Task WmdbspcSchema_HistoricalCompatibilityAndWmGestionQuery_NoStringErrorAndExactColumnParity()
    {
        if (!await CanCreateLocalDatabaseAsync())
        {
            return;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string dbPath = Path.Combine(Path.GetTempPath(), $"ftd_compat_{Guid.NewGuid():N}.fdb");
        FirebirdEndpointConfig ep = CreateLocalEndpoint(dbPath, PlantKind.Santiago, FirebirdSchemaKind.Wmdbspc);

        try
        {
            await CreateAndSeedWmdbspcAsync(ep);

            PlantCatalogBundle catalogs = await _repo.LoadCatalogBundleAsync(ep);
            Assert.NotEmpty(catalogs.Clientes);

            // 1. Crear ticket completo con caracteres CP1252 (Ñ, tildes, Nº) y fardos (sin ensuciar NETOINF)
            TicketDraftInput createdDraft = TicketTemplateCloner.BuildBlankDraft(2741, catalogs, inTransit: false);
            createdDraft.Patente = "TEST88";
            createdDraft.RutCliente = "89201400";
            createdDraft.NombreCliente = "ENV. IMPRESOS CORDILLERA SPA";
            createdDraft.CodigoProducto = "5300000009";
            createdDraft.NombreProducto = "SCRAP MIX SUPERMERCADO";
            createdDraft.CodigoOrigen = "1";
            createdDraft.CodigoDestino = "11";
            createdDraft.PesoBrutoKg = 14300;
            createdDraft.PesoTaraKg = 34830; // Caso real Despacho con Tara > Bruto
            createdDraft.PesoNetoKg = 20530;
            createdDraft.CantidadFardos = 42;
            createdDraft.NetoInformadoKg = 0;
            createdDraft.GuiaDespacho = "991122";
            createdDraft.Observacion1 = "CAMIÓN SEÑAL Nº12";
            createdDraft.UsuarioOperadorId = 14;

            TicketOperationResult resCompleted = await _repo.SaveTicketAsync(ep, createdDraft);
            Assert.True(resCompleted.Success);
            Assert.Equal("DBPESAJES", resCompleted.TargetTable);
            Assert.Equal(20530, resCompleted.SavedTicket!.PesoNetoKg);
            Assert.Equal(0, resCompleted.SavedTicket.NetoInformadoKg);
            Assert.Equal(42, resCompleted.SavedTicket.CantidadFardos);
            Assert.Contains("SEÑAL", resCompleted.SavedTicket.Observacion1, StringComparison.Ordinal);

            // 2. Crear en tránsito con usuario 14 y completar tránsito -> DBPESAJES preservando USUAING
            TicketDraftInput trDraft = TicketTemplateCloner.BuildBlankDraft(2742, catalogs, inTransit: true);
            trDraft.Patente = "TRNS77";
            trDraft.RutCliente = "89201400";
            trDraft.CodigoProducto = "5300000009";
            trDraft.PesoBrutoKg = 22000;
            trDraft.UsuarioOperadorId = 14;
            TicketOperationResult resTr = await _repo.SaveTicketAsync(ep, trDraft);
            Assert.Equal("DBTRANSITO", resTr.TargetTable);

            TicketDraftInput compDraft = TicketTemplateCloner.BuildDraftForEdit(resTr.SavedTicket!, completeTransit: true);
            compDraft.PesoTaraKg = 9000;
            compDraft.PesoNetoKg = 13000;
            compDraft.UsuarioOperadorId = 5;
            TicketOperationResult resComp = await _repo.SaveTicketAsync(ep, compDraft);
            Assert.Equal("DBPESAJES", resComp.TargetTable);

            // 3. Inspeccionar columnas crudas exactas en DBPESAJES (paridad 100% con placilla2 histórico)
            string cs = FirebirdTicketRepository.BuildConnectionString(ep, pooling: false);
            await using (FbConnection rawConn = new(cs))
            {
                await rawConn.OpenAsync();
                await using (FbCommand inspect = new("""
                    SELECT FLPESAJE, ESTADOMOP, TRASPASO, TARAREG, SAVEDTOSERVER, FECHAMOD, HORAMOD, USUAMOD, NETOINF, USUAING, USUASAL, OBSERVA1
                      FROM DBPESAJES
                     WHERE FLPESAJE IN (2741, 2742)
                     ORDER BY FLPESAJE
                    """, rawConn))
                await using (FbDataReader r = await inspect.ExecuteReaderAsync())
                {
                    Assert.True(await r.ReadAsync());
                    Assert.Equal(2741, Convert.ToInt32(r["FLPESAJE"], CultureInfo.InvariantCulture));
                    Assert.Equal("0", r["ESTADOMOP"].ToString());
                    Assert.True(r.IsDBNull(r.GetOrdinal("TRASPASO")));
                    Assert.True(r.IsDBNull(r.GetOrdinal("TARAREG")));
                    Assert.True(r.IsDBNull(r.GetOrdinal("SAVEDTOSERVER")));
                    Assert.True(r.IsDBNull(r.GetOrdinal("FECHAMOD")));
                    Assert.True(r.IsDBNull(r.GetOrdinal("HORAMOD")));
                    Assert.Equal(0, Convert.ToInt32(r["USUAMOD"], CultureInfo.InvariantCulture));
                    Assert.Equal(0, Convert.ToInt32(r["NETOINF"], CultureInfo.InvariantCulture));
                    Assert.Contains("CAMIÓN SEÑAL", r["OBSERVA1"].ToString(), StringComparison.Ordinal);

                    Assert.True(await r.ReadAsync());
                    Assert.Equal(2742, Convert.ToInt32(r["FLPESAJE"], CultureInfo.InvariantCulture));
                    Assert.Equal("0", r["ESTADOMOP"].ToString());
                    Assert.Equal(14, Convert.ToInt32(r["USUAING"], CultureInfo.InvariantCulture));
                    Assert.Equal(5, Convert.ToInt32(r["USUASAL"], CultureInfo.InvariantCulture));
                    Assert.True(r.IsDBNull(r.GetOrdinal("FECHAMOD")));
                    Assert.Equal(0, Convert.ToInt32(r["USUAMOD"], CultureInfo.InvariantCulture));
                }

                // 4. Anular ticket y validar NETO = 0 + ESTADOMOP intacto
                await _repo.SetAnnulledAsync(ep, 2742, TicketStorageLocation.DbPesajes, true, "Anulado compat", 5);

                // 5. Ejecutar consulta REAL exacta de WMGestion (TdmQueries.QryPesajes con DBESTPESAJEMOP.ESTADO = PJ.ESTADOMOP)
                // Si ESTADOMOP fuera '', Firebird lanzaría FbException: conversion error from string "".
                const string wmGestionQryPesajes = """
                    SELECT
                      (SELECT DESCRIP FROM DBESTPESAJEMOP PM WHERE PM.ESTADO = PJ.ESTADOMOP) AS NMESTADOMOP,
                      PJ.FLPESAJE, PJ.PATENTE, PJ.BRUTO, PJ.TARA, PJ.NETO, PJ.ESTADOMOP, PJ.ANULADO
                    FROM DBPESAJES PJ
                    ORDER BY PJ.FLPESAJE DESC
                    """;
                List<int> foliosWm = [];
                await using (FbCommand wmCmd = new(wmGestionQryPesajes, rawConn))
                await using (FbDataReader wmRd = await wmCmd.ExecuteReaderAsync())
                {
                    while (await wmRd.ReadAsync())
                    {
                        int fl = Convert.ToInt32(wmRd["FLPESAJE"], CultureInfo.InvariantCulture);
                        foliosWm.Add(fl);
                        if (fl == 2742)
                        {
                            Assert.Equal(0, Convert.ToInt32(wmRd["NETO"], CultureInfo.InvariantCulture));
                            Assert.Equal("1", wmRd["ANULADO"].ToString());
                        }
                    }
                }
                Assert.Contains(2740, foliosWm);
                Assert.Contains(2741, foliosWm);
                Assert.Contains(2742, foliosWm);
            }

            // 6. Probar creación de índices no destructivos sobre el esquema WMDBSPC + búsqueda indexada
            await using (FbConnection idxConn = new(cs))
            {
                await idxConn.OpenAsync();
                foreach (string ddl in new[]
                {
                    "CREATE DESCENDING INDEX IDX_DBPESAJES_FL_DESC ON DBPESAJES (FLPESAJE)",
                    "CREATE INDEX IDX_DBPESAJES_FECHAING ON DBPESAJES (FECHAING)",
                    "CREATE INDEX IDX_DBESTPESAJEMOP_EST ON DBESTPESAJEMOP (ESTADO)"
                })
                {
                    await using FbCommand c = new(ddl, idxConn);
                    await c.ExecuteNonQueryAsync();
                }
            }

            IReadOnlyList<TicketPesajeRecord> searchAll = await _repo.SearchTicketsAsync(ep, new TicketFilterCriteria { MaxRows = 50 });
            Assert.True(searchAll.Count >= 3);
        }
        finally
        {
            CleanupDatabase(ep);
        }
    }

    private static FirebirdEndpointConfig CreateLocalEndpoint(string dbPath, PlantKind plant, FirebirdSchemaKind schema) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Plant = plant,
        SchemaKind = schema,
        Nombre = $"Test {plant}",
        ServidorIp = "127.0.0.1",
        Puerto = 3050,
        RutaArchivo = dbPath,
        Usuario = "SYSDBA",
        Password = "masterkey"
    };

    private static async Task<bool> CanCreateLocalDatabaseAsync()
    {
        try
        {
            using TcpClient tcp = new();
            await tcp.ConnectAsync("127.0.0.1", 3050).WaitAsync(TimeSpan.FromMilliseconds(800));
            return tcp.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static async Task CreateAndSeedWmdbspcAsync(FirebirdEndpointConfig ep)
    {
        string cs = FirebirdTicketRepository.BuildConnectionString(ep, pooling: false);
        FbConnection.CreateDatabase(cs, overwrite: true);

        await using FbConnection conn = new(cs);
        await conn.OpenAsync();
        string[] ddl =
        [
            "CREATE TABLE DBBASCULAS (BASCULA SMALLINT, DESCRIP VARCHAR(25), FLPESAJEMOP INTEGER, NROINST VARCHAR(10), RUT VARCHAR(12), NOMBRE VARCHAR(30), DIRECCION VARCHAR(30), FOLIO INTEGER, USUAING SMALLINT, USUAMOD SMALLINT)",
            "CREATE TABLE DBCLIENTES (RUT VARCHAR(10), DIGITO VARCHAR(1), NOMBRE VARCHAR(40), DIRECCION VARCHAR(40), GIRO VARCHAR(30), COMUNA VARCHAR(40), CIUDAD VARCHAR(20), TELEFONO VARCHAR(20), FAX VARCHAR(20), CASILLA VARCHAR(20), USUAING SMALLINT, USUAMOD SMALLINT)",
            "CREATE TABLE DBPRODUCTOS (PRODUCTO VARCHAR(10), DESCRIP VARCHAR(40), USUAING SMALLINT, USUAMOD SMALLINT)",
            "CREATE TABLE DBTRANSP (TRANSP VARCHAR(10), DIGITO VARCHAR(1), NOMBRE VARCHAR(35), DIRECCION VARCHAR(35), CIUDAD VARCHAR(20), TELEFONO VARCHAR(20), USUAING SMALLINT, USUAMOD SMALLINT)",
            "CREATE TABLE DBCHOFERES (CHOFER VARCHAR(12), DIGITO VARCHAR(1), NOMBRE VARCHAR(35), USUAING SMALLINT, USUAMOD SMALLINT)",
            "CREATE TABLE DBCAMIONES (PATENTE VARCHAR(8), ACOPLADO VARCHAR(8), TRANSP VARCHAR(10), CHOFER VARCHAR(35), TARA INTEGER)",
            "CREATE TABLE DBORIGEN (ORIGEN VARCHAR(10), DESCRIP VARCHAR(30))",
            "CREATE TABLE DBDESTINOS (DESTINO VARCHAR(10), DESCRIP VARCHAR(30))",
            "CREATE TABLE DBTPESAJE (TPESAJE SMALLINT, DESCRIP VARCHAR(20))",
            "CREATE TABLE DBESTPESAJEMOP (ESTADO SMALLINT, DESCRIP VARCHAR(20))",
            "CREATE TABLE DBUSUARIOS (USUARIO SMALLINT, NOMBRE VARCHAR(20), CARGO VARCHAR(20), ACTIVO VARCHAR(1))",
            "CREATE TABLE DBFOLIOS (FLPESAJE INTEGER, FLPESAJEMOP INTEGER, FLUSUARIO INTEGER)",
            """
            CREATE TABLE DBPESAJES (
                FLPESAJE INTEGER, PATENTE VARCHAR(8), ACOPLADO VARCHAR(8), FLPESAJEMOP INTEGER,
                PRODUCTO VARCHAR(10), CLIENTE VARCHAR(10), ORIGEN VARCHAR(10), DESTINO VARCHAR(10),
                GDESPACHO VARCHAR(50), NETOINF INTEGER, FECHAING TIMESTAMP, HORAING VARCHAR(5),
                FECHASAL TIMESTAMP, HORASAL VARCHAR(5), FECHAMOD TIMESTAMP, HORAMOD VARCHAR(5),
                BRUTO INTEGER, TARA INTEGER, NETO INTEGER, TMOP INTEGER, LARGO INTEGER, MAXBRUTO INTEGER,
                ESTADOMOP VARCHAR(1), CHOFER VARCHAR(12), TRASPASO VARCHAR(1), OBSERVA1 VARCHAR(50),
                OBSERVA2 VARCHAR(50), TRANSP VARCHAR(10), TARAREG VARCHAR(1), TPESAJE SMALLINT,
                SAVEDTOSERVER VARCHAR(1), USUAING SMALLINT, USUASAL SMALLINT, USUAMOD SMALLINT,
                USUADEL SMALLINT, ANULADO VARCHAR(1))
            """,
            """
            CREATE TABLE DBTRANSITO (
                FLPESAJE INTEGER, PATENTE VARCHAR(8), ACOPLADO VARCHAR(8),
                PRODUCTO VARCHAR(10), CLIENTE VARCHAR(10), ORIGEN VARCHAR(10), DESTINO VARCHAR(10),
                GDESPACHO VARCHAR(50), NETOINF INTEGER, FECHAING TIMESTAMP, HORAING VARCHAR(5),
                BRUTO INTEGER, TARA INTEGER, TMOP INTEGER, LARGO INTEGER, MAXBRUTO INTEGER,
                CHOFER VARCHAR(12), OBSERVA1 VARCHAR(50), TRANSP VARCHAR(10), TPESAJE SMALLINT,
                SAVEDTOSERVER VARCHAR(1), USUAING SMALLINT, TRASPASO VARCHAR(1))
            """,
            "INSERT INTO DBBASCULAS VALUES (1, 'BASCULA 1', 1, '1', '1', 'CAMBIASO HNOS S.A.C', 'VIRGINIA BRAVO 655 BOD. VICKY', 2741, 14, 14)",
            "INSERT INTO DBCLIENTES VALUES ('89201400', '5', 'ENV. IMPRESOS CORDILLERA SPA', 'DIR', 'GIRO', 'COMUNA', 'SANTIAGO', '0', '', '', 14, 0)",
            "INSERT INTO DBPRODUCTOS VALUES ('5300000009', 'SCRAP MIX SUPERMERCADO', 14, 0)",
            "INSERT INTO DBTRANSP VALUES ('17050099', '1', 'CRISTOFER MARTINEZ', '', '', '', 14, 0)",
            "INSERT INTO DBORIGEN VALUES ('1', 'BOD. VICKY')",
            "INSERT INTO DBDESTINOS VALUES ('11', 'BOD. VICKY')",
            "INSERT INTO DBTPESAJE VALUES (1, 'Recepcion de carga')",
            "INSERT INTO DBTPESAJE VALUES (2, 'Despacho de Carga')",
            "INSERT INTO DBESTPESAJEMOP VALUES (1, 'Dentro de Norma')",
            "INSERT INTO DBESTPESAJEMOP VALUES (2, 'Fuera de Norma')",
            "INSERT INTO DBUSUARIOS VALUES (14, 'CARLOS VALDIVIA', 'SUPERVISOR', '1')",
            "INSERT INTO DBFOLIOS VALUES (2741, 1, 17)",
            "INSERT INTO DBPESAJES VALUES (2740, 'CHHW80', '', 0, '5300000009', '89201400', '1', '11', '', 0, '2026-11-27', '08:41', '2026-11-27', '09:38', NULL, NULL, 30440, 14990, 15450, 0, 0, 0, '0', '', NULL, 'GUIA  1333023 / P. ALTO / 51 FARDOS', '', '17050099', NULL, 1, NULL, 14, 14, 0, 0, '0')"
        ];

        foreach (string stmt in ddl)
        {
            await using FbCommand cmd = new(stmt, conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static async Task CreateAndSeedPwarehouseAsync(FirebirdEndpointConfig ep)
    {
        string cs = FirebirdTicketRepository.BuildConnectionString(ep, pooling: false);
        FbConnection.CreateDatabase(cs, overwrite: true);

        await using FbConnection conn = new(cs);
        await conn.OpenAsync();
        string[] ddl =
        [
            "CREATE TABLE CLI_PROV (RUT VARCHAR(14) NOT NULL PRIMARY KEY, NOMBRE VARCHAR(50))",
            "CREATE TABLE PRODUCTOS (CDGPRODUCTO VARCHAR(14) NOT NULL PRIMARY KEY, GTIN14 VARCHAR(1), PRODUCTO VARCHAR(50), UNIDAD VARCHAR(10))",
            "CREATE TABLE PARAMETROS (IDPSJ INTEGER NOT NULL PRIMARY KEY)",
            "CREATE TABLE USUARIOS (CODIGOUSR VARCHAR(6) NOT NULL PRIMARY KEY, NOMBREUSR VARCHAR(30))",
            "CREATE TABLE PESAJES (IDPSJ BIGINT NOT NULL PRIMARY KEY, TOTALNETO NUMERIC(18,2), TIPO VARCHAR(1), USR VARCHAR(6), PATENTE VARCHAR(7), CONDUCTOR VARCHAR(50), ESTADO SMALLINT, FECHA TIMESTAMP, ENCARGADOPESAJE VARCHAR(6))",
            "CREATE TABLE PESAJES_ITEMS (IDPSJ BIGINT NOT NULL, ITEM INTEGER NOT NULL, FECHA TIMESTAMP, RUT VARCHAR(14), CDGDIRECCION VARCHAR(10), CDGPRODUCTO VARCHAR(14), CANTIDAD INTEGER, GUIA VARCHAR(10), BRUTO NUMERIC(18,2), OBSERVACIONES BLOB SUB_TYPE 0, ESTADO VARCHAR(1), UNIDAD VARCHAR(4), PRIMARY KEY (IDPSJ, ITEM))",
            "INSERT INTO CLI_PROV VALUES ('76064160-K', 'CLIENTE TALCAHUANO')",
            "INSERT INTO PRODUCTOS VALUES ('5301001000', 'N', 'SCRAP PESQUERA COLOR PRE LAVADO', 'kg')",
            "INSERT INTO PARAMETROS VALUES (1041)",
            "INSERT INTO USUARIOS VALUES ('acTHNO', 'OPERADOR TALCAHUANO')",
            "INSERT INTO PESAJES VALUES (1041, 2803, 'R', 'acTHNO', 'GX-2827', 'GABRIEL ORELLANA', 1, '2026-08-31 15:26:34', 'acTHNO')",
            "INSERT INTO PESAJES_ITEMS VALUES (1041, 1, '2026-08-31 15:07:19', '76064160-K', '', '5301001000', 1, '9981', 12803, NULL, '', 'kg')"
        ];

        foreach (string stmt in ddl)
        {
            await using FbCommand cmd = new(stmt, conn);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static void CleanupDatabase(FirebirdEndpointConfig ep)
    {
        FbConnection.ClearAllPools();
        if (File.Exists(ep.RutaArchivo))
        {
            try { File.Delete(ep.RutaArchivo); } catch { /* Best effort */ }
        }
    }
}
