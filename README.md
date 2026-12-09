<div align="center">
  <img src="installer/assets/app_logo.png" alt="Cambiaso Gestión de Scrap Logo" width="120" />
  <h1>Cambiaso · Gestión de Scrap y Pesajes v6.5.0</h1>
  <p><strong>Plataforma corporativa .NET 10 WinForms x64 autocontenida para gestión integral de scrap, sincronización dual SQLite + Firebird con folio coordinado y conexión predeterminada a <code>placilla2</code>, previsualización con Dry-Run antes de grabar, ticket PDF nativo personalizable con checkboxes universales, CRM, ERP, libro mayor e importación Firebird / Access</strong></p>

  ![Version](https://img.shields.io/badge/Version-v6.5.0-0B3C5D?style=for-the-badge)
  ![.NET 10](https://img.shields.io/badge/.NET-10.0%20WinForms%20x64-0E608A?style=for-the-badge&logo=dotnet)
  ![Self-Contained](https://img.shields.io/badge/Instalador-WiX%20v5%20Zero%20Dependencias-C9A46E?style=for-the-badge)
  ![SQLite WAL](https://img.shields.io/badge/Database-SQLite%20WAL%20v6%20%2B%20Firebird-0891B2?style=for-the-badge&logo=sqlite)
  ![Tests](https://img.shields.io/badge/Tests-45%2F45%20Passing-059669?style=for-the-badge)
  ![Warnings](https://img.shields.io/badge/Build-0%20Errors%20%7C%200%20Warnings-10B981?style=for-the-badge)
  ![License](https://img.shields.io/badge/License-MIT-475569?style=for-the-badge)
</div>

---

## Descripción

**Gestión de Scrap v6.5.0** es la plataforma corporativa de **Cambiaso Hnos. S.A.C.** *(RUT corporativo unificado `91.438.000-6`)* desarrollada en **.NET 10 (`C# 14` + Windows Forms `x64` `PerMonitorV2`)** y distribuida exclusivamente en modalidad **Zero Dependencias + Compresión Máxima** (**WiX Toolset v5.0.2 MSI** con compresión sólida `LZX High` + `.NET 10 Single-File` depurado de diagnósticos, junto a paquete **Portable ZIP Single-File**). Centraliza el ciclo operativo completo de recepción, despacho, pesaje industrial (1 y 2 mediciones) **sincronizado bidireccionalmente entre SQLite y Firebird (`WMDBSPC.GDB` y `PWAREHOUSE.FDB`, con conexión predeterminada inicial en `Santiago / Bodega Vicky · placilla2`) con incremento coordinado de folios y previsualización con prueba transaccional (*Dry-Run*) previa al guardado**, emisión y vista previa nativa de **Ticket de Pesaje PDF** (`Ctrl+B` / `Ctrl+T` / clic derecho) con **selección universal mediante checkboxes (`Datos en Ticket`)**, control de flota/patentes, CRM unificado por RUT, órdenes comerciales ERP, libro mayor inmutable de inventario y réplica automatizada del **Avance de Recepción de Scrap**.

Todo el almacenamiento opera localmente en **SQLite WAL `v6`** (`12` índices adicionales de cobertura incluyendo índices dedicados por `folio` y `folio_codigo`, `PRAGMA foreign_keys = ON`, sincronización continua de flota vehicular tras limpieza/importación, caché en memoria y consultas dirigidas de inventario/pesajes), con migración automática sin pérdida de datos históricos (`32.194+` pesajes reales), navegación agrupada por secciones, caché instantánea entre módulos, exportación nativa a Excel vía **ClosedXML** y PDF vectorial 1.4 puro `.NET 10` (`FlateDecode`), sin dependencias externas ni Office COM, con seguridad granular **RBAC** (`13` permisos).

---

## Características Principales

### Analítica e Informes (`Ctrl+1` .. `Ctrl+4`)
1. **Resumen y Avance de Recepción de Scrap (`Ctrl+1`):**
   - Abre directamente en la pestaña principal **`Avance Recepción Scrap`** con selector de **Planta** integrado y sincronizado (`Todas las Plantas`, `Santiago (Placilla 2)`, `Placilla`, `Talcahuano`), tarjetas **KPI enfocadas** en **Kg Peso Neto**, **Mismo Mes Año Ant. + Variación %**, **Proveedor con más Kilos**, **Material con más Kilos** y **Comparativo Año**, botones rápidos `Mes Anterior` y `Corte a Ayer`, **5 bloques de proveedores**, **6 categorías de material** (`MIX POST INDUSTRIA`), `BOD. VICKY`, `PROCESADORA GIAIER SPA` y exportación de libro Excel de **4 hojas con fórmulas cruzadas** (sin columna `Avance Día (Kg)`), DataBars y logo Cambiaso (`Exportar Avance Scrap (.xlsx)`).
   - Incluye pestañas complementarias de `Resumen y Gráficos`, `Comparativos YoY / MoM`, `Segmentación y Datos` (`11` dimensiones completas), ficha estadística, filtro `Excluir totales en 0` y análisis personalizado exportable con autoajuste exacto de columnas y valores numéricos nativos.
2. **Centro de Informes Empresariales (`Ctrl+2`):**
   - Rango mensual local por defecto, barra de **5 tarjetas KPI ejecutivas enfocadas** (Peso Neto de selección, Mismo Período Año Pasado + Var. %, Proveedor con más Kilos, Material con más Kilos y Comparativo Año acumulado), **9 segmentadores multi-selección** y **6 informes 100 % consistentes** con exportación Excel nítida (`KPIs y Estadísticas`, `Por Patente`, `Por Material`, etc., sin `#####` ni traslapes de logo).
3. **Análisis de Proveedores Pareto ABC (`Ctrl+3`):** Ranking ABC (clasificación precisa `0 Kg -> C`), comparativo anual bisiesto exacto, variaciones, mix de materiales, patentes y detalle de entregas.
4. **Grupos de Material — Árbol CRUD Jerárquico (`Ctrl+4`):** Árbol Padre / Subgrupo / Producto Hijo editable con Drag & Drop, protección anti-ciclos y menú contextual.

### Despliegue Global de Ticket PDF + Operación (`Ctrl+5` .. `Ctrl+7`)
5. **Ticket de Pesaje PDF, Previsualizador Integrado, Checkboxes Universales y Buscador Global por Folio (`Ctrl+B` / `Ctrl+T`):**
   - Genera tickets PDF vectoriales corporativos (`TICKET DE PESAJE COMERCIAL`, **RUT corporativo fijo `91.438.000-6`**, `N° Folio`, `PATENTE / ACOPLADO`, `CLIENTE`, `PRODUCTO`, **sin campo Transportista**, **`CANTIDAD DE FARDOS` y `GUÍA DE DESPACHO` separados lado a lado**, bloque de pesos **en columna vertical `PESO BRUTO` -> `PESO TARA` -> `PESO NETO` ampliado y destacado**, `ENTRADA A PLANTA / SALIDA DE PLANTA`, `OBSERVACIONES`, firmas y logotipo Cambiaso embebido) **sin dependencias externas**.
   - Incorpora barra universal persistente de **checkboxes (`Datos en Ticket`)** para elegir exactamente qué secciones y campos se visualizan, imprimen o exportan a PDF desde `TicketPesajePreviewDialog`, `PesajePreCreatePreviewDialog` y la aplicación paralela `Tickets Firebird Directo`.
   - Previsualizador nativo integrado (`TicketPesajePreviewDialog`) con zoom, `Ctrl + Rueda`, buscador global por Folio (soporte para ceros iniciales `002740` / `2740`), filtro por planta, selector de coincidencias múltiples, `Guardar PDF...` (`TICKET_PDF_EXPORTADO` en `audit_log`), impresión directa Windows (`PrintDocument`) y botón `Abrir PDF`.
   - Accesible desde **cualquier formulario** mediante el **buscador `Folio:` en la barra superior (`Ctrl+B` / `Ctrl+T`)**, **botón `Ticket PDF`**, **clic derecho** en grillas/árbol o **doble clic** sobre pesajes, además de **`Ver Ticket PDF`** dentro de `PesajeEditorDialog`.
6. **Pesajes Industriales Sincronizados (SQLite + Firebird), Folio Coordinado y Previsualización con Prueba (`Ctrl+5`):**
   - **Previsualización + Prueba Previa (*Dry-Run*) antes de Grabar (`PesajePreCreatePreviewDialog`):** Muestra la **vista previa visual 1:1 del Ticket de Pesaje**, el **Folio sincronizado exacto (`max(SQLite, Firebird)`) y el siguiente Folio posterior (`Folio + 1`)**, y ejecuta pruebas transaccionales con `ROLLBACK` en **SQLite WAL** y **Firebird** (conectividad TCP 3050, verificación de tablas, colisión de folio, catálogos `DBCLIENTES`/`DBPRODUCTOS`/`CLI_PROV`/`PRODUCTOS` e `INSERT + ROLLBACK`) antes de escribir registros definitivos.
   - **Escritura Dual Coordinada e Incremento en Ambas BDs (`WMDBSPC.GDB` y `PWAREHOUSE.FDB`):** Aplica el mismo folio en SQLite y Firebird dentro de coordinación transaccional (revirtiendo SQLite si falla Firebird), avanzando `DBFOLIOS.FLPESAJE` en Santiago/Placilla (`DBPESAJES` / `DBTRANSITO`) y `PARAMETROS.IDPSJ` en Talcahuano (`PESAJES` + `PESAJES_ITEMS`), junto a correcciones/anulaciones (`FIREBIRD_SYNC_PESAJE` en `audit_log`).
   - Cálculo obligatorio `Neto = Bruto - Tara` con rechazo de pesos idénticos y tolerancias sobre decimales exactos, flujo de 2 pasos que preserva fecha/hora y valor de la 1ª medición sin alterar inventario prematuramente, historial inmutable (`pesajes_historial`), trazabilidad ERP (`OrdenCompra`, `OrdenVenta`, `RecepcionMaterial`, `EntregaDespacho`, `TrasladoInterno`), transacciones atómicas de pesaje + inventario y libro mayor inmutable de stock (`Entradas - Salidas + Ajustes == StockActual`).
7. **CRM Unificado, Catálogo de Materiales y Flota (`Ctrl+6`):**
   - Entidades únicas por RUT validado con Módulo 11, **Ficha 360°** con carga diferida por subpestaña, documentos comerciales, catálogo maestro con unidad/tolerancia `%` y normalización de patentes (`AB-CD-12` == `abcd12`).
8. **Importador BD Firebird / Access (`Ctrl+7`):** Comparador **Ver Diferencias vs SQLite** (detecta `Nuevos`, `Con diferencia` campo-a-campo y huérfanos `Solo en SQLite`), **Importar Incremental** (con actualización opcional protegida para pesajes ERP) y **Limpiar e Importar desde Cero** (`Solo planta`, `Todos los pesajes` o `Base operacional completa` preservando usuarios, perfiles y árbol), disponible con paridad total para Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) y Access (`.mdb`/`.accdb`), más bitácora trazable `import_history`.

### Administración (`Ctrl+8`)
9. **Seguridad RBAC, Auditoría e Integridad (`Ctrl+8`):** `13` permisos granulares, contraseñas `PBKDF2-SHA256`, protección del último administrador activo, `audit_log` en hora local, apertura automática en Auditoría para perfiles Auditores, verificación `PRAGMA quick_check` y respaldo SQLite en caliente.

---

## Requisitos

| Componente | Requisito para Usuario Final (Instalador / Portable) | Requisito para Compilación / Desarrollo |
| :--- | :--- | :--- |
| **Sistema Operativo** | Windows 10 / Windows 11 (`x64`) | Windows 10 / Windows 11 (`x64`) |
| **Runtime `.NET`** | **Incluido (Zero Dependencias)** | **.NET 10 SDK (`10.0.100+`)** |
| **Microsoft Office** | No requerido (`ClosedXML` nativo) | No requerido |
| **Empaquetador** | — | **WiX Toolset v5 (`WixToolset.Sdk/5.0.2` via NuGet)** |
| **Importación Access** *(opcional)* | Microsoft Access Database Engine (`ACE.OLEDB`) solo al leer `.mdb`/`.accdb` | Microsoft Access Database Engine |

---

## Instalación

Descargue los paquetes desde **[GitHub Releases — v6.5.0](https://github.com/barriagada666-collab/GESTION_SCRAP/releases/tag/v6.5.0)** o desde la carpeta local `Instalador\`:

| Artefacto | Modalidad | Uso Recomendado |
| :--- | :--- | :--- |
| `GestionScrap_Setup_v6.5.0_x64_SelfContained.msi` | Instalador **WiX Toolset v5.0.2 MSI Zero Dependencias** (`LZX High`, `39,95 MiB`) | **Recomendado** — estación limpia o despliegue GPO sin requisitos previos ni UAC |
| `GestionScrap_Portable_v6.5.0_win-x64.zip` | Paquete **Portable Single-File** autocontenido (`47,01 MiB`) | Descomprimir un único `GestionScrap.exe` y ejecutar sin instalar |
| `checksums_sha256.txt` | Verificación SHA-256 | Validar integridad mediante `Get-FileHash -Algorithm SHA256` |

### Despliegue Silencioso (Desatendido MSI)

```cmd
:: Instalación silenciosa para usuario actual (sin elevación UAC, conserva base de datos existente)
msiexec /i GestionScrap_Setup_v6.5.0_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa para toda la estación (administrador / GPO)
msiexec /i GestionScrap_Setup_v6.5.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación silenciosa
msiexec /x GestionScrap_Setup_v6.5.0_x64_SelfContained.msi /qn /norestart
```

---

## Configuración

- **Base de datos SQLite WAL (`v6`):** `%LocalAppData%\GestionScrap\gestion_scrap.db` *(conservada y migrada automáticamente sin pérdida al actualizar)*.
- **Configuración cifrada (DPAPI):** `%LocalAppData%\GestionScrap\settings.json` *(rutas locales y endpoints Firebird por planta)*.
- **Bitácoras diagnósticas sanitizadas:** `%LocalAppData%\GestionScrap\logs\gestionscrap_YYYY-MM-DD.log` *(retención automática de 30 días sin exposición de credenciales)*.
- **Parámetros corporativos de conexión Firebird:** configurables desde la barra superior (**`Config. BD`**) indicando servidor IP, puerto (`3050`), ruta `.GDB`/`.FDB` y credenciales autorizadas.

---

## Uso

1. **Inicio de sesión:** Ingrese con la cuenta administrativa aprovisionada por TI / Operaciones y actualice su contraseña desde **Mi Clave** o **Seguridad y Perfiles (`Ctrl+8`)**.
2. **Navegación rápida (`Ctrl+1` .. `Ctrl+8`, `Ctrl+NumPad1..8`, `Ctrl+F` y `F5`):**
   - `Ctrl+1`: **Resumen y Avance** con pestaña principal **`Avance Recepción Scrap`** (`Mes Anterior`, `Corte a Ayer` y `Exportar Avance Scrap (.xlsx)`), KPIs, YoY/MoM y segmentación.
   - `Ctrl+2`: **Informes Pesajes** (9 segmentadores multi-selección).
   - `Ctrl+3`: **Análisis Proveedores ABC** (Pareto, mix y evolución).
   - `Ctrl+4`: **Grupos de Material** (árbol CRUD Padre / Subgrupo / Producto).
   - `Ctrl+5`: **Pesajes y ERP** (1/2 mediciones, órdenes e inventario).
   - `Ctrl+6`: **CRM y Maestros** (clientes/proveedores por RUT, materiales, patentes).
   - `Ctrl+7`: **Importador BD** (sincronización directa Firebird / Access).
   - `Ctrl+8`: **Seguridad y Perfiles** (RBAC `13` permisos, auditoría y respaldo SQLite).
   - `Ctrl+F` / `Ctrl+B` / `Ctrl+T` / `F5`: Enfocar búsqueda activa / enfocar buscador global de `Folio:` / abrir visor `Ticket PDF` / recargar pestaña activa con caché inteligente entre vistas.
3. **Menú contextual (`Clic derecho`):** Disponible en todas las grillas operacionales, árbol de grupos y formularios para visualizar **Ticket de Pesaje (PDF)**, buscar ticket por Folio, ejecutar acciones directas, copiar celdas y exportar a Excel.

---

## Capturas y Activos Visuales

<div align="center">
  <img src="installer/assets/cambiaso_wordmark.png" alt="Identidad Visual Corporativa Cambiaso Hnos. S.A.C." width="340" />
</div>

- La interfaz incorpora identidad corporativa Cambiaso embebida con cero dependencias externas (tema azul petróleo `#0B3C5D`, cabecera oscura `#0B253A`, acento cian `#0891B2`, dorado `#C9A46E`), escalado `PerMonitorV2` para pantallas estándar y High-DPI, gráficos vectoriales GDI+ (`DashboardChartControl`) y asistente de instalación HiDPI generados vía [AssetBuilder](installer/AssetBuilder/Program.cs).
- Las verificaciones geométricas STA y actas de auditoría visual se documentan en [PRUEBAS_QA.md](docs/PRUEBAS_QA.md) y [INFORME_AUDITORIA_Y_VALIDACION_v4.1.0.md](docs/evidencias/v4.1.0/INFORME_AUDITORIA_Y_VALIDACION_v4.1.0.md).

---

## Compilación y Pruebas desde Código Fuente

```powershell
# 1. Restaurar dependencias (.NET 10)
dotnet restore GestionScrap.sln

# 2. Compilar en Debug y Release (TreatWarningsAsErrors=true: 0 errores / 0 advertencias)
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers

# 3. Ejecutar la suite automatizada completa (45/45 pruebas xUnit)
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal

# 4. Empaquetar Release (WiX Toolset v5.0.2 MSI LZX High + Portable Single-File ZIP + checksums_sha256.txt)
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
```

---

## Versionado e Historial de Cambios

Este proyecto sigue **Versionado Semántico (`SemVer`)** centralizado en [Directory.Build.props](Directory.Build.props) y expuesto en runtime mediante [AppMetadata.cs](src/GestionScrap.Domain/AppMetadata.cs).

- **Versión actual:** `v6.5.0` (`AssemblyVersion` / `FileVersion`: `6.5.0.0`)
- **Resumen histórico:**
  - **`v6.5.0`:** Rediseño corporativo universal de Tickets PDF y visuales en **`Gestión de Scrap`** y **`Tickets Firebird Directo v1.1.0`**: eliminación de Transportista en ticket/visualizador, **`Cantidad de Fardos` y `Guía de Despacho` lado a lado**, **RUT institucional fijo `91.438.000-6`**, bloque de pesos **en columna vertical (`PESO BRUTO`, `PESO TARA` y `PESO NETO` ampliado y resaltado)**, **checkboxes universales persistentes (`TicketDisplayOptions`)** y **planta predeterminada `Santiago (placilla2)`** (`45/45` + `10/10` pruebas `xUnit`).
  - **`v6.4.0`:** **Sincronización dual automática SQLite + Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) al crear, iniciar/completar 2ª medición, autorizar, corregir o anular pesajes**, coordinación e **incremento simultáneo de folios (`DBFOLIOS.FLPESAJE` / `PARAMETROS.IDPSJ` y `MAX(folio)+1`)**, **Previsualización con Prueba Transaccional (*Dry-Run ROLLBACK* + Ticket PDF visual)** antes de confirmar en [`PesajePreCreatePreviewDialog`](src/GestionScrap.Desktop/Forms/Dialogs/PesajePreCreatePreviewDialog.cs) (`44/44` pruebas xUnit).
  - **`v6.3.0`:** Generador vectorial **Ticket de Pesaje PDF 1.4 sin dependencias externas** (`PdfTicketExportService` puro `.NET 10` con `FlateDecode` y logotipo Cambiaso), **Previsualizador In-App** (`TicketPesajePreviewDialog`) con zoom/impresión nativa, **buscador global por Folio (`Ctrl+B` / `Ctrl+T`)**, acceso en **todos los 8 módulos** mediante botón **`Ticket PDF`** y **clic derecho** (más **`Ver Ticket PDF`** en `PesajeEditorDialog`), migración SQLite **`v6`** (`idx_pesajes_folio_global` / `idx_pesajes_folio_codigo`) y auditoría `TICKET_PDF_EXPORTADO` (`42/42` pruebas xUnit).
  - **`v6.2.0`:** Selector de **Planta** en **Avance Recepción Scrap** (`Ctrl+1`), eliminación de `Avance Día (Kg)` en exportado Excel de 4 hojas (`ANALISIS DE PROVEEDORES` `A..G` + panel `I..M`), **KPIs ejecutivos enfocados** (`Kg Peso Neto`, `Mismo Mes Año Ant. + Var %`, `Proveedor Top`, `Material Top` y `Comparativo Año`), corrección integral de anchos Excel ClosedXML (eliminación de `#####`, `##` y traslapes logo/título) y migración SQLite **`v5`** con sincronización automática de flota vehicular tras limpieza/importación (`41/41` pruebas xUnit).
  - **`v6.1.0`:** Importador Firebird y Access `.mdb`/`.accdb` con paridad total de **detección de diferencias vs SQLite**, **carga incremental** y **limpieza e importación desde cero**.
  - **`v6.0.0`:** Auditoría integral de negocio, cálculo, seguridad e UI/UX (`40/40` pruebas xUnit), atomicidad transaccional pesaje-inventario, esquema SQLite `v4`, reordenamiento de menú en `3` secciones (`Analítica`, `Operación`, `Administración`) y empaquetado zero-dependencias optimizado (`WiX Toolset v5.0.2` `LZX High`).
  - **`v5.2.0`:** Migración completa del instalador a **WiX Toolset v5 MSI** (`WixToolset.Sdk/5.0.2`), empaquetado `.NET 10 Single-File` con compresión sólida `LZX High`, instalación dual `perUserOrMachine` sin UAC por defecto, accesos directos y branding WiX Cambiaso.
  - **`v5.1.0`:** Promoción de **`Avance Recepción Scrap`** a Tab 0 principal + KPI dorado en `Resumen y Avance`, homogeneización completa de todos los exportados Excel, pulido gráfico High-DPI y distribución única **Zero Dependencias**.
  - **`v5.0.0`:** Plataforma unificada CRM, ERP, pesajes de 1/2 mediciones, flota, libro mayor de inventario, 9 segmentadores multi-selección y réplica completa **`Avance Recepción de Scrap`**.
  - **`v4.1.1` / `v4.1.0` / `v4.0.0`:** Auditoría SQLite WAL, `.NET 10 x64`, comparativos YoY/MoM y ajuste UI High-DPI.

Consulte el detalle completo en [CHANGELOG.md](docs/CHANGELOG.md) y [Notas de Versión v6.5.0](docs/releases/README-v6.5.0.md).

---

## Documentación Técnica

- [Arquitectura del Sistema](docs/ARQUITECTURA.md) · [Modelo de Datos y Diccionario](docs/MODELO_DATOS_Y_DICCIONARIO.md) · [Manual Funcional](docs/MANUAL_FUNCIONAL.md)
- [Guía de Compilación](docs/COMPILACION.md) · [Guía de Despliegue](docs/DESPLIEGUE.md) · [Seguridad y RBAC](docs/SEGURIDAD.md) · [Pruebas QA](docs/PRUEBAS_QA.md)

---

## Créditos y Licencia

- **Organización:** **Cambiaso Hnos. S.A.C.** — División Scrap, Básculas y Logística Industrial.
- **Mantención y Desarrollo:** Área de Informática y Sistemas Operacionales ([barriagada666-collab/GESTION_SCRAP](https://github.com/barriagada666-collab/GESTION_SCRAP)).
- **Licencia:** Distribuido bajo licencia **[MIT](LICENSE)** — Copyright © 2026 **Cambiaso Hnos. S.A.C.**
