# Gestión de Scrap v6.6.0 + Subproyecto Firebird v1.2.0 — Cuadro de Pesos Negro/Blanco Centrado y Sincronización Total

**Fecha de publicación:** 09-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v6` + Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`45/45` (`Gestión de Scrap`) + `10/10` (`FirebirdTicketsDirecto v1.2.0`) pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (instalación, verificación de `FileVersion`, arranque real y desinstalación limpia en ambas aplicaciones)

---

## Novedades de `v6.6.0` (Principal) y `v1.2.0` (Subproyecto Firebird)

1. **Bloque de Pesos Limpio en Blanco y Negro Centrado ([`PdfTicketExportService`](../../src/GestionScrap.Infrastructure/Export/PdfTicketExportService.cs), [`TicketPesajeVisualRenderer`](../../src/GestionScrap.Desktop/Theme/TicketPesajeVisualRenderer.cs), [`NativeTicketPdfExporter`](../../subprojects/GESTION_TICKETS_FIREBIRD/src/FirebirdTickets.Core/Pdf/NativeTicketPdfExporter.cs), [`TicketVisualRenderer`](../../subprojects/GESTION_TICKETS_FIREBIRD/src/FirebirdTickets.Desktop/Theme/TicketVisualRenderer.cs)):**
   - Reemplazado el fondo azul/verde oscuro y franja dorada por **fondo blanco (`#FFFFFF`) con borde exterior/interior exclusivamente negro (`#000000`)**.
   - Todos los títulos (`PESO BRUTO`, `PESO TARA`, `PESO NETO`) y cifras en kilogramos renderizados en **color negro (`#000000`)**, **centrados horizontalmente y acercados entre sí** para lectura inmediata en pantalla e impresión.
   - Fila `PESO NETO` destacada en mayor tamaño con doble marco negro sin fondos de color.
2. **Subproyecto Paralelo Integrado en GitHub (`subprojects/GESTION_TICKETS_FIREBIRD`):**
   - Código fuente completo, suite de pruebas y pipeline CI/CD unificados en el repositorio junto al [README genérico principal](../../README.md).

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.6.0_x64_SelfContained.msi` | `41.873.408` bytes (`39,93 MiB`) | `E7B167ECEFA2D6D3971DE3658B70B1B3E21635410D48DD735805DB9929BAE400` |
| `GestionScrap_Portable_v6.6.0_win-x64.zip` | `49.292.515` bytes (`47,01 MiB`) | `EB49F9AEB5F0D7708D24D31D49B3C9ADE09488435279B6FEAFF9B81B3DB33F22` |
| `FirebirdTicketsDirecto_Setup_v1.2.0_x64_SelfContained.msi` | `38.043.648` bytes (`36,28 MiB`) | `DA3FDB089C5B76885556C0EBEE3FEDDAC077ED2395619443C4A58CCF100A7036` |
| `FirebirdTicketsDirecto_Portable_v1.2.0_win-x64.zip` | `44.762.950` bytes (`42,69 MiB`) | `F73543CD7FA8E2465FFD4766918180C9A7B7126879C93153DA4788DF6530F7DD` |
| `checksums_sha256.txt` | `223` bytes | Sumas SHA-256 del paquete principal |
| `README-v6.6.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.6.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.6.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.6.0_x64_SelfContained.msi /qn /norestart
```
