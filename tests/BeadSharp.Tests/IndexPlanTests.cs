using BeadSharp.Core.Model;
using BeadSharp.Core.Storage.Sqlite;
using Xunit;

namespace BeadSharp.Tests;

/// <summary>
/// The single-file multi-tenant layout only stays fast if every tenant query is served by an index
/// that starts with <c>project</c>. These tests read SQLite's own plan for the queries the CLI makes
/// all the time and fail if an index is dropped or narrowed so that a sort step or a table scan
/// comes back.
/// </summary>
public class IndexPlanTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-plan-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _path;

    public IndexPlanTests()
    {
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "bds.db");
        using var store = new SqliteStore(_path, "alpha");
        store.EnsureSchema();
        Fill(store, "alpha");
        Fill(store, "beta");
        store.RawQuery("ANALYZE");
    }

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

    private static void Fill(SqliteStore store, string project)
    {
        store.BeginTransaction();
        for (var i = 0; i < 400; i++)
        {
            store.InsertIssue(new Issue
            {
                Id = $"{project}-e{i}",
                Title = "issue " + i,
                Status = i % 5 == 0 ? "closed" : "open",
                Priority = i % 4,
                IssueType = "task",
                Assignee = i % 3 == 0 ? "" : "dev" + (i % 2),
                CreatedAt = $"2026-01-{(i % 28) + 1:D2}T00:00:00Z",
                UpdatedAt = $"2026-02-{(i % 28) + 1:D2}T00:00:00Z",
                ClosedAt = i % 5 == 0 ? "2026-03-01T00:00:00Z" : null
            });
            if (i % 2 == 0) store.AddLabel($"{project}-e{i}", "bug");
            if (i > 0 && i % 10 == 0)
            {
                store.InsertDependency(new Dependency
                {
                    IssueId = $"{project}-e{i}", DependsOnId = $"{project}-e{i - 1}",
                    Type = "blocks", CreatedAt = "2026-01-01T00:00:00Z"
                });
            }
            if (i % 7 == 0)
            {
                store.InsertDependency(new Dependency
                {
                    IssueId = $"{project}-e{i}", DependsOnId = $"{project}-e0",
                    Type = "parent-child", CreatedAt = "2026-01-01T00:00:00Z"
                });
            }
            if (i % 4 == 0)
            {
                store.AppendEvent(new BeadEvent
                {
                    Kind = "issue.created", IssueId = $"{project}-e{i}", Payload = "{}",
                    CreatedAt = "2026-01-01T00:00:00Z"
                });
            }
            if (i % 8 == 0)
            {
                store.AppendRevision($"{project}-e{i}", "tester", "{}", "2026-01-01T00:00:00Z");
            }
        }
        store.CommitTransaction();
    }

    private static string Plan(SqliteStore store, string sql) =>
        string.Join(" | ", store.RawQuery("EXPLAIN QUERY PLAN " + sql)
            .Select(row => row.TryGetValue("detail", out var detail) ? detail?.ToString() : null)
            .Where(detail => detail is not null));

    [Fact]
    public void The_issue_list_is_read_in_index_order_instead_of_being_sorted()
    {
        using var store = new SqliteStore(_path, "alpha");
        var plan = Plan(store,
            "SELECT i.id FROM issues i WHERE i.project='alpha' AND i.status <> 'closed' " +
            "AND i.ephemeral=0 AND i.is_template=0 ORDER BY i.priority ASC, i.created_at ASC LIMIT 50");

        Assert.Contains("idx_issues_priority", plan);
        Assert.DoesNotContain("TEMP B-TREE", plan);
    }

    [Fact]
    public void Ready_queries_use_the_status_index_without_a_sort()
    {
        using var store = new SqliteStore(_path, "alpha");
        var plan = Plan(store,
            "SELECT i.id FROM issues i WHERE i.project='alpha' AND i.status='open' " +
            "AND (i.defer_until IS NULL OR i.defer_until <= '2026-06-01') " +
            "AND NOT EXISTS (SELECT 1 FROM dependencies bd JOIN issues bt ON bt.project = bd.project " +
            "AND bt.id = bd.depends_on_id WHERE bd.project = i.project AND bd.issue_id = i.id " +
            "AND bd.type IN ('blocks','conditional-blocks','waits-for') AND bt.status <> 'closed') " +
            "ORDER BY i.priority ASC, i.created_at ASC LIMIT 50");

        Assert.Contains("idx_issues_status", plan);
        Assert.DoesNotContain("TEMP B-TREE", plan);
    }

    [Fact]
    public void Dependency_lookups_in_both_directions_are_covered()
    {
        using var store = new SqliteStore(_path, "alpha");

        var children = Plan(store,
            "SELECT issue_id FROM dependencies WHERE project='alpha' " +
            "AND depends_on_id='alpha-e0' AND type='parent-child'");
        Assert.Contains("idx_dependencies_target", children);

        var blocking = Plan(store,
            "SELECT depends_on_id FROM dependencies WHERE project='alpha' AND issue_id='alpha-e30'");
        Assert.Contains("sqlite_autoindex_dependencies", blocking);
    }

    [Fact]
    public void Event_and_revision_streams_stay_indexed()
    {
        using var store = new SqliteStore(_path, "alpha");

        var events = Plan(store,
            "SELECT seq FROM events WHERE project='alpha' AND seq > 100 ORDER BY seq LIMIT 100");
        Assert.Contains("idx_events_stream", events);
        Assert.DoesNotContain("TEMP B-TREE", events);

        var revisions = Plan(store,
            "SELECT id FROM issue_history WHERE project='alpha' AND issue_id='alpha-e8' ORDER BY id DESC LIMIT 5");
        Assert.Contains("idx_history_issue", revisions);
    }

    [Fact]
    public void Every_index_starts_with_the_tenant_column()
    {
        using var store = new SqliteStore(_path, "alpha");
        foreach (var index in new[]
                 {
                     "idx_issues_status", "idx_issues_priority", "idx_issues_created", "idx_issues_updated",
                     "idx_issues_assignee", "idx_issues_type", "idx_dependencies_target", "idx_labels_label",
                     "idx_comments_issue", "idx_events_stream", "idx_history_issue"
                 })
        {
            var columns = store.RawQuery($"SELECT name FROM pragma_index_info('{index}')")
                .Select(row => row["name"]?.ToString())
                .ToList();
            Assert.NotEmpty(columns);
            Assert.Equal("project", columns[0]);
        }
    }

    [Fact]
    public void A_narrow_v2_index_is_widened_the_next_time_the_file_is_opened()
    {
        using (var db = new SqliteDatabase(_path))
        {
            db.Exec("DROP INDEX idx_issues_priority");
            db.Exec("CREATE INDEX idx_issues_priority ON issues(project, priority)");
        }

        using (var store = new SqliteStore(_path, "alpha")) store.EnsureSchema();

        using var probe = new SqliteDatabase(_path, readOnly: true);
        var columns = probe.Query("SELECT name FROM pragma_index_info('idx_issues_priority')", [], r => r.Str("name"));
        Assert.Equal(["project", "priority", "created_at"], columns);
    }
}
