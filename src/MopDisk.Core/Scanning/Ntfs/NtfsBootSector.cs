using System.Buffers.Binary;

namespace MopDisk.Core.Scanning.Ntfs;

/// <summary>Informations utiles du secteur de démarrage NTFS.</summary>
internal sealed record NtfsBootSector(int BytesPerSector, int BytesPerCluster, long MftLcn, int BytesPerRecord)
{
    public static NtfsBootSector Parse(ReadOnlySpan<byte> sector)
    {
        if (sector.Length < 512 || !sector.Slice(3, 8).SequenceEqual("NTFS    "u8))
            throw new NotSupportedException("Ce volume n'est pas NTFS.");

        int bytesPerSector = BinaryPrimitives.ReadUInt16LittleEndian(sector[0x0B..]);
        int spcRaw = sector[0x0D];
        // Au-delà de 0x80, la valeur est un exposant négatif (clusters > 64 Ko).
        var sectorsPerCluster = spcRaw <= 0x80 ? spcRaw : 1 << (256 - spcRaw);
        var bytesPerCluster = bytesPerSector * sectorsPerCluster;
        var mftLcn = BinaryPrimitives.ReadInt64LittleEndian(sector[0x30..]);
        var cpr = (sbyte)sector[0x40];
        var bytesPerRecord = cpr > 0 ? cpr * bytesPerCluster : 1 << -cpr;

        if (bytesPerSector is < 512 or > 4096 || bytesPerCluster <= 0 || bytesPerRecord is < 512 or > 65536 || mftLcn <= 0)
            throw new NotSupportedException("Secteur de démarrage NTFS invalide.");

        return new NtfsBootSector(bytesPerSector, bytesPerCluster, mftLcn, bytesPerRecord);
    }
}
