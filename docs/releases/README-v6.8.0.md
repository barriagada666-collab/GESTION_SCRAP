# Gestión de Scrap v6.8.0 + Subproyecto Firebird v1.4.0 — Pulido Corporativo UI, Cuadro de Pesos Ajustado y CRUD Clientes

**Fecha de publicación:** 09-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v7` + Firebird (`WMDBSPC.GDB` / `PWAREHOUSE.FDB`) · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`45/45` (`Gestión de Scrap`) + `9` pruebas locales/UI (`FirebirdTicketsDirecto v1.4.0`) exitosas** · QA silencioso `msiexec /i ... /qn` (verificación `FileVersion` `6.8.0.0` / `1.4.0.0` y desinstalación limpia en ambas aplicaciones)

---

## Novedades de `v6.8.0` (Principal) y `v1.4.0` (Subproyecto Firebird)

1. **Bloque de Pesos del Ticket Ajustado Dinámicamente + Bordes Corporativos:**
   - Medición exacta del ancho real de etiquetas y valores en kilogramos/toneladas para ceñir los bordes alrededor del texto y las cifras, eliminando el espacio lateral vacío y evitando colisiones (`7.020 kg` o `125.450 kg`).
   - Marco corporativo **Cambiaso** (`#0B3C5D` azul petróleo + acento dorado `#C9A46E` + divisor `#CBD5E1` + tablas `#0E608A`) manteniendo todos los títulos y cifras en negro `#000000` sobre fondo blanco; reparados también los textos `CANTIDAD DE FARDOS:` y `Página 1 de 1` en pantalla GDI+ y PDF.
2. **Logos, Iconografía, Botones y Bordes Uniformes en Toda la Interfaz:**
   - Eliminados todos los marcos negros planos `BorderStyle.FixedSingle` en ambas aplicaciones mediante `AppTheme.StyleCorporateCard` y `StyleCorporateGridHost`.
   - Realzado el wordmark dorado de Cambiaso en `SplashForm` sobre banda azul petróleo `#0B253A` y perfeccionado el trazo de iconos (`IconFactory`) y barras responsivas HiDPI (`BuildAutoWrapToolbar`) en `MainForm`, `TicketPdfModalDialog`, `DryRunConfirmDialog`, `EndpointsConfigDialog`, `QuickCatalogDialog` y `ConfirmDeleteTicketDialog`.
3. **Reparaciones Visuales y Usabilidad en CRUD de Clientes:**
   - [`ClientesCrudDialog`](../../subprojects/GESTION_TICKETS_FIREBIRD/src/FirebirdTickets.Desktop/Dialogs/ClientesCrudDialog.cs): Banner de modo activo (**Crear Nuevo** vs **Editando**), barra de búsqueda adaptable sin recortes de botones, tabla responsiva `Teléfono / Fax`, auditoría sin solapes `Ingr. por:` / `Modif. por:` y doble clic para aplicar en el ticket.
   - [`EntidadComercialDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/EntidadComercialDialog.cs), [`PesajeEditorDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/PesajeEditorDialog.cs) y [`CrmMaestrosControl`](../../src/GestionScrap.Desktop/Controls/CrmMaestrosControl.cs): Encabezado corporativo, botón **`Calc. DV`**, botón explícito **`Nuevo Cliente`** inline en pesajes y edición por doble clic en grilla CRM.

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.8.0_x64_SelfContained.msi` | `41.873.408` bytes (`39,93 MiB`) | `EF0F87811F00CDDAF1E61770C896E2E69F2FD4C7D1BBDA6949712CBCFA8A5036` |
| `GestionScrap_Portable_v6.8.0_win-x64.zip` | `49.305.804` bytes (`47,02 MiB`) | `5EEFFEE64D9CFB2A45E0E406944D231F5847A746673CB4257350A79F894B4DD1` |
| `FirebirdTicketsDirecto_Setup_v1.4.0_x64_SelfContained.msi` | `38.047.744` bytes (`36,29 MiB`) | `45B8DC956104E53C097FA890077F6851C8C762A13E770C8B3ACB75AE1511BE73` |
| `FirebirdTicketsDirecto_Portable_v1.4.0_win-x64.zip` | `44.784.652` bytes (`42,71 MiB`) | `A79D2D9153B73283BC93EDEDBAF736F2F52E40DDB67CFE53BD68123FDA221B1D` |
| `checksums_sha256.txt` | — | Sumas SHA-256 del paquete principal |
| `checksums_firebird_tickets_sha256.txt` | — | Sumas SHA-256 del subproyecto Firebird Directo |
| `README-v6.8.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.8.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.8.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.8.0_x64_SelfContained.msi /qn /norestart
```
