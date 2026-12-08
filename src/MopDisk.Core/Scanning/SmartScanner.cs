using MopDisk.Core.Scanning.Ntfs;

namespace MopDisk.Core.Scanning;

public enum ScanEngine
{
    /// <summary>Parcours classique des dossiers.</summary>
    Classic,
    /// <summary>Lecture directe de la MFT NTFS (rapide, admin).</summary>
    Mft,
}

/// <summary>
/// Choisit le meilleur moteur : la MFT si possible (Windows, NTFS, admin),
/// sinon repli automatique sur le scan classique.
/// </summary>
public sealed class SmartScanner(IDiskScanner? mft = null, IDiskScanner? classic = null) : IDiskScanner
{
    private readonly IDiskScanner _mft = mft ?? new MftScanner();
    private readonly IDiskScanner _classic = classic ?? new DirectoryScanner();

    /// <summary>Essayer la MFT d'abord (option « Scan rapide »).</summary>
    public bool PreferMft { get; set; } = true;

    /// <summary>Permet de remplacer le test d'éligibilité (tests).</summary>
    public Func<string, (bool Supported, string Reason)> MftEligibility { get; init; } =
        p => (MftScanner.IsSupported(p, out var r), r);

    public ScanEngine LastEngine { get; private set; } = ScanEngine.Classic;

    /// <summary>Pourquoi le scan rapide n'a pas été utilisé (null s'il l'a été ou s'il était désactivé).</summary>
    public string? LastFallbackReason { get; private set; }

    public async Task<FsNode> ScanAsync(string rootPath, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        LastFallbackReason = null;
        if (PreferMft)
        {
            var (supported, reason) = MftEligibility(rootPath);
            if (supported)
            {
                try
                {
                    var result = await _mft.ScanAsync(rootPath, progress, cancellationToken).ConfigureAwait(false);
                    LastEngine = ScanEngine.Mft;
                    return result;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    reason = ex.Message;
                }
            }
            LastFallbackReason = reason;
        }

        var classicResult = await _classic.ScanAsync(rootPath, progress, cancellationToken).ConfigureAwait(false);
        LastEngine = ScanEngine.Classic;
        return classicResult;
    }
}
