<div align="center">
  <img src="installer/assets/app_logo.png" alt="Cambiaso Gestión de Scrap Logo" width="120" />
  <h1>Cambiaso · Gestión de Scrap y Pesajes v5.2.0</h1>
  <p><strong>Plataforma corporativa .NET 10 WinForms x64 autocontenida para gestión integral de scrap, pesajes industriales, CRM, operaciones ERP, libro mayor de inventario, informes multi-selección e importación Firebird / Access</strong></p>

  ![Version](https://img.shields.io/badge/Version-v5.2.0-0B3C5D?style=for-the-badge)
  ![.NET 10](https://img.shields.io/badge/.NET-10.0%20WinForms%20x64-0E608A?style=for-the-badge&logo=dotnet)
  ![Self-Contained](https://img.shields.io/badge/Instalador-WiX%20v5%20Zero%20Dependencias-C9A46E?style=for-the-badge)
  ![SQLite WAL](https://img.shields.io/badge/Database-SQLite%20WAL%20v3%20%2B%20Firebird-0891B2?style=for-the-badge&logo=sqlite)
  ![Tests](https://img.shields.io/badge/Tests-35%2F35%20Passing-059669?style=for-the-badge)
  ![Warnings](https://img.shields.io/badge/Build-0%20Errors%20%7C%200%20Warnings-10B981?style=for-the-badge)
  ![License](https://img.shields.io/badge/License-MIT-475569?style=for-the-badge)
</div>

---

## Descripción

**Gestión de Scrap v5.2.0** es la plataforma corporativa de **Cambiaso Hnos. S.A.C.** desarrollada en **.NET 10 (`C# 14` + Windows Forms `x64` `PerMonitorV2`)** y distribuida exclusivamente en modalidad **Zero Dependencias + Ultracompresión** (**WiX Toolset v5 MSI** con compresión sólida `LZX High` + `.NET 10 Single-File`, junto a paquete **Portable ZIP Single-File**). Centraliza el ciclo operativo completo de recepción, despacho, pesaje industrial (1 y 2 mediciones), control de flota/patentes, CRM unificado por RUT, órdenes comerciales ERP, libro mayor inmutable de inventario, réplica automatizada del **Avance de Recepción de Scrap (Excel de 4 hojas con fórmulas)** y sincronización directa con bases Firebird/Access.

Todo el almacenamiento opera localmente en **SQLite WAL `v3`** con integridad referencial (`PRAGMA foreign_keys = ON`), migración automática sin pérdida de datos históricos (`32.178+` pesajes reales), exportación nativa a Excel vía **ClosedXML** (sin depender de Office COM) y seguridad granular **RBAC** (`13` permisos).

---

## Características Principales

1. **Resumen y Avance de Recepción de Scrap (`Ctrl+1`):**
   - Abre directamente en la pestaña principal **`Avance Recepción Scrap`** con tarjeta KPI dorada dedicada (**`AVANCE SCRAP (TIPO 1)`**: corte, mes anterior, último día y Giaier), botones rápidos `Mes Anterior` y `Corte a Ayer`, **5 bloques de proveedores** (`Agrícola`, `Pesqueras y Otros`, `Mix`, `Alta`, `Menores`), **6 categorías de material** (incluyendo `MIX POST INDUSTRIA`), detalle `BOD. VICKY` (Recepción Tipo 1 ordenado por código), `PROCESADORA GIAIER SPA` (Tipos `1+2+3`) y exportación de libro Excel de **4 hojas con fórmulas reales cruzadas**, DataBars, logo Cambiaso y gráfico de compras (`Exportar Avance Scrap (.xlsx)`).
   - Incluye pestañas complementarias de `Resumen y Gráficos`, `Comparativos YoY / MoM`, `Segmentación y Datos`, ficha estadística, filtro `Excluir totales en 0` y análisis personalizado exportable con totales `=SUM(...)` y logo Cambiaso en todos los libros `.xlsx` del sistema.
2. **Centro de Informes Empresariales (`Ctrl+2`):**
   - Rango mensual local por defecto, **9 segmentadores multi-selección** (`Proveedores`, `Clientes`, `Materiales`, `Grupos`, `Patentes`, `Tipos Pesaje`, `Años`, `Meses`, `Estados`) con búsqueda interna y **6 informes 100 % consistentes** + detalle exportable a Excel.
3. **Pesajes Industriales (1 y 2 Mediciones), Órdenes ERP e Inventario (`Ctrl+3`):**
   - Cálculo obligatorio `Neto = Bruto - Tara`, flujo de 2 pasos que preserva fecha/hora y valor de la 1ª medición sin alterar inventario prematuramente, control de tolerancias, historial inmutable (`pesajes_historial`), trazabilidad ERP (`OrdenCompra`, `OrdenVenta`, `RecepcionMaterial`, `EntregaDespacho`, `TrasladoInterno`) y libro mayor inmutable de stock (`Entradas - Salidas + Ajustes == StockActual`).
4. **CRM Unificado, Catálogo de Materiales y Flota (`Ctrl+4`):**
   - Entidades únicas por RUT validado con Módulo 11, **Ficha 360°**, documentos comerciales, catálogo maestro con unidad/tolerancia `%` y normalización de patentes (`AB-CD-12` == `abcd12`).
5. **Grupos de Material — Árbol CRUD Jerárquico (`Ctrl+5`):** Árbol Padre / Subgrupo / Producto Hijo editable con Drag & Drop y menú contextual.
6. **Análisis de Proveedores Pareto ABC (`Ctrl+6`):** Ranking ABC, variaciones, mix de materiales, patentes y detalle de entregas.
7. **Importador BD Firebird / Access (`Ctrl+7`):** Sincronización directa en 1 clic desde `WMDBSPC.GDB` / `PWAREHOUSE.FDB` y `.mdb`/`.accdb` con bitácora trazable `import_history`.
8. **Seguridad RBAC, Auditoría e Integridad (`Ctrl+8`):** `13` permisos granulares, contraseñas `PBKDF2-SHA256`, protección del último administrador activo, `audit_log`, verificación `PRAGMA quick_check` y respaldo SQLite en caliente.

---

## Requisitos

| Componente | Requisito para Usuario Final (Instalador / Portable) | Requisito para Compilación / Desarrollo |
| :--- | :--- | :--- |
| **Sistema Operativo** | Windows 10 / Windows 11 (`x64`) | Windows 10 / Windows 11 (`x64`) |
| **Runtime `.NET`** | **Incluido (Zero Dependencias)** | **.NET 10 SDK (`10.0.100+`)** |
| **Microsoft Office** | No requerido (`ClosedXML` nativo) | No requerido |
| **Empaquetador** | — | **WiX Toolset v5 (`WixToolset.Sdk/5.0.2` via NuGet)** |
| **Importación Access** *(opcional)* | Microsoft Access Database Engine (`ACE.OLEDB`) solo al leer `.mdb`/`.accdb` | Microsoft Access Database Engine |

---

## Instalación

Descargue los paquetes desde **[GitHub Releases — v5.2.0](https://github.com/barriagada666-collab/GESTION_SCRAP/releases/tag/v5.2.0)** o desde la carpeta local `Instalador\`:

| Artefacto | Modalidad | Uso Recomendado |
| :--- | :--- | :--- |
| `GestionScrap_Setup_v5.2.0_x64_SelfContained.msi` | Instalador **WiX Toolset v5 MSI Zero Dependencias** (`LZX High`) | **Recomendado** — estación limpia o despliegue GPO sin requisitos previos ni UAC |
| `GestionScrap_Portable_v5.2.0_win-x64.zip` | Paquete **Portable Single-File** autocontenido (`46,87 MB`) | Descomprimir un único `GestionScrap.exe` y ejecutar sin instalar |
| `checksums_sha256.txt` | Verificación SHA-256 | Validar integridad mediante `Get-FileHash -Algorithm SHA256` |

### Despliegue Silencioso (Desatendido MSI)

```cmd
:: Instalación silenciosa para usuario actual (sin elevación UAC, conserva base de datos existente)
msiexec /i GestionScrap_Setup_v5.2.0_x64_SelfContained.msi /qn /norestart

:: Instalación silenciosa para toda la estación (administrador / GPO)
msiexec /i GestionScrap_Setup_v5.2.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación silenciosa
msiexec /x GestionScrap_Setup_v5.2.0_x64_SelfContained.msi /qn /norestart
```

---

## Configuración

- **Base de datos SQLite WAL (`v3`):** `%LocalAppData%\GestionScrap\gestion_scrap.db` *(conservada y migrada automáticamente sin pérdida al actualizar)*.
- **Configuración cifrada (DPAPI):** `%LocalAppData%\GestionScrap\settings.json` *(rutas locales y endpoints Firebird por planta)*.
- **Bitácoras diagnósticas sanitizadas:** `%LocalAppData%\GestionScrap\logs\gestionscrap_YYYY-MM-DD.log` *(retención automática de 30 días sin exposición de credenciales)*.
- **Parámetros corporativos de conexión Firebird:** configurables desde la barra superior (**`Config. BD`**) indicando servidor IP, puerto (`3050`), ruta `.GDB`/`.FDB` y credenciales autorizadas.

---

## Uso

1. **Inicio de sesión:** Ingrese con la cuenta administrativa aprovisionada por TI / Operaciones y actualice su contraseña desde **Mi Clave** o **Seguridad y Perfiles (`Ctrl+8`)**.
2. **Navegación rápida (`Ctrl+1` .. `Ctrl+8` y `F5`):**
   - `Ctrl+1`: **Resumen y Avance** con pestaña principal **`Avance Recepción Scrap`** (`Mes Anterior`, `Corte a Ayer` y `Exportar Avance Scrap (.xlsx)`), KPIs, YoY/MoM y segmentación.
   - `Ctrl+2`: **Informes Pesajes** (9 segmentadores multi-selección).
   - `Ctrl+3`: **Pesajes y ERP** (1/2 mediciones, órdenes e inventario).
   - `Ctrl+4`: **CRM y Maestros** (clientes/proveedores, materiales, patentes).
   - `Ctrl+5`..`Ctrl+8`: **Grupos de Material**, **Análisis Proveedores ABC**, **Importador BD** y **Seguridad RBAC**.
3. **Menú contextual (`Clic derecho`):** Disponible en todas las grillas operacionales y árbol de grupos para acciones directas, copia de celdas y exportación selectiva a Excel.

---

## Capturas y Activos Visuales

<div align="center">
  <img src="installer/assets/cambiaso_wordmark.png" alt="Identidad Visual Corporativa Cambiaso Hnos. S.A.C." width="340" />
</div>

- La interfaz incorpora identidad corporativa Cambiaso embebida con cero dependencias externas (tema azul petróleo `#0B3C5D`, cabecera oscura `#0B253A`, acento cian `#0891B2`, dorado `#C9A46E`), escalado `PerMonitorV2` para pantallas estándar y High-DPI, gráficos vectoriales GDI+ (`DashboardChartControl`) y asistente de instalación HiDPI generados vía [AssetBuilder](installer/AssetBuilder/Program.cs).
- Las verificaciones geométricas STA y actas de auditoría visual se documentan en [PRUEBAS_QA.md](docs/PRUEBAS_QA.md) y [INFORME_AUDITORIA_Y_VALIDACION_v4.1.0.md](docs/evidencias/v4.1.0/INFORME_AUDITORIA_Y_VALIDACION_v4.1.0.md).

---

## Compilación y Pruebas desde Código Fuente

```powershell
# 1. Restaurar dependencias (.NET 10)
dotnet restore GestionScrap.sln

# 2. Compilar en Debug y Release (TreatWarningsAsErrors=true: 0 errores / 0 advertencias)
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers

# 3. Ejecutar la suite automatizada completa (35/35 pruebas xUnit)
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal

# 4. Empaquetar Release (WiX Toolset v5 MSI LZX High + Portable Single-File ZIP + checksums_sha256.txt)
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
```

---

## Versionado e Historial de Cambios

Este proyecto sigue **Versionado Semántico (`SemVer`)** centralizado en [Directory.Build.props](Directory.Build.props) y expuesto en runtime mediante [AppMetadata.cs](src/GestionScrap.Domain/AppMetadata.cs).

- **Versión actual:** `v5.2.0` (`AssemblyVersion` / `FileVersion`: `5.2.0.0`)
- **Resumen histórico:**
  - **`v5.2.0`:** Migración completa del instalador a **WiX Toolset v5 MSI** (`WixToolset.Sdk/5.0.2`), empaquetado `.NET 10 Single-File` sin satélites innecesarios con compresión sólida `LZX High` (`39,82 MiB` MSI / `46,87 MiB` Portable), instalación dual `perUserOrMachine` sin UAC por defecto, accesos directos y branding WiX Cambiaso.
  - **`v5.1.0`:** Promoción de **`Avance Recepción Scrap`** a Tab 0 principal + KPI dorado en `Resumen y Avance`, homogeneización completa de todos los exportados Excel (logo Cambiaso, `=SUM(...)`, Freeze Panes, `Landscape` y `DataBar`), pulido gráfico High-DPI de botones, iconos y gráficos, y distribución única **Zero Dependencias**.
  - **`v5.0.0`:** Plataforma unificada CRM, ERP, pesajes de 1/2 mediciones, flota, libro mayor de inventario, 9 segmentadores multi-selección y réplica completa **`Avance Recepción de Scrap`** en 4 hojas Excel con fórmulas y conciliación directa contra `WMDBSPC.GDB`.
  - **`v4.1.1` / `v4.1.0`:** Auditoría integral SQLite WAL, índices compuestos, `FileAppLogger` sanitizado, protección del último administrador y ajuste UI High-DPI.
  - **`v4.0.0`:** Migración base a `.NET 10 x64`, Inno Setup 7, comparativos YoY/MoM y trazabilidad Firebird/Access.

Consulte el detalle completo en [CHANGELOG.md](docs/CHANGELOG.md) y [Notas de Versión v5.2.0](docs/releases/README-v5.2.0.md).

---

## Documentación Técnica

- [Arquitectura del Sistema](docs/ARQUITECTURA.md) · [Modelo de Datos y Diccionario](docs/MODELO_DATOS_Y_DICCIONARIO.md) · [Manual Funcional](docs/MANUAL_FUNCIONAL.md)
- [Guía de Compilación](docs/COMPILACION.md) · [Guía de Despliegue](docs/DESPLIEGUE.md) · [Seguridad y RBAC](docs/SEGURIDAD.md) · [Pruebas QA](docs/PRUEBAS_QA.md)

---

## Créditos y Licencia

- **Organización:** **Cambiaso Hnos. S.A.C.** — División Scrap, Básculas y Logística Industrial.
- **Mantención y Desarrollo:** Área de Informática y Sistemas Operacionales ([barriagada666-collab/GESTION_SCRAP](https://github.com/barriagada666-collab/GESTION_SCRAP)).
- **Licencia:** Distribuido bajo licencia **[MIT](LICENSE)** — Copyright © 2026 **Cambiaso Hnos. S.A.C.**
