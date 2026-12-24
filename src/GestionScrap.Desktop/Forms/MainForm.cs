using GestionScrap.Application.Services;
using GestionScrap.Desktop.Controls;
using GestionScrap.Desktop.Forms.Dialogs;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;
using GestionScrap.Infrastructure.Configuration;

namespace GestionScrap.Desktop.Forms;

public static class AppModuleIndex
{
    public const int ResumenAvance = 0;
    public const int InformesPesajes = 1;
    public const int AnalisisProveedores = 2;
    public const int GruposMaterial = 3;
    public const int PesajesErp = 4;
    public const int CrmMaestros = 5;
    public const int ImportadorBd = 6;
    public const int SeguridadPerfiles = 7;
}

/// <summary>
/// Ventana principal Cambiaso con los 8 módulos organizados por flujo (Analítica e Informes, Operación y Maestros, Administración).
/// </summary>
public sealed class MainForm : Form
{
    private readonly ScrapApplicationService _app;
    private readonly EnterpriseApplicationService _enterprise;
    private readonly IAuthService _auth;
    private readonly AppSettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly ToolTip _toolTip = new();

    private readonly Panel _sidebar = new();
    private readonly Panel _header = new();
    private readonly Panel _contentHost = new();
    private readonly Label _lblHeaderModule = new();
    private readonly Label _lblHeaderSub = new();

    private readonly Button _btnQuickAvance;
    private readonly Button _btnQuickTicket;
    private readonly TextBox _txtQuickFolio = new() { Width = 88 };
    private readonly Button _btnQuickConfig;
    private readonly Button _btnQuickPassword;
    private readonly Button _btnLogout;

    private readonly ToolStripStatusLabel _lblUserStatus = new();
    private readonly ToolStripStatusLabel _lblDbStatus = new();
    private readonly ToolStripStatusLabel _lblOpStatus = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    private readonly List<NavItem> _navItems = [];
    private readonly Dictionary<int, ScrapTabControlBase> _tabs = [];
    private int _activeTabIndex = -1;

    public bool LogoutRequested { get; private set; }
    public IReadOnlyList<Button> NavigationButtons => [.. _navItems.Select(n => n.Button)];

    private sealed record NavItem(
        int Index,
        string Title,
        string Subtitle,
        IconKind Icon,
        Func<bool> IsAllowed,
        Button Button);

    public MainForm(
        ScrapApplicationService app,
        EnterpriseApplicationService enterprise,
        IAuthService auth,
        AppSettingsStore settingsStore,
        AppSettings settings)
    {
        _app = app;
        _enterprise = enterprise;
        _auth = auth;
        _settingsStore = settingsStore;
        _settings = settings;

        Text = $"Cambiaso · Gestión de Scrap y Pesajes {AppMetadata.ShortVersion}";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1180, 720);
        Size = new Size(1380, 840);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = AppTheme.CanvasLight;
        Icon = AppTheme.LoadAppIcon();
        KeyPreview = true;

        _sidebar.Dock = DockStyle.Left;
        _sidebar.Width = 258;
        _sidebar.BackColor = AppTheme.SidebarDark;

        Panel brandPanel = new()
        {
            Dock = DockStyle.Top,
            Height = 86,
            BackColor = AppTheme.HeaderDark,
            Padding = new Padding(12, 12, 12, 10)
        };
        brandPanel.Paint += (_, e) =>
        {
            using Pen goldBar = new(AppTheme.AccentGold, 2f);
            e.Graphics.DrawLine(goldBar, 0, brandPanel.Height - 1, brandPanel.Width, brandPanel.Height - 1);
        };

        PictureBox picBrand = new()
        {
            Size = new Size(48, 48),
            Location = new Point(12, 18),
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = AppTheme.LoadAppLogo()
        };
        Label lblBrandTitle = new()
        {
            Text = "CAMBIASO SCRAP",
            Font = AppTheme.FontBrandTitle,
            ForeColor = AppTheme.AccentGold,
            Location = new Point(68, 18),
            AutoSize = true
        };
        Label lblBrandVer = new()
        {
            Text = $"{AppMetadata.ShortVersion} · .NET 11 · SQLite",
            Font = AppTheme.FontSmall,
            ForeColor = Color.FromArgb(186, 210, 228),
            Location = new Point(69, 44),
            AutoSize = true
        };
        brandPanel.Controls.AddRange([picBrand, lblBrandTitle, lblBrandVer]);

        Panel navContainer = new()
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(8, 10, 8, 10)
        };

        RegisterNavSectionHeader(navContainer, "INFORMES Y ESTADÍSTICAS (PRIORITARIO)");
        RegisterNavItem(navContainer, AppModuleIndex.ResumenAvance, "Resumen y Avance", "Avance Oficial de Recepción de Scrap, KPIs, YoY/MoM y segmentación", IconKind.Dashboard,
            () => _auth.HasPermission(PermisoSistema.VerInformeResumen), "Atajo Ctrl+1");
        RegisterNavItem(navContainer, AppModuleIndex.InformesPesajes, "Informes Pesajes", "Centro de informes por Patente, Material, Proveedor, Cliente, RUT y Tipo", IconKind.Document,
            () => _auth.HasPermission(PermisoSistema.VerInformeResumen), "Atajo Ctrl+2");
        RegisterNavItem(navContainer, AppModuleIndex.AnalisisProveedores, "Análisis Proveedores", "Ranking Pareto ABC, evolución, flota y detalle de entregas", IconKind.Store,
            () => _auth.HasPermission(PermisoSistema.VerAnalisisProveedores), "Atajo Ctrl+3");
        RegisterNavItem(navContainer, AppModuleIndex.GruposMaterial, "Grupos de Material", "Árbol editable (Nodos Padre/Hijo) e informe consolidado", IconKind.Layers,
            () => _auth.HasPermission(PermisoSistema.VerGrupoMaterial), "Atajo Ctrl+4");

        RegisterNavSectionHeader(navContainer, "RECEPCIÓN, TICKETS Y ERP", topGap: 10);
        RegisterNavItem(navContainer, AppModuleIndex.PesajesErp, "Pesajes y ERP", "Pesajes 1/2 mediciones, órdenes comerciales, inventario y tipos de pesaje", IconKind.ShoppingCart,
            () => _auth.HasPermission(PermisoSistema.GestionarPesajesOperaciones) || _auth.HasPermission(PermisoSistema.VerInformeResumen), "Atajo Ctrl+5");

        RegisterNavSectionHeader(navContainer, "MAESTROS Y SINCRONIZACIÓN", topGap: 10);
        RegisterNavItem(navContainer, AppModuleIndex.CrmMaestros, "CRM y Maestros", "CRM clientes/proveedores por RUT único, catálogo de materiales y flota", IconKind.User,
            () => _auth.HasPermission(PermisoSistema.AdministrarCrmEntidades)
                  || _auth.HasPermission(PermisoSistema.AdministrarMaterialesVehiculos)
                  || _auth.HasPermission(PermisoSistema.VerInformeResumen), "Atajo Ctrl+6");
        RegisterNavItem(navContainer, AppModuleIndex.ImportadorBd, "Importador BD", "Conexión directa Firebird WMDBSPC.GDB y migración Access", IconKind.Database,
            () => _auth.HasPermission(PermisoSistema.ImportarDatos), "Atajo Ctrl+7");

        RegisterNavSectionHeader(navContainer, "ADMINISTRACIÓN Y SISTEMA", topGap: 10);
        RegisterNavItem(navContainer, AppModuleIndex.SeguridadPerfiles, "Seguridad y Perfiles", "Gestión de usuarios, perfiles RBAC, auditoría y respaldo SQLite", IconKind.Shield,
            () => _auth.HasPermission(PermisoSistema.AdministrarSeguridadPerfiles)
                  || _auth.HasPermission(PermisoSistema.VerAuditoria)
                  || _auth.HasPermission(PermisoSistema.MantenimientoBaseDatos),
            "Atajo Ctrl+8");

        _sidebar.Controls.Add(navContainer);
        _sidebar.Controls.Add(brandPanel);

        _header.Dock = DockStyle.Top;
        _header.Height = 68;
        _header.BackColor = AppTheme.HeaderDark;
        _header.Padding = new Padding(16, 10, 14, 10);
        _header.Paint += (_, e) =>
        {
            using Pen goldBar = new(AppTheme.AccentGold, 2f);
            e.Graphics.DrawLine(goldBar, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        };

        TableLayoutPanel headerTitleBox = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        headerTitleBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        headerTitleBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerTitleBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblHeaderModule.Text = "Resumen y Avance";
        _lblHeaderModule.Font = AppTheme.FontHeaderModule;
        _lblHeaderModule.ForeColor = Color.White;
        _lblHeaderModule.Dock = DockStyle.Fill;
        _lblHeaderModule.AutoEllipsis = true;
        _lblHeaderModule.AutoSize = true;
        _lblHeaderModule.Margin = new Padding(0, 0, 8, 2);

        _lblHeaderSub.Text = "Avance e Informe Recepción de Scrap, KPIs, YoY/MoM y segmentación";
        _lblHeaderSub.Font = AppTheme.FontSmall;
        _lblHeaderSub.ForeColor = Color.FromArgb(186, 210, 228);
        _lblHeaderSub.Dock = DockStyle.Fill;
        _lblHeaderSub.AutoEllipsis = true;
        _lblHeaderSub.AutoSize = true;
        _lblHeaderSub.Margin = new Padding(1, 0, 8, 0);
        headerTitleBox.Controls.Add(_lblHeaderModule, 0, 0);
        headerTitleBox.Controls.Add(_lblHeaderSub, 0, 1);

        AppTheme.ApplyInputStyle(_txtQuickFolio);
        _txtQuickFolio.PlaceholderText = "Folio PDF...";
        _txtQuickFolio.Height = 30;
        _txtQuickFolio.Margin = new Padding(4, 3, 6, 3);
        _txtQuickFolio.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                OpenGlobalTicketSearch();
            }
        };
        _toolTip.SetToolTip(_txtQuickFolio, "Escriba un número o código de Folio y presione Enter (Atajo: Ctrl+B / Ctrl+T)");

        _btnQuickAvance = AppTheme.CreateButton("Avance Scrap", IconKind.Dashboard, ButtonVariant.Primary,
            (_, _) => _ = OpenOfficialAvanceViewAsync(), "Ir directamente al Informe Oficial Avance de Recepción de Scrap (Ctrl+1)", _toolTip, 0, 34, AppTheme.FontButtonCompact);
        _btnQuickTicket = AppTheme.CreateButton("Ticket PDF", IconKind.TicketPdf, ButtonVariant.Gold,
            (_, _) => OpenGlobalTicketSearch(), "Buscar por Folio y visualizar Ticket de Pesaje en PDF (Ctrl+T)", _toolTip, 0, 34, AppTheme.FontButtonCompact);
        _btnQuickConfig = AppTheme.CreateButton("Config. BD", IconKind.Settings, ButtonVariant.GhostDark,
            (_, _) => OpenConfigDbDialog(), "Configuración de rutas SQLite y servidores Firebird", _toolTip, 0, 34);
        _btnQuickPassword = AppTheme.CreateButton("Mi Clave", IconKind.Key, ButtonVariant.GhostDark,
            (_, _) => OpenChangePasswordDialog(), "Cambiar contraseña de la sesión actual", _toolTip, 0, 34);
        _btnLogout = AppTheme.CreateButton("Salir", IconKind.Logout, ButtonVariant.Danger,
            (_, _) => RequestLogout(), "Cerrar sesión actual y regresar al login", _toolTip, 0, 34);
        _btnLogout.Margin = new Padding(0, 2, 0, 2);

        Label lblQuickFolio = new()
        {
            Text = "Folio:",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.AccentGold,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 9, 4, 0)
        };

        FlowLayoutPanel headerActions = new()
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(8, 6, 0, 0),
            Margin = Padding.Empty
        };
        headerActions.Controls.AddRange([lblQuickFolio, _txtQuickFolio, _btnQuickTicket, _btnQuickAvance, _btnQuickConfig, _btnQuickPassword, _btnLogout]);
        _header.Controls.Add(headerTitleBox);
        _header.Controls.Add(headerActions);

        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = AppTheme.CanvasLight;

        StatusStrip status = new()
        {
            BackColor = AppTheme.HeaderDark,
            ForeColor = Color.White,
            SizingGrip = false
        };
        _lblUserStatus.ForeColor = AppTheme.AccentGold;
        _lblUserStatus.Font = AppTheme.FontBodyBold;
        _lblDbStatus.ForeColor = Color.FromArgb(110, 231, 183);
        _lblDbStatus.Font = AppTheme.FontBody;
        _lblOpStatus.ForeColor = Color.FromArgb(226, 232, 240);
        _lblOpStatus.Font = AppTheme.FontBody;
        status.Items.AddRange([_lblUserStatus, new ToolStripSeparator(), _lblDbStatus, new ToolStripSeparator(), _lblOpStatus]);

        Controls.Add(_contentHost);
        Controls.Add(_header);
        Controls.Add(_sidebar);
        Controls.Add(status);

        KeyDown += OnFormKeyDown;
        Shown += async (_, _) => await InitializeViewAsync();

        ApplySessionToChrome();
    }

    private static void RegisterNavSectionHeader(Panel container, string text, int topGap = 2)
    {
        Label lbl = new()
        {
            Text = text,
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.AccentGold,
            UseMnemonic = false,
            Dock = DockStyle.Top,
            Height = 22 + topGap,
            Padding = new Padding(14, topGap + 2, 8, 2),
            TextAlign = ContentAlignment.BottomLeft
        };
        container.Controls.Add(lbl);
        container.Controls.SetChildIndex(lbl, 0);
    }

    private void RegisterNavItem(
        Panel container,
        int index,
        string title,
        string subtitle,
        IconKind icon,
        Func<bool> isAllowed,
        string tooltip)
    {
        Button btn = new()
        {
            Text = "  " + title,
            Image = IconFactory.GetIcon(icon, Color.FromArgb(203, 213, 225), 17),
            ImageAlign = ContentAlignment.MiddleLeft,
            TextAlign = ContentAlignment.MiddleLeft,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            UseMnemonic = false,
            Dock = DockStyle.Top,
            Height = 46,
            FlatStyle = FlatStyle.Flat,
            BackColor = AppTheme.SidebarDark,
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = AppTheme.FontBodyBold,
            Padding = new Padding(15, 0, 12, 0),
            Cursor = Cursors.Hand,
            AccessibleName = title,
            AccessibleDescription = tooltip,
            Tag = index
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(14, 96, 138);
        btn.Click += async (_, _) => await NavigateToAsync(index);
        _toolTip.SetToolTip(btn, $"{subtitle} ({tooltip})");

        NavItem item = new(index, title, subtitle, icon, isAllowed, btn);
        _navItems.Add(item);

        container.Controls.Add(btn);
        container.Controls.SetChildIndex(btn, 0);
    }

    private void ApplySessionToChrome()
    {
        Usuario? user = _auth.CurrentUser;
        _lblUserStatus.Text = user is null
            ? "Sin sesión activa"
            : $"Usuario: {user.NombreCompleto} ({user.NombreUsuario} · {user.NombrePerfil})";
        _lblDbStatus.Text = $"SQLite: {Path.GetFileName(_settings.SqliteDatabasePath)}";
        _lblOpStatus.Text = "Sistema listo.";

        _btnQuickAvance.Enabled = _auth.HasPermission(PermisoSistema.VerInformeResumen);
        _btnQuickConfig.Enabled = _auth.HasPermission(PermisoSistema.ImportarDatos) || _auth.HasPermission(PermisoSistema.MantenimientoBaseDatos);

        foreach (NavItem item in _navItems)
        {
            item.Button.Enabled = item.IsAllowed();
            item.Button.ForeColor = item.Button.Enabled
                ? Color.FromArgb(226, 232, 240)
                : Color.FromArgb(100, 116, 139);
        }
    }

    private async Task InitializeViewAsync()
    {
        NavItem? firstAllowed = _navItems.FirstOrDefault(n => n.IsAllowed());
        if (firstAllowed is not null)
        {
            await NavigateToAsync(firstAllowed.Index);
        }
    }

    public void NavigateTo(int index) => _ = NavigateToAsync(index);

    public async Task NavigateToAsync(int index)
    {
        NavItem? target = _navItems.FirstOrDefault(n => n.Index == index);
        if (target is null)
        {
            return;
        }

        if (!target.IsAllowed())
        {
            MessageBox.Show(this, $"Su perfil actual no tiene permisos para acceder al módulo '{target.Title}'.", "Acceso Restringido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _contentHost.SuspendLayout();
        try
        {
            if (!_tabs.TryGetValue(index, out ScrapTabControlBase? ctrl))
            {
                ctrl = CreateTabControl(index);
                ctrl.StatusChanged += msg => _lblOpStatus.Text = msg;
                ctrl.DataChanged += () => MarkDataTabsDirty(exceptIndex: index);
                _tabs[index] = ctrl;
                _contentHost.Controls.Add(ctrl);
            }

            foreach (KeyValuePair<int, ScrapTabControlBase> kv in _tabs)
            {
                kv.Value.Visible = kv.Key == index;
            }

            ctrl.RefreshPermissions();
            ctrl.BringToFront();
            _activeTabIndex = index;

            _lblHeaderModule.Text = target.Title;
            _lblHeaderSub.Text = target.Subtitle;

            foreach (NavItem item in _navItems)
            {
                bool isActive = item.Index == index;
                item.Button.BackColor = isActive ? AppTheme.AccentCyan : AppTheme.SidebarDark;
                item.Button.ForeColor = !item.Button.Enabled
                    ? Color.FromArgb(100, 116, 139)
                    : Color.White;
                item.Button.Image = IconFactory.GetIcon(item.Icon, isActive ? Color.White : AppTheme.AccentGold, 16);
            }
        }
        finally
        {
            _contentHost.ResumeLayout(true);
        }

        if (_tabs.TryGetValue(index, out ScrapTabControlBase? active))
        {
            await active.ActivateOnShowAsync();
        }
    }

    private ScrapTabControlBase CreateTabControl(int index) => index switch
    {
        AppModuleIndex.ResumenAvance => new InformeResumenControl(_app, _auth, NavigateTo),
        AppModuleIndex.InformesPesajes => new CentroInformesEnterpriseControl(_enterprise, _app, _auth),
        AppModuleIndex.AnalisisProveedores => new AnalisisProveedoresControl(_app, _auth),
        AppModuleIndex.GruposMaterial => new GrupoMaterialControl(_app, _auth),
        AppModuleIndex.PesajesErp => new OperacionesPesajesErpControl(_enterprise, _app, _auth),
        AppModuleIndex.CrmMaestros => new CrmMaestrosControl(_enterprise, _app, _auth),
        AppModuleIndex.ImportadorBd => new ImportadorControl(_app, _auth, _settingsStore, _settings, RefreshDataTabsIfLoadedAsync),
        AppModuleIndex.SeguridadPerfiles => new SeguridadPerfilesControl(_app, _auth, _settings),
        _ => new InformeResumenControl(_app, _auth, NavigateTo)
    };

    private void MarkDataTabsDirty(int exceptIndex = -1)
    {
        foreach (int idx in new[]
                 {
                     AppModuleIndex.ResumenAvance,
                     AppModuleIndex.InformesPesajes,
                     AppModuleIndex.AnalisisProveedores,
                     AppModuleIndex.GruposMaterial,
                     AppModuleIndex.PesajesErp,
                     AppModuleIndex.CrmMaestros
                 })
        {
            if (idx != exceptIndex && _tabs.TryGetValue(idx, out ScrapTabControlBase? tab))
            {
                tab.MarkDirty();
            }
        }
    }

    private async Task RefreshDataTabsIfLoadedAsync()
    {
        MarkDataTabsDirty();
        if (_tabs.TryGetValue(_activeTabIndex, out ScrapTabControlBase? active) && active.Visible)
        {
            await active.ActivateOnShowAsync(forceRefresh: true);
        }
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F5 && _tabs.TryGetValue(_activeTabIndex, out ScrapTabControlBase? active))
        {
            e.SuppressKeyPress = true;
            active.MarkDirty();
            _ = active.ActivateOnShowAsync(forceRefresh: true);
            return;
        }

        if (!e.Control)
        {
            return;
        }

        if (e.KeyCode == Keys.F && _tabs.TryGetValue(_activeTabIndex, out ScrapTabControlBase? currentTab))
        {
            e.SuppressKeyPress = true;
            currentTab.FocusSearch();
            return;
        }

        if (e.KeyCode == Keys.B)
        {
            e.SuppressKeyPress = true;
            _txtQuickFolio.Focus();
            _txtQuickFolio.SelectAll();
            return;
        }

        if (e.KeyCode == Keys.T)
        {
            e.SuppressKeyPress = true;
            if (!string.IsNullOrWhiteSpace(_txtQuickFolio.Text))
            {
                OpenGlobalTicketSearch();
            }
            else if (_tabs.TryGetValue(_activeTabIndex, out ScrapTabControlBase? activeForTicket))
            {
                activeForTicket.OpenSelectedTicketPdf();
            }
            else
            {
                OpenGlobalTicketSearch();
            }
            return;
        }

        int? targetIndex = e.KeyCode switch
        {
            Keys.D1 or Keys.NumPad1 => AppModuleIndex.ResumenAvance,
            Keys.D2 or Keys.NumPad2 => AppModuleIndex.InformesPesajes,
            Keys.D3 or Keys.NumPad3 => AppModuleIndex.AnalisisProveedores,
            Keys.D4 or Keys.NumPad4 => AppModuleIndex.GruposMaterial,
            Keys.D5 or Keys.NumPad5 => AppModuleIndex.PesajesErp,
            Keys.D6 or Keys.NumPad6 => AppModuleIndex.CrmMaestros,
            Keys.D7 or Keys.NumPad7 => AppModuleIndex.ImportadorBd,
            Keys.D8 or Keys.NumPad8 => AppModuleIndex.SeguridadPerfiles,
            _ => null
        };

        if (targetIndex.HasValue)
        {
            e.SuppressKeyPress = true;
            NavigateTo(targetIndex.Value);
        }
    }

    private void OpenGlobalTicketSearch()
    {
        string folioQuery = _txtQuickFolio.Text.Trim();
        if (string.IsNullOrEmpty(folioQuery) && _tabs.TryGetValue(_activeTabIndex, out ScrapTabControlBase? active))
        {
            active.OpenSelectedTicketPdf();
            return;
        }

        UiHelpers.OpenTicketPdfPreview(this, _app, null, folioQuery, null);
    }

    private async Task OpenOfficialAvanceViewAsync()
    {
        await NavigateToAsync(AppModuleIndex.ResumenAvance);
        if (_tabs.TryGetValue(AppModuleIndex.ResumenAvance, out ScrapTabControlBase? tab) && tab is InformeResumenControl resumenCtrl)
        {
            resumenCtrl.FocusAvanceTab();
        }
    }

    private void OpenConfigDbDialog()
    {
        using ConfiguracionDbDialog dlg = new(_settingsStore, _settings, _app);
        dlg.ShowDialog(this);
    }

    private void OpenChangePasswordDialog()
    {
        using CambiarPasswordDialog dlg = new(_auth);
        dlg.ShowDialog(this);
    }

    private void RequestLogout()
    {
        DialogResult confirm = MessageBox.Show(
            this,
            "¿Desea cerrar la sesión actual y regresar al inicio de sesión?",
            "Cerrar Sesión",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            LogoutRequested = true;
            Close();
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
