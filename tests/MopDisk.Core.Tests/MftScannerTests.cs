using System.IO.Compression;
using MopDisk.Core.Scanning;
using MopDisk.Core.Scanning.Ntfs;

namespace MopDisk.Core.Tests;

/// <summary>
/// Tests du lecteur MFT sur une vraie image NTFS (Fixtures/ntfs-small.img.gz,
/// générée par make-ntfs-fixture.sh avec mkntfs + ntfs-3g).
/// </summary>
public sealed class MftScannerTests : IDisposable
{
    private readonly string _image;

    public MftScannerTests()
    {
        _image = Path.Combine(Path.GetTempPath(), $"mopdisk-ntfs-{Guid.NewGuid():N}.img");
        var gz = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ntfs-small.img.gz");
        using var input = new GZipStream(File.OpenRead(gz), CompressionMode.Decompress);
        using var output = File.Create(_image);
        input.CopyTo(output);
    }

    public void Dispose()
    {
        try { File.Delete(_image); } catch { /* best effort */ }
    }

    private FsNode Scan(string relative = "")
    {
        using var reader = HandleVolumeReader.OpenFile(_image);
        return MftScanner.ScanVolume(reader, "X:" + Path.DirectorySeparatorChar, relative);
    }

    private static FsNode Child(FsNode n, string name) => n.Children.Single(c => c.Name == name);

    [Fact]
    public void Reads_whole_volume_with_exact_sizes()
    {
        var root = Scan();

        // 300000 + 1 Mo (creux) + 12345 + 6 + 3000 + 119 petits fichiers (963 o) + 2
        Assert.Equal(300_000 + 1_048_576 + 12_345 + 6 + 3_000 + 963 + 2, root.Size);
        Assert.Equal(125, root.FileCount);
        Assert.Equal(6, root.DirectoryCount);
        Assert.Equal(["big", "été ünïcode", "docs", "empty"], root.Children.Select(c => c.Name));
    }

    [Fact]
    public void Keeps_unicode_names_and_nesting()
    {
        var root = Scan();
        var cafe = Child(Child(root, "été ünïcode"), "café.bin");
        Assert.Equal(12_345, cafe.Size);
        Assert.False(cafe.IsDirectory);

        var deep = Child(Child(Child(root, "docs"), "sub"), "deep");
        Assert.Equal(119, deep.FileCount);           // f120 a été supprimé
        Assert.DoesNotContain(deep.Children, c => c.Name == "f120.txt");
        Assert.Equal(Path.Combine("X:" + Path.DirectorySeparatorChar, "docs", "sub", "deep", "f1.txt"),
            Child(deep, "f1.txt").FullPath);
    }

    [Fact]
    public void Hard_links_are_counted_once()
    {
        var root = Scan();
        var docs = Child(root, "docs");
        var links = docs.Children.Count(c => c.Name == "link_src.txt")
                    + Child(docs, "sub").Children.Count(c => c.Name.StartsWith("hardlink_", StringComparison.Ordinal));
        Assert.Equal(1, links);
    }

    [Fact]
    public void Can_start_from_a_subfolder()
    {
        var sub = Scan(Path.Combine("docs", "sub"));
        Assert.Null(sub.Parent);
        // Le fichier à liens multiples (2 o) n'est rangé qu'à un seul de ses emplacements.
        var hardLinkHere = sub.Children.Any(c => c.Name.StartsWith("hardlink_", StringComparison.Ordinal)) ? 2 : 0;
        Assert.Equal(3_000 + 963 + hardLinkHere, sub.Size);
        Assert.Equal(Path.Combine("X:" + Path.DirectorySeparatorChar, "docs", "sub"), sub.FullPath);
    }

    [Fact]
    public void Subfolder_lookup_is_case_insensitive()
    {
        Assert.Equal(1_348_576, Scan("BIG").Size);
    }

    [Fact]
    public void Missing_subfolder_throws()
    {
        Assert.Throws<DirectoryNotFoundException>(() => Scan("nope"));
    }

    [Fact]
    public void Non_ntfs_data_is_rejected()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[8192]);
            using var reader = HandleVolumeReader.OpenFile(path);
            Assert.Throws<NotSupportedException>(() => MftScanner.ScanVolume(reader, "X:\\", ""));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Decodes_runs_with_negative_offsets_and_sparse_runs()
    {
        // run1 : 0x10 clusters à LCN 0x1000 ; run2 : creux de 4 ; run3 : 8 clusters à -0x100 (=> 0xF00)
        byte[] data = [0x21, 0x10, 0x00, 0x10, 0x01, 0x04, 0x21, 0x08, 0x00, 0xFF, 0x00];
        var runs = NtfsRecordParser.DecodeRuns(data);
        Assert.Equal([new DataRun(0x1000, 0x10), new DataRun(-1, 4), new DataRun(0xF00, 8)], runs);
    }
}
