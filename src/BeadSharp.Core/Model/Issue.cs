using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeadSharp.Core.Model;

/// <summary>An issue (bead). Field names follow the bd JSON schema.</summary>
public sealed class Issue
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("design")] public string Design { get; set; } = "";
    [JsonPropertyName("acceptance_criteria")] public string AcceptanceCriteria { get; set; } = "";
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";
    [JsonPropertyName("spec_id")] public string SpecId { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = Statuses.Open;
    [JsonPropertyName("priority")] public int Priority { get; set; } = 2;
    [JsonPropertyName("issue_type")] public string IssueType { get; set; } = "task";
    [JsonPropertyName("is_blocked")] public bool IsBlocked { get; set; }
    [JsonPropertyName("assignee")] public string Assignee { get; set; } = "";
    [JsonPropertyName("owner")] public string Owner { get; set; } = "";
    [JsonPropertyName("estimated_minutes")] public int? EstimatedMinutes { get; set; }
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("created_by")] public string CreatedBy { get; set; } = "";
    [JsonPropertyName("updated_at")] public string UpdatedAt { get; set; } = "";
    [JsonPropertyName("started_at")] public string? StartedAt { get; set; }
    [JsonPropertyName("closed_at")] public string? ClosedAt { get; set; }
    [JsonPropertyName("close_reason")] public string CloseReason { get; set; } = "";
    [JsonPropertyName("closed_by_session")] public string ClosedBySession { get; set; } = "";
    [JsonPropertyName("due_at")] public string? DueAt { get; set; }
    [JsonPropertyName("defer_until")] public string? DeferUntil { get; set; }
    [JsonPropertyName("external_ref")] public string ExternalRef { get; set; } = "";
    [JsonPropertyName("source_system")] public string SourceSystem { get; set; } = "";
    [JsonPropertyName("metadata")] public JsonElement? Metadata { get; set; }
    [JsonPropertyName("pinned")] public bool Pinned { get; set; }
    [JsonPropertyName("is_template")] public bool IsTemplate { get; set; }
    [JsonPropertyName("ephemeral")] public bool Ephemeral { get; set; }

    [JsonPropertyName("labels")] public List<string> Labels { get; set; } = new();
    [JsonPropertyName("dependencies")] public List<Dependency> Dependencies { get; set; } = new();
    [JsonPropertyName("comments")] public List<Comment>? Comments { get; set; }

    /// <summary>Internal: parent id derived from the parent-child dependency, not serialized.</summary>
    [JsonIgnore] public string? ParentId { get; set; }

    public Issue Clone()
    {
        var copy = (Issue)MemberwiseClone();
        copy.Labels = new List<string>(Labels);
        copy.Dependencies = Dependencies.Select(d => d.Clone()).ToList();
        copy.Comments = Comments?.Select(c => c.Clone()).ToList();
        return copy;
    }
}

public static class Statuses
{
    public const string Open = "open";
    public const string InProgress = "in_progress";
    public const string Blocked = "blocked";
    public const string Deferred = "deferred";
    public const string Closed = "closed";
    public const string Pinned = "pinned";
    public const string Hooked = "hooked";

    public static readonly string[] BuiltIn =
    [
        Open, InProgress, Blocked, Deferred, Closed
    ];

    public static string Normalize(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return Open;
        var s = status.Trim().ToLowerInvariant().Replace('-', '_');
        return s switch
        {
            "inprogress" or "in progress" or "doing" or "started" => InProgress,
            "todo" or "new" => Open,
            "done" or "resolved" or "complete" or "completed" => Closed,
            "defer" or "deferred" => Deferred,
            _ => s
        };
    }

    public static bool IsClosed(string? status) =>
        string.Equals(status, Closed, StringComparison.OrdinalIgnoreCase);
}

public static class IssueTypes
{
    public static readonly string[] Core =
    [
        "bug", "feature", "task", "epic", "chore", "decision", "spike", "story", "milestone"
    ];

    public static string Normalize(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return "task";
        var t = type.Trim().ToLowerInvariant();
        return t switch
        {
            "enhancement" or "feat" => "feature",
            "dec" or "adr" => "decision",
            "mr" or "merge-request" => "feature",
            "mol" or "molecule" => "task",
            _ => t
        };
    }

    public static bool IsCore(string type) =>
        Core.Contains(type, StringComparer.OrdinalIgnoreCase);
}
