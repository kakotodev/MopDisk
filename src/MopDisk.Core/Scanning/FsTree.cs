namespace MopDisk.Core.Scanning;

/// <summary>Modifications de l'arbre après un scan (ex : suppression d'un élément).</summary>
public static class FsTree
{
    /// <summary>
    /// Retire un nœud de l'arbre et met à jour les tailles et compteurs de tous ses ancêtres.
    /// Retourne false si le nœud est la racine (rien à retirer).
    /// </summary>
    public static bool Remove(FsNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var parent = node.Parent;
        if (parent is null || !parent.RemoveChild(node)) return false;

        var size = node.Size;
        var files = node.FileCount;
        var dirs = node.IsDirectory ? 1 + node.DirectoryCount : 0;
        node.Parent = null;

        for (var a = parent; a is not null; a = a.Parent)
        {
            a.Size -= size;
            a.FileCount -= files;
            a.DirectoryCount -= dirs;
            a.Parent?.SortChildrenBySize();
        }
        return true;
    }

    /// <summary>Vrai si <paramref name="node"/> est <paramref name="ancestor"/> ou l'un de ses descendants.</summary>
    public static bool IsSelfOrDescendantOf(FsNode node, FsNode ancestor)
    {
        for (var n = node; n is not null; n = n.Parent)
            if (n == ancestor) return true;
        return false;
    }
}
