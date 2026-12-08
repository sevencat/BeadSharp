using System.Text;
using BeadSharp.Core;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static partial class Commands
{
    private static int Dep(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("type", "t")
            .Value("blocks", "b")
            .Value("blocked-by")
            .Value("depends-on")
            .Value("direction")
            .Value("file")
            .Bool("no-cycle-check")
            .Bool("json")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Dep();
            return 0;
        }

        var positionals = args.Positional.ToList();
        var sub = positionals.Count > 0 ? positionals[0] : "";

        if (sub is "add" or "remove" or "list" or "tree" or "cycles" or "relate" or "unrelate")
        {
            positionals.RemoveAt(0);
        }
        else
        {
            sub = "add";
        }

        using var env = CliEnv.Open(options);

        switch (sub)
        {
            case "add":
            {
                env.EnsureWritable();
                var file = args.Get("file");
                if (file is not null)
                {
                    var count = 0;
                    foreach (var line in File.ReadLines(file))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        var parts = line.Trim().TrimStart('{').TrimEnd('}').Split(',');
                        string? from = null, to = null;
                        foreach (var part in parts)
                        {
                            var pair = part.Split(':', 2);
                            if (pair.Length != 2) continue;
                            var key = pair[0].Trim().Trim('"');
                            var value = pair[1].Trim().Trim('"');
                            if (key == "from") from = value;
                            if (key == "to") to = value;
                        }
                        if (from is null || to is null) continue;
                        env.Service.AddDependency(from, to, args.Get("type"), !args.Flag("no-cycle-check"));
                        count++;
                    }
                    if (!options.Quiet) Console.WriteLine($"Added {count} dependency edge(s).");
                    return 0;
                }

                var target = args.Get("blocked-by") ?? args.Get("depends-on");
                string issueId;
                string dependsOn;

                if (target is not null)
                {
                    if (positionals.Count == 0) throw new BeadException("dep add: issue id is required", 2, "invalid");
                    issueId = positionals[0];
                    dependsOn = target;
                }
                else if (args.Get("blocks") is { } blocks)
                {
                    if (positionals.Count == 0) throw new BeadException("dep add: issue id is required", 2, "invalid");
                    // "<blocker> --blocks <blocked>" is the reverse of "blocked depends on blocker".
                    issueId = blocks;
                    dependsOn = positionals[0];
                }
                else
                {
                    if (positionals.Count < 2) throw new BeadException("dep add: <issue-id> <depends-on-id>", 2, "invalid");
                    issueId = positionals[0];
                    dependsOn = positionals[1];
                }

                env.Service.AddDependency(issueId, dependsOn, args.Get("type"), !args.Flag("no-cycle-check"));
                if (options.Json) Out.Json(new Dictionary<string, string> { ["issue_id"] = issueId, ["depends_on_id"] = dependsOn });
                else Console.WriteLine($"Added dependency: {issueId} depends on {dependsOn}");
                return 0;
            }

            case "remove":
            {
                env.EnsureWritable();
                if (positionals.Count < 2) throw new BeadException("dep remove: <issue-id> <depends-on-id>", 2, "invalid");
                var removed = env.Service.RemoveDependency(positionals[0], positionals[1], args.Get("type"));
                if (options.Json) Out.Json(new CountResult { Count = removed });
                else Console.WriteLine($"Removed {removed} dependency edge(s): {positionals[0]} -> {positionals[1]}");
                return 0;
            }

            case "list":
            {
                if (positionals.Count == 0) throw new BeadException("dep list: at least one issue id is required", 2, "invalid");
                var direction = args.Get("direction") ?? "down";
                var results = new List<(string Id, Dependency Dep)>();
                foreach (var id in positionals)
                {
                    foreach (var dep in env.Service.Dependencies(id, direction, args.Get("type")))
                    {
                        results.Add((id, dep));
                    }
                }

                if (options.Json)
                {
                    Out.ArrayJson(results.Select(r => r.Dep));
                    return 0;
                }

                if (results.Count == 0) Console.WriteLine("No dependencies.");
                foreach (var (id, dep) in results)
                {
                    var other = direction is "up" or "dependents" ? dep.IssueId : dep.DependsOnId;
                    string status;
                    try
                    {
                        status = env.Service.RequireIssue(other).Status;
                    }
                    catch (BeadException)
                    {
                        status = "missing";
                    }
                    var arrow = direction is "up" or "dependents" ? "<-" : "->";
                    Console.WriteLine($"{dep.Type,-16} {id} {arrow} {other} ({status})");
                }
                return 0;
            }

            case "tree":
            {
                if (positionals.Count == 0) throw new BeadException("dep tree: issue id is required", 2, "invalid");
                var builder = new StringBuilder();
                var visited = new HashSet<string>(StringComparer.Ordinal);
                BuildTree(env.Service, positionals[0], builder, "", visited, 0);
                if (options.Json)
                {
                    Out.RawJson("{\"tree\":" + BeadJson.Serialize(builder.ToString()) + "}");
                    return 0;
                }
                Console.Write(builder.ToString());
                return 0;
            }

            case "cycles":
            {
                var cycles = env.Service.FindCycles();
                if (options.Json)
                {
                    Out.ArrayJson(cycles);
                    return 0;
                }
                if (cycles.Count == 0) Console.WriteLine("No dependency cycles.");
                foreach (var cycle in cycles)
                {
                    Console.WriteLine(string.Join(" -> ", cycle.Append(cycle[0])));
                }
                return 0;
            }

            case "relate":
            {
                env.EnsureWritable();
                if (positionals.Count < 2) throw new BeadException("dep relate: <a> <b>", 2, "invalid");
                env.Service.AddDependency(positionals[0], positionals[1], "related", checkCycle: false);
                env.Service.AddDependency(positionals[1], positionals[0], "related", checkCycle: false);
                if (!options.Quiet) Console.WriteLine($"Related {positionals[0]} <-> {positionals[1]}");
                return 0;
            }

            case "unrelate":
            {
                env.EnsureWritable();
                if (positionals.Count < 2) throw new BeadException("dep unrelate: <a> <b>", 2, "invalid");
                env.Service.RemoveDependency(positionals[0], positionals[1], "related");
                env.Service.RemoveDependency(positionals[1], positionals[0], "related");
                if (!options.Quiet) Console.WriteLine($"Unrelated {positionals[0]} <-> {positionals[1]}");
                return 0;
            }

            default:
                throw new BeadException($"unknown dep subcommand: {sub}", 2, "invalid");
        }
    }

    private static void BuildTree(BeadService service, string id, StringBuilder builder, string indent,
        HashSet<string> visited, int depth)
    {
        Issue issue;
        try
        {
            issue = service.RequireIssue(id);
        }
        catch (BeadException)
        {
            builder.Append(indent).AppendLine($"{id} (missing)");
            return;
        }

        builder.Append(indent).Append(Out.StatusSymbol(issue.Status)).Append(' ').Append(issue.Id)
            .Append(" [P").Append(issue.Priority).Append("] ").AppendLine(issue.Title);

        if (depth > 64 || !visited.Add(id)) return;

        foreach (var dep in service.Dependencies(id, "down", null))
        {
            if (!DepTypes.IsBlocking(dep.Type) && dep.Type != DepTypes.ParentChild) continue;
            builder.Append(indent).Append("  ").AppendLine($"({dep.Type})");
            BuildTree(service, dep.DependsOnId, builder, indent + "    ", visited, depth + 1);
        }
    }

    private static int Graph(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("dot")
            .Bool("html")
            .Bool("box")
            .Bool("compact")
            .Bool("open")
            .Bool("all")
            .Value("format")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Graph();
            return 0;
        }

        if (args.Positional.Count > 0 && args.Positional[0] == "check")
        {
            using var checkEnv = CliEnv.Open(options);
            var cycles = checkEnv.Service.FindCycles();
            if (options.Json) Out.ArrayJson(cycles);
            else if (cycles.Count == 0) Console.WriteLine("Dependency graph is acyclic.");
            else foreach (var cycle in cycles) Console.WriteLine(string.Join(" -> ", cycle.Append(cycle[0])));
            return cycles.Count == 0 ? 0 : 1;
        }

        using var env = CliEnv.Open(options);
        var rootId = args.First;

        if (args.Flag("dot"))
        {
            Console.Write(BuildDot(env.Service, rootId));
            return 0;
        }

        if (args.Flag("html"))
        {
            Console.Write(BuildHtml(env.Service, rootId));
            return 0;
        }

        if (rootId is not null)
        {
            var builder = new StringBuilder();
            BuildTree(env.Service, rootId, builder, "", new HashSet<string>(StringComparer.Ordinal), 0);
            Console.Write(builder.ToString());
            return 0;
        }

        var issues = env.Service.List(new IssueQuery { All = args.Flag("all"), Limit = 0, Sort = "priority" });
        foreach (var issue in issues) Out.IssueLine(issue);
        return 0;
    }

    private static string BuildDot(BeadService service, string? rootId)
    {
        var builder = new StringBuilder();
        builder.AppendLine("digraph beads {");
        builder.AppendLine("  rankdir=LR;");
        builder.AppendLine("  node [shape=box, style=rounded, fontname=\"Segoe UI\"];");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        if (rootId is not null) queue.Enqueue(rootId);

        while (queue.Count > 0 && seen.Count < 5000)
        {
            var id = queue.Dequeue();
            if (!seen.Add(id)) continue;
            Issue? issue = null;
            try
            {
                issue = service.RequireIssue(id);
            }
            catch (BeadException)
            {
            }

            var label = issue is null ? id : $"{id}\\n{issue.Title.Replace("\"", "'")}";
            var color = issue?.Status switch
            {
                Statuses.Closed => "gray80",
                Statuses.InProgress => "lightblue",
                Statuses.Blocked => "lightcoral",
                _ => "white"
            };
            builder.AppendLine($"  \"{id}\" [label=\"{label}\", fillcolor={color}, style=\"rounded,filled\"];");

            foreach (var dep in service.Dependencies(id, "down", null))
            {
                if (!DepTypes.IsBlocking(dep.Type)) continue;
                builder.AppendLine($"  \"{id}\" -> \"{dep.DependsOnId}\";");
                queue.Enqueue(dep.DependsOnId);
            }
        }

        builder.AppendLine("}");
        return builder.ToString();
    }

    private static string BuildHtml(BeadService service, string? rootId)
    {
        var dot = BuildDot(service, rootId);
        var escaped = System.Net.WebUtility.HtmlEncode(dot);
        return $$"""
<!doctype html>
<html lang="en">
<head><meta charset="utf-8"><title>BeadSharp dependency graph</title>
<style>body{font-family:Consolas,monospace;margin:2rem;background:#111;color:#eee}pre{white-space:pre-wrap}</style>
</head>
<body><h1>BeadSharp dependency graph</h1>
<p>Render this DOT with Graphviz, or pipe <code>bds graph --dot</code> into <code>dot -Tsvg</code>.</p>
<pre>{{escaped}}</pre>
</body></html>
""";
    }
}
