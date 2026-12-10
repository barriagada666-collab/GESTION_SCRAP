/* ============================================================================
 * PLACILLA2 (WMDBSPC.GDB) - Optimización segura de índices secundarios
 * Propósito : Eliminar lecturas secuenciales (NATURAL) y ordenamientos (SORT)
 *             en WMGestion.exe / WeighMaster.exe y Tickets Firebird Directo.
 * Impacto   : No altera tablas, columnas, triggers, SPs ni registros históricos.
 * Reversión : Ejecutar rollback_placilla2_indexes.sql (DROP INDEX sin pérdida).
 * Requisito : Tomar respaldo gbak antes de aplicar en ventana sin pesaje activo.
 * ============================================================================ */

CREATE DESCENDING INDEX IDX_DBPESAJES_FL_DESC ON DBPESAJES (FLPESAJE);
CREATE INDEX IDX_DBPESAJES_FECHAING ON DBPESAJES (FECHAING);
CREATE INDEX IDX_DBPESAJES_FECHASAL ON DBPESAJES (FECHASAL);
CREATE INDEX IDX_DBPESAJES_PATENTE ON DBPESAJES (PATENTE);
CREATE INDEX IDX_DBPESAJES_CLIENTE ON DBPESAJES (CLIENTE);
CREATE DESCENDING INDEX IDX_DBTRANSITO_FL_DESC ON DBTRANSITO (FLPESAJE);
CREATE INDEX IDX_DBCHOFERES_CHOFER ON DBCHOFERES (CHOFER);
CREATE INDEX IDX_DBTPESAJE_TPESAJE ON DBTPESAJE (TPESAJE);
CREATE INDEX IDX_DBESTPESAJEMOP_EST ON DBESTPESAJEMOP (ESTADO);
COMMIT;
