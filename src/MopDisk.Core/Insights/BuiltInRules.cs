namespace MopDisk.Core.Insights;

/// <summary>
/// Règles intégrées pour Windows et les outils courants.
/// L'ordre compte : les règles les plus précises d'abord.
/// </summary>
public static class BuiltInRules
{
    private const string DiskCleanup = "Utilisez « Nettoyage de disque » de Windows (cleanmgr) plutôt que de supprimer à la main.";

    public static IReadOnlyList<InsightRule> All { get; } =
    [
        // ───────── Système Windows ─────────
        new()
        {
            Id = "win.pagefile", Category = FolderCategory.System, Safety = CleanupSafety.Keep, Target = RuleTarget.File,
            Names = ["pagefile.sys", "swapfile.sys"],
            Title = "Fichier d'échange de Windows",
            Explanation = "Mémoire virtuelle utilisée quand la RAM est pleine. Géré par Windows.",
            Suggestion = "Sa taille se règle dans Paramètres système avancés › Performances › Mémoire virtuelle.",
        },
        new()
        {
            Id = "win.hiberfil", Category = FolderCategory.System, Safety = CleanupSafety.Keep, Target = RuleTarget.File,
            Names = ["hiberfil.sys"],
            Title = "Fichier de mise en veille prolongée",
            Explanation = "Copie de la RAM pour la veille prolongée et le démarrage rapide.",
            Suggestion = "Si vous n'utilisez pas la veille prolongée : « powercfg /h off » (invite admin) le supprime.",
        },
        new()
        {
            Id = "win.old", Category = FolderCategory.Backup, Safety = CleanupSafety.Caution,
            PathSuffixes = ["*/windows.old"], Names = ["Windows.old"],
            Title = "Ancienne installation de Windows",
            Explanation = "Copie de la version précédente de Windows, gardée après une mise à jour pour pouvoir revenir en arrière.",
            Suggestion = "Si tout fonctionne depuis la mise à jour : " + DiskCleanup,
        },
        new()
        {
            Id = "win.update-cache", Category = FolderCategory.Cache, Safety = CleanupSafety.Caution,
            PathSuffixes = ["windows/softwaredistribution/download"],
            Title = "Téléchargements de Windows Update",
            Explanation = "Fichiers de mise à jour déjà téléchargés. Windows les retélécharge si besoin.",
            Suggestion = DiskCleanup,
        },
        new()
        {
            Id = "win.temp", Category = FolderCategory.Temp, Safety = CleanupSafety.Caution,
            PathSuffixes = ["windows/temp"],
            Title = "Fichiers temporaires de Windows",
            Explanation = "Fichiers temporaires du système et des installations.",
            Suggestion = DiskCleanup,
        },
        new()
        {
            Id = "win.winsxs", Category = FolderCategory.System, Safety = CleanupSafety.Keep,
            PathSuffixes = ["windows/winsxs"],
            Title = "Magasin de composants Windows (WinSxS)",
            Explanation = "Composants et versions de DLL partagés par Windows. Sa taille affichée est gonflée par des liens physiques.",
            Suggestion = "Ne jamais supprimer à la main. « Dism /Online /Cleanup-Image /StartComponentCleanup » le réduit proprement.",
        },
        new()
        {
            Id = "win.installer", Category = FolderCategory.System, Safety = CleanupSafety.Keep,
            PathSuffixes = ["windows/installer"],
            Title = "Cache des installeurs Windows",
            Explanation = "Copies des installeurs .msi, nécessaires pour réparer ou désinstaller les logiciels.",
            Suggestion = "Ne pas supprimer : les désinstallations pourraient échouer.",
        },
        new()
        {
            Id = "win.system", Category = FolderCategory.System, Safety = CleanupSafety.Keep,
            PathSuffixes = ["*/windows"],
            Title = "Dossier Windows",
            Explanation = "Le système d'exploitation.",
            Suggestion = DiskCleanup,
        },
        new()
        {
            Id = "win.restore", Category = FolderCategory.System, Safety = CleanupSafety.Keep,
            Names = ["System Volume Information"],
            Title = "Points de restauration et données système",
            Explanation = "Contient les points de restauration et les clichés instantanés du disque.",
            Suggestion = "Réglez l'espace réservé dans Protection du système, ou supprimez les anciens points via " + "« Nettoyage de disque » › Autres options.",
        },
        new()
        {
            Id = "win.recycle", Category = FolderCategory.Temp, Safety = CleanupSafety.Caution,
            Names = ["$Recycle.Bin"],
            Title = "Corbeille",
            Explanation = "Fichiers supprimés mais encore récupérables.",
            Suggestion = "Videz la corbeille depuis le bureau si vous n'avez plus besoin de ces fichiers.",
        },
        new()
        {
            Id = "win.programs", Category = FolderCategory.Applications, Safety = CleanupSafety.Keep,
            Names = ["Program Files", "Program Files (x86)", "ProgramData"],
            Title = "Logiciels installés",
            Explanation = "Programmes installés et leurs données partagées.",
            Suggestion = "Pour libérer de la place, désinstallez via Paramètres › Applications, pas en supprimant les dossiers.",
        },

        // ───────── Jeux ─────────
        new()
        {
            Id = "games.steam-shadercache", Category = FolderCategory.Cache, Safety = CleanupSafety.Safe,
            PathSuffixes = ["steamapps/shadercache"],
            Title = "Cache de shaders Steam",
            Explanation = "Shaders précompilés pour les jeux. Steam les recrée au besoin.",
            Suggestion = "Supprimable. Le premier lancement des jeux peut être un peu plus lent.",
        },
        new()
        {
            Id = "games.steam", Category = FolderCategory.Games, Safety = CleanupSafety.Keep,
            PathSuffixes = ["steamapps/common"],
            Title = "Jeux Steam installés",
            Explanation = "Les jeux installés par Steam.",
            Suggestion = "Désinstallez les jeux depuis Steam pour libérer de la place.",
        },

        // ───────── Caches et temporaires ─────────
        new()
        {
            Id = "temp.user", Category = FolderCategory.Temp, Safety = CleanupSafety.Safe,
            PathSuffixes = ["appdata/local/temp"],
            Title = "Fichiers temporaires",
            Explanation = "Fichiers temporaires des applications. Ils devraient être effacés automatiquement mais s'accumulent souvent.",
            Suggestion = "Supprimable. Fermez vos applications avant ; les fichiers encore utilisés seront ignorés.",
        },
        new()
        {
            Id = "cache.crashdumps", Category = FolderCategory.Logs, Safety = CleanupSafety.Safe,
            Names = ["CrashDumps", "Minidump"], Extensions = [".dmp"], Target = RuleTarget.Any,
            Title = "Rapports de plantage",
            Explanation = "Copies mémoire créées quand une application ou Windows plante. Utiles seulement pour le débogage.",
            Suggestion = "Supprimable.",
        },
        new()
        {
            Id = "cache.browser", Category = FolderCategory.Cache, Safety = CleanupSafety.Safe,
            PathSuffixes =
            [
                "google/chrome/user data/*/cache", "google/chrome/user data/*/code cache",
                "microsoft/edge/user data/*/cache", "microsoft/edge/user data/*/code cache",
                "bravesoftware/brave-browser/user data/*/cache",
                "mozilla/firefox/profiles/*/cache2",
            ],
            Title = "Cache du navigateur",
            Explanation = "Pages et images gardées pour charger les sites plus vite.",
            Suggestion = "Supprimable, de préférence depuis le navigateur (Effacer les données de navigation › Cache).",
        },
        new()
        {
            Id = "cache.gpu", Category = FolderCategory.Cache, Safety = CleanupSafety.Safe,
            Names = ["D3DSCache", "DXCache", "GLCache", "GPUCache", "ShaderCache"],
            Title = "Cache de shaders (carte graphique)",
            Explanation = "Shaders compilés par le pilote graphique. Recréés automatiquement.",
            Suggestion = "Supprimable.",
        },
        new()
        {
            Id = "dev.nuget", Category = FolderCategory.DevDependencies, Safety = CleanupSafety.Safe,
            PathSuffixes = [".nuget/packages"],
            Title = "Cache des paquets NuGet (.NET)",
            Explanation = "Paquets NuGet téléchargés pour vos projets .NET.",
            Suggestion = "Supprimable : « dotnet nuget locals all --clear ». Les paquets seront retéléchargés au prochain build.",
        },
        new()
        {
            Id = "dev.npm-cache", Category = FolderCategory.DevDependencies, Safety = CleanupSafety.Safe,
            Names = ["npm-cache"], PathSuffixes = ["yarn/cache", "pnpm/store", "pip/cache", "go-build"],
            Title = "Cache de gestionnaire de paquets",
            Explanation = "Paquets téléchargés par npm, Yarn, pnpm, pip ou Go, gardés pour aller plus vite.",
            Suggestion = "Supprimable (ex : « npm cache clean --force »). Ils seront retéléchargés au besoin.",
        },
        new()
        {
            Id = "dev.maven-gradle", Category = FolderCategory.DevDependencies, Safety = CleanupSafety.Safe,
            PathSuffixes = [".m2/repository", ".gradle/caches", ".cargo/registry"],
            Title = "Cache de dépendances (Maven / Gradle / Cargo)",
            Explanation = "Bibliothèques téléchargées pour vos projets Java ou Rust.",
            Suggestion = "Supprimable. Elles seront retéléchargées au prochain build.",
        },
        new()
        {
            Id = "dev.node-modules", Category = FolderCategory.DevDependencies, Safety = CleanupSafety.Safe,
            Names = ["node_modules"],
            Title = "Dépendances d'un projet JavaScript",
            Explanation = "Paquets npm installés pour un projet. Se recrée avec « npm install ».",
            Suggestion = "Supprimable pour les projets sur lesquels vous ne travaillez plus.",
        },
        new()
        {
            Id = "dev.python-cache", Category = FolderCategory.BuildOutput, Safety = CleanupSafety.Safe,
            Names = ["__pycache__", ".pytest_cache", ".mypy_cache", ".ruff_cache"],
            Title = "Cache Python",
            Explanation = "Fichiers compilés et caches d'outils Python. Recréés automatiquement.",
            Suggestion = "Supprimable.",
        },
        new()
        {
            Id = "dev.venv", Category = FolderCategory.DevDependencies, Safety = CleanupSafety.Caution,
            Names = [".venv", "venv"],
            Title = "Environnement virtuel Python",
            Explanation = "Dépendances Python installées pour un projet.",
            Suggestion = "Supprimable si le projet a un requirements.txt ou pyproject.toml pour le recréer.",
        },
        new()
        {
            Id = "dev.vs", Category = FolderCategory.BuildOutput, Safety = CleanupSafety.Safe,
            Names = [".vs"],
            Title = "Cache de Visual Studio",
            Explanation = "Index et caches de Visual Studio pour une solution.",
            Suggestion = "Supprimable quand Visual Studio est fermé. Les préférences de la solution seront perdues.",
        },
        new()
        {
            Id = "dev.git", Category = FolderCategory.SourceControl, Safety = CleanupSafety.Keep,
            Names = [".git"],
            Title = "Historique Git",
            Explanation = "Tout l'historique d'un dépôt Git.",
            Suggestion = "Ne pas supprimer. « git gc » peut le compacter.",
        },
        new()
        {
            Id = "cache.generic", Category = FolderCategory.Cache, Safety = CleanupSafety.Caution,
            Names = ["Cache", "Caches", ".cache", "cache2"],
            Title = "Dossier de cache",
            Explanation = "Données gardées par une application pour aller plus vite. En général recréées automatiquement.",
            Suggestion = "Souvent supprimable, application fermée. Vérifiez à quelle application il appartient.",
        },

        // ───────── Données utilisateur ─────────
        new()
        {
            Id = "user.downloads", Category = FolderCategory.Downloads, Safety = CleanupSafety.Caution,
            PathSuffixes = ["users/*/downloads"],
            Title = "Téléchargements",
            Explanation = "Fichiers téléchargés depuis Internet : installeurs, archives, documents.",
            Suggestion = "Triez-le : les installeurs (.exe, .msi) et archives déjà extraites peuvent souvent partir.",
        },
        new()
        {
            Id = "user.onedrive", Category = FolderCategory.CloudSync, Safety = CleanupSafety.Keep,
            PathSuffixes = ["users/*/onedrive"], Names = ["OneDrive"],
            Title = "OneDrive",
            Explanation = "Fichiers synchronisés avec OneDrive. Les supprimer ici les supprime aussi dans le cloud.",
            Suggestion = "Utilisez « Libérer de l'espace » (clic droit dans l'Explorateur) pour les garder en ligne seulement.",
        },
        new()
        {
            Id = "user.packages", Category = FolderCategory.AppData, Safety = CleanupSafety.Keep,
            PathSuffixes = ["appdata/local/packages"],
            Title = "Données des applications du Store",
            Explanation = "Données des applications installées depuis le Microsoft Store.",
            Suggestion = "Réinitialisez ou désinstallez l'application dans Paramètres › Applications.",
        },

        // ───────── Fichiers ─────────
        new()
        {
            Id = "file.virtual-disk", Category = FolderCategory.VirtualDisk, Safety = CleanupSafety.Caution, Target = RuleTarget.File,
            Extensions = [".vhdx", ".vhd", ".vmdk", ".vdi", ".qcow2"],
            Title = "Disque virtuel",
            Explanation = "Disque d'une machine virtuelle, de WSL ou de Docker. Il grossit mais ne rétrécit pas tout seul.",
            Suggestion = "Ne pas supprimer s'il est utilisé. Pour WSL/Docker, compactez-le (« Optimize-VHD » ou « diskpart compact vdisk »).",
        },
        new()
        {
            Id = "file.disk-image", Category = FolderCategory.Backup, Safety = CleanupSafety.Caution, Target = RuleTarget.File,
            Extensions = [".iso", ".img"],
            Title = "Image disque",
            Explanation = "Image de CD/DVD ou de clé USB, souvent un installeur.",
            Suggestion = "Supprimable si vous n'en avez plus besoin ou si vous pouvez la retélécharger.",
        },
        new()
        {
            Id = "file.temp", Category = FolderCategory.Temp, Safety = CleanupSafety.Safe, Target = RuleTarget.File,
            Extensions = [".tmp", ".temp"],
            Title = "Fichier temporaire",
            Explanation = "Fichier temporaire laissé par une application.",
            Suggestion = "En général supprimable, si aucune application ne l'utilise.",
        },
        new()
        {
            Id = "file.backup", Category = FolderCategory.Backup, Safety = CleanupSafety.Caution, Target = RuleTarget.File,
            Extensions = [".bak", ".old"],
            Title = "Ancienne copie de sauvegarde",
            Explanation = "Copie de sauvegarde d'un fichier.",
            Suggestion = "Supprimable si l'original est correct.",
        },
        new()
        {
            Id = "dir.logs", Category = FolderCategory.Logs, Safety = CleanupSafety.Caution,
            Names = ["Logs", "Log"],
            Title = "Journaux (logs)",
            Explanation = "Historique d'activité d'une application, utile pour le diagnostic.",
            Suggestion = "Les vieux journaux peuvent en général être supprimés.",
        },
    ];
}
