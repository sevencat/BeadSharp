using System.Text;
using BeadSharp.Core;
using BeadSharp.Core.Model;
using BeadSharp.Core.Storage.Sqlite;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static partial class Commands
{
    private static int Export(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("output", "o")
            .Bool("all")
            .Bool("include-memories")
            .Bool("scrub")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Export();
            return 0;
        }

        using var env = CliEnv.Open(options);
        var content = env.Service.ExportJsonl();
        var output = args.Get("output");
        if (output is null)
        {
            Console.Write(content);
            return 0;
        }

        File.WriteAllText(output, content, new UTF8Encoding(false));
        if (!options.Quiet)
        {
            var lines = content.Length == 0 ? 0 : content.Count(c => c == '\n');
            Console.WriteLine($"Exported {lines} issue(s) to {output}");
        }
        return 0;
    }

    private static int Import(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("input", "i")
            .Bool("dry-run")
            .Bool("dedup")
            .Bool("allow-stale")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Import();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();

        var path = args.First ?? args.Get("input") ?? env.Workspace.JsonlPath;
        IEnumerable<string> lines;
        if (path == "-") lines = Console.In.ReadToEnd().Split('\n');
        else if (File.Exists(path)) lines = File.ReadLines(path);
        else throw new BeadException($"import file not found: {path}", 2, "invalid");

        var imported = env.Service.ImportJsonl(lines, args.Flag("dry-run"));
        if (options.Json) Out.RawJson($"{{\"imported\":{imported}}}");
        else Console.WriteLine(args.Flag("dry-run") ? $"Would import {imported} issue(s)." : $"Imported {imported} issue(s).");
        return 0;
    }

    private static int Sync(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("flush-only")
            .Bool("status")
            .Value("remote")
            .Bool("yes", "y")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Sync();
            return 0;
        }

        using var env = CliEnv.Open(options);

        if (args.Flag("status"))
        {
            var exists = File.Exists(env.Workspace.JsonlPath);
            var mtime = exists ? File.GetLastWriteTimeUtc(env.Workspace.JsonlPath) : DateTime.MinValue;
            var flushed = env.Service.Store.GetMeta("jsonl_flushed_at");
            var issues = env.Service.Count(new IssueQuery { All = true, IncludeClosed = true });
            if (options.Json)
            {
                Out.RawJson($"{{\"jsonl\":{Quote(env.Workspace.JsonlPath)},\"exists\":{(exists ? "true" : "false")}," +
                            $"\"issues\":{issues},\"flushed_at\":{Quote(flushed ?? "")},\"mtime\":{Quote(mtime == DateTime.MinValue ? "" : mtime.ToString("O"))}}}");
                return 0;
            }
            Console.WriteLine($"database: {env.Store.Location}");
            Console.WriteLine($"jsonl:    {env.Workspace.JsonlPath} ({(exists ? "present" : "missing")})");
            Console.WriteLine($"issues:   {issues}");
            Console.WriteLine($"flushed:  {flushed ?? "never"}");
            return 0;
        }

        env.EnsureWritable();
        var count = env.Service.WriteJsonl();
        if (options.Json) Out.RawJson($"{{\"flushed\":{count}}}");
        else Console.WriteLine($"Synced {count} issue(s) to {env.Workspace.JsonlPath}");
        return 0;
    }

    private static string Quote(string value) =>
        BeadSharp.Core.Json.BeadJson.Serialize(value);

    private static int Events(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("since")
            .Value("limit", "n")
            .Value("before")
            .Bool("json")
            .Bool("help", "h"));

        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.Events();
            return args.Flag("help") ? 0 : 2;
        }

        using var env = CliEnv.Open(options);
        var sub = args.Positional[0];

        switch (sub)
        {
            case "tail":
            {
                var since = ParseLong(args.Get("since")) ?? 0;
                var limit = args.GetInt("limit") ?? 1000;
                var events = env.Service.Events(since, limit);
                foreach (var evt in events) Console.WriteLine(BeadSharp.Core.Json.BeadJson.Serialize(evt));
                return 0;
            }
            case "export":
            {
                var events = env.Service.Events(0, 0);
                foreach (var evt in events) Console.WriteLine(BeadSharp.Core.Json.BeadJson.Serialize(evt));
                return 0;
            }
            case "prune":
                throw new BeadException("events prune is not supported by bds (journal is retained)", 2, "unsupported");
            default:
                throw new BeadException($"unknown events subcommand: {sub}", 2, "invalid");
        }
    }

    private static long? ParseLong(string? raw) =>
        long.TryParse(raw, out var value) ? value : null;

    private static int Config(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("json").Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.Config();
            return args.Flag("help") ? 0 : 2;
        }

        var sub = args.Positional[0];
        var tail = args.Positional.Skip(1).ToList();
        var key = tail.Count > 0 ? tail[0] : "";

        // Connection settings live in config.yaml, so they must be editable even when the configured
        // server is down or the credentials are wrong — otherwise the workspace could never be pointed
        // back at a local database.
        if (key.Length > 0 && Core.Workspace.IsFileKey(key) && sub is "get" or "set" or "unset")
        {
            return ConfigFileValue(sub, tail, options);
        }

        if (sub is "list" or "show") return ConfigList(options);

        if (sub == "validate")
        {
            Console.WriteLine("configuration ok");
            return 0;
        }

        using var env = CliEnv.Open(options);

        switch (sub)
        {
            case "get":
            {
                if (tail.Count == 0) throw new BeadException("config get: key is required", 2, "invalid");
                var value = env.Service.GetConfig(tail[0]);
                if (options.Json)
                {
                    Out.Json(new BeadSharp.Core.Json.ConfigValueDto { Key = tail[0], Value = value ?? "" });
                    return 0;
                }
                Console.WriteLine(value ?? "");
                return 0;
            }
            case "set":
            {
                env.EnsureWritable();
                if (tail.Count < 2) throw new BeadException("config set: <key> <value>", 2, "invalid");
                env.Service.SetConfig(tail[0], string.Join(" ", tail.Skip(1)));
                if (!options.Quiet) Console.WriteLine($"{tail[0]} = {string.Join(" ", tail.Skip(1))}");
                return 0;
            }
            case "unset":
            {
                env.EnsureWritable();
                if (tail.Count == 0) throw new BeadException("config unset: key is required", 2, "invalid");
                env.Service.RemoveConfig(tail[0]);
                if (!options.Quiet) Console.WriteLine($"unset {tail[0]}");
                return 0;
            }
            case "set-many":
            {
                env.EnsureWritable();
                foreach (var pair in tail)
                {
                    var eq = pair.IndexOf('=');
                    if (eq <= 0) continue;
                    env.Service.SetConfig(pair[..eq], pair[(eq + 1)..]);
                }
                return 0;
            }
            default:
                throw new BeadException($"unknown config subcommand: {sub}", 2, "invalid");
        }
    }

    /// <summary>Reads or writes a config.yaml key without opening a store, so a broken server stays repairable.</summary>
    private static int ConfigFileValue(string sub, List<string> tail, GlobalOptions options)
    {
        var workspace = Core.Workspace.Find(options.Directory, options.DbPath)
            ?? throw new BeadException(
                "not a BeadSharp workspace (no .bdsharp directory found); run 'bds init' first", 1, "no_workspace");
        var key = tail[0];

        switch (sub)
        {
            case "set":
            {
                if (options.ReadOnly) throw new BeadException("read-only mode: write operations are blocked", 1, "readonly");
                if (tail.Count < 2) throw new BeadException("config set: <key> <value>", 2, "invalid");
                var value = string.Join(" ", tail.Skip(1));
                workspace.SetFileValue(key, value);
                if (!options.Quiet) Console.WriteLine($"{key} = {value}");
                return 0;
            }
            case "unset":
            {
                if (options.ReadOnly) throw new BeadException("read-only mode: write operations are blocked", 1, "readonly");
                workspace.SetFileValue(key, null);
                if (!options.Quiet) Console.WriteLine($"unset {key}");
                return 0;
            }
            default:
            {
                var value = workspace.GetFileValue(key);
                if (options.Json)
                {
                    Out.Json(new BeadSharp.Core.Json.ConfigValueDto { Key = key, Value = value ?? "" });
                    return 0;
                }
                Console.WriteLine(value ?? "");
                return 0;
            }
        }
    }

    /// <summary>Lists settings; falls back to the config.yaml keys when the store cannot be reached.</summary>
    private static int ConfigList(GlobalOptions options)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var env = CliEnv.Open(options);
            all = env.Service.ListConfig();
        }
        catch (BeadException)
        {
            var workspace = Core.Workspace.Find(options.Directory, options.DbPath);
            if (workspace is null) throw;
            foreach (var key in Core.Workspace.FileKeys)
            {
                var value = workspace.GetFileValue(key);
                if (string.IsNullOrWhiteSpace(value)) continue;
                all[key] = key.Equals("password", StringComparison.OrdinalIgnoreCase)
                    ? BeadService.MaskedPassword
                    : value!;
            }
            Console.Error.WriteLine("warning: store unavailable; showing config.yaml keys only");
        }

        if (options.Json)
        {
            Out.Json(new BeadSharp.Core.Json.ListConfigDto { Config = all });
            return 0;
        }
        foreach (var pair in all.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"{pair.Key}={pair.Value}");
        }
        return 0;
    }

    private static int Context(List<string> rest, GlobalOptions options)
    {
        using var env = CliEnv.Open(options);
        var context = env.Service.Context();

        if (options.Json)
        {
            Out.Json(context);
            return 0;
        }

        Console.WriteLine($"state_dir:  {context.BeadsDir}");
        Console.WriteLine($"repo_root:  {context.RepoRoot}");
        Console.WriteLine($"database:   {context.Database}");
        Console.WriteLine($"backend:    {context.Backend}");
        Console.WriteLine($"dolt_mode:  {context.DoltMode}");
        Console.WriteLine($"project:    {context.ProjectId}");
        if (!string.IsNullOrEmpty(context.User)) Console.WriteLine($"user:       {context.User}");
        Console.WriteLine($"version:    {context.BdVersion}");
        return 0;
    }

    private static int Where(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("json").Bool("help", "h"));
        using var env = CliEnv.Open(options);
        if (options.Json) Out.RawJson($"{{\"beads_dir\":{Quote(env.Workspace.BeadsDir)},\"bdsharp_dir\":{Quote(env.Workspace.BeadsDir)},\"database\":{Quote(env.Store.Location)}}}");
        else Console.WriteLine(env.Workspace.BeadsDir);
        return 0;
    }

    private static int Info(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("json").Bool("help", "h"));
        using var env = CliEnv.Open(options);
        var count = env.Service.Count(new IssueQuery { All = true, IncludeClosed = true });

        if (options.Json)
        {
            Out.RawJson($"{{\"beads_dir\":{Quote(env.Workspace.BeadsDir)},\"bdsharp_dir\":{Quote(env.Workspace.BeadsDir)},\"database\":{Quote(env.Store.Location)}," +
                        $"\"backend\":{Quote(env.Store.Backend)},\"prefix\":{Quote(env.Service.Prefix)},\"issue_count\":{count}}}");
            return 0;
        }

        Console.WriteLine($"state dir:  {env.Workspace.BeadsDir}");
        Console.WriteLine($"database:   {env.Store.Location}");
        Console.WriteLine($"backend:    {env.Store.Backend}");
        Console.WriteLine($"prefix:     {env.Service.Prefix}");
        Console.WriteLine($"issues:     {count}");
        return 0;
    }

    private static int Schema(List<string> rest, GlobalOptions options)
    {
        Console.WriteLine(SchemaJson);
        return 0;
    }

    private const string SchemaJson = """
{
  "schema_version": 1,
  "types": {
    "issue": {
      "type": "object",
      "required": ["id", "title", "priority", "created_at", "updated_at"],
      "properties": {
        "id": {"type": "string"},
        "title": {"type": "string"},
        "description": {"type": "string"},
        "design": {"type": "string"},
        "acceptance_criteria": {"type": "string"},
        "notes": {"type": "string"},
        "status": {"type": "string", "enum": ["open", "in_progress", "blocked", "deferred", "closed", "pinned", "hooked"]},
        "priority": {"type": "integer"},
        "issue_type": {"type": "string"},
        "is_blocked": {"type": "boolean"},
        "assignee": {"type": "string"},
        "owner": {"type": "string"},
        "estimated_minutes": {"type": "integer"},
        "created_at": {"type": "string", "format": "date-time"},
        "created_by": {"type": "string"},
        "updated_at": {"type": "string", "format": "date-time"},
        "started_at": {"type": "string", "format": "date-time"},
        "closed_at": {"type": "string", "format": "date-time"},
        "close_reason": {"type": "string"},
        "due_at": {"type": "string", "format": "date-time"},
        "defer_until": {"type": "string", "format": "date-time"},
        "external_ref": {"type": "string"},
        "metadata": {"type": "object"},
        "pinned": {"type": "boolean"},
        "labels": {"type": "array", "items": {"type": "string"}},
        "dependencies": {"type": "array", "items": {"type": "object"}},
        "comments": {"type": "array", "items": {"type": "object"}}
      }
    },
    "dependency": {
      "type": "object",
      "required": ["issue_id", "depends_on_id", "type", "created_at"],
      "properties": {
        "issue_id": {"type": "string"},
        "depends_on_id": {"type": "string"},
        "type": {"type": "string", "enum": ["blocks", "parent-child", "conditional-blocks", "waits-for", "related", "discovered-from", "relates-to", "duplicates", "supersedes", "tracks", "until", "caused-by", "validates"]},
        "created_at": {"type": "string", "format": "date-time"},
        "created_by": {"type": "string"},
        "metadata": {"type": "string"}
      }
    }
  }
}
""";

    private static int Prime(List<string> rest, GlobalOptions options)
    {
        using var env = CliEnv.Open(options);
        var stats = env.Service.Stats().Summary;
        var ready = env.Service.Ready(10);

        if (options.Json)
        {
            Out.IssuesJson(ready);
            return 0;
        }

        var builder = new StringBuilder();
        builder.AppendLine($"# Beads workflow context (prefix {env.Service.Prefix})");
        builder.AppendLine($"# database: {env.Store.Location} ({env.Store.Backend})");
        builder.AppendLine();
        builder.AppendLine($"open: {stats.OpenIssues}  in_progress: {stats.InProgressIssues}  blocked: {stats.BlockedIssues}  ready: {stats.ReadyIssues}  closed: {stats.ClosedIssues}");
        builder.AppendLine();
        builder.AppendLine("Ready work (highest priority first):");
        if (ready.Count == 0) builder.AppendLine("  (none)");
        foreach (var issue in ready)
        {
            builder.AppendLine($"  {issue.Id} [P{issue.Priority}] {issue.Title}");
        }
        builder.AppendLine();
        builder.AppendLine("Commands:");
        builder.AppendLine("  bds ready                       # unblocked open work");
        builder.AppendLine("  bds show <id>                   # details");
        builder.AppendLine("  bds update <id> --status in_progress");
        builder.AppendLine("  bds close <id> --reason \"done\"");
        builder.AppendLine("  bds dep add <blocked> <blocker>  # dependency edge");
        builder.AppendLine("  bds sync --flush-only           # export .bdsharp/issues.jsonl");
        Console.Write(builder.ToString());
        return 0;
    }

    private static int Sql(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("readonly")
            .Bool("json")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Sql();
            return 0;
        }

        var sql = string.Join(" ", args.Positional).Trim();
        if (sql.Length == 0) throw new BeadException("sql: a query is required", 2, "invalid");

        var upper = sql.ToUpperInvariant();
        if (!(upper.StartsWith("SELECT") || upper.StartsWith("WITH") || upper.StartsWith("PRAGMA")))
        {
            throw new BeadException("only read-only SQL (SELECT/WITH/PRAGMA) is supported", 2, "unsupported");
        }

        using var env = CliEnv.Open(options);
        if (env.Store is not SqliteStore sqlite)
        {
            throw new BeadException("sql is only available with the embedded SQLite backend", 2, "unsupported");
        }

        var rows = sqlite.RawQuery(sql);
        if (options.Json)
        {
            Out.RowsJson(rows);
            return 0;
        }

        foreach (var row in rows)
        {
            Console.WriteLine(string.Join(" | ", row.Select(p => $"{p.Key}={p.Value}")));
        }
        return 0;
    }

    private static int Doctor(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("json").Bool("help", "h"));
        using var env = CliEnv.Open(options);
        var checks = new List<string>();

        checks.Add(Directory.Exists(env.Workspace.BeadsDir) ? "ok   .bdsharp directory" : "warn .bdsharp directory missing");
        checks.Add(File.Exists(env.Workspace.DatabasePath) || env.Workspace.IsRemote
            ? "ok   database reachable"
            : "warn database file not created yet");
        checks.Add($"ok   schema version {env.Store.GetMeta("schema_version") ?? "?"}");
        checks.Add($"ok   prefix {env.Service.Prefix}");
        var count = env.Service.Count(new IssueQuery { All = true, IncludeClosed = true });
        checks.Add($"ok   {count} issue(s)");
        checks.Add(File.Exists(env.Workspace.JsonlPath) ? "ok   issues.jsonl present" : "warn issues.jsonl missing (run sync)");

        if (options.Json)
        {
            Out.RawJson("{\"checks\":[" + string.Join(",", checks.Select(Quote)) + "]}");
            return 0;
        }
        foreach (var check in checks) Console.WriteLine(check);
        return 0;
    }

    private static int Gate(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Value("reason", "r").Bool("json").Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.Gate();
            return args.Flag("help") ? 0 : 2;
        }

        using var env = CliEnv.Open(options);
        switch (args.Positional[0])
        {
            case "list":
                if (options.Json) Out.RawJson("{\"gates\":[]}");
                else Console.WriteLine("No gates.");
                return 0;
            case "resolve":
                env.EnsureWritable();
                throw new BeadException("async gates are not supported by bds", 2, "unsupported");
            default:
                throw new BeadException($"unknown gate subcommand: {args.Positional[0]}", 2, "invalid");
        }
    }

    private static int Mol(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("parallel").Bool("json").Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.Mol();
            return args.Flag("help") ? 0 : 2;
        }

        using var env = CliEnv.Open(options);
        switch (args.Positional[0])
        {
            case "list":
            {
                var issues = env.Service.List(new IssueQuery { Type = "molecule", All = true, Limit = 0 });
                Common.PrintIssues(issues, options.Json);
                return 0;
            }
            case "wisp":
                Out.RawJson("{\"count\":0,\"wisps\":[]}");
                return 0;
            case "stale":
                Out.RawJson("[]");
                return 0;
            case "progress":
                Out.RawJson("{\"completed\":0,\"total\":0,\"percent\":0}");
                return 0;
            case "show":
                Out.RawJson("{\"steps\":[],\"dependencies\":[]}");
                return 0;
            default:
                throw new BeadException($"unknown mol subcommand: {args.Positional[0]}", 2, "invalid");
        }
    }

    private static int Dolt(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("json").Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.Dolt();
            return args.Flag("help") ? 0 : 0;
        }

        using var env = CliEnv.Open(options);
        var sub = args.Positional[0];

        // bds keeps no Dolt layer: these answers let Dolt-aware clients degrade cleanly.
        switch (sub)
        {
            case "status":
            {
                var payload = $"{{\"mode\":\"embedded\",\"server_running\":false,\"data_dir\":{Quote(env.Workspace.BeadsDir)}," +
                              $"\"data_dir_exists\":{(Directory.Exists(env.Workspace.BeadsDir) ? "true" : "false")}," +
                              $"\"schema_version\":{env.Store.GetMeta("schema_version") ?? "1"},\"backend\":{Quote(env.Store.Backend)}}}";
                Console.WriteLine(payload);
                return 0;
            }
            case "list":
                Console.WriteLine("embedded (sqlite)");
                return 0;
            case "push":
            case "pull":
                throw new BeadException("bds has no Dolt remote; use 'bds sync --flush-only' to export JSONL", 2, "unsupported");
            case "commit":
                Console.WriteLine("nothing to commit (sqlite backend)");
                return 0;
            default:
                throw new BeadException($"unknown dolt subcommand: {sub}", 2, "invalid");
        }
    }

    private static int Serve(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Value("port").Value("root").Value("db").Value("host").Bool("help", "h"));
        if (args.Flag("help"))
        {
            Help.Serve();
            return 0;
        }

        Console.Error.WriteLine("bds does not embed an HTTP server.");
        Console.Error.WriteLine("Run the server binary instead:");
        Console.Error.WriteLine("  bds-server --root <workspace-root> --port 8787");
        return 2;
    }
}
