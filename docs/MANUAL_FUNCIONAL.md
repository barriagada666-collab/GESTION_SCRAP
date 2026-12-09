# Manual Funcional · Gestión de Scrap v6.8.0

## 1. Inicio de Sesión y Navegación (`Ctrl+1` .. `Ctrl+8`)

Al abrir **Gestión de Scrap v6.8.0**, el sistema ejecuta automáticamente las migraciones versionadas SQLite WAL (`v7`), verifica integridad (`PRAGMA quick_check` y `PRAGMA foreign_key_check`), presenta `SplashForm` y solicita autenticación en `LoginForm`. Tras **5 intentos fallidos consecutivos**, la cuenta se bloquea por **5 minutos** y todo intento fallido o usuario inactivo queda registrado en `audit_log`.

### Atajos de Teclado y Menú Reorganizado (`3` Secciones)
- **Barra Global Superior (`MainForm`)**: Buscador rápido **`Folio:` (`Ctrl+B`)** + botón **`Ticket PDF` (`Ctrl+T`)** disponible desde cualquier pantalla para consultar y abrir inmediatamente el comprobante PDF de pesaje.
- **`ANALÍTICA E INFORMES`**
  - `Ctrl+1` (`Ctrl+NumPad1`): **Resumen y Avance** (Pestaña principal **`Avance Recepción Scrap`** con selector integrado de Planta, exportación Excel de 4 hojas sin columna `Avance Día (Kg)`, **5 tarjetas KPI enfocadas** + **franja operativa del día `Hoy` con `N° Tickets Hoy · Recepción`, `N° Hoy · Mov. Interno` y `N° Hoy · Despacho`**, gráficos ejecutivos, YoY/MoM y segmentación de `11` dimensiones)
  - `Ctrl+2` (`Ctrl+NumPad2`): **Informes Pesajes** (Centro de Informes Empresariales con barra de **5 KPIs enfocados** + **franja de movimientos `Hoy`**, 9 segmentadores multi-selección, los 9 tipos de pesaje y exportación Excel nítida sin truncamientos)
  - `Ctrl+3` (`Ctrl+NumPad3`): **Análisis Proveedores** (Ranking Pareto ABC exacto, mix de materiales, flota y entregas)
  - `Ctrl+4` (`Ctrl+NumPad4`): **Grupos de Material** (Árbol CRUD jerárquico Padre / Subgrupo / Producto Hijo con protección anti-ciclos)
- **`OPERACIÓN Y MAESTROS`**
  - `Ctrl+5` (`Ctrl+NumPad5`): **Pesajes y ERP** (Pesajes 1/2 mediciones atómicos, Órdenes ERP, Libro Mayor de Inventario, Tipos de Pesaje)
  - `Ctrl+6` (`Ctrl+NumPad6`): **CRM y Maestros** (Clientes/Proveedores unificados por RUT + Ficha 360° de carga diferida, Materiales y Vehículos/Patentes)
  - `Ctrl+7` (`Ctrl+NumPad7`): **Importador BD** (Firebird TCP `WMDBSPC.GDB` / `PWAREHOUSE.FDB` y Access `.mdb`/`.accdb`)
- **`ADMINISTRACIÓN`**
  - `Ctrl+8` (`Ctrl+NumPad8`): **Seguridad y Perfiles** (Usuarios, Perfiles RBAC con `13` permisos, Auditoría en hora local y Respaldo SQLite)
- `Ctrl+F` / `Ctrl+B` / `Ctrl+T` / `F5`: Enfocar búsqueda de la vista activa / enfocar buscador global por Folio / abrir previsualizador Ticket PDF / recargar pestaña activa (el cambio normal entre vistas es instantáneo mediante caché invalidada selectivamente vía `MarkDirty()`).
- **Botón `Ticket PDF` y Clic derecho (`ContextMenuStrip`)**: Disponibles en los **8 módulos** y sus grillas/árboles (más **`Ver Ticket PDF`** en `PesajeEditorDialog` y doble clic sobre pesajes) para abrir directamente el ticket seleccionado o buscar cualquier Folio dentro de `TicketPesajePreviewDialog` (RUT institucional `91.438.000-6`, Fardos y Guía lado a lado, columna vertical Bruto/Tara/Neto con Neto ampliado, barra universal de checkboxes `Datos en Ticket` persistente, zoom, filtro por planta, selector de coincidencias múltiples, `Guardar PDF...`, impresión nativa Windows y `Abrir PDF`). La planta predeterminada de operación Firebird inicia configurada en **`Santiago (placilla2)`**.

---

## 2. Módulos Empresariales v6.0.0

### 2.1 Centro de Informes Empresariales (`Ctrl+2`)
- **Rango por defecto mensual local:** Inicializa automáticamente desde el **1er día del mes actual** hasta la **fecha actual del equipo** (`Mes Actual` / `Histórico`).
- **Búsqueda combinada:** Planta, Folio (exacto o parcial conservando formato original), Patente, RUT, Operador/Báscula, `Ocultar anulados` y `Excluir 0 Kg` (`Enter` ejecuta búsqueda inmediata).
- **9 Segmentadores Multi-Selección:** `Proveedores`, `Clientes`, `Materiales`, `Grupos`, `Patentes`, `Tipos Pesaje`, `Años`, `Meses` y `Estados`. Cada botón abre un panel con búsqueda interna, checkboxes, `Todos`, `Ninguno`, contador de activos y aplicación **OR** dentro de la categoría + **AND** entre categorías distintas.
- **6 Informes 100 % Consistentes + Detalle:** `Por Patente`, `Por Material`, `Por Proveedor`, `Por Cliente`, `Por RUT (CRM)` (mostrando el rol comercial exacto), `Por Tipo de Pesaje` y `Detalle de Pesajes`. Todas las cifras coinciden exactamente con los KPIs y la exportación Excel multi-hoja.

### 2.2 Pesajes Industriales Sincronizados (SQLite + Firebird), ERP e Inventario (`Ctrl+5`)
- **Pesajes Industriales (1 y 2 Mediciones) con Previsualización y Prueba Previa:**
  - **Previsualizar y Probar antes de Crear (`PesajePreCreatePreviewDialog`):** Tanto en **`Nuevo Pesaje`** (1 paso), **`1ª Medición`** como al **`Completar 2ª`**, al pulsar **Previsualizar y Probar** se muestra la **vista previa 1:1 del Ticket de Pesaje** con el **Folio sincronizado exacto (`max(SQLite, Firebird)`)**, su incremento proyectado (**Post `#Folio + 1`** en ambas bases) y una **prueba automática *Dry-Run* (`ROLLBACK`)** sobre SQLite WAL y Firebird (`WMDBSPC.GDB` o `PWAREHOUSE.FDB`). Solo al confirmar tras pasar la prueba se graba en ambas bases aumentando ambos contadores (`DBFOLIOS.FLPESAJE` / `PARAMETROS.IDPSJ` y SQLite `pesajes`).
  - **Nuevo Pesaje (1 paso):** Selecciona planta, tipo, vehículo activo, material activo, entidad CRM y operación ERP opcional. Calcula automáticamente `Neto = Bruto - Tara` y valida unidad (`KG`/`TON`) y tolerancia de peso esperado.
  - **Flujo 2 Mediciones (`1ª Medición` -> `Completar 2ª`):** Registra la primera medición preservando su fecha/hora y valor en estado `Pendiente 2ª Medición` (`Neto = 0`, sin mover inventario; sincroniza en `DBTRANSITO` en Firebird WMDBSPC y reserva folio). Al registrar la segunda medición, exige valores distintos (`1ª != 2ª`), calcula `Bruto = max`, `Tara = min`, `Neto = Bruto - Tara`, mueve el ticket a `DBPESAJES` en Firebird y contabiliza atómicamente el inventario en SQLite.
  - **Autorización, Corrección y Anulación Atómica:** Exigen permiso `AutorizarAnularPesajesInventario` y motivo obligatorio. Ningún pesaje confirmado se borra físicamente: queda registrado en `pesajes_historial` y las correcciones o anulaciones (incluso al cambiar hacia un tipo neutro) revierten y actualizan el inventario en la misma transacción.
- **Órdenes y Operaciones ERP:** Administra `OrdenCompra`, `OrdenVenta`, `RecepcionMaterial`, `EntregaDespacho` y `TrasladoInterno`, visualizando en tiempo real su trazabilidad completa (`Pesajes vinculados`, `Movimientos de inventario` y `Documentos asociados`) y exigiendo autorización RBAC al pasar a estado `Anulada`.
- **Inventario y Movimientos (Libro Mayor):** Muestra existencias calculadas exclusivamente desde movimientos confirmados (`Entradas - Salidas + Ajustes == Stock Actual`) y permite emitir **Ajustes Autorizados** auditados (`+` / `-`).
- **Tipos de Pesaje Configurables:** CRUD y activación/desactivación de tipos de pesaje con definición de 1 o 2 mediciones e impacto en inventario (`+`, `-` o neutro).

### 2.3 CRM y Maestros (`Ctrl+6`)
- **CRM Clientes y Proveedores (RUT Único + Sync Firebird):** Un único registro por RUT validado con Módulo 11 (`Cliente`, `Proveedor` o `Cliente y Proveedor`), contacto, dirección, giro, **`Fax`**, **`Casilla`**, condiciones comerciales, **opción directa de sincronización hacia `DBCLIENTES` / `CLI_PROV` en Firebird**, alta rápida inline desde **`Nuevo`** en `PesajeEditorDialog`, documentos asociados y **Ficha 360°** inferior de carga diferida. Entidades con historial están protegidas contra eliminación física (se desactivan para conservar trazabilidad).
- **Catálogo de Materiales:** Filtros combinados (texto, grupo, unidad, estado y RUT proveedor), configuración de tolerancia `%` por material e historial de stock y pesajes.
- **Vehículos y Patentes (Flota):** Normalización automática evitando duplicados (`AB-CD-12` == `abcd12`), búsqueda exacta/parcial e historial completo de pesajes por patente.

### 2.4 Avance / Informe de Recepción de Scrap (`Ctrl+1` · Pestaña Principal) y Exportaciones Homogeneizadas
- **Avance / Informe de Recepción de Scrap (`Avance Recepción Scrap`):** Ocupa el primer plano del módulo **Resumen y Avance** (`Ctrl+1`) con tarjeta KPI dorada superior **`AVANCE SCRAP (TIPO 1)`**, botones rápidos **`Mes Anterior`** (cierre mensual completo, ej. `01/11` al `30/11`) y **`Corte a Ayer`**, **5 bloques de proveedores** (`Agrícola`, `Pesqueras y Otros`, `Mix`, `Alta`, `Menores`), **6 categorías de material** (`SUPER BASULIP`, `RECAM`, `MIX POST INDUSTRIA`, `MIX ENV. CORDILLERA`, `STRETCH`, `ALTA`), detalle **`BOD. VICKY`** (`Recepción Tipo 1` ordenado por código) y **`PROCESADORA GIAIER SPA`** (`Tipos 1 + 2 + 3`). Exporta en 1 clic vía **`Exportar Avance Scrap (.xlsx)`** el libro Excel de **4 hojas con fórmulas reales cruzadas**, DataBars, logo Cambiaso y gráfico de compras (`INFORME_RECEPCION_SCRAP_{MES}_{AÑO}.xlsx` o `AVANCE_RECEPCION_SCRAP_{dd-MM-yyyy}.xlsx`).
- **Estándar Único en Todas las Exportaciones Excel:** Tanto los reportes de **Resumen**, **Proveedores**, **Grupos**, **Importaciones**, **Auditoría** y **Informes Personalizados / Grillas** incluyen logotipo corporativo Cambiaso, totales dinámicos con fórmulas `=SUM(...)` / `=COUNTA(...)`, filas de cabecera inmovilizadas (`FreezeRows`), ajuste horizontal de impresión y `DataBar`.
- **Importador BD (`Ctrl+7`):** Tanto en **Importar Firebird (`WMDBSPC.GDB`/`PWAREHOUSE.FDB`)** como en **Importar Access (`.mdb`/`.accdb`)** incluye **`Ver Diferencias`** (`NUEVO`, `DIFERENCIA` con detalle campo-a-campo, `IGUAL` y conteo `Solo en SQLite`), **`Importar Incremental`** (con opción de actualizar registros modificados protegida para tickets ERP), **`Limpiar e Importar`** desde cero (`Solo planta`, `Todos los pesajes` o `Base operacional completa`, conservando usuarios/perfiles/árbol tras validar primero el origen y confirmar con `ELIMINAR`), filtro **`Solo nuevos y diferencias`** y acceso directo **`Limpiar SQLite...`** en la pestaña **Control e Historial**.
- **Análisis Proveedores (`Ctrl+3`)**, **Grupos de Material (`Ctrl+4`)** y **Seguridad y Perfiles (`Ctrl+8`, apertura directa en Auditoría para rol Auditor)** completan la suite manteniendo el 100 % de sus capacidades con navegación acelerada por caché.
