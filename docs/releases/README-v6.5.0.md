# Gestión de Scrap v6.5.0 — Ticket Corporativo RUT 91.438.000-6, Checkboxes Universales, Pesos en Columna y Placilla 2 Predeterminada

**Fecha de publicación:** 09-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v6` + Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`45/45` pruebas `xUnit` exitosas** (y **`10/10`** en app paralela `FirebirdTicketsDirecto v1.1.0`) · QA silencioso `msiexec /i ... /qn` (`FileVersion = 6.5.0.0`, arranque real de app instalada/portable y desinstalación limpia)

---

## Novedades de `v6.5.0`

1. **RUT Corporativo Fijo `91.438.000-6` Universal ([`AppMetadata`](../../src/GestionScrap.Domain/AppMetadata.cs), [`ScrapApplicationService`](../../src/GestionScrap.Application/Services/ScrapApplicationService.cs), [`PdfTicketExportService`](../../src/GestionScrap.Infrastructure/Export/PdfTicketExportService.cs), [`TicketPesajeVisualRenderer`](../../src/GestionScrap.Desktop/Theme/TicketPesajeVisualRenderer.cs)):**
   - Todos los encabezados de Tickets PDF y vistas previas muestran siempre **Cambiaso Hnos. S.A.C. · `RUT: 91.438.000-6`**, corrigiendo registros que venían desde Firebird con `RUT: 1`.
2. **Eliminación de Transportista + Fardos y Guía Lado a Lado + Columna Vertical de Pesos:**
   - Retirado completamente el campo Transportista del Ticket PDF, visor GDI+ y editor de `FirebirdTicketsDirecto v1.1.0`.
   - Separados **`CANTIDAD DE FARDOS:`** y **`GUÍA DE DESPACHO:`** uno al lado del otro con línea divisoria vertical.
   - Bloque de pesos reordenado **en columna vertical**: `1° PESO BRUTO`, `2° PESO TARA` y **`3° PESO NETO` más grande y resaltado**.
3. **Checkboxes Universales Persistentes ([`TicketDisplayOptionsBar`](../../src/GestionScrap.Desktop/Controls/TicketDisplayOptionsBar.cs), [`TicketDisplayOptions`](../../src/GestionScrap.Domain/Entities/TicketPesajePdfModel.cs)):**
   - Nueva barra responsiva `Datos en Ticket:` (`Patente`, `Cliente`, `Producto`, `Fardos`, `Guía`, `Ruta`, `Chofer`, `Estado/ERP`, `Bruto/Tara/Neto`, `Fechas/Horas`, `Operadores`, `Observaciones`, `Firmas` + `Todos` / `Esencial`) en `TicketPesajePreviewDialog`, `PesajePreCreatePreviewDialog` y `FirebirdTicketsDirecto v1.1.0`, persistida automáticamente en `settings.json`.
4. **Conexión Predeterminada `Santiago (placilla2)` ([`UiHelpers`](../../src/GestionScrap.Desktop/Controls/UiHelpers.cs), [`ConfiguracionDbDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/ConfiguracionDbDialog.cs), [`AppSettingsStore`](../../src/GestionScrap.Infrastructure/Configuration/AppSettingsStore.cs)):**
   - Todos los selectores de planta, diálogos de configuración BD e inicio en ambas aplicaciones predeterminan `Santiago / Bodega Vicky (placilla2)`.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.5.0_x64_SelfContained.msi` | `41.889.792` bytes (`39,95 MiB`) | `680D6DA5296922A8DC6B62D9A06198397A3EBDA1DA5DCC8141A76A3C6AB08265` |
| `GestionScrap_Portable_v6.5.0_win-x64.zip` | `49.292.619` bytes (`47,01 MiB`) | `77E9B94B06A9390D8D90D7B36D7443634511533F9C7177E6B6F494B2820C2F78` |
| `checksums_sha256.txt` | `223` bytes | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v6.5.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.5.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.5.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.5.0_x64_SelfContained.msi /qn /norestart
```
