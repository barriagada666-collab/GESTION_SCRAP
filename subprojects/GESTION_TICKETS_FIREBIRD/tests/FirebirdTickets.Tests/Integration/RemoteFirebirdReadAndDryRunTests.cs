using System.Net.Sockets;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Data.Configuration;
using FirebirdTickets.Data.Repositories;

namespace FirebirdTickets.Tests.Integration;

/// <summary>
/// Pruebas en vivo estrictamente de solo-lectura y ROLLBACK contra los servidores remotos Firebird
/// configurados en 192.168.2.56:3050 cuando están accesibles en red.
/// </summary>
public sealed class RemoteFirebirdReadAndDryRunTests
{
    private readonly FirebirdTicketRepository _repo = new();

    [Fact]
    public async Task RemoteServers_Folio2740CloneAndDryRunRollback_LeavesCountersUnchangedWhenReachable()
    {
        List<FirebirdEndpointConfig> endpoints = EndpointConfigStore.CreateDefaultEndpoints();
        FirebirdEndpointConfig stgo = endpoints[0];
        if (!await IsTcpReachableAsync(stgo.ServidorIp, stgo.Puerto))
        {
            return;
        }

        // 1. Verificar Folio 2740 real en Santiago (placilla2)
        TicketPesajeRecord? folio2740 = await _repo.GetTicketByFolioAsync(stgo, 2740);
        Assert.NotNull(folio2740);
        Assert.Equal("CHHW80", folio2740!.Patente);
        Assert.Equal(51, folio2740.CantidadFardos);
        Assert.Equal("1333023", folio2740.GuiaDespacho);
        Assert.Equal(15450, folio2740.PesoNetoKg);

        // 2. En cada planta accesible: Dry-Run con ROLLBACK real sin alterar DBFOLIOS / PARAMETROS
        foreach (FirebirdEndpointConfig ep in endpoints)
        {
            FolioSnapshot before = await _repo.GetFolioSnapshotAsync(ep);
            if (!before.Reachable) continue;

            TicketDraftInput draft = TicketTemplateCloner.BuildDraftFromModel(folio2740, before.NextAvailableFolio);
            DryRunExecutionResult dry = await _repo.DryRunSaveTicketAsync(ep, draft);
            Assert.True(dry.Passed, $"Dry-Run falló en {ep.Nombre}: {dry.SummaryMessage}");

            FolioSnapshot after = await _repo.GetFolioSnapshotAsync(ep);
            Assert.Equal(before.CounterRawValue, after.CounterRawValue);
            Assert.Equal(before.MaxPesajeFolio, after.MaxPesajeFolio);
            Assert.Equal(before.MaxTransitoFolio, after.MaxTransitoFolio);
        }
    }

    private static async Task<bool> IsTcpReachableAsync(string host, int port)
    {
        try
        {
            using TcpClient tcp = new();
            await tcp.ConnectAsync(host, port).WaitAsync(TimeSpan.FromMilliseconds(900));
            return tcp.Connected;
        }
        catch
        {
            return false;
        }
    }
}
