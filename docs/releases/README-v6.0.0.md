# Gestión de Scrap v6.0.0 — Auditoría Integral, Velocidad UI, SQLite v4 y Empaquetado Zero Dependencias Optimizado

**Fecha de publicación:** 02-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v4` · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · `0` vulnerabilidades NuGet · **`40/40` pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (`FileVersion = 6.0.0.0`, arranque real de app instalada/portable y desinstalación limpia)

---

## Novedades Principales de `v6.0.0`

1. **Auditoría Completa de Reglas de Negocio, Fórmulas, Consultas y Seguridad:**
   - **Pesajes y Tolerancias (`WeighingRules`):** Rechazo de mediciones idénticas en flujo de 2 pasos, cálculo de desviaciones sin redondeo prematuro y validación finita.
   - **Atomicidad Pesaje + Inventario (`SavePesajeWithInventoryAtomicAsync`):** Todas las confirmaciones, ediciones, correcciones y anulaciones actualizan pesaje, historial inmutable y libro mayor de inventario en una misma transacción SQLite (incluyendo reverso automático si un tipo editado deja de mover inventario).
   - **Consultas Dirigidas:** Sustitución de lecturas completas de `pesajes` por consultas indexadas por operación, material, patente y RUT.
   - **Analítica, Rut y Patentes:** Alineación exacta de año bisiesto en comparativos YoY, `11` dimensiones de segmentación, MoM/YoY con contexto completo en rangos de un solo mes, árbol de materiales `O(N)` memoizado anti-ciclos, validación estricta de dígito verificador en `RutChileno.Matches`, y normalización limpia en `PatenteChilena`.
2. **Esquema SQLite WAL `v4` y Sincronización Firebird / Access Optimizada:**
   - Migración idempotente **`v4`** con **`10` nuevos índices de cobertura**, `SqliteCacheMode.Private`, `synchronous = NORMAL`, `temp_store = MEMORY`, `cache_size = -16000`, comandos preparados en upserts masivos y caché de esquema en migraciones.
   - Preservación de letra de unidad remota y filtros de fecha en un solo extremo en **Firebird (`WMDBSPC.GDB`)**, junto con colección `PRODUCTO` y lectura paralela con timeout en **Access (`.mdb`/`.accdb`)**.
3. **Menú Reorganizado, Navegación Instantánea y Pulido UI/UX:**
   - Barra lateral ordenada por flujo operativo en **3 secciones**:
     - **`ANALÍTICA E INFORMES`**: `Ctrl+1` Resumen y Avance · `Ctrl+2` Informes Pesajes · `Ctrl+3` Análisis Proveedores · `Ctrl+4` Grupos de Material
     - **`OPERACIÓN Y MAESTROS`**: `Ctrl+5` Pesajes y ERP · `Ctrl+6` CRM y Maestros · `Ctrl+7` Importador BD
     - **`ADMINISTRACIÓN`**: `Ctrl+8` Seguridad y Perfiles
   - Soporte **`Ctrl+NumPad1..8`**, **`Ctrl+F`** para búsqueda rápida, cambio instantáneo entre módulos cacheados mediante `MarkDirty()` + `DataChanged`, carga diferida en ERP/CRM, split responsivo en `720p`, reparación de asociación de planta en `EntidadComercialDialog`, iconografía renovada y diálogos uniformes con `Enter` aceptado.
4. **Empaquetado Zero Dependencias y Compresión Máxima (`WiX Toolset v5.0.2` + `.NET 10`):**
   - Incorporación de switches de recorte seguro en `.NET 10` (`DebuggerSupport=false`, `EventSourceSupport=false`, `UseSystemResourceKeys=true`, `EnableUnsafeUTF7Encoding=false`, `HttpActivityPropagationSupport=false`, `MetadataUpdaterSupport=false`, `MetricsSupport=false`, `SatelliteResourceLanguages=es`).
   - Compilación nativa con **WiX Toolset `5.0.2`** (`MS-RL` sin cargo comercial; WiX `7.0.1` bloquea por `WIX7015`/`OSMFEULA.txt`) y compresión sólida **`LZX High`**, logrando **`39,82 MiB` en MSI** y **`46,88 MiB` en Portable ZIP** con cero dependencias previas.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.0.0_x64_SelfContained.msi` | `41.750.528` bytes (`39,82 MiB`) | `2553709CA4A964F6B8F442781F72A7B3ACAA5671049C3DEE7C6F45DDED4D5B8D` |
| `GestionScrap_Portable_v6.0.0_win-x64.zip` | `49.161.435` bytes (`46,88 MiB`) | `C5CDF8F2F271F9535593B3AC2578DAF790F6B01ADC96C12696523CA30D67BBFA` |
| `checksums_sha256.txt` | `223` bytes | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v6.0.0.md` | — | Notas de versión oficiales |

### Verificación en PowerShell

```powershell
Get-FileHash .\GestionScrap_Setup_v6.0.0_x64_SelfContained.msi -Algorithm SHA256
Get-FileHash .\GestionScrap_Portable_v6.0.0_win-x64.zip -Algorithm SHA256
```

### Instalación y Desinstalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.0.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.0.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia (conserva datos locales en %LocalAppData%\GestionScrap\)
msiexec /x GestionScrap_Setup_v6.0.0_x64_SelfContained.msi /qn /norestart
```

> **Continuidad de datos:** La actualización preserva intacta la base de datos SQLite y la configuración cifrada DPAPI en `%LocalAppData%\GestionScrap\`.
