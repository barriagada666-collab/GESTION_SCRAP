namespace GestionScrap.Domain.Entities;

/// <summary>
/// Operación equivalente a sincronizar en la base remota Firebird de la planta.
/// </summary>
public enum FirebirdWriteOperation
{
    CreateCompleted = 1,
    CreatePendingTwoStep = 2,
    CompletePendingTwoStep = 3,
    UpdateExisting = 4,
    AnnulExisting = 5
}

/// <summary>
/// Instantánea de folios leída desde la base remota Firebird sin realizar modificaciones.
/// </summary>
public sealed record FirebirdFolioSnapshot(
    bool Reachable,
    string EndpointResumen,
    string SchemaNombre,
    long MaxPesajeFolio,
    long MaxTransitoFolio,
    long CounterNextFolio,
    long NextRecommendedFolio,
    string DiagnosticMessage);

/// <summary>
/// Resultado individual de cada verificación ejecutada durante la prueba previa (Dry-Run).
/// </summary>
public sealed record FirebirdPreflightCheckItem(
    string Etapa,
    string Destino,
    bool Exitoso,
    bool Advertencia,
    string Detalle)
{
    public string EstadoTexto => Exitoso ? (Advertencia ? "AVISO" : "OK") : "ERROR";
}

/// <summary>
/// Resultado integral de la prueba previa (Dry-Run con ROLLBACK) sobre Firebird antes de confirmar.
/// </summary>
public sealed record FirebirdDryRunResult(
    bool Success,
    bool FirebirdReachable,
    string SchemaNombre,
    long FirebirdMaxFolio,
    long FirebirdNextFolio,
    bool FolioCollisionInFirebird,
    bool ClienteExistsInFirebird,
    bool ProductoExistsInFirebird,
    bool DryRunInsertRolledBack,
    IReadOnlyList<FirebirdPreflightCheckItem> Checks,
    string Message);

/// <summary>
/// Resultado trazable de la aplicación efectiva de un pesaje sobre Firebird y avance del contador de folios.
/// </summary>
public sealed record FirebirdPesajeSyncResult(
    bool Success,
    bool SyncedToFirebird,
    bool SkippedOffline,
    long FolioApplied,
    long FirebirdNextFolioAfter,
    string TargetTable,
    string Message);
