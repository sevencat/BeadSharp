using System.Text;
using System.Text.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Support;

namespace BeadSharp.Core.Storage.Sqlite;

/// <summary>Embedded SQLite store: one file under <c>.bdsharp/</c>.</summary>
public sealed class SqliteStore : IStore
{
    private readonly SqliteDatabase _db;
    private readonly string _signalPath;
    private readonly object _signalGate = new();
    private DateTime _lastSignal = DateTime.MinValue;

    /// <summary>
    /// Minimum gap between two <c>last-touched</c> writes. A mutation is a single statement and
    /// a human cannot act twice inside this window, so throttling keeps bulk imports from
    /// rewriting the signal file thousands of times while the watcher still fires per action.
    /// </summary>
    private static readonly TimeSpan SignalInterval = TimeSpan.FromMilliseconds(150);

    public SqliteStore(string databasePath)
    {
        _db = new SqliteDatabase(databasePath);
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        _signalPath = Path.Combine(directory ?? ".", "last-touched");
        _db.AfterWrite = Touch;
    }

    /// <summary>
    /// Writes <c>.bdsharp/last-touched</c> so editors watching the directory know something changed.
    /// bd emits the same file; the Beads dashboard uses it to refresh instantly instead of polling.
    /// </summary>
    private void Touch()
    {
        lock (_signalGate)
        {
            var now = DateTime.UtcNow;
            if (now - _lastSignal < SignalInterval) return;
            _lastSignal = now;
        }

        try
        {
            File.WriteAllText(_signalPath, DateTimeOffset.UtcNow.ToString("o"));
        }
        catch
        {
            // Read-only or missing directory: the signal is an optimisation, not a requirement.
        }
    }

    public string Backend => "sqlite";

    public string Location => _db.Path;

    internal SqliteDatabase Db => _db;

    private const string BlockedExpr = """
EXISTS (SELECT 1 FROM dependencies bd
        JOIN issues bt ON bt.id = bd.depends_on_id
        WHERE bd.issue_id = i.id
          AND bd.type IN ('blocks','conditional-blocks','waits-for')
          AND bt.status <> 'closed')
""";

    private const string IssueSelect = """
SELECT i.id, i.title, i.description, i.design, i.acceptance_criteria, i.notes, i.spec_id,
       i.status, i.priority, i.issue_type, i.assignee, i.owner, i.estimated_minutes,
       i.created_at, i.created_by, i.updated_at, i.started_at, i.closed_at, i.close_reason,
       i.closed_by_session, i.due_at, i.defer_until, i.external_ref, i.source_system,
       i.metadata, i.pinned, i.is_template, i.ephemeral,
       (SELECT pd.depends_on_id FROM dependencies pd
         WHERE pd.issue_id = i.id AND pd.type = 'parent-child' LIMIT 1) AS parent_id,
""" + BlockedExpr + " AS is_blocked\nFROM issues i\n";

    private const string DependencySelect =
        "SELECT issue_id, depends_on_id, type, created_at, created_by, metadata FROM dependencies";

    public void EnsureSchema()
    {
        Probe(_db.Path);
        _db.Exec(Schema.Ddl);
        if (GetMeta("schema_version") is null) SetMeta("schema_version", Schema.Version.ToString());
    }

    /// <summary>
    /// Read-only check that <paramref name="databasePath"/> is a BeadSharp database. Refuses to touch
    /// a foreign file (an existing bd/Dolt or arbitrary SQLite database) so nothing is silently modified.
    /// </summary>
    public static void Probe(string databasePath)
    {
        if (!File.Exists(databasePath)) return;

        List<string> tables;
        try
        {
            using var probe = new SqliteDatabase(databasePath, readOnly: true);
            tables = probe.Query("SELECT name FROM sqlite_master WHERE type='table'", [], r => r.Str("name"));
        }
        catch (SqliteException ex)
        {
            throw new BeadException(
                $"cannot read '{databasePath}' as SQLite ({ex.Message}). Point BeadSharp at a different file with --db <path>.",
                1, "foreign_database");
        }

        if (tables.Count > 0 && !tables.Exists(t => t == "meta"))
        {
            throw new BeadException(
                $"'{databasePath}' exists but is not a BeadSharp database (no 'meta' table). " +
                "Nothing was modified: use --db <path> to point at a separate file, or export the old data " +
                "(bd export) and import it into a fresh workspace (bds import).",
                1, "foreign_database");
        }
    }

    // ----- meta / config -------------------------------------------------

    public string? GetMeta(string key) =>
        _db.ScalarString("SELECT value FROM meta WHERE key = ?", key);

    public void SetMeta(string key, string value) =>
        _db.Execute("INSERT INTO meta(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value = excluded.value", key, value);

    public string? GetConfig(string key) =>
        _db.ScalarString("SELECT value FROM config WHERE key = ?", key);

    public void SetConfig(string key, string value) =>
        _db.Execute("INSERT INTO config(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value = excluded.value", key, value);

    public void RemoveConfig(string key) =>
        _db.Execute("DELETE FROM config WHERE key = ?", key);

    public Dictionary<string, string> AllConfig()
    {
        var rows = _db.Query("SELECT key, value FROM config ORDER BY key", [],
            r => new KeyValuePair<string, string>(r.Str("key"), r.Str("value")));
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows) result[row.Key] = row.Value;
        return result;
    }

    // ----- issues --------------------------------------------------------

    public Issue? GetIssue(string id)
    {
        var query = IssueQuery.ById(id);
        var list = QueryIssues(query);
        return list.Count > 0 ? list[0] : null;
    }

    public List<Issue> QueryIssues(IssueQuery query)
    {
        var args = new List<object?>();
        var where = BuildWhere(query, args);
        var sql = IssueSelect + where + BuildOrderBy(query);
        if (query.Limit > 0)
        {
            sql += " LIMIT ?";
            args.Add(query.Limit);
            if (query.Offset > 0)
            {
                sql += " OFFSET ?";
                args.Add(query.Offset);
            }
        }
        else if (query.Offset > 0)
        {
            sql += " LIMIT -1 OFFSET ?";
            args.Add(query.Offset);
        }

        var issues = _db.Query(sql, args.ToArray(), MapIssue);
        Hydrate(issues, query.IncludeComments);
        return issues;
    }

    public int CountIssues(IssueQuery query)
    {
        var args = new List<object?>();
        var where = BuildWhere(query, args);
        var count = _db.ScalarLong("SELECT COUNT(*) FROM issues i " + where, args.ToArray());
        return (int)(count ?? 0);
    }

    public void InsertIssue(Issue issue)
    {
        _db.Execute("""
INSERT INTO issues (id, title, description, design, acceptance_criteria, notes, spec_id, status,
                    priority, issue_type, assignee, owner, estimated_minutes, created_at, created_by,
                    updated_at, started_at, closed_at, close_reason, closed_by_session, due_at,
                    defer_until, external_ref, source_system, metadata, pinned, is_template, ephemeral)
VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)
""",
            issue.Id, issue.Title, issue.Description, issue.Design, issue.AcceptanceCriteria, issue.Notes,
            issue.SpecId, issue.Status, issue.Priority, issue.IssueType, issue.Assignee, issue.Owner,
            issue.EstimatedMinutes, issue.CreatedAt, issue.CreatedBy, issue.UpdatedAt, issue.StartedAt,
            issue.ClosedAt, issue.CloseReason, issue.ClosedBySession, issue.DueAt, issue.DeferUntil,
            issue.ExternalRef, issue.SourceSystem, MetadataText(issue.Metadata), issue.Pinned, issue.IsTemplate,
            issue.Ephemeral);
    }

    public void UpdateIssue(Issue issue)
    {
        _db.Execute("""
UPDATE issues SET title = ?, description = ?, design = ?, acceptance_criteria = ?, notes = ?, spec_id = ?,
                 status = ?, priority = ?, issue_type = ?, assignee = ?, owner = ?, estimated_minutes = ?,
                 updated_at = ?, started_at = ?, closed_at = ?, close_reason = ?, closed_by_session = ?,
                 due_at = ?, defer_until = ?, external_ref = ?, source_system = ?, metadata = ?,
                 pinned = ?, is_template = ?, ephemeral = ?
WHERE id = ?
""",
            issue.Title, issue.Description, issue.Design, issue.AcceptanceCriteria, issue.Notes, issue.SpecId,
            issue.Status, issue.Priority, issue.IssueType, issue.Assignee, issue.Owner, issue.EstimatedMinutes,
            issue.UpdatedAt, issue.StartedAt, issue.ClosedAt, issue.CloseReason, issue.ClosedBySession,
            issue.DueAt, issue.DeferUntil, issue.ExternalRef, issue.SourceSystem, MetadataText(issue.Metadata),
            issue.Pinned, issue.IsTemplate, issue.Ephemeral, issue.Id);
    }

    public void DeleteIssue(string id)
    {
        _db.Execute("DELETE FROM issues WHERE id = ?", id);
        _db.Execute("DELETE FROM dependencies WHERE issue_id = ? OR depends_on_id = ?", id, id);
        _db.Execute("DELETE FROM labels WHERE issue_id = ?", id);
        _db.Execute("DELETE FROM comments WHERE issue_id = ?", id);
    }

    public bool IssueExists(string id) =>
        (_db.ScalarLong("SELECT 1 FROM issues WHERE id = ?", id) ?? 0) != 0;

    public List<string> AllIssueIds() =>
        _db.Query("SELECT id FROM issues ORDER BY id", [], r => r.Str("id"));

    // ----- dependencies --------------------------------------------------

    public List<Dependency> QueryDependencies(string? issueId = null, string? dependsOnId = null, string? type = null)
    {
        var args = new List<object?>();
        var conditions = new List<string>();
        if (issueId is not null)
        {
            if (issueId.Contains(','))
            {
                var parts = issueId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                conditions.Add($"issue_id IN ({Placeholders(parts.Length)})");
                foreach (var p in parts) args.Add(p);
            }
            else
            {
                conditions.Add("issue_id = ?");
                args.Add(issueId);
            }
        }
        if (dependsOnId is not null)
        {
            conditions.Add("depends_on_id = ?");
            args.Add(dependsOnId);
        }
        if (type is not null)
        {
            conditions.Add("type = ?");
            args.Add(DepTypes.Normalize(type));
        }

        var sql = DependencySelect;
        if (conditions.Count > 0) sql += " WHERE " + string.Join(" AND ", conditions);
        sql += " ORDER BY issue_id, depends_on_id";
        return _db.Query(sql, args.ToArray(), MapDependency);
    }

    public void InsertDependency(Dependency dependency)
    {
        _db.Execute("""
INSERT INTO dependencies (issue_id, depends_on_id, type, created_at, created_by, metadata)
VALUES (?,?,?,?,?,?)
ON CONFLICT(issue_id, depends_on_id, type) DO UPDATE SET created_at = excluded.created_at
""",
            dependency.IssueId, dependency.DependsOnId, dependency.Type, dependency.CreatedAt,
            dependency.CreatedBy, dependency.Metadata);
    }

    public int RemoveDependency(string issueId, string dependsOnId, string? type)
    {
        return type is null
            ? _db.Execute("DELETE FROM dependencies WHERE issue_id = ? AND depends_on_id = ?", issueId, dependsOnId)
            : _db.Execute("DELETE FROM dependencies WHERE issue_id = ? AND depends_on_id = ? AND type = ?",
                issueId, dependsOnId, DepTypes.Normalize(type));
    }

    // ----- labels --------------------------------------------------------

    public List<string> GetLabels(string issueId) =>
        _db.Query("SELECT label FROM labels WHERE issue_id = ? ORDER BY label", [issueId], r => r.Str("label"));

    public void AddLabel(string issueId, string label) =>
        _db.Execute("INSERT OR IGNORE INTO labels(issue_id, label) VALUES(?, ?)", issueId, label);

    public int RemoveLabel(string issueId, string label) =>
        _db.Execute("DELETE FROM labels WHERE issue_id = ? AND label = ?", issueId, label);

    public void SetLabels(string issueId, List<string> labels)
    {
        _db.Execute("DELETE FROM labels WHERE issue_id = ?", issueId);
        foreach (var label in labels.Distinct(StringComparer.Ordinal))
        {
            _db.Execute("INSERT OR IGNORE INTO labels(issue_id, label) VALUES(?, ?)", issueId, label);
        }
    }

    public List<string> AllLabels() =>
        _db.Query("SELECT DISTINCT label FROM labels ORDER BY label", [], r => r.Str("label"));

    // ----- comments ------------------------------------------------------

    public List<Comment> GetComments(string? issueId)
    {
        if (issueId is null)
        {
            return _db.Query("SELECT id, issue_id, author, text, created_at FROM comments ORDER BY issue_id, created_at",
                [], MapComment);
        }
        return _db.Query(
            "SELECT id, issue_id, author, text, created_at FROM comments WHERE issue_id = ? ORDER BY created_at",
            [issueId], MapComment);
    }

    public void InsertComment(Comment comment) =>
        _db.Execute("INSERT INTO comments(id, issue_id, author, text, created_at) VALUES(?,?,?,?,?)",
            comment.Id, comment.IssueId, comment.Author, comment.Text, comment.CreatedAt);

    // ----- events / history ----------------------------------------------

    public long AppendEvent(BeadEvent evt) =>
        _db.ExecuteInsert("INSERT INTO events(kind, issue_id, actor, payload, created_at) VALUES(?,?,?,?,?)",
            evt.Kind, evt.IssueId, evt.Actor, evt.Payload, evt.CreatedAt);

    public List<BeadEvent> QueryEvents(long sinceSeq, int limit)
    {
        var sql = "SELECT seq, kind, issue_id, actor, payload, created_at FROM events WHERE seq > ? ORDER BY seq";
        var args = new List<object?> { sinceSeq };
        if (limit > 0)
        {
            sql += " LIMIT ?";
            args.Add(limit);
        }
        return _db.Query(sql, args.ToArray(), r => new BeadEvent
        {
            Seq = r.Long("seq"),
            Kind = r.Str("kind"),
            IssueId = r.Str("issue_id"),
            Actor = r.Str("actor"),
            Payload = r.Str("payload"),
            CreatedAt = r.Str("created_at")
        });
    }

    public long EventHead() =>
        _db.ScalarLong("SELECT COALESCE(MAX(seq), 0) + 1 FROM events") ?? 1;

    public void AppendRevision(string issueId, string actor, string snapshotJson, string createdAt) =>
        _db.Execute("INSERT INTO issue_history(issue_id, actor, snapshot, created_at) VALUES(?,?,?,?)",
            issueId, actor, snapshotJson, createdAt);

    public List<IssueRevision> QueryRevisions(string issueId, int limit)
    {
        var sql = "SELECT id, issue_id, actor, snapshot, created_at FROM issue_history WHERE issue_id = ? ORDER BY id DESC";
        var args = new List<object?> { issueId };
        if (limit > 0)
        {
            sql += " LIMIT ?";
            args.Add(limit);
        }
        return _db.Query(sql, args.ToArray(), r => new IssueRevision
        {
            Seq = r.Long("id"),
            Actor = r.Str("actor"),
            Snapshot = r.Str("snapshot"),
            CreatedAt = r.Str("created_at")
        });
    }

    // ----- transactions --------------------------------------------------

    public void BeginTransaction() => _db.Begin();

    public void CommitTransaction() => _db.Commit();

    public void RollbackTransaction() => _db.Rollback();

    public List<Dictionary<string, object?>> RawQuery(string sql) => _db.QueryRows(sql);

    // ----- mapping -------------------------------------------------------

    private static Issue MapIssue(SqliteRow r) => new()
    {
        Id = r.Str("id"),
        Title = r.Str("title"),
        Description = r.Str("description"),
        Design = r.Str("design"),
        AcceptanceCriteria = r.Str("acceptance_criteria"),
        Notes = r.Str("notes"),
        SpecId = r.Str("spec_id"),
        Status = r.Str("status"),
        Priority = r.Int("priority"),
        IssueType = r.Str("issue_type"),
        Assignee = r.Str("assignee"),
        Owner = r.Str("owner"),
        EstimatedMinutes = r.IntOrNull("estimated_minutes"),
        CreatedAt = r.Str("created_at"),
        CreatedBy = r.Str("created_by"),
        UpdatedAt = r.Str("updated_at"),
        StartedAt = r.StrOrNull("started_at"),
        ClosedAt = r.StrOrNull("closed_at"),
        CloseReason = r.Str("close_reason"),
        ClosedBySession = r.Str("closed_by_session"),
        DueAt = r.StrOrNull("due_at"),
        DeferUntil = r.StrOrNull("defer_until"),
        ExternalRef = r.Str("external_ref"),
        SourceSystem = r.Str("source_system"),
        Metadata = ParseMetadata(r.Str("metadata")),
        Pinned = r.Bool("pinned"),
        IsTemplate = r.Bool("is_template"),
        Ephemeral = r.Bool("ephemeral"),
        ParentId = r.StrOrNull("parent_id"),
        IsBlocked = r.Int("is_blocked") != 0
    };

    private static Dependency MapDependency(SqliteRow r) => new()
    {
        IssueId = r.Str("issue_id"),
        DependsOnId = r.Str("depends_on_id"),
        Type = r.Str("type"),
        CreatedAt = r.Str("created_at"),
        CreatedBy = r.Str("created_by"),
        Metadata = r.Str("metadata")
    };

    private static Comment MapComment(SqliteRow r) => new()
    {
        Id = r.Str("id"),
        IssueId = r.Str("issue_id"),
        Author = r.Str("author"),
        Text = r.Str("text"),
        CreatedAt = r.Str("created_at")
    };

    public static JsonElement? ParseMetadata(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string MetadataText(JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Object or JsonValueKind.Array } ? element.Value.GetRawText() : "";

    // ----- filtering -----------------------------------------------------

    private static string Placeholders(int count) => string.Join(",", Enumerable.Repeat("?", count));

    private string BuildWhere(IssueQuery q, List<object?> args)
    {
        var conditions = new List<string>();
        void Add(string condition) => conditions.Add(condition);

        if (q.Ids is { Count: > 0 })
        {
            Add($"i.id IN ({Placeholders(q.Ids.Count)})");
            foreach (var id in q.Ids) args.Add(id);
        }

        if (q.Statuses is { Count: > 0 })
        {
            Add($"i.status IN ({Placeholders(q.Statuses.Count)})");
            foreach (var status in q.Statuses) args.Add(Statuses.Normalize(status));
        }
        else if (!q.All && q.IncludeClosed != true)
        {
            Add("i.status <> 'closed'");
        }

        if (!string.IsNullOrEmpty(q.Type))
        {
            Add("i.issue_type = ?");
            args.Add(IssueTypes.Normalize(q.Type));
        }

        if (q.ExcludeTypes is { Count: > 0 })
        {
            Add($"i.issue_type NOT IN ({Placeholders(q.ExcludeTypes.Count)})");
            foreach (var t in q.ExcludeTypes) args.Add(IssueTypes.Normalize(t));
        }

        if (q.Labels is { Count: > 0 })
        {
            Add($"(SELECT COUNT(DISTINCT l.label) FROM labels l WHERE l.issue_id = i.id AND l.label IN ({Placeholders(q.Labels.Count)})) = {q.Labels.Count}");
            foreach (var label in q.Labels) args.Add(label);
        }

        if (q.LabelAny is { Count: > 0 })
        {
            Add($"EXISTS (SELECT 1 FROM labels l WHERE l.issue_id = i.id AND l.label IN ({Placeholders(q.LabelAny.Count)}))");
            foreach (var label in q.LabelAny) args.Add(label);
        }

        if (q.ExcludeLabels is { Count: > 0 })
        {
            Add($"NOT EXISTS (SELECT 1 FROM labels l WHERE l.issue_id = i.id AND l.label IN ({Placeholders(q.ExcludeLabels.Count)}))");
            foreach (var label in q.ExcludeLabels) args.Add(label);
        }

        if (q.NoLabels == true) Add("NOT EXISTS (SELECT 1 FROM labels l WHERE l.issue_id = i.id)");

        if (!string.IsNullOrEmpty(q.Assignee))
        {
            Add("i.assignee = ?");
            args.Add(q.Assignee);
        }

        if (q.NoAssignee == true) Add("i.assignee = ''");

        if (q.Priority is { } priority)
        {
            Add("i.priority = ?");
            args.Add(priority);
        }

        if (q.PriorityMin is { } min)
        {
            Add("i.priority >= ?");
            args.Add(min);
        }

        if (q.PriorityMax is { } max)
        {
            Add("i.priority <= ?");
            args.Add(max);
        }

        if (!string.IsNullOrEmpty(q.Parent))
        {
            Add("EXISTS (SELECT 1 FROM dependencies p WHERE p.issue_id = i.id AND p.type = 'parent-child' AND p.depends_on_id = ?)");
            args.Add(q.Parent);
        }

        if (q.NoParent == true)
        {
            Add("NOT EXISTS (SELECT 1 FROM dependencies p WHERE p.issue_id = i.id AND p.type = 'parent-child')");
        }

        if (!string.IsNullOrEmpty(q.TitleContains))
        {
            Add("lower(i.title) LIKE lower(?)");
            args.Add("%" + q.TitleContains + "%");
        }

        if (!string.IsNullOrEmpty(q.DescriptionContains))
        {
            Add("lower(i.description) LIKE lower(?)");
            args.Add("%" + q.DescriptionContains + "%");
        }

        if (!string.IsNullOrEmpty(q.NotesContains))
        {
            Add("lower(i.notes) LIKE lower(?)");
            args.Add("%" + q.NotesContains + "%");
        }

        if (q.EmptyDescription == true)
        {
            Add("(i.description IS NULL OR i.description = '')");
        }

        if (!string.IsNullOrEmpty(q.ExternalRef))
        {
            Add("lower(i.external_ref) LIKE lower(?)");
            args.Add("%" + q.ExternalRef + "%");
        }

        if (!string.IsNullOrEmpty(q.MetadataKey))
        {
            Add("(json_valid(i.metadata) AND EXISTS (SELECT 1 FROM json_each(i.metadata) je WHERE je.key = ?))");
            args.Add(q.MetadataKey);
        }

        if (!string.IsNullOrEmpty(q.CreatedAfter))
        {
            Add("i.created_at >= ?");
            args.Add(NormalizeBound(q.CreatedAfter));
        }

        if (!string.IsNullOrEmpty(q.CreatedBefore))
        {
            Add("i.created_at <= ?");
            args.Add(NormalizeBound(q.CreatedBefore));
        }

        if (!string.IsNullOrEmpty(q.UpdatedAfter))
        {
            Add("i.updated_at >= ?");
            args.Add(NormalizeBound(q.UpdatedAfter));
        }

        if (!string.IsNullOrEmpty(q.UpdatedBefore))
        {
            Add("i.updated_at <= ?");
            args.Add(NormalizeBound(q.UpdatedBefore));
        }

        if (!string.IsNullOrEmpty(q.ClosedAfter))
        {
            Add("i.closed_at >= ?");
            args.Add(NormalizeBound(q.ClosedAfter));
        }

        if (!string.IsNullOrEmpty(q.ClosedBefore))
        {
            Add("i.closed_at <= ?");
            args.Add(NormalizeBound(q.ClosedBefore));
        }

        var now = BeadTime.NowString();

        if (q.Deferred == true)
        {
            Add("i.defer_until IS NOT NULL");
        }

        if (q.Overdue == true)
        {
            Add("i.due_at IS NOT NULL AND i.due_at < ? AND i.status <> 'closed'");
            args.Add(now);
        }

        if (q.Pinned == true) Add("i.pinned = 1");
        if (q.NoPinned == true) Add("i.pinned = 0");
        if (q.IncludeEphemeral == false) Add("i.ephemeral = 0");
        if (q.IncludeTemplates == false) Add("i.is_template = 0");

        if (q.Ready == true)
        {
            Add("(i.status = 'open' AND (i.defer_until IS NULL OR i.defer_until <= ?) AND NOT " + BlockedExpr + ")");
            args.Add(now);
        }

        if (q.Blocked == true)
        {
            Add($"(i.status = 'blocked' OR {BlockedExpr})");
        }

        if (!string.IsNullOrEmpty(q.Text))
        {
            Add("(lower(i.id) LIKE lower(?) OR lower(i.title) LIKE lower(?) OR lower(i.description) LIKE lower(?))");
            var pattern = "%" + q.Text + "%";
            args.Add(pattern);
            args.Add(pattern);
            args.Add(pattern);
        }

        return conditions.Count == 0 ? "" : " WHERE " + string.Join(" AND ", conditions);
    }

    private static string NormalizeBound(string expression)
    {
        if (DateTimeOffset.TryParse(expression, out var parsed) && expression.Length > 10)
        {
            return BeadTime.Format(parsed);
        }
        return expression.Length == 10 ? BeadTime.Format(BeadTime.ParseExpression(expression)) : expression;
    }

    private static string BuildOrderBy(IssueQuery q)
    {
        var (column, direction) = (q.Sort ?? "").ToLowerInvariant() switch
        {
            "created" => ("i.created_at", "DESC"),
            "updated" => ("i.updated_at", "DESC"),
            "closed" => ("i.closed_at", "DESC"),
            "status" => ("i.status", "ASC"),
            "id" => ("i.id", "ASC"),
            "title" => ("i.title COLLATE NOCASE", "ASC"),
            "type" => ("i.issue_type", "ASC"),
            "assignee" => ("i.assignee COLLATE NOCASE", "ASC"),
            _ => ("i.priority", "ASC")
        };

        if (q.Reverse) direction = direction == "ASC" ? "DESC" : "ASC";
        var secondary = q.Sort is "created" or "updated" or "closed" ? "i.id" : "i.created_at";
        return $" ORDER BY {column} {direction}, {secondary} ASC";
    }

    // ----- hydration -----------------------------------------------------

    private void Hydrate(List<Issue> issues, bool includeComments)
    {
        if (issues.Count == 0) return;
        var byId = new Dictionary<string, Issue>(issues.Count, StringComparer.Ordinal);
        foreach (var issue in issues) byId[issue.Id] = issue;

        foreach (var chunk in Chunk(issues.Select(i => i.Id).ToList(), 400))
        {
            var args = chunk.Cast<object?>().ToArray();
            var placeholders = Placeholders(chunk.Count);

            var labels = _db.Query(
                $"SELECT issue_id, label FROM labels WHERE issue_id IN ({placeholders}) ORDER BY label",
                args, r => (Id: r.Str("issue_id"), Label: r.Str("label")));
            foreach (var (id, label) in labels)
            {
                if (byId.TryGetValue(id, out var issue)) issue.Labels.Add(label);
            }

            var deps = _db.Query(
                $"SELECT issue_id, depends_on_id, type, created_at, created_by, metadata FROM dependencies WHERE issue_id IN ({placeholders})",
                args, MapDependency);
            foreach (var dep in deps)
            {
                if (byId.TryGetValue(dep.IssueId, out var issue)) issue.Dependencies.Add(dep);
            }

            if (includeComments)
            {
                var comments = _db.Query(
                    $"SELECT id, issue_id, author, text, created_at FROM comments WHERE issue_id IN ({placeholders}) ORDER BY created_at",
                    args, MapComment);
                foreach (var comment in comments)
                {
                    if (!byId.TryGetValue(comment.IssueId, out var issue)) continue;
                    issue.Comments ??= new List<Comment>();
                    issue.Comments.Add(comment);
                }
            }
        }
    }

    private static List<List<string>> Chunk(List<string> values, int size)
    {
        var chunks = new List<List<string>>();
        for (var i = 0; i < values.Count; i += size)
        {
            chunks.Add(values.GetRange(i, Math.Min(size, values.Count - i)));
        }
        return chunks;
    }

    public void Dispose() => _db.Dispose();
}
