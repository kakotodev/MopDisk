using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;
using Microsoft.VisualBasic.FileIO;

namespace MopDisk.App.Services;

/// <summary>Interactions avec Windows : Explorateur, presse-papiers, suppression, élévation.</summary>
public static class ShellService
{
    /// <summary>Ouvre l'Explorateur sur le dossier, ou sur le dossier parent en sélectionnant le fichier.</summary>
    public static void OpenInExplorer(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else
                Warn($"Ce chemin n'existe plus :\n{path}");
        }
        catch (Exception ex)
        {
            Error($"Impossible d'ouvrir l'Explorateur :\n{ex.Message}");
        }
    }

    /// <summary>Ouvre une adresse https dans le navigateur par défaut.</summary>
    public static void OpenUrl(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Error($"Impossible d'ouvrir le navigateur :\n{ex.Message}");
        }
    }

    public static void CopyToClipboard(string text)
    {
        try { Clipboard.SetText(text); }
        catch { /* le presse-papiers peut être verrouillé par une autre appli */ }
    }

    public static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// <summary>Relance MopDisk en administrateur (invite UAC). Retourne false si l'utilisateur refuse.</summary>
    public static bool RestartAsAdministrator(string? pathToScan)
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return false;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" };
            // ArgumentList gère correctement les guillemets et les « \ » finaux (ex : C:\).
            if (!string.IsNullOrWhiteSpace(pathToScan)) psi.ArgumentList.Add(pathToScan);
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception)
        {
            return false; // UAC refusé
        }
    }

    /// <summary>Résultat d'une tentative de suppression.</summary>
    public enum DeleteOutcome { Deleted, AlreadyGone, Cancelled }

    /// <summary>Supprime un fichier ou un dossier, vers la corbeille ou définitivement.</summary>
    /// <exception cref="IOException">ou <see cref="UnauthorizedAccessException"/> en cas d'échec.</exception>
    public static DeleteOutcome Delete(string path, bool permanently)
    {
        var recycle = permanently ? RecycleOption.DeletePermanently : RecycleOption.SendToRecycleBin;
        try
        {
            if (Directory.Exists(path))
                FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, recycle, UICancelOption.ThrowException);
            else if (File.Exists(path))
                FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, recycle, UICancelOption.ThrowException);
            else
                return DeleteOutcome.AlreadyGone;
            return DeleteOutcome.Deleted;
        }
        catch (OperationCanceledException)
        {
            return DeleteOutcome.Cancelled;
        }
    }

    public static bool Confirm(string message, bool dangerous) =>
        MessageBox.Show(message, "MopDisk", MessageBoxButton.YesNo,
            dangerous ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static void Warn(string message) =>
        MessageBox.Show(message, "MopDisk", MessageBoxButton.OK, MessageBoxImage.Warning);

    public static void Error(string message) =>
        MessageBox.Show(message, "MopDisk", MessageBoxButton.OK, MessageBoxImage.Error);
}
