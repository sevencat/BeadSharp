using System.Text;
using BeadSharp.Core;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Storage;
using BeadSharp.Core.Storage.Sqlite;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // console may be redirected
        }

        try
        {
            return Cli.Run(args);
        }
        catch (BeadException ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return ex.ExitCode;
        }
        catch (SqliteException ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 1;
        }
    }
}

internal static class Cli
{
    public static int Run(string[] argv)
    {
        var tokens = new List<string>(argv);
        var options = GlobalOptions.Extract(tokens);

        if (options.ShowVersion)
        {
            PrintVersion(options.Json);
            return 0;
        }

        if (tokens.Count == 0)
        {
            Help.PrintMain();
            return options.Help ? 0 : 2;
        }

        var command = tokens[0];
        if (command is "-h" or "--help")
        {
            Help.PrintMain();
            return 0;
        }

        if (command is "version")
        {
            PrintVersion(options.Json);
            return 0;
        }

        var rest = tokens.Skip(1).ToList();
        return Commands.Dispatch(command, rest, options);
    }

    public static void PrintVersion(bool json)
    {
        if (json)
        {
            Out.Json(new VersionDto { Version = BeadVersion.SemVer, BdCompat = BeadVersion.BdCompat });
            return;
        }
        Console.WriteLine($"bds {BeadVersion.SemVer} (bd {BeadVersion.BdCompat} compatible, sqlite backend)");
    }
}

internal static class Common
{
    public static IEnumerable<string> Csv(IEnumerable<string> values) =>
        values.SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(v => v.Length > 0);

    public static List<string> RequireIds(Args args, string command)
    {
        var ids = args.Positional.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
        if (ids.Count == 0) throw new BeadException($"{command}: at least one issue id is required", 2, "invalid");
        return ids;
    }

    public static void WarnUnknown(Args args, GlobalOptions options)
    {
        if (!options.Verbose) return;
        foreach (var unknown in args.Unknown) Console.Error.WriteLine($"warning: ignoring unknown flag {unknown}");
    }

    public static void PrintIssues(IEnumerable<Issue> issues, bool json)
    {
        var list = issues.ToList();
        if (json)
        {
            Out.IssuesJson(list);
            return;
        }
        if (list.Count == 0)
        {
            Console.WriteLine("No issues found.");
            return;
        }
        foreach (var issue in list) Out.IssueLine(issue);
    }

    public static void PrintIssuesDetailed(IEnumerable<Issue> issues, bool json)
    {
        var list = issues.ToList();
        if (json)
        {
            Out.ArrayJson(list);
            return;
        }
        if (list.Count == 0)
        {
            Console.WriteLine("No issues found.");
            return;
        }
        var first = true;
        foreach (var issue in list)
        {
            if (!first) Console.WriteLine();
            Out.IssueDetail(issue);
            first = false;
        }
    }
}

internal static partial class Commands
{
    private static readonly HashSet<string> WriteCommands = new(StringComparer.Ordinal)
    {
        "create", "new", "q", "update", "close", "reopen", "delete", "defer", "undefer",
        "claim", "unclaim", "comment", "note", "tag", "import", "sync"
    };

    public static int Dispatch(string command, List<string> rest, GlobalOptions options)
    {
        if (options.ReadOnly && WriteCommands.Contains(command))
        {
            throw new BeadException("read-only mode: write operations are blocked", 1, "readonly");
        }

        return command switch
        {
            "init" => Init(rest, options),
            "create" or "new" => Create(rest, options),
            "q" => QuickCapture(rest, options),
            "update" => Update(rest, options),
            "close" => Close(rest, options),
            "reopen" => Reopen(rest, options),
            "delete" => Delete(rest, options),
            "defer" => Defer(rest, options),
            "undefer" => Undefer(rest, options),
            "claim" => Claim(rest, options),
            "unclaim" => Unclaim(rest, options),
            "list" => List(rest, options),
            "show" => Show(rest, options),
            "ready" => Ready(rest, options),
            "blocked" => Blocked(rest, options),
            "search" => Search(rest, options),
            "children" => Children(rest, options),
            "count" => Count(rest, options),
            "status" or "stats" => Status(rest, options),
            "types" => Types(rest, options),
            "statuses" => StatusesCommand(rest, options),
            "history" => History(rest, options),
            "comment" => Comment(rest, options),
            "comments" => Comments(rest, options),
            "note" => Note(rest, options),
            "label" => Label(rest, options),
            "tag" => Tag(rest, options),
            "dep" => Dep(rest, options),
            "graph" => Graph(rest, options),
            "export" => Export(rest, options),
            "import" => Import(rest, options),
            "sync" => Sync(rest, options),
            "events" => Events(rest, options),
            "config" => Config(rest, options),
            "context" => Context(rest, options),
            "where" => Where(rest, options),
            "info" => Info(rest, options),
            "schema" => Schema(rest, options),
            "prime" => Prime(rest, options),
            "onboard" => Onboard(rest, options),
            "setup" => Setup(rest, options),
            "codebuddy" or "rule" => CodeBuddy(rest, options),
            "sql" => Sql(rest, options),
            "doctor" => Doctor(rest, options),
            "stale" => Stale(rest, options),
            "orphans" => Orphans(rest, options),
            "lint" => Lint(rest, options),
            "gate" => Gate(rest, options),
            "mol" => Mol(rest, options),
            "serve" => Serve(rest, options),
            "dolt" => Dolt(rest, options),
            "help" => HelpCommand(rest, options) ,
            _ => Unknown(command)
        };
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Error: unknown command \"{command}\" for \"bds\"");
        Console.Error.WriteLine("Run 'bds --help' for usage.");
        return 2;
    }

    private static int HelpCommand(List<string> rest, GlobalOptions options)
    {
        Help.PrintMain();
        return 0;
    }

    // ------------------------------------------------------------------
    // init
    // ------------------------------------------------------------------

    private static readonly FlagSet InitFlags = new FlagSet()
        .Value("prefix", "p")
        .Value("server")
        .Value("project")
        .Value("user", "u")
        .Value("password")
        .Value("agents-file")
        .Value("agents-profile")
        .Value("agents-template")
        .Bool("skip-agents")
        .Bool("force", "f")
        .Bool("help", "h");

    private static int Init(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, InitFlags);
        if (args.Flag("help"))
        {
            Help.Init();
            return 0;
        }

        var root = Path.GetFullPath(options.Directory ?? Directory.GetCurrentDirectory());
        var beadsDir = Path.Combine(root, Workspace.DirectoryName);
        var existed = Directory.Exists(beadsDir) && File.Exists(Path.Combine(beadsDir, Workspace.DatabaseFileName));

        // Refuse to overwrite metadata/config of a foreign (bd/Dolt) workspace before writing anything.
        if (Directory.Exists(beadsDir))
        {
            var existingDatabase = File.Exists(Path.Combine(beadsDir, "metadata.json"))
                ? Workspace.FromBeadsDir(beadsDir).DatabasePath
                : Path.Combine(beadsDir, Workspace.DatabaseFileName);
            SqliteStore.Probe(existingDatabase);
        }

        var prefix = args.Get("prefix");
        var server = args.Get("server") ?? options.Server;
        var project = args.Get("project") ?? options.Project;
        var user = args.Get("user") ?? options.User;
        var password = args.Get("password") ?? options.Password;

        var workspace = Workspace.Create(root, prefix, server);
        workspace.UserName = string.IsNullOrWhiteSpace(user) ? workspace.UserName : user!.Trim();
        if (password is not null) workspace.Password = password;
        if (!string.IsNullOrWhiteSpace(project)) workspace.ProjectName = BeadsIds.SanitizeProject(project);
        if (!string.IsNullOrWhiteSpace(workspace.ServerUrl))
        {
            var (url, urlUser, urlPassword) = Core.Storage.Remote.RemoteStore.SplitCredentials(workspace.ServerUrl!);
            workspace.ServerUrl = url;
            if (string.IsNullOrWhiteSpace(workspace.UserName) && urlUser is not null) workspace.UserName = urlUser;
            if (string.IsNullOrEmpty(workspace.Password) && urlPassword is not null) workspace.Password = urlPassword;
        }
        workspace.SaveConnectionSettings();

        var remote = workspace.IsRemote;
        string prefixValue;

        if (remote)
        {
            // Verify the account and make sure the server knows the project (it creates it on demand).
            using var remoteStore = StoreFactory.Open(workspace);
            try
            {
                remoteStore.EnsureSchema();
            }
            catch (BeadException ex)
            {
                throw new BeadException(
                    $"{ex.Message}\n  server:  {workspace.ServerUrl}\n  user:    {workspace.UserName ?? "(none)"}\n" +
                    $"  project: {workspace.ProjectName}\n" +
                    "Credentials were written to .bdsharp/config.yaml; fix them with 'bds config set user|password'.",
                    ex.ExitCode, ex.Code);
            }
            prefixValue = workspace.ProjectName;
        }
        else
        {
            using var store = new SqliteStore(workspace.DatabasePath);
            store.EnsureSchema();
            prefixValue = BeadsIds.SanitizePrefix(prefix ?? workspace.Prefix);
            store.SetMeta("prefix", prefixValue);
        }

        string? agentsResult = null;
        string? agentsPath = null;
        if (!args.Flag("skip-agents"))
        {
            if (args.Get("agents-file") is { } requested)
            {
                workspace.AgentsFile = Core.Agents.AgentInstructions.NormalizeRelativePath(requested);
                workspace.SaveConnectionSettings();
            }

            var profile = args.Get("agents-profile") ?? "minimal";
            var body = profile.Equals("full", StringComparison.OrdinalIgnoreCase)
                ? Core.Agents.AgentInstructions.Full()
                : Core.Agents.AgentInstructions.Snippet();

            if (args.Get("agents-template") is { } template)
            {
                if (!File.Exists(template)) throw new BeadException($"agents template not found: {template}", 2, "invalid");
                body = File.ReadAllText(template);
            }

            agentsPath = workspace.AgentsFilePath;
            agentsResult = Core.Agents.AgentInstructions.Apply(agentsPath, body).ToString().ToLowerInvariant();
        }

        if (options.Json)
        {
            var payload = new Dictionary<string, string>
            {
                ["beads_dir"] = workspace.BeadsDir,
                ["database"] = remote ? workspace.ServerUrl! : workspace.DatabasePath,
                ["prefix"] = prefixValue
            };
            if (remote)
            {
                payload["backend"] = "server";
                payload["project"] = workspace.ProjectName;
                if (!string.IsNullOrWhiteSpace(workspace.UserName)) payload["user"] = workspace.UserName!;
            }
            if (agentsPath is not null) payload["agents_file"] = agentsPath;
            if (agentsResult is not null) payload["agents_status"] = agentsResult;
            Out.Json(payload);
            return 0;
        }

        Console.WriteLine(existed
            ? "BeadSharp workspace already initialized (reused existing database)."
            : "Initialized BeadSharp workspace.");
        Console.WriteLine($"  root:     {workspace.Root}");
        Console.WriteLine($"  state:    {workspace.BeadsDir}");
        Console.WriteLine(remote
            ? $"  server:   {workspace.ServerUrl}"
            : $"  database: {workspace.DatabasePath}");
        Console.WriteLine($"  prefix:   {prefixValue}");
        if (remote)
        {
            Console.WriteLine($"  project:  {workspace.ProjectName}");
            Console.WriteLine($"  user:     {workspace.UserName ?? "(none)"}");
        }
        if (agentsPath is not null) Console.WriteLine($"  agents:   {agentsPath} ({agentsResult})");
        return 0;
    }
}
