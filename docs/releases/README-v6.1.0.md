# Gestión de Scrap v6.1.0 — Importador con Comparador de Diferencias vs SQLite, Incremental y Limpieza desde Cero (Firebird y Access)

**Fecha de publicación:** 02-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v4` · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`41/41` pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (`FileVersion = 6.1.0.0`, arranque real de app instalada/portable y desinstalación limpia)

---

## Novedades de `v6.1.0`

1. **Detección Previa de Diferencias vs SQLite (`Ver Diferencias`) en Firebird y Access (`.mdb`/`.accdb`):**
   - Compara registros del origen externo contra SQLite **sin escribir cambios**, clasificando cada fila como **`NUEVO`**, **`DIFERENCIA`** (con detalle campo-a-campo en bruto, tara, neto, producto, patente, RUT, entidad, fecha/hora y guía) o **`IGUAL`**.
   - Informa cuántos registros existen **`Solo en SQLite`** (huérfanos dentro de la planta o rango consultado) más altas/modificaciones detectadas en clientes y productos, con filtro directo **`Solo nuevos y diferencias`** y exportación a Excel.
2. **Importación Incremental con Actualización Opcional (`Importar Incremental`):**
   - Agrega únicamente registros nuevos por defecto (`Omitiendo duplicados`) o, al marcar **`Actualizar diferencias (Incremental)`**, actualiza filas confirmadas con cambios **protegiendo siempre** pesajes vinculados a movimientos de inventario ERP activos o ajustes manuales autorizados.
3. **Limpiar SQLite e Importar desde Cero (`Limpiar e Importar`):**
   - Disponible con paridad total en **Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`)**, **Access (`.mdb`/`.accdb`)** y botón directo **`Limpiar SQLite...`** en la pestaña **Control e Historial (`Ctrl+7`)**.
   - Permite elegir el alcance exacto en `LimpiarTablasDialog`:
     - **`Solo pesajes de la planta seleccionada`** *(en Firebird, preserva otras plantas, CRM, productos, flota, árbol y usuarios)*.
     - **`Todos los pesajes de SQLite`** *(conserva maestros CRM/productos/flota/árbol/usuarios)*.
     - **`Base operacional completa desde cero`** *(reinicia pesajes, clientes, productos, flota, órdenes ERP, movimientos de inventario, documentos e historial de importación; conserva cuentas `usuarios`, `role_profiles`, `tipos_pesaje_config`, `material_group_nodes` y `audit_log`)*.
   - **Seguridad garantizada:** Exige permiso RBAC **`MantenimientoBaseDatos`** + confirmación **`ELIMINAR`**, y **extrae y valida primero el origen** antes de ejecutar cualquier borrado en SQLite, evitando pérdida de datos si falla la red Firebird o la lectura `.mdb`.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.1.0_x64_SelfContained.msi` | `41.758.720` bytes (`39,82 MiB`) | `BD8F1CE9719106012ACF1B055FE0E746D429EB6DB0A9D806FF778E6A3DDE33EB` |
| `GestionScrap_Portable_v6.1.0_win-x64.zip` | `49.190.144` bytes (`46,91 MiB`) | `3B84ED735DAD98CA83898E2568D8BE7231CEE64FB5EDCCAE790BF445079D5974` |
| `checksums_sha256.txt` | `223` bytes | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v6.1.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.1.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.1.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.1.0_x64_SelfContained.msi /qn /norestart
```
