# BeadSharp — Complete Guide · 完整指南

Language: [English](#part-1--english) · [中文](#part-2--中文)

BeadSharp is a slim, NativeAOT-compiled reimplementation of [beads](https://github.com/steveyegge/beads) (`bd`).
It ships two binaries: `bds` (command line) and `bds-server` (optional HTTP API). State lives in `.bdsharp/`,
never in bd's `.beads/`.

---

# Part 1 — English

## 1. What it is

BeadSharp keeps the parts of beads that agents and editors actually use — dependency-aware issues,
`ready`/`blocked` queries, and the `--json` shapes existing dashboards already parse — and drops the parts that
need distributed consensus.

Design constraints, in order:

1. **No merge machinery.** No Dolt layer, no three-way merge, no conflict resolution. One writer at a time is
   assumed. History is an append-only log inside the same SQLite file.
2. **Two backends, one contract.** The CLI talks to a local SQLite file (embedded) or to `bds-server` (HTTP).
   Both implement the same `IStore` interface; the server is itself SQLite-backed.
3. **AOT everywhere.** Both executables publish with `PublishAot`, use source-generated JSON only, and reach SQLite
   through a hand-written P/Invoke binding — no reflection-based ORM.
4. **CLI compatibility over feature completeness.** Commands that ask for unsupported subsystems (molecules, gates,
   federation, Dolt remotes) answer with well-formed empty results instead of failing.
5. **Its own state directory.** `.bdsharp/` — so a repository can carry bd and BeadSharp side by side, and BeadSharp
   never reads or writes a bd workspace.

## 2. Requirements and build

Requirements:

- .NET SDK 11 (`net11.0`)
- For release builds: MSVC toolchain **and** a Windows SDK (`advapi32.lib`, `ucrt`)

Debug build and tests:

```bash
dotnet build BeadSharp.slnx
dotnet test tests/BeadSharp.Tests
```

NativeAOT release:

```bash
# Link.exe must see the MSVC libs plus the Windows SDK ucrt/um x64 folders.
# Adjust the paths to your installation; on this machine the SDK lives outside the default location.
export LIB="<MSVC>/lib/x64;<WindowsKits>/10/Lib/<version>/ucrt/x64;<WindowsKits>/10/Lib/<version>/um/x64"

dotnet publish src/BeadSharp.Cli/BeadSharp.Cli.csproj    -c Release -r win-x64 -o dist/cli
dotnet publish src/BeadSharp.Server/BeadSharp.Server.csproj -c Release -r win-x64 -o dist/server
```

Output: `dist/cli/bds.exe` (~6 MB) + `e_sqlite3.dll`, `dist/server/bds-server.exe` (~9 MB) + `e_sqlite3.dll`.

## 3. Workspace layout

```
<project>/.bdsharp/
    metadata.json    {"database":"bdsharp.db","jsonl_export":"issues.jsonl"}
    config.yaml      pre-database settings: server, api-key, project, agents-file
    bdsharp.db       issues, dependencies, labels, comments, events, history
    issues.jsonl     export written by `bds sync --flush-only`
    last-touched     rewritten on every write (editor refresh signal)
```

Discovery walks up from the current directory (or `-C <dir>`) looking for `.bdsharp`. `BDSHARP_DIR` overrides the
search; `BEADS_DIR` is honoured as a legacy alias. `--db <path>` bypasses discovery entirely.

## 4. Quick start

```bash
bds init                                  # create .bdsharp/ and AGENTS.md
bds create "Fix login flow" -t bug -p 1 -d "session cookie is dropped"
bds create "Epic: auth rework" -t epic
bds create "Child task" --parent <epic-id>     # child id becomes <epic-id>.1
bds ready                                 # open, unblocked, not deferred, highest priority first
bds dep add <blocked-id> <blocker-id>     # first waits for second
bds blocked
bds update <blocked-id> --claim           # assignee = actor, status = in_progress
bds close <blocker-id> --reason "shipped"
bds status
bds sync --flush-only                     # refresh .bdsharp/issues.jsonl
```

## 5. Global flags and conventions

| Flag | Meaning |
| --- | --- |
| `--json` | Machine-readable output (bd-compatible shapes) |
| `--db <path>` / `--database <path>` | Use a specific database file |
| `-C, --directory <dir>` | Change directory before running (like `git -C`) |
| `--actor <name>` | Audit-trail actor; default `$BEADS_ACTOR`, then `git config user.name`, then OS user |
| `--server <url>` | Use a `bds-server` instead of the local file; may embed credentials |
| `--project <name>` | Project name on the server |
| `--user <name>` / `--password <pass>` | Server account (HTTP Basic), overriding `config.yaml` |
| `--readonly` | Block every write; exit code 1 |
| `-q`, `--quiet` / `-v`, `--verbose` | Less / more chatter |
| `-V`, `--version`, `-h`, `--help` | Version / help |

Accepted for bd compatibility and ignored: `--no-color`, `--global`, `--sandbox`, `--no-pager`,
`--ignore-schema-skew`, `--cpu-profile`, `--mem-profile`, `--dolt-auto-commit`.

Conventions:

- Dates accept `2026-01-15`, RFC3339, `+6h`, `+2w`, `tomorrow`, `next monday`, `today`.
- Multi-value flags (`--label`, `--status`, `--id`, `--deps`, `--add-label`, …) accept comma-separated lists and may
  be repeated.
- Priorities are `0`-`4` (`0` highest, default `2`). Types: `bug`, `feature`, `task`, `epic`, `chore`, `decision`,
  `spike`, `story`, `milestone`. Statuses: `open`, `in_progress`, `blocked`, `deferred`, `closed`.
- `list` defaults to 50 rows; `--limit 0` means unlimited. `ready` defaults to 100.

## 6. Command reference

### Workspace

| Command | Notes |
| --- | --- |
| `bds init [-p prefix] [--server url]` | Create `.bdsharp/`, database, JSONL, agent block |
| `bds init --server url --user <name> --password <pass> --project <name>` | Remote workspace: store + verify credentials, server creates the project |
| `bds init --agents-file <path> --agents-profile minimal\|full` | Choose the agent file/profile |
| `bds init --agents-template <file>` / `--skip-agents` | Custom template / no agent file |
| `bds where` | Print the `.bdsharp` path (`--json` adds `database`) |
| `bds info` | State dir, database, backend, prefix, issue count |
| `bds context` | Backend identity: `bd_version`, `beads_dir`, `bdsharp_dir`, `database`, `backend`, `dolt_mode`, `user`, … |
| `bds doctor` | Health checks for the workspace |
| `bds version` / `--version` | `bds 0.1.0 (bd 1.3 compatible, sqlite backend)` |

### Issues

| Command | Notes |
| --- | --- |
| `bds create [title]` | `-t -p -d --design --acceptance --notes --assignee --owner --parent --id --labels --deps --due --defer -e --external-ref --spec-id --status --metadata --body-file --design-file --stdin --silent --dry-run --ephemeral --no-inherit-labels` |
| `bds q [title]` | Quick capture: prints only the new id |
| `bds update <id...>` | `--title --status -p -t -a -d --design --acceptance --notes --append-notes --add-label --remove-label --due --defer -e --parent --external-ref --spec-id --owner --metadata --claim --unclaim --pinned --no-pinned -r/--reason` |
| `bds close <id...> [-r reason]` | Sets `closed_at`, `close_reason`, `closed_by_session` |
| `bds reopen <id...>` | Clears the close fields, back to `open` |
| `bds delete <id...>` | Removes the issue plus its dependencies, labels, comments |
| `bds defer <id...> [--until expr] [-r reason]` | Status `deferred`, sets `defer_until` |
| `bds undefer <id...>` | Back to `open`, clears `defer_until` |
| `bds claim <id...>` / `bds unclaim <id...>` | Assign to the actor / clear the assignee |
| `bds show <id...>` | `--long --include-comments --id <ids> --current` |
| `bds history <id> [-n limit]` | Recorded revisions, newest first |
| `bds stale [-d days]` | Not updated within N days (default 30) |
| `bds orphans` / `bds lint` | Orphan scan / missing-template-section check |

### Queries

| Command | Notes |
| --- | --- |
| `bds list` | `--all -s -t --exclude-type -l --label-any --exclude-label --no-labels -a --no-assignee -p --priority-min --priority-max --parent --no-parent --id --title --desc-contains --notes-contains --empty-description --external-ref --has-metadata-key --created-after/-before --updated-after/-before --closed-after/-before --deferred --overdue --pinned --no-pinned --ready --include-ephemeral --include-templates --sort --reverse -n --offset --long` |
| `bds ready` | `-a -l -n -p -s/--sort priority\|hybrid\|oldest -t -u` |
| `bds blocked` | `-l -n` |
| `bds search <text>` | `-s -t -l -a -p --priority-min/-max --desc-contains --created-after --sort -r -n` |
| `bds children <parent-id>` | Includes closed children (`--pretty` accepted) |
| `bds count` | `-s -t -l -a -p` plus `--by-status --by-priority --by-type --by-assignee --by-label` |
| `bds status` / `bds stats` | Per-status totals, ready count, average lead time |
| `bds types` / `bds statuses` | Vocabulary, including `status.custom` / `types.custom` |
| `bds prime` | Live workflow context for agents (ready list + command cheat sheet) |

Readiness rules: an issue is **ready** when its stored status is `open`, it is not deferred into the future, and no
unresolved edge of type `blocks`, `conditional-blocks` or `waits-for` points at it. It is **blocked** when its stored
status is `blocked` or such an edge exists. `related`, `discovered-from`, `parent-child`, `tracks`, … never block.

### Dependencies

```bash
bds dep add <blocked-id> <blocker-id> [--type blocks]
bds dep add <blocked-id> --blocked-by <blocker-id>
bds dep add <blocker-id> --blocks <blocked-id>          # reversed direction
bds dep add --file deps.jsonl                           # {"from":"a","to":"b"} per line
bds dep remove <blocked-id> <blocker-id> [--type blocks]
bds dep list <id...> [--direction down|up] [--type t]
bds dep tree <id>
bds dep cycles                                          # exit 1 when cycles exist
bds dep relate <a> <b> / bds dep unrelate <a> <b>       # bidirectional `related`
```

Types: `blocks`, `parent-child`, `conditional-blocks`, `waits-for`, `related`, `discovered-from`, `relates-to`,
`duplicates`, `supersedes`, `tracks`, `until`, `caused-by`, `validates` (plus bd's remaining enum values).
Adding a blocking edge that would close a loop is refused with exit code 1.

### Comments, notes, labels

| Command | Notes |
| --- | --- |
| `bds comment <id> <text...>` | `--stdin` or `-f <file>` |
| `bds comments <id>` / `bds comments add <id> <text...>` | List / add |
| `bds note <id> <text...>` | Appends to `notes` with a newline (never overwrites) |
| `bds label add <ids> <label...>` / `remove` | Comma-separated ids accepted |
| `bds label list <id>` / `list-all` / `propagate <parent> <label>` | Inspect / copy to children |
| `bds tag <id> <label>` | Shorthand for one label |

### Graph

```bash
bds graph [id]              # text tree, or a flat list when no id is given
bds graph --dot [id]        # Graphviz DOT
bds graph --html [id]       # self-contained HTML wrapper around the DOT
bds graph --all             # include closed issues
bds graph check             # cycle check, exit 1 when cycles exist
```

### Data and configuration

| Command | Notes |
| --- | --- |
| `bds export [-o file]` | JSONL to stdout or a file |
| `bds import [file\|-] [-i file] [--dry-run]` | Upsert issues, labels, dependencies, comments |
| `bds sync --flush-only` | Write `.bdsharp/issues.jsonl` |
| `bds sync --status` | Show exporter state (`jsonl`, `exists`, `issues`, `flushed_at`) |
| `bds events tail [--since seq] [-n limit]` | JSON Lines journal |
| `bds events export` | Full journal |
| `bds config get\|set\|unset\|list\|show\|set-many` | `server`, `api-key`, `project`, `user`, `password`, `agents-file` land in `config.yaml`; everything else in the database |
| `bds sql "<SELECT ...>"` | Read-only SQL (`SELECT`/`WITH`/`PRAGMA`), embedded backend only |
| `bds schema` | Static bd-compatible JSON schema |

### Agent instructions and rules

| Command | Notes |
| --- | --- |
| `bds onboard [--full] [--json]` | Print the managed block (`file`, `profile`, `content`) |
| `bds setup [recipe]` | Write the block into an editor file |
| `bds setup --list` / `--print` / `-o path` / `--check` / `--remove` | Inspect, preview, custom path, verify, uninstall |
| `bds codebuddy` (alias `bds rule`) | Write `.codebuddy/rules/bds.mdc` with YAML frontmatter |

Recipes: `agents` (AGENTS.md), `claude`, `gemini`, `copilot`, `cursor`, `windsurf`, `aider`, `codebuddy`.

### Compatibility shims

| Command | Behaviour |
| --- | --- |
| `bds gate list` | `{"gates":[]}`; `gate resolve` reports unsupported (exit 2) |
| `bds mol list\|show\|progress\|wisp\|stale` | Empty, well-formed results |
| `bds dolt status` | `{"mode":"embedded","server_running":false,…}`; `dolt push/pull` unsupported |
| `bds serve` | Explains that `bds-server` is the server binary (exit 2) |

## 7. JSON output contract

- List commands wrap rows: `{"issues":[...]}`. `show`, `search`, `comments`, `dep list`, `history`, `types`,
  `statuses` return bare arrays (or their bd-specific envelope).
- Field names match bd: `id`, `title`, `description`, `design`, `acceptance_criteria`, `notes`, `status`,
  `priority`, `issue_type`, `is_blocked`, `assignee`, `created_at`, `updated_at`, `labels`, `dependencies`,
  `comments`, …
- Unset optional fields are omitted (`closed_at`, `started_at`, `due_at`, `comments`, …). Timestamps are RFC3339 UTC
  with milliseconds (`2026-12-08T04:31:47.127Z`).
- `is_blocked` is computed on read, never stored.
- Other envelopes: `{"count":N}` / `{"count":N,"groups":[{"key","count"}]}` (count), `{"summary":{…}}` (status),
  `{"rows":[…]}` (sql), `{"recipe","path","description","installed"}` (setup/codebuddy).

```json
{"issues":[{"id":"bd-1a2b3c","title":"Fix login flow","status":"open","priority":1,
  "issue_type":"bug","is_blocked":true,"labels":["backend"],
  "dependencies":[{"issue_id":"bd-2b3c4d","depends_on_id":"bd-1a2b3c","type":"blocks"}],
  "created_at":"2026-12-08T04:31:47.127Z","updated_at":"2026-12-08T04:31:47.127Z"}]}
```

## 8. Remote mode

One server hosts many projects, and every project lives in **one shared SQLite file**: `bds.db` under `--root`
(override with `--db-file <path>`). Each table carries a `project` column, so two projects may use the same issue ids
without colliding. A project keeps `<root>/<project>/.bdsharp/` for `config.yaml`, `metadata.json` and its
`issues.jsonl` export, but no database of its own. Projects are discovered from those directories (scanned one level
deep) and from the tenants already stored in `bds.db`, so removing a directory keeps the issues; unknown projects are
created on demand unless `--no-create` is passed. `--db name=path` keeps a single project in its own file, and a
project still holding an old `.bdsharp/bdsharp.db` is imported into the shared file on the next start (the old file is
renamed `bdsharp.db.imported`).

```bash
bds-server --root D:/work --port 8787 --user alice:s3cret
```

| Endpoint | Purpose |
| --- | --- |
| `GET /health` | Liveness probe (`ok`) |
| `GET /v1/context` | Server identity, authenticated user, auth mode, visible projects |
| `GET /v1/projects` | Project name → database path (filtered by the account; all share `bds.db`) |
| `POST /v1/rpc` | Single RPC entry point used by the CLI |

Server flags:

| Flag | Meaning |
| --- | --- |
| `--root <dir>` | Directory holding projects (each subdir with `.bdsharp/`) |
| `--port` / `--host` / `--url` | Listen address (default `http://127.0.0.1:8787`); `--host '*'` or `0.0.0.0` binds every interface, `--url http://*:8787` sets both at once |
| `--db-file <path>` | Shared database for every project (default `<root>/bds.db`) |
| `--db name=path` | Keep one project in its own database file (repeatable) |
| `--user name:password[:p1,p2]` | Create or reset an account; optional project list limits it |
| `--remove-user <name>` | Delete an account |
| `--users-file <path>` | Credentials file (default `<root>/users.json`) |
| `--api-key <key>` | Also accept this value in `X-Api-Key` (service token) |
| `--no-create` | Do not create unknown projects on demand |

### Accounts and authentication

Credentials are stored in `users.json` as PBKDF2-SHA256 (210,000 iterations, 16-byte per-user salt, 32-byte hash);
the clear password is never written. Clients authenticate with **HTTP Basic** — the same mechanism Dolt/bd remotes
use — so credentials can also ride along in the URL:

```bash
bds list --server http://alice:s3cret@127.0.0.1:8787 --project myrepo
```

Rules:

- **No accounts configured** → the server is open (single-user dev mode) and warns on startup.
- **Accounts configured** → every endpoint except `/health` requires `Authorization: Basic`; a missing or wrong
  credential returns 401 with `WWW-Authenticate: Basic realm="bds-server"`.
- Each account carries an optional project list. `*` (the default) means every project; otherwise a request for a
  project outside the list returns 403 `forbidden`. `GET /v1/projects` only lists what the account may use.
- `--api-key` remains available as an extra service token for scripts (`X-Api-Key`), and does not restrict projects.

### Client setup

```bash
# one shot with explicit credentials
bds list --server http://127.0.0.1:8787 --user alice --password s3cret --project myrepo

# permanent: init writes server + user + password + project and verifies them
bds init --server http://127.0.0.1:8787 --user alice --password s3cret --project myrepo

# or set them individually
bds config set server http://127.0.0.1:8787
bds config set user alice
bds config set password s3cret
bds config set project myrepo
```

`init` in remote mode calls `store.ensure`, so the server creates the project if it does not exist and a bad password
fails immediately. The settings are written to `.bdsharp/config.yaml` first, so a wrong password leaves a workspace
you can repair with `bds config set password ...`. `bds context` prints the resolved user, project and backend;
`bds config list` masks the password as `***`.

RPC operations: `store.ensure`, `meta.get/set`, `config.get/set/remove/all`, `issue.get/query/count/insert/update/
delete/exists/ids`, `dep.query/insert/remove`, `label.get/add/remove/set/all`, `comment.get/add`,
`event.append/query/head`, `history.append/query`.

## 9. Agent instructions and the CodeBuddy rule

The text is generated from one place (`src/BeadSharp.Core/Agents/AgentInstructions.cs`) and written between
markers, so re-runs only refresh that region:

```
<!-- bds-agent-instructions-v1 -->
…
<!-- end-bds-agent-instructions -->
```

`bds codebuddy` writes the same idea in the CodeBuddy rule format — YAML frontmatter plus the block — at
`.codebuddy/rules/bds.mdc`:

```mdc
---
description: BeadSharp (bds) 任务追踪与依赖管理规范
alwaysApply: true
enabled: true
updatedAt: 2026-12-08T13:07:42.739+08:00
provider: 
---
```

`updatedAt` is refreshed only when the block actually changes, so repeated runs are no-ops. `--remove` deletes the
rule file when nothing but the frontmatter is left.

## 10. Editor and dashboard integration

The VSCode extension "Beads Dashboard — Kanban & Roadmap" shells out to `bd` and reads `--json` only:

```jsonc
{
  "beadsDashboard.bdPath": "D:/tools/dist/cli/bds.exe",
  "beadsDashboard.pollIntervalSeconds": 5
}
```

Calls it makes, all answered by BeadSharp: `context`, `statuses`, `types`, `stats`,
`list --flat --all --limit N`, `list --flat --all --sort updated --limit 1`, `ready`, `blocked`, `gate list`,
`show <id> --long`, `search <text> --status all --limit N`, `history <id> --limit N`,
`config get events-journal`, `events tail --since <seq> --limit N`, `create --silent`,
`update --status/--priority/--assignee/--due/--estimate/--claim/--append-notes/--add-label/--remove-label`,
`close`, `reopen`, `defer`, `undefer`, `comment`, `dep add --type`, `dep remove`.

The extension also detects projects by looking for a `.beads` folder, which BeadSharp does not create. If you want
that detection, add a junction (`New-Item -ItemType Junction -Path .\.beads -Target .\.bdsharp`) — no data is
duplicated.

## 11. Storage and schema

One SQLite database per workspace, WAL mode, `BEGIN IMMEDIATE` for writes.

| Table | Purpose |
| --- | --- |
| `issues` | one row per issue; `is_blocked` computed on read |
| `dependencies` | PK `(issue_id, depends_on_id, type)` |
| `labels`, `comments` | normalized child tables |
| `events` | append-only journal, monotonic `seq`, backs `events tail` |
| `issue_history` | JSON snapshot per mutation, backs `history` |
| `meta`, `config` | prefix, schema version, settings |

`bd_events_seq` is a view (`id`, `next_seq`) so clients that probe it via SQL find the cursor.

BeadSharp refuses to open a database it did not create: the check is read-only, and a file without the `meta` table
produces an error instead of a migration. Move data with `bd export` + `bds import`.

## 12. bd compatibility matrix

| Area | Status |
| --- | --- |
| Issues, deps, ready/blocked, labels, comments, history, events, JSONL | Native |
| `--json` shapes, `schema`, `types`, `statuses`, `context`, `prime` | Native |
| `onboard`, `setup <recipe>`, CodeBuddy rule | Native (BeadSharp addition modelled on bd) |
| `gate list`, `mol *` | Stubbed with empty results |
| `dolt status`, `dolt commit` | Reported as embedded/no-op |
| `dolt push/pull`, `gate resolve`, `mol` mutations | Unsupported (exit 2) |
| `serve` | Points at `bds-server` |
| Dolt merge, worktrees, federation, wisps | Not implemented by design |
| `compact`, `gc`, `prune`, `backup`, `restore`, `diff`, `rename-prefix` | Not implemented |
| Jira / Linear / GitHub / GitLab / Azure DevOps integrations | Not implemented |

## 13. Exit codes and errors

| Code | Meaning |
| --- | --- |
| `0` | Success |
| `1` | Runtime failure: not found, conflict, dependency cycle, read-only violation, foreign database, missing agent block (`--check`), cycles found (`dep cycles`, `graph check`) |
| `2` | Usage error: unknown command, missing/invalid argument, unknown flag value, unsupported operation |

Errors go to stderr as `Error: <message>`. Commands that *report findings* rather than fail — `dep cycles`,
`graph check`, `--check` — print the finding to stdout and still exit non-zero.

## 14. Environment variables

| Variable | Effect |
| --- | --- |
| `BDSHARP_DIR` | Directory to treat as the `.bdsharp` folder |
| `BEADS_DIR` | Legacy alias for the above |
| `BEADS_SERVER` | Server URL override |
| `BEADS_API_KEY` | Service token for both client and `bds-server` |
| `BEADS_PROJECT` | Project name override |
| `BDSHARP_USER` / `BEADS_USER` | Account name override (wins over `config.yaml`) |
| `BDSHARP_PASSWORD` / `BEADS_PASSWORD` | Password override (wins over `config.yaml`) |
| `BEADS_ACTOR` | Audit-trail actor |

## 15. Development notes

- All behaviour lives in `src/BeadSharp.Core`; the CLI and server are thin shells. Put logic in `BeadService`,
  `IStore`, or `StoreRpc`, not in a command handler.
- AOT is a hard constraint: no reflection, source-generated JSON only. A new serializable type must be registered in
  `BeadJsonContext`, otherwise it compiles and then fails at runtime in the AOT build.
- `tests/BeadSharp.Tests` guards the JSON contract, dependency semantics, workspace layout, and the agent/rule
  generators. Run `dotnet test` before publishing.

## 16. Troubleshooting

| Symptom | Cause / fix |
| --- | --- |
| `LNK1181: cannot open input file 'advapi32.lib'` | `LIB` does not point at the Windows SDK `ucrt`/`um` x64 folders |
| `not a BeadSharp workspace (no .bdsharp directory found)` | Run `bds init`, or pass `-C <dir>` / `--db <path>` |
| `exists but is not a BeadSharp database (no 'meta' table)` | Pointed at a bd/Dolt or unrelated SQLite file; use `--db` or import |
| `read-only mode: write operations are blocked` | `--readonly` is set |
| `dependency would create a cycle` | Remove the opposite edge first (`bds dep remove`) |
| `cannot reach BeadSharp server at …` | `bds-server` not running, wrong `--server`, or wrong port |
| `authentication required (username/password or api key)` | The server has accounts and the request carried none; pass `--user/--password` or `bds config set user/password` |
| `user 'x' may not access project 'y'` | The account's project list does not include it; widen it with `--user x:pw:y,z` on the server |
| `unknown project 'x'` | `--no-create` is set and the project does not exist under `--root`; check `GET /v1/projects` |

---

# Part 2 — 中文

## 1. 这是什么

BeadSharp 是 [beads](https://github.com/steveyegge/beads)（`bd`）的精简重实现，用 C# / .NET 11 编写并做 NativeAOT
编译。它保留 agent 与编辑器真正会用到的部分——带依赖关系的 issue、`ready`/`blocked` 查询、以及现有看板已经能解析的
`--json` 结构——去掉需要分布式一致性的部分。

产物两个：`bds`（命令行）与 `bds-server`（可选 HTTP 服务）。所有状态放在 `.bdsharp/`，绝不使用 bd 的 `.beads/`。

设计取舍按优先级排列：

1. **不做合并。** 没有 Dolt 层、没有三方合并、不处理冲突；假定同一时刻只有一个写者。历史是同一 SQLite 文件里的
   追加日志。
2. **两套后端，一份契约。** CLI 既可以直连本地 SQLite（嵌入式），也可以连 `bds-server`（HTTP）；两者实现同一个
   `IStore` 接口，服务器自身同样是 SQLite。
3. **全量 AOT。** 两个可执行文件都开启 `PublishAot`，只用源生成的 JSON，SQLite 通过手写 P/Invoke 绑定访问，
   不依赖反射 ORM。
4. **命令兼容优先于功能完整。** 现有看板会调用的命令一律可用；分子（molecules）、gate、联邦、Dolt 远端这类子系统
   返回结构正确的空结果，而不是报错。
5. **独立的状态目录。** 用 `.bdsharp/`，这样同一个仓库可以同时放 bd 与 BeadSharp，互不读写对方数据。

## 2. 环境与构建

依赖：

- .NET SDK 11（`net11.0`）
- 发布版还需要 MSVC 工具链**和** Windows SDK（`advapi32.lib`、`ucrt`）

调试构建与测试：

```bash
dotnet build BeadSharp.slnx
dotnet test tests/BeadSharp.Tests
```

NativeAOT 发布：

```bash
# link.exe 必须能找到 MSVC 的库以及 Windows SDK 的 ucrt/um x64 目录。
# 路径按你的安装改；本机 SDK 不在默认位置，所以要显式指定。
export LIB="<MSVC>/lib/x64;<WindowsKits>/10/Lib/<version>/ucrt/x64;<WindowsKits>/10/Lib/<version>/um/x64"

dotnet publish src/BeadSharp.Cli/BeadSharp.Cli.csproj      -c Release -r win-x64 -o dist/cli
dotnet publish src/BeadSharp.Server/BeadSharp.Server.csproj -c Release -r win-x64 -o dist/server
```

产物：`dist/cli/bds.exe`（约 6 MB）+ `e_sqlite3.dll`，`dist/server/bds-server.exe`（约 9 MB）+ `e_sqlite3.dll`。

## 3. 工作区结构

```
<项目>/.bdsharp/
    metadata.json    {"database":"bdsharp.db","jsonl_export":"issues.jsonl"}
    config.yaml      建库前就要读到的设置：server、api-key、project、agents-file
    bdsharp.db       issue、依赖、标签、评论、事件、历史
    issues.jsonl     由 `bds sync --flush-only` 生成
    last-touched     每次写入后刷新（供编辑器感知变更）
```

查找工作区时从当前目录（或 `-C <目录>`）向上找 `.bdsharp`。`BDSHARP_DIR` 可直接指定目录，`BEADS_DIR` 作为兼容别名
仍然有效；`--db <路径>` 则完全跳过查找。

## 4. 快速上手

```bash
bds init                                  # 建 .bdsharp/ 并生成 AGENTS.md
bds create "Fix login flow" -t bug -p 1 -d "session cookie is dropped"
bds create "Epic: auth rework" -t epic
bds create "Child task" --parent <epic-id>     # 子任务 id 变成 <epic-id>.1
bds ready                                 # 打开、无阻塞、未延后，按优先级从高到低
bds dep add <被阻塞id> <阻塞者id>          # 前者等待后者
bds blocked
bds update <被阻塞id> --claim              # 负责人设为当前 actor，状态转 in_progress
bds close <阻塞者id> --reason "已发布"
bds status
bds sync --flush-only                     # 刷新 .bdsharp/issues.jsonl
```

## 5. 全局参数与约定

| 参数 | 含义 |
| --- | --- |
| `--json` | 机器可读输出（bd 兼容结构） |
| `--db <路径>` / `--database <路径>` | 指定数据库文件 |
| `-C, --directory <目录>` | 先切换目录再执行（类似 `git -C`） |
| `--actor <名字>` | 审计署名；默认取 `$BEADS_ACTOR`，再取 `git config user.name`，最后用系统用户名 |
| `--server <url>` | 改用 `bds-server`，不读本地文件；可在 URL 内嵌账号密码 |
| `--project <名字>` | 服务器上的项目名 |
| `--user <名字>` / `--password <密码>` | 服务器账号（HTTP Basic），覆盖 `config.yaml` 中的值 |
| `--readonly` | 禁止所有写操作，命中即退出码 1 |
| `-q`, `--quiet` / `-v`, `--verbose` | 减少 / 增加输出 |
| `-V`, `--version`、`-h`, `--help` | 版本 / 帮助 |

为兼容 bd 而接受、实际忽略：`--no-color`、`--global`、`--sandbox`、`--no-pager`、`--ignore-schema-skew`、
`--cpu-profile`、`--mem-profile`、`--dolt-auto-commit`。

约定：

- 日期支持 `2026-01-15`、RFC3339、`+6h`、`+2w`、`tomorrow`、`next monday`、`today`。
- 多值参数（`--label`、`--status`、`--id`、`--deps`、`--add-label` 等）支持逗号分隔，也可重复写。
- 优先级 `0`-`4`（`0` 最高，默认 `2`）。类型：`bug`、`feature`、`task`、`epic`、`chore`、`decision`、`spike`、
  `story`、`milestone`。状态：`open`、`in_progress`、`blocked`、`deferred`、`closed`。
- `list` 默认返回 50 条，`--limit 0` 表示不限；`ready` 默认 100 条。

## 6. 命令参考

### 工作区

| 命令 | 说明 |
| --- | --- |
| `bds init [-p 前缀] [--server url]` | 建 `.bdsharp/`、数据库、JSONL、agent 块 |
| `bds init --server url --user <账号> --password <密码> --project <项目>` | 远程工作区：写入并校验账号，服务器按需创建项目 |
| `bds init --agents-file <路径> --agents-profile minimal\|full` | 指定 agent 文件与内容详略 |
| `bds init --agents-template <文件>` / `--skip-agents` | 自定义模板 / 不生成 |
| `bds where` | 打印 `.bdsharp` 路径（`--json` 附带 `database`） |
| `bds info` | 状态目录、数据库、后端、前缀、issue 数量 |
| `bds context` | 后端身份：`bd_version`、`beads_dir`、`bdsharp_dir`、`database`、`backend`、`dolt_mode`、`user` 等 |
| `bds doctor` | 工作区健康检查 |
| `bds version` / `--version` | 形如 `bds 0.1.0 (bd 1.3 compatible, sqlite backend)` |

### Issue

| 命令 | 说明 |
| --- | --- |
| `bds create [标题]` | `-t -p -d --design --acceptance --notes --assignee --owner --parent --id --labels --deps --due --defer -e --external-ref --spec-id --status --metadata --body-file --design-file --stdin --silent --dry-run --ephemeral --no-inherit-labels` |
| `bds q [标题]` | 快速创建，只打印新 id |
| `bds update <id...>` | `--title --status -p -t -a -d --design --acceptance --notes --append-notes --add-label --remove-label --due --defer -e --parent --external-ref --spec-id --owner --metadata --claim --unclaim --pinned --no-pinned -r/--reason` |
| `bds close <id...> [-r 原因]` | 写入 `closed_at`、`close_reason`、`closed_by_session` |
| `bds reopen <id...>` | 清空关闭字段，回到 `open` |
| `bds delete <id...>` | 删除 issue 及其依赖、标签、评论 |
| `bds defer <id...> [--until 表达式] [-r 原因]` | 状态转 `deferred`，写入 `defer_until` |
| `bds undefer <id...>` | 回到 `open`，清空 `defer_until` |
| `bds claim <id...>` / `bds unclaim <id...>` | 认领（assignee=actor）/ 取消认领 |
| `bds show <id...>` | `--long --include-comments --id <ids> --current` |
| `bds history <id> [-n 条数]` | 历史修订，最新在前 |
| `bds stale [-d 天数]` | 超过 N 天未更新（默认 30） |
| `bds orphans` / `bds lint` | 孤儿扫描 / 模板章节缺失检查 |

### 查询

| 命令 | 说明 |
| --- | --- |
| `bds list` | `--all -s -t --exclude-type -l --label-any --exclude-label --no-labels -a --no-assignee -p --priority-min --priority-max --parent --no-parent --id --title --desc-contains --notes-contains --empty-description --external-ref --has-metadata-key --created-after/-before --updated-after/-before --closed-after/-before --deferred --overdue --pinned --no-pinned --ready --include-ephemeral --include-templates --sort --reverse -n --offset --long` |
| `bds ready` | `-a -l -n -p -s/--sort priority\|hybrid\|oldest -t -u` |
| `bds blocked` | `-l -n` |
| `bds search <文本>` | `-s -t -l -a -p --priority-min/-max --desc-contains --created-after --sort -r -n` |
| `bds children <父id>` | 包含已关闭子项（`--pretty` 接受但忽略） |
| `bds count` | `-s -t -l -a -p` 以及 `--by-status --by-priority --by-type --by-assignee --by-label` |
| `bds status` / `bds stats` | 各状态计数、ready 数、平均交付时长 |
| `bds types` / `bds statuses` | 词汇表，含 `status.custom` / `types.custom` |
| `bds prime` | 给 agent 的实时工作流上下文（ready 列表 + 命令速查） |

就绪判定：状态为 `open`、没有被延后到未来、且没有任何未完成的 `blocks` / `conditional-blocks` / `waits-for` 边指向它。
阻塞判定：状态是 `blocked`，或存在上述未完成边。`related`、`discovered-from`、`parent-child`、`tracks` 等
不会造成阻塞。

### 依赖

```bash
bds dep add <被阻塞id> <阻塞者id> [--type blocks]
bds dep add <被阻塞id> --blocked-by <阻塞者id>
bds dep add <阻塞者id> --blocks <被阻塞id>          # 方向相反
bds dep add --file deps.jsonl                      # 每行 {"from":"a","to":"b"}
bds dep remove <被阻塞id> <阻塞者id> [--type blocks]
bds dep list <id...> [--direction down|up] [--type 类型]
bds dep tree <id>
bds dep cycles                                     # 有环时退出码 1
bds dep relate <a> <b> / bds dep unrelate <a> <b>  # 双向 related
```

类型：`blocks`、`parent-child`、`conditional-blocks`、`waits-for`、`related`、`discovered-from`、`relates-to`、
`duplicates`、`supersedes`、`tracks`、`until`、`caused-by`、`validates`（含 bd 枚举里的其余取值）。
会形成环的阻塞边会被拒绝，退出码 1。

### 评论、备注、标签

| 命令 | 说明 |
| --- | --- |
| `bds comment <id> <文本...>` | 支持 `--stdin`、`-f <文件>` |
| `bds comments <id>` / `bds comments add <id> <文本...>` | 列表 / 添加 |
| `bds note <id> <文本...>` | 追加到 `notes`（换行分隔，不覆盖原内容） |
| `bds label add <ids> <标签...>` / `remove` | id 支持逗号分隔 |
| `bds label list <id>` / `list-all` / `propagate <父id> <标签>` | 查看 / 复制到子项 |
| `bds tag <id> <标签>` | 打单个标签的简写 |

### 图

```bash
bds graph [id]              # 文本树；不带 id 时输出平铺列表
bds graph --dot [id]        # Graphviz DOT
bds graph --html [id]       # 自包含 HTML（内嵌 DOT）
bds graph --all             # 含已关闭
bds graph check             # 环检查，有环退出码 1
```

### 数据与配置

| 命令 | 说明 |
| --- | --- |
| `bds export [-o 文件]` | JSONL 输出到 stdout 或文件 |
| `bds import [文件\|-] [-i 文件] [--dry-run]` | 导入（存在则更新），含标签、依赖、评论 |
| `bds sync --flush-only` | 写出 `.bdsharp/issues.jsonl` |
| `bds sync --status` | 导出状态（`jsonl`、`exists`、`issues`、`flushed_at`） |
| `bds events tail [--since seq] [-n 条数]` | JSON Lines 事件流 |
| `bds events export` | 全量事件 |
| `bds config get\|set\|unset\|list\|show\|set-many` | `server`、`api-key`、`project`、`agents-file` 落在 `config.yaml`，其余存库 |
| `bds sql "<SELECT ...>"` | 只读 SQL（`SELECT`/`WITH`/`PRAGMA`），仅嵌入式后端 |
| `bds schema` | 静态 bd 兼容 JSON Schema |

### Agent 说明与规则

| 命令 | 说明 |
| --- | --- |
| `bds onboard [--full] [--json]` | 打印托管块（`file`、`profile`、`content`） |
| `bds setup [recipe]` | 把块写进编辑器文件 |
| `bds setup --list` / `--print` / `-o 路径` / `--check` / `--remove` | 查看、预览、自定义路径、校验、卸载 |
| `bds codebuddy`（别名 `bds rule`） | 写入 `.codebuddy/rules/bds.mdc`（带 YAML frontmatter） |

recipe：`agents`（AGENTS.md）、`claude`、`gemini`、`copilot`、`cursor`、`windsurf`、`aider`、`codebuddy`。

### 兼容桩

| 命令 | 行为 |
| --- | --- |
| `bds gate list` | 返回 `{"gates":[]}`；`gate resolve` 报不支持（退出码 2） |
| `bds mol list\|show\|progress\|wisp\|stale` | 返回结构正确的空结果 |
| `bds dolt status` | 返回 `{"mode":"embedded","server_running":false,…}`；`dolt push/pull` 报不支持 |
| `bds serve` | 提示改用 `bds-server`（退出码 2） |

## 7. JSON 输出契约

- 列表类命令包一层：`{"issues":[...]}`；`show`、`search`、`comments`、`dep list`、`history`、`types`、`statuses`
  直接返回数组（或 bd 自己的外层结构）。
- 字段名与 bd 一致：`id`、`title`、`description`、`design`、`acceptance_criteria`、`notes`、`status`、`priority`、
  `issue_type`、`is_blocked`、`assignee`、`created_at`、`updated_at`、`labels`、`dependencies`、`comments` 等。
- 未设置的可选字段直接省略（`closed_at`、`started_at`、`due_at`、`comments` 等）。时间戳是 RFC3339 UTC，毫秒精度
  （`2026-12-08T04:31:47.127Z`）。
- `is_blocked` 读取时计算，不落库。
- 其它外层结构：`{"count":N}` / `{"count":N,"groups":[{"key","count"}]}`（count）、`{"summary":{…}}`（status）、
  `{"rows":[…]}`（sql）、`{"recipe","path","description","installed"}`（setup/codebuddy）。

```json
{"issues":[{"id":"bd-1a2b3c","title":"Fix login flow","status":"open","priority":1,
  "issue_type":"bug","is_blocked":true,"labels":["backend"],
  "dependencies":[{"issue_id":"bd-2b3c4d","depends_on_id":"bd-1a2b3c","type":"blocks"}],
  "created_at":"2026-12-08T04:31:47.127Z","updated_at":"2026-12-08T04:31:47.127Z"}]}
```

## 8. 远程模式

一个服务器可以托管任意多个项目，而**所有项目共用同一个 SQLite 文件**：`--root` 下的 `bds.db`（可用
`--db-file <路径>` 改位置）。每张表都带 `project` 列，因此两个项目即使用相同的 issue id 也不会互相覆盖。
项目仍然拥有 `<root>/<项目>/.bdsharp/` 目录存放 `config.yaml`、`metadata.json` 与 `issues.jsonl` 导出，
但不再有自己的数据库文件。项目既从这些目录（只扫描一层）发现，也从 `bds.db` 里已存在的租户发现，所以删掉目录
不会丢数据；未加 `--no-create` 时，访问不存在的项目会在服务端按需创建。`--db 名字=路径` 用于把单个项目留在
自己的文件里；仍残留旧 `.bdsharp/bdsharp.db` 的项目会在下次启动时并入共享库（旧文件改名为
`bdsharp.db.imported`）。

```bash
bds-server --root D:/work --port 8787 --user alice:s3cret
```

| 端点 | 用途 |
| --- | --- |
| `GET /health` | 存活探测（返回 `ok`） |
| `GET /v1/context` | 服务器身份、当前登录账号、鉴权模式、可见项目 |
| `GET /v1/projects` | 项目名 → 数据库路径（按账号过滤；所有项目共享 `bds.db`） |
| `POST /v1/rpc` | CLI 使用的唯一 RPC 入口 |

服务端参数：

| 参数 | 含义 |
| --- | --- |
| `--root <目录>` | 存放项目的目录（其下每个子目录含 `.bdsharp/`） |
| `--port` / `--host` / `--url` | 监听地址（默认 `http://127.0.0.1:8787`）；`--host '*'` 或 `0.0.0.0` 监听所有网卡，`--url http://*:8787` 一次指定两者 |
| `--db-file <路径>` | 所有项目共用的数据库（默认 `<root>/bds.db`） |
| `--db 名字=路径` | 让单个项目留在自己的数据库文件里（可重复） |
| `--user 账号:密码[:项目1,项目2]` | 创建或重置账号；可选的项目列表限定其可见范围 |
| `--remove-user <账号>` | 删除账号 |
| `--users-file <路径>` | 凭据文件（默认 `<root>/users.json`） |
| `--api-key <key>` | 同时接受 `X-Api-Key` 内的该值（服务令牌） |
| `--no-create` | 不按需创建未知项目 |

### 账号与鉴权

凭据以 PBKDF2-SHA256 存进 `users.json`（21 万次迭代、每个账号独立的 16 字节盐、32 字节哈希），明文密码不会落盘。
客户端使用 **HTTP Basic** 鉴权——这与 Dolt/bd 远端的方式一致，因此也支持把凭据写在 URL 里：

```bash
bds list --server http://alice:s3cret@127.0.0.1:8787 --project myrepo
```

规则：

- **没有配置账号** → 服务器处于开放模式（单人开发），启动时会打印警告。
- **配置了账号** → 除 `/health` 外每个端点都要求 `Authorization: Basic`；缺失或错误返回 401，并带
  `WWW-Authenticate: Basic realm="bds-server"`。
- 每个账号带一个可选的项目列表：`*`（默认）表示全部项目；否则访问列表外的项目返回 403 `forbidden`。
  `GET /v1/projects` 只列出该账号可用的项目。
- `--api-key` 仍可作为脚本用的服务令牌（`X-Api-Key`），且不受项目列表限制。

### 客户端配置

```bash
# 单次执行时显式给凭据
bds list --server http://127.0.0.1:8787 --user alice --password s3cret --project myrepo

# 永久写入：init 把 server / user / password / project 一次写好并立即校验
bds init --server http://127.0.0.1:8787 --user alice --password s3cret --project myrepo

# 也可以逐项设置
bds config set server http://127.0.0.1:8787
bds config set user alice
bds config set password s3cret
bds config set project myrepo
```

远程模式下的 `init` 会调用 `store.ensure`：服务器若没有该项目会立即创建，密码错误则当场失败。配置是先写入
`.bdsharp/config.yaml` 再校验的，所以密码错了也留下一个可以用 `bds config set password ...` 修好的工作区。
`bds context` 会显示解析后的账号、项目与后端；`bds config list` 把密码显示为 `***`。

RPC 操作：`store.ensure`、`meta.get/set`、`config.get/set/remove/all`、`issue.get/query/count/insert/update/
delete/exists/ids`、`dep.query/insert/remove`、`label.get/add/remove/set/all`、`comment.get/add`、
`event.append/query/head`、`history.append/query`。

## 9. Agent 说明与 CodeBuddy 规则

文本只有一个来源（`src/BeadSharp.Core/Agents/AgentInstructions.cs`），写入时用标记块包住，因此重复执行只刷新块内内容：

```
<!-- bds-agent-instructions-v1 -->
…
<!-- end-bds-agent-instructions -->
```

`bds codebuddy` 把同样的内容按 CodeBuddy 规则格式写到 `.codebuddy/rules/bds.mdc`（YAML frontmatter + 托管块）：

```mdc
---
description: BeadSharp (bds) 任务追踪与依赖管理规范
alwaysApply: true
enabled: true
updatedAt: 2026-12-08T13:07:42.739+08:00
provider: 
---
```

`updatedAt` 只在块内容真的变化时才刷新，重复执行是无操作。`--remove` 在文件只剩 frontmatter 时会连文件一起删除。

## 10. 编辑器与看板集成

VSCode 扩展「Beads Dashboard — Kanban & Roadmap」通过调用 `bd` 并只读 `--json` 工作：

```jsonc
{
  "beadsDashboard.bdPath": "D:/tools/dist/cli/bds.exe",
  "beadsDashboard.pollIntervalSeconds": 5
}
```

它会用到的调用，BeadSharp 全部支持：`context`、`statuses`、`types`、`stats`、
`list --flat --all --limit N`、`list --flat --all --sort updated --limit 1`、`ready`、`blocked`、`gate list`、
`show <id> --long`、`search <文本> --status all --limit N`、`history <id> --limit N`、
`config get events-journal`、`events tail --since <seq> --limit N`，以及写操作 `create --silent`、
`update --status/--priority/--assignee/--due/--estimate/--claim/--append-notes/--add-label/--remove-label`、
`close`、`reopen`、`defer`、`undefer`、`comment`、`dep add --type`、`dep remove`。

该扩展靠工作区里的 `.beads` 目录识别项目，而 BeadSharp 不创建它。若需要被识别，建一个目录联接即可
（`New-Item -ItemType Junction -Path .\.beads -Target .\.bdsharp`），不会复制数据。

## 11. 存储与表结构

每个工作区一个 SQLite 库，WAL 模式，写操作使用 `BEGIN IMMEDIATE`。

| 表 | 用途 |
| --- | --- |
| `issues` | 每条 issue 一行；`is_blocked` 读取时计算 |
| `dependencies` | 主键 `(issue_id, depends_on_id, type)` |
| `labels`、`comments` | 规范化子表 |
| `events` | 追加日志，`seq` 单调递增，支撑 `events tail` |
| `issue_history` | 每次变更的 JSON 快照，支撑 `history` |
| `meta`、`config` | 前缀、schema 版本、设置 |

`bd_events_seq` 是视图（`id`、`next_seq`），便于用 SQL 探测游标的客户端。

BeadSharp 拒绝打开不是自己创建的数据库：探测是只读的，缺少 `meta` 表就直接报错，绝不迁移。数据迁移用
`bd export` + `bds import`。

## 12. 与 bd 的兼容性对照

| 领域 | 状态 |
| --- | --- |
| issue、依赖、ready/blocked、标签、评论、历史、事件、JSONL | 原生实现 |
| `--json` 结构、`schema`、`types`、`statuses`、`context`、`prime` | 原生实现 |
| `onboard`、`setup <recipe>`、CodeBuddy 规则 | 原生实现（仿 bd 的 BeadSharp 扩展） |
| `gate list`、`mol *` | 空结果桩 |
| `dolt status`、`dolt commit` | 报告为 embedded / 无操作 |
| `dolt push/pull`、`gate resolve`、`mol` 写操作 | 不支持（退出码 2） |
| `serve` | 指向 `bds-server` |
| Dolt 合并、worktree、联邦、wisp | 设计上不实现 |
| `compact`、`gc`、`prune`、`backup`、`restore`、`diff`、`rename-prefix` | 未实现 |
| Jira / Linear / GitHub / GitLab / Azure DevOps 集成 | 未实现 |

## 13. 退出码与错误

| 码 | 含义 |
| --- | --- |
| `0` | 成功 |
| `1` | 运行期失败：找不到、已存在冲突、依赖成环、只读违规、外来数据库、`--check` 未安装、`dep cycles`/`graph check` 发现环 |
| `2` | 用法错误：未知命令、缺少/非法参数、未知参数取值、不支持的操作 |

错误统一走 stderr，格式 `Error: <消息>`。像 `dep cycles`、`graph check`、`--check` 这类「报告结果」而非「执行失败」的命令，
会把结果写到 stdout，同时仍然返回非零退出码。

## 14. 环境变量

| 变量 | 作用 |
| --- | --- |
| `BDSHARP_DIR` | 直接把某个目录当作 `.bdsharp` |
| `BEADS_DIR` | 上一项的兼容别名 |
| `BEADS_SERVER` | 覆盖服务器地址 |
| `BEADS_API_KEY` | 客户端与 `bds-server` 共用的服务令牌 |
| `BEADS_PROJECT` | 覆盖项目名 |
| `BDSHARP_USER` / `BEADS_USER` | 覆盖账号名（优先于 `config.yaml`） |
| `BDSHARP_PASSWORD` / `BEADS_PASSWORD` | 覆盖密码（优先于 `config.yaml`） |
| `BEADS_ACTOR` | 审计署名 |

## 15. 开发约定

- 所有行为放在 `src/BeadSharp.Core`；CLI 与 server 只是薄壳。逻辑写进 `BeadService`、`IStore` 或 `StoreRpc`，
  不要写进命令处理函数。
- AOT 是硬约束：禁止反射，只能用源生成 JSON。新增可序列化类型必须登记到 `BeadJsonContext`，否则能编译通过、
  但在 AOT 产物里运行时失败。
- `tests/BeadSharp.Tests` 覆盖 JSON 契约、依赖语义、工作区结构，以及 agent/规则生成器。发布前跑 `dotnet test`。

## 16. 故障排查

| 现象 | 原因 / 处理 |
| --- | --- |
| `LNK1181: cannot open input file 'advapi32.lib'` | `LIB` 没有包含 Windows SDK 的 `ucrt` / `um` x64 目录 |
| `not a BeadSharp workspace (no .bdsharp directory found)` | 先 `bds init`，或用 `-C <目录>` / `--db <路径>` |
| `exists but is not a BeadSharp database (no 'meta' table)` | 指向了 bd/Dolt 或其它 SQLite 文件；换 `--db` 或先导入 |
| `read-only mode: write operations are blocked` | 带了 `--readonly` |
| `dependency would create a cycle` | 先删掉反向的那条边（`bds dep remove`） |
| `cannot reach BeadSharp server at …` | `bds-server` 未启动、`--server` 或端口不对 |
| `authentication required (username/password or api key)` | 服务器已配置账号而请求没带凭据；用 `--user/--password` 或 `bds config set user/password` |
| `user 'x' may not access project 'y'` | 该账号的项目列表里没有它；在服务器上用 `--user x:pw:y,z` 放开 |
| `unknown project 'x'` | 带了 `--no-create` 且 `--root` 下没有该项目；查 `GET /v1/projects` |
