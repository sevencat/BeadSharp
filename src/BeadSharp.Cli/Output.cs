using System.Text;
using System.Text.Json;
using BeadSharp.Core;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Storage;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal sealed class CliEnv : IDisposable
{
    public required GlobalOptions Options { get; init; }
    public required Workspace Workspace { get; init; }
    public required IStore Store { get; init; }
    public required BeadService Service { get; init; }

    public bool Json => Options.Json;

    public static CliEnv Open(GlobalOptions options)
    {
        var workspace = Workspace.Find(options.Directory, options.DbPath);

        if (workspace is null)
        {
            if (options.Server is null)
            {
                throw new BeadException(
                    "not a BeadSharp workspace (no .bdsharp directory found); run 'bds init' first", 1, "no_workspace");
            }
            workspace = VirtualWorkspace(options);
        }

        if (!string.IsNullOrWhiteSpace(options.Server)) workspace.ServerUrl = options.Server!.Trim();
        if (!string.IsNullOrWhiteSpace(options.Project)) workspace.ProjectName = BeadsIds.SanitizeProject(options.Project);
        if (!string.IsNullOrWhiteSpace(options.User)) workspace.UserName = options.User!.Trim();
        if (options.Password is not null) workspace.Password = options.Password;

        // bd/Dolt remotes accept `https://user:pass@host`; keep the same habit working and
        // fold the userinfo into the credential fields so the URL itself stays clean.
        if (!string.IsNullOrWhiteSpace(workspace.ServerUrl))
        {
            var (url, urlUser, urlPassword) = Core.Storage.Remote.RemoteStore.SplitCredentials(workspace.ServerUrl!);
            workspace.ServerUrl = url;
            if (string.IsNullOrWhiteSpace(workspace.UserName) && urlUser is not null) workspace.UserName = urlUser;
            if (string.IsNullOrEmpty(workspace.Password) && urlPassword is not null) workspace.Password = urlPassword;
        }

        var actor = ResolveActor(options.Actor);
        var store = StoreFactory.Open(workspace);
        var service = new BeadService(store, workspace, actor);
        return new CliEnv { Options = options, Workspace = workspace, Store = store, Service = service };
    }

    private static Workspace VirtualWorkspace(GlobalOptions options)
    {
        var root = Path.GetFullPath(options.Directory ?? Directory.GetCurrentDirectory());
        var name = BeadsIds.SanitizeProject(Path.GetFileName(root));
        return new Workspace
        {
            Root = root,
            BeadsDir = Path.Combine(root, Workspace.DirectoryName),
            DatabasePath = Path.Combine(root, Workspace.DirectoryName, Workspace.DatabaseFileName),
            JsonlPath = Path.Combine(root, Workspace.DirectoryName, Workspace.JsonlFileName),
            Prefix = name,
            ProjectName = name
        };
    }

    public static string ResolveActor(string? explicitActor)
    {
        if (!string.IsNullOrWhiteSpace(explicitActor)) return explicitActor!.Trim();
        var env = Environment.GetEnvironmentVariable("BEADS_ACTOR");
        if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
        var git = TryGitUser();
        if (!string.IsNullOrWhiteSpace(git)) return git!;
        return Environment.UserName;
    }

    private static string? TryGitUser()
    {
        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo("git", "config user.name")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = System.Diagnostics.Process.Start(startInfo);
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(2000);
            return string.IsNullOrWhiteSpace(output) ? null : output;
        }
        catch
        {
            return null;
        }
    }

    public void EnsureWritable()
    {
        if (Options.ReadOnly) throw new BeadException("read-only mode: write operations are blocked", 1, "readonly");
    }

    public void Dispose() => Store.Dispose();
}

/// <summary>JSON envelopes and human-readable formatting.</summary>
internal static class Out
{
    public static void WriteLine(string text = "") => Console.WriteLine(text);

    public static void IssuesJson(IEnumerable<Issue> issues)
    {
        var builder = new StringBuilder();
        builder.Append("{\"issues\":[");
        var first = true;
        foreach (var issue in issues)
        {
            if (!first) builder.Append(',');
            builder.Append(BeadJson.Serialize(issue));
            first = false;
        }
        builder.Append("]}");
        Console.WriteLine(builder.ToString());
    }

    public static void ArrayJson<T>(IEnumerable<T> values)
    {
        var builder = new StringBuilder();
        builder.Append('[');
        var first = true;
        foreach (var value in values)
        {
            if (!first) builder.Append(',');
            builder.Append(BeadJson.Serialize(value));
            first = false;
        }
        builder.Append(']');
        Console.WriteLine(builder.ToString());
    }

    public static void DependenciesJson(IEnumerable<Dependency> dependencies)
    {
        Console.WriteLine("{\"dependencies\":[" + string.Join(",", dependencies.Select(BeadJson.Serialize)) + "]}");
    }

    public static void Json<T>(T value) => Console.WriteLine(BeadJson.Serialize(value));

    public static void RawJson(string json) => Console.WriteLine(json);

    public static string StatusSymbol(string status) => status switch
    {
        Statuses.Open => "[ ]",
        Statuses.InProgress => "[~]",
        Statuses.Blocked => "[!]",
        Statuses.Deferred => "[z]",
        Statuses.Closed => "[x]",
        Statuses.Pinned => "[*]",
        _ => "[ ]"
    };

    public static void IssueLine(Issue issue)
    {
        var builder = new StringBuilder();
        builder.Append(StatusSymbol(issue.Status)).Append(' ');
        builder.Append(issue.Id);
        builder.Append(" [P").Append(issue.Priority).Append(']');
        if (issue.IsBlocked && !Statuses.IsClosed(issue.Status)) builder.Append(" [blocked]");
        if (!string.IsNullOrEmpty(issue.Assignee)) builder.Append(" @").Append(issue.Assignee);
        if (issue.Labels.Count > 0) builder.Append(" (").Append(string.Join(",", issue.Labels)).Append(')');
        builder.Append("  ").Append(issue.Title);
        Console.WriteLine(builder.ToString());
    }

    public static void IssueDetail(Issue issue)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"{StatusSymbol(issue.Status)} {issue.Id}  {issue.Title}");
        builder.AppendLine($"   status: {issue.Status}   priority: P{issue.Priority}   type: {issue.IssueType}");
        if (!string.IsNullOrEmpty(issue.Assignee)) builder.AppendLine($"   assignee: {issue.Assignee}");
        if (!string.IsNullOrEmpty(issue.Owner)) builder.AppendLine($"   owner: {issue.Owner}");
        builder.AppendLine($"   created: {issue.CreatedAt} by {issue.CreatedBy}   updated: {issue.UpdatedAt}");
        if (issue.StartedAt is not null) builder.AppendLine($"   started: {issue.StartedAt}");
        if (issue.ClosedAt is not null) builder.AppendLine($"   closed:  {issue.ClosedAt} ({issue.CloseReason})");
        if (issue.DueAt is not null) builder.AppendLine($"   due: {issue.DueAt}");
        if (issue.DeferUntil is not null) builder.AppendLine($"   defer until: {issue.DeferUntil}");
        if (issue.EstimatedMinutes is { } estimate) builder.AppendLine($"   estimate: {estimate} min");
        if (!string.IsNullOrEmpty(issue.ExternalRef)) builder.AppendLine($"   external: {issue.ExternalRef}");
        if (issue.Labels.Count > 0) builder.AppendLine($"   labels: {string.Join(", ", issue.Labels)}");

        if (issue.Dependencies.Count > 0)
        {
            builder.AppendLine("   dependencies:");
            foreach (var dep in issue.Dependencies)
            {
                builder.AppendLine($"     {dep.Type,-16} {dep.DependsOnId}");
            }
        }

        if (issue.Comments is { Count: > 0 })
        {
            builder.AppendLine($"   comments ({issue.Comments.Count}):");
            foreach (var comment in issue.Comments)
            {
                builder.AppendLine($"     [{comment.CreatedAt}] {comment.Author}: {comment.Text}");
            }
        }

        if (!string.IsNullOrWhiteSpace(issue.Description))
        {
            builder.AppendLine("   description:");
            foreach (var line in issue.Description.Split('\n'))
            {
                builder.AppendLine("     " + line.TrimEnd('\r'));
            }
        }

        if (!string.IsNullOrWhiteSpace(issue.Design))
        {
            builder.AppendLine("   design:");
            foreach (var line in issue.Design.Split('\n')) builder.AppendLine("     " + line.TrimEnd('\r'));
        }

        if (!string.IsNullOrWhiteSpace(issue.AcceptanceCriteria))
        {
            builder.AppendLine("   acceptance criteria:");
            foreach (var line in issue.AcceptanceCriteria.Split('\n')) builder.AppendLine("     " + line.TrimEnd('\r'));
        }

        if (!string.IsNullOrWhiteSpace(issue.Notes))
        {
            builder.AppendLine("   notes:");
            foreach (var line in issue.Notes.Split('\n')) builder.AppendLine("     " + line.TrimEnd('\r'));
        }

        Console.Write(builder.ToString());
    }

    /// <summary>Writes SQL rows as JSON, preserving numeric vs text types.</summary>
    public static void RowsJson(IReadOnlyList<Dictionary<string, object?>> rows)
    {
        using var stream = Console.OpenStandardOutput();
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        writer.WritePropertyName("rows");
        writer.WriteStartArray();
        foreach (var row in rows)
        {
            writer.WriteStartObject();
            foreach (var pair in row)
            {
                writer.WritePropertyName(pair.Key);
                WriteValue(writer, pair.Value);
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        Console.WriteLine();
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case long l:
                writer.WriteNumberValue(l);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case double d:
                writer.WriteNumberValue(d);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            default:
                writer.WriteStringValue(value.ToString());
                break;
        }
    }

    public static void Error(string message) => Console.Error.WriteLine("Error: " + message);
}
