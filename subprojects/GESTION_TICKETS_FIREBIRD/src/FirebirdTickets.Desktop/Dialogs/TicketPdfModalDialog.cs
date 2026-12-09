using System.Diagnostics;
using System.Drawing.Printing;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Pdf;
using FirebirdTickets.Desktop.Controls;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>Visor modal independiente para previsualizar, imprimir y exportar el Ticket a PDF sin dependencias.</summary>
public sealed class TicketPdfModalDialog : Form
{
    private TicketPdfDocumentModel _model;
    private readonly TicketCanvasPanel _canvas = new() { Dock = DockStyle.Fill };
    private readonly TicketDisplayOptionsPanel _optionsPanel = new();
    private readonly Action<TicketDisplayOptions>? _onOptionsChanged;
    private readonly ToolTip _tip = new();
    private float _scale = 1.0f;

    public TicketPdfModalDialog(
        TicketPdfDocumentModel model,
        TicketDisplayOptions? initialOptions = null,
        Action<TicketDisplayOptions>? onOptionsChanged = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        TicketDisplayOptions opts = (initialOptions ?? model.DisplayOptions).Clone();
        _model = model with { DisplayOptions = opts };
        _onOptionsChanged = onOptionsChanged;

        Text = $"Vista Previa Ticket PDF · Folio {_model.FolioTexto}";
        Icon = AppTheme.LoadAppIcon();
        Width = 920;
        Height = 920;
        MinimumSize = new Size(760, 640);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;

        FlowLayoutPanel bar = new()
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Color.White,
            Padding = new Padding(12, 6, 12, 6),
            WrapContents = false
        };

        Button btnZoomOut = AppTheme.CreateButton("-", IconKind.ZoomOut, AppTheme.ButtonVariant.Secondary, (_, _) => AdjustZoom(-0.12f), "Alejar vista", _tip, 42, 32);
        Button btnFit = AppTheme.CreateButton("Ajustar", IconKind.FitWidth, AppTheme.ButtonVariant.Secondary, (_, _) => _canvas.FitWidth(), "Ajustar al ancho", _tip, 90, 32);
        Button btnZoomIn = AppTheme.CreateButton("+", IconKind.ZoomIn, AppTheme.ButtonVariant.Secondary, (_, _) => AdjustZoom(0.12f), "Acercar vista", _tip, 42, 32);
        Button btnSavePdf = AppTheme.CreateButton("Exportar PDF...", IconKind.TicketPdf, AppTheme.ButtonVariant.Success, (_, _) => ExportPdf(openAfter: false), "Guardar archivo .PDF vectorial", _tip, 130, 32);
        Button btnOpenPdf = AppTheme.CreateButton("Abrir en Visor PDF", IconKind.OpenExternal, AppTheme.ButtonVariant.Primary, (_, _) => ExportTempAndOpen(), "Generar PDF temporal y abrirlo en lector predeterminado", _tip, 150, 32);
        Button btnPrint = AppTheme.CreateButton("Imprimir", IconKind.Printer, AppTheme.ButtonVariant.Gold, (_, _) => PrintTicket(), "Enviar ticket a impresora", _tip, 100, 32);
        Button btnClose = AppTheme.CreateButton("Cerrar", IconKind.Close, AppTheme.ButtonVariant.Secondary, (_, _) => Close(), "Cerrar visor", _tip, 88, 32);

        bar.Controls.AddRange([btnZoomOut, btnFit, btnZoomIn, btnSavePdf, btnOpenPdf, btnPrint, btnClose]);

        _optionsPanel.LoadFromOptions(opts);
        _optionsPanel.OptionsChanged += (_, _) =>
        {
            TicketDisplayOptions updated = _optionsPanel.BuildOptions();
            _model = _model with { DisplayOptions = updated };
            _canvas.SetTicket(_model);
            _onOptionsChanged?.Invoke(updated.Clone());
        };

        Controls.Add(_canvas);
        Controls.Add(_optionsPanel);
        Controls.Add(bar);

        _canvas.SetTicket(_model);
        Shown += (_, _) => _canvas.FitWidth();
    }

    private void AdjustZoom(float delta)
    {
        _scale = Math.Clamp(_scale + delta, 0.4f, 2.0f);
        _canvas.SetZoom(_scale);
    }

    private void ExportPdf(bool openAfter)
    {
        using SaveFileDialog sfd = new()
        {
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"Ticket_Folio_{_model.FolioTexto}_{SanitizeFileName(_model.PatenteAcoplado)}.pdf",
            Title = "Exportar Ticket de Pesaje en PDF"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        NativeTicketPdfExporter.ExportPdfFile(sfd.FileName, _model);
        if (openAfter)
        {
            Process.Start(new ProcessStartInfo(sfd.FileName) { UseShellExecute = true });
        }
        else
        {
            MessageBox.Show(this, $"Ticket PDF guardado correctamente en:\n{sfd.FileName}", "Exportación PDF Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void ExportTempAndOpen()
    {
        string tempPdf = Path.Combine(Path.GetTempPath(), $"Ticket_Folio_{_model.FolioTexto}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
        NativeTicketPdfExporter.ExportPdfFile(tempPdf, _model);
        Process.Start(new ProcessStartInfo(tempPdf) { UseShellExecute = true });
    }

    private void PrintTicket()
    {
        using PrintDocument doc = new();
        doc.DocumentName = $"Ticket Folio {_model.FolioTexto}";
        doc.PrintPage += (_, ev) =>
        {
            if (ev.Graphics is not null)
            {
                RectangleF bounds = ev.MarginBounds.Width > 0 ? ev.MarginBounds : ev.PageBounds;
                TicketVisualRenderer.Render(ev.Graphics, bounds, _model);
            }
            ev.HasMorePages = false;
        };

        using PrintDialog pd = new() { Document = doc, UseEXDialog = true };
        if (pd.ShowDialog(this) == DialogResult.OK)
        {
            doc.Print();
        }
    }

    private static string SanitizeFileName(string raw)
    {
        string clean = new([.. (raw ?? string.Empty).Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_')]);
        return string.IsNullOrEmpty(clean) ? "TICKET" : clean;
    }
}
