using GestionScrap.Application.DTOs;
using GestionScrap.Application.Services;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;
using GestionScrap.Domain.ValueObjects;
using GestionScrap.Infrastructure.Export;
using GestionScrap.Infrastructure.Firebird;
using GestionScrap.Infrastructure.Migration;
using GestionScrap.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace GestionScrap.Tests.Integration;

/// <summary>
/// Suite integral CRM + ERP + Pesajes Industriales (1 y 2 mediciones) + Flota + Inventario Ledger +
/// Informes Multi-Selección y Validaciones de Regresión v5.0.0.
/// </summary>
public sealed class EnterpriseCrmErpWeighingTests : IDisposable
{
    private readonly string _tempDir;

    public EnterpriseCrmErpWeighingTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GestionScrap_v5_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Limpieza temporal best-effort
            }
        }
    }

    private async Task<(SqliteScrapRepository Repo, SecuritySessionService Auth, ScrapApplicationService Scrap, EnterpriseApplicationService Enterprise)>
        CreateLoggedInEnvAsync(string dbName = "enterprise.db")
    {
        string dbPath = Path.Combine(_tempDir, dbName);
        SqliteScrapRepository repo = new(dbPath);
        await repo.InitializeAsync();
        SecuritySessionService auth = new(repo);
        var login = await auth.LoginAsync("barriagada", "Cambias0");
        Assert.True(login.Success, login.Message);

        ClosedXmlExcelExportService excel = new();
        ScrapApplicationService scrap = new(repo, auth, new FirebirdSyncService(), excel, new MdbMigrationService(repo), null, new PdfTicketExportService());
        EnterpriseApplicationService ent = new(repo, repo, auth, excel);
        return (repo, auth, scrap, ent);
    }

    [Fact]
    public void WeighingRules_EnforceStrictNetCalculationUnitsAndManualOverrideProtection()
    {
        // Cálculo exacto Neto = Bruto - Tara
        WeighingCalculationResult ok = WeighingRules.ValidateAndCalculateSingleStep(28500, 11200, unidadMedida: "kg", unidadMaterial: "KG");
        Assert.Equal(17300, ok.PesoNeto);
        Assert.Equal("KG", ok.UnidadMedida);
        Assert.False(ok.UsoAjusteManualAutorizado);

        // Pesos negativos rechazados
        Assert.Throws<ArgumentException>(() => WeighingRules.ValidateAndCalculateSingleStep(-100, 0));
        Assert.Throws<ArgumentException>(() => WeighingRules.ValidateAndCalculateSingleStep(1000, -50));

        // Bruto < Tara rechazado
        Assert.Throws<ArgumentException>(() => WeighingRules.ValidateAndCalculateSingleStep(5000, 6000));

        // Unidades inconsistentes rechazadas
        Assert.Throws<InvalidOperationException>(() => WeighingRules.ValidateAndCalculateSingleStep(10000, 2000, unidadMedida: "TON", unidadMaterial: "KG"));
        Assert.Throws<ArgumentException>(() => WeighingRules.NormalizeUnit("LIBRAS"));

        // Bloqueo de sobrescritura manual de peso neto sin autorización + motivo
        Assert.Throws<InvalidOperationException>(() =>
            WeighingRules.ValidateAndCalculateSingleStep(20000, 10000, pesoNetoManual: 9500, ajusteManualAutorizado: false));
        Assert.Throws<InvalidOperationException>(() =>
            WeighingRules.ValidateAndCalculateSingleStep(20000, 10000, pesoNetoManual: 9500, ajusteManualAutorizado: true, motivoAjuste: ""));

        // Ajuste manual autorizado con motivo sí permitido
        WeighingCalculationResult adj = WeighingRules.ValidateAndCalculateSingleStep(
            20000, 10000, pesoNetoManual: 9500, ajusteManualAutorizado: true, motivoAjuste: "Descuento humedad certificada 500 Kg");
        Assert.Equal(9500, adj.PesoNeto);
        Assert.True(adj.UsoAjusteManualAutorizado);

        // 2 mediciones: orden independiente (entrada cargado o vacío)
        WeighingCalculationResult twoStep = WeighingRules.ResolveTwoStepMeasurements(12000, 29400);
        Assert.Equal(29400, twoStep.PesoBruto);
        Assert.Equal(12000, twoStep.PesoTara);
        Assert.Equal(17400, twoStep.PesoNeto);
    }

    [Fact]
    public async Task CrmUnifiedEntity_PreventsDuplicateRuts_ValidatesMod11_AndProtectsHistory()
    {
        var (repo, _, _, enterprise) = await CreateLoggedInEnvAsync("crm.db");
        using (repo)
        {
            // RUT inválido (dígito verificador incorrecto) rechazado
            await Assert.ThrowsAsync<ArgumentException>(() => enterprise.SaveEntidadComercialAsync(new Cliente
            {
                Rut = "76218764-9",
                RazonSocial = "Empresa RUT Malo",
                EsProveedor = true,
                EsCliente = false
            }));

            // Crear como Proveedor (DV real para 76218764 es '5'? Calculemos dinámicamente con RutChileno.ComputeDv)
            string dv = RutChileno.ComputeDv("76218764");
            Cliente created = await enterprise.SaveEntidadComercialAsync(new Cliente
            {
                Rut = $"76.218.764-{dv}",
                RazonSocial = "Reciclajes del Pacífico SpA",
                Giro = "Reciclaje Industrial",
                Ciudad = "Valparaíso",
                EsCliente = false,
                EsProveedor = true
            });
            Assert.Equal(RolEntidadComercial.Proveedor, created.Rol);

            // Actualizar mismo RUT con otro formato para hacerlo Ambos -> NO debe duplicarse
            Cliente updated = await enterprise.SaveEntidadComercialAsync(new Cliente
            {
                Rut = $"76218764-{dv}",
                RazonSocial = "Reciclajes del Pacífico SpA",
                Ciudad = "Valparaíso",
                EsCliente = true,
                EsProveedor = true
            });
            Assert.Equal(RolEntidadComercial.Ambos, updated.Rol);

            IReadOnlyList<Cliente> matches = await enterprise.GetEntidadesComercialesAsync(search: "76218764");
            Assert.Single(matches);
            Assert.Equal(RolEntidadComercial.Ambos, matches[0].Rol);

            // Asociar documento comercial y consultar Ficha 360°
            await enterprise.SaveDocumentoAsync(new DocumentoAsociado
            {
                RutEntidad = updated.RutFormateado,
                TipoDocumento = "Contrato Comercial",
                NumeroDocumento = "CTR-2026-88"
            });

            EntidadComercialFichaDto ficha = await enterprise.GetEntidadFicha360Async(updated.RutFormateado);
            Assert.Single(ficha.Documentos);

            // Crear entidad temporal sin movimientos y eliminarla limpiamente
            string dvTemp = RutChileno.ComputeDv("77112233");
            Cliente temp = await enterprise.SaveEntidadComercialAsync(new Cliente
            {
                Rut = $"77112233-{dvTemp}",
                RazonSocial = "Temporal Sin Historia",
                EsCliente = true,
                EsProveedor = false
            });
            await enterprise.DeleteEntidadSafelyAsync(temp.RutFormateado);
            Assert.Empty(await enterprise.GetEntidadesComercialesAsync(search: "77112233"));
        }
    }

    [Fact]
    public async Task FleetVehicles_NormalizePlates_BlockDuplicates_AndRejectNonexistentVehicleInWeighing()
    {
        var (repo, _, _, enterprise) = await CreateLoggedInEnvAsync("fleet.db");
        using (repo)
        {
            Vehiculo v1 = await enterprise.SaveVehiculoAsync(new Vehiculo
            {
                PatenteOriginal = "ab-cd-12",
                TipoVehiculo = "Camión Tolva",
                CapacidadCargaKg = 25000
            });
            Assert.Equal("ABCD12", v1.PatenteNormalizada);
            Assert.Equal("AB-CD-12", v1.PatenteOriginal);

            // Intento de duplicado con distinta capitalización / sin guiones -> BLOQUEADO
            await Assert.ThrowsAsync<InvalidOperationException>(() => enterprise.SaveVehiculoAsync(new Vehiculo
            {
                PatenteOriginal = "ABCD12",
                TipoVehiculo = "Camión"
            }));

            // Búsqueda parcial encuentra el vehículo
            IReadOnlyList<Vehiculo> found = await enterprise.GetVehiculosAsync(search: "cd12");
            Assert.Single(found);

            // Registrar pesaje con patente inexistente -> RECHAZADO
            await Assert.ThrowsAsync<InvalidOperationException>(() => enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
            {
                Patente = "ZZ-99-88",
                CodProducto = "5300000009",
                PesoBruto = 25000,
                PesoTara = 10000
            }));
        }
    }

    [Fact]
    public async Task TwoStepWeighing_PreservesFirstTimestamp_PostsInventoryExactlyOnce_AndBlocksDuplicateCompletion()
    {
        var (repo, _, _, enterprise) = await CreateLoggedInEnvAsync("twostep.db");
        using (repo)
        {
            await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "JK-LP-44", TipoVehiculo = "Tracto Camión" });

            // Paso 1: Iniciar 1ª medición -> Pendiente, Neto=0, 0 movimientos de inventario
            Pesaje step1 = await enterprise.IniciarPesajeDosMedicionesAsync(new PesajeRegistroRequestDto
            {
                Planta = Planta.Placilla,
                TipoPesaje = TipoPesaje.EntradaSalida,
                Patente = "JKLP44",
                CodProducto = "5300000009",
                PrimeraMedicionKg = 28500,
                FolioCodigo = "PL-2026-0001"
            });

            Assert.Equal(EstadoPesaje.PendienteSegundaMedicion, step1.Estado);
            Assert.Equal(0, step1.PesoNeto);
            Assert.Equal(28500, step1.PrimeraMedicionKg);
            Assert.NotNull(step1.PrimeraMedicionUtc);
            Assert.Equal("PL-2026-0001", step1.FolioDisplay);
            Assert.Empty(await enterprise.GetMovimientosInventarioAsync("5300000009"));

            DateTime originalFirstTs = step1.PrimeraMedicionUtc!.Value;

            // Paso 2: Completar 2ª medición -> calcula Bruto/Tara/Neto y genera EXACTAMENTE 1 movimiento de inventario
            Pesaje step2 = await enterprise.CompletarSegundaMedicionAsync(
                step1.Id,
                segundaMedicionKg: 12000,
                fechaSalida: DateOnly.FromDateTime(DateTime.Today),
                horaSalida: new TimeOnly(15, 30));

            Assert.Equal(EstadoPesaje.Confirmado, step2.Estado);
            Assert.Equal(28500, step2.PesoBruto);
            Assert.Equal(12000, step2.PesoTara);
            Assert.Equal(16500, step2.PesoNeto);
            Assert.Equal(28500, step2.PrimeraMedicionKg);
            Assert.Equal(originalFirstTs, step2.PrimeraMedicionUtc);
            Assert.Equal(12000, step2.SegundaMedicionKg);

            IReadOnlyList<InventarioMovimiento> movs = await enterprise.GetMovimientosInventarioAsync("5300000009");
            Assert.Single(movs);
            Assert.Equal(16500, movs[0].CantidadKg);

            // Intento de volver a completar 2ª medición (duplicación) -> BLOQUEADO
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                enterprise.CompletarSegundaMedicionAsync(step1.Id, 11000, DateOnly.FromDateTime(DateTime.Today), new TimeOnly(16, 0)));

            // Idempotencia a nivel repositorio: re-postear el mismo pesaje confirmado no crea movimiento duplicado
            await repo.PostInventarioParaPesajeConfirmadoAsync(step2, TipoMovimientoInventario.Entrada, 16500, "barriagada");
            Assert.Single(await enterprise.GetMovimientosInventarioAsync("5300000009"));
        }
    }

    [Fact]
    public async Task DiscrepancyAuthorization_AuthorizedCorrection_AnnulmentReversal_AndInventoryAdjustment_AreConsistent()
    {
        var (repo, auth, scrap, enterprise) = await CreateLoggedInEnvAsync("erp_inv.db");
        using (repo)
        {
            string dv = RutChileno.ComputeDv("76555444");
            Cliente prov = await enterprise.SaveEntidadComercialAsync(new Cliente
            {
                Rut = $"76555444-{dv}",
                RazonSocial = "Proveedor Industrial Norte",
                EsProveedor = true,
                EsCliente = false
            });
            await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "RT-YU-55", RutEntidadAsociada = prov.RutFormateado, NombreEntidadAsociada = prov.RazonSocial });
            await enterprise.SaveMaterialAsync(new Producto
            {
                Codigo = "MAT-TEST-01",
                Nombre = "SCRAP TEST TOLERANCIA",
                Grupo = "SCRAP PESQUERA",
                UnidadMedida = "KG",
                ToleranciaDiferenciaPct = 5.0
            });

            // Crear Orden de Compra ERP esperando 10.000 Kg
            OperacionComercial op = await enterprise.SaveOperacionAsync(new OperacionComercial
            {
                Codigo = "OC-2026-900",
                TipoOperacion = TipoOperacionComercial.OrdenCompra,
                RutProveedor = prov.RutFormateado,
                NombreProveedor = prov.RazonSocial,
                CodProducto = "MAT-TEST-01",
                CantidadEsperadaKg = 10000,
                Patente = "RT-YU-55",
                DocumentoAsociado = "GD-7788"
            });

            // Registrar pesaje con 12.000 Kg (+20% > 5% tolerancia) -> PendienteAutorizacion, 0 inventario
            Pesaje pending = await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
            {
                Planta = Planta.Placilla,
                TipoPesaje = TipoPesaje.RecepcionCarga,
                Patente = "RT-YU-55",
                CodProducto = "MAT-TEST-01",
                RutEntidad = prov.RutFormateado,
                OperacionId = op.Id,
                PesoBruto = 22000,
                PesoTara = 10000,
                GuiaDespacho = "GD-7788"
            });

            Assert.Equal(EstadoPesaje.PendienteAutorizacion, pending.Estado);
            Assert.Empty(await enterprise.GetExistenciasInventarioAsync());

            // Operador sin permiso AutorizarAnularPesajesInventario no puede autorizar
            await scrap.SaveUsuarioAsync(new Usuario
            {
                NombreUsuario = "op_bascula",
                NombreCompleto = "Operador Báscula",
                PerfilId = 4, // Operador
                Activo = true
            }, "Operador2026");
            auth.Logout();
            Assert.True((await auth.LoginAsync("op_bascula", "Operador2026")).Success);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => enterprise.AutorizarPesajePendienteAsync(pending.Id, "Intento sin permiso"));

            // Reingresar como Administrador y autorizar -> stock sube a +12.000 Kg y operación ERP se completa
            auth.Logout();
            Assert.True((await auth.LoginAsync("barriagada", "Cambias0")).Success);
            Pesaje approved = await enterprise.AutorizarPesajePendienteAsync(pending.Id, "Verificado en romana con supervisor");
            Assert.Equal(EstadoPesaje.Confirmado, approved.Estado);

            IReadOnlyList<InventarioExistencia> stock1 = await enterprise.GetExistenciasInventarioAsync();
            Assert.Single(stock1);
            Assert.Equal(12000, stock1[0].StockActualKg);

            OperacionTrazabilidadDto trace1 = await enterprise.GetOperacionTrazabilidadAsync(op.Id);
            Assert.Equal(12000, trace1.TotalPesadoConfirmadoKg);
            Assert.Equal(EstadoOperacion.Completada, trace1.Operacion.Estado);

            // Corrección autorizada: 12.000 -> 11.500 Kg (genera historial + reverso -12.000 + nuevo +11.500)
            Pesaje corrected = await enterprise.ModificarPesajeAutorizadoAsync(new PesajeRegistroRequestDto
            {
                Id = approved.Id,
                Planta = approved.Planta,
                TipoPesaje = approved.TipoPesaje,
                Patente = approved.Patente,
                CodProducto = approved.CodProducto,
                RutEntidad = approved.RutCliente,
                OperacionId = op.Id,
                PesoBruto = 21500,
                PesoTara = 10000
            }, "Ajuste tara verificada por báscula");

            Assert.Equal(11500, corrected.PesoNeto);
            IReadOnlyList<InventarioExistencia> stock2 = await enterprise.GetExistenciasInventarioAsync();
            Assert.Equal(11500, stock2[0].StockActualKg);
            Assert.Equal(stock2[0].EntradasKg - stock2[0].SalidasKg + stock2[0].AjustesKg, stock2[0].StockActualKg);

            // Anular pesaje -> NO elimina físicamente, guarda historial y revierte inventario a 0
            Pesaje annulled = await enterprise.AnularPesajeAsync(corrected.Id, "Error de asignación de guía");
            Assert.Equal(EstadoPesaje.Anulado, annulled.Estado);
            Assert.NotNull(await repo.GetPesajeByIdAsync(corrected.Id));

            IReadOnlyList<PesajeHistorialCambio> hist = await enterprise.GetPesajeHistorialAsync(corrected.Id);
            Assert.True(hist.Count >= 4); // Crear + Autorizar + Corregir + Anular

            IReadOnlyList<InventarioExistencia> stock3 = await enterprise.GetExistenciasInventarioAsync();
            Assert.Equal(0, stock3[0].StockActualKg);

            // Ajuste autorizado de inventario (+500 y -200 => stock 300)
            await enterprise.RegistrarAjusteInventarioAsync("MAT-TEST-01", 500, "ACTA-01", "Inventario físico inicial");
            await enterprise.RegistrarAjusteInventarioAsync("MAT-TEST-01", -200, "ACTA-02", "Merma verificada");

            IReadOnlyList<InventarioExistencia> stock4 = await enterprise.GetExistenciasInventarioAsync();
            Assert.Equal(300, stock4[0].StockActualKg);
            Assert.Equal(300, stock4[0].AjustesKg);

            // Entidad, material y vehículo con historial están protegidos contra borrado físico
            await Assert.ThrowsAsync<InvalidOperationException>(() => enterprise.DeleteEntidadSafelyAsync(prov.RutFormateado));
            await Assert.ThrowsAsync<InvalidOperationException>(() => enterprise.DeleteMaterialSafelyAsync("MAT-TEST-01"));
            Vehiculo veh = (await repo.GetVehiculoByPatenteAsync("RT-YU-55"))!;
            await Assert.ThrowsAsync<InvalidOperationException>(() => enterprise.DeleteVehiculoSafelyAsync(veh.Id));
        }
    }

    [Fact]
    public async Task EnterpriseReports_MultiSelectSlicers_Are100PercentConsistentAcrossAll6ReportsAndExcelExport()
    {
        var (repo, _, _, enterprise) = await CreateLoggedInEnvAsync("reports.db");
        using (repo)
        {
            string dvProv = RutChileno.ComputeDv("76111222");
            string dvCli = RutChileno.ComputeDv("76333444");
            string dvAmbos = RutChileno.ComputeDv("76555666");

            Cliente soloProv = await enterprise.SaveEntidadComercialAsync(new Cliente { Rut = $"76111222-{dvProv}", RazonSocial = "Proveedor Alfa", EsProveedor = true, EsCliente = false });
            Cliente soloCli = await enterprise.SaveEntidadComercialAsync(new Cliente { Rut = $"76333444-{dvCli}", RazonSocial = "Cliente Beta", EsProveedor = false, EsCliente = true });
            Cliente ambos = await enterprise.SaveEntidadComercialAsync(new Cliente { Rut = $"76555666-{dvAmbos}", RazonSocial = "Comercial Gamma", EsProveedor = true, EsCliente = true });

            await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "AA-BB-11" });
            await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "CC-DD-22" });

            DateOnly hoy = DateOnly.FromDateTime(DateTime.Today);

            await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
            {
                Planta = Planta.Placilla, TipoPesaje = TipoPesaje.RecepcionCarga, Patente = "AA-BB-11",
                CodProducto = "5300000009", RutEntidad = soloProv.RutFormateado, PesoBruto = 20000, PesoTara = 8000, FechaIngreso = hoy, FechaSalida = hoy
            });
            await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
            {
                Planta = Planta.Santiago, TipoPesaje = TipoPesaje.DespachoCarga, Patente = "CC-DD-22",
                CodProducto = "5301000007", RutEntidad = soloCli.RutFormateado, PesoBruto = 18000, PesoTara = 8000, FechaIngreso = hoy, FechaSalida = hoy
            });
            await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
            {
                Planta = Planta.Placilla, TipoPesaje = TipoPesaje.RecepcionCarga, Patente = "AA-BB-11",
                CodProducto = "5301000007", RutEntidad = ambos.RutFormateado, PesoBruto = 15000, PesoTara = 5000, FechaIngreso = hoy, FechaSalida = hoy
            });
            Pesaje anulado = await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
            {
                Planta = Planta.Placilla, TipoPesaje = TipoPesaje.RecepcionCarga, Patente = "AA-BB-11",
                CodProducto = "5300000009", RutEntidad = soloProv.RutFormateado, PesoBruto = 9000, PesoTara = 4000, FechaIngreso = hoy, FechaSalida = hoy
            });
            await enterprise.AnularPesajeAsync(anulado.Id, "Anulado de prueba");

            // 1. Consulta sin anulados: 12000 + 10000 + 10000 = 32000 Kg
            EnterpriseReportResultDto repAll = await enterprise.GetEnterpriseReportAsync(new EnterpriseReportFilterDto
            {
                Desde = new DateOnly(hoy.Year, hoy.Month, 1),
                Hasta = hoy,
                ExcluirAnulados = true
            });

            Assert.Equal(3, repAll.CantidadPesajes);
            Assert.Equal(32000, repAll.TotalNetoKg);
            Assert.Equal(repAll.TotalNetoKg, repAll.PorPatente.Sum(r => r.TotalNetoKg));
            Assert.Equal(repAll.TotalNetoKg, repAll.PorMaterial.Sum(r => r.TotalNetoKg));
            Assert.Equal(repAll.TotalNetoKg, repAll.PorRut.Sum(r => r.TotalNetoKg));
            Assert.Equal(repAll.TotalNetoKg, repAll.PorTipoPesaje.Sum(r => r.TotalNetoKg));
            Assert.Equal(repAll.TotalNetoKg, repAll.DetallePesajes.Sum(p => (long)p.PesoNeto));
            Assert.NotNull(repAll.KpisAvanzados);
            Assert.Equal(32000, repAll.TotalNetoKg);
            Assert.Equal(hoy.Year, repAll.KpisAvanzados!.AnioActual);
            Assert.Equal(32000, repAll.KpisAvanzados.KilosAnioActualYtd);
            Assert.Equal(0, repAll.KpisAvanzados.KilosMismoPeriodoAnioAnterior);
            Assert.False(string.IsNullOrWhiteSpace(repAll.KpisAvanzados.TopProveedorNombre));
            Assert.Equal(12000, repAll.KpisAvanzados.TopProveedorKilos);
            Assert.False(string.IsNullOrWhiteSpace(repAll.KpisAvanzados.TopMaterialNombre));
            Assert.Equal(20000, repAll.KpisAvanzados.TopMaterialKilos);

            // Verificación de roles en PorProveedor / PorCliente / PorRut
            Assert.Equal(2, repAll.PorProveedor.Count); // soloProv + ambos
            Assert.Equal(2, repAll.PorCliente.Count);   // soloCli + ambos
            Assert.Contains(repAll.PorRut, r => r.Nombre == "Comercial Gamma" && r.RolDescripcion == "Cliente y Proveedor");

            // 2. Segmentación combinada: (Material 5300000009 OR 5301000007) AND Patente AABB11 => 12000 + 10000 = 22000 Kg
            EnterpriseReportResultDto repSliced = await enterprise.GetEnterpriseReportAsync(new EnterpriseReportFilterDto
            {
                Desde = new DateOnly(hoy.Year, hoy.Month, 1),
                Hasta = hoy,
                ExcluirAnulados = true,
                MaterialesCodigos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "5300000009", "5301000007" },
                PatentesNorm = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "AABB11" }
            });

            Assert.Equal(2, repSliced.CantidadPesajes);
            Assert.Equal(22000, repSliced.TotalNetoKg);
            Assert.Equal(22000, repSliced.PorPatente.Sum(r => r.TotalNetoKg));
            Assert.Equal(22000, repSliced.PorMaterial.Sum(r => r.TotalNetoKg));

            // 3. Exportación Excel multi-hoja consistente sin traslapes de logo ni columnas colapsadas (##### / ##)
            string xlsx = Path.Combine(_tempDir, "enterprise_report.xlsx");
            string saved = enterprise.ExportEnterpriseReportExcel(xlsx, repSliced);
            Assert.True(File.Exists(saved));
            Assert.True(new FileInfo(saved).Length > 4000);

            using (ClosedXML.Excel.XLWorkbook wb = new(saved))
            {
                ClosedXML.Excel.IXLWorksheet wsKpi = wb.Worksheet("KPIs y Estadísticas");
                Assert.False(wsKpi.Cell(1, 4).IsMerged(), "El banner KPI no debe fusionar la celda D1 reservada para el logo.");
                Assert.True(wsKpi.Column(1).Width >= 35.0);
                Assert.True(wsKpi.Column(2).Width >= 24.0);
                Assert.True(wsKpi.Column(4).Width >= 20.0);

                ClosedXML.Excel.IXLWorksheet wsPat = wb.Worksheet("Por Patente");
                Assert.False(wsPat.Cell(1, 11).IsMerged());
                for (int c = 1; c <= 11; c++)
                {
                    Assert.True(wsPat.Column(c).Width >= 11.0, $"Columna {c} de Por Patente quedó muy angosta ({wsPat.Column(c).Width:0.0}).");
                }
                Assert.True(wsPat.Column(5).Width >= 14.5, "Bruto Kg requiere ancho >= 14.5 para evitar #####.");
                Assert.True(wsPat.Column(8).Width >= 12.5, "% Part. requiere ancho >= 12.5 para evitar ##.");

                ClosedXML.Excel.IXLWorksheet wsMat = wb.Worksheet("Por Material");
                Assert.True(wsMat.Column(6).Width >= 14.5, "Bruto Kg en Por Material requiere ancho >= 14.5.");
                Assert.True(wsMat.Column(9).Width >= 12.5, "% Part. en Por Material requiere ancho >= 12.5.");
            }
        }
    }

    [Fact]
    public async Task LiveDatabaseCopy_MigratesCleanlyToSchemaV3_WithFleetTiposAndAdminPermissions()
    {
        string localLiveDb = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GestionScrap",
            "gestion_scrap.db");

        if (!File.Exists(localLiveDb))
        {
            return;
        }

        string copyDb = Path.Combine(_tempDir, "live_v3_copy.db");
        File.Copy(localLiveDb, copyDb, overwrite: true);

        using SqliteScrapRepository repo = new(copyDb);
        await repo.InitializeAsync();

        var integrity = await repo.VerifyIntegrityAsync();
        Assert.True(integrity.IsHealthy, integrity.Summary);
        Assert.True(integrity.AppliedSchemaVersion >= 4, $"Se esperaba esquema v4+, actual v{integrity.AppliedSchemaVersion}");
        Assert.Equal(0, integrity.ForeignKeyViolations);

        IReadOnlyList<TipoPesajeConfig> tipos = await repo.GetTiposPesajeConfigAsync();
        Assert.True(tipos.Count >= 9);

        IReadOnlyList<Pesaje> histPesajes = await repo.GetPesajesAsync();
        IReadOnlyList<Vehiculo> vehs = await repo.GetVehiculosAsync();
        if (histPesajes.Any(p => PatenteChilena.IsValidFormat(p.Patente)))
        {
            Assert.True(vehs.Count > 0, "La migración debe poblar vehículos cuando existan patentes históricas válidas.");
        }

        SecuritySessionService auth = new(repo);
        Assert.True((await auth.LoginAsync("barriagada", "Cambias0")).Success);
        foreach (PermisoSistema p in Enum.GetValues<PermisoSistema>())
        {
            Assert.True(auth.HasPermission(p), $"El perfil Administrador migrado debe incluir el permiso {p}.");
        }
    }

    [Fact]
    public async Task AtomicInventoryReversal_RbacGuards_AndFirebirdDriveNormalization_WorkCleanly()
    {
        Assert.Equal(@"D:\bdwm\thno\PWAREHOUSE.FDB", FirebirdSyncService.NormalizeDatabasePath(@"192.168.2.56:D:\bdwm\thno\PWAREHOUSE.FDB"));

        string dbPath = Path.Combine(_tempDir, "atomic_ledger_rbac.db");
        using SqliteScrapRepository repo = new(dbPath);
        await repo.InitializeAsync();
        SecuritySessionService auth = new(repo);
        ScrapApplicationService scrap = new(repo, auth, new FirebirdSyncService(), new ClosedXmlExcelExportService(), new MdbMigrationService(repo));
        EnterpriseApplicationService enterprise = new(repo, repo, auth, new ClosedXmlExcelExportService());

        Assert.True((await auth.LoginAsync("barriagada", "Cambias0")).Success);
        await enterprise.SaveEntidadComercialAsync(new Cliente { Rut = "76555444", Digito = RutChileno.ComputeDv("76555444"), RazonSocial = "Prov Ledger", EsProveedor = true, EsCliente = true });
        await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "GH-IJ-89" });
        await enterprise.SaveMaterialAsync(new Producto { Codigo = "REV01", Nombre = "TEST REVERSO", Grupo = "GENERAL", UnidadMedida = "KG" });

        // 1. Pesaje recepción confirma entrada +5.000 Kg
        Pesaje created = await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
        {
            Planta = Planta.Placilla,
            TipoPesaje = TipoPesaje.RecepcionCarga,
            Patente = "GH-IJ-89",
            CodProducto = "REV01",
            RutEntidad = "76555444-" + RutChileno.ComputeDv("76555444"),
            PesoBruto = 15000,
            PesoTara = 10000
        });
        Assert.Single(await enterprise.GetExistenciasInventarioAsync());
        Assert.Equal(5000, (await enterprise.GetExistenciasInventarioAsync())[0].StockActualKg);

        // 2. Modificar autorizado a Movimiento Interno (no afecta inventario) -> debe revertir el asiento previo a 0
        await enterprise.ModificarPesajeAutorizadoAsync(new PesajeRegistroRequestDto
        {
            Id = created.Id,
            Planta = Planta.Placilla,
            TipoPesaje = TipoPesaje.MovimientoInterno,
            Patente = "GH-IJ-89",
            CodProducto = "REV01",
            RutEntidad = created.RutCliente,
            PesoBruto = 15000,
            PesoTara = 10000
        }, "Corrección de tipo a traslado interno");
        Assert.Equal(0, (await enterprise.GetExistenciasInventarioAsync())[0].StockActualKg);

        // 3. RegistrarPesajeCompletoAsync rechaza req.Id > 0 para evitar bypass RBAC de ModificarPesajeAutorizadoAsync
        await Assert.ThrowsAsync<ArgumentException>(() => enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
        {
            Id = created.Id,
            Planta = Planta.Placilla,
            TipoPesaje = TipoPesaje.RecepcionCarga,
            Patente = "GH-IJ-89",
            CodProducto = "REV01",
            PesoBruto = 12000,
            PesoTara = 2000
        }));

        // 4. Operador no puede anular una operación vía SaveOperacionAsync(EstadoOperacion.Anulada)
        OperacionComercial op = await enterprise.SaveOperacionAsync(new OperacionComercial
        {
            TipoOperacion = TipoOperacionComercial.OrdenCompra,
            CodProducto = "REV01",
            CantidadEsperadaKg = 5000
        });
        await scrap.SaveUsuarioAsync(new Usuario { NombreUsuario = "op_rbac", NombreCompleto = "Operador", PerfilId = 4, Activo = true }, "Operador2026");
        auth.Logout();
        Assert.True((await auth.LoginAsync("op_rbac", "Operador2026")).Success);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => enterprise.SaveOperacionAsync(new OperacionComercial
        {
            Id = op.Id,
            Codigo = op.Codigo,
            TipoOperacion = op.TipoOperacion,
            CodProducto = op.CodProducto,
            CantidadEsperadaKg = op.CantidadEsperadaKg,
            Estado = EstadoOperacion.Anulada
        }));
    }

    [Fact]
    public async Task Importer_FirebirdAndAccess_DetectDifferences_UpdateIncremental_CleanFromScratch_AndProtectErpAndFailures()
    {
        string dbPath = Path.Combine(_tempDir, "clean_and_diff_import.db");
        using SqliteScrapRepository repo = new(dbPath);
        await repo.InitializeAsync();
        SecuritySessionService auth = new(repo);

        string validDv = RutChileno.ComputeDv("76218764");
        string validRut = $"76218764-{validDv}";

        FirebirdExtractPackage fbPackage = new(
            [
                new FirebirdRemotePesaje
                {
                    Folio = 100,
                    TipoPesajeRaw = "1",
                    Patente = "AB-CD-12",
                    PesoBruto = 15500,
                    PesoTara = 5000,
                    PesoNeto = 10500,
                    CodProducto = "5302000004",
                    NomProducto = "SCRAP STRETCH TRANSPARENTE",
                    RutCliente = validRut,
                    NomCliente = "PROVEEDOR ACTUALIZADO",
                    FechaIngreso = new DateOnly(2026, 11, 20),
                    HoraIngreso = new TimeOnly(9, 0, 0),
                    FechaSalida = new DateOnly(2026, 11, 20),
                    HoraSalida = new TimeOnly(9, 15, 0)
                },
                new FirebirdRemotePesaje
                {
                    Folio = 200,
                    TipoPesajeRaw = "1",
                    Patente = "EF-GH-34",
                    PesoBruto = 14000,
                    PesoTara = 4000,
                    PesoNeto = 10000,
                    CodProducto = "5302000004",
                    NomProducto = "SCRAP STRETCH TRANSPARENTE",
                    RutCliente = validRut,
                    NomCliente = "PROVEEDOR ACTUALIZADO",
                    FechaIngreso = new DateOnly(2026, 11, 21),
                    HoraIngreso = new TimeOnly(10, 0, 0),
                    FechaSalida = new DateOnly(2026, 11, 21),
                    HoraSalida = new TimeOnly(10, 15, 0)
                },
                new FirebirdRemotePesaje
                {
                    Folio = 888,
                    TipoPesajeRaw = "1",
                    Patente = "ZZ-ZZ-99",
                    PesoBruto = 20000,
                    PesoTara = 5000,
                    PesoNeto = 15000,
                    CodProducto = "5302000004",
                    NomProducto = "SCRAP STRETCH TRANSPARENTE",
                    RutCliente = validRut,
                    NomCliente = "PROVEEDOR ACTUALIZADO",
                    FechaIngreso = new DateOnly(2026, 11, 22),
                    HoraIngreso = new TimeOnly(11, 0, 0),
                    FechaSalida = new DateOnly(2026, 11, 22),
                    HoraSalida = new TimeOnly(11, 15, 0)
                }
            ],
            [
                new Cliente { Rut = "76218764", Digito = validDv, Nombre = "PROVEEDOR ACTUALIZADO", RazonSocial = "PROVEEDOR ACTUALIZADO", Ciudad = "VALPARAISO", EsProveedor = true, EsCliente = true }
            ],
            [
                new Producto { Codigo = "5302000004", Descripcion = "SCRAP STRETCH TRANSPARENTE", Grupo = "STRETCH", UnidadMedida = "KG" }
            ],
            UsedSimulatedFallback: false,
            StatusMessage: "OK");

        MdbExtractPackage mdbPackage = new(
            [
                new Pesaje
                {
                    Folio = 100,
                    Planta = Planta.Placilla,
                    TipoPesaje = TipoPesaje.RecepcionCarga,
                    Patente = "AB-CD-12",
                    PesoBruto = 16000,
                    PesoTara = 5000,
                    PesoNeto = 11000,
                    CodProducto = "5302000004",
                    NomProducto = "SCRAP STRETCH TRANSPARENTE",
                    RutCliente = validRut,
                    NomCliente = "PROVEEDOR MDB",
                    FechaIngreso = new DateOnly(2026, 11, 20),
                    HoraIngreso = new TimeOnly(9, 0, 0),
                    FechaSalida = new DateOnly(2026, 11, 20),
                    HoraSalida = new TimeOnly(9, 15, 0)
                },
                new Pesaje
                {
                    Folio = 700,
                    Planta = Planta.Santiago,
                    TipoPesaje = TipoPesaje.RecepcionCarga,
                    Patente = "MN-OP-56",
                    PesoBruto = 13000,
                    PesoTara = 4000,
                    PesoNeto = 9000,
                    CodProducto = "5302000004",
                    NomProducto = "SCRAP STRETCH TRANSPARENTE",
                    RutCliente = validRut,
                    NomCliente = "PROVEEDOR MDB",
                    FechaIngreso = new DateOnly(2026, 11, 23),
                    HoraIngreso = new TimeOnly(12, 0, 0),
                    FechaSalida = new DateOnly(2026, 11, 23),
                    HoraSalida = new TimeOnly(12, 15, 0)
                }
            ],
            [
                new Cliente { Rut = "76218764", Digito = validDv, Nombre = "PROVEEDOR MDB", RazonSocial = "PROVEEDOR MDB", Ciudad = "SANTIAGO", EsProveedor = true, EsCliente = true }
            ],
            [
                new Producto { Codigo = "5302000004", Descripcion = "SCRAP STRETCH TRANSPARENTE", Grupo = "STRETCH", UnidadMedida = "KG" }
            ],
            [],
            "MDB OK");

        FakeFirebirdSyncService fakeFb = new(new FirebirdExtractPackage([], [], [], false, "Pending"));
        FakeMdbMigrationService fakeMdb = new(mdbPackage);
        ScrapApplicationService scrap = new(repo, auth, fakeFb, new ClosedXmlExcelExportService(), fakeMdb);
        EnterpriseApplicationService enterprise = new(repo, repo, auth, new ClosedXmlExcelExportService());

        Assert.True((await auth.LoginAsync("barriagada", "Cambias0")).Success);

        // Sembrar SQLite inicial: folio 100 modificado, folio 999 huérfano Placilla, folio 500 Santiago, y pesaje respaldado por inventario ERP
        await repo.ImportPesajesAsync(
            [
                new Pesaje { Folio = 100, Planta = Planta.Placilla, TipoPesaje = TipoPesaje.RecepcionCarga, Patente = "AB-CD-12", PesoBruto = 15000, PesoTara = 5000, PesoNeto = 10000, CodProducto = "5302000004", NomProducto = "SCRAP STRETCH TRANSPARENTE", RutCliente = validRut, NomCliente = "PROVEEDOR OLD", FechaIngreso = new DateOnly(2026, 11, 20), HoraIngreso = new TimeOnly(9, 0, 0), FechaSalida = new DateOnly(2026, 11, 20), HoraSalida = new TimeOnly(9, 15, 0) },
                new Pesaje { Folio = 999, Planta = Planta.Placilla, TipoPesaje = TipoPesaje.RecepcionCarga, Patente = "XY-ZA-01", PesoBruto = 8000, PesoTara = 3000, PesoNeto = 5000, CodProducto = "5302000004", NomProducto = "SCRAP STRETCH TRANSPARENTE", RutCliente = validRut, NomCliente = "HUERFANO", FechaIngreso = new DateOnly(2026, 11, 19), HoraIngreso = new TimeOnly(8, 0, 0), FechaSalida = new DateOnly(2026, 11, 19), HoraSalida = new TimeOnly(8, 15, 0) }
            ],
            Planta.Placilla,
            "barriagada");
        await repo.ImportPesajesAsync(
            [
                new Pesaje { Folio = 500, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Patente = "ST-GO-50", PesoBruto = 9000, PesoTara = 3000, PesoNeto = 6000, CodProducto = "5302000004", NomProducto = "SCRAP STRETCH TRANSPARENTE", RutCliente = validRut, NomCliente = "SANTIAGO KEEP", FechaIngreso = new DateOnly(2026, 11, 18), HoraIngreso = new TimeOnly(8, 0, 0), FechaSalida = new DateOnly(2026, 11, 18), HoraSalida = new TimeOnly(8, 15, 0) }
            ],
            Planta.Santiago,
            "barriagada");
        await enterprise.SaveEntidadComercialAsync(new Cliente { Rut = "76218764", Digito = validDv, RazonSocial = "PROVEEDOR OLD", EsProveedor = true, EsCliente = true });
        await enterprise.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "ZZ-ZZ-99" });
        Pesaje erpCreated = await enterprise.RegistrarPesajeCompletoAsync(new PesajeRegistroRequestDto
        {
            Planta = Planta.Placilla,
            TipoPesaje = TipoPesaje.RecepcionCarga,
            Patente = "ZZ-ZZ-99",
            CodProducto = "5302000004",
            RutEntidad = validRut,
            PesoBruto = 12000,
            PesoTara = 5000
        });
        fakeFb.Package = new FirebirdExtractPackage(
            [
                fbPackage.Pesajes[0],
                fbPackage.Pesajes[1],
                new FirebirdRemotePesaje
                {
                    Folio = erpCreated.Folio,
                    TipoPesajeRaw = "1",
                    Patente = "ZZ-ZZ-99",
                    PesoBruto = 20000,
                    PesoTara = 5000,
                    PesoNeto = 15000,
                    CodProducto = "5302000004",
                    NomProducto = "SCRAP STRETCH TRANSPARENTE",
                    RutCliente = validRut,
                    NomCliente = "PROVEEDOR ACTUALIZADO",
                    FechaIngreso = erpCreated.FechaIngreso,
                    HoraIngreso = erpCreated.HoraIngreso,
                    FechaSalida = erpCreated.FechaSalida,
                    HoraSalida = erpCreated.HoraSalida
                }
            ],
            fbPackage.Clientes,
            fbPackage.Productos,
            false,
            "OK");

        FirebirdPlantaEndpoint ep = new() { Planta = Planta.Placilla, ServidorIp = "127.0.0.1", RutaArchivo = @"C:\BD\WMDBSPC.GDB" };

        // 1. Detectar diferencias Firebird vs SQLite sin modificar BD
        FirebirdDiffPreviewDto diffPreview = await scrap.AnalyzeFirebirdDiffAsync(ep, null, null, false, false);
        Assert.Equal(3, diffPreview.Analysis.TotalOrigenPesajes);
        Assert.Equal(1, diffPreview.Analysis.NuevosPesajes);        // folio 200
        Assert.Equal(2, diffPreview.Analysis.DiferenciasPesajes);  // folio 100 (10.000 -> 10.500) y erpCreated (7.000 -> 15.000)
        Assert.Equal(1, diffPreview.Analysis.SoloEnSqlitePesajes); // folio 999
        Assert.Contains(diffPreview.Analysis.Rows, r => r.Folio == 100 && r.DiffKind == ImportDiffKind.Diferencia && r.DetalleDiferencia.Contains("10.500", StringComparison.Ordinal));

        // 2. Importar incremental SIN actualizar diferencias
        ImportExecutionResultDto incNoUpd = await scrap.ImportFirebirdWithOptionsAsync(
            Planta.Placilla, diffPreview.Package, ep, null, null, false, false, SqliteCleanScope.Ninguno, updateDifferences: false);
        Assert.Equal(1, incNoUpd.ImportedPesajes);
        Assert.Equal(0, incNoUpd.UpdatedPesajes);
        Assert.Equal(2, incNoUpd.DuplicatesSkipped);

        // 3. Importar incremental CON actualizar diferencias: actualiza folio 100 pero protege erpCreated respaldado por inventario
        ImportExecutionResultDto incWithUpd = await scrap.ImportFirebirdWithOptionsAsync(
            Planta.Placilla, diffPreview.Package, ep, null, null, false, false, SqliteCleanScope.Ninguno, updateDifferences: true);
        Assert.Equal(0, incWithUpd.ImportedPesajes);
        Assert.Equal(1, incWithUpd.UpdatedPesajes);
        IReadOnlyList<Pesaje> placillaAfterUpd = await repo.GetPesajesAsync(Planta.Placilla);
        Assert.Equal(10500, placillaAfterUpd.Single(p => p.Folio == 100).PesoNeto);
        Assert.Equal(7000, placillaAfterUpd.Single(p => p.Folio == erpCreated.Folio).PesoNeto);
        Assert.Equal(7000, (await enterprise.GetExistenciasInventarioAsync()).Single(x => x.CodProducto == "5302000004").StockActualKg);

        // 4. Operador sin MantenimientoBaseDatos no puede limpiar e importar desde cero; confirmación inválida también falla
        await scrap.SaveUsuarioAsync(new Usuario { NombreUsuario = "op_imp", NombreCompleto = "Operador Importador", PerfilId = 4, Activo = true }, "Operador2026");
        auth.Logout();
        Assert.True((await auth.LoginAsync("op_imp", "Operador2026")).Success);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            scrap.ImportFirebirdWithOptionsAsync(Planta.Placilla, diffPreview.Package, ep, null, null, false, false, SqliteCleanScope.SoloPesajesPlantaActual, false, "ELIMINAR"));

        auth.Logout();
        Assert.True((await auth.LoginAsync("barriagada", "Cambias0")).Success);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            scrap.ImportFirebirdWithOptionsAsync(Planta.Placilla, diffPreview.Package, ep, null, null, false, false, SqliteCleanScope.SoloPesajesPlantaActual, false, "MAL"));

        // 5. Si falla la extracción remota ANTES de limpiar, SQLite NO se limpia
        fakeFb.ShouldThrow = true;
        await Assert.ThrowsAsync<IOException>(() =>
            scrap.ImportFirebirdWithOptionsAsync(Planta.Placilla, null, ep, null, null, false, false, SqliteCleanScope.BaseOperacionalCompleta, false, "ELIMINAR"));
        Assert.NotEmpty(await repo.GetPesajesAsync(Planta.Placilla));
        fakeFb.ShouldThrow = false;

        // 6. Limpiar solo Placilla e importar desde cero desde Firebird: elimina huérfano 999 pero conserva Santiago folio 500
        ImportExecutionResultDto cleanPlantRes = await scrap.ImportFirebirdWithOptionsAsync(
            Planta.Placilla, null, ep, null, null, false, false, SqliteCleanScope.SoloPesajesPlantaActual, false, "ELIMINAR");
        Assert.NotNull(cleanPlantRes.CleanResult);
        Assert.Equal(4, cleanPlantRes.CleanResult!.PesajesDeleted); // folios 100, 200, 888, 999
        Assert.Equal(3, cleanPlantRes.ImportedPesajes);
        Assert.DoesNotContain(await repo.GetPesajesAsync(Planta.Placilla), p => p.Folio == 999);
        Assert.Single(await repo.GetPesajesAsync(Planta.Santiago));

        // 7. Access MDB: Ver Diferencias + Importación Incremental + Limpieza Completa desde Cero preservando usuarios/árbol
        string fakeMdbPath = Path.Combine(_tempDir, "BD_SCRAP.mdb");
        File.WriteAllText(fakeMdbPath, "dummy-mdb");
        AccessDiffPreviewDto mdbDiff = await scrap.AnalyzeAccessMdbDiffAsync(fakeMdbPath, false);
        Assert.Equal(2, mdbDiff.Analysis.TotalOrigenPesajes);
        Assert.Equal(1, mdbDiff.Analysis.NuevosPesajes);       // Santiago folio 700
        Assert.Equal(1, mdbDiff.Analysis.DiferenciasPesajes); // Placilla folio 100 (10.500 -> 11.000)

        fakeMdb.ShouldThrow = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scrap.ImportAccessMdbWithOptionsAsync(fakeMdbPath, null, false, SqliteCleanScope.BaseOperacionalCompleta, false, "ELIMINAR"));
        Assert.NotEmpty(await repo.GetPesajesAsync(Planta.Santiago));
        fakeMdb.ShouldThrow = false;

        ImportExecutionResultDto mdbCleanRes = await scrap.ImportAccessMdbWithOptionsAsync(
            fakeMdbPath, null, false, SqliteCleanScope.BaseOperacionalCompleta, false, "ELIMINAR");
        Assert.NotNull(mdbCleanRes.CleanResult);
        Assert.Equal(2, mdbCleanRes.ImportedPesajes);
        Assert.Equal(2, (await repo.GetPesajesAsync()).Count);
        Assert.Single(await repo.GetClientesAsync());
        Assert.Equal("PROVEEDOR MDB", (await repo.GetClientesAsync())[0].RazonSocial);
        // Usuarios, perfiles y árbol de materiales se preservan intactos tras limpieza operacional completa
        Assert.True((await repo.GetUsuariosAsync()).Count >= 2);
        Assert.NotEmpty(await repo.GetMaterialNodesAsync());
    }

    [Fact]
    public async Task DualSync_FolioAdvancesOnBothSqliteAndFirebird_DryRunRollsBack_AndFailuresRollBackSqlite()
    {
        string dbPath = Path.Combine(_tempDir, "dualsync.db");
        using SqliteScrapRepository repo = new(dbPath);
        await repo.InitializeAsync();
        SecuritySessionService auth = new(repo);
        Assert.True((await auth.LoginAsync("barriagada", "Cambias0")).Success);

        FakeFirebirdSyncService fakeFb = new(new FirebirdExtractPackage([], [], [], false, "OK"))
        {
            SimulatedRemoteMaxFolio = 2774,
            SimulatedRemoteNextCounter = 2775
        };

        GestionScrap.Domain.Entities.AppSettings settings = new()
        {
            SqliteDatabasePath = dbPath,
            FirebirdEndpoints =
            [
                new FirebirdPlantaEndpoint
                {
                    Planta = Planta.Santiago,
                    Nombre = "Santiago QA",
                    ServidorIp = "192.168.2.56",
                    Puerto = 3050,
                    RutaArchivo = @"C:\bdwm\placilla2\WMDBSPC.GDB"
                }
            ]
        };

        ClosedXmlExcelExportService excel = new();
        ScrapApplicationService scrap = new(repo, auth, fakeFb, excel, new MdbMigrationService(repo), null, new PdfTicketExportService());
        EnterpriseApplicationService ent = new(repo, repo, auth, excel, null, fakeFb, settings, scrap);

        string dv = RutChileno.ComputeDv("76218764");
        string rutValid = $"76218764-{dv}";
        await ent.SaveEntidadComercialAsync(new Cliente { Rut = rutValid, RazonSocial = "SOCIEDAD RECICLAJE G Y G Ltda.", EsProveedor = true, EsCliente = true });
        await ent.SaveVehiculoAsync(new Vehiculo { PatenteOriginal = "HK-WK-38" });

        // 1. Previsualización con prueba Dry-Run antes de crear: debe proponer Folio 2775 sin persistir en SQLite ni Firebird
        PesajeRegistroRequestDto req1 = new()
        {
            Planta = Planta.Santiago,
            TipoPesaje = TipoPesaje.RecepcionCarga,
            Patente = "HK-WK-38",
            CodProducto = "5301001000",
            RutEntidad = rutValid,
            PesoBruto = 20880,
            PesoTara = 7700,
            FechaIngreso = new DateOnly(2026, 12, 9),
            HoraIngreso = new TimeOnly(8, 35, 42),
            FechaSalida = new DateOnly(2026, 12, 9),
            HoraSalida = new TimeOnly(8, 44, 59),
            Observacion = "30 FARDOS GUIA 9981",
            SincronizarConFirebird = true
        };

        PesajePreCreatePreviewDto preview1 = await ent.PreviewPesajeWithDualProbeAsync(req1, FirebirdWriteOperation.CreateCompleted);
        Assert.Equal(2775, preview1.SynchronizedAssignedFolio);
        Assert.Equal(2776, preview1.SynchronizedPostFolio);
        Assert.True(preview1.SqliteDryRunPassed);
        Assert.True(preview1.FirebirdConnected);
        Assert.True(preview1.FirebirdDryRunPassed);
        Assert.True(preview1.ReadyToCommitDualSync);
        Assert.NotNull(preview1.TicketPreview);
        Assert.Equal("2775", preview1.TicketPreview!.FolioTexto);

        // El Dry-Run hizo ROLLBACK completo: 0 filas grabadas en SQLite ni Firebird
        Assert.Empty(await repo.GetPesajesAsync(Planta.Santiago));
        Assert.Equal(2774, fakeFb.SimulatedRemoteMaxFolio);
        Assert.Equal(2775, fakeFb.SimulatedRemoteNextCounter);
        Assert.Equal(1, fakeFb.DryRunCalls);
        Assert.Equal(0, fakeFb.SyncCalls);

        // 2. Confirmar creación -> debe grabar Folio 2775 en SQLite Y Firebird y avanzar contadores a 2776
        PesajeDualSyncResultDto save1 = await ent.RegistrarPesajeCompletoWithSyncAsync(req1);
        Assert.Equal(2775, save1.Pesaje.Folio);
        Assert.Equal(2776, save1.NextFolioSqliteAfter);
        Assert.Equal(2776, save1.NextFolioFirebirdAfter);
        Assert.Equal(2775, fakeFb.SimulatedRemoteMaxFolio);
        Assert.Equal(2776, fakeFb.SimulatedRemoteNextCounter);
        Assert.Equal(1, fakeFb.SyncCalls);
        Assert.Contains(save1.Pesaje.Folio, fakeFb.SyncedFolios);
        Assert.Equal(0, save1.Pesaje.HoraIngreso.Second);

        // 3. Simular que WeightMate en báscula física grabó el 2776 -> al crear otro en la app, debe detectar 2777 en Firebird y avanzar ambos a 2777 -> 2778
        fakeFb.SimulatedRemoteMaxFolio = 2776;
        fakeFb.SimulatedRemoteNextCounter = 2777;
        PesajePreCreatePreviewDto preview2 = await ent.PreviewPesajeWithDualProbeAsync(req1, FirebirdWriteOperation.CreateCompleted);
        Assert.Equal(2777, preview2.SynchronizedAssignedFolio);
        Assert.Equal(2778, preview2.SynchronizedPostFolio);

        PesajeDualSyncResultDto save2 = await ent.RegistrarPesajeCompletoWithSyncAsync(req1);
        Assert.Equal(2777, save2.Pesaje.Folio);
        Assert.Equal(2778, save2.NextFolioSqliteAfter);
        Assert.Equal(2778, save2.NextFolioFirebirdAfter);
        Assert.Equal(2777, fakeFb.SimulatedRemoteMaxFolio);
        Assert.Equal(2778, fakeFb.SimulatedRemoteNextCounter);

        // 4. Si Firebird falla durante el guardado real cuando SincronizarConFirebird=true, SQLite debe revertir (ROLLBACK) sin dejar desincronización
        fakeFb.ShouldThrow = true;
        await Assert.ThrowsAsync<IOException>(() => ent.RegistrarPesajeCompletoWithSyncAsync(req1));
        Assert.Equal(2, (await repo.GetPesajesAsync(Planta.Santiago)).Count);
        Assert.Equal(2778, await repo.GetNextFolioAsync(Planta.Santiago));
        fakeFb.ShouldThrow = false;

        // 5. Flujo 2 mediciones (1ª medición -> DBTRANSITO folio 2778 -> post 2779, luego Completar 2ª -> DBPESAJES manteniendo folio 2778)
        PesajeDualSyncResultDto start2Step = await ent.IniciarPesajeDosMedicionesWithSyncAsync(new PesajeRegistroRequestDto
        {
            Planta = Planta.Santiago,
            TipoPesaje = TipoPesaje.EntradaSalida,
            Patente = "HK-WK-38",
            CodProducto = "5301001000",
            RutEntidad = rutValid,
            PrimeraMedicionKg = 31500,
            SincronizarConFirebird = true
        });
        Assert.Equal(2778, start2Step.Pesaje.Folio);
        Assert.Equal(2779, start2Step.NextFolioSqliteAfter);
        Assert.Equal(2779, start2Step.NextFolioFirebirdAfter);
        Assert.Equal(FirebirdWriteOperation.CreatePendingTwoStep, fakeFb.LastOperation);

        PesajeDualSyncResultDto finish2Step = await ent.CompletarSegundaMedicionWithSyncAsync(
            start2Step.Pesaje.Id,
            11500,
            new DateOnly(2026, 12, 9),
            new TimeOnly(11, 20),
            "Cerrado sincronizado");
        Assert.Equal(2778, finish2Step.Pesaje.Folio);
        Assert.Equal(20000, finish2Step.Pesaje.PesoNeto);
        Assert.Equal(FirebirdWriteOperation.CompletePendingTwoStep, fakeFb.LastOperation);
        Assert.NotEmpty(await scrap.GetAuditLogsAsync(accion: "FIREBIRD_SYNC_PESAJE"));

        // 6. CRM Cliente con Fax/Casilla + Sync Firebird + KPIs de movimientos HOY
        (Cliente cliSaved, string cliMsg) = await ent.SaveEntidadComercialConFirebirdAsync(new Cliente
        {
            Rut = "77987654",
            Digito = RutChileno.ComputeDv("77987654"),
            Nombre = "RECICLADOS DEL SUR SPA",
            RazonSocial = "RECICLADOS DEL SUR SPA",
            Giro = "RECICLAJE INDUSTRIAL",
            Direccion = "RUTA 68 KM 12",
            Comuna = "PLACILLA",
            Ciudad = "VALPARAISO",
            Telefono = "+56 32 2112233",
            Fax = "+56 32 2112234",
            Casilla = "CASILLA 404",
            EsCliente = true,
            EsProveedor = true,
            PlantaAsociada = Planta.Santiago
        }, sincronizarFirebird: true);
        Assert.Contains("Firebird", cliMsg, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("+56 32 2112234", cliSaved.Fax);
        Assert.Equal("CASILLA 404", cliSaved.Casilla);
        Assert.Single(fakeFb.SyncedClientes);
        Cliente? cliReloaded = await repo.GetEntidadByRutAsync("77987654");
        Assert.NotNull(cliReloaded);
        Assert.Equal("CASILLA 404", cliReloaded!.Casilla);

        DateOnly hoy = DateOnly.FromDateTime(DateTime.Today);
        MovimientosHoyKpiDto emptyHoy = BusinessRules.ComputeMovimientosHoyKpi(await repo.GetPesajesAsync(), new DateOnly(2099, 1, 1));
        Assert.Equal(0, emptyHoy.TotalActivosHoyCount);
        Assert.Equal(0, emptyHoy.RecepcionHoyCount);
        Assert.Equal(0, emptyHoy.MovimientoInternoHoyCount);
        Assert.Equal(0, emptyHoy.DespachoHoyCount);

        Pesaje[] hoySamples =
        [
            new() { Id = 101, Folio = 9001, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Confirmado, FechaIngreso = hoy },
            new() { Id = 102, Folio = 9002, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Confirmado, FechaIngreso = hoy },
            new() { Id = 103, Folio = 9003, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.MovimientoInterno, Estado = EstadoPesaje.Confirmado, FechaIngreso = hoy },
            new() { Id = 104, Folio = 9004, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.DespachoCarga, Estado = EstadoPesaje.Confirmado, FechaIngreso = hoy },
            new() { Id = 105, Folio = 9005, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.DespachoCarga, Estado = EstadoPesaje.Anulado, FechaIngreso = hoy }
        ];
        MovimientosHoyKpiDto hoyKpi = BusinessRules.ComputeMovimientosHoyKpi(hoySamples, hoy, Planta.Santiago);
        Assert.Equal(2, hoyKpi.RecepcionHoyCount);
        Assert.Equal(1, hoyKpi.MovimientoInternoHoyCount);
        Assert.Equal(1, hoyKpi.DespachoHoyCount);
        Assert.Equal(4, hoyKpi.TotalActivosHoyCount);
    }

    private sealed class FakeFirebirdSyncService(FirebirdExtractPackage package) : IFirebirdSyncService
    {
        public FirebirdExtractPackage Package { get; set; } = package;
        public bool ShouldThrow { get; set; }
        public long SimulatedRemoteMaxFolio { get; set; }
        public long SimulatedRemoteNextCounter { get; set; } = 1;
        public int DryRunCalls { get; private set; }
        public int SyncCalls { get; private set; }
        public FirebirdWriteOperation? LastOperation { get; private set; }
        public HashSet<long> SyncedFolios { get; } = [];

        public Task<(bool Success, int PingMs, int TablesCount, long PesajesCount, string DateBounds, string Message)> TestConnectionAsync(
            FirebirdPlantaEndpoint endpoint, CancellationToken ct = default) =>
            Task.FromResult((true, 5, 10, (long)Package.Pesajes.Count, "OK", "OK"));

        public Task<FirebirdExtractPackage> QueryRemotePackageAsync(
            FirebirdPlantaEndpoint endpoint, DateOnly? desde, DateOnly? hasta, bool allowFallbackDemo, CancellationToken ct = default)
        {
            if (ShouldThrow)
            {
                throw new IOException("Falla simulada de conexión Firebird");
            }

            return Task.FromResult(Package);
        }

        public Task<FirebirdFolioSnapshot> GetRemoteFolioSnapshotAsync(FirebirdPlantaEndpoint endpoint, CancellationToken ct = default)
        {
            if (ShouldThrow)
            {
                return Task.FromResult(new FirebirdFolioSnapshot(false, "FakeFB", "WMDBSPC.GDB", 0, 0, 0, 1, "Falla simulada TCP"));
            }

            long next = Math.Max(SimulatedRemoteNextCounter, SimulatedRemoteMaxFolio + 1);
            return Task.FromResult(new FirebirdFolioSnapshot(true, "FakeFB", "WMDBSPC.GDB", SimulatedRemoteMaxFolio, 0, SimulatedRemoteNextCounter, next, "OK"));
        }

        public Task<FirebirdDryRunResult> DryRunPesajeSyncAsync(
            FirebirdPlantaEndpoint endpoint,
            Pesaje pesaje,
            Cliente? cliente,
            Producto? producto,
            FirebirdWriteOperation operation,
            string actor,
            CancellationToken ct = default)
        {
            DryRunCalls++;
            if (ShouldThrow)
            {
                return Task.FromResult(new FirebirdDryRunResult(
                    false, false, "WMDBSPC.GDB", 0, 1, false, false, false, false,
                    [new FirebirdPreflightCheckItem("Conexión Firebird", "FakeFB", false, false, "Falla simulada")],
                    "Falla simulada"));
            }

            bool isCreate = operation is FirebirdWriteOperation.CreateCompleted or FirebirdWriteOperation.CreatePendingTwoStep;
            bool collision = isCreate && SyncedFolios.Contains(pesaje.Folio);
            long next = Math.Max(SimulatedRemoteNextCounter, SimulatedRemoteMaxFolio + 1);
            return Task.FromResult(new FirebirdDryRunResult(
                !collision,
                true,
                "WMDBSPC.GDB",
                SimulatedRemoteMaxFolio,
                next,
                collision,
                true,
                true,
                true,
                [new FirebirdPreflightCheckItem("Prueba Firebird (ROLLBACK)", "DBPESAJES", !collision, false, "OK simulado sin escritura")],
                "Dry-Run Firebird OK"));
        }

        public Task<FirebirdPesajeSyncResult> SyncPesajeAsync(
            FirebirdPlantaEndpoint endpoint,
            Pesaje pesaje,
            Cliente? cliente,
            Producto? producto,
            FirebirdWriteOperation operation,
            string actor,
            CancellationToken ct = default)
        {
            if (ShouldThrow)
            {
                throw new IOException("Falla simulada al grabar en Firebird");
            }

            SyncCalls++;
            LastOperation = operation;
            SyncedFolios.Add(pesaje.Folio);
            if (pesaje.Folio > SimulatedRemoteMaxFolio)
            {
                SimulatedRemoteMaxFolio = pesaje.Folio;
            }

            long nextAfter = Math.Max(SimulatedRemoteNextCounter, pesaje.Folio + 1);
            SimulatedRemoteNextCounter = nextAfter;
            string tbl = operation == FirebirdWriteOperation.CreatePendingTwoStep ? "DBTRANSITO" : "DBPESAJES";
            return Task.FromResult(new FirebirdPesajeSyncResult(true, true, false, pesaje.Folio, nextAfter, tbl, $"Fake Sync {tbl} Folio {pesaje.Folio}"));
        }

        public List<Cliente> SyncedClientes { get; } = [];

        public Task SyncClienteDirectAsync(FirebirdPlantaEndpoint endpoint, Cliente cliente, string actor, CancellationToken ct = default)
        {
            SyncedClientes.Add(cliente);
            return Task.CompletedTask;
        }

        public Task DeleteClienteDirectIfUnusedAsync(FirebirdPlantaEndpoint endpoint, string rutRaw, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeMdbMigrationService(MdbExtractPackage package) : IMdbMigrationService
    {
        public bool ShouldThrow { get; set; }

        public Task<MdbExtractPackage> ExtractMdbPackageAsync(string mdbPath, CancellationToken ct = default)
        {
            if (ShouldThrow)
            {
                throw new InvalidOperationException("Falla simulada de lectura OLEDB");
            }

            return Task.FromResult(package);
        }

        public Task<(int PesajesImported, int ClientesImported, int ProductosImported, IReadOnlyList<string> Warnings)> ImportFromMdbAsync(
            string mdbPath, string usuario, CancellationToken ct = default) =>
            Task.FromResult((package.Pesajes.Count, package.Clientes.Count, package.Productos.Count, package.Warnings));
    }
}
