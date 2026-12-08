namespace MopDisk.Core.Treemap;

public sealed record TreemapOptions
{
    /// <summary>Hauteur du bandeau de titre d'un dossier.</summary>
    public double HeaderHeight { get; init; } = 18;

    /// <summary>Marge intérieure d'un dossier autour de ses enfants.</summary>
    public double Padding { get; init; } = 2;

    /// <summary>En dessous de cette taille (largeur ou hauteur, en px), une cellule n'est pas dessinée.</summary>
    public double MinCellSize { get; init; } = 3;

    /// <summary>Largeur minimale pour afficher un bandeau de titre.</summary>
    public double MinHeaderWidth { get; init; } = 40;

    /// <summary>Profondeur max affichée sous la racine courante.</summary>
    public int MaxDepth { get; init; } = 32;

    /// <summary>Garde-fou : nombre max de cellules produites.</summary>
    public int MaxCells { get; init; } = 50_000;

    public static TreemapOptions Default { get; } = new();
}
