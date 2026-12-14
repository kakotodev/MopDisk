using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MopDisk.Core.Ai;

/// <summary>Un message de conversation envoyé à l'IA.</summary>
public sealed record AiMessage(string Role, string Content)
{
    public static AiMessage System(string content) => new("system", content);
    public static AiMessage User(string content) => new("user", content);
}

/// <summary>Client de chat minimal.</summary>
public interface IAiClient
{
    Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, CancellationToken cancellationToken = default);
}

/// <summary>Erreur renvoyée par l'API, avec un message lisible.</summary>
public sealed class AiException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Client pour toute API compatible OpenAI « Chat Completions » :
/// Gemini, OpenAI, Mistral, OpenRouter, Ollama…
/// </summary>
public sealed class OpenAiCompatibleClient : IAiClient
{
    private readonly HttpClient _http;
    private readonly AiSettings _settings;

    public OpenAiCompatibleClient(HttpClient http, AiSettings settings)
    {
        _http = http;
        _settings = settings;
    }

    public async Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, CancellationToken cancellationToken = default)
    {
        var url = new Uri(new Uri(EnsureTrailingSlash(_settings.Endpoint)), "chat/completions");
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new ChatRequest(_settings.Model, messages.Select(m => new ChatMessage(m.Role, m.Content)).ToList(), 0.2)),
        };
        if (_settings.ApiKey.Length > 0)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new AiException($"Impossible de joindre l'API ({url.Host}) : {ex.Message}", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new AiException(DescribeError((int)response.StatusCode, body));

            try
            {
                var parsed = JsonSerializer.Deserialize<ChatResponse>(body);
                var text = parsed?.Choices?.FirstOrDefault()?.Message?.Content;
                if (string.IsNullOrWhiteSpace(text)) throw new AiException("L'IA a renvoyé une réponse vide.");
                return text.Trim();
            }
            catch (JsonException ex)
            {
                throw new AiException("Réponse de l'API illisible.", ex);
            }
        }
    }

    /// <summary>
    /// Liste les modèles de chat proposés par l'API (GET /models), triés par nom.
    /// Les modèles d'images, de voix ou d'embeddings sont écartés.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var url = new Uri(new Uri(EnsureTrailingSlash(_settings.Endpoint)), "models");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (_settings.ApiKey.Length > 0)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new AiException($"Impossible de joindre l'API ({url.Host}) : {ex.Message}", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new AiException(DescribeError((int)response.StatusCode, body));
            try
            {
                return ParseModelList(body);
            }
            catch (JsonException ex)
            {
                throw new AiException("Liste des modèles illisible.", ex);
            }
        }
    }

    private static readonly string[] NonChatMarkers = ["embed", "imagen", "image", "tts", "audio", "veo", "aqa", "whisper", "dall-e", "moderation", "transcribe"];

    internal static IReadOnlyList<string> ParseModelList(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
        return data.EnumerateArray()
            .Select(m => m.TryGetProperty("id", out var id) ? id.GetString() : null)
            .OfType<string>()
            .Select(id => id.StartsWith("models/", StringComparison.Ordinal) ? id["models/".Length..] : id)
            .Where(id => !NonChatMarkers.Any(k => id.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
    }

    internal static string DescribeError(int status, string body)
    {
        var detail = TryReadErrorMessage(body);
        var hint = status switch
        {
            400 => "Requête refusée (nom du modèle incorrect ?)",
            401 or 403 => "Clé API refusée : vérifiez-la dans les réglages",
            404 => "Adresse ou modèle introuvable",
            429 => "Quota dépassé ou trop de requêtes : réessayez plus tard",
            >= 500 => "Le service est indisponible pour le moment",
            _ => $"Erreur HTTP {status}",
        };
        return detail is null ? $"{hint}." : $"{hint}. ({detail})";
    }

    private static string? TryReadErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) root = root[0]; // format Gemini parfois en tableau
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.String) return err.GetString();
                if (err.TryGetProperty("message", out var msg)) return msg.GetString();
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }

    private static string EnsureTrailingSlash(string s) => s.EndsWith('/') ? s : s + "/";

    private sealed record ChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] List<ChatMessage> Messages,
        [property: JsonPropertyName("temperature")] double Temperature);

    private sealed record ChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string? Content);

    private sealed record ChatChoice([property: JsonPropertyName("message")] ChatMessage? Message);

    private sealed record ChatResponse([property: JsonPropertyName("choices")] List<ChatChoice>? Choices);
}
