using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MopDisk.Core.Formatting;
using MopDisk.Core.Insights;
using MopDisk.Core.Scanning;

namespace MopDisk.Core.Ai;

/// <summary>
/// Construit la question envoyée à l'IA. Seules des métadonnées partent :
/// chemin (nom d'utilisateur masqué), tailles, dates, extensions et noms des plus gros éléments.
/// Jamais le contenu des fichiers.
/// </summary>
public static partial class AiPromptBuilder
{
    public const string UserPlaceholder = "<utilisateur>";

    public const string SystemPrompt =
        """
        Tu es l'assistant de MopDisk, un analyseur d'espace disque pour Windows.
        On te donne les métadonnées d'un dossier ou d'un fichier (jamais son contenu).
        Explique en français, simplement et brièvement, ce que c'est, à quoi ça sert, et si on peut le supprimer pour libérer de la place.
        Sois prudent : si tu n'es pas sûr, dis-le et choisis « prudence » ou « inconnu ».
        Ne conseille jamais de supprimer des fichiers du système, des programmes installés ou des données personnelles uniques.
        Réponds UNIQUEMENT avec un objet JSON, sans texte autour :
        {"titre": "nom court (5 mots max)", "explication": "1 à 3 phrases", "suggestion": "1 phrase d'action concrète", "securite": "supprimable | prudence | garder | inconnu"}
        """;

    public static IReadOnlyList<AiMessage> Build(NodeProfile profile, FolderInsight? ruleHint)
    {
        var node = profile.Node;
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Type : {(node.IsDirectory ? "dossier" : "fichier")}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Chemin : {AnonymizePath(node.FullPath)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Taille : {SizeFormatter.Format(node.Size)}");
        if (node.IsDirectory)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Contenu : {node.FileCount:N0} fichiers, {node.DirectoryCount:N0} sous-dossiers");
        if (profile.OldestWriteUtc is { } oldest && profile.NewestWriteUtc is { } newest)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Modifié entre : {oldest:yyyy-MM-dd} et {newest:yyyy-MM-dd}");
        else if (node.LastWriteTimeUtc != default)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Dernière modification : {node.LastWriteTimeUtc:yyyy-MM-dd}");

        if (node.IsDirectory && profile.TopExtensions.Count > 0)
        {
            sb.AppendLine("Types de fichiers principaux :");
            foreach (var e in profile.TopExtensions)
                sb.AppendLine(CultureInfo.InvariantCulture, $"- {e.Extension} : {SizeFormatter.Format(e.Size)} ({e.Count:N0} fichiers)");
        }

        if (profile.TopChildren.Count > 0)
        {
            sb.AppendLine("Plus gros éléments :");
            foreach (var c in profile.TopChildren)
                sb.AppendLine(CultureInfo.InvariantCulture, $"- {(c.IsDirectory ? "[dossier]" : "[fichier]")} {c.Name} : {SizeFormatter.Format(c.Size)}");
        }

        if (ruleHint is not null)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Indice de MopDisk : {ruleHint.Title}{(ruleHint.IsInherited ? $" (se trouve dans « {ruleHint.MatchedNode.Name} »)" : "")}.");

        return [AiMessage.System(SystemPrompt), AiMessage.User(sb.ToString().TrimEnd())];
    }

    /// <summary>Remplace le nom du profil Windows (C:\Users\Lam\… → C:\Users\&lt;utilisateur&gt;\…).</summary>
    public static string AnonymizePath(string path) => UserSegment().Replace(path, UserPlaceholder);

    [GeneratedRegex(@"(?<=(?:^|[\\/])users[\\/])(?!(?:public|default)(?:[\\/]|$))[^\\/]+", RegexOptions.IgnoreCase)]
    private static partial Regex UserSegment();
}
