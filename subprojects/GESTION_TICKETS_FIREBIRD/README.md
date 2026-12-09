# Tickets de Pesaje Firebird (Directo) — v1.3.0

Aplicación de escritorio paralela e independiente (**Zero Dependencias · `.NET 10 win-x64`**) diseñada para operar **CRUD completo directo de Tickets y Clientes sobre bases de datos Firebird remotas** (`WMDBSPC.GDB` y `PWAREHOUSE.FDB`), sin intervenir ni modificar la aplicación principal `Gestión de Scrap` ni depender de SQLite local.

---

## Capacidades Principales (v1.3.0)

1. **Tablero KPI Reparado y Conteo Diario de Movimientos (`HOY`):**
   - Barra superior de **8 tarjetas KPI HiDPI (`4x2`)** sin recortes verticales ni filas colapsadas: estado en tiempo real de Firebird, tickets en vista, tránsito en `DBTRANSITO`, próximo folio libre, anulados y conteo diario vivo (**`N° Tickets Hoy · Recepción`**, **`N° Hoy · Mov. Interno`** y **`N° Hoy · Despacho`**, mostrando `0` limpio cuando no existen movimientos en la jornada).
2. **Maestro CRUD Completo de Clientes (`ClientesCrudDialog` · `DBCLIENTES` / `CLI_PROV`):**
   - Acceso directo desde **`Clientes CRUD`** en la barra de operaciones y en el campo `Cliente / RUT` del editor.
   - Alta, búsqueda, edición y eliminación protegida *(verifica referencias en `DBPESAJES` / `DBTRANSITO` / `PESAJES_ITEMS`)* con todos los campos tributarios e históricos de `DBCLIENTES`: **`Rut`**, **`Digito` (Módulo 11 automático)**, **`Nombre`**, **`Giro`**, **`Dirección`**, **`Ciudad`**, **`Comuna`**, **`Teléfono`**, **`Fax`**, **`Casilla`** y trazabilidad **`Ingr. por:` / `Modif. por:`**.
3. **Conexión Directa Remota Multi-Planta (`192.168.2.56:3050`, predeterminada `placilla2`):**
   - `Santiago / Bodega Vicky (placilla2)` *(Predeterminada)* — `WMDBSPC.GDB`
   - `Placilla Planta 1 (placilla)` — `WMDBSPC.GDB`
   - `Talcahuano (thno)` — `PWAREHOUSE.FDB`
   - Administración independiente de endpoints en `%LocalApplicationData%\FirebirdTicketsDirecto\endpoints.json` con cifrado Windows DPAPI, selección persistente de planta predeterminada y diagnóstico TCP/esquema en vivo (`Config. BDs`).
4. **Clonación desde Ticket Folio Modelo (ej. Folio `2740` -> Nuevo Ticket):**
   - Buscador superior **`Clonar Folio Modelo`** y acción contextual en grilla: carga cliente, producto, patente, acoplado, chofer, origen/destino, fardos, guía, operador y observaciones desde cualquier ticket existente en Firebird y asigna automáticamente el **siguiente Folio libre (`DBFOLIOS.FLPESAJE` / `PARAMETROS.IDPSJ`)** con fechas actualizadas.
5. **CRUD Completo Directo de Tickets sobre Firebird:**
   - **Create:** Ticket completo (`DBPESAJES` / `PESAJES + PESAJES_ITEMS`) o `1ª Medición En Tránsito` (`DBTRANSITO`), con creación automática opcional de catálogos faltantes (`DBCLIENTES`, `DBPRODUCTOS`, `DBTRANSP`, `DBCHOFERES` / `CLI_PROV`, `PRODUCTOS`) e incremento coordinado de `DBFOLIOS` / `PARAMETROS`.
   - **Read:** Grilla filtrable por Folio, Patente, Cliente, Material, Guía, Estado (`Completados`, `En Tránsito`, `Anulados`) y rango de fechas.
   - **Update:** Edición de pesos, entidades, fechas/horas, observaciones y **Completado de 2ª Medición (`DBTRANSITO -> DBPESAJES`)**.
   - **Delete / Annul:** Anulación/Reactivación lógica (`ANULADO = '1'/'0'` / `ESTADO = 9`) y eliminación física confirmada por Folio (`DELETE`) con retroceso opcional de correlativo si era el último folio creado.
6. **Formato Ticket Corporativo + Checkboxes Universales + PDF 1:1 sin dependencias:**
   - Encabezado corporativo unificado con **RUT institucional Cambiaso `91.438.000-6`** en todas las plantas.
   - **Sin campo Transportista** en comprobantes ni editor visual; **Cantidad de Fardos** y **Guía de Despacho** presentados por separado uno al lado del otro.
   - Bloque de pesos en **columna vertical con marco y borde negro sobre fondo blanco** (`Peso Bruto`, `Peso Tara` y **`Peso Neto` ampliado y resaltado con doble marco negro**), con **textos y números en negro centrados y cercanos entre sí**.
   - Barra universal de **Checkboxes (`Datos en Ticket`)** persistida en pantalla principal, visor PDF modal y diálogo Dry-Run.
   - Visor 1:1 integrado, impresión directa Windows y generador nativo **PDF 1.4 vectorial (`NativeTicketPdfExporter`)**.

---

## Estructura del Proyecto

- `src/FirebirdTickets.Core/` — Modelos de dominio, parser `GUIA`/`FARDOS`, `TicketTemplateCloner`, opciones de visualización y `NativeTicketPdfExporter`.
- `src/FirebirdTickets.Data/` — `EndpointConfigStore` (DPAPI) y `FirebirdTicketRepository` (TCP/IP directo Firebird).
- `src/FirebirdTickets.Desktop/` — Interfaz WinForms High-DPI (`MainForm`, `ClientesCrudDialog`, `DryRunConfirmDialog`, `TicketPdfModalDialog`, `TicketDisplayOptionsPanel`, `ConfirmDeleteTicketDialog`, `EndpointsConfigDialog`, `QuickCatalogDialog`).
- `tests/FirebirdTickets.Tests/` — Pruebas unitarias, ciclo CRUD completo en Firebird aislado (`WMDBSPC` + `PWAREHOUSE`), prueba remota *Dry-Run (`ROLLBACK`)* y auditoría WinForms STA.
- `installer/FirebirdTickets.Installer/` — Empaquetador **WiX Toolset v5 (`5.0.2`, compresión `high`)**.

---

## Compilación y Empaquetado

```powershell
# Compilación Debug y Release + pruebas xUnit + Portable ZIP + MSI WiX v5
.\scripts\Build-Release.ps1
```
