using MopDisk.Core.Scanning;

namespace MopDisk.Core.Insights;

/// <summary>
/// Moteur d'explications à base de règles (sans IA) : reconnaît les dossiers connus
/// et dit s'ils peuvent être nettoyés. La première règle qui correspond gagne.
/// </summary>
public sealed class InsightEngine
{
    private static readonly char[] Separators = ['\\', '/'];
    private readonly IReadOnlyList<InsightRule> _rules;

    public InsightEngine() : this(BuiltInRules.All) { }

    public InsightEngine(IReadOnlyList<InsightRule> rules) => _rules = rules;

    public IReadOnlyList<InsightRule> Rules => _rules;

    /// <summary>
    /// Explique un nœud : règle sur le nœud lui-même, sinon sur le plus proche ancêtre
    /// dont la règle s'hérite. Null si rien n'est reconnu.
    /// </summary>
    public FolderInsight? Explain(FsNode node)
    {
        var segments = Segments(node);
        var current = node;
        var count = segments.Length;
        while (current is not null && count > 0)
        {
            var view = new ArraySegment<string>(segments, 0, count);
            if (FindRule(current, view) is { } rule && (ReferenceEquals(current, node) || rule.Inherit))
                return ToInsight(node, current, rule);
            current = current.Parent;
            count--;
        }
        return null;
    }

    /// <summary>
    /// Cherche dans <paramref name="root"/> les plus gros éléments reconnus comme nettoyables
    /// (<see cref="CleanupSafety.Safe"/> ou <see cref="CleanupSafety.Caution"/>).
    /// On ne descend pas dans un élément déjà reconnu, pour ne pas compter deux fois.
    /// </summary>
    public IReadOnlyList<FolderInsight> FindSuggestions(FsNode root, long minSize = 50L * 1024 * 1024, int max = 20)
    {
        var found = new List<FolderInsight>();
        var segments = Segments(root).ToList();
        Walk(root, segments, found, minSize, isRoot: true);
        return found
            .OrderByDescending(i => i.Safety == CleanupSafety.Safe)
            .ThenByDescending(i => i.Node.Size)
            .Take(max)
            .ToList();
    }

    private void Walk(FsNode node, List<string> segments, List<FolderInsight> found, long minSize, bool isRoot)
    {
        if (node.Size < minSize) return;
        if (!isRoot && FindRule(node, segments) is { } rule)
        {
            // Élément reconnu : on s'arrête là (même s'il est à garder).
            if (rule.Safety is CleanupSafety.Safe or CleanupSafety.Caution)
                found.Add(ToInsight(node, node, rule));
            return;
        }

        foreach (var child in node.Children)
        {
            if (child.Size < minSize) break; // enfants triés par taille décroissante
            segments.Add(child.Name.ToLowerInvariant());
            Walk(child, segments, found, minSize, isRoot: false);
            segments.RemoveAt(segments.Count - 1);
        }
    }

    private InsightRule? FindRule(FsNode node, IReadOnlyList<string> segments)
    {
        foreach (var rule in _rules)
            if (rule.Matches(node, segments)) return rule;
        return null;
    }

    private static FolderInsight ToInsight(FsNode node, FsNode matched, InsightRule rule) =>
        new(node, matched, rule.Category, rule.Safety, rule.Title, rule.Explanation, rule.Suggestion,
            InsightSource.Rule, rule.Id);

    /// <summary>Segments du chemin en minuscules : racine découpée, puis un segment par niveau.</summary>
    private static string[] Segments(FsNode node)
    {
        var chain = node.PathFromRoot().ToList();
        var rootParts = chain[0].Name.ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var result = new string[rootParts.Length + chain.Count - 1];
        rootParts.CopyTo(result, 0);
        for (var i = 1; i < chain.Count; i++) result[rootParts.Length + i - 1] = chain[i].Name.ToLowerInvariant();
        return result;
    }
}
