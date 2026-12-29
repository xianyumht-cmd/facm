## 2026-12-29 — Random quick messages

Open 快捷消息 → 随机喊话. Import a local TXT file with one line per message or a JSON string array. Supported text decoding is UTF-8 with GB18030 fallback. Limits are 1 MiB per file, 120 characters per line, 500 unique entries and 8000 characters for the serialized array. Check the merged draft, choose an unused function key, and save. Clearing the library requires switching the key off before saving. The key remains visible to the game.

During live acceptance check a short press, held key, modifier combination, focus loss, phase change, and return to game with the key still down. Verify fixed and panel presets remain unchanged. Use an isolated folder to avoid modifying user settings.

## 2026-12-29 — Verify the in-game quick-message panel

Build Release and run GGman.exe with --league-history-test, --facm-host-test and --performance-contract-test separately. For the unified candidate, use /p:UseUnifiedReleaseCandidate=true and ensure NuGetPackageRoot ends with a directory separator when the package cache is overridden. Use separate OutputPath directories for the unified and native builds. Confirm the unified EXE contains GGman-Quick-Panel.html and GGman-Unified-Workspace.html and passes --unified-bundle-smoke and --unified-workspace-smoke. Run scripts/Test-UnifiedWorkspaceBrowser.ps1 with an isolated RUNNER_TEMP.

For live acceptance, open 快捷消息 → 喊话面板. Check the default 关闭, set Ctrl and save distinct messages in 1 and 0. In a borderless or windowed practice game, hold Ctrl, select via digit or mouse, then release Ctrl within 500 ms. Verify a single intended line, no focus change, no action for an empty slot, and no replay after Alt+Tab. Check the lobby and champion select remain unchanged, then disable and reopen settings. Polling leaves game shortcuts active. Exclusive fullscreen, elevated input restrictions and existing chat focus can affect the result.

## 2026-12-09 — Verify automation presets and portrait ratings

Use the host contract for preset persistence round-trip, rollback, custom/undo, missing prerequisites, and the existing automation regressions. The Glass browser contract exercises preset preview/apply/undo and one, three, five, six and ten real tiles, first-pick and swap commands, delayed icon and tier data, stale pointer presses, mode changes and clipping. The companion contracts check slot stability, mode isolation, Mayhem boundaries and partial fallback. Windows/Tencent observation separately checks visible data sources, actual League stage behavior, keyboard/DPI and configured loadout selection.

## 2026-12-04 — DLM audit and verification

Run `scripts/Inspect-StorageWriters.ps1` in checkout; CI fails on unread or unassociated runtime candidates. Use Glass/Native software storage preview and confirm eligible logs/diagnostics/public/image caches; protected user history is not in manual deletion. Real Windows acceptance: compare before/after category bytes, check partial/unknown states, migration conflicts, cold chat and capture maintenance, active desktop pet and WebView2, update success/failure rollback, resource cost. No measured savings claimed. Release only through signed publisher and verified manifest.

## 2026-12-04 — Local ESC primary configuration verification

Use My GGman → game configuration sync; save after game settings have reached disk, switch accounts, apply manually or opt in to automatic application, verify actual files and separately verify the next game loads the desired settings. `esc-primary.json` and `esc-recovery.json` beside GGman.exe are important user data, not cache. Preserve historical `data/esc-backups` files. Do not require game shutdown for local operations; handle actual sharing violations, retry within the bounded automatic attempt budget, and report rollback or verification failures. Run host and Glass smoke/route fixtures and all normal release gates. Do not activate online/version.json manually. See [plan](LOCAL-ESC-SYNC-PLAN.md).

## 2026-12-04 — 3.5.96 release pet-asset gate recovery

PR #377 merged at `8dec9767` after four exact-head CI jobs passed. Publisher run 47157805282 failed twice at `--animal-pet-test`: job 144436552389 (55-second cancellation), job 144474696772 (120-second MSBuild timeout). At that failure the production manifest remained v3.5.95; v3.5.96 was subsequently enabled at 55f6fc94. SpritePetAssetService previously used ResponseHeadersRead followed by uncancellable ReadAsByteArrayAsync; now reuses the existing bounded cancelable reader under a linked 12-second total deadline. Local gate validates six actual built-in Sprite assets and seven deterministic legacy layout fixtures plus cancellation and grid contracts; separate live source probe validates all seven original external assets without cache and fails independently. Real external health and actual Windows field acceptance are not established by the local gate. The fix merged as 3d647013; signed v3.5.96 was subsequently published.

## 2026-12-03 — Approved sidebar V2

Owner approved the V2 interaction prototype: remove brand header, keep a collapsible searchable sidebar with 23 registered routes and 14 exact section destinations, and use the home page for real gameflow, four persisted automation settings, common actions and compact shortcuts when collapsed. Existing theme variables, native route/phase/update/cleanup guards and business owners remain; no simulated state or duplicate WebView2 host. Candidate 3.5.96, pending exact-head CI and real Windows acceptance.

## 2026-12-03 — UI integration regression

For PR #376 verify the unchanged four home tiles and complete 23-route index, search click and navigation, advanced selection list ordering and explicit save, malformed/stale profiles and clipboard import/export, and phase-scoped companion reopening. Run existing Windows host / Glass browser / UI text / source gates. The initial Glass run failed at its obsolete 12-card count; do not waive the revised count or the full fixture. Real Windows and Tencent interaction remain separate acceptance.

## 2026-12-03 — Cleanup summary regression

Verify the four metrics and the nearby confirmation/cancel controls in the existing Cleanup route and Native fallback. Use temporary mixed-scope fixtures for `--facm-host-test`. The fixtures cover the former 350/351 boundary, 432, 1,000 and 10,000 targets, changed targets, protection and actual deletes. The Glass browser contract covers a compact confirmation layout, and the Native contract checks 100%, 150% and 200% layout scaling. Review real-user confirmation on an actual Windows display independently of automated CI.

## 2026-12-03 — Real-client field evidence and draft sample location

Use the follow-up candidate's Client status field export or the native More menu for a redacted local ZIP. Use the [consolidated field checklist](lcu/WINDOWS-FIELD-VALIDATION.md) for human visual confirmation, controlled before/after experiments and real sample analysis. The separate optional draft collector writes only to `data/draft-evidence.jsonl`; the evaluator accepts the file directly. The field ZIP and the published 3.5.93 release contain separate evidence; the new runtime capture is a follow-up candidate.

## 2026-12-03 — Consolidated HLMD Windows evidence

Follow the [Windows field checklist](lcu/WINDOWS-FIELD-VALIDATION.md) for B1, B4, D4, I2, I3, I7 and I8. Run the lobby diagnostic from the interactive Windows desktop, compare baseline/changed/restored stages and retain both raw capture metrics and separate visible/load observations. Keep matched draft input and My Matches files local. Share only aggregated evaluator output. Verify copied source anchors with the [source locator](lcu/source-index/README.md).

## 2026-11-30 — 3.5.92 interim release execution

The owner requests an interim nonforced production update for direct field testing. Use PR #370's reviewed versioned HEAD and the existing main-only lightweight publisher; minimum remains 3.0.0. Do not equate PR Mayhem workflow success with actual job success: continue-on-error applies on PRs, and run 46398888700 job 141779884633 failed in PowerShell while reading empty stdout. Inspect actual job result and logs, not summary alone. The null-safe output handling preserves stderr, exit-code verification and a nonempty-output evidence requirement. Preserve all required automated release contracts and public signed-byte verification before manifest activation. No claim of full HLMD completion or field acceptance.

## 2026-11-29 — Unified browser fixture diagnosis

When Test-UnifiedWorkspaceBrowser.ps1 fails its combined marker, inspect the new named per-check pixel diagnostics (skin, scene, hotkeys, automation, history, recommendation, guide, chat, social, room, rewards). Reward filters intentionally persist between ordinary inventory refreshes; test scenarios must set the intended query explicitly. Do not relax the aggregate assertion or treat a failed Glass job as passed. The targeted JavaScript DOM mock is useful for reproducing command/filter behavior but does not replace the Windows/Edge render and candidate gates.

## 2026-11-29 — HLMD index generation and verification

Start at [HLMD source index](lcu/source-index/README.md). Run `python docs/lcu/tools-hlmd-index.py --check-recorded` and `--verify-archive` in a source-capable worktree. `--scan` generates per-member JSON under ignored artifacts; review and copy metadata only into source-index/locations, then run `--check-locations`. The HLMD Source Index workflow requires exact pinned archive and committed metadata equality; on locator failure it emits bounded refreshed metadata for review, without turning a failed check into success. `--private-chunks` remains local-only. Owner-approved exact source text lives in docs/lcu/source-text/16.23-tencent; run `python docs/lcu/tools-hlmd-source-text.py --check` for full equality, and `--write` for initial materialization in a verified worktree. The one-time branch-specific bootstrap generated source commit 22cfe332, then its write workflow was removed. Permanent verification is read-only. On version changes update pinned identity and historical inventory deliberately, regenerate and compare before committing. No recurring auto-push, raw source artifact upload or production publication.

## 2026-11-28 — GGman 3.5.91 release execution

The owner authorizes a nonforced production update (minimum 3.0.0). Stage release/3.5-request.json and assembly identity on PR #369. After the final versioned HEAD passes all four workflows, verify main and PR identity, merge through the existing main-only publisher trigger, then confirm required release contracts, signing, re-downloaded public bytes and signer, and enabled online/version.json. Keep the current signed cloud-control revision unless a separate policy change is needed. No personal installation/gameplay acceptance is required before publication; record remaining field uncertainties explicitly. Do not mark the release published until readback evidence exists.

## 2026-11-28 — Required release contract gates (candidate)

The Windows PR build must execute the existing league-history, host, Mayhem body-cancellation, performance-contract and update-mirror test entry points, checking each process exit code. The official publisher repeats all five against its unified release build before signing; existing route, fallback, isolated bundle and public-byte/signature gates remain required. A successful build alone does not establish that a test entry point ran. The scheduled/live Mayhem provider probe is informational on PRs, separate from mandatory deterministic response-lifetime coverage. Branch-specific CloudBase live checks may be skipped; do not record those as passed. Personal field acceptance waiver does not waive any required automated release gate.

## 2026-11-28 — Diagnostic health schema 2 (candidate)

Export on demand using the existing diagnostics command. HealthSchema=2 adds host handles/uptime, WebViewProcessCount and WebViewSampledCount, descendant working-set/private-memory/thread sums and explicit metric availability. These are single snapshots, not total system memory or leak measurements; working-set sums can double-count shared pages. If a discovered WebView process cannot be sampled, full sums are `unknown`; separately labeled `WebViewSampled…` sums only cover the processes successfully sampled. A verified empty snapshot still reports zero. LCUProbeCandidateEvidence describes discovery; LCUProbeTcp distinguishes an independent bounded TCP connection from the authenticated HTTP phase request, and is not run when listener ownership is unconfirmed. A TCP success does not imply TLS/authentication success. Export still includes only the existing bounded FACM log allowlist and summary, with no automatic upload or raw process command lines. Review before sharing.

## 2026-11-27 — EXE audit native signature verification

## 2026-11-27 — Release 3.5.90 closure candidate

After exact-head gates pass, merge PR #368 containing `release/3.5-request.json` (3.5.90) to trigger the existing production publisher and signed COS publisher. Verify public release bytes, signer, enabled manifest and anonymous COS readback. The owner waives personal installation/gameplay acceptance only. Mainland probe now obtains current HTTPS reference at runtime; unavailable reference is explicitly labeled. Do not interpret matching transport bytes as signature verification.

Full-package audit now compiles the existing SignatureInspector source in the Windows PowerShell process and calls only its native verifier; no downloaded package is executed or installed. It logs native_trust alongside PowerShell status. Prior complete transfers: direct 0.268 s, gh-proxy 0.334 s, ghfast 1.106 s, ghproxy-net 20.669 s, gh-dpik 21.386 s; cors-isteed HTTP 429. These are hosted-runner results, not mainland throughput. Mainland Range medians and complete-transfer evidence must remain separate.

## 2026-11-27 — EXE audit harness correction

EXE audit now prints the single selected curl executable/version, records native failures per route, validates row count and requires a verified package. Previous mainland entry audit 46006055285 yielded 36 attempts; full-package job never reached a download. Re-run before ranking full-package routes.

## 2026-11-27 — Public asset policy and EXE route audit

GGman EXE Route Audit checks five configured mirrors and GitHub direct against the checked-out official manifest. Mainland probes request bytes 0–1023 and validate TLS/status/range headers; the Windows hosted job downloads bounded files, checks SHA-256, expected release signer and version, deletes files, and exports CSV. For real full-transfer mainland evidence run scripts/Test-PackageRoutes.ps1 -NetworkLabel China-Telecom -Rounds 2 on that network (repeat for Unicom/Mobile). The script does not execute downloads. Review results before changing cloud priorities; signed config candidate remains unpublished.

## 2026-11-27 — Separate updater health and expanded public policy

Inspect update-metadata-health-v2.json and update-package-health-v2.json in cache; samples older than seven days are ignored. Eight named public source policies and five update routes are staged, not deployed. Verify package throughput separately before changing package priorities.

## 2026-11-27 — Signed cloud policy expansion

Edit online/control.json and increment revision for route/feature policy changes; merge only after validation. Existing FACM Online Management workflow writes both announcement.json and control.json, then calls the main-only cloud publisher. Verify publication and anonymous download before claiming effect. The initial live COS reference hash used by the mainland probe must be updated after a new deployment; no candidate cloud publication during PR testing. Test disabled notice, outage, tampering, rollback, unknown source ID and maintenance response before release.

## 2026-11-27 — COS bootstrap verified

The initial COS deployment succeeded in run 46002004522 at 12:51:09 UTC: revision 20261127204800, signer A5E4FC54FBD6B5EC2E1002D3DD2E465D533B3568, anonymous HTTPS readback 1529 bytes, SHA-256 17c072a1a662d808cb7b0ba66de25f29f637450c930f1d4d735da4ed03d223bb. The temporary branch publication trigger is now removed; future deployment is main-only. Mainland probe compares exact published bytes for the initial revision; update the reference hash after later deployment before interpreting that probe. Candidate client has not shipped.

## 2026-11-27 — COS signed cloud control bootstrap

The owner created the Guangzhou COS bucket and configured the two restricted repository Secrets. A trusted push workflow signs the bounded route-only payload using the existing release certificate, uploads only `control.json` with object-level public read, and verifies anonymous HTTPS bytes. Initial five routes use mainland manifest evidence, not EXE throughput. Initial publishing is permitted on the current trusted task branch; remove this branch trigger before merging. No current client consumes the new object yet. Upload/anonymous readback and signer compatibility require actual workflow evidence. No release or main change.

## 2026-11-27 — Mainland mirror measurement

Baseline `30dad0e1` passed all four gates. A bounded Globalping public HTTPS audit requests mainland CN probes by carrier ASN, verifies their actual country/ASN, checks update metadata against the checkout, and records timing and measurement IDs. It does not download EXEs, use credentials, or auto-reorder mirrors. Missing probes/API failures are not carrier outages. GitHub Actions is the API caller, not the measuring location. Results pending; use only confirmed mainland probe evidence to determine whether further tests or priority changes are warranted.

## 2026-11-27 — Mainland public route verification

Run `scripts/Test-PublicNetworkRoutes.ps1 -NetworkLabel China-Telecom -Rounds 3` on a real mainland connection (repeat on China-Unicom and China-Mobile). The script makes explicit HTTPS GETs without proxy, records DNS/connect/TLS/TTFB/total and response evidence, checks update manifest shape and checkout version/hash, and outputs a CSV; no authentication or EXE downloads. On ITDOG/BOCE use the exact public URLs rather than host-only ping; record per-carrier failure rate and median/p95 response time against the client's deadline. Different networks, repeated samples and parser/source completeness must be reviewed before changing priority. A manifest match is not proof of EXE availability or signature. Current session cannot submit multi-node browser measurements.

## 2026-11-27 — Key timeline review

Verify late events beyond the raw event cap, actual checkpoint time, missing fields, unknown/enemy objective attribution, Arena restrictions, stale response rejection and failed read clearing. Real Tencent timeline acceptance remains open.

## 2026-11-27 — Selected match review summary

Check target identity, 5-player and incomplete roster, known zero versus missing values, Arena placement, stale detail, and failed selection clearing. Existing replay and timeline behavior remain; real Tencent client verification is separate.

## 2026-11-27 — Own-history queue-specific performance overview

Verify queue switching, ten-game trend threshold, remake exclusion, champion rows and clearing on failed history refresh. Live Tencent acceptance remains separate.

## 2026-11-27 — Reconnect observation and recovery cadence

Inspect reconnect trace after a submitted request: InProgress observed, session changed, observation lost, or another phase. Confirm actual playable recovery on Tencent Windows separately; test ordinary in-game cadence and no duplicate writes.

## 2026-11-27 — Recovery and deeper history acceptance

Test a short LCU disconnect in selection with and without manual dismissal, recovery and confirmed non-draft transition, and 12-second expiry. From game, explicitly open More > Mayhem and current hero; reject base ARAM, missing owner, changed match or hero, and verify manual search fallback. No automatic in-game overlay. Exercise 10/20 windows past 20, duplicates, end-of-source and 100-position bound, wrong owner, late detail, and resolved-only filtered hero stats. Verify cloud busy/rejection resets both switches. Synthetic tests do not certify fullscreen or Tencent live behavior.

## 2026-11-27 — Player journey acceptance

Check fixed home positions and the phase shortcut from disconnected through postgame; click a loaded history card, verify exact match detail and back navigation, reject stale/session-changed IDs. Record and clear hotkeys, verify conflicts and unsaved edit retention. Test recommendation busy lock and phase exit, and distinguish configured automation from stage eligibility. Verify SGP button disabled outside an active match; timeout optional guide artwork without removing existing rows. Browser fixtures are not real Tencent client or Windows DPI acceptance. Do not release until exact-head required gates and acceptance are reviewed.

## 2026-11-27 — Scenario-specific candidate acceptance

Verify initial card selection and subsequent swap separately in Tencent ARAM/Mayhem: valid local action only, unavailable cards disabled, no second write, stale draft/phase rejected, ordinary ranked hides bench. Exercise 5×2 empty/full slots at native and WebView2 normal DPI. Verify late silver/prismatic results through rarity and search, 0.5% rate, missing-rank display, more rows and current-generation artwork in both Mayhem routes. Verify rune shards and existing application guards. No gameplay injection or automatic augment selection. Exact-head four Windows gates required; actual in-game guide access and live-client evidence remain outstanding before any production claim.

## 2026-11-27 — Lobby connectivity / runtime companion health export

Inspect exported summary.txt HealthSchema, LCUProbe, HTTP status, allowlisted phase, latency, process flags, user proxy flags and ToolBundleIntegrity together with current and rotated logs: LCU phase read, Gameflow health, companion episode/presentation/dismissal. Direct probe is a point-in-time read; the current candidate uses validated runtime discovery, while 3.5.90 used lockfile-only discovery. A hash match proves component integrity, not antivirus safety. ToolBundleSecurityState=blocked_this_process means a system security block was observed; do not retry extraction or launch in that process. Preserve the protection verdict and review binary provenance and the security vendor's detection record. Do not remove endpoint security as a requirement. No credentials, proxy addresses or raw API payloads are exported. Validate compact overlay at its normal size: Mayhem augment tab selected before data arrival, manual tab selection preserved, direct apply/quit and ten bench positions visible in 5×2 without horizontal scrolling or paging; empty slots disabled, survivors stable in WebView2, actual swap reflected, ordinary ranked no bench, ordinary ARAM retains runes, Mayhem no standard rune button or native rune/Exhaust writes, mode/hero transitions invalidate stale recommendations. Test native fallback and Windows DPI. Initial hero-card pick and later bench swap require separate fixtures and real-client evidence; rarity coverage must be verified before claiming a complete ranking. Retain four exact-head CI gates.

## 2026-11-23 — GGman 3.5.89 production publishing evidence

The owner-authorized PR #367 was merged at `0ecf174bcb29c58ef1ad4fb25ddad5a7ae06791f` after four same-HEAD CI checks passed on `f59b780`. Release request `2335f951` triggered [official signed publisher #45169654506](https://github.com/xianyumht-cmd/facm/actions/runs/45169654506). The publisher completed successfully including signature checks, public-executable byte/signature checks, and manifest activation; [v3.5.89 release](https://github.com/xianyumht-cmd/facm/releases/tag/v3.5.89) and `online/version.json` version 3.5.89 were verified after the run. Both GGman.exe and FACM.exe are 7,185,816 bytes with SHA-256 `3CB699C6A3BABFE3C549471E8B786D27A60B31314117524098D0920628859FAD`. `force_update` remains false, `minimum_version` remains 3.0.0.

No manual installer is needed for an existing supported GGman with a working in-app update channel. The operator's real Win10, LOL, WebView2 rendering, scene hotkeys, forced-version X, and download-cancel window closure remain **post-release field acceptance**, not verified by hosted CI. If these fail, collect sanitized GGman logs, version/current route, screenshot, and update status, and deliver a signed hotfix through the same publisher; never activate an unverified binary.

## 2026-11-23 — Compact UI and single-click release verification

For the 3.5.89 candidate run the four exact-head Windows CI workflows (Windows Build, Glass WebView2, UI Text Contract, Mayhem Source Probe) **after** the last executable change. Verify the enabled release-candidate WebView2 workbench and native fallback, compact home and eight functional SVG all-functions controls, quick toggles, close lobby, game exit, client restart/window restore, editable global close/exit hotkeys, and Champion Select companion. Test valid/invalid native shard messages and duplicate ids, and check that each operation posts only its intended allowlisted native action.

The active HTML second-confirmation dialogs should be absent from update, game exit, cloud publish/overwrite, profile customization, match replay and recommendation apply. Cleanup still scans and displays an explicit allowlisted one-use deletion plan before the separate execute action; reject changed directory, expired token, running LOL, invalid root or missing administrator privileges. Verify signed update freshness, public hash/signer checks, auto/forced version state and rollbacks remain unchanged.

Acceptance scenarios: optional update X immediately dismisses and retains the warm browser; optional update X during a download cancels and hides after cancellation settles; forced-update X exits the **application** and does not return to an unrestricted home; forced download X cancels and exits; quick close-lobby never kills a running `League of Legends` game process, while exit-game never targets `LeagueClient` lobby processes. The UI may be accepted via source/CI before the owner's real Windows 10 LOL gameplay, DPI and skin screenshots, but those are not marked as tested until performed. Only invoke `.github/workflows/publish-3.5-lightweight.yml` after reviewed main and green exact-head gates, and verify signed byte-identical assets and `online/version.json` before reporting publication.

## 2026-11-08 — Draft #364 quick-tools, skin, pet and gameflow acceptance

Executable `962c068` passed [Build 42460785830](https://github.com/xianyumht-cmd/facm/actions/runs/42460785830),
[Glass 42460785768](https://github.com/xianyumht-cmd/facm/actions/runs/42460785768),
[UI Text 42460785821](https://github.com/xianyumht-cmd/facm/actions/runs/42460785821),
and [Mayhem 42460785769](https://github.com/xianyumht-cmd/facm/actions/runs/42460785769).
Run the exact-head Windows Build, Glass WebView2, UI Text Contract and Mayhem
Source workflows. Glass smoke must execute quick-tool allowlist, skin palette,
visible pet catalog and home/client-status projection checks. In Windows 10
operator acceptance, toggle each of the five quick settings and verify its
native persisted behavior; change to 曜石鎏金 then 云端浅色 and check the native
orb, home/picker and game-time companion visually recolor after close/reopen;
select/disable/reset a desktop pet and check the actual native floating state.
Disconnect/reconnect the League client and verify home/client-status phase
messages do not retain a stale phase. Retry invalid commands and navigation
away; no command may reach the native owner from an inactive route. Confirm
cleanup folder selection still suggests only verified game roots. The real
Tencent client, DPI 100/125/150/200%, UAC and signed installation still require
independent operator acceptance; Draft #364 does not change production 3.5.85.

## 2026-11-08 — Draft #364 live-bench and maintenance adapter acceptance

Reopen live bench during a slow icon request and replace the League account
while a single champion swap runs; old messages may not appear in the next
session. Navigate away during repair and cloud upload; repair results must
cancel and an old account's cloud result must not populate the new page.
Confirm cloud events do not double-subscribe across reopen. For cleanup, try
expired/wrong tokens, changed game root, non-admin and running-process checks;
an already executing deletion must still block back/home/close. Verify the
signed updater's required-update command allowlist, ten-minute snapshot
freshness, announcement HTTPS allowlist, progress cancel and native fallback.
Run the four exact-head Windows workflows; Windows 10 x64/Tencent/UAC/signed
installer checks remain separate owner acceptance, not automatically proven.

## 2026-11-08 — GGman 3.5.85 signed skin release and field acceptance

PR #363 merged with all four exact-final-head Windows CI gates passing: Build #42392219536, Glass #42392219529, UI Text #42392219492, Mayhem #42392219453. The official [signed publisher #42392669307](https://github.com/xianyumht-cmd/facm/actions/runs/42392669307) completed, including public asset signer/byte/SHA verification. Both public EXEs are 7,117,720 bytes, SHA-256 `6148FB8E04C1D5E0BC10F8A34CAEC7D0D65C77B824E3FF982B8670864C4D0FC1`; `online/version.json` enables nonforced v3.5.85. No manual installation is needed for an existing GGman client with a working online updater.

Owner acceptance: update from 3.5.84 using GGman's official online update, then choose 皮肤 → 曜石鎏金 and 云端浅色, checking both the 56px native orb and WebView2 control-center colors change immediately. Close and reopen the panel, then restart GGman, and ensure the same skin persists. During Champion Select, check that the separate WebView2 Runtime Companion also uses the selected skin while preserving quick-pick, recommendation icons and secure applies. Confirm readability in the light preset, 100/125/150/200% DPI and no focus theft. If a surface does not recolor, use sanitized `GGman floating-ball skin applied`, `Unified workspace skin applied` and `Runtime Companion WebView2` logs, plus screenshots, to isolate the affected view owner. Leave internal route `appearance` and saved `ThemeId` unchanged for compatibility.

## 2026-11-07 — GGman 3.5.84 signed WebView2 Champion Select release acceptance

The production publisher [42388246176](https://github.com/xianyumht-cmd/facm/actions/runs/42388246176) succeeded after PR #362's four CI gates, public Authenticode/signer check and SHA comparison. The public GGman.exe and FACM.exe are byte-identical at 7,111,576 bytes each, SHA-256 `D3933AFB0CBDD7EBC7010D3E17E9C322D2FDD9F4DCD403199399FBA249776745`, and `online/version.json` now enables nonforced v3.5.84. For operator game testing, start GGman before LOL, enter an actual supported Champion Select episode, verify the separate compact WebView2 overlay appears automatically with bench quick-pick (where game mode permits) and LCU rune/build/Mayhem data, and confirm it closes on phase exit. Validate no keyboard focus theft, wrong-session write, missing candidate icons or overlapping DPI clip. For failures, collect `Runtime Companion WebView2 initialization started`, `HTML content ready`, `fallback`, and `opened for Champion Select episode; surface=...` from sanitized GGman logs. The original native companion remains a browser-unavailable fallback only.

## 2026-11-07 — Champion Select WebView2 overlay acceptance

For PR #362, run exact-final-head Windows Build, Glass WebView2, UI Text Contract and Mayhem Source Probe. The Glass candidate must embed `FACM.Presentation.Glass.GGman-Runtime-Companion.html`; the dashboard smoke checks `shell-ready`, guarded swap/apply/item/quit bridge tokens and the presence of the upgrade resource. Do not merge until the new WebView2 host compiles and the main shell startup contract remains intact. On the owner's LOL client, verify the helper auto-opens once after ChampSelect and closes on exit, quick bench swap candidates correspond to the LCU bench, runes/spells/item writes require confirmation and remain session-fenced, and navigation/focus are safe. Check pinned/collapsed/position preferences, DPI, graphics and HTML handshake; a failed WebView2 host must fall back to the original native companion, not disable draft actions. Preserve the standard signed publisher and check both public EXEs before online activation.

## 2026-11-07 — v3.5.82 canceled-navigation hotfix acceptance

The operator confirmed the existing native fallback with `navigation failed: OperationCanceled` about 263ms after WebView2 initialization began; runtime 156.0.4314.58 was available. For the next signed candidate require the four exact-head CI gates, one internally allowed host HTML `NavigationStarting`, a matching `NavigationCompleted` ID with success, an HTML `shell-ready` message, and continued denial of attempted external navigation. Cancellation from a different navigation ID must not force the workspace to close. On the operator machine collect `embedded HTML navigation started; id=...; uri=...`, `blocked external navigation`, `ignored unrelated navigation completion`, `HTML content ready` or `fallback` in a sanitized log; redacted `data:` payload and URL secrets are deliberate. If HTML still does not render, retain fallback and investigate the new IDs/status before changing GPU or runtime settings. Use signed publication and public asset verification before re-enabling the online manifest.

## 2026-11-07 — Blank unified control-center triage and fallback

The owner reported a navy 400×360 empty panel after the verified signed v3.5.81 replacement; the 56px ball and FACM host worked. A live `msedgewebview2.exe` browser/renderer/GPU tree is not enough to certify that the embedded HTML painted. A focused hotfix must log initialization, runtime version, navigation failure, process failure, script handshake and timeout while retaining the original native menu on failure. For future operator diagnostics look for `Unified workspace WebView2 initialization started`, `environment ready`, `HTML content ready`, or `fallback` in the standard sanitized log. Verify that the owner sees either the usable HTML home or the functional native fallback, not an indefinitely blank panel. Native fallback may legitimately open a separate window and is an error-state recovery exception to single-window UX. A successful CI source smoke is not physical Win10/GPU display acceptance. Keep official signed publication, public SHA/signer and online manifest activation as independent release gates.

## 2026-11-07 — 3.5.81 authorized publication sequence

The owner explicitly requests the unified WebView2 automatic/forced update and announcement work to be shipped through the signed **3.5.81 official online updater** before personal Windows 10/Chinese LOL acceptance. Close all application-owned update/announcement UI paths inside the HTML control center, retain native fallback only when WebView2 cannot start, and enforce forced-update no-bypass and download cancellation in C#. Publish only after four final-head Windows CI workflows succeed, reviewed merge to main, the existing Authenticode/signature and both public release-asset byte/SHA-256 verification steps, then online/version.json activation. Do not manually edit the manifest to bypass the publisher. Afterwards collect operator DPI/IME/focus/gameplay feedback; promptly issue a signed hotfix or use the audited rollback process for serious regressions. The earlier Win10 pre-release acceptance condition below is superseded only for this v3.5.81 operator check, not for CI, signing, or update-chain integrity.

## 2026-11-04 — Target v3.5.81 floating workspace release readiness

PR #359 is a *draft* WebView2 redesign; its success in Glass CI means the HTML/UI host compiles and renders browser screenshots, not that the signed production program uses it. The draft publisher now selects `UseUnifiedReleaseCandidate=true` and fails before signing if route, isolated single-EXE dependency, missing-runtime decision or embedded-resource smoke fails. This publisher change is **unexecuted on main**, and the missing-runtime decision smoke does not establish real fallback behavior on a clean Windows 10 system. Final release requires all user-visible operations in one accessible HTML shell, Microsoft YaHei/100–200% DPI/narrow-screen/IME/keyboard tests, proper multi-monitor anchoring and user drag persistence, programmatic valid/invalid native-message checks, no new Gameflow/LCU polling owner, signed x64 loader/runtime and cold-start/fallback verification. Only after final Windows Build + Glass WebView2 + UI Text Contract + Mayhem Source Probe are green on the same commit and Win10/live-client acceptance is recorded, integrate into the canonical branch using reviewed process; request v3.5.81 through the existing signed 3.5.x publisher, verify downloaded GGman.exe/FACM.exe byte equality, SHA-256, signer and working online/version.json before exposing online update. Do not repoint 3.5.80 update metadata or publish intermediate preview builds as production.

## Unified WebView2 full-workbench release gate (2026-11-04)

The signed 3.5.80 production executable deliberately excludes `src/FACM/Presentation/Glass/**` from ordinary builds. Draft PR #359 adds `--unified-workspace-smoke` and a candidate default-start build. Its release-workflow change selects that candidate configuration, but remains draft and unvalidated as a signed production build. The optional Glass CI validates source/test integrity, **not** the production package. Before a release request, finish ALL user-visible actions and in-place route/dialog parity, include x64 loader/managed assets without invalidating the existing signed single-EXE/update compatibility contract, explicitly handle absent Evergreen Runtime, verify x64 PE architecture and cold start/memory/reuse, and run four Windows CI gates on the exact final executable source SHA. Confirm real Win10 19045 user navigation, back/home, DPI, IME, focus, scrolling and disconnect behavior. The production updater must remain on `online/version.json` and use authenticated signed 3.5.x GitHub Release only. Do not trigger automatic production publishing because preview UI compiled.

# GGman Operations (3.5.x)

## Screenshot-based League UI regression verification (2026-11-04)

For the League Hub, Efficiency/Quick Tools, Player History and Presence views, use the owner's 3.5.79 screenshot findings as regression input. Validate the embedded viewport (not the standalone form's nominal dimensions) at about 1120×674 and the repository's 900×580/1120×640 minimum sizes; repeat at 100%, 125%, 150% and 200% DPI where real Windows capture is available. Check full Chinese hint rendering, toggles/click targets, contextual section navigation, wrapped filter groups without horizontal bars, enough match list/footer area, dark ListView headers including selected/virtual rows, a single vertical scroll owner, no exposed English protocol enums, Tab/IME/focus and stable scroll position on resize. Do not confuse no logged-in League client / zero visible matches with confirmed LCU failure.

Source assertions plus the four Windows Build/Glass/UI Text/Mayhem checks are necessary for a release candidate but do **not** by themselves certify native screenshot/DPI behavior. The owner requested a signed online update without intermediate detached builds; record any post-release visual failures as actionable hotfix issues, never claim the images were programmatically re-rendered by CI. Never bypass the 3.5.x signing, release-file SHA/signer or updater activation checks.


## Compact preview white-screen response (2026-10-24)

The owner observed a completely **white 380×285 preview window** with no rendered interface. Native WebView2 startup was not validated by prior green CI. Avoid asking for UI aesthetics feedback from that image. The replacement artifact uses `Start-Compact-Preview.cmd` to launch its sibling offline HTML through installed Microsoft Edge in app-window mode. It does not need the native WebView2 host to initialize; unlike the native frameless version, the Edge app has its own close/title strip, and secondary pages may need manual window enlargement. `Start-Compact-WebView2.cmd` explicitly retains the previous native path for technical diagnostics but is **not** the recommended visual review entry. The existing 49,991-byte approved Glass reference remains untouched.

Inspect the browser-generated home and Mayhem PNG screenshots from the `GGman-Compact-Visual-Checks` build artifact before asking the owner to review again. Windows headless rendering checks only the HTML and basic background visibility, not the native WebView2 host, DPI behavior, keyboard journeys or the user's monitor. If the Edge fallback also fails to render, stop and collect sanitized error output/screenshots; do not claim a fix from a build result.

## Compact ranked-source probe and stacked candidate gate (2026-10-25)

For Akari follow-up work based on #355, open an **independent Draft PR targeting** `feat/ggman-glass-webview2-pilot-20261021` (not `main`). The Windows Build, UI Text Contract, Mayhem source and Glass candidate workflows accept this temporary stacked PR base. Observe all four jobs on the final commit. Do not merge either PR or modify production update metadata.

In the Glass candidate job, inspect `Probe live public ranking sources (informational)` and the `Compact-Public-Source-Probe` artifact, specifically `ordinary-aram valid=...` and `rift-top valid=...`, `all_rows`, `trace_event` and their source patch. A workflow success **does not** override `valid=False`. Source timeout, empty parsing, wrong lane and stale/mismatched patches must remain distinguishable from live-client failure. Latest pre-fix reference: Glass job #40174485817 showed ARAM valid and Rift invalid despite HTTP 200 / 864 ranked rows. No account tokens or LCU payloads should appear in this probe.

For a genuine Win10 operator check, run the *unsigned opt-in compact live pilot only after closing official GGman*, then select an identified local-player Rift role and standard ARAM in actual LOL. Export the normal sanitized diagnostic ZIP and record client patch, queue/role, rendered rank count, unproxied request latency, memory/CPU baseline and shutdown cleanup. Never enter credentials into a test script or treat HTML fixture tests as real-game acceptance.

## Compact standalone visual acceptance (2026-10-24; Draft PR #355)

Use the newest green `GGman-Glass-WebView2-Unsigned` artifact from [Glass candidate CI](https://github.com/xianyumht-cmd/facm/actions/workflows/glass-workbench-preview.yml); extract **all** files to a new folder on Windows 10 x64. Double-click `Start-Compact-Preview.cmd`. This is intentionally a separate test window, **not** an update to the floating ball or the released program. Closing it is a complete rollback. No game/login/cloud interface is initialized and no real ranking data are queried. Do not substitute the compact script into the official installation.

Review the compact launcher first: header/status, mode strip, all four shortcut labels and bottom actions must be readable without overlap or unexplained horizontal scrolling. Click each shortcut and bottom item to show the detail page; enlarge the browser app window manually if needed, because only the WebView2-native diagnostic variant requests automatic resizing from the host. Use Back to return to the launcher. In the Mayhem page check the selected champion badge, all 10 visible placeholder rank slots in two columns, four champion tier tags **above** their portraits, and the small mock-data disclaimer. Other pages must have no clipped header, button, long Chinese label, or overlapping content. Tab navigation, keyboard focus, move/close, mixed DPI, and re-entry should not freeze the window; all demo action buttons intentionally do nothing.

Capture Win10 screenshots at 100%, 125%, 150%, and 200% display scaling on the operator's actual screen, showing the main panel plus Mayhem and at least one longest secondary page. Report resolution, display scaling and any cut-off location. The frame was designed around logical CSS sizes; successful CI compilation is **not** evidence of physical WebView2 rendering or DPI correctness. If WebView2 initialization fails with 0x8007000B, follow the loader guidance below; do not reinstall or reboot before examining the new artifact and exact error. Do not merge, release or update the manifest before owner visual approval.

## Glass WebView2 isolated Windows review candidate (2026-10-21)

### WebView2 0x8007000B startup failure (2026-10-21)

A real x64 Win10 operator captured `BadImageFormatException (HRESULT 0x8007000B)` inside `CoreWebView2Environment.CreateAsync`. The initial package contained an x86 candidate native loader despite its normal AnyCPU/x64 runtime path. The preview build now selects and **asserts AMD64 PE machine 0x8664** for the root `WebView2Loader.dll` from `Microsoft.Web.WebView2` 1.0.4258.31, and omits the x86 runtime directory. Use the **newest verified PR #355 artifact** extracted to a **fresh empty folder**; do not replace only GGman.exe or copy the new loader into an old directory without validating the whole package. Launch `Start-Glass-Preview.cmd`; no reboot or Runtime reinstall is prescribed by this diagnosis. If it still fails, collect the full exception type/HRESULT from the dialog and `logs/facm-YYYYMMDD.log`; separately examine Runtime discovery/registry because the submitted diagnostic showed no version keys in common locations. Do not claim the browser successfully launched until native test evidence is received.


Build on a Windows CI machine with .NET Framework 4.8 targeting pack, WebView2 NuGet restore and `msbuild FACM.sln /restore /m /p:Configuration=Release /p:Platform="Any CPU" /p:UseGlassWorkbenchPreview=true /p:ContinuousIntegrationBuild=true /v:minimal`. The dedicated [GGman Glass WebView2 Candidate workflow](https://github.com/xianyumht-cmd/facm/actions/workflows/glass-workbench-preview.yml) packages `GGman.exe` plus managed/native WebView2 loader dependencies and `Start-Glass-Preview.cmd` in an unsigned GitHub Actions artifact. This is a **multi-file experimental package**, not a production signed single-EXE. The official distribution is not altered.

To test, extract the complete artifact to a separate folder, then double-click `Start-Glass-Preview.cmd`. It launches `GGman.exe --glass-preview` with the guarded environment variable and **bypasses the normal GGman startup/instance mutex**: the official GGman may remain running. No updater, CloudBase, League processes, login sessions or settings are initialized from the dedicated preview path. The WebView2 Evergreen Runtime must already be installed. It is not installed silently and the original GGman can be used if runtime creation fails. This preview contains fake state: do not judge live game/CloudBase correctness from its visuals. Use real Win10 19045 screenshots and video to compare the accepted HTML reference; capture 100/125/150/200% DPI, dark/light, Esc, dismiss, browser process release, and whole-process memory/CPU/GPU both before and after opening and closing. CI build gates cannot approve visual fidelity or runtime performance. Do not merge or publish based on build alone.


## 3.5.78 published release follow-up (2026-10-17)

PR #351 was explicitly authorized for production publication before native visual evidence. The signed GitHub Release v3.5.78 and updater were published by [workflow #39019998489](https://github.com/xianyumht-cmd/facm/actions/runs/39019998489) with the `FACM.exe` compatibility asset, `GGman.exe`, public byte/hash/signature verification and `force_update=false`. Owner acceptance remains pending. For post-release follow-up ask the owner for actual screenshots after updating: Dashboard and navigation; Repair, Presence and Quick Tools; Mayhem and recommendation; account/ESC/cloud; updater/theme; cleanup/profile/pet interfaces; topmost companion/ChampSelect if safely obtainable during normal play. Record theme, DPI scaling, client size, exact version, cropping, truncation, focus and interaction symptoms. Compare against prior baseline where available.

Request an independent Astra design critique only once representative native evidence exists, with professional English handoff, and report source-specific, screenshot-grounded defects. A published build does not certify visual quality. For regressions use a reviewed patch and new official signed release; if a critical defect is confirmed, follow the existing audited rollback procedure and inform affected users. Do not modify the v3.5.78 release bytes.


## B5 continuation / B6 safety and visual QA handoff (2026-10-17)

The current candidate adds CleanupRepair, Captcha, Registered Stats Privacy, Profile Customization, PetPicker, AnimalPetPicker, LeagueItemSet, LeagueBuildApply and Personal Stats. Final B6 native acceptance must capture the same-screen previous/current candidate pairs at a pinned SHA for all, plus the actual topmost companion/ChampSelect assistant and any remaining reachable dialogs. All ten ThemeCatalog IDs, 100/125/150/200% DPI as feasible, focus/Tab/Escape, selection/disabled/hover, narrow windows, long Chinese descriptions, any credential-safe image states, and visual independence of dangerous actions are required. Do not perform destructive deletion, real game write, new-login/password challenge or pet resource download only to obtain a screenshot. Use authorization-safe fixtures or genuine operator observation.

Build issue #39018862920 on `LeagueBuildApplyForm` CS0103 was caused by removing three auto-apply callbacks during presentation refactoring; all were restored in `a3ae722de1226e7f67fdcf672a45cdb87e9f492d`, which passed Windows Build #39019063500. Explicitly exercise enabling/disabling auto-apply, UI state updates, disposal unsubscribe and safe confirmation in the later native regression. A passing build does **not** prove live League service behavior.

**Do not publish from source CI alone.** The owner's accepted sequence remains one consolidated release, then a single independent Astra professional visual review. Pre-release functional/desktop safety, installer/rollback readiness and actual screenshot QA remain prerequisites; record missing cases as INCONCLUSIVE, not green.

## B5 native cleanup and operation dialog visual/safety matrix (pending)

At the consolidated final SHA, capture CleanupReviewForm with blocked and permitted test entries, varied Chinese paths/bytes, footer cancellation focus, and all relevant theme/light/high-contrast states; do not execute destructive cleanup to collect screenshots. Verify success/warning/error status and readable grid text at 100/125/150/200% DPI. Exercise Escape/Tab/Shift+Tab/Enter, explicit Cancel and non-accidental Execute selection. For BackgroundOperationDialog and GameLocatorSearchDialog verify window ownership, no premature close during work, keyboard cancellation for the cancellable task and progress copy visibility. Unit and CI checks cannot establish actual WinForms text clipping or delete safety; all native conditions remain INCONCLUSIVE until tested by an authorized operator.

## B4 source-only verification and eventual consolidated native acceptance (2026-10-17)

At final candidate SHA, capture floating launcher (generic/context/onboarding), theme picker with selected/swatches in dark/light, updater idle/available/required/announcement/progress states, registered account login/session, and ESC directory plus local Save/Restore. Verify Tab/Shift+Tab/Enter/Escape behavior, narration/accessibility, all theme IDs, 100/125/150/200% display scaling, long Chinese text and meaningful contrast. Confirm no change to updater authorization, user credentials, provider session, cloud guards or game local config handlers. Do not perform account login, release installation, destructive restoration or forced game exit solely to obtain screenshots. Update actions must use authorized test data and a rollback candidate. Review launcher compact height and theme-pick button focus on real Win10; CI and source tests do not prove visual success.

If automated UI Text Contract reports new user-visible or a11y literals, use existing UiTextRuntime/UiTextKeys, native button Text or register genuine copy. Do not suppress by weakening the guard. ThemePicker redundant a11y label violations in intermediate commits were resolved this way. Final-head Windows Build, UI Text Contract and Mayhem probe must all be green before claiming the source batch build-accepted.

## B3 Mayhem, League data and recommendation visual acceptance (pending, 2026-10-17)

The owner requested one consolidated operator acceptance after whole-product modernization, not per-page interruptions. At final candidate SHA capture Mayhem (initial/pending/completed/error), Live game and bench, My Matches (loading, player, list), Advisor (waiting/data/error), Recommendation (choices selected/unselected, action-enabled/disabled). Compare exact same theme/client/DPI and content against baseline. Verify image preview shows no unintended **horizontal** scrollbar, vertical scrolling preserves intended position, save/copy output is unchanged, and full 100/125/150/200% scaled WinForms workspace remains keyboard-navigable. Validate light palettes and selected choice contrast; no genuine game destruction or production cloud changes for visual evidence. The latest CI green result is necessary but cannot prove actual WinForms layout; all native outcomes are INCONCLUSIVE until operator evidence exists.


## B2 source regression and pending native checks (2026-10-17)

Windows Build #39007644220 and UI Text Contract #39007644251 passed on code SHA `916d007f82030dc561d4e843a8760c41cbcfb5f4`. In the eventual **consolidated** Windows acceptance (no per-page operator interruptions), capture Quick Tools and Presence under the same theme/scale; verify that all existing controls are reachable by Tab/Shift+Tab, Chinese hints are legible, scroll does not jump unexpectedly, 3/2-column Presence choices remain visually separated, and save/toggle/update handlers remain unchanged. Compare 100/125/150/200% and ten themes as practical. Functional authentication remains separately tested with authorized accounts only; deterministic UI smoke does not prove live status writes.

## Consolidated cross-product visual upgrade verification (2026-10-17)

Under PR #351, internally implement B1–B5 without requiring the operator to review every incremental form. Use DESIGN.md's active-surface ledger. Once B6 is ready, collect one pinned final candidate and screen capture set for Hub, automation, Presence, Mayhem, companion, launcher, updater, account, themes, cleanup and auxiliary dialogs at controlled themes, states, 100/125/150/200% scale where feasible. Preserve native system menus and dialogs.

Pre-release checks: all required final-head CI green, no new P0/P1 regression, native Win10 function/IME/Tab/focus/scroll/DPI/screenshot and measured EXE/startup/memory/latency comparison, package verification and tested rollback path. Do not use production credentials or deliberately execute destructive actions for screenshots.

Owner-selected order puts independent professional Astra screenshot-based visual audit after the one consolidated release. This is a **post-release** audit, not a pre-release guarantee; disclose risk and retain hotfix/revert readiness. Do not publish while any required pre-release engineering or operator safety gate is red or missing.

## B1 game-repair before/after native acceptance (2026-10-17)

For PR #351's next candidate, prioritize **Game Repair** as the operator-visible differentiated sample. From a Windows 10 19045 system, capture the selected repair route from both the unchanged main baseline `1194a4cf8451b1886c03cdf733e067fd38037f66` and the final candidate in the same theme, client dimensions, resolution and display scaling. Also capture a deliberately narrow/scrolling case, focus indication and a harmless result status; do not trigger destructive `一键结束游戏` or client restart merely to obtain imagery.

A separate independent reviewer should verify that all five original operations remain accessible by keyboard, hint copy is fully visible with no microtext, actions form a predictable right-aligned column when wide and stack when narrow, result text remains truthfully classified, and a theme switch does not erase state or alter service behavior. Include selected/current route, 100/125/150/200% when practical, light theme and all ten preset palettes. Compare captured pixel dimensions rather than scaling pictures to match. User task feedback is welcome but not a professional visual signoff.

Use the existing Windows build and UI Text Contract gates and report exact HEAD and skipped online checks. Before claiming B1 COMPLETE, require an independent critique of actual rendered screenshots and a native keyboard/DPI and performance comparison. Treat missing cases as INCONCLUSIVE, not PASS.

## Precision Workbench B1 native design acceptance (2026-10-17)

This is a **Draft-only pilot**; source compilation does not establish screenshot quality. Collect B0 images from the main baseline `1194a4cf8451b1886c03cdf733e067fd38037f66` and candidate images from the final B1 commit. Use the same Windows 10 machine, fixture data, window client dimensions, DPI, color theme and account-safe content. Never publish login credentials, token-bearing UI, QQ/LOL identifiers or production configuration in screenshots.

**Required matrix:** Hub and default Dashboard, 1120×640 and 900×580 logical client size where work area permits, 100/125/150/200% DPI, default dark and cloud-light at each scale, all ten themes at 100% and their selected/focused states at 150%, and one restrained vivid theme at full depth. At 200%, explicitly test 1920×1080 constrained desktop fit; don't pretend a 900 logical-unit width physically fits into ~683 units. Record disconnected, populated, pending, empty/error/stale, long Chinese labels, hovered/pressed/disabled and owned dialog states. Repeat Alt+Tab, close/Escape, Tab/Shift+Tab, touch-free navigation and all nine routes. Profile editor dirty Save/Discard/Cancel and Foo/foo isolation remain regression gates.

**Artifacts:** Name each exact captured PNG `SHA_surface_theme_dpi_clientW-clientH_scenario_state_before-or-after.png`; write a matching scenario table with OS/.NET, resolution, effective scaling, fixture ID, timestamp, observable result and screenshot references. Never resize screenshots to fabricate equal comparison. Independent reviewer should annotate actual failures and score all observed professional design dimensions 0–4; every dimension must reach at least 3 before a visual PASS.

**Performance:** Compare same-builder base and B1 binaries. Target <=2% EXE growth, <=max(10%,50ms) startup median/p95 regression, <=max(10%,5MiB) idle memory regression, <=max(10%,30ms) navigation/theme p95 regression, no new >100ms UI stall, and no sustained idle CPU growth >0.5pp. Collect raw samples, state when cold-cache procedure is unavailable, and classify noisy/incomplete evidence as INCONCLUSIVE. Retain existing strict <10MiB hard contract and League-specific budget limits.

**Machine availability:** No native Windows desktop or screenshot inspection is available to the GitHub connector. CI Windows runners are build runners, not interactive native design acceptance. The product owner/authorized operator only captures and supplies observed evidence; they are not responsible for a professional aesthetic verdict. Don't claim PASS, merge, release or updater activation until native visual and keyboard/DPI evidence and an independent review are complete.

## Third Astra review — replacement-rule selection identity (2026-10-17)

Run the `shell-ux` performance smoke containing `ValidateCaseSensitiveRuleSelectionForSmokeTest` for Yes, No and Cancel. This creates two valid case-distinct rules (`Foo` and `foo`) with in-memory persistence, resolves an unsaved selection change, checks the exact destination key and visible value, then verifies Save and Reset never modify the sibling key. Replacement selection uses ordinal comparison; text entry key selection still ignores case, and search filtering remains case-insensitive. Both final-head Windows Build and UI Text Contract must pass; actual WinForms/DPI and authenticated CloudBase restore checks remain manual premerge gates.

## Second Astra source review — candidate validation (2026-10-17)

For PR #350, repeat `shell-ux` and `ui-text-customization` smoke after correcting stale list entries when Yes resolves Save/Discard/Cancel navigation. The `ValidateNavigationRebaseForSmokeTest` fixtures cover ordinary text and replacement rules with a newer target value, missed restore notification, Yes -> `SaveLocal(false)`, destination selection and a subsequent Save without remote rollback. The `ValidateConflictDiscardRecoveryForSmokeTest` fixtures verify same-key conflict -> Discard -> immediate successful re-edit in both modes. A reset-write failure fixture verifies no baseline advance or sync notification. Always require both required CI workflows on the final PR head and another independent review; do not infer native/registered CloudBase behavior from in-memory smoke.

## Astra data consistency blockers — candidate validation (2026-10-17)

For PR #350 review corrections, run `UiTextEditorPanel.ValidateDraftNavigationForSmokeTest` through the `shell-ux` performance smoke and `UiTextCustomizationStore.ValidateForSmokeTest` through the UI-text-customization smoke. Assertions use injectable **in-memory** persistence and save notification callbacks: simulated disk failure -> discard -> save another entry does not publish rejected text; invalid 201-character replacement source cannot poison later saves; cloud profile B restored over baseline A is retained when another key is saved; an unannounced unrelated external change is rebased; same-key external changes reject save/reset without notification; after refresh, reset preserves unrelated cloud values.

CI recovery on 2026-10-17: first runs for these corrections failed before runner allocation (not compiler failures). Retry attempt 2 on code head `9321b2fd7580d2a93c2a6919c8f7097b752ff532` passed [GGman Windows Build #38989938130](https://github.com/xianyumht-cmd/facm/actions/runs/38989938130) and [FACM UI Text Contract #38989938158](https://github.com/xianyumht-cmd/facm/actions/runs/38989938158). Windows job logs confirm `shell-ux`, `ui-text-customization`, `ui-text-cloud`, and automatic-sync smoke checks passed. These are deterministic/in-memory checks, not an actual authenticated CloudBase account-switch test; five live gateway checks were skipped. Before merging require successful checks for the final documentation-inclusive PR head, a fresh independent code review, WinForms DPI, close/navigation, keyboard and real authenticated cloud-restore manual acceptance with sanitized logs. Do not use this CI package as a released update.


## UI P1 candidate acceptance (PR #350, 2026-10-16)

Before merge or release, require successful **GGman Windows Build** and **FACM UI Text Contract** on the final branch head. Native Windows review must cover: (1) Hub survives Alt+Tab/external click, still closes by deliberate close/Escape, and temporary launcher still dismisses normally; (2) an unsaved text edit prompts Save / Discard / Cancel on item selection, search/filter, mode change, new rule, collapse, workbench navigation and close, with Cancel preserving the visible draft and current route, Save persisting locally and Discard not issuing cloud publication; (3) a failed local Save does not permit destructive navigation, and cloud restore waits for genuinely pending visible drafts; (4) readable enabled/hover/pressed text for all ten themes, especially cloud-light recommendation title and bright accent buttons; (5) keyboard-only cleanup preview Tab/Shift+Tab, Enter/Space, Escape and cancellation, without accidental execution.

Check 100/125/150/200% DPI for clipping and focus order, and verify no changes to League/CloudBase/updater behavior or cold-start overhead. A green compiler/smoke run alone does not prove native focus and draft interaction behavior. Preserve official v3.5.77 in `online/version.json` until a separately verified signed release exists.


## Normal development flow

1. Work from current `main` or a focused branch.
2. Keep changes inside the 3.5.x lightweight architecture unless a concrete requirement proves otherwise.
3. Run/observe **GGman Windows Build** and **FACM UI Text Contract**.
4. For League/Mayhem/UI changes, use the relevant smoke tests and a real Windows/League check when behavior cannot be proven in CI.
5. Merge only after the branch is green.

## Local release build

Windows requirements: Visual Studio 2022 Build Tools or Visual Studio 2022, .NET Framework 4.8 targeting pack and .NET 8 SDK.

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

The script must keep the lightweight contract:

- validate tool inputs;
- build/self-test `FACM.PetHost` separately;
- remove/ignore stale `out/PetHostBundle.zip`;
- build `FACM.sln` with CI smoke tests;
- verify ToolBundle is embedded;
- verify `FACM.Resources.PetHost.zip` is absent;
- verify lightweight `GGman.exe` <10 MiB; the published `FACM.exe` is a byte-identical legacy-update compatibility asset.

## GitHub build artifact

Use **Actions → GGman Windows Build → Run workflow** when a fresh candidate is needed. A successful run uploads the build artifact from that run (including the lightweight executable/package metadata); the artifact is not a signed public release.

Do not treat an artifact as a public release until the release workflow updates the GitHub Release and `online/version.json`.

## Publish a new 3.5.x version

Canonical workflow: **GGman 3.5 Lightweight Release** (`.github/workflows/publish-3.5-lightweight.yml`).

Two supported entry points:

### Manual

Actions → GGman 3.5 Lightweight Release → Run workflow, then supply:

- new 3.5.x `version`;
- `minimum_version`;
- `force_update`;
- `prerelease`;
- `release_notes`.

### Audited request file

Edit `release/3.5-request.json` on `main` using the exact current schema:

```json
{
  "version": "3.5.73",
  "minimum_version": "3.0.0",
  "force_update": false,
  "prerelease": false,
  "release_notes": "Describe the verified GGman 3.5.x changes here."
}
```

This JSON is a **format example, not an authorized release request**. Choose the next unused 3.5.x version when actually publishing. A push touching that file triggers the same publisher. The workflow rejects an already-existing release tag; never reuse an old version number to publish new bytes.

The publisher freezes `main`, builds and signs the candidate, first writes an `enabled=false` manifest, publishes the GitHub Release, downloads the public asset again to verify size/SHA-256/signer, then enables the online manifest. The current manifest schema is migration-free.

### 3.5.40 update-asset compatibility

`v3.5.40` validates update manifests against a `FACM.exe` GitHub Release asset name. Current source accepts both `FACM.exe` and `GGman.exe`, but the online manifest must remain consumable by 3.5.40 while that version is still supported.

- Every 3.5.x release publishes byte-identical `GGman.exe` and compatibility `FACM.exe` assets.
- `online/version.json.download_url` points to the compatibility `FACM.exe` asset.
- The publisher verifies that both public assets have the exact same size, SHA-256 and Authenticode signer before enabling online update.
- Do not remove the `FACM.exe` compatibility asset or switch the manifest back to `GGman.exe` until the minimum supported version is newer than 3.5.40 and old-client compatibility has been intentionally retired.

After publishing, verify:

1. GitHub Release `vX.Y.Z` exists and contains `FACM.exe`.
2. Release asset SHA-256 matches `online/version.json`.
3. `online/version.json.enabled=true` and points to the exact Release asset.
4. `minimum_version` and `force_update` are intentional.
5. `online/version.json` still contains no 4.x migration object.
6. A currently supported client can check/download the update.

## Online manifest safety

`online/version.json` is the client-facing release pointer. Do not point it at CI artifacts, branch files or an old tag with different bytes.

The current updater accepts approved HTTPS release URLs, validates SHA-256 and package identity, then performs atomic replacement using `FACM.Updater.exe`. 4.x migration/bootstrapper fields are no longer part of the runtime contract or publisher output.

## Announcements and mirrors

- Announcements: `online/announcement.json` and **FACM Online Management**.
- Mirror pool: `online/mirrors.json`.
- GitHub Release remains the canonical artifact source; mirrors are transport accelerators, not a release trust source.

## 3.5.77 cloud-first account and multi-machine acceptance

The registered server must have a non-empty software-preferences and UI-text record. On machine A, intentionally save portable software preferences and visible UI text, wait for automatic upload, then log in with the same GGman email on machine B (or switch GGman accounts on the same machine). Machine B must adopt remote values **without** `保留本机配置 / 采用云端配置` conflict prompts. An unrelated local edit imported before login must not silently overwrite the server. When a user deliberately Saves a portable setting after the remote has been checkpointed, verify its CAS upload (or that a newer server revision prevails when concurrently updated). Repeat with an active unsaved UI-text editor draft: the local draft should not be silently overwritten; save or discard it and let the cloud restore continue.

For a new registered account with **no** server app/text profile, verify the UI reports `云端尚未创建备份`, offers `创建云端备份` once per category and does **not** silently publish locally inherited cafe settings. Click to create the initial remote revision, restart GGman and verify remote-first behavior. For the LOL game profile, verify only the dedicated `上传大厅与 ESC 设置` button updates its cloud payload, while changing Riot account restores the saved profile safely. No SQL migration is required; do not rerun SQL 009.

## 3.5.76 open-lobby manual-upload acceptance

In the signed client, keep the League launcher open, finish a training match, and wait for `League of Legends.exe` (the game process) to stop. While `LeagueClient` / `LeagueClientUx` remains running, click `上传大厅与 ESC 设置`. The confirmation must describe finishing a training/match and returning to lobby, not ask to close the launcher; capture and upload should succeed if both allowed YAML files are present and stable. Reopen the dialog if needed and verify returned remote version. Launch a training game again and verify an attempted manual upload is blocked while the real game process is running. If live Riot locks YAML or has not flushed preferences to disk, report that explicit file error and retry from the open lobby after saving; do not silently upload half a profile or ask users to close the launcher by default. Existing automatic restore after switching LOL accounts remains unchanged.

## 3.5.75 live-lobby configuration restore acceptance

Home and shared internet-cafe users must **not** close the League launcher after switching LOL accounts. Once the signed-in GGman account has deliberately published one cloud game profile, keep GGman running, open LeagueClient, sign into LOL account A and inspect the in-game ESC settings (e.g. borderless/window mode and keybindings) when a match starts. Switch to account B without closing the launcher and confirm the same cloud ESC settings were applied after the new LCU summoner identity became available. Check that a temporary local keybind modification is not continuously overwritten in the same session; only a true account transition/cloud revision change should trigger reapplication. When `League of Legends.exe` is running, no ESC file mutation is permitted.

Launcher's allowlisted YAML is attempted independently in an open lobby. If a file is locked or Riot rewrites settings from memory/server, the outcome is logged and retried as a separate pending operation; it does not invalidate successfully restored ESC. Check `logs/` for `Registered game ESC restored`, `Registered lobby preference file restored`, or `Lobby YAML restore pending` without exposing Riot account IDs. Existing local backups remain in `data/esc-backups` and `data/lobby-backups`. No additional CloudBase migration; **never rerun SQL 009**. Real native writeback and effective UI behavior are a post-publish field acceptance requirement, not something Windows CI alone proves.

- Verify the Windows fixture also preserves indentation when rewriting `        blockNonFriendGameInvites: false` to `        blockNonFriendGameInvites: true`, then rereads that exact key and checks the unrelated `keepThis: 42` field is untouched. The 3.5.74 bug subtracted leading indentation from the colon offset and produced a truncated YAML key; a successful file write without a successful parse/readback is not acceptance.

## 3.5.74 registered game-profile rollout and verification

The user deployed `cloudbase/sql/009_manual_game_profiles.sql` on 2026-10-12. **Never rerun this create-once migration.** CloudBase schema checks 11/11 passed; the simulated role-switched A/B CAS transaction completed and was rolled back; live public gateway anonymous/no-credential read and write probes returned four HTTP 401 denials (Windows CI #38211027414).

3.5.74 separates portable GGman software preference auto-sync from **manual publication** of LOL in-game ESC plus nine allowlisted Boolean launcher preferences (including `lol-notifications.data.blockNonFriendGameInvites`). Source YAML, full rune pages, `LeagueClientSettings.yaml` account identifiers and local installation IDs are excluded from cloud payloads. Auto-restore takes local backups, refuses to write while League/game processes are present, and applies only once per GGman login and observed LOL account / remote revision. Subsequent local changes are never uploaded without the publish button.

The real two-PC GGman email-login publish/readback, Riot account-switch behavior while League is active, network disruption and end-to-end native persistence **were not confirmed by CI**. Obtain user acceptance after publishing, and fix through a new patch release if required. The current app does not hot-rewrite settings while the client is running. Release workflow must publish a signed official 3.5.x manifest, not a CI build artifact.

## Default-on registered background configuration sync acceptance

Default-on auto-sync originally shipped signed in `v3.5.67`; follow-up fixes to registered token renewal and local sync-state recovery shipped in `v3.5.69` and `v3.5.70`. The current signed online release before the 3.5.74 rollout is `v3.5.73` as of 2026-10-12. These checks are **post-release native field acceptance**, not prerequisites that should be marked complete without real devices. A docs-only closeout does not trigger a new release.

This feature **reuses already deployed SQL 005, 007 and 008**: no migration, table creation or operator SQL is required. Verify a fresh Windows install has the auto-sync checkbox checked, without duplicate manual upload/restore buttons. Sign in and wait for the background status to move from waiting to ready; do not need to open My GGman for changes to transfer. On local-only change, confirm one new matching account-owned cloud revision, then no further revisions while unchanged. On remote-only change, confirm local backup-before-restore and no overwrite of local path/device geometry or privacy consent. Test same account across two Win10 systems, then A->B->A on one PC: never transfer the previous account's file content without the rare conflict confirmation. Test both-sides edits, one-time keep-local/use-cloud actions, cloud-missing fallback, invalid-game-path skip, unsaved text drafts, offline backoff, ESC changes while LOL is running and turning off the checkbox during an ongoing request. Logout cancels pending operations; reopen GGman and log in anew since account credentials are intentionally memory-only in this release. These build/signing gates were completed for 3.5.67; any later client fix requires its own reviewed CI and separately signed patch. Do not substitute detached test EXEs.

## Registered app settings rollout (historical 3.5.66; complete)

SQL `008_registered_app_settings.sql` was deployed before the signed 3.5.66 release. The operator already verified its table/RLS/grants, versioned compare-and-swap RPC behavior, simulated A/B isolation and anonymous gateway rejections; the signed 3.5.67 background-sync feature reuses the same deployed schema. **Do not rerun create-once SQL 008** or request a new migration for 3.5.67. Refer to `docs/PROJECT_STATE.md` for the release and acceptance evidence, and to the default-on checklist above for still-open native A/B and cross-device validation.

## Registered stats rollout (006 migration)

`cloudbase/sql/006_registered_personal_stats.sql` is a **create-once production DDL**, not an idempotent rerun. Before execution check the CloudBase environment ID `ggman-d4gioqqcz434d9e4d` and inspect the proposed four tables and four RPC signatures with `to_regclass`/`to_regprocedure`. Do not execute if a conflicting partial schema already exists; review and reconcile first. Operator execution must be followed by read-only `pg_class.relrowsecurity`, `pg_policies` and `has_table_privilege/has_function_privilege` checks, then real authenticated-A/B/no-header/anonymous bearer gateway calls including a legacy import replay and optional ranking opt-out. Verify that repeated login doesn't reset opting out; duplicate import doesn't add counts/days; two devices sharing one registered identity don't double-count the same newly observed PUUID; original local `personal-stats.json` and recovery remain intact. Official 3.5.64 was signed and enabled on 2026-10-10 after schema/catal​​og, mock-role A/B, eight live anonymous/no-auth RPC denials and final CI passed; native user A/B/cross-device migration remain operational follow-up checks. Do not re-run create-once SQL 006. Telemetry must stay consent-bound, not silently become a registered-account tracker.

## ESC in-page relocation and live-game acceptance

For patches to the ESC workflow, verify the sole user entry is LOL 工作台 → 我的 GGman, and that standalone Settings/tray ESC items are gone. Verify detection by an open League process (both MainModule and WMI fallback when needed), persisted GGman game directory and Windows uninstall registry; an unrelated `Config` must not be accepted. Never require a game/process shutdown solely for backup/restore. Check actual read permissions and file lock responses, local pre-restore backups, successful in-use unlocked file replacement, rollback on failure, and whether an active Riot/Tencent League client rewrites settings on exit. Runtime and in-game persistence cannot be certified by Windows CI alone. Publish only a signed, publicly verified 3.5.x Release through the normal one-click update channel.

## League regression checklist

For automation changes verify at least:

- Lobby auto-search reacts without an artificial first delay.
- one stable Lobby does not generate duplicate search POSTs.
- a true failed search can retry; an already-applied ambiguous write does not duplicate after queue-state reconciliation.
- ReadyCheck reacts immediately; a true failure can retry; final Accepted/Declined state stops writes.
- no secondary Gameflow poll loop was introduced.

For desktop visibility changes verify InGame hide and post-game ownership restore for default ball, sprite/VPet and user-manually-hidden states.

For Mayhem changes verify percentage units, full content and load speed; do not casually change the service/cache/network path.

## 海斗榜来源健康监测

正式工作流：**FACM Mayhem Source Probe**（[mayhem-source-probe.yml](../.github/workflows/mayhem-source-probe.yml)），按 UTC cron `17 */6 * * *` 运行；涉及 Mayhem 源码的 push/PR 也会触发。GitHub Actions 的定时运行存在平台排队偏差，不应据此假设准点执行。

1. 在仓库 Actions → **FACM Mayhem Source Probe** 打开最新的 `schedule` 运行，查看 **Run live Mayhem source probe** 步骤，而非只看工作流总状态。PR 上探针 job 有 `continue-on-error`，步骤失败不等于工作流总状态一定失败。
2. 查看运行摘要中的 **Mayhem ranked source health** 或展开步骤日志。每个来源分别报告 `name`、`patch`、`rows`、`complete` 和 `official_patch_match`。还会报告 `complete=N/3`、`official_patch`、`current_patch`、`selected`。
3. `complete=true` 代表解析出连续、无重复、数值有效的完整前十名；`official_patch_match=unknown` 代表本轮未取得腾讯官网补丁，**不能认定官方版本已校验**。同补丁的多个第三方网站可能使用相同的腾讯统计基础，并非独立比赛样本。
4. 至少两个来源完整且（官网版本可读时）与官网一致，为当前冗余目标；少于两个发出 **degraded** 警告，但最终攻略仍能正常展示时不直接判定整个客户端故障。最终英雄攻略、榜单、图标、强化等完整性不满足 smoke 合约时，**Run live Mayhem source probe** 步骤失败。
5. 出现降级或失败时，先区分网络不可达、HTML 结构变化、榜单不足 10 条和补丁过期。对比至少连续 2–3 次定时结果，必要时取近 14 天的 `mayhem-source-probe-<run-number>` 日志 artifact；不能只拿一个 PR 的绿色勾号证明长期可用。

2026-10-11 的 [`main` 实时探针 #38103524059](https://github.com/xianyumht-cmd/facm/actions/runs/38103524059) 已成功：Hexdata `0/10`、补丁未知；ARAMGG `10/10`、26.20；ARAMMayhem `10/10`、26.20；腾讯官方补丁 `unknown`；自动选择 ARAMGG。此前 10 月 9 日定时探针多次以 `Top-ten ranking is incomplete` 失败。此处记录的是观测，不意味着 Hexdata 故障原因已定位或未来六小时运行一定成功。

**排查原则：** 来源检查是既有 Windows CI 的一部分，不在 GGman 客户端新增轮询、账号凭据或新版本发布。修复数据源需在任务分支改动并重新通过 Windows Build、UI Text Contract 和实际 live probe；定时探针数据波动本身不自动触发在线客户端更新。

## Rollback / incident response

If a new release has a blocking defect:

1. stop further publishing;
2. do not mutate an existing Release asset in place;
3. prepare a new patch version from the last known-good source plus the fix;
4. use `force_update` only when the impact justifies it;
5. keep evidence/logs needed to reproduce the issue.

If CI breaks after cleanup, first check for references to removed 4.x projects/scripts/workflows rather than restoring the entire 4.x tree.

## Repository hygiene

Current worktree should not contain FACM4 solution/projects, 4.x migration/bootstrapper code, 4.x-only workflows, CAB/BOOT release tooling or the old heavyweight publisher. Git history remains intact.

## CloudBase schema migrations

CloudBase production schema changes are explicit and must be applied before a client release depends on them. Repository SQL lives under `cloudbase/sql/`. Migration idempotency varies: notably, `005_esc_profiles.sql` intentionally uses `CREATE TABLE` and must **not** be re-executed after initial installation. Inspect actual schema and RLS before any follow-up migration.

For the personal-stats/ranking feature, apply `cloudbase/sql/002_personal_stats.sql` in the existing `ggman` CloudBase PostgreSQL SQL editor before enabling a release that exposes anonymous ranking. The migration:

- adds `ggman_devices.ranking_opt_in` (default false);
- adds the `ggman_record_account` RPC, which derives owner identity from `auth.uid()` and upserts only hashed account history;
- adds the `ggman_get_personal_stats` aggregate RPC, which returns only the caller's account count/rank/population/percentile;
- grants RPC execution only to `anon` / `authenticated` and does not relax table RLS.

After applying it, verify in SQL:

```sql
SELECT column_name, data_type, column_default
FROM information_schema.columns
WHERE table_schema='public'
  AND table_name='ggman_devices'
  AND column_name='ranking_opt_in';

SELECT routine_name
FROM information_schema.routines
WHERE routine_schema='public'
  AND routine_name IN ('ggman_record_account','ggman_get_personal_stats')
ORDER BY routine_name;
```

Then run one real client acceptance: enable anonymous ranking in “我的 GGman”, connect League once, verify a hashed row appears in `ggman_account_history`, and confirm the UI receives only aggregate ranking results. Never paste service-role/server API keys into the client to bypass a migration/RLS problem.
## 2026-11-08 — Workspace shard and cold/warm opening checks (candidate)

Run `--unified-workspace-smoke` in the release-candidate Windows executable to
check the registered quick-message/advanced-tools, basic/advanced Player,
Mayhem, recommendation, live and ARAM bench routes, command isolation,
render-readiness contract and protected dismiss conditions. The existing Glass
WebView2 Windows workflow must also render the offline HTML and gameplay overlay.
On a real Windows 10 x64 machine, compare first click versus reopen after close,
including all active skins and 100/125/150/200% DPI, looking for black/blank
frames, hover/focus theft and unexpected native fallback. Inspect startup timing
in `facm-YYYYMMDD.log`, and measure the full GGman + WebView2 process tree both
before first opening and while the control center is hidden. Confirm forced
update/install and cleanup cannot be dismissed, and ChampSelect auto-popup is
unaffected. Do not treat source checks or HTML screenshots as a native-paint test.
For the expanded shards, explicitly exercise basic Player → advanced history →
back, remote-region detail → back, Mayhem query → cancel, recommendation apply →
home, and live → bench → home. Confirm stale results never render after navigation
or account replacement and no duplicate refresh occurs at WebView2 readiness.
The next shard candidate also requires all navigation IDs to be present in the
registry and a focused walkthrough of dashboard → advanced dashboard, presence →
customization, automation settings, appearance/pets, cloud sync, cleanup preview
and signed update. Assert that a queued command from a different page cannot
publish cloud state, confirm deletion or start installation. During a forced
update, only its explicit command allowlist may execute, and back/home must
stay blocked. Compare same-window back-stack behavior to the pre-shard candidate.

The unified workspace smoke now checks dashboard/live JSON shapes, live's
24-player bound and independent per-instance null-module behavior. On Windows
10, repeat dashboard summary → advanced respawn → home and live/SGP → another
route during a slow read and after changing League accounts. Confirm only the
active page receives data, no old session repopulates it, and hiding/reopening
still reuses a single WebView2. Four Windows GitHub workflows are necessary
but cannot replace actual League client/DPI/GPU acceptance.

Additional per-workbench smoke covers independent history/Mayhem/recommendation/
presence/profile instances, their missing-module responses, JSON shapes and
route-gated message dispatch. For owner acceptance verify Player → advanced
history → Player preserves the shared list; local detail → remote regional
detail never shows a stale selected match; Mayhem icon messages arrive after
the text without blocking it; recommendation apply cancels on route/account
change; presence conditional write cannot overwrite external client changes;
and local profile stats updates unsubscribe on workbench disposal. Windows CI alone does not
prove live Tencent account/session behavior.

The next owner acceptance pass should switch rapidly between local match A,
remote match B and local match C while network detail requests are pending,
then navigate away and replace the League account. No stale detail, radar,
timeline or replay-result JSON should appear after a later selection or route
change. Compare advanced list reuse after Player → advanced → Player and the
cross-region Riot ID/server search after refresh. Separately, visit presence
advanced customization, load a champion's permitted skins, switch account
during a catalog request or profile write, and confirm `session-changed`
without applying a stale change. These scenarios require real Windows/League
acceptance beyond the four source/build/Glass/UI workflows.

For the configuration adapter slice, check quick-message edit/save/send and
immediate route departure while a send is pending; repeated opening of auto
selection during a slow champion-catalog read; pause/pick/ban settings; postgame
honor strategy; matchmaking stop policies; and advanced reply/invitation/rank
settings. Rapidly change routes during readiness and replace the active
efficiency module; only the current page's `*-result` or catalog message should
appear. The strict native request validators must still reject unknown fields,
invalid hotkeys, controls and unsupported rank or queue values. Verify exact
candidate-head Windows CI before operator acceptance.

## Public-product interface pre-release gate (2026-11-08)

This extends, rather than replaces, the signed publisher and four Windows
CI requirements below. For GGman UI/copy changes:

1. Inventory the visible control-center routes, native fallbacks and live
   companion. Confirm every button describes its result; show readable
   Chinese labels and player-oriented empty, busy, success and failure states.
   Preserve GGman/LOL/ARAM/KDA/CS/OP.GG/Riot ID and other recognized names.
2. Review navigation keyboard focus, Escape/Back/Home, search and form labels,
   status announcements, dark/light skin contrast, scroll/flex reflow and
   reduced-motion support. Do not add background processes or network polling
   solely for UI presentation.
3. Keep server-stat identifiers and configuration keys unchanged. When
   translating League match metrics, map only the text displayed to the user;
   ensure no fabricated zero, ranking, status or unsupported game mode appears.
4. Parse the production HTML script, run narrow League/UI text smoke tests,
   and obtain four exact-head Windows workflows: Build, Glass WebView2, UI
   Text Contract and Mayhem. Do not claim browser screenshot/Win10 DPI/Chinese
   LoL success from code checks alone.
5. Merge the task PR once gates pass; allow
   `.github/workflows/publish-3.5-lightweight.yml` to sign and verify the
   official GGman.exe/FACM.exe, then publish `online/version.json` last.
   The owner tests the installed formal update on a real device afterward.
