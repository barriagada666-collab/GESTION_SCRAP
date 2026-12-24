using System.Globalization;
using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;

namespace GestionScrap.Infrastructure.Export;

/// <summary>
/// Exportador nativo .xlsx con ClosedXML estilizado según la identidad corporativa Cambiaso,
/// con soporte para informes estándar, selecciones específicas, análisis personalizados y bitácora de importaciones.
/// </summary>
public sealed class ClosedXmlExcelExportService : IExcelExportService
{
    private static readonly XLColor PetrolDark = XLColor.FromHtml("#0B3C5D");
    private static readonly XLColor GoldAccent = XLColor.FromHtml("#C9A46E");
    private static readonly XLColor TealAccent = XLColor.FromHtml("#0891B2");
    private static readonly XLColor ZebraFill = XLColor.FromHtml("#F8FAFC");
    private static readonly XLColor TotalFill = XLColor.FromHtml("#E2E8F0");

    public string ExportInformeResumen(
        string filePath,
        string tituloPeriodo,
        IReadOnlyList<(string Planta, int Viajes, long Kilos)> porPlanta,
        IReadOnlyList<(string Grupo, int Viajes, long Kilos, double Porcentaje)> porGrupo,
        IReadOnlyList<(string Rut, string Proveedor, int Viajes, long Kilos, double Porcentaje)> topProveedores,
        IReadOnlyList<Pesaje> detallePesajes)
    {
        using XLWorkbook wb = new();

        IXLWorksheet wsRes = wb.Worksheets.Add("Resumen Ejecutivo");
        WriteBanner(wsRes, "CAMBIASO HNOS. · INFORME RESUMEN DE PESAJES Y SCRAP", $"Período: {tituloPeriodo}", 4);

        int r = 5;
        WriteSectionHeader(wsRes, r++, "DISTRIBUCIÓN POR PLANTA", ["Planta", "Viajes", "Kilos Netos", "% Participación"], TealAccent);
        r++;
        int plStart = r;
        foreach ((string Planta, int Viajes, long Kilos) p in porPlanta)
        {
            WriteRowValues(wsRes, r, [p.Planta, p.Viajes, p.Kilos, 0.0], isZebra: (r - plStart) % 2 == 1);
            wsRes.Cell(r, 4).Style.NumberFormat.Format = "0.0%";
            r++;
        }

        if (porPlanta.Count > 0)
        {
            int plEnd = r - 1;
            int plTot = r;
            ApplyPercentageShareFormulaColumn(wsRes, plStart, plEnd, plTot, numeratorCol: 3, pctCol: 4, "0.0%");
            AppendFormulaTotalRow(wsRes, plStart, plEnd, plTot, colCount: 4, "TOTAL PLANTAS", [2, 3, 4], new() { [4] = "0.0%" });
            ApplyDataBar(wsRes, plStart, plEnd, col: 3, TealAccent);
            r++;
        }

        r += 2;
        WriteSectionHeader(wsRes, r++, "TOP PROVEEDORES DEL PERÍODO", ["RUT / Razón Social", "Viajes", "Kilos Netos", "% Participación"], PetrolDark);
        r++;
        int tpStart = r;
        foreach ((string Rut, string Proveedor, int Viajes, long Kilos, double Porcentaje) tp in topProveedores)
        {
            string label = string.IsNullOrWhiteSpace(tp.Rut) ? tp.Proveedor : $"{tp.Rut} · {tp.Proveedor}";
            WriteRowValues(wsRes, r, [label, tp.Viajes, tp.Kilos, tp.Porcentaje / 100.0], isZebra: (r - tpStart) % 2 == 1);
            wsRes.Cell(r, 4).Style.NumberFormat.Format = "0.0%";
            r++;
        }

        if (topProveedores.Count > 0)
        {
            int tpEnd = r - 1;
            AppendFormulaTotalRow(wsRes, tpStart, tpEnd, r, colCount: 4, "TOTAL TOP PROVEEDORES", [2, 3, 4], new() { [4] = "0.0%" });
            ApplyDataBar(wsRes, tpStart, tpEnd, col: 3, PetrolDark);
        }

        IXLWorksheet wsGrp = wb.Worksheets.Add("Grupos Material");
        WriteBanner(wsGrp, "CONSOLIDADO POR GRUPO DE MATERIAL", $"Período: {tituloPeriodo}", 4);
        WriteSectionHeader(wsGrp, 5, "GRUPOS DE MATERIAL", ["Grupo Padre", "Viajes", "Kilos Netos", "%"], PetrolDark);
        int grStart = 7;
        int gr = grStart;
        foreach ((string Grupo, int Viajes, long Kilos, double Porcentaje) g in porGrupo)
        {
            WriteRowValues(wsGrp, gr, [g.Grupo, g.Viajes, g.Kilos, g.Porcentaje / 100.0], isZebra: (gr - grStart) % 2 == 1);
            wsGrp.Cell(gr, 4).Style.NumberFormat.Format = "0.0%";
            gr++;
        }

        if (porGrupo.Count > 0)
        {
            int grEnd = gr - 1;
            ApplyPercentageShareFormulaColumn(wsGrp, grStart, grEnd, gr, numeratorCol: 3, pctCol: 4, "0.0%");
            AppendFormulaTotalRow(wsGrp, grStart, grEnd, gr, colCount: 4, "TOTAL GRUPOS DE MATERIAL", [2, 3, 4], new() { [4] = "0.0%" });
            ApplyDataBar(wsGrp, grStart, grEnd, col: 3, TealAccent);
        }

        IXLWorksheet wsDet = wb.Worksheets.Add("Movimientos");
        WriteBanner(wsDet, "DETALLE DE MOVIMIENTOS DEL PERÍODO", $"Período: {tituloPeriodo}", 9);
        WriteHeaders(wsDet, 5, ["Folio", "Planta", "Fecha", "Patente", "RUT", "Proveedor", "Código", "Producto", "Neto Kg"]);
        int drStart = 6;
        int dr = drStart;
        foreach (Pesaje p in detallePesajes)
        {
            WriteRowValues(
                wsDet,
                dr,
                [p.Folio, p.Planta.ToShortTitle(), p.FechaIngreso, p.Patente, p.RutCliente, p.NomCliente, p.CodProducto, p.NomProducto, p.PesoNeto],
                isZebra: (dr - drStart) % 2 == 1);
            dr++;
        }

        if (detallePesajes.Count > 0)
        {
            AppendFormulaTotalRow(wsDet, drStart, dr - 1, dr, colCount: 9, $"TOTAL ({detallePesajes.Count:N0} movs.)", [9]);
        }

        FinalizeWorksheet(wsRes, spanCols: 4, freezeRow: 4, minWidth: 14, maxWidth: 48);
        FinalizeWorksheet(wsGrp, spanCols: 4, freezeRow: 6, minWidth: 14, maxWidth: 44);
        FinalizeWorksheet(wsDet, spanCols: 9, freezeRow: 5, minWidth: 11, maxWidth: 46);
        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportGrupoMaterialJerarquico(
        string filePath,
        string periodoLabel,
        IReadOnlyList<(int Nivel, string Nombre, string Tipo, string CodigoProducto, int Viajes, long Kilos, double Porcentaje)> nodosPlanos,
        long totalKilos)
    {
        using XLWorkbook wb = new();
        IXLWorksheet ws = wb.Worksheets.Add("Árbol Grupos Material");
        WriteBanner(ws, "CAMBIASO HNOS. · INFORME JERÁRQUICO POR GRUPO DE MATERIAL", periodoLabel, 6);
        WriteHeaders(ws, 5, ["Jerarquía / Nodo", "Nivel / Tipo", "Código Prod.", "Viajes", "Kilos Netos", "% del Total"]);

        int r = 6;
        List<int> rootRows = [];
        foreach (var n in nodosPlanos)
        {
            string indent = n.Nivel == 0 ? string.Empty : new string(' ', n.Nivel * 4) + "└─ ";
            WriteRowValues(ws, r, [indent + n.Nombre, n.Tipo, n.CodigoProducto, n.Viajes, n.Kilos, n.Porcentaje / 100.0], isZebra: (r - 6) % 2 == 1);
            ws.Cell(r, 6).Style.NumberFormat.Format = "0.00%";

            if (n.Nivel == 0)
            {
                rootRows.Add(r);
                IXLRange rowRange = ws.Range(r, 1, r, 6);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = TotalFill;
            }

            r++;
        }

        ws.Cell(r, 1).Value = "TOTAL GENERAL (NIVEL RAÍZ)";
        if (rootRows.Count > 0)
        {
            ws.Cell(r, 4).FormulaA1 = "=" + string.Join("+", rootRows.Select(rr => $"D{rr}"));
            ws.Cell(r, 5).FormulaA1 = "=" + string.Join("+", rootRows.Select(rr => $"E{rr}"));
            ws.Cell(r, 6).FormulaA1 = "=" + string.Join("+", rootRows.Select(rr => $"F{rr}"));
            ApplyDataBar(ws, 6, r - 1, col: 5, TealAccent);
        }
        else if (nodosPlanos.Count > 0)
        {
            ws.Cell(r, 4).FormulaA1 = $"=SUM(D6:D{r - 1})";
            ws.Cell(r, 5).FormulaA1 = $"=SUM(E6:E{r - 1})";
            ws.Cell(r, 6).FormulaA1 = $"=SUM(F6:F{r - 1})";
        }
        else
        {
            ws.Cell(r, 5).Value = totalKilos;
        }

        ws.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
        ws.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
        ws.Cell(r, 6).Style.NumberFormat.Format = "0.00%";
        StyleSubtotalRow(ws.Range(r, 1, r, 6), "#0B3C5D", whiteText: true);

        FinalizeWorksheet(ws, spanCols: 6, freezeRow: 5, minWidth: 12, maxWidth: 50);
        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportAnalisisProveedores(
        string filePath,
        string periodoLabel,
        IReadOnlyList<(string Rut, string RazonSocial, string Ciudad, int Viajes, long Kilos, double Participacion, double Acumulado, string ClaseAbc, double PromedioKg, string ProductoTop)> ranking,
        IReadOnlyList<(string Grupo, int Viajes, long Kilos, double Porcentaje)>? desgloseSeleccionado,
        IReadOnlyList<Pesaje>? entregasSeleccionado,
        string? proveedorSeleccionadoNombre)
    {
        using XLWorkbook wb = new();

        IXLWorksheet wsRank = wb.Worksheets.Add("Ranking Pareto ABC");
        WriteBanner(wsRank, "CAMBIASO HNOS. · ANÁLISIS ROBUSTO DE PROVEEDORES (PARETO ABC)", periodoLabel, 10);
        WriteHeaders(wsRank, 5, ["RUT", "Proveedor / Razón Social", "Ciudad", "Clase ABC", "Viajes", "Kilos Netos", "% Partic.", "% Acum.", "Prom. Kg/Viaje", "Grupo Principal"]);

        int r = 6;
        foreach (var item in ranking)
        {
            WriteRowValues(
                wsRank,
                r,
                [item.Rut, item.RazonSocial, item.Ciudad, item.ClaseAbc, item.Viajes, item.Kilos, item.Participacion / 100.0, item.Acumulado / 100.0, item.PromedioKg, item.ProductoTop],
                isZebra: (r - 6) % 2 == 1);

            wsRank.Cell(r, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            wsRank.Cell(r, 7).Style.NumberFormat.Format = "0.00%";
            wsRank.Cell(r, 8).Style.NumberFormat.Format = "0.00%";
            r++;
        }

        if (ranking.Count > 0)
        {
            int rankEnd = r - 1;
            AppendFormulaTotalRow(wsRank, 6, rankEnd, r, colCount: 10, $"TOTAL PROVEEDORES ({ranking.Count:N0})", [5, 6, 7], new() { [7] = "0.00%" });
            wsRank.Cell(r, 9).FormulaA1 = $"=IF(E{r}=0,0,F{r}/E{r})";
            wsRank.Cell(r, 9).Style.NumberFormat.Format = "#,##0.0";
            ApplyDataBar(wsRank, 6, rankEnd, col: 6, TealAccent);
        }

        if (!string.IsNullOrWhiteSpace(proveedorSeleccionadoNombre) &&
            desgloseSeleccionado is not null &&
            entregasSeleccionado is not null)
        {
            IXLWorksheet wsDet = wb.Worksheets.Add("Ficha Proveedor");
            WriteBanner(wsDet, $"FICHA PROVEEDOR: {proveedorSeleccionadoNombre}", periodoLabel, 8);
            WriteSectionHeader(wsDet, 5, "MIX DE MATERIALES", ["Grupo Material", "Viajes", "Kilos", "%"], TealAccent);
            int mixStart = 7;
            int mr = mixStart;
            foreach (var g in desgloseSeleccionado)
            {
                WriteRowValues(wsDet, mr, [g.Grupo, g.Viajes, g.Kilos, g.Porcentaje / 100.0], isZebra: (mr - mixStart) % 2 == 1);
                wsDet.Cell(mr, 4).Style.NumberFormat.Format = "0.0%";
                mr++;
            }

            if (desgloseSeleccionado.Count > 0)
            {
                int mixEnd = mr - 1;
                ApplyPercentageShareFormulaColumn(wsDet, mixStart, mixEnd, mr, numeratorCol: 3, pctCol: 4, "0.0%");
                AppendFormulaTotalRow(wsDet, mixStart, mixEnd, mr, colCount: 4, "TOTAL MIX MATERIALES", [2, 3, 4], new() { [4] = "0.0%" });
                mr++;
            }

            mr += 2;
            WriteHeaders(wsDet, mr++, ["Folio", "Planta", "Fecha", "Patente", "Producto", "Origen", "Bruto", "Neto Kg"]);
            int entStart = mr;
            foreach (Pesaje p in entregasSeleccionado)
            {
                WriteRowValues(wsDet, mr, [p.Folio, p.Planta.ToShortTitle(), p.FechaIngreso, p.Patente, p.NomProducto, p.Origen, p.PesoBruto, p.PesoNeto], isZebra: (mr - entStart) % 2 == 1);
                mr++;
            }

            if (entregasSeleccionado.Count > 0)
            {
                AppendFormulaTotalRow(wsDet, entStart, mr - 1, mr, colCount: 8, $"TOTAL ENTREGAS ({entregasSeleccionado.Count:N0})", [7, 8]);
            }

            FinalizeWorksheet(wsDet, spanCols: 8, freezeRow: 4, minWidth: 11, maxWidth: 46);
        }

        FinalizeWorksheet(wsRank, spanCols: 10, freezeRow: 5, minWidth: 10, maxWidth: 44);
        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportAuditLogs(string filePath, IReadOnlyList<AuditLogEntry> logs)
    {
        using XLWorkbook wb = new();
        IXLWorksheet ws = wb.Worksheets.Add("Auditoría");
        WriteBanner(ws, "CAMBIASO HNOS. · BITÁCORA DE AUDITORÍA DEL SISTEMA", $"Exportado: {DateTime.Now:dd/MM/yyyy HH:mm}", 6);
        WriteHeaders(ws, 5, ["ID", "Fecha UTC", "Usuario", "Acción", "Entidad", "Detalle"]);

        int r = 6;
        foreach (AuditLogEntry log in logs)
        {
            WriteRowValues(ws, r, [log.Id, log.TimestampUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), log.Usuario, log.Accion, log.Entidad, log.Detalle], isZebra: (r - 6) % 2 == 1);
            r++;
        }

        if (logs.Count > 0)
        {
            ws.Cell(r, 1).Value = "TOTAL REGISTROS";
            ws.Cell(r, 2).FormulaA1 = $"=COUNTA(A6:A{r - 1})";
            ws.Cell(r, 2).Style.NumberFormat.Format = "#,##0";
            StyleSubtotalRow(ws.Range(r, 1, r, 6), "#0B3C5D", whiteText: true);
        }

        FinalizeWorksheet(ws, spanCols: 6, freezeRow: 5, minWidth: 11, maxWidth: 64);
        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportImportHistory(string filePath, IReadOnlyList<ImportacionHistorial> history)
    {
        using XLWorkbook wb = new();
        IXLWorksheet ws = wb.Worksheets.Add("Control Importaciones");
        WriteBanner(ws, "CAMBIASO HNOS. · CONTROL Y TRAZABILIDAD DE IMPORTACIONES (ORIGEN -> DESTINO)", $"Generado: {DateTime.Now:dd/MM/yyyy HH:mm}", 12);
        WriteHeaders(ws, 5, ["ID", "Fecha / Hora", "Usuario", "Tipo Origen", "Desde (Origen Exacto)", "Planta Destino", "Hacia (SQLite)", "Rango", "Leídos", "Nuevos", "Duplicados", "Kilos Importados"]);

        int r = 6;
        foreach (ImportacionHistorial item in history)
        {
            WriteRowValues(
                ws,
                r,
                [
                    item.Id,
                    item.FechaHoraLocal,
                    item.Usuario,
                    item.TipoOrigen,
                    item.OrigenDetalle,
                    item.PlantaDestino,
                    item.DestinoDetalle,
                    item.RangoFiltro,
                    item.LeidosOrigen,
                    item.ImportadosNuevos,
                    item.DuplicadosOmitidos,
                    item.KilosImportados
                ],
                isZebra: (r - 6) % 2 == 1);
            r++;
        }

        if (history.Count > 0)
        {
            AppendFormulaTotalRow(ws, 6, r - 1, r, colCount: 12, $"TOTAL IMPORTACIONES ({history.Count:N0})", [9, 10, 11, 12]);
            ApplyDataBar(ws, 6, r - 1, col: 12, TealAccent);
        }

        FinalizeWorksheet(ws, spanCols: 12, freezeRow: 5, minWidth: 10, maxWidth: 46);
        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportReportePersonalizado(string filePath, ReportePersonalizadoPayload payload)
    {
        using XLWorkbook wb = new();
        HashSet<string> usedSheetNames = new(StringComparer.OrdinalIgnoreCase);

        if (payload.EstadisticasKpis.Count > 0)
        {
            string kpiSheetName = SanitizeSheetName("KPIs y Estadísticas", usedSheetNames);
            IXLWorksheet wsKpi = wb.Worksheets.Add(kpiSheetName);
            WriteBanner(wsKpi, payload.TituloReporte.ToUpperInvariant(), payload.SubtituloFiltros, 4);
            WriteSectionHeader(wsKpi, 5, "INDICADORES CLAVE Y FICHAS ESTADÍSTICAS", ["Indicador", "Valor", "Contexto / Detalle", ""], PetrolDark);
            wsKpi.Range(6, 3, 6, 4).Merge();
            int r = 7;
            foreach ((string Indicador, string Valor, string Detalle) kpi in payload.EstadisticasKpis)
            {
                WriteRowValues(wsKpi, r, [kpi.Indicador, ParseKpiCellValue(kpi.Valor), kpi.Detalle, null], isZebra: (r - 7) % 2 == 1);
                wsKpi.Cell(r, 1).Style.Font.Bold = true;
                wsKpi.Cell(r, 2).Style.Font.Bold = true;
                wsKpi.Range(r, 3, r, 4).Merge();
                wsKpi.Cell(r, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                r++;
            }

            FinalizeWorksheet(wsKpi, spanCols: 4, freezeRow: 6, minWidth: 16, maxWidth: 65);
            wsKpi.Column(1).Width = Math.Max(wsKpi.Column(1).Width, 38);
            wsKpi.Column(2).Width = Math.Max(wsKpi.Column(2).Width, 26);
            wsKpi.Column(3).Width = Math.Max(wsKpi.Column(3).Width, 38);
            wsKpi.Column(4).Width = Math.Max(wsKpi.Column(4).Width, 22);
        }

        foreach (ExportTableSection sec in payload.Secciones)
        {
            string sheetName = SanitizeSheetName(sec.SheetName, usedSheetNames);
            IXLWorksheet ws = wb.Worksheets.Add(sheetName);
            int colCount = Math.Max(3, sec.Headers.Length);
            WriteBanner(ws, payload.TituloReporte.ToUpperInvariant(), $"{sec.SectionTitle} · {payload.SubtituloFiltros}", colCount);
            WriteHeaders(ws, 5, sec.Headers);

            int r = 6;
            foreach (object?[] rowVals in sec.Rows)
            {
                WriteRowValues(ws, r, rowVals, isZebra: (r - 6) % 2 == 1);
                r++;
            }

            if (sec.Rows.Count > 0 && sec.Headers.Length > 0)
            {
                ApplyDynamicSummaryAndDataBar(ws, sec.Headers, sec.Rows, firstDataRow: 6, lastDataRow: r - 1, colCount: colCount);
            }

            FinalizeWorksheet(ws, spanCols: colCount, freezeRow: 5, minWidth: 11, maxWidth: 48);
        }

        if (wb.Worksheets.Count == 0)
        {
            IXLWorksheet empty = wb.Worksheets.Add("Sin Datos");
            WriteBanner(empty, payload.TituloReporte, payload.SubtituloFiltros, 3);
            empty.Cell(5, 1).Value = "No hubo filas o secciones seleccionadas para exportar.";
            FinalizeWorksheet(empty, spanCols: 3, freezeRow: 4, minWidth: 18, maxWidth: 50);
        }

        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportAvanceRecepcionScrap(string filePath, AvanceRecepcionExportPayload payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(payload);

        using XLWorkbook wb = new();

        int vickyTotalRow = WriteAvancePivotProductSheet(
            wb,
            sheetName: "BOD. VICKY",
            title: "RECEPCIÓN DE SCRAP BODEGA VICKY (TIPO 1)",
            desde: payload.FechaDesde,
            hasta: payload.FechaHasta,
            subtitle: $"{payload.PlantaLabel} | Detalle Recepciones Tipo 1 por Producto y Proveedor",
            rows: payload.DetalleBodegaVicky,
            emptyMessage: "Sin recepciones registradas en Bodega Vicky para el período seleccionado.",
            includeMovementAndTripsCols: true);

        IReadOnlyList<AvanceDetalleProductoPayload> giaierConsolidado = ConsolidateGiaierByProduct(payload.DetalleGiaier);

        int giaierTotalRow = WriteAvancePivotProductSheet(
            wb,
            sheetName: "PROCESADORA GIAIER SPA",
            title: "PROCESADORA GIAIER SPA",
            desde: payload.FechaDesde,
            hasta: payload.FechaHasta,
            subtitle: null,
            rows: giaierConsolidado,
            emptyMessage: "Sin movimientos de Procesadora Giaier SpA en el rango seleccionado.",
            includeMovementAndTripsCols: false);

        var provSheetInfo = WriteAvanceAnalisisProveedoresSheet(wb, payload, giaierConsolidado);

        IXLWorksheet wsRes = WriteAvanceResumenComprasSheet(
            wb,
            payload,
            provSheetInfo.MatStartRow,
            provSheetInfo.MatEndRow);

        // Posiciona las 4 hojas en el orden exacto de la plantilla corporativa
        provSheetInfo.Sheet.Position = 1;
        wsRes.Position = 2;
        _ = vickyTotalRow;
        _ = giaierTotalRow;

        wb.SaveAs(filePath);
        return filePath;
    }

    private static IReadOnlyList<AvanceDetalleProductoPayload> ConsolidateGiaierByProduct(
        IReadOnlyList<AvanceDetalleProductoPayload> rows) =>
        [.. rows
            .GroupBy(g => new { g.Codigo, g.Producto, g.Proveedor })
            .Select(grp => new AvanceDetalleProductoPayload(
                grp.Key.Codigo,
                grp.Key.Producto,
                grp.Key.Proveedor,
                "Consolidado (Tipos 1+2+3)",
                grp.Sum(x => x.Viajes),
                grp.Sum(x => x.Kilos)))
            .OrderBy(x => x.Codigo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Producto, StringComparer.OrdinalIgnoreCase)];

    private static string ResolveAvanceHeaderPlantTag(string plantaLabel)
    {
        if (string.IsNullOrWhiteSpace(plantaLabel))
        {
            return "TODAS LAS PLANTAS";
        }

        string upper = plantaLabel.Trim().ToUpperInvariant();
        if (upper.Contains("SANTIAGO", StringComparison.Ordinal) || upper.Contains("VICKY", StringComparison.Ordinal))
        {
            return "VICKY";
        }

        return upper;
    }

    private static (IXLWorksheet Sheet, int ProvTotalRow, int MatStartRow, int MatEndRow, int MatTotalRow)
        WriteAvanceAnalisisProveedoresSheet(
            XLWorkbook wb,
            AvanceRecepcionExportPayload payload,
            IReadOnlyList<AvanceDetalleProductoPayload> giaierConsolidado)
    {
        IXLWorksheet ws = wb.Worksheets.Add("ANALISIS DE PROVEEDORES");

        bool esMesCerrado = payload.FechaDesde.Day == 1 &&
                            payload.FechaHasta.Day == DateTime.DaysInMonth(payload.FechaHasta.Year, payload.FechaHasta.Month) &&
                            payload.FechaDesde.Month == payload.FechaHasta.Month &&
                            payload.FechaDesde.Year == payload.FechaHasta.Year;

        CultureInfo esCl = CultureInfo.GetCultureInfo("es-CL");
        CultureInfo inv = CultureInfo.InvariantCulture;
        string reportHeading = esMesCerrado
            ? $"INFORME DE RECEPCIÓN DE SCRAP — MES DE {payload.FechaHasta.ToString("MMMM DE yyyy", esCl).ToUpperInvariant()}"
            : $"AVANCE DE RECEPCIÓN DE SCRAP AL {payload.FechaHasta.ToString("dd-MM-yyyy", inv)}";
        string plantTag = ResolveAvanceHeaderPlantTag(payload.PlantaLabel);

        WriteBanner(
            ws,
            $"{reportHeading} ({plantTag})",
            $"Período: {payload.FechaDesde.ToString("dd-MM-yyyy", inv)} al {payload.FechaHasta.ToString("dd-MM-yyyy", inv)} | Día anterior: {payload.FechaDiaAnterior.ToString("dd-MM-yyyy", inv)}",
            6,
            reserveLogoCol: false);

        // Caja Desde / Hasta (columnas H..I) + Logo Cambiaso embebido sobre fondo petrol (J1:J2)
        ws.Cell(1, 8).Value = "Desde:";
        ws.Cell(1, 8).Style.Font.Bold = true;
        ws.Cell(1, 8).Style.Font.FontSize = 12;
        ws.Cell(1, 8).Style.Font.FontColor = PetrolDark;
        ws.Cell(1, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Cell(1, 8).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Cell(1, 9).Value = payload.FechaDesde.ToDateTime(TimeOnly.MinValue);
        ws.Cell(1, 9).Style.DateFormat.Format = "dd/mmm/yyyy";
        ws.Cell(1, 9).Style.Font.Bold = true;
        ws.Cell(1, 9).Style.Font.FontSize = 12;
        ws.Cell(1, 9).Style.Font.FontColor = PetrolDark;
        ws.Cell(1, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Cell(1, 9).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        ws.Cell(2, 8).Value = "Hasta:";
        ws.Cell(2, 8).Style.Font.Bold = true;
        ws.Cell(2, 8).Style.Font.FontSize = 12;
        ws.Cell(2, 8).Style.Font.FontColor = PetrolDark;
        ws.Cell(2, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Cell(2, 8).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Cell(2, 9).Value = payload.FechaHasta.ToDateTime(TimeOnly.MinValue);
        ws.Cell(2, 9).Style.DateFormat.Format = "dd/mmm/yyyy";
        ws.Cell(2, 9).Style.Font.Bold = true;
        ws.Cell(2, 9).Style.Font.FontSize = 12;
        ws.Cell(2, 9).Style.Font.FontColor = PetrolDark;
        ws.Cell(2, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Cell(2, 9).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        IXLRange dateBox = ws.Range(1, 8, 2, 9);
        dateBox.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
        dateBox.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dateBox.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");

        ws.Row(2).Height = 24;
        ws.Column(10).Width = 22.5;
        IXLRange logoBg = ws.Range(1, 10, 2, 10);
        logoBg.Merge();
        logoBg.Style.Fill.BackgroundColor = PetrolDark;
        TryAddEmbeddedWordmark(ws, 1, 10, 118, 44);

        string[] headers =
        [
            "Ciudad",
            "Proveedor",
            $"Año Ant. ({payload.MesAnioAntLabel})",
            $"Mes Ant. ({payload.MesAnteriorLabel})",
            $"Acum. al {payload.FechaDiaAnterior.ToString("dd-MM", inv)}",
            $"Acum. {payload.FechaHasta.ToString("dd-MM", inv)}"
        ];

        string[] bloques =
        [
            "PROVEEDORES AGRÍCOLA",
            "PROVEEDORES PESQUERAS Y OTROS",
            "PROVEEDORES MIX",
            "PROVEEDORES ALTA",
            "PROVEEDORES MENORES"
        ];

        int row = 4;
        List<int> subtotalRows = [];

        foreach (string bloque in bloques)
        {
            List<AvanceProveedorFilaPayload> rows = [.. payload.FilasProveedores
                .Where(f => string.Equals(f.Bloque, bloque, StringComparison.OrdinalIgnoreCase))];

            WriteSectionHeader(ws, row, bloque, headers, TealAccent);
            row += 2;
            int dataStart = row;

            if (rows.Count == 0)
            {
                ws.Cell(row, 1).Value = "-";
                ws.Cell(row, 2).Value = "(Sin recepciones en este bloque para el período)";
                ws.Cell(row, 2).Style.Font.Italic = true;
                ws.Cell(row, 2).Style.Font.FontColor = XLColor.FromHtml("#64748B");
                for (int c = 3; c <= 6; c++)
                {
                    ws.Cell(row, c).Value = 0L;
                    ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
                }
                row++;
            }
            else
            {
                bool zebra = false;
                foreach (AvanceProveedorFilaPayload item in rows)
                {
                    ws.Cell(row, 1).Value = string.IsNullOrWhiteSpace(item.Ciudad) ? "-" : item.Ciudad;
                    ws.Cell(row, 2).Value = item.Proveedor;
                    ws.Cell(row, 3).Value = item.KilosMismoMesAnioAnt;
                    ws.Cell(row, 4).Value = item.KilosMesAnterior;
                    ws.Cell(row, 5).Value = item.KilosDiaAnterior;
                    ws.Cell(row, 6).Value = item.KilosAcumuladoCorte;

                    for (int c = 3; c <= 6; c++)
                    {
                        ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
                    }

                    if (zebra)
                    {
                        ws.Range(row, 1, row, 6).Style.Fill.BackgroundColor = ZebraFill;
                    }

                    zebra = !zebra;
                    row++;
                }
            }

            int dataEnd = row - 1;
            ws.Cell(row, 2).Value = $"TOTAL {bloque}";
            for (int c = 3; c <= 6; c++)
            {
                string col = XLHelper.GetColumnLetterFromNumber(c);
                ws.Cell(row, c).FormulaA1 = $"=SUM({col}{dataStart}:{col}{dataEnd})";
                ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
            }
            StyleSubtotalRow(ws.Range(row, 1, row, 6), "#EFE7DA", false);
            subtotalRows.Add(row);
            row += 2;
        }

        int totalRow = row;
        ws.Cell(totalRow, 2).Value = "TOTAL GENERAL RECEPCIÓN DE SCRAP (KG)";
        for (int c = 3; c <= 6; c++)
        {
            string col = XLHelper.GetColumnLetterFromNumber(c);
            string sumExpr = string.Join("+", subtotalRows.Select(r => $"{col}{r}"));
            ws.Cell(totalRow, c).FormulaA1 = $"={sumExpr}";
            ws.Cell(totalRow, c).Style.NumberFormat.Format = "#,##0";
        }
        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, 6), "#0B3C5D", true);

        // Panel lateral derecho (columnas H..J): Materiales (6 categorías) + Procesadora Giaier SpA
        int matRow = 4;
        WriteSectionHeaderAtColumn(
            ws,
            matRow,
            8,
            "RESUMEN POR MATERIALES (CENTRO ACOPIO)",
            ["Materiales", "Bodega Vicky (Kg)", "Total Planta (Kg)"],
            TealAccent);
        matRow += 2;
        int matStartRow = matRow;
        int matTotalRow = matStartRow + Math.Max(payload.ResumenMateriales.Count, 1);

        if (payload.ResumenMateriales.Count == 0)
        {
            ws.Cell(matRow, 8).Value = "Sin recepciones";
            ws.Cell(matRow, 9).Value = 0L;
            ws.Cell(matRow, 10).FormulaA1 = $"=I{matRow}";
            ws.Cell(matRow, 9).Style.NumberFormat.Format = "#,##0";
            ws.Cell(matRow, 10).Style.NumberFormat.Format = "#,##0";
            matRow++;
        }
        else
        {
            bool zebra = false;
            foreach (AvanceMaterialResumenPayload m in payload.ResumenMateriales)
            {
                ws.Cell(matRow, 8).Value = m.Material;
                ws.Cell(matRow, 9).Value = m.KilosBodegaVicky;
                if (m.KilosTotalPlanta == m.KilosBodegaVicky)
                {
                    ws.Cell(matRow, 10).FormulaA1 = $"=I{matRow}";
                }
                else
                {
                    ws.Cell(matRow, 10).Value = m.KilosTotalPlanta;
                }

                ws.Cell(matRow, 9).Style.NumberFormat.Format = "#,##0";
                ws.Cell(matRow, 10).Style.NumberFormat.Format = "#,##0";

                if (zebra)
                {
                    ws.Range(matRow, 8, matRow, 10).Style.Fill.BackgroundColor = ZebraFill;
                }

                zebra = !zebra;
                matRow++;
            }
        }

        int matEndRow = matRow - 1;
        ws.Cell(matTotalRow, 8).Value = "Total";
        ws.Cell(matTotalRow, 9).FormulaA1 = $"=SUM(I{matStartRow}:I{matEndRow})";
        ws.Cell(matTotalRow, 10).FormulaA1 = $"=SUM(J{matStartRow}:J{matEndRow})";
        ws.Cell(matTotalRow, 9).Style.NumberFormat.Format = "#,##0";
        ws.Cell(matTotalRow, 10).Style.NumberFormat.Format = "#,##0";
        StyleSubtotalRow(ws.Range(matTotalRow, 8, matTotalRow, 10), "#0B3C5D", true);

        // Box 2 lateral derecho (H..J): Procesadora Giaier SpA (consolidado Tipos 1 + 2 + 3 por producto)
        int gRow = matTotalRow + 3;
        WriteSectionHeaderAtColumn(
            ws,
            gRow,
            8,
            "PROCESADORA GIAIER SPA",
            ["Código", "Producto / Material", "Kilos Netos"],
            GoldAccent,
            titleTextColor: PetrolDark);
        gRow += 2;
        int gStart = gRow;
        if (giaierConsolidado.Count == 0)
        {
            ws.Cell(gRow, 8).Value = "-";
            ws.Cell(gRow, 9).Value = "Sin movimientos de Procesadora Giaier SpA";
            ws.Cell(gRow, 10).Value = 0L;
            ws.Cell(gRow, 10).Style.NumberFormat.Format = "#,##0";
            gRow++;
        }
        else
        {
            bool zebraG = false;
            foreach (AvanceDetalleProductoPayload item in giaierConsolidado)
            {
                ws.Cell(gRow, 8).Value = item.Codigo;
                ws.Cell(gRow, 9).Value = item.Producto;
                ws.Cell(gRow, 10).Value = item.Kilos;
                ws.Cell(gRow, 10).Style.NumberFormat.Format = "#,##0";
                if (zebraG)
                {
                    ws.Range(gRow, 8, gRow, 10).Style.Fill.BackgroundColor = ZebraFill;
                }

                zebraG = !zebraG;
                gRow++;
            }
        }

        int gEnd = gRow - 1;
        int gTotalRow = gRow;
        ws.Cell(gTotalRow, 9).Value = "TOTAL PROCESADORA GIAIER SPA";
        ws.Cell(gTotalRow, 10).FormulaA1 = $"=SUM(J{gStart}:J{gEnd})";
        ws.Cell(gTotalRow, 10).Style.NumberFormat.Format = "#,##0";
        StyleSubtotalRow(ws.Range(gTotalRow, 8, gTotalRow, 10), "#0B3C5D", true);

        ws.SheetView.FreezeRows(3);
        AutoFitWorksheetColumns(ws, 10, contentStartRow: 4, minWidth: 12.0, maxWidth: 46.0, extraPadding: 3.0);
        ws.Column(7).Width = 4.0;
        ws.Column(8).Width = Math.Max(ws.Column(8).Width, 23.0);
        ws.Column(9).Width = Math.Max(ws.Column(9).Width, 33.0);
        ws.Column(10).Width = Math.Max(ws.Column(10).Width, 21.5);
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
        return (ws, totalRow, matStartRow, matEndRow, matTotalRow);
    }

    private static IXLWorksheet WriteAvanceResumenComprasSheet(
        XLWorkbook wb,
        AvanceRecepcionExportPayload payload,
        int matStartRow,
        int matEndRow)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        IXLWorksheet ws = wb.Worksheets.Add("RESUMEN DE COMPRAS");

        // Título A1:D1 + Logo Cambiaso E1:E2 sobre fondo petrol + Subtítulo A2:D2 (A2:E2 compatible con logo)
        IXLRange titleBg = ws.Range(1, 1, 1, 5);
        titleBg.Style.Fill.BackgroundColor = PetrolDark;
        IXLRange titleRange = ws.Range(1, 1, 1, 4);
        titleRange.Merge();
        titleRange.Value = "RESUMEN COMPRAS POR MATERIAL EN KILOS";
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Font.FontSize = 13;
        titleRange.Style.Font.FontColor = GoldAccent;
        titleRange.Style.Fill.BackgroundColor = PetrolDark;
        titleRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        titleRange.Style.Alignment.Indent = 1;
        ws.Row(1).Height = 32;

        IXLRange subRange = ws.Range(2, 1, 2, 5);
        subRange.Merge();
        subRange.Value = $"Conciliación Bodega Vicky vs Total Planta | Período {payload.FechaDesde.ToString("dd-MM-yyyy", inv)} al {payload.FechaHasta.ToString("dd-MM-yyyy", inv)}";
        subRange.Style.Font.FontSize = 10;
        subRange.Style.Font.FontColor = XLColor.White;
        subRange.Style.Fill.BackgroundColor = TealAccent;
        subRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        subRange.Style.Alignment.Indent = 1;
        ws.Row(2).Height = 22;

        ws.Cell(3, 1).Value = "Desde:";
        ws.Cell(3, 1).Style.Font.Bold = true;
        ws.Cell(3, 2).FormulaA1 = "='ANALISIS DE PROVEEDORES'!I1";
        ws.Cell(3, 2).Style.DateFormat.Format = "dd/mmm/yyyy";
        ws.Cell(3, 2).Style.Font.Bold = true;

        ws.Cell(3, 3).Value = "Hasta:";
        ws.Cell(3, 3).Style.Font.Bold = true;
        ws.Cell(3, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        ws.Cell(3, 4).FormulaA1 = "='ANALISIS DE PROVEEDORES'!I2";
        ws.Cell(3, 4).Style.DateFormat.Format = "dd/mmm/yyyy";
        ws.Cell(3, 4).Style.Font.Bold = true;

        TryAddEmbeddedWordmark(ws, 1, 5, 118, 44);

        string[] headers =
        [
            "Categoría Material",
            "Bodega Vicky (Kg)",
            $"Mes Anterior ({payload.MesAnteriorLabel}) (Kg)",
            "Total Planta Corte (Kg)"
        ];
        WriteHeaders(ws, 5, headers);

        int startRow = 6;
        int row = startRow;
        int count = matEndRow - matStartRow + 1;
        int totalRow = startRow + count;

        bool zebra = false;
        for (int idx = 0; idx < count; idx++)
        {
            int srcRow = matStartRow + idx;
            long prevMonthKg = idx < payload.ResumenMateriales.Count ? payload.ResumenMateriales[idx].KilosMesAnterior : 0L;

            ws.Cell(row, 1).FormulaA1 = $"='ANALISIS DE PROVEEDORES'!H{srcRow}";
            ws.Cell(row, 2).FormulaA1 = $"='ANALISIS DE PROVEEDORES'!I{srcRow}";
            ws.Cell(row, 3).Value = prevMonthKg;
            ws.Cell(row, 4).FormulaA1 = $"='ANALISIS DE PROVEEDORES'!J{srcRow}";

            for (int c = 2; c <= 4; c++)
            {
                ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
            }

            if (zebra)
            {
                ws.Range(row, 1, row, 4).Style.Fill.BackgroundColor = ZebraFill;
            }

            zebra = !zebra;
            row++;
        }

        int dataEnd = row - 1;
        if (dataEnd >= startRow)
        {
            ws.Range(startRow, 4, dataEnd, 4)
                .AddConditionalFormat()
                .DataBar(TealAccent)
                .LowestValue()
                .HighestValue();
        }

        ws.Cell(totalRow, 1).Value = "TOTAL COMPRAS RECEPCIÓN SCRAP (KG)";
        ws.Cell(totalRow, 2).FormulaA1 = $"=SUM(B{startRow}:B{dataEnd})";
        ws.Cell(totalRow, 3).FormulaA1 = $"=SUM(C{startRow}:C{dataEnd})";
        ws.Cell(totalRow, 4).FormulaA1 = $"=SUM(D{startRow}:D{dataEnd})";

        for (int c = 2; c <= 4; c++)
        {
            ws.Cell(totalRow, c).Style.NumberFormat.Format = "#,##0";
        }
        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, 4), "#0B3C5D", true);

        if (payload.ResumenChartPng is { Length: > 0 })
        {
            using MemoryStream chartStream = new(payload.ResumenChartPng);
            ws.AddPicture(chartStream, XLPictureFormat.Png)
                .MoveTo(ws.Cell(totalRow + 2, 1), 4, 4)
                .WithSize(760, 310);
        }

        ws.SheetView.FreezeRows(5);
        AutoFitWorksheetColumns(ws, 4, contentStartRow: 5, minWidth: 15.0, maxWidth: 52.0, extraPadding: 3.5);
        ws.Column(3).Width = Math.Max(ws.Column(3).Width, 28.0);
        ws.Column(4).Width = Math.Max(ws.Column(4).Width, 26.0);
        ws.Column(5).Width = 21.7;
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
        return ws;
    }

    private static int WriteAvancePivotProductSheet(
        XLWorkbook wb,
        string sheetName,
        string title,
        DateOnly desde,
        DateOnly hasta,
        string? subtitle,
        IReadOnlyList<AvanceDetalleProductoPayload> rows,
        string emptyMessage,
        bool includeMovementAndTripsCols)
    {
        IXLWorksheet ws = wb.Worksheets.Add(sheetName);
        int dataCols = includeMovementAndTripsCols ? 6 : 4;
        int bannerSpanCols = includeMovementAndTripsCols ? 6 : 5;
        int logoCol = bannerSpanCols;
        string sumColLet = XLHelper.GetColumnLetterFromNumber(dataCols);

        if (includeMovementAndTripsCols)
        {
            WriteBanner(ws, title, subtitle ?? string.Empty, bannerSpanCols, reserveLogoCol: true);
        }
        else
        {
            IXLRange titleBg = ws.Range(1, 1, 1, bannerSpanCols);
            titleBg.Style.Fill.BackgroundColor = PetrolDark;
            IXLRange titleRange = ws.Range(1, 1, 1, dataCols);
            titleRange.Merge();
            titleRange.Value = title;
            titleRange.Style.Font.Bold = true;
            titleRange.Style.Font.FontSize = 13;
            titleRange.Style.Font.FontColor = GoldAccent;
            titleRange.Style.Fill.BackgroundColor = PetrolDark;
            titleRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            titleRange.Style.Alignment.Indent = 1;
            ws.Row(1).Height = 32;

            IXLRange subRange = ws.Range(2, 1, 2, bannerSpanCols);
            subRange.Merge();
            subRange.Value = subtitle ?? string.Empty;
            subRange.Style.Font.FontSize = 10;
            subRange.Style.Font.FontColor = XLColor.White;
            subRange.Style.Fill.BackgroundColor = TealAccent;
            ws.Row(2).Height = string.IsNullOrWhiteSpace(subtitle) ? 6.0 : 22.0;
        }

        ws.Cell(3, 1).Value = "Desde:";
        ws.Cell(3, 1).Style.Font.Bold = true;
        ws.Cell(3, 2).Value = desde.ToDateTime(TimeOnly.MinValue);
        ws.Cell(3, 2).Style.DateFormat.Format = "dd/mmm/yyyy";
        ws.Cell(3, 2).Style.Font.Bold = true;

        ws.Cell(3, 3).Value = "Hasta:";
        ws.Cell(3, 3).Style.Font.Bold = true;
        ws.Cell(3, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        ws.Cell(3, 4).Value = hasta.ToDateTime(TimeOnly.MinValue);
        ws.Cell(3, 4).Style.DateFormat.Format = "dd/mmm/yyyy";
        ws.Cell(3, 4).Style.Font.Bold = true;

        string[] headers = includeMovementAndTripsCols
            ? ["Código", "Producto / Material", "Proveedor / Cliente", "Tipo Movimiento", "Viajes", "Kilos Netos"]
            : ["Código", "Producto / Material", "Proveedor / Cliente", "Kilos Netos"];
        WriteHeaders(ws, 5, headers);

        int row = 6;
        if (rows.Count == 0)
        {
            ws.Cell(row, 1).Value = "-";
            ws.Cell(row, 2).Value = emptyMessage;
            if (includeMovementAndTripsCols)
            {
                ws.Cell(row, 5).Value = 0;
                ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
            }
            ws.Cell(row, dataCols).Value = 0L;
            ws.Cell(row, dataCols).Style.NumberFormat.Format = "#,##0";
            row++;

            int emptyTotalRow = row;
            ws.Cell(emptyTotalRow, 2).Value = "Total general";
            if (includeMovementAndTripsCols)
            {
                ws.Cell(emptyTotalRow, 5).FormulaA1 = "=SUBTOTAL(9,E6:E6)";
                ws.Cell(emptyTotalRow, 5).Style.NumberFormat.Format = "#,##0";
            }
            ws.Cell(emptyTotalRow, dataCols).FormulaA1 = $"=SUBTOTAL(9,{sumColLet}6:{sumColLet}6)";
            ws.Cell(emptyTotalRow, dataCols).Style.NumberFormat.Format = "#,##0";
            StyleSubtotalRow(ws.Range(emptyTotalRow, 1, emptyTotalRow, dataCols), "#0B3C5D", true);

            ws.SheetView.FreezeRows(5);
            TryAddEmbeddedWordmark(ws, 1, logoCol, 118, 44);
            AutoFitWorksheetColumns(ws, dataCols, contentStartRow: 5, minWidth: 14.0, maxWidth: 50.0, extraPadding: 3.5);
            ws.Column(logoCol).Width = Math.Max(ws.Column(logoCol).Width, 21.7);
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
            return emptyTotalRow;
        }

        var groups = rows.GroupBy(r => (r.Codigo, r.Producto));
        bool zebra = false;

        foreach (var group in groups)
        {
            int grpStart = row;
            foreach (AvanceDetalleProductoPayload item in group)
            {
                ws.Cell(row, 1).Value = item.Codigo;
                ws.Cell(row, 2).Value = item.Producto;
                ws.Cell(row, 3).Value = item.Proveedor;
                if (includeMovementAndTripsCols)
                {
                    ws.Cell(row, 4).Value = item.TipoMovimiento;
                    ws.Cell(row, 5).Value = item.Viajes;
                    ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
                }
                ws.Cell(row, dataCols).Value = item.Kilos;
                ws.Cell(row, dataCols).Style.NumberFormat.Format = "#,##0";

                if (zebra)
                {
                    ws.Range(row, 1, row, dataCols).Style.Fill.BackgroundColor = ZebraFill;
                }

                zebra = !zebra;
                row++;
            }

            int grpEnd = row - 1;
            ws.Cell(row, 2).Value = $"Subtotal {group.Key.Producto}";
            if (includeMovementAndTripsCols)
            {
                ws.Cell(row, 5).FormulaA1 = $"=SUBTOTAL(9,E{grpStart}:E{grpEnd})";
                ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
            }
            ws.Cell(row, dataCols).FormulaA1 = $"=SUBTOTAL(9,{sumColLet}{grpStart}:{sumColLet}{grpEnd})";
            ws.Cell(row, dataCols).Style.NumberFormat.Format = "#,##0";
            StyleSubtotalRow(ws.Range(row, 1, row, dataCols), "#F1F5F9", false);
            row++;
        }

        int lastDataRow = row - 1;
        int totalRow = row;
        ws.Cell(totalRow, 2).Value = "Total general";
        if (includeMovementAndTripsCols)
        {
            ws.Cell(totalRow, 5).FormulaA1 = $"=SUBTOTAL(9,E6:E{lastDataRow})";
            ws.Cell(totalRow, 5).Style.NumberFormat.Format = "#,##0";
        }
        ws.Cell(totalRow, dataCols).FormulaA1 = $"=SUBTOTAL(9,{sumColLet}6:{sumColLet}{lastDataRow})";
        ws.Cell(totalRow, dataCols).Style.NumberFormat.Format = "#,##0";
        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, dataCols), "#0B3C5D", true);

        ws.SheetView.FreezeRows(5);
        TryAddEmbeddedWordmark(ws, 1, logoCol, 118, 44);
        AutoFitWorksheetColumns(ws, dataCols, contentStartRow: 5, minWidth: 14.0, maxWidth: 50.0, extraPadding: 3.5);
        ws.Column(logoCol).Width = Math.Max(ws.Column(logoCol).Width, 21.7);
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
        return totalRow;
    }

    private static void WriteSectionHeaderAtColumn(
        IXLWorksheet ws,
        int row,
        int startCol,
        string sectionTitle,
        string[] headers,
        XLColor color,
        XLColor? titleTextColor = null)
    {
        int endCol = startCol + headers.Length - 1;
        ws.Cell(row, startCol).Value = sectionTitle;
        IXLRange titleRange = ws.Range(row, startCol, row, endCol);
        titleRange.Merge();
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Fill.BackgroundColor = color;
        titleRange.Style.Font.FontColor = titleTextColor ?? XLColor.White;
        if (titleTextColor is not null)
        {
            titleRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        for (int i = 0; i < headers.Length; i++)
        {
            IXLCell c = ws.Cell(row + 1, startCol + i);
            c.Value = headers[i];
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = PetrolDark;
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }

    private static void TryAddEmbeddedWordmark(IXLWorksheet ws, int row, int col, int widthPx, int heightPx)
    {
        using Stream? stream = typeof(ClosedXmlExcelExportService).Assembly
            .GetManifestResourceStream("GestionScrap.Infrastructure.Assets.cambiaso_wordmark.png");
        if (stream is null)
        {
            return;
        }

        ws.AddPicture(stream, XLPictureFormat.Png)
            .MoveTo(ws.Cell(row, col), 4, 2)
            .WithSize(widthPx, heightPx);
    }

    private static void StyleSubtotalRow(IXLRange range, string bgHtml, bool whiteText)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml(bgHtml);
        range.Style.Font.FontColor = whiteText ? XLColor.White : PetrolDark;
        range.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        range.Style.Border.BottomBorder = whiteText ? XLBorderStyleValues.Double : XLBorderStyleValues.Thin;
    }

    private static string SanitizeSheetName(string rawName, HashSet<string> used)
    {
        char[] invalid = ['\\', '/', '*', '?', ':', '[', ']'];
        string cleaned = new([.. rawName.Where(c => !invalid.Contains(c))]);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            cleaned = "Hoja";
        }

        if (cleaned.Length > 28)
        {
            cleaned = cleaned[..28];
        }

        string candidate = cleaned;
        int idx = 2;
        while (!used.Add(candidate))
        {
            string suffix = $" ({idx++})";
            int maxBase = Math.Max(1, 31 - suffix.Length);
            candidate = (cleaned.Length > maxBase ? cleaned[..maxBase] : cleaned) + suffix;
        }

        return candidate;
    }

    private static void WriteRowValues(IXLWorksheet ws, int row, object?[] values, bool isZebra)
    {
        for (int i = 0; i < values.Length; i++)
        {
            IXLCell cell = ws.Cell(row, i + 1);
            object? val = values[i];
            switch (val)
            {
                case null:
                    cell.Value = string.Empty;
                    break;
                case DateOnly dOnly:
                    cell.Value = dOnly.ToDateTime(TimeOnly.MinValue);
                    cell.Style.DateFormat.Format = "dd-mm-yyyy";
                    break;
                case DateTime dt:
                    cell.Value = dt;
                    cell.Style.DateFormat.Format = "dd-mm-yyyy HH:mm";
                    break;
                case int iv:
                    cell.Value = iv;
                    cell.Style.NumberFormat.Format = "#,##0";
                    break;
                case long lv:
                    cell.Value = lv;
                    cell.Style.NumberFormat.Format = "#,##0";
                    break;
                case double dv:
                    cell.Value = dv;
                    cell.Style.NumberFormat.Format = "#,##0.0";
                    break;
                case decimal mv:
                    cell.Value = mv;
                    cell.Style.NumberFormat.Format = "#,##0.0";
                    break;
                default:
                    cell.Value = val.ToString() ?? string.Empty;
                    break;
            }
        }

        if (isZebra && values.Length > 0)
        {
            ws.Range(row, 1, row, values.Length).Style.Fill.BackgroundColor = ZebraFill;
        }
    }

    private static void WriteBanner(IXLWorksheet ws, string title, string subtitle, int spanCols, bool reserveLogoCol = true)
    {
        int textSpanCols = reserveLogoCol && spanCols >= 3 ? spanCols - 1 : spanCols;

        IXLRange titleBg = ws.Range(1, 1, 1, spanCols);
        titleBg.Style.Fill.BackgroundColor = PetrolDark;

        IXLRange titleRange = ws.Range(1, 1, 1, textSpanCols);
        titleRange.Merge();
        titleRange.Value = title;
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Font.FontSize = 13;
        titleRange.Style.Font.FontColor = GoldAccent;
        titleRange.Style.Fill.BackgroundColor = PetrolDark;
        titleRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        titleRange.Style.Alignment.Indent = 1;
        ws.Row(1).Height = 32;

        IXLRange subRange = ws.Range(2, 1, 2, spanCols);
        subRange.Merge();
        subRange.Value = subtitle;
        subRange.Style.Font.FontSize = 10;
        subRange.Style.Font.FontColor = XLColor.White;
        subRange.Style.Fill.BackgroundColor = TealAccent;
        subRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        subRange.Style.Alignment.Indent = 1;
        ws.Row(2).Height = 22;
    }

    private static void FinalizeWorksheet(IXLWorksheet ws, int spanCols, int freezeRow, int minWidth, int maxWidth, bool addLogo = true)
    {
        int contentStart = Math.Max(4, freezeRow > 0 ? Math.Min(freezeRow, 5) : 4);
        AutoFitWorksheetColumns(ws, spanCols, contentStart, minWidth, maxWidth, extraPadding: 3.5);

        if (addLogo && spanCols >= 1)
        {
            ws.Column(spanCols).Width = Math.Max(ws.Column(spanCols).Width, 21.0);
            TryAddEmbeddedWordmark(ws, 1, spanCols, 118, 44);
        }

        if (spanCols >= 3)
        {
            string titleText = ws.Cell(1, 1).GetString();
            int textCols = addLogo ? spanCols - 1 : spanCols;
            double currentTextSpan = Enumerable.Range(1, textCols).Sum(c => ws.Column(c).Width);
            double desiredSpan = Math.Min(Math.Max(titleText.Length * 1.15 + 6.0, 48.0), 135.0);
            if (currentTextSpan < desiredSpan)
            {
                double delta = (desiredSpan - currentTextSpan) / textCols;
                for (int c = 1; c <= textCols; c++)
                {
                    ws.Column(c).Width = Math.Min(maxWidth + 8.0, ws.Column(c).Width + delta);
                }
            }
        }

        if (freezeRow > 0)
        {
            ws.SheetView.FreezeRows(freezeRow);
        }

        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
    }

    private static void AutoFitWorksheetColumns(
        IXLWorksheet ws,
        int maxCol,
        int contentStartRow,
        double minWidth,
        double maxWidth,
        double extraPadding = 3.0)
    {
        int lastUsedRow = Math.Max(contentStartRow, ws.LastRowUsed()?.RowNumber() ?? contentStartRow);
        CultureInfo esCl = CultureInfo.GetCultureInfo("es-CL");

        for (int c = 1; c <= maxCol; c++)
        {
            IXLColumn col = ws.Column(c);
            // Usa explícitamente el overload (int startRow, int endRow, double minWidth, double maxWidth)
            // para evitar la resolución errónea hacia AdjustToContents(int startRow, int endRow).
            col.AdjustToContents(contentStartRow, lastUsedRow, minWidth, maxWidth);

            double targetWidth = Math.Max(col.Width + extraPadding, minWidth);
            for (int r = contentStartRow; r <= lastUsedRow; r++)
            {
                IXLCell cell = ws.Cell(r, c);
                if (cell.IsMerged())
                {
                    continue;
                }

                double required = 0;
                if (cell.HasFormula)
                {
                    string fmt = cell.Style.NumberFormat.Format ?? string.Empty;
                    required = fmt.Contains('%', StringComparison.Ordinal) ? 13.5 : 16.5;
                }
                else if (cell.Value.IsNumber)
                {
                    string fmt = cell.Style.NumberFormat.Format ?? string.Empty;
                    double num = cell.Value.GetNumber();
                    string rendered = string.IsNullOrWhiteSpace(fmt)
                        ? num.ToString("#,##0", esCl)
                        : fmt.Contains('%', StringComparison.Ordinal)
                            ? (num * 100.0).ToString("0.0", esCl) + "%"
                            : num.ToString("#,##0.##", esCl);
                    double numericFloor = fmt.Contains('%', StringComparison.Ordinal)
                        ? 12.5
                        : rendered.Length <= 3 ? 11.5 : 15.0;
                    required = Math.Max(rendered.Length + 4.5, numericFloor);
                }
                else if (cell.Value.IsDateTime)
                {
                    required = 15.5;
                }
                else if (!cell.IsEmpty())
                {
                    string txt = cell.GetString();
                    int maxLine = 0;
                    foreach (string line in txt.Split('\n'))
                    {
                        if (line.Length > maxLine)
                        {
                            maxLine = line.Length;
                        }
                    }
                    required = maxLine + (cell.Style.Font.Bold ? 4.5 : 3.0);
                }

                if (required > targetWidth)
                {
                    targetWidth = required;
                }
            }

            col.Width = Math.Clamp(targetWidth, minWidth, maxWidth);
        }
    }

    private static object ParseKpiCellValue(string rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return string.Empty;
        }

        string trimmed = rawValue.Trim();
        foreach (char ch in trimmed)
        {
            if (!char.IsDigit(ch) && ch is not ('.' or ',' or '-' or '+'))
            {
                return trimmed;
            }
        }

        CultureInfo esCl = CultureInfo.GetCultureInfo("es-CL");
        if (!trimmed.Contains(',', StringComparison.Ordinal) &&
            long.TryParse(trimmed, NumberStyles.Integer | NumberStyles.AllowThousands, esCl, out long lv))
        {
            return lv;
        }

        if (double.TryParse(trimmed, NumberStyles.Float | NumberStyles.AllowThousands, esCl, out double dv))
        {
            return dv;
        }

        return trimmed;
    }

    private static void AppendFormulaTotalRow(
        IXLWorksheet ws,
        int firstDataRow,
        int lastDataRow,
        int totalRow,
        int colCount,
        string label,
        int[] sumColumns,
        Dictionary<int, string>? formatByCol = null)
    {
        if (lastDataRow < firstDataRow)
        {
            return;
        }

        ws.Cell(totalRow, 1).Value = label;
        foreach (int col in sumColumns)
        {
            string colLet = XLHelper.GetColumnLetterFromNumber(col);
            IXLCell c = ws.Cell(totalRow, col);
            c.FormulaA1 = $"=SUM({colLet}{firstDataRow}:{colLet}{lastDataRow})";
            c.Style.NumberFormat.Format = formatByCol is not null && formatByCol.TryGetValue(col, out string? fmt) ? fmt : "#,##0";
        }

        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, colCount), "#0B3C5D", whiteText: true);
    }

    private static void ApplyPercentageShareFormulaColumn(
        IXLWorksheet ws,
        int firstDataRow,
        int lastDataRow,
        int totalRow,
        int numeratorCol,
        int pctCol,
        string format)
    {
        if (lastDataRow < firstDataRow)
        {
            return;
        }

        string numLet = XLHelper.GetColumnLetterFromNumber(numeratorCol);
        for (int r = firstDataRow; r <= lastDataRow; r++)
        {
            IXLCell c = ws.Cell(r, pctCol);
            c.FormulaA1 = $"=IF(${numLet}${totalRow}=0,0,{numLet}{r}/${numLet}${totalRow})";
            c.Style.NumberFormat.Format = format;
        }
    }

    private static void ApplyDataBar(IXLWorksheet ws, int firstDataRow, int lastDataRow, int col, XLColor color)
    {
        if (lastDataRow < firstDataRow)
        {
            return;
        }

        ws.Range(firstDataRow, col, lastDataRow, col)
            .AddConditionalFormat()
            .DataBar(color)
            .LowestValue()
            .HighestValue();
    }

    private static void ApplyDynamicSummaryAndDataBar(
        IXLWorksheet ws,
        string[] headers,
        IReadOnlyList<object?[]> rows,
        int firstDataRow,
        int lastDataRow,
        int colCount)
    {
        List<int> sumCols = [];
        Dictionary<int, string> fmtMap = [];
        int barCol = 0;

        for (int idx = 0; idx < headers.Length; idx++)
        {
            string h = headers[idx];
            if (IsNonSummableHeader(h))
            {
                continue;
            }

            bool hasAnyNum = false;
            bool hasFloating = false;
            bool allCompatible = true;
            foreach (object?[] row in rows)
            {
                if (idx >= row.Length || row[idx] is null)
                {
                    continue;
                }

                switch (row[idx])
                {
                    case int or long:
                        hasAnyNum = true;
                        break;
                    case double or decimal or float:
                        hasAnyNum = true;
                        hasFloating = true;
                        break;
                    default:
                        allCompatible = false;
                        break;
                }

                if (!allCompatible)
                {
                    break;
                }
            }

            if (allCompatible && hasAnyNum)
            {
                int colNum = idx + 1;
                sumCols.Add(colNum);
                fmtMap[colNum] = hasFloating ? "#,##0.0" : "#,##0";
                if (barCol == 0 && (h.Contains("Neto", StringComparison.OrdinalIgnoreCase) ||
                                    h.Contains("Kilo", StringComparison.OrdinalIgnoreCase) ||
                                    h.Contains("Peso", StringComparison.OrdinalIgnoreCase)))
                {
                    barCol = colNum;
                }
            }
        }

        if (sumCols.Count > 0)
        {
            AppendFormulaTotalRow(ws, firstDataRow, lastDataRow, lastDataRow + 1, colCount, $"TOTAL ({rows.Count:N0} reg.)", [.. sumCols], fmtMap);
            int targetBarCol = barCol > 0 ? barCol : sumCols[0];
            ApplyDataBar(ws, firstDataRow, lastDataRow, targetBarCol, TealAccent);
        }
    }

    private static bool IsNonSummableHeader(string header)
    {
        ReadOnlySpan<string> excludedTokens =
        [
            "folio", "id", "cód", "cod", "año", "mes", "patente", "rut", "%", "prom", "var", "acum", "mín", "min", "máx", "max", "mediana", "desv", "único"
        ];
        foreach (string token in excludedTokens)
        {
            if (header.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void WriteSectionHeader(IXLWorksheet ws, int row, string sectionTitle, string[] headers, XLColor color)
    {
        ws.Cell(row, 1).Value = sectionTitle;
        ws.Range(row, 1, row, headers.Length).Merge().Style.Font.Bold = true;
        ws.Range(row, 1, row, headers.Length).Style.Fill.BackgroundColor = color;
        ws.Range(row, 1, row, headers.Length).Style.Font.FontColor = XLColor.White;
        WriteHeaders(ws, row + 1, headers);
    }

    private static void WriteHeaders(IXLWorksheet ws, int row, string[] headers)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            IXLCell c = ws.Cell(row, i + 1);
            c.Value = headers[i];
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = PetrolDark;
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
    }
}
