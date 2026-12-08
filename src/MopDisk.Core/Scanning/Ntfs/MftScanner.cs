using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MopDisk.Core.Scanning.Ntfs;

/// <summary>
/// Scanner ultra-rapide : lit directement la table MFT d'un volume NTFS au lieu de parcourir
/// les dossiers un par un. Nécessite les droits administrateur (ouverture de \\.\C:).
/// Les tailles sont les tailles logiques du flux principal, comme le scanner classique.
/// </summary>
public sealed class MftScanner : IDiskScanner
{
    private const int RootRecord = 5;
    private const int FirstUserRecord = 16;   // 0..15 = fichiers système ($MFT, $LogFile…)
    private const uint ReparsePointAttribute = 0x400;
    private const int ChunkBytes = 4 * 1024 * 1024;

    /// <summary>Le scan MFT est-il envisageable pour ce chemin ? (Windows, disque local NTFS)</summary>
    public static bool IsSupported(string path, out string reason)
    {
        if (!OperatingSystem.IsWindows())
        {
            reason = "Le scan MFT n'existe que sous Windows.";
            return false;
        }
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (root is null || root.Length < 2 || root[1] != ':')
            {
                reason = "Le scan MFT nécessite une lettre de lecteur (pas de chemin réseau).";
                return false;
            }
            var drive = new DriveInfo(root);
            if (!string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"Le lecteur {root} est en {drive.DriveFormat}, pas en NTFS.";
                return false;
            }
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                reason = "Le scan MFT ne fonctionne que sur un disque local.";
                return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            reason = ex.Message;
            return false;
        }
        reason = string.Empty;
        return true;
    }

    public Task<FsNode> ScanAsync(string rootPath, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        var fullPath = Path.GetFullPath(rootPath);
        if (!IsSupported(fullPath, out var reason)) throw new NotSupportedException(reason);

        var volumeRoot = Path.GetPathRoot(fullPath)!;                // "C:\"
        var relative = Path.GetRelativePath(volumeRoot, fullPath);   // "Users\Lam" ou "."
        return Task.Run(() =>
        {
            using var reader = OpenVolume(volumeRoot);
            return ScanVolume(reader, volumeRoot, relative == "." ? string.Empty : relative, progress, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>
    /// Lit la MFT depuis un lecteur de volume et construit l'arbre de <paramref name="relativePath"/>.
    /// Public pour permettre les tests sur une image disque.
    /// </summary>
    public static FsNode ScanVolume(
        IVolumeReader reader,
        string volumeRoot,
        string relativePath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        // 1. Secteur de démarrage.
        var bootBuffer = new byte[4096];
        reader.ReadExactly(0, bootBuffer);
        var boot = NtfsBootSector.Parse(bootBuffer);

        // 2. Enregistrement 0 = $MFT lui-même : il donne l'emplacement (les runs) de toute la table.
        var recordSize = boot.BytesPerRecord;
        var firstRead = Math.Max(recordSize, boot.BytesPerSector);
        var record0 = new byte[firstRead];
        reader.ReadExactly(boot.MftLcn * boot.BytesPerCluster, record0);
        if (!NtfsRecordParser.ApplyFixup(record0.AsSpan(0, recordSize)))
            throw new InvalidDataException("Enregistrement $MFT illisible.");
        var mftData = NtfsRecordParser.ReadUnnamedDataRuns(record0.AsSpan(0, recordSize))
                      ?? throw new InvalidDataException("Attribut $DATA de $MFT introuvable.");

        var runs = mftData.Runs;
        var mapped = runs.Sum(r => r.ClusterCount) * boot.BytesPerCluster;
        if (mapped < mftData.DataSize)
            throw new NotSupportedException("$MFT trop fragmentée (liste d'attributs) : scan MFT non pris en charge.");

        var recordCount = (int)Math.Min(mftData.DataSize / recordSize, int.MaxValue);
        var infos = new MftRecordInfo[recordCount];

        // 3. Lecture séquentielle de toute la MFT par gros blocs.
        var recordsPerChunk = Math.Max(1, ChunkBytes / recordSize);
        var buffer = new byte[recordsPerChunk * recordSize];
        var lastReport = TimeSpan.Zero;
        var temp = new MftRecordInfo();

        for (var first = 0; first < recordCount; first += recordsPerChunk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(recordsPerChunk, recordCount - first);
            var span = buffer.AsSpan(0, count * recordSize);
            ReadVirtual(reader, runs, boot.BytesPerCluster, (long)first * recordSize, span);

            for (var i = 0; i < count; i++)
            {
                var rec = span.Slice(i * recordSize, recordSize);
                if (!NtfsRecordParser.ApplyFixup(rec)) continue;
                NtfsRecordParser.Parse(rec, ref temp);
                if (!temp.InUse) continue;

                var index = first + i;
                if (temp.BaseRecord == 0)
                    MergeBase(ref infos[index], in temp);
                else if (temp.BaseRecord < recordCount)
                    MergeExtension(ref infos[temp.BaseRecord], in temp);
            }

            if (progress is not null && stopwatch.Elapsed - lastReport > TimeSpan.FromMilliseconds(100))
            {
                lastReport = stopwatch.Elapsed;
                var percent = (int)(100L * (first + count) / recordCount);
                progress.Report(new ScanProgress(first + count, 0, 0, 0, $"Lecture de la MFT de {volumeRoot} : {percent} %", stopwatch.Elapsed));
            }
        }

        // 4. Construction de l'arbre à partir des références « parent ».
        var root = BuildTree(infos, volumeRoot, out var files, out var dirs);
        cancellationToken.ThrowIfCancellationRequested();

        var target = FindRelative(root, relativePath)
                     ?? throw new DirectoryNotFoundException($"Dossier introuvable dans la MFT : {Path.Combine(volumeRoot, relativePath)}");
        if (target != root)
        {
            target.Name = Path.Combine(volumeRoot, relativePath).TrimEnd(Path.DirectorySeparatorChar);
            target.Parent = null;
        }

        AggregateSubtree(target);
        progress?.Report(new ScanProgress(target.FileCount, target.DirectoryCount, target.Size, 0, target.Name, stopwatch.Elapsed));
        return target;
    }

    private static void MergeBase(ref MftRecordInfo target, in MftRecordInfo src)
    {
        // Une extension a pu être lue avant : on garde ses informations si elles sont meilleures.
        var extName = target.Name;
        var extPriority = target.NamePriority;
        var extParent = target.ParentRecord;
        var extParentSeq = target.ParentSequence;
        var extHasSize = target.HasSize;
        var extSize = target.Size;

        target = src;
        if (extName is not null && (target.Name is null || extPriority > target.NamePriority))
        {
            target.Name = extName;
            target.NamePriority = extPriority;
            target.ParentRecord = extParent;
            target.ParentSequence = extParentSeq;
        }
        if (!target.HasSize && extHasSize)
        {
            target.Size = extSize;
            target.HasSize = true;
        }
    }

    private static void MergeExtension(ref MftRecordInfo target, in MftRecordInfo ext)
    {
        if (ext.Name is not null && (target.Name is null || ext.NamePriority > target.NamePriority))
        {
            target.Name = ext.Name;
            target.NamePriority = ext.NamePriority;
            target.ParentRecord = ext.ParentRecord;
            target.ParentSequence = ext.ParentSequence;
        }
        if (ext.HasSize && !target.HasSize)
        {
            target.Size = ext.Size;
            target.HasSize = true;
        }
    }

    /// <summary>Lit une plage de la MFT (adresses « virtuelles ») en suivant ses runs sur le disque.</summary>
    private static void ReadVirtual(IVolumeReader reader, List<DataRun> runs, int clusterSize, long offset, Span<byte> dest)
    {
        long runStart = 0;
        foreach (var run in runs)
        {
            var runBytes = run.ClusterCount * clusterSize;
            if (dest.Length == 0) return;
            if (offset < runStart + runBytes)
            {
                var within = offset - runStart;
                var n = (int)Math.Min(dest.Length, runBytes - within);
                if (run.IsSparse) dest[..n].Clear();
                else reader.ReadExactly(run.Lcn * clusterSize + within, dest[..n]);
                dest = dest[n..];
                offset += n;
            }
            runStart += runBytes;
        }
        dest.Clear();
    }

    private static FsNode BuildTree(MftRecordInfo[] infos, string volumeRoot, out long files, out long dirs)
    {
        files = dirs = 0;
        var nodes = new FsNode?[infos.Length];
        for (var r = 0; r < infos.Length; r++)
        {
            ref var info = ref infos[r];
            if (!info.InUse || info.BaseRecord != 0 || info.Name is null) continue;
            if (r != RootRecord && r < FirstUserRecord) continue;

            var node = new FsNode(r == RootRecord ? volumeRoot : info.Name, info.IsDirectory)
            {
                LastWriteTimeUtc = SafeFileTime(info.LastWriteFileTime),
                IsReparsePoint = info.HasAttributes && (info.Attributes & ReparsePointAttribute) != 0,
            };
            if (!info.IsDirectory)
            {
                node.Size = info.Size;
                node.FileCount = 1;
                files++;
            }
            else dirs++;
            nodes[r] = node;
        }

        var root = nodes.Length > RootRecord ? nodes[RootRecord] : null;
        if (root is null) throw new InvalidDataException("Dossier racine introuvable dans la MFT.");

        for (var r = 0; r < nodes.Length; r++)
        {
            var node = nodes[r];
            if (node is null || r == RootRecord) continue;
            var p = infos[r].ParentRecord;
            if (p < 0 || p >= nodes.Length || nodes[p] is not { IsDirectory: true } parent) continue;
            // Numéro de séquence différent = parent supprimé puis réutilisé : entrée orpheline.
            if (infos[r].ParentSequence != 0 && infos[r].ParentSequence != infos[p].Sequence) continue;
            parent.AddChild(node);
        }
        return root;
    }

    private static DateTime SafeFileTime(long fileTime)
    {
        try { return fileTime > 0 ? DateTime.FromFileTimeUtc(fileTime) : default; }
        catch (ArgumentOutOfRangeException) { return default; }
    }

    private static FsNode? FindRelative(FsNode root, string relativePath)
    {
        var node = root;
        foreach (var part in relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            node = node.Children.FirstOrDefault(c => c.IsDirectory && string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase));
            if (node is null) return null;
        }
        return node;
    }

    /// <summary>Calcule les totaux des dossiers, des feuilles vers la racine (sans récursion).</summary>
    internal static void AggregateSubtree(FsNode root)
    {
        var order = new List<FsNode>();
        var stack = new Stack<FsNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            order.Add(n);
            foreach (var c in n.Children)
                if (c.IsDirectory) stack.Push(c);
        }
        for (var i = order.Count - 1; i >= 0; i--) DirectoryScanner.Aggregate(order[i]);
    }

    private static IVolumeReader OpenVolume(string volumeRoot)
    {
        var device = @"\\.\" + volumeRoot.TrimEnd('\\');   // \\.\C:
        var handle = NativeMethods.CreateFileW(device, NativeMethods.GenericRead,
            NativeMethods.FileShareRead | NativeMethods.FileShareWrite, IntPtr.Zero,
            NativeMethods.OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            if (error == 5) throw new UnauthorizedAccessException("Droits administrateur requis pour lire la MFT.");
            throw new IOException($"Impossible d'ouvrir le volume {device} (erreur {error}).");
        }
        return new HandleVolumeReader(handle);
    }

    private static class NativeMethods
    {
        public const uint GenericRead = 0x80000000;
        public const uint FileShareRead = 0x1;
        public const uint FileShareWrite = 0x2;
        public const uint OpenExisting = 3;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string fileName, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);
    }
}
