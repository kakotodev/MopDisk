namespace MopDisk.Core.Scanning;

/// <summary>
/// Abstraction d'un moteur de scan. Aujourd'hui : <see cref="DirectoryScanner"/> (API .NET standard).
/// Plus tard : un scanner NTFS lisant directement la MFT (beaucoup plus rapide, nécessite les droits admin).
/// </summary>
public interface IDiskScanner
{
    Task<FsNode> ScanAsync(
        string rootPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
