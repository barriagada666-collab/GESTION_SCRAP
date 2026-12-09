# Gestión de Scrap v6.7.0 + Subproyecto Firebird v1.3.0 — CRUD Completo de Clientes, Reparación KPI HiDPI y Conteo Diario Hoy

**Fecha de publicación:** 09-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v7` + Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`45/45` (`Gestión de Scrap`) + `10/10` (`FirebirdTicketsDirecto v1.3.0`) pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (instalación, verificación de `FileVersion`, arranque real y desinstalación limpia en ambas aplicaciones)

---

## Novedades de `v6.7.0` (Principal) y `v1.3.0` (Subproyecto Firebird)

1. **CRUD Completo de Clientes Directo en Firebird y SQLite (`DBCLIENTES` / `CLI_PROV` / `SQLite v7`):**
   - **Subproyecto [`ClientesCrudDialog`](../../subprojects/GESTION_TICKETS_FIREBIRD/src/FirebirdTickets.Desktop/Dialogs/ClientesCrudDialog.cs):** Formulario dedicado para crear, buscar, editar y eliminar clientes directamente en Firebird (`DBCLIENTES` y `CLI_PROV`) con **`Rut`**, **`Digito` (cálculo automático Módulo 11)**, **`Nombre`**, **`Giro`**, **`Dirección`**, **`Ciudad`**, **`Comuna`**, **`Teléfono`**, **`Fax`**, **`Casilla`** y usuario **`Ingr. por` / `Modif. por`** resuelto desde `DBUSUARIOS`, bloqueando borrados si existen pesajes asociados.
   - **Aplicación Principal (`SQLite v7` + Dual Sync + Inline en Pesajes):** Migración idempotente **`v7`** agregando `fax` y `casilla` en `clientes`, checkbox de sincronización directa hacia Firebird en [`EntidadComercialDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/EntidadComercialDialog.cs) (`CRM y Maestros` y creación inline con botón **`Nuevo`** dentro de [`PesajeEditorDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/PesajeEditorDialog.cs)).
2. **Reparación Visual de KPIs y Nuevos Contadores Diarios (`Hoy: Recepción / Mov. Interno / Despacho`):**
   - **Solución definitiva a valores KPI ocultos/recortados:** Agregados `RowStyles` explícitos y dimensiones mínimas HiDPI en la barra KPI de [`MainForm`](../../subprojects/GESTION_TICKETS_FIREBIRD/src/FirebirdTickets.Desktop/MainForm.cs) (`4x2`) y en `UiHelpers.CreateKpiPanel` across todos los tableros de `Gestión de Scrap`.
   - **Conteo Operativo de Hoy:** Muestra en tiempo real **`N° Tickets Hoy · Recepción`**, **`N° Hoy · Mov. Interno`** y **`N° Hoy · Despacho`** (mostrando `0` cuando no hay movimientos en la jornada) tanto en `FirebirdTicketsDirecto v1.3.0` (`GetDailyKpiSummaryAsync` compatible con Firebird Dialect 1 y PWAREHOUSE) como en **Resumen y Avance**, **Informes Pesajes** y **Pesajes y ERP** (`UiHelpers.CreateTodayKpiStrip`).

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.7.0_x64_SelfContained.msi` | `41.873.408` bytes (`39,93 MiB`) | `757AB1977414B8860EF4E1E92A2C64988AD0D6495A02630EFA272F5BD3067B2C` |
| `GestionScrap_Portable_v6.7.0_win-x64.zip` | `49.302.348` bytes (`47,02 MiB`) | `1C58E279A91A0B5DD68D0F7039B9BDB48814EAFE259A036EF3B1217C3EE71D92` |
| `FirebirdTicketsDirecto_Setup_v1.3.0_x64_SelfContained.msi` | `38.064.128` bytes (`36,30 MiB`) | `219F4F90CD22081BBB31EB21B534A1D6FDEDE9B212CD7E00585B143B529A1F82` |
| `FirebirdTicketsDirecto_Portable_v1.3.0_win-x64.zip` | `44.780.606` bytes (`42,71 MiB`) | `528E82467D2E6BE98122637E70FEE6B46B60EA888532B3F46F77F0D5962D18DF` |
| `checksums_sha256.txt` | `223` bytes | Sumas SHA-256 del paquete principal |
| `checksums_firebird_tickets_sha256.txt` | `245` bytes | Sumas SHA-256 del subproyecto Firebird Directo |
| `README-v6.7.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.7.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.7.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.7.0_x64_SelfContained.msi /qn /norestart
```
