# Notas de Versión · Gestión de Scrap `v6.9.0` & Tickets Firebird Directo `v1.5.0`

**Fecha de lanzamiento:** `10-12-2026`  
**Empaquetador:** `WiX Toolset v7.0.1` (`AcceptEula=wix7`, `LZX High` + compilación `.NET 10 x64` Zero Dependencias)

## Novedades de `v6.9.0` (Principal) y `v1.5.0` (Subproyecto Firebird)

- **Compatibilidad 100 % con `WMGestion – WeightMaster` sobre `PLACILLA2`:** Resuelto el `ERROR STRING` (`conversion error from string ""`) corrigiendo `ESTADOMOP = '0'`, campos auxiliares en `NULL` (`TRASPASO`, `TARAREG`, `SAVEDTOSERVER`, `FECHAMOD`/`HORAMOD` en altas), `USUAMOD = 0` en altas, preservación de `DBTRANSITO.USUAING`, `NETO = 0` al anular, `NETOINF = 0` separado de cantidad de fardos, conexión `Dialect = 1` + `Charset = WIN1252`, truncado seguro CP1252 y parámetros SQL tipados.
- **Optimización SQL y UI Anti-Bloqueo:** Eliminado `TRIM(...)` sobre claves indexadas en joins, reparación GDI+ de `SplitContainer` en `Load` mediante `AppTheme.AttachSafeSplitter`, guarda anti-reentrancia en UI y límites de tiempo controlados (`15 s` comandos SQL / `25 s` operaciones UI).
- **Compresión Máxima Ultra WiX v7.0.1 (`Zero Dependencias · Zero Errores · Zero Advertencias`):**
  - `GestionScrap_Setup_v6.9.0_x64_SelfContained.msi`: `41.697.280` bytes (`39,77 MiB`) · SHA256 `8E2DABF133A7A7BAAC1F7E4540D58C293142D0C2D26B0F1F0EE893D4BA8D1F73`
  - `GestionScrap_Portable_v6.9.0_win-x64.zip`: `49.071.653` bytes (`46,80 MiB`) · SHA256 `FB806BA7B5EB2E29A0E1DFAEEC0859C8DFEFEF27670DC0DEF5B6B72366897D6B`
  - `FirebirdTicketsDirecto_Setup_v1.5.0_x64_SelfContained.msi` *(Subproyecto)*: `37.867.520` bytes (`36,11 MiB`) · SHA256 `25A4E0F5C1341621A4930F0059932E710BF93866E7966C0E612CD8A74A331A69`
  - `FirebirdTicketsDirecto_Portable_v1.5.0_win-x64.zip` *(Subproyecto)*: `44.566.940` bytes (`42,50 MiB`) · SHA256 `51876DD8E3291339D06E86E29F93E77076691932E589EF59A08D4CC4947E8258`

```cmd
:: Instalación silenciosa Gestión de Scrap v6.9.0
msiexec /i GestionScrap_Setup_v6.9.0_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa Tickets Firebird Directo v1.5.0
msiexec /i FirebirdTicketsDirecto_Setup_v1.5.0_x64_SelfContained.msi /qn /norestart
```
