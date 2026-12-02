# Gestión de Scrap v5.2.0 — Migración a WiX Toolset v5 MSI, Zero Dependencias y Ultracompresión

**Fecha de publicación:** 02-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v3` · WiX Toolset v5 (`5.0.2`)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`35/35` pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (`FileVersion = 5.2.0.0`, arranque real de app y desinstalación limpia)

---

## Novedades de `v5.2.0`

1. **Migración Completa del Instalador a WiX Toolset v5 (`WixToolset.Sdk/5.0.2` MS-RL):**
   - Empaquetado nativo `.msi` integrado directamente en MSBuild/`dotnet build` (`GestionScrap.Installer.wixproj`) sin dependencias locales ni scripts legados de compilación externa.
   - Validación estricta (`TreatWarningsAsErrors=true`) con **0 advertencias ICE**, UI corporativa Cambiaso en español (`WixUI_InstallDir` `es-es`, `wix_dialog.bmp`, `wix_banner.bmp`), accesos directos en Menú Inicio y Escritorio, icono corporativo en Panel de Control y lanzamiento opcional al finalizar.
2. **Ultracompresión Zero Dependencias (`.NET 10 Single-File` + Gabinete Sólido `LZX High`):**
   - Publicación `.NET 10 win-x64` autocontenida en **un único ejecutable `GestionScrap.exe`** (`IncludeNativeLibrariesForSelfExtract=true`, `SatelliteResourceLanguages=es`, `DebugType=none`, eliminando satélites de idiomas no usados y 240+ DLLs sueltas).
   - El instalador **`GestionScrap_Setup_v5.2.0_x64_SelfContained.msi`** utiliza compresión sólida **`LZX High`** sobre el paquete Single-File sin doble compresión (`41.758.720` bytes / `39,82 MiB` frente a `130,7 MB` originales), mientras el paquete portable **`GestionScrap_Portable_v5.2.0_win-x64.zip`** baja a **`49.145.216` bytes (`46,87 MiB`)** con un único archivo ejecutándose en 1 clic (`-7,8 MB` frente a `v5.1.0`).
3. **Instalación Dual Flexible sin Elevación UAC (`Scope="perUserOrMachine"`):**
   - Instala por defecto por usuario en `%LocalAppData%\Programs\GestionScrap\` sin requerir permisos de administrador, y admite despliegue empresarial GPO/SCCM por máquina pasando `ALLUSERS=1`.
4. **Estabilidad de Conciliación Viva (`RealDatabasesIntegrationTests`):**
   - Reconciliación matemática dinámica 1-a-1 frente al origen Firebird en producción `WMDBSPC.GDB`, validando totales cruzados en las 4 hojas Excel y tolerancia segura ante tickets abiertos en báscula.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v5.2.0_x64_SelfContained.msi` | 41.758.720 bytes (`39,82 MiB`) | `55C99835A716DB36FB90BE3009B35F08C5247BDAB060EA760D173E933CD4222B` |
| `GestionScrap_Portable_v5.2.0_win-x64.zip` | 49.145.216 bytes (`46,87 MiB`) | `5638928E31E36696AD17FBB901A422563616421F2D5918A0698E5D05BE6DB2F0` |
| `checksums_sha256.txt` | 223 bytes | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v5.2.0.md` | — | Notas de versión oficiales |

### Verificación en PowerShell

```powershell
Get-FileHash .\GestionScrap_Setup_v5.2.0_x64_SelfContained.msi -Algorithm SHA256
```

### Instalación y Desinstalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v5.2.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v5.2.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v5.2.0_x64_SelfContained.msi /qn /norestart
```

> **Continuidad de datos:** La actualización conserva intacta la base de datos y configuración local en `%LocalAppData%\GestionScrap\gestion_scrap.db`.
