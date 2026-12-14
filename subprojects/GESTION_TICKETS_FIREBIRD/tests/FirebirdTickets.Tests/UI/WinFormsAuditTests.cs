using System.Reflection;
using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Pdf;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Data.Configuration;
using FirebirdTickets.Desktop;
using FirebirdTickets.Desktop.Dialogs;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Tests.UI;

public sealed class WinFormsAuditTests
{
    [Fact]
    public void AllFormsTabsAndDialogs_PassLayoutButtonIconAndGridAudit()
    {
        RunInSta(() =>
        {
            ApplicationConfiguration.Initialize();
            FakeFirebirdRepository fakeRepo = new();
            string cfgPath = Path.Combine(Path.GetTempPath(), $"ftd_ui1_{Guid.NewGuid():N}", "endpoints.json");
            EndpointConfigStore store = new(cfgPath);
            store.Save(EndpointConfigStore.CreateDefaultEndpoints());

            try
            {
                using MainForm mainForm = new(fakeRepo, store);
                ForceLayoutRecursive(mainForm);
                AssertValidControlsRecursive(mainForm, "MainForm");
                Assert.True(GetAllControls<CheckBox>(mainForm).Count >= 13, "MainForm debe incluir checkboxes universales de visualización del Ticket.");

                mainForm.Size = mainForm.MinimumSize;
                ForceLayoutRecursive(mainForm);
                AssertValidControlsRecursive(mainForm, "MainForm_MinSize");

                using TicketPdfModalDialog pdfDlg = new(TicketPdfDocumentModel.FromRecord(fakeRepo.SeededTicket));
                ForceLayoutRecursive(pdfDlg);
                AssertValidControlsRecursive(pdfDlg, "TicketPdfModalDialog");
                Assert.True(GetAllControls<CheckBox>(pdfDlg).Count >= 13, "TicketPdfModalDialog debe incluir checkboxes universales del Ticket.");

                pdfDlg.Size = pdfDlg.MinimumSize;
                ForceLayoutRecursive(pdfDlg);
                AssertValidControlsRecursive(pdfDlg, "TicketPdfModalDialog_MinSize");

                using DryRunConfirmDialog dryDlg = new(
                    fakeRepo,
                    EndpointConfigStore.CreateDefaultEndpoints()[0],
                    TicketTemplateCloner.BuildDraftFromModel(fakeRepo.SeededTicket, 2778),
                    new BasculaHeaderInfo("CAMBIASO HNOS S.A.C", "VIRGINIA BRAVO 655", CorporateConstants.CompanyRut, "Báscula"),
                    testOnly: true);
                ForceLayoutRecursive(dryDlg);
                AssertValidControlsRecursive(dryDlg, "DryRunConfirmDialog");
                Assert.True(GetAllControls<CheckBox>(dryDlg).Count >= 13, "DryRunConfirmDialog debe incluir checkboxes universales del Ticket.");

                using ConfirmDeleteTicketDialog delDlg = new(EndpointConfigStore.CreateDefaultEndpoints()[0], fakeRepo.SeededTicket);
                ForceLayoutRecursive(delDlg);
                AssertValidControlsRecursive(delDlg, "ConfirmDeleteTicketDialog");

                List<FirebirdEndpointConfig> endpoints = EndpointConfigStore.CreateDefaultEndpoints();
                TicketOperationResult clonedResult = new(
                    true,
                    2795,
                    2796,
                    "DBPESAJES",
                    fakeRepo.SeededTicket,
                    $"Ticket Folio 2795 creado a partir del modelo Folio 2766 en BD {endpoints[0].DatabaseSummary} (DBPESAJES).",
                    2766,
                    endpoints[0].DatabaseSummary);
                using TicketOperationResultDialog resDlgCloned = new(endpoints[0], clonedResult, TicketWriteMode.CreateCompleted, 2766);
                ForceLayoutRecursive(resDlgCloned);
                AssertValidControlsRecursive(resDlgCloned, "TicketOperationResultDialog_Cloned");
                AssertResultDialogHighlights(resDlgCloned, "2795", "2766", endpoints[0].Nombre, "WMDBSPC.GDB", "DBPESAJES");
                resDlgCloned.Size = resDlgCloned.MinimumSize;
                ForceLayoutRecursive(resDlgCloned);
                AssertValidControlsRecursive(resDlgCloned, "TicketOperationResultDialog_Cloned_MinSize");
                AssertResultDialogHighlights(resDlgCloned, "2795", "2766", endpoints[0].Nombre, "WMDBSPC.GDB", "DBPESAJES");

                FirebirdEndpointConfig thnoEp = endpoints[2];
                TicketOperationResult newResult = new(
                    true,
                    1050,
                    1051,
                    "PESAJES + PESAJES_ITEMS",
                    fakeRepo.SeededTicket,
                    $"Ticket Folio 1050 creado en BD {thnoEp.DatabaseSummary}.",
                    null,
                    thnoEp.DatabaseSummary);
                using TicketOperationResultDialog resDlgNew = new(thnoEp, newResult, TicketWriteMode.CreateCompleted);
                ForceLayoutRecursive(resDlgNew);
                AssertValidControlsRecursive(resDlgNew, "TicketOperationResultDialog_New");
                AssertResultDialogHighlights(resDlgNew, "1050", "Ticket Nuevo (sin modelo)", thnoEp.Nombre, "PWAREHOUSE.FDB", "PESAJES + PESAJES_ITEMS");

                using EndpointsConfigDialog epDlg = new(fakeRepo, EndpointConfigStore.CreateDefaultEndpoints());
                ForceLayoutRecursive(epDlg);
                AssertValidControlsRecursive(epDlg, "EndpointsConfigDialog");
                Assert.Equal(CorporateConstants.DefaultEndpointId, epDlg.DefaultEndpointId);

                using QuickCatalogDialog catDlg = new(fakeRepo, EndpointConfigStore.CreateDefaultEndpoints()[0], isCliente: true);
                ForceLayoutRecursive(catDlg);
                AssertValidControlsRecursive(catDlg, "QuickCatalogDialog");

                using ClientesCrudDialog cliDlg = new(fakeRepo, EndpointConfigStore.CreateDefaultEndpoints()[0], 14);
                ForceLayoutRecursive(cliDlg);
                AssertValidControlsRecursive(cliDlg, "ClientesCrudDialog");

                cliDlg.Size = cliDlg.MinimumSize;
                ForceLayoutRecursive(cliDlg);
                AssertValidControlsRecursive(cliDlg, "ClientesCrudDialog_MinSize");
            }
            finally
            {
                string? dir = Path.GetDirectoryName(cfgPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        });
    }

    [Fact]
    public void MainForm_RealMessageLoop_ExecutesShownLoadAndDryRunDialogCleanly()
    {
        string step = "init";
        RunInSta(() =>
        {
            ApplicationConfiguration.Initialize();
            FakeFirebirdRepository fakeRepo = new();
            string cfgPath = Path.Combine(Path.GetTempPath(), $"ftd_ui2_{Guid.NewGuid():N}", "endpoints.json");
            EndpointConfigStore store = new(cfgPath);
            store.Save(EndpointConfigStore.CreateDefaultEndpoints());

            try
            {
                int loadedRows = -1;
                List<(string Text, int Height)> kpiSnapshots = [];
                using (MainForm form = new(fakeRepo, store))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(40, 40);
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;

                    using System.Windows.Forms.Timer closer = new() { Interval = 350 };
                    closer.Tick += (_, _) =>
                    {
                        step = "main.tick";
                        closer.Stop();
                        List<DataGridView> grids = GetAllControls<DataGridView>(form);
                        loadedRows = grids.Count == 1 ? grids[0].Rows.Count : -1;
                        kpiSnapshots = [.. GetAllControls<Label>(form)
                            .Where(l => l.Dock == DockStyle.Fill && l.Parent is Panel card && card.Name == "KpiCardPanel")
                            .Select(l => (l.Text, l.Height))];
                        step = "main.close";
                        form.Close();
                    };

                    form.Shown += (_, _) =>
                    {
                        step = "main.shown";
                        closer.Start();
                    };
                    step = "main.run";
                    Application.Run(form);
                }

                bool dryRunPassed = false;
                using (DryRunConfirmDialog dry = new(
                    fakeRepo,
                    EndpointConfigStore.CreateDefaultEndpoints()[0],
                    TicketTemplateCloner.BuildDraftFromModel(fakeRepo.SeededTicket, 2778),
                    new BasculaHeaderInfo("CAMBIASO HNOS S.A.C", "VIRGINIA BRAVO 655", "1", "Báscula"),
                    testOnly: false))
                {
                    dry.StartPosition = FormStartPosition.Manual;
                    dry.Location = new Point(40, 40);
                    dry.Opacity = 0;
                    dry.ShowInTaskbar = false;

                    using System.Windows.Forms.Timer closeDry = new() { Interval = 350 };
                    closeDry.Tick += (_, _) =>
                    {
                        step = "dry.tick";
                        closeDry.Stop();
                        dryRunPassed = dry.LastResult?.Passed == true;
                        step = "dry.close";
                        dry.Close();
                    };

                    dry.Shown += (_, _) =>
                    {
                        step = "dry.shown";
                        closeDry.Start();
                    };
                    step = "dry.run";
                    Application.Run(dry);
                }

                Assert.True(loadedRows >= 1, $"Se esperaba al menos 1 ticket cargado en grilla real; encontrado: {loadedRows}");
                Assert.True(kpiSnapshots.Count >= 8, $"Se esperaban 8 tarjetas KPI en MainForm; encontradas: {kpiSnapshots.Count}");
                Assert.All(kpiSnapshots, k =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(k.Text) || k.Text == "—", $"KPI sin valor cargado: '{k.Text}'");
                    Assert.True(k.Height >= 18, $"KPI demasiado bajo / colapsado ({k.Height}px): '{k.Text}'");
                });
                Assert.True(dryRunPassed, "DryRunConfirmDialog no completó RunProbeAsync dentro del bucle WinForms real.");
            }
            finally
            {
                string? dir = Path.GetDirectoryName(cfgPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }, timeoutSeconds: 8, () => step);
    }

    [Fact]
    public void DesktopAssembly_ContainsEmbeddedBrandAssetsWithExpectedVersion()
    {
        Assembly asm = typeof(AppTheme).Assembly;
        string[] names = asm.GetManifestResourceNames();
        Assert.Contains("FirebirdTickets.Desktop.Assets.app_icon.ico", names);
        Assert.Contains("FirebirdTickets.Desktop.Assets.app_logo.png", names);
        Assert.Contains("FirebirdTickets.Desktop.Assets.cambiaso_wordmark.png", names);
        Assert.Equal("2.0.1.0", asm.GetName().Version?.ToString());
    }

    [Fact]
    public void MainForm_ShownAndReadDraftFromEditor_NoGdiPlusErrorAndKeepsNetoInformadoZero()
    {
        RunInSta(() =>
        {
            ApplicationConfiguration.Initialize();
            FakeFirebirdRepository fakeRepo = new();
            string cfgPath = Path.Combine(Path.GetTempPath(), $"ftd_ui3_{Guid.NewGuid():N}", "endpoints.json");
            EndpointConfigStore store = new(cfgPath);
            store.Save(EndpointConfigStore.CreateDefaultEndpoints());

            try
            {
                using MainForm mainForm = new(fakeRepo, store);
                mainForm.StartPosition = FormStartPosition.Manual;
                mainForm.Location = new Point(40, 40);
                mainForm.Opacity = 0;
                mainForm.ShowInTaskbar = false;

                TicketDraftInput? capturedDraft = null;
                using System.Windows.Forms.Timer timer = new() { Interval = 250 };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    NumericUpDown? numFardos = typeof(MainForm)
                        .GetField("_numFardos", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.GetValue(mainForm) as NumericUpDown;
                    Assert.NotNull(numFardos);
                    numFardos!.Value = 55;

                    MethodInfo? readDraft = typeof(MainForm).GetMethod("ReadDraftFromEditor", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.NotNull(readDraft);
                    capturedDraft = readDraft!.Invoke(mainForm, null) as TicketDraftInput;
                    mainForm.Close();
                };

                mainForm.Shown += (_, _) => timer.Start();
                Application.Run(mainForm);

                Assert.NotNull(capturedDraft);
                Assert.Equal(55, capturedDraft!.CantidadFardos);
                Assert.Equal(0, capturedDraft.NetoInformadoKg);
            }
            finally
            {
                string? dir = Path.GetDirectoryName(cfgPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }, timeoutSeconds: 8);
    }

    private static void RunInSta(Action action, int timeoutSeconds = 20, Func<string>? stepProvider = null)
    {
        Exception? captured = null;
        using ManualResetEventSlim done = new(false);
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
            finally
            {
                done.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(done.Wait(TimeSpan.FromSeconds(timeoutSeconds)), $"La ejecución STA excedió el tiempo límite (paso: {stepProvider?.Invoke() ?? "n/a"}).");
        if (captured is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(captured).Throw();
        }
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

    private static List<T> GetAllControls<T>(Control root) where T : Control
    {
        List<T> items = [];
        foreach (Control c in root.Controls)
        {
            if (c is T typed) items.Add(typed);
            items.AddRange(GetAllControls<T>(c));
        }
        return items;
    }

    private static void AssertValidControlsRecursive(Control root, string ctx)
    {
        List<Button> buttons = GetAllControls<Button>(root);
        Assert.NotEmpty(buttons);
        foreach (Button btn in buttons)
        {
            Assert.True(btn.Image is not null, $"{ctx}: Botón sin icono ({btn.Text})");
            Assert.False(string.IsNullOrWhiteSpace(btn.AccessibleName), $"{ctx}: Botón sin AccessibleName");
            Assert.True(btn.MinimumSize.Width > 0 && btn.MinimumSize.Height >= 28, $"{ctx}: Botón mal dimensionado ({btn.Text})");

            if (!string.IsNullOrWhiteSpace(btn.Text))
            {
                Size measured = TextRenderer.MeasureText(
                    btn.Text,
                    btn.Font,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int minInner = measured.Width + (btn.Image?.Width ?? 0) + btn.Padding.Horizontal;
                Assert.True(btn.Width >= minInner, $"{ctx}: Botón '{btn.Text.Trim()}' demasiado estrecho ({btn.Width} < {minInner})");
            }

            Assert.True(btn.Left >= 0 && btn.Top >= 0, $"{ctx}: Botón fuera de bounds negativos ({btn.Text.Trim()} -> {btn.Bounds})");
            if (btn.Parent is { } parent && parent.ClientSize.Width > 0 && parent is not ScrollableControl { AutoScroll: true })
            {
                Assert.True(btn.Right <= parent.ClientSize.Width + 2, $"{ctx}: Botón recortado a la derecha '{btn.Text.Trim()}' ({btn.Right} > {parent.ClientSize.Width})");
                Assert.True(btn.Bottom <= parent.ClientSize.Height + 2, $"{ctx}: Botón recortado abajo '{btn.Text.Trim()}' ({btn.Bottom} > {parent.ClientSize.Height})");
            }
        }

        foreach (IGrouping<Control?, Button> group in buttons.GroupBy(b => b.Parent))
        {
            List<Button> siblings = [.. group];
            for (int i = 0; i < siblings.Count; i++)
            {
                for (int j = i + 1; j < siblings.Count; j++)
                {
                    Assert.False(siblings[i].Bounds.IntersectsWith(siblings[j].Bounds),
                        $"{ctx}: Solape de botones '{siblings[i].Text.Trim()}' ({siblings[i].Bounds}) vs '{siblings[j].Text.Trim()}' ({siblings[j].Bounds})");
                }
            }
        }

        foreach (DataGridView dgv in GetAllControls<DataGridView>(root))
        {
            Assert.False(dgv.EnableHeadersVisualStyles, $"{ctx}: Grilla sin DisableHeadersVisualStyles");
            Assert.Equal(dgv.ColumnHeadersDefaultCellStyle.BackColor, dgv.ColumnHeadersDefaultCellStyle.SelectionBackColor);
        }
    }

    private static void AssertResultDialogHighlights(
        TicketOperationResultDialog dlg,
        string expectedFolio,
        string expectedOrigin,
        string expectedDbName,
        string expectedDbFile,
        string expectedTable)
    {
        List<Label> labels = GetAllControls<Label>(dlg);
        Label folioLbl = Assert.Single(labels, l => l.Name == "LblFolioCreado");
        Label modeloLbl = Assert.Single(labels, l => l.Name == "LblFolioModelo");
        Label dbNameLbl = Assert.Single(labels, l => l.Name == "LblBaseDatosNombre");
        Label dbFileLbl = Assert.Single(labels, l => l.Name == "LblBaseDatosArchivo");
        Label tableLbl = Assert.Single(labels, l => l.Name == "LblTablaDestino");

        Assert.Equal(expectedFolio, folioLbl.Text);
        Assert.Equal(expectedOrigin, modeloLbl.Text);
        Assert.Contains(expectedDbName, dbNameLbl.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedDbFile, dbFileLbl.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedTable, tableLbl.Text, StringComparison.OrdinalIgnoreCase);

        Assert.NotEqual(Color.Black, folioLbl.ForeColor);
        Assert.NotEqual(SystemColors.Control, dbFileLbl.BackColor);
        Assert.Equal(Color.White, dbFileLbl.ForeColor);
        Assert.Equal(Color.White, tableLbl.ForeColor);

        FlowLayoutPanel weightsRow = Assert.Single(GetAllControls<FlowLayoutPanel>(dlg), f => f.Name == "WeightsSummaryRow");
        Assert.True(weightsRow.Height >= 22, $"Fila de pesos colapsada ({weightsRow.Height}px)");
        foreach (Control child in weightsRow.Controls)
        {
            Assert.True(child.Bottom <= weightsRow.ClientSize.Height + 1, $"Etiqueta de peso recortada en {dlg.Text}: {child.Text}");
        }
    }

    private sealed class FakeFirebirdRepository : IFirebirdTicketRepository
    {
        public TicketPesajeRecord SeededTicket { get; } = new()
        {
            Planta = PlantKind.Santiago,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            StorageLocation = TicketStorageLocation.DbPesajes,
            Folio = 2740,
            TipoPesajeCodigo = 1,
            Patente = "CHHW80",
            RutCliente = "89201400",
            NombreCliente = "ENV. IMPRESOS CORDILLERA SPA",
            CodigoProducto = "5300000009",
            NombreProducto = "SCRAP MIX SUPERMERCADO",
            CodigoTransportista = "17050099",
            NombreTransportista = "CRISTOFER MARTINEZ",
            GuiaDespacho = "1333023",
            CantidadFardos = 51,
            PesoBrutoKg = 30440,
            PesoTaraKg = 14990,
            PesoNetoKg = 15450,
            OperadorIngreso = "CARLOS VALDIVIA",
            OperadorSalida = "CARLOS VALDIVIA",
            Observacion1 = "GUIA 1333023 / P. ALTO / 51 FARDOS"
        };

        public Task<ConnectionProbeResult> TestConnectionAsync(FirebirdEndpointConfig endpoint, CancellationToken ct = default) =>
            Task.FromResult(new ConnectionProbeResult(true, 12, 32, 2772, 1, 2778, "01/01/2025 -> 09/12/2026", "Conectado (Simulado)"));

        public Task<FolioSnapshot> GetFolioSnapshotAsync(FirebirdEndpointConfig endpoint, CancellationToken ct = default) =>
            Task.FromResult(new FolioSnapshot(true, endpoint.EndpointSummary, "WMDBSPC.GDB", 2740, 0, 2778, 2778, "Simulado OK"));

        public Task<DailyTicketKpiSummary> GetDailyKpiSummaryAsync(FirebirdEndpointConfig endpoint, DateOnly fecha, CancellationToken ct = default) =>
            Task.FromResult(new DailyTicketKpiSummary(fecha, 2, 1, 1, 0, 0, 4));

        public Task<PlantCatalogBundle> LoadCatalogBundleAsync(FirebirdEndpointConfig endpoint, CancellationToken ct = default) =>
            Task.FromResult(new PlantCatalogBundle
            {
                BasculaHeader = new("CAMBIASO HNOS S.A.C", "VIRGINIA BRAVO 655 BOD. VICKY", "1", "Báscula Principal"),
                Clientes = [new("89201400", "5", "89201400-5", "ENV. IMPRESOS CORDILLERA SPA", "", "SANTIAGO")],
                Productos = [new("5300000009", "SCRAP MIX SUPERMERCADO", "KG")],
                Transportistas = [new("17050099", "CRISTOFER MARTINEZ")],
                Usuarios = [new(14, "14", "CARLOS VALDIVIA", "SUPERVISOR")]
            });

        public Task<IReadOnlyList<CatalogClienteItem>> GetClientesAsync(FirebirdEndpointConfig endpoint, string? search = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CatalogClienteItem>>([new("89201400", "5", "89201400-5", "ENV. IMPRESOS CORDILLERA SPA", "AV. INDUSTRIAL 100", "SANTIAGO", "ENVASES", "PUDAHUEL", "225551111", "225551112", "CAS 10", 14, 14, "CARLOS VALDIVIA", "CARLOS VALDIVIA")]);

        public Task<CatalogClienteItem> UpsertClienteAsync(FirebirdEndpointConfig endpoint, CatalogClienteItem cliente, short operatorId, bool createOnly = false, CancellationToken ct = default) =>
            Task.FromResult(cliente);

        public Task DeleteClienteAsync(FirebirdEndpointConfig endpoint, string rutRaw, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<TicketPesajeRecord>> SearchTicketsAsync(FirebirdEndpointConfig endpoint, TicketFilterCriteria filter, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TicketPesajeRecord>>([SeededTicket]);

        public Task<TicketPesajeRecord?> GetTicketByFolioAsync(FirebirdEndpointConfig endpoint, long folio, TicketStorageLocation? preferredLocation = null, CancellationToken ct = default) =>
            Task.FromResult<TicketPesajeRecord?>(folio == 2740 ? SeededTicket : null);

        public Task<DryRunExecutionResult> DryRunSaveTicketAsync(FirebirdEndpointConfig endpoint, TicketDraftInput draft, CancellationToken ct = default) =>
            Task.FromResult(new DryRunExecutionResult(true, true, "WMDBSPC.GDB", "DBPESAJES", draft.Folio, 2778, draft.Folio + 1, false, true, true,
                [new DryRunCheckItem("Prueba", "DBPESAJES", true, false, "OK")], "Dry-Run Simulado OK"));

        public Task<TicketOperationResult> SaveTicketAsync(FirebirdEndpointConfig endpoint, TicketDraftInput draft, CancellationToken ct = default) =>
            Task.FromResult(new TicketOperationResult(true, draft.Folio, draft.Folio + 1, "DBPESAJES", SeededTicket, $"Ticket Folio {draft.Folio} guardado en {endpoint.DatabaseSummary}.", draft.ModelSourceFolio, endpoint.DatabaseSummary));

        public Task<TicketOperationResult> SetAnnulledAsync(FirebirdEndpointConfig endpoint, long folio, TicketStorageLocation storage, bool annulled, string reason, short operatorId, CancellationToken ct = default) =>
            Task.FromResult(new TicketOperationResult(true, folio, 2778, "DBPESAJES", SeededTicket, "OK"));

        public Task<TicketOperationResult> DeleteTicketPermanentlyAsync(FirebirdEndpointConfig endpoint, long folio, bool adjustCounterIfLast, CancellationToken ct = default) =>
            Task.FromResult(new TicketOperationResult(true, folio, 2778, "DBPESAJES", null, "OK"));

        public Task UpsertQuickCatalogAsync(FirebirdEndpointConfig endpoint, CatalogClienteItem? cliente, CatalogProductoItem? producto, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
