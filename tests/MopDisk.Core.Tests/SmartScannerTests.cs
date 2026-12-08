using MopDisk.Core.Scanning;

namespace MopDisk.Core.Tests;

public class SmartScannerTests
{
    private sealed class FakeScanner(Func<FsNode> result) : IDiskScanner
    {
        public int Calls;
        public Task<FsNode> ScanAsync(string rootPath, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(result());
        }
    }

    private static readonly FsNode Tree = new("r", true);

    [Fact]
    public async Task Uses_mft_when_supported()
    {
        var mft = new FakeScanner(() => Tree);
        var classic = new FakeScanner(() => Tree);
        var s = new SmartScanner(mft, classic) { MftEligibility = _ => (true, "") };

        await s.ScanAsync("C:\\");

        Assert.Equal(ScanEngine.Mft, s.LastEngine);
        Assert.Null(s.LastFallbackReason);
        Assert.Equal(0, classic.Calls);
    }

    [Fact]
    public async Task Falls_back_when_mft_fails()
    {
        var mft = new FakeScanner(() => throw new UnauthorizedAccessException("admin requis"));
        var classic = new FakeScanner(() => Tree);
        var s = new SmartScanner(mft, classic) { MftEligibility = _ => (true, "") };

        await s.ScanAsync("C:\\");

        Assert.Equal(ScanEngine.Classic, s.LastEngine);
        Assert.Equal("admin requis", s.LastFallbackReason);
        Assert.Equal(1, classic.Calls);
    }

    [Fact]
    public async Task Falls_back_when_not_eligible()
    {
        var mft = new FakeScanner(() => Tree);
        var s = new SmartScanner(mft, new FakeScanner(() => Tree)) { MftEligibility = _ => (false, "pas NTFS") };

        await s.ScanAsync("/x");

        Assert.Equal(0, mft.Calls);
        Assert.Equal("pas NTFS", s.LastFallbackReason);
    }

    [Fact]
    public async Task Disabled_fast_scan_uses_classic_silently()
    {
        var mft = new FakeScanner(() => Tree);
        var s = new SmartScanner(mft, new FakeScanner(() => Tree)) { PreferMft = false, MftEligibility = _ => (true, "") };

        await s.ScanAsync("C:\\");

        Assert.Equal(0, mft.Calls);
        Assert.Null(s.LastFallbackReason);
    }
}
