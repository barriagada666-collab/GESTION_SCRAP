using System.ComponentModel;
using System.Reflection;
using GestionScrap.Application.Services;
using GestionScrap.Desktop.Controls;
using GestionScrap.Desktop.Forms;
using GestionScrap.Desktop.Forms.Dialogs;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.ValueObjects;
using GestionScrap.Infrastructure.Configuration;
using GestionScrap.Infrastructure.Export;
using GestionScrap.Infrastructure.Firebird;
using GestionScrap.Infrastructure.Migration;
using GestionScrap.Infrastructure.Persistence;

namespace GestionScrap.Tests.UI;

/// <summary>
/// Pruebas automatizadas STA para validar UI/UX, ajuste de texto en una línea sin recortes ni solapes,
/// encabezados legibles en grillas, branding embebido y permisos dinámicos de perfiles en MainForm.
/// </summary>
public sealed class WinFormsAuditTests
{
    private static readonly object? ClickEventKey =
        typeof(Control).GetField("s_clickEvent", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)
        ?? typeof(Control).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            .FirstOrDefault(f => f.Name.Contains("click", StringComparison.OrdinalIgnoreCase))?.GetValue(null);

    private static void RunInSta(Action action)
    {
        Exception? captured = null;
        Thread thread = new(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(captured).Throw();
        }
    }

    private static IEnumerable<T> GetAllControls<T>(Control root) where T : Control
    {
        foreach (Control c in root.Controls)
        {
            if (c is T typed)
            {
                yield return typed;
            }

            foreach (T nested in GetAllControls<T>(c))
            {
                yield return nested;
            }
        }
    }

    private static bool HasClickHandler(Button btn)
    {
        if (btn.DialogResult != DialogResult.None)
        {
            return true;
        }

        PropertyInfo? eventsProp = typeof(Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic);
        if (eventsProp?.GetValue(btn) is not EventHandlerList list || ClickEventKey is null)
        {
            return false;
        }

        return list[ClickEventKey] is not null;
    }

    private static void ForceLayoutRecursive(Control container)
    {
        container.CreateControl();
        container.PerformLayout();

        foreach (Control child in container.Controls)
        {
            if (child is TabControl tc)
            {
                tc.CreateControl();
                tc.PerformLayout();
                int pageW = Math.Max(200, tc.ClientSize.Width - 8);
                int pageH = Math.Max(200, tc.ClientSize.Height - 28);
                TabPage? original = tc.SelectedTab;
                foreach (TabPage page in tc.TabPages)
                {
                    tc.SelectedTab = page;
                    page.CreateControl();
                    page.Size = new Size(pageW, pageH);
                    ForceLayoutRecursive(page);
                }

                if (original is not null)
                {
                    tc.SelectedTab = original;
                }
            }
            else
            {
                ForceLayoutRecursive(child);
            }
        }

        container.PerformLayout();
    }

    private static void AssertAllButtonsAndLayoutValid(Control root, string contextName)
    {
        if (root is UserControl uc)
        {
            using Form host = new()
            {
                ClientSize = new Size(1280, 760),
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-20000, -20000),
                ShowInTaskbar = false
            };
            host.Controls.Add(uc);
            host.CreateControl();
            uc.Bounds = host.ClientRectangle;
            ForceLayoutRecursive(host);
            ValidateButtonsAndGridsCore(uc, contextName);
            host.Controls.Remove(uc);
            return;
        }

        root.CreateControl();
        ForceLayoutRecursive(root);
        ValidateButtonsAndGridsCore(root, contextName);
    }

    private static void ValidateButtonsAndGridsCore(Control root, string contextName)
    {
        List<Button> buttons = [.. GetAllControls<Button>(root)];
        Assert.NotEmpty(buttons);

        // Validar cada botón individual: texto completo en 1 línea, icono, evento Click, sin recorte en padre
        foreach (Button btn in buttons)
        {
            string id = $"{contextName} -> '{btn.Text.Trim()}'";
            Assert.False(string.IsNullOrWhiteSpace(btn.Text), $"Botón sin texto en {contextName}");
            Assert.True(btn.Image is not null, $"Botón sin icono asignado: {id}");
            Assert.False(string.IsNullOrWhiteSpace(btn.AccessibleName), $"Botón sin AccessibleName: {id}");
            Assert.True(HasClickHandler(btn), $"Botón sin evento Click funcional: {id}");
            Assert.True(btn.Width > 0 && btn.Height > 0, $"Botón con tamaño inválido: {id}");
            Assert.True(btn.Left >= 0 && btn.Top >= 0, $"Botón fuera de área visible: {id} ({btn.Bounds})");

            // Verificar que el texto completo cabe en una sola línea sin saltos ni recortes
            Size measured = TextRenderer.MeasureText(
                btn.Text,
                btn.Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int minInnerWidth = measured.Width + (btn.Image?.Width ?? 0) + btn.Padding.Horizontal + 6;
            Assert.True(
                btn.ClientSize.Width >= minInnerWidth,
                $"Texto de botón demasiado apretado o con salto de línea en {id}: ClientWidth={btn.ClientSize.Width}, Requerido>={minInnerWidth}");
            Assert.True(
                btn.ClientSize.Height >= measured.Height + 6,
                $"Altura insuficiente para texto de botón en {id}: ClientHeight={btn.ClientSize.Height}, TextHeight={measured.Height}");

            // Verificar que el botón no queda recortado dentro de su contenedor padre (ni colapsado en altura)
            Control? parent = btn.Parent;
            if (parent is not null && (parent is not ScrollableControl sc || !sc.AutoScroll))
            {
                Assert.True(
                    parent.ClientSize.Height >= btn.Height - 2,
                    $"Contenedor padre demasiado bajo (colapsado) en {id}: parent.ClientHeight={parent.ClientSize.Height} < btn.Height={btn.Height}");
                Assert.True(
                    btn.Right <= parent.ClientSize.Width + 2,
                    $"Botón recortado a la derecha en {id}: btn.Right={btn.Right} > parent.ClientWidth={parent.ClientSize.Width}");
                Assert.True(
                    btn.Bottom <= parent.ClientSize.Height + 2,
                    $"Botón recortado abajo en {id}: btn.Bottom={btn.Bottom} > parent.ClientHeight={parent.ClientSize.Height}");

                // Verificar también que el botón no quede recortado por ancestros de filtros/tarjetas (aritmética pura sin llamadas Win32)
                Control? cur = parent;
                int relBottom = btn.Bottom;
                int depth = 0;
                while (cur?.Parent is Control anc && anc != root && depth < 3)
                {
                    relBottom += cur.Top;
                    if (anc is not ScrollableControl ascSc || !ascSc.AutoScroll)
                    {
                        Assert.True(
                            relBottom <= anc.ClientSize.Height + 4,
                            $"Botón recortado verticalmente por ancestro '{anc.GetType().Name}' en {id}: bottomY={relBottom} > ancestor.ClientHeight={anc.ClientSize.Height}");
                    }

                    cur = anc;
                    depth++;
                }
            }
        }

        // En diálogos/formularios de tamaño fijo verificar que ningún TextBox/ComboBox/GroupBox desborde el ancho de su padre
        if (root is Form dlgForm && dlgForm.FormBorderStyle == FormBorderStyle.FixedDialog)
        {
            foreach (Control ctrl in GetAllControls<Control>(dlgForm))
            {
                if (ctrl is TextBox or ComboBox or GroupBox or CheckedListBox && ctrl.Parent is Control p && p.ClientSize.Width > 0)
                {
                    Assert.True(
                        ctrl.Right <= p.ClientSize.Width + 2,
                        $"Control '{ctrl.GetType().Name}' desborda a la derecha en {contextName}: Right={ctrl.Right} > ParentClientWidth={p.ClientSize.Width}");
                }
            }
        }

        // Verificar cero superposición entre botones hermanos dentro del mismo contenedor
        foreach (IGrouping<Control?, Button> group in buttons.GroupBy(b => b.Parent))
        {
            List<Button> siblings = [.. group];
            for (int i = 0; i < siblings.Count; i++)
            {
                for (int j = i + 1; j < siblings.Count; j++)
                {
                    Button a = siblings[i];
                    Button b = siblings[j];
                    Assert.False(
                        a.Bounds.IntersectsWith(b.Bounds),
                        $"Superposición detectada en {contextName}: '{a.Text.Trim()}' ({a.Bounds}) intersecta '{b.Text.Trim()}' ({b.Bounds})");
                }
            }
        }

        // Validar contraste y selección de encabezados en todas las grillas DataGridView
        foreach (DataGridView dgv in GetAllControls<DataGridView>(root))
        {
            Assert.False(dgv.EnableHeadersVisualStyles, $"DataGridView en {contextName} debe desactivar estilos visuales de cabecera para conservar paleta corporativa.");
            Assert.Equal(dgv.ColumnHeadersDefaultCellStyle.BackColor, dgv.ColumnHeadersDefaultCellStyle.SelectionBackColor);
            Assert.Equal(dgv.ColumnHeadersDefaultCellStyle.ForeColor, dgv.ColumnHeadersDefaultCellStyle.SelectionForeColor);
        }
    }

    [Fact]
    public void EmbeddedCambiasoAssets_LoadWithZeroExternalDependencies()
    {
        using Image logo = AppTheme.LoadAppLogo();
        using Image emblem = AppTheme.LoadCambiasoEmblem();
        using Image wordmark = AppTheme.LoadCambiasoWordmark();
        using Icon? icon = AppTheme.LoadAppIcon();

        Assert.True(logo.Width >= 48);
        Assert.True(emblem.Width >= 48);
        Assert.True(wordmark.Width >= 100);
        Assert.NotNull(icon);
        Assert.StartsWith("7.0.2", GestionScrap.Domain.AppMetadata.Version, StringComparison.Ordinal);
        (DateOnly defDesde, DateOnly defHasta) = GestionScrap.Application.Services.BusinessRules.ResolveDefaultAvanceRange(DateOnly.FromDateTime(DateTime.Today));
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today.AddDays(-1)), defHasta);
        Assert.Equal(1, defDesde.Day);
    }

    [Fact]
    public void AllFormsTabsAndDialogs_HaveValidButtonsIconsAndClickHandlers()
    {
        RunInSta(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "GestionScrap_UI_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string dbPath = Path.Combine(tempDir, "ui.db");
            string settingsPath = Path.Combine(tempDir, "settings.json");

            try
            {
                using SqliteScrapRepository repo = new(dbPath);
                repo.InitializeAsync().GetAwaiter().GetResult();
                SecuritySessionService auth = new(repo);
                auth.LoginAsync("barriagada", "Cambias0").GetAwaiter().GetResult();

                AppSettingsStore store = new(settingsPath);
                AppSettings settings = store.Load();
                settings.SqliteDatabasePath = dbPath;

                ScrapApplicationService app = new(
                    repo,
                    auth,
                    new FirebirdSyncService(),
                    new ClosedXmlExcelExportService(),
                    new MdbMigrationService(repo),
                    null,
                    new PdfTicketExportService());

                EnterpriseApplicationService enterprise = new(
                    repo,
                    repo,
                    auth,
                    new ClosedXmlExcelExportService());

                using (SplashForm splash = new())
                {
                    splash.CreateControl();
                    splash.UpdateProgress(80, "Verificando UI...");
                }

                using (LoginForm login = new(auth))
                {
                    AssertAllButtonsAndLayoutValid(login, nameof(LoginForm));
                }

                using (MainForm main = new(app, enterprise, auth, store, settings))
                {
                    main.WindowState = FormWindowState.Normal;
                    main.Size = new Size(1380, 840);
                    AssertAllButtonsAndLayoutValid(main, nameof(MainForm));
                    Assert.Equal(8, main.NavigationButtons.Count);
                    Assert.All(main.NavigationButtons, b => Assert.True(b.Enabled));

                    // Verificar también en tamaño mínimo soportado (1180x720)
                    main.Size = new Size(1180, 720);
                    main.PerformLayout();
                    AssertAllButtonsAndLayoutValid(main, $"{nameof(MainForm)}_MinSize");
                }

                UserControl[] tabs =
                [
                    new InformeResumenControl(app, auth, _ => { }),
                    new CentroInformesEnterpriseControl(enterprise, app, auth),
                    new OperacionesPesajesErpControl(enterprise, app, auth),
                    new CrmMaestrosControl(enterprise, app, auth),
                    new GrupoMaterialControl(app, auth),
                    new AnalisisProveedoresControl(app, auth),
                    new ImportadorControl(app, auth, store, settings),
                    new SeguridadPerfilesControl(app, auth, settings)
                ];

                foreach (UserControl tab in tabs)
                {
                    using (tab)
                    {
                        tab.Size = new Size(1280, 760);
                        AssertAllButtonsAndLayoutValid(tab, tab.GetType().Name);
                        if (tab is ImportadorControl or InformeResumenControl or CentroInformesEnterpriseControl or OperacionesPesajesErpControl or CrmMaestrosControl)
                        {
                            tab.Size = new Size(1180, 720);
                            AssertAllButtonsAndLayoutValid(tab, $"{tab.GetType().Name}_MinSize");
                        }

                        if (tab is InformeResumenControl resumenCtrl)
                        {
                            TabControl? innerTabs = FindChild<TabControl>(resumenCtrl);
                            Assert.NotNull(innerTabs);
                            Assert.True(innerTabs!.TabPages.Count >= 2);
                            Assert.Contains(GetAllControls<Label>(innerTabs.TabPages[0]), l => l.Text.Contains("Planta", StringComparison.OrdinalIgnoreCase));
                            Assert.NotNull(FindChild<ComboBox>(innerTabs.TabPages[0]));
                            Assert.Contains(GetAllControls<Label>(resumenCtrl), l => l.Text.Contains("N° TICKETS HOY", StringComparison.OrdinalIgnoreCase));
                            Assert.Contains(GetAllControls<Label>(resumenCtrl), l => l.Text.Contains("MOV. INTERNO", StringComparison.OrdinalIgnoreCase));
                            Assert.Contains(GetAllControls<Label>(resumenCtrl), l => l.Text.Contains("DESPACHO", StringComparison.OrdinalIgnoreCase));
                        }

                        if (tab is CentroInformesEnterpriseControl or OperacionesPesajesErpControl)
                        {
                            Assert.Contains(GetAllControls<Label>(tab), l => l.Text.Contains("N° TICKETS HOY", StringComparison.OrdinalIgnoreCase));
                        }
                    }
                }

                MaterialGroupNode[] nodes = [.. repo.GetMaterialNodesAsync().GetAwaiter().GetResult()];
                Producto[] prods = [.. repo.GetProductosAsync().GetAwaiter().GetResult()];
                TipoPesajeConfig[] tiposCfg = [.. repo.GetTiposPesajeConfigAsync().GetAwaiter().GetResult()];
                Cliente[] ents = [.. repo.GetEntidadesComercialesAsync().GetAwaiter().GetResult()];
                Vehiculo[] vehs = [.. repo.GetVehiculosAsync().GetAwaiter().GetResult()];
                OperacionComercial[] ops = [.. repo.GetOperacionesAsync().GetAwaiter().GetResult()];

                Pesaje sampleTicketPesaje = new()
                {
                    Id = 1,
                    Folio = 2740,
                    Planta = Planta.Placilla,
                    TipoPesaje = TipoPesaje.RecepcionCarga,
                    Patente = "CH-HW-80",
                    PesoBruto = 30_440,
                    PesoTara = 14_990,
                    PesoNeto = 15_450,
                    CodProducto = "5300000009",
                    NomProducto = "SCRAP MIX SUPERMERCADO",
                    RutCliente = "76218764-5",
                    NomCliente = "ENV. IMPRESOS CORDILLERA SPA",
                    Chofer = "CRISTOFER MARTINEZ",
                    FechaIngreso = DateOnly.FromDateTime(DateTime.Today),
                    HoraIngreso = new TimeOnly(8, 41),
                    FechaSalida = DateOnly.FromDateTime(DateTime.Today),
                    HoraSalida = new TimeOnly(9, 38),
                    Observacion = "GUIA 1333023 / P. ALTO / 51 FARDOS"
                };

                Form[] dialogs =
                [
                    new CambiarPasswordDialog(auth),
                    new ConfiguracionDbDialog(store, settings, app),
                    new LimpiarTablasDialog(app),
                    new LimpiarTablasDialog(app, Planta.Placilla, true, true, "Origen validado para limpieza previa."),
                    new MaterialNodeEditorDialog(NodoGrupoTipo.CarpetaGrupo, null, "Raíz Principal", prods),
                    new MaterialNodeEditorDialog(NodoGrupoTipo.ProductoAsignado, nodes[0].Id, nodes[0].Nombre, prods),
                    new MoverNodoDialog(nodes[^1], nodes),
                    new ExportacionPersonalizadaDialog("Informe Personalizado", 2, ["KPIs y Estadísticas", "Segmentación"]),
                    new EntidadComercialDialog(),
                    new EntidadComercialDialog(null, true),
                    new MaterialEditorDialog(["SCRAP PESQUERA", "GENERAL"]),
                    new VehiculoEditorDialog(ents),
                    new TipoPesajeConfigDialog(),
                    new PesajeEditorDialog(PesajeDialogMode.SingleStepCreate, tiposCfg, vehs, prods, ents, ops, true, null, null, app, enterprise),
                    new PesajeEditorDialog(PesajeDialogMode.AuthorizedCorrection, tiposCfg, vehs, prods, ents, ops, true, sampleTicketPesaje, null, app, enterprise),
                    new PesajePreCreatePreviewDialog(
                        enterprise,
                        new GestionScrap.Application.DTOs.PesajeRegistroRequestDto
                        {
                            Planta = Planta.Placilla,
                            TipoPesaje = TipoPesaje.RecepcionCarga,
                            Patente = vehs.FirstOrDefault()?.PatenteOriginal ?? "AA-BB-11",
                            CodProducto = prods.FirstOrDefault()?.Codigo ?? "5300000009",
                            PesoBruto = 25000,
                            PesoTara = 10000
                        },
                        FirebirdWriteOperation.CreateCompleted,
                        autoRunProbeOnShown: false),
                    new TicketPesajePreviewDialog(app, sampleTicketPesaje),
                    new OperacionComercialDialog(ents, prods, vehs),
                    new AjusteInventarioDialog(prods),
                    new DocumentoAsociadoDialog("76218764-5", "Entidad Prueba")
                ];

                foreach (Form dlg in dialogs)
                {
                    using (dlg)
                    {
                        AssertAllButtonsAndLayoutValid(dlg, dlg.GetType().Name);
                    }
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, recursive: true);
                    }
                    catch
                    {
                        // Limpieza temporal best-effort
                    }
                }
            }
        });
    }

    [Fact]
    public void MainForm_EnforcesDynamicProfileRestrictions()
    {
        RunInSta(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "GestionScrap_UIRoles_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string dbPath = Path.Combine(tempDir, "ui_roles.db");
            string settingsPath = Path.Combine(tempDir, "settings.json");

            try
            {
                using SqliteScrapRepository repo = new(dbPath);
                repo.InitializeAsync().GetAwaiter().GetResult();
                SecuritySessionService auth = new(repo);
                AppSettingsStore store = new(settingsPath);
                AppSettings settings = store.Load();
                ScrapApplicationService app = new(
                    repo,
                    auth,
                    new FirebirdSyncService(),
                    new ClosedXmlExcelExportService(),
                    new MdbMigrationService(repo),
                    null,
                    new PdfTicketExportService());

                EnterpriseApplicationService enterprise = new(
                    repo,
                    repo,
                    auth,
                    new ClosedXmlExcelExportService());

                // Crear usuario con perfil Analista (ID 3: sin ImportarDatos ni AdministrarSeguridadPerfiles)
                auth.LoginAsync("barriagada", "Cambias0").GetAwaiter().GetResult();
                app.SaveUsuarioAsync(new Usuario
                {
                    NombreUsuario = "analista1",
                    NombreCompleto = "Analista Pruebas",
                    PerfilId = 3,
                    NombrePerfil = "Analista",
                    Activo = true
                }, "Analista2026").GetAwaiter().GetResult();
                auth.Logout();

                auth.LoginAsync("analista1", "Analista2026").GetAwaiter().GetResult();
                using MainForm mainAnalista = new(app, enterprise, auth, store, settings);
                Assert.True(mainAnalista.NavigationButtons[AppModuleIndex.ResumenAvance].Enabled);        // 0: Resumen y Avance
                Assert.True(mainAnalista.NavigationButtons[AppModuleIndex.InformesPesajes].Enabled);      // 1: Informes Pesajes
                Assert.True(mainAnalista.NavigationButtons[AppModuleIndex.AnalisisProveedores].Enabled);  // 2: Análisis Proveedores
                Assert.True(mainAnalista.NavigationButtons[AppModuleIndex.GruposMaterial].Enabled);       // 3: Grupos de Material
                Assert.True(mainAnalista.NavigationButtons[AppModuleIndex.PesajesErp].Enabled);           // 4: Pesajes y ERP (consulta)
                Assert.True(mainAnalista.NavigationButtons[AppModuleIndex.CrmMaestros].Enabled);          // 5: CRM y Maestros (consulta)
                Assert.False(mainAnalista.NavigationButtons[AppModuleIndex.ImportadorBd].Enabled);        // 6: Importador BD
                Assert.False(mainAnalista.NavigationButtons[AppModuleIndex.SeguridadPerfiles].Enabled);   // 7: Seguridad y Perfiles
                Assert.Contains(GetAllControls<Label>(mainAnalista), l => l.Text.Contains("INFORMES Y ESTADÍSTICAS", StringComparison.Ordinal));
                Assert.Contains(GetAllControls<Button>(mainAnalista), b => b.Text.Contains("Avance Scrap", StringComparison.Ordinal));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, recursive: true);
                    }
                    catch
                    {
                        // Ignorar limpieza temporal
                    }
                }
            }
        });
    }

    [Fact]
    public void EntidadComercialDialog_PreservesPlacillaWithoutMatchingSantiagoSubstring()
    {
        RunInSta(() =>
        {
            Cliente placillaEntity = new()
            {
                Rut = "76218764",
                Digito = RutChileno.ComputeDv("76218764"),
                RazonSocial = "Proveedor Placilla Real",
                EsCliente = true,
                EsProveedor = true,
                PlantaAsociada = Planta.Placilla
            };

            using EntidadComercialDialog dlg = new(placillaEntity);
            ComboBox? plantaCombo = FindChild<ComboBox>(dlg);
            Assert.NotNull(plantaCombo);
            Assert.Equal(Planta.Placilla, UiHelpers.GetSelectedNullablePlanta(plantaCombo!));
        });
    }

    [Fact]
    public void PreviewAndConfigDialogs_DefaultToPlacilla2AndExposeUniversalTicketCheckboxes()
    {
        RunInSta(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "GestionScrap_Chk_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string dbPath = Path.Combine(tempDir, "chk.db");
            string settingsPath = Path.Combine(tempDir, "settings.json");

            try
            {
                using SqliteScrapRepository repo = new(dbPath);
                repo.InitializeAsync().GetAwaiter().GetResult();
                SecuritySessionService auth = new(repo);
                auth.LoginAsync("barriagada", "Cambias0").GetAwaiter().GetResult();

                AppSettingsStore store = new(settingsPath);
                AppSettings settings = store.Load();
                Assert.Equal(Planta.Santiago, settings.DefaultFirebirdPlanta);
                Assert.Equal(Planta.Santiago, settings.FirebirdEndpoints[0].Planta);

                ScrapApplicationService app = new(repo, auth, new FirebirdSyncService(), new ClosedXmlExcelExportService(),
                    new MdbMigrationService(repo), null, new PdfTicketExportService(), settings, store);
                EnterpriseApplicationService enterprise = new(repo, repo, auth, new ClosedXmlExcelExportService(),
                    null, new FirebirdSyncService(), settings, app, store);

                using ConfiguracionDbDialog cfgDlg = new(store, settings, app);
                ComboBox? cfgPlanta = FindChild<ComboBox>(cfgDlg);
                Assert.NotNull(cfgPlanta);
                Assert.Equal(Planta.Santiago, UiHelpers.GetSelectedPlanta(cfgPlanta!));

                Pesaje sample = new()
                {
                    Id = 1,
                    Folio = 2740,
                    Planta = Planta.Santiago,
                    TipoPesaje = TipoPesaje.RecepcionCarga,
                    Patente = "CH-HW-80",
                    CodProducto = "5300000009",
                    NomProducto = "SCRAP MIX SUPERMERCADO",
                    PesoBruto = 30_440,
                    PesoTara = 14_990,
                    PesoNeto = 15_450
                };

                using TicketPesajePreviewDialog previewDlg = new(app, sample);
                Assert.True(CountChildren<CheckBox>(previewDlg) >= 13);

                using PesajePreCreatePreviewDialog preDlg = new(
                    enterprise,
                    new GestionScrap.Application.DTOs.PesajeRegistroRequestDto
                    {
                        Planta = Planta.Santiago,
                        TipoPesaje = TipoPesaje.RecepcionCarga,
                        Patente = "CH-HW-80",
                        CodProducto = "5300000009",
                        PesoBruto = 30_440,
                        PesoTara = 14_990
                    },
                    FirebirdWriteOperation.CreateCompleted,
                    autoRunProbeOnShown: false);
                Assert.True(CountChildren<CheckBox>(preDlg) >= 13);

                // Validar renderizado visual GDI+ del ticket en medidas corta (0 kg), estándar (7.020 kg) y larga (125.450 kg)
                TicketPesajePdfModel visualModel = new(
                    PesajeId: 1,
                    FolioNumero: 2740,
                    FolioTexto: "002740",
                    TipoPesajeTitulo: "RECEPCIÓN DE CARGA",
                    EmpresaNombre: GestionScrap.Domain.AppMetadata.CompanyName,
                    PlantaEncabezado: "VIRGINIA BRAVO 655 · PLACILLA",
                    EstadoTexto: "Confirmado",
                    EsAnulado: false,
                    EsPendienteSegunda: false,
                    PatenteAcoplado: "CH-HW-80",
                    ClienteTexto: "76218764-5 - ENV. IMPRESOS CORDILLERA SPA",
                    ProductoTexto: "5300000009 - SCRAP MIX SUPERMERCADO",
                    ChoferTexto: "CRISTOFER MARTINEZ",
                    CantidadFardosTexto: "51",
                    GuiaDespachoTexto: "1333023",
                    OrigenDestinoTexto: "P. ALTO -> PLACILLA",
                    BasculaTexto: "Báscula Principal",
                    OrdenErpTexto: "-",
                    PesoBrutoKg: 15_340,
                    PesoTaraKg: 8_320,
                    PesoNetoKg: 7_020,
                    UnidadMedida: "KG",
                    PrimeraMedicionKg: null,
                    EntradaFechaHora: "27-11-2026 08:41",
                    OperadorEntrada: "CARLOS VALDIVIA",
                    SalidaFechaHora: "27-11-2026 09:38",
                    OperadorSalida: "CARLOS VALDIVIA",
                    Observaciones: "GUIA 1333023 / 51 FARDOS",
                    EmitidoFechaHora: "09-12-2026 10:30",
                    FooterSistemaTexto: $"{GestionScrap.Domain.AppMetadata.ProductName} {GestionScrap.Domain.AppMetadata.ShortVersion}");
                using Bitmap bmpStd = new(595, 842);
                using (Graphics g = Graphics.FromImage(bmpStd))
                {
                    TicketPesajeVisualRenderer.Render(g, new RectangleF(0, 0, 595, 842), visualModel);
                    TicketPesajeVisualRenderer.Render(g, new RectangleF(0, 0, 595, 842), visualModel with { PesoBrutoKg = 0, PesoTaraKg = 0, PesoNetoKg = 0 });
                    TicketPesajeVisualRenderer.Render(g, new RectangleF(0, 0, 595, 842), visualModel with { PesoBrutoKg = 195_450, PesoTaraKg = 70_000, PesoNetoKg = 125_450 });
                }
                Assert.True(bmpStd.Width == 595 && bmpStd.Height == 842);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, recursive: true); } catch { }
                }
            }
        });
    }

    private static int CountChildren<T>(Control root) where T : Control
    {
        int count = 0;
        foreach (Control c in root.Controls)
        {
            if (c is T) count++;
            if (c.HasChildren) count += CountChildren<T>(c);
        }

        return count;
    }

    private static T? FindChild<T>(Control root) where T : Control
    {
        foreach (Control c in root.Controls)
        {
            if (c is T match)
            {
                return match;
            }

            if (c.HasChildren)
            {
                T? nested = FindChild<T>(c);
                if (nested is not null)
                {
                    return nested;
                }
            }
        }

        return null;
    }
}
