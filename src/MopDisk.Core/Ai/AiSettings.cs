namespace MopDisk.Core.Ai;

/// <summary>Fournisseur prédéfini d'API compatible OpenAI (Chat Completions).</summary>
public sealed record AiProviderPreset(string Name, string Endpoint, string DefaultModel, bool NeedsApiKey, string? KeyUrl);

/// <summary>Réglages de l'IA en ligne (ou locale via Ollama).</summary>
public sealed class AiSettings
{
    public static IReadOnlyList<AiProviderPreset> Presets { get; } =
    [
        new("Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai/", "gemini-3.5-flash", true,
            "https://aistudio.google.com/apikey"),
        new("OpenAI", "https://api.openai.com/v1/", "gpt-5-mini", true, "https://platform.openai.com/api-keys"),
        new("Mistral", "https://api.mistral.ai/v1/", "mistral-small-latest", true, "https://console.mistral.ai/api-keys"),
        new("Ollama (local)", "http://localhost:11434/v1/", "qwen3:4b", false, null),
    ];

    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = Presets[0].Endpoint;
    public string Model { get; set; } = Presets[0].DefaultModel;
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Prêt à être utilisé : activé, adresse valide, et clé si le fournisseur en demande une.</summary>
    public bool IsUsable =>
        Enabled
        && Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback)
        && !string.IsNullOrWhiteSpace(Model)
        && (ApiKey.Length > 0 || uri.IsLoopback);

    public AiSettings Clone() => (AiSettings)MemberwiseClone();
}
