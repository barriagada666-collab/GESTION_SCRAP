using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FirebirdTickets.Core.Models;

namespace FirebirdTickets.Data.Configuration;

/// <summary>
/// Configuración persistente de endpoints Firebird (con conexión predeterminada a placilla2)
/// y preferencias universales de campos visibles del Ticket, protegida mediante Windows DPAPI.
/// </summary>
public sealed class EndpointWorkspaceConfig
{
    public string DefaultEndpointId { get; set; } = CorporateConstants.DefaultEndpointId;
    public TicketDisplayOptions TicketOptions { get; set; } = new();
    public List<FirebirdEndpointConfig> Endpoints { get; set; } = [];
}

/// <summary>
/// Persiste de forma independiente endpoints remotos y opciones universales de visualización de Tickets.
/// </summary>
public sealed class EndpointConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _configFilePath;

    public EndpointConfigStore(string? customConfigPath = null)
    {
        string baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FirebirdTicketsDirecto");
        _configFilePath = string.IsNullOrWhiteSpace(customConfigPath)
            ? Path.Combine(baseDir, "endpoints.json")
            : customConfigPath;
    }

    public string ConfigFilePath => _configFilePath;

    public EndpointWorkspaceConfig LoadWorkspace()
    {
        try
        {
            if (File.Exists(_configFilePath))
            {
                string json = File.ReadAllText(_configFilePath, Encoding.UTF8).TrimStart();
                if (json.StartsWith('['))
                {
                    List<StoredEndpoint>? legacy = JsonSerializer.Deserialize<List<StoredEndpoint>>(json, JsonOptions);
                    if (legacy is { Count: > 0 })
                    {
                        return new EndpointWorkspaceConfig
                        {
                            DefaultEndpointId = CorporateConstants.DefaultEndpointId,
                            TicketOptions = new TicketDisplayOptions(),
                            Endpoints = MapStoredEndpoints(legacy)
                        };
                    }
                }
                else
                {
                    StoredWorkspace? ws = JsonSerializer.Deserialize<StoredWorkspace>(json, JsonOptions);
                    if (ws is { Endpoints.Count: > 0 })
                    {
                        return new EndpointWorkspaceConfig
                        {
                            DefaultEndpointId = string.IsNullOrWhiteSpace(ws.DefaultEndpointId)
                                ? CorporateConstants.DefaultEndpointId
                                : ws.DefaultEndpointId.Trim(),
                            TicketOptions = (ws.TicketOptions ?? new TicketDisplayOptions()).Clone(),
                            Endpoints = MapStoredEndpoints(ws.Endpoints)
                        };
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"EndpointConfigStore.LoadWorkspace: configuración ilegible, restaurando valores por defecto ({ex.GetType().Name}).");
        }

        return new EndpointWorkspaceConfig
        {
            DefaultEndpointId = CorporateConstants.DefaultEndpointId,
            TicketOptions = new TicketDisplayOptions(),
            Endpoints = CreateDefaultEndpoints()
        };
    }

    public void SaveWorkspace(EndpointWorkspaceConfig workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        string dir = Path.GetDirectoryName(_configFilePath)!;
        Directory.CreateDirectory(dir);

        StoredWorkspace dto = new()
        {
            DefaultEndpointId = string.IsNullOrWhiteSpace(workspace.DefaultEndpointId)
                ? CorporateConstants.DefaultEndpointId
                : workspace.DefaultEndpointId.Trim(),
            TicketOptions = (workspace.TicketOptions ?? new TicketDisplayOptions()).Clone(),
            Endpoints =
            [
                .. workspace.Endpoints.Select(e => new StoredEndpoint
                {
                    Id = string.IsNullOrWhiteSpace(e.Id) ? Guid.NewGuid().ToString("N") : e.Id,
                    Plant = e.Plant,
                    SchemaKind = e.SchemaKind,
                    Nombre = e.Nombre.Trim(),
                    ServidorIp = e.ServidorIp.Trim(),
                    Puerto = e.Puerto <= 0 ? 3050 : e.Puerto,
                    RutaArchivo = e.RutaArchivo.Trim(),
                    Usuario = string.IsNullOrWhiteSpace(e.Usuario) ? "SYSDBA" : e.Usuario.Trim(),
                    ProtectedPassword = ProtectSecret(e.Password),
                    EsPorDefecto = e.EsPorDefecto
                })
            ]
        };

        string json = JsonSerializer.Serialize(dto, JsonOptions);
        string temp = _configFilePath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, json, Encoding.UTF8);
            File.Move(temp, _configFilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { /* Limpieza best-effort */ }
            }
        }
    }

    public List<FirebirdEndpointConfig> Load() => LoadWorkspace().Endpoints;

    public void Save(IEnumerable<FirebirdEndpointConfig> endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        EndpointWorkspaceConfig current = LoadWorkspace();
        current.Endpoints = [.. endpoints];
        SaveWorkspace(current);
    }

    public static List<FirebirdEndpointConfig> CreateDefaultEndpoints() =>
    [
        new FirebirdEndpointConfig
        {
            Id = CorporateConstants.DefaultEndpointId,
            Plant = PlantKind.Santiago,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            Nombre = "Santiago / Bodega Vicky (placilla2)",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"\\192.168.2.56\bdwm\placilla2\WMDBSPC.GDB",
            Usuario = "SYSDBA",
            Password = "masterkey",
            EsPorDefecto = true
        },
        new FirebirdEndpointConfig
        {
            Id = "placilla-1",
            Plant = PlantKind.Placilla,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            Nombre = "Placilla Planta 1 (placilla)",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"\\192.168.2.56\bdwm\placilla\WMDBSPC.GDB",
            Usuario = "SYSDBA",
            Password = "masterkey",
            EsPorDefecto = false
        },
        new FirebirdEndpointConfig
        {
            Id = "talcahuano-thno",
            Plant = PlantKind.Talcahuano,
            SchemaKind = FirebirdSchemaKind.Pwarehouse,
            Nombre = "Talcahuano (thno)",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"\\192.168.2.56\bdwm\thno\PWAREHOUSE.FDB",
            Usuario = "SYSDBA",
            Password = "masterkey",
            EsPorDefecto = false
        }
    ];

    private static List<FirebirdEndpointConfig> MapStoredEndpoints(List<StoredEndpoint> items) =>
    [
        .. items.Select(i => new FirebirdEndpointConfig
        {
            Id = string.IsNullOrWhiteSpace(i.Id) ? Guid.NewGuid().ToString("N") : i.Id,
            Plant = i.Plant,
            SchemaKind = i.SchemaKind,
            Nombre = i.Nombre,
            ServidorIp = string.IsNullOrWhiteSpace(i.ServidorIp) ? "192.168.2.56" : i.ServidorIp.Trim(),
            Puerto = i.Puerto <= 0 ? 3050 : i.Puerto,
            RutaArchivo = i.RutaArchivo.Trim(),
            Usuario = string.IsNullOrWhiteSpace(i.Usuario) ? "SYSDBA" : i.Usuario.Trim(),
            Password = UnprotectSecret(i.ProtectedPassword),
            EsPorDefecto = i.EsPorDefecto
        })
    ];

    private static string ProtectSecret(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        if (OperatingSystem.IsWindows())
        {
            byte[] data = Encoding.UTF8.GetBytes(plainText);
            byte[] protectedData = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
            return "DPAPI:" + Convert.ToBase64String(protectedData);
        }

        return Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText));
    }

    private static string UnprotectSecret(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return string.Empty;
        }

        try
        {
            if (stored.StartsWith("DPAPI:", StringComparison.Ordinal) && OperatingSystem.IsWindows())
            {
                string payload = stored["DPAPI:".Length..];
                byte[] buffer = new byte[(payload.Length * 3 / 4) + 4];
                if (!Convert.TryFromBase64String(payload, buffer, out int written))
                {
                    return string.Empty;
                }

                byte[] plain = ProtectedData.Unprotect(buffer[..written], null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }

            byte[] legacyBuffer = new byte[(stored.Length * 3 / 4) + 4];
            return Convert.TryFromBase64String(stored, legacyBuffer, out int len)
                ? Encoding.UTF8.GetString(legacyBuffer[..len])
                : string.Empty;
        }
        catch (CryptographicException ex)
        {
            Trace.TraceWarning($"EndpointConfigStore.UnprotectSecret: no fue posible descifrar secreto DPAPI ({ex.Message}).");
            return string.Empty;
        }
    }

    private sealed class StoredWorkspace
    {
        public string? DefaultEndpointId { get; set; }
        public TicketDisplayOptions? TicketOptions { get; set; }
        public List<StoredEndpoint>? Endpoints { get; set; }
    }

    private sealed class StoredEndpoint
    {
        public string Id { get; set; } = string.Empty;
        public PlantKind Plant { get; set; }
        public FirebirdSchemaKind SchemaKind { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string ServidorIp { get; set; } = string.Empty;
        public int Puerto { get; set; } = 3050;
        public string RutaArchivo { get; set; } = string.Empty;
        public string Usuario { get; set; } = "SYSDBA";
        public string? ProtectedPassword { get; set; }
        public bool EsPorDefecto { get; set; }
    }
}
