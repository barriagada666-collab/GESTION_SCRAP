# Guía de Despliegue e Instalación · Gestión de Scrap v6.8.0

## 1. Modalidades de Distribución (WiX Toolset v5.0.2 MSI + Portable Single-File)

Se generan dos paquetes x64 autocontenidos ultracompactos (sin dependencias externas de runtime) verificados mediante `checksums_sha256.txt`:

1. **Instalador MSI Corporativo (`GestionScrap_Setup_v6.8.0_x64_SelfContained.msi`):**
   - Paquete nativo de Windows Installer generado con **WiX Toolset v5.0.2** (`MS-RL`) y gabinete sólido **`LZX High`** (`39,93 MiB`, `41.873.408` bytes), con runtime `.NET 10 Desktop x64` optimizado y `e_sqlite3.dll` embebidos en un único ejecutable. **Cero requisitos previos (incluye generación y vista previa PDF nativa + sincronización Firebird TCP/IP predeterminada en `placilla2`).**
2. **Paquete Portable (`GestionScrap_Portable_v6.8.0_win-x64.zip`):**
   - Contiene un único ejecutable autocontenido `GestionScrap.exe` (`47,02 MiB` ZIP / `49.305.804` bytes) listo para descomprimir y ejecutar sin instalador.

## 2. Rutas de Instalación y Migración Automática a Esquema `v7`

- **Binarios por usuario (sin UAC):** `%LocalAppData%\Programs\GestionScrap\GestionScrap.exe`
- **Binarios por máquina (con `ALLUSERS=1` / GPO):** `%ProgramFiles%\GestionScrap\GestionScrap.exe`
- **Base de datos SQLite WAL (`v7`):** `%LocalAppData%\GestionScrap\gestion_scrap.db`
- **Configuración cifrada (DPAPI):** `%LocalAppData%\GestionScrap\settings.json`
- **Bitácora diagnóstica diaria (sanitizada):** `%LocalAppData%\GestionScrap\logs\gestionscrap_YYYY-MM-DD.log`

> **Actualización sin pérdida desde `v4.x` / `v5.x` / `v6.0` .. `v6.7`:** Al ejecutar **v6.8.0** sobre una base existente, conserva el 100 % de pesajes, clientes, productos, árbol de materiales, operaciones ERP, libro mayor de inventario, flota, usuarios y auditoría, aplicando la migración `v7` (`fax` y `casilla` en `clientes`) de manera transparente.

## 3. Despliegue Silencioso (Desatendido MSI)

```cmd
:: Instalación silenciosa para usuario actual (sin privilegios de administrador)
msiexec /i GestionScrap_Setup_v6.8.0_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa para toda la máquina (GPO / SCCM)
msiexec /i GestionScrap_Setup_v6.8.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación silenciosa (conserva %LocalAppData%\GestionScrap\gestion_scrap.db)
msiexec /x GestionScrap_Setup_v6.8.0_x64_SelfContained.msi /qn /norestart
```
