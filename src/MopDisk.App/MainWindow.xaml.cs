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
        Treemap.BackRequested += (_, _) => _vm.GoUpCommand.Execute(null);
        Treemap.MouseMove += (_, e) => PositionHoverCard(e.GetPosition(Treemap));
        Treemap.ContextMenu = new ContextMenu();
        Treemap.ContextMenuOpening += OnTreemapContextMenuOpening;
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

        menu.Items.Add(MakeItem("Ouvrir dans l'Explorateur", _vm.OpenInExplorerCommand, node));
        if (node.IsDirectory && node.HasChildren)
            menu.Items.Add(MakeItem("Zoomer sur ce dossier", _vm.NavigateToCommand, node));
        else if (node.Parent is { } parent && parent != _vm.CurrentNode)
            menu.Items.Add(MakeItem("Zoomer sur le dossier parent", _vm.NavigateToCommand, parent));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeItem("Copier le chemin", _vm.CopyPathCommand, node));
        HoverCard.Visibility = Visibility.Collapsed;
    }

    private static MenuItem MakeItem(string header, ICommand command, object parameter) =>
        new() { Header = header, Command = command, CommandParameter = parameter };
}
