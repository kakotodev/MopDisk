using MopDisk.Core.Scanning;

namespace MopDisk.Core.Insights;

/// <summary>Part d'une extension dans un dossier.</summary>
public sealed record ExtensionShare(string Extension, long Size, long Count);

/// <summary>
/// Résumé d'un dossier (métadonnées seulement, jamais le contenu des fichiers) :
/// sert à l'affichage et à construire la question posée à l'IA.
/// </summary>
public sealed record NodeProfile(
    FsNode Node,
    IReadOnlyList<ExtensionShare> TopExtensions,
    IReadOnlyList<FsNode> TopChildren,
    DateTime? NewestWriteUtc,
    DateTime? OldestWriteUtc)
{
    public const string NoExtension = "(sans extension)";

    public static NodeProfile Build(FsNode node, int maxExtensions = 8, int maxChildren = 12)
    {
        var byExt = new Dictionary<string, (long Size, long Count)>(StringComparer.OrdinalIgnoreCase);
        DateTime? newest = null, oldest = null;

        var stack = new Stack<FsNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.IsDirectory)
            {
                foreach (var c in n.Children) stack.Push(c);
                continue;
            }

            var ext = n.Extension.Length == 0 ? NoExtension : n.Extension;
            var cur = byExt.GetValueOrDefault(ext);
            byExt[ext] = (cur.Size + n.Size, cur.Count + 1);

            if (n.LastWriteTimeUtc != default)
            {
                if (newest is null || n.LastWriteTimeUtc > newest) newest = n.LastWriteTimeUtc;
                if (oldest is null || n.LastWriteTimeUtc < oldest) oldest = n.LastWriteTimeUtc;
            }
        }

        var exts = byExt
            .Select(kv => new ExtensionShare(kv.Key, kv.Value.Size, kv.Value.Count))
            .OrderByDescending(e => e.Size)
            .ThenBy(e => e.Extension, StringComparer.Ordinal)
            .Take(maxExtensions)
            .ToList();
        var children = node.Children.Take(maxChildren).ToList();
        return new NodeProfile(node, exts, children, newest, oldest);
    }
}
