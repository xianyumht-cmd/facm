# HLMD 16.23 — text-first research entry point

Read this directory before opening the original ZIP or claiming a contract is unavailable. Research evidence only, not part of the application or release package.

| Layer | Location | Meaning |
|---|---|---|
| Historical inventory | [catalog](catalog.md), `recorded/<plugin>.md` | 48 inventory rows, 43 reported JS members, 1,569 path rows and 200 recorded write rows from existing reports; 10 plugins have detailed historical records. |
| Original-source locator | `locations/<plugin>.json` and [manifest](locations/manifest.json) | Generated against the pinned ZIP, one file per member, member hash, character offsets, occurrence counts and route/anchor matches. A lexical hit is not an HTTP method, call chain or eligibility rule. Generated and committed from the original ZIP by [HLMD Source Index run 46226352812](https://github.com/xianyumht-cmd/facm/actions/runs/46226352812): 43 member files + manifest, 1,304 per-member path records (3,141 literal hits), 71 curated anchor entries (59 nonzero); missing hits are not absence of a feature. Revalidation of checked-in bytes is required by CI. |
| Reviewed contracts | [contracts](../contracts/README.md), [playbook](../FEATURE-PLAYBOOK.md), [ledger](../CAPABILITY-LEDGER.md) | Request/response/guard facts, source offsets or symbols, open questions and separate source, CI and live validation. |
| Accepted lobby-core review | [findings and verified source anchors](../contracts/lobby-core-review.md) | B1, B4, D4, I2, I3, I7 and I8. Anchor locations and JSONL links are validated against the pinned ZIP. |

The original [archive and provenance](../bundles/README.md) remain canonical. The owner requires all HLMD research assets in FACM, not a second repository. The lossless text-access representation is under [source-text/16.23-tencent/manifest.json](../source-text/16.23-tencent/manifest.json). Each JSONL file has up to four lines; each line decodes to at most 24,000 original Unicode code points. Consult the manifest to map a source offset to a file and a 1-based line. Inspect actual source before adding a new semantic contract; do not invent a body from a lexical match.

## Commands (Python 3, repository root)

```sh
python docs/lcu/tools-hlmd-index.py --check-recorded
python docs/lcu/tools-hlmd-index.py --verify-archive
python docs/lcu/tools-hlmd-index.py --scan
python docs/lcu/tools-hlmd-index.py --find rcp-fe-lol-loot MATERIAL_key_fragment
python docs/lcu/tools-hlmd-index.py --private-chunks
```

`--scan` writes non-source JSON to ignored `artifacts/hlmd-index/locations/`. `--check-locations` compares committed metadata against the archive and fails on missing or stale files. `--private-chunks` writes exact original UTF-8 character slices (up to 24,000 characters each) and a manifest to ignored `artifacts/hlmd-index/private-source/` for local analysis. The separate local-only command remains available. The owner-approved lossless repository representation of the already checked-in archive is the normal text connector path; never publish source in workflow logs, release artifacts or the GGman binary. Reuse a verified worktree/cache. Offsets are zero-based Unicode code-point offsets (Python str), not UTF-8 byte offsets or JS UTF-16 indices.

Text-only sessions use checked-in contracts, locator JSON and exact source-text parts first. A source-capable worktree is auxiliary; do not request duplicate uploads or separate repository access. CI requires exact byte-for-byte metadata equality with the pinned archive. If the check fails, it emits refreshed metadata only, not client source; the workflow remains failed until the corrected metadata is reviewed and committed.

## Exact text access

`python docs/lcu/tools-hlmd-source-text.py --check` verifies the entire text representation against the pinned ZIP. `--write` materializes it in an archive-capable worktree, refusing to overwrite unexpectedly different content. For an offset N, choose the manifest part containing start <= N < end, then read line floor((N - start)/24000)+1. JSON-decode the returned line to obtain original code; read adjacent lines/parts when the call chain crosses a boundary. Do not treat JSON escaping as source modification. The bootstrap [run 46227164883](https://github.com/xianyumht-cmd/facm/actions/runs/46227164883) verified all 43 members and generated 293 JSONL parts (26,556,263 original bytes); source commit `22cfe33264e6cb4976ace3f991d6dbb8d86ac35f`. A direct text connector read of `rcp-fe-lol-loot/00096000.jsonl` line 2 yielded 24,000 Unicode code points and matched both indexed source anchors at offsets 139312 and 140919. CI verifies full member round-trip and exact committed bytes. No extra private repository is required.

New reviewed offsets use **zero-based Unicode code points** in the exact decoded member. Label UTF-8 byte offsets explicitly while converting old coordinates. Historical prose uses mixed or unstated units. Resolve those coordinates against the named symbol and archive before reusing them. The accepted seven-item review converted its exploratory byte coordinates without changing the pinned files, generated locator or text boundaries.

```sh
python docs/lcu/tools-hlmd-source-text.py --locate rcp-fe-lol-navigation.js 135911 --unit utf8-byte
python docs/lcu/tools-hlmd-source-text.py --locate rcp-fe-lol-navigation.js 135910
python docs/lcu/tools-hlmd-source-text.py --check-review
```

Both lookups resolve `135910` code points and line 2 of `rcp-fe-lol-navigation/00096000.jsonl`. The converter rejects bytes inside a UTF-8 sequence and verifies the linked JSONL row against the original. It emits coordinates only.
