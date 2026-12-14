using MopDisk.Core.Insights;
using MopDisk.Core.Scanning;
using static MopDisk.Core.Tests.TestTree;

namespace MopDisk.Core.Tests;

public class InsightEngineTests
{
    private const long Mb = 1024 * 1024;
    private readonly InsightEngine _engine = new();

    private static FsNode Find(FsNode root, params string[] names)
    {
        var n = root;
        foreach (var name in names) n = n.Children.Single(c => c.Name == name);
        return n;
    }

    private static FsNode SampleDisk() =>
        Dir(@"C:\",
            Dir("Users",
                Dir("Lam",
                    Dir("AppData", Dir("Local", Dir("Temp", File("a.tmp", 200 * Mb), Dir("sub", File("x.bin", 100 * Mb))))),
                    Dir("Downloads", File("setup.exe", 80 * Mb)),
                    Dir("code", Dir("site", Dir("node_modules", Dir("react", File("index.js", 60 * Mb))), Dir("src", File("app.js", Mb)))))),
            Dir("Windows", Dir("WinSxS", File("big.dll", 500 * Mb))),
            File("pagefile.sys", 900 * Mb),
            Dir("Data", Dir("Mystery", File("blob.dat", 300 * Mb))));

    [Fact]
    public void Recognizes_user_temp_by_path_suffix()
    {
        var disk = SampleDisk();
        var insight = _engine.Explain(Find(disk, "Users", "Lam", "AppData", "Local", "Temp"));
        Assert.NotNull(insight);
        Assert.Equal("temp.user", insight!.RuleId);
        Assert.Equal(CleanupSafety.Safe, insight.Safety);
        Assert.False(insight.IsInherited);
    }

    [Fact]
    public void Inherits_explanation_from_ancestor()
    {
        var disk = SampleDisk();
        var react = Find(disk, "Users", "Lam", "code", "site", "node_modules", "react");
        var insight = _engine.Explain(react);
        Assert.Equal("dev.node-modules", insight!.RuleId);
        Assert.True(insight.IsInherited);
        Assert.Equal("node_modules", insight.MatchedNode.Name);
        Assert.Same(react, insight.Node);
    }

    [Fact]
    public void Specific_windows_rule_wins_over_generic()
    {
        var disk = SampleDisk();
        Assert.Equal("win.winsxs", _engine.Explain(Find(disk, "Windows", "WinSxS"))!.RuleId);
        Assert.Equal("win.system", _engine.Explain(Find(disk, "Windows"))!.RuleId);
    }

    [Fact]
    public void Recognizes_files_by_name_and_extension()
    {
        var disk = SampleDisk();
        Assert.Equal("win.pagefile", _engine.Explain(Find(disk, "pagefile.sys"))!.RuleId);
        Assert.Equal("file.temp", _engine.Explain(Find(disk, "Users", "Lam", "AppData", "Local", "Temp", "a.tmp"))!.RuleId);
        Assert.Equal("temp.user", _engine.Explain(Find(disk, "Users", "Lam", "AppData", "Local", "Temp", "sub", "x.bin"))!.RuleId);
        var iso = Dir("D:", File("ubuntu.ISO", Mb)).Children[0];
        Assert.Equal("file.disk-image", _engine.Explain(iso)!.RuleId);
    }

    [Fact]
    public void Unknown_folder_returns_null()
    {
        var disk = SampleDisk();
        Assert.Null(_engine.Explain(Find(disk, "Data", "Mystery")));
        Assert.Null(_engine.Explain(disk));
    }

    [Fact]
    public void Works_with_unix_style_root()
    {
        var root = Dir("/mnt/c/Users/Lam/AppData/Local", Dir("Temp", File("x", Mb)));
        Assert.Equal("temp.user", _engine.Explain(root.Children[0])!.RuleId);
    }

    [Fact]
    public void Suggestions_list_cleanable_items_biggest_safe_first_without_double_counting()
    {
        var disk = SampleDisk();
        var suggestions = _engine.FindSuggestions(disk, minSize: 10 * Mb);
        var ids = suggestions.Select(s => s.RuleId).ToList();

        Assert.Equal(["temp.user", "dev.node-modules", "user.downloads"], ids);
        Assert.DoesNotContain(suggestions, s => s.Node.Name == "a.tmp"); // déjà compté dans Temp
        Assert.DoesNotContain(suggestions, s => s.Safety == CleanupSafety.Keep);
    }

    [Fact]
    public void Suggestions_respect_min_size()
    {
        var disk = SampleDisk();
        var suggestions = _engine.FindSuggestions(disk, minSize: 250 * Mb);
        Assert.Equal(["temp.user"], suggestions.Select(s => s.RuleId));
    }

    [Fact]
    public void Profile_summarizes_extensions_and_dates()
    {
        var a = File("a.log", 10);
        a.LastWriteTimeUtc = new DateTime(2024, 1, 1);
        var b = File("b.LOG", 30);
        b.LastWriteTimeUtc = new DateTime(2025, 6, 1);
        var root = Dir("R", a, b, File("c.txt", 5), File("noext", 1));
        var profile = NodeProfile.Build(root);

        Assert.Equal(".log", profile.TopExtensions[0].Extension);
        Assert.Equal(40, profile.TopExtensions[0].Size);
        Assert.Equal(2, profile.TopExtensions[0].Count);
        Assert.Contains(profile.TopExtensions, e => e.Extension == NodeProfile.NoExtension);
        Assert.Equal(new DateTime(2024, 1, 1), profile.OldestWriteUtc);
        Assert.Equal(new DateTime(2025, 6, 1), profile.NewestWriteUtc);
    }
}
