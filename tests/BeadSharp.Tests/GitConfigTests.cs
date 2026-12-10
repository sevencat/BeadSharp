using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

/// <summary>
/// The CLI used to learn the actor by running <c>git config user.name</c>, which costs ~100ms of
/// process start on Windows. These tests pin the file parsing that replaced it.
/// </summary>
public class GitConfigTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-git-" + Guid.NewGuid().ToString("N")[..8]);

    public GitConfigTests() => Directory.CreateDirectory(_root);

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

    private string Repository(string name = "repo")
    {
        var repo = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        return repo;
    }

    private static void WriteConfig(string repo, string text) =>
        File.WriteAllText(Path.Combine(repo, ".git", "config"), text);

    [Fact]
    public void Reads_user_name_from_the_repository_config()
    {
        var repo = Repository();
        WriteConfig(repo, """
            [core]
            	bare = false
            [user]
            	name = Alice
            	email = alice@example.com
            """);

        Assert.Equal("Alice", GitConfig.TryGetUserName(repo));
    }

    [Fact]
    public void Finds_the_repository_from_a_nested_directory()
    {
        var repo = Repository();
        WriteConfig(repo, "[user]\n\tname = Alice\n");
        var nested = Path.Combine(repo, "src", "deep");
        Directory.CreateDirectory(nested);

        Assert.Equal("Alice", GitConfig.TryGetUserName(nested));
    }

    [Fact]
    public void Follows_the_gitdir_file_of_a_worktree()
    {
        var store = Repository("store");
        WriteConfig(store, "[user]\n\tname = Worktree\n");

        var worktree = Path.Combine(_root, "worktree");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {Path.Combine(store, ".git")}\n");

        Assert.Equal("Worktree", GitConfig.TryGetUserName(worktree));
    }

    [Fact]
    public void A_subsection_is_not_mistaken_for_the_user_section()
    {
        var repo = Repository();
        WriteConfig(repo, """
            [user "work"]
            	name = SectionOnly
            """);

        // Never the subsection's name; the global config may or may not supply one.
        Assert.NotEqual("SectionOnly", GitConfig.TryGetUserName(repo));
    }

    [Fact]
    public void Quotes_and_inline_spacing_are_tolerated()
    {
        var repo = Repository();
        WriteConfig(repo, "[user]\nname   =   \"Bob Smith\"\n");

        Assert.Equal("Bob Smith", GitConfig.TryGetUserName(repo));
    }
}
