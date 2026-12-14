using System.Globalization;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>
/// Diálogo de confirmación visual con resaltado por color para informar el Folio creado,
/// el Folio modelo de origen (si aplica) y la base de datos Firebird exacta donde se guardó.
/// </summary>
public sealed class TicketOperationResultDialog : Form
{
    private readonly Font _fontHeroFolio = new("Segoe UI", 22F, FontStyle.Bold);
    private readonly Font _fontOriginTitle = new("Segoe UI", 12F, FontStyle.Bold);
    private readonly Font _fontDbName = new("Segoe UI", 12.5F, FontStyle.Bold);
    private readonly Font _fontPill = new("Consolas", 8.8F, FontStyle.Bold);
    private readonly Font _fontWeightHero = new("Segoe UI", 9.6F, FontStyle.Bold);
    private readonly ToolTip _tip = new();

    /// <summary>Indica si el usuario presionó "Ver / Imprimir PDF" al cerrar el diálogo.</summary>
    public bool OpenPdfRequested { get; private set; }

    /// <summary>Inicializa el diálogo resaltando Folio afectado, Folio modelo de origen y BD Firebird.</summary>
    public TicketOperationResultDialog(
        FirebirdEndpointConfig endpoint,
        TicketOperationResult result,
        TicketWriteMode writeMode,
        long? modelSourceFolio = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(result);

        long? resolvedSourceFolio = modelSourceFolio ?? result.ModelSourceFolio;

        Text = $"Operación Firebird Exitosa · Folio {result.FolioAfectado.ToString(CultureInfo.InvariantCulture)}";
        Icon = AppTheme.LoadAppIcon();
        Width = 720;
        Height = 556;
        MinimumSize = new Size(660, 520);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;
        AutoScaleMode = AutoScaleMode.Dpi;

        (Color hdrBack, Color hdrAccent, string hdrTitle, string folioLabelTitle) = writeMode switch
        {
            TicketWriteMode.CreateInTransit => (
                Color.FromArgb(14, 116, 144),
                AppTheme.AccentAmber,
                "1ª MEDICIÓN EN TRÁNSITO REGISTRADA EN FIREBIRD",
                "★ N° FOLIO EN TRÁNSITO"),
            TicketWriteMode.CompleteTransitToPesajes => (
                AppTheme.HeaderEmerald,
                AppTheme.AccentGold,
                "2ª MEDICIÓN COMPLETADA EXITOSAMENTE EN FIREBIRD",
                "★ N° FOLIO COMPLETADO"),
            TicketWriteMode.UpdateExisting => (
                AppTheme.HeaderDark,
                AppTheme.AccentCyan,
                "TICKET ACTUALIZADO EXITOSAMENTE EN FIREBIRD",
                "★ N° FOLIO ACTUALIZADO"),
            _ => (
                AppTheme.HeaderEmerald,
                AppTheme.AccentGold,
                "TICKET CREADO EXITOSAMENTE EN FIREBIRD",
                "★ N° FOLIO CREADO")
        };

        Panel header = BuildHeaderBanner(hdrBack, hdrAccent, hdrTitle, result.TargetTable);

        TableLayoutPanel body = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 10),
            BackColor = AppTheme.CanvasLight,
            ColumnCount = 1,
            RowCount = 3
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 134));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Fila 1: Folio creado + Folio modelo de origen
        TableLayoutPanel topCards = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            BackColor = AppTheme.CanvasLight
        };
        topCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        topCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        topCards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        Panel createdCard = BuildCreatedFolioCard(folioLabelTitle, result);
        Panel originCard = BuildOriginFolioCard(writeMode, result.FolioAfectado, resolvedSourceFolio);

        topCards.Controls.Add(createdCard, 0, 0);
        topCards.Controls.Add(originCard, 1, 0);

        // Fila 2: Tarjeta destacada de Base de Datos Firebird donde se creó el ticket
        Panel dbCard = BuildDatabaseCard(endpoint, result);

        // Fila 3: Resumen compacto del ticket guardado (Patente, Cliente, Material y Pesos)
        Panel summaryCard = BuildTicketSummaryCard(result);

        body.Controls.Add(topCards, 0, 0);
        body.Controls.Add(dbCard, 0, 1);
        body.Controls.Add(summaryCard, 0, 2);

        Button btnAceptar = AppTheme.CreateButton(
            "Aceptar",
            IconKind.Check,
            AppTheme.ButtonVariant.Success,
            (_, _) =>
            {
                OpenPdfRequested = false;
                DialogResult = DialogResult.OK;
                Close();
            },
            "Cerrar confirmación y continuar",
            _tip,
            122,
            34);

        Panel footer;
        if (result.SavedTicket is not null)
        {
            Button btnPdf = AppTheme.CreateButton(
                "Ver / Imprimir Ticket PDF",
                IconKind.TicketPdf,
                AppTheme.ButtonVariant.Primary,
                (_, _) =>
                {
                    OpenPdfRequested = true;
                    DialogResult = DialogResult.OK;
                    Close();
                },
                "Abrir vista previa e impresión PDF del ticket recién guardado",
                _tip,
                195,
                34);
            footer = AppTheme.CreateDialogFooter(btnPdf, btnAceptar);
        }
        else
        {
            footer = AppTheme.CreateDialogFooter(btnAceptar);
        }

        AcceptButton = btnAceptar;
        CancelButton = btnAceptar;

        Controls.Add(body);
        Controls.Add(header);
        Controls.Add(footer);
    }

    private static Panel BuildHeaderBanner(Color backColor, Color bottomAccent, string title, string targetTable)
    {
        Panel header = new()
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = backColor,
            Padding = new Padding(14, 8, 14, 10)
        };
        header.Paint += (_, e) =>
        {
            using SolidBrush bar = new(bottomAccent);
            e.Graphics.FillRectangle(bar, 0, header.Height - 3, header.Width, 3);
        };

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = backColor
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

        PictureBox pic = new()
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Image = IconFactory.GetIcon(IconKind.Check, Color.White, 28)
        };
        layout.Controls.Add(pic, 0, 0);
        layout.SetRowSpan(pic, 2);

        Label lblTitle = new()
        {
            Dock = DockStyle.Fill,
            Text = title,
            Font = AppTheme.FontHeader,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.BottomLeft,
            UseMnemonic = false
        };
        Label lblSub = new()
        {
            Dock = DockStyle.Fill,
            Text = $"Transacción confirmada (COMMIT en {targetTable}) · Compatible WMGestion – WeightMaster",
            Font = AppTheme.FontSmall,
            ForeColor = Color.FromArgb(209, 250, 229),
            TextAlign = ContentAlignment.TopLeft,
            UseMnemonic = false
        };

        layout.Controls.Add(lblTitle, 1, 0);
        layout.Controls.Add(lblSub, 1, 1);
        header.Controls.Add(layout);
        return header;
    }

    private Panel BuildCreatedFolioCard(string titleText, TicketOperationResult result)
    {
        Panel card = new()
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0),
            Padding = new Padding(12, 8, 10, 8),
            BackColor = Color.FromArgb(236, 253, 245) // Verde esmeralda suave
        };
        AppTheme.StyleCorporateCard(
            card,
            topAccentColor: AppTheme.AccentEmerald,
            leftAccentColor: AppTheme.AccentEmerald,
            borderColor: Color.FromArgb(110, 231, 183));

        TableLayoutPanel tbl = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = card.BackColor
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

        Label lblEyebrow = new()
        {
            Dock = DockStyle.Fill,
            Text = titleText,
            Font = AppTheme.FontSmallBold,
            ForeColor = Color.FromArgb(4, 120, 87),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        Label lblFolio = new()
        {
            Name = "LblFolioCreado",
            Dock = DockStyle.Fill,
            Text = result.FolioAfectado.ToString(CultureInfo.InvariantCulture),
            Font = _fontHeroFolio,
            ForeColor = Color.FromArgb(6, 95, 70),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        Label lblNext = new()
        {
            Name = "LblSiguienteCorrelativo",
            Dock = DockStyle.Fill,
            Text = $"Folio {result.FolioAfectado.ToString("D6", CultureInfo.InvariantCulture)}  ·  Siguiente libre: {result.NuevoCounterFolio.ToString(CultureInfo.InvariantCulture)}",
            Font = AppTheme.FontSmallBold,
            ForeColor = Color.FromArgb(6, 78, 59),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        tbl.Controls.Add(lblEyebrow, 0, 0);
        tbl.Controls.Add(lblFolio, 0, 1);
        tbl.Controls.Add(lblNext, 0, 2);
        card.Controls.Add(tbl);
        return card;
    }

    private Panel BuildOriginFolioCard(TicketWriteMode writeMode, long affectedFolio, long? sourceFolio)
    {
        bool hasModel = sourceFolio.HasValue;
        Color cardBg = hasModel ? Color.FromArgb(255, 251, 235) : Color.FromArgb(248, 250, 252);
        Color border = hasModel ? Color.FromArgb(252, 211, 77) : AppTheme.CardBorder;
        Color accent = hasModel ? AppTheme.AccentAmber : AppTheme.AccentBlue;

        Panel card = new()
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0),
            Padding = new Padding(12, 8, 10, 8),
            BackColor = cardBg
        };
        AppTheme.StyleCorporateCard(card, topAccentColor: accent, leftAccentColor: accent, borderColor: border);

        TableLayoutPanel tbl = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = cardBg
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

        Label lblEyebrow = new()
        {
            Dock = DockStyle.Fill,
            Text = hasModel ? "★ CREADO A PARTIR DEL FOLIO MODELO" : "ORIGEN DE LA OPERACIÓN",
            Font = AppTheme.FontSmallBold,
            ForeColor = hasModel ? Color.FromArgb(180, 83, 9) : AppTheme.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        string mainText = hasModel
            ? sourceFolio!.Value.ToString(CultureInfo.InvariantCulture)
            : writeMode switch
            {
                TicketWriteMode.CompleteTransitToPesajes => "2ª Medición desde Tránsito",
                TicketWriteMode.UpdateExisting => "Edición directa de registro",
                _ => "Ticket Nuevo (sin modelo)"
            };

        Label lblModel = new()
        {
            Name = "LblFolioModelo",
            Dock = DockStyle.Fill,
            Text = mainText,
            Font = hasModel ? _fontHeroFolio : _fontOriginTitle,
            ForeColor = hasModel ? Color.FromArgb(146, 64, 14) : AppTheme.HeaderDark,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        string subText = hasModel
            ? $"Clonado desde Folio {sourceFolio!.Value.ToString("D6", CultureInfo.InvariantCulture)}"
            : $"Registro directo sobre Folio {affectedFolio.ToString("D6", CultureInfo.InvariantCulture)}";

        Label lblSub = new()
        {
            Dock = DockStyle.Fill,
            Text = subText,
            Font = AppTheme.FontSmallBold,
            ForeColor = hasModel ? Color.FromArgb(146, 64, 14) : AppTheme.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        tbl.Controls.Add(lblEyebrow, 0, 0);
        tbl.Controls.Add(lblModel, 0, 1);
        tbl.Controls.Add(lblSub, 0, 2);
        card.Controls.Add(tbl);
        return card;
    }

    private Panel BuildDatabaseCard(FirebirdEndpointConfig endpoint, TicketOperationResult result)
    {
        Color cardBg = Color.FromArgb(239, 246, 255); // Azul cielo corporativo
        Panel card = new()
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(12, 8, 12, 8),
            BackColor = cardBg
        };
        AppTheme.StyleCorporateCard(
            card,
            topAccentColor: AppTheme.AccentBlue,
            leftAccentColor: AppTheme.AccentBlue,
            borderColor: Color.FromArgb(147, 197, 253));

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = cardBg
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        PictureBox picDb = new()
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Image = IconFactory.GetIcon(IconKind.Database, AppTheme.AccentBlue, 28)
        };
        layout.Controls.Add(picDb, 0, 0);
        layout.SetRowSpan(picDb, 4);

        Label lblEyebrow = new()
        {
            Dock = DockStyle.Fill,
            Text = "BASE DE DATOS FIREBIRD DONDE SE CREÓ / GUARDÓ EL TICKET",
            Font = AppTheme.FontSmallBold,
            ForeColor = Color.FromArgb(3, 105, 161),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };

        string dbDisplayName = string.IsNullOrWhiteSpace(endpoint.Nombre)
            ? endpoint.DatabaseFileName
            : endpoint.Nombre;

        Label lblDbName = new()
        {
            Name = "LblBaseDatosNombre",
            Dock = DockStyle.Fill,
            Text = dbDisplayName,
            Font = _fontDbName,
            ForeColor = Color.FromArgb(11, 57, 84),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        FlowLayoutPanel pillsRow = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = new Padding(0, 3, 0, 0),
            BackColor = cardBg
        };

        Color tableColor = string.Equals(result.TargetTable, "DBTRANSITO", StringComparison.OrdinalIgnoreCase)
            ? AppTheme.AccentAmber
            : AppTheme.AccentEmerald;

        pillsRow.Controls.Add(CreatePill("LblBaseDatosArchivo", $"BD: {endpoint.DatabaseFileName}", Color.FromArgb(29, 78, 216)));
        pillsRow.Controls.Add(CreatePill("LblServidorFirebird", $"SERVIDOR: {endpoint.ServidorIp}:{endpoint.Puerto.ToString(CultureInfo.InvariantCulture)}", AppTheme.HeaderDark));
        pillsRow.Controls.Add(CreatePill("LblTablaDestino", $"TABLA: {result.TargetTable}", tableColor));

        string routeText = string.IsNullOrWhiteSpace(endpoint.RutaArchivo)
            ? $"Esquema: {endpoint.SchemaKind} · Planta: {endpoint.Plant.ToShortTitle()}"
            : $"Archivo / Ruta: {endpoint.RutaArchivo}";

        Label lblRuta = new()
        {
            Name = "LblBaseDatosRuta",
            Dock = DockStyle.Fill,
            Text = routeText,
            Font = AppTheme.FontSmall,
            ForeColor = Color.FromArgb(30, 64, 175),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        layout.Controls.Add(lblEyebrow, 1, 0);
        layout.Controls.Add(lblDbName, 1, 1);
        layout.Controls.Add(pillsRow, 1, 2);
        layout.Controls.Add(lblRuta, 1, 3);
        card.Controls.Add(layout);
        return card;
    }

    private Panel BuildTicketSummaryCard(TicketOperationResult result)
    {
        Panel card = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 7, 12, 7),
            BackColor = Color.White
        };
        AppTheme.StyleCorporateCard(card, topAccentColor: AppTheme.AccentGold, borderColor: AppTheme.CardBorder);

        if (result.SavedTicket is { } saved)
        {
            TableLayoutPanel tbl = new()
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.White
            };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
            tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Label lblVeh = new()
            {
                Dock = DockStyle.Fill,
                Text = $"Patente: {saved.PatenteConAcoplado}  ·  Tipo: {saved.TipoPesajeTitulo}  ·  Estado: {saved.EstadoTexto}",
                Font = AppTheme.FontBodyBold,
                ForeColor = AppTheme.HeaderDark,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false
            };

            Label lblParty = new()
            {
                Dock = DockStyle.Fill,
                Text = $"Cliente: {saved.ClienteResumen}  ·  Producto: {saved.ProductoResumen}",
                Font = AppTheme.FontSmall,
                ForeColor = AppTheme.TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false
            };

            FlowLayoutPanel weightsRow = new()
            {
                Name = "WeightsSummaryRow",
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = new Padding(0, 3, 0, 0),
                BackColor = Color.White
            };
            weightsRow.Controls.Add(new Label
            {
                AutoSize = true,
                Text = $"Bruto: {saved.PesoBrutoKg.ToString("N0", CultureInfo.InvariantCulture)} kg   ·   Tara: {saved.PesoTaraKg.ToString("N0", CultureInfo.InvariantCulture)} kg   ·   ",
                Font = AppTheme.FontBody,
                ForeColor = AppTheme.TextPrimary,
                Margin = new Padding(0, 2, 0, 0),
                UseMnemonic = false
            });
            weightsRow.Controls.Add(new Label
            {
                AutoSize = true,
                Text = $"PESO NETO: {saved.PesoNetoKg.ToString("N0", CultureInfo.InvariantCulture)} kg",
                Font = _fontWeightHero,
                ForeColor = AppTheme.AccentEmerald,
                BackColor = Color.FromArgb(236, 253, 245),
                Padding = new Padding(8, 2, 8, 2),
                Margin = Padding.Empty,
                UseMnemonic = false
            });

            tbl.Controls.Add(lblVeh, 0, 0);
            tbl.Controls.Add(lblParty, 0, 1);
            tbl.Controls.Add(weightsRow, 0, 2);
            card.Controls.Add(tbl);
        }
        else
        {
            card.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                Text = result.SummaryMessage,
                Font = AppTheme.FontBody,
                ForeColor = AppTheme.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            });
        }

        return card;
    }

    private Label CreatePill(string name, string text, Color backColor) => new()
    {
        Name = name,
        AutoSize = true,
        Text = text,
        Font = _fontPill,
        BackColor = backColor,
        ForeColor = Color.White,
        Padding = new Padding(8, 3, 8, 3),
        Margin = new Padding(0, 2, 8, 2),
        UseMnemonic = false
    };

    /// <summary>Libera los recursos tipográficos y visuales creados por el diálogo.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
            _fontHeroFolio.Dispose();
            _fontOriginTitle.Dispose();
            _fontDbName.Dispose();
            _fontPill.Dispose();
            _fontWeightHero.Dispose();
        }

        base.Dispose(disposing);
    }
}
