# BDS Dashboard — Kanban & Roadmap

A dashboard for **BeadSharp** (`bds`), the slim, NativeAOT-compiled issue tracker that keeps bd's
command line and `--json` shapes.

Overview, Roadmap and Kanban board in one panel, plus an **Epic → Task** sidebar, driven entirely by
the `bds` CLI. Nothing is read out of the database files directly.

This is a fork of [beads-ui-vscode-ext](https://github.com/cuongbphv/beads-ui-vscode-ext) (MIT),
retargeted from `bd` / `.beads` to `bds` / `.bdsharp`.

## Requirements

- The `bds` CLI on your `PATH`, or set `bdsDashboard.bdsPath` to its full path.
- A workspace containing `.bdsharp/`, created by `bds init`.

```bash
bds init            # creates .bdsharp/ and AGENTS.md
bds ready           # open, unblocked work
```

## What it does

- **Overview** — burn-up, status and priority breakdown, ready / blocked / stale counts.
- **Roadmap** — one Gantt row per epic, per-task bars, a today line, and a "N closed hidden" chip.
- **Board** — Kanban columns built from the status vocabulary, with drag-and-drop status changes.
- **Sidebar** — Needs You, epics and milestones, all with the same inline actions.
- **Detail pane** — full issue body, dependency chain, comments and history diff, editable in place.

Every mutation (claim, set status/priority/assignee, close, reopen, defer, comment, dependency,
create) goes through `bds`, so the CLI and the dashboard cannot disagree about the data.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `bdsDashboard.bdsPath` | `bds` | Path to the CLI. Leave as `bds` to use `PATH`. |
| `bdsDashboard.defaultTab` | `overview` | Tab the dashboard opens on. |
| `bdsDashboard.issueLimit` | `2000` | Maximum issues loaded per refresh. |
| `bdsDashboard.pollIntervalSeconds` | `5` | Poll interval; `0` disables polling. |
| `bdsDashboard.showClosed` | `true` | Include closed issues in the board and tree. |
| `bdsDashboard.assignee` | empty | Your identity for **Needs You**. Falls back to `BEADS_ACTOR`, then `git config user.name`, then your OS user. |
| `bdsDashboard.notifications` | `off` | Notify on gates, or when your issue becomes blocked. |

## How it talks to BeadSharp

- **Workspace detection** looks for a `.bdsharp` directory in each workspace folder; it never reads
  the contents to decide.
- **Reads and writes** are `bds … --json` invocations only: `context`, `statuses`, `types`, `stats`,
  `list`, `ready`, `blocked`, `show`, `search`, `history`, `events tail`, `dep list`, `gate list`,
  plus `create`, `update`, `close`, `reopen`, `defer`, `undefer`, `comment`, `dep add/remove`.
- **Change detection** first tries the events journal (`bds events tail`), which reports every
  mutation with a monotonically increasing sequence, and falls back to a one-row
  `bds list --sort updated --limit 1` fingerprint. It also watches `.bdsharp/last-touched`, which
  BeadSharp rewrites on every mutation, so the panel updates without waiting for the next poll.
- **No file parsing**: `.bdsharp/bdsharp.db`, `issues.jsonl` and `metadata.json` are never opened.

## Not wired up

BeadSharp has no Dolt layer, no molecules and no async gates. Those commands return well-formed empty
results, so the corresponding views degrade to "nothing here" instead of erroring:

- `dolt status` reports embedded mode.
- `mol *` and `gate list` are empty.

## Licence

MIT, as the upstream project.
