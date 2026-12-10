# Auditoría Técnica Completa: Compatibilidad `Tickets Firebird Directo` / `Gestión de Scrap` con `WMGestion – WeightMaster` sobre `PLACILLA2`

## 1. Resumen Ejecutivo y Causa Raíz del Error `STRING`

Se ejecutó una auditoría integral de punta a punta sobre **Tickets Firebird Directo** (`GESTION_TICKETS_FIREBIRD`), **Gestión de Scrap** (`GESTION_SCRAP`), el software heredado **`WMGestion.exe` / `WeighMaster.exe`** (`D:\PESAJE RECUPERADO PLACILLA\Aplicacion\`) y la base de datos única de producción **`PLACILLA2`** (`192.168.2.56:C:\bdwm\placilla2\WMDBSPC.GDB`).

### Causa raíz exacta del `ERROR STRING` (`conversion error from string ""`)
Al extraer y ejecutar la consulta real de visualización de `WMGestion.exe` (`TdmQueries.QryPesajes`, cargada por `TfrmAdmPesajes`), se identificó que incluye una subconsulta correlacionada:

```sql
(SELECT DESCRIP FROM DBESTPESAJEMOP PM WHERE PM.ESTADO = PJ.ESTADOMOP) AS NMESTADOMOP
```

- En `PLACILLA2`, `DBESTPESAJEMOP.ESTADO` es **`SMALLINT`** (`1 = 'Dentro de Norma'`, `2 = 'Fuera de Norma'`) y `DBPESAJES.ESTADOMOP` es **`VARCHAR(1)`**.
- Los **2.772 registros históricos válidos** de `DBPESAJES` almacenan **`ESTADOMOP = '0'`** (cadena que Firebird convierte implícitamente a `SMALLINT 0` sin error).
- Tanto `FirebirdTicketRepository.Mutations.cs` (`Tickets Firebird Directo`) como `FirebirdSyncService.DualSync.cs` (`Gestión de Scrap`) insertaban **`ESTADOMOP = ''`** (cadena vacía) al crear tickets y tampoco la corregían al actualizarlos.
- Al abrir `WMGestion`, Firebird intentaba ejecutar `CAST('' AS SMALLINT)` sobre el nuevo registro y lanzaba **`conversion error from string ""`**, abortando la lectura completa de la grilla.

---

## 2. Arquitectura Relevada y Diagnóstico Inicial

| Componente | Detalle Verificado |
|---|---|
| Base única (`PLACILLA2`) | `192.168.2.56:C:\bdwm\placilla2\WMDBSPC.GDB` (Firebird `WI-V2.5.7.27050` x86 Windows, ODS `9.1`, Page Size `1024`, Dialect `1`, `force write`, `OIT=448560` vs `NextTx=519939`) |
| BDE / `WMGestion` | Alias `WMDBSPC` en `E:\pesajefinal.CFG` -> `INTRBASE`, `LANGDRIVER=DBWINUS0` (Windows-1252), `SERVER NAME=PC-CAPTURAPEXP:/BDWM/placilla2/WMDBSPC.GDB` |
| App Nueva (`Tickets Firebird Directo`) | .NET 10 (`net10.0-windows` WinForms + `FirebirdSql.Data.FirebirdClient`), código espejo en `GESTION_SCRAP\subprojects\GESTION_TICKETS_FIREBIRD` |
| App Secundaria (`Gestión de Scrap`) | .NET 10 WinForms + SQLite local + sincronización dual `FirebirdSyncService*.cs` hacia `WMDBSPC.GDB` y `PWAREHOUSE.FDB` |
| Procedimientos almacenados reales en `PLACILLA2` | `PA_INS_PESAJES`, `PA_INS_TRANSITO`, `PA_MOD_PESAJES`, `PA_DEL_PESAJES`, `PA_INS_CLIENTES` |
| Triggers en `PLACILLA2` | 0 triggers de usuario |

---

## 3. Matriz Comparativa Campo por Campo (Histórico vs Código Anterior vs Reparado)

| Campo (`DBPESAJES`) | Tipo Firebird Real | Histórico `PLACILLA2` (`2.772` válidas) | App Nueva (Antes) | Diferencia / Impacto | Solución Implementada |
|---|---|---|---|---|---|
| `ESTADOMOP` | `VARCHAR(1)` | `'0'` (`2.772/2.772`) | `''` (vacío) | **`conversion error from string ""` en `WMGestion.exe`** | `INSERT`: `'0'`; `UPDATE`: `COALESCE(NULLIF(TRIM(ESTADOMOP), ''), '0')` |
| `TRASPASO` | `VARCHAR(1)` | `<NULL>` (`2.774/2.774`) | `'0'` | Marca registro como estado artificial de traspaso | `NULL` en `INSERT` (`DBPESAJES` y `DBTRANSITO`), igual que `PA_INS_PESAJES` |
| `TARAREG` | `VARCHAR(1)` | `<NULL>` (`2.774/2.774`) | `'0'` | Bandera innecesaria en pesajes manuales | `NULL` en `INSERT` |
| `SAVEDTOSERVER` | `VARCHAR(1)` | `<NULL>` (`2.773/2.774`) | `'1'` | Bandera de replicación heredada innecesaria | `NULL` en `INSERT` (`DBPESAJES` y `DBTRANSITO`) |
| `FECHAMOD` / `HORAMOD` | `TIMESTAMP` / `VARCHAR(5)` | `NULL` / `NULL` en alta nueva (`2.702/2.774`) | `DateTime.Today` / `HH:mm` en `INSERT` | Marcaba todos los tickets nuevos como modificados el mismo día | `NULL` / `NULL` en `INSERT` (y completar tránsito); solo se graban en `UPDATE` o anulación |
| `USUAMOD` | `SMALLINT` | `0` en alta nueva | `fbUser` en `INSERT` | Atribuía modificación inexistente al crear | `0` en `INSERT`; `fbUser` solo al modificar o anular |
| `USUAING` (al completar tránsito) | `SMALLINT` | Usuario que pesó ingreso | Sobreescrito con usuario de salida | Pérdida de trazabilidad del operador de entrada | Leer `DBTRANSITO.USUAING` antes del `DELETE` y preservarlo en `DBPESAJES.USUAING` |
| `USUASAL` (al editar ticket) | `SMALLINT` | Usuario original de salida | Sobreescrito por modificador | Sobreescribía operador de salida al editar | `CASE WHEN COALESCE(USUASAL, 0) > 0 THEN USUASAL ELSE @usal END` |
| `NETOINF` | `INTEGER` | `0` (`2.772/2.772`) | `CantidadFardos` | Contaminaba peso neto informado con cantidad de fardos | En UI (`MainForm.cs`) y repositorio queda `0` salvo valor explícito; fardos quedan en `OBSERVA1` |
| `NETO` (al anular) | `INTEGER` | `0` (`FLPESAJE=1555`, `PA_DEL_PESAJES`) | Mantenía neto anterior | `QryPesajes`/informes sumaban kilos de tickets anulados | Al anular: `NETO = 0`; al reactivar: `ABS(BRUTO - TARA)` |
| Texto CP1252 (`OBSERVA1`, `DBCLIENTES`, etc.) | `VARCHAR(n)` charset `NONE` | Bytes ANSI Windows-1252 (`0xD1` = `Ñ`) | `Charset=NONE`, truncado UTF-8 + `AddWithValue` | Truncado impreciso en multi-byte UTF-8 y riesgo de mojibake | `Dialect=1` + `Charset=WIN1252` + `CodePagesEncodingProvider` + `TruncateByWin1252Bytes` |
| Parámetros SQL | Varios | Tipado exacto | `AddWithValue` sin tipo ni longitud | Conversión implícita/desbordes posibles | Helpers tipados `FbDbType.Integer`, `SmallInt`, `TimeStamp`, `VarChar(maxBytes)` + `CommandTimeout = 15s` |

---

## 4. Defectos Adicionales Detectados y Reparados en Código y UI

1. **Excepción GDI+ en WinForms (`MainForm.cs`, `ClientesCrudDialog.cs`, `DryRunConfirmDialog.cs`, `EndpointsConfigDialog.cs`)**:
   - Establecer `SplitContainer.SplitterDistance` dentro del evento `Load` (y en `EndpointsConfigDialog` con `Panel1MinSize + Panel2MinSize > Width`) producía `ExternalException: A generic error occurred in GDI+` antes del primer pintado visible.
   - Reparado extrayendo el helper compartido `AppTheme.AttachSafeSplitter(...)`, ejecutado recién en `Shown`/`SizeChanged` cuando `Visible && IsHandleCreated` y con validación estricta de límites.
2. **Concurrencia, Bloqueos y Tiempos de Espera (`MainForm.cs` y Repositorios)**:
   - Se incorporó guarda anti-reentrancia (`_isUiBusy`), bloqueo temporal del botón grabar (`_btnSaveTicket.Enabled`), `CancellationTokenSource` con límite de `25s` en operaciones UI y `CommandTimeout = 15s` en comandos Firebird, más eliminación de la llamada duplicada a `GetFolioSnapshotAsync` en carga inicial y `ConnectionLifeTime = 120` en pool.
3. **Consultas SQL con `TRIM(...)` que anulaban índices (`FirebirdTicketRepository.Queries.cs` y `Mutations.cs`)**:
   - Se verificó empíricamente en `PLACILLA2` que `TRIM_DIFF_* = 0` en todos los catálogos (`DBCLIENTES`, `DBPRODUCTOS`, `DBTRANSP`, `DBORIGEN`, `DBDESTINOS`), eliminando `TRIM(...)` sobre columnas indexadas para permitir uso directo de índices por parte del optimizador Firebird.
   - En `DBTRANSITO` (`SearchWmdbspcTicketsTxAsync` y `GetWmdbspcTransitoByFolioTxAsync`) se reemplazó literal `NULL` por `CAST(NULL AS TIMESTAMP)` en columna `FECHAMOD`.
4. **Espejo y Código Relacionado**:
   - Sincronizados 20 archivos `.cs` desde `GESTION_TICKETS_FIREBIRD\src` hacia `GESTION_SCRAP\subprojects\GESTION_TICKETS_FIREBIRD\src` (0 diferencias SHA256).
   - Reparados `FirebirdSyncService.cs` y `FirebirdSyncService.DualSync.cs` en `GESTION_SCRAP` con idéntico estándar (`Dialect=1`, `Charset=WIN1252`, `ESTADOMOP='0'`, `TRASPASO/TARAREG/SAVEDTOSERVER/FECHAMOD = NULL`, `NETO=0` al anular, parámetros tipados).

---

## 5. Auditoría de Rendimiento e Índices en `PLACILLA2` (Antes vs Después)

### Mediciones Reales en Réplica Controlada (`placilla2_local.fdb`, Firebird 2.5.9, N=40 iteraciones + warmup)

| Operación / Consulta | Plan Antes (`PLACILLA2` sin índices extra + `TRIM`) | Tiempo Antes | Tiempo Código Reparado (sin índices extra) | Plan Después (con 9 índices en [`optimize_placilla2_indexes.sql`](./optimize_placilla2_indexes.sql)) | Tiempo Final | Mejora Total |
|---|---|---:|---:|---|---:|---:|
| `SearchTicketsAsync` (Top 150 + 8 joins) | `8 NATURAL` + `SORT` | `66,00 ms` | `18,02 ms` (`-72,7%`) | `P ORDER IDX_DBPESAJES_FL_DESC` + 7 `INDEX` (0 `NATURAL`, 0 `SORT`) | **`9,28 ms`** | **`7,1x` (-85,9%)** |
| `WMGestion QryPesajes` (Top 250 + `DBESTPESAJEMOP`) | `PM NATURAL` + `SORT(PJ NATURAL)` | `27,30 ms` | — | `PM INDEX(IDX_DBESTPESAJEMOP_EST)` + `PJ ORDER IDX_DBPESAJES_FL_DESC` | **`1,63 ms`** | **`16,7x` (-94,0%)** |
| `GetDailyKpiSummaryAsync` (`FECHAING`) | `SORT(DBPESAJES NATURAL)` | `3,92 ms` | `3,92 ms` | `SORT(DBPESAJES INDEX(IDX_DBPESAJES_FECHAING))` | **`2,43 ms`** | **`-38,0%`** (escala O(log N)) |
| `GetTicketByFolioAsync` (Folio exacto) | `INDEX (DBPESAJES_FLPESAJE)` | — | `2,50 ms` | `INDEX (DBPESAJES_FLPESAJE)` | **`2,57 ms`** | Equivalente |
| Inserción continua (20 tickets + `COMMIT` + contador) | — | — | — | Con índices + `Pooling` | **`208,43 ms`** (`10,42 ms/ticket`) | — |

### Hallazgos adicionales en producción `192.168.2.56` (solo lectura / sin modificar esquema productivo)
- El archivo productivo conserva **ODS `9.1`** y **Page Size `1024`** con una brecha de transacciones antiguas de **`71.379` transacciones** (`OIT=448560`, `NextTx=519939`) y tabla de monitoreo moderna inexistente en ODS 9.1.
- La aplicación directa de los índices vía DDL (`optimize_placilla2_indexes.sql`) y la reconstrucción offline `gbak -b` / `gbak -c -page_size 8192` quedaron validadas sobre réplica local con `gfix -v -full` (`exit=0`) y script de reversión (`rollback_placilla2_indexes.sql`), dejando la estructura histórica de producción intacta hasta ventana planificada sin pesaje.

---

## 6. Resultados de Validación y Estado de Impedimentos

- **Compilación Release limpia**: `FirebirdTicketsDirecto.sln` y `GestionScrap.sln` -> `0 Errores`, `0 Advertencias`.
- **Pruebas automatizadas `FirebirdTicketsDirecto.sln`**: **`12/12 Correctas`** (`0` fallos, `0` omitidas), incluyendo pruebas unitarias, PDF, CRUD completo `WMDBSPC` y `PWAREHOUSE`, lectura + dry-run rollback sobre servidor remoto `192.168.2.56`, paridad exacta con `WMGestion QryPesajes` y ciclo STA real de `MainForm` sin error GDI+.
- **Pruebas automatizadas `GestionScrap.sln`**: **`46/46 Correctas`** (`0` fallos, `0` omitidas), incluyendo la nueva prueba `FirebirdSyncService_DualSyncWmdbspc_CompatibleWithPlacilla2AndWmGestion`, conciliación e importación sobre `PLACILLA2` y pruebas UI WinForms.
- **Validación E2E sobre réplica `placilla2_local.fdb`**: Creaciones (Folio `2779` directo con caracteres CP1252, Folio `2780` tránsito->pesaje con `Tara > Bruto` y preservación de `USUAING`, Folio `2781` anulado con `NETO=0`) comparadas campo por campo contra históricos `1555` y `2777` con **100% paridad** y `0` errores en las `2.777` filas leídas por las consultas de `WMGestion.exe`.
- **Prueba visual manual en `WMGestion.exe` (Etapa 7 Prueba C)**: `WMGestion.exe` en este equipo está enlazado vía BDE (`E:\pesajefinal.CFG`) directamente contra la base productiva `192.168.2.56:C:\bdwm\placilla2\WMDBSPC.GDB`. Para no crear tickets ficticios ni usar folios productivos sin autorización en `PLACILLA2`, la apertura interactiva en la interfaz gráfica de `WMGestion.exe` con un folio nuevo queda lista para validación inmediata por el operador en el siguiente pesaje real usando el binario actualizado (sin simular resultados ni alterar históricos).
