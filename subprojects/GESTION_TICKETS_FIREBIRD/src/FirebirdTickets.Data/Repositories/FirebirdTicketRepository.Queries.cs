using System.Data;
using System.Globalization;
using FirebirdSql.Data.FirebirdClient;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;

namespace FirebirdTickets.Data.Repositories;

public sealed partial class FirebirdTicketRepository
{
    public async Task<PlantCatalogBundle> LoadCatalogBundleAsync(
        FirebirdEndpointConfig endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"No fue posible conectar TCP a {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        PlantCatalogBundle bundle = endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse
            ? await LoadPwarehouseCatalogsTxAsync(conn, tx, ct).ConfigureAwait(false)
            : await LoadWmdbspcCatalogsTxAsync(conn, tx, ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return bundle;
    }

    public async Task<DailyTicketKpiSummary> GetDailyKpiSummaryAsync(
        FirebirdEndpointConfig endpoint,
        DateOnly fecha,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            return new DailyTicketKpiSummary(fecha, 0, 0, 0, 0, 0, 0);
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        DateTime d1 = fecha.ToDateTime(TimeOnly.MinValue);
        DateTime d2 = fecha.AddDays(1).ToDateTime(TimeOnly.MinValue);

        int rec = 0;
        int mov = 0;
        int desp = 0;
        int trans = 0;
        int anul = 0;

        if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            await using (FbCommand cmd = new("SELECT COALESCE(TRIM(TIPO), 'R'), COALESCE(ESTADO, 1), COUNT(*) FROM PESAJES WHERE FECHA >= @d1 AND FECHA < @d2 GROUP BY 1, 2", conn, tx))
            {
                cmd.Parameters.AddWithValue("@d1", d1);
                cmd.Parameters.AddWithValue("@d2", d2);
                await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await rd.ReadAsync(ct).ConfigureAwait(false))
                {
                    string tipoRaw = rd.IsDBNull(0) ? "R" : rd.GetString(0).Trim().ToUpperInvariant();
                    int est = rd.IsDBNull(1) ? 1 : Convert.ToInt32(rd.GetValue(1), CultureInfo.InvariantCulture);
                    int cnt = rd.IsDBNull(2) ? 0 : Convert.ToInt32(rd.GetValue(2), CultureInfo.InvariantCulture);

                    if (est == 9)
                    {
                        anul += cnt;
                        continue;
                    }

                    if (tipoRaw is "D" or "2" or "S")
                    {
                        desp += cnt;
                    }
                    else if (tipoRaw is "I" or "M" or "3" or "T")
                    {
                        mov += cnt;
                    }
                    else
                    {
                        rec += cnt;
                    }
                }
            }

            trans = checked((int)await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM PESAJES WHERE COALESCE(ESTADO, 1) = 0", ct).ConfigureAwait(false));
        }
        else
        {
            await using (FbCommand cmd = new("SELECT COALESCE(TPESAJE, 1), COALESCE(ANULADO, '0'), COUNT(*) FROM DBPESAJES WHERE FECHAING >= @d1 AND FECHAING < @d2 GROUP BY 1, 2", conn, tx))
            {
                cmd.Parameters.AddWithValue("@d1", d1);
                cmd.Parameters.AddWithValue("@d2", d2);
                await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await rd.ReadAsync(ct).ConfigureAwait(false))
                {
                    int tp = rd.IsDBNull(0) ? 1 : Convert.ToInt32(rd.GetValue(0), CultureInfo.InvariantCulture);
                    string an = rd.IsDBNull(1) ? "0" : rd.GetString(1).Trim();
                    int cnt = rd.IsDBNull(2) ? 0 : Convert.ToInt32(rd.GetValue(2), CultureInfo.InvariantCulture);

                    if (an == "1" || tp == 4)
                    {
                        anul += cnt;
                        continue;
                    }

                    if (tp == 2) desp += cnt;
                    else if (tp == 3) mov += cnt;
                    else rec += cnt;
                }
            }

            await using (FbCommand cmdT = new("SELECT COALESCE(TPESAJE, 1), COUNT(*) FROM DBTRANSITO WHERE FECHAING >= @d1 AND FECHAING < @d2 GROUP BY 1", conn, tx))
            {
                cmdT.Parameters.AddWithValue("@d1", d1);
                cmdT.Parameters.AddWithValue("@d2", d2);
                await using FbDataReader rdT = await cmdT.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await rdT.ReadAsync(ct).ConfigureAwait(false))
                {
                    int tp = rdT.IsDBNull(0) ? 1 : Convert.ToInt32(rdT.GetValue(0), CultureInfo.InvariantCulture);
                    int cnt = rdT.IsDBNull(1) ? 0 : Convert.ToInt32(rdT.GetValue(1), CultureInfo.InvariantCulture);
                    if (tp == 2) desp += cnt;
                    else if (tp == 3) mov += cnt;
                    else rec += cnt;
                }
            }

            trans = checked((int)await ExecuteLongScalarAsync(conn, tx, "SELECT COUNT(*) FROM DBTRANSITO", ct).ConfigureAwait(false));
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return new DailyTicketKpiSummary(fecha, rec, mov, desp, trans, anul, rec + mov + desp);
    }

    public async Task<IReadOnlyList<CatalogClienteItem>> GetClientesAsync(
        FirebirdEndpointConfig endpoint,
        string? search = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin conexión TCP con Firebird en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        List<CatalogClienteItem> list = endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse
            ? await LoadPwarehouseClientesTxAsync(conn, tx, ct).ConfigureAwait(false)
            : await LoadWmdbspcClientesTxAsync(conn, tx, ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(search))
        {
            return list;
        }

        string q = search.Trim();
        return [.. list.Where(c =>
            c.RutSinDv.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            c.RutCompleto.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            c.Nombre.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            c.Giro.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            c.Ciudad.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            c.Comuna.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            c.Direccion.Contains(q, StringComparison.OrdinalIgnoreCase))];
    }

    public async Task<IReadOnlyList<TicketPesajeRecord>> SearchTicketsAsync(
        FirebirdEndpointConfig endpoint,
        TicketFilterCriteria filter,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(filter);

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin conexión TCP con Firebird en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        BasculaHeaderInfo bascula = await ReadBasculaHeaderTxAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);

        IReadOnlyList<TicketPesajeRecord> list = endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse
            ? await SearchPwarehouseTicketsTxAsync(conn, tx, endpoint.Plant, bascula, filter, ct).ConfigureAwait(false)
            : await SearchWmdbspcTicketsTxAsync(conn, tx, endpoint.Plant, bascula, filter, ct).ConfigureAwait(false);

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return list;
    }

    public async Task<TicketPesajeRecord?> GetTicketByFolioAsync(
        FirebirdEndpointConfig endpoint,
        long folio,
        TicketStorageLocation? preferredLocation = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (folio <= 0)
        {
            return null;
        }

        bool tcpOk = await ProbeTcpAsync(endpoint.ServidorIp, endpoint.Puerto, 2500, ct).ConfigureAwait(false);
        if (!tcpOk)
        {
            throw new InvalidOperationException($"Sin conexión TCP con Firebird en {endpoint.ServidorIp}:{endpoint.Puerto}.");
        }

        await using FbConnection conn = new(BuildConnectionString(endpoint));
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using FbTransaction tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);

        BasculaHeaderInfo bascula = await ReadBasculaHeaderTxAsync(conn, tx, endpoint.SchemaKind, ct).ConfigureAwait(false);
        TicketPesajeRecord? found = null;

        if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            found = await GetPwarehouseTicketByIdTxAsync(conn, tx, endpoint.Plant, bascula, folio, ct).ConfigureAwait(false);
        }
        else
        {
            if (preferredLocation == TicketStorageLocation.DbTransito)
            {
                found = await GetWmdbspcTransitoByFolioTxAsync(conn, tx, endpoint.Plant, bascula, folio, ct).ConfigureAwait(false)
                        ?? await GetWmdbspcPesajeByFolioTxAsync(conn, tx, endpoint.Plant, bascula, folio, ct).ConfigureAwait(false);
            }
            else
            {
                found = await GetWmdbspcPesajeByFolioTxAsync(conn, tx, endpoint.Plant, bascula, folio, ct).ConfigureAwait(false)
                        ?? await GetWmdbspcTransitoByFolioTxAsync(conn, tx, endpoint.Plant, bascula, folio, ct).ConfigureAwait(false);
            }
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return found;
    }

    private static async Task<BasculaHeaderInfo> ReadBasculaHeaderTxAsync(
        FbConnection conn,
        FbTransaction tx,
        FirebirdSchemaKind schemaKind,
        CancellationToken ct)
    {
        if (schemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            return new BasculaHeaderInfo(CorporateConstants.CompanyName, "PLANTA TALCAHUANO", CorporateConstants.CompanyRut, "Báscula Talcahuano");
        }

        await using FbCommand cmd = new("SELECT FIRST 1 COALESCE(TRIM(NOMBRE), 'CAMBIASO HNOS S.A.C'), COALESCE(TRIM(DIRECCION), COALESCE(TRIM(DESCRIP), '')), COALESCE(TRIM(DESCRIP), 'Báscula Principal') FROM DBBASCULAS ORDER BY BASCULA", conn, tx);
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await rd.ReadAsync(ct).ConfigureAwait(false))
        {
            string dir = rd.IsDBNull(1) ? string.Empty : rd.GetString(1).Trim();
            string nom = rd.IsDBNull(2) ? "Báscula" : rd.GetString(2).Trim();
            return new BasculaHeaderInfo(CorporateConstants.CompanyName, dir, CorporateConstants.CompanyRut, nom);
        }

        return new BasculaHeaderInfo(CorporateConstants.CompanyName, string.Empty, CorporateConstants.CompanyRut, "Báscula Principal");
    }

    private static async Task<List<CatalogClienteItem>> LoadWmdbspcClientesTxAsync(
        FbConnection conn,
        FbTransaction tx,
        CancellationToken ct)
    {
        List<CatalogClienteItem> clientes = [];
        const string sqlCli = """
            SELECT TRIM(c.RUT), COALESCE(TRIM(c.DIGITO), ''), COALESCE(TRIM(c.NOMBRE), ''),
                   COALESCE(TRIM(c.DIRECCION), ''), COALESCE(TRIM(c.CIUDAD), ''),
                   COALESCE(TRIM(c.GIRO), ''), COALESCE(TRIM(c.COMUNA), ''),
                   COALESCE(TRIM(c.TELEFONO), ''), COALESCE(TRIM(c.FAX), ''), COALESCE(TRIM(c.CASILLA), ''),
                   COALESCE(c.USUAING, 0), COALESCE(c.USUAMOD, 0),
                   COALESCE(TRIM(ui.NOMBRE), ''), COALESCE(TRIM(um.NOMBRE), '')
            FROM DBCLIENTES c
            LEFT JOIN DBUSUARIOS ui ON ui.USUARIO = c.USUAING
            LEFT JOIN DBUSUARIOS um ON um.USUARIO = c.USUAMOD
            ORDER BY c.NOMBRE, c.RUT
            """;
        await using FbCommand c = new(sqlCli, conn, tx);
        await using FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            string rut = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
            if (string.IsNullOrEmpty(rut)) continue;
            string dig = r.IsDBNull(1) ? string.Empty : r.GetString(1).Trim();
            string nom = r.IsDBNull(2) ? rut : r.GetString(2).Trim();
            string fullRut = string.IsNullOrEmpty(dig) ? rut : $"{rut}-{dig}";
            short uIng = r.IsDBNull(10) ? (short)0 : Convert.ToInt16(r.GetValue(10), CultureInfo.InvariantCulture);
            short uMod = r.IsDBNull(11) ? (short)0 : Convert.ToInt16(r.GetValue(11), CultureInfo.InvariantCulture);
            clientes.Add(new CatalogClienteItem(
                rut,
                dig,
                fullRut,
                nom,
                r.IsDBNull(3) ? string.Empty : r.GetString(3).Trim(),
                r.IsDBNull(4) ? string.Empty : r.GetString(4).Trim(),
                r.IsDBNull(5) ? string.Empty : r.GetString(5).Trim(),
                r.IsDBNull(6) ? string.Empty : r.GetString(6).Trim(),
                r.IsDBNull(7) ? string.Empty : r.GetString(7).Trim(),
                r.IsDBNull(8) ? string.Empty : r.GetString(8).Trim(),
                r.IsDBNull(9) ? string.Empty : r.GetString(9).Trim(),
                uIng,
                uMod,
                r.IsDBNull(12) ? string.Empty : r.GetString(12).Trim(),
                r.IsDBNull(13) ? string.Empty : r.GetString(13).Trim()));
        }

        return clientes;
    }

    private static async Task<List<CatalogClienteItem>> LoadPwarehouseClientesTxAsync(
        FbConnection conn,
        FbTransaction tx,
        CancellationToken ct)
    {
        List<CatalogClienteItem> clientes = [];
        await using FbCommand c = new("SELECT TRIM(RUT), COALESCE(TRIM(NOMBRE), '') FROM CLI_PROV ORDER BY NOMBRE, RUT", conn, tx);
        await using FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            string rut = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
            if (string.IsNullOrEmpty(rut)) continue;
            string body = ChileanIdentifiers.ExtractRutBody(rut);
            string dv = ChileanIdentifiers.ComputeRutDv(body);
            clientes.Add(new CatalogClienteItem(body, dv, rut, r.IsDBNull(1) ? rut : r.GetString(1).Trim(), string.Empty, "Talcahuano"));
        }

        return clientes;
    }

    private static async Task<PlantCatalogBundle> LoadWmdbspcCatalogsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        CancellationToken ct)
    {
        BasculaHeaderInfo bascula = await ReadBasculaHeaderTxAsync(conn, tx, FirebirdSchemaKind.Wmdbspc, ct).ConfigureAwait(false);

        List<CatalogClienteItem> clientes = await LoadWmdbspcClientesTxAsync(conn, tx, ct).ConfigureAwait(false);

        List<CatalogProductoItem> productos = [];
        await using (FbCommand c = new("SELECT TRIM(PRODUCTO), COALESCE(TRIM(DESCRIP), '') FROM DBPRODUCTOS ORDER BY DESCRIP, PRODUCTO", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    productos.Add(new CatalogProductoItem(cod, r.IsDBNull(1) ? cod : r.GetString(1).Trim(), "KG"));
                }
            }
        }

        List<CatalogTransportistaItem> transps = [];
        await using (FbCommand c = new("SELECT TRIM(TRANSP), COALESCE(TRIM(NOMBRE), '') FROM DBTRANSP ORDER BY NOMBRE, TRANSP", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    transps.Add(new CatalogTransportistaItem(cod, r.IsDBNull(1) ? cod : r.GetString(1).Trim()));
                }
            }
        }

        List<CatalogChoferItem> choferes = [];
        await using (FbCommand c = new("SELECT TRIM(CHOFER), COALESCE(TRIM(DIGITO), ''), COALESCE(TRIM(NOMBRE), '') FROM DBCHOFERES ORDER BY NOMBRE, CHOFER", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    choferes.Add(new CatalogChoferItem(cod, r.IsDBNull(1) ? string.Empty : r.GetString(1).Trim(), r.IsDBNull(2) ? cod : r.GetString(2).Trim()));
                }
            }
        }

        List<CatalogCamionItem> camiones = [];
        await using (FbCommand c = new("SELECT TRIM(PATENTE), COALESCE(TRIM(ACOPLADO), ''), COALESCE(TRIM(TRANSP), ''), COALESCE(TRIM(CHOFER), ''), COALESCE(TARA, 0) FROM DBCAMIONES ORDER BY PATENTE", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string pat = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(pat))
                {
                    camiones.Add(new CatalogCamionItem(
                        pat,
                        r.IsDBNull(1) ? string.Empty : r.GetString(1).Trim(),
                        r.IsDBNull(2) ? string.Empty : r.GetString(2).Trim(),
                        r.IsDBNull(3) ? string.Empty : r.GetString(3).Trim(),
                        r.IsDBNull(4) ? 0 : Convert.ToInt32(r.GetValue(4), CultureInfo.InvariantCulture)));
                }
            }
        }

        List<CatalogLugarItem> origenes = [];
        await using (FbCommand c = new("SELECT TRIM(ORIGEN), COALESCE(TRIM(DESCRIP), '') FROM DBORIGEN ORDER BY DESCRIP, ORIGEN", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    origenes.Add(new CatalogLugarItem(cod, r.IsDBNull(1) ? cod : r.GetString(1).Trim()));
                }
            }
        }

        List<CatalogLugarItem> destinos = [];
        await using (FbCommand c = new("SELECT TRIM(DESTINO), COALESCE(TRIM(DESCRIP), '') FROM DBDESTINOS ORDER BY DESCRIP, DESTINO", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    destinos.Add(new CatalogLugarItem(cod, r.IsDBNull(1) ? cod : r.GetString(1).Trim()));
                }
            }
        }

        List<CatalogTipoPesajeItem> tipos = [];
        await using (FbCommand c = new("SELECT TPESAJE, COALESCE(TRIM(DESCRIP), '') FROM DBTPESAJE ORDER BY TPESAJE", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                int cod = r.IsDBNull(0) ? 1 : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
                string desc = r.IsDBNull(1) ? $"Tipo {cod}" : r.GetString(1).Trim();
                tipos.Add(new CatalogTipoPesajeItem(cod, desc));
            }
        }

        if (tipos.Count == 0)
        {
            tipos = [new(1, "Recepción de carga"), new(2, "Despacho de Carga"), new(3, "Movimiento Interno")];
        }

        List<CatalogUsuarioItem> usuarios = [];
        await using (FbCommand c = new("SELECT USUARIO, COALESCE(TRIM(NOMBRE), ''), COALESCE(TRIM(CARGO), '') FROM DBUSUARIOS WHERE COALESCE(ACTIVO, '1') = '1' ORDER BY USUARIO", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                short id = r.IsDBNull(0) ? (short)0 : Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture);
                string nom = r.IsDBNull(1) ? $"Usuario {id}" : r.GetString(1).Trim();
                string cargo = r.IsDBNull(2) ? string.Empty : r.GetString(2).Trim();
                usuarios.Add(new CatalogUsuarioItem(id, id.ToString(CultureInfo.InvariantCulture), nom, cargo));
            }
        }

        return new PlantCatalogBundle
        {
            BasculaHeader = bascula,
            Clientes = clientes,
            Productos = productos,
            Transportistas = transps,
            Choferes = choferes,
            Camiones = camiones,
            Origenes = origenes,
            Destinos = destinos,
            TiposPesaje = tipos,
            Usuarios = usuarios
        };
    }

    private static async Task<PlantCatalogBundle> LoadPwarehouseCatalogsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        CancellationToken ct)
    {
        BasculaHeaderInfo bascula = await ReadBasculaHeaderTxAsync(conn, tx, FirebirdSchemaKind.Pwarehouse, ct).ConfigureAwait(false);

        List<CatalogClienteItem> clientes = await LoadPwarehouseClientesTxAsync(conn, tx, ct).ConfigureAwait(false);

        List<CatalogProductoItem> productos = [];
        await using (FbCommand c = new("SELECT TRIM(CDGPRODUCTO), COALESCE(TRIM(PRODUCTO), ''), COALESCE(TRIM(UNIDAD), 'kg') FROM PRODUCTOS ORDER BY PRODUCTO, CDGPRODUCTO", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    productos.Add(new CatalogProductoItem(cod, r.IsDBNull(1) ? cod : r.GetString(1).Trim(), r.IsDBNull(2) ? "KG" : r.GetString(2).Trim().ToUpperInvariant()));
                }
            }
        }

        List<CatalogCamionItem> camiones = [];
        await using (FbCommand c = new("SELECT DISTINCT TRIM(PATENTE) FROM PESAJES WHERE COALESCE(TRIM(PATENTE), '') <> '' ORDER BY 1", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string pat = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(pat))
                {
                    camiones.Add(new CatalogCamionItem(pat, string.Empty, string.Empty, string.Empty, 0));
                }
            }
        }

        List<CatalogUsuarioItem> usuarios = [];
        await using (FbCommand c = new("SELECT TRIM(CODIGOUSR), COALESCE(TRIM(NOMBREUSR), '') FROM USUARIOS ORDER BY CODIGOUSR", conn, tx))
        await using (FbDataReader r = await c.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                string cod = r.IsDBNull(0) ? string.Empty : r.GetString(0).Trim();
                if (!string.IsNullOrEmpty(cod))
                {
                    usuarios.Add(new CatalogUsuarioItem(0, cod, r.IsDBNull(1) ? cod : r.GetString(1).Trim(), "Operador THNO"));
                }
            }
        }

        return new PlantCatalogBundle
        {
            BasculaHeader = bascula,
            Clientes = clientes,
            Productos = productos,
            Camiones = camiones,
            Origenes = [new CatalogLugarItem("THNO", "TALCAHUANO")],
            Destinos = [new CatalogLugarItem("PLANTA", "PLANTA TALCAHUANO")],
            TiposPesaje = [new(1, "Recepción (R)"), new(2, "Despacho (D)")],
            Usuarios = usuarios
        };
    }

    private static async Task<IReadOnlyList<TicketPesajeRecord>> SearchWmdbspcTicketsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        PlantKind plant,
        BasculaHeaderInfo bascula,
        TicketFilterCriteria filter,
        CancellationToken ct)
    {
        int limit = Math.Clamp(filter.MaxRows, 10, 2000);
        string searchTrim = (filter.SearchText ?? string.Empty).Trim();
        long exactFolio = long.TryParse(searchTrim.TrimStart('0'), NumberStyles.Integer, CultureInfo.InvariantCulture, out long pf) && searchTrim.All(char.IsDigit)
            ? pf
            : -1;
        string likePattern = $"%{searchTrim.ToUpperInvariant()}%";
        List<TicketPesajeRecord> results = [];

        if (filter.Status is TicketStatusFilter.All or TicketStatusFilter.InTransit)
        {
            List<string> trConds = [];
            if (exactFolio > 0)
            {
                trConds.Add("t.FLPESAJE = @exactFolio");
            }
            else if (!string.IsNullOrEmpty(searchTrim))
            {
                trConds.Add("(UPPER(COALESCE(t.PATENTE,'')) LIKE @like OR UPPER(COALESCE(cl.NOMBRE,'')) LIKE @like OR UPPER(COALESCE(t.CLIENTE,'')) LIKE @like OR UPPER(COALESCE(pr.DESCRIP,'')) LIKE @like OR UPPER(COALESCE(t.PRODUCTO,'')) LIKE @like OR UPPER(COALESCE(t.GDESPACHO,'')) LIKE @like OR UPPER(COALESCE(t.OBSERVA1,'')) LIKE @like OR CAST(t.FLPESAJE AS VARCHAR(12)) LIKE @like)");
            }

            if (filter.UseDateRange)
            {
                trConds.Add("t.FECHAING >= @desde AND t.FECHAING < @hastaExcl");
            }

            string trWhere = trConds.Count > 0 ? "WHERE " + string.Join(" AND ", trConds) : string.Empty;
            string sqlTr = $"""
                SELECT FIRST {limit}
                       t.FLPESAJE, COALESCE(t.TPESAJE, 1), COALESCE(TRIM(tp.DESCRIP), ''),
                       COALESCE(TRIM(t.PATENTE), ''), COALESCE(TRIM(t.ACOPLADO), ''),
                       COALESCE(TRIM(t.CLIENTE), ''), COALESCE(TRIM(cl.DIGITO), ''), COALESCE(TRIM(cl.NOMBRE), ''), COALESCE(TRIM(cl.DIRECCION), ''), COALESCE(TRIM(cl.CIUDAD), ''),
                       COALESCE(TRIM(t.PRODUCTO), ''), COALESCE(TRIM(pr.DESCRIP), ''),
                       COALESCE(TRIM(t.TRANSP), ''), COALESCE(TRIM(tr.NOMBRE), ''),
                       COALESCE(TRIM(t.CHOFER), ''), COALESCE(TRIM(ch.NOMBRE), ''),
                       COALESCE(TRIM(t.ORIGEN), ''), COALESCE(TRIM(o.DESCRIP), ''),
                       COALESCE(TRIM(t.DESTINO), ''), COALESCE(TRIM(d.DESCRIP), ''),
                       COALESCE(TRIM(t.GDESPACHO), ''), COALESCE(t.NETOINF, 0),
                       COALESCE(t.BRUTO, 0), COALESCE(t.TARA, 0), 0,
                       t.FECHAING, t.HORAING, t.FECHAING, t.HORAING, NULL, '',
                       COALESCE(t.USUAING, 0), COALESCE(TRIM(ui.NOMBRE), ''),
                       COALESCE(t.USUAING, 0), COALESCE(TRIM(ui.NOMBRE), ''),
                       0, 0,
                       COALESCE(TRIM(t.OBSERVA1), ''), '', '0'
                FROM DBTRANSITO t
                LEFT JOIN DBTPESAJE tp ON tp.TPESAJE = t.TPESAJE
                LEFT JOIN DBCLIENTES cl ON TRIM(cl.RUT) = TRIM(t.CLIENTE)
                LEFT JOIN DBPRODUCTOS pr ON TRIM(pr.PRODUCTO) = TRIM(t.PRODUCTO)
                LEFT JOIN DBTRANSP tr ON TRIM(tr.TRANSP) = TRIM(t.TRANSP)
                LEFT JOIN DBCHOFERES ch ON TRIM(ch.CHOFER) = TRIM(t.CHOFER)
                LEFT JOIN DBORIGEN o ON TRIM(o.ORIGEN) = TRIM(t.ORIGEN)
                LEFT JOIN DBDESTINOS d ON TRIM(d.DESTINO) = TRIM(t.DESTINO)
                LEFT JOIN DBUSUARIOS ui ON ui.USUARIO = t.USUAING
                {trWhere}
                ORDER BY t.FLPESAJE DESC
                """;

            await using FbCommand cmdT = new(sqlTr, conn, tx);
            AddFilterParams(cmdT, exactFolio, likePattern, filter);
            await using FbDataReader rt = await cmdT.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await rt.ReadAsync(ct).ConfigureAwait(false))
            {
                results.Add(ReadWmdbspcRow(rt, plant, bascula, TicketStorageLocation.DbTransito));
            }
        }

        if (filter.Status is TicketStatusFilter.All or TicketStatusFilter.Completed or TicketStatusFilter.Annulled)
        {
            List<string> pConds = [];
            if (filter.Status == TicketStatusFilter.Completed)
            {
                pConds.Add("COALESCE(p.ANULADO, '0') <> '1'");
            }
            else if (filter.Status == TicketStatusFilter.Annulled)
            {
                pConds.Add("COALESCE(p.ANULADO, '0') = '1'");
            }

            if (exactFolio > 0)
            {
                pConds.Add("p.FLPESAJE = @exactFolio");
            }
            else if (!string.IsNullOrEmpty(searchTrim))
            {
                pConds.Add("(UPPER(COALESCE(p.PATENTE,'')) LIKE @like OR UPPER(COALESCE(cl.NOMBRE,'')) LIKE @like OR UPPER(COALESCE(p.CLIENTE,'')) LIKE @like OR UPPER(COALESCE(pr.DESCRIP,'')) LIKE @like OR UPPER(COALESCE(p.PRODUCTO,'')) LIKE @like OR UPPER(COALESCE(p.GDESPACHO,'')) LIKE @like OR UPPER(COALESCE(p.OBSERVA1,'')) LIKE @like OR UPPER(COALESCE(p.OBSERVA2,'')) LIKE @like OR CAST(p.FLPESAJE AS VARCHAR(12)) LIKE @like)");
            }

            if (filter.UseDateRange)
            {
                pConds.Add("p.FECHAING >= @desde AND p.FECHAING < @hastaExcl");
            }

            string pWhere = pConds.Count > 0 ? "WHERE " + string.Join(" AND ", pConds) : string.Empty;
            string sqlP = $"""
                SELECT FIRST {limit}
                       p.FLPESAJE, COALESCE(p.TPESAJE, 1), COALESCE(TRIM(tp.DESCRIP), ''),
                       COALESCE(TRIM(p.PATENTE), ''), COALESCE(TRIM(p.ACOPLADO), ''),
                       COALESCE(TRIM(p.CLIENTE), ''), COALESCE(TRIM(cl.DIGITO), ''), COALESCE(TRIM(cl.NOMBRE), ''), COALESCE(TRIM(cl.DIRECCION), ''), COALESCE(TRIM(cl.CIUDAD), ''),
                       COALESCE(TRIM(p.PRODUCTO), ''), COALESCE(TRIM(pr.DESCRIP), ''),
                       COALESCE(TRIM(p.TRANSP), ''), COALESCE(TRIM(tr.NOMBRE), ''),
                       COALESCE(TRIM(p.CHOFER), ''), COALESCE(TRIM(ch.NOMBRE), ''),
                       COALESCE(TRIM(p.ORIGEN), ''), COALESCE(TRIM(o.DESCRIP), ''),
                       COALESCE(TRIM(p.DESTINO), ''), COALESCE(TRIM(d.DESCRIP), ''),
                       COALESCE(TRIM(p.GDESPACHO), ''), COALESCE(p.NETOINF, 0),
                       COALESCE(p.BRUTO, 0), COALESCE(p.TARA, 0), COALESCE(p.NETO, 0),
                       p.FECHAING, p.HORAING, p.FECHASAL, p.HORASAL, p.FECHAMOD, COALESCE(TRIM(p.HORAMOD), ''),
                       COALESCE(p.USUAING, 0), COALESCE(TRIM(ui.NOMBRE), ''),
                       COALESCE(p.USUASAL, 0), COALESCE(TRIM(us.NOMBRE), ''),
                       COALESCE(p.USUAMOD, 0), COALESCE(p.USUADEL, 0),
                       COALESCE(TRIM(p.OBSERVA1), ''), COALESCE(TRIM(p.OBSERVA2), ''), COALESCE(TRIM(p.ANULADO), '0')
                FROM DBPESAJES p
                LEFT JOIN DBTPESAJE tp ON tp.TPESAJE = p.TPESAJE
                LEFT JOIN DBCLIENTES cl ON TRIM(cl.RUT) = TRIM(p.CLIENTE)
                LEFT JOIN DBPRODUCTOS pr ON TRIM(pr.PRODUCTO) = TRIM(p.PRODUCTO)
                LEFT JOIN DBTRANSP tr ON TRIM(tr.TRANSP) = TRIM(p.TRANSP)
                LEFT JOIN DBCHOFERES ch ON TRIM(ch.CHOFER) = TRIM(p.CHOFER)
                LEFT JOIN DBORIGEN o ON TRIM(o.ORIGEN) = TRIM(p.ORIGEN)
                LEFT JOIN DBDESTINOS d ON TRIM(d.DESTINO) = TRIM(p.DESTINO)
                LEFT JOIN DBUSUARIOS ui ON ui.USUARIO = p.USUAING
                LEFT JOIN DBUSUARIOS us ON us.USUARIO = p.USUASAL
                {pWhere}
                ORDER BY p.FLPESAJE DESC
                """;

            await using FbCommand cmdP = new(sqlP, conn, tx);
            AddFilterParams(cmdP, exactFolio, likePattern, filter);
            await using FbDataReader rp = await cmdP.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await rp.ReadAsync(ct).ConfigureAwait(false))
            {
                results.Add(ReadWmdbspcRow(rp, plant, bascula, TicketStorageLocation.DbPesajes));
            }
        }

        return [.. results.OrderByDescending(x => x.StorageLocation == TicketStorageLocation.DbTransito).ThenByDescending(x => x.Folio).Take(limit)];
    }

    private static async Task<TicketPesajeRecord?> GetWmdbspcPesajeByFolioTxAsync(
        FbConnection conn,
        FbTransaction tx,
        PlantKind plant,
        BasculaHeaderInfo bascula,
        long folio,
        CancellationToken ct)
    {
        const string sql = """
            SELECT FIRST 1
                   p.FLPESAJE, COALESCE(p.TPESAJE, 1), COALESCE(TRIM(tp.DESCRIP), ''),
                   COALESCE(TRIM(p.PATENTE), ''), COALESCE(TRIM(p.ACOPLADO), ''),
                   COALESCE(TRIM(p.CLIENTE), ''), COALESCE(TRIM(cl.DIGITO), ''), COALESCE(TRIM(cl.NOMBRE), ''), COALESCE(TRIM(cl.DIRECCION), ''), COALESCE(TRIM(cl.CIUDAD), ''),
                   COALESCE(TRIM(p.PRODUCTO), ''), COALESCE(TRIM(pr.DESCRIP), ''),
                   COALESCE(TRIM(p.TRANSP), ''), COALESCE(TRIM(tr.NOMBRE), ''),
                   COALESCE(TRIM(p.CHOFER), ''), COALESCE(TRIM(ch.NOMBRE), ''),
                   COALESCE(TRIM(p.ORIGEN), ''), COALESCE(TRIM(o.DESCRIP), ''),
                   COALESCE(TRIM(p.DESTINO), ''), COALESCE(TRIM(d.DESCRIP), ''),
                   COALESCE(TRIM(p.GDESPACHO), ''), COALESCE(p.NETOINF, 0),
                   COALESCE(p.BRUTO, 0), COALESCE(p.TARA, 0), COALESCE(p.NETO, 0),
                   p.FECHAING, p.HORAING, p.FECHASAL, p.HORASAL, p.FECHAMOD, COALESCE(TRIM(p.HORAMOD), ''),
                   COALESCE(p.USUAING, 0), COALESCE(TRIM(ui.NOMBRE), ''),
                   COALESCE(p.USUASAL, 0), COALESCE(TRIM(us.NOMBRE), ''),
                   COALESCE(p.USUAMOD, 0), COALESCE(p.USUADEL, 0),
                   COALESCE(TRIM(p.OBSERVA1), ''), COALESCE(TRIM(p.OBSERVA2), ''), COALESCE(TRIM(p.ANULADO), '0')
            FROM DBPESAJES p
            LEFT JOIN DBTPESAJE tp ON tp.TPESAJE = p.TPESAJE
            LEFT JOIN DBCLIENTES cl ON TRIM(cl.RUT) = TRIM(p.CLIENTE)
            LEFT JOIN DBPRODUCTOS pr ON TRIM(pr.PRODUCTO) = TRIM(p.PRODUCTO)
            LEFT JOIN DBTRANSP tr ON TRIM(tr.TRANSP) = TRIM(p.TRANSP)
            LEFT JOIN DBCHOFERES ch ON TRIM(ch.CHOFER) = TRIM(p.CHOFER)
            LEFT JOIN DBORIGEN o ON TRIM(o.ORIGEN) = TRIM(p.ORIGEN)
            LEFT JOIN DBDESTINOS d ON TRIM(d.DESTINO) = TRIM(p.DESTINO)
            LEFT JOIN DBUSUARIOS ui ON ui.USUARIO = p.USUAING
            LEFT JOIN DBUSUARIOS us ON us.USUARIO = p.USUASAL
            WHERE p.FLPESAJE = @fl
            """;

        await using FbCommand cmd = new(sql, conn, tx);
        cmd.Parameters.AddWithValue("@fl", checked((int)folio));
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await rd.ReadAsync(ct).ConfigureAwait(false)
            ? ReadWmdbspcRow(rd, plant, bascula, TicketStorageLocation.DbPesajes)
            : null;
    }

    private static async Task<TicketPesajeRecord?> GetWmdbspcTransitoByFolioTxAsync(
        FbConnection conn,
        FbTransaction tx,
        PlantKind plant,
        BasculaHeaderInfo bascula,
        long folio,
        CancellationToken ct)
    {
        const string sql = """
            SELECT FIRST 1
                   t.FLPESAJE, COALESCE(t.TPESAJE, 1), COALESCE(TRIM(tp.DESCRIP), ''),
                   COALESCE(TRIM(t.PATENTE), ''), COALESCE(TRIM(t.ACOPLADO), ''),
                   COALESCE(TRIM(t.CLIENTE), ''), COALESCE(TRIM(cl.DIGITO), ''), COALESCE(TRIM(cl.NOMBRE), ''), COALESCE(TRIM(cl.DIRECCION), ''), COALESCE(TRIM(cl.CIUDAD), ''),
                   COALESCE(TRIM(t.PRODUCTO), ''), COALESCE(TRIM(pr.DESCRIP), ''),
                   COALESCE(TRIM(t.TRANSP), ''), COALESCE(TRIM(tr.NOMBRE), ''),
                   COALESCE(TRIM(t.CHOFER), ''), COALESCE(TRIM(ch.NOMBRE), ''),
                   COALESCE(TRIM(t.ORIGEN), ''), COALESCE(TRIM(o.DESCRIP), ''),
                   COALESCE(TRIM(t.DESTINO), ''), COALESCE(TRIM(d.DESCRIP), ''),
                   COALESCE(TRIM(t.GDESPACHO), ''), COALESCE(t.NETOINF, 0),
                   COALESCE(t.BRUTO, 0), COALESCE(t.TARA, 0), 0,
                   t.FECHAING, t.HORAING, t.FECHAING, t.HORAING, NULL, '',
                   COALESCE(t.USUAING, 0), COALESCE(TRIM(ui.NOMBRE), ''),
                   COALESCE(t.USUAING, 0), COALESCE(TRIM(ui.NOMBRE), ''),
                   0, 0,
                   COALESCE(TRIM(t.OBSERVA1), ''), '', '0'
            FROM DBTRANSITO t
            LEFT JOIN DBTPESAJE tp ON tp.TPESAJE = t.TPESAJE
            LEFT JOIN DBCLIENTES cl ON TRIM(cl.RUT) = TRIM(t.CLIENTE)
            LEFT JOIN DBPRODUCTOS pr ON TRIM(pr.PRODUCTO) = TRIM(t.PRODUCTO)
            LEFT JOIN DBTRANSP tr ON TRIM(tr.TRANSP) = TRIM(t.TRANSP)
            LEFT JOIN DBCHOFERES ch ON TRIM(ch.CHOFER) = TRIM(t.CHOFER)
            LEFT JOIN DBORIGEN o ON TRIM(o.ORIGEN) = TRIM(t.ORIGEN)
            LEFT JOIN DBDESTINOS d ON TRIM(d.DESTINO) = TRIM(t.DESTINO)
            LEFT JOIN DBUSUARIOS ui ON ui.USUARIO = t.USUAING
            WHERE t.FLPESAJE = @fl
            """;

        await using FbCommand cmd = new(sql, conn, tx);
        cmd.Parameters.AddWithValue("@fl", checked((int)folio));
        await using FbDataReader rd = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await rd.ReadAsync(ct).ConfigureAwait(false)
            ? ReadWmdbspcRow(rd, plant, bascula, TicketStorageLocation.DbTransito)
            : null;
    }

    private static TicketPesajeRecord ReadWmdbspcRow(
        FbDataReader r,
        PlantKind plant,
        BasculaHeaderInfo bascula,
        TicketStorageLocation location)
    {
        int tipoCod = r.IsDBNull(1) ? 1 : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture);
        string tipoTitulo = FirebirdDomainExtensions.ToTipoPesajeTitle(tipoCod, r.IsDBNull(2) ? null : r.GetString(2));
        string rutBody = r.IsDBNull(5) ? string.Empty : r.GetString(5).Trim();
        string rutDig = r.IsDBNull(6) ? string.Empty : r.GetString(6).Trim();
        string rutFmt = string.IsNullOrEmpty(rutBody) ? string.Empty : (string.IsNullOrEmpty(rutDig) ? rutBody : $"{rutBody}-{rutDig}");
        string explicitGuia = r.IsDBNull(20) ? string.Empty : r.GetString(20).Trim();
        int netoinf = r.IsDBNull(21) ? 0 : Convert.ToInt32(r.GetValue(21), CultureInfo.InvariantCulture);
        string obs1 = r.IsDBNull(37) ? string.Empty : r.GetString(37).Trim();
        string obs2 = r.IsDBNull(38) ? string.Empty : r.GetString(38).Trim();
        (string parsedGuia, int parsedFardos) = ChileanIdentifiers.ParseObservationMetadata(obs1, obs2, explicitGuia, netoinf);

        DateTime fIng = r.IsDBNull(25) ? DateTime.Today : Convert.ToDateTime(r.GetValue(25), CultureInfo.InvariantCulture);
        DateTime fSal = r.IsDBNull(27) ? fIng : Convert.ToDateTime(r.GetValue(27), CultureInfo.InvariantCulture);
        DateOnly? fMod = r.IsDBNull(29) ? null : DateOnly.FromDateTime(Convert.ToDateTime(r.GetValue(29), CultureInfo.InvariantCulture));
        string uiNom = r.IsDBNull(32) ? string.Empty : r.GetString(32).Trim();
        string usNom = r.IsDBNull(34) ? string.Empty : r.GetString(34).Trim();

        return new TicketPesajeRecord
        {
            Planta = plant,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            StorageLocation = location,
            Folio = r.IsDBNull(0) ? 0 : Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture),
            TipoPesajeCodigo = tipoCod,
            TipoPesajeTitulo = tipoTitulo,
            Patente = r.IsDBNull(3) ? string.Empty : r.GetString(3).Trim(),
            Acoplado = r.IsDBNull(4) ? string.Empty : r.GetString(4).Trim(),
            RutCliente = rutBody,
            RutClienteFormateado = rutFmt,
            NombreCliente = r.IsDBNull(7) ? string.Empty : r.GetString(7).Trim(),
            DireccionCliente = r.IsDBNull(8) ? string.Empty : r.GetString(8).Trim(),
            CiudadCliente = r.IsDBNull(9) ? string.Empty : r.GetString(9).Trim(),
            CodigoProducto = r.IsDBNull(10) ? string.Empty : r.GetString(10).Trim(),
            NombreProducto = r.IsDBNull(11) ? string.Empty : r.GetString(11).Trim(),
            UnidadMedida = "KG",
            CodigoTransportista = r.IsDBNull(12) ? string.Empty : r.GetString(12).Trim(),
            NombreTransportista = r.IsDBNull(13) ? string.Empty : r.GetString(13).Trim(),
            CodigoChofer = r.IsDBNull(14) ? string.Empty : r.GetString(14).Trim(),
            NombreChofer = r.IsDBNull(15) ? string.Empty : r.GetString(15).Trim(),
            CodigoOrigen = r.IsDBNull(16) ? string.Empty : r.GetString(16).Trim(),
            DescripcionOrigen = r.IsDBNull(17) ? string.Empty : r.GetString(17).Trim(),
            CodigoDestino = r.IsDBNull(18) ? string.Empty : r.GetString(18).Trim(),
            DescripcionDestino = r.IsDBNull(19) ? string.Empty : r.GetString(19).Trim(),
            GuiaDespacho = parsedGuia,
            CantidadFardos = parsedFardos,
            NetoInformadoKg = netoinf,
            PesoBrutoKg = r.IsDBNull(22) ? 0 : Convert.ToInt32(r.GetValue(22), CultureInfo.InvariantCulture),
            PesoTaraKg = r.IsDBNull(23) ? 0 : Convert.ToInt32(r.GetValue(23), CultureInfo.InvariantCulture),
            PesoNetoKg = r.IsDBNull(24) ? 0 : Convert.ToInt32(r.GetValue(24), CultureInfo.InvariantCulture),
            FechaIngreso = DateOnly.FromDateTime(fIng),
            HoraIngreso = ParseFlexibleTime(r.IsDBNull(26) ? null : r.GetValue(26)),
            FechaSalida = DateOnly.FromDateTime(fSal),
            HoraSalida = ParseFlexibleTime(r.IsDBNull(28) ? null : r.GetValue(28)),
            FechaModificacion = fMod,
            HoraModificacion = r.IsDBNull(30) ? string.Empty : r.GetString(30).Trim(),
            UsuarioIngresoId = r.IsDBNull(31) ? (short)0 : Convert.ToInt16(r.GetValue(31), CultureInfo.InvariantCulture),
            OperadorIngreso = string.IsNullOrEmpty(uiNom) ? usNom : uiNom,
            UsuarioSalidaId = r.IsDBNull(33) ? (short)0 : Convert.ToInt16(r.GetValue(33), CultureInfo.InvariantCulture),
            OperadorSalida = string.IsNullOrEmpty(usNom) ? uiNom : usNom,
            UsuarioModId = r.IsDBNull(35) ? (short)0 : Convert.ToInt16(r.GetValue(35), CultureInfo.InvariantCulture),
            UsuarioDelId = r.IsDBNull(36) ? (short)0 : Convert.ToInt16(r.GetValue(36), CultureInfo.InvariantCulture),
            BasculaNombre = bascula.EmpresaNombre,
            BasculaDireccion = bascula.DireccionBascula,
            BasculaRut = bascula.RutEmpresa,
            Observacion1 = obs1,
            Observacion2 = obs2,
            Anulado = (r.IsDBNull(39) ? "0" : r.GetString(39).Trim()) == "1"
        };
    }

    private static async Task<IReadOnlyList<TicketPesajeRecord>> SearchPwarehouseTicketsTxAsync(
        FbConnection conn,
        FbTransaction tx,
        PlantKind plant,
        BasculaHeaderInfo bascula,
        TicketFilterCriteria filter,
        CancellationToken ct)
    {
        int limit = Math.Clamp(filter.MaxRows, 10, 2000);
        string searchTrim = (filter.SearchText ?? string.Empty).Trim();
        long exactFolio = long.TryParse(searchTrim.TrimStart('0'), NumberStyles.Integer, CultureInfo.InvariantCulture, out long pf) && searchTrim.All(char.IsDigit)
            ? pf
            : -1;
        string likePattern = $"%{searchTrim.ToUpperInvariant()}%";

        List<string> conds = [];
        if (filter.Status == TicketStatusFilter.Completed) conds.Add("COALESCE(pe.ESTADO, 1) = 1");
        else if (filter.Status == TicketStatusFilter.InTransit) conds.Add("COALESCE(pe.ESTADO, 1) = 0");
        else if (filter.Status == TicketStatusFilter.Annulled) conds.Add("COALESCE(pe.ESTADO, 1) = 9");

        if (exactFolio > 0)
        {
            conds.Add("pe.IDPSJ = @exactFolio");
        }
        else if (!string.IsNullOrEmpty(searchTrim))
        {
            conds.Add("(UPPER(COALESCE(pe.PATENTE,'')) LIKE @like OR UPPER(COALESCE(pe.CONDUCTOR,'')) LIKE @like OR UPPER(COALESCE(fi.RUT,'')) LIKE @like OR UPPER(COALESCE(cp.NOMBRE,'')) LIKE @like OR UPPER(COALESCE(fi.CDGPRODUCTO,'')) LIKE @like OR UPPER(COALESCE(pr.PRODUCTO,'')) LIKE @like OR UPPER(COALESCE(fi.GUIA,'')) LIKE @like OR CAST(pe.IDPSJ AS VARCHAR(12)) LIKE @like)");
        }

        if (filter.UseDateRange)
        {
            conds.Add("pe.FECHA >= @desde AND pe.FECHA < @hastaExcl");
        }

        string where = conds.Count > 0 ? "WHERE " + string.Join(" AND ", conds) : string.Empty;
        string sql = $"""
            SELECT FIRST {limit}
                   pe.IDPSJ, COALESCE(pe.TOTALNETO, 0), COALESCE(TRIM(pe.TIPO), 'R'),
                   COALESCE(TRIM(pe.USR), ''), COALESCE(TRIM(u.NOMBREUSR), ''),
                   COALESCE(TRIM(pe.PATENTE), ''), COALESCE(TRIM(pe.CONDUCTOR), ''),
                   COALESCE(pe.ESTADO, 1), pe.FECHA,
                   COALESCE(TRIM(fi.RUT), ''), COALESCE(TRIM(cp.NOMBRE), ''),
                   COALESCE(TRIM(fi.CDGPRODUCTO), ''), COALESCE(TRIM(pr.PRODUCTO), ''),
                   COALESCE(TRIM(fi.GUIA), ''), COALESCE(fi.BRUTO, pe.TOTALNETO),
                   fi.OBSERVACIONES, COALESCE(TRIM(fi.ESTADO), ''), COALESCE(TRIM(fi.UNIDAD), 'KG')
            FROM PESAJES pe
            LEFT JOIN PESAJES_ITEMS fi ON fi.IDPSJ = pe.IDPSJ AND fi.ITEM = (SELECT COALESCE(MIN(pi2.ITEM), 1) FROM PESAJES_ITEMS pi2 WHERE pi2.IDPSJ = pe.IDPSJ)
            LEFT JOIN CLI_PROV cp ON TRIM(cp.RUT) = TRIM(fi.RUT)
            LEFT JOIN PRODUCTOS pr ON TRIM(pr.CDGPRODUCTO) = TRIM(fi.CDGPRODUCTO)
            LEFT JOIN USUARIOS u ON TRIM(u.CODIGOUSR) = TRIM(pe.USR)
            {where}
            ORDER BY pe.IDPSJ DESC
            """;

        await using FbCommand cmd = new(sql, conn, tx);
        AddFilterParams(cmd, exactFolio, likePattern, filter);
        List<TicketPesajeRecord> list = [];
        await using FbDataReader r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(ReadPwarehouseRow(r, plant, bascula));
        }

        return list;
    }

    private static async Task<TicketPesajeRecord?> GetPwarehouseTicketByIdTxAsync(
        FbConnection conn,
        FbTransaction tx,
        PlantKind plant,
        BasculaHeaderInfo bascula,
        long idpsj,
        CancellationToken ct)
    {
        const string sql = """
            SELECT FIRST 1
                   pe.IDPSJ, COALESCE(pe.TOTALNETO, 0), COALESCE(TRIM(pe.TIPO), 'R'),
                   COALESCE(TRIM(pe.USR), ''), COALESCE(TRIM(u.NOMBREUSR), ''),
                   COALESCE(TRIM(pe.PATENTE), ''), COALESCE(TRIM(pe.CONDUCTOR), ''),
                   COALESCE(pe.ESTADO, 1), pe.FECHA,
                   COALESCE(TRIM(fi.RUT), ''), COALESCE(TRIM(cp.NOMBRE), ''),
                   COALESCE(TRIM(fi.CDGPRODUCTO), ''), COALESCE(TRIM(pr.PRODUCTO), ''),
                   COALESCE(TRIM(fi.GUIA), ''), COALESCE(fi.BRUTO, pe.TOTALNETO),
                   fi.OBSERVACIONES, COALESCE(TRIM(fi.ESTADO), ''), COALESCE(TRIM(fi.UNIDAD), 'KG')
            FROM PESAJES pe
            LEFT JOIN PESAJES_ITEMS fi ON fi.IDPSJ = pe.IDPSJ AND fi.ITEM = (SELECT COALESCE(MIN(pi2.ITEM), 1) FROM PESAJES_ITEMS pi2 WHERE pi2.IDPSJ = pe.IDPSJ)
            LEFT JOIN CLI_PROV cp ON TRIM(cp.RUT) = TRIM(fi.RUT)
            LEFT JOIN PRODUCTOS pr ON TRIM(pr.CDGPRODUCTO) = TRIM(fi.CDGPRODUCTO)
            LEFT JOIN USUARIOS u ON TRIM(u.CODIGOUSR) = TRIM(pe.USR)
            WHERE pe.IDPSJ = @fl
            """;

        await using FbCommand cmd = new(sql, conn, tx);
        cmd.Parameters.AddWithValue("@fl", idpsj);
        await using FbDataReader r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadPwarehouseRow(r, plant, bascula) : null;
    }

    private static TicketPesajeRecord ReadPwarehouseRow(
        FbDataReader r,
        PlantKind plant,
        BasculaHeaderInfo bascula)
    {
        long idpsj = r.IsDBNull(0) ? 0 : Convert.ToInt64(r.GetValue(0), CultureInfo.InvariantCulture);
        int neto = r.IsDBNull(1) ? 0 : (int)Math.Round(Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture));
        string tipoRaw = r.IsDBNull(2) ? "R" : r.GetString(2).Trim().ToUpperInvariant();
        int tipoCod = tipoRaw == "D" ? 2 : 1;
        string usrCod = r.IsDBNull(3) ? string.Empty : r.GetString(3).Trim();
        string usrNom = r.IsDBNull(4) ? usrCod : r.GetString(4).Trim();
        short est = r.IsDBNull(7) ? (short)1 : Convert.ToInt16(r.GetValue(7), CultureInfo.InvariantCulture);
        DateTime dt = r.IsDBNull(8) ? DateTime.Today : Convert.ToDateTime(r.GetValue(8), CultureInfo.InvariantCulture);
        string rutFull = r.IsDBNull(9) ? string.Empty : r.GetString(9).Trim();
        string guiaRaw = r.IsDBNull(13) ? string.Empty : r.GetString(13).Trim();
        int bruto = r.IsDBNull(14) ? neto : (int)Math.Round(Convert.ToDecimal(r.GetValue(14), CultureInfo.InvariantCulture));
        if (bruto < neto) bruto = neto;
        string obs = r.IsDBNull(15) ? string.Empty : DecodeFirebirdText(r.GetValue(15));
        string itemEst = r.IsDBNull(16) ? string.Empty : r.GetString(16).Trim().ToUpperInvariant();
        bool anulado = est == 9 || itemEst == "A";
        (string guia, int fardos) = ChileanIdentifiers.ParseObservationMetadata(obs, string.Empty, guiaRaw, 0);

        return new TicketPesajeRecord
        {
            Planta = plant,
            SchemaKind = FirebirdSchemaKind.Pwarehouse,
            StorageLocation = TicketStorageLocation.Pwarehouse,
            Folio = idpsj,
            TipoPesajeCodigo = tipoCod,
            TipoPesajeTitulo = FirebirdDomainExtensions.ToTipoPesajeTitle(tipoCod),
            Patente = r.IsDBNull(5) ? string.Empty : r.GetString(5).Trim(),
            NombreChofer = r.IsDBNull(6) ? string.Empty : r.GetString(6).Trim(),
            RutCliente = ChileanIdentifiers.ExtractRutBody(rutFull),
            RutClienteFormateado = rutFull,
            NombreCliente = r.IsDBNull(10) ? string.Empty : r.GetString(10).Trim(),
            CodigoProducto = r.IsDBNull(11) ? string.Empty : r.GetString(11).Trim(),
            NombreProducto = r.IsDBNull(12) ? string.Empty : r.GetString(12).Trim(),
            UnidadMedida = (r.IsDBNull(17) ? "KG" : r.GetString(17).Trim()).ToUpperInvariant(),
            CodigoOrigen = "THNO",
            DescripcionOrigen = "TALCAHUANO",
            CodigoDestino = "PLANTA",
            DescripcionDestino = "PLANTA TALCAHUANO",
            GuiaDespacho = guia,
            CantidadFardos = fardos,
            PesoBrutoKg = bruto,
            PesoTaraKg = Math.Max(0, bruto - neto),
            PesoNetoKg = neto,
            FechaIngreso = DateOnly.FromDateTime(dt),
            HoraIngreso = new TimeOnly(dt.Hour, dt.Minute),
            FechaSalida = DateOnly.FromDateTime(dt),
            HoraSalida = new TimeOnly(dt.Hour, dt.Minute),
            OperadorIngreso = string.IsNullOrEmpty(usrNom) ? usrCod : usrNom,
            OperadorSalida = string.IsNullOrEmpty(usrNom) ? usrCod : usrNom,
            BasculaNombre = bascula.EmpresaNombre,
            BasculaDireccion = bascula.DireccionBascula,
            BasculaRut = bascula.RutEmpresa,
            Observacion1 = obs,
            Anulado = anulado
        };
    }

    private static void AddFilterParams(FbCommand cmd, long exactFolio, string likePattern, TicketFilterCriteria filter)
    {
        if (exactFolio > 0)
        {
            cmd.Parameters.AddWithValue("@exactFolio", checked((int)exactFolio));
        }
        else if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            cmd.Parameters.AddWithValue("@like", likePattern);
        }

        if (filter.UseDateRange)
        {
            cmd.Parameters.AddWithValue("@desde", filter.FechaDesde.ToDateTime(TimeOnly.MinValue));
            cmd.Parameters.AddWithValue("@hastaExcl", filter.FechaHasta.AddDays(1).ToDateTime(TimeOnly.MinValue));
        }
    }
}
