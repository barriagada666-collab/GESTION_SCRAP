# Guía de Compilación y Construcción · Gestión de Scrap v7.0.0

## 1. Requisitos del Entorno de Desarrollo

- **Sistema Operativo:** Windows 10 / Windows 11 (x64)
- **SDK:** **.NET 11 SDK** (`11.0.101` o superior)
- **Empaquetador:** **WiX Toolset v7 (`WixToolset.Sdk/7.0.1`, `<AcceptEula>wix7</AcceptEula>` OSMF EULA)** restaurado automáticamente vía NuGet (`dotnet restore`) — cero instaladores locales requeridos.
- **Opcional (migración `.mdb` directa 64 bits):** Microsoft Access Database Engine (`ACE.OLEDB.16.0` / `12.0`).

## 2. Reglas de Compilación Estricta (`Directory.Build.props`)

- `Version`: `7.0.0` (`AssemblyVersion` / `FileVersion`: `7.0.0.0`) · Subproyecto Firebird Directo: `2.0.0` (`2.0.0.0`)
- `LangVersion`: `14`, `Nullable`: `enable`, `TreatWarningsAsErrors`: `true`, `WarningLevel`: `9999`, `AnalysisLevel`: `latest-recommended`, `EnforceCodeStyleInBuild`: `true`.
- **Cero supresiones:** prohibidos `NoWarn`, `#pragma warning disable`, `SuppressMessage` y `async void` en `src/`.

## 3. Comandos de Compilación, Pruebas y Empaquetado

```powershell
# Restaurar paquetes (.NET + WiX SDK v7.0.1 NuGet)
dotnet restore GestionScrap.sln

# Compilar Debug y Release (0 errores / 0 advertencias)
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers

# Ejecutar suite automatizada completa (46/46 pruebas xUnit)
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal

# Regenerar iconos y gráficos HiDPI + banners WiX UI Cambiaso (v7.0.0)
dotnet run --project installer\AssetBuilder -- "installer\assets" "v7.0.0"

# Construcción automatizada completa (Debug + Release + Tests + Publish SingleFile x64 + WiX Toolset v7.0.1 MSI + Portable ZIP SmallestSize + SHA-256)
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
```

Los artefactos resultantes quedan en `Instalador\`:
1. `GestionScrap_Setup_v7.0.0_x64_SelfContained.msi` (`42,08 MiB`, `44.126.208` bytes, WiX v7.0.1 `LZX High` + flags de compresión ultra `.NET 11`)
2. `GestionScrap_Portable_v7.0.0_win-x64.zip` (`49,47 MiB`, `51.869.130` bytes, Single-File comprimido ZIP `SmallestSize`)
3. `checksums_sha256.txt` (`SHA-256` verificable de los artefactos)
