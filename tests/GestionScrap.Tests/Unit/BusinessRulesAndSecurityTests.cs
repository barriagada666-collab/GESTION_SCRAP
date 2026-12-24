using System.Globalization;
using System.IO.Compression;
using System.Text;
using GestionScrap.Application.DTOs;
using GestionScrap.Application.Services;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;
using GestionScrap.Domain.ValueObjects;
using GestionScrap.Infrastructure.Export;

namespace GestionScrap.Tests.Unit;

public sealed class BusinessRulesAndSecurityTests
{
    [Theory]
    [InlineData("76.218.764-5", "76218764-5", true)]
    [InlineData("07629801-K", "7629801k", true)]
    [InlineData("150713757", "15071375", true)]
    [InlineData("76218764-5", "96781200-K", false)]
    [InlineData("", "76218764-5", false)]
    public void RutChileno_MatchesExpectedVariants(string left, string right, bool expected)
    {
        Assert.Equal(expected, RutChileno.Matches(left, right));
    }

    [Fact]
    public void IsDuplicatePesaje_HandlesTalcahuanoHoraAndOtherPlantsFolio()
    {
        Pesaje[] existing =
        [
            new() { Planta = Planta.Santiago, Folio = 1001, HoraIngreso = new TimeOnly(8, 30) },
            new() { Planta = Planta.Talcahuano, Folio = 2002, HoraIngreso = new TimeOnly(9, 15) }
        ];

        Assert.True(BusinessRules.IsDuplicatePesaje(existing, 1001, Planta.Santiago, new TimeOnly(14, 0)));
        Assert.False(BusinessRules.IsDuplicatePesaje(existing, 2002, Planta.Talcahuano, new TimeOnly(10, 0)));
        Assert.True(BusinessRules.IsDuplicatePesaje(existing, 2002, Planta.Talcahuano, new TimeOnly(9, 15)));
    }

    [Fact]
    public void BuildMaterialTreeReport_AggregatesHierarchyAndUnassignedCodes()
    {
        MaterialGroupNode[] nodes =
        [
            new() { Id = 1, ParentId = null, Nombre = "SCRAP SUPERMERCADO", TipoNodo = NodoGrupoTipo.CarpetaGrupo, Orden = 1 },
            new() { Id = 2, ParentId = 1, Nombre = "Subgrupo Mix", TipoNodo = NodoGrupoTipo.CarpetaGrupo, Orden = 1 },
            new() { Id = 3, ParentId = 2, Nombre = "5300000009 · MIX", TipoNodo = NodoGrupoTipo.ProductoAsignado, CodigoProducto = "5300000009", Orden = 1 }
        ];

        Pesaje[] pesajes =
        [
            new() { Folio = 1, CodProducto = "5300000009", NomProducto = "SCRAP MIX SUPERMERCADO", PesoNeto = 12_000, FechaIngreso = new DateOnly(2026, 11, 10) },
            new() { Folio = 2, CodProducto = "NEWCODE01", NomProducto = "MATERIAL NUEVO", PesoNeto = 3_000, FechaIngreso = new DateOnly(2026, 11, 11) }
        ];

        Producto[] catalog =
        [
            new() { Codigo = "5300000009", Descripcion = "SCRAP MIX SUPERMERCADO" },
            new() { Codigo = "NEWCODE01", Descripcion = "MATERIAL NUEVO" }
        ];

        GrupoMaterialReportResultDto rep = BusinessRules.BuildMaterialTreeReport("Test", nodes, pesajes, catalog);

        Assert.Equal(15_000, rep.TotalKilos);
        Assert.Equal(1, rep.ProductosSinClasificarCount);
        Assert.Equal(12_000, rep.Filas.First(r => r.NodeId == 1).TotalKilos);
        Assert.Contains(rep.Filas, r => r.NodeId == -1 && r.TotalKilos == 3_000);

        // Excluir totales en cero omite nodos/carpetas sin kilos
        MaterialGroupNode[] withZero =
        [
            .. nodes,
            new() { Id = 4, ParentId = null, Nombre = "GRUPO VACIO", TipoNodo = NodoGrupoTipo.CarpetaGrupo, Orden = 2 }
        ];
        GrupoMaterialReportResultDto filtered = BusinessRules.BuildMaterialTreeReport("TestZero", withZero, pesajes, catalog, excluirTotalesCero: true);
        Assert.DoesNotContain(filtered.Filas, r => r.NodeId == 4);
    }

    [Fact]
    public void ComparativosYoYMoM_Estadisticas_And_Segmentacion_ExcludeZeroTotalsCleanly()
    {
        Pesaje[] data =
        [
            new() { Folio = 1, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 10_000, CodProducto = "5300000009", NomProducto = "MIX", RutCliente = "76100100-1", NomCliente = "PROV A", Patente = "AA11BB", FechaIngreso = new DateOnly(2025, 11, 10), GrupoMaterial = "SCRAP SUPERMERCADO & MIX" },
            new() { Folio = 2, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 15_000, CodProducto = "5300000009", NomProducto = "MIX", RutCliente = "76100100-1", NomCliente = "PROV A", Patente = "AA11BB", FechaIngreso = new DateOnly(2026, 10, 12), GrupoMaterial = "SCRAP SUPERMERCADO & MIX" },
            new() { Folio = 3, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 30_000, CodProducto = "5300000009", NomProducto = "MIX", RutCliente = "76100100-1", NomCliente = "PROV A", Patente = "BB22CC", FechaIngreso = new DateOnly(2026, 11, 10), GrupoMaterial = "SCRAP SUPERMERCADO & MIX" },
            new() { Folio = 4, Planta = Planta.Placilla, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 0, CodProducto = "5302000004", NomProducto = "STRETCH", RutCliente = "77200200-K", NomCliente = "PROV CERO", Patente = "S/P", FechaIngreso = new DateOnly(2026, 11, 15), GrupoMaterial = "SCRAP STRETCH FILM" }
        ];

        EstadisticaAvanzadaDto stats = BusinessRules.ComputeEstadisticas([data[2]], data, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        Assert.Equal(30.0, stats.TotalToneladas);
        Assert.Equal(10_000, stats.KilosMismoPeriodoAnioAnterior);
        Assert.Equal(200.0, stats.VariacionAnualYoYPct);

        IReadOnlyList<ComparativoMensualDto> mom = BusinessRules.BuildComparativoMensual(data, excluirTotalesCero: true);
        ComparativoMensualDto nov26 = mom.First(m => m.Anio == 2026 && m.Mes == 11);
        Assert.Equal(100.0, nov26.VariacionMoMPct); // 30k vs 15k (oct 2026)
        Assert.Equal(200.0, nov26.VariacionYoYPct); // 30k vs 10k (nov 2025)

        IReadOnlyList<ComparativoAnualDto> yoy = BusinessRules.BuildComparativoAnual(data, excluirTotalesCero: true);
        Assert.Equal(2, yoy.Count);
        Assert.Equal(350.0, yoy.First(y => y.Anio == 2026).VariacionAnualPct); // 45k vs 10k

        IReadOnlyList<SegmentacionItemDto> segNoZero = BusinessRules.BuildSegmentacion(
            SegmentacionDimension.Planta,
            [data[2], data[3]],
            [],
            new Dictionary<string, string>(),
            excluirTotalesCero: true);
        Assert.Single(segNoZero);
        Assert.DoesNotContain(segNoZero, s => s.KilosActual == 0);
    }

    [Fact]
    public void BuildAnalisisProveedores_ComputesParetoAbcAndSafeVariance()
    {
        DateOnly hoy = new(2026, 11, 26);
        Pesaje[] actuales =
        [
            new() { RutCliente = "89201400", NomCliente = "ENV. CORDILLERA", PesoNeto = 80_000, CodProducto = "5300000009", NomProducto = "MIX", FechaIngreso = hoy.AddDays(-2) },
            new() { RutCliente = "77774598", NomCliente = "GIAIER SPA", PesoNeto = 15_000, CodProducto = "5302000004", NomProducto = "STRETCH", FechaIngreso = hoy.AddDays(-5) },
            new() { RutCliente = "11697166", NomCliente = "OSCAR SAAVEDRA", PesoNeto = 5_000, CodProducto = "5301002001", NomProducto = "COLOR", FechaIngreso = hoy.AddDays(-10) }
        ];
        Pesaje[] anteriores =
        [
            new() { RutCliente = "89201400", NomCliente = "ENV. CORDILLERA", PesoNeto = 40_000, FechaIngreso = hoy.AddMonths(-1) }
        ];

        AnalisisProveedoresResultDto res = BusinessRules.BuildAnalisisProveedores("Periodo", hoy, actuales, anteriores, []);

        Assert.Equal(3, res.TotalProveedoresActivos);
        Assert.Equal(100_000, res.TotalKilos);
        Assert.Equal("A", res.Ranking[0].ClaseAbc);
        Assert.Equal(100.0, res.Ranking[0].VariacionPorcentual);
        Assert.Equal("B", res.Ranking[1].ClaseAbc);
        Assert.Equal("C", res.Ranking[2].ClaseAbc);
    }

    [Fact]
    public void PasswordSecurity_ValidatesCambias0ComplexityAndHashing()
    {
        Assert.True(PasswordSecurity.ValidateComplexity("Cambias0").Valid);
        Assert.False(PasswordSecurity.ValidateComplexity("corta1").Valid);

        (string h, string s) = PasswordSecurity.HashPassword("Cambias0");
        Assert.True(PasswordSecurity.VerifyPassword("Cambias0", h, s));
        Assert.False(PasswordSecurity.VerifyPassword("otra1234", h, s));
    }

    [Fact]
    public void DefaultRoleProfiles_AdministratorContainsAllPermissions()
    {
        PerfilUsuario admin = DefaultRoleProfiles.GetSeededProfiles().First(p => p.Id == 1);
        Assert.Equal(Enum.GetValues<PermisoSistema>().Length, admin.Permisos.Count);
    }

    [Fact]
    public void BuildAvanceRecepcionScrap_ReconcilesSixMaterialsFiveBlocksAndGiaierMovements()
    {
        DateOnly desde = new(2026, 11, 1);
        DateOnly hasta = new(2026, 11, 29);

        Cliente[] clientes =
        [
            new() { Rut = "89201400", Nombre = "ENV. IMPRESOS CORDILLERA SPA", Ciudad = "PLACILLA" },
            new() { Rut = "77774598", Nombre = "PROCESADORA GIAIER SPA", Ciudad = "LIMACHE" },
            new() { Rut = "96550110", Nombre = "RESITER S.A.", Ciudad = "SANTIAGO" },
            new() { Rut = "76222333", Nombre = "COMERCIAL PACIFICO LTDA", Ciudad = "SANTIAGO" }
        ];

        Pesaje[] pesajes =
        [
            // Oct-26 (mes anterior = 889,330 Kg simulados en 2 registros Recepción)
            new() { Folio = 1, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 580_130, CodProducto = "5300000009", NomProducto = "MIX SUPERMERCADO", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 10, 15) },
            new() { Folio = 2, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 309_200, CodProducto = "5301001000", NomProducto = "SUPER BASULIP", RutCliente = "96550110", NomCliente = "RESITER S.A.", FechaIngreso = new DateOnly(2026, 10, 20) },

            // Nov-25 (mismo mes año anterior = 100,000 Kg)
            new() { Folio = 3, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 100_000, CodProducto = "5300000009", NomProducto = "MIX SUPERMERCADO", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2025, 11, 12) },

            // Nov-26 Recepciones hasta 29/11/2026 (Total = 704,330 Kg exacto)
            new() { Folio = 10, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 359_970, CodProducto = "5300000009", NomProducto = "MIX SUPERMERCADO", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 11, 20) },
            new() { Folio = 11, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 58_140, CodProducto = "5301000002", NomProducto = "MIX POST INDUSTRIA", RutCliente = "11697166", NomCliente = "OSCAR SAAVEDRA", FechaIngreso = new DateOnly(2026, 11, 22) },
            new() { Folio = 12, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 147_250, CodProducto = "5301001000", NomProducto = "SUPER BASULIP", RutCliente = "96550110", NomCliente = "RESITER S.A.", FechaIngreso = new DateOnly(2026, 11, 25) },
            new() { Folio = 13, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 76_060, CodProducto = "5301000007", NomProducto = "RECAM", RutCliente = "77774598", NomCliente = "PROCESADORA GIAIER SPA", FechaIngreso = new DateOnly(2026, 11, 28) },
            new() { Folio = 14, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 2_830, CodProducto = "5302000004", NomProducto = "STRETCH", RutCliente = "77774598", NomCliente = "PROCESADORA GIAIER SPA", FechaIngreso = new DateOnly(2026, 11, 29) },
            new() { Folio = 15, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, PesoNeto = 60_080, CodProducto = "5300000006", NomProducto = "ALTA HDPE", RutCliente = "76222333", NomCliente = "COMERCIAL PACIFICO LTDA", FechaIngreso = new DateOnly(2026, 11, 29) },

            // Movimientos Tipo 2 (Despacho) y Tipo 3 (Interno) de GIAIER en Nov-26: deben aparecer SOLO en PROCESADORA GIAIER SPA
            new() { Folio = 16, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.DespachoCarga, PesoNeto = 107_740, CodProducto = "5300000009", NomProducto = "MIX SUPERMERCADO", RutCliente = "77774598", NomCliente = "PROCESADORA GIAIER SPA", FechaIngreso = new DateOnly(2026, 11, 18) },
            new() { Folio = 17, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.MovimientoInterno, PesoNeto = 42_130, CodProducto = "5301001003", NomProducto = "BASULIP SERVICIO", RutCliente = "77774598", NomCliente = "PROCESADORA GIAIER SPA", FechaIngreso = new DateOnly(2026, 11, 26) }
        ];

        AvanceRecepcionScrapDto dto = BusinessRules.BuildAvanceRecepcionScrap(desde, hasta, Planta.Santiago, pesajes, clientes);

        Assert.Equal("oct-26", dto.MesAnteriorLabel);
        Assert.Equal("nov-25", dto.MesAnioAntLabel);
        Assert.Equal(704_330, dto.TotalCorteActual);
        Assert.Equal(889_330, dto.TotalMesAnterior);
        Assert.Equal(100_000, dto.TotalMismoMesAnioAnt);
        Assert.Equal(62_910, dto.DeltaUltimoDia); // 2,830 + 60,080 del 29/11
        Assert.Equal(6, dto.ResumenMateriales.Count);
        Assert.Contains(dto.ResumenMateriales, m => m.Material == "MIX POST INDUSTRIA" && m.KilosTotalPlanta == 58_140);
        Assert.Equal(dto.TotalCorteActual, dto.ResumenMateriales.Sum(m => m.KilosTotalPlanta));
        Assert.Equal(dto.TotalCorteActual, dto.ProveedoresPorBloque.Sum(p => p.KilosAcumuladoCorte));
        Assert.Equal(dto.TotalCorteActual, dto.DetalleBodegaVicky.Sum(v => v.Kilos));

        // GIAIER consolidado (Tipo 1: 76,060 + 2,830 = 78,890; Tipo 2: 107,740; Tipo 3: 42,130 => 228,760 Kg exactos)
        Assert.Equal(228_760, dto.TotalGiaierKilos);
        Assert.Equal(4, dto.TotalGiaierViajes);
    }

    [Fact]
    public void RutChileno_ValidatesMismatchDvHistoricalBodyAndTrailingHyphen()
    {
        Assert.Equal("7629801", RutChileno.NormalizeBody("7629801K"));
        Assert.Equal("15071375", RutChileno.NormalizeBody("150713757"));
        Assert.True(RutChileno.Matches("15071375-K", "15071375"));
        Assert.False(RutChileno.Matches("76218764-5", "76218764-9"));
        Assert.False(RutChileno.ValidateAndFormat("76218764-").IsValid);
    }

    [Fact]
    public void WeighingRules_DetectsSubBasisPointOverToleranceAndRejectsEqualTwoStep()
    {
        WeightDiscrepancyResult tiny = WeighingRules.EvaluateWeightDiscrepancy(100_001, 100_000, 0.0);
        Assert.True(tiny.RequiereAutorizacion);

        Assert.Throws<ArgumentException>(() => WeighingRules.ResolveTwoStepMeasurements(12_500, 12_500, "KG", "KG"));
    }

    [Fact]
    public void SecurityRules_VerifyPasswordInvalidBase64AndEmptyProfileNoFallback()
    {
        Assert.False(PasswordSecurity.VerifyPassword("Secret123", "not-valid-base64!", "bad+salt="));

        PersistenceMockRepoStub stub = new();
        SecuritySessionService svc = new(stub);
        Usuario customUser = new()
        {
            Id = 99,
            NombreUsuario = "custom_zero",
            PerfilId = 77,
            NombrePerfil = "SinPermisos",
            Activo = true,
            PermisosPersonalizados = []
        };
        PerfilUsuario emptyProfile = new()
        {
            Id = 77,
            Nombre = "SinPermisos",
            EsSistema = false,
            Permisos = []
        };
        Assert.Empty(svc.GetEffectivePermissions(customUser, emptyProfile));
    }

    [Fact]
    public void PdfTicketExportService_ProducesValidXrefOffsetsAndDecompressibleVectorContent()
    {
        PdfTicketExportService pdfSvc = new();
        TicketPesajePdfModel model = new(
            PesajeId: 10,
            FolioNumero: 2740,
            FolioTexto: "002740",
            TipoPesajeTitulo: "RECEPCIÓN DE CARGA",
            EmpresaNombre: "CAMBIASO HNOS. S.A.C.",
            PlantaEncabezado: "VIRGINIA BRAVO 655 · PLACILLA (BOD. VICKY)",
            EstadoTexto: "Confirmado",
            EsAnulado: false,
            EsPendienteSegunda: false,
            PatenteAcoplado: "CH-HW-80",
            ClienteTexto: "89201400-1 - ENV. IMPRESOS CORDILLERA SPA",
            ProductoTexto: "5300000009 - SCRAP MIX SUPERMERCADO",
            ChoferTexto: "JUAN PEREZ",
            CantidadFardosTexto: "51",
            GuiaDespachoTexto: "1333023",
            OrigenDestinoTexto: "P. ALTO -> PLACILLA",
            BasculaTexto: "Báscula Principal",
            OrdenErpTexto: "-",
            PesoBrutoKg: 30_440,
            PesoTaraKg: 14_990,
            PesoNetoKg: 15_450,
            UnidadMedida: "KG",
            PrimeraMedicionKg: null,
            EntradaFechaHora: "27-11-2026 08:41",
            OperadorEntrada: "CARLOS VALDIVIA",
            SalidaFechaHora: "27-11-2026 09:38",
            OperadorSalida: "CARLOS VALDIVIA",
            Observaciones: "GUIA 1333023 / P. ALTO / 51 FARDOS",
            EmitidoFechaHora: "09-12-2026 10:30",
            FooterSistemaTexto: "Gestión de Scrap v7.0.2 - N° Folio: 002740");

        byte[] bytes = pdfSvc.GenerateTicketPdfBytes(model);
        string ascii = Encoding.ASCII.GetString(bytes);

        int startXrefIdx = ascii.LastIndexOf("startxref\n", StringComparison.Ordinal);
        Assert.True(startXrefIdx > 0);
        string afterStartXref = ascii[(startXrefIdx + 10)..];
        string offsetLine = afterStartXref[..afterStartXref.IndexOf('\n')].Trim();
        int xrefPos = int.Parse(offsetLine, CultureInfo.InvariantCulture);
        Assert.Equal("xref", ascii.Substring(xrefPos, 4));

        // Verificar que cada offset de objeto en xref apunta exactamente al encabezado "<id> 0 obj"
        string xrefSection = ascii[xrefPos..ascii.IndexOf("\ntrailer", xrefPos, StringComparison.Ordinal)];
        string[] xrefLines = xrefSection.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 3; i < xrefLines.Length; i++)
        {
            string trimmed = xrefLines[i].Trim();
            if (trimmed.EndsWith(" n", StringComparison.Ordinal))
            {
                int objOffset = int.Parse(trimmed[..10], CultureInfo.InvariantCulture);
                int objId = i - 2;
                Assert.StartsWith($"{objId} 0 obj\n", ascii[objOffset..], StringComparison.Ordinal);
            }
        }

        // Descomprimir stream del objeto 6 (contenido de página) y verificar vectores/textos reales
        int obj6Pos = ascii.IndexOf("\n6 0 obj\n", StringComparison.Ordinal);
        int streamStart = ascii.IndexOf("stream\n", obj6Pos, StringComparison.Ordinal) + 7;
        int streamEnd = ascii.IndexOf("\nendstream", streamStart, StringComparison.Ordinal);
        byte[] compressed = bytes[streamStart..streamEnd];
        using MemoryStream compMs = new(compressed);
        using ZLibStream zlib = new(compMs, CompressionMode.Decompress);
        using StreamReader sr = new(zlib, Encoding.ASCII);
        string contentStream = sr.ReadToEnd();

        Assert.Contains("TICKET DE PESAJE COMERCIAL", contentStream, StringComparison.Ordinal);
        Assert.Contains("002740", contentStream, StringComparison.Ordinal);
        Assert.Contains(GestionScrap.Domain.AppMetadata.CompanyRut, contentStream, StringComparison.Ordinal);
        Assert.DoesNotContain("TRANSPORTISTA", contentStream, StringComparison.Ordinal);
        Assert.Contains("CANTIDAD DE FARDOS:", contentStream, StringComparison.Ordinal);
        Assert.Contains("DE DESPACHO:", contentStream, StringComparison.Ordinal);
        Assert.Contains("PESO BRUTO", contentStream, StringComparison.Ordinal);
        Assert.Contains("PESO TARA", contentStream, StringComparison.Ordinal);
        Assert.Contains("PESO NETO", contentStream, StringComparison.Ordinal);
        Assert.Contains("0 0 0 rg", contentStream, StringComparison.Ordinal);
        Assert.Contains("0.043 0.235 0.365 RG", contentStream, StringComparison.Ordinal);
        Assert.Contains("0.788 0.643 0.431 RG", contentStream, StringComparison.Ordinal);
        Assert.Contains("30.440 kg", contentStream, StringComparison.Ordinal);
        Assert.Contains("15.450 kg", contentStream, StringComparison.Ordinal);
        Assert.Contains("/Im1 Do", contentStream, StringComparison.Ordinal);

        // Validar generación con cifras pequeñas (0 kg) y largas (125.450 kg) sin colisión ni desborde de marco
        byte[] smallBytes = pdfSvc.GenerateTicketPdfBytes(model with { PesoBrutoKg = 0, PesoTaraKg = 0, PesoNetoKg = 0 });
        byte[] largeBytes = pdfSvc.GenerateTicketPdfBytes(model with { PesoBrutoKg = 195_450, PesoTaraKg = 70_000, PesoNetoKg = 125_450 });
        Assert.True(smallBytes.Length > 1000 && largeBytes.Length > 1000);

        TicketDisplayOptions optMin = TicketDisplayOptions.CreateAllVisible();
        optMin.MostrarFardos = false;
        optMin.MostrarPesosColumna = false;
        byte[] filteredBytes = pdfSvc.GenerateTicketPdfBytes(model with { DisplayOptions = optMin });
        string filteredAscii = Encoding.ASCII.GetString(filteredBytes);
        int obj6F = filteredAscii.IndexOf("6 0 obj\n", StringComparison.Ordinal);
        int stStartF = filteredAscii.IndexOf("stream\n", obj6F, StringComparison.Ordinal) + 7;
        int stEndF = filteredAscii.IndexOf("\nendstream", stStartF, StringComparison.Ordinal);
        using MemoryStream compMsF = new(filteredBytes[stStartF..stEndF]);
        using ZLibStream zlibF = new(compMsF, CompressionMode.Decompress);
        using StreamReader srF = new(zlibF, Encoding.ASCII);
        string filteredStream = srF.ReadToEnd();
        Assert.DoesNotContain("CANTIDAD DE FARDOS:", filteredStream, StringComparison.Ordinal);
        Assert.DoesNotContain("PESO BRUTO", filteredStream, StringComparison.Ordinal);
    }

    [Fact]
    public void AvanceCutoffAndOfficialFileName_HandlesMonthAndYearRollovers()
    {
        Assert.Equal(new DateOnly(2026, 12, 23), BusinessRules.ResolveDefaultAvanceCutDate(new DateOnly(2026, 12, 24)));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 23)), BusinessRules.ResolveDefaultAvanceRange(new DateOnly(2026, 12, 24)));

        // Cambio de mes estándar y año bisiesto
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), BusinessRules.ResolveDefaultAvanceRange(new DateOnly(2026, 3, 1)));
        Assert.Equal((new DateOnly(2024, 2, 1), new DateOnly(2024, 2, 29)), BusinessRules.ResolveDefaultAvanceRange(new DateOnly(2024, 3, 1)));

        // Cambio de año (1 de enero -> 31 de diciembre del año anterior)
        Assert.Equal(new DateOnly(2026, 12, 31), BusinessRules.ResolveDefaultAvanceCutDate(new DateOnly(2027, 1, 1)));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), BusinessRules.ResolveDefaultAvanceRange(new DateOnly(2027, 1, 1)));

        // Regla obligatoria de nombre sin sufijos
        Assert.Equal("AVANCE DE RECEPCION DE SCRAP AL 23-12-2026.xlsx", BusinessRules.ResolveOfficialAvanceFileName(new DateOnly(2026, 12, 23), ".xlsx"));
        Assert.Equal("AVANCE DE RECEPCION DE SCRAP AL 23-12-2026.pdf", BusinessRules.ResolveOfficialAvanceFileName(new DateOnly(2026, 12, 23), "pdf"));
    }

    [Fact]
    public void AuditPesajesIntegrity_DetectsPostCutoffWeightsPendingAnnulledAndDuplicatesWithoutMutating()
    {
        DateOnly desde = new(2026, 12, 1);
        DateOnly corte = new(2026, 12, 23);

        Pesaje[] pesajes =
        [
            new() { Id = 1, Folio = 100, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Confirmado, PesoBruto = 20_000, PesoTara = 8_000, PesoNeto = 12_000, CodProducto = "5300000009", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 12, 10) },
            // Diferencia histórica de peso (no debe alterar la base)
            new() { Id = 2, Folio = 101, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Confirmado, PesoBruto = 20_000, PesoTara = 8_000, PesoNeto = 11_500, CodProducto = "5300000009", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 12, 12) },
            // Folio duplicado
            new() { Id = 3, Folio = 100, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Confirmado, PesoBruto = 15_000, PesoTara = 7_000, PesoNeto = 8_000, CodProducto = "5300000009", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 12, 15) },
            // En tránsito
            new() { Id = 4, Folio = 102, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.PendienteSegundaMedicion, PesoBruto = 18_000, PesoTara = 0, PesoNeto = 0, CodProducto = "5300000009", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 12, 23) },
            // Anulado
            new() { Id = 5, Folio = 103, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Anulado, PesoBruto = 14_000, PesoTara = 6_000, PesoNeto = 8_000, CodProducto = "5300000009", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 12, 22) },
            // Post-corte (> 23-12-2026): debe excluirse y quedar auditado
            new() { Id = 6, Folio = 104, Planta = Planta.Santiago, TipoPesaje = TipoPesaje.RecepcionCarga, Estado = EstadoPesaje.Confirmado, PesoBruto = 16_000, PesoTara = 7_000, PesoNeto = 9_000, CodProducto = "5300000009", RutCliente = "89201400", NomCliente = "ENV. IMPRESOS CORDILLERA SPA", FechaIngreso = new DateOnly(2026, 12, 24) }
        ];

        PesajeIntegrityAuditDto audit = BusinessRules.AuditPesajesIntegrity(pesajes, desde, corte, Planta.Santiago);
        Assert.Equal(6, audit.TotalEvaluados);
        Assert.Equal(3, audit.RegistrosValidosConfirmados);
        Assert.Equal(1, audit.RegistrosPostCorteExcluidos);
        Assert.Equal(1, audit.RegistrosPendientes);
        Assert.Equal(1, audit.RegistrosAnulados);
        Assert.Equal(1, audit.RegistrosPesosInconsistentes);
        Assert.Equal(1, audit.FoliosDuplicados);
        Assert.Equal(5, audit.Observaciones.Count);
        Assert.Equal(11_500, pesajes[1].PesoNeto);
    }

    [Fact]
    public void PdfAvanceExportService_GeneratesValidMultiPagePdfWithTotalsAndXref()
    {
        AvanceRecepcionExportPayload payload = new(
            FechaDesde: new DateOnly(2026, 12, 1),
            FechaHasta: new DateOnly(2026, 12, 23),
            PlantaLabel: "Santiago",
            MesAnioAntLabel: "dic-25",
            MesAnteriorLabel: "nov-26",
            FechaDiaAnterior: new DateOnly(2026, 12, 23),
            FilasProveedores:
            [
                new AvanceProveedorFilaPayload("PROVEEDORES MIX", "PLACILLA", "ENV. IMPRESOS CORDILLERA SPA", 310_000, 359_970, 22_000, 386_860),
                new AvanceProveedorFilaPayload("PROVEEDORES AGRÍCOLA", "LIMACHE", "PROCESADORA GIAIER SPA", 180_000, 160_930, 10_970, 193_440)
            ],
            ResumenMateriales:
            [
                new AvanceMaterialResumenPayload("MIX ENV. CORDILLERA", 386_860, 386_860, 359_970),
                new AvanceMaterialResumenPayload("SUPER BASULIP", 96_320, 96_320, 160_930),
                new AvanceMaterialResumenPayload("RECAM", 87_360, 87_360, 91_710)
            ],
            DetalleBodegaVicky:
            [
                new AvanceDetalleProductoPayload("5300000009", "SCRAP MIX SUPERMERCADO", "ENV. IMPRESOS CORDILLERA SPA", "Recepcion de carga", 20, 386_860)
            ],
            DetalleGiaier:
            [
                new AvanceDetalleProductoPayload("5300000009", "SCRAP MIX SUPERMERCADO", "PROCESADORA GIAIER SPA", "Despacho de Carga", 5, 139_060)
            ],
            TotalMesAnteriorGlobal: 735_440,
            TotalDiaAnteriorGlobal: 32_970,
            TotalCorteGlobal: 580_300,
            TotalGiaierKilos: 263_530);

        PdfAvanceExportService svc = new();
        byte[] bytes = svc.GenerateAvancePdfBytes(payload);
        string ascii = Encoding.ASCII.GetString(bytes);

        Assert.StartsWith("%PDF-1.4\n", ascii, StringComparison.Ordinal);
        Assert.Contains("/Count 2", ascii, StringComparison.Ordinal);
        int startXrefIdx = ascii.LastIndexOf("startxref\n", StringComparison.Ordinal);
        Assert.True(startXrefIdx > 0);
        string offsetLine = ascii[(startXrefIdx + 10)..];
        int xrefPos = int.Parse(offsetLine[..offsetLine.IndexOf('\n')].Trim(), CultureInfo.InvariantCulture);
        Assert.Equal("xref", ascii.Substring(xrefPos, 4));

        // Verificar texto descomprimido del stream de página 1 (objeto 6)
        int obj6Pos = ascii.IndexOf("\n6 0 obj\n", StringComparison.Ordinal);
        int stStart = ascii.IndexOf("stream\n", obj6Pos, StringComparison.Ordinal) + 7;
        int stEnd = ascii.IndexOf("\nendstream", stStart, StringComparison.Ordinal);
        using MemoryStream compMs = new(bytes[stStart..stEnd]);
        using ZLibStream zlib = new(compMs, CompressionMode.Decompress);
        using StreamReader sr = new(zlib, Encoding.ASCII);
        string p1 = sr.ReadToEnd();
        Assert.Contains("AVANCE DE RECEPCION DE SCRAP AL 23-12-2026 \\(VICKY\\)", p1, StringComparison.Ordinal);
        Assert.DoesNotContain("23-12-20...", p1, StringComparison.Ordinal);
        Assert.Contains("580.300 Kg", p1, StringComparison.Ordinal);
        Assert.Contains("dic-25", p1, StringComparison.Ordinal);
    }

    private sealed class PersistenceMockRepoStub : IScrapRepository
    {
        public string DatabasePath => ":memory:";
        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<Pesaje>> GetPesajesAsync(Planta? planta = null, DateOnly? desde = null, DateOnly? hasta = null, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Pesaje>>([]);
        public Task<IReadOnlyList<Pesaje>> SearchPesajesByFolioAsync(string folioQuery, Planta? planta = null, int limit = 60, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Pesaje>>([]);
        public Task<IReadOnlyList<Cliente>> GetClientesAsync(Planta? planta = null, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Cliente>>([]);
        public Task<IReadOnlyList<Producto>> GetProductosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Producto>>([]);
        public Task<IReadOnlyList<MaterialGroupNode>> GetMaterialNodesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<MaterialGroupNode>>([]);
        public Task<MaterialGroupNode> SaveMaterialNodeAsync(MaterialGroupNode node, string usuario, CancellationToken ct = default) => throw new NotSupportedException();
        public Task MoveMaterialNodeAsync(long nodeId, long? newParentId, int newOrden, string usuario, CancellationToken ct = default) => Task.CompletedTask;
        public Task SwapMaterialNodeOrderAsync(long nodeId, bool moveUp, string usuario, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteMaterialNodeAsync(long nodeId, bool deleteSubtree, string usuario, CancellationToken ct = default) => Task.CompletedTask;
        public Task<(int Imported, int Duplicates)> ImportPesajesAsync(IEnumerable<Pesaje> pesajes, Planta planta, string usuario, CancellationToken ct = default) => Task.FromResult((0, 0));
        public Task<(int Imported, int Updated, int Duplicates)> ImportPesajesWithModeAsync(IEnumerable<Pesaje> pesajes, bool updateDifferences, string usuario, CancellationToken ct = default) => Task.FromResult((0, 0, 0));
        public Task UpsertClientesAsync(IEnumerable<Cliente> clientes, string usuario, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpsertProductosAsync(IEnumerable<Producto> productos, string usuario, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> PurgeAllPesajesAsync(string usuario, CancellationToken ct = default) => Task.FromResult(0);
        public Task<SqliteCleanResult> CleanDatabaseAsync(SqliteCleanScope scope, Planta? planta, string usuario, CancellationToken ct = default) =>
            Task.FromResult(new SqliteCleanResult(scope, planta, 0, 0, 0, 0, 0, 0, 0, 0));
        public Task<IReadOnlyList<AuditLogEntry>> GetAuditLogsAsync(int limit = 500, string? accion = null, string? usuario = null, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AuditLogEntry>>([]);
        public Task AddAuditLogAsync(AuditLogEntry entry, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<ImportacionHistorial>> GetImportHistoryAsync(int limit = 200, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ImportacionHistorial>>([]);
        public Task AddImportHistoryAsync(ImportacionHistorial item, CancellationToken ct = default) => Task.CompletedTask;
        public Task<DatabaseSummaryMetrics> GetDatabaseSummaryMetricsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<PerfilUsuario>> GetPerfilesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PerfilUsuario>>([]);
        public Task<PerfilUsuario?> GetPerfilByIdAsync(long id, CancellationToken ct = default) => Task.FromResult<PerfilUsuario?>(null);
        public Task<PerfilUsuario> SavePerfilAsync(PerfilUsuario perfil, string actor, CancellationToken ct = default) => throw new NotSupportedException();
        public Task DeletePerfilAsync(long id, string actor, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<Usuario>> GetUsuariosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Usuario>>([]);
        public Task<Usuario?> GetUsuarioByNombreAsync(string nombreUsuario, CancellationToken ct = default) => Task.FromResult<Usuario?>(null);
        public Task SaveUsuarioAsync(Usuario usuario, string actor, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteUsuarioAsync(long id, string actor, CancellationToken ct = default) => Task.CompletedTask;
        public Task<string> BackupDatabaseAsync(string destinationPath, CancellationToken ct = default) => Task.FromResult(destinationPath);
        public Task<DatabaseIntegrityReport> VerifyIntegrityAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }
}
