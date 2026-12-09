# Guía de Compilación y Construcción · Gestión de Scrap v6.7.0

## 1. Requisitos del Entorno de Desarrollo

- **Sistema Operativo:** Windows 10 / Windows 11 (x64)
- **SDK:** **.NET 10 SDK** (`10.0.100` o superior)
- **Empaquetador:** **WiX Toolset v5 (`WixToolset.Sdk/5.0.2`, licencia libre MS-RL)** restaurado automáticamente vía NuGet (`dotnet restore`) — cero instaladores locales requeridos *(nota: WiX v7 requiere aceptación comercial `OSMFEULA.txt` / `WIX7015`, por lo que el proyecto estandariza `WixToolset.Sdk/5.0.2`)*.
- **Opcional (migración `.mdb` directa 64 bits):** Microsoft Access Database Engine (`ACE.OLEDB.16.0` / `12.0`).

## 2. Reglas de Compilación Estricta (`Directory.Build.props`)

- `Version`: `6.7.0` (`AssemblyVersion` / `FileVersion`: `6.7.0.0`) · Subproyecto Firebird Directo: `1.3.0` (`1.3.0.0`)
- `LangVersion`: `14`, `Nullable`: `enable`, `TreatWarningsAsErrors`: `true`, `WarningLevel`: `9999`, `AnalysisLevel`: `latest-recommended`, `EnforceCodeStyleInBuild`: `true`.
- **Cero supresiones:** prohibidos `NoWarn`, `#pragma warning disable`, `SuppressMessage` y `async void` en `src/`.

## 3. Comandos de Compilación, Pruebas y Empaquetado

```powershell
# Restaurar paquetes (.NET + WiX SDK NuGet)
dotnet restore GestionScrap.sln

# Compilar Debug y Release (0 errores / 0 advertencias)
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers

# Ejecutar suite automatizada completa (45/45 pruebas xUnit)
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal

# Regenerar iconos y gráficos HiDPI + banners WiX UI Cambiaso (v6.7.0)
dotnet run --project installer\AssetBuilder -- "installer\assets" "v6.7.0"

# Construcción automatizada completa (Debug + Release + Tests + Publish SingleFile x64 + WiX Toolset v5.0.2 MSI + Portable ZIP + SHA-256)
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
```

Los artefactos resultantes quedan en `Instalador\`:
1. `GestionScrap_Setup_v6.7.0_x64_SelfContained.msi` (`39,93 MiB`, `41.873.408` bytes, compresión sólida `LZX High` + flags de recorte `.NET 10`)
2. `GestionScrap_Portable_v6.7.0_win-x64.zip` (`47,02 MiB`, `49.302.348` bytes, Single-File comprimido)
3. `checksums_sha256.txt` (`223` bytes)
