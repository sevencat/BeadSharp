using BeadSharp.Core;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static partial class Commands
{
    private static readonly FlagSet CreateFlags = new FlagSet()
        .Value("title")
        .Value("type", "t")
        .Value("priority", "p")
        .Value("description", "d")
        .Value("design")
        .Value("acceptance")
        .Value("notes")
        .Value("assignee", "a")
        .Value("owner")
        .Value("parent")
        .Value("id")
        .Value("external-ref")
        .Value("spec-id")
        .Value("due")
        .Value("defer")
        .Value("estimate", "e")
        .Value("labels", "l")
        .Value("metadata")
        .Value("deps")
        .Value("body-file")
        .Value("design-file")
        .Value("status", "s")
        .Bool("silent")
        .Bool("dry-run")
        .Bool("ephemeral")
        .Bool("no-inherit-labels")
        .Bool("allow-empty-description")
        .Bool("stdin")
        .Bool("validate")
        .Bool("help", "h");

    private static int Create(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, CreateFlags);
        if (args.Flag("help"))
        {
            Help.Create();
            return 0;
        }
        Common.WarnUnknown(args, options);

        using var env = CliEnv.Open(options);
        env.EnsureWritable();

        var request = new CreateRequest
        {
            Title = args.First ?? args.Get("title"),
            Type = args.Get("type"),
            Priority = args.GetInt("priority"),
            Description = args.Get("description"),
            Design = args.Get("design"),
            Acceptance = args.Get("acceptance"),
            Notes = args.Get("notes"),
            Assignee = args.Get("assignee"),
            Owner = args.Get("owner"),
            Parent = args.Get("parent"),
            Id = args.Get("id"),
            ExternalRef = args.Get("external-ref"),
            SpecId = args.Get("spec-id"),
            Due = args.Get("due"),
            DeferUntil = args.Get("defer"),
            Estimate = args.GetInt("estimate"),
            Metadata = args.Get("metadata"),
            Status = args.Get("status"),
            Labels = Common.Csv(args.GetAll("labels")).ToList(),
            Deps = args.GetAll("deps"),
            NoInheritLabels = args.Flag("no-inherit-labels"),
            Ephemeral = args.Flag("ephemeral"),
            DryRun = args.Flag("dry-run")
        };

        var bodyFile = args.Flag("stdin") ? "-" : args.Get("body-file");
        if (bodyFile is not null)
        {
            request.Description = ReadTextFile(bodyFile, "--body-file");
        }

        var designFile = args.Get("design-file");
        if (designFile is not null)
        {
            request.Design = ReadTextFile(designFile, "--design-file");
        }

        var issue = env.Service.Create(request);

        if (args.Flag("silent"))
        {
            Console.WriteLine(issue.Id);
            return 0;
        }

        if (options.Json)
        {
            Out.Json(issue);
            return 0;
        }

        if (args.Flag("dry-run"))
        {
            Console.WriteLine("Dry run: no issue created.");
            Out.IssueDetail(issue);
            return 0;
        }

        Console.WriteLine($"Created {issue.Id}: {issue.Title}");
        return 0;
    }

    private static int QuickCapture(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, CreateFlags);
        if (args.Flag("help"))
        {
            Help.Create();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();

        var issue = env.Service.Create(new CreateRequest
        {
            Title = args.First ?? args.Get("title"),
            Type = args.Get("type"),
            Priority = args.GetInt("priority"),
            Parent = args.Get("parent"),
            Labels = Common.Csv(args.GetAll("labels")).ToList(),
            Description = args.Get("description")
        });

        if (options.Json) Out.Json(issue);
        else Console.WriteLine(issue.Id);
        return 0;
    }

    private static readonly FlagSet UpdateFlags = new FlagSet()
        .Value("title")
        .Value("status", "s")
        .Value("priority", "p")
        .Value("type", "t")
        .Value("assignee", "a")
        .Value("description", "d")
        .Value("design")
        .Value("acceptance")
        .Value("notes")
        .Value("append-notes")
        .Value("add-label")
        .Value("remove-label")
        .Value("due")
        .Value("defer", "defer-until")
        .Value("estimate", "e")
        .Value("parent")
        .Value("external-ref")
        .Value("spec-id")
        .Value("owner")
        .Value("metadata")
        .Value("reason", "r")
        .Bool("claim")
        .Bool("unclaim")
        .Bool("pinned")
        .Bool("no-pinned")
        .Bool("help", "h");

    private static int Update(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, UpdateFlags);
        if (args.Flag("help"))
        {
            Help.Update();
            return 0;
        }
        Common.WarnUnknown(args, options);

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "update");

        var request = new UpdateRequest
        {
            Title = args.Get("title"),
            Status = args.Get("status"),
            Priority = args.GetInt("priority"),
            Type = args.Get("type"),
            Assignee = args.Get("assignee"),
            Description = args.Get("description"),
            Design = args.Get("design"),
            Acceptance = args.Get("acceptance"),
            Notes = args.Get("notes"),
            AppendNotes = args.Get("append-notes"),
            Due = args.Get("due"),
            DeferUntil = args.Get("defer"),
            Estimate = args.GetInt("estimate"),
            Parent = args.Get("parent"),
            ExternalRef = args.Get("external-ref"),
            SpecId = args.Get("spec-id"),
            Owner = args.Get("owner"),
            Metadata = args.Get("metadata"),
            CloseReason = args.Get("reason"),
            Claim = args.Flag("claim"),
            Unclaim = args.Flag("unclaim"),
            SetPinned = args.Flag("pinned") ? true : args.Flag("no-pinned") ? false : null,
            AddLabels = Common.Csv(args.GetAll("add-label")).ToList(),
            RemoveLabels = Common.Csv(args.GetAll("remove-label")).ToList()
        };

        var updated = env.Service.Update(ids, request);

        if (options.Json)
        {
            Out.IssuesJson(updated);
            return 0;
        }

        foreach (var issue in updated) Out.IssueLine(issue);
        return 0;
    }

    private static int Close(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("reason", "r")
            .Bool("force", "f")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Close();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "close");
        var closed = env.Service.Close(ids, args.Get("reason"));

        if (options.Json)
        {
            Out.IssuesJson(closed);
            return 0;
        }
        foreach (var issue in closed) Console.WriteLine($"Closed {issue.Id}");
        return 0;
    }

    private static int Reopen(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Value("reason", "r").Bool("help", "h"));
        if (args.Flag("help"))
        {
            Help.Reopen();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "reopen");
        var reopened = env.Service.Reopen(ids, args.Get("reason"));

        if (options.Json)
        {
            Out.IssuesJson(reopened);
            return 0;
        }
        foreach (var issue in reopened) Console.WriteLine($"Reopened {issue.Id}");
        return 0;
    }

    private static int Delete(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("force", "f").Bool("help", "h"));
        if (args.Flag("help"))
        {
            Help.Delete();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "delete");
        env.Service.Delete(ids);

        if (options.Json)
        {
            Out.Json(new Dictionary<string, string> { ["deleted"] = string.Join(",", ids) });
            return 0;
        }
        foreach (var id in ids) Console.WriteLine($"Deleted {id}");
        return 0;
    }

    private static int Defer(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("until", "u")
            .Value("reason", "r")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Defer();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "defer");
        var results = ids.Select(id => env.Service.Defer(id, args.Get("until"), args.Get("reason"))).ToList();

        if (options.Json)
        {
            Out.IssuesJson(results);
            return 0;
        }
        foreach (var issue in results) Console.WriteLine($"Deferred {issue.Id} until {issue.DeferUntil}");
        return 0;
    }

    private static int Undefer(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        if (args.Flag("help"))
        {
            Help.Undefer();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "undefer");
        var results = ids.Select(env.Service.Undefer).ToList();

        if (options.Json)
        {
            Out.IssuesJson(results);
            return 0;
        }
        foreach (var issue in results) Console.WriteLine($"Undeferred {issue.Id}");
        return 0;
    }

    private static int Claim(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "claim");
        var results = ids.Select(env.Service.Claim).ToList();
        if (options.Json) Out.IssuesJson(results);
        else foreach (var issue in results) Console.WriteLine($"Claimed {issue.Id} as {issue.Assignee}");
        return 0;
    }

    private static int Unclaim(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "unclaim");
        var results = env.Service.Update(ids, new UpdateRequest { Unclaim = true });
        if (options.Json) Out.IssuesJson(results);
        else foreach (var issue in results) Console.WriteLine($"Unclaimed {issue.Id}");
        return 0;
    }

    // ------------------------------------------------------------------
    // comments / notes / labels
    // ------------------------------------------------------------------

    private static int Comment(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("stdin")
            .Value("file", "f")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Comment();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "comment");
        var text = ReadCommentText(args, 1);
        if (string.IsNullOrWhiteSpace(text)) throw new BeadException("comment text is required", 2, "invalid");

        var comment = env.Service.AddComment(ids[0], text);
        if (options.Json) Out.Json(comment);
        else Console.WriteLine($"Comment added to {ids[0]}");
        return 0;
    }

    private static int Comments(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("stdin")
            .Value("file", "f")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Comments();
            return 0;
        }

        using var env = CliEnv.Open(options);

        if (args.Positional.Count > 0 && args.Positional[0] == "add")
        {
            env.EnsureWritable();
            if (args.Positional.Count < 2) throw new BeadException("comments add: issue id is required", 2, "invalid");
            var id = args.Positional[1];
            var text = ReadCommentText(args, 2);
            if (string.IsNullOrWhiteSpace(text)) throw new BeadException("comment text is required", 2, "invalid");
            var comment = env.Service.AddComment(id, text);
            if (options.Json) Out.Json(comment);
            else Console.WriteLine($"Comment added to {id}");
            return 0;
        }

        if (args.Positional.Count == 0) throw new BeadException("comments: issue id is required", 2, "invalid");
        var comments = env.Service.Comments(args.Positional[0]);
        if (options.Json)
        {
            Out.ArrayJson(comments);
            return 0;
        }
        if (comments.Count == 0) Console.WriteLine("No comments.");
        foreach (var comment in comments)
        {
            Console.WriteLine($"[{comment.CreatedAt}] {comment.Author}:");
            Console.WriteLine("  " + comment.Text.Replace("\n", "\n  "));
        }
        return 0;
    }

    private static int Note(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("stdin")
            .Value("file", "f")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Note();
            return 0;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        var ids = Common.RequireIds(args, "note");
        var text = ReadCommentText(args, 1);
        if (string.IsNullOrWhiteSpace(text)) throw new BeadException("note text is required", 2, "invalid");

        var updated = env.Service.Update([ids[0]], new UpdateRequest { AppendNotes = text });
        if (options.Json) Out.Json(updated[0]);
        else Console.WriteLine($"Note appended to {ids[0]}");
        return 0;
    }

    private static string ReadCommentText(Args args, int startIndex)
    {
        if (args.Flag("stdin")) return Console.In.ReadToEnd().Trim();
        var file = args.Get("file");
        if (file is not null) return File.ReadAllText(file).Trim();
        return string.Join(" ", args.Positional.Skip(startIndex)).Trim();
    }

    private static int Label(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        if (args.Positional.Count == 0 || args.Flag("help"))
        {
            Help.Label();
            return 0;
        }

        var sub = args.Positional[0];
        var tail = args.Positional.Skip(1).ToList();

        using var env = CliEnv.Open(options);

        switch (sub)
        {
            case "list":
            {
                if (tail.Count == 0) throw new BeadException("label list: issue id is required", 2, "invalid");
                var labels = env.Service.Labels(tail[0]);
                if (options.Json) Out.ArrayJson(labels);
                else if (labels.Count == 0) Console.WriteLine("No labels.");
                else foreach (var label in labels) Console.WriteLine(label);
                return 0;
            }
            case "list-all":
            {
                var labels = env.Service.AllLabels();
                if (options.Json) Out.ArrayJson(labels);
                else foreach (var label in labels) Console.WriteLine(label);
                return 0;
            }
            case "add":
            {
                env.EnsureWritable();
                if (tail.Count < 2) throw new BeadException("label add: <issue-ids> <label...>", 2, "invalid");
                var ids = tail[0].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                env.Service.AddLabels(ids, tail.Skip(1));
                if (!options.Quiet) Console.WriteLine("Labels added.");
                return 0;
            }
            case "remove":
            {
                env.EnsureWritable();
                if (tail.Count < 2) throw new BeadException("label remove: <issue-ids> <label...>", 2, "invalid");
                var ids = tail[0].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                env.Service.RemoveLabels(ids, tail.Skip(1));
                if (!options.Quiet) Console.WriteLine("Labels removed.");
                return 0;
            }
            case "propagate":
            {
                env.EnsureWritable();
                if (tail.Count < 2) throw new BeadException("label propagate: <parent-id> <label>", 2, "invalid");
                var count = env.Service.PropagateLabel(tail[0], tail[1]);
                if (!options.Quiet) Console.WriteLine($"Label propagated to {count} child issue(s).");
                return 0;
            }
            default:
                throw new BeadException($"unknown label subcommand: {sub}", 2, "invalid");
        }
    }

    private static int Tag(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count < 2)
        {
            Help.Label();
            return args.Flag("help") ? 0 : 2;
        }

        using var env = CliEnv.Open(options);
        env.EnsureWritable();
        env.Service.AddLabels([args.Positional[0]], [args.Positional[1]]);
        if (!options.Quiet) Console.WriteLine($"Tagged {args.Positional[0]} with {args.Positional[1]}");
        return 0;
    }

    private static string ReadTextFile(string path, string flagName)
    {
        if (path == "-") return Console.In.ReadToEnd();
        if (!File.Exists(path)) throw new BeadException($"{flagName}: file not found: {path}", 2, "invalid");
        return File.ReadAllText(path);
    }
}
