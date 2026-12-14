using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MopDisk.Core.Ai;

namespace MopDisk.App.Services;

/// <summary>
/// Sauvegarde les réglages de l'IA dans %LocalAppData%\MopDisk\settings.json.
/// La clé API est chiffrée avec DPAPI : seul l'utilisateur Windows courant peut la relire.
/// </summary>
public static class AiSettingsStore
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MopDisk");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static string CachePath => Path.Combine(Folder, "ai-cache.json");

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MopDisk.AiKey.v1");

    private sealed class Stored
    {
        public bool Enabled { get; set; }
        public string? Endpoint { get; set; }
        public string? Model { get; set; }
        public string? ProtectedApiKey { get; set; }
    }

    public static AiSettings Load()
    {
        var settings = new AiSettings();
        try
        {
            if (!File.Exists(FilePath)) return settings;
            var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
            if (s is null) return settings;
            settings.Enabled = s.Enabled;
            if (!string.IsNullOrWhiteSpace(s.Endpoint)) settings.Endpoint = s.Endpoint;
            if (!string.IsNullOrWhiteSpace(s.Model)) settings.Model = s.Model;
            settings.ApiKey = Unprotect(s.ProtectedApiKey);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            // Réglages illisibles : on repart des valeurs par défaut.
        }
        return settings;
    }

    public static void Save(AiSettings settings)
    {
        Directory.CreateDirectory(Folder);
        var s = new Stored
        {
            Enabled = settings.Enabled,
            Endpoint = settings.Endpoint,
            Model = settings.Model,
            ProtectedApiKey = Protect(settings.ApiKey),
        };
        File.WriteAllText(FilePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string? Protect(string key) => key.Length == 0
        ? null
        : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser));

    private static string Unprotect(string? value) => string.IsNullOrEmpty(value)
        ? string.Empty
        : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), Entropy, DataProtectionScope.CurrentUser));
}
