namespace MopDisk.Core.Scanning;

/// <summary>Instantané de la progression d'un scan.</summary>
public readonly record struct ScanProgress(
    long FilesScanned,
    long DirectoriesScanned,
    long BytesScanned,
    long InaccessibleCount,
    string CurrentPath,
    TimeSpan Elapsed);
