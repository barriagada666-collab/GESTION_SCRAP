<div align="center">
  <img src="installer/assets/app_logo.png" alt="Cambiaso Gestión de Scrap Logo" width="120" />
  <h1>Cambiaso · Gestión de Scrap y Pesajes Industrial</h1>
  <p><strong>Suite corporativa autocontenida (.NET 11 WinForms x64 · Zero Dependencias) para gestión de scrap, pesajes industriales, control operacional y operación directa sobre bases de datos SQLite WAL y Firebird</strong></p>

[![CI](https://img.shields.io/github/actions/workflow/status/barriagada666-collab/GESTION_SCRAP/ci.yml?branch=main&label=CI&logo=github&style=for-the-badge&labelColor=24292f)](https://github.com/barriagada666-collab/GESTION_SCRAP/actions/workflows/ci.yml) ![Version Principal](https://img.shields.io/badge/Principal-v7.0.2-8b5cf6?style=for-the-badge&labelColor=4c1d95&logoColor=white) ![Subproyecto Firebird](https://img.shields.io/badge/Subproyecto%20Firebird-v2.0.1-0d9488?style=for-the-badge&labelColor=115e59&logoColor=white) ![.NET 11](https://img.shields.io/badge/.NET-11.0%20WinForms%20x64-512bd4?style=for-the-badge&labelColor=2d1b69&logo=dotnet&logoColor=white) ![Self-Contained](https://img.shields.io/badge/Instalador-WiX%20v7.0.1%20Zero%20Dependencias-0891b2?style=for-the-badge&labelColor=164e63&logoColor=white) [![SQLite](https://img.shields.io/badge/SQLite-0d9488?style=for-the-badge&labelColor=115e59&logo=sqlite&logoColor=white)](https://github.com/barriagada666-collab) [![Plataformas](https://img.shields.io/badge/Plataformas-Windows-f97316?style=for-the-badge&logoColor=white&labelColor=9a3412)](https://github.com/barriagada666-collab) ![License](https://img.shields.io/badge/License-MIT-ca8a04?style=for-the-badge&labelColor=713f12&logoColor=white) ![Tests](https://img.shields.io/badge/Tests-49%2F49%20%2B%2012%2F12%20Passing-059669?style=for-the-badge&labelColor=064e3b&logoColor=white) ![Warnings](https://img.shields.io/badge/Build-0%20Errors%20%7C%200%20Warnings-10b981?style=for-the-badge&labelColor=065f46&logoColor=white)
</div>

---

## Descripción General

Este repositorio consolida la suite de escritorio de **Cambiaso Hnos. S.A.C.** *(RUT `91.438.000-6`)* desarrollada en **.NET 11 (`C# 15` + Windows Forms `x64` `PerMonitorV2`)** y empaquetada sin dependencias externas (**WiX Toolset v7.0.1 MSI** con compresión máxima `LZX High` + paquete **Portable Single-File `SmallestSize`**):

| Componente | Ruta en Repositorio | Versión | Propósito |
| :--- | :--- | :---: | :--- |
| **Gestión de Scrap** *(Proyecto Principal)* | [src/](src/) · [GestionScrap.sln](GestionScrap.sln) | **`v7.0.2`** | Plataforma integral priorizada en **`INFORMES Y ESTADÍSTICAS`**: generación oficial **`AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA`** (`.xlsx` 4 hojas y `.pdf` ejecutivo multipágina con corte calendario `Hoy - 1 Día`), comparativo `Año Ant.` interanual exacto, auditoría de integridad documental, centro de informes multi-selección, CRM (`RUT`, `DV`, `Giro`, `Teléfono`, `Fax`, `Casilla` + sync Firebird), ERP, inventario, pesajes duales SQLite + Firebird (`ESTADOMOP='0'`), KPIs diarios, importador y seguridad RBAC. |
| **Tickets Firebird Directo** *(Subproyecto Paralelo)* | [subprojects/GESTION_TICKETS_FIREBIRD/](subprojects/GESTION_TICKETS_FIREBIRD/) | **`v2.0.1`** | Aplicación paralela autónoma de CRUD directo sobre bases Firebird remotas (`WMDBSPC.GDB` y `PWAREHOUSE.FDB`), clonación desde Folio modelo con confirmación visual en color (`TicketOperationResultDialog`), **CRUD completo de Clientes (`DBCLIENTES` / `CLI_PROV`)**, compatibilidad `WMGestion – WeightMaster`, tablero KPI diario, verificación *Dry-Run (`ROLLBACK`)*, interfaz HiDPI y emisión PDF 1:1. |

---

## Características Principales

### 1. Proyecto Principal — Gestión de Scrap (`v7.0.2`)
- **Analítica Ejecutiva, Informes Prioritarios y Avance Oficial (`Ctrl+1` .. `Ctrl+4`):**
  - **Menú Reorganizado con Prioridad en `INFORMES Y ESTADÍSTICAS` y Botón Directo `Avance Scrap`:** Navegación estructurada en `INFORMES Y ESTADÍSTICAS (PRIORITARIO)`, `RECEPCIÓN, TICKETS Y ERP`, `MAESTROS Y SINCRONIZACIÓN` y `ADMINISTRACIÓN Y SISTEMA`, además de accesos rápidos internos en **Resumen y Avance**.
  - **Avance Oficial de Recepción de Scrap (`AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA`):** Corte calendario automático **`Hoy - 1 Día`** (con cambios de mes/año bisiestos), reconciliación exacta en Excel 4 hojas (sin columnas obsoletas ni celdas huérfanas, `Año Ant.` sobre el mismo mes calendario anterior y columna `Mes Anterior` real en `RESUMEN DE COMPRAS`) + exportación nativa PDF multipágina (`PdfAvanceExportService`) + auditoría de registros observados (`AuditPesajesIntegrity` sin alterar datos históricos).
  - **Resumen, KPIs Operativos Diarios y Centro de Informes (`Ctrl+1`, `Ctrl+2`):** Selector por planta, **5 tarjetas KPI ejecutivas** (`RowStyles` High-DPI corregidos) + **franja operativa del día (`N° Tickets Hoy · Recepción`, `N° Hoy · Mov. Interno`, `N° Hoy · Despacho`, `Total Activos Hoy`)**, gráficos comparativos y exportación Excel nativa con **ClosedXML** (sin requerir Microsoft Office).
  - **Centro de Informes Empresariales y Pareto ABC:** Segmentadores dinámicos combinables, rankings ABC, análisis temporal YoY/MoM, conteos diarios de movimientos y árbol jerárquico CRUD de grupos de material.
- **Operación Comercial, Pesajes Duales, CRM Completo e Inventario (`Ctrl+5` .. `Ctrl+7`):**
  - Gestión de **pesajes de 1 y 2 mediciones** con sincronización bidireccional **SQLite WAL + Firebird** y avance coordinado de folios, previsualización con prueba previa transaccional (*Dry-Run*) antes de grabar, **botón `Nuevo Cliente` inline directo desde el editor de pesajes**, libro mayor inmutable de inventario y franja diaria de movimientos en vivo.
  - **CRM Unificado por RUT + Sync Firebird (`SQLite v7`):** Registro único sin duplicados con botón **`Calc. DV`** (Módulo 11), **`Fax`**, **`Casilla`**, giro, dirección, comuna, ciudad, teléfono, roles (`Cliente / Proveedor / Ambos`), **sincronización opcional directa hacia `DBCLIENTES` / `CLI_PROV` en Firebird**, cabecera corporativa unificada, doble clic para editar y Ficha 360°.
  - **Importador de Datos:** Sincronización e importación desde **Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`)** y **Access (`.mdb` / `.accdb`)** con comparación de diferencias vs SQLite, carga incremental o limpieza desde cero.
- **Seguridad y Auditoría (`Ctrl+8`):** Perfiles RBAC configurables, cifrado de credenciales locales con Windows DPAPI (`%LocalAppData%\GestionScrap\settings.json`), bitácora de auditoría e integridad SQLite.

### 2. Subproyecto Paralelo — Tickets Firebird Directo (`v2.0.1`)
- **Operación Remota Independiente (`subprojects/GESTION_TICKETS_FIREBIRD/`):** Conecta directamente por TCP/IP a servidores Firebird sin depender de SQLite ni intervenir la aplicación principal.
- **Interfaz Corporativa Responsiva (`4x2` KPIs + Auto-Wrap HiDPI):** Encabezado en 2 niveles sin recortes en resolución mínima, barras autoajustables de filtros/acciones/previsualización (`Alejar`, `Ajustar`, `Acercar`), tarjetas corporativas con bordes institucionales (`#CBD5E1` / `#0E608A`) y **conteo diario vivo (`N° Tickets Hoy · Recepción`, `N° Hoy · Mov. Interno`, `N° Hoy · Despacho`)**.
- **CRUD Completo de Clientes Directo en Firebird (`ClientesCrudDialog`):** Banner de modo activo (**Crear Nuevo** en esmeralda / **Editando** en azul), buscador responsivo sin recortes, tabla `Teléfono / Fax` adaptable, auditoría ordenada **`Ingr. por:` / `Modif. por:`** (`DBUSUARIOS`), cálculo automático **`Calc. DV`** y eliminación protegida contra `DBCLIENTES` / `CLI_PROV`.
- **Clonación por Folio Modelo, Confirmación Visual en Color y CRUD Completo de Tickets:** Carga cualquier folio existente como plantilla para emitir el siguiente ticket correlativo libre (`DBFOLIOS` / `PARAMETROS`), confirma la grabación con diálogo en color (`TicketOperationResultDialog`: **N° Folio creado**, **Folio modelo origen**, **BD/planta/tabla Firebird** y acceso directo PDF), permite completar tickets en tránsito (`DBTRANSITO` → `DBPESAJES`), modificar, anular/reactivar y eliminar tickets con confirmación previa y prueba *Dry-Run (`ROLLBACK`)*.

### 3. Ticket de Pesaje PDF Estándar Corporativo (Universal)
- **Encabezado e Identidad Visual Corporativa Cambiaso:** Emite todos los comprobantes con **Cambiaso Hnos. S.A.C. · `RUT: 91.438.000-6`**, logotipo wordmark optimizado (`SplashForm` en contraste petróleo `#0B253A` y tickets), folio y tipo/estado del pesaje.
- **Cuadro de Pesos Dinámico Ajustado al Texto y Números:** Omite campo Transportista; presenta **`CANTIDAD DE FARDOS:`** y **`GUÍA DE DESPACHO:`** por separado uno al lado del otro sin truncamientos; y renderiza **`PESO BRUTO`**, **`PESO TARA`** y **`PESO NETO`** en columna vertical dentro de un **marco corporativo azul petróleo `#0B3C5D` + acento dorado `#C9A46E` cuyo ancho se ajusta dinámicamente al tamaño real del texto y las cifras en negro `#000000`**, evitando espacios muertos excesivos y garantizando separación limpia incluso en cifras grandes (`125.450 kg`).
- **Checkboxes Universales y Búsqueda Global:** Barra persistente para activar o desactivar secciones visibles del ticket PDF/visual antes de previsualizar, imprimir o exportar, con buscador rápido por Folio (`Ctrl+B` / `Ctrl+T`), menú contextual en grillas y visor PDF 1.4 vectorial nativo sin dependencias externas.
- **Conexión Predeterminada:** Configurado inicialmente en **`Santiago / Bodega Vicky (placilla2)`**.

---

## Estructura del Repositorio

```text
GESTION_SCRAP/
├── GestionScrap.sln                        # Solución principal (.NET 11)
├── src/                                    # Capas Domain, Application, Infrastructure y Desktop
├── tests/                                  # Suite xUnit principal (Unit, Integration, UI STA, Stress)
├── installer/                              # AssetBuilder y empaquetador WiX Toolset v7.0.1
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
| **Runtime `.NET`** | **Incluido (Zero Dependencias)** | **.NET 11 SDK (`11.0.101+`)** |
| **Microsoft Office** | No requerido | No requerido |
| **Instalador** | — | **WiX Toolset v7 (`7.0.1` vía NuGet)** |
| **Importación Access** *(opcional)* | Access Database Engine (`ACE.OLEDB`) solo al leer `.mdb`/`.accdb` | Access Database Engine |

---

## Compilación, Pruebas y Empaquetado

```powershell
# --- Proyecto Principal (Gestión de Scrap v7.0.2) ---
dotnet restore GestionScrap.sln
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Release.ps1

# --- Subproyecto Paralelo (Tickets Firebird Directo v2.0.1) ---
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

| Aplicación | Instalador WiX v7.0.1 MSI (`x64 Zero Dependencias`) | Paquete Portable (`win-x64`) |
| :--- | :--- | :--- |
| **Gestión de Scrap (`v7.0.2`)** | `GestionScrap_Setup_v7.0.2_x64_SelfContained.msi` (`42,06 MiB`) | `GestionScrap_Portable_v7.0.2_win-x64.zip` (`49,48 MiB`) |
| **Tickets Firebird Directo (`v2.0.1`)** | `FirebirdTicketsDirecto_Setup_v2.0.1_x64_SelfContained.msi` (`38,39 MiB`) | `FirebirdTicketsDirecto_Portable_v2.0.1_win-x64.zip` (`45,21 MiB`) |

```cmd
:: Instalación silenciosa para usuario actual (conserva datos y configuración locales)
msiexec /i GestionScrap_Setup_v7.0.2_x64_SelfContained.msi /qn /norestart

:: Desinstalación silenciosa
msiexec /x GestionScrap_Setup_v7.0.2_x64_SelfContained.msi /qn /norestart
```

---

## Documentación Técnica y Versionado

- **Versiones actuales:** Principal **`v7.0.2`** (`7.0.2.0`) · Subproyecto Firebird **`v2.0.1`** (`2.0.1.0`)
- [Notas de Versión v7.0.2](docs/releases/README-v7.0.2.md) · [Historial de Cambios](docs/CHANGELOG.md)
- [Arquitectura del Sistema](docs/ARQUITECTURA.md) · [Modelo de Datos y Diccionario](docs/MODELO_DATOS_Y_DICCIONARIO.md) · [Manual Funcional](docs/MANUAL_FUNCIONAL.md)
- [Guía de Compilación](docs/COMPILACION.md) · [Guía de Despliegue](docs/DESPLIEGUE.md) · [Seguridad RBAC](docs/SEGURIDAD.md) · [Pruebas QA](docs/PRUEBAS_QA.md)

---

## Créditos y Licencia

- **Organización:** Cambiaso Hnos. S.A.C. — Sistemas y Logística Industrial ([barriagada666-collab/GESTION_SCRAP](https://github.com/barriagada666-collab/GESTION_SCRAP)).
- **Licencia:** MIT — Copyright © 2026 Cambiaso Hnos. S.A.C.
