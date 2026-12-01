# Gestión de Scrap v5.1.0 — Avance de Recepción en Primer Plano, Exportados Excel Homogeneizados y Pulido UI/UX

**Fecha de publicación:** 01-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2`) · SQLite WAL `v3` · Inno Setup `7.1.1`  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`35/35` pruebas `xUnit` exitosas** · QA silencioso (`FileVersion = 5.1.0.0`) e inspección visual High-DPI aprobados

---

## Novedades de `v5.1.0`

1. **Avance de Recepción de Scrap en Plano Principal (`Ctrl+1`):**
   - **`Avance Recepción Scrap`** pasa a ser **Tab 0** por defecto dentro de **Resumen y Avance**, acompañada de la tarjeta KPI dorada superior **`AVANCE SCRAP (TIPO 1)`** (Corte, Mes Ant. y Procesadora Giaier SpA) y acceso directo a **`Mes Anterior`**, **`Corte a Ayer`** y **`Exportar Avance Scrap (.xlsx)`**.
2. **Todos los Exportados Excel Homogeneizados (`ClosedXmlExcelExportService`):**
   - `Resumen Ejecutivo`, `Grupos Material`, `Pareto Proveedores`, `Control Importaciones`, `Bitácora de Auditoría` y `Reporte Personalizado / Enterprise / Grillas` incorporan logotipo corporativo Cambiaso embebido, fórmulas nativas (`=SUM(...)`, `=COUNTA(...)`, porcentajes dinámicos), filas inmovilizadas (`FreezeRows`), ajuste `Landscape` (`FitToPages(1, 0)`) y barras de datos `DataBar`.
   - Recálculo validado con `ClosedXML.RecalculateAllFormulas()` en la suite automatizada.
3. **Pulido Gráfico, Iconografía y Espaciado (`WinForms PerMonitorV2`):**
   - Mayor separación entre iconos y texto en botones y barra lateral, iconos vectoriales rediseñados (`Excel` estilo planilla y `Dashboard`), bordes y rieles limpios en gráficos `Area`, `HorizontalBars` (6 categorías visibles) y `Donut`, y pestañas ajustadas sin recortes ni scroll horizontal a `1180x720` y `1380x840`.
   - Subtítulos actualizados en `SplashForm`, `LoginForm`, `MainForm` y activos gráficos `v5.1.0`.
4. **Distribución Única Zero Dependencias:**
   - Únicamente instalador `SelfContained` (Inno Setup 7) y paquete `Portable ZIP` autocontenido para Windows x64.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v5.1.0_x64_SelfContained.exe` | 40.197.423 bytes | `CB4F00FEFEB0F09D5C68EFD948A2E2CAEC9A8241C27C715BF3D82A68C8467E64` |
| `GestionScrap_Portable_v5.1.0_win-x64.zip` | 56.953.650 bytes | `6C24CD29CD43B8D9640BD3888FF5D0045CEC4B6DA90FFAB9CE4B12E32ABD8E9C` |
| `checksums_sha256.txt` | — | Verificación SHA-256 de los 2 artefactos autocontenidos |
| `README-v5.1.0.md` | — | Notas de versión oficiales |

### Verificación en PowerShell

```powershell
Get-FileHash .\GestionScrap_Setup_v5.1.0_x64_SelfContained.exe -Algorithm SHA256
```

### Instalación Silenciosa

```cmd
GestionScrap_Setup_v5.1.0_x64_SelfContained.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER
```

> **Continuidad de datos:** La actualización desde cualquier versión `v4.x` o `v5.0.0` conserva intacta la base de datos en `%LocalAppData%\GestionScrap\gestion_scrap.db` y aplica las migraciones automáticamente.
