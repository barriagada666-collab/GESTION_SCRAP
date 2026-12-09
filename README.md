<div align="center">
  <img src="installer/assets/app_logo.png" alt="Cambiaso Gestión de Scrap Logo" width="120" />
  <h1>Cambiaso · Gestión de Scrap y Pesajes Industrial</h1>
  <p><strong>Suite corporativa autocontenida (.NET 10 WinForms x64 · Zero Dependencias) para gestión de scrap, pesajes industriales, control operacional y operación directa sobre bases de datos SQLite WAL y Firebird</strong></p>

  ![Version Principal](https://img.shields.io/badge/Principal-v6.7.0-0B3C5D?style=for-the-badge)
  ![Subproyecto Firebird](https://img.shields.io/badge/Subproyecto%20Firebird-v1.3.0-064E3B?style=for-the-badge)
  ![.NET 10](https://img.shields.io/badge/.NET-10.0%20WinForms%20x64-0E608A?style=for-the-badge&logo=dotnet)
  ![Self-Contained](https://img.shields.io/badge/Instalador-WiX%20v5%20Zero%20Dependencias-C9A46E?style=for-the-badge)
  ![Tests](https://img.shields.io/badge/Tests-45%2F45%20%2B%2010%2F10%20Passing-059669?style=for-the-badge)
  ![Warnings](https://img.shields.io/badge/Build-0%20Errors%20%7C%200%20Warnings-10B981?style=for-the-badge)
  ![License](https://img.shields.io/badge/License-MIT-475569?style=for-the-badge)
</div>

---

## Descripción General

Este repositorio consolida la suite de escritorio de **Cambiaso Hnos. S.A.C.** *(RUT `91.438.000-6`)* desarrollada en **.NET 10 (`C# 14` + Windows Forms `x64` `PerMonitorV2`)** y empaquetada sin dependencias externas (**WiX Toolset v5.0.2 MSI** con compresión `LZX High` + paquete **Portable Single-File**):

| Componente | Ruta en Repositorio | Versión | Propósito |
| :--- | :--- | :---: | :--- |
| **Gestión de Scrap** *(Proyecto Principal)* | [src/](src/) · [GestionScrap.sln](GestionScrap.sln) | **`v6.7.0`** | Plataforma integral de analítica de recepción de scrap, centro de informes multi-selección, CRM (`RUT`, `DV`, `Giro`, `Teléfono`, `Fax`, `Casilla` + sync Firebird), órdenes ERP, inventario, pesajes duales SQLite + Firebird, KPIs diarios (`Recepción / Mov. Interno / Despacho`), importador y seguridad RBAC. |
| **Tickets Firebird Directo** *(Subproyecto Paralelo)* | [subprojects/GESTION_TICKETS_FIREBIRD/](subprojects/GESTION_TICKETS_FIREBIRD/) | **`v1.3.0`** | Aplicación paralela autónoma de CRUD directo sobre bases Firebird remotas (`WMDBSPC.GDB` y `PWAREHOUSE.FDB`), clonación desde Folio modelo, **CRUD completo de Clientes (`DBCLIENTES` / `CLI_PROV`)**, tablero KPI diario de movimientos, verificación *Dry-Run (`ROLLBACK`)* y emisión PDF 1:1. |

---

## Características Principales

### 1. Proyecto Principal — Gestión de Scrap (`v6.7.0`)
- **Analítica Ejecutiva, Informes y KPIs Operativos Diarios (`Ctrl+1` .. `Ctrl+5`):**
  - **Resumen y Avance de Recepción de Scrap:** Selector por planta, **5 tarjetas KPI ejecutivas** (`RowStyles` High-DPI corregidos) + **franja operativa del día (`N° Tickets Hoy · Recepción`, `N° Hoy · Mov. Interno`, `N° Hoy · Despacho`, `Total Activos Hoy`)**, gráficos comparativos y exportación Excel nativa con **ClosedXML** (sin requerir Microsoft Office).
  - **Centro de Informes Empresariales y Pareto ABC:** Segmentadores dinámicos combinables, rankings ABC, análisis temporal YoY/MoM, conteos diarios de movimientos y árbol jerárquico CRUD de grupos de material.
- **Operación Comercial, Pesajes Duales, CRM Completo e Inventario (`Ctrl+5` .. `Ctrl+7`):**
  - Gestión de **pesajes de 1 y 2 mediciones** con sincronización bidireccional **SQLite WAL + Firebird** y avance coordinado de folios, previsualización con prueba previa transaccional (*Dry-Run*) antes de grabar, **creación rápida de Clientes directa desde el editor de pesajes**, libro mayor inmutable de inventario y franja diaria de movimientos en vivo.
  - **CRM Unificado por RUT + Sync Firebird (`SQLite v7`):** Registro único sin duplicados con validación Módulo 11, **`Fax`**, **`Casilla`**, giro, dirección, comuna, ciudad, teléfono, roles (`Cliente / Proveedor / Ambos`), **sincronización opcional directa hacia `DBCLIENTES` / `CLI_PROV` en Firebird** y Ficha 360°.
  - **Importador de Datos:** Sincronización e importación desde **Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`)** y **Access (`.mdb` / `.accdb`)** con comparación de diferencias vs SQLite, carga incremental o limpieza desde cero.
- **Seguridad y Auditoría (`Ctrl+8`):** Perfiles RBAC configurables, cifrado de credenciales locales con Windows DPAPI (`%LocalAppData%\GestionScrap\settings.json`), bitácora de auditoría e integridad SQLite.

### 2. Subproyecto Paralelo — Tickets Firebird Directo (`v1.3.0`)
- **Operación Remota Independiente (`subprojects/GESTION_TICKETS_FIREBIRD/`):** Conecta directamente por TCP/IP a servidores Firebird sin depender de SQLite ni intervenir la aplicación principal.
- **Tablero KPI Corregido (`4x2`) + Movimientos de Hoy:** Muestra en vivo el estado de conexión, tickets en vista, tránsito en `DBTRANSITO`, próximo folio libre, anulados y conteo diario vivo (**`N° Tickets Hoy · Recepción`**, **`N° Hoy · Mov. Interno`** y **`N° Hoy · Despacho`**).
- **CRUD Completo de Clientes Directo en Firebird (`ClientesCrudDialog`):** Alta, búsqueda, edición y eliminación protegida contra `DBCLIENTES` (`WMDBSPC.GDB`) y `CLI_PROV` (`PWAREHOUSE.FDB`) con **RUT + Dígito Verificador automático**, **Nombre**, **Giro**, **Dirección**, **Ciudad**, **Comuna**, **Teléfono**, **Fax**, **Casilla** y trazabilidad **`Ingr. por` / `Modif. por`**.
- **Clonación por Folio Modelo y CRUD Completo de Tickets:** Carga cualquier folio existente como plantilla para emitir el siguiente ticket correlativo libre (`DBFOLIOS` / `PARAMETROS`), permite completar tickets en tránsito (`DBTRANSITO` → `DBPESAJES`), modificar, anular/reactivar y eliminar tickets con confirmación previa y prueba *Dry-Run (`ROLLBACK`)*.

### 3. Ticket de Pesaje PDF Estándar Corporativo (Universal)
- **Encabezado Unificado:** Emite todos los comprobantes con **Cambiaso Hnos. S.A.C. · `RUT: 91.438.000-6`**, logotipo embebido, folio y tipo/estado del pesaje.
- **Diseño Limpio de Comprobante:** Omite campo Transportista; presenta **Cantidad de Fardos** y **Guía de Despacho** por separado uno al lado del otro; renderiza **Peso Bruto**, **Peso Tara** y **Peso Neto** en **columna vertical con marco negro sobre fondo blanco, textos y valores en negro centrados y cercanos** (`Peso Neto` ampliado y enmarcado).
- **Checkboxes Universales y Búsqueda Global:** Barra persistente para activar o desactivar secciones visibles del ticket PDF/visual antes de previsualizar, imprimir o exportar, con buscador rápido por Folio (`Ctrl+B` / `Ctrl+T`), menú contextual en grillas y visor PDF 1.4 vectorial nativo sin dependencias externas.
- **Conexión Predeterminada:** Configurado inicialmente en **`Santiago / Bodega Vicky (placilla2)`**.

---

## Estructura del Repositorio

```text
GESTION_SCRAP/
├── GestionScrap.sln                        # Solución principal (.NET 10)
├── src/                                    # Capas Domain, Application, Infrastructure y Desktop
├── tests/                                  # Suite xUnit principal (Unit, Integration, UI STA, Stress)
├── installer/                              # AssetBuilder y empaquetador WiX Toolset v5
├── subprojects/
│   └── GESTION_TICKETS_FIREBIRD/           # Subproyecto paralelo Firebird Directo (sln, src, tests, MSI)
├── scripts/                                # Pipelines de compilación y empaquetado Build-Release.ps1
├── docs/                                   # Documentación técnica, funcional, despliegue y evidencias
└── Instalador/                             # Artefactos compilados localmente (MSI, Portable ZIP, SHA-256)
```

---

## Requisitos

| Componente | Uso Final (Instalador / Portable) | Compilación desde Código Fuente |
| :--- | :--- | :--- |
| **Sistema Operativo** | Windows 10 / Windows 11 (`x64`) | Windows 10 / Windows 11 (`x64`) |
| **Runtime `.NET`** | **Incluido (Zero Dependencias)** | **.NET 10 SDK (`10.0.100+`)** |
| **Microsoft Office** | No requerido | No requerido |
| **Instalador** | — | **WiX Toolset v5 (`5.0.2` vía NuGet)** |
| **Importación Access** *(opcional)* | Access Database Engine (`ACE.OLEDB`) solo al leer `.mdb`/`.accdb` | Access Database Engine |

---

## Compilación, Pruebas y Empaquetado

```powershell
# --- Proyecto Principal (Gestión de Scrap v6.7.0) ---
dotnet restore GestionScrap.sln
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1

# --- Subproyecto Paralelo (Tickets Firebird Directo v1.3.0) ---
Push-Location subprojects\GESTION_TICKETS_FIREBIRD
dotnet restore FirebirdTicketsDirecto.sln
dotnet build FirebirdTicketsDirecto.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build FirebirdTicketsDirecto.sln -c Release --no-restore --no-incremental --disable-build-servers
dotnet test FirebirdTicketsDirecto.sln -c Release --no-build --disable-build-servers --verbosity normal
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
Pop-Location
```

---

## Instalación y Releases

Descargue los paquetes compilados desde **[GitHub Releases](https://github.com/barriagada666-collab/GESTION_SCRAP/releases/latest)**:

| Aplicación | Instalador WiX v5 MSI (`x64 Zero Dependencias`) | Paquete Portable (`win-x64`) |
| :--- | :--- | :--- |
| **Gestión de Scrap (`v6.7.0`)** | `GestionScrap_Setup_v6.7.0_x64_SelfContained.msi` (`39,93 MiB`) | `GestionScrap_Portable_v6.7.0_win-x64.zip` (`47,02 MiB`) |
| **Tickets Firebird Directo (`v1.3.0`)** | `FirebirdTicketsDirecto_Setup_v1.3.0_x64_SelfContained.msi` (`36,30 MiB`) | `FirebirdTicketsDirecto_Portable_v1.3.0_win-x64.zip` (`42,71 MiB`) |

```cmd
:: Instalación silenciosa para usuario actual (conserva datos y configuración locales)
msiexec /i GestionScrap_Setup_v6.7.0_x64_SelfContained.msi /qn /norestart

:: Desinstalación silenciosa
msiexec /x GestionScrap_Setup_v6.7.0_x64_SelfContained.msi /qn /norestart
```

---

## Documentación Técnica y Versionado

- **Versiones actuales:** Principal **`v6.7.0`** (`6.7.0.0`) · Subproyecto Firebird **`v1.3.0`** (`1.3.0.0`)
- [Notas de Versión v6.7.0](docs/releases/README-v6.7.0.md) · [Historial de Cambios](docs/CHANGELOG.md)
- [Arquitectura del Sistema](docs/ARQUITECTURA.md) · [Modelo de Datos y Diccionario](docs/MODELO_DATOS_Y_DICCIONARIO.md) · [Manual Funcional](docs/MANUAL_FUNCIONAL.md)
- [Guía de Compilación](docs/COMPILACION.md) · [Guía de Despliegue](docs/DESPLIEGUE.md) · [Seguridad RBAC](docs/SEGURIDAD.md) · [Pruebas QA](docs/PRUEBAS_QA.md)

---

## Créditos y Licencia

- **Organización:** Cambiaso Hnos. S.A.C. — Sistemas y Logística Industrial ([barriagada666-collab/GESTION_SCRAP](https://github.com/barriagada666-collab/GESTION_SCRAP)).
- **Licencia:** MIT — Copyright © 2026 Cambiaso Hnos. S.A.C.
