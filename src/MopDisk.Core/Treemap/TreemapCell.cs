using MopDisk.Core.Scanning;

namespace MopDisk.Core.Treemap;

/// <summary>Un rectangle à dessiner, associé à un nœud du disque.</summary>
public sealed class TreemapCell
{
    public required FsNode Node { get; init; }

    /// <summary>Rectangle complet de la cellule.</summary>
    public required RectD Bounds { get; init; }

    /// <summary>Profondeur relative à la racine affichée (0 = enfant direct).</summary>
    public required int Depth { get; init; }

    /// <summary>Bandeau de titre (dossiers assez grands uniquement), sinon vide.</summary>
    public RectD Header { get; init; } = RectD.Empty;

    public bool HasHeader => !Header.IsEmpty;
}
