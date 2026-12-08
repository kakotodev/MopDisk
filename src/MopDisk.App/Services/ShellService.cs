using System.Diagnostics;
using System.IO;
using System.Windows;

namespace MopDisk.App.Services;

/// <summary>Interactions avec l'Explorateur Windows et le presse-papiers.</summary>
public static class ShellService
{
    /// <summary>Ouvre l'Explorateur sur le dossier, ou sur le dossier parent en sélectionnant le fichier.</summary>
    public static void OpenInExplorer(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            else if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else
            {
                MessageBox.Show($"Ce chemin n'existe plus :\n{path}", "MopDisk", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Impossible d'ouvrir l'Explorateur :\n{ex.Message}", "MopDisk", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public static void CopyToClipboard(string text)
    {
        try { Clipboard.SetText(text); }
        catch { /* le presse-papiers peut être verrouillé par une autre appli */ }
    }
}
