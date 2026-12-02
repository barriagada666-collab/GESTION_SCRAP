# Guía de Despliegue e Instalación · Gestión de Scrap v5.2.0

## 1. Modalidades de Distribución (WiX Toolset v5 MSI + Portable Single-File)

Se generan dos paquetes x64 autocontenidos ultracompactos verificados mediante `checksums_sha256.txt`:

1. **Instalador MSI Corporativo (`GestionScrap_Setup_v5.2.0_x64_SelfContained.msi`):**
   - Paquete nativo de Windows Installer generado con **WiX Toolset v5** y gabinete sólido **`LZX High`** (`39,82 MiB`), con runtime `.NET 10 Desktop x64` y `e_sqlite3.dll` embebidos en un único ejecutable. **Cero requisitos previos.**
2. **Paquete Portable (`GestionScrap_Portable_v5.2.0_win-x64.zip`):**
   - Contiene un único ejecutable autocontenido `GestionScrap.exe` (`Single-File` comprimido, `46,87 MiB` ZIP) listo para descomprimir y ejecutar sin instalador.

## 2. Rutas de Instalación y Migración Automática a Esquema `v3`

- **Binarios por usuario (sin UAC):** `%LocalAppData%\Programs\GestionScrap\GestionScrap.exe`
- **Binarios por máquina (con `ALLUSERS=1` / GPO):** `%ProgramFiles%\GestionScrap\GestionScrap.exe`
- **Base de datos SQLite WAL (`v3`):** `%LocalAppData%\GestionScrap\gestion_scrap.db`
- **Configuración cifrada (DPAPI):** `%LocalAppData%\GestionScrap\settings.json`
- **Bitácora diagnóstica diaria (sanitizada):** `%LocalAppData%\GestionScrap\logs\gestionscrap_YYYY-MM-DD.log`

> **Actualización sin pérdida desde `v4.x` / `v5.x`:** Al ejecutar **v5.2.0** sobre una base existente, la migración idempotente `v3` conserva el 100 % de pesajes, clientes, productos, árbol de materiales, usuarios y auditoría. Si actualiza desde versiones anteriores basadas en otro instalador, puede conservar su BD en `%LocalAppData%\GestionScrap\`.

## 3. Despliegue Silencioso (Desatendido MSI)

```cmd
:: Instalación silenciosa para usuario actual (sin privilegios de administrador)
msiexec /i GestionScrap_Setup_v5.2.0_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa para toda la máquina (GPO / SCCM)
msiexec /i GestionScrap_Setup_v5.2.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación silenciosa (conserva %LocalAppData%\GestionScrap\gestion_scrap.db)
msiexec /x GestionScrap_Setup_v5.2.0_x64_SelfContained.msi /qn /norestart
```
