using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Pdf;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Desktop.Controls;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>
/// Diálogo de verificación previa Dry-Run (ROLLBACK real en Firebird) + Vista Previa 1:1 del Ticket
/// antes de confirmar el INSERT o UPDATE definitivo en la base remota.
/// </summary>
public sealed class DryRunConfirmDialog : Form
{
    private readonly IFirebirdTicketRepository _repo;
    private readonly FirebirdEndpointConfig _endpoint;
    private readonly TicketDraftInput _draft;
    private TicketPdfDocumentModel _ticketModel;
    private readonly TicketDisplayOptionsPanel _optionsPanel = new();
    private readonly Action<TicketDisplayOptions>? _onOptionsChanged;
    private readonly ToolTip _tip = new();

    private readonly DoubleBufferedGrid _dgvChecks = new() { Dock = DockStyle.Fill };
    private readonly TicketCanvasPanel _canvas = new() { Dock = DockStyle.Fill };
    private readonly Label _lblBanner = new() { Dock = DockStyle.Fill, Font = AppTheme.FontSection, ForeColor = Color.White, Padding = new Padding(14, 0, 14, 0), TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _lblFolioCard = new() { Dock = DockStyle.Fill, Font = AppTheme.FontSmall, ForeColor = AppTheme.TextPrimary, Padding = new Padding(10, 6, 10, 6) };
    private readonly Button _btnRetry;
    private readonly Button _btnConfirm;
    private readonly Button _btnCancel;

    private DryRunExecutionResult? _lastResult;
    private readonly bool _confirmOnlyMode;

    public DryRunConfirmDialog(
        IFirebirdTicketRepository repo,
        FirebirdEndpointConfig endpoint,
        TicketDraftInput draft,
        BasculaHeaderInfo? bascula,
        bool testOnly = false,
        TicketDisplayOptions? displayOptions = null,
        Action<TicketDisplayOptions>? onOptionsChanged = null)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _draft = draft ?? throw new ArgumentNullException(nameof(draft));
        _confirmOnlyMode = !testOnly;
        _onOptionsChanged = onOptionsChanged;

        TicketDisplayOptions opts = (displayOptions ?? TicketDisplayOptions.CreateAllVisible()).Clone();
        TicketPesajeRecord previewRecord = TicketTemplateCloner.ToPreviewRecord(_draft, _endpoint.Plant, _endpoint.SchemaKind, bascula);
        _ticketModel = TicketPdfDocumentModel.FromRecord(previewRecord, "FirebirdDirecto", opts);

        Text = testOnly
            ? $"Prueba Previa Dry-Run (ROLLBACK) · Folio {_draft.Folio:D6}"
            : $"Confirmar y Probar en Firebird · Folio {_draft.Folio:D6}";
        Icon = AppTheme.LoadAppIcon();
        Width = 1120;
        Height = 760;
        MinimumSize = new Size(920, 620);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;

        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = AppTheme.HeaderEmerald };
        header.Paint += (_, e) =>
        {
            using SolidBrush gold = new(AppTheme.AccentGold);
            e.Graphics.FillRectangle(gold, 0, header.Height - 2, header.Width, 2);
        };
        header.Controls.Add(_lblBanner);

        SplitContainer split = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6
        };

        Panel leftPane = new() { Dock = DockStyle.Fill, Padding = new Padding(12), BackColor = AppTheme.CanvasLight };
        Panel cardFolio = new()
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(6, 4, 6, 4)
        };
        AppTheme.StyleCorporateCard(cardFolio, null, AppTheme.AccentBlue, AppTheme.CardBorder);
        cardFolio.Controls.Add(_lblFolioCard);

        Panel gridHost = new() { Dock = DockStyle.Fill, Padding = new Padding(4, 6, 4, 4) };
        ConfigureGrid();
        AppTheme.StyleCorporateGridHost(gridHost, _dgvChecks, AppTheme.AccentBlue, AppTheme.CardBorder);
        gridHost.Controls.Add(_dgvChecks);

        Panel gridMargin = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
        gridMargin.Controls.Add(gridHost);

        leftPane.Controls.Add(gridMargin);
        leftPane.Controls.Add(cardFolio);
        split.Panel1.Controls.Add(leftPane);

        Panel rightPane = new() { Dock = DockStyle.Fill, Padding = new Padding(10), BackColor = AppTheme.CanvasLight };
        Label lblPrevHdr = new()
        {
            Dock = DockStyle.Top,
            Height = 28,
            Text = $"Vista Previa 1:1 del Ticket · Folio {_ticketModel.FolioTexto}",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.HeaderDark,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _optionsPanel.LoadFromOptions(opts);
        _optionsPanel.OptionsChanged += (_, _) =>
        {
            TicketDisplayOptions updated = _optionsPanel.BuildOptions();
            _ticketModel = _ticketModel with { DisplayOptions = updated };
            _canvas.SetTicket(_ticketModel);
            _onOptionsChanged?.Invoke(updated.Clone());
        };

        rightPane.Controls.Add(_canvas);
        rightPane.Controls.Add(_optionsPanel);
        rightPane.Controls.Add(lblPrevHdr);
        split.Panel2.Controls.Add(rightPane);

        Panel footer = new() { Dock = DockStyle.Bottom, Height = 56, BackColor = Color.White, Padding = new Padding(14, 10, 14, 10) };
        footer.Paint += (_, e) =>
        {
            using Pen p = new(AppTheme.CardBorder, 1f);
            e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
        };

        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        _btnConfirm = AppTheme.CreateButton("Confirmar y Grabar en Firebird", IconKind.Save, AppTheme.ButtonVariant.Success, (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        }, "Aplicar escritura definitiva y actualizar correlativo en Firebird", _tip, 220, 34);
        _btnRetry = AppTheme.CreateButton("Probar Dry-Run (ROLLBACK)", IconKind.Play, AppTheme.ButtonVariant.Primary, (_, _) => _ = RunProbeAsync(), "Ejecutar transacción real en Firebird con ROLLBACK inmediato (0 filas grabadas)", _tip, 185, 34);
        _btnCancel = AppTheme.CreateButton(testOnly ? "Cerrar" : "Cancelar", IconKind.Close, AppTheme.ButtonVariant.Secondary, (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }, "Cerrar sin grabar cambios", _tip, 95, 34);

        _btnConfirm.Visible = _confirmOnlyMode;
        _btnConfirm.Enabled = false;

        flow.Controls.AddRange([_btnCancel, _btnRetry, _btnConfirm]);
        footer.Controls.Add(flow);

        Controls.Add(split);
        Controls.Add(header);
        Controls.Add(footer);

        _canvas.SetTicket(_ticketModel);
        Load += (_, _) =>
        {
            PerformLayout();
            if (split.Width > 740)
            {
                split.Panel1MinSize = 360;
                split.Panel2MinSize = 360;
                split.SplitterDistance = (int)(split.Width * 0.52);
            }
        };

        Shown += (_, _) =>
        {
            _canvas.FitWidth();
            _ = RunProbeAsync();
        };
    }

    public DryRunExecutionResult? LastResult => _lastResult;

    private void ConfigureGrid()
    {
        AppTheme.StyleDataGridView(_dgvChecks);
        _dgvChecks.AutoGenerateColumns = false;
        _dgvChecks.Columns.Add(new DataGridViewTextBoxColumn { Name = "Paso", HeaderText = "Verificación", DataPropertyName = "Paso", FillWeight = 24 });
        _dgvChecks.Columns.Add(new DataGridViewTextBoxColumn { Name = "Estado", HeaderText = "Estado", DataPropertyName = "Estado", FillWeight = 14 });
        _dgvChecks.Columns.Add(new DataGridViewTextBoxColumn { Name = "Detalle", HeaderText = "Resultado Transaccional Firebird", DataPropertyName = "Detalle", FillWeight = 62 });
    }

    private async Task RunProbeAsync()
    {
        if (IsDisposed) return;

        _btnRetry.Enabled = false;
        _btnConfirm.Enabled = false;
        _lblBanner.Text = $"Ejecutando prueba Dry-Run (ROLLBACK) contra {_endpoint.Nombre}...";
        UseWaitCursor = true;

        try
        {
            DryRunExecutionResult result = await _repo.DryRunSaveTicketAsync(_endpoint, _draft).ConfigureAwait(true);
            if (IsDisposed) return;

            _lastResult = result;
            var rows = result.Checks.Select(c => new
            {
                c.Paso,
                Estado = !c.Ok ? "ERROR" : c.Advertencia ? "AVISO" : "OK",
                c.Detalle
            }).ToList();

            _dgvChecks.DataSource = rows;
            foreach (DataGridViewRow r in _dgvChecks.Rows)
            {
                string st = r.Cells["Estado"].Value?.ToString() ?? string.Empty;
                r.Cells["Estado"].Style.ForeColor = st == "OK" ? AppTheme.AccentEmerald : st == "AVISO" ? AppTheme.AccentAmber : AppTheme.AccentRed;
                r.Cells["Estado"].Style.Font = AppTheme.FontSmallBold;
            }

            _lblBanner.Text = result.Passed
                ? $"PRUEBA DRY-RUN EXITOSA · Base {result.SchemaName} · {result.TargetTable} (0 filas escritas)"
                : $"PRUEBA DRY-RUN CON OBSERVACIONES / BLOQUEO · {result.SummaryMessage}";
            _lblBanner.Parent!.BackColor = result.Passed ? AppTheme.HeaderEmerald : AppTheme.AccentRed;

            _lblFolioCard.Text =
                $"Planta / Destino : {_endpoint.Nombre}  ({_endpoint.ServidorIp}:{_endpoint.Puerto})\r\n" +
                $"Folio Asignado   : {result.FolioEvaluado:D6}   ·   Correlativo Actual: {result.CounterActual}   ->   Próximo Tras Grabar: {result.CounterSiguienteProyectado}\r\n" +
                $"Tabla Destino    : {result.TargetTable}   ·   Estado Prueba: {(result.Passed ? "LISTO PARA GRABAR" : "CORREGIR ANTES DE GRABAR")}";

            _btnConfirm.Enabled = _confirmOnlyMode && result.Passed;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _lblBanner.Text = $"Error inesperado en prueba Firebird: {ex.Message}";
                _lblBanner.Parent!.BackColor = AppTheme.AccentRed;
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                UseWaitCursor = false;
                _btnRetry.Enabled = true;
            }
        }
    }
}
