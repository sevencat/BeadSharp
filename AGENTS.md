<!-- bds-agent-instructions-v1 -->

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

<!-- end-bds-agent-instructions -->

## 开发 BeadSharp（本仓库）

```bash
dotnet build BeadSharp.slnx
dotnet test tests/BeadSharp.Tests
```

- 所有行为都在 `src/BeadSharp.Core`（`BeadService`、`IStore`、SQLite/HTTP 存储、RPC 分发），
  CLI 与服务器只是薄壳：逻辑放 Core，不要写进命令。两个可执行文件是 `bds.exe`（CLI）和
  `bds-server.exe`（HTTP API），产品名仍是 "BeadSharp"。
- 本地模式下工作区状态在 `.bdsharp/`（`bdsharp.db`、`config.yaml`、`metadata.json`、`issues.jsonl`）；
  远程模式（`--server`）没有本地 `bdsharp.db`，该目录只保留连接设置与导出文件，任务数据在服务器上。
  BeadSharp 绝不能创建、读取或写入 bd 的 `.beads/` 目录；目录名由 `Workspace.DirectoryName` 决定。
- 远程模式：一个 `bds-server` 托管多个项目，**所有项目共用 `--root` 下的一个 `bds.db`**（`--db-file` 可改），
  靠各表的 `project` 列做租户隔离；每个项目只保留 `<root>/<项目>/.bdsharp/` 放 config.yaml 与 issues.jsonl，
  不再有自己的数据库文件（`--db 名字=路径` 是个别项目保留独立文件的出口，旧库启动时自动并入）。
  账号在 `src/BeadSharp.Core/Auth/UserStore.cs`（`users.json` 里存 PBKDF2-SHA256）；客户端用 HTTP Basic
  认证，所以 `--server http://user:pass@host` 照常可用。客户端设置（`server`、`project`、`user`、
  `password`）必须在数据库打开前读取，因此放在 `config.yaml`。
- CLI 必须保持 AOT 干净：不用反射，只用源生成的 JSON（`BeadJsonContext`）；SQLite 走 `Storage/Sqlite`
  下手写的 P/Invoke 层。新增可序列化类型必须同时加 `[JsonSerializable]` 条目，否则 AOT 构建会在运行时失败。
- CLI 输出必须保持 `bd` 的 JSON 形状，由 `tests/BeadSharp.Tests/JsonContractTests.cs` 守护。
- Agent 指令由 `Core/Agents/AgentInstructions.cs` 生成，以标记块写入文件
  （`<!-- bds-agent-instructions-v1 -->` ... `<!-- end-bds-agent-instructions -->`）。要改文案就改那里，
  绝不要手改生成文件：`bds onboard` 负责打印，`bds setup [recipe]` 负责写入，`bds init` 会自动执行，
  `bds codebuddy` 写 `.codebuddy/rules/bds.mdc` 规则变体（frontmatter + 块）。
- 发布需要 MSVC 加 Windows SDK；执行 `dotnet publish -r win-x64` 前把 `LIB` 设为 MSVC/ucrt/um 的 `x64`
  lib 目录（见 README）。
