namespace MopDisk.Core.Scanning;

public sealed record ScanOptions
{
    /// <summary>Suivre les liens symboliques / jonctions (désactivé par défaut pour éviter boucles et doublons).</summary>
    public bool FollowReparsePoints { get; init; }

    /// <summary>Nombre max de dossiers lus en parallèle.</summary>
    public int MaxDegreeOfParallelism { get; init; } = Math.Max(2, Environment.ProcessorCount);

    /// <summary>Intervalle minimal entre deux notifications de progression.</summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    public static ScanOptions Default { get; } = new();
}
