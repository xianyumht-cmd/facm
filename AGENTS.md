# AGENTS.md — Mandatory AI Repository Rules

> **ChatGPT / Codex / other coding agents: read this file before any repository action.** These are standing user instructions. Do not wait for the user to repeat them in a new chat.

## Canonical branch and task lifecycle

- Canonical development branch: `main`.
- New code work starts from the latest canonical branch. Read-only diagnosis does not require a branch.
- One task = one short-lived task branch. Before creating one, check for an active branch/PR for the same task.
- Keep all revisions for the same task on that branch. Do not create auxiliary `v2`, `v3`, `final`, `current`, `backup`, `test`, `build`, `deploy`, `handoff`, `note`, or packaging branches.
- Do not use branches as chat memory, backups, artifacts, deployment packages, or task-status records.
- Track unfinished work in GitHub Issues or canonical repository task-state documentation.
- Use CI/Actions artifacts for build/deployment packages and immutable tags for releases, accepted candidates, production snapshots, or historical archives.
- Preserve unique old history with a verified `archive/*` tag before branch deletion.
- After tests/CI and PR merge, verify `main`, update Issue/task state and knowledge docs, then delete the temporary task branch.

## Git and repository safety

Unless the user explicitly authorizes a narrowly scoped recovery operation, do not use force push, `git reset --hard`, history-rewriting rebase, `git clean`, `git stash`, destructive ref moves, or automatic branch switching as an error-recovery shortcut.

If worktree/origin/branch/history is unexpected or divergent, stop and report exact state instead of rewriting history. Never commit secrets, tokens, credentials, local environment files, sensitive diagnostics, or unrelated generated files.

Destructive Git operations, branch/tag deletion, production deployment, or service restart require explicit user intent and fresh safety checks immediately before execution.

## AI takeover protocol

At the start of every task:

1. read this file and any more specific nested `AGENTS.md`;
2. identify current branch, canonical branch, origin, and working-tree status;
3. inspect referenced Issue/PR and discover repository-specific build/deploy docs;
4. read the canonical knowledge files listed below when they exist;
5. verify important current-state claims against repository/runtime evidence;
6. make the smallest safe change on one task branch when changes are authorized.

## Code quality and agent-output hygiene

- Inspect the nearest existing implementation, tests, naming, error handling, and ownership boundaries before introducing a pattern, library, abstraction, or file.
- Prefer the smallest change that fully solves the requested behavior. Do not add speculative layers, generic managers/helpers, future-proofing hooks, or unrelated cleanup unless a concrete requirement justifies them.
- Match established project style instead of pasting generic templates. New code should look like it belongs in this repository: same naming, control flow, lifecycle ownership, logging tone, and test style.
- Keep comments sparse and durable. Explain non-obvious constraints, invariants, or trade-offs; do not narrate obvious code, the task history, the prompt, or implementation phases.
- User-visible strings, scripts, logs, file names, comments, and diagnostics must not contain ChatGPT, OpenAI, Codex, "AI-generated", prompt references, or other authorship markers unless the product requirement explicitly needs them.
- Do not fabricate paths, APIs, hashes, test results, runtime behavior, or compatibility claims. Verify with repository/runtime evidence and existing gates.
- Keep secrets and sensitive values out of code, logs, tests, fixtures, documentation, and commit messages. Public client identifiers may be committed only when the upstream platform explicitly defines them as public and the design requires them.
- Before finishing, run the narrow relevant smoke/tests first, then the repository-required gates. Report failures as failures; do not hide them behind retries or optimistic prose.
- External coding-agent skills and high-starred repositories may inform technique, but this repository's current code, AGENTS.md, canonical docs, and verified runtime behavior are authoritative when they differ.

## Self-maintaining AI knowledge system

The user should **not** need to remember or repeat documentation/knowledge-maintenance chores. When the user authorizes a repository-changing task, maintaining relevant repository knowledge is part of that task without a separate reminder. Do not perform repository writes during a purely read-only request.

### Canonical knowledge files

Read and maintain these when relevant:

- `docs/AI_CONTEXT.md` — stable project purpose, boundaries, terminology, major modules, and external dependencies.
- `docs/PROJECT_STATE.md` — current verified state, active Issues/PRs, accepted versions/results, incomplete work, blockers, and next actions.
- `docs/PITFALLS.md` — recurring mistakes, failed approaches, root causes, detection signals, and prevention rules.
- `docs/DECISIONS.md` — durable technical/product/operations decisions and why they were made.
- `docs/ARCHITECTURE.md` — components, ownership boundaries, data flow, contracts, and integration relationships.
- `docs/OPERATIONS.md` — build, release, deployment, verification, recovery, rollback, and maintenance runbooks.
- `docs/AI_WORKSTYLE.md` — stable repository-relevant collaboration preferences that help AI work effectively with the user.

Missing files are not an error. **Do not create empty boilerplate.** Create a canonical file only when real durable information first belongs there.

### Automatic routing and maintenance

- Stable mandatory AI behavior/safety/workflow -> `AGENTS.md`.
- Stable project facts/vocabulary -> `AI_CONTEXT.md`.
- Time-sensitive current state -> `PROJECT_STATE.md`; replace stale facts instead of accumulating chat-style logs.
- Reusable lesson from an AI mistake, failed approach, or user correction -> `PITFALLS.md`, including cause and prevention.
- Durable choice between alternatives -> `DECISIONS.md`, including date, reason, consequences, and superseded decision when relevant.
- Changed components/contracts/data flow -> `ARCHITECTURE.md`.
- Changed build/deploy/rollback/verification procedure -> `OPERATIONS.md`.
- Stable repository-relevant user collaboration preference -> `AI_WORKSTYLE.md`; do not store unrelated personal profile information.

Before declaring a substantive task complete, reconcile these files with actual Git/Issue/PR/runtime evidence and update every materially affected canonical file. A task is **not fully closed** if repository knowledge is materially stale after the change.

Do not create `*-v2.md`, `final-notes.md`, dated handoff duplicates, or parallel knowledge files when a canonical file can be updated. Do not create a separate branch merely for handoff/knowledge updates; include them in the same authorized task branch/PR.

## Evidence and knowledge hygiene

- Current repository/runtime evidence outranks stale documentation.
- Clearly distinguish **verified current state**, **planned work**, and **inference**.
- Prefer exact Issue/PR numbers, tags, commit SHAs, paths, service names, and dates when useful for auditability.
- Never store passwords, API tokens, cookies, private keys, session secrets, or credential-bearing diagnostics in repository knowledge files.
- Do not dump large logs or chat transcripts into the knowledge base; summarize the reusable conclusion and durable evidence.
- If existing knowledge conflicts with reality, correct or mark it superseded as part of the current task instead of silently working around it.
- Update `AGENTS.md` itself only when a new long-lived mandatory rule is discovered.

The goal is that a future AI session can enter the repository, read the canonical files, inspect live repository state, and continue safely **without relying on the user to remember previous instructions or retell project history**.

## HLMD original-source preflight (2026-11-29)

For HLMD work, resolve the canonical archive `docs/lcu/bundles/plugin-bundles-16.23-tencent.zip` and [its provenance](docs/lcu/bundles/README.md) before treating a contract as unknown. Original upload `bb7451e98199d68f3763919c7c28e172ced695bf`, Git blob `ae94f171d251ee7877e50a4d2c34a58623e49be8`. Verify actual archive identity; use the lossless research-only text representation of the already checked-in ZIP, or extract locally in an ignored directory. Do not package the client resources in GGman or distribute them outside the existing research repository. If not on the active branch, check the pinned source and relevant branch history instead of asking for repeat upload. A binary-inaccessible tool is an access limitation, not missing evidence. Audit partial implementations against the recovered 16.23 client logic before declaring an unsupported mechanism; distinguish source-derived, CI-verified, and runtime-verified evidence. Preserve exclusions and separate production release authorization.

## HLMD persistent text evidence (2026-11-29)

Start at [docs/lcu/source-index/README.md](docs/lcu/source-index/README.md) and [reviewed contracts](docs/lcu/contracts/README.md). Read the per-plugin catalog, locator metadata and latest ledger from the active branch, not chat attachments. Verify pinned ZIP identity; use the owner-approved repository text representation under docs/lcu/source-text/16.23-tencent/ for new semantic questions, or a source-capable worktree as auxiliary. A locator is not a call-chain analysis. The text representation is limited to the exact existing archive, never a release artifact or runtime dependency; do not dump source contents in CI logs or commit credentials. The original ZIP remains canonical. Maintain contracts and generated metadata on the same task branch; do not request duplicate uploads. Missing generated data or unavailable source access is a specific blocker, not proof of missing research.

## Storage lifecycle governance (P0, Issue #380)

Every new or changed persistent writer, cache, log, backup, download, extraction or export must update [storage catalog](docs/storage-catalog.json) and [governance standard](docs/STORAGE-GOVERNANCE.md) when its lifecycle changes. Specify owner, exact root and names, data classification, byte/count/age limits or protected retention, active-writer/transaction coordination, crash residues, migration/recovery and tests. A per-file cap is not a total capacity bound; logical expiry is not physical reclamation. Preserve user data and external exports. Never implement broad extension-based or unscoped recursive deletion. Use allowlisted owner-specific decisions, reject reparse points, handle unknown/locked state conservatively, keep cleanup bounded and fail-soft, distinguish observed from inferred capacity. Verify the full checkout inventory and relevant Windows tests; do not treat a lexical match or a missing search result as proof of completeness.

## Product capability deduplication (P0, Issue #382)

- For additions or removals that may duplicate League client behavior, record one row per user action in [the PCR audit](docs/PCR-ACTION-AUDIT.md): exact scope, official same-version regional workflow or "unverified", GGman user increment, owners and consumers, disposition, and acceptance evidence. A name match, shared source, static JS anchor, or synthetic fixture is not evidence of official client equivalence.
- Remove a basic entry only after verifying equivalent official steps and result, the alternate path in Native and Glass, rollback, and that no retained action loses its selection, preview, confirmation, back navigation, or stored data. Unverified entries stay in place. Keep distinct value such as batch friend management, state locking, cross-region analysis, and shared HLMD/selection consumers.
- Measure exclusive background work separately from shared services. Do not infer reduced CPU, memory, storage, or traffic from hiding UI; record request counts and the measurement boundary. Never kill a shared owner merely to remove navigation.
- Offline and CI evidence may establish app contracts, but cannot replace real regional client acceptance or authorize release. Keep the owner-approved HLMD and production release gates.
