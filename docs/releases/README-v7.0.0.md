# Notas de Versión · Gestión de Scrap `v7.0.0` & Tickets Firebird Directo `v2.0.0`

**Fecha de lanzamiento:** `10-12-2026`  
**Empaquetador:** `WiX Toolset v7.0.1` (`AcceptEula=wix7`, `LZX High` + compilación `.NET 11 x64` `C# 15` Zero Dependencias)

## Novedades de `v7.0.0` (Principal) y `v2.0.0` (Subproyecto Firebird)

- **Migración Integral a `.NET 11` (`11.0.101`, runtime `11.0.1`, `C# 15`):** Actualizados todos los proyectos de `Gestión de Scrap` (`net11.0` / `net11.0-windows`) y `Tickets Firebird Directo` (`net11.0` / `net11.0-windows`) junto a paquetes `11.0.1` (`Microsoft.Data.Sqlite`, `System.Data.OleDb`, `Microsoft.Extensions.DependencyInjection`, `System.Security.Cryptography.ProtectedData`) y `0` vulnerabilidades NuGet.
- **Publicación Single-File `.NET 11` limpia y workflows CI/Release actualizados:** Eliminado `IncludeAllContentForSelfExtract` (`NETSDK1244`) y contenido duplicado de iconos, manteniendo `0` advertencias en Debug, Release, Publish y WiX, además de integración continua configurada en `dotnet-version: '11.0.x'`.
- **Empaquetado WiX Toolset v7.0.1 (`Zero Dependencias · Zero Errores · Zero Advertencias`):**
  - `GestionScrap_Setup_v7.0.0_x64_SelfContained.msi`: `44.126.208` bytes (`42,08 MiB`) · SHA256 `7FE117DD27A40181E10C24F873E61468A51FFC009A22E9A04F26B35E6F6F5AAB`
  - `GestionScrap_Portable_v7.0.0_win-x64.zip`: `51.869.130` bytes (`49,47 MiB`) · SHA256 `A6B04C30ADB5952EAF389B04CF1B2F3AF2EC04F6C0536BE8B9D0B274B60B0F7F`
  - `FirebirdTicketsDirecto_Setup_v2.0.0_x64_SelfContained.msi` *(Subproyecto)*: `40.243.200` bytes (`38,38 MiB`) · SHA256 `427A0629B00A7361384EA4D91DBABCAC280B9C7A426B70E45C4059D48EF3FEF6`
  - `FirebirdTicketsDirecto_Portable_v2.0.0_win-x64.zip` *(Subproyecto)*: `47.400.212` bytes (`45,20 MiB`) · SHA256 `B696284A4CF92DD58614D3C0183418652546DC41E9A7D6BB26AF49CDB1FBC8E2`

```cmd
:: Instalación silenciosa Gestión de Scrap v7.0.0
msiexec /i GestionScrap_Setup_v7.0.0_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa Tickets Firebird Directo v2.0.0
msiexec /i FirebirdTicketsDirecto_Setup_v2.0.0_x64_SelfContained.msi /qn /norestart
```
