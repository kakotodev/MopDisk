using System.Windows;
using System.Windows.Media;
using MopDisk.Core.Scanning;

namespace MopDisk.App.Controls;

/// <summary>
/// Couleurs de la treemap : chaque branche de premier niveau reçoit une teinte,
/// qui s'assombrit avec la profondeur. Les pinceaux sont mis en cache et gelés (rapides à dessiner).
/// </summary>
internal sealed class TreemapPalette
{
    // Teintes modernes, saturées mais douces sur fond sombre.
    private static readonly Color[] BaseColors =
    [
        Color.FromRgb(0x4F, 0x8C, 0xFF), // bleu
        Color.FromRgb(0x2E, 0xC4, 0xB6), // turquoise
        Color.FromRgb(0xF7, 0xA0, 0x48), // orange
        Color.FromRgb(0xB5, 0x7E, 0xF5), // violet
        Color.FromRgb(0x5C, 0xC9, 0x6B), // vert
        Color.FromRgb(0xF2, 0x6D, 0x7D), // rose
        Color.FromRgb(0xE8, 0xC5, 0x47), // jaune
        Color.FromRgb(0x45, 0xB5, 0xE6), // cyan
    ];

    public static int ColorCount => BaseColors.Length;

    private const int MaxDepthShades = 8;

    private readonly Dictionary<(int, int, int), Brush> _cache = new();

    public static Brush Background { get; } = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x19, 0x1C)));
    public static Brush InaccessibleBrush { get; } = Freeze(new SolidColorBrush(Color.FromRgb(0x55, 0x58, 0x5E)));
    public static Pen CellBorder { get; } = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0x10, 0x11, 0x14)), 1));
    public static Pen HoverPen { get; } = Freeze(new Pen(Brushes.White, 2));
    public static Brush HoverFill { get; } = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)));
    public static Brush TextBrush { get; } = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF5, 0xF7)));
    public static Brush SubTextBrush { get; } = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0xF4, 0xF5, 0xF7)));

    /// <summary>kind : 0 = corps de dossier, 1 = bandeau de dossier, 2 = fichier.</summary>
    public Brush Get(int branch, int depth, int kind)
    {
        depth = Math.Min(depth, MaxDepthShades);
        var key = (branch, depth, kind);
        if (_cache.TryGetValue(key, out var brush)) return brush;

        var baseColor = BaseColors[branch % BaseColors.Length];
        brush = kind switch
        {
            // Corps de dossier : très sombre, il sert de fond aux enfants.
            0 => Freeze(new SolidColorBrush(Mix(baseColor, Color.FromRgb(0x18, 0x19, 0x1C), 0.78 - depth * 0.02))),
            // Bandeau : teinte franche, un peu plus sombre en profondeur.
            1 => Freeze(new SolidColorBrush(Mix(baseColor, Colors.Black, 0.25 + depth * 0.06))),
            // Fichier : léger dégradé « coussin » pour donner du relief.
            _ => Freeze(Cushion(Mix(baseColor, Colors.Black, 0.05 + depth * 0.07))),
        };
        _cache[key] = brush;
        return brush;
    }

    private static Brush Cushion(Color c)
    {
        var light = Mix(c, Colors.White, 0.18);
        var dark = Mix(c, Colors.Black, 0.22);
        return new LinearGradientBrush(
            new GradientStopCollection { new(light, 0), new(c, 0.45), new(dark, 1) },
            new Point(0, 0), new Point(1, 1));
    }

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));
    }

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
