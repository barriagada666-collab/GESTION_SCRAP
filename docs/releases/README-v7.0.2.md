# Notas de Versión · Gestión de Scrap `v7.0.2` & Tickets Firebird Directo `v2.0.1`

**Fecha de lanzamiento:** `24-12-2026`  
**Empaquetador:** `WiX Toolset v7.0.1` (`AcceptEula=wix7`, `LZX High` + compilación `.NET 11 x64` `C# 15` Zero Dependencias)

## Novedades de `v7.0.2` (Principal) y Paridad `v2.0.1` (Subproyecto Firebird)

- **Priorización Integral del Módulo de Informes y Reorganización de Menús ([MainForm.cs](../../src/GestionScrap.Desktop/Forms/MainForm.cs), [InformeResumenControl.cs](../../src/GestionScrap.Desktop/Controls/InformeResumenControl.cs)):**
  - Sidebar reorganizado jerárquicamente con **`INFORMES Y ESTADÍSTICAS (PRIORITARIO)`** en primera línea, seguido por **`RECEPCIÓN, TICKETS Y ERP`**, **`MAESTROS Y SINCRONIZACIÓN`** y **`ADMINISTRACIÓN Y SISTEMA`**, conservando el 100 % de atajos (`Ctrl+1..8`, `Ctrl+B`, `Ctrl+T`, `Ctrl+F`, `F5`) y permisos RBAC.
  - Botón global **`Avance Scrap`** en cabecera superior + franja **`Acceso Directo Informes`** dentro de `Resumen y Avance`.
- **Informe Oficial `AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA` Auditado y Corregido ([BusinessRules.cs](../../src/GestionScrap.Application/Services/BusinessRules.cs), [ClosedXmlExcelExportService.cs](../../src/GestionScrap.Infrastructure/Export/ClosedXmlExcelExportService.cs), [PdfAvanceExportService.cs](../../src/GestionScrap.Infrastructure/Export/PdfAvanceExportService.cs)):**
  - Regla determinista de corte calendario **`Hoy - 1 Día`** (`ResolveDefaultAvanceCutDate` / `ResolveDefaultAvanceRange` respetando cambios de mes, bisiestos y año) y nombre obligatorio sin sufijos (`AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA.xlsx` / `.pdf`).
  - Corregido `Año Ant.` interanual (mismo mes del año anterior, ej. `dic-25` = `655.070 Kg`) y restaurados los valores reales de `Mes Anterior (nov-26)` (`735.440 Kg`) en `RESUMEN DE COMPRAS` eliminando columnas vacías (`Var. %`, `CONCILIACIÓN CRUZADA` y celda huérfana `L23`), con ajuste previo de ancho del logo Cambiaso en `ANALISIS DE PROVEEDORES!J1:J2`.
  - Nuevo generador vectorial multipágina nativo **`PdfAvanceExportService`** (compartiendo primitivas cero dependencias en [NativeVectorPdfSupport.cs](../../src/GestionScrap.Infrastructure/Export/NativeVectorPdfSupport.cs)) para distribuir `AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA.pdf`.
  - Nuevo diagnóstico auditable **`AuditPesajesIntegrity`** + diálogo **`Auditoría Datos`** ([UiHelpers.cs](../../src/GestionScrap.Desktop/Controls/UiHelpers.cs)) para inspeccionar registros post-corte excluidos, diferencias históricas `PesoNeto != |Bruto - Tara|`, en tránsito, anulados y duplicados sin modificar la base histórica.
- **Validación Integral `.NET 11.0.1` (`0` Errores · `0` Advertencias · `0` Vulnerabilidades NuGet):**
  - **`49/49`** pruebas `xUnit` en `Gestión de Scrap v7.0.2` (Debug y Release) + **`12/12`** pruebas `xUnit` en `FirebirdTicketsDirecto v2.0.1` (Debug y Release).
  - Validación real de impresión Excel COM (4 hojas en 4 páginas exactas sin desbordes ni errores de fórmula) y prueba silenciosa MSI (`msiexec /i ... /qn` -> `GestionScrap.exe 7.0.2.0` -> `msiexec /x ... /qn`).
- **Artefactos WiX Toolset v7.0.1 + Portable Single-File (`SmallestSize`):**
  - `GestionScrap_Setup_v7.0.2_x64_SelfContained.msi`: `44.101.632` bytes (`42,06 MiB`) · SHA256 `50316937764AC8572E8BB9A7902A213C15CC9F9A4875D5EA4BF1A7E3DCD5DC12`
  - `GestionScrap_Portable_v7.0.2_win-x64.zip`: `51.882.456` bytes (`49,48 MiB`) · SHA256 `AEBB63A5B2D87A375AA4B6C5E0EDC47530340D34A7775C382CB9F05E1A302BC4`

```cmd
:: Instalación silenciosa Gestión de Scrap v7.0.2
msiexec /i GestionScrap_Setup_v7.0.2_x64_SelfContained.msi /qn /norestart

:: Desinstalación silenciosa Gestión de Scrap v7.0.2
msiexec /x GestionScrap_Setup_v7.0.2_x64_SelfContained.msi /qn /norestart
```
