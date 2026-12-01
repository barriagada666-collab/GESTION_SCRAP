using System.Globalization;
using ClosedXML.Excel;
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
        long totPl = porPlanta.Sum(x => x.Kilos);
        foreach ((string Planta, int Viajes, long Kilos) p in porPlanta)
        {
            double pct = totPl > 0 ? p.Kilos * 100.0 / totPl : 0.0;
            WriteRowValues(wsRes, r, [p.Planta, p.Viajes, p.Kilos, pct / 100.0], isZebra: false);
            wsRes.Cell(r, 4).Style.NumberFormat.Format = "0.0%";
            r++;
        }

        r += 2;
        WriteSectionHeader(wsRes, r++, "TOP PROVEEDORES DEL PERÍODO", ["RUT / Razón Social", "Viajes", "Kilos Netos", "% Participación"], PetrolDark);
        r++;
        foreach ((string Rut, string Proveedor, int Viajes, long Kilos, double Porcentaje) tp in topProveedores)
        {
            string label = string.IsNullOrWhiteSpace(tp.Rut) ? tp.Proveedor : $"{tp.Rut} · {tp.Proveedor}";
            WriteRowValues(wsRes, r, [label, tp.Viajes, tp.Kilos, tp.Porcentaje / 100.0], isZebra: false);
            wsRes.Cell(r, 4).Style.NumberFormat.Format = "0.0%";
            r++;
        }

        IXLWorksheet wsGrp = wb.Worksheets.Add("Grupos Material");
        WriteBanner(wsGrp, "CONSOLIDADO POR GRUPO DE MATERIAL", $"Período: {tituloPeriodo}", 4);
        WriteSectionHeader(wsGrp, 5, "GRUPOS DE MATERIAL", ["Grupo Padre", "Viajes", "Kilos Netos", "%"], PetrolDark);
        int gr = 7;
        foreach ((string Grupo, int Viajes, long Kilos, double Porcentaje) g in porGrupo)
        {
            WriteRowValues(wsGrp, gr, [g.Grupo, g.Viajes, g.Kilos, g.Porcentaje / 100.0], isZebra: (gr - 7) % 2 == 1);
            wsGrp.Cell(gr, 4).Style.NumberFormat.Format = "0.0%";
            gr++;
        }

        IXLWorksheet wsDet = wb.Worksheets.Add("Movimientos");
        WriteBanner(wsDet, "DETALLE DE MOVIMIENTOS DEL PERÍODO", $"Período: {tituloPeriodo}", 9);
        WriteHeaders(wsDet, 5, ["Folio", "Planta", "Fecha", "Patente", "RUT", "Proveedor", "Código", "Producto", "Neto Kg"]);
        int dr = 6;
        foreach (Pesaje p in detallePesajes)
        {
            WriteRowValues(
                wsDet,
                dr,
                [p.Folio, p.Planta.ToShortTitle(), p.FechaIngreso, p.Patente, p.RutCliente, p.NomCliente, p.CodProducto, p.NomProducto, p.PesoNeto],
                isZebra: (dr - 6) % 2 == 1);
            dr++;
        }

        wsRes.Columns().AdjustToContents();
        wsGrp.Columns().AdjustToContents();
        wsDet.Columns().AdjustToContents();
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
        foreach (var n in nodosPlanos)
        {
            string indent = n.Nivel == 0 ? string.Empty : new string(' ', n.Nivel * 4) + "└─ ";
            WriteRowValues(ws, r, [indent + n.Nombre, n.Tipo, n.CodigoProducto, n.Viajes, n.Kilos, n.Porcentaje / 100.0], isZebra: (r - 6) % 2 == 1);
            ws.Cell(r, 6).Style.NumberFormat.Format = "0.00%";

            if (n.Nivel == 0)
            {
                IXLRange rowRange = ws.Range(r, 1, r, 6);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = TotalFill;
            }

            r++;
        }

        ws.Cell(r + 1, 4).Value = "TOTAL GENERAL:";
        ws.Cell(r + 1, 4).Style.Font.Bold = true;
        ws.Cell(r + 1, 5).Value = totalKilos;
        ws.Cell(r + 1, 5).Style.Font.Bold = true;
        ws.Cell(r + 1, 5).Style.NumberFormat.Format = "#,##0";

        ws.Columns().AdjustToContents();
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

        if (!string.IsNullOrWhiteSpace(proveedorSeleccionadoNombre) &&
            desgloseSeleccionado is not null &&
            entregasSeleccionado is not null)
        {
            IXLWorksheet wsDet = wb.Worksheets.Add("Ficha Proveedor");
            WriteBanner(wsDet, $"FICHA PROVEEDOR: {proveedorSeleccionadoNombre}", periodoLabel, 8);
            WriteSectionHeader(wsDet, 5, "MIX DE MATERIALES", ["Grupo Material", "Viajes", "Kilos", "%"], TealAccent);
            int mr = 7;
            foreach (var g in desgloseSeleccionado)
            {
                WriteRowValues(wsDet, mr, [g.Grupo, g.Viajes, g.Kilos, g.Porcentaje / 100.0], isZebra: (mr - 7) % 2 == 1);
                wsDet.Cell(mr, 4).Style.NumberFormat.Format = "0.0%";
                mr++;
            }

            mr += 2;
            WriteHeaders(wsDet, mr++, ["Folio", "Planta", "Fecha", "Patente", "Producto", "Origen", "Bruto", "Neto Kg"]);
            foreach (Pesaje p in entregasSeleccionado)
            {
                WriteRowValues(wsDet, mr, [p.Folio, p.Planta.ToShortTitle(), p.FechaIngreso, p.Patente, p.NomProducto, p.Origen, p.PesoBruto, p.PesoNeto], isZebra: mr % 2 == 1);
                mr++;
            }

            wsDet.Columns().AdjustToContents();
        }

        wsRank.Columns().AdjustToContents();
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

        ws.Columns().AdjustToContents();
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

        ws.Columns().AdjustToContents();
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
            WriteBanner(wsKpi, payload.TituloReporte.ToUpperInvariant(), payload.SubtituloFiltros, 3);
            WriteSectionHeader(wsKpi, 5, "INDICADORES CLAVE Y FICHAS ESTADÍSTICAS", ["Indicador", "Valor", "Contexto / Detalle"], PetrolDark);
            int r = 7;
            foreach ((string Indicador, string Valor, string Detalle) kpi in payload.EstadisticasKpis)
            {
                WriteRowValues(wsKpi, r, [kpi.Indicador, kpi.Valor, kpi.Detalle], isZebra: (r - 7) % 2 == 1);
                wsKpi.Cell(r, 1).Style.Font.Bold = true;
                r++;
            }

            wsKpi.Columns().AdjustToContents();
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

            ws.Columns().AdjustToContents();
        }

        if (wb.Worksheets.Count == 0)
        {
            IXLWorksheet empty = wb.Worksheets.Add("Sin Datos");
            WriteBanner(empty, payload.TituloReporte, payload.SubtituloFiltros, 3);
            empty.Cell(5, 1).Value = "No hubo filas o secciones seleccionadas para exportar.";
        }

        wb.SaveAs(filePath);
        return filePath;
    }

    public string ExportAvanceRecepcionScrap(string filePath, AvanceRecepcionExportPayload payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(payload);

        using XLWorkbook wb = new();

        (IXLWorksheet wsProv, int provTotalRow) = WriteAvanceAnalisisProveedoresSheet(wb, payload);
        int vickyTotalRow = WriteAvancePivotProductSheet(
            wb,
            "BOD. VICKY",
            "BODEGA VICKY — RECEPCIÓN DE SCRAP POR PRODUCTO Y PROVEEDOR (TIPO 1)",
            $"{payload.PlantaLabel} | Período {payload.FechaDesde:dd/MM/yyyy} al {payload.FechaHasta:dd/MM/yyyy}",
            payload.DetalleBodegaVicky,
            "Sin recepciones registradas en Bodega Vicky para el período seleccionado.");

        int giaierTotalRow = WriteAvancePivotProductSheet(
            wb,
            "PROCESADORA GIAIER SPA",
            "PROCESADORA GIAIER SPA — MOVIMIENTO CONSOLIDADO (TIPOS 1 + 2 + 3)",
            $"{payload.PlantaLabel} | Período {payload.FechaDesde:dd/MM/yyyy} al {payload.FechaHasta:dd/MM/yyyy} | RUT 77.774.598",
            payload.DetalleGiaier,
            "Sin movimientos de Procesadora Giaier SpA en el rango seleccionado.");

        IXLWorksheet wsRes = WriteAvanceResumenComprasSheet(wb, payload, provTotalRow, vickyTotalRow, giaierTotalRow);

        // Posiciona las 4 hojas en el orden exacto de la plantilla corporativa
        wsProv.Position = 1;
        wsRes.Position = 2;

        wb.SaveAs(filePath);
        return filePath;
    }

    private static (IXLWorksheet Sheet, int TotalRow) WriteAvanceAnalisisProveedoresSheet(
        XLWorkbook wb,
        AvanceRecepcionExportPayload payload)
    {
        IXLWorksheet ws = wb.Worksheets.Add("ANALISIS DE PROVEEDORES");
        WriteBanner(
            ws,
            $"AVANCE DE RECEPCIÓN DE SCRAP — {payload.PlantaLabel.ToUpperInvariant()}",
            $"Período: {payload.FechaDesde:dd/MM/yyyy} al {payload.FechaHasta:dd/MM/yyyy} | Día anterior: {payload.FechaDiaAnterior:dd/MM/yyyy} | Sólo Recepciones (Tipo 1)",
            8);

        string[] headers =
        [
            "Ciudad",
            "Proveedor",
            $"Mismo Mes Año Ant. ({payload.MesAnioAntLabel})",
            $"Mes Anterior ({payload.MesAnteriorLabel})",
            $"Acum. al {payload.FechaDiaAnterior:dd/MM}",
            $"Acum. Corte {payload.FechaHasta:dd/MM}",
            "Avance Día (Kg)",
            "Var. % vs Mes Ant."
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
                ws.Cell(row, 7).FormulaA1 = $"=F{row}-E{row}";
                ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0";
                ws.Cell(row, 8).FormulaA1 = $"=IF(D{row}=0,IF(F{row}>0,1,0),(F{row}-D{row})/D{row})";
                ws.Cell(row, 8).Style.NumberFormat.Format = "0.0%";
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
                    ws.Cell(row, 7).FormulaA1 = $"=F{row}-E{row}";
                    ws.Cell(row, 8).FormulaA1 = $"=IF(D{row}=0,IF(F{row}>0,1,0),(F{row}-D{row})/D{row})";

                    for (int c = 3; c <= 7; c++)
                    {
                        ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
                    }
                    ws.Cell(row, 8).Style.NumberFormat.Format = "0.0%";

                    if (zebra)
                    {
                        ws.Range(row, 1, row, 8).Style.Fill.BackgroundColor = ZebraFill;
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
            ws.Cell(row, 7).FormulaA1 = $"=F{row}-E{row}";
            ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0";
            ws.Cell(row, 8).FormulaA1 = $"=IF(D{row}=0,IF(F{row}>0,1,0),(F{row}-D{row})/D{row})";
            ws.Cell(row, 8).Style.NumberFormat.Format = "0.0%";
            StyleSubtotalRow(ws.Range(row, 1, row, 8), "#EFE7DA", false);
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
        ws.Cell(totalRow, 7).FormulaA1 = $"=F{totalRow}-E{totalRow}";
        ws.Cell(totalRow, 7).Style.NumberFormat.Format = "#,##0";
        ws.Cell(totalRow, 8).FormulaA1 = $"=IF(D{totalRow}=0,IF(F{totalRow}>0,1,0),(F{totalRow}-D{totalRow})/D{totalRow})";
        ws.Cell(totalRow, 8).Style.NumberFormat.Format = "0.0%";
        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, 8), "#0B3C5D", true);

        ws.SheetView.FreezeRows(3);
        ws.Columns().AdjustToContents(12, 52);
        return (ws, totalRow);
    }

    private static IXLWorksheet WriteAvanceResumenComprasSheet(
        XLWorkbook wb,
        AvanceRecepcionExportPayload payload,
        int provTotalRow,
        int vickyTotalRow,
        int giaierTotalRow)
    {
        IXLWorksheet ws = wb.Worksheets.Add("RESUMEN DE COMPRAS");
        WriteBanner(
            ws,
            "RESUMEN DE COMPRAS POR MATERIAL EN KILOS",
            $"Conciliación Bodega Vicky vs Total Planta | Período {payload.FechaDesde:dd/MM/yyyy} al {payload.FechaHasta:dd/MM/yyyy}",
            6);

        string[] headers =
        [
            "Categoría Material",
            "Bodega Vicky (Kg)",
            $"Mes Anterior ({payload.MesAnteriorLabel}) (Kg)",
            "Total Planta Corte (Kg)",
            "% Participación",
            $"Var. % vs {payload.MesAnteriorLabel}"
        ];
        WriteHeaders(ws, 4, headers);

        int startRow = 5;
        int row = startRow;
        int count = payload.ResumenMateriales.Count;
        int totalRow = startRow + Math.Max(count, 1);

        if (count == 0)
        {
            ws.Cell(row, 1).Value = "Sin recepciones registradas";
            for (int c = 2; c <= 4; c++)
            {
                ws.Cell(row, c).Value = 0L;
                ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
            }
            ws.Cell(row, 5).Value = 0.0;
            ws.Cell(row, 5).Style.NumberFormat.Format = "0.0%";
            ws.Cell(row, 6).Value = 0.0;
            ws.Cell(row, 6).Style.NumberFormat.Format = "0.0%";
            row++;
        }
        else
        {
            bool zebra = false;
            foreach (AvanceMaterialResumenPayload item in payload.ResumenMateriales)
            {
                ws.Cell(row, 1).Value = item.Material;
                ws.Cell(row, 2).Value = item.KilosBodegaVicky;
                ws.Cell(row, 3).Value = item.KilosMesAnterior;
                ws.Cell(row, 4).Value = item.KilosTotalPlanta;
                ws.Cell(row, 5).FormulaA1 = $"=IF($D${totalRow}=0,0,D{row}/$D${totalRow})";
                ws.Cell(row, 6).FormulaA1 = $"=IF(C{row}=0,IF(D{row}>0,1,0),(D{row}-C{row})/C{row})";

                for (int c = 2; c <= 4; c++)
                {
                    ws.Cell(row, c).Style.NumberFormat.Format = "#,##0";
                }
                ws.Cell(row, 5).Style.NumberFormat.Format = "0.0%";
                ws.Cell(row, 6).Style.NumberFormat.Format = "0.0%";

                if (zebra)
                {
                    ws.Range(row, 1, row, 6).Style.Fill.BackgroundColor = ZebraFill;
                }

                zebra = !zebra;
                row++;
            }
        }

        int dataEnd = row - 1;
        ws.Cell(totalRow, 1).Value = "TOTAL COMPRAS RECEPCIÓN SCRAP (KG)";
        ws.Cell(totalRow, 2).FormulaA1 = $"=SUM(B{startRow}:B{dataEnd})";
        ws.Cell(totalRow, 3).FormulaA1 = $"=SUM(C{startRow}:C{dataEnd})";
        ws.Cell(totalRow, 4).FormulaA1 = $"=SUM(D{startRow}:D{dataEnd})";
        ws.Cell(totalRow, 5).FormulaA1 = $"=SUM(E{startRow}:E{dataEnd})";
        ws.Cell(totalRow, 6).FormulaA1 = $"=IF(C{totalRow}=0,0,(D{totalRow}-C{totalRow})/C{totalRow})";

        for (int c = 2; c <= 4; c++)
        {
            ws.Cell(totalRow, c).Style.NumberFormat.Format = "#,##0";
        }
        ws.Cell(totalRow, 5).Style.NumberFormat.Format = "0.0%";
        ws.Cell(totalRow, 6).Style.NumberFormat.Format = "0.0%";
        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, 6), "#0B3C5D", true);

        int concHeader = totalRow + 2;
        ws.Cell(concHeader, 1).Value = "CONCILIACIÓN CRUZADA ENTRE HOJAS DEL LIBRO";
        ws.Range(concHeader, 1, concHeader, 3).Merge();
        StyleSubtotalRow(ws.Range(concHeader, 1, concHeader, 3), "#0891B2", true);

        int rProv = concHeader + 1;
        ws.Cell(rProv, 1).Value = "Total Hoja ANALISIS DE PROVEEDORES";
        ws.Cell(rProv, 2).FormulaA1 = $"='ANALISIS DE PROVEEDORES'!F{provTotalRow}";
        ws.Cell(rProv, 2).Style.NumberFormat.Format = "#,##0";

        int rVicky = concHeader + 2;
        ws.Cell(rVicky, 1).Value = "Total Hoja BOD. VICKY (Recepción Tipo 1)";
        ws.Cell(rVicky, 2).FormulaA1 = $"='BOD. VICKY'!F{vickyTotalRow}";
        ws.Cell(rVicky, 2).Style.NumberFormat.Format = "#,##0";

        int rDiff = concHeader + 3;
        ws.Cell(rDiff, 1).Value = "Diferencia Proveedores vs Resumen Materiales";
        ws.Cell(rDiff, 2).FormulaA1 = $"=B{rProv}-D{totalRow}";
        ws.Cell(rDiff, 2).Style.NumberFormat.Format = "#,##0";
        StyleSubtotalRow(ws.Range(rDiff, 1, rDiff, 3), "#EFE7DA", false);

        int rGiaier = concHeader + 4;
        ws.Cell(rGiaier, 1).Value = "Total Hoja PROCESADORA GIAIER SPA (Tipos 1+2+3)";
        ws.Cell(rGiaier, 2).FormulaA1 = $"='PROCESADORA GIAIER SPA'!F{giaierTotalRow}";
        ws.Cell(rGiaier, 2).Style.NumberFormat.Format = "#,##0";

        ws.SheetView.FreezeRows(4);
        ws.Columns().AdjustToContents(14, 52);
        return ws;
    }

    private static int WriteAvancePivotProductSheet(
        XLWorkbook wb,
        string sheetName,
        string title,
        string subtitle,
        IReadOnlyList<AvanceDetalleProductoPayload> rows,
        string emptyMessage)
    {
        IXLWorksheet ws = wb.Worksheets.Add(sheetName);
        WriteBanner(ws, title, subtitle, 6);

        string[] headers = ["Código", "Producto / Material", "Proveedor / Cliente", "Tipo Movimiento", "Viajes", "Kilos Netos"];
        WriteHeaders(ws, 4, headers);

        int row = 5;
        if (rows.Count == 0)
        {
            ws.Cell(row, 1).Value = "-";
            ws.Cell(row, 2).Value = emptyMessage;
            ws.Cell(row, 5).Value = 0;
            ws.Cell(row, 6).Value = 0L;
            ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
            ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0";
            row++;
            int emptyTotalRow = row;
            ws.Cell(emptyTotalRow, 2).Value = "Total general";
            ws.Cell(emptyTotalRow, 5).FormulaA1 = "=SUBTOTAL(9,E5:E5)";
            ws.Cell(emptyTotalRow, 6).FormulaA1 = "=SUBTOTAL(9,F5:F5)";
            ws.Cell(emptyTotalRow, 5).Style.NumberFormat.Format = "#,##0";
            ws.Cell(emptyTotalRow, 6).Style.NumberFormat.Format = "#,##0";
            StyleSubtotalRow(ws.Range(emptyTotalRow, 1, emptyTotalRow, 6), "#0B3C5D", true);
            ws.SheetView.FreezeRows(4);
            ws.Columns().AdjustToContents(12, 48);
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
                ws.Cell(row, 4).Value = item.TipoMovimiento;
                ws.Cell(row, 5).Value = item.Viajes;
                ws.Cell(row, 6).Value = item.Kilos;
                ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
                ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0";

                if (zebra)
                {
                    ws.Range(row, 1, row, 6).Style.Fill.BackgroundColor = ZebraFill;
                }

                zebra = !zebra;
                row++;
            }

            int grpEnd = row - 1;
            ws.Cell(row, 2).Value = $"Subtotal {group.Key.Producto}";
            ws.Cell(row, 5).FormulaA1 = $"=SUBTOTAL(9,E{grpStart}:E{grpEnd})";
            ws.Cell(row, 6).FormulaA1 = $"=SUBTOTAL(9,F{grpStart}:F{grpEnd})";
            ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0";
            ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0";
            StyleSubtotalRow(ws.Range(row, 1, row, 6), "#F1F5F9", false);
            row++;
        }

        int lastDataRow = row - 1;
        int totalRow = row;
        ws.Cell(totalRow, 2).Value = "Total general";
        ws.Cell(totalRow, 5).FormulaA1 = $"=SUBTOTAL(9,E5:E{lastDataRow})";
        ws.Cell(totalRow, 6).FormulaA1 = $"=SUBTOTAL(9,F5:F{lastDataRow})";
        ws.Cell(totalRow, 5).Style.NumberFormat.Format = "#,##0";
        ws.Cell(totalRow, 6).Style.NumberFormat.Format = "#,##0";
        StyleSubtotalRow(ws.Range(totalRow, 1, totalRow, 6), "#0B3C5D", true);

        ws.SheetView.FreezeRows(4);
        ws.Columns().AdjustToContents(12, 48);
        return totalRow;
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

    private static void WriteBanner(IXLWorksheet ws, string title, string subtitle, int spanCols)
    {
        IXLRange titleRange = ws.Range(1, 1, 1, spanCols);
        titleRange.Merge();
        titleRange.Value = title;
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Font.FontSize = 13;
        titleRange.Style.Font.FontColor = GoldAccent;
        titleRange.Style.Fill.BackgroundColor = PetrolDark;
        titleRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(1).Height = 28;

        IXLRange subRange = ws.Range(2, 1, 2, spanCols);
        subRange.Merge();
        subRange.Value = subtitle;
        subRange.Style.Font.FontSize = 10;
        subRange.Style.Font.FontColor = XLColor.White;
        subRange.Style.Fill.BackgroundColor = TealAccent;
        ws.Row(2).Height = 20;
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
