using System.Diagnostics;
using System.IO.Enumeration;

namespace MopDisk.Core.Scanning;

/// <summary>
/// Scanner basé sur l'API d'énumération de .NET (FindFirstFile/FindNextFile sous Windows).
/// Parcourt les dossiers en parallèle, est annulable, et tolère les accès refusés.
/// </summary>
public sealed class DirectoryScanner : IDiskScanner
{
    // Au-delà de cette profondeur, on parcourt séquentiellement (le parallélisme
    // des niveaux supérieurs suffit à occuper tous les cœurs).
    private const int ParallelDepth = 4;

    private readonly ScanOptions _options;

    public DirectoryScanner(ScanOptions? options = null)
    {
        _options = options ?? ScanOptions.Default;
    }

    public async Task<FsNode> ScanAsync(
        string rootPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var fullPath = Path.GetFullPath(rootPath);
        if (!Directory.Exists(fullPath))
            throw new DirectoryNotFoundException($"Dossier introuvable : {fullPath}");

        var state = new ScanState(cancellationToken);
        var root = new FsNode(fullPath, isDirectory: true)
        {
            LastWriteTimeUtc = Directory.GetLastWriteTimeUtc(fullPath),
        };

        using var reporterCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var reporter = progress is null
            ? Task.CompletedTask
            : ReportLoopAsync(state, progress, reporterCts.Token);

        try
        {
            await Task.Run(() => ScanDirectory(root, fullPath, 0, state), cancellationToken).ConfigureAwait(false);
        }
        catch (AggregateException ex) when (cancellationToken.IsCancellationRequested
                                            && ex.Flatten().InnerExceptions.All(e => e is OperationCanceledException))
        {
            throw new OperationCanceledException(cancellationToken);
        }
        finally
        {
            reporterCts.Cancel();
            try { await reporter.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(state.Snapshot(fullPath));
        return root;
    }

    private void ScanDirectory(FsNode node, string path, int depth, ScanState state)
    {
        state.Token.ThrowIfCancellationRequested();
        state.CurrentPath = path;
        Interlocked.Increment(ref state.Directories);

        List<(FsNode Node, string Path)>? subDirs = null;
        long filesSize = 0, fileCount = 0;

        try
        {
            var enumerable = new FileSystemEnumerable<Entry>(
                path,
                static (ref FileSystemEntry e) => new Entry(
                    e.FileName.ToString(), e.IsDirectory, e.Length, e.LastWriteTimeUtc.UtcDateTime, e.Attributes),
                new EnumerationOptions
                {
                    IgnoreInaccessible = false,
                    RecurseSubdirectories = false,
                    AttributesToSkip = 0,
                    ReturnSpecialDirectories = false,
                });

            foreach (var entry in enumerable)
            {
                if (entry.IsDirectory)
                {
                    var child = new FsNode(entry.Name, isDirectory: true)
                    {
                        LastWriteTimeUtc = entry.LastWriteUtc,
                        IsReparsePoint = entry.Attributes.HasFlag(FileAttributes.ReparsePoint),
                    };
                    node.AddChild(child);
                    if (!child.IsReparsePoint || _options.FollowReparsePoints)
                        (subDirs ??= []).Add((child, Path.Combine(path, entry.Name)));
                }
                else
                {
                    var child = new FsNode(entry.Name, isDirectory: false)
                    {
                        Size = entry.Length,
                        FileCount = 1,
                        LastWriteTimeUtc = entry.LastWriteUtc,
                    };
                    node.AddChild(child);
                    filesSize += entry.Length;
                    fileCount++;
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            node.IsInaccessible = true;
            Interlocked.Increment(ref state.Inaccessible);
        }

        Interlocked.Add(ref state.Files, fileCount);
        Interlocked.Add(ref state.Bytes, filesSize);

        if (subDirs is not null)
        {
            if (depth < ParallelDepth && subDirs.Count > 1)
            {
                Parallel.ForEach(
                    subDirs,
                    new ParallelOptions
                    {
                        CancellationToken = state.Token,
                        MaxDegreeOfParallelism = _options.MaxDegreeOfParallelism,
                    },
                    sd => ScanDirectory(sd.Node, sd.Path, depth + 1, state));
            }
            else
            {
                foreach (var sd in subDirs)
                    ScanDirectory(sd.Node, sd.Path, depth + 1, state);
            }
        }

        Aggregate(node);
    }

    /// <summary>Calcule les totaux d'un dossier à partir de ses enfants (déjà agrégés).</summary>
    internal static void Aggregate(FsNode node)
    {
        long size = 0, files = 0, dirs = 0;
        foreach (var c in node.Children)
        {
            size += c.Size;
            files += c.FileCount;
            if (c.IsDirectory) dirs += 1 + c.DirectoryCount;
        }
        node.Size = size;
        node.FileCount = files;
        node.DirectoryCount = dirs;
        node.SortChildrenBySize();
    }

    private async Task ReportLoopAsync(ScanState state, IProgress<ScanProgress> progress, CancellationToken token)
    {
        using var timer = new PeriodicTimer(_options.ProgressInterval);
        while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            progress.Report(state.Snapshot(state.CurrentPath));
    }

    private readonly record struct Entry(string Name, bool IsDirectory, long Length, DateTime LastWriteUtc, FileAttributes Attributes);

    private sealed class ScanState(CancellationToken token)
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        public readonly CancellationToken Token = token;
        public long Files;
        public long Directories;
        public long Bytes;
        public long Inaccessible;
        public volatile string CurrentPath = string.Empty;

        public ScanProgress Snapshot(string currentPath) => new(
            Interlocked.Read(ref Files),
            Interlocked.Read(ref Directories),
            Interlocked.Read(ref Bytes),
            Interlocked.Read(ref Inaccessible),
            currentPath,
            _stopwatch.Elapsed);
    }
}
