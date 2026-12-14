using MopDisk.Core.Scanning;

namespace MopDisk.Core.Insights;

[Flags]
public enum RuleTarget
{
    Directory = 1,
    File = 2,
    Any = Directory | File,
}

/// <summary>
/// Règle de reconnaissance d'un dossier ou d'un fichier connu.
/// Une règle correspond si l'un de ses critères correspond :
/// <list type="bullet">
/// <item><see cref="Names"/> : nom exact (insensible à la casse) ;</item>
/// <item><see cref="PathSuffixes"/> : fin du chemin, segments séparés par « / », « * » = n'importe quel segment
/// (ex : <c>appdata/local/temp</c>) ;</item>
/// <item><see cref="Extensions"/> : extension de fichier (ex : <c>.iso</c>).</item>
/// </list>
/// </summary>
public sealed class InsightRule
{
    private string[][] _suffixes = [];

    public required string Id { get; init; }
    public required FolderCategory Category { get; init; }
    public required CleanupSafety Safety { get; init; }
    public required string Title { get; init; }
    public required string Explanation { get; init; }
    public string? Suggestion { get; init; }
    public RuleTarget Target { get; init; } = RuleTarget.Directory;

    /// <summary>Si vrai, l'explication s'applique aussi au contenu (sous-dossiers, fichiers).</summary>
    public bool Inherit { get; init; } = true;

    public IReadOnlyCollection<string> Names { get; init; } = [];

    public IReadOnlyCollection<string> Extensions { get; init; } = [];

    public IReadOnlyCollection<string> PathSuffixes
    {
        get => _suffixes.Select(s => string.Join('/', s)).ToArray();
        init => _suffixes = value.Select(v => v.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray();
    }

    internal bool Matches(FsNode node, IReadOnlyList<string> lowerSegments)
    {
        var target = node.IsDirectory ? RuleTarget.Directory : RuleTarget.File;
        if ((Target & target) == 0) return false;

        if (Names.Count > 0 && Names.Contains(node.Name, StringComparer.OrdinalIgnoreCase)) return true;
        if (!node.IsDirectory && Extensions.Count > 0 && Extensions.Contains(node.Extension, StringComparer.OrdinalIgnoreCase)) return true;

        foreach (var suffix in _suffixes)
            if (EndsWith(lowerSegments, suffix)) return true;
        return false;
    }

    private static bool EndsWith(IReadOnlyList<string> segments, string[] suffix)
    {
        if (suffix.Length == 0 || suffix.Length > segments.Count) return false;
        var offset = segments.Count - suffix.Length;
        for (var i = 0; i < suffix.Length; i++)
            if (suffix[i] != "*" && suffix[i] != segments[offset + i]) return false;
        return true;
    }
}
