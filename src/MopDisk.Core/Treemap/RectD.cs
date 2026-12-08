namespace MopDisk.Core.Treemap;

/// <summary>Rectangle en coordonnées flottantes (indépendant de WPF pour rester testable).</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public static RectD Empty { get; } = new(0, 0, 0, 0);

    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double Area => Width * Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;

    /// <summary>Réduit le rectangle sur chaque bord (marges différentes possibles).</summary>
    public RectD Deflate(double left, double top, double right, double bottom)
    {
        var w = Width - left - right;
        var h = Height - top - bottom;
        return w <= 0 || h <= 0 ? Empty : new RectD(X + left, Y + top, w, h);
    }

    public RectD Deflate(double all) => Deflate(all, all, all, all);
}
