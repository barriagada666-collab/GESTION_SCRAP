/* ============================================================================
 * PLACILLA2 (WMDBSPC.GDB) - Reversión completa de índices agregados
 * Restaura exactamente el listado original de índices sin tocar datos.
 * ============================================================================ */

DROP INDEX IDX_DBPESAJES_FL_DESC;
DROP INDEX IDX_DBPESAJES_FECHAING;
DROP INDEX IDX_DBPESAJES_FECHASAL;
DROP INDEX IDX_DBPESAJES_PATENTE;
DROP INDEX IDX_DBPESAJES_CLIENTE;
DROP INDEX IDX_DBTRANSITO_FL_DESC;
DROP INDEX IDX_DBCHOFERES_CHOFER;
DROP INDEX IDX_DBTPESAJE_TPESAJE;
DROP INDEX IDX_DBESTPESAJEMOP_EST;
COMMIT;
