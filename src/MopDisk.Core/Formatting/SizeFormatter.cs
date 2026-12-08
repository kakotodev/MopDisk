using System.Globalization;

namespace MopDisk.Core.Formatting;

public static class SizeFormatter
{
    private static readonly string[] Units = ["o", "Ko", "Mo", "Go", "To", "Po"];

    /// <summary>Formate une taille en octets de façon lisible (ex : 1,5 Go).</summary>
    public static string Format(long bytes, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (bytes < 1024) return string.Create(culture, $"{bytes} {Units[0]}");

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var format = value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return value.ToString(format, culture) + " " + Units[unit];
    }
}
