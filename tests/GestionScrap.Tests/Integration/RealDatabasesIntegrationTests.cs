using System.Globalization;
using System.Net.Sockets;
using System.Text;
using FirebirdSql.Data.FirebirdClient;
using GestionScrap.Application.DTOs;
using GestionScrap.Application.Services;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.ValueObjects;
using GestionScrap.Infrastructure.Configuration;
using GestionScrap.Infrastructure.Export;
using GestionScrap.Infrastructure.Firebird;
using GestionScrap.Infrastructure.Migration;
using GestionScrap.Infrastructure.Persistence;

namespace GestionScrap.Tests.Integration;

public sealed class RealDatabasesIntegrationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SqliteScrapRepository _repo;
    private readonly SecuritySessionService _auth;
    private readonly ScrapApplicationService _app;

    public RealDatabasesIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GestionScrap_RealDb_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        string dbPath = Path.Combine(_tempDir, "real_import_test.db");

        _repo = new SqliteScrapRepository(dbPath);
        _repo.InitializeAsync().GetAwaiter().GetResult();
        _auth = new SecuritySessionService(_repo);
        _app = new ScrapApplicationService(
            _repo,
            _auth,
            new FirebirdSyncService(),
            new ClosedXmlExcelExportService(),
            new MdbMigrationService(_repo));
    }

    public void Dispose()
    {
        _repo.Dispose();
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Ignorar limpieza temporal
            }
        }
    }

    [Fact]
    public async Task FirebirdWmdbspcPlacilla2_ImportsRealDataCleanlyWhenServerReachable()
    {
        await _auth.LoginAsync("barriagada", "Cambias0");
        FirebirdPlantaEndpoint ep = AppSettingsStore.CreateDefaultEndpoints().First(e => e.Planta == Planta.Santiago);

        var connTest = await _app.TestFirebirdConnectionAsync(ep);
        if (!connTest.Success)
        {
            // En entornos sin acceso a intranet 192.168.2.56 (ej. CI remoto), no fallar por red externa
            return;
        }

        Assert.True(connTest.PesajesCount > 2000);

        FirebirdExtractPackage pkg = await _app.QueryFirebirdPackageAsync(ep, null, null, allowFallbackDemo: false);
        Assert.False(pkg.UsedSimulatedFallback);
        Assert.True(pkg.Pesajes.Count > 2000);
        Assert.True(pkg.Clientes.Count > 200);
        Assert.True(pkg.Productos.Count >= 45);
        Assert.Contains(pkg.Pesajes, p => p.Observacion.Contains("VIÑA", StringComparison.OrdinalIgnoreCase));

        var imp = await _app.ImportFirebirdPackageAsync(Planta.Santiago, pkg);
        Assert.Equal(pkg.Pesajes.Count, imp.ImportedPesajes + imp.Duplicates);
        Assert.True(imp.ImportedPesajes > 2000);

        // Segunda pasada es 100% idempotente
        var imp2 = await _app.ImportFirebirdPackageAsync(Planta.Santiago, pkg);
        Assert.Equal(0, imp2.ImportedPesajes);
        Assert.Equal(pkg.Pesajes.Count, imp2.Duplicates);

        // Verificar los 3 reportes reales sobre datos importados de WMDBSPC.GDB
        InformeResumenDto res = await _app.GetInformeResumenAsync(Planta.Santiago, null, new DateOnly(2024, 1, 1), DateOnly.FromDateTime(DateTime.Today));
        Assert.True(res.TotalKilos > 20_000_000);

        AnalisisProveedoresResultDto prov = await _app.GetAnalisisProveedoresAsync(Planta.Santiago, new DateOnly(2024, 1, 1), DateOnly.FromDateTime(DateTime.Today));
        Assert.True(prov.TotalProveedoresActivos > 20);
        Assert.Equal("A", prov.Ranking[0].ClaseAbc);

        // Verificar conciliación dinámica 1-a-1 frente a origen WMDBSPC.GDB (corte 29/11 y cierre 30/11 + 4 hojas Excel)
        long expectedOct = pkg.Pesajes
            .Where(p => p.TipoPesajeRaw == "1" && p.FechaIngreso >= new DateOnly(2026, 10, 1) && p.FechaIngreso <= new DateOnly(2026, 10, 31))
            .Sum(p => p.PesoNeto);
        long expectedNov29 = pkg.Pesajes
            .Where(p => p.TipoPesajeRaw == "1" && p.FechaIngreso >= new DateOnly(2026, 11, 1) && p.FechaIngreso <= new DateOnly(2026, 11, 29))
            .Sum(p => p.PesoNeto);
        long expectedGiaierNov29 = pkg.Pesajes
            .Where(p => p.FechaIngreso >= new DateOnly(2026, 11, 1) && p.FechaIngreso <= new DateOnly(2026, 11, 29) && p.NomCliente.Contains("GIAIER", StringComparison.OrdinalIgnoreCase))
            .Sum(p => p.PesoNeto);

        AvanceRecepcionScrapDto avanceNov = await _app.GetAvanceRecepcionScrapAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 29), Planta.Santiago);
        Assert.Equal(expectedNov29, avanceNov.TotalCorteActual);
        Assert.Equal(expectedOct, avanceNov.TotalMesAnterior);
        Assert.Equal(expectedGiaierNov29, avanceNov.TotalGiaierKilos);
        Assert.Equal(6, avanceNov.ResumenMateriales.Count);
        Assert.Equal(avanceNov.TotalCorteActual, avanceNov.ResumenMateriales.Sum(m => m.KilosTotalPlanta));
        Assert.Equal(avanceNov.TotalCorteActual, avanceNov.ProveedoresPorBloque.Sum(p => p.KilosAcumuladoCorte));
        Assert.Equal(avanceNov.TotalCorteActual, avanceNov.DetalleBodegaVicky.Sum(v => v.Kilos));

        long expectedNov30 = pkg.Pesajes
            .Where(p => p.TipoPesajeRaw == "1" && p.FechaIngreso >= new DateOnly(2026, 11, 1) && p.FechaIngreso <= new DateOnly(2026, 11, 30))
            .Sum(p => p.PesoNeto);
        long expectedGiaierNov30 = pkg.Pesajes
            .Where(p => p.FechaIngreso >= new DateOnly(2026, 11, 1) && p.FechaIngreso <= new DateOnly(2026, 11, 30) && p.NomCliente.Contains("GIAIER", StringComparison.OrdinalIgnoreCase))
            .Sum(p => p.PesoNeto);

        AvanceRecepcionScrapDto cierreNov = await _app.GetAvanceRecepcionScrapAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), Planta.Santiago);
        Assert.Equal(expectedNov30, cierreNov.TotalCorteActual);
        Assert.Equal(expectedOct, cierreNov.TotalMesAnterior);
        Assert.Equal(expectedGiaierNov30, cierreNov.TotalGiaierKilos);
        Assert.Equal(6, cierreNov.ResumenMateriales.Count);
        Assert.Equal(cierreNov.TotalCorteActual, cierreNov.ResumenMateriales.Sum(m => m.KilosTotalPlanta));
        Assert.Equal(cierreNov.TotalCorteActual, cierreNov.ProveedoresPorBloque.Sum(p => p.KilosAcumuladoCorte));
        Assert.Equal(cierreNov.TotalCorteActual, cierreNov.DetalleBodegaVicky.Sum(v => v.Kilos));

        string realXlsx = Path.Combine(_tempDir, "INFORME_RECEPCION_SCRAP_NOVIEMBRE_2026.xlsx");
        _app.ExportAvanceRecepcionScrap(realXlsx, cierreNov);
        using ClosedXML.Excel.XLWorkbook realWb = new(realXlsx);
        realWb.RecalculateAllFormulas();
        Assert.Equal(4, realWb.Worksheets.Count);
        Assert.True(realWb.Worksheet("ANALISIS DE PROVEEDORES").Pictures.Count >= 1);
        Assert.True(realWb.Worksheet("RESUMEN DE COMPRAS").Pictures.Count >= 1);
        Assert.DoesNotContain(realWb.Worksheet("ANALISIS DE PROVEEDORES").CellsUsed(), c => c.GetString().Contains("Avance Día", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((double)expectedNov30, realWb.Worksheet("ANALISIS DE PROVEEDORES").Cell("J12").GetDouble());
        Assert.Equal((double)expectedOct, realWb.Worksheet("RESUMEN DE COMPRAS").Cell("C12").GetDouble());
        Assert.Equal((double)expectedNov30, realWb.Worksheet("RESUMEN DE COMPRAS").Cell("D12").GetDouble());
        Assert.Contains(realWb.Worksheet("BOD. VICKY").CellsUsed(), c => c.HasFormula && c.FormulaA1.Contains("SUBTOTAL(9,", StringComparison.OrdinalIgnoreCase) && Math.Abs(c.GetDouble() - expectedNov30) < 0.01);
        Assert.Contains(realWb.Worksheet("PROCESADORA GIAIER SPA").CellsUsed(), c => c.HasFormula && c.FormulaA1.Contains("SUBTOTAL(9,", StringComparison.OrdinalIgnoreCase) && Math.Abs(c.GetDouble() - expectedGiaierNov30) < 0.01);
    }

    [Fact]
    public async Task AccessMdbMigration_MissingFileThrowsAndRealMdbImportsWhenAvailable()
    {
        await _auth.LoginAsync("barriagada", "Cambias0");
        await Assert.ThrowsAsync<FileNotFoundException>(() => _app.ImportFromAccessMdbAsync(Path.Combine(_tempDir, "inexistente.mdb")));

        string legacyMdb = @"D:\archivos qlabel\IMPORTADOR PESAJES\BD_SCRAP.mdb";
        if (!File.Exists(legacyMdb))
        {
            return;
        }

        var res = await _app.ImportFromAccessMdbAsync(legacyMdb);
        Assert.True(res.PesajesImported > 0);
        Assert.True(res.ClientesImported > 0);
        Assert.True(res.ProductosImported > 0);
    }

    [Fact]
    public async Task FirebirdRealServers_DryRunRollbackAndFolioSyncPreview_AllThreePlantsWhenReachable()
    {
        await _auth.LoginAsync("barriagada", "Cambias0");
        FirebirdSyncService fbSvc = new();
        AppSettings settings = new()
        {
            SqliteDatabasePath = _repo.DatabasePath,
            FirebirdEndpoints = AppSettingsStore.CreateDefaultEndpoints()
        };

        EnterpriseApplicationService enterprise = new(
            _repo,
            _repo,
            _auth,
            new ClosedXmlExcelExportService(),
            null,
            fbSvc,
            settings,
            _app);

        string dv = RutChileno.ComputeDv("76218764");
        string validRut = $"76218764-{dv}";
        await enterprise.SaveEntidadComercialAsync(new Cliente
        {
            Rut = validRut,
            RazonSocial = "SOCIEDAD RECICLAJE G Y G Ltda.",
            Ciudad = "LIMACHE",
            EsProveedor = true,
            EsCliente = true
        });
        await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "HK-WK-38" });

        foreach (FirebirdPlantaEndpoint ep in settings.FirebirdEndpoints)
        {
            FirebirdFolioSnapshot snap = await fbSvc.GetRemoteFolioSnapshotAsync(ep);
            if (!snap.Reachable)
            {
                // Entorno sin intranet corporativa: no fallar por red externa
                continue;
            }

            Assert.True(snap.NextRecommendedFolio > snap.MaxPesajeFolio);

            PesajePreCreatePreviewDto preview = await enterprise.PreviewPesajeWithDualProbeAsync(
                new PesajeRegistroRequestDto
                {
                    Planta = ep.Planta,
                    TipoPesaje = TipoPesaje.RecepcionCarga,
                    Patente = "HK-WK-38",
                    CodProducto = "5301001000",
                    RutEntidad = validRut,
                    PesoBruto = 25000,
                    PesoTara = 10000,
                    FechaIngreso = new DateOnly(2026, 12, 9),
                    HoraIngreso = new TimeOnly(10, 15),
                    FechaSalida = new DateOnly(2026, 12, 9),
                    HoraSalida = new TimeOnly(10, 30),
                    Observacion = "PRUEBA DRY-RUN ROLLBACK SIN ESCRITURA",
                    SincronizarConFirebird = true
                },
                FirebirdWriteOperation.CreateCompleted);

            string diag = $"{ep.Planta} -> {preview.SummaryMessage} || " +
                string.Join(" | ", preview.Checks.Select(c => $"{c.Etapa}[{c.EstadoTexto}]: {c.Detalle}"));
            Assert.True(preview.SqliteDryRunPassed, diag);
            Assert.True(preview.FirebirdConnected, diag);
            Assert.True(preview.FirebirdDryRunPassed, diag);
            Assert.True(preview.ReadyToCommitDualSync, diag);
            Assert.Equal(snap.NextRecommendedFolio, preview.SynchronizedAssignedFolio);
            Assert.Equal(snap.NextRecommendedFolio + 1, preview.SynchronizedPostFolio);

            // Probar también Dry-Run de 1ª Medición (DBTRANSITO en WMDBSPC / PESAJES ESTADO=0 en Talcahuano)
            PesajePreCreatePreviewDto preview2Step = await enterprise.PreviewPesajeWithDualProbeAsync(
                new PesajeRegistroRequestDto
                {
                    Planta = ep.Planta,
                    TipoPesaje = TipoPesaje.EntradaSalida,
                    Patente = "HK-WK-38",
                    CodProducto = "5301001000",
                    RutEntidad = validRut,
                    PrimeraMedicionKg = 30000,
                    FechaIngreso = new DateOnly(2026, 12, 9),
                    HoraIngreso = new TimeOnly(10, 20),
                    SincronizarConFirebird = true
                },
                FirebirdWriteOperation.CreatePendingTwoStep);

            Assert.True(preview2Step.SqliteDryRunPassed, preview2Step.SummaryMessage);
            Assert.True(preview2Step.FirebirdDryRunPassed, preview2Step.SummaryMessage);
            Assert.True(preview2Step.ReadyToCommitDualSync, preview2Step.SummaryMessage);

            // Confirmar 0 filas persistidas ni incremento real de contador tras ROLLBACK
            FirebirdFolioSnapshot snapAfter = await fbSvc.GetRemoteFolioSnapshotAsync(ep);
            Assert.Equal(snap.MaxPesajeFolio, snapAfter.MaxPesajeFolio);
            Assert.Equal(snap.CounterNextFolio, snapAfter.CounterNextFolio);
            Assert.Empty(await _repo.GetPesajesAsync(ep.Planta));
        }
    }

    [Fact]
    public async Task FirebirdSyncService_DualSyncWmdbspc_CompatibleWithPlacilla2AndWmGestion()
    {
        try
        {
            using TcpClient tcp = new();
            await tcp.ConnectAsync("127.0.0.1", 3050).WaitAsync(TimeSpan.FromMilliseconds(800));
            if (!tcp.Connected)
            {
                return;
            }
        }
        catch
        {
            return;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string dbPath = Path.Combine(_tempDir, $"gs_wmdbspc_{Guid.NewGuid():N}.fdb");
        FirebirdPlantaEndpoint ep = new()
        {
            Planta = Planta.Santiago,
            ServidorIp = "127.0.0.1",
            Puerto = 3050,
            RutaArchivo = dbPath,
            Usuario = "SYSDBA",
            Password = "masterkey"
        };

        try
        {
            string cs = FirebirdSyncService.BuildConnectionString(ep);
            FbConnection.CreateDatabase(cs, overwrite: true);
            await using (FbConnection conn = new(cs))
            {
                await conn.OpenAsync();
                string[] ddl =
                [
                    "CREATE TABLE DBCLIENTES (RUT VARCHAR(10), DIGITO VARCHAR(1), NOMBRE VARCHAR(40), DIRECCION VARCHAR(40), GIRO VARCHAR(30), COMUNA VARCHAR(40), CIUDAD VARCHAR(20), TELEFONO VARCHAR(20), FAX VARCHAR(20), CASILLA VARCHAR(20), USUAING SMALLINT, USUAMOD SMALLINT)",
                    "CREATE TABLE DBPRODUCTOS (PRODUCTO VARCHAR(10), DESCRIP VARCHAR(40), USUAING SMALLINT, USUAMOD SMALLINT)",
                    "CREATE TABLE DBTRANSP (TRANSP VARCHAR(10), DIGITO VARCHAR(1), NOMBRE VARCHAR(35), DIRECCION VARCHAR(35), CIUDAD VARCHAR(20), TELEFONO VARCHAR(20), USUAING SMALLINT, USUAMOD SMALLINT)",
                    "CREATE TABLE DBORIGEN (ORIGEN VARCHAR(10), DESCRIP VARCHAR(30))",
                    "CREATE TABLE DBDESTINOS (DESTINO VARCHAR(10), DESCRIP VARCHAR(30))",
                    "CREATE TABLE DBUSUARIOS (USUARIO SMALLINT, NOMBRE VARCHAR(20), CARGO VARCHAR(20), ACTIVO VARCHAR(1))",
                    "CREATE TABLE DBFOLIOS (FLPESAJE INTEGER, FLPESAJEMOP INTEGER, FLUSUARIO INTEGER)",
                    "CREATE TABLE DBESTPESAJEMOP (ESTADO SMALLINT, DESCRIP VARCHAR(20))",
                    "CREATE TABLE DBPESAJES (FLPESAJE INTEGER, PATENTE VARCHAR(8), ACOPLADO VARCHAR(8), FLPESAJEMOP INTEGER, PRODUCTO VARCHAR(10), CLIENTE VARCHAR(10), ORIGEN VARCHAR(10), DESTINO VARCHAR(10), GDESPACHO VARCHAR(50), NETOINF INTEGER, FECHAING TIMESTAMP, HORAING VARCHAR(5), FECHASAL TIMESTAMP, HORASAL VARCHAR(5), FECHAMOD TIMESTAMP, HORAMOD VARCHAR(5), BRUTO INTEGER, TARA INTEGER, NETO INTEGER, TMOP INTEGER, LARGO INTEGER, MAXBRUTO INTEGER, ESTADOMOP VARCHAR(1), CHOFER VARCHAR(12), TRASPASO VARCHAR(1), OBSERVA1 VARCHAR(50), OBSERVA2 VARCHAR(50), TRANSP VARCHAR(10), TARAREG VARCHAR(1), TPESAJE SMALLINT, SAVEDTOSERVER VARCHAR(1), USUAING SMALLINT, USUASAL SMALLINT, USUAMOD SMALLINT, USUADEL SMALLINT, ANULADO VARCHAR(1))",
                    "CREATE TABLE DBTRANSITO (FLPESAJE INTEGER, PATENTE VARCHAR(8), ACOPLADO VARCHAR(8), PRODUCTO VARCHAR(10), CLIENTE VARCHAR(10), ORIGEN VARCHAR(10), DESTINO VARCHAR(10), GDESPACHO VARCHAR(50), NETOINF INTEGER, FECHAING TIMESTAMP, HORAING VARCHAR(5), BRUTO INTEGER, TARA INTEGER, TMOP INTEGER, LARGO INTEGER, MAXBRUTO INTEGER, CHOFER VARCHAR(12), OBSERVA1 VARCHAR(50), TRANSP VARCHAR(10), TPESAJE SMALLINT, SAVEDTOSERVER VARCHAR(1), USUAING SMALLINT, TRASPASO VARCHAR(1))",
                    "INSERT INTO DBORIGEN VALUES ('1', 'BOD. VICKY')",
                    "INSERT INTO DBDESTINOS VALUES ('11', 'BOD. VICKY')",
                    "INSERT INTO DBUSUARIOS VALUES (5, 'OPERADOR 5', 'OP', '1')",
                    "INSERT INTO DBFOLIOS VALUES (2780, 1, 17)",
                    "INSERT INTO DBESTPESAJEMOP VALUES (1, 'Dentro de Norma')",
                    "INSERT INTO DBESTPESAJEMOP VALUES (2, 'Fuera de Norma')"
                ];
                foreach (string s in ddl)
                {
                    await using FbCommand c = new(s, conn);
                    await c.ExecuteNonQueryAsync();
                }
            }

            FirebirdSyncService svc = new();
            Pesaje pesaje = new()
            {
                Planta = Planta.Santiago,
                Folio = 2780,
                Patente = "GS9988",
                RutCliente = "77774598-5",
                NomCliente = "TRANSPORTES CAÑERÍA LTDA",
                CodProducto = "5301002001",
                NomProducto = "CARTÓN CORRUGADO",
                TipoPesaje = TipoPesaje.RecepcionCarga,
                Origen = "1",
                Destino = "11",
                PesoBruto = 25000,
                PesoTara = 10000,
                PesoNeto = 15000,
                FechaIngreso = new DateOnly(2026, 12, 10),
                HoraIngreso = new TimeOnly(9, 0),
                FechaSalida = new DateOnly(2026, 12, 10),
                HoraSalida = new TimeOnly(9, 15),
                Observacion = "INGRESO PEÑALOLÉN",
                Operador = "5",
                Estado = EstadoPesaje.Confirmado
            };

            FirebirdPesajeSyncResult wr = await svc.SyncPesajeAsync(
                ep,
                pesaje,
                new Cliente { Rut = "77774598", Digito = "5", Nombre = "TRANSPORTES CAÑERÍA LTDA" },
                new Producto { Codigo = "5301002001", Nombre = "CARTÓN CORRUGADO", Descripcion = "CARTÓN CORRUGADO", Grupo = "CARTON" },
                FirebirdWriteOperation.CreateCompleted,
                actor: "5");
            Assert.True(wr.Success, wr.Message);
            Assert.Equal(2781, wr.FirebirdNextFolioAfter);

            await using FbConnection chk = new(cs);
            await chk.OpenAsync();
            const string wmSql = "SELECT (SELECT DESCRIP FROM DBESTPESAJEMOP PM WHERE PM.ESTADO = PJ.ESTADOMOP), PJ.FLPESAJE, PJ.ESTADOMOP, PJ.TRASPASO, PJ.TARAREG, PJ.SAVEDTOSERVER, PJ.FECHAMOD, PJ.USUAMOD, PJ.NETO, PJ.OBSERVA1 FROM DBPESAJES PJ WHERE PJ.FLPESAJE = 2780";
            await using FbCommand wmCmd = new(wmSql, chk);
            await using FbDataReader rd = await wmCmd.ExecuteReaderAsync();
            Assert.True(await rd.ReadAsync());
            Assert.Equal("0", rd["ESTADOMOP"].ToString());
            Assert.True(rd.IsDBNull(rd.GetOrdinal("TRASPASO")));
            Assert.True(rd.IsDBNull(rd.GetOrdinal("TARAREG")));
            Assert.True(rd.IsDBNull(rd.GetOrdinal("SAVEDTOSERVER")));
            Assert.True(rd.IsDBNull(rd.GetOrdinal("FECHAMOD")));
            Assert.Equal(0, Convert.ToInt32(rd["USUAMOD"], CultureInfo.InvariantCulture));
            Assert.Contains("PEÑALOLÉN", rd["OBSERVA1"].ToString(), StringComparison.Ordinal);

            // Anular y confirmar NETO = 0 sin corromper ESTADOMOP
            Pesaje pesajeAnul = new()
            {
                Planta = Planta.Santiago,
                Folio = 2780,
                Patente = "GS9988",
                RutCliente = "77774598-5",
                NomCliente = "TRANSPORTES CAÑERÍA LTDA",
                CodProducto = "5301002001",
                NomProducto = "CARTÓN CORRUGADO",
                TipoPesaje = TipoPesaje.RecepcionCarga,
                Origen = "1",
                Destino = "11",
                PesoBruto = 25000,
                PesoTara = 10000,
                PesoNeto = 0,
                FechaIngreso = new DateOnly(2026, 12, 10),
                HoraIngreso = new TimeOnly(9, 0),
                FechaSalida = new DateOnly(2026, 12, 10),
                HoraSalida = new TimeOnly(9, 15),
                Observacion = "INGRESO PEÑALOLÉN",
                Operador = "5",
                Estado = EstadoPesaje.Anulado,
                MotivoAjusteOAnulacion = "ANULADO PRUEBA COMPAT"
            };
            FirebirdPesajeSyncResult annulRes = await svc.SyncPesajeAsync(ep, pesajeAnul, null, null, FirebirdWriteOperation.AnnulExisting, actor: "5");
            Assert.True(annulRes.Success, annulRes.Message);

            await using FbCommand wmCmdAnul = new(wmSql, chk);
            await using FbDataReader rdAnul = await wmCmdAnul.ExecuteReaderAsync();
            Assert.True(await rdAnul.ReadAsync());
            Assert.Equal("0", rdAnul["ESTADOMOP"].ToString());
            Assert.Equal(0, Convert.ToInt32(rdAnul["NETO"], CultureInfo.InvariantCulture));
        }
        finally
        {
            FbConnection.ClearAllPools();
        }
    }
}
