using System.Text;
using FirebirdTickets.Data.Configuration;
using FirebirdTickets.Data.Repositories;

namespace FirebirdTickets.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        EndpointConfigStore store = new();
        FirebirdTicketRepository repo = new();
        using MainForm mainForm = new(repo, store);
        Application.Run(mainForm);
    }
}
