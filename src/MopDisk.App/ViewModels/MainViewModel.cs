using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using System.Net.Http;
using MopDisk.App.Services;
using MopDisk.Core.Ai;
using MopDisk.Core.Cleanup;
using MopDisk.Core.Formatting;
using MopDisk.Core.Insights;
using MopDisk.Core.Scanning;

namespace MopDisk.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly SmartScanner _scanner;
    private readonly DeletionGuard _guard = DeletionGuard.ForCurrentSystem();
    private readonly InsightEngine _insights = new();
    private readonly AiAnswerCache _aiCache = new(AiSettingsStore.CachePath);
    private AiSettings _aiSettings = AiSettingsStore.Load();
    private CancellationTokenSource? _aiCts;

    /// <summary>Partagé par toute l'application (une seule instance recommandée).</summary>
    public static HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(60) };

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
        SelectedNode = value;
        RefreshSuggestions();
        if (value is null) return;
        foreach (var n in value.PathFromRoot()) Breadcrumb.Add(n);
        UpdateSummary();
    }

    // ───────────── Explications (règles + IA) ─────────────

    /// <summary>Éléments reconnus comme nettoyables dans la vue courante.</summary>
    public ObservableCollection<InsightItem> Suggestions { get; } = [];

    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>Élément expliqué dans le panneau de droite.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTitle), nameof(SelectedDetails))]
    [NotifyCanExecuteChangedFor(nameof(AskAiCommand))]
    private FsNode? _selectedNode;

    /// <summary>Explication par les règles (null si l'élément n'est pas reconnu).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowUnknownHint))]
    private InsightItem? _selectedInsight;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowUnknownHint))]
    private InsightItem? _aiInsight;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskAiCommand))]
    private bool _isAskingAi;

    [ObservableProperty]
    private string? _aiError;

    public string SelectedTitle => SelectedNode is null ? string.Empty : (SelectedNode.IsDirectory ? "📁 " : "📄 ") + SelectedNode.Name;

    public string SelectedDetails => SelectedNode switch
    {
        null => string.Empty,
        { IsDirectory: true } n => $"{SizeFormatter.Format(n.Size)} · {n.FileCount:N0} fichiers · {n.DirectoryCount:N0} dossiers",
        var n => SizeFormatter.Format(n.Size),
    };

    /// <summary>Ni règle ni réponse de l'IA pour l'élément sélectionné.</summary>
    public bool ShowUnknownHint => SelectedInsight is null && AiInsight is null;

    public bool IsAiConfigured => _aiSettings.IsUsable;

    public string AskAiLabel => IsAiConfigured ? $"✨ Demander à l'IA ({ProviderName(_aiSettings)})" : "✨ Configurer l'IA…";

    private static string ProviderName(AiSettings s) =>
        AiSettings.Presets.FirstOrDefault(p => string.Equals(p.Endpoint, s.Endpoint, StringComparison.OrdinalIgnoreCase))?.Name
        ?? (Uri.TryCreate(s.Endpoint, UriKind.Absolute, out var u) ? u.Host : "API");

    partial void OnSelectedNodeChanged(FsNode? value)
    {
        _aiCts?.Cancel();
        AiError = null;
        var rule = value is null ? null : _insights.Explain(value);
        SelectedInsight = rule is null ? null : new InsightItem(rule);
        var cached = value is not null && IsAiConfigured ? CreateExplainer().TryGetCached(value, rule) : null;
        AiInsight = cached is null ? null : new InsightItem(cached);
    }

    /// <summary>Résumé court pour la carte de survol.</summary>
    public string? QuickInsight(FsNode node) =>
        _insights.Explain(node) is { } i ? $"{new InsightItem(i).SafetyLabel} · {i.Title}" : null;

    private void RefreshSuggestions()
    {
        Suggestions.Clear();
        if (CurrentNode is { } n)
        {
            var minSize = Math.Clamp(n.Size / 200, 1L * 1024 * 1024, 50L * 1024 * 1024);
            foreach (var s in _insights.FindSuggestions(n, minSize)) Suggestions.Add(new InsightItem(s));
        }
        OnPropertyChanged(nameof(HasSuggestions));
    }

    private AiFolderExplainer CreateExplainer() =>
        new(new OpenAiCompatibleClient(Http, _aiSettings.Clone()), _aiCache, _aiSettings.Model);

    [RelayCommand]
    private void Explain(FsNode? node)
    {
        if (node is not null) SelectedNode = node;
    }

    private bool CanAskAi() => SelectedNode is not null && !IsAskingAi;

    [RelayCommand(CanExecute = nameof(CanAskAi))]
    private async Task AskAiAsync()
    {
        if (!IsAiConfigured)
        {
            OpenAiSettings();
            if (!IsAiConfigured) return;
        }
        if (SelectedNode is not { } node) return;

        _aiCts?.Cancel();
        var cts = _aiCts = new CancellationTokenSource();
        IsAskingAi = true;
        AiError = null;
        try
        {
            var insight = await CreateExplainer().ExplainAsync(node, SelectedInsight?.Insight, cts.Token);
            if (ReferenceEquals(node, SelectedNode)) AiInsight = new InsightItem(insight);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Sélection changée pendant la requête.
        }
        catch (OperationCanceledException)
        {
            AiError = "L'IA met trop de temps à répondre. Réessayez.";
        }
        catch (AiException ex)
        {
            AiError = ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_aiCts, cts)) IsAskingAi = false;
        }
    }

    [RelayCommand]
    private void OpenAiSettings()
    {
        var window = new AiSettingsWindow(_aiSettings.Clone(), _aiCache)
        {
            Owner = System.Windows.Application.Current.MainWindow,
        };
        if (window.ShowDialog() != true) return;

        _aiSettings = window.Settings;
        try
        {
            AiSettingsStore.Save(_aiSettings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = $"Réglages non enregistrés : {ex.Message}";
        }
        OnPropertyChanged(nameof(IsAiConfigured));
        OnPropertyChanged(nameof(AskAiLabel));
        OnSelectedNodeChanged(SelectedNode); // réaffiche une éventuelle réponse en cache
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
        if (SelectedNode is not null && FsTree.IsSelfOrDescendantOf(SelectedNode, node)) SelectedNode = CurrentNode;
        RefreshSuggestions();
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
