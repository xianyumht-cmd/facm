# HLMD consolidated Windows field validation

Use one normal Windows Tencent installation with the same suspended/active applications, display mode, account, region, launcher and build for any comparison. Record the exact Tencent build, authorized mechanism, local time, cue expected, cue observed, and `pass`, `fail`, or `unavailable` for each applicable row. Screenshots or traces should contain only the relevant UI region and aggregate results. Keep raw files local and share a redacted summary. Initiate no purchase, gameplay mutation or protected-component change for this checklist.

In the follow-up candidate, open **Client status → 导出实机验收诊断**. The native **More** menu offers the same one-click export. The ZIP samples League process metrics only in GGman’s Windows session; an unreadable session yields partial or unavailable coverage. Windows application-log incidents are machine-wide observations, not assigned to that session. The ZIP also includes startup evidence plus brief, source-backed B1/I8 observations when the account and idle lobby stay stable throughout the probe. It omits application logs, LCU connection details and player identities. In B1, the event submenu config is separate from actual visibility and resource loading. In I8, the probe counts owned rows and unowned rows referencing splash art in the official Ashe inventory, plus disabled/unknown evidence. It does not render a preview or certify that a reference loads in the official UI. Complete the applicable visual rows of the checklist on the real client.

[Accepted source evidence](contracts/lobby-core-review.md) establishes the expected behavior. Use a single pass through the relevant pages for B1 and I8, and reuse the approved test host for I2, I3, B4 and I7 if one is available. Payloads, credentials, account/participant identifiers, URL queries and original unredacted captures are outside the result.

| Stage | Minimal experiment | Acceptance evidence |
|---|---|---|
| WP3 · B1 landing first, then each promotion category | Start with the home page and one supported reversible landing setting. Capture default, changed and restored. Repeat separately for activity, esports, skin recommendations, livestream and store as their authorized controls are identified. | Category inventory with visible/suppressed/absent-at-baseline, resource-load observed/avoided/unverified, first usable lobby frame, CPU and memory, and checks for required notices, navigation and ordinary store access. A blank baseline is inconclusive for that promotion. |
| WP3 · I2 | With a current-version authorized developer channel, attach to the lobby and observe a non-sensitive page state or a plugin initialization error. Reload and close. | Correct page identity, same approved interface before and after reload, and disposal on close. Without an authorized channel, record the build and capability as unavailable. Existing GGman Windows diagnostics can accompany the report. |
| WP3 · I3 | In one approved host and page slot, mount a single typed read-only component. Navigate away, reload, disconnect, and switch account in the test host if available. | Verified in-page placement, mount/unmount events, no obsolete state or dispatch after disposal, and usable keyboard/focus at the chosen Windows DPI. |
| WP3 · B8 assets | Refresh GGman’s asset overview and compare confirmed owned counts, balances and mission status counts with the same account in the official client. Keep unavailable categories separate. | Known empty categories show zero; uncertain loot or mission counts yield a partial result and leave other verified values visible. No purchase, claim or refresh mutation. |
| WP3 · B12 display placement | Save window placement on a second extended display. Change display enumeration order, restore, then disconnect the saved display and restore again. | A unique unchanged monitor interface still selects the saved display after GDI renumbering. A missing or ambiguous saved interface leaves the window in place. Check mixed DPI, content layout and the legacy name-based record separately. |
| WP3 · B10 UX recovery | In the idle lobby, request explicit interface recovery with the client normally visible, then compare with a minimized or otherwise unavailable window. Observe without forcing foreground activation. | Distinguish replacement process detected, matching visible window observed and actual page rendered. A process-only result is not a recovery of rendered content. |
| WP3 · B4 | Using the verified layout owner, change an ordinary item and a custom entry, then restart and restore. Exercise Play separately. | Actual order, preserved essential routes, persisted layout, default restoration and next supported version compatibility. |
| WP4 · D4 | Capture sanitized draft-time visibility and verify the exact corresponding outcome with the existing My Matches export. Repeat across ordered collection windows. Only assess in-page placement after an estimate passes out-of-sample evaluation. | Per-patch/queue/phase cohort sizes, matched baseline and candidate scores, coverage, calibration and uncertainty. Report unavailable on unsupported input. No account data or official-looking prediction. |
| WP6 catalogue evidence · I8 | Open the official Collections champion detail view. Browse one owned skin, one unowned skin with available art and one disabled or unavailable item. Leave the preview and recheck known state. | Actual lobby presentation, correct ownership/preview states and unchanged inventory and loadout. Separate absence of assets, page restrictions and a failed user entry. |
| WP7 · I7 | In an authorized resource slot, enable one licensed example each for icon, sound, background and font as supported. Reopen, restart and restore defaults. | Evidence per asset type of original placement, effective user setting, missing-asset behavior and default restoration. |

## B1 process samples and comparison

Run the repository script from the interactive Windows session that owns the client. Use a new trial ID per surface and keep the build, sampling window and settling delay fixed across all three runs. After setting up each page, leave the target in the same foreground state for sampling. The script observes three known process names in the current desktop session. It reads process metrics without changing the client. CPU is percentage of one logical core, so the desktop total can exceed 100%. Memory represents process sums, and the working-set sum can include shared pages. The reported peak is the highest sampled aggregate. A process restart, missing group or insufficient valid intervals can leave metrics empty. The aggregate requires a unique backend and UX in the session and at least one renderer. Process names and session membership establish the observation scope. Use the normal launcher throughout.

```powershell
$trial = [guid]::NewGuid()
$build = '16.23.840.6595' # Replace with the installed build.
$sample = @{ TrialId = $trial; ClientBuild = $build; Surface = 'landing'; Seconds = 30; SettleSeconds = 5 }

.\scripts\Test-HlmdLobbyField.ps1 @sample -Stage baseline | Set-Content -Encoding UTF8 baseline.json
# Apply a documented, supported change in the approved client or test host.
.\scripts\Test-HlmdLobbyField.ps1 @sample -Stage changed | Set-Content -Encoding UTF8 changed.json
# Restore the original setting and bring up the same surface.
.\scripts\Test-HlmdLobbyField.ps1 @sample -Stage restored | Set-Content -Encoding UTF8 restored.json
.\scripts\Test-HlmdLobbyField.ps1 -Compare baseline.json,changed.json,restored.json
```

The comparator validates capture compatibility and reports both deltas relative to baseline. Record first usable frame with a timer from the same launch cue. Record resource loading only when an authorized diagnostic interface or trace confirms it. If the restored measure has drifted materially, repeat the trial under stable conditions. Metrics alone do not certify visual, load or navigation acceptance.

## D4 offline calibration study

In the follow-up WebUI, **Client status → 开启选人样本采集** asks for explicit consent for the current game-client account and GGman run. Collection is off at startup and stops on disconnect, account/session changes or when manually disabled. Reconnecting does not resume collection without fresh consent. Use normal play; the existing Gameflow observer schedules bounded reads. Pending samples are held in memory and are written only when a matching verified, completed result is available. If the scoreboard is skipped, one exact local match-history lookup is allowed after an observed match returns to the lobby. The private JSONL is at `data/draft-evidence.jsonl`. It retains up to 1,024 phase rows, discards private pairing identifiers before writing, and is accepted directly by the evaluator below without a separate outcome directory. Unsupported/masked observations, remakes or unproven pairs are skipped. No sample rows are included in the field ZIP.

Run `python scripts/Test-HlmdDraftCalibration.py --self-test` to check fixtures. For real data place one UTF-8 JSON object per line in a local file and keep that file outside the repository. For manually verified outcome pairs, use the strict fields below.

| Field | Meaning |
|---|---|
| `episode` | Newly generated local 32-character lowercase hexadecimal episode key, shared by distinct phases of the same match. |
| `patch`, `queueId`, `phase` | Actual major.minor patch string, positive queue ID, and `BAN_PICK` or `FINALIZATION`. Retain at most one observation per episode and phase. Use a queue with standard two five-slot teams and binary outcomes. |
| `observedAtMs`, `outcomeAtMs` | UTC epoch milliseconds when the draft features were observed and when the resolved outcome became available, respectively. |
| `ally`, `enemy` | Five slots per side. Use the confirmed selected champion IDs only when visible at capture time. Use JSON null for unknown, unselected or hidden slots. |
| `allyRoles`, `enemyRoles` | Optional five slots aligned with the matching side's champion array. Use the assigned draft role (`TOP`, `JUNGLE`, `MIDDLE`, `BOTTOM` or `UTILITY`) if exposed when captured. Use null otherwise. |
| `won` | A confirmed binary allied outcome. Include completed win/loss games only. |

For a local join to existing GGman JSON match exports, replace `won` with `gameId` (decimal string) and `selfChampion` (confirmed own champion in the allied draft). Use a clean directory of v1 exports from **My Matches** and add `--outcomes-dir <directory>`. The script joins by exact game ID, matching queue and selected champion. It rejects ambiguous games and matches lacking a resolved win/loss. The import initially supports CLASSIC match exports. Other validated five-slot samples can use the sanitized binary-outcome format above. Use only official readings available to the player when compiling draft snapshots. Keep both local join files private. The aggregate result contains no game or episode IDs and no input paths.

```powershell
python scripts/Test-HlmdDraftCalibration.py --input draft.jsonl --outcomes-dir my-match-exports --calibration-start-ms $calibrationStartMs --evaluation-start-ms $evaluationStartMs
```

Choose both cutoff timestamps before evaluating. Training outcomes must be available before the calibration boundary. Calibration outcomes must be available before the evaluation boundary. Boundary-crossing records are excluded. Group by patch, queue and phase. The candidate uses shrunken training-only champion rates and uses a champion/role adjustment where that combination has enough evidence. It calibrates score bins on the middle cohort and reports Brier, log loss, coverage and calibration-sample uncertainty on the held-out cohort. Compare the baseline and both candidates on their shared evaluation rows. Sparse or unavailable inputs yield abstention. The default minimum is 30 samples per required cohort, feature and calibration bin. It is a study control and establishes no release-quality threshold. Synthetic fixtures test machinery. Live paired samples and the official page gate are still required.
