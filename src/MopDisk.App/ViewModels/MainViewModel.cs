using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using MopDisk.App.Services;
using MopDisk.Core.Formatting;
using MopDisk.Core.Scanning;

namespace MopDisk.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDiskScanner _scanner;

    public MainViewModel() : this(new DirectoryScanner()) { }

    public MainViewModel(IDiskScanner scanner)
    {
        _scanner = scanner;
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
        IsScanning = true;
        ProgressText = "Démarrage…";
        HoverText = string.Empty;

        var progress = new Progress<ScanProgress>(p =>
            ProgressText = $"{p.FilesScanned:N0} fichiers · {p.DirectoriesScanned:N0} dossiers · " +
                           $"{SizeFormatter.Format(p.BytesScanned)} · {p.Elapsed:mm\\:ss}\n{p.CurrentPath}");
        try
        {
            var root = await _scanner.ScanAsync(RootPath.Trim(), progress, token);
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
