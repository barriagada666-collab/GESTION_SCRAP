# Gestión de Scrap v6.3.0 — Ticket de Pesaje PDF sin Dependencias, Previsualizador Integrado, Buscador Global por Folio y Acceso Universal

**Fecha de publicación:** 02-12-2026  
**Plataforma:** Windows 10 / Windows 11 x64 · `.NET 10` (`C# 14` + WinForms `PerMonitorV2` Single-File) · SQLite WAL `v6` · WiX Toolset v5 (`5.0.2` MS-RL)  
**Calidad verificada:** `0` errores · `0` advertencias · `0` supresiones · **`42/42` pruebas `xUnit` exitosas** · QA silencioso `msiexec /i ... /qn` (`FileVersion = 6.3.0.0`, arranque real de app instalada/portable y desinstalación limpia)

---

## Novedades de `v6.3.0`

1. **Ticket de Pesaje Comercial PDF Vectorial con Zero Dependencias ([`PdfTicketExportService`](../../src/GestionScrap.Infrastructure/Export/PdfTicketExportService.cs)):**
   - Generación binaria PDF 1.4 nativa 100 % en `.NET 10` (`ZLibStream` `FlateDecode`, `Windows-1252` octal y logotipo Cambiaso embebido vía decodificador PNG RGB + `/SMask`), sin paquetes externos ni Office/Acrobat instalados.
   - Layout corporativo fiel al comprobante de báscula: cabecera **`TICKET DE PESAJE COMERCIAL`**, **`N° Folio`** (preservando ceros iniciales), **`PATENTE / ACOPLADO`**, **`CLIENTE`**, **`PRODUCTO`**, **`TRANSPORTISTA`**, **`CANTIDAD DE FARDOS`** / **`GUÍA`**, tarjeta oscura de alto contraste **`PESO BRUTO / PESO TARA / PESO NETO`**, **`ENTRADA A PLANTA / SALIDA DE PLANTA`**, **`OBSERVACIONES`**, líneas de firma y pie institucional.
2. **Previsualizador In-App + Buscador por Folio + Impresión Nativa ([`TicketPesajePreviewDialog`](../../src/GestionScrap.Desktop/Forms/Dialogs/TicketPesajePreviewDialog.cs)):**
   - Renderizado GDI+ 1:1 integrado dentro de la aplicación (`TicketPesajeVisualRenderer`) con controles de zoom (`+`, `-`, `Ajustar`, `Ctrl + Rueda`), búsqueda global por Folio, filtro por planta, selector de coincidencias múltiples, guardado **`Guardar PDF...`** (con registro **`TICKET_PDF_EXPORTADO`** en `audit_log`), impresión nativa de Windows (`PrintDocument`) y botón **`Abrir PDF`**.
3. **Búsqueda por Folio y Apertura de Ticket PDF en Todo el Sistema (`MainForm` + Todos los Módulos):**
   - Barra superior global de `MainForm` con buscador **`Folio:` (`Ctrl+B`)** y botón **`Ticket PDF` (`Ctrl+T`)**.
   - Botón dedicado **`Ticket PDF`**, menú contextual con **clic derecho** y doble clic en grillas de pesajes en **todos los 8 módulos** (`Resumen y Avance`, `Informes Pesajes`, `Análisis Proveedores`, `Grupos de Material`, `Pesajes y ERP`, `CRM y Maestros`, `Importador BD`, `Seguridad y Perfiles`), además del botón **`Ver Ticket PDF`** dentro de `PesajeEditorDialog`.
4. **Migración SQLite `v6` (`idx_pesajes_folio_global` y `idx_pesajes_folio_codigo`):**
   - Índices dedicados para consultas rápidas globales por Folio numérico o código alfanumérico desde cualquier módulo (`SearchPesajesByFolioAsync`).

---

## Artefactos Oficiales y Verificación SHA-256

| Archivo | Tamaño | SHA-256 |
| :--- | ---: | :--- |
| `GestionScrap_Setup_v6.3.0_x64_SelfContained.msi` | `41.824.256` bytes (`39,89 MiB`) | `F93F5FF7A97BEC98BF5FAA11339FF2101414C5EC61435E068453EB32E4392BC9` |
| `GestionScrap_Portable_v6.3.0_win-x64.zip` | `49.238.594` bytes (`46,96 MiB`) | `E45D3DFCFE27D88B318B31ED9B4C591D939CA14F5754C8106C16A41DF0574057` |
| `checksums_sha256.txt` | `223` bytes | Verificación SHA-256 de ambos artefactos autocontenidos |
| `README-v6.3.0.md` | — | Notas de versión oficiales |

### Verificación e Instalación Silenciosa (`msiexec`)

```cmd
:: Instalación por usuario (sin UAC, conserva base SQLite existente)
msiexec /i GestionScrap_Setup_v6.3.0_x64_SelfContained.msi /qn /norestart

:: Instalación corporativa para toda la estación (GPO / administrador)
msiexec /i GestionScrap_Setup_v6.3.0_x64_SelfContained.msi ALLUSERS=1 /qn /norestart

:: Desinstalación limpia
msiexec /x GestionScrap_Setup_v6.3.0_x64_SelfContained.msi /qn /norestart
```
