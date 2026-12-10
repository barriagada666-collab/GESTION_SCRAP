# Procedimiento de Respaldo, Optimización Segura y Recuperación — `PLACILLA2` (`WMDBSPC.GDB`)

## 1. Respaldo Verificado Actual

Se generó y validó mediante restauración completa (`gbak -rep`) y verificación estructural (`gfix -v -full`) una copia íntegra de `PLACILLA2`:

- **Archivo de respaldo (`gbak`)**: `backups\PLACILLA2_WMDBSPC_respaldo_verificado.fbk` (`1.306.112` bytes)
- **Integridad comprobada**: `gfix -v -full` -> código de salida `0` sobre copia restaurada (`ODS 11.2`, `Page size 4096`).

---

## 2. Comandos Operativos de Respaldo y Restauración

### Tomar respaldo en línea sin detener operaciones (`gbak`)
```powershell
& "C:\Program Files\Firebird\Firebird_2_5\bin\gbak.exe" -b -v `
  -user $env:FB_USER -password $env:FB_PASSWORD `
  "<SERVIDOR_FIREBIRD>:C:\bdwm\placilla2\WMDBSPC.GDB" `
  "C:\Respaldos\PLACILLA2_$(Get-Date -Format 'yyyyMMdd_HHmm').fbk"
```

### Verificar respaldo restaurando en copia aislada de prueba
```powershell
$fbBin = "C:\Program Files\Firebird\Firebird_2_5\bin"
& "$fbBin\gbak.exe" -rep -v -p 8192 -user $env:FB_USER -password $env:FB_PASSWORD `
  "C:\Respaldos\PLACILLA2.fbk" "127.0.0.1:C:\Temp\PLACILLA2_VERIFY.FDB"
& "$fbBin\gfix.exe" -v -full -user $env:FB_USER -password $env:FB_PASSWORD "127.0.0.1:C:\Temp\PLACILLA2_VERIFY.FDB"
```

---

## 3. Procedimiento Seguro de Recuperación ante Desastre (Producción `192.168.2.56`)

1. Cerrar `WMGestion.exe`, `WeighMaster.exe`, `FirebirdTicketsDirecto.exe` y `GestionScrap.exe` en todas las estaciones.
2. En el servidor Firebird de planta, poner la base en apagado controlado o respaldar el `.GDB` actual renombrándolo (`WMDBSPC_PRE_RECUPERACION.GDB`):
   ```powershell
   & "C:\Program Files\Firebird\Firebird_2_5\bin\gfix.exe" -shut -force 10 `
     -user $env:FB_USER -password $env:FB_PASSWORD "C:\bdwm\placilla2\WMDBSPC.GDB"
   ```
3. Renombrar `C:\bdwm\placilla2\WMDBSPC.GDB` a `WMDBSPC_PRE_RECUPERACION.GDB` (nunca sobreescribir el original sin copia previa).
4. Restaurar el `.fbk` verificado (actualiza automáticamente a ODS `11.2` y `Page size 8192`, resolviendo también la brecha de `OIT` y desbloqueando estadísticas modernas):
   ```powershell
   & "C:\Program Files\Firebird\Firebird_2_5\bin\gbak.exe" -c -v -p 8192 `
     -user $env:FB_USER -password $env:FB_PASSWORD `
     "C:\Respaldos\PLACILLA2.fbk" "C:\bdwm\placilla2\WMDBSPC.GDB"
   ```
5. Ejecutar validación estructural y llevar base a modo en línea:
   ```powershell
   & "C:\Program Files\Firebird\Firebird_2_5\bin\gfix.exe" -v -full -user $env:FB_USER -password $env:FB_PASSWORD "C:\bdwm\placilla2\WMDBSPC.GDB"
   & "C:\Program Files\Firebird\Firebird_2_5\bin\gfix.exe" -online -user $env:FB_USER -password $env:FB_PASSWORD "C:\bdwm\placilla2\WMDBSPC.GDB"
   ```
6. Abrir `WMGestion.exe` y `Tickets Firebird Directo` y confirmar visualización del último folio.

---

## 4. Aplicación y Reversión de Índices de Rendimiento (Ventana de Mantenimiento)

- **Aplicar índices** (tras tomar respaldo `gbak`):
  ```powershell
  & "C:\Program Files\Firebird\Firebird_2_5\bin\isql.exe" `
    -user $env:FB_USER -password $env:FB_PASSWORD "<SERVIDOR_FIREBIRD>:C:\bdwm\placilla2\WMDBSPC.GDB" `
    -i "docs\optimize_placilla2_indexes.sql"
  ```
- **Revertir índices** (sin afectar tablas ni registros):
  ```powershell
  & "C:\Program Files\Firebird\Firebird_2_5\bin\isql.exe" `
    -user $env:FB_USER -password $env:FB_PASSWORD "<SERVIDOR_FIREBIRD>:C:\bdwm\placilla2\WMDBSPC.GDB" `
    -i "docs\rollback_placilla2_indexes.sql"
  ```
- **Mantenimiento de brecha de transacciones (`OIT`)**: ejecutar `gfix -sweep` en horario sin pesajes para reducir acumulación de versiones antiguas en disco.
