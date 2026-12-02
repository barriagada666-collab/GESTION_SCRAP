using System.Diagnostics;
using System.Drawing.Printing;
using System.Globalization;
using GestionScrap.Application.Services;
using GestionScrap.Desktop.Controls;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;

namespace GestionScrap.Desktop.Forms.Dialogs;

/// <summary>
/// Previsualizador PDF integrado para Tickets de Pesaje Comercial con buscador global por Folio,
/// selector de planta, lista de coincidencias, zoom interactivo, guardado directo a .pdf e impresión.
/// </summary>
public sealed class TicketPesajePreviewDialog : Form
{
    private readonly ScrapApplicationService _app;
    private readonly ToolTip _tip = new();
    private readonly string _initialQuery;
    private readonly Planta? _initialPlanta;
    private readonly Pesaje? _initialPesaje;

    private readonly TextBox _txtFolio = new() { Width = 112 };
    private readonly ComboBox _cmbPlanta = new() { Width = 134, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _btnBuscar;
    private readonly Button _btnToggleLista;
    private readonly Button _btnZoomOut;
    private readonly ComboBox _cmbZoom = new() { Width = 128, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _btnZoomIn;
    private readonly Button _btnGuardarPdf;
    private readonly Button _btnImprimir;
    private readonly Button _btnAbrirExterno;
    private readonly Button _btnCerrar;

    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
    private readonly DoubleBufferedDataGridView _dgvMatches = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = false };
    private readonly Label _lblMatchesHeader = new();
    private readonly PdfPreviewCanvas _canvas = new();
    private readonly Label _lblStatus = new();

    private Pesaje? _currentPesaje;
    private TicketPesajePdfModel? _currentModel;
    private byte[] _currentPdfBytes = [];
    private bool _suppressSelection;
    private bool _suppressZoomEvent;
    private float _zoomScale = 1.05f;
    private bool _fitWidth = true;

    public TicketPesajePreviewDialog(
        ScrapApplicationService app,
        Pesaje? initialPesaje = null,
        string? initialFolioQuery = null,
        Planta? initialPlanta = null)
    {
        _app = app;
        _initialPesaje = initialPesaje;
        _initialQuery = initialPesaje is not null
            ? initialPesaje.FolioDisplay
            : (initialFolioQuery?.Trim() ?? string.Empty);
        _initialPlanta = initialPesaje?.Planta ?? initialPlanta;

        Text = "Previsualizador PDF · Ticket de Pesaje Comercial";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1020, 690);
        MinimumSize = new Size(880, 560);
        BackColor = AppTheme.CanvasLight;
        Icon = AppTheme.LoadAppIcon();
        KeyPreview = true;

        AppTheme.ApplyInputStyle(_txtFolio);
        _txtFolio.PlaceholderText = "Ej: 2740";
        _txtFolio.Text = _initialQuery;
        _txtFolio.Margin = new Padding(0, 3, 6, 3);
        _txtFolio.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SearchByFolioAsync();
            }
        };

        UiHelpers.PopulatePlantaFilterCombo(_cmbPlanta);
        UiHelpers.SelectNullablePlanta(_cmbPlanta, _initialPlanta);
        _cmbPlanta.Margin = new Padding(0, 3, 6, 3);
        _cmbPlanta.SelectedIndexChanged += async (_, _) =>
        {
            if (Visible && !_suppressSelection)
            {
                await SearchByFolioAsync();
            }
        };

        _btnBuscar = AppTheme.CreateButton("Buscar Folio", IconKind.Search, ButtonVariant.Primary,
            async (_, _) => await SearchByFolioAsync(), "Busca tickets por número o código de folio en la base SQLite", _tip, 0, 30, AppTheme.FontButtonCompact);
        _btnToggleLista = AppTheme.CreateButton("Folios (0)", IconKind.Layers, ButtonVariant.Secondary,
            (_, _) => ToggleMatchesPanel(), "Mostrar u ocultar la lista de coincidencias por folio", _tip, 0, 30, AppTheme.FontButtonCompact);

        _btnZoomOut = AppTheme.CreateButton("Alejar", IconKind.ZoomOut, ButtonVariant.Secondary,
            (_, _) => StepZoom(-0.15f), "Reducir zoom de lectura (-15%)", _tip, 0, 30, AppTheme.FontButtonCompact);
        _cmbZoom.Font = AppTheme.FontBody;
        _cmbZoom.Margin = new Padding(0, 3, 6, 3);
        _cmbZoom.Items.AddRange(["Ajustar Ancho", "Página Completa", "75%", "100%", "125%", "150%", "200%"]);
        _cmbZoom.SelectedIndex = 0;
        _cmbZoom.SelectedIndexChanged += (_, _) => ApplyZoomSelection();

        _btnZoomIn = AppTheme.CreateButton("Acercar", IconKind.ZoomIn, ButtonVariant.Secondary,
            (_, _) => StepZoom(+0.15f), "Ampliar zoom de lectura (+15%)", _tip, 0, 30, AppTheme.FontButtonCompact);

        _btnGuardarPdf = AppTheme.CreateButton("Guardar PDF...", IconKind.Save, ButtonVariant.Gold,
            async (_, _) => await SavePdfAsync(), "Guardar el Ticket de Pesaje como archivo PDF (.pdf)", _tip, 0, 30, AppTheme.FontButtonCompact);
        _btnImprimir = AppTheme.CreateButton("Imprimir", IconKind.Printer, ButtonVariant.Primary,
            (_, _) => PrintTicket(), "Imprimir Ticket de Pesaje o emitir vía Microsoft Print to PDF", _tip, 0, 30, AppTheme.FontButtonCompact);
        _btnAbrirExterno = AppTheme.CreateButton("Abrir PDF", IconKind.TicketPdf, ButtonVariant.Success,
            (_, _) => OpenExternalPdf(), "Genera el .pdf temporal y lo abre en el visor PDF predeterminado", _tip, 0, 30, AppTheme.FontButtonCompact);
        _btnCerrar = AppTheme.CreateButton("Cerrar", IconKind.Close, ButtonVariant.Secondary,
            (_, _) => Close(), "Cerrar previsualizador PDF (Esc)", _tip, 0, 30, AppTheme.FontButtonCompact);
        _btnCerrar.DialogResult = DialogResult.Cancel;

        FlowLayoutPanel r1 = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Folio:", 0), _txtFolio,
            UiHelpers.CreateFilterLabel("Planta:"), _cmbPlanta,
            _btnBuscar, _btnToggleLista);

        FlowLayoutPanel r2 = UiHelpers.CreateFilterRow(
            _btnZoomOut, _cmbZoom, _btnZoomIn,
            _btnGuardarPdf, _btnImprimir, _btnAbrirExterno, _btnCerrar);

        Panel toolbar = UiHelpers.BuildAutoFilterCard(r1, r2);

        Panel leftCard = new()
        {
            Dock = DockStyle.Fill,
            BackColor = AppTheme.CardSurface,
            Padding = new Padding(6),
            BorderStyle = BorderStyle.FixedSingle
        };
        _lblMatchesHeader.Text = "Coincidencias de Folio";
        _lblMatchesHeader.Font = AppTheme.FontSmallBold;
        _lblMatchesHeader.ForeColor = AppTheme.SidebarDark;
        _lblMatchesHeader.Dock = DockStyle.Top;
        _lblMatchesHeader.Height = 22;

        AppTheme.StyleDataGridView(_dgvMatches);
        _dgvMatches.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Folio", nameof(Pesaje.FolioDisplay), 56),
            UiHelpers.AddTextCol("Planta", nameof(Pesaje.Planta), 58),
            UiHelpers.AddDateCol("Fecha", nameof(Pesaje.FechaIngreso), 64),
            UiHelpers.AddTextCol("Patente", nameof(Pesaje.Patente), 56),
            UiHelpers.AddNumberCol("Neto", nameof(Pesaje.PesoNeto), "N0", 56)
        ]);
        _dgvMatches.SelectionChanged += async (_, _) =>
        {
            if (!_suppressSelection && _dgvMatches.CurrentRow?.DataBoundItem is Pesaje selected)
            {
                await LoadTicketPreviewAsync(selected);
            }
        };

        leftCard.Controls.Add(_dgvMatches);
        leftCard.Controls.Add(_lblMatchesHeader);

        Panel viewerHost = new()
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(51, 65, 85),
            Padding = new Padding(8)
        };
        _canvas.Dock = DockStyle.Fill;
        _canvas.ZoomRequested += delta => StepZoom(delta);
        _canvas.SizeChanged += (_, _) =>
        {
            if (_fitWidth)
            {
                RecalculateFitZoom();
            }
        };
        viewerHost.Controls.Add(_canvas);

        UiHelpers.ConfigureSplitter(_split, 0.31, 220, 440);
        _split.Panel1.Controls.Add(leftCard);
        _split.Panel2.Controls.Add(viewerHost);

        Panel statusStrip = new()
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            BackColor = AppTheme.HeaderDark,
            Padding = new Padding(12, 4, 12, 4)
        };
        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.Font = AppTheme.FontSmall;
        _lblStatus.ForeColor = Color.FromArgb(203, 213, 225);
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.UseMnemonic = false;
        _lblStatus.Text = "Preparando previsualizador PDF...";
        statusStrip.Controls.Add(_lblStatus);

        CancelButton = _btnCerrar;
        Controls.Add(_split);
        Controls.Add(statusStrip);
        Controls.Add(toolbar);

        Shown += async (_, _) => await InitializeAsync();
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.P)
            {
                e.SuppressKeyPress = true;
                PrintTicket();
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                _ = SavePdfAsync();
            }
        };
    }

    private async Task InitializeAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        if (_initialPesaje is not null)
        {
            BindMatches([_initialPesaje], _initialPesaje);
            _split.Panel1Collapsed = true;
            await LoadTicketPreviewAsync(_initialPesaje);
            return;
        }

        await SearchByFolioAsync();
    }

    private async Task SearchByFolioAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        try
        {
            Cursor = Cursors.WaitCursor;
            _btnBuscar.Enabled = false;
            string query = _txtFolio.Text.Trim();
            Planta? planta = UiHelpers.GetSelectedNullablePlanta(_cmbPlanta);

            IReadOnlyList<Pesaje> found = await _app.SearchPesajesByFolioAsync(query, planta, limit: 80);
            if (IsDisposed)
            {
                return;
            }

            Pesaje? preferred = found.Count > 0 ? found[0] : null;
            BindMatches(found, preferred);

            if (found.Count == 0)
            {
                _currentPesaje = null;
                _currentModel = null;
                _currentPdfBytes = [];
                _canvas.SetTicket(null, _zoomScale);
                UpdateActionState();
                _lblStatus.Text = string.IsNullOrEmpty(query)
                    ? "No hay pesajes registrados para el filtro seleccionado."
                    : $"No se encontraron pesajes que coincidan con el Folio '{query}'.";
                return;
            }

            _split.Panel1Collapsed = found.Count <= 1;
            await LoadTicketPreviewAsync(preferred!);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(this, $"No se pudo buscar el folio solicitado:\n{ex.Message}", "Error de Búsqueda", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnBuscar.Enabled = true;
                Cursor = Cursors.Default;
            }
        }
    }

    private void BindMatches(IReadOnlyList<Pesaje> rows, Pesaje? selectItem)
    {
        _suppressSelection = true;
        try
        {
            _dgvMatches.DataSource = null;
            _dgvMatches.DataSource = rows;
            _lblMatchesHeader.Text = $"Coincidencias de Folio ({rows.Count})";
            _btnToggleLista.Text = $"  Folios ({rows.Count})";

            if (selectItem is not null && _dgvMatches.Rows.Count > 0)
            {
                for (int i = 0; i < _dgvMatches.Rows.Count; i++)
                {
                    if (_dgvMatches.Rows[i].DataBoundItem is Pesaje row &&
                        row.Id == selectItem.Id &&
                        row.Folio == selectItem.Folio &&
                        row.Planta == selectItem.Planta)
                    {
                        _dgvMatches.ClearSelection();
                        _dgvMatches.Rows[i].Selected = true;
                        _dgvMatches.CurrentCell = _dgvMatches.Rows[i].Cells[0];
                        break;
                    }
                }
            }
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private async Task LoadTicketPreviewAsync(Pesaje pesaje)
    {
        if (IsDisposed)
        {
            return;
        }

        _currentPesaje = pesaje;
        _currentModel = await _app.BuildTicketPdfModelAsync(pesaje);
        if (IsDisposed)
        {
            return;
        }

        _currentPdfBytes = _app.HasPdfTicketExporter
            ? _app.PdfTicketExporter.GenerateTicketPdfBytes(_currentModel)
            : [];

        if (_fitWidth)
        {
            RecalculateFitZoom();
        }
        else
        {
            _canvas.SetTicket(_currentModel, _zoomScale);
        }

        Text = $"Ticket PDF · N° Folio {_currentModel.FolioTexto} ({pesaje.Planta.ToShortTitle()})";
        double kb = _currentPdfBytes.Length / 1024.0;
        _lblStatus.Text = _currentPdfBytes.Length > 0
            ? $"Vista previa PDF activa · Folio {_currentModel.FolioTexto} · {pesaje.Planta.ToShortTitle()} · Documento PDF listo ({kb.ToString("N1", UiHelpers.EsCl)} KB)"
            : $"Vista previa de Ticket activa · Folio {_currentModel.FolioTexto} · {pesaje.Planta.ToShortTitle()}";
        UpdateActionState();
    }

    private void ToggleMatchesPanel()
    {
        _split.Panel1Collapsed = !_split.Panel1Collapsed;
        if (_fitWidth)
        {
            RecalculateFitZoom();
        }
    }

    private void StepZoom(float delta)
    {
        _fitWidth = false;
        _zoomScale = Math.Clamp(_zoomScale + delta, 0.55f, 2.25f);
        _suppressZoomEvent = true;
        try
        {
            int pct = (int)Math.Round(_zoomScale * 100f);
            string label = $"{pct}%";
            int idx = _cmbZoom.Items.IndexOf(label);
            if (idx >= 0)
            {
                _cmbZoom.SelectedIndex = idx;
            }
        }
        finally
        {
            _suppressZoomEvent = false;
        }

        _canvas.SetTicket(_currentModel, _zoomScale);
    }

    private void ApplyZoomSelection()
    {
        if (_suppressZoomEvent)
        {
            return;
        }

        string selected = _cmbZoom.SelectedItem?.ToString() ?? "Ajustar Ancho";
        if (selected == "Ajustar Ancho")
        {
            _fitWidth = true;
            RecalculateFitZoom();
            return;
        }

        _fitWidth = false;
        if (selected == "Página Completa")
        {
            float availW = Math.Max(300f, _canvas.ClientSize.Width - 40f);
            float availH = Math.Max(300f, _canvas.ClientSize.Height - 40f);
            _zoomScale = Math.Clamp(Math.Min(availW / TicketPesajeVisualRenderer.PageWidthPt, availH / TicketPesajeVisualRenderer.PageHeightPt), 0.55f, 2.25f);
        }
        else if (int.TryParse(selected.TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pct))
        {
            _zoomScale = Math.Clamp(pct / 100f, 0.55f, 2.25f);
        }

        _canvas.SetTicket(_currentModel, _zoomScale);
    }

    private void RecalculateFitZoom()
    {
        float availW = Math.Max(360f, _canvas.ClientSize.Width - 44f);
        _zoomScale = Math.Clamp(availW / TicketPesajeVisualRenderer.PageWidthPt, 0.65f, 1.50f);
        _canvas.SetTicket(_currentModel, _zoomScale);
    }

    private void UpdateActionState()
    {
        bool hasTicket = _currentModel is not null;
        bool hasPdf = hasTicket && _currentPdfBytes.Length > 0;
        _btnGuardarPdf.Enabled = hasPdf;
        _btnAbrirExterno.Enabled = hasPdf;
        _btnImprimir.Enabled = hasTicket;
    }

    private async Task SavePdfAsync()
    {
        if (_currentPesaje is null || _currentModel is null || _currentPdfBytes.Length == 0)
        {
            return;
        }

        string safeFolio = string.Concat(_currentModel.FolioTexto.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        using SaveFileDialog sfd = new()
        {
            Title = "Guardar Ticket de Pesaje en PDF",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"Ticket_Pesaje_Folio_{safeFolio}_{DateTime.Now:yyyyMMdd}.pdf"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            string saved = await _app.ExportTicketPdfAsync(sfd.FileName, _currentPesaje);
            _lblStatus.Text = $"PDF guardado correctamente en: {saved}";
            DialogResult openNow = MessageBox.Show(
                this,
                $"Ticket Folio {_currentModel.FolioTexto} exportado en PDF correctamente:\n{saved}\n\n¿Desea abrir el archivo PDF ahora?",
                "Ticket PDF Exportado",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (openNow == DialogResult.Yes)
            {
                LaunchPdfFile(saved);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo guardar el archivo PDF:\n{ex.Message}", "Error al Exportar PDF", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenExternalPdf()
    {
        if (_currentModel is null || _currentPdfBytes.Length == 0)
        {
            return;
        }

        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "GestionScrap_TicketsPdf");
            Directory.CreateDirectory(dir);
            string safeFolio = string.Concat(_currentModel.FolioTexto.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
            string tmpPath = Path.Combine(dir, $"Ticket_Folio_{safeFolio}_{DateTime.Now:HHmmss}.pdf");
            File.WriteAllBytes(tmpPath, _currentPdfBytes);
            LaunchPdfFile(tmpPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo abrir el visor PDF externo:\n{ex.Message}", "Visor Externo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void LaunchPdfFile(string filePath)
    {
        Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
    }

    private void PrintTicket()
    {
        if (_currentModel is null)
        {
            return;
        }

        try
        {
            using PrintDocument doc = new()
            {
                DocumentName = $"Ticket Pesaje Folio {_currentModel.FolioTexto}"
            };
            doc.PrintPage += (_, e) =>
            {
                if (e.Graphics is not null)
                {
                    RectangleF bounds = e.PageBounds;
                    TicketPesajeVisualRenderer.Render(e.Graphics, bounds, _currentModel);
                }
                e.HasMorePages = false;
            };

            using PrintDialog pd = new()
            {
                Document = doc,
                AllowSomePages = false,
                UseEXDialog = true
            };
            if (pd.ShowDialog(this) == DialogResult.OK)
            {
                doc.Print();
                _lblStatus.Text = $"Ticket Folio {_currentModel.FolioTexto} enviado a impresión.";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No se pudo completar la impresión del ticket:\n{ex.Message}", "Error de Impresión", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class PdfPreviewCanvas : Panel
    {
        private TicketPesajePdfModel? _model;
        private float _scale = 1.0f;

        public event Action<float>? ZoomRequested;

        public PdfPreviewCanvas()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            BackColor = Color.FromArgb(51, 65, 85);
            ResizeRedraw = true;
        }

        public void SetTicket(TicketPesajePdfModel? model, float scale)
        {
            _model = model;
            _scale = Math.Clamp(scale, 0.45f, 2.50f);
            UpdateScrollCanvas();
            Invalidate();
        }

        private void UpdateScrollCanvas()
        {
            if (_model is null)
            {
                AutoScrollMinSize = Size.Empty;
                return;
            }

            int pageW = (int)Math.Ceiling(TicketPesajeVisualRenderer.PageWidthPt * _scale);
            int pageH = (int)Math.Ceiling(TicketPesajeVisualRenderer.PageHeightPt * _scale);
            AutoScrollMinSize = new Size(pageW + 32, pageH + 32);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (ModifierKeys.HasFlag(Keys.Control))
            {
                ZoomRequested?.Invoke(e.Delta > 0 ? 0.12f : -0.12f);
                return;
            }

            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            if (_model is null)
            {
                using StringFormat sf = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using SolidBrush b = new(Color.FromArgb(203, 213, 225));
                e.Graphics.DrawString("Ingrese un Folio y presione 'Buscar Folio' para visualizar el Ticket en PDF.", AppTheme.FontSection, b, ClientRectangle, sf);
                return;
            }

            float pageW = TicketPesajeVisualRenderer.PageWidthPt * _scale;
            float pageH = TicketPesajeVisualRenderer.PageHeightPt * _scale;
            float startX = Math.Max(16f, (ClientSize.Width - pageW) / 2f) + AutoScrollPosition.X;
            float startY = 16f + AutoScrollPosition.Y;

            using (SolidBrush shadow = new(Color.FromArgb(95, 15, 23, 42)))
            {
                e.Graphics.FillRectangle(shadow, startX + 5f, startY + 6f, pageW, pageH);
            }

            RectangleF pageRect = new(startX, startY, pageW, pageH);
            TicketPesajeVisualRenderer.Render(e.Graphics, pageRect, _model);

            using Pen pageBorder = new(Color.FromArgb(148, 163, 184), 1f);
            e.Graphics.DrawRectangle(pageBorder, pageRect.X, pageRect.Y, pageRect.Width, pageRect.Height);
        }
    }
}
