# HLMD 16.23 — text-first research entry point

Read this directory before opening the original ZIP or claiming a contract is unavailable. Research evidence only, not part of the application or release package.

| Layer | Location | Meaning |
|---|---|---|
| Historical inventory | [catalog](catalog.md), `recorded/<plugin>.md` | 48 inventory rows, 43 reported JS members, 1,569 path rows and 200 recorded write rows from existing reports; 10 plugins have detailed historical records. |
| Original-source locator | `locations/<plugin>.json` and [manifest](locations/manifest.json) | Generated against the pinned ZIP, one file per member, member hash, character offsets, occurrence counts and route/anchor matches. A lexical hit is not an HTTP method, call chain or eligibility rule. Generated and committed from the original ZIP by [HLMD Source Index run 46226352812](https://github.com/xianyumht-cmd/facm/actions/runs/46226352812): 43 member files + manifest, 1,304 per-member path records (3,141 literal hits), 71 curated anchor entries (59 nonzero); missing hits are not absence of a feature. Revalidation of checked-in bytes is required by CI. |
| Reviewed contracts | [contracts](../contracts/README.md), [playbook](../FEATURE-PLAYBOOK.md), [ledger](../CAPABILITY-LEDGER.md) | Request/response/guard facts, source offsets or symbols, open questions and separate source, CI and live validation. |

The original [archive and provenance](../bundles/README.md) remain canonical. For unresolved semantic contracts, inspect actual source in a Git worktree using the exact member/offset or private chunks. Add reviewed semantic contracts; do not invent a body from a lexical match.

## Commands (Python 3, repository root)

```sh
python docs/lcu/tools-hlmd-index.py --check-recorded
python docs/lcu/tools-hlmd-index.py --verify-archive
python docs/lcu/tools-hlmd-index.py --scan
python docs/lcu/tools-hlmd-index.py --find rcp-fe-lol-loot MATERIAL_key_fragment
python docs/lcu/tools-hlmd-index.py --private-chunks
```

`--scan` writes non-source JSON to ignored `artifacts/hlmd-index/locations/`. `--check-locations` compares committed metadata against the archive and fails on missing or stale files. `--private-chunks` writes exact original UTF-8 character slices (up to 24,000 characters each) and a manifest to ignored `artifacts/hlmd-index/private-source/` for local analysis. Do not upload slices, source excerpts, or raw client JS to public Git, workflow artifacts or logs. Reuse a verified worktree/cache. Offsets are zero-based Unicode code-point offsets (Python str), not UTF-8 byte offsets or JS UTF-16 indices.

Text-only sessions use checked-in contracts and locator JSON first. Exact new semantics require a source-capable worktree or authorized private text storage. Do not request duplicate uploads. CI requires exact byte-for-byte metadata equality with the pinned archive. If the check fails, it emits refreshed metadata only, not client source; the workflow remains failed until the corrected metadata is reviewed and committed.
