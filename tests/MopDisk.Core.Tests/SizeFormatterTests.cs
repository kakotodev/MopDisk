using System.Globalization;
using MopDisk.Core.Formatting;

namespace MopDisk.Core.Tests;

public class SizeFormatterTests
{
    [Theory]
    [InlineData(0, "0 o")]
    [InlineData(1023, "1023 o")]
    [InlineData(1536, "1.5 Ko")]
    [InlineData(10L * 1024 * 1024, "10 Mo")]
    [InlineData(1610612736L, "1.5 Go")]
    public void Formats_human_readable(long bytes, string expected)
    {
        Assert.Equal(expected, SizeFormatter.Format(bytes, CultureInfo.InvariantCulture));
    }
}
