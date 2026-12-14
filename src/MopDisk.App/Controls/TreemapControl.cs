using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MopDisk.Core.Formatting;
using MopDisk.Core.Scanning;
using MopDisk.Core.Treemap;

namespace MopDisk.App.Controls;

/// <summary>
/// Affiche une treemap imbriquée d'un <see cref="FsNode"/>.
/// Deux calques : le dessin principal (recalculé seulement si la racine ou la taille change)
/// et un calque de survol très léger (redessiné à chaque mouvement de souris).
/// </summary>
public sealed class TreemapControl : FrameworkElement
{
    public static readonly DependencyProperty RootProperty = DependencyProperty.Register(
        nameof(Root), typeof(FsNode), typeof(TreemapControl),
        new FrameworkPropertyMetadata(null, (d, _) => ((TreemapControl)d).Rebuild()));

    private readonly DrawingVisual _baseLayer = new();
    private readonly DrawingVisual _hoverLayer = new();
    private readonly VisualCollection _visuals;
    private readonly TreemapPalette _palette = new();
    private readonly Typeface _typeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private readonly Typeface _boldTypeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // Pendant un redimensionnement, on attend que la taille se stabilise avant de recalculer.
    private readonly DispatcherTimer _resizeTimer;

    private IReadOnlyList<TreemapCell> _cells = [];
    private TreemapCell? _hovered;

    public TreemapControl()
    {
        _visuals = new VisualCollection(this) { _baseLayer, _hoverLayer };
        RenderOptions.SetEdgeMode(_baseLayer, EdgeMode.Aliased);
        Focusable = true;
        ClipToBounds = true;
        _resizeTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Render, (_, _) =>
        {
            _resizeTimer!.Stop();
            Rebuild();
        }, Dispatcher);
        _resizeTimer.Stop();
    }

    public FsNode? Root
    {
        get => (FsNode?)GetValue(RootProperty);
        set => SetValue(RootProperty, value);
    }

    public FsNode? HoveredNode => _hovered?.Node;

    /// <summary>Le nœud survolé a changé (null = aucun).</summary>
    public event EventHandler<FsNode?>? HoveredNodeChanged;

    /// <summary>Clic simple sur une cellule.</summary>
    public event EventHandler<FsNode>? NodeClicked;

    /// <summary>Double-clic sur une cellule.</summary>
    public event EventHandler<FsNode>? NodeActivated;

    /// <summary>Bouton « précédent » de la souris.</summary>
    public event EventHandler? BackRequested;

    protected override int VisualChildrenCount => _visuals.Count;
    protected override Visual GetVisualChild(int index) => _visuals[index];

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (_cells.Count == 0)
        {
            Rebuild(); // premier affichage : immédiat
            return;
        }
        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Rebuild();
    }

    /// <summary>Recalcule la disposition et redessine le calque principal.</summary>
    public void Rebuild()
    {
        var root = Root;
        var bounds = new RectD(0, 0, ActualWidth, ActualHeight);
        _cells = root is null ? [] : TreemapBuilder.Build(root, bounds);
        SetHovered(null);
        DrawBase(root);
    }

    private void DrawBase(FsNode? root)
    {
        using var dc = _baseLayer.RenderOpen();
        dc.DrawRectangle(TreemapPalette.Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (root is null) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var branchOf = new Dictionary<FsNode, int>();
        for (var i = 0; i < root.Children.Count; i++) branchOf[root.Children[i]] = i % TreemapPalette.ColorCount;

        foreach (var cell in _cells)
        {
            var node = cell.Node;
            var rect = ToRect(cell.Bounds);
            var branch = BranchOf(node, root, branchOf);

            if (node.IsDirectory)
            {
                var body = node.IsInaccessible ? TreemapPalette.InaccessibleBrush : _palette.Get(branch, cell.Depth, 0);
                dc.DrawRectangle(body, TreemapPalette.CellBorder, rect);
                if (cell.HasHeader)
                {
                    var header = ToRect(cell.Header);
                    dc.DrawRectangle(_palette.Get(branch, cell.Depth, 1), null, header);
                    DrawLabel(dc, $"{node.Name}  ·  {SizeFormatter.Format(node.Size)}", header, dpi, bold: true, centered: false);
                }
                else if (!node.HasChildren || rect.Width < 12 || rect.Height < 12)
                {
                    // Dossier trop petit pour montrer son contenu : on le peint comme un bloc plein.
                    dc.DrawRectangle(_palette.Get(branch, cell.Depth, 1), TreemapPalette.CellBorder, rect);
                }
            }
            else
            {
                dc.DrawRectangle(_palette.Get(branch, cell.Depth, 2), TreemapPalette.CellBorder, rect);
                if (rect.Width >= 48 && rect.Height >= 18)
                {
                    var twoLines = rect.Height >= 36;
                    DrawLabel(dc, twoLines ? $"{node.Name}\n{SizeFormatter.Format(node.Size)}" : node.Name,
                        rect, dpi, bold: false, centered: true);
                }
            }
        }
    }

    private static int BranchOf(FsNode node, FsNode root, Dictionary<FsNode, int> branchOf)
    {
        var n = node;
        while (n.Parent is not null && n.Parent != root) n = n.Parent;
        return branchOf.GetValueOrDefault(n);
    }

    private void DrawLabel(DrawingContext dc, string text, Rect area, double pixelsPerDip, bool bold, bool centered)
    {
        const double pad = 5;
        var maxWidth = area.Width - 2 * pad;
        if (maxWidth < 16) return;

        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            bold ? _boldTypeface : _typeface, 11.5, TreemapPalette.TextBrush, pixelsPerDip)
        {
            MaxTextWidth = maxWidth,
            MaxTextHeight = Math.Max(1, area.Height - 2),
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = centered ? TextAlignment.Center : TextAlignment.Left,
        };
        if (ft.Height > area.Height) return;

        var y = area.Y + (area.Height - ft.Height) / 2;
        dc.DrawText(ft, new Point(area.X + pad, y));
    }

    private void DrawHover()
    {
        using var dc = _hoverLayer.RenderOpen();
        if (_hovered is null) return;
        var r = ToRect(_hovered.Bounds);
        r.Inflate(-1, -1);
        if (r.Width <= 0 || r.Height <= 0) return;
        dc.DrawRectangle(TreemapPalette.HoverFill, TreemapPalette.HoverPen, r);
    }

    private void SetHovered(TreemapCell? cell)
    {
        if (ReferenceEquals(cell, _hovered)) return;
        _hovered = cell;
        DrawHover();
        HoveredNodeChanged?.Invoke(this, cell?.Node);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        SetHovered(TreemapBuilder.HitTest(_cells, p.X, p.Y));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHovered(null);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.ChangedButton == MouseButton.XButton1)
        {
            BackRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 && _hovered is not null)
        {
            NodeActivated?.Invoke(this, _hovered.Node);
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1 && _hovered is not null)
        {
            NodeClicked?.Invoke(this, _hovered.Node);
        }
    }

    // Pas de HitTestCore personnalisé nécessaire : le fond est entièrement peint, donc cliquable.

    private static Rect ToRect(RectD r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));
}
