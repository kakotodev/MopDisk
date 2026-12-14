using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MopDisk.App.ViewModels;
using MopDisk.Core.Formatting;
using MopDisk.Core.Scanning;

namespace MopDisk.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;

        Treemap.HoveredNodeChanged += OnHoveredNodeChanged;
        Treemap.NodeActivated += (_, node) => _vm.NavigateToCommand.Execute(node);
        Treemap.NodeClicked += (_, node) => _vm.ExplainCommand.Execute(node);
        Treemap.BackRequested += (_, _) => _vm.GoUpCommand.Execute(null);
        Treemap.MouseMove += (_, e) => PositionHoverCard(e.GetPosition(Treemap));
        Treemap.ContextMenu = new ContextMenu();
        Treemap.ContextMenuOpening += OnTreemapContextMenuOpening;
        _vm.TreeChanged += (_, _) => Treemap.Rebuild();
        PreviewKeyDown += OnPreviewKeyDown;

        // Chemin passé en argument (ex : relance en administrateur) : analyse immédiate.
        var arg = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(arg) && System.IO.Directory.Exists(arg))
        {
            _vm.RootPath = arg;
            Loaded += (_, _) => _vm.ScanCommand.Execute(null);
        }
    }

    private void OnCloseInfo(object sender, RoutedEventArgs e) => _vm.InfoText = null;

    /// <summary>Suppr = corbeille, Maj+Suppr = suppression définitive (élément survolé).</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || Keyboard.FocusedElement is TextBox) return;
        if (Treemap.HoveredNode is not { } node) return;
        var command = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? _vm.DeletePermanentlyCommand : _vm.DeleteCommand;
        command.Execute(node);
        e.Handled = true;
    }

    private void OnHoveredNodeChanged(object? sender, FsNode? node)
    {
        _vm.SetHovered(node);
        if (node is null)
        {
            HoverCard.Visibility = Visibility.Collapsed;
            return;
        }

        HoverName.Text = (node.IsDirectory ? "📁 " : "📄 ") + node.Name;
        var share = _vm.CurrentNode is { Size: > 0 } current ? (double)node.Size / current.Size : 0;
        var details = $"{SizeFormatter.Format(node.Size)}  ·  {share:P1} de la vue";
        if (node.IsDirectory) details += $"\n{node.FileCount:N0} fichiers · {node.DirectoryCount:N0} dossiers";
        if (node.IsInaccessible) details += "\n⚠ Accès refusé : contenu non compté";
        if (node.IsReparsePoint) details += "\n↪ Lien / jonction : non parcouru";
        if (_vm.QuickInsight(node) is { } insight) details += $"\n{insight}";
        HoverDetails.Text = details;
        HoverPath.Text = node.FullPath;
        HoverCard.Visibility = Visibility.Visible;
    }

    private void PositionHoverCard(Point p)
    {
        if (Treemap.HoveredNode is null || Treemap.ContextMenu?.IsOpen == true) return;
        HoverCard.Visibility = Visibility.Visible; // réaffiche le carton après la fermeture d'un menu
        HoverCard.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = HoverCard.DesiredSize;
        const double offset = 18;

        // Le carton reste dans la zone visible : on le bascule de côté près des bords.
        var x = p.X + offset;
        var y = p.Y + offset;
        if (x + size.Width > Treemap.ActualWidth) x = Math.Max(0, p.X - offset - size.Width);
        if (y + size.Height > Treemap.ActualHeight) y = Math.Max(0, p.Y - offset - size.Height);
        Canvas.SetLeft(HoverCard, x);
        Canvas.SetTop(HoverCard, y);
    }

    private void OnTreemapContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var node = Treemap.HoveredNode;
        var menu = Treemap.ContextMenu!;
        menu.Items.Clear();
        if (node is null)
        {
            e.Handled = true; // rien sous la souris : pas de menu
            return;
        }

        menu.Items.Add(MakeItem("💡 Expliquer", _vm.ExplainCommand, node));
        menu.Items.Add(MakeItem("Ouvrir dans l'Explorateur", _vm.OpenInExplorerCommand, node));
        if (node.IsDirectory && node.HasChildren)
            menu.Items.Add(MakeItem("Zoomer sur ce dossier", _vm.NavigateToCommand, node));
        else if (node.Parent is { } parent && parent != _vm.CurrentNode)
            menu.Items.Add(MakeItem("Zoomer sur le dossier parent", _vm.NavigateToCommand, parent));
        menu.Items.Add(MakeItem("Copier le chemin", _vm.CopyPathCommand, node));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeItem("🗑  Envoyer à la corbeille    Suppr", _vm.DeleteCommand, node));
        menu.Items.Add(MakeItem("⚠  Supprimer définitivement…    Maj+Suppr", _vm.DeletePermanentlyCommand, node));
        HoverCard.Visibility = Visibility.Collapsed;
    }

    private static MenuItem MakeItem(string header, ICommand command, object parameter) =>
        new() { Header = header, Command = command, CommandParameter = parameter };
}
