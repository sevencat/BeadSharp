# BeadSharp

A slim, NativeAOT-compiled reimplementation of [beads](https://github.com/steveyegge/beads) (`bd`) that keeps the
parts agents and editors actually use: dependency-aware issues, `ready`/`blocked` queries, and the `--json` output
shapes that existing dashboards already parse.

Full bilingual reference (every command, flag, JSON envelope, exit code, troubleshooting):
[docs/GUIDE.md](docs/GUIDE.md) — 中英文完整说明。

Design constraints, in order:

1. **No merge machinery.** There is no Dolt layer, no three-way merge, no conflict resolution. One writer at a time
   is assumed. History is an append-only log inside the same SQLite file.
2. **Two backends, one contract.** The CLI runs against a local SQLite file (embedded) or against `bds-server`
   (HTTP). The server is itself SQLite-backed; the wire protocol is a single JSON RPC endpoint.
3. **AOT everywhere.** Both executables publish with `PublishAot`, use source-generated JSON, and talk to SQLite
   through a small hand-written P/Invoke binding instead of a reflection-based ORM.
4. **CLI compatibility over feature completeness.** Anything a VSCode Beads dashboard calls keeps working; exotic
   subsystems (molecules, gates, federation, Dolt remotes) return well-formed empty answers instead of failing.
5. **Its own state directory.** BeadSharp uses `.bdsharp/`, never bd's `.beads/`, so a repository can carry both
   tools side by side without either touching the other's data.

## Layout

```
src/BeadSharp.Core      domain model, services, SQLite store, HTTP store, RPC dispatcher
src/BeadSharp.Cli       `bds` — the bd-compatible command line
src/BeadSharp.Server    `bds-server` — Minimal API hosting the RPC endpoint
tests/BeadSharp.Tests   xunit coverage for lifecycle, dependencies, JSON contract, RPC
docs/GUIDE.md           bilingual reference: every command, flag, envelope, exit code
```

## Build

```bash
dotnet build BeadSharp.slnx
dotnet test tests/BeadSharp.Tests
```

Release (NativeAOT):

```bash
# Requires MSVC + a Windows SDK (advapi32.lib, ucrt). Point LIB at both when the SDK
# is installed outside the default location, otherwise link.exe cannot find the libs.
export LIB="E:/program/vs/VC/Tools/MSVC/14.52.37025/lib/x64;E:/Windows Kits/10/Lib/10.0.26100.0/ucrt/x64;E:/Windows Kits/10/Lib/10.0.26100.0/um/x64"

dotnet publish src/BeadSharp.Cli/BeadSharp.Cli.csproj -c Release -r win-x64 -o dist/cli
dotnet publish src/BeadSharp.Server/BeadSharp.Server.csproj -c Release -r win-x64 -o dist/server
```

Output is `bds.exe` (~6 MB) plus `e_sqlite3.dll`, and `bds-server.exe` (~9 MB) plus the same native
library.

## Quick start

```bash
bds init                     # creates .bdsharp/ (metadata.json, config.yaml, bdsharp.db, issues.jsonl)
bds create "Fix login flow" -t bug -p 1 -d "session cookie is dropped"
bds create "Epic: auth rework" -t epic
bds create "Child task" --parent bd-1a2b3c
bds ready                    # open, unblocked, not deferred — highest priority first
bds dep add bd-2b3c4d bd-1a2b3c   # "blocked" depends on "blocker"
bds blocked
bds update bd-2b3c4d --claim     # assignee = actor, status = in_progress
bds close bd-1a2b3c --reason "shipped"
bds sync --flush-only        # write .bdsharp/issues.jsonl
```

Global flags mirror `bd`: `--json`, `--db <path>`, `-C/--directory`, `--actor`, `--readonly`, `-q`, `-v`.

## Command coverage

| Area | Commands |
| --- | --- |
| Issues | `init`, `create`/`new`, `q`, `update`, `close`, `reopen`, `delete`, `defer`, `undefer`, `claim`, `unclaim` |
| Queries | `list`, `show`, `ready`, `blocked`, `search`, `children`, `count`, `status`/`stats`, `history`, `stale`, `orphans`, `lint` |
| Graph | `dep add|remove|list|tree|cycles|relate|unrelate`, `graph` (text/DOT/HTML) |
| Metadata | `comment`, `comments [add]`, `note`, `label add|remove|list|list-all|propagate`, `tag` |
| Data | `export`, `import`, `sync [--flush-only|--status]`, `events tail|export`, `sql`, `config get|set|unset|list` |
| Identity | `context`, `where`, `info`, `schema`, `types`, `statuses`, `prime`, `doctor`, `version` |
| Agents | `onboard`, `setup [recipe]`, `codebuddy`/`rule`, `init --agents-file/--agents-profile/--skip-agents` |

Deliberately stubbed so clients degrade instead of breaking:

- `gate list` → `{"gates":[]}`; `gate resolve` reports unsupported.
- `mol list|show|progress|wisp|stale` → empty results.
- `dolt status` → `{"mode":"embedded","server_running":false,...}`; `dolt push|pull` unsupported.
- `sync` exports JSONL only — there is no remote Dolt to push to.
- `serve` prints a pointer to `bds-server`.

Not implemented by design: merge/sync conflicts, worktrees, federation, wisps, Jira/Linear/GitHub integrations,
`compact`/`gc`/`prune` maintenance, progress comments on import.

## Agent instructions (AGENTS.md)

`bds` can generate the block agents read at session start, the same way `bd onboard` does:

```bash
bds onboard                  # print the short snippet (pointer to 'bds prime')
bds onboard --full           # print the complete command reference
bds onboard --json           # {"file","profile","content"}

bds setup                    # write the block into AGENTS.md (default recipe)
bds setup claude             # CLAUDE.md
bds setup cursor             # .cursor/rules/bds.mdc
bds setup --list             # recipes + installed state
bds setup --print            # print template, write nothing
bds setup -o docs/HINTS.md   # custom path
bds setup --check            # exit 1 when the block is missing
bds setup --remove           # strip the block

bds codebuddy                # write .codebuddy/rules/bds.mdc (alias: bds rule)
bds codebuddy --print        # print the full .mdc, write nothing
bds codebuddy --check        # exit 1 when the rule is missing
bds codebuddy --remove       # remove the rule
bds codebuddy --path x.mdc   # custom file
```

`bds codebuddy` writes the CodeBuddy rule format used by the hand-written rules under
`.codebuddy/rules/`: a YAML frontmatter header (`description`, `alwaysApply: true`, `enabled: true`,
`updatedAt`, `provider`) followed by the managed block, so editors that read those rules pick it up
automatically. `updatedAt` is refreshed only when the block actually changes, so re-running is a no-op;
`--remove` deletes the file when nothing but the header is left. `bds setup codebuddy` does the same.

`bds init` writes the agent block automatically, so a fresh workspace is ready for agents:

```bash
bds init                       # creates .bdsharp/ + AGENTS.md
bds init --agents-file docs/AGENTS.md --agents-profile full
bds init --skip-agents         # no agent file
```

The text lives between `<!-- bds-agent-instructions-v1 -->` and
`<!-- end-bds-agent-instructions -->`. Re-running any of these commands replaces only that
region, so hand-written content above and below survives; `--remove` deletes the file when the
block was all it held. Recipes: `agents`, `claude`, `gemini`, `copilot`, `cursor`, `windsurf`, `aider`,
`codebuddy`.
`init --agents-file` is remembered in `.bdsharp/config.yaml` (`agents-file`), which is also
readable via `bds config get agents-file`.

## JSON compatibility

`--json` output follows the `bd` schema so dashboards keep working:

```json
{"issues":[{"id":"bd-1a2b3c","title":"Fix login flow","status":"open","priority":1,
  "issue_type":"bug","is_blocked":true,"labels":["backend"],
  "dependencies":[{"issue_id":"bd-2b3c4d","depends_on_id":"bd-1a2b3c","type":"blocks"}],
  "created_at":"2026-12-08T04:31:47.127Z","updated_at":"2026-12-08T04:31:47.127Z"}]}
```

- List commands wrap rows in `{"issues":[...]}`; `search`, `show`, `comments` return bare arrays (as `bd` does).
- Timestamps are RFC3339 UTC with milliseconds; unset optional fields are omitted.
- `bd schema` output is reproduced by `bds schema`.

`issues.jsonl` is written by `sync --flush-only` and read by `import`; every exported line is a full issue
including labels, dependencies and comments.

## Remote mode

Endpoints: `GET /health`, `GET /v1/context` (server identity, authenticated user, visible projects),
`GET /v1/projects` (name → database path, filtered by the account), `POST /v1/rpc` (the only endpoint the CLI uses,
`Authorization: Basic` + `X-BeadSharp-Project`).

One `bds-server` can host any number of projects, and **all of them share one SQLite file**, `bds.db` under
`--root` (override with `--db-file <path>`): every table carries a `project` column, so two projects may even use the
same issue ids without colliding. A project still owns `<root>/<project>/.bdsharp/` for its `config.yaml`,
`metadata.json` and the `issues.jsonl` export, but no database of its own. Projects are discovered from that
directory (scanned one level deep) and from the tenants already present in `bds.db`, so deleting a project directory
does not lose its issues; unknown projects are created on demand unless `--no-create` is given. `--db name=path`
keeps one project in a file of its own, and a project that still has an old `.bdsharp/bdsharp.db` is folded into the
shared file on the next start (the old file is renamed `bdsharp.db.imported`).

Start it with accounts:

```bash
bds-server --root D:/work --port 8787 --user alice:s3cret
# repeat --user for more accounts; --user bob:pw:alpha,beta limits bob to those projects
# --remove-user <name> deletes one; --users-file <path> moves users.json (default <root>/users.json)
```

Passwords are never stored in clear: they are PBKDF2-SHA256 hashed (210k iterations, per-user salt) in
`users.json`. Clients authenticate with HTTP Basic, which is what Dolt/bd remotes use, so the familiar URL form works
too.

```bash
# one-shot, with a project the server has never seen
bds list --server http://alice:s3cret@127.0.0.1:8787 --project myrepo

# permanent workspace settings (recommended: `init` writes all of them at once)
bds init --server http://127.0.0.1:8787 --user alice --password s3cret --project myrepo

# or after the fact
bds config set server http://127.0.0.1:8787
bds config set user alice
bds config set password s3cret
bds config set project myrepo
```

`bds init` in remote mode verifies the account and asks the server to create the project, then prints the resolved
`server`, `project` and `user`. Credentials are written before the check, so a wrong password leaves a workspace you
can repair with `bds config set password ...`.

`server`, `api-key`, `project`, `user` and `password` are the only keys stored in `.bdsharp/config.yaml` (they must be
readable before a connection exists); everything else lives in the database. `bds config list` masks the password as
`***`; `bds config get password` prints it. Environment overrides: `BEADS_SERVER`, `BEADS_API_KEY`, `BEADS_PROJECT`,
`BDSHARP_USER`/`BDSHARP_PASSWORD` (legacy `BEADS_USER`/`BEADS_PASSWORD`), `BDSHARP_DIR` (legacy `BEADS_DIR`),
`BEADS_ACTOR`.

Without any `--user` the server is open (single-user dev mode) and prints a warning; `--api-key` still works as an
optional service token for scripts.

### Ports and listening address

There is no config file for the port — the server binds whatever the command line says, in this order:

1. `--url <url>` — the full listen address, overrides `--host`/`--port`:
   `bds-server --root D:/work --url http://*:8787`
2. `--port <port>` (and optionally `--host <host>`) — combined into `http://{host}:{port}`
3. Neither given — `127.0.0.1:8787`

```bash
bds-server --root D:/work --port 8787 --user alice:s3cret   # loopback only (default host)
bds-server --root D:/work --host '*' --port 8787            # every interface: *:8787
bds-server --root D:/work --host 0.0.0.0 --port 8787        # same, IP form
bds-server --root D:/work --url http://*:8787               # same, as one URL
```

To listen on `*:8787`, pass `--host '*'` (or `0.0.0.0`, or `--url http://*:8787`) — `*` and `+` are Kestrel
wildcards and bind both IPv4 and IPv6 (`[::]:8787`). The startup banner keeps the literal listen URL and prints a
browsable one next to it:

```
bds-server 0.1.0 listening on http://*:8787
  root:  D:\work
  db:    D:\work\bds.db
  users: 1 (D:\work\users.json)
  ui:    http://localhost:8787/ui
  note:  listening on every interface; reachable from the LAN as http://<host-ip>:8787/ui
```

Reaching it from another machine needs three things: the wildcard bind above, a firewall rule allowing inbound
TCP 8787 (Windows asks the first time `bds-server` binds a non-loopback address), and credentials — `--user` must be
present, because a server without accounts accepts every request from anyone who can reach the port. Windows may
also prompt once for a private-network exception; allow it for the network the client sits on.

```powershell
# optional, when Windows did not add the rule automatically (admin shell)
New-NetFirewallRule -DisplayName "bds-server 8787" -Direction Inbound -Protocol TCP -LocalPort 8787 -Action Allow
```

Clients then use the machine's LAN address instead of `127.0.0.1`:

```bash
bds list --server http://alice:s3cret@192.168.1.20:8787 --project myrepo
```

The URL is passed straight to Kestrel (`app.Run(options.Url)`), so `ASPNETCORE_URLS` does not apply. Clients never
store a bare port; they store the whole URL — `--server http://host:port` for one call, the `server:` key in
`.bdsharp/config.yaml` for a workspace, or `BEADS_SERVER` (which wins over both).

### Where the accounts live

Login credentials (CLI Basic auth and the web console share them) are in the server's users file,
`<--root>/users.json` unless `--users-file` moves it. It holds only PBKDF2-SHA256 material, never the password:

```json
{"version":1,"users":[{"username":"alice","salt":"…","hash":"…","iterations":210000,"projects":["*"]}]}
```

`--user name:password` creates or resets an entry, `--remove-user name` deletes one, and removing every account puts
the server back into open (no-login) mode. The web console never keeps the password either: it trades it once for an
HMAC-signed `bds_session` cookie at `POST /v1/session`, and the signing key is per process, so restarting the server
logs everyone out. Client-side copies of the credentials (`.bdsharp/config.yaml`) are the only place a clear password
is ever written, and that file belongs to the client, not the server.

## Switching between local and remote mode

A workspace is remote exactly when `.bdsharp/config.yaml` has a `server:` key; remove that key and the same
directory is local again. The two modes use separate stores, so switching never moves, merges or deletes data:
while remote, an existing `.bdsharp/bdsharp.db` is simply left alone, and switching back picks it up as it was.
`bds context` shows which side is active (`backend: sqlite` vs `backend: server`).

### Local → remote

```bash
# start the server somewhere reachable
bds-server --root D:/work --port 8787 --user alice:s3cret

# point the workspace at it; credentials in the URL are split into user/password
bds config set server http://alice:s3cret@127.0.0.1:8787
bds config set project myrepo        # optional; defaults to the directory name
bds context                          # backend: server
```

On an existing workspace, `bds init --server http://alice:s3cret@127.0.0.1:8787 --project myrepo` does the same in
one step: it reuses `.bdsharp/`, keeps `bdsharp.db` on disk and rewrites `config.yaml`.

Put the credentials in the `server` value, or set `user` and `password` **before** `server`: every command in remote
mode opens the connection first, so a `server` without valid credentials leaves the workspace unusable until they
are supplied.

### Remote → local

```bash
bds config unset server
bds config unset user        # optional cleanup; unused while no server is configured
bds config unset password
bds context                  # backend: sqlite
```

Only `.bdsharp/config.yaml` changes. `bdsharp.db`, `issues.jsonl` and `metadata.json` stay where they are, so the
local database you had before the switch is exactly what you get back.

### Moving issues across

```bash
bds export -o remote.jsonl   # while remote
bds config unset server      # back to local
bds import remote.jsonl      # merges into bdsharp.db
```

`export`/`import` speak JSONL, so the same file also feeds `bd import` if you ever migrate the other way.

### When the server is down or the password is wrong

Connection keys (`server`, `api-key`, `project`, `user`, `password`) are read from and written to
`.bdsharp/config.yaml` directly, so `bds config get|set|unset|list` keep working with the server unreachable —
that is how a broken workspace is pointed back at its local database. Every other command fails with
`authentication required` until the credentials are right. As a last resort, delete the `server:` line from
`.bdsharp/config.yaml` by hand.

Environment variables win over `config.yaml`: if `BEADS_SERVER` is exported, `bds config unset server` will not
bring the workspace back to local — unset the variable too.

## bds server admin (`/ui`)

`bds-server` ships a browser console built with Vue 3 + Quasar: task tree on the left, the selected issue on the
right (description, change history, design, acceptance criteria, parent, dependencies, comments) plus create /
close / reopen / archive / delete. It is **one gzip'd `index.html` embedded in the assembly** — nothing to copy next
to `bds-server.exe`, no static file directory, no separate process.

```bash
bds-server --root D:/work --port 8787 --user alice:s3cret
# then open http://127.0.0.1:8787/ui  (http://127.0.0.1:8787/ redirects there)

bds-server --root D:/work --host '*' --port 8787 --user alice:s3cret
# every interface: open http://<host-ip>:8787/ui from any machine on the network
```

The console rides on the same listener as the API — there is no second port to open. Whatever you pass to
`--host`/`--port`/`--url` (see [Ports and listening address](#ports-and-listening-address)) is also where `/ui`
lives; `*:8787` exposes the page to the LAN, `127.0.0.1:8787` keeps it local.

**Login uses the same accounts as the CLI.** The page posts the username/password once to `POST /v1/session`, which
verifies them against `users.json` (the same PBKDF2 store `bds-server --user` writes) and answers with an
HMAC-signed `bds_session` cookie (`HttpOnly`, `SameSite=Lax`, 12 h). The password never reaches the browser's
storage, and HTTP Basic / `X-Api-Key` keep working for `bds` and scripts. The cookie is signed with a per-process
key, so restarting `bds-server` logs everyone out.

- Without any `--user`, the server is open (single-user dev mode) exactly as before: no login form is shown.
- An account's project allow-list applies to the console too — it only lists and resolves the projects that account
  may use.
- Everything the console does is a normal store write, so `bds` sees the change immediately (and `events`/`history`
  stay consistent); it never touches `.bdsharp/` directly.
- Endpoints behind the cookie: `GET/POST/DELETE /v1/session`, `GET /v1/ui/projects`, `GET /v1/ui/board`,
  `GET /v1/ui/issue/{id}`, `POST /v1/ui/issues`, `POST /v1/ui/issue/{id}/comment|close|reopen|archive`,
  `DELETE /v1/ui/issue/{id}`.

### Building the page

The console lives in `src/BeadSharp.Server/ui` (Vite + Quasar, single-file output):

```bash
cd src/BeadSharp.Server/ui
npm install
npm run build      # vite build + gzip -> ../WebUI/index.html.gz (embedded by the csproj)
```

`dotnet build src/BeadSharp.Server` picks up `WebUI/index.html.gz` through an `EmbeddedResource` entry
(`BeadSharp.Server.WebUI.index.html.gz`); when the file is missing the server still runs and `/ui` answers 404 with
a hint to run the build. For live development, `npm run dev` serves the page on port 5181 and proxies `/v1` to a
running `bds-server` (`BDS_BACKEND`, default `http://127.0.0.1:8787`); point it elsewhere when the server listens on
another port:

```bash
BDS_BACKEND=http://127.0.0.1:9000 npm run dev     # PowerShell: $env:BDS_BACKEND='http://127.0.0.1:9000'; npm run dev
```

## VSCode integration (Beads Dashboard — Kanban & Roadmap)

The extension shells out to `bd` and reads only `--json` output, so point it at BeadSharp:

```jsonc
{
  "beadsDashboard.bdPath": "D:/tools/dists/bds.exe",
  "beadsDashboard.pollIntervalSeconds": 5
}
```

The extension also discovers projects by looking for a `.beads` folder in each workspace folder, and BeadSharp
keeps its state in `.bdsharp` instead. If you want the dashboard to detect the project, give it that folder name as
an alias — a directory junction writes nothing and duplicates nothing:

```powershell
New-Item -ItemType Junction -Path .\.beads -Target .\.bdsharp
```

Commands the extension issues that BeadSharp answers: `context`, `statuses`, `types`, `stats`,
`list --flat --all --limit N`, `list --flat --all --sort updated --limit 1`, `ready`, `blocked`, `gate list`,
`show <id> --long`, `search <text> --status all --limit N`, `history <id> --limit N`, `config get events-journal`,
`events tail --since <seq> --limit N`, plus the mutations `create --silent`, `update --status/--priority/--assignee
/--due/--estimate/--claim/--append-notes/--add-label/--remove-label`, `close`, `reopen`, `defer`, `undefer`,
`comment`, `dep add --type`, `dep remove`. `dolt status` degrades to embedded mode and `mol`/`gate` data comes back
empty, which the extension already treats as "no molecules / no gates".

## Storage

One SQLite database per workspace, WAL mode, `BEGIN IMMEDIATE` for writes. Layout:

```
<project>/.bdsharp/
    metadata.json    database + jsonl file names
    config.yaml      connection settings (server / api-key / project / user / password)
    bdsharp.db       issues, dependencies, labels, comments, events, history
    issues.jsonl     export written by `sync --flush-only`
    last-touched     rewritten on every write so editors know to refresh
```

In remote mode there is no local `bdsharp.db`: the database lives on the `bds-server`, and `.bdsharp/` keeps only
`config.yaml`, `metadata.json` and the `issues.jsonl` written by `sync --flush-only`.

| Table | Purpose |
| --- | --- |
| `issues` | one row per bead; `is_blocked` is computed on read |
| `dependencies` | `(issue_id, depends_on_id, type)` primary key |
| `labels`, `comments` | normalized child tables |
| `events` | append-only journal with monotonic `seq` (backs `events tail`) |
| `issue_history` | JSON snapshots per mutation (backs `history`) |
| `meta`, `config` | prefix, schema version, settings |

`bd_events_seq` is exposed as a view so `events` clients that probe it via SQL find `next_seq`.

BeadSharp never reads or writes a bd/Dolt `.beads` directory. Pointing `--db` at a foreign database is refused
(read-only probe, no `meta` table) so an existing bd workspace cannot be modified by accident; move data across
with `bd export` + `bds import`.

## Tests

`tests/BeadSharp.Tests` covers issue lifecycle, dependency semantics (`ready` vs `blocked`, cycles, edge-type
filtering), JSON field names/nulls, JSONL export-import round-trips, event-journal ordering, history ordering, and
the RPC dispatcher contract shared by the CLI and the server.

```bash
dotnet test tests/BeadSharp.Tests
```
