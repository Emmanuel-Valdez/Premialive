# AGENTS.md

## Repo structure

This is an **OpenSpec spec-driven planning workspace** for PremiaLive — a multi-organizer live contest platform.

Repositorio publico: https://github.com/Emmanuel-Valdez/Premialive

```
context/             # Product specs, domain model, architecture decisions
openspec/
  config.yaml        # OpenSpec config (schema: spec-driven)
  specs/             # Main capability specs (populated via changes)
  changes/           # Active changes
    archive/         # Completed/archived changes
.opencode/
  commands/          # /opsx-* command definitions
  skills/            # OpenSpec workflow skills
```

## Stack

SvelteKit + ASP.NET Core 10 API + SignalR + PostgreSQL 16 + MinIO. Docker Compose deploy (3 containers) behind Nginx. See `context/technical.md` for full architecture.

## Context files

Read `context/` before any implementation work. Key files:
- `vision.md` — product scope, stages (MVP/next/future)
- `domain-model.md` — entities, relationships, state machines
- `contest.md` — contest mechanics, scoring, sync, countdown entry
- `auth.md` — authentication/authorization decisions (Identity for organizers, code-based for participants)
- `roadmap.md` — ordered list of changes to implement after mvp-foundation
- `open-questions.md` — resolved and pending decisions, risks

## Workflow

Plan with `/opsx-propose`, implement with `/opsx-apply`, finalize with `/opsx-archive`. Use `/opsx-explore` for open-ended investigation before proposing.

All workflows are driven by the `openspec` CLI. The schema is `spec-driven` — artifacts are: proposal → specs → design → tasks.

## Key conventions

- Change names are kebab-case (e.g. `add-user-auth`)
- Propose creates planning artifacts only — never implement in the same response as proposing
- Apply reads all context files from `openspec instructions apply --json` before coding
- Mark tasks done with `- [x]` in `tasks.md` only when fully implemented
- Specs under `openspec/specs/` are the main specs; changes produce delta specs

## OpenSpec CLI reference

```bash
openspec status --change "<name>" --json   # artifact status + schema info
openspec instructions <artifact> --change "<name>" --json  # per-artifact guidance
openspec list --json                       # list active changes
openspec context --json                    # resolved planning root + scope
```

## Estado actual (09/12/2026)

- `contest-realtime` completado 09/12/2026 — 21/21 tasks, migración `AddContestRealtime` — ver `context/roadmap.md` y `openspec/changes/contest-realtime/`.
