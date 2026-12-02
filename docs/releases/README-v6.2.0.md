# Gestión de Scrap v6.2.0 — Selector de Planta en Avance, KPIs Enfocados, Corrección de Exportados Excel y Sincronización Continua de Flota

**Fecha de publicación:** 02-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v5` · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`41/41` pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (`FileVersion = 6.2.0.0`, arranque real de app instalada/portable y desinstalación limpia)

---

## Novedades de `v6.2.0`

1. **Selector de Planta Integrado en Avance de Recepción de Scrap (`Ctrl+1`):**
   - Permite elegir directamente la planta (**`Todas las Plantas`**, **`Santiago (Placilla 2)`**, **`Placilla`** o **`Talcahuano`**) dentro de la pestaña **Avance Recepción Scrap**, sincronizado bidireccionalmente con la barra superior, recargando métricas y manteniendo la resolución global de ciudades CRM aunque la ficha esté registrada en otra planta.
2. **Eliminación de `Avance Día (Kg)` en Exportado Excel Avance:**
   - Retirada la columna `Avance Día (Kg)` de **`ANALISIS DE PROVEEDORES`** (`A..G` + panel lateral `I..M`), manteniendo intactas y recalculadas todas las fórmulas cruzadas en **`RESUMEN DE COMPRAS`** y **`PROCESADORA GIAIER SPA`**.
3. **KPIs Ejecutivos Enfocados en Selección, Mismo Mes Año Ant. y Líderes (`Ctrl+1` y `Ctrl+2` + Excel):**
   - Ambos módulos muestran **5 tarjetas KPI claras** y hojas de resumen enfocados en:
     1. **Kg Peso Neto** de la selección actual.
     2. **Mismo Mes / Período Año Pasado** y **Variación %** bajo los mismos filtros.
     3. **Proveedor con más Kilos** en esas fechas (`Kg` y `%` de participación).
     4. **Material con más Kilos** en esas fechas (`Kg` y `%` de participación).
     5. **Comparativo Año acumulado** (`01/01..Hasta` vs mismo tramo del año pasado).
4. **Corrección Integral de Exportaciones Excel ClosedXML:**
   - Corregido el autoajuste de columnas mediante `AutoFitWorksheetColumns` (reemplazando la sobrecarga ambigua `AdjustToContents(int, int)`), eliminando por completo celdas `#####`, `##`, encabezados cortados (`Tipo Vehículo`, `Pesajes`, `Bruto Kg`, `Unidad`, `% Part.`), avisos de números guardados como texto en KPIs y traslapes del logotipo Cambiaso sobre títulos de banner.
5. **Migración SQLite `v5` y Sincronización Continua de Flota:**
   - Repone e inserta automáticamente vehículos válidos (`vehiculos`) desde importaciones Firebird/Access e historial tras operaciones de limpieza desde cero.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.2.0_x64_SelfContained.msi` | `41.787.392` bytes (`39,85 MiB`) | `58EFAE733EE7D6966C230CEA77B58486FAA45431328C1EEC366193736CD70850` |
| `GestionScrap_Portable_v6.2.0_win-x64.zip` | `49.198.905` bytes (`46,92 MiB`) | `E7EA0853BEACCE0E335E9C0600F124EF4A9104CEE1A6172DC61BC3F25A1C435E` |
| `checksums_sha256.txt` | — | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v6.2.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.2.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.2.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.2.0_x64_SelfContained.msi /qn /norestart
```
