using BeadSharp.Core.Storage.Sqlite;
using Xunit;

namespace BeadSharp.Tests;

/// <summary>
/// Editors watch <c>.bdsharp/last-touched</c> to know a mutation happened; BeadSharp has to keep
/// writing it, and it must never appear for read-only work.
/// </summary>
public class ChangeSignalTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-signal-" + Guid.NewGuid().ToString("N")[..8]);

    public ChangeSignalTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string ProjectRoot => Path.Combine(_root, "proj");

    private string SignalPath => Path.Combine(ProjectRoot, ".bdsharp", "last-touched");

    private SqliteStore OpenStore()
    {
        var workspace = Core.Workspace.Create(ProjectRoot, "sig");
        var store = new SqliteStore(workspace.DatabasePath);
        store.EnsureSchema();
        return store;
    }

    [Fact]
    public void Writing_an_issue_touches_the_signal_file()
    {
        using var store = OpenStore();
        Assert.True(File.Exists(SignalPath), "initialising the schema is itself a write");

        var before = File.GetLastWriteTimeUtc(SignalPath);
        Thread.Sleep(250);
        store.SetMeta("prefix", "sig");

        Assert.True(File.GetLastWriteTimeUtc(SignalPath) > before, "a mutation must refresh .bdsharp/last-touched");
        Assert.Contains("T", File.ReadAllText(SignalPath));
    }

    [Fact]
    public void Reads_do_not_touch_the_signal_file()
    {
        using var store = OpenStore();
        store.SetMeta("prefix", "sig");
        var before = File.GetLastWriteTimeUtc(SignalPath);

        Thread.Sleep(200);
        _ = store.QueryIssues(new Core.Model.IssueQuery { All = true });
        _ = store.CountIssues(new Core.Model.IssueQuery { All = true });
        _ = store.GetMeta("prefix");

        Assert.Equal(before, File.GetLastWriteTimeUtc(SignalPath));
    }

    [Fact]
    public void The_signal_is_a_file_next_to_the_database()
    {
        using var store = OpenStore();

        store.SetConfig("board", "x");

        Assert.Equal(Path.Combine(ProjectRoot, ".bdsharp", "last-touched"), SignalPath);
        Assert.Equal("last-touched", Path.GetFileName(SignalPath));
        Assert.True(File.Exists(SignalPath));
    }
}
