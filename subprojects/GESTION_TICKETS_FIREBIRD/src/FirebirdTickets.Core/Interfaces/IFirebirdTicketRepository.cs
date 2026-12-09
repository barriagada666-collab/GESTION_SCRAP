using FirebirdTickets.Core.Models;

namespace FirebirdTickets.Core.Interfaces;

/// <summary>Contrato de acceso directo CRUD y diagnóstico contra bases Firebird remotas o locales.</summary>
public interface IFirebirdTicketRepository
{
    Task<ConnectionProbeResult> TestConnectionAsync(FirebirdEndpointConfig endpoint, CancellationToken ct = default);
    Task<FolioSnapshot> GetFolioSnapshotAsync(FirebirdEndpointConfig endpoint, CancellationToken ct = default);
    Task<PlantCatalogBundle> LoadCatalogBundleAsync(FirebirdEndpointConfig endpoint, CancellationToken ct = default);
    Task<IReadOnlyList<TicketPesajeRecord>> SearchTicketsAsync(FirebirdEndpointConfig endpoint, TicketFilterCriteria filter, CancellationToken ct = default);
    Task<TicketPesajeRecord?> GetTicketByFolioAsync(FirebirdEndpointConfig endpoint, long folio, TicketStorageLocation? preferredLocation = null, CancellationToken ct = default);
    Task<DryRunExecutionResult> DryRunSaveTicketAsync(FirebirdEndpointConfig endpoint, TicketDraftInput draft, CancellationToken ct = default);
    Task<TicketOperationResult> SaveTicketAsync(FirebirdEndpointConfig endpoint, TicketDraftInput draft, CancellationToken ct = default);
    Task<TicketOperationResult> SetAnnulledAsync(FirebirdEndpointConfig endpoint, long folio, TicketStorageLocation storage, bool annulled, string reason, short operatorId, CancellationToken ct = default);
    Task<TicketOperationResult> DeleteTicketPermanentlyAsync(FirebirdEndpointConfig endpoint, long folio, bool adjustCounterIfLast, CancellationToken ct = default);
    Task UpsertQuickCatalogAsync(FirebirdEndpointConfig endpoint, CatalogClienteItem? cliente, CatalogProductoItem? producto, CancellationToken ct = default);
}
