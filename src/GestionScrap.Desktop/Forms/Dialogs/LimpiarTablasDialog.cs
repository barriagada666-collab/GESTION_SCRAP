using GestionScrap.Application.Services;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;

namespace GestionScrap.Desktop.Forms.Dialogs;

/// <summary>
/// Diálogo de confirmación segura para limpiar tablas operacionales SQLite antes de reimportar desde cero o purgar registros.
/// </summary>
public sealed class LimpiarTablasDialog : Form
{
    private readonly ScrapApplicationService _app;
    private readonly Planta? _planta;
    private readonly bool _isPreImportClean;
    private readonly ToolTip _toolTip = new();
    private readonly RadioButton _rbPlantaActual = new();
    private readonly RadioButton _rbTodosPesajes = new();
    private readonly RadioButton _rbBaseCompleta = new();
    private readonly TextBox _txtConfirm = new();

    public int PurgedCount { get; private set; }
    public SqliteCleanResult? CleanResult { get; private set; }
    public string ConfirmationText => _txtConfirm.Text.Trim();

    public SqliteCleanScope SelectedScope =>
        _rbBaseCompleta.Checked ? SqliteCleanScope.BaseOperacionalCompleta :
        _rbPlantaActual.Visible && _rbPlantaActual.Checked ? SqliteCleanScope.SoloPesajesPlantaActual :
        SqliteCleanScope.TodosLosPesajes;

    public LimpiarTablasDialog(
        ScrapApplicationService app,
        Planta? defaultPlanta = null,
        bool showPlantaOption = false,
        bool isPreImportClean = false,
        string? importSummaryBanner = null)
    {
        _app = app;
        _planta = defaultPlanta;
        _isPreImportClean = isPreImportClean;

        Text = isPreImportClean
            ? "Limpiar SQLite e Importar desde Cero"
            : "Limpieza y Purga Controlada de SQLite";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(585, showPlantaOption && defaultPlanta.HasValue ? 430 : 395);
        BackColor = AppTheme.CanvasLight;
        Icon = AppTheme.LoadAppIcon();

        TableLayoutPanel body = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(16, 14, 16, 10),
            BackColor = AppTheme.CanvasLight
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        Panel warnBox = new()
        {
            Dock = DockStyle.Fill,
            Height = 96,
            BackColor = Color.FromArgb(254, 242, 242),
            Padding = new Padding(14, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 10)
        };
        AppTheme.StyleCorporateCard(warnBox, null, AppTheme.AccentRed, Color.FromArgb(252, 165, 165));

        string headline = string.IsNullOrWhiteSpace(importSummaryBanner)
            ? "ATENCIÓN: Esta acción eliminará datos en la base SQLite según el alcance seleccionado."
            : importSummaryBanner;

        Label lblWarn = new()
        {
            Text = $"{headline}\nSe conservarán siempre las cuentas de usuario, perfiles RBAC, tipos de pesaje, árbol de grupos de material y la bitácora de auditoría.",
            Font = AppTheme.FontBodyBold,
            ForeColor = Color.FromArgb(153, 27, 27),
            Dock = DockStyle.Fill,
            UseMnemonic = false
        };
        warnBox.Controls.Add(lblWarn);

        GroupBox grpScope = new()
        {
            Text = "Alcance de limpieza SQLite",
            Font = AppTheme.FontBodyBold,
            ForeColor = AppTheme.SidebarDark,
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(0, 0, 0, 10)
        };

        TableLayoutPanel scopeLayout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            AutoSize = false
        };
        scopeLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        if (showPlantaOption && defaultPlanta.HasValue)
        {
            _rbPlantaActual.Text = $"Limpiar solo pesajes de planta {defaultPlanta.Value.ToShortTitle()} (conserva otras plantas, CRM, catálogo y flota)";
            _rbPlantaActual.Font = AppTheme.FontBody;
            _rbPlantaActual.AutoSize = true;
            _rbPlantaActual.Margin = new Padding(2, 4, 2, 4);
            _rbPlantaActual.UseMnemonic = false;
            scopeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            scopeLayout.Controls.Add(_rbPlantaActual, 0, scopeLayout.RowCount++);
        }
        else
        {
            _rbPlantaActual.Visible = false;
        }

        _rbTodosPesajes.Text = "Limpiar todos los pesajes de SQLite (conserva CRM, productos, flota, árbol y usuarios)";
        _rbTodosPesajes.Font = AppTheme.FontBody;
        _rbTodosPesajes.AutoSize = true;
        _rbTodosPesajes.Margin = new Padding(2, 4, 2, 4);
        _rbTodosPesajes.UseMnemonic = false;
        scopeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        scopeLayout.Controls.Add(_rbTodosPesajes, 0, scopeLayout.RowCount++);

        _rbBaseCompleta.Text = "Limpiar TODA la base operacional desde cero (pesajes, CRM, productos, flota, inventario, ERP e historial)";
        _rbBaseCompleta.Font = AppTheme.FontBody;
        _rbBaseCompleta.AutoSize = true;
        _rbBaseCompleta.Margin = new Padding(2, 4, 2, 4);
        _rbBaseCompleta.UseMnemonic = false;
        scopeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        scopeLayout.Controls.Add(_rbBaseCompleta, 0, scopeLayout.RowCount++);

        if (isPreImportClean)
        {
            _rbBaseCompleta.Checked = true;
        }
        else
        {
            _rbTodosPesajes.Checked = true;
        }

        grpScope.Controls.Add(scopeLayout);

        Label lblPrompt = new()
        {
            Text = "Escriba exactamente la palabra ELIMINAR para confirmar:",
            Font = AppTheme.FontBodyBold,
            ForeColor = AppTheme.TextPrimary,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 6)
        };

        _txtConfirm.Dock = DockStyle.Fill;
        _txtConfirm.Height = 30;
        _txtConfirm.TextAlign = HorizontalAlignment.Center;
        _txtConfirm.Margin = new Padding(0);
        AppTheme.ApplyInputStyle(_txtConfirm);
        _txtConfirm.Font = AppTheme.FontMonoBold;

        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 106F));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));

        body.Controls.Add(warnBox, 0, 0);
        body.Controls.Add(grpScope, 0, 1);
        body.Controls.Add(lblPrompt, 0, 2);
        body.Controls.Add(_txtConfirm, 0, 3);

        Button btnCancelar = AppTheme.CreateButton("Cancelar", IconKind.Close, ButtonVariant.Secondary, (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }, "Cancelar operación", _toolTip, 0, 34);

        string confirmText = isPreImportClean ? "Limpiar e Importar" : "Confirmar Limpieza";
        Button btnPurgar = AppTheme.CreateButton(
            confirmText,
            IconKind.Trash,
            ButtonVariant.Danger,
            async (_, _) => await ConfirmPurgeAsync(),
            isPreImportClean ? "Limpiar SQLite y continuar con la importación limpia" : "Ejecutar limpieza en SQLite",
            _toolTip,
            0,
            34);

        Panel footer = AppTheme.CreateDialogFooter(btnCancelar, btnPurgar);

        Controls.Add(body);
        Controls.Add(footer);
        AcceptButton = btnPurgar;
        CancelButton = btnCancelar;
    }

    private async Task ConfirmPurgeAsync()
    {
        if (!string.Equals(_txtConfirm.Text.Trim(), "ELIMINAR", StringComparison.Ordinal))
        {
            MessageBox.Show(this, "Debe escribir exactamente la palabra ELIMINAR para confirmar la limpieza de SQLite.",
                "Validación de Seguridad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtConfirm.Focus();
            return;
        }

        if (_isPreImportClean)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        try
        {
            Planta? targetPlanta = SelectedScope == SqliteCleanScope.SoloPesajesPlantaActual ? _planta : null;
            SqliteCleanResult result = await _app.CleanSqliteDatabaseAsync(SelectedScope, targetPlanta, _txtConfirm.Text);
            CleanResult = result;
            PurgedCount = result.PesajesDeleted;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Validación de Seguridad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
