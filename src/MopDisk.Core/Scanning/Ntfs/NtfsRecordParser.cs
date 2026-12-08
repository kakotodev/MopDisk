using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace MopDisk.Core.Scanning.Ntfs;

/// <summary>Une plage de clusters d'un attribut non résident.</summary>
internal readonly record struct DataRun(long Lcn, long ClusterCount)
{
    public bool IsSparse => Lcn < 0;
}

/// <summary>Ce qu'on extrait d'un enregistrement FILE de la MFT.</summary>
internal struct MftRecordInfo
{
    public bool InUse;
    public bool IsDirectory;
    public ushort Sequence;
    public long BaseRecord;          // 0 = enregistrement de base
    public long ParentRecord;        // -1 = inconnu
    public ushort ParentSequence;
    public string? Name;
    public int NamePriority;         // plus grand = meilleur nom (Win32 > POSIX > DOS)
    public bool HasSize;
    public long Size;
    public uint Attributes;
    public bool HasAttributes;
    public long LastWriteFileTime;
}

/// <summary>Décodage bas niveau des enregistrements FILE et des listes de runs.</summary>
internal static class NtfsRecordParser
{
    private const uint AttrStandardInformation = 0x10;
    private const uint AttrFileName = 0x30;
    private const uint AttrData = 0x80;
    private const uint AttrEnd = 0xFFFFFFFF;
    private const int FixupStride = 512;
    public const long RecordMask = 0x0000_FFFF_FFFF_FFFF;

    /// <summary>
    /// Applique le tableau de correction (« update sequence ») : les 2 derniers octets de chaque bloc
    /// de 512 octets ont été remplacés par un numéro de contrôle à l'écriture.
    /// Retourne false si l'enregistrement est corrompu ou n'est pas un FILE.
    /// </summary>
    public static bool ApplyFixup(Span<byte> record)
    {
        if (record.Length < 48 || !record[..4].SequenceEqual("FILE"u8)) return false;
        int usaOffset = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        int usaCount = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        if (usaCount == 0 || usaOffset + usaCount * 2 > record.Length || (usaCount - 1) * FixupStride > record.Length)
            return false;

        var usn = BinaryPrimitives.ReadUInt16LittleEndian(record[usaOffset..]);
        for (var i = 1; i < usaCount; i++)
        {
            var pos = i * FixupStride - 2;
            if (BinaryPrimitives.ReadUInt16LittleEndian(record[pos..]) != usn) return false;
            record[pos] = record[usaOffset + i * 2];
            record[pos + 1] = record[usaOffset + i * 2 + 1];
        }
        return true;
    }

    /// <summary>Lit l'enregistrement (déjà corrigé par <see cref="ApplyFixup"/>).</summary>
    public static void Parse(ReadOnlySpan<byte> rec, ref MftRecordInfo info)
    {
        info = default;
        info.ParentRecord = -1;
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x16..]);
        info.InUse = (flags & 0x01) != 0;
        info.IsDirectory = (flags & 0x02) != 0;
        info.Sequence = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x10..]);
        info.BaseRecord = (long)(BinaryPrimitives.ReadUInt64LittleEndian(rec[0x20..]) & RecordMask);
        if (!info.InUse) return;

        int usedSize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(rec[0x18..]), (uint)rec.Length);
        int offset = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x14..]);

        while (offset + 16 <= usedSize)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(rec[offset..]);
            if (type == AttrEnd) break;
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(rec[(offset + 4)..]);
            if (length < 16 || offset + length > usedSize) break;
            var attr = rec.Slice(offset, length);
            var nonResident = attr[8] != 0;
            var nameLength = attr[9];

            switch (type)
            {
                case AttrStandardInformation when !nonResident:
                {
                    var value = ResidentValue(attr);
                    if (value.Length >= 0x24)
                    {
                        info.LastWriteFileTime = BinaryPrimitives.ReadInt64LittleEndian(value[0x08..]);
                        info.Attributes = BinaryPrimitives.ReadUInt32LittleEndian(value[0x20..]);
                        info.HasAttributes = true;
                    }
                    break;
                }
                case AttrFileName when !nonResident:
                    ReadFileName(ResidentValue(attr), ref info);
                    break;
                case AttrData when nameLength == 0: // flux principal uniquement (pas les flux alternatifs)
                    if (!nonResident)
                    {
                        info.Size = BinaryPrimitives.ReadUInt32LittleEndian(attr[0x10..]);
                        info.HasSize = true;
                    }
                    else if (BinaryPrimitives.ReadInt64LittleEndian(attr[0x10..]) == 0 && attr.Length >= 0x40)
                    {
                        // La taille n'est valable que dans le premier segment (VCN 0).
                        info.Size = BinaryPrimitives.ReadInt64LittleEndian(attr[0x30..]);
                        info.HasSize = true;
                    }
                    break;
            }

            offset += length;
        }
    }

    private static ReadOnlySpan<byte> ResidentValue(ReadOnlySpan<byte> attr)
    {
        var len = (int)BinaryPrimitives.ReadUInt32LittleEndian(attr[0x10..]);
        int off = BinaryPrimitives.ReadUInt16LittleEndian(attr[0x14..]);
        return off + len <= attr.Length ? attr.Slice(off, len) : default;
    }

    private static void ReadFileName(ReadOnlySpan<byte> value, ref MftRecordInfo info)
    {
        if (value.Length < 0x42) return;
        int charCount = value[0x40];
        if (value.Length < 0x42 + charCount * 2) return;

        // Espaces de noms : 0 POSIX, 1 Win32, 2 DOS (8.3), 3 Win32+DOS.
        var priority = value[0x41] switch { 1 or 3 => 3, 0 => 2, _ => 1 };
        if (info.Name is not null && priority <= info.NamePriority) return;

        var parent = BinaryPrimitives.ReadUInt64LittleEndian(value);
        info.ParentRecord = (long)(parent & RecordMask);
        info.ParentSequence = (ushort)(parent >> 48);
        info.Name = new string(MemoryMarshal.Cast<byte, char>(value.Slice(0x42, charCount * 2)));
        info.NamePriority = priority;
    }

    /// <summary>Trouve l'attribut $DATA principal et décode sa liste de runs (utilisé pour $MFT).</summary>
    public static (List<DataRun> Runs, long DataSize)? ReadUnnamedDataRuns(ReadOnlySpan<byte> rec)
    {
        int usedSize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(rec[0x18..]), (uint)rec.Length);
        int offset = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x14..]);
        while (offset + 16 <= usedSize)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(rec[offset..]);
            if (type == AttrEnd) break;
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(rec[(offset + 4)..]);
            if (length < 16 || offset + length > usedSize) break;
            var attr = rec.Slice(offset, length);
            if (type == AttrData && attr[9] == 0 && attr[8] != 0 && attr.Length >= 0x40)
            {
                int runOffset = BinaryPrimitives.ReadUInt16LittleEndian(attr[0x20..]);
                var dataSize = BinaryPrimitives.ReadInt64LittleEndian(attr[0x30..]);
                return (DecodeRuns(attr[runOffset..]), dataSize);
            }
            offset += length;
        }
        return null;
    }

    /// <summary>Décode une liste de runs NTFS (longueurs non signées, décalages signés relatifs).</summary>
    public static List<DataRun> DecodeRuns(ReadOnlySpan<byte> data)
    {
        var runs = new List<DataRun>();
        long lcn = 0;
        var pos = 0;
        while (pos < data.Length && data[pos] != 0)
        {
            var header = data[pos++];
            var lenSize = header & 0x0F;
            var offSize = header >> 4;
            if (lenSize == 0 || lenSize > 8 || offSize > 8 || pos + lenSize + offSize > data.Length)
                throw new InvalidDataException("Liste de runs NTFS invalide.");

            long length = 0;
            for (var i = 0; i < lenSize; i++) length |= (long)data[pos + i] << (8 * i);
            pos += lenSize;

            if (offSize == 0)
            {
                runs.Add(new DataRun(-1, length)); // zone creuse
                continue;
            }

            long delta = 0;
            for (var i = 0; i < offSize; i++) delta |= (long)data[pos + i] << (8 * i);
            // Extension du signe.
            if ((data[pos + offSize - 1] & 0x80) != 0 && offSize < 8) delta |= -1L << (8 * offSize);
            pos += offSize;

            lcn += delta;
            runs.Add(new DataRun(lcn, length));
        }
        return runs;
    }
}
