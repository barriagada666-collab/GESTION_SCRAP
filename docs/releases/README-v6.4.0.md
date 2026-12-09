# Gestión de Scrap v6.4.0 — Sincronización Dual SQLite + Firebird, Folios Coordinados y Previsualización con Prueba Previa (Dry-Run)

**Fecha de publicación:** 09-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v6` + Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`44/44` pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (`FileVersion = 6.4.0.0`, arranque real de app instalada/portable y desinstalación limpia)

---

## Novedades de `v6.4.0`

1. **Previsualización con Prueba Previa (*Dry-Run*) antes de Grabar en SQLite y Firebird ([`PesajePreCreatePreviewDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/PesajePreCreatePreviewDialog.cs)):**
   - Al crear un pesaje (1 paso), iniciar una **`1ª Medición`** o **`Completar 2ª`** en `OperacionesPesajesErpControl` / `PesajeEditorDialog`, se abre una pantalla previa dividida en:
     - **Panel Diagnóstico & Folio Sincronizado:** Muestra `MAX` y siguiente folio actual de SQLite y Firebird, el **Folio sincronizado exacto a asignar (`max(SQLite, Firebird)`)** y el siguiente folio posterior (`Folio + 1`), además de ejecutar pruebas reales transaccionales con **`ROLLBACK` inmediato** en **SQLite WAL** (`DryRunPesajeWithInventoryRollbackAsync`) y **Firebird** (`DryRunPesajeSyncAsync` verificando TCP, tablas, catálogos remotos, colisión de folio e `INSERT/UPDATE + ROLLBACK`).
     - **Vista Previa Visual 1:1 del Ticket de Pesaje:** Muestra el comprobante completo (`TicketPdfPreviewCanvas`) con el Folio real proyectado y pesos calculados antes de persistir dato alguno.
2. **Sincronización Automática Dual e Incremento Coordinado de Folios en SQLite + Firebird ([`FirebirdSyncService.DualSync.cs`](../../src/GestionScrap.Infrastructure/Firebird/FirebirdSyncService.DualSync.cs), [`EnterpriseApplicationService.DualSync.cs`](../../src/GestionScrap.Application/Services/EnterpriseApplicationService.DualSync.cs)):**
   - **`WMDBSPC.GDB` (Santiago / Placilla):** Inserta o actualiza `DBPESAJES` (y `DBTRANSITO` en 1ª medición pendiente), sincroniza catálogos faltantes (`DBCLIENTES` con RUT sin DV y `DBPRODUCTOS`) e incrementa `DBFOLIOS.FLPESAJE` a `Folio + 1` dentro de transacción controlada (`beforeCommitAsync` revierte SQLite si falla Firebird).
   - **`PWAREHOUSE.FDB` (Talcahuano):** Inserta o actualiza `PESAJES` + `PESAJES_ITEMS` (`OBSERVACIONES` como `BLOB SUB_TYPE 0`), sincroniza `CLI_PROV` / `PRODUCTOS` y actualiza `PARAMETROS.IDPSJ`.
   - Mantiene sincronizadas también las autorizaciones, correcciones y anulaciones (`FIREBIRD_SYNC_PESAJE` en `audit_log`), normaliza horas a minutos (`HH:mm`) y aplica truncado UTF-8 seguro por longitud de columna Firebird.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.4.0_x64_SelfContained.msi` | `41.852.928` bytes (`39,91 MiB`) | `58AC9403516E0D135E471DB2A664764ABEEA5599E81A0A4471B4979530DB1466` |
| `GestionScrap_Portable_v6.4.0_win-x64.zip` | `49.285.803` bytes (`47,00 MiB`) | `AF9CFE5B3274A4B887389E880224A8931E9AECBD4BBA9E6F382B7551D6A1AD67` |
| `checksums_sha256.txt` | `223` bytes | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v6.4.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.4.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.4.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.4.0_x64_SelfContained.msi /qn /norestart
```
