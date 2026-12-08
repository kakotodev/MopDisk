using MopDisk.Core.Scanning;

namespace MopDisk.Core.Tests;

/// <summary>Petit utilitaire pour fabriquer des arbres en mémoire.</summary>
internal static class TestTree
{
    public static FsNode Dir(string name, params FsNode[] children)
    {
        var d = new FsNode(name, isDirectory: true);
        foreach (var c in children) d.AddChild(c);
        DirectoryScanner.Aggregate(d);
        return d;
    }

    public static FsNode File(string name, long size) =>
        new(name, isDirectory: false) { Size = size, FileCount = 1 };
}
