# Tickets de Pesaje Firebird (Directo) — v2.0.0

Aplicación de escritorio paralela e independiente (**Zero Dependencias · `.NET 11 win-x64`**) diseñada para operar **CRUD completo directo de Tickets y Clientes sobre bases de datos Firebird remotas** (`WMDBSPC.GDB` y `PWAREHOUSE.FDB`), sin intervenir ni modificar la aplicación principal `Gestión de Scrap` ni depender de SQLite local.

---

## Capacidades Principales (v2.0.0)

1. **Interfaz Corporativa Responsiva HiDPI, Bordes Institucionales e Iconografía Vectorial:**
   - Encabezado reorganizado en dos niveles sin recortes ni colapsos en resolución mínima (`1120x680`), barras auto-adaptables (`BuildAutoWrapToolbar`) en filtros, previsualizador PDF (`Alejar`, `Ajustar`, `Acercar`) y editor (`Entrada`/`Salida`/`Folio`).
   - Tarjetas KPI (`4x2`) y contenedores de grillas con bordes corporativos Cambiaso (`#CBD5E1` / `#0E608A`) y conteo diario vivo (**`N° Tickets Hoy · Recepción`**, **`N° Hoy · Mov. Interno`** y **`N° Hoy · Despacho`**).
2. **Maestro CRUD Completo de Clientes (`ClientesCrudDialog` · `DBCLIENTES` / `CLI_PROV`):**
   - Banner visual superior indicador de modo activo (**Crear Nuevo Cliente** vs **Editando Cliente**), buscador adaptable que nunca recorta botones, tabla responsiva `Teléfono / Fax` y trazabilidad ordenada **`Ingr. por:` / `Modif. por:`** (`DBUSUARIOS`).
   - Acceso directo desde **`Clientes CRUD`** en encabezado/barra de operaciones y desde el botón `CRUD` en `Cliente / RUT`, con cálculo automático **`Calc. DV`** (Módulo 11) y eliminación protegida *(verifica referencias en `DBPESAJES` / `DBTRANSITO` / `PESAJES_ITEMS`)*.
3. **Conexión Directa Remota Multi-Planta (`192.168.2.56:3050`, predeterminada `placilla2`):**
   - `Santiago / Bodega Vicky (placilla2)` *(Predeterminada)* — `WMDBSPC.GDB`
   - `Placilla Planta 1 (placilla)` — `WMDBSPC.GDB`
   - `Talcahuano (thno)` — `PWAREHOUSE.FDB`
   - Administración independiente de endpoints en `%LocalApplicationData%\FirebirdTicketsDirecto\endpoints.json` con cifrado Windows DPAPI, selección persistente de planta predeterminada y diagnóstico TCP/esquema en vivo (`Config. BDs`).
4. **Clonación desde Ticket Folio Modelo (ej. Folio `2740` -> Nuevo Ticket):**
   - Buscador superior **`Clonar Folio Modelo`** y acción contextual en grilla: carga cliente, producto, patente, acoplado, chofer, origen/destino, fardos, guía, operador y observaciones desde cualquier ticket existente en Firebird y asigna automáticamente el **siguiente Folio libre (`DBFOLIOS.FLPESAJE` / `PARAMETROS.IDPSJ`)** con fechas actualizadas.
5. **CRUD Completo Directo de Tickets sobre Firebird:**
   - **Create / Read / Update / Delete:** Soporta ticket completo (`DBPESAJES`), `1ª Medición En Tránsito` (`DBTRANSITO`), completado de `2ª Medición`, modificación, anulación/reactivación y eliminación física confirmada por Folio con prueba previa *Dry-Run (`ROLLBACK`)*.
6. **Formato Ticket Corporativo + Cuadro de Pesos Ajustado + PDF 1:1 sin dependencias:**
   - Encabezado corporativo unificado con **RUT institucional Cambiaso `91.438.000-6`**, sin campo Transportista, y **`CANTIDAD DE FARDOS:` / `GUÍA DE DESPACHO:`** lado a lado sin truncamientos.
   - Bloque de pesos en **columna vertical con ancho ajustado dinámicamente al texto y números en negro (`#000000`) sobre fondo blanco, delimitado con bordes corporativos Cambiaso (`#0B3C5D` + acento dorado `#C9A46E`)**, separando `PESO NETO` en doble marco resaltado y evitando colisiones o espacios laterales sobrantes.
   - Barra universal de **Checkboxes (`Datos en Ticket`)** persistida en pantalla principal, visor PDF modal y diálogo Dry-Run, más visor 1:1, impresión nativa y generador **PDF 1.4 vectorial (`NativeTicketPdfExporter`)**.

---

## Estructura del Proyecto

- `src/FirebirdTickets.Core/` — Modelos de dominio, parser `GUIA`/`FARDOS`, `TicketTemplateCloner`, opciones de visualización y `NativeTicketPdfExporter`.
- `src/FirebirdTickets.Data/` — `EndpointConfigStore` (DPAPI) y `FirebirdTicketRepository` (TCP/IP directo Firebird).
- `src/FirebirdTickets.Desktop/` — Interfaz WinForms High-DPI (`MainForm`, `ClientesCrudDialog`, `DryRunConfirmDialog`, `TicketPdfModalDialog`, `TicketDisplayOptionsPanel`, `ConfirmDeleteTicketDialog`, `EndpointsConfigDialog`, `QuickCatalogDialog`).
- `tests/FirebirdTickets.Tests/` — Pruebas unitarias, ciclo CRUD completo en Firebird aislado (`WMDBSPC` + `PWAREHOUSE`), prueba remota *Dry-Run (`ROLLBACK`)* y auditoría WinForms STA.
- `installer/FirebirdTickets.Installer/` — Empaquetador **WiX Toolset v7 (`7.0.1`, compresión máxima `high` / LZX)**.

---

## Compilación y Empaquetado

```powershell
# Compilación Debug y Release + pruebas xUnit + Portable ZIP Ultra + MSI WiX v7.0.1
.\scripts\Build-Release.ps1
```
