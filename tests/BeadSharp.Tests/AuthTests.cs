using BeadSharp.Core.Auth;
using BeadSharp.Core.Storage.Remote;
using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

public class AuthTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-auth-" + Guid.NewGuid().ToString("N")[..8]);

    public AuthTests() => Directory.CreateDirectory(_root);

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

    private string UsersFile => Path.Combine(_root, "users.json");

    [Fact]
    public void SetPassword_then_verify_accepts_the_right_password()
    {
        var store = new UserStore(UsersFile);
        store.SetPassword("alice", "s3cret");

        Assert.Equal(1, store.Count);
        Assert.Equal(AuthOutcome.Ok, store.Verify("alice", "s3cret"));
        Assert.Equal(AuthOutcome.BadPassword, store.Verify("alice", "wrong"));
        Assert.Equal(AuthOutcome.UnknownUser, store.Verify("bob", "s3cret"));
    }

    [Fact]
    public void Users_file_never_contains_the_clear_password()
    {
        var store = new UserStore(UsersFile);
        store.SetPassword("alice", "plaintext-secret");

        var text = File.ReadAllText(UsersFile);
        Assert.DoesNotContain("plaintext-secret", text);
        Assert.Contains("salt", text);
        Assert.Contains("hash", text);
        Assert.Contains("iterations", text);
    }

    [Fact]
    public void Credentials_survive_a_reload()
    {
        new UserStore(UsersFile).SetPassword("alice", "s3cret");

        var reloaded = new UserStore(UsersFile);
        Assert.Equal(AuthOutcome.Ok, reloaded.Verify("alice", "s3cret"));
        Assert.Equal(AuthOutcome.BadPassword, reloaded.Verify("alice", "nope"));
    }

    [Fact]
    public void SetPassword_twice_replaces_the_old_password()
    {
        var store = new UserStore(UsersFile);
        store.SetPassword("alice", "first");
        store.SetPassword("alice", "second");

        Assert.Equal(1, store.Count);
        Assert.Equal(AuthOutcome.BadPassword, store.Verify("alice", "first"));
        Assert.Equal(AuthOutcome.Ok, store.Verify("alice", "second"));
    }

    [Fact]
    public void User_names_are_case_insensitive()
    {
        var store = new UserStore(UsersFile);
        store.SetPassword("Alice", "s3cret");

        Assert.Equal(AuthOutcome.Ok, store.Verify("alice", "s3cret"));
        Assert.True(store.AllowsProject("ALICE", "anything"));
    }

    [Fact]
    public void Project_scope_limits_what_an_account_may_reach()
    {
        var store = new UserStore(UsersFile);
        store.SetPassword("bob", "pw", ["alpha"]);
        store.SetPassword("carol", "pw");

        Assert.True(store.AllowsProject("bob", "alpha"));
        Assert.True(store.AllowsProject("bob", "Alpha"));
        Assert.False(store.AllowsProject("bob", "beta"));

        // No explicit list means every project.
        Assert.True(store.AllowsProject("carol", "alpha"));
        Assert.True(store.AllowsProject("carol", "beta"));

        Assert.False(store.AllowsProject("dave", "alpha"));
    }

    [Fact]
    public void Remove_deletes_the_account()
    {
        var store = new UserStore(UsersFile);
        store.SetPassword("alice", "s3cret");

        Assert.True(store.Remove("alice"));
        Assert.False(store.Remove("alice"));
        Assert.Equal(0, store.Count);
        Assert.Equal(AuthOutcome.UnknownUser, store.Verify("alice", "s3cret"));
    }

    [Fact]
    public void Empty_username_or_password_is_rejected()
    {
        var store = new UserStore(UsersFile);
        Assert.Throws<BeadException>(() => store.SetPassword("", "pw"));
        Assert.Throws<BeadException>(() => store.SetPassword("alice", ""));
    }

    [Fact]
    public void Server_url_credentials_are_split_out()
    {
        var (url, user, password) = RemoteStore.SplitCredentials("http://alice:s3cret@127.0.0.1:8787");
        Assert.Equal("http://127.0.0.1:8787", url);
        Assert.Equal("alice", user);
        Assert.Equal("s3cret", password);

        var (plain, plainUser, plainPassword) = RemoteStore.SplitCredentials("http://127.0.0.1:8787/");
        Assert.Equal("http://127.0.0.1:8787", plain);
        Assert.Null(plainUser);
        Assert.Null(plainPassword);

        var (escaped, escUser, escPassword) = RemoteStore.SplitCredentials("https://bob:p%40ss@host:9000/path");
        Assert.Equal("https://host:9000/path", escaped);
        Assert.Equal("bob", escUser);
        Assert.Equal("p@ss", escPassword);
    }

    [Fact]
    public void Workspace_persists_remote_connection_settings()
    {
        var workspace = Core.Workspace.Create(_root, "demo");
        workspace.ServerUrl = "http://127.0.0.1:8787";
        workspace.UserName = "alice";
        workspace.Password = "s3cret";
        workspace.ProjectName = "demo-remote";
        workspace.SaveConnectionSettings();

        var reloaded = Core.Workspace.FromBeadsDir(workspace.BeadsDir);
        Assert.Equal("http://127.0.0.1:8787", reloaded.ServerUrl);
        Assert.Equal("alice", reloaded.UserName);
        Assert.Equal("s3cret", reloaded.Password);
        Assert.Equal("demo-remote", reloaded.ProjectName);
        Assert.True(reloaded.IsRemote);
    }

    [Fact]
    public void SetFileValue_splits_credentials_out_of_the_server_url()
    {
        var workspace = Core.Workspace.Create(_root, "demo");

        workspace.SetFileValue("server", "http://alice:s3cret@127.0.0.1:8787");

        var reloaded = Core.Workspace.FromBeadsDir(workspace.BeadsDir);
        Assert.Equal("http://127.0.0.1:8787", reloaded.ServerUrl);
        Assert.Equal("alice", reloaded.UserName);
        Assert.Equal("s3cret", reloaded.Password);
        Assert.True(reloaded.IsRemote);
        Assert.Equal("http://127.0.0.1:8787", reloaded.GetFileValue("server"));
    }

    [Fact]
    public void SetFileValue_unset_server_switches_back_to_local()
    {
        var workspace = Core.Workspace.Create(_root, "demo");
        workspace.SetFileValue("server", "http://127.0.0.1:8787");
        workspace.SetFileValue("user", "alice");
        workspace.SetFileValue("password", "s3cret");

        workspace.SetFileValue("server", null);
        workspace.SetFileValue("user", null);
        workspace.SetFileValue("password", null);

        var reloaded = Core.Workspace.FromBeadsDir(workspace.BeadsDir);
        Assert.Null(reloaded.ServerUrl);
        Assert.Null(reloaded.UserName);
        Assert.Null(reloaded.Password);
        Assert.False(reloaded.IsRemote);
        Assert.Equal(Core.Workspace.DirectoryName, Path.GetFileName(reloaded.BeadsDir));
    }

    [Fact]
    public void SetFileValue_resets_project_and_agents_file_to_defaults()
    {
        var workspace = Core.Workspace.Create(_root, "demo");
        workspace.SetFileValue("project", "other-project");
        workspace.SetFileValue("agents-file", "docs/AGENTS.md");
        Assert.Equal("docs/AGENTS.md", workspace.GetFileValue("agents-file"));

        workspace.SetFileValue("project", null);
        workspace.SetFileValue("agents-file", null);

        Assert.Equal(Core.Agents.AgentInstructions.DefaultFileName, workspace.GetFileValue("agents-file"));
        Assert.Equal(Path.GetFileName(workspace.Root), workspace.GetFileValue("project"));
    }

    [Fact]
    public void Environment_overrides_the_stored_password()
    {
        var workspace = Core.Workspace.Create(_root, "demo");
        workspace.ServerUrl = "http://127.0.0.1:8787";
        workspace.UserName = "alice";
        workspace.Password = "stored";
        workspace.SaveConnectionSettings();

        var previousUser = Environment.GetEnvironmentVariable(Core.Workspace.EnvUser);
        var previousPassword = Environment.GetEnvironmentVariable(Core.Workspace.EnvPassword);
        try
        {
            Environment.SetEnvironmentVariable(Core.Workspace.EnvUser, "bob");
            Environment.SetEnvironmentVariable(Core.Workspace.EnvPassword, "from-env");

            var reloaded = Core.Workspace.FromBeadsDir(workspace.BeadsDir);
            Assert.Equal("bob", reloaded.UserName);
            Assert.Equal("from-env", reloaded.Password);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Core.Workspace.EnvUser, previousUser);
            Environment.SetEnvironmentVariable(Core.Workspace.EnvPassword, previousPassword);
        }
    }
}
