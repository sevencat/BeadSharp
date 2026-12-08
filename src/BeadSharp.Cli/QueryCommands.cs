using BeadSharp.Core;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static partial class Commands
{
    private static readonly FlagSet ListFlags = new FlagSet()
        .Bool("all")
        .Value("assignee", "a")
        .Bool("no-assignee")
        .Value("status", "s")
        .Value("type", "t")
        .Value("exclude-type")
        .Value("label", "l")
        .Value("label-any")
        .Value("exclude-label")
        .Bool("no-labels")
        .Value("priority", "p")
        .Value("priority-min")
        .Value("priority-max")
        .Value("parent")
        .Bool("no-parent")
        .Value("id")
        .Value("title")
        .Value("title-contains")
        .Value("desc-contains")
        .Value("notes-contains")
        .Bool("empty-description")
        .Value("external-ref")
        .Value("has-metadata-key")
        .Value("created-after")
        .Value("created-before")
        .Value("updated-after")
        .Value("updated-before")
        .Value("closed-after")
        .Value("closed-before")
        .Bool("deferred")
        .Bool("overdue")
        .Bool("pinned")
        .Bool("no-pinned")
        .Bool("ready")
        .Bool("include-ephemeral")
        .Bool("include-templates")
        .Bool("include-gates")
        .Bool("include-infra")
        .Bool("flat")
        .Bool("tree")
        .Bool("pretty")
        .Bool("long")
        .Bool("brief")
        .Bool("skip-labels")
        .Value("sort")
        .Bool("reverse", "r")
        .Value("limit", "n")
        .Value("offset")
        .Value("format")
        .Bool("watch", "w")
        .Bool("help", "h");

    private static IssueQuery BuildQuery(Args args, int defaultLimit)
    {
        var query = new IssueQuery
        {
            All = args.Flag("all"),
            Assignee = args.Get("assignee"),
            NoAssignee = args.Flag("no-assignee") ? true : null,
            Type = args.Get("type"),
            ExcludeTypes = ToList(args.GetAll("exclude-type")),
            Labels = ToList(args.GetAll("label")),
            LabelAny = ToList(args.GetAll("label-any")),
            ExcludeLabels = ToList(args.GetAll("exclude-label")),
            NoLabels = args.Flag("no-labels") ? true : null,
            Priority = args.GetInt("priority"),
            PriorityMin = args.GetInt("priority-min"),
            PriorityMax = args.GetInt("priority-max"),
            Parent = args.Get("parent"),
            NoParent = args.Flag("no-parent") ? true : null,
            TitleContains = args.Get("title") ?? args.Get("title-contains"),
            DescriptionContains = args.Get("desc-contains"),
            NotesContains = args.Get("notes-contains"),
            EmptyDescription = args.Flag("empty-description") ? true : null,
            ExternalRef = args.Get("external-ref"),
            MetadataKey = args.Get("has-metadata-key"),
            CreatedAfter = args.Get("created-after"),
            CreatedBefore = args.Get("created-before"),
            UpdatedAfter = args.Get("updated-after"),
            UpdatedBefore = args.Get("updated-before"),
            ClosedAfter = args.Get("closed-after"),
            ClosedBefore = args.Get("closed-before"),
            Deferred = args.Flag("deferred") ? true : null,
            Overdue = args.Flag("overdue") ? true : null,
            Pinned = args.Flag("pinned") ? true : null,
            NoPinned = args.Flag("no-pinned") ? true : null,
            Ready = args.Flag("ready") ? true : null,
            IncludeEphemeral = args.Flag("include-ephemeral"),
            IncludeTemplates = args.Flag("include-templates"),
            Sort = args.Get("sort"),
            Reverse = args.Flag("reverse"),
            Limit = args.GetInt("limit") ?? defaultLimit,
            Offset = args.GetInt("offset") ?? 0,
            IncludeComments = false
        };

        var statuses = ToList(args.GetAll("status"));
        if (statuses is { Count: > 0 }) query.Statuses = statuses;

        var ids = ToList(args.GetAll("id"));
        if (ids is { Count: > 0 }) query.Ids = ids;

        return query;
    }

    private static List<string>? ToList(List<string> raw)
    {
        var values = Common.Csv(raw).ToList();
        return values.Count == 0 ? null : values;
    }

    private static int List(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, ListFlags);
        if (args.Flag("help"))
        {
            Help.List();
            return 0;
        }
        Common.WarnUnknown(args, options);

        using var env = CliEnv.Open(options);
        var query = BuildQuery(args, 50);
        var issues = env.Service.List(query);

        if (args.Flag("long")) Common.PrintIssuesDetailed(issues, options.Json);
        else Common.PrintIssues(issues, options.Json);
        return 0;
    }

    private static int Show(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("long")
            .Bool("include-comments")
            .Value("id")
            .Bool("current")
            .Bool("watch", "w")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Show();
            return 0;
        }

        using var env = CliEnv.Open(options);

        var ids = Common.RequireIds(args, "show");
        ids.AddRange(Common.Csv(args.GetAll("id")).Where(id => !ids.Contains(id)));

        var issues = new List<Issue>();
        foreach (var id in ids)
        {
            var issue = env.Service.RequireIssue(id);
            if (args.Flag("include-comments") || args.Flag("long"))
            {
                issue.Comments = env.Service.Comments(id);
            }
            issues.Add(issue);
        }

        if (options.Json)
        {
            Out.ArrayJson(issues);
            return 0;
        }

        var first = true;
        foreach (var issue in issues)
        {
            if (!first) Console.WriteLine();
            Out.IssueDetail(issue);
            first = false;
        }
        return 0;
    }

    private static int Ready(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("assignee", "a")
            .Value("label", "l")
            .Value("limit", "n")
            .Value("priority", "p")
            .Value("sort", "s")
            .Value("type", "t")
            .Bool("unassigned", "u")
            .Bool("json")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Ready();
            return 0;
        }

        using var env = CliEnv.Open(options);
        var limit = args.GetInt("limit") ?? 100;
        var query = new IssueQuery
        {
            Ready = true,
            Limit = limit,
            Sort = args.Get("sort") switch { "oldest" => "created", "hybrid" => null, _ => "priority" },
            Assignee = args.Get("assignee"),
            NoAssignee = args.Flag("unassigned") ? true : null,
            Labels = ToList(args.GetAll("label")),
            Priority = args.GetInt("priority"),
            Type = args.Get("type")
        };

        var issues = env.Service.List(query);
        Common.PrintIssues(issues, options.Json);
        return 0;
    }

    private static int Blocked(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("label", "l")
            .Value("limit", "n")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Blocked();
            return 0;
        }

        using var env = CliEnv.Open(options);
        var issues = env.Service.List(new IssueQuery
        {
            Blocked = true,
            Limit = args.GetInt("limit") ?? 0,
            Labels = ToList(args.GetAll("label"))
        });

        Common.PrintIssues(issues, options.Json);
        return 0;
    }

    private static int Search(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Value("query")
            .Value("status", "s")
            .Value("type", "t")
            .Value("label", "l")
            .Value("assignee", "a")
            .Value("priority", "p")
            .Value("priority-min")
            .Value("priority-max")
            .Value("limit", "n")
            .Value("sort")
            .Bool("reverse", "r")
            .Bool("no-assignee")
            .Bool("no-labels")
            .Value("desc-contains")
            .Value("created-after")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Search();
            return 0;
        }

        using var env = CliEnv.Open(options);

        var text = args.First ?? args.Get("query") ?? "";
        var query = new IssueQuery
        {
            Type = args.Get("type"),
            Assignee = args.Get("assignee"),
            NoAssignee = args.Flag("no-assignee") ? true : null,
            NoLabels = args.Flag("no-labels") ? true : null,
            Labels = ToList(args.GetAll("label")),
            Priority = args.GetInt("priority"),
            PriorityMin = args.GetInt("priority-min"),
            PriorityMax = args.GetInt("priority-max"),
            DescriptionContains = args.Get("desc-contains"),
            CreatedAfter = args.Get("created-after"),
            Sort = args.Get("sort"),
            Reverse = args.Flag("reverse"),
            All = true
        };

        var statuses = ToList(args.GetAll("status"));
        if (statuses is { Count: > 0 } && !statuses.Contains("all", StringComparer.OrdinalIgnoreCase))
        {
            query.Statuses = statuses;
            query.All = false;
        }

        var issues = env.Service.Search(text, query, args.GetInt("limit") ?? 50);
        if (options.Json) Out.ArrayJson(issues);
        else Common.PrintIssues(issues, false);
        return 0;
    }

    private static int Children(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("pretty").Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.Children();
            return args.Flag("help") ? 0 : 2;
        }

        using var env = CliEnv.Open(options);
        var issues = env.Service.Children(args.Positional[0]);
        Common.PrintIssues(issues, options.Json);
        return 0;
    }

    private static readonly FlagSet CountFlags = new FlagSet()
        .Value("status", "s")
        .Value("type", "t")
        .Value("label", "l")
        .Value("assignee", "a")
        .Value("priority", "p")
        .Bool("by-status")
        .Bool("by-priority")
        .Bool("by-type")
        .Bool("by-assignee")
        .Bool("by-label")
        .Bool("include-infra")
        .Bool("help", "h");

    private static int Count(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, CountFlags);
        if (args.Flag("help"))
        {
            Help.Count();
            return 0;
        }

        using var env = CliEnv.Open(options);
        var query = new IssueQuery
        {
            Statuses = ToList(args.GetAll("status")),
            Type = args.Get("type"),
            Labels = ToList(args.GetAll("label")),
            Assignee = args.Get("assignee"),
            Priority = args.GetInt("priority"),
            All = true,
            IncludeClosed = true
        };

        var groupBy = args.Flag("by-status") ? "status"
            : args.Flag("by-priority") ? "priority"
            : args.Flag("by-type") ? "type"
            : args.Flag("by-assignee") ? "assignee"
            : args.Flag("by-label") ? "label"
            : null;

        if (groupBy is null)
        {
            var count = env.Service.Count(query);
            if (options.Json) Out.Json(new CountResult { Count = count });
            else Console.WriteLine(count);
            return 0;
        }

        var result = env.Service.CountGrouped(query, groupBy);
        if (options.Json)
        {
            Out.Json(result);
            return 0;
        }
        foreach (var bucket in result.Groups ?? []) Console.WriteLine($"{bucket.Key}: {bucket.Count}");
        return 0;
    }

    private static int Status(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet()
            .Bool("no-activity")
            .Bool("no-blocked")
            .Bool("assigned")
            .Bool("help", "h"));

        if (args.Flag("help"))
        {
            Help.Status();
            return 0;
        }

        using var env = CliEnv.Open(options);
        var stats = env.Service.Stats();

        if (options.Json)
        {
            Out.Json(stats);
            return 0;
        }

        var s = stats.Summary;
        Console.WriteLine($"Beads status  (prefix {env.Service.Prefix})");
        Console.WriteLine($"  total:        {s.TotalIssues}");
        Console.WriteLine($"  open:         {s.OpenIssues}");
        Console.WriteLine($"  in progress:  {s.InProgressIssues}");
        Console.WriteLine($"  blocked:      {s.BlockedIssues}");
        Console.WriteLine($"  deferred:     {s.DeferredIssues}");
        Console.WriteLine($"  closed:       {s.ClosedIssues}");
        Console.WriteLine($"  ready:        {s.ReadyIssues}");
        Console.WriteLine($"  avg lead:     {s.AverageLeadTimeHours:0.##}h");
        if (s.EpicsEligibleForClosure > 0) Console.WriteLine($"  epics ready to close: {s.EpicsEligibleForClosure}");
        return 0;
    }

    private static int Types(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        using var env = CliEnv.Open(options);
        var custom = env.Service.CustomTypes();
        var dto = new TypesDto
        {
            Core = IssueTypes.Core.Select(ToTypeDef).ToList(),
            Custom = custom.Select(ToTypeDef).ToList(),
            System = new List<TypeDefDto>(),
            All = IssueTypes.Core.Concat(custom).Distinct(StringComparer.OrdinalIgnoreCase).Select(ToTypeDef).ToList()
        };
        if (options.Json) Out.Json(dto);
        else foreach (var type in dto.All) Console.WriteLine(type.Name);
        return 0;
    }

    private static TypeDefDto ToTypeDef(string name) =>
        new() { Name = name, Description = IssueTypes.DescriptionOf(name) };

    private static StatusDefDto ToStatusDef(string name) =>
        new()
        {
            Name = name,
            Category = Core.Model.Statuses.CategoryOf(name),
            Description = Core.Model.Statuses.DescriptionOf(name),
            Icon = Core.Model.Statuses.IconOf(name)
        };

    private static int StatusesCommand(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Bool("help", "h"));
        using var env = CliEnv.Open(options);
        var custom = env.Service.CustomStatuses();
        var dto = new StatusesDto
        {
            BuiltIn = Core.Model.Statuses.BuiltIn.Select(ToStatusDef).ToList(),
            Custom = custom.Select(ToStatusDef).ToList(),
            All = Core.Model.Statuses.BuiltIn.Concat(custom)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(ToStatusDef)
                .ToList()
        };
        if (options.Json) Out.Json(dto);
        else foreach (var status in dto.All) Console.WriteLine(status.Name);
        return 0;
    }

    private static int History(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Value("limit", "n").Bool("json").Bool("help", "h"));
        if (args.Flag("help") || args.Positional.Count == 0)
        {
            Help.History();
            return args.Flag("help") ? 0 : 2;
        }

        using var env = CliEnv.Open(options);
        var entries = env.Service.History(args.Positional[0], args.GetInt("limit") ?? 50);

        if (options.Json)
        {
            Out.ArrayJson(entries);
            return 0;
        }

        if (entries.Count == 0) Console.WriteLine("No history recorded.");
        foreach (var entry in entries)
        {
            Console.WriteLine($"{entry.CommitDate}  {entry.Committer}  {entry.CommitHash}");
        }
        return 0;
    }

    private static int Stale(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, new FlagSet().Value("days", "d").Bool("help", "h"));
        if (args.Flag("help"))
        {
            Help.Stale();
            return 0;
        }
        using var env = CliEnv.Open(options);
        var issues = env.Service.Stale(args.GetInt("days") ?? 30);
        Common.PrintIssues(issues, options.Json);
        return 0;
    }

    private static int Orphans(List<string> rest, GlobalOptions options)
    {
        using var env = CliEnv.Open(options);
        Common.PrintIssues(env.Service.Orphans(), options.Json);
        return 0;
    }

    private static int Lint(List<string> rest, GlobalOptions options)
    {
        using var env = CliEnv.Open(options);
        Common.PrintIssues(env.Service.Lint(), options.Json);
        return 0;
    }
}
