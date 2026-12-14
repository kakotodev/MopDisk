using System.Text.Json;
using MopDisk.Core.Insights;
using MopDisk.Core.Scanning;

namespace MopDisk.Core.Ai;

/// <summary>Réponse de l'IA, telle qu'elle est mise en cache.</summary>
public sealed record AiAnswer(string Title, string Explanation, string? Suggestion, CleanupSafety Safety);

/// <summary>
/// Demande à l'IA d'expliquer un dossier. Les règles passent d'abord : leur résultat est donné
/// à l'IA comme indice. Les réponses sont mises en cache pour économiser le quota.
/// </summary>
public sealed class AiFolderExplainer
{
    private readonly IAiClient _client;
    private readonly IAiAnswerCache _cache;
    private readonly string _model;

    public AiFolderExplainer(IAiClient client, IAiAnswerCache cache, string model)
    {
        _client = client;
        _cache = cache;
        _model = model;
    }

    public async Task<FolderInsight> ExplainAsync(FsNode node, FolderInsight? ruleHint, CancellationToken cancellationToken = default)
    {
        var key = CacheKey(node);
        if (_cache.TryGet(key, out var cached)) return ToInsight(node, cached!, ruleHint);

        var messages = AiPromptBuilder.Build(NodeProfile.Build(node), ruleHint);
        var text = await _client.CompleteAsync(messages, cancellationToken).ConfigureAwait(false);
        var answer = Parse(text);
        _cache.Set(key, answer);
        return ToInsight(node, answer, ruleHint);
    }

    /// <summary>Réponse déjà en cache, sans appeler l'API (null sinon).</summary>
    public FolderInsight? TryGetCached(FsNode node, FolderInsight? ruleHint) =>
        _cache.TryGet(CacheKey(node), out var cached) ? ToInsight(node, cached!, ruleHint) : null;

    private string CacheKey(FsNode node) => $"{_model}|{AiPromptBuilder.AnonymizePath(node.FullPath).ToLowerInvariant()}";

    private static FolderInsight ToInsight(FsNode node, AiAnswer a, FolderInsight? ruleHint) =>
        new(node, node, ruleHint?.Category ?? FolderCategory.Unknown, a.Safety, a.Title, a.Explanation, a.Suggestion,
            InsightSource.Ai, null);

    /// <summary>Lit la réponse JSON de l'IA ; si elle n'est pas en JSON, garde le texte brut.</summary>
    internal static AiAnswer Parse(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            try
            {
                using var doc = JsonDocument.Parse(text[start..(end + 1)]);
                var root = doc.RootElement;
                var title = Read(root, "titre") ?? "Avis de l'IA";
                var explanation = Read(root, "explication") ?? string.Empty;
                var suggestion = Read(root, "suggestion");
                var safety = ParseSafety(Read(root, "securite") ?? Read(root, "sécurité"));
                if (explanation.Length > 0 || suggestion is not null)
                    return new AiAnswer(title, explanation, suggestion, safety);
            }
            catch (JsonException)
            {
            }
        }
        return new AiAnswer("Avis de l'IA", text.Trim(), null, CleanupSafety.Unknown);
    }

    private static string? Read(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()?.Trim() is { Length: > 0 } s ? s : null
            : null;

    internal static CleanupSafety ParseSafety(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "supprimable" or "safe" => CleanupSafety.Safe,
        "prudence" or "caution" => CleanupSafety.Caution,
        "garder" or "keep" => CleanupSafety.Keep,
        _ => CleanupSafety.Unknown,
    };
}
