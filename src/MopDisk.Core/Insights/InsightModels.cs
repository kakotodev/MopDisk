using MopDisk.Core.Scanning;

namespace MopDisk.Core.Insights;

/// <summary>Peut-on supprimer sans risque ?</summary>
public enum CleanupSafety
{
    /// <summary>Pas d'avis.</summary>
    Unknown,
    /// <summary>À garder : système, applications, données personnelles.</summary>
    Keep,
    /// <summary>Supprimable, mais à vérifier avant (téléchargements, sauvegardes…).</summary>
    Caution,
    /// <summary>Supprimable sans risque : cache, fichiers temporaires, se recrée tout seul.</summary>
    Safe,
}

public enum FolderCategory
{
    Unknown,
    System,
    Applications,
    AppData,
    Temp,
    Cache,
    DevDependencies,
    BuildOutput,
    Downloads,
    Media,
    Games,
    VirtualDisk,
    Logs,
    Backup,
    SourceControl,
    CloudSync,
}

/// <summary>D'où vient l'explication.</summary>
public enum InsightSource
{
    Rule,
    Ai,
}

/// <summary>Explication d'un dossier ou d'un fichier.</summary>
/// <param name="MatchedNode">
/// Nœud qui a réellement déclenché la règle : le nœud lui-même, ou un de ses ancêtres
/// (ex : un sous-dossier de <c>node_modules</c>).
/// </param>
public sealed record FolderInsight(
    FsNode Node,
    FsNode MatchedNode,
    FolderCategory Category,
    CleanupSafety Safety,
    string Title,
    string Explanation,
    string? Suggestion,
    InsightSource Source,
    string? RuleId)
{
    /// <summary>Vrai si l'explication vient d'un dossier parent.</summary>
    public bool IsInherited => !ReferenceEquals(Node, MatchedNode);
}
