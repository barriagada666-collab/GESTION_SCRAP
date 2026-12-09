using System.Globalization;
using GestionScrap.Application.DTOs;
using GestionScrap.Application.Services;
using GestionScrap.Desktop.Controls;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;

namespace GestionScrap.Desktop.Forms.Dialogs;

/// <summary>
/// Ventana modal de Previsualización y Prueba Previa (Dry-Run) antes de crear o completar
/// un pesaje industrial en BD SQLite y BD Firebird. Muestra folio proyectado, pruebas transaccionales
/// con ROLLBACK, verificación de colisiones/catálogos y vista previa visual 1:1 del Ticket de Pesaje.
/// </summary>
public sealed class PesajePreCreatePreviewDialog : Form
{
    private readonly EnterpriseApplicationService _enterprise;
    private readonly PesajeRegistroRequestDto _baseRequest;
    private readonly FirebirdWriteOperation _operation;
    private readonly long? _existingPesajeId;
    private readonly int? _segundaMedicionKg;
    private readonly DateOnly? _fechaSalida;
    private readonly TimeOnly? _horaSalida;
    private readonly string? _observacion2Paso;
    private readonly bool _autoRunProbeOnShown;
    private readonly ToolTip _tip = new();

    private readonly Label _lblBannerTitle = new();
    private readonly Label _lblBannerFolio = new();
    private readonly Label _lblSqliteInfo = new();
    private readonly Label _lblFirebirdInfo = new();
    private readonly Label _lblImpactoInfo = new();
    private readonly CheckBox _chkSyncFirebird = new();
    private readonly Button _btnProbarAhora;
    private readonly DoubleBufferedDataGridView _dgvChecks = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = false };
    private readonly TicketPdfPreviewCanvas _canvas = new("Ejecutando prueba previa y generando vista previa del Ticket...");
    private readonly TicketDisplayOptionsBar _optionsBar = new();
    private readonly Label _lblStatus = new();
    private TicketDisplayOptions _displayOptions;

    private readonly Button _btnVolver;
    private readonly Button _btnReintentar;
    private readonly Button _btnConfirmar;

    private bool _isRunningProbe;
    private bool _suppressCheckEvent;

    public PesajePreCreatePreviewDto? LastPreview { get; private set; }
    public bool SincronizarConFirebirdFinal => _chkSyncFirebird.Checked;

    public PesajePreCreatePreviewDialog(
        EnterpriseApplicationService enterprise,
        PesajeRegistroRequestDto request,
        FirebirdWriteOperation operation,
        long? existingPesajeId = null,
        int? segundaMedicionKg = null,
        DateOnly? fechaSalida = null,
        TimeOnly? horaSalida = null,
        string? observacion2Paso = null,
        bool autoRunProbeOnShown = true)
    {
        _enterprise = enterprise;
        _baseRequest = request;
        _operation = operation;
        _existingPesajeId = existingPesajeId;
        _segundaMedicionKg = segundaMedicionKg;
        _fechaSalida = fechaSalida;
        _horaSalida = horaSalida;
        _observacion2Paso = observacion2Paso;
        _autoRunProbeOnShown = autoRunProbeOnShown;
        _displayOptions = _enterprise.GetTicketDisplayOptions();

        Text = "Previsualización y Prueba Previa · SQLite + Firebird";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1060, 700);
        MinimumSize = new Size(920, 580);
        BackColor = AppTheme.CanvasLight;
        Icon = AppTheme.LoadAppIcon();
        KeyPreview = true;

        // 1. Cabecera Corporativa
        Panel header = new()
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = AppTheme.HeaderDark,
            Padding = new Padding(16, 8, 16, 8)
        };
        header.Paint += (_, e) =>
        {
            using Pen gold = new(AppTheme.AccentGold, 2f);
            e.Graphics.DrawLine(gold, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        _lblBannerTitle.Text = "PREVISUALIZACIÓN Y PRUEBA ANTES DE CREAR (BD SQLITE + BD FIREBIRD)";
        _lblBannerTitle.Font = AppTheme.FontSection;
        _lblBannerTitle.ForeColor = Color.White;
        _lblBannerTitle.Dock = DockStyle.Fill;
        _lblBannerTitle.TextAlign = ContentAlignment.MiddleLeft;
        _lblBannerTitle.AutoEllipsis = true;
        _lblBannerTitle.UseMnemonic = false;

        _lblBannerFolio.Text = request.Folio > 0 ? $"FOLIO #{request.Folio}" : "FOLIO SINCRONIZADO (...)";
        _lblBannerFolio.Font = AppTheme.FontBodyBold;
        _lblBannerFolio.ForeColor = AppTheme.AccentGold;
        _lblBannerFolio.Dock = DockStyle.Right;
        _lblBannerFolio.Width = 280;
        _lblBannerFolio.TextAlign = ContentAlignment.MiddleRight;
        _lblBannerFolio.UseMnemonic = false;
        header.Controls.Add(_lblBannerTitle);
        header.Controls.Add(_lblBannerFolio);

        // 2. Panel Izquierdo: Tarjetas de Folio + Prueba Dry-Run
        Panel leftPane = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 6, 8),
            BackColor = AppTheme.CanvasLight
        };

        Panel summaryCard = new()
        {
            Dock = DockStyle.Top,
            Height = 148,
            BackColor = AppTheme.CardSurface,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 8)
        };
        AppTheme.StyleCorporateCard(summaryCard, AppTheme.AccentBlue, null, AppTheme.CardBorder);

        TableLayoutPanel cardsGrid = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        cardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3F));
        cardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3F));
        cardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.4F));

        ConfigureInfoLabel(_lblSqliteInfo, $"BD Local SQLite: Pendiente de prueba · Planta {request.Planta.ToShortTitle()}");
        ConfigureInfoLabel(_lblFirebirdInfo, "BD Remota Firebird: Pendiente de conexión y prueba...");
        ConfigureInfoLabel(_lblImpactoInfo, "Inventario y Tolerancia: Pendiente de cálculo...");

        cardsGrid.Controls.Add(_lblSqliteInfo, 0, 0);
        cardsGrid.Controls.Add(_lblFirebirdInfo, 0, 1);
        cardsGrid.Controls.Add(_lblImpactoInfo, 0, 2);
        summaryCard.Controls.Add(cardsGrid);

        _chkSyncFirebird.Text = "Sincronizar también en BD Firebird (recomendado)";
        _chkSyncFirebird.Font = AppTheme.FontBodyBold;
        _chkSyncFirebird.ForeColor = AppTheme.TextPrimary;
        _chkSyncFirebird.AutoSize = true;
        _chkSyncFirebird.Margin = new Padding(0, 6, 10, 4);
        _suppressCheckEvent = true;
        _chkSyncFirebird.Checked = request.SincronizarConFirebird;
        _suppressCheckEvent = false;
        _chkSyncFirebird.CheckedChanged += async (_, _) =>
        {
            if (!_suppressCheckEvent && Visible)
            {
                await RunProbeAsync();
            }
        };

        _btnProbarAhora = AppTheme.CreateButton(
            "Probar en BDs (Dry-Run)",
            IconKind.Search,
            ButtonVariant.Primary,
            async (_, _) => await RunProbeAsync(),
            "Ejecuta la prueba transaccional con ROLLBACK en SQLite y Firebird verificando folio y escritura",
            _tip,
            0,
            30,
            AppTheme.FontButtonCompact);

        Panel actionBar = UiHelpers.BuildAutoFilterCard(
            UiHelpers.CreateFilterRow(_chkSyncFirebird, _btnProbarAhora));

        Panel checksCard = new()
        {
            Dock = DockStyle.Fill,
            BackColor = AppTheme.CardSurface,
            Padding = new Padding(8)
        };
        AppTheme.StyleCorporateCard(checksCard, AppTheme.SidebarDark, null, AppTheme.CardBorder);
        Label lblChecksHdr = new()
        {
            Text = "Resultado de Pruebas Previas (Dry-Run sin escritura definitiva)",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.SidebarDark,
            Dock = DockStyle.Top,
            Height = 22,
            UseMnemonic = false
        };

        AppTheme.StyleDataGridView(_dgvChecks);
        _dgvChecks.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Estado", nameof(FirebirdPreflightCheckItem.EstadoTexto), 64),
            UiHelpers.AddTextCol("Verificación", nameof(FirebirdPreflightCheckItem.Etapa), 155),
            UiHelpers.AddTextCol("Destino", nameof(FirebirdPreflightCheckItem.Destino), 125),
            UiHelpers.AddTextCol("Detalle", nameof(FirebirdPreflightCheckItem.Detalle), 240)
        ]);
        _dgvChecks.CellFormatting += OnChecksCellFormatting;
        checksCard.Controls.Add(_dgvChecks);
        checksCard.Controls.Add(lblChecksHdr);

        leftPane.Controls.Add(checksCard);
        leftPane.Controls.Add(actionBar);
        leftPane.Controls.Add(summaryCard);

        // 3. Panel Derecho: Previsualización Visual del Ticket con el Folio Proyectado
        Panel rightPane = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(6, 10, 12, 8),
            BackColor = AppTheme.CanvasLight
        };
        Panel previewCard = new()
        {
            Dock = DockStyle.Fill,
            BackColor = AppTheme.CardSurface,
            Padding = new Padding(8)
        };
        AppTheme.StyleCorporateCard(previewCard, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        Label lblTicketHdr = new()
        {
            Text = "Previsualización del Ticket de Pesaje (Folio y Pesos antes de confirmar)",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.AccentBlue,
            Dock = DockStyle.Top,
            Height = 22,
            UseMnemonic = false
        };
        _canvas.Dock = DockStyle.Fill;
        _canvas.SizeChanged += (_, _) => RenderCanvasWithFit();
        _optionsBar.LoadFromOptions(_displayOptions);
        _optionsBar.OptionsChanged += (_, _) =>
        {
            _displayOptions = _optionsBar.BuildOptions();
            _enterprise.SaveTicketDisplayOptions(_displayOptions);
            if (LastPreview?.TicketPreview is not null)
            {
                LastPreview = LastPreview with { TicketPreview = LastPreview.TicketPreview with { DisplayOptions = _displayOptions.Clone() } };
                RenderCanvasWithFit();
            }
        };

        previewCard.Controls.Add(_canvas);
        previewCard.Controls.Add(_optionsBar);
        previewCard.Controls.Add(lblTicketHdr);
        rightPane.Controls.Add(previewCard);

        SplitContainer split = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6
        };
        UiHelpers.ConfigureSplitter(split, 0.54, 430, 350);
        split.Panel1.Controls.Add(leftPane);
        split.Panel2.Controls.Add(rightPane);

        // 4. Barra de Estado y Pie con Botones
        _lblStatus.Dock = DockStyle.Bottom;
        _lblStatus.Height = 26;
        _lblStatus.Padding = new Padding(14, 0, 14, 0);
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.BackColor = Color.FromArgb(226, 232, 240);
        _lblStatus.ForeColor = AppTheme.TextPrimary;
        _lblStatus.Font = AppTheme.FontSmallBold;
        _lblStatus.Text = "Listo para ejecutar prueba previa en SQLite y Firebird.";
        _lblStatus.UseMnemonic = false;

        _btnVolver = AppTheme.CreateButton("Volver a Editar", IconKind.Close, ButtonVariant.Secondary, null, "Regresa al editor sin grabar ningún registro", _tip, 0, 34);
        _btnVolver.DialogResult = DialogResult.Cancel;

        _btnReintentar = AppTheme.CreateButton("Reintentar Prueba", IconKind.Refresh, ButtonVariant.Gold,
            async (_, _) => await RunProbeAsync(), "Reejecutar verificación de conectividad, folios y Dry-Run", _tip, 0, 34);

        string confirmLabel = operation switch
        {
            FirebirdWriteOperation.CreatePendingTwoStep => "Confirmar 1ª Medición",
            FirebirdWriteOperation.CompletePendingTwoStep => "Confirmar 2ª Medición",
            FirebirdWriteOperation.UpdateExisting => "Confirmar Corrección",
            _ => "Confirmar y Crear en BDs"
        };
        _btnConfirmar = AppTheme.CreateButton(confirmLabel, IconKind.Check, ButtonVariant.Success,
            (_, _) => OnConfirm(), "Aplica la escritura definitiva en SQLite y Firebird avanzando ambos folios", _tip, 0, 34);

        Panel footer = AppTheme.CreateDialogFooter(_btnVolver, _btnReintentar, _btnConfirmar);

        Controls.Add(split);
        Controls.Add(_lblStatus);
        Controls.Add(footer);
        Controls.Add(header);

        AcceptButton = _btnConfirmar;
        CancelButton = _btnVolver;

        Shown += async (_, _) =>
        {
            if (_autoRunProbeOnShown)
            {
                await RunProbeAsync();
            }
        };
    }

    private static void ConfigureInfoLabel(Label lbl, string initialText)
    {
        lbl.Text = initialText;
        lbl.Font = AppTheme.FontSmallBold;
        lbl.ForeColor = AppTheme.TextPrimary;
        lbl.Dock = DockStyle.Fill;
        lbl.TextAlign = ContentAlignment.MiddleLeft;
        lbl.AutoEllipsis = true;
        lbl.UseMnemonic = false;
    }

    private async Task RunProbeAsync()
    {
        if (_isRunningProbe)
        {
            return;
        }

        _isRunningProbe = true;
        _btnConfirmar.Enabled = false;
        _btnProbarAhora.Enabled = false;
        _btnReintentar.Enabled = false;
        _lblStatus.Text = "Ejecutando prueba Dry-Run en SQLite WAL y Firebird remoto...";
        _lblStatus.ForeColor = AppTheme.AccentBlue;
        UseWaitCursor = true;

        try
        {
            PesajeRegistroRequestDto probeReq = CloneWithSyncFlag(_baseRequest, _chkSyncFirebird.Checked);
            PesajePreCreatePreviewDto preview = await _enterprise.PreviewPesajeWithDualProbeAsync(
                probeReq,
                _operation,
                _existingPesajeId,
                _segundaMedicionKg,
                _fechaSalida,
                _horaSalida,
                _observacion2Paso);

            LastPreview = preview.TicketPreview is not null
                ? preview with { TicketPreview = preview.TicketPreview with { DisplayOptions = _displayOptions.Clone() } }
                : preview;
            ApplyPreviewResult(LastPreview);
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Error al ejecutar prueba previa: {ex.Message}";
            _lblStatus.ForeColor = AppTheme.AccentRed;
            _btnConfirmar.Enabled = false;
        }
        finally
        {
            UseWaitCursor = false;
            _btnProbarAhora.Enabled = true;
            _btnReintentar.Enabled = true;
            _isRunningProbe = false;
        }
    }

    private void ApplyPreviewResult(PesajePreCreatePreviewDto p)
    {
        CultureInfo esCl = UiHelpers.EsCl;
        _lblBannerFolio.Text = string.Create(esCl, $"FOLIO #{p.SynchronizedAssignedFolio}  ->  POST #{p.SynchronizedPostFolio}");
        _lblSqliteInfo.Text = string.Create(esCl,
            $"SQLite ({p.ProposedPesaje.Planta.ToShortTitle()}): MAX={p.SqliteCurrentMaxFolio} · Graba Folio #{p.SynchronizedAssignedFolio} · Siguiente Post=#{p.SynchronizedPostFolio} · Prueba={(p.SqliteDryRunPassed ? "OK" : "ERROR")}");

        if (!p.FirebirdConfigured)
        {
            _lblFirebirdInfo.Text = "Firebird: Endpoint no configurado (operación local SQLite).";
            _lblFirebirdInfo.ForeColor = AppTheme.TextSecondary;
        }
        else if (!_chkSyncFirebird.Checked)
        {
            _lblFirebirdInfo.Text = $"Firebird ({p.FirebirdEndpointResumen}): Desactivado manualmente para este registro.";
            _lblFirebirdInfo.ForeColor = AppTheme.AccentAmber;
        }
        else if (p.FirebirdDryRunPassed)
        {
            _lblFirebirdInfo.Text = string.Create(esCl,
                $"Firebird ({p.FirebirdTargetTable}): MAX={p.FirebirdCurrentMaxFolio} · Sig={p.FirebirdNextFolio} · Graba #{p.SynchronizedAssignedFolio} · Post=#{p.SynchronizedPostFolio} · Prueba=OK");
            _lblFirebirdInfo.ForeColor = AppTheme.AccentEmerald;
        }
        else
        {
            _lblFirebirdInfo.Text = $"Firebird ({p.FirebirdEndpointResumen}): SIN CONEXIÓN O ERROR DE PRUEBA";
            _lblFirebirdInfo.ForeColor = AppTheme.AccentRed;
        }

        _lblImpactoInfo.Text = $"Inventario: {p.InventoryImpactResumen} | {p.ToleranceResumen}";
        _lblImpactoInfo.ForeColor = AppTheme.TextPrimary;

        _dgvChecks.DataSource = null;
        _dgvChecks.DataSource = p.Checks;

        RenderCanvasWithFit();

        _btnConfirmar.Enabled = p.ReadyToCommitDualSync;
        _lblStatus.Text = p.SummaryMessage;
        _lblStatus.ForeColor = p.ReadyToCommitDualSync ? AppTheme.AccentEmerald : AppTheme.AccentRed;
    }

    private void RenderCanvasWithFit()
    {
        if (LastPreview?.TicketPreview is null)
        {
            _canvas.SetTicket(null, 1.0f);
            return;
        }

        float avail = Math.Max(260f, _canvas.ClientSize.Width - 36f);
        float fitScale = Math.Clamp(avail / TicketPesajeVisualRenderer.PageWidthPt, 0.45f, 1.35f);
        _canvas.SetTicket(LastPreview.TicketPreview, fitScale);
    }

    private void OnConfirm()
    {
        if (LastPreview is null)
        {
            MessageBox.Show(this, "Ejecute primero 'Probar en BDs (Dry-Run)' antes de confirmar.", "Prueba Requerida", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!LastPreview.ReadyToCommitDualSync)
        {
            MessageBox.Show(
                this,
                "Las pruebas previas detectaron errores o falta de conexión con Firebird. Corrija o reintente la prueba antes de grabar.",
                "Validación Dual SQLite + Firebird",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void OnChecksCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _dgvChecks.Rows.Count)
        {
            return;
        }

        if (_dgvChecks.Rows[e.RowIndex].DataBoundItem is not FirebirdPreflightCheckItem item)
        {
            return;
        }

        if (e.ColumnIndex == 0 && e.CellStyle is not null)
        {
            e.CellStyle.Font = AppTheme.FontSmallBold;
            e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            e.CellStyle.ForeColor = !item.Exitoso
                ? AppTheme.AccentRed
                : item.Advertencia ? AppTheme.AccentAmber : AppTheme.AccentEmerald;
        }
    }

    private static PesajeRegistroRequestDto CloneWithSyncFlag(PesajeRegistroRequestDto src, bool syncFb) => new()
    {
        Id = src.Id,
        Folio = src.Folio,
        FolioCodigo = src.FolioCodigo,
        Planta = src.Planta,
        TipoPesaje = src.TipoPesaje,
        TipoPesajeConfigId = src.TipoPesajeConfigId,
        Patente = src.Patente,
        Acoplado = src.Acoplado,
        PesoBruto = src.PesoBruto,
        PesoTara = src.PesoTara,
        PesoNetoManual = src.PesoNetoManual,
        PrimeraMedicionKg = src.PrimeraMedicionKg,
        PesoEsperadoKg = src.PesoEsperadoKg,
        UnidadMedida = src.UnidadMedida,
        CodProducto = src.CodProducto,
        RutEntidad = src.RutEntidad,
        NombreEntidad = src.NombreEntidad,
        Origen = src.Origen,
        Destino = src.Destino,
        GuiaDespacho = src.GuiaDespacho,
        Chofer = src.Chofer,
        Transportista = src.Transportista,
        Bascula = src.Bascula,
        Operador = src.Operador,
        FechaIngreso = src.FechaIngreso,
        HoraIngreso = src.HoraIngreso,
        FechaSalida = src.FechaSalida,
        HoraSalida = src.HoraSalida,
        OperacionId = src.OperacionId,
        Observacion = src.Observacion,
        AjusteManualAutorizado = src.AjusteManualAutorizado,
        AutorizacionExcepcionTolerancia = src.AutorizacionExcepcionTolerancia,
        MotivoAjuste = src.MotivoAjuste,
        SincronizarConFirebird = syncFb
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }
}
