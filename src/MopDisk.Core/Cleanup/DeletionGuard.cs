namespace MopDisk.Core.Cleanup;

/// <summary>
/// Empêche de supprimer des emplacements critiques pour Windows :
/// racines de disque, dossier Windows (et tout son contenu), Program Files, ProgramData,
/// profils utilisateurs, fichiers système de la racine, et dossier de MopDisk lui-même.
/// Un dossier qui contient un de ces emplacements est aussi protégé.
/// </summary>
public sealed class DeletionGuard
{
    private static readonly string[] RootSystemNames =
    [
        "System Volume Information", "$Recycle.Bin", "Recovery", "Boot", "bootmgr", "BOOTNXT",
        "pagefile.sys", "hiberfil.sys", "swapfile.sys", "DumpStack.log", "DumpStack.log.tmp",
    ];

    private readonly List<string> _protectedPaths;
    private readonly List<string> _protectedTrees;

    /// <param name="protectedPaths">Chemins protégés (ainsi que leurs ancêtres).</param>
    /// <param name="protectedTrees">Chemins dont tout le contenu est protégé.</param>
    public DeletionGuard(IEnumerable<string> protectedPaths, IEnumerable<string> protectedTrees)
    {
        _protectedPaths = protectedPaths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _protectedTrees = protectedTrees.Where(p => !string.IsNullOrWhiteSpace(p)).Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Règles adaptées à la machine courante.</summary>
    public static DeletionGuard ForCurrentSystem()
    {
        string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var userProfile = F(Environment.SpecialFolder.UserProfile);
        var usersDir = string.IsNullOrEmpty(userProfile) ? null : Path.GetDirectoryName(userProfile);

        var paths = new List<string?>
        {
            F(Environment.SpecialFolder.ProgramFiles),
            F(Environment.SpecialFolder.ProgramFilesX86),
            F(Environment.SpecialFolder.CommonApplicationData),
            F(Environment.SpecialFolder.CommonProgramFiles),
            userProfile,
            usersDir,
            F(Environment.SpecialFolder.Desktop),
            F(Environment.SpecialFolder.MyDocuments),
            F(Environment.SpecialFolder.ApplicationData),
            F(Environment.SpecialFolder.LocalApplicationData),
            AppContext.BaseDirectory,
        };
        var trees = new List<string?>
        {
            F(Environment.SpecialFolder.Windows),
            F(Environment.SpecialFolder.System),
        };

        foreach (var drive in SafeDriveRoots())
            foreach (var name in RootSystemNames)
                trees.Add(Path.Combine(drive, name));

        return new DeletionGuard(paths.OfType<string>(), trees.OfType<string>());
    }

    /// <summary>Retourne la raison du refus, ou null si la suppression est autorisée.</summary>
    public string? GetBlockReason(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "Chemin vide.";
        string full;
        try { full = Normalize(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return "Chemin invalide.";
        }

        var root = Path.GetPathRoot(full);
        if (root is not null && string.Equals(Normalize(root), full, StringComparison.OrdinalIgnoreCase))
            return "On ne supprime pas la racine d'un disque.";

        foreach (var tree in _protectedTrees)
            if (IsSameOrInside(full, tree))
                return $"« {tree} » est un emplacement système protégé.";

        foreach (var p in _protectedPaths)
            if (IsSameOrInside(p, full))
                return string.Equals(p, full, StringComparison.OrdinalIgnoreCase)
                    ? $"« {p} » est un dossier essentiel de Windows."
                    : $"Ce dossier contient « {p} », essentiel pour Windows.";

        return null;
    }

    /// <summary>child est-il égal à parent ou situé dedans ?</summary>
    private static bool IsSameOrInside(string child, string parent)
    {
        if (string.Equals(child, parent, StringComparison.OrdinalIgnoreCase)) return true;
        var prefix = parent.EndsWith(Path.DirectorySeparatorChar) ? parent : parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        // On garde le séparateur final uniquement pour une racine (« C:\ », « / »).
        return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    private static IEnumerable<string> SafeDriveRoots()
    {
        try { return DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName).ToList(); }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }
}
