using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;

namespace GestionScrap.Infrastructure.Configuration;

public sealed class AppSettingsStore : IAppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsFilePath;

    public AppSettingsStore(string? customSettingsPath = null)
    {
        string baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GestionScrap");
        _settingsFilePath = string.IsNullOrWhiteSpace(customSettingsPath)
            ? Path.Combine(baseDir, "settings.json")
            : customSettingsPath;
    }

    public string SettingsDirectory => Path.GetDirectoryName(_settingsFilePath)!;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_settingsFilePath))
            {
                string json = File.ReadAllText(_settingsFilePath, Encoding.UTF8);
                StoredSettings? dto = JsonSerializer.Deserialize<StoredSettings>(json, JsonOptions);
                if (dto is not null)
                {
                    AppSettings settings = new()
                    {
                        SqliteDatabasePath = string.IsNullOrWhiteSpace(dto.SqliteDatabasePath)
                            ? GetDefaultSqlitePath()
                            : dto.SqliteDatabasePath,
                        LastMdbPath = dto.LastMdbPath ?? string.Empty,
                        DefaultFirebirdPlanta = dto.DefaultFirebirdPlanta ?? Planta.Santiago,
                        TicketOptions = dto.TicketOptions?.Clone() ?? TicketDisplayOptions.CreateAllVisible(),
                        FirebirdEndpoints = [.. (dto.FirebirdEndpoints ?? []).Select(e => new FirebirdPlantaEndpoint
                        {
                            Planta = e.Planta,
                            Nombre = e.Nombre,
                            ServidorIp = e.ServidorIp,
                            Puerto = e.Puerto <= 0 ? 3050 : e.Puerto,
                            RutaArchivo = e.RutaArchivo,
                            Usuario = string.IsNullOrWhiteSpace(e.Usuario) ? "SYSDBA" : e.Usuario,
                            Password = UnprotectSecret(e.ProtectedPassword),
                            UsarModoLocalSiFallaRed = e.UsarModoLocalSiFallaRed
                        })]
                    };

                    if (settings.FirebirdEndpoints.Count == 0)
                    {
                        settings.FirebirdEndpoints = CreateDefaultEndpoints();
                    }

                    return settings;
                }
            }
        }
        catch (Exception ex)
        {
            // Respaldo seguro si el archivo de configuración local está dañado; registrar traza sin exponer secretos
            Trace.TraceWarning($"AppSettingsStore.Load: configuración dañada o ilegible, restaurando valores por defecto ({ex.GetType().Name}).");
        }

        return new AppSettings
        {
            SqliteDatabasePath = GetDefaultSqlitePath(),
            DefaultFirebirdPlanta = Planta.Santiago,
            TicketOptions = TicketDisplayOptions.CreateAllVisible(),
            FirebirdEndpoints = CreateDefaultEndpoints()
        };
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(SettingsDirectory);
        StoredSettings dto = new()
        {
            SqliteDatabasePath = string.IsNullOrWhiteSpace(settings.SqliteDatabasePath)
                ? GetDefaultSqlitePath()
                : settings.SqliteDatabasePath,
            LastMdbPath = settings.LastMdbPath ?? string.Empty,
            DefaultFirebirdPlanta = settings.DefaultFirebirdPlanta,
            TicketOptions = settings.TicketOptions?.Clone() ?? TicketDisplayOptions.CreateAllVisible(),
            FirebirdEndpoints = [.. settings.FirebirdEndpoints.Select(e => new StoredEndpoint
            {
                Planta = e.Planta,
                Nombre = e.Nombre,
                ServidorIp = e.ServidorIp,
                Puerto = e.Puerto <= 0 ? 3050 : e.Puerto,
                RutaArchivo = e.RutaArchivo,
                Usuario = e.Usuario,
                ProtectedPassword = ProtectSecret(e.Password),
                UsarModoLocalSiFallaRed = e.UsarModoLocalSiFallaRed
            })]
        };

        string json = JsonSerializer.Serialize(dto, JsonOptions);
        string tempFile = _settingsFilePath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempFile, json, Encoding.UTF8);
            File.Move(tempFile, _settingsFilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { /* Limpieza best-effort de temporal */ }
            }
        }
    }

    private string GetDefaultSqlitePath() => Path.Combine(SettingsDirectory, "gestion_scrap.db");

    public static List<FirebirdPlantaEndpoint> CreateDefaultEndpoints() =>
    [
        new FirebirdPlantaEndpoint
        {
            Planta = Planta.Santiago,
            Nombre = "Santiago / Bodega Vicky (placilla2)",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"\\192.168.2.56\bdwm\placilla2\WMDBSPC.GDB",
            Usuario = "SYSDBA",
            Password = "masterkey",
            UsarModoLocalSiFallaRed = false
        },
        new FirebirdPlantaEndpoint
        {
            Planta = Planta.Placilla,
            Nombre = "Placilla Planta 1 (placilla)",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"\\192.168.2.56\bdwm\placilla\WMDBSPC.GDB",
            Usuario = "SYSDBA",
            Password = "masterkey",
            UsarModoLocalSiFallaRed = false
        },
        new FirebirdPlantaEndpoint
        {
            Planta = Planta.Talcahuano,
            Nombre = "Talcahuano (thno)",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"\\192.168.2.56\bdwm\thno\PWAREHOUSE.FDB",
            Usuario = "SYSDBA",
            Password = "masterkey",
            UsarModoLocalSiFallaRed = false
        }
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
                if (!Convert.TryFromBase64String(payload, buffer, out int bytesWritten))
                {
                    return string.Empty;
                }

                byte[] plain = ProtectedData.Unprotect(buffer[..bytesWritten], null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }

            byte[] legacyBuffer = new byte[(stored.Length * 3 / 4) + 4];
            return Convert.TryFromBase64String(stored, legacyBuffer, out int written)
                ? Encoding.UTF8.GetString(legacyBuffer[..written])
                : string.Empty;
        }
        catch (CryptographicException ex)
        {
            Trace.TraceWarning($"AppSettingsStore.UnprotectSecret: no fue posible descifrar credencial DPAPI ({ex.Message}).");
            return string.Empty;
        }
    }

    private sealed class StoredSettings
    {
        public string? SqliteDatabasePath { get; set; }
        public string? LastMdbPath { get; set; }
        public Planta? DefaultFirebirdPlanta { get; set; }
        public TicketDisplayOptions? TicketOptions { get; set; }
        public List<StoredEndpoint>? FirebirdEndpoints { get; set; }
    }

    private sealed class StoredEndpoint
    {
        public Planta Planta { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string ServidorIp { get; set; } = string.Empty;
        public int Puerto { get; set; } = 3050;
        public string RutaArchivo { get; set; } = string.Empty;
        public string Usuario { get; set; } = "SYSDBA";
        public string? ProtectedPassword { get; set; }
        public bool UsarModoLocalSiFallaRed { get; set; }
    }
}
