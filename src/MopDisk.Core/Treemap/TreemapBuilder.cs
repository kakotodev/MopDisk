using MopDisk.Core.Scanning;

namespace MopDisk.Core.Treemap;

/// <summary>
/// Construit la liste des cellules imbriquées (style SpaceSniffer) pour un dossier racine.
/// Les cellules sont produites dans l'ordre parent → enfants, prêtes à dessiner.
/// </summary>
public static class TreemapBuilder
{
    public static IReadOnlyList<TreemapCell> Build(FsNode root, RectD bounds, TreemapOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        options ??= TreemapOptions.Default;
        var cells = new List<TreemapCell>();
        if (bounds.IsEmpty || root.Size <= 0 || !root.HasChildren) return cells;

        LayoutChildren(root, bounds, 0, options, cells);
        return cells;
    }

    /// <summary>Trouve la cellule la plus profonde contenant le point (pour le survol / clic).</summary>
    public static TreemapCell? HitTest(IReadOnlyList<TreemapCell> cells, double x, double y)
    {
        // Les enfants sont après leurs parents : on parcourt à l'envers pour trouver le plus profond.
        for (var i = cells.Count - 1; i >= 0; i--)
        {
            if (cells[i].Bounds.Contains(x, y)) return cells[i];
        }
        return null;
    }

    private static void LayoutChildren(FsNode parent, RectD area, int depth, TreemapOptions o, List<TreemapCell> cells)
    {
        if (area.IsEmpty || depth > o.MaxDepth || cells.Count >= o.MaxCells) return;

        var children = parent.Children; // triés par taille décroissante
        var total = (double)parent.Size;
        if (total <= 0) return;

        // On ne garde que les enfants assez gros pour être visibles ;
        // le reste est regroupé dans un poids « autres » non dessiné.
        var minArea = o.MinCellSize * o.MinCellSize;
        var scale = area.Area / total;
        var visible = new List<FsNode>();
        double rest = 0;
        foreach (var c in children)
        {
            if (c.Size <= 0) continue;
            if (c.Size * scale >= minArea) visible.Add(c);
            else rest += c.Size;
        }
        if (visible.Count == 0) return;

        var weights = new double[visible.Count + (rest > 0 ? 1 : 0)];
        for (var i = 0; i < visible.Count; i++) weights[i] = visible[i].Size;
        if (rest > 0) weights[^1] = rest;

        var rects = SquarifiedLayout.Layout(weights, area);

        for (var i = 0; i < visible.Count; i++)
        {
            if (cells.Count >= o.MaxCells) return;
            var node = visible[i];
            var r = rects[i];
            if (r.Width < o.MinCellSize || r.Height < o.MinCellSize) continue;

            var header = RectD.Empty;
            var inner = RectD.Empty;
            if (node.IsDirectory && node.HasChildren)
            {
                if (r.Width >= o.MinHeaderWidth && r.Height >= o.HeaderHeight + o.Padding + 2 * o.MinCellSize)
                {
                    header = new RectD(r.X, r.Y, r.Width, o.HeaderHeight);
                    inner = r.Deflate(o.Padding, o.HeaderHeight, o.Padding, o.Padding);
                }
                else if (r.Width >= 4 * o.MinCellSize && r.Height >= 4 * o.MinCellSize)
                {
                    inner = r.Deflate(o.Padding);
                }
            }

            cells.Add(new TreemapCell { Node = node, Bounds = r, Depth = depth, Header = header });

            if (!inner.IsEmpty)
                LayoutChildren(node, inner, depth + 1, o, cells);
        }
    }
}
