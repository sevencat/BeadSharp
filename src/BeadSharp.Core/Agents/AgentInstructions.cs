namespace BeadSharp.Core.Agents;

/// <summary>
/// Generates the agent-instructions ("AGENTS.md") text and edits it in place using a
/// marker block, so re-running the command refreshes the managed section without
/// touching hand-written content around it.
/// </summary>
public static class AgentInstructions
{
    public const string BeginMarker = "<!-- bds-agent-instructions-v1 -->";
    public const string EndMarker = "<!-- end-bds-agent-instructions -->";
    public const string DefaultFileName = "AGENTS.md";

    /// <summary>CodeBuddy rule file (frontmatter + managed block), mirroring .codebuddy/rules/*.mdc.</summary>
    public const string CodeBuddyRecipe = "codebuddy";
    public const string CodeBuddyRulePath = ".codebuddy/rules/bds.mdc";
    public const string CodeBuddyDescription = "BeadSharp (bds) 任务追踪与依赖管理规范";

    public enum ApplyResult
    {
        Created,
        Updated,
        Unchanged
    }

    /// <summary>Editor recipes: name -> instructions file, relative to the workspace root.</summary>
    public static readonly (string Recipe, string Path, string Description)[] Recipes =
    [
        ("agents", "AGENTS.md", "Generic agent instructions (Codex, Amp, opencode, ...)"),
        ("claude", "CLAUDE.md", "Claude Code project memory"),
        ("gemini", "GEMINI.md", "Gemini CLI project instructions"),
        ("copilot", ".github/copilot-instructions.md", "GitHub Copilot repository instructions"),
        ("cursor", ".cursor/rules/bds.mdc", "Cursor project rule"),
        ("windsurf", ".windsurf/rules/bds.md", "Windsurf project rule"),
        ("aider", "CONVENTIONS.md", "Aider conventions file"),
        (CodeBuddyRecipe, CodeBuddyRulePath, "CodeBuddy project rule (always-on)")
    ];

    /// <summary>True when the recipe is written with a frontmatter header (the .mdc rule format).</summary>
    public static bool IsRuleRecipe(string recipe) =>
        recipe.Equals(CodeBuddyRecipe, StringComparison.OrdinalIgnoreCase);

    public static string? PathForRecipe(string recipe)
    {
        foreach (var entry in Recipes)
        {
            if (entry.Recipe.Equals(recipe, StringComparison.OrdinalIgnoreCase)) return entry.Path;
        }
        return null;
    }

    /// <summary>Short form: a pointer to <c>bds prime</c> plus the handful of commands agents need.</summary>
    public static string Snippet() =>
        BeginMarker + "\n\n" +
        """
        ## BeadSharp task tracking (`bds`)

        Work is tracked in `.bdsharp/` with `bds`, a slim bd-compatible issue tracker.
        Do not edit `.bdsharp/` by hand; use the commands.

        - `bds ready` - open, unblocked work; start here
        - `bds list --status=open` / `bds show <id>` / `bds search "<text>"`
        - `bds update <id> --status in_progress` to claim, `bds close <id> --reason "..."` when done
        - `bds dep add <blocked-id> <blocker-id>` to record a dependency
        - `bds sync --flush-only` before committing so `.bdsharp/issues.jsonl` stays current
        - `bds prime` prints full, always-current workflow context

        """ + "\n" + EndMarker + "\n";

    /// <summary>Long form: the complete command reference, for agents that cannot run <c>bds prime</c>.</summary>
    public static string Full() =>
        BeginMarker + "\n\n" +
        """
        ## BeadSharp task tracking (`bds`)

        `bds` is a slim, bd-compatible issue tracker. State lives in `.bdsharp/`
        (`bdsharp.db` plus the `issues.jsonl` export). Never edit those files by hand.

        ### Workflow

        1. `bds ready` - pick the highest-priority unblocked issue
        2. `bds update <id> --status in_progress` - claim it before you start
        3. implement the change
        4. `bds close <id> --reason "what changed"` - one line, no ceremony
        5. `bds sync --flush-only` - refresh `.bdsharp/issues.jsonl` before committing

        ### Issues

        | Command | Purpose |
        | --- | --- |
        | `bds create "title" -t bug -p 1 -d "details"` | new issue (`-t` type, `-p` priority, `-d` description) |
        | `bds create "subtask" --parent <id>` | hierarchical child (`<parent>.1`) |
        | `bds list [--status=open] [--type=task] [--label=x] [--limit=0]` | filter and list |
        | `bds show <id> [--long]` | full detail with dependencies |
        | `bds search "<text>"` | match id, title or description |
        | `bds update <id> --status|--priority|--assignee|--notes|--append-notes|--add-label|--remove-label` | edit fields |
        | `bds close <id> --reason "..."` / `bds reopen <id>` | close or reopen |
        | `bds defer <id> --until tomorrow` / `bds undefer <id>` | park work |
        | `bds delete <id>` | remove an issue and its references |

        ### Dependencies

        - `bds dep add <blocked-id> <blocker-id>` - the first issue waits for the second
        - `bds dep list <id> [--direction=up]`, `bds dep tree <id>`, `bds dep cycles`
        - `bds ready` hides blocked work; `bds blocked` lists it
        - types: `blocks` (default), `parent-child`, `related`, `discovered-from`, `tracks`, ...

        ### Reporting

        - `bds status` - totals per status plus ready count
        - `bds count --by-status|--by-priority|--by-type|--by-assignee|--by-label`
        - `bds history <id>` - recorded revisions

        ### Priorities and statuses

        - Priority: `0` critical, `1` high, `2` medium (default), `3` low, `4` backlog
        - Status: `open`, `in_progress`, `blocked`, `deferred`, `closed`
        - Types: `bug`, `feature`, `task`, `epic`, `chore`, `decision`, `spike`, `story`, `milestone`

        ### Going deeper

        `bds prime` prints live workspace context (ready work, counts, commands);
        `bds <command> --help` documents every flag; `bds context --json` exposes the
        backend in machine-readable form.

        """ + "\n" + EndMarker + "\n";

    public static string Body(bool full) => full ? Full() : Snippet();

    /// <summary>
    /// The CodeBuddy rule body (Chinese, matching the project's existing .codebuddy/rules style).
    /// It is wrapped in the same marker block so re-runs only refresh this region.
    /// </summary>
    public static string CodeBuddyBody(bool full = false)
    {
        var text = """
# 任务追踪与依赖管理规范 (BeadSharp / bds)

本项目使用本地 SQLite 版的 `bds`（BeadSharp）管理开发任务与依赖关系，状态目录是 `.bdsharp/`
（不要手工编辑其中的文件，也不要使用 bd 的 `.beads/`）。在执行任何编码工作前，请严格遵循以下流程：

1. **查阅待办**：开始新会话或接手需求时，先在终端运行 `bds ready` 查看当前无阻塞的可执行任务，或运行 `bds list` 了解整体进度。
2. **拆分与建单**：遇到复杂多步骤需求时，先用 `bds create "任务标题" --type task --priority 1` 创建任务，并用 `bds dep add <子任务ID> <前置任务ID>` 绑定依赖关系。
3. **状态流转**：开始修改代码前，执行 `bds update <ID> --status in_progress` 认领任务；完成编码并验证通过后，立即执行 `bds close <ID> --reason "完成说明"` 关闭任务。
4. **同步导出**：每次阶段性结束或准备提交 Git 前，运行 `bds sync --flush-only` 确保数据已刷新到 `.bdsharp/issues.jsonl`。

补充约定：

- 优先级 `0`=最高（P0）… `4`=backlog；常用类型 `task`/`bug`/`feature`/`epic`/`chore`。
- `bds blocked` 查看被阻塞项，`bds dep cycles` 检查循环依赖，`bds dep tree <ID>` 查看依赖树。
- 需要完整工作流上下文时运行 `bds prime`；单个命令的参数用 `bds <command> --help`。
""";

        if (full)
        {
            text += """

详细命令参考：

- 创建：`bds create "标题" -t bug -p 1 -d "描述"`，子任务用 `--parent <ID>`
- 查询：`bds list [--status=open] [--type=task] [--label=x] [--limit=0]`、`bds show <ID> --long`、`bds search "<文本>"`
- 编辑：`bds update <ID> --status|--priority|--assignee|--notes|--append-notes|--add-label|--remove-label`
- 生命周期：`bds close <ID> --reason "..."`、`bds reopen <ID>`、`bds defer <ID> --until tomorrow`、`bds undefer <ID>`
- 依赖类型：`blocks`（默认）、`parent-child`、`related`、`discovered-from`、`tracks` 等
- 统计：`bds status`、`bds count --by-status|--by-priority|--by-type`、`bds history <ID>`
""";
        }

        return BeginMarker + "\n\n" + text + "\n" + EndMarker + "\n";
    }

    /// <summary>Frontmatter header for a rule file (.mdc), like the hand-written ones in .codebuddy/rules.</summary>
    public static string RuleFrontMatter(string description) => $"""
---
description: {description}
alwaysApply: true
enabled: true
updatedAt: {DateTimeOffset.Now:yyyy-MM-dd'T'HH:mm:ss.fffzzz}
provider: 
---


""";

    public static bool Contains(string path)
    {
        if (!File.Exists(path)) return false;
        var text = File.ReadAllText(path);
        return text.Contains(BeginMarker, StringComparison.Ordinal) &&
               text.Contains(EndMarker, StringComparison.Ordinal);
    }

    /// <summary>Inserts or replaces the managed block, preserving everything outside it.</summary>
    public static ApplyResult Apply(string path, string body)
    {
        var block = body.TrimEnd() + "\n";
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        if (!File.Exists(path))
        {
            File.WriteAllText(path, block);
            return ApplyResult.Created;
        }

        var existing = File.ReadAllText(path);
        var begin = existing.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = existing.IndexOf(EndMarker, StringComparison.Ordinal);

        if (begin >= 0 && end > begin)
        {
            var afterEnd = existing.IndexOf('\n', end);
            var tail = afterEnd >= 0 ? existing[(afterEnd + 1)..] : "";
            var head = existing[..begin];
            var updated = head + block + tail;
            if (string.Equals(updated, existing, StringComparison.Ordinal)) return ApplyResult.Unchanged;
            File.WriteAllText(path, updated);
            return ApplyResult.Updated;
        }

        var separator = existing.Length == 0 ? "" : existing.EndsWith('\n') ? "\n" : "\n\n";
        File.WriteAllText(path, existing + separator + block);
        return ApplyResult.Updated;
    }

    /// <summary>
    /// Writes a rule file (.mdc): YAML frontmatter plus the managed block. The frontmatter is created
    /// once; <c>updatedAt</c> is refreshed only when the block actually changes, so re-runs are no-ops.
    /// </summary>
    public static ApplyResult ApplyRule(string path, string body, string description)
    {
        var block = body.TrimEnd() + "\n";
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        if (!File.Exists(path))
        {
            File.WriteAllText(path, RuleFrontMatter(description) + block);
            return ApplyResult.Created;
        }

        var existing = File.ReadAllText(path);
        var begin = existing.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = existing.IndexOf(EndMarker, StringComparison.Ordinal);

        if (begin >= 0 && end > begin)
        {
            var afterEnd = existing.IndexOf('\n', end);
            var tail = afterEnd >= 0 ? existing[(afterEnd + 1)..] : "";
            var head = existing[..begin];
            if (string.Equals(head + block + tail, existing, StringComparison.Ordinal)) return ApplyResult.Unchanged;

            File.WriteAllText(path, RestampFrontMatter(head) + block + tail);
            return ApplyResult.Updated;
        }

        var prefix = existing.TrimStart().StartsWith("---", StringComparison.Ordinal)
            ? RestampFrontMatter(EnsureTrailingBlankLine(existing))
            : RuleFrontMatter(description);

        File.WriteAllText(path, prefix + block);
        return ApplyResult.Updated;
    }

    /// <summary>Removes the block from a rule file; deletes the file when only frontmatter would remain.</summary>
    public static bool RemoveRule(string path)
    {
        if (!File.Exists(path)) return false;
        var existing = File.ReadAllText(path);
        var begin = existing.IndexOf(BeginMarker, StringComparison.Ordinal);
        if (begin < 0) return false;
        var end = existing.IndexOf(EndMarker, StringComparison.Ordinal);
        if (end < begin) return false;

        var afterEnd = existing.IndexOf('\n', end);
        var tail = afterEnd >= 0 ? existing[(afterEnd + 1)..] : "";
        var remaining = existing[..begin] + tail;

        if (string.IsNullOrWhiteSpace(remaining) || IsOnlyFrontMatter(remaining))
        {
            File.Delete(path);
            return true;
        }

        File.WriteAllText(path, remaining.TrimEnd() + "\n");
        return true;
    }

    private static string EnsureTrailingBlankLine(string text) =>
        text.EndsWith("\n\n", StringComparison.Ordinal) ? text
        : text.EndsWith('\n') ? text + "\n"
        : text + "\n\n";

    /// <summary>Rewrites the <c>updatedAt:</c> line inside the frontmatter block, leaving other keys alone.</summary>
    private static string RestampFrontMatter(string head)
    {
        var lines = head.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || !lines[0].TrimStart().StartsWith("---", StringComparison.Ordinal)) return head;

        var stamp = $"updatedAt: {DateTimeOffset.Now:yyyy-MM-dd'T'HH:mm:ss.fffzzz}";
        var replaced = false;
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("---", StringComparison.Ordinal)) break;
            if (lines[i].StartsWith("updatedAt:", StringComparison.Ordinal))
            {
                lines[i] = stamp;
                replaced = true;
                break;
            }
        }

        if (!replaced) return head;
        return string.Join("\n", lines);
    }

    /// <summary>True when the content is just a YAML frontmatter block and nothing else.</summary>
    public static bool IsOnlyFrontMatter(string text)
    {
        var normalized = text.Replace("\r\n", "\n").Trim();
        if (!normalized.StartsWith("---", StringComparison.Ordinal)) return false;

        var rest = normalized[3..];
        var closing = rest.IndexOf("\n---", StringComparison.Ordinal);
        if (closing < 0) return false;
        return string.IsNullOrWhiteSpace(rest[(closing + 4)..]);
    }

    /// <summary>Removes the managed block. Deletes the file when nothing else is left.</summary>
    public static bool Remove(string path)
    {
        if (!File.Exists(path)) return false;
        var existing = File.ReadAllText(path);
        var begin = existing.IndexOf(BeginMarker, StringComparison.Ordinal);
        if (begin < 0) return false;
        var end = existing.IndexOf(EndMarker, StringComparison.Ordinal);
        if (end < begin) return false;

        var afterEnd = existing.IndexOf('\n', end);
        var tail = afterEnd >= 0 ? existing[(afterEnd + 1)..] : "";
        var remaining = (existing[..begin] + tail).TrimEnd() + "\n";

        if (string.IsNullOrWhiteSpace(remaining))
        {
            File.Delete(path);
            return true;
        }

        File.WriteAllText(path, remaining);
        return true;
    }

    /// <summary>Rejects rooted paths and <c>..</c> so a config value cannot escape the workspace.</summary>
    public static string NormalizeRelativePath(string value)
    {
        var trimmed = (value ?? "").Trim().Replace('\\', '/');
        if (trimmed.Length == 0) return DefaultFileName;
        if (Path.IsPathRooted(trimmed)) throw new Support.BeadException("agent instructions file must be relative to the workspace root", 2, "invalid");
        var parts = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p == "..")) throw new Support.BeadException("agent instructions file must stay inside the workspace", 2, "invalid");
        return string.Join('/', parts);
    }
}
