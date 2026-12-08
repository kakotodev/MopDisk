using System.IO;
using MopDisk.Core.Formatting;

namespace MopDisk.App.ViewModels;

/// <summary>Un lecteur proposé sur l'écran d'accueil.</summary>
public sealed class DriveItem
{
    public required string Path { get; init; }
    public required string Label { get; init; }
    public required long TotalBytes { get; init; }
    public required long FreeBytes { get; init; }

    public long UsedBytes => TotalBytes - FreeBytes;
    public double UsedRatio => TotalBytes > 0 ? (double)UsedBytes / TotalBytes : 0;
    public string Summary => $"{SizeFormatter.Format(FreeBytes)} libres sur {SizeFormatter.Format(TotalBytes)}";

    public static IEnumerable<DriveItem> GetReadyDrives()
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            DriveItem? item = null;
            try
            {
                if (!d.IsReady) continue;
                var name = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Disque local" : d.VolumeLabel;
                item = new DriveItem
                {
                    Path = d.RootDirectory.FullName,
                    Label = $"{name} ({d.Name.TrimEnd('\\')})",
                    TotalBytes = d.TotalSize,
                    FreeBytes = d.TotalFreeSpace,
                };
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (item is not null) yield return item;
        }
    }
}
