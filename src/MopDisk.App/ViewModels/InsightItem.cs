using MopDisk.Core.Formatting;
using MopDisk.Core.Insights;
using MopDisk.Core.Scanning;

namespace MopDisk.App.ViewModels;

/// <summary>Explication prête à afficher (règle ou IA).</summary>
public sealed class InsightItem
{
    public InsightItem(FolderInsight insight)
    {
        Insight = insight;
    }

    public FolderInsight Insight { get; }
    public FsNode Node => Insight.Node;
    public string Name => Node.Name;
    public string SizeText => SizeFormatter.Format(Node.Size);
    public string Title => Insight.Title;
    public string Explanation => Insight.Explanation;
    public string? Suggestion => Insight.Suggestion;
    public bool HasSuggestion => !string.IsNullOrWhiteSpace(Insight.Suggestion);

    public string? InheritedText => Insight.IsInherited ? $"Fait partie de « {Insight.MatchedNode.Name} »" : null;

    public string SafetyLabel => Insight.Safety switch
    {
        CleanupSafety.Safe => "✓ Supprimable",
        CleanupSafety.Caution => "⚠ À vérifier",
        CleanupSafety.Keep => "■ À garder",
        _ => "? Incertain",
    };

    /// <summary>Couleur du badge (#RRGGBB).</summary>
    public string SafetyColor => Insight.Safety switch
    {
        CleanupSafety.Safe => "#2EC4B6",
        CleanupSafety.Caution => "#F7A048",
        CleanupSafety.Keep => "#F26D7D",
        _ => "#9AA0AB",
    };
}
