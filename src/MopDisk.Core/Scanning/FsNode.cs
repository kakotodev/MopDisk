namespace MopDisk.Core.Scanning;

/// <summary>
/// Un nœud de l'arbre du disque : un dossier ou un fichier.
/// Les tailles des dossiers sont agrégées (somme de tout leur contenu).
/// </summary>
public sealed class FsNode
{
    private List<FsNode>? _children;

    public FsNode(string name, bool isDirectory, FsNode? parent = null)
    {
        Name = name;
        IsDirectory = isDirectory;
        Parent = parent;
    }

    /// <summary>Nom du fichier/dossier (pour la racine : le chemin complet).</summary>
    public string Name { get; internal set; }

    public bool IsDirectory { get; }

    public FsNode? Parent { get; internal set; }

    /// <summary>Taille en octets (agrégée pour un dossier).</summary>
    public long Size { get; internal set; }

    /// <summary>Nombre de fichiers contenus (1 pour un fichier).</summary>
    public long FileCount { get; internal set; }

    /// <summary>Nombre de sous-dossiers contenus (récursif).</summary>
    public long DirectoryCount { get; internal set; }

    public DateTime LastWriteTimeUtc { get; internal set; }

    /// <summary>Vrai si le contenu n'a pas pu être lu (accès refusé, erreur d'E/S…).</summary>
    public bool IsInaccessible { get; internal set; }

    /// <summary>Vrai pour un lien symbolique / jonction : non parcouru pour éviter les boucles.</summary>
    public bool IsReparsePoint { get; internal set; }

    /// <summary>Enfants triés par taille décroissante une fois le scan terminé.</summary>
    public IReadOnlyList<FsNode> Children => (IReadOnlyList<FsNode>?)_children ?? Array.Empty<FsNode>();

    public bool HasChildren => _children is { Count: > 0 };

    public int Depth
    {
        get
        {
            var d = 0;
            for (var p = Parent; p is not null; p = p.Parent) d++;
            return d;
        }
    }

    /// <summary>Chemin complet reconstruit à partir des parents.</summary>
    public string FullPath
    {
        get
        {
            if (Parent is null) return Name;
            var parts = new Stack<string>();
            FsNode? n = this;
            while (n!.Parent is not null)
            {
                parts.Push(n.Name);
                n = n.Parent;
            }
            return Path.Combine([n.Name, .. parts]);
        }
    }

    /// <summary>Extension en minuscules (ex : ".zip"), vide pour un dossier.</summary>
    public string Extension => IsDirectory ? string.Empty : Path.GetExtension(Name).ToLowerInvariant();

    internal void AddChild(FsNode child)
    {
        _children ??= [];
        child.Parent = this;
        _children.Add(child);
    }

    internal bool RemoveChild(FsNode child) => _children?.Remove(child) ?? false;

    internal void SortChildrenBySize()
    {
        _children?.Sort(static (a, b) => b.Size.CompareTo(a.Size));
    }

    /// <summary>Remonte la chaîne des ancêtres, de la racine jusqu'à ce nœud inclus.</summary>
    public IEnumerable<FsNode> PathFromRoot()
    {
        var list = new List<FsNode>();
        for (var n = this; n is not null; n = n.Parent) list.Add(n);
        list.Reverse();
        return list;
    }

    public override string ToString() => $"{Name} ({Size} o)";
}
