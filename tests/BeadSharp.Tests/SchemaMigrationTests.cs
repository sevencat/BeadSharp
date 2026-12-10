using BeadSharp.Core.Model;
using BeadSharp.Core.Storage.Sqlite;
using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

/// <summary>
/// v1 kept one database per project with no tenant column; v2 keeps every project in one file with a
/// <c>project</c> column. These tests pin both halves of that change: an old file must upgrade in
/// place without losing rows, and two tenants of one file must never see each other.
/// </summary>
public class SchemaMigrationTests : IDisposable
{
    private const string V1Ddl = """
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE config (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE issues (
    id TEXT PRIMARY KEY, title TEXT NOT NULL, description TEXT NOT NULL DEFAULT '',
    design TEXT NOT NULL DEFAULT '', acceptance_criteria TEXT NOT NULL DEFAULT '',
    notes TEXT NOT NULL DEFAULT '', spec_id TEXT NOT NULL DEFAULT '',
    status TEXT NOT NULL DEFAULT 'open', priority INTEGER NOT NULL DEFAULT 2,
    issue_type TEXT NOT NULL DEFAULT 'task', assignee TEXT NOT NULL DEFAULT '',
    owner TEXT NOT NULL DEFAULT '', estimated_minutes INTEGER,
    created_at TEXT NOT NULL, created_by TEXT NOT NULL DEFAULT '', updated_at TEXT NOT NULL,
    started_at TEXT, closed_at TEXT, close_reason TEXT NOT NULL DEFAULT '',
    closed_by_session TEXT NOT NULL DEFAULT '', due_at TEXT, defer_until TEXT,
    external_ref TEXT NOT NULL DEFAULT '', source_system TEXT NOT NULL DEFAULT '',
    metadata TEXT NOT NULL DEFAULT '', pinned INTEGER NOT NULL DEFAULT 0,
    is_template INTEGER NOT NULL DEFAULT 0, ephemeral INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX idx_issues_status ON issues(status);
CREATE TABLE dependencies (
    issue_id TEXT NOT NULL, depends_on_id TEXT NOT NULL, type TEXT NOT NULL, created_at TEXT NOT NULL,
    created_by TEXT NOT NULL DEFAULT '', metadata TEXT NOT NULL DEFAULT '',
    PRIMARY KEY (issue_id, depends_on_id, type)
);
CREATE TABLE labels (
    issue_id TEXT NOT NULL, label TEXT NOT NULL, PRIMARY KEY (issue_id, label)
);
CREATE TABLE comments (
    id TEXT PRIMARY KEY, issue_id TEXT NOT NULL, author TEXT NOT NULL DEFAULT '',
    text TEXT NOT NULL, created_at TEXT NOT NULL
);
CREATE TABLE events (
    seq INTEGER PRIMARY KEY AUTOINCREMENT, kind TEXT NOT NULL, issue_id TEXT NOT NULL DEFAULT '',
    actor TEXT NOT NULL DEFAULT '', payload TEXT NOT NULL DEFAULT '', created_at TEXT NOT NULL
);
CREATE TABLE issue_history (
    id INTEGER PRIMARY KEY AUTOINCREMENT, issue_id TEXT NOT NULL, actor TEXT NOT NULL DEFAULT '',
    snapshot TEXT NOT NULL, created_at TEXT NOT NULL
);
""";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-schema-" + Guid.NewGuid().ToString("N")[..8]);

    public SchemaMigrationTests() => Directory.CreateDirectory(_root);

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

    private string Database(string name) => Path.Combine(_root, name + ".db");

    [Fact]
    public void A_v1_file_upgrades_in_place_and_keeps_its_rows()
    {
        var path = Database("legacy");
        using (var v1 = new SqliteDatabase(path))
        {
            v1.Exec(V1Ddl);
            v1.Exec("INSERT INTO meta(key, value) VALUES('prefix', 'old')");
            v1.Exec("INSERT INTO meta(key, value) VALUES('schema_version', '1')");
            v1.Exec("INSERT INTO config(key, value) VALUES('board', 'kanban')");
            v1.Exec("""
INSERT INTO issues(id, title, status, created_at, updated_at)
VALUES('old-1', 'legacy issue', 'open', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z')
""");
            v1.Exec("INSERT INTO labels(issue_id, label) VALUES('old-1', 'keep')");
            v1.Exec("""
INSERT INTO dependencies(issue_id, depends_on_id, type, created_at)
VALUES('old-1', 'old-0', 'blocks', '2026-01-01T00:00:00Z')
""");
            v1.Exec("""
INSERT INTO events(seq, kind, issue_id, actor, payload, created_at)
VALUES(7, 'issue.created', 'old-1', 'tester', '{}', '2026-01-01T00:00:00Z')
""");
            v1.Exec("""
INSERT INTO issue_history(issue_id, actor, snapshot, created_at)
VALUES('old-1', 'tester', '{}', '2026-01-01T00:00:00Z')
""");
        }

        using var store = new SqliteStore(path);
        store.EnsureSchema();

        var issue = store.GetIssue("old-1");
        Assert.NotNull(issue);
        Assert.Equal("legacy issue", issue!.Title);
        Assert.Contains("keep", issue.Labels);
        Assert.Contains(issue.Dependencies, d => d.DependsOnId == "old-0" && d.Type == "blocks");
        Assert.Equal("old", store.GetMeta("prefix"));
        Assert.Equal("kanban", store.GetConfig("board"));
        Assert.Equal("2", store.GetMeta("schema_version"));
        Assert.Single(store.QueryEvents(0, 10));
        Assert.Single(store.QueryRevisions("old-1", 10));

        using var probe = new SqliteDatabase(path, readOnly: true);
        Assert.Equal(2, (int)(probe.ScalarLong("PRAGMA user_version") ?? 0));
        Assert.Contains("project", probe.Query("PRAGMA table_info(issues)", [], r => r.Str("name")));
    }

    [Fact]
    public void Two_projects_share_one_file_without_seeing_each_other()
    {
        var path = Database("shared");
        using var alpha = new SqliteStore(path, "alpha");
        using var beta = new SqliteStore(path, "beta");
        alpha.EnsureSchema();
        beta.EnsureSchema();

        alpha.InsertIssue(NewIssue("dup-1", "alpha title"));
        beta.InsertIssue(NewIssue("dup-1", "beta title"));
        alpha.AddLabel("dup-1", "team-a");
        beta.AddLabel("dup-1", "team-b");
        alpha.InsertDependency(new Dependency
        {
            IssueId = "dup-1", DependsOnId = "dup-0", Type = "blocks", CreatedAt = "2026-01-01T00:00:00Z"
        });
        alpha.AppendEvent(new BeadEvent
        {
            Kind = "issue.created", IssueId = "dup-1", Actor = "a", Payload = "{}", CreatedAt = "2026-01-01T00:00:00Z"
        });
        beta.AppendEvent(new BeadEvent
        {
            Kind = "issue.created", IssueId = "dup-1", Actor = "b", Payload = "{}", CreatedAt = "2026-01-01T00:00:00Z"
        });

        Assert.Equal("alpha title", alpha.GetIssue("dup-1")!.Title);
        Assert.Equal("beta title", beta.GetIssue("dup-1")!.Title);
        Assert.Equal(["team-a"], alpha.GetLabels("dup-1"));
        Assert.Equal(["team-b"], beta.GetLabels("dup-1"));
        Assert.Single(alpha.QueryDependencies());
        Assert.Empty(beta.QueryDependencies());
        Assert.Equal("a", Assert.Single(alpha.QueryEvents(0, 10)).Actor);
        Assert.Equal("b", Assert.Single(beta.QueryEvents(0, 10)).Actor);
        Assert.Equal(1, alpha.CountIssues(new IssueQuery { All = true }));
        Assert.Equal(1, beta.CountIssues(new IssueQuery { All = true }));
    }

    [Fact]
    public void A_legacy_project_file_is_folded_into_the_shared_database()
    {
        var legacyPath = Database("legacy-project");
        BuildLegacyFile(legacyPath, "old-1");
        var sharedPath = Database("shared");

        Assert.True(LegacyImport.Import(legacyPath, sharedPath, "alpha"));
        Assert.True(File.Exists(legacyPath + ".imported"), "the source file is retired after a successful import");
        Assert.False(File.Exists(legacyPath));

        using var alpha = new SqliteStore(sharedPath, "alpha");
        alpha.EnsureSchema();
        Assert.Equal("legacy issue", alpha.GetIssue("old-1")!.Title);
        Assert.Contains("keep", alpha.GetLabels("old-1"));
        Assert.Equal("old", alpha.GetMeta("prefix"));

        // A second call must not duplicate rows, and a project that already has data is left alone.
        Assert.False(LegacyImport.Import(legacyPath + ".imported", sharedPath, "alpha"));
    }

    [Fact]
    public void Import_skips_a_project_that_already_has_data()
    {
        var legacyPath = Database("legacy-project");
        BuildLegacyFile(legacyPath, "old-1");
        var sharedPath = Database("shared");

        using (var alpha = new SqliteStore(sharedPath, "alpha"))
        {
            alpha.EnsureSchema();
            alpha.InsertIssue(NewIssue("new-1", "live data"));
        }

        Assert.False(LegacyImport.Import(legacyPath, sharedPath, "alpha"));
        Assert.True(File.Exists(legacyPath), "the source is untouched when the import is skipped");

        using var reopened = new SqliteStore(sharedPath, "alpha");
        reopened.EnsureSchema();
        Assert.NotNull(reopened.GetIssue("new-1"));
        Assert.Null(reopened.GetIssue("old-1"));
    }

    [Fact]
    public void Opening_a_current_file_repeatedly_is_a_no_op()
    {
        var path = Database("current");
        using (var first = new SqliteStore(path, "alpha"))
        {
            first.EnsureSchema();
            first.InsertIssue(NewIssue("a-1", "kept"));
        }

        // EnsureSchema runs on every command, so it must survive being called over and over on a file
        // that is already current: no schema wipe, no lost rows, version marker untouched.
        for (var i = 0; i < 3; i++)
        {
            using var again = new SqliteStore(path, "alpha");
            again.EnsureSchema();
            Assert.Equal("kept", again.GetIssue("a-1")!.Title);
        }

        using var probe = new SqliteDatabase(path, readOnly: true);
        Assert.Equal(2, (int)(probe.ScalarLong("PRAGMA user_version") ?? 0));
        using var store = new SqliteStore(path, "alpha");
        Assert.Equal("2", store.GetMeta("schema_version"));
        Assert.Single(store.AllIssueIds());
    }

    [Fact]
    public void A_foreign_database_is_refused_before_anything_is_written()
    {
        var path = Database("foreign");
        using (var other = new SqliteDatabase(path)) other.Exec("CREATE TABLE notes (body TEXT)");

        var error = Assert.Throws<BeadException>(() => new SqliteStore(path, "alpha").EnsureSchema());
        Assert.Equal("foreign_database", error.Code);

        using var probe = new SqliteDatabase(path, readOnly: true);
        Assert.DoesNotContain("meta", probe.Query("SELECT name FROM sqlite_master WHERE type='table'", [], r => r.Str("name")));
    }

    [Fact]
    public void A_file_that_is_not_sqlite_at_all_is_refused()
    {
        var path = Database("garbage");
        File.WriteAllText(path, "this is not a database");

        var error = Assert.Throws<BeadException>(() => new SqliteStore(path, "alpha").EnsureSchema());
        Assert.Equal("foreign_database", error.Code);
    }

    private static void BuildLegacyFile(string path, string id)
    {
        using var v1 = new SqliteDatabase(path);
        v1.Exec(V1Ddl);
        v1.Exec("INSERT INTO meta(key, value) VALUES('prefix', 'old')");
        v1.Execute("INSERT INTO issues(id, title, status, created_at, updated_at) VALUES(?, 'legacy issue', 'open', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z')", id);
        v1.Execute("INSERT INTO labels(issue_id, label) VALUES(?, 'keep')", id);
    }

    private static Issue NewIssue(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Status = "open",
        Priority = 2,
        IssueType = "task",
        CreatedAt = "2026-01-01T00:00:00Z",
        UpdatedAt = "2026-01-01T00:00:00Z"
    };
}
