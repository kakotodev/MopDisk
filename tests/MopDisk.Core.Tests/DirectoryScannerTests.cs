using MopDisk.Core.Scanning;

namespace MopDisk.Core.Tests;

public sealed class DirectoryScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mopdisk-tests-" + Guid.NewGuid().ToString("N"));

    public DirectoryScannerTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private void WriteFile(string relative, int size)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    [Fact]
    public async Task Aggregates_sizes_and_counts_recursively()
    {
        WriteFile("a.bin", 100);
        WriteFile("sub/b.bin", 200);
        WriteFile("sub/deep/c.bin", 300);
        WriteFile("other/d.bin", 50);

        var root = await new DirectoryScanner().ScanAsync(_root);

        Assert.Equal(650, root.Size);
        Assert.Equal(4, root.FileCount);
        Assert.Equal(3, root.DirectoryCount);

        var sub = root.Children.Single(c => c.Name == "sub");
        Assert.Equal(500, sub.Size);
        Assert.Equal(Path.Combine(_root, "sub", "deep", "c.bin"),
            sub.Children.Single(c => c.Name == "deep").Children.Single().FullPath);
    }

    [Fact]
    public async Task Children_are_sorted_by_size_descending()
    {
        WriteFile("small.bin", 10);
        WriteFile("large.bin", 1000);
        WriteFile("medium.bin", 100);

        var root = await new DirectoryScanner().ScanAsync(_root);

        Assert.Equal(["large.bin", "medium.bin", "small.bin"], root.Children.Select(c => c.Name));
    }

    [Fact]
    public async Task Reports_final_progress()
    {
        WriteFile("x/y.bin", 42);
        ScanProgress? last = null;
        var progress = new SyncProgress<ScanProgress>(p => last = p);

        await new DirectoryScanner().ScanAsync(_root, progress);

        Assert.NotNull(last);
        Assert.Equal(1, last!.Value.FilesScanned);
        Assert.Equal(42, last.Value.BytesScanned);
    }

    [Fact]
    public async Task Cancellation_throws_OperationCanceledException()
    {
        for (var i = 0; i < 20; i++) WriteFile($"d{i}/f.bin", 1);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new DirectoryScanner().ScanAsync(_root, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task Missing_directory_throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => new DirectoryScanner().ScanAsync(Path.Combine(_root, "nope")));
    }

    [Fact]
    public async Task Unreadable_directory_is_flagged_not_fatal()
    {
        if (OperatingSystem.IsWindows()) return; // droits POSIX utilisés ci-dessous
        WriteFile("ok.bin", 10);
        var locked = Path.Combine(_root, "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllBytes(Path.Combine(locked, "secret.bin"), new byte[5]);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            if (Environment.UserName == "root") return; // root lit tout, test non pertinent
            var root = await new DirectoryScanner().ScanAsync(_root);
            Assert.True(root.Children.Single(c => c.Name == "locked").IsInaccessible);
            Assert.Equal(10, root.Size);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>IProgress synchrone (Progress&lt;T&gt; poste sur le pool, ce qui rend les tests instables).</summary>
    private sealed class SyncProgress<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }
}
