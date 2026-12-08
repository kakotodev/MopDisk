using MopDisk.Core.Treemap;

namespace MopDisk.Core.Tests;

public class SquarifiedLayoutTests
{
    private const double Eps = 1e-6;

    [Fact]
    public void Areas_are_proportional_to_weights_and_fill_bounds()
    {
        var weights = new double[] { 6, 6, 4, 3, 2, 2, 1 };
        var bounds = new RectD(0, 0, 600, 400);

        var rects = SquarifiedLayout.Layout(weights, bounds);

        var total = weights.Sum();
        for (var i = 0; i < weights.Length; i++)
            Assert.Equal(weights[i] / total * bounds.Area, rects[i].Area, 3);
        Assert.Equal(bounds.Area, rects.Sum(r => r.Area), 3);
    }

    [Fact]
    public void Rectangles_stay_inside_bounds_and_do_not_overlap()
    {
        var rnd = new Random(42);
        var weights = Enumerable.Range(0, 200).Select(_ => rnd.NextDouble() * 1000 + 1).ToArray();
        var bounds = new RectD(10, 20, 800, 500);

        var rects = SquarifiedLayout.Layout(weights, bounds);

        foreach (var r in rects)
        {
            Assert.True(r.X >= bounds.X - Eps && r.Y >= bounds.Y - Eps);
            Assert.True(r.Right <= bounds.Right + Eps && r.Bottom <= bounds.Bottom + Eps);
        }

        for (var i = 0; i < rects.Length; i++)
        for (var j = i + 1; j < rects.Length; j++)
        {
            var a = rects[i];
            var b = rects[j];
            var ox = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
            var oy = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
            Assert.False(ox > Eps && oy > Eps, $"Chevauchement entre {i} et {j}");
        }
    }

    [Fact]
    public void Paper_example_gives_reasonable_aspect_ratios()
    {
        // Exemple de l'article original : 6,6,4,3,2,2,1 dans un rectangle 6x4.
        var rects = SquarifiedLayout.Layout([6, 6, 4, 3, 2, 2, 1], new RectD(0, 0, 6, 4));
        foreach (var r in rects)
        {
            var ratio = Math.Max(r.Width / r.Height, r.Height / r.Width);
            Assert.True(ratio <= 3.01, $"Ratio trop élevé : {ratio}");
        }
    }

    [Fact]
    public void Result_order_matches_input_order_even_when_unsorted()
    {
        var rects = SquarifiedLayout.Layout([1, 10, 5], new RectD(0, 0, 160, 100));
        Assert.True(rects[1].Area > rects[2].Area);
        Assert.True(rects[2].Area > rects[0].Area);
    }

    [Fact]
    public void Zero_and_negative_weights_get_empty_rects()
    {
        var rects = SquarifiedLayout.Layout([0, 5, -3, 5], new RectD(0, 0, 100, 100));
        Assert.True(rects[0].IsEmpty);
        Assert.True(rects[2].IsEmpty);
        Assert.Equal(5000, rects[1].Area, 3);
    }

    [Fact]
    public void Empty_input_or_bounds_returns_empty()
    {
        Assert.Empty(SquarifiedLayout.Layout([], new RectD(0, 0, 10, 10)));
        Assert.All(SquarifiedLayout.Layout([1, 2], RectD.Empty), r => Assert.True(r.IsEmpty));
    }
}
