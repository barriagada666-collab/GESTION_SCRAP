# Notas de Versión · Gestión de Scrap `v7.0.1` & Tickets Firebird Directo `v2.0.1`

**Fecha de lanzamiento:** `14-12-2026`  
**Empaquetador:** `WiX Toolset v7.0.1` (`AcceptEula=wix7`, `LZX High` + compilación `.NET 11 x64` `C# 15` Zero Dependencias)

## Novedades de `v7.0.1` (Principal) y `v2.0.1` (Subproyecto Firebird)

- **Confirmación Visual en Color para Creación y Edición de Tickets (`FirebirdTicketsDirecto v2.0.1`):**
  - Nuevo diálogo `TicketOperationResultDialog` que reemplaza el aviso plano y resalta en tarjetas de color diferenciadas:
    - **N° de Folio creado / afectado** (`22pt Bold`, tarjeta verde esmeralda) + folio de 6 dígitos y siguiente correlativo Firebird.
    - **Folio modelo de origen** (tarjeta ámbar/dorada cuando se creó clonando desde un Folio modelo, o tarjeta descriptiva para altas directas / ediciones).
    - **Base de datos Firebird exacta** (tarjeta azul corporativa con nombre de endpoint/planta, archivo `.GDB`/`.FDB`, `Servidor:Puerto`, tabla afectada `DBPESAJES` / `DBTRANSITO` / `PESAJES + PESAJES_ITEMS` y ruta completa).
    - **Resumen de pesos + botón PDF directo** con patente, cliente, material, Bruto/Tara/`PESO NETO` resaltado y apertura inmediata de `TicketPdfModalDialog`.
- **Validación Integral `.NET 11.0.1` (`0` Errores · `0` Advertencias · `0` Vulnerabilidades):** **`46/46`** pruebas `xUnit` en `Gestión de Scrap v7.0.1` y **`12/12`** pruebas `xUnit` (incluyendo auditoría STA High-DPI del diálogo en tamaño normal y mínimo) en `FirebirdTicketsDirecto v2.0.1`.
- **Artefactos WiX Toolset v7.0.1 + Portable Single-File (`SmallestSize`):**
  - `GestionScrap_Setup_v7.0.1_x64_SelfContained.msi`: `44.118.016` bytes (`42,07 MiB`) · SHA256 `5F7C9DC98B1742D0D320EC43A41C3320D42489C50D5323D6C24E647F293A26F3`
  - `GestionScrap_Portable_v7.0.1_win-x64.zip`: `51.869.158` bytes (`49,47 MiB`) · SHA256 `05CBFD5EFA5AC5ED3C516E51525828CABA008338CD5E52AACA75DA5085C89C98`
  - `FirebirdTicketsDirecto_Setup_v2.0.1_x64_SelfContained.msi` *(Subproyecto)*: `40.251.392` bytes (`38,39 MiB`) · SHA256 `040FD9EF7B07E5F4B9F611487D37D3C831B72008C9A32FCA6DA8BAA0C4C10499`
  - `FirebirdTicketsDirecto_Portable_v2.0.1_win-x64.zip` *(Subproyecto)*: `47.403.943` bytes (`45,21 MiB`) · SHA256 `AF246228489649B9EE02911E9291A169252694653983C959822183D608D1C1EC`

```cmd
:: Instalación silenciosa Gestión de Scrap v7.0.1
msiexec /i GestionScrap_Setup_v7.0.1_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa Tickets Firebird Directo v2.0.1
msiexec /i FirebirdTicketsDirecto_Setup_v2.0.1_x64_SelfContained.msi /qn /norestart
```
