# Guía de Despliegue e Instalación · Gestión de Scrap v7.0.2

## 1. Modalidades de Distribución (WiX Toolset v7.0.1 MSI + Portable Single-File)

Se generan dos paquetes x64 autocontenidos ultracompactos (sin dependencias externas de runtime) verificados mediante `checksums_sha256.txt`:

1. **Instalador MSI Corporativo (`GestionScrap_Setup_v7.0.2_x64_SelfContained.msi`):**
   - Paquete nativo de Windows Installer generado con **WiX Toolset v7.0.1** (`AcceptEula=wix7`) y gabinete sólido **`LZX High`** (`42,06 MiB`, `44.101.632` bytes), con runtime `.NET 11 Desktop x64` optimizado y `e_sqlite3.dll` embebidos en un único ejecutable. **Cero requisitos previos (incluye generación y vista previa PDF nativa + exportación PDF oficial de Avance + sincronización Firebird TCP/IP predeterminada en `placilla2` totalmente compatible con `WMGestion – WeightMaster`).**
2. **Paquete Portable (`GestionScrap_Portable_v7.0.2_win-x64.zip`):**
   - Contiene un único ejecutable autocontenido `GestionScrap.exe` (`49,48 MiB` ZIP / `51.882.456` bytes, compresión `SmallestSize`) listo para descomprimir y ejecutar sin instalador.

## 2. Rutas de Instalación y Migración Automática a Esquema `v7`

- **Binarios por usuario (sin UAC):** `%LocalAppData%\Programs\GestionScrap\GestionScrap.exe`
- **Binarios por máquina (con `ALLUSERS=1` / GPO):** `%ProgramFiles%\GestionScrap\GestionScrap.exe`
- **Base de datos SQLite WAL (`v7`):** `%LocalAppData%\GestionScrap\gestion_scrap.db`
- **Configuración cifrada (DPAPI):** `%LocalAppData%\GestionScrap\settings.json`
- **Bitácora diagnóstica diaria (sanitizada):** `%LocalAppData%\GestionScrap\logs\gestionscrap_YYYY-MM-DD.log`

> **Actualización sin pérdida desde `v4.x` / `v5.x` / `v6.x` / `v7.0.x`:** Al ejecutar **v7.0.2** sobre una base existente, conserva el 100 % de pesajes, clientes, productos, árbol de materiales, operaciones ERP, libro mayor de inventario, flota, usuarios y auditoría.

## 3. Despliegue Silencioso (Desatendido MSI)

```cmd
:: Instalación silenciosa para usuario actual (sin privilegios de administrador)
msiexec /i GestionScrap_Setup_v7.0.2_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa para toda la máquina (GPO / SCCM)
msiexec /i GestionScrap_Setup_v7.0.2_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación silenciosa (conserva %LocalAppData%\GestionScrap\gestion_scrap.db)
msiexec /x GestionScrap_Setup_v7.0.2_x64_SelfContained.msi /qn /norestart
```
