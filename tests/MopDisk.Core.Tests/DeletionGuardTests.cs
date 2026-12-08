using MopDisk.Core.Cleanup;

namespace MopDisk.Core.Tests;

public class DeletionGuardTests
{
    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;
    private static string P(params string[] parts) => Path.Combine([Root, .. parts]);

    private static readonly DeletionGuard Guard = new(
        protectedPaths: [P("Users", "lam"), P("Program Files")],
        protectedTrees: [P("Windows")]);

    [Fact]
    public void Drive_root_is_blocked() => Assert.NotNull(Guard.GetBlockReason(Root));

    [Fact]
    public void Protected_folder_and_its_ancestors_are_blocked()
    {
        Assert.NotNull(Guard.GetBlockReason(P("Users", "lam")));
        Assert.NotNull(Guard.GetBlockReason(P("Users")));
        Assert.NotNull(Guard.GetBlockReason(P("Program Files")));
    }

    [Fact]
    public void Content_of_a_protected_folder_is_allowed()
    {
        Assert.Null(Guard.GetBlockReason(P("Users", "lam", "Downloads", "setup.exe")));
        Assert.Null(Guard.GetBlockReason(P("Program Files", "OldApp")));
    }

    [Fact]
    public void Everything_inside_a_protected_tree_is_blocked()
    {
        Assert.NotNull(Guard.GetBlockReason(P("Windows")));
        Assert.NotNull(Guard.GetBlockReason(P("Windows", "Temp", "x.tmp")));
    }

    [Fact]
    public void Lookalike_names_are_not_confused()
    {
        Assert.Null(Guard.GetBlockReason(P("WindowsOld")));
        Assert.Null(Guard.GetBlockReason(P("Users", "lambda")));
    }

    [Fact]
    public void Trailing_separator_and_case_are_ignored()
    {
        Assert.NotNull(Guard.GetBlockReason(P("windows") + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Default_rules_protect_this_app_folder()
    {
        Assert.NotNull(DeletionGuard.ForCurrentSystem().GetBlockReason(AppContext.BaseDirectory));
    }
}
