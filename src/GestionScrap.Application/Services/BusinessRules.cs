using System.Globalization;
using GestionScrap.Application.DTOs;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.ValueObjects;

namespace GestionScrap.Application.Services;

/// <summary>
/// Motor de reglas de negocio puras: clasificación jerárquica de materiales, mapeo Firebird WMDBSPC,
/// detección de duplicados, comparativos YoY/MoM, segmentación dinámica y analítica Pareto ABC.
/// </summary>
public static class BusinessRules
{
    private static readonly CultureInfo EsCl = CultureInfo.GetCultureInfo("es-CL");

    public static readonly (string Nombre, string ColorHex)[] DefaultParentGroups =
    [
        ("SCRAP SUPERMERCADO & MIX", "#0891B2"),
        ("SCRAP PESQUERA", "#0B3C5D"),
        ("SCRAP AGRÍCOLA", "#059669"),
        ("SCRAP COLOR Y TRANSPARENTE", "#2563EB"),
        ("SCRAP HDPE / ALTA", "#C9A46E"),
        ("SCRAP STRETCH FILM", "#7C3AED"),
        ("MAQUILADOS Y DESECHOS", "#D97706"),
        ("PELLETS Y OTROS", "#475569")
    ];

    public static double CalculatePercentDelta(long current, long previous)
    {
        if (previous == 0)
        {
            return current > 0 ? 100.0 : 0.0;
        }

        return Math.Round((current - previous) * 100.0 / previous, 1);
    }

    public static bool IsDuplicatePesaje(
        IEnumerable<Pesaje> existingPesajes,
        long folio,
        Planta planta,
        TimeOnly horaIngreso)
    {
        if (planta == Planta.Talcahuano)
        {
            return existingPesajes.Any(p =>
                p.Planta == Planta.Talcahuano &&
                p.Folio == folio &&
                p.HoraIngreso == horaIngreso);
        }

        return existingPesajes.Any(p => p.Planta == planta && p.Folio == folio);
    }

    public static string ClassifyProductoDefaultGroup(string codProducto, string nomProducto)
    {
        string code = codProducto.Trim().ToUpperInvariant();
        string desc = nomProducto.Trim().ToUpperInvariant();

        if (code == "5300000009" || code == "5300000010" || desc.Contains("SUPERMERCADO", StringComparison.Ordinal) || desc.Contains("MIX POST", StringComparison.Ordinal))
        {
            return "SCRAP SUPERMERCADO & MIX";
        }

        if (desc.Contains("PESQUERA", StringComparison.Ordinal))
        {
            return "SCRAP PESQUERA";
        }

        if (desc.Contains("AGRICOLA", StringComparison.Ordinal) || desc.Contains("AGRÍCOLA", StringComparison.Ordinal) || desc.Contains("MANGA DE RIEGO", StringComparison.Ordinal))
        {
            return "SCRAP AGRÍCOLA";
        }

        if (desc.Contains("HDPE", StringComparison.Ordinal) || desc.Contains("ALTA", StringComparison.Ordinal) || desc.Contains("PLUMILLA", StringComparison.Ordinal))
        {
            return "SCRAP HDPE / ALTA";
        }

        if (desc.Contains("STRETCH", StringComparison.Ordinal))
        {
            return "SCRAP STRETCH FILM";
        }

        if (desc.Contains("MAQUIL", StringComparison.Ordinal) || desc.Contains("DESECHO", StringComparison.Ordinal) ||
            desc.Contains("BASURA", StringComparison.Ordinal) || desc.Contains("MERMA", StringComparison.Ordinal) ||
            desc.Contains("CARTON", StringComparison.Ordinal) || desc.Contains("FIERRO", StringComparison.Ordinal))
        {
            return "MAQUILADOS Y DESECHOS";
        }

        if (desc.Contains("COLOR", StringComparison.Ordinal) || desc.Contains("TRANSP", StringComparison.Ordinal) ||
            desc.Contains("BOBINA", StringComparison.Ordinal) || desc.Contains("PICADO", StringComparison.Ordinal))
        {
            return "SCRAP COLOR Y TRANSPARENTE";
        }

        if (desc.Contains("PELLET", StringComparison.Ordinal) || desc.Contains("INTERNO", StringComparison.Ordinal) ||
            desc.Contains("COAGULANTE", StringComparison.Ordinal) || desc.Contains("IMPORTADO", StringComparison.Ordinal))
        {
            return "PELLETS Y OTROS";
        }

        return "PELLETS Y OTROS";
    }

    public static Dictionary<string, string> BuildProductToRootGroupMap(IReadOnlyList<MaterialGroupNode> nodes)
    {
        Dictionary<long, MaterialGroupNode> byId = nodes.ToDictionary(n => n.Id);
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);

        foreach (MaterialGroupNode node in nodes.Where(n => n.TipoNodo == NodoGrupoTipo.ProductoAsignado && !string.IsNullOrWhiteSpace(n.CodigoProducto)))
        {
            MaterialGroupNode root = node;
            HashSet<long> visited = [root.Id];
            while (root.ParentId.HasValue && byId.TryGetValue(root.ParentId.Value, out MaterialGroupNode? parent) && visited.Add(parent.Id))
            {
                root = parent;
            }

            map[node.CodigoProducto.Trim().ToUpperInvariant()] = root.Nombre;
        }

        return map;
    }

    public static Pesaje MapRemoteToPesaje(
        FirebirdRemotePesaje raw,
        Planta planta,
        IReadOnlyDictionary<string, string>? catalogGroups = null)
    {
        TipoPesaje tipo = TipoPesajeExtensions.FromLegacyValue(raw.TipoPesajeRaw);
        int neto = raw.PesoNeto > 0 ? raw.PesoNeto : Math.Max(0, raw.PesoBruto - raw.PesoTara);
        string codeKey = raw.CodProducto.Trim().ToUpperInvariant();
        string grupo = catalogGroups is not null && catalogGroups.TryGetValue(codeKey, out string? mapped) && !string.IsNullOrWhiteSpace(mapped)
            ? mapped
            : ClassifyProductoDefaultGroup(raw.CodProducto, raw.NomProducto);

        bool esTraslado = tipo != TipoPesaje.RecepcionCarga ||
                          RutChileno.Matches(raw.RutCliente, "15071375") ||
                          RutChileno.Matches(raw.RutCliente, "13856570") ||
                          RutChileno.Matches(raw.RutCliente, "96781200");

        return new Pesaje
        {
            Folio = raw.Folio,
            Planta = planta,
            TipoPesaje = tipo,
            Patente = string.IsNullOrWhiteSpace(raw.Patente) ? "S/P" : raw.Patente.Trim().ToUpperInvariant(),
            Acoplado = raw.Acoplado.Trim().ToUpperInvariant(),
            PesoBruto = raw.PesoBruto,
            PesoTara = raw.PesoTara,
            PesoNeto = neto,
            CodProducto = codeKey,
            NomProducto = string.IsNullOrWhiteSpace(raw.NomProducto) ? codeKey : raw.NomProducto.Trim().ToUpperInvariant(),
            RutCliente = raw.RutCliente.Trim().ToUpperInvariant(),
            NomCliente = string.IsNullOrWhiteSpace(raw.NomCliente) ? raw.RutCliente.Trim() : raw.NomCliente.Trim(),
            Origen = raw.Origen.Trim(),
            Destino = raw.Destino.Trim(),
            GuiaDespacho = raw.GuiaDespacho.Trim(),
            Chofer = raw.Chofer.Trim(),
            Transportista = raw.Transportista.Trim(),
            FechaIngreso = raw.FechaIngreso,
            HoraIngreso = raw.HoraIngreso,
            FechaSalida = raw.FechaSalida,
            HoraSalida = raw.HoraSalida,
            Observacion = raw.Observacion.Trim(),
            GrupoMaterial = grupo,
            EsTraslado = esTraslado
        };
    }

    public static EstadisticaAvanzadaDto ComputeEstadisticas(
        IReadOnlyList<Pesaje> actuales,
        IReadOnlyList<Pesaje> scopeAllDates,
        DateOnly startDate,
        DateOnly endDate)
    {
        long totalKilos = actuales.Sum(p => (long)p.PesoNeto);
        double totalTon = Math.Round(totalKilos / 1000.0, 2);

        long minKg = 0;
        long maxKg = 0;
        double medianKg = 0;
        double stdDev = 0;
        int diasOp = 0;
        double promDiario = 0;
        int patentes = 0;

        if (actuales.Count > 0)
        {
            int[] sorted = [.. actuales.Select(p => p.PesoNeto).OrderBy(x => x)];
            minKg = sorted[0];
            maxKg = sorted[^1];
            int mid = sorted.Length / 2;
            medianKg = sorted.Length % 2 == 1 ? sorted[mid] : Math.Round((sorted[mid - 1] + sorted[mid]) / 2.0, 1);

            double mean = totalKilos / (double)sorted.Length;
            double variance = sorted.Sum(x => (x - mean) * (x - mean)) / sorted.Length;
            stdDev = Math.Round(Math.Sqrt(variance), 1);

            diasOp = actuales.Select(p => p.FechaIngreso).Distinct().Count();
            promDiario = diasOp > 0 ? Math.Round(totalKilos / (double)diasOp, 1) : 0.0;
            patentes = actuales
                .Select(p => p.Patente.Trim())
                .Where(pat => !string.IsNullOrEmpty(pat) && pat != "S/P")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
        }

        DateOnly yoyStart = ShiftBackOneYear(startDate, alignMonthEnd: false);
        DateOnly yoyEnd = ShiftBackOneYear(endDate, alignMonthEnd: true);
        long yoyKilos = scopeAllDates
            .Where(p => p.FechaIngreso >= yoyStart && p.FechaIngreso <= yoyEnd)
            .Sum(p => (long)p.PesoNeto);
        double yoyPct = CalculatePercentDelta(totalKilos, yoyKilos);

        var bestMonth = scopeAllDates
            .GroupBy(p => new DateOnly(p.FechaIngreso.Year, p.FechaIngreso.Month, 1))
            .Select(g => new { Label = g.Key.ToString("MMM yyyy", EsCl), Kilos = g.Sum(x => (long)x.PesoNeto) })
            .OrderByDescending(x => x.Kilos)
            .FirstOrDefault();

        var bestYear = scopeAllDates
            .GroupBy(p => p.FechaIngreso.Year)
            .Select(g => new { Label = g.Key.ToString(CultureInfo.InvariantCulture), Kilos = g.Sum(x => (long)x.PesoNeto) })
            .OrderByDescending(x => x.Kilos)
            .FirstOrDefault();

        var topProv = actuales
            .GroupBy(p =>
            {
                string body = RutChileno.NormalizeBody(p.RutCliente);
                return string.IsNullOrEmpty(body) ? p.NomCliente.Trim().ToUpperInvariant() : body;
            }, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Nombre = string.IsNullOrWhiteSpace(g.First().NomCliente) ? g.First().RutCliente : g.First().NomCliente.Trim(),
                Kilos = g.Sum(x => (long)x.PesoNeto)
            })
            .OrderByDescending(x => x.Kilos)
            .FirstOrDefault();

        var topMat = actuales
            .GroupBy(p => p.CodProducto.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Nombre = string.IsNullOrWhiteSpace(g.First().NomProducto) ? g.Key : $"{g.Key} · {g.First().NomProducto.Trim()}",
                Kilos = g.Sum(x => (long)x.PesoNeto)
            })
            .OrderByDescending(x => x.Kilos)
            .FirstOrDefault();

        DateOnly curYearStart = new(endDate.Year, 1, 1);
        DateOnly prevYearStart = new(endDate.Year - 1, 1, 1);
        DateOnly prevYearEnd = ShiftBackOneYear(endDate, alignMonthEnd: true);
        long kilosCurYearYtd = scopeAllDates
            .Where(p => p.FechaIngreso >= curYearStart && p.FechaIngreso <= endDate)
            .Sum(p => (long)p.PesoNeto);
        long kilosPrevYearYtd = scopeAllDates
            .Where(p => p.FechaIngreso >= prevYearStart && p.FechaIngreso <= prevYearEnd)
            .Sum(p => (long)p.PesoNeto);
        double varYearYtdPct = CalculatePercentDelta(kilosCurYearYtd, kilosPrevYearYtd);

        return new EstadisticaAvanzadaDto(
            totalTon,
            minKg,
            maxKg,
            medianKg,
            stdDev,
            diasOp,
            promDiario,
            patentes,
            yoyKilos,
            yoyPct,
            bestMonth?.Label ?? "-",
            bestMonth?.Kilos ?? 0,
            bestYear?.Label ?? "-",
            bestYear?.Kilos ?? 0,
            endDate.Year,
            kilosCurYearYtd,
            kilosPrevYearYtd,
            varYearYtdPct,
            topProv?.Nombre ?? "Sin datos",
            topProv?.Kilos ?? 0,
            totalKilos > 0 && topProv is not null ? Math.Round(topProv.Kilos * 100.0 / totalKilos, 1) : 0.0,
            topMat?.Nombre ?? "Sin datos",
            topMat?.Kilos ?? 0,
            totalKilos > 0 && topMat is not null ? Math.Round(topMat.Kilos * 100.0 / totalKilos, 1) : 0.0);
    }

    public static DateOnly ShiftBackOneYear(DateOnly date, bool alignMonthEnd)
    {
        DateOnly shifted = date.AddYears(-1);
        if (alignMonthEnd && date.Day == DateTime.DaysInMonth(date.Year, date.Month))
        {
            int targetDays = DateTime.DaysInMonth(shifted.Year, shifted.Month);
            if (shifted.Day < targetDays)
            {
                return new DateOnly(shifted.Year, shifted.Month, targetDays);
            }
        }

        return shifted;
    }

    public static IReadOnlyList<ComparativoMensualDto> BuildComparativoMensual(
        IReadOnlyList<Pesaje> scopeAllDates,
        bool excluirTotalesCero = false)
    {
        var monthlyDict = scopeAllDates
            .GroupBy(p => (p.FechaIngreso.Year, p.FechaIngreso.Month))
            .ToDictionary(
                g => g.Key,
                g => (Viajes: g.Count(), Kilos: g.Sum(x => (long)x.PesoNeto)));

        List<(int Year, int Month)> orderedKeys = [.. monthlyDict.Keys.OrderBy(k => k.Year).ThenBy(k => k.Month)];
        List<ComparativoMensualDto> rows = new(orderedKeys.Count);

        foreach ((int year, int month) in orderedKeys)
        {
            (int viajes, long kilos) = monthlyDict[(year, month)];
            if (excluirTotalesCero && kilos <= 0)
            {
                continue;
            }

            (int prevY, int prevM) = month == 1 ? (year - 1, 12) : (year, month - 1);
            long prevMonthKilos = monthlyDict.TryGetValue((prevY, prevM), out var pm) ? pm.Kilos : 0L;
            long prevYearKilos = monthlyDict.TryGetValue((year - 1, month), out var py) ? py.Kilos : 0L;

            DateOnly dt = new(year, month, 1);
            rows.Add(new ComparativoMensualDto(
                year,
                month,
                dt.ToString("MMM yyyy", EsCl),
                viajes,
                kilos,
                prevMonthKilos,
                CalculatePercentDelta(kilos, prevMonthKilos),
                prevYearKilos,
                CalculatePercentDelta(kilos, prevYearKilos),
                viajes > 0 ? Math.Round(kilos / (double)viajes, 1) : 0.0));
        }

        return [.. rows.OrderByDescending(r => r.Anio).ThenByDescending(r => r.Mes)];
    }

    public static IReadOnlyList<ComparativoAnualDto> BuildComparativoAnual(
        IReadOnlyList<Pesaje> scopeAllDates,
        bool excluirTotalesCero = false)
    {
        Dictionary<int, (int Viajes, long Kilos, int Prov)> byYear = scopeAllDates
            .GroupBy(p => p.FechaIngreso.Year)
            .ToDictionary(
                g => g.Key,
                g => (
                    g.Count(),
                    g.Sum(x => (long)x.PesoNeto),
                    g.Select(x => RutChileno.NormalizeBody(x.RutCliente)).Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase).Count()));

        long grandTotal = Math.Max(1, byYear.Values.Sum(v => v.Kilos));
        List<ComparativoAnualDto> rows = [];

        foreach (int year in byYear.Keys.OrderByDescending(y => y))
        {
            (int viajes, long kilos, int provs) = byYear[year];
            if (excluirTotalesCero && kilos <= 0)
            {
                continue;
            }

            long prevYearKilos = byYear.TryGetValue(year - 1, out var py) ? py.Kilos : 0L;
            rows.Add(new ComparativoAnualDto(
                year,
                viajes,
                kilos,
                Math.Round(kilos / 1000.0, 2),
                prevYearKilos,
                CalculatePercentDelta(kilos, prevYearKilos),
                Math.Round(kilos * 100.0 / grandTotal, 1),
                viajes > 0 ? Math.Round(kilos / (double)viajes, 1) : 0.0,
                provs));
        }

        return rows;
    }

    public static IReadOnlyList<SegmentacionItemDto> BuildSegmentacion(
        SegmentacionDimension dimension,
        IReadOnlyList<Pesaje> actuales,
        IReadOnlyList<Pesaje> anteriores,
        IReadOnlyDictionary<string, string> prodToRootGroup,
        bool excluirTotalesCero = false)
    {
        (string Key, string Label) ResolveKey(Pesaje p) => dimension switch
        {
            SegmentacionDimension.Planta => (p.Planta.ToString(), p.Planta.ToShortTitle()),
            SegmentacionDimension.TipoPesaje => (p.TipoPesaje.ToString(), p.TipoPesaje.ToDisplayName()),
            SegmentacionDimension.Proveedor or SegmentacionDimension.Cliente =>
                (string.IsNullOrWhiteSpace(RutChileno.NormalizeBody(p.RutCliente)) ? p.NomCliente.Trim().ToUpperInvariant() : RutChileno.NormalizeBody(p.RutCliente),
                 string.IsNullOrWhiteSpace(p.NomCliente) ? p.RutCliente : $"{p.NomCliente.Trim()} ({p.RutCliente.Trim()})"),
            SegmentacionDimension.Producto =>
                (p.CodProducto.Trim().ToUpperInvariant(), $"{p.CodProducto.Trim()} · {p.NomProducto.Trim()}"),
            SegmentacionDimension.Origen =>
                (string.IsNullOrWhiteSpace(p.Origen) ? "SIN ORIGEN" : p.Origen.Trim().ToUpperInvariant(),
                 string.IsNullOrWhiteSpace(p.Origen) ? "Sin origen registrado" : p.Origen.Trim()),
            SegmentacionDimension.Patente =>
                (string.IsNullOrWhiteSpace(PatenteChilena.Normalize(p.Patente)) ? "S/P" : PatenteChilena.Normalize(p.Patente),
                 string.IsNullOrWhiteSpace(p.Patente) || string.Equals(p.Patente.Trim(), "S/P", StringComparison.OrdinalIgnoreCase)
                    ? "Sin Patente"
                    : PatenteChilena.FormatDisplay(p.Patente)),
            SegmentacionDimension.EstadoPesaje =>
                (((int)p.Estado).ToString(CultureInfo.InvariantCulture), p.EstadoDisplay),
            SegmentacionDimension.Mes =>
                ($"{p.FechaIngreso.Year:D4}-{p.FechaIngreso.Month:D2}",
                 new DateOnly(p.FechaIngreso.Year, p.FechaIngreso.Month, 1).ToString("MMM yyyy", EsCl)),
            SegmentacionDimension.Anio =>
                (p.FechaIngreso.Year.ToString(CultureInfo.InvariantCulture),
                 p.FechaIngreso.Year.ToString(CultureInfo.InvariantCulture)),
            _ => ResolveMaterialGroupKey(p, prodToRootGroup)
        };

        static (string Key, string Label) ResolveMaterialGroupKey(Pesaje p, IReadOnlyDictionary<string, string> prodMap)
        {
            string code = p.CodProducto.Trim().ToUpperInvariant();
            string grp = prodMap.TryGetValue(code, out string? g) && !string.IsNullOrWhiteSpace(g) ? g : p.GrupoMaterial;
            return (grp.Trim().ToUpperInvariant(), grp.Trim());
        }

        Dictionary<string, long> prevMap = anteriores
            .GroupBy(p => ResolveKey(p).Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(x => (long)x.PesoNeto), StringComparer.OrdinalIgnoreCase);

        long totalActual = Math.Max(1, actuales.Sum(p => (long)p.PesoNeto));

        var grouped = actuales
            .GroupBy(p => ResolveKey(p).Key, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                string label = ResolveKey(g.First()).Label;
                long kilos = g.Sum(x => (long)x.PesoNeto);
                int viajes = g.Count();
                long prevKilos = prevMap.TryGetValue(g.Key, out long pk) ? pk : 0L;
                int provs = g.Select(x => RutChileno.NormalizeBody(x.RutCliente)).Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase).Count();

                return new SegmentacionItemDto(
                    g.Key,
                    label,
                    viajes,
                    kilos,
                    Math.Round(kilos * 100.0 / totalActual, 1),
                    viajes > 0 ? Math.Round(kilos / (double)viajes, 1) : 0.0,
                    prevKilos,
                    CalculatePercentDelta(kilos, prevKilos),
                    provs);
            })
            .Where(s => !excluirTotalesCero || s.KilosActual > 0)
            .OrderByDescending(s => s.KilosActual)
            .ToList();

        return grouped;
    }

    public static GrupoMaterialReportResultDto BuildMaterialTreeReport(
        string periodoLabel,
        IReadOnlyList<MaterialGroupNode> nodes,
        IReadOnlyList<Pesaje> pesajes,
        IReadOnlyList<Producto> catalogProductos,
        long? filterSelectedNodeId = null,
        bool excluirTotalesCero = false)
    {
        IEnumerable<Pesaje> effectivePesajes = excluirTotalesCero ? pesajes.Where(p => p.PesoNeto > 0) : pesajes;
        List<Pesaje> filteredPesajes = [.. effectivePesajes];

        Dictionary<string, (int Viajes, long Kilos)> statsByCode = filteredPesajes
            .GroupBy(p => p.CodProducto.Trim().ToUpperInvariant())
            .ToDictionary(
                g => g.Key,
                g => (g.Count(), g.Sum(x => (long)x.PesoNeto)),
                StringComparer.OrdinalIgnoreCase);

        long totalPeriodKilos = filteredPesajes.Sum(p => (long)p.PesoNeto);
        int totalPeriodViajes = filteredPesajes.Count;

        Dictionary<long, MaterialGroupNode> nodesById = nodes.ToDictionary(n => n.Id);
        Dictionary<string, Producto> catalogByCode = catalogProductos
            .GroupBy(p => p.Codigo.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        Dictionary<long, List<MaterialGroupNode>> childrenByParent = nodes
            .GroupBy(n => n.ParentId ?? 0L)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(n => n.Orden).ThenBy(n => n.Nombre, StringComparer.OrdinalIgnoreCase).ToList());

        Dictionary<long, (int Viajes, long Kilos)> subtreeMemo = [];

        (int Viajes, long Kilos) ComputeSubtreeStats(long nodeId, HashSet<long> activePath)
        {
            if (subtreeMemo.TryGetValue(nodeId, out (int Viajes, long Kilos) cached))
            {
                return cached;
            }

            if (!activePath.Add(nodeId) || !nodesById.TryGetValue(nodeId, out MaterialGroupNode? current))
            {
                return (0, 0);
            }

            int v = 0;
            long k = 0;

            if (current.TipoNodo == NodoGrupoTipo.ProductoAsignado && !string.IsNullOrWhiteSpace(current.CodigoProducto))
            {
                if (statsByCode.TryGetValue(current.CodigoProducto.Trim().ToUpperInvariant(), out (int Viajes, long Kilos) s))
                {
                    v += s.Viajes;
                    k += s.Kilos;
                }
            }

            if (childrenByParent.TryGetValue(nodeId, out List<MaterialGroupNode>? kids))
            {
                foreach (MaterialGroupNode child in kids)
                {
                    (int cv, long ck) = ComputeSubtreeStats(child.Id, activePath);
                    v += cv;
                    k += ck;
                }
            }

            activePath.Remove(nodeId);
            (int Viajes, long Kilos) result = (v, k);
            subtreeMemo[nodeId] = result;
            return result;
        }

        List<MaterialTreeFlatRowDto> flatRows = [];
        HashSet<long> traversed = [];
        void Traverse(long parentKey, int level)
        {
            if (!childrenByParent.TryGetValue(parentKey, out List<MaterialGroupNode>? list))
            {
                return;
            }

            foreach (MaterialGroupNode node in list)
            {
                if (!traversed.Add(node.Id))
                {
                    continue;
                }

                (int viajes, long kilos) = ComputeSubtreeStats(node.Id, []);
                if (excluirTotalesCero && kilos <= 0)
                {
                    continue;
                }

                double pct = totalPeriodKilos > 0 ? Math.Round(kilos * 100.0 / totalPeriodKilos, 2) : 0.0;
                double prom = viajes > 0 ? Math.Round((double)kilos / viajes, 1) : 0.0;
                string prefix = level == 0 ? string.Empty : new string(' ', level * 4) + "└─ ";

                flatRows.Add(new MaterialTreeFlatRowDto(
                    node.Id,
                    node.ParentId,
                    level,
                    prefix + node.Nombre,
                    node.Nombre,
                    node.TipoNodo,
                    node.CodigoProducto,
                    node.ColorHex,
                    viajes,
                    kilos,
                    pct,
                    prom));

                Traverse(node.Id, level + 1);
            }
        }

        Traverse(0L, 0);

        HashSet<string> assignedCodes = [.. nodes
            .Where(n => n.TipoNodo == NodoGrupoTipo.ProductoAsignado && !string.IsNullOrWhiteSpace(n.CodigoProducto))
            .Select(n => n.CodigoProducto.Trim().ToUpperInvariant())];

        List<KeyValuePair<string, (int Viajes, long Kilos)>> unassignedWithActivity = [.. statsByCode
            .Where(kv => !assignedCodes.Contains(kv.Key) && (!excluirTotalesCero || kv.Value.Kilos > 0))
            .OrderByDescending(kv => kv.Value.Kilos)];

        int unassignedCatalogCount = catalogProductos.Count(p => !assignedCodes.Contains(p.Codigo.Trim().ToUpperInvariant()));

        if (unassignedWithActivity.Count > 0)
        {
            int unViajes = unassignedWithActivity.Sum(x => x.Value.Viajes);
            long unKilos = unassignedWithActivity.Sum(x => x.Value.Kilos);
            double unPct = totalPeriodKilos > 0 ? Math.Round(unKilos * 100.0 / totalPeriodKilos, 2) : 0.0;
            double unProm = unViajes > 0 ? Math.Round((double)unKilos / unViajes, 1) : 0.0;

            flatRows.Add(new MaterialTreeFlatRowDto(
                -1,
                null,
                0,
                "SIN ASIGNAR EN ÁRBOL",
                "SIN ASIGNAR EN ÁRBOL",
                NodoGrupoTipo.CarpetaGrupo,
                string.Empty,
                "#94A3B8",
                unViajes,
                unKilos,
                unPct,
                unProm));

            foreach (KeyValuePair<string, (int Viajes, long Kilos)> u in unassignedWithActivity)
            {
                string prodName = catalogByCode.TryGetValue(u.Key, out Producto? cp) ? cp.Descripcion : u.Key;
                double pct = totalPeriodKilos > 0 ? Math.Round(u.Value.Kilos * 100.0 / totalPeriodKilos, 2) : 0.0;
                double prom = u.Value.Viajes > 0 ? Math.Round((double)u.Value.Kilos / u.Value.Viajes, 1) : 0.0;
                flatRows.Add(new MaterialTreeFlatRowDto(
                    -1000,
                    -1,
                    1,
                    $"    └─ {u.Key} · {prodName}",
                    $"{u.Key} · {prodName}",
                    NodoGrupoTipo.ProductoAsignado,
                    u.Key,
                    "#94A3B8",
                    u.Value.Viajes,
                    u.Value.Kilos,
                    pct,
                    prom));
            }
        }

        List<GrupoKilosItem> rootSummary = [.. flatRows
            .Where(r => r.Nivel == 0 && (!excluirTotalesCero || r.TotalKilos > 0))
            .OrderByDescending(r => r.TotalKilos)
            .Select(r => new GrupoKilosItem(r.Nombre, r.TotalKilos, r.Viajes, r.Porcentaje))];

        List<BarChartItemDto> selectedProducts = BuildSelectedNodeProductBreakdown(
            filterSelectedNodeId, nodesById, childrenByParent, statsByCode, catalogByCode);

        int rootCount = nodes.Count(n => n.ParentId is null && n.TipoNodo == NodoGrupoTipo.CarpetaGrupo);

        return new GrupoMaterialReportResultDto(
            periodoLabel,
            totalPeriodKilos,
            totalPeriodViajes,
            rootCount,
            nodes.Count,
            Math.Max(unassignedCatalogCount, unassignedWithActivity.Count),
            flatRows,
            rootSummary,
            selectedProducts);
    }

    private static List<BarChartItemDto> BuildSelectedNodeProductBreakdown(
        long? selectedNodeId,
        Dictionary<long, MaterialGroupNode> nodesById,
        Dictionary<long, List<MaterialGroupNode>> childrenByParent,
        Dictionary<string, (int Viajes, long Kilos)> statsByCode,
        Dictionary<string, Producto> catalogByCode)
    {
        HashSet<string> targetCodes = new(StringComparer.OrdinalIgnoreCase);

        if (selectedNodeId.HasValue && selectedNodeId.Value > 0)
        {
            HashSet<long> visited = [];
            void Collect(long id)
            {
                if (!visited.Add(id) || !nodesById.TryGetValue(id, out MaterialGroupNode? n))
                {
                    return;
                }

                if (n.TipoNodo == NodoGrupoTipo.ProductoAsignado && !string.IsNullOrWhiteSpace(n.CodigoProducto))
                {
                    targetCodes.Add(n.CodigoProducto.Trim().ToUpperInvariant());
                }

                if (childrenByParent.TryGetValue(id, out List<MaterialGroupNode>? kids))
                {
                    foreach (MaterialGroupNode k in kids)
                    {
                        Collect(k.Id);
                    }
                }
            }

            Collect(selectedNodeId.Value);
        }
        else
        {
            foreach (string key in statsByCode.Keys)
            {
                targetCodes.Add(key);
            }
        }

        return [.. targetCodes
            .Select(code =>
            {
                long k = statsByCode.TryGetValue(code, out (int Viajes, long Kilos) st) ? st.Kilos : 0L;
                string desc = catalogByCode.TryGetValue(code, out Producto? cp) ? cp.Descripcion : code;
                return new BarChartItemDto($"{code} · {desc}", k);
            })
            .Where(b => b.Value > 0)
            .OrderByDescending(b => b.Value)
            .Take(10)];
    }

    public static AnalisisProveedoresResultDto BuildAnalisisProveedores(
        string periodoLabel,
        DateOnly referenceDate,
        IReadOnlyList<Pesaje> actuales,
        IReadOnlyList<Pesaje> anteriores,
        IReadOnlyList<Cliente> clientes,
        IReadOnlyDictionary<string, string>? productToRootGroup = null,
        bool excluirTotalesCero = false)
    {
        IEnumerable<Pesaje> effectiveActuales = excluirTotalesCero ? actuales.Where(p => p.PesoNeto > 0) : actuales;

        Dictionary<string, Cliente> clientLookup = [];
        foreach (Cliente c in clientes)
        {
            string body = RutChileno.NormalizeBody(c.Rut);
            if (!string.IsNullOrEmpty(body) && !clientLookup.ContainsKey(body))
            {
                clientLookup[body] = c;
            }
        }

        Dictionary<string, long> prevKilosByRut = anteriores
            .GroupBy(p => RutChileno.NormalizeBody(p.RutCliente))
            .Where(g => !string.IsNullOrEmpty(g.Key))
            .ToDictionary(g => g.Key, g => g.Sum(x => (long)x.PesoNeto), StringComparer.OrdinalIgnoreCase);

        var grouped = effectiveActuales
            .GroupBy(p =>
            {
                string body = RutChileno.NormalizeBody(p.RutCliente);
                return string.IsNullOrEmpty(body) ? p.NomCliente.Trim().ToUpperInvariant() : body;
            })
            .Select(g =>
            {
                Pesaje first = g.First();
                string rutRaw = string.IsNullOrWhiteSpace(first.RutCliente) ? g.Key : first.RutCliente.Trim();
                clientLookup.TryGetValue(g.Key, out Cliente? cli);
                string nombre = cli is not null && !string.IsNullOrWhiteSpace(cli.RazonSocial)
                    ? cli.RazonSocial
                    : first.NomCliente;

                long kilos = g.Sum(x => (long)x.PesoNeto);
                int viajes = g.Count();
                DateOnly primer = g.Min(x => x.FechaIngreso);
                DateOnly ultimo = g.Max(x => x.FechaIngreso);

                string prodTop = g
                    .GroupBy(x =>
                    {
                        string code = x.CodProducto.Trim().ToUpperInvariant();
                        return productToRootGroup is not null && productToRootGroup.TryGetValue(code, out string? grp)
                            ? grp
                            : x.NomProducto;
                    })
                    .OrderByDescending(pg => pg.Sum(x => (long)x.PesoNeto))
                    .First().Key;

                prevKilosByRut.TryGetValue(g.Key, out long prevKilos);
                double varPct = CalculatePercentDelta(kilos, prevKilos);

                return new
                {
                    Key = g.Key,
                    Rut = cli?.RutFormateado ?? rutRaw,
                    Nombre = string.IsNullOrWhiteSpace(nombre) ? rutRaw : nombre,
                    Ciudad = !string.IsNullOrWhiteSpace(cli?.Ciudad)
                        ? cli.Ciudad
                        : (!string.IsNullOrWhiteSpace(first.CiudadCliente) ? first.CiudadCliente : first.Origen),
                    Giro = cli?.Giro ?? string.Empty,
                    Telefono = cli?.Telefono ?? string.Empty,
                    Viajes = viajes,
                    Kilos = kilos,
                    PromKg = viajes > 0 ? Math.Round((double)kilos / viajes, 1) : 0.0,
                    Primer = primer,
                    Ultimo = ultimo,
                    DiasInactivo = Math.Max(0, referenceDate.DayNumber - ultimo.DayNumber),
                    PrevKilos = prevKilos,
                    VarPct = varPct,
                    ProdTop = prodTop
                };
            })
            .Where(x => !excluirTotalesCero || x.Kilos > 0)
            .OrderByDescending(x => x.Kilos)
            .ToList();

        long totalKilos = grouped.Sum(x => x.Kilos);
        int totalViajes = grouped.Sum(x => x.Viajes);
        long cumulativeKilos = 0;

        List<ProveedorRankingRowDto> ranking = new(grouped.Count);
        foreach (var item in grouped)
        {
            cumulativeKilos += item.Kilos;
            double share = totalKilos > 0 ? Math.Round(item.Kilos * 100.0 / totalKilos, 2) : 0.0;
            double rawRunningPct = totalKilos > 0 ? cumulativeKilos * 100.0 / totalKilos : 0.0;
            double runningPct = Math.Min(100.0, Math.Round(rawRunningPct, 2));
            string abc = item.Kilos <= 0 || totalKilos <= 0
                ? "C"
                : (rawRunningPct <= 80.0 || ranking.Count == 0
                    ? "A"
                    : rawRunningPct <= 95.0 ? "B" : "C");

            ranking.Add(new ProveedorRankingRowDto(
                item.Rut,
                item.Nombre,
                item.Ciudad,
                item.Giro,
                item.Telefono,
                item.Viajes,
                item.Kilos,
                share,
                runningPct,
                abc,
                item.PromKg,
                item.Primer,
                item.Ultimo,
                item.DiasInactivo,
                item.PrevKilos,
                item.VarPct,
                item.ProdTop));
        }

        List<BarChartItemDto> paretoTop = [.. ranking.Take(10).Select(r => new BarChartItemDto(r.Nombre, r.TotalKilos))];

        List<GrupoKilosItem> porClase = [.. ranking
            .GroupBy(r => $"Clase {r.ClaseAbc}")
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                long k = g.Sum(x => x.TotalKilos);
                double p = totalKilos > 0 ? Math.Round(k * 100.0 / totalKilos, 1) : 0.0;
                return new GrupoKilosItem($"{g.Key} ({g.Count()} prov.)", k, g.Sum(x => x.Viajes), p);
            })];

        List<ProveedorRankingRowDto> claseA = [.. ranking.Where(r => r.ClaseAbc == "A")];
        double claseAPct = totalKilos > 0 ? Math.Round(claseA.Sum(x => x.TotalKilos) * 100.0 / totalKilos, 1) : 0.0;

        return new AnalisisProveedoresResultDto(
            periodoLabel,
            ranking.Count,
            totalKilos,
            totalViajes,
            totalViajes > 0 ? Math.Round((double)totalKilos / totalViajes, 1) : 0.0,
            ranking.Count > 0 ? ranking[0].Nombre : "Sin datos",
            ranking.Count > 0 ? ranking[0].PorcentajeParticipacion : 0.0,
            claseA.Count,
            claseAPct,
            ranking,
            paretoTop,
            porClase);
    }

    public static ProveedorDetalleResultDto BuildProveedorDetalle(
        ProveedorRankingRowDto resumen,
        IReadOnlyList<Pesaje> entregasProveedor,
        IReadOnlyDictionary<string, string>? productToRootGroup = null,
        bool excluirTotalesCero = false)
    {
        List<Pesaje> filtered = excluirTotalesCero
            ? [.. entregasProveedor.Where(p => p.PesoNeto > 0)]
            : [.. entregasProveedor];

        long totalKilos = filtered.Sum(p => (long)p.PesoNeto);

        List<GrupoKilosItem> mixMateriales = [.. filtered
            .GroupBy(p =>
            {
                string code = p.CodProducto.Trim().ToUpperInvariant();
                return productToRootGroup is not null && productToRootGroup.TryGetValue(code, out string? g) ? g : p.GrupoMaterial;
            })
            .Select(g =>
            {
                long k = g.Sum(x => (long)x.PesoNeto);
                double pct = totalKilos > 0 ? Math.Round(k * 100.0 / totalKilos, 1) : 0.0;
                return new GrupoKilosItem(g.Key, k, g.Count(), pct);
            })
            .Where(x => !excluirTotalesCero || x.Kilos > 0)
            .OrderByDescending(x => x.Kilos)];

        List<BarChartItemDto> productos = [.. filtered
            .GroupBy(p => $"{p.CodProducto} · {p.NomProducto}")
            .Select(g => new BarChartItemDto(g.Key, g.Sum(x => (long)x.PesoNeto)))
            .Where(x => !excluirTotalesCero || x.Value > 0)
            .OrderByDescending(x => x.Value)
            .Take(8)];

        List<BarChartItemDto> evolucion = [.. filtered
            .GroupBy(p => new DateOnly(p.FechaIngreso.Year, p.FechaIngreso.Month, 1))
            .OrderBy(g => g.Key)
            .Select(g => new BarChartItemDto(g.Key.ToString("MMM yyyy", EsCl), g.Sum(x => (long)x.PesoNeto)))
            .Where(x => !excluirTotalesCero || x.Value > 0)];

        List<BarChartItemDto> patentes = [.. filtered
            .GroupBy(p => string.IsNullOrWhiteSpace(p.Patente) ? "S/P" : p.Patente)
            .Select(g => new BarChartItemDto($"{g.Key} ({g.Count()} v.)", g.Sum(x => (long)x.PesoNeto)))
            .Where(x => !excluirTotalesCero || x.Value > 0)
            .OrderByDescending(x => x.Value)
            .Take(8)];

        List<BarChartItemDto> origenes = [.. filtered
            .GroupBy(p => string.IsNullOrWhiteSpace(p.Origen) ? "NO ESPECIFICADO" : p.Origen)
            .Select(g => new BarChartItemDto(g.Key, g.Sum(x => (long)x.PesoNeto)))
            .Where(x => !excluirTotalesCero || x.Value > 0)
            .OrderByDescending(x => x.Value)
            .Take(6)];

        return new ProveedorDetalleResultDto(
            resumen,
            mixMateriales,
            productos,
            evolucion,
            patentes,
            origenes,
            [.. filtered.OrderByDescending(p => p.FechaIngreso).ThenByDescending(p => p.Folio)]);
    }

    private static readonly string[] AvanceMaterialOrder =
    [
        "SUPER BASULIP",
        "RECAM",
        "MIX POST INDUSTRIA",
        "MIX ENV. CORDILLERA",
        "STRETCH",
        "ALTA"
    ];

    private static readonly string[] AvanceBloqueOrder =
    [
        "PROVEEDORES AGRÍCOLA",
        "PROVEEDORES PESQUERAS Y OTROS",
        "PROVEEDORES MIX",
        "PROVEEDORES ALTA",
        "PROVEEDORES MENORES"
    ];

    /// <summary>
    /// Construye la réplica analítica completa del informe "Avance de Recepción de Scrap"
    /// con 5 bloques de proveedores, 6 categorías de material, detalle Bodega Vicky (Recepción)
    /// y ficha transversal de Procesadora Giaier SpA (Tipos 1+2+3).
    /// </summary>
    public static AvanceRecepcionScrapDto BuildAvanceRecepcionScrap(
        DateOnly desde,
        DateOnly hasta,
        Planta? plantaFilter,
        IReadOnlyList<Pesaje> allPesajes,
        IReadOnlyList<Cliente> clientes,
        bool excluirTotalesCero = false)
    {
        if (hasta < desde)
        {
            (desde, hasta) = (hasta, desde);
        }

        CultureInfo esCl = CultureInfo.GetCultureInfo("es-CL");
        DateOnly fechaDiaAnterior = hasta > desde ? hasta.AddDays(-1) : desde;
        bool tieneDiaAnterior = hasta > desde;

        DateOnly monthStart = new(desde.Year, desde.Month, 1);
        DateOnly monthEnd = monthStart.AddMonths(1).AddDays(-1);
        DateOnly prevMonthStart = monthStart.AddMonths(-1);
        DateOnly prevMonthEnd = prevMonthStart.AddMonths(1).AddDays(-1);
        DateOnly yoyMonthStart = ShiftBackOneYear(monthStart, alignMonthEnd: false);
        DateOnly yoyMonthEnd = ShiftBackOneYear(monthEnd, alignMonthEnd: true);

        string mesAnteriorLabel = $"{prevMonthStart.ToString("MMM", esCl).TrimEnd('.')}-{prevMonthStart.Year % 100:00}";
        string mesAnioAntLabel = $"{yoyMonthStart.ToString("MMM", esCl).TrimEnd('.')}-{yoyMonthStart.Year % 100:00}";
        string plantaLabel = plantaFilter?.ToShortTitle() ?? "Todas las Plantas";

        (Dictionary<string, string> cityByRut, Dictionary<string, string> cityByName) = BuildClienteCityLookups(clientes);

        List<Pesaje> scopedPesajes = [.. allPesajes.Where(p =>
            p.Estado == EstadoPesaje.Confirmado &&
            (!plantaFilter.HasValue || p.Planta == plantaFilter.Value))];
        List<Pesaje> recepciones = [.. scopedPesajes.Where(p => p.TipoPesaje == TipoPesaje.RecepcionCarga)];

        Dictionary<(string Bloque, string ProveedorKey), (string DisplayName, string Ciudad, long Yoy, long Prev, long DayBefore, long Cut)> blockMap = [];
        Dictionary<string, (long VickyCut, long PlantaCut, long PrevMonth)> materialMap =
            AvanceMaterialOrder.ToDictionary(m => m, _ => (0L, 0L, 0L), StringComparer.OrdinalIgnoreCase);

        foreach (Pesaje p in recepciones)
        {
            bool inCut = p.FechaIngreso >= desde && p.FechaIngreso <= hasta;
            bool inDayBefore = tieneDiaAnterior && p.FechaIngreso >= desde && p.FechaIngreso <= fechaDiaAnterior;
            bool inPrevMonth = p.FechaIngreso >= prevMonthStart && p.FechaIngreso <= prevMonthEnd;
            bool inYoyMonth = p.FechaIngreso >= yoyMonthStart && p.FechaIngreso <= yoyMonthEnd;

            if (!inCut && !inPrevMonth && !inYoyMonth)
            {
                continue;
            }

            string bucket = ResolveAvanceMaterialBucket(p);
            string bloque = ResolveAvanceSupplierBlock(p, bucket);
            string displayName = NormalizeAvanceSupplierName(p.NomCliente, p.RutCliente);
            string supplierKey = BuildAvanceSupplierKey(p.RutCliente, displayName);
            string ciudad = ResolveAvanceCiudad(p, displayName, cityByRut, cityByName);

            (string Bloque, string ProveedorKey) key = (bloque, supplierKey);
            if (!blockMap.TryGetValue(key, out var entry))
            {
                entry = (displayName, ciudad, 0L, 0L, 0L, 0L);
            }
            else if (string.IsNullOrWhiteSpace(entry.Ciudad) && !string.IsNullOrWhiteSpace(ciudad))
            {
                entry.Ciudad = ciudad;
            }

            if (inYoyMonth) entry.Yoy += p.PesoNeto;
            if (inPrevMonth) entry.Prev += p.PesoNeto;
            if (inDayBefore) entry.DayBefore += p.PesoNeto;
            if (inCut) entry.Cut += p.PesoNeto;
            blockMap[key] = entry;

            var matEntry = materialMap[bucket];
            if (inCut)
            {
                matEntry.VickyCut += p.PesoNeto;
                matEntry.PlantaCut += p.PesoNeto;
            }
            if (inPrevMonth)
            {
                matEntry.PrevMonth += p.PesoNeto;
            }
            materialMap[bucket] = matEntry;
        }

        List<AvanceProveedorComparativoDto> proveedoresPorBloque = [];
        for (int bIdx = 0; bIdx < AvanceBloqueOrder.Length; bIdx++)
        {
            string bloqueName = AvanceBloqueOrder[bIdx];
            IEnumerable<(string DisplayName, string Ciudad, long Yoy, long Prev, long DayBefore, long Cut)> rows = blockMap
                .Where(kv => string.Equals(kv.Key.Bloque, bloqueName, StringComparison.OrdinalIgnoreCase))
                .Select(kv => kv.Value)
                .Where(v => excluirTotalesCero
                    ? v.Cut > 0
                    : v.Cut > 0 || v.Prev > 0 || v.Yoy > 0)
                .OrderByDescending(v => v.Cut)
                .ThenByDescending(v => v.Prev)
                .ThenBy(v => v.DisplayName, StringComparer.OrdinalIgnoreCase);

            foreach (var v in rows)
            {
                proveedoresPorBloque.Add(new AvanceProveedorComparativoDto(
                    bloqueName,
                    v.Ciudad,
                    v.DisplayName,
                    v.Yoy,
                    v.Prev,
                    v.DayBefore,
                    v.Cut,
                    v.Cut - v.DayBefore,
                    CalculatePercentDelta(v.Cut, v.Prev)));
            }
        }

        long totalYoy = proveedoresPorBloque.Sum(r => r.KilosMismoMesAnioAnt);
        long totalMesAnt = proveedoresPorBloque.Sum(r => r.KilosMesAnterior);
        long totalDiaAnt = proveedoresPorBloque.Sum(r => r.KilosDiaAnterior);
        long totalCorte = proveedoresPorBloque.Sum(r => r.KilosAcumuladoCorte);

        List<AvanceMaterialResumenDto> resumenMateriales = [];
        foreach (string mat in AvanceMaterialOrder)
        {
            var m = materialMap[mat];
            if (excluirTotalesCero && m.PlantaCut <= 0)
            {
                continue;
            }

            double share = totalCorte > 0 ? Math.Round(m.PlantaCut * 100.0 / totalCorte, 2) : 0.0;
            resumenMateriales.Add(new AvanceMaterialResumenDto(
                mat,
                m.VickyCut,
                m.PlantaCut,
                m.PrevMonth,
                share,
                CalculatePercentDelta(m.PlantaCut, m.PrevMonth)));
        }

        List<Pesaje> vickyCutPesajes = [.. recepciones.Where(p => p.FechaIngreso >= desde && p.FechaIngreso <= hasta)];
        long totalVickyKilos = vickyCutPesajes.Sum(p => (long)p.PesoNeto);
        List<AvanceProductoProveedorDetalleDto> detalleVicky = [.. vickyCutPesajes
            .GroupBy(p => new
            {
                Codigo = string.IsNullOrWhiteSpace(p.CodProducto) ? "-" : p.CodProducto.Trim(),
                Producto = string.IsNullOrWhiteSpace(p.NomProducto) ? "(SIN PRODUCTO)" : p.NomProducto.Trim(),
                Proveedor = NormalizeAvanceSupplierName(p.NomCliente, p.RutCliente)
            })
            .Select(g =>
            {
                long kilos = g.Sum(x => (long)x.PesoNeto);
                double share = totalVickyKilos > 0 ? Math.Round(kilos * 100.0 / totalVickyKilos, 2) : 0.0;
                return new AvanceProductoProveedorDetalleDto(
                    g.Key.Codigo,
                    g.Key.Producto,
                    g.Key.Proveedor,
                    "Recepción (Tipo 1)",
                    g.Count(),
                    kilos,
                    share);
            })
            .Where(d => !excluirTotalesCero || d.Kilos > 0)
            .OrderBy(d => d.Codigo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Proveedor, StringComparer.OrdinalIgnoreCase)];

        List<Pesaje> giaierCutPesajes = [.. scopedPesajes.Where(p =>
            p.FechaIngreso >= desde &&
            p.FechaIngreso <= hasta &&
            (RutChileno.Matches(p.RutCliente, "77774598") ||
             p.NomCliente.Contains("GIAIER", StringComparison.OrdinalIgnoreCase)))];

        long totalGiaierKilos = giaierCutPesajes.Sum(p => (long)p.PesoNeto);
        int totalGiaierViajes = giaierCutPesajes.Count;

        List<AvanceProductoProveedorDetalleDto> detalleGiaier = [.. giaierCutPesajes
            .GroupBy(p => new
            {
                Codigo = string.IsNullOrWhiteSpace(p.CodProducto) ? "-" : p.CodProducto.Trim(),
                Producto = string.IsNullOrWhiteSpace(p.NomProducto) ? "(SIN PRODUCTO)" : p.NomProducto.Trim(),
                TipoMovimiento = p.TipoPesaje switch
                {
                    TipoPesaje.RecepcionCarga => "1 - Recepción",
                    TipoPesaje.DespachoCarga => "2 - Despacho",
                    TipoPesaje.MovimientoInterno => "3 - Interno",
                    _ => p.TipoPesaje.ToDisplayName()
                }
            })
            .Select(g =>
            {
                long kilos = g.Sum(x => (long)x.PesoNeto);
                double share = totalGiaierKilos > 0 ? Math.Round(kilos * 100.0 / totalGiaierKilos, 2) : 0.0;
                return new AvanceProductoProveedorDetalleDto(
                    g.Key.Codigo,
                    g.Key.Producto,
                    "PROCESADORA GIAIER SPA",
                    g.Key.TipoMovimiento,
                    g.Count(),
                    kilos,
                    share);
            })
            .Where(d => !excluirTotalesCero || d.Kilos > 0)
            .OrderBy(d => d.Codigo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.TipoMovimiento, StringComparer.OrdinalIgnoreCase)];

        List<BarChartItemDto> graficoMateriales = [.. resumenMateriales
            .OrderByDescending(m => m.KilosTotalPlanta)
            .Select(m => new BarChartItemDto(m.Material, m.KilosTotalPlanta))];

        return new AvanceRecepcionScrapDto(
            desde,
            hasta,
            fechaDiaAnterior,
            plantaLabel,
            mesAnioAntLabel,
            mesAnteriorLabel,
            totalYoy,
            totalMesAnt,
            totalDiaAnt,
            totalCorte,
            totalCorte - totalDiaAnt,
            CalculatePercentDelta(totalCorte, totalMesAnt),
            totalGiaierKilos,
            totalGiaierViajes,
            proveedoresPorBloque,
            resumenMateriales,
            detalleVicky,
            detalleGiaier,
            graficoMateriales);
    }

    public static string ResolveAvanceMaterialBucket(Pesaje p)
    {
        string code = (p.CodProducto ?? string.Empty).Trim().ToUpperInvariant();
        string desc = (p.NomProducto ?? string.Empty).Trim().ToUpperInvariant();
        string cli = (p.NomCliente ?? string.Empty).Trim().ToUpperInvariant();
        string rut = p.RutCliente ?? string.Empty;

        if ((RutChileno.Matches(rut, "89201400") || cli.Contains("CORDILLERA", StringComparison.Ordinal)) &&
            (code == "5300000009" || desc.Contains("SUPERMERCADO", StringComparison.Ordinal)))
        {
            return "MIX ENV. CORDILLERA";
        }

        if (code is "5300000004" or "5300000005" or "5300000006" or "5300000007" or "5300000008" or "5310000002" ||
            desc.Contains("HDPE", StringComparison.Ordinal) ||
            desc.Contains("ALTA", StringComparison.Ordinal) ||
            desc.Contains("PLUMILLA", StringComparison.Ordinal))
        {
            return "ALTA";
        }

        if (code is "5302000004" or "5311000007" ||
            desc.Contains("STRETCH", StringComparison.Ordinal))
        {
            return "STRETCH";
        }

        if (code is "5300000009" or "5300000010" or "5301000002" or "5301001001" ||
            desc.Contains("MIX POST", StringComparison.Ordinal) ||
            desc.Contains("VIRUTA", StringComparison.Ordinal))
        {
            return "MIX POST INDUSTRIA";
        }

        if (code is "5301000007" or "5301002003" or "5301003001" or "5301003002" or "5301003003" or "5301004000" ||
            desc.Contains("RECAM", StringComparison.Ordinal) ||
            desc.Contains("TRANSPARENTE S/CONT", StringComparison.Ordinal))
        {
            return "RECAM";
        }

        return "SUPER BASULIP";
    }

    private static string ResolveAvanceSupplierBlock(Pesaje p, string materialBucket)
    {
        if (string.Equals(materialBucket, "ALTA", StringComparison.OrdinalIgnoreCase))
        {
            return "PROVEEDORES ALTA";
        }

        string code = (p.CodProducto ?? string.Empty).Trim().ToUpperInvariant();
        string cli = (p.NomCliente ?? string.Empty).Trim().ToUpperInvariant();
        if (cli.Contains("VARGAS", StringComparison.Ordinal) ||
            cli.Contains("ARIZONA", StringComparison.Ordinal) ||
            code is "0000000007" or "5301000001" or "5301000006" or "5301001002")
        {
            return "PROVEEDORES AGRÍCOLA";
        }

        if (materialBucket is "MIX POST INDUSTRIA" or "MIX ENV. CORDILLERA")
        {
            return "PROVEEDORES MIX";
        }

        if (cli.Contains("MARTINO", StringComparison.Ordinal) ||
            cli.Contains("ENVIROMENTAL", StringComparison.Ordinal) ||
            cli.Contains("ENVIRONMENTAL", StringComparison.Ordinal) ||
            cli.Contains("PACIFICO", StringComparison.Ordinal) ||
            cli.Contains("PACÍFICO", StringComparison.Ordinal) ||
            cli.Contains("RESITER", StringComparison.Ordinal))
        {
            return "PROVEEDORES PESQUERAS Y OTROS";
        }

        return "PROVEEDORES MENORES";
    }

    private static (Dictionary<string, string> ByRut, Dictionary<string, string> ByName) BuildClienteCityLookups(
        IReadOnlyList<Cliente> clientes)
    {
        Dictionary<string, string> byRut = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> byName = new(StringComparer.OrdinalIgnoreCase);
        foreach (Cliente c in clientes)
        {
            string city = (c.Ciudad ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(city) || city.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string rutKey = RutChileno.NormalizeBody(c.Rut);
            if (!string.IsNullOrEmpty(rutKey))
            {
                byRut.TryAdd(rutKey, city.ToUpperInvariant());
            }

            string nameKey = c.Nombre.Trim();
            if (!string.IsNullOrEmpty(nameKey))
            {
                byName.TryAdd(nameKey, city.ToUpperInvariant());
            }
        }

        return (byRut, byName);
    }

    private static string ResolveAvanceCiudad(
        Pesaje p,
        string displayName,
        Dictionary<string, string> cityByRut,
        Dictionary<string, string> cityByName)
    {
        if (!string.IsNullOrWhiteSpace(p.CiudadCliente) &&
            !p.CiudadCliente.Equals("N/A", StringComparison.OrdinalIgnoreCase))
        {
            return p.CiudadCliente.Trim().ToUpperInvariant();
        }

        string rutKey = RutChileno.NormalizeBody(p.RutCliente);
        if (!string.IsNullOrEmpty(rutKey) && cityByRut.TryGetValue(rutKey, out string? byRutCity))
        {
            return byRutCity;
        }

        if (cityByName.TryGetValue(displayName, out string? byNameCity))
        {
            return byNameCity;
        }

        string upper = displayName.ToUpperInvariant();
        if (upper.Contains("GIAIER", StringComparison.Ordinal)) return "LIMACHE";
        if (upper.Contains("RAHUE", StringComparison.Ordinal)) return "OSORNO";
        if (upper.Contains("DIB", StringComparison.Ordinal) || upper.Contains("TORO", StringComparison.Ordinal) || upper.Contains("ACUICULTURA", StringComparison.Ordinal)) return "VIÑA DEL MAR";
        if (upper.Contains("KNOP", StringComparison.Ordinal) || upper.Contains("M & B", StringComparison.Ordinal) || upper.Contains("M Y B", StringComparison.Ordinal)) return "QUILPUE";
        if (upper.Contains("ORTIZ", StringComparison.Ordinal)) return "CURICÓ";
        if (upper.Contains("MCA", StringComparison.Ordinal)) return "CON-CON";
        if (upper.Contains("BDC", StringComparison.Ordinal)) return "REQUINOA";
        if (upper.Contains("STARKEN", StringComparison.Ordinal) || upper.Contains("ASALGADO", StringComparison.Ordinal) || upper.Contains("CORDILLERA", StringComparison.Ordinal)) return "PLACILLA";
        if (upper.Contains("SAAVEDRA", StringComparison.Ordinal)) return "MELIPILLA";
        if (upper.Contains("FREDES", StringComparison.Ordinal) || upper.Contains("LUCAS", StringComparison.Ordinal) || upper.Contains("MARTINO", StringComparison.Ordinal) || upper.Contains("RESITER", StringComparison.Ordinal) || upper.Contains("PACIFICO", StringComparison.Ordinal) || upper.Contains("PACÍFICO", StringComparison.Ordinal) || upper.Contains("ENVIROMENTAL", StringComparison.Ordinal) || upper.Contains("GREZ", StringComparison.Ordinal)) return "SANTIAGO";
        return string.Empty;
    }

    private static string NormalizeAvanceSupplierName(string nomCliente, string rutCliente)
    {
        string trimmed = (nomCliente ?? string.Empty).Trim();
        return !string.IsNullOrWhiteSpace(trimmed)
            ? trimmed
            : string.IsNullOrWhiteSpace(rutCliente) ? "(SIN PROVEEDOR)" : rutCliente.Trim();
    }

    private static string BuildAvanceSupplierKey(string rutCliente, string displayName)
    {
        string rutKey = RutChileno.NormalizeBody(rutCliente);
        return !string.IsNullOrEmpty(rutKey) ? $"R:{rutKey}" : $"N:{displayName.ToUpperInvariant()}";
    }

    public static (Planta Planta, long Folio, TimeOnly Hora) BuildPesajeImportKey(Pesaje pesaje) =>
        (pesaje.Planta, pesaje.Folio, pesaje.Planta == Planta.Talcahuano ? pesaje.HoraIngreso : TimeOnly.MinValue);

    public static IReadOnlyList<string> DescribePesajeImportDifferences(Pesaje incoming, Pesaje existing)
    {
        CultureInfo esCl = CultureInfo.GetCultureInfo("es-CL");
        List<string> diffs = [];

        if (incoming.TipoPesaje != existing.TipoPesaje)
        {
            diffs.Add($"Tipo: {existing.TipoPesaje.ToDisplayName()} → {incoming.TipoPesaje.ToDisplayName()}");
        }

        if (incoming.PesoBruto != existing.PesoBruto)
        {
            diffs.Add(string.Create(esCl, $"Bruto: {existing.PesoBruto:N0} → {incoming.PesoBruto:N0} Kg"));
        }

        if (incoming.PesoTara != existing.PesoTara)
        {
            diffs.Add(string.Create(esCl, $"Tara: {existing.PesoTara:N0} → {incoming.PesoTara:N0} Kg"));
        }

        if (incoming.PesoNeto != existing.PesoNeto)
        {
            diffs.Add(string.Create(esCl, $"Neto: {existing.PesoNeto:N0} → {incoming.PesoNeto:N0} Kg"));
        }

        if (!string.Equals(incoming.CodProducto.Trim(), existing.CodProducto.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            diffs.Add($"Producto: {existing.CodProducto} → {incoming.CodProducto}");
        }

        string inPat = PatenteChilena.Normalize(incoming.Patente);
        string exPat = PatenteChilena.Normalize(existing.Patente);
        if (!string.Equals(inPat, exPat, StringComparison.OrdinalIgnoreCase))
        {
            diffs.Add($"Patente: {existing.Patente} → {incoming.Patente}");
        }

        string inRut = RutChileno.NormalizeBody(incoming.RutCliente);
        string exRut = RutChileno.NormalizeBody(existing.RutCliente);
        bool rutDiff = (!string.IsNullOrEmpty(inRut) || !string.IsNullOrEmpty(exRut))
            ? !string.Equals(inRut, exRut, StringComparison.OrdinalIgnoreCase)
            : !string.Equals(incoming.RutCliente.Trim(), existing.RutCliente.Trim(), StringComparison.OrdinalIgnoreCase);
        if (rutDiff)
        {
            diffs.Add($"RUT: {existing.RutCliente} → {incoming.RutCliente}");
        }

        if (!string.Equals(incoming.NomCliente.Trim(), existing.NomCliente.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            diffs.Add($"Entidad: {existing.NomCliente} → {incoming.NomCliente}");
        }

        if (incoming.FechaIngreso != existing.FechaIngreso)
        {
            diffs.Add($"Fecha: {existing.FechaIngreso:dd/MM/yyyy} → {incoming.FechaIngreso:dd/MM/yyyy}");
        }

        if (incoming.Planta != Planta.Talcahuano && incoming.HoraIngreso != existing.HoraIngreso)
        {
            diffs.Add($"Hora: {existing.HoraIngreso:HH:mm:ss} → {incoming.HoraIngreso:HH:mm:ss}");
        }

        if (!string.Equals(incoming.GuiaDespacho.Trim(), existing.GuiaDespacho.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            diffs.Add($"Guía: {existing.GuiaDespacho} → {incoming.GuiaDespacho}");
        }

        return diffs;
    }

    public static bool HasClienteImportDifference(Cliente incoming, Cliente existing)
    {
        if (!string.Equals(incoming.Nombre.Trim(), existing.Nombre.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.Equals(incoming.RazonSocial.Trim(), existing.RazonSocial.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(incoming.Ciudad) &&
            !string.Equals(incoming.Ciudad.Trim(), existing.Ciudad.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(incoming.Giro) &&
            !string.Equals(incoming.Giro.Trim(), existing.Giro.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static bool HasProductoImportDifference(Producto incoming, Producto existing)
    {
        if (!string.Equals(incoming.Descripcion.Trim(), existing.Descripcion.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(incoming.Grupo) &&
            !incoming.Grupo.Equals("GENERAL", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(incoming.Grupo.Trim(), existing.Grupo.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Calcula el conteo de tickets/pesajes activos emitidos en <paramref name="fecha"/>
    /// clasificados por Recepción, Movimiento Interno y Despacho (retorna 0 cuando no hay registros).
    /// </summary>
    public static MovimientosHoyKpiDto ComputeMovimientosHoyKpi(
        IEnumerable<Pesaje> pesajes,
        DateOnly fecha,
        Planta? planta = null)
    {
        ArgumentNullException.ThrowIfNull(pesajes);
        int recepcion = 0;
        int movInterno = 0;
        int despacho = 0;
        int pendientes = 0;
        int total = 0;

        foreach (Pesaje p in pesajes)
        {
            if (p.Estado == EstadoPesaje.Anulado || p.FechaIngreso != fecha)
            {
                continue;
            }

            if (planta.HasValue && p.Planta != planta.Value)
            {
                continue;
            }

            total++;
            if (p.Estado == EstadoPesaje.PendienteSegundaMedicion)
            {
                pendientes++;
            }

            switch (p.TipoPesaje)
            {
                case TipoPesaje.MovimientoInterno:
                    movInterno++;
                    break;
                case TipoPesaje.DespachoCarga or TipoPesaje.Salida or TipoPesaje.Carga:
                    despacho++;
                    break;
                default:
                    recepcion++;
                    break;
            }
        }

        string scopeLabel = planta.HasValue ? planta.Value.ToShortTitle() : "Todas las Plantas";
        return new MovimientosHoyKpiDto(fecha, recepcion, movInterno, despacho, pendientes, total, scopeLabel);
    }

    /// <summary>
    /// Retorna la fecha oficial de corte para el Avance de Recepción de Scrap:
    /// siempre un día calendario anterior a la fecha local de generación (respetando cambios de mes y año).
    /// </summary>
    public static DateOnly ResolveDefaultAvanceCutDate(DateOnly hoyLocal) => hoyLocal.AddDays(-1);

    /// <summary>
    /// Retorna el rango operativo predeterminado para el Avance oficial:
    /// desde el 1° del mes de la fecha de corte hasta <c>hoyLocal.AddDays(-1)</c>.
    /// </summary>
    public static (DateOnly Desde, DateOnly Hasta) ResolveDefaultAvanceRange(DateOnly hoyLocal)
    {
        DateOnly corte = ResolveDefaultAvanceCutDate(hoyLocal);
        return (new DateOnly(corte.Year, corte.Month, 1), corte);
    }

    /// <summary>
    /// Construye el nombre oficial obligatorio sin sufijos adicionales:
    /// <c>AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA</c> + extensión solicitada.
    /// </summary>
    public static string ResolveOfficialAvanceFileName(DateOnly fechaCorte, string extension = ".xlsx")
    {
        string ext = string.IsNullOrWhiteSpace(extension)
            ? ".xlsx"
            : (extension.StartsWith('.') ? extension.ToLowerInvariant() : "." + extension.ToLowerInvariant());
        return $"AVANCE DE RECEPCION DE SCRAP AL {fechaCorte:dd-MM-yyyy}{ext}";
    }

    /// <summary>
    /// Resuelve el nombre oficial de exportación para el Avance o cierre mensual,
    /// priorizando el estándar obligatorio <c>AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA</c>.
    /// </summary>
    public static string ResolveOfficialAvanceFileName(
        DateOnly desde,
        DateOnly hasta,
        string extension = ".xlsx",
        bool preferClosedMonthName = false)
    {
        if (preferClosedMonthName &&
            desde.Day == 1 &&
            hasta.Day == DateTime.DaysInMonth(hasta.Year, hasta.Month) &&
            desde.Month == hasta.Month &&
            desde.Year == hasta.Year)
        {
            CultureInfo esCl = CultureInfo.GetCultureInfo("es-CL");
            string mesMayus = hasta.ToString("MMMM", esCl).ToUpperInvariant();
            string ext = string.IsNullOrWhiteSpace(extension)
                ? ".xlsx"
                : (extension.StartsWith('.') ? extension.ToLowerInvariant() : "." + extension.ToLowerInvariant());
            return $"INFORME DE RECEPCION DE SCRAP MES DE {mesMayus} DE {hasta:yyyy}{ext}";
        }

        return ResolveOfficialAvanceFileName(hasta, extension);
    }

    /// <summary>
    /// Audita la integridad documental y matemática de los registros de pesaje sin alterar la base histórica:
    /// detecta registros posteriores al corte excluidos del avance, diferencias <c>PesoNeto != |Bruto - Tara|</c>,
    /// tickets pendientes, anulados, folios duplicados o registros incompletos.
    /// </summary>
    public static PesajeIntegrityAuditDto AuditPesajesIntegrity(
        IEnumerable<Pesaje> rawPesajes,
        DateOnly fechaDesde,
        DateOnly fechaCorte,
        Planta? plantaFilter = null,
        TipoPesaje? tipoFilter = TipoPesaje.RecepcionCarga)
    {
        ArgumentNullException.ThrowIfNull(rawPesajes);

        int totalEvaluados = 0;
        int validosConfirmados = 0;
        int postCorteExcluidos = 0;
        int pendientes = 0;
        int anulados = 0;
        int pesosInconsistentes = 0;
        int foliosDuplicados = 0;
        int incompletos = 0;

        HashSet<(Planta, long)> seenFolios = [];
        List<PesajeAuditObservationDto> observaciones = [];

        foreach (Pesaje p in rawPesajes)
        {
            if (plantaFilter.HasValue && p.Planta != plantaFilter.Value)
            {
                continue;
            }

            if (tipoFilter.HasValue && p.TipoPesaje != tipoFilter.Value)
            {
                continue;
            }

            if (p.FechaIngreso < fechaDesde)
            {
                continue;
            }

            totalEvaluados++;
            string entidad = string.IsNullOrWhiteSpace(p.NomCliente) ? p.RutCliente : p.NomCliente;
            string producto = string.IsNullOrWhiteSpace(p.NomProducto) ? p.CodProducto : p.NomProducto;

            if (p.FechaIngreso > fechaCorte)
            {
                postCorteExcluidos++;
                observaciones.Add(new PesajeAuditObservationDto(
                    p.Id,
                    p.Folio,
                    p.Planta,
                    p.FechaIngreso,
                    entidad,
                    producto,
                    p.PesoBruto,
                    p.PesoTara,
                    p.PesoNeto,
                    p.Estado,
                    $"Excluido por fecha posterior al corte ({fechaCorte:dd-MM-yyyy})"));
                continue;
            }

            if (p.Estado == EstadoPesaje.Anulado)
            {
                anulados++;
                observaciones.Add(new PesajeAuditObservationDto(
                    p.Id,
                    p.Folio,
                    p.Planta,
                    p.FechaIngreso,
                    entidad,
                    producto,
                    p.PesoBruto,
                    p.PesoTara,
                    p.PesoNeto,
                    p.Estado,
                    "Ticket anulado (excluido de totales)"));
                continue;
            }

            if (p.Estado == EstadoPesaje.PendienteSegundaMedicion)
            {
                pendientes++;
                observaciones.Add(new PesajeAuditObservationDto(
                    p.Id,
                    p.Folio,
                    p.Planta,
                    p.FechaIngreso,
                    entidad,
                    producto,
                    p.PesoBruto,
                    p.PesoTara,
                    p.PesoNeto,
                    p.Estado,
                    "En tránsito / pendiente 2da medición"));
                continue;
            }

            validosConfirmados++;
            if (!seenFolios.Add((p.Planta, p.Folio)))
            {
                foliosDuplicados++;
                observaciones.Add(new PesajeAuditObservationDto(
                    p.Id,
                    p.Folio,
                    p.Planta,
                    p.FechaIngreso,
                    entidad,
                    producto,
                    p.PesoBruto,
                    p.PesoTara,
                    p.PesoNeto,
                    p.Estado,
                    "Folio duplicado en el período"));
            }

            int expectedNeto = Math.Abs(p.PesoBruto - p.PesoTara);
            if (p.PesoNeto != expectedNeto)
            {
                pesosInconsistentes++;
                observaciones.Add(new PesajeAuditObservationDto(
                    p.Id,
                    p.Folio,
                    p.Planta,
                    p.FechaIngreso,
                    entidad,
                    producto,
                    p.PesoBruto,
                    p.PesoTara,
                    p.PesoNeto,
                    p.Estado,
                    $"Neto ({p.PesoNeto:N0}) difiere de |Bruto-Tara| ({expectedNeto:N0})"));
            }

            if (p.PesoNeto <= 0 ||
                string.IsNullOrWhiteSpace(p.CodProducto) ||
                (string.IsNullOrWhiteSpace(p.RutCliente) && string.IsNullOrWhiteSpace(p.NomCliente)))
            {
                incompletos++;
                observaciones.Add(new PesajeAuditObservationDto(
                    p.Id,
                    p.Folio,
                    p.Planta,
                    p.FechaIngreso,
                    entidad,
                    producto,
                    p.PesoBruto,
                    p.PesoTara,
                    p.PesoNeto,
                    p.Estado,
                    "Registro incompleto (cliente, producto o neto <= 0)"));
            }
        }

        observaciones = [.. observaciones
            .OrderByDescending(o => o.FechaIngreso)
            .ThenByDescending(o => o.Folio)];

        return new PesajeIntegrityAuditDto(
            fechaDesde,
            fechaCorte,
            totalEvaluados,
            validosConfirmados,
            postCorteExcluidos,
            pendientes,
            anulados,
            pesosInconsistentes,
            foliosDuplicados,
            incompletos,
            observaciones);
    }
}
