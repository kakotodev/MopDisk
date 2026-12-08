using MopDisk.Core.Treemap;
using static MopDisk.Core.Tests.TestTree;

namespace MopDisk.Core.Tests;

public class TreemapBuilderTests
{
    [Fact]
    public void Builds_nested_cells_with_children_inside_parents()
    {
        var root = Dir("root",
            Dir("big", File("a.bin", 4000), File("b.bin", 2000)),
            File("c.iso", 3000),
            Dir("small", File("d.txt", 1000)));

        var cells = TreemapBuilder.Build(root, new RectD(0, 0, 800, 600));

        var big = cells.Single(c => c.Node.Name == "big");
        var a = cells.Single(c => c.Node.Name == "a.bin");
        Assert.Equal(0, big.Depth);
        Assert.Equal(1, a.Depth);
        Assert.True(big.HasHeader);
        Assert.True(a.Bounds.X >= big.Bounds.X && a.Bounds.Right <= big.Bounds.Right + 1e-6);
        Assert.True(a.Bounds.Y >= big.Header.Bottom - 1e-6);
    }

    [Fact]
    public void Tiny_items_are_not_emitted()
    {
        var root = Dir("root", File("huge", 1_000_000_000), File("tiny", 1));
        var cells = TreemapBuilder.Build(root, new RectD(0, 0, 200, 200));
        Assert.Contains(cells, c => c.Node.Name == "huge");
        Assert.DoesNotContain(cells, c => c.Node.Name == "tiny");
    }

    [Fact]
    public void HitTest_returns_deepest_cell()
    {
        var root = Dir("root", Dir("folder", File("only.bin", 100)));
        var cells = TreemapBuilder.Build(root, new RectD(0, 0, 400, 300));

        var hit = TreemapBuilder.HitTest(cells, 200, 150);
        Assert.NotNull(hit);
        Assert.Equal("only.bin", hit!.Node.Name);

        var header = TreemapBuilder.HitTest(cells, 200, 5);
        Assert.Equal("folder", header!.Node.Name);
    }

    [Fact]
    public void Empty_root_gives_no_cells()
    {
        Assert.Empty(TreemapBuilder.Build(Dir("empty"), new RectD(0, 0, 100, 100)));
    }
}
