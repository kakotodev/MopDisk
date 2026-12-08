using Microsoft.Win32.SafeHandles;

namespace MopDisk.Core.Scanning.Ntfs;

/// <summary>Lecture brute d'un volume (périphérique \\.\C: ou fichier image pour les tests).</summary>
public interface IVolumeReader : IDisposable
{
    /// <summary>Lit exactement <paramref name="buffer"/>.Length octets à la position donnée.</summary>
    void ReadExactly(long offset, Span<byte> buffer);
}

/// <summary>Lecteur basé sur un handle (fonctionne pour un volume brut comme pour un fichier).</summary>
public sealed class HandleVolumeReader(SafeFileHandle handle) : IVolumeReader
{
    public static HandleVolumeReader OpenFile(string path) =>
        new(File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

    public void ReadExactly(long offset, Span<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            var read = RandomAccess.Read(handle, buffer, offset);
            if (read <= 0) throw new EndOfStreamException($"Lecture impossible à l'offset {offset}.");
            buffer = buffer[read..];
            offset += read;
        }
    }

    public void Dispose() => handle.Dispose();
}
