using MopDisk.Core.Scanning;
using static MopDisk.Core.Tests.TestTree;

namespace MopDisk.Core.Tests;

public class FsTreeTests
{
    [Fact]
    public void Remove_updates_all_ancestors_and_resorts()
    {
        var target = Dir("target", File("x", 700), Dir("inner", File("y", 100)));
        var a = Dir("a", target, File("keep", 50));
        var b = Dir("b", File("z", 600));
        var root = Dir("root", a, b);
        Assert.Equal("a", root.Children[0].Name);

        Assert.True(FsTree.Remove(target));

        Assert.Null(target.Parent);
        Assert.Equal(50, a.Size);
        Assert.Equal(1, a.FileCount);
        Assert.Equal(0, a.DirectoryCount);
        Assert.Equal(650, root.Size);
        Assert.Equal(2, root.FileCount);
        Assert.Equal(2, root.DirectoryCount);
        Assert.Equal("b", root.Children[0].Name); // b est maintenant le plus gros
    }

    [Fact]
    public void Removing_the_root_does_nothing()
    {
        var root = Dir("root", File("f", 1));
        Assert.False(FsTree.Remove(root));
        Assert.Equal(1, root.Size);
    }

    [Fact]
    public void IsSelfOrDescendantOf_walks_parents()
    {
        var leaf = File("leaf", 1);
        var mid = Dir("mid", leaf);
        var root = Dir("root", mid);
        Assert.True(FsTree.IsSelfOrDescendantOf(leaf, root));
        Assert.True(FsTree.IsSelfOrDescendantOf(mid, mid));
        Assert.False(FsTree.IsSelfOrDescendantOf(root, mid));
    }
}
