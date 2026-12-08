using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using MopDisk.App.Services;
using MopDisk.Core.Cleanup;
using MopDisk.Core.Formatting;
using MopDisk.Core.Scanning;

namespace MopDisk.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly SmartScanner _scanner;
    private readonly DeletionGuard _guard = DeletionGuard.ForCurrentSystem();

    public MainViewModel() : this(new SmartScanner()) { }

    public MainViewModel(SmartScanner scanner)
    {
        _scanner = scanner;
        IsAdmin = ShellService.IsAdministrator();
        RefreshDrives();
        RootPath = Drives.FirstOrDefault()?.Path ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public ObservableCollection<DriveItem> Drives { get; } = [];

    /// <summary>Chemin de la racine courante → dossier affiché (fil d'Ariane).</summary>
    public ObservableCollection<FsNode> Breadcrumb { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    private string _rootPath = string.Empty;

    /// <summary>Racine du dernier scan complet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult), nameof(ShowWelcome))]
    private FsNode? _scanRoot;

    /// <summary>Dossier actuellement affiché dans la treemap (zoom).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoUpCommand))]
    private FsNode? _currentNode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWelcome))]
    private bool _isScanning;

    [ObservableProperty]
    private string _progressText = string.Empty;

    [ObservableProperty]
    private string _summaryText = "Prêt.";

    [ObservableProperty]
    private string _hoverText = string.Empty;

    [ObservableProperty]
    private string? _errorText;

    /// <summary>Utiliser la lecture de la MFT quand c'est possible.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAdminHint))]
    private bool _useFastScan = true;

    [ObservableProperty]
    private string? _infoText;

    /// <summary>Moteur utilisé pour le dernier scan (affiché dans la barre d'état).</summary>
    [ObservableProperty]
    private string _engineText = string.Empty;

    public bool IsAdmin { get; }

    /// <summary>Le scan rapide est demandé mais impossible sans droits admin.</summary>
    public bool ShowAdminHint => UseFastScan && !IsAdmin;

    /// <summary>L'arbre a été modifié en place (suppression) : la vue doit se redessiner.</summary>
    public event EventHandler? TreeChanged;

    public bool HasResult => ScanRoot is not null;
    public bool ShowWelcome => ScanRoot is null && !IsScanning;

    partial void OnCurrentNodeChanged(FsNode? value)
    {
        Breadcrumb.Clear();
        if (value is null) return;
        foreach (var n in value.PathFromRoot()) Breadcrumb.Add(n);
        UpdateSummary();
    }

    [RelayCommand]
    private void RefreshDrives()
    {
        Drives.Clear();
        foreach (var d in DriveItem.GetReadyDrives()) Drives.Add(d);
    }

    [RelayCommand]
    private void Browse()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choisir un dossier à analyser",
            InitialDirectory = Directory.Exists(RootPath) ? RootPath : string.Empty,
        };
        if (dialog.ShowDialog() == true)
        {
            RootPath = dialog.FolderName;
            ScanCommand.Execute(null);
        }
    }

    [RelayCommand]
    private void ScanDrive(DriveItem? drive)
    {
        if (drive is null) return;
        RootPath = drive.Path;
        ScanCommand.Execute(null);
    }

    private bool CanScan() => !string.IsNullOrWhiteSpace(RootPath);

    [RelayCommand(CanExecute = nameof(CanScan), IncludeCancelCommand = true)]
    private async Task ScanAsync(CancellationToken token)
    {
        if (IsScanning) return;
        ErrorText = null;
        InfoText = null;
        _scanner.PreferMft = UseFastScan;
        IsScanning = true;
        ProgressText = "Démarrage…";
        HoverText = string.Empty;

        var progress = new Progress<ScanProgress>(p =>
            ProgressText = $"{p.FilesScanned:N0} fichiers · {p.DirectoriesScanned:N0} dossiers · " +
                           $"{SizeFormatter.Format(p.BytesScanned)} · {p.Elapsed:mm\\:ss}\n{p.CurrentPath}");
        try
        {
            var root = await _scanner.ScanAsync(RootPath.Trim(), progress, token);
            EngineText = _scanner.LastEngine == ScanEngine.Mft ? "Scan rapide (MFT)" : "Scan classique";
            if (_scanner.LastFallbackReason is { } reason)
                InfoText = $"Scan rapide indisponible, scan classique utilisé : {reason}";
            ScanRoot = root;
            CurrentNode = root;
        }
        catch (OperationCanceledException)
        {
            SummaryText = "Analyse annulée.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ErrorText = ex.Message;
            SummaryText = "Erreur pendant l'analyse.";
        }
        finally
        {
            IsScanning = false;
            ProgressText = string.Empty;
        }
    }

    private bool CanGoUp() => CurrentNode?.Parent is not null;

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void GoUp()
    {
        if (CurrentNode?.Parent is { } parent) CurrentNode = parent;
    }

    /// <summary>Zoome sur un dossier (ou sur le dossier parent d'un fichier).</summary>
    [RelayCommand]
    private void NavigateTo(FsNode? node)
    {
        if (node is null) return;
        var target = node.IsDirectory ? node : node.Parent;
        if (target is not null && target.HasChildren) CurrentNode = target;
    }

    [RelayCommand]
    private void OpenInExplorer(FsNode? node)
    {
        if (node is not null) ShellService.OpenInExplorer(node.FullPath);
    }

    [RelayCommand]
    private void CopyPath(FsNode? node)
    {
        if (node is not null) ShellService.CopyToClipboard(node.FullPath);
    }

    [RelayCommand]
    private void RestartAsAdmin()
    {
        if (ShellService.RestartAsAdministrator(RootPath))
            System.Windows.Application.Current.Shutdown();
    }

    [RelayCommand]
    private void Delete(FsNode? node) => DeleteNode(node, permanently: false);

    [RelayCommand]
    private void DeletePermanently(FsNode? node) => DeleteNode(node, permanently: true);

    private void DeleteNode(FsNode? node, bool permanently)
    {
        if (node?.Parent is null || IsScanning) return; // la racine du scan ne se supprime pas d'ici
        var path = node.FullPath;

        if (_guard.GetBlockReason(path) is { } blocked)
        {
            ShellService.Warn($"Suppression bloquée pour protéger Windows.\n\n{blocked}");
            return;
        }

        var what = node.IsDirectory
            ? $"le dossier « {node.Name} »\n{SizeFormatter.Format(node.Size)} · {node.FileCount:N0} fichiers · {node.DirectoryCount:N0} sous-dossiers"
            : $"le fichier « {node.Name} »\n{SizeFormatter.Format(node.Size)}";
        var message = permanently
            ? $"Supprimer DÉFINITIVEMENT {what} ?\n\n{path}\n\n⚠ Cette action est irréversible : rien ne passera par la corbeille."
            : $"Envoyer à la corbeille {what} ?\n\n{path}";
        if (!ShellService.Confirm(message, dangerous: permanently)) return;

        ShellService.DeleteOutcome outcome;
        var previousCursor = System.Windows.Input.Mouse.OverrideCursor;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try
        {
            outcome = ShellService.Delete(path, permanently);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ShellService.Error($"La suppression a échoué :\n{ex.Message}\n\nUne partie du contenu a peut-être déjà été supprimée : relancez l'analyse pour mettre à jour.");
            return;
        }
        finally
        {
            System.Windows.Input.Mouse.OverrideCursor = previousCursor;
        }

        if (outcome == ShellService.DeleteOutcome.Cancelled) return;

        var freed = node.Size;
        var parent = node.Parent;
        if (CurrentNode is not null && FsTree.IsSelfOrDescendantOf(CurrentNode, node)) CurrentNode = parent;
        FsTree.Remove(node);
        TreeChanged?.Invoke(this, EventArgs.Empty);
        UpdateSummary();
        InfoText = outcome == ShellService.DeleteOutcome.AlreadyGone
            ? $"« {node.Name} » n'existait déjà plus : retiré de la vue."
            : $"{SizeFormatter.Format(freed)} libérés ({(permanently ? "suppression définitive" : "envoyé à la corbeille")}).";
    }

    public void SetHovered(FsNode? node)
    {
        HoverText = node is null ? string.Empty : $"{node.FullPath}   —   {SizeFormatter.Format(node.Size)}";
    }

    private void UpdateSummary()
    {
        if (CurrentNode is not { } n) return;
        var text = $"{SizeFormatter.Format(n.Size)} · {n.FileCount:N0} fichiers · {n.DirectoryCount:N0} dossiers";
        var inaccessible = CountInaccessible(n);
        if (inaccessible > 0) text += $" · {inaccessible:N0} dossier(s) inaccessible(s)";
        if (EngineText.Length > 0) text += $" · {EngineText}";
        SummaryText = text;
    }

    private static int CountInaccessible(FsNode node)
    {
        var count = 0;
        var stack = new Stack<FsNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.IsInaccessible) count++;
            foreach (var c in n.Children)
                if (c.IsDirectory) stack.Push(c);
        }
        return count;
    }
}
