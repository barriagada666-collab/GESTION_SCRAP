# Arquitectura Técnica · Gestión de Scrap v6.5.0 (.NET 10)

## 1. Visión General

**Gestión de Scrap v6.5.0** implementa una arquitectura limpia de cuatro capas sobre **.NET 10 (`net10.0` / `net10.0-windows`)**, consolidando en **8 módulos agrupados en 3 secciones (`ANALÍTICA E INFORMES`, `OPERACIÓN Y MAESTROS`, `ADMINISTRACIÓN`)** la gestión unificada **CRM (Clientes/Proveedores)**, **Operaciones ERP**, **Pesajes Industriales (1 y 2 mediciones) sincronizados bidireccionalmente en SQLite + Firebird con folio coordinado, planta predeterminada `Santiago (placilla2)` y previsualización con prueba previa (*Dry-Run*)**, **emisión y previsualización nativa de Ticket de Pesaje PDF sin dependencias externas** (**RUT corporativo `91.438.000-6`**, sin campo Transportista, **Cantidad de Fardos y Guía lado a lado**, bloque **Bruto / Tara / Neto en columna vertical** con Neto resaltado y **Checkboxes universales persistentes**) + **buscador global por Folio (`Ctrl+B` / `Ctrl+T` / clic derecho / botón en todos los módulos)**, **Flota de Vehículos/Patentes**, **Libro Mayor Inmutable de Inventario**, **Centro de Informes con 9 segmentadores multi-selección**, **Avance Recepción Scrap por Planta**, **Árbol de Grupos de Material**, **Análisis Pareto ABC**, **Importador Firebird/Access** y **Seguridad RBAC (`13` permisos)**.

```text
+-----------------------------------------------------------------------------+
|                      GestionScrap.Desktop (WinForms UI)                     |
|  SplashForm · LoginForm · MainForm (Folio Ctrl+B · Ticket PDF Ctrl+T)       |
|  TicketPesajePreviewDialog · TicketDisplayOptionsBar · TicketVisualRenderer |
+--------------------------------------+--------------------------------------+
                                       |
                                       v
+-----------------------------------------------------------------------------+
|                    GestionScrap.Application (Casos de Uso)                  |
|  EnterpriseApplicationService · WeighingRules · ScrapApplicationService     |
|  BusinessRules · SecuritySessionService · DefaultRoleProfiles · DTOs        |
+--------------------------------------+--------------------------------------+
                                       |
                   +-------------------+-------------------+
                   |                                       |
                   v                                       v
+------------------------------------+   +------------------------------------+
|     GestionScrap.Domain (Núcleo)   |   |    GestionScrap.Infrastructure     |
|  Entidades CRM/ERP/Pesajes/Flota/  |   |  SqliteScrapRepository (WAL v6)    |
|  TicketPesajePdfModel · RutChileno |   |  PdfTicketExportService (.NET 10)  |
|  PatenteChilena · IPdfTicketExport |   |  FirebirdSyncService (TCP 3050)    |
|  IScrapRepository · IEnterprise    |   |  ClosedXmlExcelExportService       |
+------------------------------------+   |  MdbMigrationService · DPAPI Store |
                                         +------------------------------------+
```

## 2. Capas y Responsabilidades

### 2.1 `GestionScrap.Domain` (`net10.0`, cero dependencias externas)
- **Entidades:** `Pesaje` (extendido con `FolioCodigo`, `UnidadMedida`, `Estado`, `OperacionId`, `VehiculoId`, `PrimeraMedicionKg/Utc`, `SegundaMedicionKg/Utc`, `PesoEsperadoKg`, `AjusteManualAutorizado`), `TicketPesajePdfModel`, `TicketDisplayOptions`, `FirebirdFolioSnapshot`, `FirebirdDryRunResult`, `FirebirdPesajeSyncResult`, `Cliente` (CRM unificado `EsCliente`/`EsProveedor`/`RutNormalizado`), `Producto` (catálogo extendido con `ToleranciaDiferenciaPct` y `Activo`), `Vehiculo`, `TipoPesajeConfig`, `OperacionComercial`, `InventarioMovimiento`, `InventarioExistencia`, `PesajeHistorialCambio`, `DocumentoAsociado`, `MaterialGroupNode`, `PerfilUsuario`, `Usuario`, `AuditLogEntry`, `ImportacionHistorial`.
- **Objetos de Valor:** `RutChileno` (`Clean`, `NormalizeBody`, `Matches` con verificación estricta de DV, `ComputeDv`, `ValidateAndFormat`) y `PatenteChilena` (`Normalize` sin guiones colgantes, `IsValidFormat`, `FormatDisplay`, `MatchesExact`, `MatchesPartial`).
- **Contratos:** `IScrapRepository` (con `SearchPesajesByFolioAsync`), `IEnterpriseRepository` (con `IsFolioAvailableAsync`, `DryRunPesajeWithInventoryRollbackAsync`, sobrecargas `beforeCommitAsync` en `SavePesajeIndustrialAsync` / `SavePesajeWithInventoryAtomicAsync`, consultas dirigidas), `IFirebirdSyncService` (con `GetRemoteFolioSnapshotAsync`, `DryRunPesajeSyncAsync` y `SyncPesajeAsync`), `IAppSettingsStore`, `IExcelExportService`, `IPdfTicketExportService`, `IMdbMigrationService`, `IAuthService`, `IAppLogger`.

### 2.2 `GestionScrap.Application` (`net10.0`)
- **`WeighingRules`:** Reglas puras deterministas de cálculo `Neto = Bruto - Tara` (incluyendo rechazo de mediciones idénticas en flujo de 2 pasos), validación de consistencia de unidades (`KG`/`TON`), bloqueo de sobrescritura manual sin autorización, evaluación precisa (sin redondeo prematuro y finita) de tolerancias y determinación del signo de impacto en inventario.
- **`EnterpriseApplicationService` (partial + `.DualSync.cs`):** Casos de uso CRM 360°, materiales, flota, tipos de pesaje, **previsualización con prueba *Dry-Run* (`PreviewPesajeWithDualProbeAsync`) y sincronización dual coordinada SQLite + Firebird con bloqueo `DualSyncLock` e incremento de folios en ambas BDs (`RegistrarPesajeCompletoWithSyncAsync`, `IniciarPesajeDosMedicionesWithSyncAsync`, `CompletarSegundaMedicionWithSyncAsync`, autorizaciones, correcciones y anulaciones)**, persistencia atómica transaccional pesaje + inventario, guardas RBAC completas, órdenes ERP y motor unificado de informes.
- **`ScrapApplicationService` y `BusinessRules`:** Analítica ejecutiva YoY (alineación exacta de fin de mes en años bisiestos)/MoM (`allInScope` sobre rangos de un solo mes y cubetas de tendencia seguras), las `11` dimensiones completas de `SegmentacionDimension`, recorrido `O(N)` memoizado del árbol de materiales, ABC sin redondeo prematuro (`0 Kg -> C`), réplica `AvanceRecepcionScrap`, importación Firebird/Access y generación de tickets PDF (`SearchPesajesByFolioAsync`, `BuildTicketPdfModelAsync`, `GenerateTicketPdfBytesAsync`, `ExportTicketPdfAsync` + auditoría `TICKET_PDF_EXPORTADO`).

### 2.3 `GestionScrap.Infrastructure` (`net10.0`)
- **`SqliteScrapRepository` (partial + `.Enterprise.cs`):** Persistencia embebida SQLite WAL con `SqliteCacheMode.Private`, `PRAGMA foreign_keys = ON`, `busy_timeout = 5000`, `synchronous = NORMAL`, `temp_store = MEMORY`, `cache_size = -16000` por conexión, migraciones idempotentes `v1..v6` (`12` índices adicionales incluyendo `idx_pesajes_folio_global` y `idx_pesajes_folio_codigo`, caché de `PRAGMA table_info` y backfill de flota), índice único parcial `idx_inv_mov_pesaje_activo`, transacciones atómicas `SavePesajeWithInventoryAtomicAsync`, comandos preparados en `UpsertClientesAsync`/`UpsertProductosAsync`, `COLLATE NOCASE` indexado en `GetUsuarioByUsernameAsync`, respaldo post-verificado con guarda anti-auto-copia y verificación `PRAGMA quick_check` + `foreign_key_check`.
- **`PdfTicketExportService`, `FirebirdSyncService`, `MdbMigrationService`, `ClosedXmlExcelExportService`, `AppSettingsStore` (escritura atómica temporal + logs diagnósticos), `FileAppLogger` (redacción automática de secretos).**

### 2.4 `GestionScrap.Desktop` (`net10.0-windows`, WinForms `PerMonitorV2`)
- **8 Módulos + Previsualizador PDF Integrado (`Ctrl+1..Ctrl+8`, `Ctrl+NumPad1..8`, `Ctrl+B`, `Ctrl+T`, `Ctrl+F`, `F5`):** `Resumen y Avance` (`Ctrl+1`), `Informes Pesajes` (`Ctrl+2`), `Análisis Proveedores` (`Ctrl+3`), `Grupos de Material` (`Ctrl+4`), `Pesajes y ERP` (`Ctrl+5`), `CRM y Maestros` (`Ctrl+6`), `Importador BD` (`Ctrl+7`) y `Seguridad y Perfiles` (`Ctrl+8`). Todos incorporan botón `Ticket PDF`, menú contextual con clic derecho (`OpenSelectedTicketPdf` vía `UiHelpers.AttachTicketPdfHandlers`), buscador global de Folio y previsualizador GDI+ `TicketPesajePreviewDialog` (`TicketPesajeVisualRenderer`) con zoom e impresión nativa.
- **Optimización de Velocidad UI:** Cambio instantáneo (`0 ms`) mediante `MarkDirty()` + `ActivateOnShowAsync`, propagación selectiva `DataChanged`, carga diferida de subpestañas en `Pesajes y ERP` (`4->1`) y `CRM y Maestros` (`3->1`), caché de grupos de material, supresión de recargas redundantes de eventos (`_suppressSelectionEvents` / `_suppressFilterEvents` / `_suppressTreeEvents`), menús contextuales y diálogos modales High-DPI con icono y tecla `Enter`.
