namespace MopDisk.Core.Treemap;

/// <summary>
/// Algorithme « Squarified Treemap » (Bruls, Huizing, van Wijk, 2000).
/// Découpe un rectangle en sous-rectangles d'aires proportionnelles aux poids,
/// en cherchant des formes aussi proches du carré que possible.
/// </summary>
public static class SquarifiedLayout
{
    /// <summary>
    /// Calcule la disposition. Le résultat est aligné sur <paramref name="weights"/> :
    /// result[i] est le rectangle du poids i. Les poids nuls ou négatifs reçoivent <see cref="RectD.Empty"/>.
    /// </summary>
    public static RectD[] Layout(IReadOnlyList<double> weights, RectD bounds)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var result = new RectD[weights.Count];
        if (weights.Count == 0 || bounds.IsEmpty) return result;

        // Indices des poids positifs, triés par poids décroissant.
        var order = new List<int>(weights.Count);
        double total = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            if (weights[i] > 0 && double.IsFinite(weights[i]))
            {
                order.Add(i);
                total += weights[i];
            }
        }
        if (order.Count == 0) return result;
        order.Sort((a, b) => weights[b].CompareTo(weights[a]));

        // Conversion des poids en aires (en pixels²).
        var scale = bounds.Area / total;
        var areas = new double[order.Count];
        for (var k = 0; k < order.Count; k++) areas[k] = weights[order[k]] * scale;

        var rects = new RectD[order.Count];
        Squarify(areas, bounds, rects);

        for (var k = 0; k < order.Count; k++) result[order[k]] = rects[k];
        return result;
    }

    /// <summary>
    /// Cœur de l'algorithme. <paramref name="areas"/> doit être trié par ordre décroissant
    /// et sa somme égale à l'aire de <paramref name="rect"/>.
    /// </summary>
    internal static void Squarify(ReadOnlySpan<double> areas, RectD rect, Span<RectD> output)
    {
        var start = 0;
        var n = areas.Length;

        while (start < n)
        {
            if (rect.IsEmpty)
            {
                for (var i = start; i < n; i++) output[i] = RectD.Empty;
                return;
            }

            var shortSide = Math.Min(rect.Width, rect.Height);

            // On ajoute des éléments à la rangée tant que le pire ratio s'améliore.
            var end = start;
            double rowSum = 0;
            var worst = double.PositiveInfinity;
            while (end < n)
            {
                var newSum = rowSum + areas[end];
                // Trié décroissant : max = areas[start], min = areas[end].
                var newWorst = WorstRatio(areas[start], areas[end], newSum, shortSide);
                if (end > start && newWorst > worst) break;
                rowSum = newSum;
                worst = newWorst;
                end++;
            }

            // Dernière rangée : on absorbe les éventuelles erreurs d'arrondi.
            if (end == n) rowSum = Math.Max(rowSum, 1e-12);

            rect = LayoutRow(areas[start..end], rowSum, rect, output[start..end]);
            start = end;
        }
    }

    private static double WorstRatio(double max, double min, double sum, double side)
    {
        if (sum <= 0 || min <= 0) return double.PositiveInfinity;
        var s2 = sum * sum;
        var w2 = side * side;
        return Math.Max(w2 * max / s2, s2 / (w2 * min));
    }

    /// <summary>Place une rangée le long du petit côté et retourne le rectangle restant.</summary>
    private static RectD LayoutRow(ReadOnlySpan<double> row, double rowSum, RectD rect, Span<RectD> output)
    {
        if (rect.Width >= rect.Height)
        {
            // Colonne verticale collée à gauche.
            var colWidth = Math.Min(rowSum / rect.Height, rect.Width);
            var y = rect.Y;
            for (var i = 0; i < row.Length; i++)
            {
                var h = i == row.Length - 1 ? rect.Bottom - y : row[i] / colWidth;
                output[i] = new RectD(rect.X, y, colWidth, Math.Max(0, h));
                y += h;
            }
            return new RectD(rect.X + colWidth, rect.Y, Math.Max(0, rect.Width - colWidth), rect.Height);
        }
        else
        {
            // Rangée horizontale collée en haut.
            var rowHeight = Math.Min(rowSum / rect.Width, rect.Height);
            var x = rect.X;
            for (var i = 0; i < row.Length; i++)
            {
                var w = i == row.Length - 1 ? rect.Right - x : row[i] / rowHeight;
                output[i] = new RectD(x, rect.Y, Math.Max(0, w), rowHeight);
                x += w;
            }
            return new RectD(rect.X, rect.Y + rowHeight, rect.Width, Math.Max(0, rect.Height - rowHeight));
        }
    }
}
