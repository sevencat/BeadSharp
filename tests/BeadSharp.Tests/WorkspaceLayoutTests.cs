using BeadSharp.Core;
using Xunit;

namespace BeadSharp.Tests;

public class WorkspaceLayoutTests
{
    [Fact]
    public void Init_creates_bdsharp_directory_and_database()
    {
        using var f = new Fixture("tst");

        Assert.EndsWith(Workspace.DirectoryName, f.Workspace.BeadsDir);
        Assert.Equal(".bdsharp", Path.GetFileName(f.Workspace.BeadsDir));
        Assert.Equal(Workspace.DatabaseFileName, Path.GetFileName(f.Workspace.DatabasePath));
        Assert.True(File.Exists(f.Workspace.DatabasePath));
        Assert.True(File.Exists(Path.Combine(f.Root, ".bdsharp", "metadata.json")));
        Assert.True(File.Exists(Path.Combine(f.Root, ".bdsharp", "config.yaml")));
        Assert.True(File.Exists(Path.Combine(f.Root, ".bdsharp", "issues.jsonl")));
        Assert.False(Directory.Exists(Path.Combine(f.Root, ".beads")));
    }

    [Fact]
    public void Find_discovers_the_bdsharp_directory_from_a_nested_path()
    {
        using var f = new Fixture();
        var nested = Path.Combine(f.Root, "src", "deep", "folder");
        Directory.CreateDirectory(nested);

        var found = Workspace.Find(nested);

        Assert.NotNull(found);
        Assert.Equal(f.Root, found!.Root);
        Assert.Equal(f.Workspace.DatabasePath, found.DatabasePath);
    }

    [Fact]
    public void Find_ignores_a_beads_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), "bdsharp-ignore-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(root, ".beads"));
        try
        {
            Assert.Null(Workspace.Find(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Metadata_names_the_bdsharp_database()
    {
        using var f = new Fixture();
        var metadata = File.ReadAllText(f.Workspace.MetadataPath);

        Assert.Contains("bdsharp.db", metadata);
        Assert.DoesNotContain("beads.db", metadata);
    }
}
