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
        Assert.Equal((double)expectedNov30, realWb.Worksheet("ANALISIS DE PROVEEDORES").Cell("K12").GetDouble());
        Assert.Equal(0d, realWb.Worksheet("ANALISIS DE PROVEEDORES").Cell("K13").GetDouble());
        Assert.Equal((double)expectedNov30, realWb.Worksheet("RESUMEN DE COMPRAS").Cell("D12").GetDouble());
        Assert.Equal(0d, realWb.Worksheet("RESUMEN DE COMPRAS").Cell("B18").GetDouble());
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
}
