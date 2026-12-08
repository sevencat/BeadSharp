using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static class Help
{
    public static void PrintMain()
    {
        Console.WriteLine("""
Issues chained together like beads. A small, AOT-compiled issue tracker with
first-class dependency support and a bd-compatible command line.

Usage:
  bds [command] [flags]

Core commands:
  init            Initialize a BeadSharp workspace (.bdsharp/)
  create          Create a new issue (alias: new)
  q               Quick capture: print only the new issue id
  update          Update one or more issues
  close           Close one or more issues
  reopen          Reopen closed issues
  delete          Delete issues and their references
  defer           Defer issues until a date
  undefer         Restore deferred issues to open
  list            List issues (filters, sort, limit)
  show            Show issue details
  ready           Show ready work (open, unblocked)
  blocked         Show blocked issues
  search          Full-text search over id/title/description
  children        List child issues of a parent
  count           Count issues, optionally grouped
  status          Workspace summary (alias: stats)
  history         Show recorded revisions of an issue
  comment         Add a comment
  comments        List comments (or 'comments add')
  note            Append to an issue's notes
  label           add | remove | list | list-all | propagate
  tag             Add a single label
  dep             add | remove | list | tree | cycles | relate | unrelate
  graph           Dependency graph (DOT/HTML/text)
  types           List issue types
  statuses        List issue statuses

Data & configuration:
  export          Export issues as JSONL
  import          Import issues from JSONL
  sync            Flush the JSONL export (--flush-only / --status)
  events          tail | export | prune
  config          get | set | unset | list
  context         Show backend/workspace identity
  where           Print the active .bdsharp directory
  info            Database information
  schema          Print the JSON schema
  prime           AI-friendly workflow context
  onboard         Print the agent-instructions snippet (AGENTS.md)
  setup           Write the snippet to an editor's instructions file
  codebuddy       Write .codebuddy/rules/bds.mdc (alias: rule)
  stale           Issues not updated recently
  orphans         List orphaned issues
  lint            Check issues for missing template sections
  sql             Run read-only SQL (embedded backend)
  doctor          Check workspace health
  gate            gate list (async gates unsupported)
  mol             Molecule stubs (empty results)
  serve           Hint for starting bds-server

Global flags:
      --json                  Output JSON
      --db <path>             Database path override
  -C, --directory <dir>       Change directory before running
      --actor <name>          Actor for the audit trail
      --server <url>          Use a bds-server instead of local SQLite
      --project <name>        Project name on the server
      --user <name>           Account for the server (HTTP Basic)
      --password <pass>       Password for that account
      --readonly              Block write operations
  -q, --quiet                 Suppress non-essential output
  -v, --verbose               Verbose output
  -V, --version               Print version
  -h, --help                  Help

Run 'bds <command> --help' for command flags.
""");
    }

    private static void Section(string name, string usage, string body)
    {
        Console.WriteLine($"{name}\n\nUsage:\n  {usage}\n");
        Console.WriteLine(body);
    }

    public static void Init() => Section("Initialize a BeadSharp workspace", "bds init [flags]",
        """
Flags:
  -p, --prefix <prefix>     Issue id prefix (default: directory name)
      --server <url>        Remote server; may embed credentials (http://user:pass@host:8787)
      --project <name>      Project name on the server (default: directory name)
  -u, --user <name>         Account for the server (HTTP Basic)
      --password <pass>     Password for that account
      --agents-file <path>  Agent instructions file (default: AGENTS.md)
      --agents-profile <p>  minimal (pointer to 'bds prime') or full (command reference)
      --agents-template <f> Use a custom template instead of the built-in one
      --skip-agents         Do not generate the agent instructions block
  -f, --force               Accepted for compatibility

Local mode creates .bdsharp/ with its own SQLite database. Remote mode writes the
server/account/project settings to .bdsharp/config.yaml, verifies them against the
server, and has the server create the project if it does not exist yet.
""");

    public static void Onboard() => Section("Print agent instructions", "bds onboard [flags]",
        """
Prints the managed snippet to paste into an agent instructions file (AGENTS.md by
default, or whatever 'bds init --agents-file' recorded). The snippet stays short
and points at 'bds prime' for live workflow context.

Flags:
      --full    Print the complete command reference instead of the short snippet
      --json    Emit {"file","profile","content"}
""");

    public static void Setup() => Section("Write agent/editor instructions", "bds setup [recipe] [flags]",
        """
Writes the managed block into an editor's instructions file. Re-running refreshes
the block in place and leaves hand-written content around it untouched.

Recipes:
  agents    AGENTS.md                        (default)
  claude    CLAUDE.md
  gemini    GEMINI.md
  copilot   .github/copilot-instructions.md
  cursor    .cursor/rules/bds.mdc
  windsurf  .windsurf/rules/bds.md
  aider     CONVENTIONS.md
  codebuddy .codebuddy/rules/bds.mdc        (YAML frontmatter, always-on)

Flags:
      --list                Show recipes and whether they are installed
      --print               Print the template to stdout and write nothing
  -o, --output <path>       Write to a custom path
      --agents-file <path>  Write to the configured agents file
      --check               Report installation status (exit 1 when missing)
      --remove              Remove the managed block
      --full                Use the complete command reference
""");

    public static void CodeBuddy() => Section("Write a CodeBuddy rule", "bds codebuddy [flags]",
        """
Writes `.codebuddy/rules/bds.mdc` (or `bds rule`, same command): a YAML frontmatter header
(`alwaysApply`, `enabled`, `updatedAt`, `provider`) followed by the managed bds block, the
same shape as the hand-written rules in `.codebuddy/rules/`.

The `updatedAt` timestamp is refreshed only when the block actually changes, so re-running
the command is a no-op.

Flags:
      --path <path>   Write to another file (default .codebuddy/rules/bds.mdc)
      --print         Print the full rule to stdout, write nothing
      --check         Report installation status (exit 1 when missing)
      --remove        Remove the block (deletes the file when only frontmatter remains)
      --full          Include the detailed command reference
      --json          Emit {"recipe","path","description","installed"}
""");

    public static void Create() => Section("Create a new issue", "bds create [title] [flags]",
        """
Flags:
      --title <text>
  -t, --type <type>          bug|feature|task|epic|chore|decision|spike|story|milestone
  -p, --priority <0-4>       Default 2
  -d, --description <text>
      --design <text>
      --acceptance <text>
      --notes <text>
      --body-file <path>     Read description from a file ('-' for stdin)
      --design-file <path>
      --stdin                Alias for --body-file -
  -a, --assignee <name>
      --parent <id>          Create a hierarchical child (id becomes <parent>.<n>)
      --id <id>              Explicit issue id
  -l, --labels <a,b>
      --deps <type:id,...>   Dependencies, e.g. blocked-by:bd-1,blocks:bd-2
      --due <expr>
      --defer <expr>
  -e, --estimate <minutes>
      --external-ref <ref>
      --spec-id <id>
      --metadata <json|@file>
      --status <status>
      --silent               Print only the new issue id
      --dry-run
      --ephemeral
      --no-inherit-labels
""");

    public static void Update() => Section("Update issues", "bds update <id...> [flags]",
        """
Flags:
  -s, --status <status>
  -p, --priority <0-4>
  -t, --type <type>
  -a, --assignee <name>      Empty string clears the assignee
      --title <text>
  -d, --description <text>
      --design <text>
      --acceptance <text>
      --notes <text>         Replace notes
      --append-notes <text>  Append to notes
      --add-label <label>    Repeatable
      --remove-label <label> Repeatable
      --due <expr>
      --defer <expr>
  -e, --estimate <minutes>
      --parent <id>
      --claim                Assign to $BEADS_ACTOR and set in_progress
      --unclaim
      --pinned / --no-pinned
  -r, --reason <text>        Close reason when status becomes closed
      --metadata <json|@file>
""");

    public static void Close() => Section("Close issues", "bds close <id...> [flags]",
        "Flags:\n  -r, --reason <text>\n  -f, --force   Accepted for compatibility");

    public static void Reopen() => Section("Reopen issues", "bds reopen <id...> [flags]",
        "Flags:\n  -r, --reason <text>");

    public static void Delete() => Section("Delete issues", "bds delete <id...> [flags]",
        "Removes the issue, its dependencies, labels and comments.");

    public static void Defer() => Section("Defer issues", "bds defer <id...> [flags]",
        "Flags:\n      --until <expr>   e.g. +6h, tomorrow, 2026-01-15\n  -r, --reason <text>");

    public static void Undefer() => Section("Undefer issues", "bds undefer <id...>",
        "Restores deferred issues to open and clears defer_until.");

    public static void Comment() => Section("Add a comment", "bds comment <id> [text...] [flags]",
        "Flags:\n      --stdin\n  -f, --file <path>");

    public static void Comments() => Section("List or add comments", "bds comments <id> | comments add <id> [text...]",
        "Flags:\n      --stdin\n  -f, --file <path>");

    public static void Note() => Section("Append a note", "bds note <id> [text...] [flags]",
        "Flags:\n      --stdin\n  -f, --file <path>");

    public static void Label() => Section("Manage labels", "bds label <subcommand> [args]",
        """
Subcommands:
  add <issue-ids> <label...>
  remove <issue-ids> <label...>
  list <id>
  list-all
  propagate <parent-id> <label>
""");

    public static void List() => Section("List issues", "bds list [flags]",
        """
Flags:
      --all
  -s, --status <a,b>          Comma separated
  -t, --type <type>
      --exclude-type <a,b>
  -l, --label <a,b>           AND semantics
      --label-any <a,b>
      --exclude-label <a,b>
      --no-labels
  -a, --assignee <name>
      --no-assignee
  -p, --priority <0-4>
      --priority-min / --priority-max
      --parent <id>
      --no-parent
      --id <id,...>
      --title <text> / --title-contains <text>
      --desc-contains <text>
      --notes-contains <text>
      --empty-description
      --external-ref <ref>
      --has-metadata-key <key>
      --created-after/--created-before <date>
      --updated-after/--updated-before <date>
      --closed-after/--closed-before <date>
      --deferred
      --overdue
      --pinned / --no-pinned
      --ready
      --include-ephemeral / --include-templates
      --sort <priority|created|updated|closed|status|id|title|type|assignee>
  -r, --reverse
  -n, --limit <n>             Default 50, 0 = unlimited
      --offset <n>
      --long                  Multi-line output
      --flat / --tree / --pretty   Accepted, output is flat
""");

    public static void Show() => Section("Show issues", "bds show <id...> [flags]",
        "Flags:\n      --long\n      --include-comments\n      --id <id,...>\n      --current");

    public static void Ready() => Section("Show ready work", "bds ready [flags]",
        """
Flags:
  -a, --assignee <name>
  -l, --label <a,b>
  -n, --limit <n>       Default 100, 0 = unlimited
  -p, --priority <0-4>
  -s, --sort <policy>   priority (default) | hybrid | oldest
  -t, --type <type>
  -u, --unassigned
""");

    public static void Blocked() => Section("Show blocked issues", "bds blocked [flags]",
        "Flags:\n  -l, --label <a,b>\n  -n, --limit <n>");

    public static void Search() => Section("Search issues", "bds search <query> [flags]",
        """
Flags:
  -s, --status <a,b>    Default: all statuses
  -t, --type <type>
  -l, --label <a,b>
  -a, --assignee <name>
  -p, --priority <0-4>
      --priority-min / --priority-max
      --desc-contains <text>
      --created-after <date>
      --sort <field>
  -r, --reverse
  -n, --limit <n>       Default 50
""");

    public static void Children() => Section("List child issues", "bds children <parent-id> [flags]",
        "Flags:\n      --pretty");

    public static void Count() => Section("Count issues", "bds count [flags]",
        """
Flags:
  -s, --status <status>
  -t, --type <type>
  -l, --label <a,b>
  -a, --assignee <name>
  -p, --priority <0-4>
      --by-status | --by-priority | --by-type | --by-assignee | --by-label
""");

    public static void Status() => Section("Workspace status", "bds status [flags]",
        "Flags:\n      --no-activity\n      --no-blocked\n      --assigned");

    public static void History() => Section("Issue history", "bds history <id> [flags]",
        "Flags:\n  -n, --limit <n>   Default 50");

    public static void Stale() => Section("Stale issues", "bds stale [flags]",
        "Flags:\n  -d, --days <n>   Default 30");

    public static void Dep() => Section("Manage dependencies", "bds dep <subcommand> [args]",
        """
Dependencies are directed edges: "bd-1 depends on bd-2" means bd-1 is blocked
by bd-2.

Subcommands:
  add <blocked-id> <blocker-id> [--type blocks]
  add <blocked-id> --blocked-by <blocker-id>
  add <blocker-id> --blocks <blocked-id>
  add --file <deps.jsonl>        Bulk: {"from":"a","to":"b"}
  remove <blocked-id> <blocker-id> [--type blocks]
  list <id...> [--direction down|up] [--type <type>]
  tree <id>
  cycles
  relate <a> <b>
  unrelate <a> <b>

Types: blocks, parent-child, related, discovered-from, tracks, until,
       caused-by, validates, supersedes, duplicates, waits-for, ...
""");

    public static void Graph() => Section("Dependency graph", "bds graph [id] [flags]",
        "Flags:\n      --dot     Graphviz DOT\n      --html    Self-contained HTML\n      --all     Include closed issues\n  graph check    Detect cycles");

    public static void Export() => Section("Export issues", "bds export [flags]",
        "Flags:\n  -o, --output <path>   Default: stdout");

    public static void Import() => Section("Import issues", "bds import [file|-] [flags]",
        "Flags:\n  -i, --input <path>\n      --dry-run");

    public static void Sync() => Section("Sync the JSONL export", "bds sync [flags]",
        "Flags:\n      --flush-only   Write .bdsharp/issues.jsonl\n      --status       Show export status");

    public static void Events() => Section("Event journal", "bds events <tail|export|prune> [flags]",
        "Flags:\n      --since <seq>\n  -n, --limit <n>");

    public static void Config() => Section("Configuration", "bds config <get|set|unset|list|show> [key] [value]",
        """
Connection keys (server, api-key, project) are stored in .bdsharp/config.yaml.
All other settings are stored in the database.
""");

    public static void Sql() => Section("Run read-only SQL", "bds sql <query> [flags]",
        "Only SELECT/WITH/PRAGMA statements run; the embedded SQLite backend only.");

    public static void Gate() => Section("Gates", "bds gate list",
        "Async coordination gates are not supported by bds; 'gate list' returns an empty set so dashboards keep working.");

    public static void Mol() => Section("Molecules", "bds mol <list|show|progress|wisp|stale>",
        "Molecule support is stubbed: list/progress/wisp/stale return empty results.");

    public static void Serve() => Section("HTTP server", "bds-server --root <dir> --port 8787",
        "The CLI is local-first; run the separate bds-server binary to serve the HTTP API.");

    public static void Dolt() => Section("Dolt compatibility shims", "bds dolt <status|list|commit>",
        "The SQLite backend has no Dolt layer. 'dolt status' reports an embedded backend so Dolt-aware clients degrade cleanly; push/pull are unsupported.");
}
