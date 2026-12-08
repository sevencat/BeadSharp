<!-- bds-agent-instructions-v1 -->

## BeadSharp task tracking (`bds`)

Work is tracked in `.bdsharp/` with `bds`, a slim bd-compatible issue tracker.
Do not edit `.bdsharp/` by hand; use the commands.

- `bds ready` - open, unblocked work; start here
- `bds list --status=open` / `bds show <id>` / `bds search "<text>"`
- `bds update <id> --status in_progress` to claim, `bds close <id> --reason "..."` when done
- `bds dep add <blocked-id> <blocker-id>` to record a dependency
- `bds sync --flush-only` before committing so `.bdsharp/issues.jsonl` stays current
- `bds prime` prints full, always-current workflow context

<!-- end-bds-agent-instructions -->

## Developing BeadSharp (this repository)

```bash
dotnet build BeadSharp.slnx
dotnet test tests/BeadSharp.Tests
```

- `src/BeadSharp.Core` holds all behaviour (`BeadService`, `IStore`, SQLite/HTTP stores, RPC dispatch).
  The CLI and the server are thin shells: put logic in Core, not in commands. The two binaries are
  `bds.exe` (CLI) and `bds-server.exe` (HTTP API); the product name stays "BeadSharp".
- Workspace state lives in `.bdsharp/` (`bdsharp.db`, `config.yaml`, `metadata.json`, `issues.jsonl`). BeadSharp
  must never create, read or write a bd `.beads/` directory; the directory name is `Workspace.DirectoryName`.
- Remote mode: one `bds-server` hosts many projects (each a `.bdsharp/` under `--root`, created on demand).
  Accounts live in `src/BeadSharp.Core/Auth/UserStore.cs` (PBKDF2-SHA256 in `users.json`); clients authenticate
  with HTTP Basic, so `--server http://user:pass@host` keeps working. Client settings (`server`, `project`, `user`,
  `password`) are read before the database opens, which is why they live in `config.yaml`.
- The CLI is expected to stay AOT-clean: no reflection, source-generated JSON only (`BeadJsonContext`),
  SQLite through the hand-written P/Invoke layer in `Storage/Sqlite`. Adding a serializable type means
  adding a `[JsonSerializable]` entry, otherwise it fails at runtime in the AOT build.
- CLI output must keep `bd`'s JSON shapes; `tests/BeadSharp.Tests/JsonContractTests.cs` guards that.
- Agent instructions are generated from `Core/Agents/AgentInstructions.cs` and written as a marker block
  (`<!-- bds-agent-instructions-v1 -->` ... `<!-- end-bds-agent-instructions -->`). Change the text there,
  never by hand in a generated file: `bds onboard` prints it, `bds setup [recipe]` writes it, `bds init` runs it,
  and `bds codebuddy` writes the `.codebuddy/rules/bds.mdc` rule variant (frontmatter + block).
- Release builds need MSVC plus a Windows SDK; set `LIB` to the MSVC/ucrt/um `x64` lib folders before
  `dotnet publish -r win-x64` (see README).
