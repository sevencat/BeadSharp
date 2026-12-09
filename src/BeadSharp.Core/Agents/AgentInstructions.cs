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

    /// <summary>Default form: task tracking plus the workflow, shell and git rules agents must follow.</summary>
    public static string Snippet() =>
        BeginMarker + "\n\n" +
        """
        # Agent Instructions

        本项目用 `bds`（BeadSharp，bd 兼容的轻量任务追踪器）管理任务、依赖与进度。计划、进度、待办与经验都记在
        `bds` 里，不要另外创建 `TODO.md` / `MEMORY.md` 之类的临时文件；也不要读写 bd 的 `.beads` 目录。

        任务数据存哪里取决于运行模式，两种模式下都只通过 `bds` 访问，不要手工编辑 `.bdsharp/` 里的文件：

        - **本地模式（默认）**：数据在仓库根的 `.bdsharp/bdsharp.db`（SQLite），`issues.jsonl` 只是它的导出副本。
          需要给人看或随仓库提交时运行 `bds sync --flush-only`，不要手改 JSONL，也不要反过来导入。
        - **远程模式**（`bds init --server ...`，或设置了 `BEADS_SERVER`）：任务存在服务器上，本地 `.bdsharp/`
          只有 `config.yaml`（服务器、项目、账号等连接设置）与 `metadata.json`，**没有 `bdsharp.db`**。
          `bds sync --flush-only` 只是把服务器数据导出成本地 `issues.jsonl` 供查看，不会写回服务器。

        ## 快速参考

        ```bash
        bds ready                              # 查看无阻塞的可执行任务
        bds show <id>                          # 查看任务详情
        bds update <id> --status in_progress    # 认领任务
        bds close <id> --reason "完成说明"       # 关闭任务
        bds prime                              # 刷新完整工作流上下文
        bds sync --flush-only                  # 导出 .bdsharp/issues.jsonl
        ```

        ## 非交互式命令

        调用文件或远程命令时始终带非交互参数，避免卡在确认提示上：

        - 文件操作：`cp -f`、`mv -f`、`rm -f`、`rm -rf`
        - 远程/包管理：`scp -o BatchMode=yes`、`ssh -o BatchMode=yes`、`apt-get -y`
        - PowerShell：`Remove-Item -Confirm:$false -Force`、`Copy-Item -Force`

        ## 工作流规则（Cline / CodeBuddy）

        ### 1. 快捷执行指令（“继续” / “go”）

        用户只回复“继续”“go”“continue”“next”时，不必二次确认，直接执行：

        1. **检查断点**：`bds list --status=in_progress`，有进行中的任务就 `bds show <id>` 从断点继续；
        2. **领取新任务**：否则 `bds ready` 取最高优先级就绪任务；列表为空则汇报被阻塞的任务及原因后停止；
        3. **认领并评估**：`bds update <id> --status in_progress` 后 `bds show <id>` 读完整需求，体量过大先拆分；
        4. **验证并关闭**：编译/测试通过后立即 `bds close <id> --reason "完成内容与测试结果"`；
        5. **暂存并汇报**：`git add` 本次改动，汇报任务 ID 与改动摘要，然后停下等待用户确认。

        ### 2. 任务体量评估与自动拆分

        认领或执行任何 `feature` / `task` 类型的任务时，出现以下任一情况就**严禁在单个任务里硬做完**，必须立即拆分：

        1. **上下文消耗预警**：单个任务无法在一次干净的会话（Context Window）内完成并验证测试。
        2. **发现隐藏依赖**：实现过程中发现未预料的前置重构或独立子需求。

        **拆分执行步骤：**

        - **开工前发现过大**：
          1. 升级为史诗：`bds update <当前ID> --type epic`
          2. 建最小可测子任务：`bds create "子任务标题" --parent <当前ID> --type task`
          3. 建立先后依赖（如有）：`bds dep add <子任务2> <子任务1>`
          4. 重新 `bds ready` 领取第一个无阻塞子任务，不要停留在原史诗上
        - **开发到一半发现太大**：保留当前任务，先完成已写的部分；把剩余需求拆成新任务
          （`bds create "标题"`），并用 `bds dep add <新ID> <当前ID> --type discovered-from` 标记来源，
          随后照常验证并 `bds close <当前ID>` 关闭当前部分。

        ## Git 约定（只暂存，不提交）

        - **允许**：`git status`、`git diff`、`git add <文件>`，把完成或阶段性的改动放进暂存区供用户查看。
        - **禁止**：除非用户在当前这一轮明确要求，否则**绝不**执行 `git commit`、`git push`，也不改写历史。
        - **先确认**：`git reset --hard`、`git checkout -- .`、`git clean`、`bds delete` 等破坏性操作，
          先说明影响再等用户同意。

        ## 每个任务的收尾清单

        1. **补齐任务单**：发现的遗留问题或新需求用 `bds create` 建单，并用 `discovered-from` 关联当前任务。
        2. **跑质量门禁**：代码有改动就跑构建、测试与静态检查，全部通过才关闭。
        3. **必须关闭**：`bds close <id> --reason "完成了什么、通过了什么测试"`，不要留在 `in_progress`。
        4. **暂存改动**：`git add` 本次涉及的文件。
        5. **汇报并停下**：任务 ID、暂存文件、验证结果、下一个 `bds ready` 预览，然后等待用户。

        需要完整命令参考时运行 `bds prime` 或 `bds onboard --full`。

        """ + "\n" + EndMarker + "\n";

    /// <summary>Long form: the complete rule set and command reference, for agents that cannot run <c>bds prime</c>.</summary>
    public static string Full() =>
        BeginMarker + "\n\n" +
        """
        # Agent Instructions

        `bds` 是 bd 兼容的轻量任务追踪器。任务数据存哪里取决于运行模式，两种模式下都只通过 `bds` 访问，
        不要手工编辑 `.bdsharp/` 里的文件，也不要读写 bd 的 `.beads` 目录；计划、进度、待办与经验同样记在
        `bds` 里，不要另建 `TODO.md` / `MEMORY.md` 之类的临时文件。

        - **本地模式（默认）**：`.bdsharp/bdsharp.db` 是 SQLite 数据库，`issues.jsonl` 只是它的导出副本。
        - **远程模式**（`bds init --server ...` / `BEADS_SERVER`）：数据在服务器上，本地 `.bdsharp/` 只有
          `config.yaml`（连接设置）、`metadata.json` 和导出用的 `issues.jsonl`，**没有 `bdsharp.db`**；
          `bds sync --flush-only` 只导出到本地 JSONL，不写回服务器。

        ## 快速参考

        ```bash
        bds ready                              # 查看无阻塞的可执行任务
        bds show <id>                          # 查看任务详情
        bds update <id> --status in_progress    # 认领任务
        bds close <id> --reason "..."           # 关闭任务
        bds prime                              # 刷新完整工作流上下文
        bds sync --flush-only                  # 导出 .bdsharp/issues.jsonl
        ```

        ## 非交互式命令

        调用文件或远程命令时始终带非交互参数，避免卡在确认提示上：

        - 文件操作：`cp -f`、`mv -f`、`rm -f`、`rm -rf`、`cp -rf`
        - 远程/包管理：`scp -o BatchMode=yes`、`ssh -o BatchMode=yes`、`apt-get -y`、
          `HOMEBREW_NO_AUTO_UPDATE=1 brew ...`
        - PowerShell：`Remove-Item -Confirm:$false -Force`、`Copy-Item -Force`，不要用等待输入的交互命令

        ## 工作流

        1. `bds ready` - 挑选优先级最高、未被阻塞的任务
        2. `bds update <id> --status in_progress` - 开始前认领
        3. 实现改动
        4. `bds close <id> --reason "改了什么"` - 一句话说明，不必客套
        5. `bds sync --flush-only` - 导出 `.bdsharp/issues.jsonl`（本地模式即提交前刷新）

        ### 1. 快捷执行指令（“继续” / “go”）

        用户只回复“继续”“go”“continue”“next”时，不必二次确认，直接执行：

        1. **检查断点**：`bds list --status=in_progress`，有进行中的任务就 `bds show <id>` 从断点继续；
        2. **领取新任务**：否则 `bds ready` 取最高优先级就绪任务；列表为空则汇报被阻塞的任务及原因后停止；
        3. **认领并评估**：`bds update <id> --status in_progress` 后 `bds show <id>` 读完整需求，体量过大先拆分；
        4. **验证并关闭**：编译/测试通过后立即 `bds close <id> --reason "完成内容与测试结果"`；
        5. **暂存并汇报**：`git add` 本次改动，汇报任务 ID 与改动摘要，然后停下等待用户确认。

        ### 2. 任务体量评估与自动拆分

        认领或执行任何 `feature` / `task` 类型的任务时，若出现以下任一情况，**严禁在单个任务里硬做完**，必须立即拆分：

        1. **上下文消耗预警**：单个任务无法在一次干净的会话（Context Window）内完成并验证测试。
        2. **发现隐藏依赖**：实现过程中发现了未预料到的前置重构或独立子需求。

        **拆分执行步骤：**

        - **开工前发现过大**：
          1. 升级为史诗：`bds update <当前ID> --type epic`
          2. 建最小可测子任务：`bds create "子任务标题" --parent <当前ID> --type task`
          3. 建立先后依赖（如有）：`bds dep add <子任务2> <子任务1>`
          4. 重新 `bds ready` 领取第一个无阻塞子任务，不要停留在原史诗上
        - **开发到一半发现太大**：保留当前任务完成已写部分，把剩余需求拆为新任务（`bds create "标题"`），
          并用 `bds dep add <新ID> <当前ID> --type discovered-from` 标记来源，随后照常验证并
          `bds close <当前ID>` 关闭当前部分。

        ### 任务（Issues）

        | 命令 | 用途 |
        | --- | --- |
        | `bds create "标题" -t bug -p 1 -d "详情"` | 新建任务（`-t` 类型、`-p` 优先级、`-d` 描述） |
        | `bds create "子任务" --parent <id>` | 建层级子任务（ID 为 `<parent>.n`） |
        | `bds list [--status=open] [--type=task] [--label=x] [--limit=0]` | 过滤并列出 |
        | `bds show <id> [--long]` | 查看详情与依赖 |
        | `bds search "<文本>"` | 按 ID、标题或描述搜索 |
        | `bds update <id> --status ... --priority ... --assignee ... --notes ...` | 编辑字段 |
        | `bds close <id> --reason "..."` / `bds reopen <id>` | 关闭或重开 |
        | `bds defer <id> --until tomorrow` / `bds undefer <id>` | 挂起或恢复 |
        | `bds delete <id>` | 删除任务及其引用 |

        ### 依赖（Dependencies）

        - `bds dep add <被阻塞ID> <阻塞ID>` - 前者等待后者完成
        - `bds dep list <id> [--direction=up]`、`bds dep tree <id>`、`bds dep cycles`
        - `bds ready` 隐藏被阻塞的任务，`bds blocked` 列出它们
        - 依赖类型：`blocks`（默认）、`parent-child`、`related`、`discovered-from`、`tracks` 等

        ### 统计

        - `bds status` - 各状态数量与可执行任务数
        - `bds count --by-status` / `--by-priority` / `--by-type` / `--by-assignee` / `--by-label`
        - `bds history <id>` - 变更记录

        ### 优先级与状态

        - 优先级：`0` 紧急（最高）、`1` 高、`2` 中（默认）、`3` 低、`4` backlog
        - 状态：`open`、`in_progress`、`blocked`、`deferred`、`closed`
        - 类型：`bug`、`feature`、`task`、`epic`、`chore`、`decision`、`spike`、`story`、`milestone`

        ## Git 约定（只暂存，不提交）

        - **允许**：`git status`、`git diff`、`git add <文件>`，把完成或阶段性的改动放进暂存区供用户查看。
        - **禁止**：除非用户在当前这一轮明确要求，否则**绝不**执行 `git commit`、`git push`，也不改写历史。
        - **先确认**：`git reset --hard`、`git checkout -- .`、`git clean`、`bds delete` 等破坏性操作，
          先说明影响再等用户同意。

        ## 每个任务的收尾清单

        1. **补齐任务单**：发现的遗留问题或新需求用 `bds create` 建单，并用 `discovered-from` 关联当前任务。
        2. **跑质量门禁**：代码有改动就跑构建、测试与静态检查，全部通过才关闭。
        3. **必须关闭**：`bds close <id> --reason "完成了什么、通过了什么测试"`，不要留在 `in_progress`。
        4. **暂存改动**：`git add` 本次涉及的文件。
        5. **汇报并停下**：任务 ID、暂存文件、验证结果、下一个 `bds ready` 预览，然后等待用户。

        ## 深入

        `bds prime` 输出实时工作区上下文（可执行任务、统计、命令）；
        `bds <command> --help` 说明每个参数；`bds context --json` 提供机器可读的后端信息。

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

本项目用 `bds`（BeadSharp）管理开发任务与依赖。数据位置取决于运行模式：本地模式是 `.bdsharp/bdsharp.db`（SQLite，
`issues.jsonl` 为导出副本）；远程模式数据在服务器上，本地 `.bdsharp/` 只有 `config.yaml` 等连接设置，
没有 `bdsharp.db`（不要手工编辑这些文件，也不要使用 bd 的 `.beads/`）。在执行任何编码工作前，请严格遵循以下流程：

1. **查阅待办**：开始新会话或接手需求时，先在终端运行 `bds ready` 查看当前无阻塞的可执行任务，或运行 `bds list` 了解整体进度。
2. **拆分与建单**：遇到复杂多步骤需求时，先用 `bds create "任务标题" --type task --priority 1` 创建任务，并用 `bds dep add <子任务ID> <前置任务ID>` 绑定依赖关系。
3. **状态流转**：开始修改代码前，执行 `bds update <ID> --status in_progress` 认领任务；完成编码并验证通过后，立即执行 `bds close <ID> --reason "完成说明"` 关闭任务。
4. **同步导出**：每次阶段性结束或准备提交 Git 前，运行 `bds sync --flush-only` 导出 `.bdsharp/issues.jsonl`（远程模式只是本地导出，不写回服务器）。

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
