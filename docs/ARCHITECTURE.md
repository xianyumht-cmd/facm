## 2026-12-29 — Home group invitation

GroupInvite.* keys in the regular [Text] catalog own both display text and the public QQ destination. The WebView receives display strings via JSON on home navigation and catalog reload. Destination settings stay in the native handler. Both delivery paths require the configured QQ short link to resolve to the configured group number, with a second settings check after the network request.

The home page can send only the fixed join-ggking and join-ggking-web commands. The native handler checks the active route and update state, resolves the configured QQ short link on demand and verifies the destination host and group number. Invitation parameters stay in memory. The browser fallback opens the original HTTPS link. QQ owns membership confirmation.

## 2026-12-29 — Local random quick messages

The WebView2 random tab owns a separate draft. TXT and JSON imports are read in the page, merged and deduplicated without uploading paths or file content. The route adapter sends the chosen key and a JSON array to the module for validation. LeagueRandomMessageKey and LeagueRandomMessageLibrary live in the existing local settings and recovery files only. Neither field belongs to the cloud snapshot. A failed write restores both values.

The existing panel timer observes a standalone F1–F12 press, including while the ten-slot panel is disabled. The configured hold key and modifier combinations suppress random selection. Existing registered shortcuts have priority. Only a fresh press during connected InProgress with the game foreground can pick a message. An empty library never sends and there is no built-in dictionary or fallback to fixed messages. The shared sender retains cancellation and foreground checks.

## 2026-12-29 — In-game quick-message panel

The native quick-message dialog has an independent ten-slot tab. The unified WebView2 workspace renders ten editable slots in its own tab with a separate save command and draft. The in-game WebView2 surface uses the shared browser environment and a non-activating host for pointer hit testing. Each settings change requires a matching render acknowledgement before selection. The native release remains available for compatibility. The INI, recovery list, cloud snapshot and portable restore use LeagueQuickMessagePanelKey and LeagueQuickMessagePanelPresets. Missing keys disable the panel. No new settings files or retention rules are needed.

LeagueEfficiencyModule owns LeagueQuickMessagePanelHost. A 30 ms UI timer runs only for a configured key. It samples hold and digit edges, checks connected InProgress and the game foreground, and rejects a held key after loss of eligibility until release. The external tool window uses WS_EX_TOPMOST and WS_EX_NOACTIVATE. Setting the WinForms TopMost property during construction was observed to activate the window on handle creation. Mouse and digit selections share one callback. The existing in-game sender waits up to 25 × 20 ms for modifier release and checks focus and configuration while waiting. Lobby, champion select and the existing four slots keep their own routes.

## 2026-12-09 — One-click settings and champion rating portraits

`LeagueAutomationPresets` projects fourteen existing toggles into one atomic AppSettings update. The undo value stores only one previous managed bitmask in the existing settings/recovery files, with no new file or cloud field. Both presentations derive the current label from actual toggles. Configured champion loadout presets and recommended loadouts remain exclusive under the existing controller. Missing pick, ban and invitation preferences stay off. New activations wait for a subsequent observed Gameflow phase; disabling flows into existing cancellation and queue-window restore. No additional observer or polling loop.

The Runtime Companion retains draft-scoped slot positions by champion identity and draws ratings over portraits. A confirmed mode/role uses its own dataset. Mayhem applies existing source priority and `InferTier` to rank-only entries, and reads only the corresponding same-patch champion-detail rating for uncovered rows. The parsed detail cache is bounded in memory; same-source/patch updates merge successful coverage, incompatible changes invalidate it. Native and Glass keep presentation and rating updates independent of revision-scoped writes.

## 2026-12-09 — Runtime Companion bench ranking

The existing draft controller owns one bounded ranking request and an immutable champion-ID label projection. A shared local champion-summary read joins exact identity aliases to the existing Mayhem/ordinary ARAM/role-qualified Rift source caches; existing mode, draft, and client-session fences reject stale results. The ranking services are available to Native as well as Glass. Both surfaces render the same projection above existing choice portraits, including unknown and source-patch tooltips. No new Gameflow or mutation owner; no per-portrait network request.

## 2026-12-04 — DLM candidate ownership

`StorageMaintenanceModule` schedules bounded independent owners, `OwnedFileRetention` and `OwnedTreeBudget` verify eligible objects, `StorageCapacity` admits writes, and `PortableFileMigration` verifies content before transfer. DPAPI cold archives and highlight stores use portable data. Component version cleanup requires content receipt and inactive process. `UpdateDirectoryLease` coordinates updater processes; `StorageManualCleanup` fingerprints a single-use preview shared by Native and Glass. Browser cache clearing uses supported runtime API, preserving legacy shared profile. `StorageCensus` exposes bounded metadata only.

## 2026-12-04 — Local ESC primary configuration

`GgmanAutoSyncModule` owns `LocalEscSyncService` and reuses its bounded gameflow-driven summoner observer in local mode, verifying connection generation and League session before publishing the hashed account marker. The service serializes manual/automatic work, cancels stale login tasks, and uses `LocalEscProfileStore` plus existing `EscSettingsBackup` allowlist and readback/rollback under a common restoration gate. `LocalProfileShard` and the native ESC form share the service; page disposal removes only the UI observer. `LocalEscAutoApplyEnabled` persists in settings.ini independently of cloud preferences. New automatic operations write only fixed root-local snapshots, not legacy timestamped history.

## 2026-12-04 — 3.5.96 release pet-asset gate recovery

PR #377 merged at `8dec9767` after four exact-head CI jobs passed. Publisher run 47157805282 failed twice at `--animal-pet-test`: job 144436552389 (55-second cancellation), job 144474696772 (120-second MSBuild timeout). At that failure the production manifest remained v3.5.95; v3.5.96 was subsequently enabled at 55f6fc94. SpritePetAssetService previously used ResponseHeadersRead followed by uncancellable ReadAsByteArrayAsync; now reuses the existing bounded cancelable reader under a linked 12-second total deadline. Local gate validates six actual built-in Sprite assets and seven deterministic legacy layout fixtures plus cancellation and grid contracts; separate live source probe validates all seven original external assets without cache and fails independently. Real external health and actual Windows field acceptance are not established by the local gate. The fix merged as 3d647013; signed v3.5.96 was subsequently published.

## 2026-12-03 — Approved sidebar V2

Owner approved the V2 interaction prototype: remove brand header, keep a collapsible searchable sidebar with 23 registered routes and 14 exact section destinations, and use the home page for real gameflow, four persisted automation settings, common actions and compact shortcuts when collapsed. Existing theme variables, native route/phase/update/cleanup guards and business owners remain; no simulated state or duplicate WebView2 host. Candidate 3.5.96, pending exact-head CI and real Windows acceptance.

## 2026-12-03 — UI integration first slice

The AutoSelectionShard owns the advanced editor and routes typed profile read/save/import/export to the existing settings owner and Akari codec. Profile reads reuse the existing throttled group directory, are cancellable, and persist only after explicit save with a baseline check. The Live shard requests companion recovery through the existing LeagueHubModule; it does not create a parallel owner. See [UI integration ledger](UI-INTEGRATION-LEDGER.md).

## 2026-12-02 — Client incident evidence and lifecycle arbitration (B10/B11)

The League client module owns one lobby lifecycle gate shared by explicit UX recovery and every lobby close entry point. Each holder keeps it through process readback and any approved fallback. The repair writer also retains its existing settings gate. Native and Glass request recent Windows incidents from one repair-service scan slot on demand. The diagnostics ZIP and repair status share a bounded typed event-log reader and keep their independent output scopes. The repair status uses the same validated desktop inventory as both lifecycle operations to show current process counts separately from the machine log.

## 2026-12-02 — Client UX recovery (B10)

The repair writer shares its one operation gate with existing UX settings and owns the explicit recovery transaction. It uses the cached LCU owner and pooled HTTP lease, plus the current-desktop process inventory. A backend-owned stop/launch transaction has one bounded completion budget independent of view lifetime after dispatch. It authorizes the second command only after stable absence and fresh backend and phase verification. Recovery projects a stable new UX process on the original backend. Login readiness has its own diagnostic path, and the existing Gameflow monitor owns normal rediscovery.

## 2026-12-02 — Client status observations

The startup probe projects four readiness gates and an optional login queue under one loopback lease and one HTTP deadline. The shared insight owner reads the local incident ticker and shutdown notification independently during supported lobby and queue phases. Their requests use the ordinary client pool, per-resource response bounds and isolated failure handling. Native and Glass render the shared projections after the existing session/account and view checks.

## 2026-12-02 — Sanitized minidump fault projection (I9)

Schema 4 of the same diagnostics entry validates each interpreted minidump stream against physical file and directory boundaries. It uses the documented access operation, joins the exception thread to a unique thread-list entry and checks file ranges for the declared context and stack. A known fault module gains a PE timestamp and image size as build evidence. The collector keeps absolute addresses, paths, arbitrary labels and payload bytes out of the archive. It continues to read on demand with the existing scan and output budgets.

## 2026-12-02 — League lobby close lifecycle (B11)

The shared Efficiency action owner serializes lobby close across the Native and Glass buttons and the global shortcut. Its typed quit method uses the existing authenticated session transport and has a fixed path. A native inventory of the current Windows desktop session keeps the game process independent, rechecks original process identities before a compatibility close, and verifies absence over consecutive observations. A replacement ends the operation and stays outside its target set. Exact executable name, creation time and desktop session are checked on a retained handle before termination. Status and sanitized diagnostics count observed exits. Process observations run only during an explicit action and stop on module disposal.

## 2026-12-02 — Friend roster presentation (B5/B6)

The existing social management snapshot optionally projects allowlisted activity from each friend payload. Other friend readers skip the projection. Native and Glass consume the same sort orders built from original command indices; query and group filtering run in the current UI. Only the management snapshot can authorize actions, so ordering, text or activity never changes command authority. Details suppress game metadata when the friend is offline, unknown or mobile. No new event subscriptions, polling or profile lookups are used.

Explicit batch removal captures up to eight verified friend identities from that snapshot. It holds the same social mutation gate while reusing the ordinary deletion, fresh-owner and readback path for each selected identity. Confirmed removals can change list indices, so each later removal resolves the originally selected identity in the latest observed roster. Only confirmed steps count as removed. Any stale, rejected or unverified step ends the batch.

## 2026-12-02 — Match history export and share image (L1)

Native scoreboard and Glass advanced history reuse the current verified match breakdown. The shared exporter builds a bounded allowlisted JSON projection and renders the confirmed history subject's standalone PNG through Windows GDI+. It has no client transport, background observer or upload path. The PNG contains only champion and match statistics. The JSON uses per-match participant slots and a decimal string game ID. Existing session and route owners validate the operation before opening the system save dialog and before publishing. Glass checks a revision of the displayed detail even when two sources return the same numeric match ID. A same-directory staged file keeps an interrupted render from replacing a previous export.

## 2026-12-02 — Verified Arena rating and timeline attribution (G1)

The same scoreboard topology supplies both Arena comparisons and the native-only review context. Duo and trio sizing is selected by verified queue identity. The review cross-checks the history roster and explicit subteam outcomes before using the existing Akari scorer. Participant-level and nested history subteam fields converge on one validated group and placement. The review uses matched participant identity to attribute events when source fields permit, keeping player identifiers and proof data native.

## 2026-12-01 — Arena subteam postgame comparison (G1)

The shared postgame scoreboard owner projects source CHERRY subteam IDs and placements independently of the enclosing team array. The local identity selects the source-sized squad. The lowest placement number among other squads supplies a benchmark only when unique. An unavailable legacy scoreboard may trigger one on-demand game-client stats read for an exact EndOfGame CHERRY match and checked account. Known source quantities are never joined across those payloads.

## 2026-12-02 — Per-match event capture (F2)

`LeagueLiveModule` owns the highlights worker and uses the Dashboard's existing Gameflow observation. Arming is an in-memory choice for one authenticated match and needs local Gameflow and loopback roster corroboration. The two-second event wait runs only while armed. The bounded cumulative reader retains the previous cursor, groups new events into one trigger per observation, resets its baseline over failures or time spent encoding and ends on positive GameEnd or missing cursor evidence. Capture and publication verify the same account, game, client session and window. Native and Glass subscribe to capture state only while their corresponding views are open. Glass sends counts and status independently of roster availability.

`LeagueHighlightWindow` captures the verified foreground game HWND's client area using Windows `PrintWindow`. It rejects empty frames and changed HWND, process creation or surface size. `LeagueHighlightWorker` launches the same executable in an internal frame-only mode under the existing child-process job. It receives the window identity and requested encoding over fixed startup arguments and redirected standard streams. The parent waits up to two seconds for the handshake and 750 milliseconds per frame. Stop and timeout retire that helper. The helper verifies the foreground window on both sides of the native call and emits bounded encoded frames. The parent stages PNG or six-frame-per-second MJPEG AVI files and publishes them atomically in a fixed user-local directory. Each three-second clip starts from the triggering screenshot frame when both formats are enabled. Retention applies only to the app's generated names and runs outside the capture state lock. The final rename and stop request are serialized. Real renderer behavior, Win10 playback and low-end process cost remain subject to field acceptance.

## 2026-12-02 — Live roster scoring and team attribution (F1)

`LeagueLiveDataService` owns the visible Native and Glass read. The live view brackets the fixed local player-list request with authenticated Gameflow/account evidence before releasing scores. `LeagueLiveScores` checks the local PUUID against both Gameflow rosters, matches the player list by explicit Riot ID or known legacy name, and requires a second roster identity because the player list carries no game ID. CLASSIC, ARAM and Mayhem attach peer scores only when their relationship to the local player agrees in both sources. Other layouts can show the verified local score. Raw Gameflow slots remain available for existing consumers. Presentation translates them into allied and opposing labels only for a confirmed two-team layout.

`LeagueLivePlayerListReader` is shared transport code for the live view and existing respawn consumers. Its fixed 128 KiB loopback read now applies the two-second deadline through the body. The live module owns its reader. Glass publishes one bounded presentation snapshot with decimal-string game identity and cancels its visible in-game refresh on route departure, hide, phase change or disposal. The Native view uses its existing refresh cadence.

The read-only build advisor retains the draft identity hint for its existing in-game cache lookup. Both visible live-roster surfaces opt out of that hint and use authenticated account evidence for the local row and relative sides.

## 2026-12-01 — Current-match postgame review (G1)

LeagueInsightSnapshot holds a native-only review context created after the existing account-fenced read. An explicit Native or Glass request reuses LeagueEncounterMatchDetailService's current-session history transport for a single local timeline read and, on a standard or verified Arena layout, one lightweight match-details read. LeaguePostgameReview projects allowlisted event labels, known team attribution and the shared single-match Akari scorer. Both views page through the bounded parsed timeline in memory. The browser receives one page of up to 24 display rows per message, and its page commands require the active review revision. Insight refresh and route or phase changes cancel the work and retire its result. Both source reads retain distinct unavailable states.

## 2026-12-01 — Same-match postgame team comparisons (G1)

LeagueEndOfGameStatsService retains the scoreboard's raw numeric identity and nullable neutral-minion count for in-process projection. LeagueInsightPresentation overlays up to three own-versus-opposing team lines from the same already game-fenced result. Each metric sums only complete known values across both verified five-person teams. Both surfaces consume the shared text projection without extra LCU reads.

## 2026-12-01 — Explicit postgame player actions (G4)

LeaguePostgameSocialService projects the current scoreboard roster against the signed-in account, friend and block lists, and game-specific report state. It serializes explicit writes across Native and Glass and re-resolves the clicked row by summoner ID and PUUID if the scoreboard order changes. Its typed Matchmaking transport reuses the existing session and HTTP pool. Glass exposes a revision and row indices; writer identifiers and raw report responses stay native. Phase, route or owner changes discard stale drafts and no action runs automatically. Confirmation requires a corresponding state change while the same account and match remain current.

## 2026-12-01 — Conversation keyword visibility (H6)

Native and Glass apply literal comma-separated keywords to the displayed body of each recent message in the existing conversation transcript. Filter text stays in the current view and is cleared on owner change or close. The source snapshot, archive, outbound composer and auto-reply input retain their existing behavior. Glass filters locally without bridge traffic.

## 2026-12-01 — Configured Windows crash dump folders (I9)

LeagueClientDiagnosticEvidence resolves read-only WER LocalDumps folder values for the three allowlisted processes. A per-executable DumpFolder overrides the global value in its registry view. Configured local-volume roots and the historical default are deduplicated and scanned nonrecursively with one shared budget. Ancestors are checked in root-to-leaf order before enumeration. The diagnostics ZIP receives schema 3 of the sanitized projection, with no source paths or dump bytes.

## 2026-12-01 — Group-filtered friend chat (H5)

LeagueFriendConversation binds the selected social row, group and peer to one current owner and account. LeagueConversationService takes a fresh roster and conversation snapshot before opening or sending, checks the participant evidence and projects one recipient to either UI. The shared typed writer exposes an exact create-chat operation and continues to use existing readback for explicit sends. An uncertain creation stays claimed until a later read observes the expected conversation. Its bounded send window is shared by Native and Glass for the lifetime of the app.

## 2026-12-01 — Private auto-reply safety (H6)

LeagueAutoReplyController binds reply eligibility at chat subscription time, then verifies the PUUID, summoner ID and conversation around each attempt. Positive live-message evidence, echo suppression, a bounded replay set and thread-safe attempt reservations hold through the existing scoped write. A changed account requests a reconnect. The friend presence and offline observers reuse the same stream without assuming reply eligibility.

## 2026-12-01 — Friend presence reminders (H4)

LeagueFriendPresenceReminder persists hashed account/platform and friend keys in a local bounded preference file. Social management verifies the account, phase and selected friend identity before a local change. LeagueAutoReplyController fans out verified friends collection signals on the same authenticated socket. An asynchronous observer coalesces bursts, resamples the roster in an account fence, and emits a guarded notification through the existing shell tray. Each connection has its own baseline and a cancellable lifetime.

## 2026-12-01 — Local conversation history (H1)

LeagueConversationService serializes archive operations beside existing conversation actions and revalidates League Client owner, signed-in account and phase before using an account scope and after storage returns. Save reuses the verified selected history read. Search, deletion and export read no remote conversation history. The store hashes platform/account and message keys, writes a bounded DPAPI CurrentUser file atomically under the Windows local application data directory, and prunes it on access. Native and Glass use the same store and bounded result view. Export uses the system save dialog and a minimal JSON projection with display names, timestamps, message text and observed-change times.

## 2026-12-01 — Ranked trend evidence (G2)

LeagueInsightService scopes the ranked notification to the scoreboard and two Gameflow reads. LeagueClientModule compares the verified account and exact session before recording or rendering it. The canonical Gameflow monitor can sample the same reader during its existing wait with a short total deadline and bounded episode attempts. LeagueRankedProgress keeps at most eight in-memory account/platform/queue groups, with sixteen ordinary settlements per group, purged by age and separated by observed tier. Shared insight rendering displays official LP separately from a descriptive rating proxy based on median and quartile differences across wins and losses.

## 2026-12-03 — Aggregate cleanup confirmation (#372)

One internal plan owns the full deduplicated scan. Its fixed-shape summary feeds both the Native confirmation and the scoped WebView2 route. A cleanup review session in the service layer retains the plan. Native and Glass receive a summary receipt, and confirmation consumes the matching two-minute token. The managed executor revalidates scope and filesystem attributes before removal and reports observed deletion counts independently from scan estimates. Candidate collapse uses indexed directory ancestry. Path-bearing legacy diagnostic records are filtered at export.

## 2026-12-01 — Postgame ballot and scoreboard lifecycle (G3/G5)

LeaguePostGameAutomationController keeps one episode across unknown observations for the same LCU owner. The existing honor strategies share one vote ceiling, where zero retains the available-ballot behavior and a positive value counts prior recorded choices. Confirmed subsequent votes use the current ballot baseline. A limited partial ballot may submit once while the same game and a valid postgame observation still authorize it. The existing postgame transport takes only response headers. A verified play-again route rejection can request scoreboard dismissal once with matching game IDs and honor resolution. The return observer distinguishes Lobby from idle after dismissal and from a missing or unrecognized phase.

## 2026-12-01 — Loading matchup guide ownership (E3)

LeagueBuildAdvisorModule receives the existing dashboard observation through LeagueHubModule. One eight-second, cancelable GameStart attempt uses the advisor's existing request gate and shared OP.GG data. The current Gameflow session and explicit local summoner match fence the ranked same-position projection. The service keeps one ten-minute guide result, verifies the current game, account, position and opponent again on lookup, and clones the published recommendation. Native and Glass read the same snapshot with apply disabled and clear the matchup when leaving the loading/live phases. No new poller, process access, public transport or opponent identity request.

## 2026-12-01 — Game launch diagnosis and reconnect (E2)

The existing Gameflow monitor derives monotonic launch observations only during GameStart. Sustained missing process evidence requires 30 seconds of same-owner negative probes with no gap above 20 seconds. Present/unknown observations and phase exit clear that streak. Native Repair and the unified Repair Shard call the existing Efficiency reconnect owner. One manual preflight has a five-second deadline and verifies current session, phase, game ID and patcher state. The existing bodyless writer uses the expected LCU owner. Both entry points share a write claim with opt-in automatic reconnect. Missing observations preserve the claim; an observed owner or recovery-stage exit can retire it. No new timer, process search, background worker or WebView instance.

## 2026-12-01 — Draft composition publication

The companion publishes roster and derived composition under the same state lock; metadata loading remains outside the lock. Reuse projection until the normalized selected/intent/role key changes or metadata arrives. Local observation timeout is not lifetime cancellation. Native interruption text is explicit and withdrawn on recovery. Public range version remains separately identified; no assertion of Tencent patch parity.

2026-12-01 D11/D12: D10 exact d2a7502 all actual jobs passed (Windows 46572918402, Glass 46572918456, UI 46572918397, Mayhem 46572918414). D11 native champ-select JS offsets 668423–669900 show local session/transport timeout, not per-player state. Candidate local observation interruption warning after prior valid draft and six seconds without a session while phase remains ChampSelect; no teammate AFK inference. D12 champion-details source offset ~96000+ exposes tacticalInfo.damageType and playstyleInfo durability/crowdControl. Candidate uses session/draft-bound local champion data and version-labelled shared Data Dragon attack range, assigned positions, unknown denominators and selected/intent distinction. No polling added; single bounded metadata batch, 30s failure backoff, owner reset. Data Dragon patch is separately labelled, not claimed equal to Tencent client patch. Actual inline and runtime verification outstanding; exact new-head CI pending.

## 2026-12-01 — D9 companion recommendation scope

The existing companion controller invalidates the recommendation generation when observed client, draft, queue, champion or assigned position changes; positively conflicting advisor responses are discarded. A stable revision represents the displayed source selection (hero/mode/position/version/source/draft/status), not raw provider bytes; native and Glass capture it before preparation and recheck after preparation and before handing off to existing writers. Known draft identity from the bench observation is retained in prepared plans. Both surfaces execute one explicit click through the existing verified loadout/item-set services, without a separate unbound confirmation command or a busy gap. Glass adds provider version/position and capability gates; no extra polling or network destinations. Actual inline League Client integration remains open.

## 2026-12-01 — Shared exchange arbitration and loadout timing (candidate)

Both production selection paths receive the same LeagueClientModule writer. Writer-scoped weak ownership supplies a single mutation gate for manual and automatic bench/trade operations; delayed automatic work does not hold it, rechecks manual revision and draft before write, and shared champion answer claims permit only the original actor's single explicit 5xx retry with unchanged request/decision. Terminal/explicit-empty evidence retires claims; no new polling owner. Loadout delay is a portable optional bounded 1000–15000ms setting (default 1500ms) with local save result, strict typed Glass route and existing native controls. Both recommendation and preset schedulers use it with one-second known finite deadline reserve, existing two-second loop, and same-draft write fences. Missing timer retains existing compatibility; actual execution latency and Tencent payload acceptance remain unverified.

## 2026-12-01 — Explicit draft exchange lifecycle

Runtime Companion uses the existing serialized bench transaction service for three-family swap proposals and terminal clear. The menu obtains ongoing resources and the original per-ally slot binding only on explicit request; exact typed visible/obfuscated roster aliases correlate slot identity and reject conflicts, source eligibility flags determine per-kind request IDs, and finite timer evidence gates the proposal. Recheck active families after slot reads and revalidate the enclosing draft before POST. Scoped readback proves SENT initiator/responder or the requested terminal state; missing transport is not inactive. A menu epoch invalidates stale observations, while a positively resolved/empty transition retires exact request/answer/clear keys for reuse. No new polling or hidden identity display. Live payload availability and original inline placement remain unverified.

## 2026-12-01 — Explicit champion-select mute scope

Runtime Companion passes the rendered draft and its client owner into the existing mute service. Glass additionally fences the rendered choice revision. Each bounded explicit transaction chooses a verified session read route once, checks owner and roster before/after mutable state reads and after toggle, and validates exact identity tuples and separately namespaced aliases. A malformed/ambiguous identity or uncertain toggle terminates the batch; only confirmed results are counted, and unidentified slots remain distinct. No resident reads or alternate write routes. Installed game-wide emote settings remain separate from the selection toggle.

## 2026-11-30 — Reversible queue taskbar item ownership

The existing queue-window owner exposes only positively observed minimized HWND ownership to the taskbar policy. Optional default-off tray mode uses the existing one-shot follow-up worker for Shell COM and journal I/O. Durable runtime/queue-taskbar-owner.txt intent precedes DeleteTab; AddTab, known owner disappearance or explicit recovery retire the record only after successful reconciliation. An unresolved/invalid record blocks subsequent removal, and explicit retry is bounded per request. Distinguish unissued removal (retire intent without AddTab), issued-but-unverified removal (reconcile), and known gone owner (retire without touching a window). The actual window remains minimized rather than hidden. Device-local settings and existing tray recovery route serve both presentation surfaces; no new resident timer or network request.

## 2026-11-30 — Queue window explicit restoration

The existing window owner distinguishes phase exit (rearm) from current eligibility (restore). Disabling or temporarily losing phase evidence must not cause re-minimization in the same queue. Native/Glass and the existing tray More action share the allowlisted queue-restore operation, restoring only the held HWND/process/start identity. User-triggered retry may reopen the bounded restore budget; no extra timer, no activation or hidden-window discovery.

## 2026-11-30 — Local search response duration

LeagueQueueStatusService shares the timed search sample with LeagueInsightService and the legacy restriction projection. The monotonic reader-call duration includes local transport/discovery as applicable, not actual region/game RTT; it is timestamped, only shown on a valid search response and not persisted. No extra requests.

## 2026-11-30 — Ready reminder retirement and shell dependency

Shell directly consumes the Efficiency event and declares that dependency; the exact dependency contract must include the edge. Settings revision, known phase exit and confirmed LCU owner change fence delivery independently of pending transport. Unknown phase suspends, rather than fabricating a new ready episode. The UI guard checks only a nonblocking session cache (no discovery or lock wait), plus phase, settings and monotonic response age. Reminder preference is device-local and not in cloud synchronization.

## 2026-11-30 — Ready-check notification ownership

LeagueEfficiencyModule subscribes the read-only LeagueReadyReminderController to canonical Gameflow observations. Opt-in local settings are independent of auto-accept, and both presentation surfaces use UpdateMatchmakingSettings. The controller reads the source ready-check binding at most twice per phase/owner episode (900 ms deadline), accepts only positively pending response evidence and fences delayed publication by generation, phase, settings and a short monotonic observation age. ShellModule forwards the guarded event to its existing MainForm tray and system sound; LeagueGameRepairService owns unique lobby-window attention (finite taskbar flash, no activation). No new resident timer, external destination or persistent identity.

## 2026-11-30 — Bounded incident text and insight layout

Strict UTF-8 decode, bounded Unicode-safe plain incident labels and no interpretation of markup. Native insight value labels use literal ampersands and bounded width derived from the current scrollable viewport rather than forcing a horizontal extent; Glass retains the existing wrapping style. No additional timer, network destination or persisted incident data.

## 2026-11-30 — Source-backed service incident insight

LeagueServiceStatusService owns the read-only navigation ticker candidate /lol-service-status/v1/ticker-messages. LeagueInsightService reads it as an independent bounded group alongside search and party evidence in existing applicable lobby/queue views; current account/session and phase checks remain. Native and Glass share a separate server projection. Explicit empty notice array is not a health assertion; unknown severity/shape remains partial or unknown, incident headings/messages are bounded plain text, no link navigation or persisted feed. No periodic request, in-game read or regional health/population inference.

## 2026-11-30 — Queue snapshot timestamp and history classification

Shared insight carries the search response timestamp separately from the optional room lane; visible queue text reports the sample time through the registered UI catalog. Native/Glass remain explicit/phase-driven snapshots, not a continuously refreshed countdown. Late penalty or malformed penalty invalidates an entire pending ordinary history candidate rather than contributing a misleading interrupted wait. No extra LCU request or timer, no change to the history file format.

## 2026-11-30 — Queue remaining-wait reference

The bounded local queue history computes an elapsed-conditioned descriptive quartile range from intervals definitively still waiting beyond the current elapsed time, not the unconditional median minus elapsed or a censored-as-completed estimate. Completed intervals straddling elapsed and all interrupted observations are counted as uncertainty. Five qualifying completions and uncertainty no greater than qualifying completions are required. Native and Glass inherit the shared insight result; only recognized Searching in Matchmaking gets a remaining reference, never Found, ReadyCheck or known low-priority data. No new network reads, timer, persistence format or model dependency.

## 2026-11-30 — Shared queue insight session boundary

Known LCU owner replacement across the concurrent search and party-restriction lanes invalidates the aggregate; a replacement during later lobby groups discards that mixed snapshot. Optional unknown session discovery is not itself positive replacement evidence. Queue active-state parsing rejects contradictory explicit state/flag and malformed explicit state while retaining the source-recognized Found and Searching and legacy flag-only behavior.

## 2026-11-30 — Queue observation evidence continuity

An unavailable or unusable search breaks the ReadyCheck completion fence and invalidates cached lobby queue identity; a fresh continuous sample can restore the observed episode without duplicating the earlier partial sample. Source-recognized QUEUE_DELAY reason also gates ordinary history without relying on numeric penalty fields. The existing Gameflow owner, per-observation deadline, local storage bounds and shared insight projection are unchanged.

## 2026-11-30 — Queue evidence second-pass boundaries

Optional session/party discovery failure cannot discard the independent search result. Malformed explicit queue and penalty fields remain unknown; they cannot silently establish ordinary queue history. Reject implausible elapsed advances against observed phase gap before accepting Found, retain reported elapsed when Found, and share queue text formatting. Persistence remains local-only and outside existing explicit diagnostic/portable settings outputs.

## 2026-11-30 — Party-scoped queue insight (C2)

Existing explicit insight separates `/lol-matchmaking/v1/search` (timing) from `/lol-lobby/v2/lobby/matchmaking/search-state` (restrictions). Optional party lane reads before/after bounded lobby scope and the intermediate error list, filters by current member identity without retaining identity in result, then provides stable queue ID for the local history projection. Search and optional party lane run independently; at most two reads in flight inside this operation, one 1.5s deadline for the party lane. Unknown/unscoped and partial restriction evidence is not presented as verified party state. No new background requests or automation mutation.

## 2026-11-30 — Queue history identity and source semantics (C5)

Source-backed Searching/Found distinction and full low-priority penalty flags constrain the observer; explicit malformed mode is not replaced by unrelated room data. Mode fallback is scoped to current session and continuous search, with at most two attempts under the same 900ms optional budget. Found and ReadyCheck cannot double-count. Typed descriptive statistics are separate from configurable UI text; history is lazy until first record or explicit overview. Unobserved/unknown transitions are not treated as successful matches.

## 2026-11-30 — Queue duration observation (C5 candidate)

Canonical Gameflow worker observes matching local session and bounded search duration only during Matchmaking, after dispatch of current phase; one 900ms optional deadline and at most one lobby mode fallback per episode. Observed ReadyCheck closes one sample, uncertain transitions are censored, resumed search after ReadyCheck is suppressed until phase exit. Local 14-day/256-entry/48-per-mode+platform history persists only day, platform, queue, interval and outcome. Shared insight adds descriptive historical range without replacing live official estimate. No timer, upload or game-process access; unknown platform or mode cannot enter history.

## 2026-11-30 — Runtime companion snapshot dispatch (WP8 candidate)

Glass companion coalesces independent controller snapshot notifications into one outstanding UI callback. The callback reads latest controller state rather than retaining event snapshot copies; the slot is released before rendering so concurrent completions may enqueue one further callback. Explicit user action flows and backend refresh remain unchanged. Gate stops before controller disposal. No new timer or worker.

## 2026-11-30 — Comparative GGman and client diagnostics (WP8 candidate)

Explicit diagnostics collects five CPU groups within one shared short sampling interval: LeagueClient, Ux, UxRender, GGmanHost and GGmanWebView. The latter is scoped to a process-tree snapshot rooted at current host and rechecks executable/start time, not all WebView processes on the machine. Indexed breadth-first traversal replaces repeated full snapshot scans and bounds metric reads. Host peak and WebView aggregate handles/cumulative CPU/individual peak sums supplement existing metrics; separate samples are not simultaneous aggregate peaks. Complete group CPU is reported as MachineCpuPercent; a stable partial sample reports MatchedMachineCpuPercent separately and leaves the group total unknown. No background sampling, no claimed savings without field measurements.

## 2026-11-30 — Hidden unified workspace browser lifecycle (WP8 candidate)

The existing unified workspace keeps one WebView2 owner. A UI-thread-only idle state fences deferred TrySuspendAsync to eligible hidden-home visibility episodes, resumes the existing controller before visible navigation/state synchronization, and reconciles a late suspend completion with current visibility. No timer, new environment, browser process or change to resident League modules. Forced updates/install/cleanup and unready/nonhome routes are excluded. Native suspension is best effort, not a guaranteed memory saving.

## 2026-11-30 — Client startup readiness evidence (A2 candidate)

Existing explicit diagnostics uses its existing LCU HTTP lease for four fixed GET-only startup readiness endpoints sourced from original navigation. Phase failure does not suppress readiness collection; auth rejection stops collection. A single four-second deadline, bounded JSON, fixed projected states and ordered first-unconfirmed-gate assessment; no raw login body, user identifier, credentials, new resident tasks or network destination. Optional Riot launcher counts are not Tencent launcher coverage. No conclusion about login root cause or usable rendered lobby from readiness alone.

## 2026-11-30 — Scoped account notification settings (WP7 candidate)

The existing serialized UX settings transport additionally owns the three fixed account notification fields under LCUPreferences/lol-notifications schema 1. Session and current summoner identity are checked around account reads, before a single idle-phase write and around readback; identity is not exported. This reduces account-switch risk but the upstream endpoint does not provide an atomic account precondition. Auth failures abort the operation; ambiguous submission outcomes do not trigger resend. Native and Glass share the owner, with visible status and Glass busy gating. Not a blanket popup suppressor.

## 2026-11-30 — Actual local audio and skill preview settings (WP7 candidate)

The existing UX settings owner additionally accepts fixed skill-preview and three local audio-channel preferences. Preview is gated by its original client-config flag and inverted disable boolean; audio uses local schema 5, known master/music enabled state and partial single-field writes. The same gate excludes concurrent UX restart; bounded readback verifies persisted data and current eligibility separately. Native and Glass dispatch stay shared. No file replacement, custom music playback or resident monitoring.

## 2026-11-30 — Actual League UX performance settings (WP7 candidate)

The existing LeagueClientModule and UX repair transport own explicit fixed single-field settings actions through the same session provider and HTTP pool. Source-backed schema-3 local settings are read only when ready; writes are restricted to idle client phase and do not bypass forced low-spec/motion overrides. A single PATCH is followed by bounded readback, not automatic repeat. Native/Glass repair use the same explicit dispatch and preserve all unrelated data. No additional polling or persistent worker. Settings readback does not prove actual rendering or performance benefit.

## 2026-11-30 — On-demand CPU and dump fault mapping (WP7 candidate)

LeagueClientDiagnosticEvidence now uses one explicit export-only short sample for actual client CPU deltas. Match samples by process identity and normalize elapsed monotonic time by logical processor count; report churn/partial samples separately. Bounded minidump module-list parsing maps the exception address to a fixed known module label and relative image offset; no absolute address, arbitrary module names or dump memory exported. No background sampling or new dependencies.

## 2026-11-30 — Unified window attribute ownership (WP7 candidate)

LeagueWindowAttributeChange now tracks original, last observed and pending requested values for frame, alpha, pin and geometry. The existing native owner reconciles uncertain writes, preserves externally changed geometry, and attempts full restoration on explicit reset, owner replacement and disposal. Hidden/non-normal windows and unavailable original display bounds refuse geometry writes. No new process or poller.

## 2026-11-30 — League diagnostic evidence (WP7 candidate)

The existing explicit DiagnosticsExportService invokes LeagueClientDiagnosticEvidence once per export. A separate bounded text entry contains resource snapshots grouped by the three exact client executable names, allowlisted Windows crash/hang/WER fields and default WER minidump structure/exception code only. The collector does not retain raw event/dump data or create new dump files, background tasks, LCU sessions or registry settings. No absence-of-crash or root-cause conclusion follows from missing evidence.

## 2026-11-30 — Bounded queue window readback (WP7 candidate)

The native repair owner consumes transition-only Gameflow events and uses a one-shot local timer for bounded unresolved window discovery and ShowWindowAsync state observation. It reads the latest shared phase, never creates an LCU poller, keeps the same HWND identity, avoids overlapping queue episodes and stops scheduling once the observation budget is exhausted. Disposal cancels the timer and requests best-effort nonactivating restore; no shutdown readback is implied.

## 2026-11-30 — Reversible lobby appearance (WP7 candidate)

The existing native repair service exposes frame and alpha-only controls on the validated unique lobby window. LeagueWindowAttributeChange records original/last observed values and keeps uncertain writes fenced; explicit appearance reset/full reset and disposal use the same restoration logic. Only system frame bits and layered alpha are changed, incompatible class/attribute modes are refused. No new worker, third-party module, process injection or client file write. Native and Glass reuse existing repair commands. Actual CEF rendering and field compatibility remain unverified.

## 2026-11-30 — Local lobby placement and scale (WP7 candidate)

LeagueLobbyWindowPlacement validates a bounded local record (monitor device name, relative travel ratios, physical width/height). LeagueGameRepairService captures it only on explicit save, checks actual settings commit and restores only on explicit command using current monitor work area. Proportional outer-window resizing and restore share the same identity, geometry readback and manual-change rollback gate. The monitor fallback uses the current screen rather than an obsolete absolute desktop position. AppSettings exposes a boolean save outcome while retaining existing Save callers. No cloud transfer, new poller or injected code.

## 2026-11-29 — Queue window lifecycle (WP7 candidate)

LeagueGameRepairModule depends on existing Settings and Dashboard modules and subscribes to their existing change events. LeagueGameRepairService shares its unique native window identity and lock with the queue policy, drives asynchronous nonactivating minimize/restore only when explicitly enabled and Gameflow is in Matchmaking, releases manual or replaced windows and unsubscribes on disposal. The setting is device-local, default off; no independent poller, LCU write or tray hiding. Actual field verification remains open.

## 2026-11-29 — Actual lobby window management (WP7 candidate)

The existing LeagueGameRepairService owns explicit standard Win32 lobby window pin/unpin, position, next monitor and reset. Unique visible LeagueClientUx RCLIENT root and process creation time fence each action; no game process targeting, injection or credential access. Geometry moves preserve size and reject insufficient working area; original observed state is scoped to the window lifetime and reset respects manual changes. Dispose restores owned topmost state. Existing event-driven repair and explicit movement coordinate via the shared lock/generation; both Native repair and Glass RepairShard use the same owner. No additional background work. Remaining B12 features and field validation are not complete.

## 2026-11-29 — Mission reward choice projection

A SELECT_REWARDS mission may project multiple revision-scoped choice rows, one per observed nonempty reward group. The existing mission ID remains the unique transaction and viewed identity; selection resolves exact mission and group and fingerprints the entire reward list. Counts and viewed batches deduplicate by mission ID. The existing Native/Glass reward list and scoped mission writer are reused without another runtime dependency or background poll.

## 2026-11-29 — Jade RP bundle quote specialization

Jade permanent-entitlement bundle members retain their first RP payment option separately from the root transport key. The quote sums only unowned members; all members and prices participate in stale-quote comparison. The existing scoped root purchase and full-member receipt reconciliation are reused. Purchase label includes explicit non-refundable agreement. Cash/SKU and top-up remain distinct official payment routes; no automatic recharge, new dependencies or recurring reads.

## 2026-11-29 — Multi-entitlement skin bundle reconciliation

The store projection records exact member type/instance identity for the source-defined skin/icon bundle. Read all member inventories and localized names; retain one root catalog purchase line and original payment key, with separate effective quote cost and observed ownership vector. The spending fence checks all member entitlements rather than only the first skin. Ordinary entitlements, fixed grants and quantity purchases retain their respective validation paths. No new dependency or recurring refresh.

## 2026-11-29 — Fixed stackable grant reconciliation

Store checkout lines distinguish package count, source fulfillment amount, debit currency and destination wallet or exact loot identity. Fixed grant purchases use package count for price and source delta times count for request quantity. The existing receipt owner records observed starting balance and expected full credit; refresh includes pending wallet even if the offer disappears, and compares full inventory counts and identity for loot. The existing snapshot/row bridge is unchanged.

## 2026-11-29 — Jade wallet and special-payment separation

The storefront projection identifies SKU and chase-tagged entries from source-defined row and slot metadata across active store records. Ordinary untagged Jade entitlements share the existing quote, scoped writer and ownership reconciliation; quantity, tagged SKU, choice rewards and pass/bundle fulfillment remain distinct purchase shapes. A fresh catalog whose routing changed invalidates a previously selected quote, preserving a read-only row with status rather than silently changing the payment path. Jade champion identity offset is checked during numeric ownership validation. No new dependency or background refresh.

## 2026-11-29 — Quantity-based Jade checkout

The shared store purchase line now retains an explicit quantity, unit price, observed numeric content count and ownership cap for quantity-based products. Jade rune/page counts come from the source-defined inventory types, not UUID entitlement ownership. The existing selected-row/revision transport remains unchanged; only freshly generated quote rows can be submitted. The receipt fence retains the expected purchased line counts and reconciles a complete count increase, independently of receipt retention. No recurring poll or new UI/runtime dependency.

## 2026-11-29 — Prerequisite checkout

The storefront owner keeps hidden prerequisite catalog entries attached to their parent offer, not independent public rows. It joins actual source references, distinguishes numeric owned content IDs from entitlement UUIDs, and builds bounded complete payment combinations for explicit root plus unowned linked lines. The quote fingerprint and typed writer preserve each line, currency key, cost and store identity. Receipt-backed pending state holds every expected entitlement and is reconciled only when all are observed. Native and Glass remain shared snapshot/row-based presentations; no background polling or runtime dependency was added.

## 2026-11-29 — Store quote and receipt ownership

LeagueLootActionService retains the on-demand storefront catalog and owns explicit payment quotes and purchase through the existing reward gate. Native and Glass carry only revision and row index; typed transport derives catalog entry, payment key, quantity and store from a freshly verified plan. Poll a validated purchase token only after an explicit action; pending or receipt-confirmed-but-unowned transactions fence shared asset spending within the current account/client session. Ordinary insight reads do not add network calls. No purchase-specific background worker, raw bridge endpoint or new dependency. The first supported single-entitlement Mythic path is distinct from remaining complex and Jade/BP purchases.

## 2026-11-29 — Task batches and progress reward ownership

The existing reward action owner serializes writes and revalidates the account, phase and current catalog. Objective marking uses the official batched missionIds/empty seriesIds PUT, independent of single mission reward claiming; per-ID readback and pending fences prevent replay of an unresolved batch. Kiwi progression has a separate source parser (LeagueProgressRewardSource), static main/mode track discovery, bounded on-demand registration/read, counters, milestone visibility and unlock rules, pending grants and group identity binding. Only a selected track's complete eligible grant set reaches the typed bulk writer; native and Glass expose the same plan and group count. Readback observes grant state transitions rather than claiming ownership or inferring a successful receipt from a 2xx response. No background polling or additional runtime dependency.

## 2026-11-29 — Source-specific loot action contracts

Keep deterministic and receipt-driven crafting in the same reward owner. Only the exact key-fragment recipe may use an uncapped-by-20 forced maximum, with fixed deterministic material/output shape and exact selected/fresh quantity agreement; malformed shape or output overflow disables rather than truncates. General random FORGE follows the existing one-transaction receipt and spend fence for explicit nondeterministic definitions. Native and Glass expose the computed quantity and cost; a revision-scoped craft-max command cannot authorize other recipes. Rental redemption reuses the scoped lootName writer and pending-spend fence, adds on-click context-menu eligibility/cost verification and rental-specific status/receipt reconciliation, and never equates a rental with permanent ownership. No background menu requests.

## 2026-11-29 — HLMD research asset text layer

The pinned ZIP remains canonical. The owner-approved lossless research-only text representation in the same FACM repository provides exact source access independent of attachment lifetime or connector binary support. Each JSONL line maps to 24,000 original Unicode code points; a manifest records part/member hashes and offsets. Generated locator metadata is lexical, not executable code or confirmed API semantics. A worktree remains auxiliary. The research assets, index tooling and read-only CI do not enter GGman runtime, build inputs or release payloads.

## 2026-11-29 — Shared inventory authority for acknowledgement

The existing reward owner shares its map-first inventory byte reader between overview/readback and the pre-write new-mark check. Legacy list fallback is allowed only when the map response has no bytes, never when a nonempty authoritative map is empty, malformed or has conflicting identity. The existing context, mark fence and exact count/flag readback are unchanged; no new worker.

## 2026-11-29 — Free-slot material selection candidate

The reward owner retains one recipe catalog with ordered slot quantities and affordable alternatives instead of generating material combinations. Native and Glass select independent slot ordinals; the shared materialSelection argument passes through LeagueEfficiencyModule and LeagueClientModule and is reconstructed against fresh inventory/definition under the existing reward gate. Fixed recipes remain direct plans. The typed writer refuses unselected catalogs; no new runtime dependency or normal background polling.

## 2026-11-29 — Editable mass selection (candidate)

Category plan owns immutable-by-convention source options, default counts and cap. Native/Glass send bounded sparse option indices and quantities; the same reward service validates and reconstructs an exact plan against current inventory and wallet before the typed mass transport. UI editors are on demand, no new worker or runtime dependency. Keep default execution compatibility for existing callers and use explicit editable selection in both current views.

## 2026-11-29 — Source-derived recipe and inventory transaction candidate

The existing reward owner reads the official keyed inventory map (legacy array fallback), derives explicit material variants in wire slot order, presents operation-specific labels, and uses the same transaction gate for deterministic or receipt-driven craft. Actual receipt gains are projected into expected counts; auto-redemption is displayed as receipt rather than ownership. Configured blue essence wallet is read during explicit recipe/mass transactions, with account/phase checks and source-consistent readback. No new ordinary poller or UI engine.

## 2026-11-29 — Mass disenchant candidate

The reward owner reuses the existing explicit recipe preview and spending gate for category batch plans. Typed mass transport serializes only source-derived entry fields and validates aggregate quantities and output projections. No additional normal polling or runtime dependency; category list and configuration are fetched on demand. Both surfaces distinguish batch action from ordinary crafting.

## 2026-11-29 — Milestone group transaction (candidate)

Existing reward owner/gate handles bounded on-demand group discovery, definition/counter projection and group claim. Native/Glass use revision-scoped selected rows and group-wide count. The typed transport only accepts a validated group segment; receipt and counter verification use bounded reads, no persistent observer.

## 2026-11-29 — Official objectives data and transaction owner (candidate)

Keep the existing reward service/transaction gate. Explicit objectives read projects actual LOL categories/groups/mission windows, status, nested progress, and selected reward group in both views; the old missions endpoint remains a compatible overview only. Typed mission writer separates claim and viewed mark, validates selected reward fingerprint and uses exact session/account before and after writes. Pending reward issuance is not confirmed ownership; missing status does not authorize repeat. No ordinary insight request or worker added.

## 2026-11-29 — Explicit milestone catalog within reward owner (candidate)

Milestone catalog is an on-demand read through LeagueLootActionService under its existing gate and account/phase/session checks, separate from normal inventory and mission reads. Catalog rows project configured thresholds and reward information, not actual progress or entitlement. Both Efficiency surfaces use a typed revision-scoped action and share the bounded projection. No additional worker or ordinary read.

## 2026-11-29 — Mark acknowledgement uses complete inventory (candidate)

The display cap is a presentation limit, not an identity validation rule. Selected mark and recipe actions require a complete unique inventory count projection and actual selected row; mark readback uses the complete internal row map. Keep at most 128 unresolved marks per current session/account, keyed by loot ID, independent of the spending fence. A missing or malformed row cannot reconcile a pending mark; explicit cleared flag or changed quantity can. Neither native nor Glass needs a second inventory owner or an added ordinary read.

## 2026-11-29 — Direct redemption in shared loot owner (candidate)

Keep distinct loot ID and name, store identity, explicit ownership, rental and essence-cost fields on the bounded internal inventory projection; zero-count rows support verification without becoming displayed holdings. Direct redeem uses the unique observed loot name for transport and the selected loot ID for fresh inventory and ownership checks. Scoped service compares exact single-item decrement, permanent ownership and response redeemed delta; a targeted zero-count read may confirm a removed row, never infer from absence. The existing mutation gate shares the uncertain-spend fence between craft and redeem; ordinary read projects pending state using a nonblocking lock and does not reconcile from potentially stale snapshots. Explicit refresh performs reconciliation. Native and Glass both send only typed user actions; no new ordinary read request or worker.

## 2026-11-29 — Explicit recipe transaction within existing loot owner (candidate)

The reward overview retains complete, known unique inventory counts independently from the 500-row display. LeagueLootActionService owns on-demand recipe read and typed crafting alongside refresh/mark acknowledgement under one gate. Catalog parsing validates fixed ordered slots, aggregates material quantities, records explicit outputs and computes capacity (1–20 repeat cap); invalid/ambiguous/unsupported recipes stay preview-only. Fresh account/session/phase, selected recipe and involved counts must match the displayed preview before scoped transport sends one request. Confirmation compares declared input/output balance changes; an unresolved expected balance fingerprint prevents blind spending retries within the session/account. Both Efficiency views show total consumption, send bounded revision/index/repeat rather than arbitrary IDs, and clear stale previews. No new timer/worker or normal insight request.

## 2026-11-29 — Scoped non-spending loot actions (candidate)

The existing account-validated insight snapshot receives internal owner/account/phase fields for reward mutations. LeagueLootActionService owns a single explicit mutation gate and uses the existing scoped matchmaking transport, with only refresh and selected new-notification acknowledgement routes. It checks session, phase, account and exact selected loot identity/quantity before writes, then reads back; a minimal unresolved acknowledgement fingerprint is reconciled against observed inventory rather than retaining the full snapshot or retrying. The native and Glass Efficiency views share this owner; the Glass command carries a bounded revision and stable row index, not arbitrary paths or account identifiers. Normal insight reads remain unchanged in request count. Refresh success means request accepted and inventory re-read, not evidence of changed assets.

## 2026-11-29 — Reward detail projection and client module forwarding (candidate)

LeagueRewardsOverviewService parses the existing two read groups into bounded detail projections and aggregate counts. Positive unique loot IDs determine known kinds/units; explicit status and boolean fields determine redeemable/new counts; malformed or duplicate records prevent misleading totals. Mission objective/reward information is projected only when actually present and structurally known. The two Efficiency views share the same text projection, local filtering, independent unknown/empty handling and existing account/session/phase fences. No persistent storage or extra request path. The custom room option writer must pass through LeagueClientModule, not just exist in the HTTP transport and fixtures; its interface is now checked in the integration smoke.

## 2026-11-29 — Transient custom room options (candidate)

The room service accepts optional typed creation options only for the two custom creation actions; the same gate and fresh snapshot/catalog verification apply. The dedicated scoped writer serializes explicit name/password fields. WinForms and the revision-bound WebView command validate bounded input; room passwords remain transient, never included in published snapshots or settings. The visible password input is masked and cleared on submission, refresh and cancellation. Confirmation matches the requested name and configuration, while a nonempty requested password produces a distinct unverified-protection status. Other room operations retain the existing typed contract.

## 2026-11-29 — Custom queue classification (candidate)

A single live queue catalog read produces separate matchmaking and ordinary custom projections. Positive custom rows require explicit custom classification, availability, visibility and known supported map/mode/team capacity. The typed command encodes selected queue, team size and spectator policy; the service validates against fresh catalog evidence and confirms observed game configuration. Queue-zero legacy creation is a separate explicitly evidenced action, suppressed if any positive custom queue is observed. It is not a retry strategy. Catalog state follows the existing room snapshot and account fences.

## 2026-11-29 — Custom room lifecycle (candidate)

The existing LeagueLobbyRoomService owns explicit custom creation and start through the typed matchmaking writer. Normal Rift 5v5 creation is offered only without an existing party; eligibility to start must come from a fresh custom room's explicit canStartActivity and local leader/member state. Creation confirmation uses observed configuration, not HTTP success. Start has a limited same-account ChampSelect readback; ordinary room reads remain unavailable in that phase. Account identity brackets room/catalog reads. On-demand views refresh their choices after a confirmed mutation, never treating the pre-write friend/bot catalog as current. Automatic promotion keeps its no-choice read path.

## 2026-11-29 — Social group selection contract (candidate)

Selectable group display order is independent of the immutable indexed command roster. Both native and Glass use the same observed priority projection, with unknown priority last; selection clears rather than substituting a default destination if the current group is unavailable. A note mutation preserves raw editor whitespace and requires a known selectable paired group. Rename readback checks the paired group fields and phase as well as identity.

## 2026-11-29 — Conversation management (candidate)

LeagueConversationService owns existing conversation list and active ID, on-demand selected history/participants and typed mutations. Account/session/phase checks surround the read, selected identity/type is rechecked, and native/WebView presentation uses snapshot indices rather than arbitrary request paths. Active ID is a separate resource; clear is DELETE active, never DELETE history. Manual chat uses the existing normalized quick-message contract and scoped transport; preset selection only fills the editor. Readback compares new explicit self-authored nonhistorical message IDs. Unavailable history is not empty. No persistent chat storage, new Shard or polling. In-memory unresolved sends retain a body fingerprint and baseline IDs, not raw draft text. Changing the selected target clears unsent draft and history; typing updates controls without rebuilding message DOM. Chat body transport is cancellation-aware.

## 2026-11-29 — Social management owner (candidate)

LeagueSocialManagementService owns on-demand friends, requests, groups and blocked catalogs with before/after account and phase checks. Both Efficiency views use indexed observed rows, not arbitrary identity paths; the WebView bridge publishes only presentation fields and resolves revision-bound selections in C#. Typed writer shares the existing matchmaking HTTP pool with expected-session scope. Each explicit mutation rereads the catalogs, uses one request, and confirms the exact target state. Empty group deletion excludes default/system groups and groups with members; note/move writes preserve the other field. No background worker or new Shard.

## 2026-11-29 — Room selection operations (candidate)

Room choices use the existing revisioned numeric bridge; friend IDs remain decimal strings, while bounded bot values encode snapshot row index, champion, team and difficulty. Only the native owner resolves the selected row to a party or bot identifier. The new typed writer reuses the existing matchmaking HTTP pool and expected client session. Readback confirms exact party, target invitation/member, or generated bot UUID and expected fields (old UUID absent on replacement/removal). Catalogs are on demand; only same-room data is reused for display and every mutation rereads eligibility. No new Shard or poller.

## 2026-11-29 — ChampSelect roster projection (candidate)

LeagueLiveDataService combines missing observed ally rows only within one existing generic/Team Builder read pair with independently matching draft identity and valid local slot; no cross-refresh cache or extra GET. The second read remains authoritative for existing rows and action state. Conflicting explicit draft identity invalidates the fallback; identity-free compatibility responses retain their existing queue/mode fallback but do not merge roster rows. Both assistant views consume this common projection; unknown names remain unknown.

## 2026-11-29 — Shared global Mayhem ranking reads (candidate)

OpggMayhemService owns exactly three fixed global page slots. A per-slot asynchronous gate prevents overlapping duplicate downloads; only a complete patch-labelled ranking within the body cap is reused for three minutes. A 503/429 opens a two-minute per-slot cooldown; next demand after expiry probes again. Existing public source policy gates network access, and validated fresh cached pages remain usable. Existing champion result cache, source ranking/patch validation, and optional source cancellation remain authoritative. No timer, background worker or new network client.

## 2026-11-29 — Body reader cancellation boundary (candidate)

CancelableHttpContentReader retains the existing bounded stream reads and cancellation-disposal registration; its body-only exception classification recognizes plain InvalidOperationException after cancellation. General transport classification remains unchanged. No new thread, timer, HTTP pool or dependency.

## 2026-11-29 — Extended room transaction actions (candidate)

The existing room service owns role preference pairs, spectator-slot entry and invite privilege grant/revoke. Fixed role IDs cross the existing revisioned bridge as one numeric pair; member identities remain decimal strings. Native and Glass use the same capability snapshot, typed transport, gate and readback. Explicit position-selector, custom spectator policy and invite-toggle/target permission fields gate the new actions; missing fields do not imply eligibility. Room fingerprints include the new observed state so changed settings invalidate stale requests. No new Shard, polling loop or transport pool.

## 2026-11-28 — Room catalog is observed, not a fixed list (candidate)

LeagueLobbyRoomService owns the per-view queue choices from the local client; a queue mutation requires the choice in both displayed and freshly read catalogs, in addition to the existing room transaction fences. The typed transport bounds the numeric queue identifier; this is syntax validation, not availability authorization. The room UI does not fetch or authorize independent queue IDs. A missing catalog does not disable leave or member actions, and automatic promotion does not fetch the catalog. No additional resident poller or Shard.

## 2026-11-28 — Automatic promotion shares the room owner (candidate)

LeagueEfficiencyModule supplies its existing room service to LeagueLobbyInvitationController. Automatic promotion uses the same scoped transaction, readback and unresolved-room gate as the explicit room panel. The existing matchmaking transport exposes session-pinned action/notice methods; no extra transport pool, process, polling loop or Shard. Invitation terminal readback is distinct from party-join verification; only an observed target-specific leadership transition allows the promotion notice.

## 2026-11-28 — Room mutation uncertainty fence (candidate)

The existing room service gate now prevents any subsequent explicit mutation against the same unchanged room while its prior mutation outcome is unresolved. A fresh changed room snapshot permits a new explicit request; definitive rejection clears the fence. No additional resident worker, transport, or Shard. Independent automatic controllers remain a separate arbitration target.

## 2026-11-28 — Mastery strategy and explicit room transactions (candidate)

Automatic mastery is an opt-in existing profile setting, uses a bounded episode-local score map from the researched local-player mastery route, and reuses the current draft task, cooldown, manual-choice guard and scoped bench writer. The optional GGman-specific Akari transfer fields preserve the native option without changing ordinary imported profile defaults. Room management belongs to the existing Efficiency owner: typed LeagueLobbyRoomService transactions use the existing matchmaking transport and session pool. The view opens on demand; both native and Glass use the same observed room model and operation result. Glass passes a revision plus typed action and value; 64-bit member IDs cross the HTML boundary as strings. No separate process/poller or new Shard. The current supported queue selection is a curated initial list; normal service eligibility remains authoritative. True inline League Client placement and arbitration against independent automatic room controllers remain outstanding.

## 2026-11-28 — Swap response and mastery bench ownership (candidate)

Existing bench transport owns typed fixed champion/position/pick-order swap response routes and scoped automatic/manual bench writes. Existing Live owner performs bounded on-demand reads, manual bench gate owns draft/response validation and one-shot fence, companion controller exposes typed commands, native menu and Glass team view render observed requests only. No periodic swap fan-out. Manual mastery choice reads local-player mastery once on demand, ranks eligible known bench scores, refreshes draft and uses existing verified choose transaction. Actual League Client inline placement, live enum/body compatibility, initiation/clear and shared arbitration with independent automatic trade owner remain unresolved.

## 2026-11-28 — Scoped draft action and manual ARAM reroll (candidate)

The existing selection owner uses the documented combined champion/completed PATCH, pins automatic writes to the observed client session, and reads the original action after accepted/ambiguous writes. Explicit 5xx may retry once after normal preflight; other outcomes consume the episode stage. Existing stage timing and manual preference precedence remain. Reroll shares the bench service gate and existing snapshot/UI owner rather than adding a poller; positive count, explicit enabled flag, ARAM finalization and current draft are required. Success requires a one-count decrease and changed local champion. Native and Glass actions use the same transaction. Missing eligibility leaves reroll unavailable.

## 2026-11-28 — Postgame phase transition and draft intent (candidate)

Postgame controller waits for real phase before write, adds one researched skip route, guards unresolved honor and mission sequence, and submits play-again once in EndOfGame. The same controller observes Lobby or records bounded unverified outcome; HTTP success alone is insufficient. Transport acquires the expected episode session via a scoped overload. No new timer or worker beyond existing cycle; phase checks are bounded on-demand. Existing draft selection owner now applies teammate-intent filtering to ban candidates and revalidates immediately before writing, honoring the existing explicit override preference.

## 2026-11-28 — HLMD presence, postgame and process observation (candidate)

The existing postgame controller owns ballot readiness and one bounded refresh per episode. Explicit valid vote count and current gameData.gameId when available gate voting; recipient-specific readback is scoped to matching ballot game, not merely a decreased count. The existing dedicated write transport adds only the researched exact POST refresh path. Offline preference uses the existing Gameflow observation for bounded initial reconciliation and the existing shared chat event stream thereafter; no new timer. A dedicated scoped overload pins the expected LCU owner at the presence writer, with generation checks around read/mutation/readback. Manual presence writers retain existing contracts. Game-process observation is independent of connected Gameflow at existing monitor cadence; nullable evidence is propagated through monitor and dashboard details. LCU phase remains authoritative for activity when connected. No game-memory access or production publication.

## 2026-11-28 — WebView2 reuse and ownership (candidate)

The desktop workspace remains a reusable hidden form; the champion-select companion remains episode-scoped. Both acquire the same per-STA environment creation task and profile, with separate window-owned controllers and existing navigation/security settings. Browser failure invalidates only the matching environment reference. Hidden workspace retains native Gameflow state without publishing background status messages, cancels route work on dismissal, and detaches cloud/profile UI observers. A visible-time startup budget avoids treating hidden render-frame readiness as failure. Direct disposal follows the same idempotent resource-release path as normal close. No persistent companion, new resident poller, or external browser dependency.

## 2026-11-28 — Local session discovery recovery (candidate)

The existing LeagueClientSessionProvider remains the single cached session owner. Resilient discovery prefers current UX arguments, then lockfiles, and checks declared live process IDs and the OS IPv4 listener table before selection. When listener enumeration is unavailable it preserves the legacy known-live-PID compatibility path with explicit unknown evidence. A failed transport identity is excluded briefly on rediscovery; no additional polling or write retry. Runtime and diagnostic export share discovery and sanitized socket classification. No external connections or credential logging.

## 2026-11-28 — Phase-scoped LCU insight and companion contracts (candidate)

The existing LeagueClientModule owns LeagueInsightService; LeagueEfficiencyModule exposes a phase-fenced read to the existing Efficiency Shard adapter. The native owner shares one matchmaking search payload for queue and restriction projections, reads other groups on demand, isolates group failures, validates the current account/client session before and after a read, and publishes only summarized UI data. The adapter cancels on tab/route changes and reuses Gameflow transitions, with no new polling or Shard. The companion's two presentations reuse one C# mute owner with a roster and expected-client-session fence; quit eligibility comes from the parsed session flag and is revalidated by the owner before a supported write. These are candidate source changes, not live-client or release verification.

## 2026-11-27 — Public asset policy and EXE route audit

## 2026-11-27 — Release 3.5.90 closure candidate

Signed source `package_priority` is optional (0–1000); JSON priority stays independent. Known legacy routes have package-specific defaults. The verified in-memory envelope is preferred to older/conflicting/missing disk data and exposed before the bounded refresh; durable cache precedes new revision acceptance. COS publisher rejects older/conflicting revisions; mainland probe compares against the current canonical HTTPS object, not a pinned historical hash or independent signature verification.

RiotDataDragonService and RiotGameDataService honor existing cloud policy and bounded linked deadlines at public request boundaries. GuideRankedDetails gates rich build/augment enrichment (base guide remains); AramBalance gates base-balance enrichment. Updater audit is opt-in CI tooling, never a resident client task.

## 2026-11-27 — Separate updater health and expanded public policy

UpdateMirrorRouter selects independent metadata/package health stores; installer records verified package outcomes. Shared public-data transport honors cloud source policy before network requests while retaining cache and host/path allowlists.

## 2026-11-27 — Signed cloud policy expansion

CloudRouteControl retains the verified catalog in process after signature and atomic-cache acceptance. OnlineService consumes its announcement independently of mirror metadata; fixed public guide fetchers consult the bounded per-source policy; history extras native entry points enforce two maintenance flags. No arbitrary URL substitution, remote code, credentials or automation activation.

## 2026-11-27 — Signed COS route client

CloudRouteControl verifies a bounded signed payload against the running executable signer, persists the original envelope atomically, and returns the authoritative allowed routes for the existing update service. Legacy catalogs cannot merge omitted routes back into a verified selection. No new polling, credentials or version-manifest origin.

## 2026-11-27 — Partial-source deadlines and network evidence

Mayhem and Tencent patch acquisition treat optional source deadline cancellation as an absent result, retaining completed siblings while propagating original caller cancellation. Public-data transport reuses the existing bounded, dispose-on-cancel response-body reader. Request logs include elapsed time; no resident probing or extra production endpoint.

## 2026-11-27 — Key timeline review

Existing extras adapter projects key events and observed frame metrics from one on-demand timeline, using existing parser/metric helpers and selected identity. No additional data service or polling.

## 2026-11-27 — Selected match review summary

UnifiedWorkspaceHistoryDetailAdapter owns review projection from the existing verified match breakdown; WebView2 renders compact values before the existing scoreboard. Missing fields remain null and review is cleared on selection/failure.

## 2026-11-27 — Own-history queue-specific performance overview

The history adapter groups loaded rows by queue and mode and invokes the existing native analysis once per group; renderer selects a projected group without network or additional service ownership.

## 2026-11-27 — Reconnect observation and recovery cadence

GameflowMonitor remains the single observation owner; confirmed Reconnect uses its existing recovery cadence. ReconnectController classifies departure evidence against the existing session fence, with no new poller or write endpoint.

## 2026-11-27 — Read-only current guide, bounded history and draft recovery

LeagueHubModule retains short draft episode ownership without another timer. MainForm uses existing More tray action; MayhemGuideShard routes explicit current-hero requests through LeagueLiveModule's bounded local owner/gameflow read and existing MayhemAutomaticGuideService, with generation/session and after-read game identity checks. UnifiedWorkspaceHistoryAdapter holds an independent source cursor and deduplicated snapshot; LeaguePlayerModule uses existing 10/20 window API and current-owner checks, advanced view computes sample aggregates locally. CloudSyncAdapter publishes authoritative state on rejected toggles.

## 2026-11-27 — Player journey projection

Unified workspace retains existing shards and route ownership. The renderer projects the current gameflow into a contextual home link and phase notes; no new pollers. PlayerHistoryShard accepts a membership-checked direct-detail command, reuses the loaded session snapshot in AdvancedHistoryShard, and sends decimal string IDs. RecommendationAdapter reports current-generation context changes and UI busy state prevents duplicate applications. LeagueLiveModule gates optional SGP work by phase and match ID. MayhemAdapter separates usable data publication from optional icon completion.

## 2026-11-27 — Scenario-specific quick-pick and Mayhem presentation

`LeagueLiveDataService` owns manual subset/pickable observation; `LeagueBenchQuickPickService.TryChooseAsync` owns phase-appropriate action validation and readback, with existing transport writers. Companion controller and standalone live adapters project only available actions, with revision-bound WebView2 commands. Native live view consumes actual observations instead of synthesizing writeable state. `MayhemRankedAugmentService` retains bounded source rows and quality-aware fallback; companion and desktop guide views filter and paginate locally. Companion native bridge resolves requested asset keys to existing native references; standalone `MayhemGuideShard` routes bounded generation/index thumbnail requests to `UnifiedWorkspaceMayhemAdapter`. No renderer access to arbitrary URLs; cancellation and current route/session checks remain authoritative.

## 2026-11-27 — LCU health and compact Champion Select candidate

The shared LCU phase client records bounded outcome transitions, Gameflow monitor logs connection/activity/process transitions, and Hub records actual companion episode/presentation. The existing diagnostics export adds a read-only direct-lockfile phase probe, process/registry flags and embedded tool hash status; no resident polling owner, external network access, proxy address or raw phase payload is added. The WebView2 overlay keeps the existing native controller and bridge, compact champion row, ten reserved bench positions in a five-column grid and independent ranking/build/team/details views. `LeagueRuntimeCompanionModels` projects mode capabilities, controller invalidates stale champion recommendations, and `LeagueBuildApplyService` independently rejects Mayhem rune/Exhaust writes. Native and WebView2 presentations consume the same mode policy. Existing Gameflow/LCU owners remain authoritative; do not create new resident polling solely for presentation.

## 2026-11-08 — Final quick-tools, skin, pet and status presentation boundary (Draft #364)

`UnifiedWorkspaceQuickToolsAdapter` owns the five exact, allowlisted efficiency
toggles and the current native `LeagueEfficiencyModule` snapshot. The
`UnifiedWorkspaceSkinAdapter` owns `ThemeId` persistence, native runtime
palette notification and the complete `themes` CSS-token projection, including
the home-route handshake. `UnifiedWorkspacePetAdapter` projects the visible
desktop-pet catalog and delegates confirmed selection/reset/disable to the
original `MainForm` pet owner. `UnifiedWorkspaceGameflowAdapter` owns the last
connected/phase status snapshot and small page-status JSON projections.
Each component is per-workbench and publishes only through the Form's bounded
WebView2 bridge; route eligibility remains with the registered Efficiency,
Appearance and ClientStatus shards. The Form owns only the renderer lifetime,
native window, navigation, route dispatch and OS folder dialog. Cleanup's
validated initial folder suggestion now comes from its existing adapter.
No new browser, native service, process, timer, data source or persisted key.

## 2026-11-08 — Live-bench and protected maintenance adapters (Draft #364)

Five more per-workbench components own the previously Form-held state:
`UnifiedWorkspaceLiveBenchAdapter` (observed champion allowlist, native icon
enrichment, read/swap cancellation), `UnifiedWorkspaceRepairAdapter` (repair and
exit action cancellation), `UnifiedWorkspaceCleanupAdapter` (plan, two-minute
one-use token and execution guard), `UnifiedWorkspaceCloudSyncAdapter` (account
events, cloud settings/upload/conflict UI), and `UnifiedWorkspaceOnlineAdapter`
(snapshot, announcement, force/update prompts and signed install lifecycle).
Registered shards and original WebView2 message types are unchanged. The Form
holds only the native folder chooser, window/navigation guards and delegation;
it reads adapter flags for forced updates and active deletion. Existing LCU,
`SafeCleanupService`, account sync and signed `UpdateInstaller` are the only
backend owners; no new process, browser, timer or transport is introduced.

## 2026-11-08 — GGman skin propagation across native orb and HTML windows

`ThemeCatalog` and `FacmThemeRuntime.Current` remain the canonical palette; `AppSettings.ThemeId` persists the selection. `SettingsModule.Initialize` loads it before the native shell is built. `MainForm` now constructs `LayeredFloatingBall` with that current theme and subscribes to `FacmThemeRuntime.ThemeChanged` to redraw the live layered frame; it removes the subscription on close. `UnifiedWorkspaceForm` sends the palette contract (`themes`) after **every** successful embedded HTML handshake, including the home route, and after selection changes. The HTML sets semantic CSS custom properties instead of depending on the chooser page being opened. The independent `LeagueRuntimeCompanionWebForm` sends the same active palette as a small bounded `skin` event on readiness and subsequent changes; its offline HTML updates semantic colors without changing LCU ownership. User-facing naming is **皮肤**, while routes `appearance`, settings key `ThemeId` and preset IDs retain compatibility. No new web resource or polling loop.

## 2026-11-07 — Champion Select transient WebView2 companion and native fallback

On connected ChampSelect episodes, `LeagueHubModule.HandleChampSelectPopupTick` is the **only popup lifecycle owner**. For the shipped unified workbench configuration it requests `LeagueLiveModule.CreateChampSelectAssistantForm(..., preferWebView2: true)`, producing the separate borderless `LeagueRuntimeCompanionWebForm`. The form loads only embedded `GGman-Runtime-Companion.html`, requires matching navigation completion and JS-ready acknowledgement, blocks external browsing, permissions and downloads, and uses a bounded startup timer. A browser failure invokes the owner-scoped fallback to the original `LeagueRuntimeCompanionForm`, without restarting the episode or the main WebView2 control center.

Both visual hosts use `LeagueRuntimeCompanionController` for local selection snapshots and read-only ranked/Mayhem/ARAM data, the existing `LeagueBenchQuickPickService` for fenced bench swaps, and existing Build Advisor/Item Set/ChampSelect Quit owners for confirmed writes. The HTML bridge accepts only enumerated commands and validates the current candidate set before invoking swap. No new Gameflow monitor or arbitrary web navigation is created. The overlay is a gameplay-specific transient window, intentionally distinct from single-window desktop business navigation.

## 2026-11-07 — Contextual Champion Select overlay is independent of WebView2 navigation

`LeagueHubModule` remains the phase/episode owner for the automatic `LeagueRuntimeCompanionForm`: its existing 650ms popup observer consults the shared `LeagueDashboardModule.CurrentGameflowState`, opens one transient native helper in ChampSelect and closes it outside the episode. `LeagueLiveModule.CreateChampSelectAssistantForm` constructs the full `LeagueRuntimeCompanionForm`, backed by the existing bench, Build Advisor, item-set, Mayhem, and local player services. `MainForm.UsesUnifiedWebWorkbench` controls desktop menu routing only, not whether this live gameplay overlay can exist. `UnifiedWorkspaceForm` continues to own the one WebView2 desktop workbench; its on-demand `live-advanced` bench view is not the auto-popup lifecycle owner. No new Gameflow or LCU polling loop or source is introduced.

## 2026-11-05 — Native-owned data and installation in unified WebView2

`UnifiedWorkspaceGuidePages` binds the existing Mayhem module and Build Advisor to bounded typed message routes. Ranking/augmentation metadata is loaded on explicit user search, and thumbnails use the native `MayhemImageCache` to decode/resize a fixed number of icons into small local PNG data URIs under the existing `img-src data:` CSP. C# checks active session, request generation and cancellation before posting results. Selected rune/spell/item writes are prepared and applied by existing `LeagueBuildApplyService` and `LeagueItemSetService` with typed scope validation; the UI receives real per-category outcomes, not synthetic success.

`UnifiedWorkspaceCloudUpdatePages` adds two named routes without changing process owners: `GgmanAutoSyncService` remains the only sync/restore/publish service, bound to `GgmanAccountSession`; `MainForm` delegates online metadata fetches to its existing `OnlineModule`. Update downloads continue solely through `UpdateInstaller.DownloadAsync` (approved URL, SHA-256, certificate verification), and installation through `UpdateInstaller.StartReplacement`; the HTML control only requests a confirmed operation and cannot name an arbitrary download URL or installer path. Operations are explicit user interactions, cancel on page disposal, and do not introduce timers or independent network clients. The WebView2 runtime and all remaining native compatibility surfaces are still a release gate rather than completed production migration.

## 2026-11-04 — Circular GG native orb and responsive WebView2 host

`LayeredFloatingBall.RenderShell` draws a 56px per-pixel-alpha circular brand disc, quiet decorative cyan ring (not a simulated performance reading), and fixed Microsoft YaHei UI `G` identity. Existing hover/startup-only timers remain bounded and idle rendering remains zero-FPS. The native `MainForm` retains mouse drag, tray, hotkeys, gameflow suppression and per-monitor placement; it offers `PositionUnifiedWorkspace` for anchoring a live WebView2 form beside the ball. `UnifiedWorkspaceForm.ResizeForRoute` uses the monitor DPI-clamped layout and only re-anchors while the user has not manually dragged the panel. HTML remains an offline resource with no remote scripts/styles; the same CSS tokens follow the authorized theme via C# bridge. The chosen first screen is a four-route 2×2 menu and truthful Gameflow status, and the same Back/Home stack and native request owners continue inside one top-level workbench. The browser is still opt-in until the full parity and release gate is satisfied.

## 2026-11-04 — Typed native-backed WebView2 page ownership

`UnifiedWorkspaceForm` owns the lone WebView2 and routes only allowlisted typed messages into the existing `LeagueEfficiencyModule`. `UnifiedWorkspaceSettingsContract` validates postgame, selection and matchmaking fields before any native save; native C# owns all LCU writes and session gates. The asynchronous hero catalog and dashboard snapshots run only on page entry or explicit refresh, use original authenticated client transports, cancel on route change and reject stale account snapshots via `LeagueEncounterReplayService.SessionMatches`. The startup-ready event restores active HTML page state so opening a detail before WebView initialization is safe. Detail routes have content-specific, DPI-clamped sizes. Other native pages remain transitional in the same window, not final HTML parity.

## 2026-11-04 — Unified floating-origin WebView2 workspace (owner-approved reference)

**Design contract:** The existing small floating-ball launcher and owner screenshot are the sole entry to the application interface. The shell opens at approximately 400×360 logical px, preserving the dark/navy/cyan two-column four-tile design. Every operation selects a route inside the SAME OS window; Back returns to its prior route and Home to the compact control center. Detail views may grow up to the available monitor work area and scroll internally. Never open a separate browser window for routing. The UI layer is embedded HTML/CSS/JS in ONE WebView2 instance per visible shell, while C#/.NET Framework 4.8 remains authoritative for LCU, SGP, cloud, account state, signed updating and all writes. The floating orb/tray/hotkeys remain native. No Electron or Tauri migration.

**Bridge boundary:** Accept only a fixed allowlist of known route/message commands, never arbitrary JS invocation or C# host objects. No page network access, pop-ups, downloads, dev tools or external URLs. Bind each command to the existing session/account/phase owner; no second polling or network owner. Explicit module view factories must preserve lifecycle when returning Home, Back or closing. CSS owns text wrapping, responsive widths, focus and scroll. Keep the renderer fallback if WebView2 runtime is absent.

**Migration stages:** (A) Create a gated embedded web launcher, bounded route stack and native existing-view host inside the same window, strictly marked interim. (B) Replace each native detail view's presentation with HTML and a typed, cancellation-safe native bridge, preserving 1:1 operations. (C) Integrate update, cleanup, cloud, dialogs and confirmation surfaces so ALL user actions remain within the same shell except OS file pickers or intentional external links. (D) Verify full route/action contract, performance, Win10/DPI/IME/keyboard and memory, then switch signed 3.5.x production UI. A native detail hosted in the same window is NOT yet HTML migration or final visual parity.

### 2026-11-02 — Session-scoped post-game and invitation writes

`LeagueEfficiencyModule` passes the existing `LeagueClientModule.CurrentSession` provider to `LeaguePostGameAutomationController`, `LeagueFriendInvitationController` and `LeagueLobbyInvitationController`. The controllers continue to use the single shared Gameflow observer and existing LCU write interfaces. Post-game cycles and pre-end mission attempts are invalidated on process/credential/region/platform replacement; scheduled friends, catalog and room-notice consent do not cross owners; received-invitation and leader-promotion writes reject late old-owner preflight results. No new network owner, timer or endpoint was introduced. The session fence is not a substitute for live account identity and Riot/Tencent payload acceptance.

### 2026-11-02 — Replay process ownership

`LeagueEncounterReplayService` checks current summoner PUUID, region/platform, LCU credentials and now process ID before local replay metadata and download/watch. The concrete `LeagueReplayWriteApiClient` repeats the exact-session guard at its write boundary. This remains local LCU replay only; Akari's separate SGP regional replay stream is not yet connected, and no new write path or network owner was introduced.

### 2026-11-02 — LCU owner-scoped native gameplay readers and automation

The shared `LeagueGameflowMonitor` remains the sole phase observer. Optional `LeagueRespawnOverlayHost` owns one foreground-only loopback Live Client reader and cancels its phase token on LCU process/platform/region/credential replacement. `LeagueSgpMatchHistoryApiClient` continues to own remote SGP HTTP and short-lived token reuse, but now validates that same exact owner before returning results. `LeagueMatchmakingAutomationController` receives the existing `LeagueClientModule.CurrentSession` provider from `LeagueEfficiencyModule` and uses it to cancel/rearm Lobby search and ReadyCheck accept episodes on same-phase session replacement. Before a Lobby auto-search POST, the controller performs one final local Lobby read to verify unchanged roster fingerprint, leadership and minimum-member/invitee eligibility. Optional room-countdown cancellation notices are fenced to the originating LCU owner, not merely the current Lobby phase. No second phase monitor, unbounded polling or new writer was introduced; per-feature opt-in and pre-write guards remain in place.

### 2026-11-02 — Source champion preset exchange and public catalog refresh ownership

`LeagueAkariChampionPresetTransfer` is a pure bounded adapter between pinned Akari v1.5.1 `auto-champ-config/state.ts` JSON and the existing `LeagueChampionRunePresets` / `LeagueChampionSpellPresets` compressed catalogs. `LeagueRunePresetManagerForm` is the sole clipboard/confirmation UI; `LeagueAutoApplyController.ImportAkariChampionPresets` saves present categories in one settings transaction, restores in-memory values on save failure and cancels stale auto-apply work. No account identity, LCU writer or new transport crosses this boundary. Both native categories retain 256-entry limits, source group validation and cloud settings keys.

`LeagueSgpServerCatalog`, `LeagueSgpSupportedQueues` and `LeagueAutoSelectGroupCatalog` retain their existing explicit public-data transport and cancellation scopes. A successful accepted snapshot sets a two-hour success gate; a failed fetch has a five-minute minimum retry interval. This is not an always-on polling owner, and a cancelled account/session refresh clears the attempt gate.

### 2026-11-02 — Akari native historical and player-card boundaries

Historical previews now retain `LeagueDynamicMessageSnapshot.HistoricalOriginalRoster` as the source-participant restoration anchor independently of the editable `Players` list. Local Rift add/remove operations can grow or shrink the preview within 2–20 verified/synthetic identities without mutating match history or live gameflow. Synthetic players carry no inherited match evidence. Full restore reconstructs the source roster, team, champion, position, queue and target. Arena preview still requires real two-player subteams.

The on-demand native Jungle card renders a bounded coordinate view from the existing phase/account/session-owned timeline service. A local champion selector prioritizes the current champion, then sample frequency, and switches both map and metrics without new requests. Each game's first-14-minute positions and gank markers are kept separate; only adjacent verified minute frames are connected. Malformed, duplicate, out-of-bounds and nonmonotonic evidence is not drawn. No new transport, polling loop or Electron dependency.

For verified CHERRY ChampSelect/InProgress roster snapshots with no unresolved identities, `LiveArenaAll` drives source-style TEAM-ALL presentation and message targeting. Original side evidence remains available for premade subteam inference; non-CHERRY snapshots keep ally/enemy behavior. The roster ownership key includes game mode.

### 2026-11-01 — Cancel-safe regional SGP catalog refresh (Draft #357)

The existing public-data catalog refresh now preserves its two-hour on-demand throttle for completed attempts, but **does not throttle a request cancelled by account/session departure**. The current cancellation token is checked after the public transport returns and before catalog application; cancellation propagates, clears the attempt timestamp, and never publishes that response. The existing trusted Tencent/Riot endpoint allowlist, exact region matching and authenticated SGP request owner remain unchanged. A deterministic no-network synthetic test exercises cancellation, immediate retry and ordinary throttle under the Windows `--league-history-test` gate. This is source-level reliability, **not** proof of live Riot/Tencent compatibility. Remaining SGP token/provider parity and real-region acceptance are open.

### 2026-11-01 — Filtered player-card collection and phase-scoped Live Client owner

`LeagueOngoingHistoryFilter` projects only identity-verified, deduplicated existing card rows into intersected champion/role views; `LeagueOngoingPlayerHistoryDialog` recalculates the card aggregate from that projection. A user-triggered collect action requests at most five more pages per invocation (60 seconds, 200-row cap) through the existing `LeagueDynamicMessageService.LoadHistoryPageAsync` account/region/phase/roster owner. The source cursor and unfiltered card cache remain authoritative, and filter choices survive accepted pages. This is not an additional polling or network owner and is not full Akari 1000-game player-tab collection parity.

`LeagueRespawnReadScope` owns a cancellable token for each connected InProgress phase. `LeagueRespawnOverlayHost` cancels it on exit/disable/dispose, uses it for existing LCU identity and 2999 loopback reads, and resets previous death evidence when the game phase or foreground continuity is lost. Synthetic smoke exercises token cancellation and re-entry and is invoked by the Windows `--league-history-test` gate. Executable [cb22636](https://github.com/xianyumht-cmd/facm/commit/cb22636a07dad669cbc965926a281b1570ed137a) awaits four exact-SHA Windows gates; live Tencent/Windows 10 acceptance is still required.

### 2026-11-01 — Read-only historical perspective and card aggregate ownership

`LeagueHistoricalMatchDryRun.TryApplyRosterDraft` now validates an optional existing historical target together with the entire source-bound roster before any in-memory mutation. `LeagueDynamicMessageSnapshot.HistoricalOriginalTargetPuuid` preserves the original target for complete reset. The native `LeagueHistoricalRosterEditorDialog` changes only the `HistoricalPreview` projection; no live session/account/gameflow write is introduced. Rift keeps exact 5v5 sides; Arena keeps 4/8 two-player subteams; a selected perspective must remain on its source-original side.

`LeagueHistoricalMatchDryRun.CardAnalysis` derives bounded, validated win/loss, KDA, Arena placement and position evidence from at most 200 existing `LeagueOngoingPlayerHistoryDialog` rows. It excludes remake/abort/practice from decisive analysis, requires resolved statistics for KDA and rejects foreign, duplicate or unknown game evidence. The dialog refreshes this analysis only after successful on-demand paging; initial lightweight roster analysis, account/session/phase checks, request owners and caching are unchanged. Synthetic tests execute through the existing `--league-history-test` and dashboard smoke entry points.

### 2026-11-01 — Bounded roster card and detail prefetch ownership

`LeagueDynamicMessagePanel` persists `AutoRosterHistoryPages` (0–10) and `AutoRosterDetailPrefetchCount` (0–20), default off, and offers manual full-roster detail hydration. `LeagueEfficiencyModule` delegates to the existing `LeagueDynamicMessageService` and `LeaguePlayerDataService` owners. Card paging serializes at most 40 page requests within 45 seconds, validates source/identity and overlapping matches, then commits separate `RosterCardHistory`, next-offset and exhaustion state only for the unchanged account/region/phase/roster. It never expands the initial 2–20-match analysis sample. Detail prefetch uses a 20-request global budget, fair one-request-per-player rounds and a 45-second deadline through the existing authenticated detail owner. Forced older pages and enrichment cannot evict the zero-offset quick-history cache. No new HTTP owner, poller, game writer or dependency.

**Executable/test SHA:** [02fe047](https://github.com/xianyumht-cmd/facm/commit/02fe04770460b76ec7fd39cacbc32536ebe8b03f). **All four exact-SHA Windows gates passed:** [Build + executable history smoke](https://github.com/xianyumht-cmd/facm/actions/runs/41293383690), [Glass WebView2](https://github.com/xianyumht-cmd/facm/actions/runs/41293383670), [UI Text Contract](https://github.com/xianyumht-cmd/facm/actions/runs/41293383719), [Mayhem Source Probe](https://github.com/xianyumht-cmd/facm/actions/runs/41293383668). Synthetic CI does not establish Tencent CN, cloud round-trip or Win10/DPI acceptance.

### 2026-11-01 — Bounded current-queue SGP roster concurrency (Draft #357)

`LeagueDynamicMessagePanel` saves `LeagueDynamicMessageOptions.HistoryConcurrency` (1–4) and passes it through `LeagueEfficiencyModule` to `LeagueDynamicMessageService.LoadAsync`. Only tagged/current-queue SGP roster requests use concurrent tasks. `effectiveConcurrency = min(configured, PerformanceBudget.NetworkConcurrency)`; the service retains a single fifteen-second roster owner and per-player eight-second deadline. `LeaguePlayerDataService.LoadTaggedRosterHistoryAsync` takes the existing LCU request gate only for before/after signed-in PUUID reads, releasing it while the existing SGP client performs the HTTP request. The SGP parser is serialized and uses an independent JSON deserializer. Tagged SGP champion metadata enrichment never writes the untagged LCU history cache. Source/phase/roster changes invalidate the snapshot. No new network owner, poller, game writer or dependency. Executable [f10b0c4](https://github.com/xianyumht-cmd/facm/commit/f10b0c4b97d304eb322cfd3d60a88c983214cf93) passed all four Windows CI gates: [Windows Build #41284981280](https://github.com/xianyumht-cmd/facm/actions/runs/41284981280), [Glass WebView2 #41284981225](https://github.com/xianyumht-cmd/facm/actions/runs/41284981225), [UI Text Contract #41284981213](https://github.com/xianyumht-cmd/facm/actions/runs/41284981213), [Mayhem Source Probe #41284981552](https://github.com/xianyumht-cmd/facm/actions/runs/41284981552).

### 2026-11-01 — Executable League history synthetic test ownership

- Windows Build now runs `GGman.exe --league-history-test` using a waited process exit after the lightweight Release build. The CLI executes `LeagueDynamicMessageSmokeTest.Validate` and `LeaguePlayerHistoryHydrationSmokeTest.Validate`, with a distinct test mutex and nonzero failure exit code. These are synthetic fake-client tests, not live Tencent CN/game acceptance.
- Candidate [229efd9](https://github.com/xianyumht-cmd/facm/commit/229efd96778740debfca3b1c8b614de0a9ae6597) awaits all four exact-SHA Windows gates; last verified executable remains [8148346](https://github.com/xianyumht-cmd/facm/commit/8148346274e93b82c75441d582e24a7173303831).

### 2026-11-01 — Explicit bounded player-card detail hydration

- `LeagueDynamicMessageOptions.GameDetailsLoadCount` stores a 0–20 explicit-detail budget (0 disables). The existing player context menu calls `LeagueEfficiencyModule.HydrateDynamicPlayerHistoryAsync` with the current UI budget, then `LeagueDynamicMessageService.HydrateHistoryAsync` under the current roster/account/session gate. It delegates to the existing `LeaguePlayerDataService.HydrateAnalysisAsync` with a bounded attempt count, never introduces a new request owner or background prefetch.
- Successful source-consistent detail replacements update the current player's history and tags; failed/mismatched account or roster results are discarded. Attempted game IDs are remembered for the current snapshot to avoid repeat reads. Synthetic coverage includes source metrics, no-op reattempts and count caps. Latest executable [8148346](https://github.com/xianyumht-cmd/facm/commit/8148346274e93b82c75441d582e24a7173303831) passed all four exact-SHA Windows CI gates: [Windows Build #41281015896](https://github.com/xianyumht-cmd/facm/actions/runs/41281015896), [Glass WebView2 #41281015874](https://github.com/xianyumht-cmd/facm/actions/runs/41281015874), [UI Text Contract #41281015836](https://github.com/xianyumht-cmd/facm/actions/runs/41281015836), [Mayhem Source Probe #41281015832](https://github.com/xianyumht-cmd/facm/actions/runs/41281015832).

### 2026-11-01 — Native player-card ordering ownership

- `LeagueDynamicMessageOptions.OrderPlayerBy` persists six pinned Akari v1.5.1 sorting modes. `LeagueDynamicMessageService.OrderPlayers` sorts only within each friendly/enemy side using already verified local history, source-total KDA, evidence-backed win rate/Akari score, assigned position and existing premade inference. Unknown evidence is stable rather than fabricated.
- `LeagueDynamicMessagePanel.ReorderPlayers` reuses the existing player choice instances and checked selection; it performs no new network request, polling or game write. Synthetic regression covers settings, source KDA with zero deaths, stable unknown scores and team preservation. Final executable [8148346](https://github.com/xianyumht-cmd/facm/commit/8148346274e93b82c75441d582e24a7173303831) passed all four exact-SHA Windows gates on 2026-11-01.

### 2026-11-01 — Lobby player-card and paged history ownership

- `LeagueDynamicMessageOptions.QueryInLobbyPhase` is an explicit saved option, default off in GGman. `LeagueDynamicMessageService` accepts the Lobby phase only when enabled, reads `/lol-lobby/v2/lobby` through the existing LCU owner, and projects only non-bot/non-spectator party members. It verifies the signed-in PUUID, unique roster identities, current phase/session and roster key before and after history reads. The Lobby path cannot send chat or write to gameflow. Pinned Akari defaults this option on; the GGman default-off deviation is intentional until real client acceptance.
- `LeagueOngoingPlayerHistoryDialog` keeps the initial 2–20 history budget and exposes an explicit next-page action. `LeagueDynamicMessageService.LoadHistoryPageAsync` serializes each 20-row page via the existing request gate, caps the cumulative source window at 200, revalidates account/phase/roster before and after, preserves SGP queue tags and refuses mixed LCU/SGP sources. The dialog deduplicates displayed game IDs and retains existing verified match-detail navigation. No background or automatic bulk fetch, new HTTP owner or persistent cache.
- Existing `LeagueHistoricalMatchDryRun` keeps source-original team identities, bounded cross-team swaps and complete reset for Rift and Arena. Existing `LeaguePlayerDataService` keeps signed-in-owner checks for tagged opponent SGP requests and fails closed on invalid queue IDs.
- Source parity remains **partial**: Akari's automatic 2–200 history count, configurable bounded concurrency, game-details prefetch, full card popovers and free-form historical draft remain open. Tencent/Riot payloads, 256-row cloud sync and Windows 10/DPI are unverified.

### 2026-11-01 — Ongoing card history and historical draft ownership

- Historical draft editing is local to the verified `LeagueHistoricalMatchDryRun` snapshot. Champion, selected/primary/secondary position changes and immutable-source reset never mutate `LeaguePlayerMatchParticipant`, remote data, live gameflow or LCU.
- Ongoing player history uses `LeagueDynamicMessageSnapshot` -> `CardRecentMatches` (bounded identity/conflict filter) -> `LeagueOngoingPlayerHistoryDialog` -> `LeagueEfficiencyModule.LoadDynamicPlayerMatchDetailAsync` -> existing `LeagueEncounterMatchDetailService.ReadHistoryAsync` -> native scoreboard/EOG. Each read verifies account, region and session; dialogs cancel on disposal/context invalidation.
- `MatchHistoryLoadCount` (2–20) is stored in existing dynamic-message settings, copied to the snapshot and enforced by both initial and recovery fetches. The pinned Akari `matchHistoryTagPreference` controls SGP queue-tag queries (`all/current queue`), not champion filtering. The incorrect champion filter was removed; exact SGP queue-tag parity remains an explicit gap.

## 2026-11-01 — Explicit historical and player-card data ownership (Draft #357)

`LeagueHistoricalMatchDryRun` projects only a verified ten-identity normal Rift match into a read-only `HistoricalPreview` snapshot. `LeagueEncounterMatchDetailService` rechecks the signed-in owner and session before/after sequential, bounded recent-history reads, with no game write path. The scoreboard exposes source-backed premade groups, win-rate/KDA and existing player tags. `LeagueDynamicMessageService` owns two additional explicit user actions: limited early enemy-jungler timeline analysis and one exact-PUUID summoner privacy lookup. Both reuse the existing authenticated LCU owner, cancel on context changes and never schedule background requests. Unknown evidence remains unknown; CHERRY/full draft simulation, automatic privacy/easy-gank loading and live Tencent/Riot acceptance remain outside this verified source-only scope.

## 2026-11-01 — Bounded new Riot SGP provider trust (Draft #357)

`LeagueSgpServerCatalog` now accepts source-announced new Riot platform IDs only with an exact `<id>-red.lol.sgp.pvp.net` common endpoint and a match-history host already present in the pinned Riot builtin gateway set. Both require HTTPS/443, root-only path and no user info/query/fragment; optional path region must equal the new ID. New Tencent platforms retain their separate exact Tencent host/21019 policy. Every catalog rebuilds from pinned builtins so removing a dynamic server revokes it. `LeagueSgpMatchHistoryApiClient.CurrentServerId` may resolve a short alphabetical LCU region to a catalog-trusted Riot platform with only a numeric suffix; other aliases and cross-region requests remain fail-closed. The existing session-fenced SGP client owns all authenticated requests, while public configuration uses the original two-hour on-demand transport.

This adds no new network owner, polling, dependency, game writer, updater or production change. Executable candidate [fe92dd3](https://github.com/xianyumht-cmd/facm/commit/fe92dd392470db97d463ac3948041b05cbd88709) includes synthetic route and revocation tests; real provider compatibility and four exact-SHA CI gates are separate evidence.

---

## 2026-11-01 — Native champion preset editor ownership (Draft #357)

LeagueRuneCatalog is a pure bounded parser for local LCU perkstyles schema v2, perk names, champion summary and summoner-spell metadata. It validates typed rune rows, allowed substyles, secondary-row separation and source game-mode spell availability. LeagueRunePresetEditorForm, LeagueSummonerSpellPresetEditorForm and LeagueRunePresetManagerForm provide explicit per-champion/mode preference editing outside ChampSelect, without taking ownership of LCU game writes, credentials, HTTP clients or polling loops.

LeagueChampionRunePresets and LeagueChampionSpellPresets retain existing settings/cloud keys and limits while allowing up to 256 rows each through optional versioned, bounded Deflate storage. Legacy JSON remains readable and corrupt existing data cannot be silently overwritten. LeagueAutoApplyController persists settings and cancels stale applies. LeagueChampionSpellPresetCoordinator binds queue/type/mode/role/group; LeagueBuildApplyService rechecks the current group before saved LCU writes. The existing session-scoped writer remains sole action owner.

Executable/test [c421368](https://github.com/xianyumht-cmd/facm/commit/c421368eb7af85ade2e6342b9c62278ec1af0df9) passed Windows Build, Glass WebView2, UI Text Contract and Mayhem Source Probe. Live Tencent/Win10/DPI acceptance remains deferred; no updater, production, deployment or dependency change.

---

## Native remote draft-group and champion loadout queue ownership (Draft #357, 2026-10-31)

`LeagueAutoSelectGroupCatalog` validates a public Akari group snapshot before publishing an immutable revision. New IDs are limited to lowercase bounded identifiers, existing modeled game families, source positions, trusted SGP servers and already-supported action IDs. `LeagueAutoSelectProfilesForm` derives additional mode choices from the current catalog and persists profiles by group ID and role; a revoked ID remains inert rather than being silently mapped to the global fallback. The phase-scoped `LeagueAutoPickBanController` remains the only LCU writer; dynamic CHERRY bravery is checked against source CHERRY targets and the existing special-choice and session preflight gates.

`LeagueLiveSnapshot.QueueType` flows into `LeagueBuildAdvisorSnapshot`, `LeagueChampionSpellPresets.GroupFor`, the existing native loadout form, `LeagueBuildApplyPlan` and `LeagueBuildApplyService`. Ranked prefixes are accepted only with CLASSIC game mode (or known queue IDs); capture and application re-read the current queue type and fail closed on drift. `LeagueAutoApplyController` includes the type in its fingerprint and preset plan. No additional HTTP client, polling owner, credential route, package or production update is introduced.

---

## 2026-10-31 — Draft policy revisions and EOG replay ownership

The trusted `LeagueAutoSelectGroupCatalog` snapshot owns only modeled `-3` Arena pick and `-1` empty-ban restrictions, with server-scoped checks and a monotonic catalog revision appended to `LeagueAutoSelectContext` for re-read preflight fencing. The existing `LeagueAutoPickBanController` is still the sole phase-scoped LCU action owner. A remote config cannot create an unmodeled write type or silently carry an old special option across a refreshed catalog.

`LeagueSgpEogProjection` is a pure bounded parser/aggregator: per-minute metrics require sourced game length, shares require complete same-team denominators, and missing values never become zero. EOG-only and normal scoreboard views reuse it without additional network calls. When EOG provides credible `endOfGameTimestamp` milliseconds, `gameLength`, `gameType` and queue, `LeagueEncounterMatchDetailService` constructs replay metadata; `LeagueSgpEogOnlyDialog` invokes only the existing `LeagueEncounterReplayService`/LCU writer on explicit click, with the current-region/account/session checks and cancellation already owned there. Invalid/incomplete metadata leaves replay disabled. No new transport, credential owner, persistent poller or package.

## Native SGP enrollment and draft configuration ownership (Draft #357, 2026-10-31)

`LeagueSgpServerCatalog` uses the existing public-data transport for source-pinned configuration, reconstructs every accepted snapshot from immutable builtin servers, and admits new Tencent IDs only when their uppercase alphanumeric platform, optional regionPathParam, provider-owned exact DNS template, HTTPS scheme, port 21019 and root path agree. Later accepted catalogs revoke omitted dynamic regions. New Riot regions are admitted only through the later exact-host and pinned-gateway trust policy above. Only `LeagueSgpMatchHistoryApiClient` continues to own authenticated SGP reads; no credentials are passed to public-data configuration fetches.

`LeagueAutoSelectGroupCatalog` refreshes the SGP directory first on the existing explicit advanced-editor path and accepts server-specific group scopes only for trusted known catalog entries. `LeagueEfficiencyModule` passes the existing LeagueClientModule session owner into the phase-scoped `LeagueAutoPickBanController`. Its two existing LCU reads fence process identity, region and platform, while `LeagueAutoSelectContext` binds server, source-supported role and group into the action context. Preflight re-reads the bound context before any action write. This adds no polling loop, client pool or independent authentication owner.

## SGP GSM live ownership and remote auto-select group routing (Draft #357, 2026-10-31)

`LeagueSgpMatchHistoryApiClient` owns the source-pinned GSM-by-PUUID, GSM-by-gameId and stats EOG same-region GET routes under its existing League-session credential, shared 8-second deadline and account/region session checks. `LeagueLiveDataService.TryRefreshSgpTeamsAsync` is called only by the visible Live refresh action while InProgress. It reads the local LCU summoner before/after, validates GSM playerCredentials gameId/PUUID and both teams, then rechecks LCU gameflow phase/gameId before merging only verified non-secret roster fields. A 90-second memory-only overlay is reused on normal 10-second Live refreshes only after a bounded LCU owner read; no remote background poller or second credential owner exists. Anonymous bot entries cannot create a false identity. Raw GSM JWT/encryption fields are neither persisted nor logged.

`LeagueAutoSelectGroupCatalog` shares `LeaguePublicDataTransport` for exact HTTPS `/config/v1/auto-select/groups` with a 4-second deadline and 2-hour on-demand gate, activated by opening the native advanced profile editor. It validates monotonic timestamps, known group IDs, pinned game-mode families, local icon paths, wildcard SGP scope, supported positions and already-modeled special IDs. New group IDs, region-specific rules or unmodeled additional actions leave built-ins intact. `LeagueAutoSelectContext.Bind` adds the resolved group to the phase/queue context key, so mid-action remote mapping changes invalidate stale preflight results before a write. No new package, periodic polling, auth transport, production or updater changes.

## On-demand SGP server catalog ownership (Draft #357, 2026-10-31)

`LeagueSgpServerCatalog` reads pinned Akari's public `/config/v1/sgp/league-servers` only on regional history or SGP-capable player-profile entry. The existing `LeaguePublicDataTransport` owns HTTP, disk cache, timeout and cancellation; its allowlist permits only the exact Akari HTTPS host, default port and configuration path. A static two-hour gate prevents repeated requests. A bounded parser checks monotonic timestamps, known IDs, Tencent-versus-Riot ownership, platform-prefixed Tencent hosts, HTTPS ports and fixed region paths before atomically swapping the immutable server snapshot. Unknown IDs never extend cross-region privileges. Authenticated `LeagueSgpMatchHistoryApiClient.SendAsync` retains its own session/region fences and never sends bearer tokens to the public catalog transport. Regional-history ComboBox rebind and direct profile reads run only after account/session checks. The built-in list survives offline or invalid refresh. No periodic task, new HttpClient, external package, updater or production change.

## SGP recovery and same-region ranked fallback (Draft #357, 2026-10-31)

`LeagueSgpMatchHistoryApiClient.SendAsync` owns one shared 8-second request budget, live LCU credential reads and a maximum of two non-mutating HTTP attempts. Only a new token permits retry after 401; 502/503/504 or transport errors allow one bounded delayed retry. HTTP 429 is intentionally not retried. Each attempt verifies the same LeagueClientSession and region. `ILeagueSgpRankedStatsApi` adds an optional authenticated read for current-server-only `leagues-ledge/v2/rankedStats/puuid/{puuid}` with no cross-region expansion. `LeaguePlayerDataService.LoadPlayerDetailsAsync` consults that interface only when LCU ranked data is absent, the selected source is not LCU-only and the server is local. It validates and projects source `rank`/historical `*Rank` fields to existing `division`/historical `*Division` native columns while maintaining request-gate, owner fences, partial status and cancellation. Source/test SHA `f44c562` passed four Windows workflows. No new timers, background network owner, persistent credentials, external packages or release changes.

## Player history mastery and SGP alias ownership (Draft #357, 2026-10-31)

The `LeaguePlayerHistoryAnalysis.ShowAsync` transient dialog now exposes a mastery tab using `LeaguePlayerDataService.LoadPlayerMasteriesAsync` only when opened, initially for eight entries and on explicit user opt-in for the full list. It reuses the existing session/owner and request gate, cancel-on-close token, `LeaguePlayerProfileDialog.MasteryDetailText` source fields and shared champion selection; `LeagueHistoryMasteryProjection` is a pure bounded view model. No second Gameflow owner, new timer, concurrent polling or additional authentication path exists. In `LeagueSgpMatchHistoryApiClient.CurrentServerId`, pinned non-Tencent SGP region aliases map to existing allowlisted server entries before `ResolveServer` applies its same-region / Tencent-group restrictions. Final Windows CI and live Tencent acceptance are distinct checks.

## Champion analysis overview and shared selection (Draft #357, 2026-10-31)

`LeagueHistoryChampionOverview` projects the 29 existing `LeagueHistoryChampionComparison` metrics into source-shaped performance, combat and economy groups. `LeagueHistoryChampionOverviewView` owns a bounded WinForms ListView with available/total evidence, hero selector and standard/Arena/streak summary. `LeaguePlayerHistoryAnalysis.ShowAsync` coordinates report, overview, comparison-left and jungle champion selectors; history hydration updates the same account-fenced snapshot without another request, cache or polling owner. `LeagueHistoryChampionComparisonSmokeTest` covers projection and UI refresh; executable `0537253` passed all four Windows workflows. Source mastery and full visual fidelity remain separate gaps.

## Native champion role distribution (Draft #357, 2026-10-31)

`LeaguePlayerHistoryAnalysis.ShowAsync` now owns a lazily visible, source-aligned `LeagueHistoryPositionChart` tab. The control consumes only the existing deduplicated/normalized per-champion or overall `LeagueHistoryPositionStat` list and draws a bounded five-role doughnut with localized count/percentage legend and accessible summary. Report champion selection and account-fenced hydration refresh the chart, preserving the selected champion when still available. No additional request owner, polling or resource dependency; source/test commit `f40c897` passed four Windows workflows. Native Win10/DPI acceptance is pending.

## Native ranked card and tier-emblem presentation (Draft #357, 2026-10-31)

`LeaguePlayerProfileDialog` owns two compact solo/flex summary cards above its existing solo/flex detail and all-queue ranked history lists. Both cards and history tier cells reuse `LeaguePlayerDataService.RankedEntry/RankedQueueEntries` from the already-loaded LCU ranked snapshot. `RankTierIndex` accepts only the ten pinned tier names; `DrawRankMedal` draws bounded GDI shield approximations without a binary image dependency or new request. Ranked win-rate display is suppressed for unknown/unranked entries; true zero LP remains distinct from absent fields. The summary card accessible descriptions expose complete text, and history rows keep their existing localized tier/division text. Source-level GDI/record tests and four Windows CI workflows passed at executable `aa25d01`; live DPI and exact Akari artwork are not claimed.

## On-demand player profile and mastery images (Draft #357, 2026-10-31)

`LeaguePlayerForm` passes its existing allowlisted `LoadEncounterAssetAsync` delegate into `LeaguePlayerProfileDialog`. The profile dialog derives pinned Akari LCU champion/profile icon paths only from bounded positive numeric IDs; the icon callback shares one three-request semaphore for the profile header and mastery list. A native 28px `ImageList` decorates mastery rows while retaining their text and selected detail. Requests are limited to 24 visible rows per view and 64 distinct champions per dialog, queued only after an explicit mastery-tab load or user scrolling/filtering; no polling or additional metadata read. Account/session mismatch, form lifetime cancellation and changing profile icon generation reject stale results; owned bitmaps and the image list are released on dialog disposal. Mastery details are shared between selected text and hover tooltips. `LeaguePlayerDataService` transport, ranked history, mastery score, and remote region rules remain unchanged. Native visual/DPI acceptance is outstanding.

## Native champion mastery list sorting and selection (Draft #357, 2026-10-31)

`LeaguePlayerProfileDialog` reuses the existing on-demand `LeaguePlayerDataService.LoadPlayerMasteriesAsync` top-eight/full-list reads. `FilterAndSortMasteries` performs bounded in-memory champion-name/ID filtering and stable user-selectable ordering (name, level, points, last play), keeping absent values last and point/ID ties deterministic. The ListView restores the selected champion across re-render where still present, reports filtered/total counts, and retains the top-eight source score when the full list is opened. No additional API, timer, dependency or cross-region request; account/session fences and cancellation remain owned by the existing dialog/service. Final executable `1186f42` passed four Windows CI workflows; physical Tencent CN/Win10 DPI remains deferred.

## Native ranked all-queue history projection (Draft #357, 2026-10-31)

`LeaguePlayerDataService.RankedQueueEntries` derives a deterministic bounded set of queue entries from the existing `/lol-ranked/v1/ranked-stats/{puuid}` payload. It shares `RankedEntry` identity validation and `queueMap` precedence, filters to `RANKED_*` queue types, sorts known queues first, and caps display at 16 entries. `LeaguePlayerProfileDialog` renders the original solo/flex summary plus the all-queue history table in one ranked tab, including previous-season highest and missing/unranked-aware numeric fields. No new session owner, request, timer or dependency. Synthetic validation and four Windows CI workflows passed for `f8facbd`; real Tencent/Win10 DPI behavior remains unverified.

## Verified MatchCard champion identity and keyboard-grid (Draft #357, 2026-10-31)

Pinned LeagueAkari v1.5.1 `MatchCardOverview.vue` renders each participant's champion portrait and (where sourced) position. GGman executable [1ebe0b1](https://github.com/xianyumht-cmd/facm/commit/1ebe0b1226ae0a2ffb077d37a98c39d32409c8c1) adds cached native 40px champion portraits with explicit ID fallback and theme-semantic result borders, separates player/champion/result lines, and adds Left/Right/Up/Down keyboard navigation respecting responsive 1–3-column grid boundaries. It reuses the existing catalog-backed, three-request image gate, bounded 32 distinct champion images and form-lifetime disposal. Follow-up [091d31a](https://github.com/xianyumht-cmd/facm/commit/091d31a681f3a3ae8334647d076b08cae5365b03) conditionally projects SGP-supplied `teamPosition` (never guesses from LCU) to compact TOP/JG/MID/BOT/SUP labels; unknown roles remain hidden. Synthetic checks cover portrait painting/fallback, grid edges and LCU missing-role semantics. Final executable HEAD is `091d31a`; four Windows workflows were initiated: [Build #41144368373](https://github.com/xianyumht-cmd/facm/actions/runs/41144368373), [Glass #41144368193](https://github.com/xianyumht-cmd/facm/actions/runs/41144368193), [UI Text #41144368331](https://github.com/xianyumht-cmd/facm/actions/runs/41144368331), [Mayhem #41144368241](https://github.com/xianyumht-cmd/facm/actions/runs/41144368241). **All four Windows CI workflows passed for final executable/test HEAD `091d31a`**; the four run links above are the verification evidence. This does not claim exact Akari animations, actual SGP position availability, Tencent CN gameplay, Win10 DPI or production readiness. Draft only; no updater, release or GGman 3.5.78 modification.

## Verified MatchCard responsive native participant cards (Draft #357, 2026-10-31)

Pinned LeagueAkari v1.5.1 `14557723706ccc0e0a9d62c470141d4cb7190fcd` `MatchCardOverview.vue` uses participant cards with KDA, damage share, CS/min, item/spell/rune/augment icons and result/tags. Candidate [a57592c](https://github.com/xianyumht-cmd/facm/commit/a57592cad446374c21bb8e929639363c49351706) adds a responsive native **player cards** tab alongside the existing detailed table, rune, radar and timeline views. Each participant card shows KDA/result, localized participation/damage-share/CS-per-minute/gold-per-minute, separate actual damage/healing/gold values with missing-vs-zero semantics, compact tag preview and the already-cached equipment/spell/mode-specific rune/augment icons. Cards reflow between one, two and three columns, share the existing image dictionaries and no new network owner, timer or dependency is introduced. [855709b](https://github.com/xianyumht-cmd/facm/commit/855709ba7272cd4628e8fdae88f6191ceb93a09f) synchronizes keyboard/click card selection with the existing table, rune panel and detailed inspection, including when the table tab has not been shown. Synthetic tests cover responsive column thresholds and missing/zero damage, heal and gold values. **Four Windows workflows passed for executable/test HEAD `855709b`:** [Build #41137823567](https://github.com/xianyumht-cmd/facm/actions/runs/41137823567), [Glass #41137823589](https://github.com/xianyumht-cmd/facm/actions/runs/41137823589), [UI Text #41137823425](https://github.com/xianyumht-cmd/facm/actions/runs/41137823425), [Mayhem #41137823495](https://github.com/xianyumht-cmd/facm/actions/runs/41137823495). This is an incremental WinForms card overview, not source-identical champion portraits, full card animations, Tencent CN gameplay or Win10 DPI acceptance. PR #357 remains Draft; production 3.5.78 and updater are untouched.

## Verified MatchCard narrow-column icon overflow (Draft #357, 2026-10-31)

Pinned LeagueAkari v1.5.1 `14557723706ccc0e0a9d62c470141d4cb7190fcd` `MatchCardOverview.vue` uses responsive container breakpoints for participant detail. Native [e610467](https://github.com/xianyumht-cmd/facm/commit/e6104677e166d2f02e84bea54c334d4bf9c61c07) now bounds the existing per-player equipment, spell and rune/augment icon drawing to the actual column width. When there is insufficient space, the final visible slot becomes an explicit `+N` remaining-count marker rather than silently clipping later positions; full-width seven/eight item positions, two spells and mode-specific rune/augment icons remain unchanged, and existing hover details still expose the complete build. [38f93a8](https://github.com/xianyumht-cmd/facm/commit/38f93a84938a3a2f4464cb2178a7af71746bf2ae) hardens the synthetic narrow-column GDI assertion. **All four Windows workflows passed for executable/test HEAD `38f93a8`:** [Build #41130615819](https://github.com/xianyumht-cmd/facm/actions/runs/41130615819), [Glass #41130615833](https://github.com/xianyumht-cmd/facm/actions/runs/41130615833), [UI Text #41130615902](https://github.com/xianyumht-cmd/facm/actions/runs/41130615902), [Mayhem #41130616018](https://github.com/xianyumht-cmd/facm/actions/runs/41130616018). Windows Release build log reports 0 warnings/errors; separate test compilation retains the existing ToolsModule CS0618 warning. Player, Dashboard and performance smoke passed. No new asset request, timer, package, updater, merge, release or production GGman 3.5.78 change. This fixes a narrow-column clipping case, **not** Akari's full responsive per-player card geometry or Tencent CN/Win10 DPI acceptance. PR remains Draft.

## Verified MatchCard per-player rune/augment inline icons (Draft #357, 2026-10-31)

LeagueAkari v1.5.1 pinned source `14557723706ccc0e0a9d62c470141d4cb7190fcd` `MatchCardOverview.vue` displays two ordinary-mode rune icons (first primary perk and secondary perk style), or up to six CHERRY/KIWI augments. Native [2091102](https://github.com/xianyumht-cmd/facm/commit/209110208634b07fd413f38785c8620a968e0e36) adds a mode-specific inline icon column for every participant, using those exact source slot selections. Missing icons retain catalog name/#ID text fallback. The local perkstyle parser now retains allowlisted LCU style icon paths in a cloned catalog dictionary. The dialog loads at most 48 distinct rune/augment images on Shown, reusing the shared three-request gate and form-lifetime cancellation/disposal; no new endpoint, polling, timer or runtime dependency. Synthetic fixtures cover classic/Cherry/Kiwi, missing/invalid/positional slots, GDI drawing, safe style path parsing and cloning. **All four Windows CI workflows passed for executable/test [2091102](https://github.com/xianyumht-cmd/facm/commit/209110208634b07fd413f38785c8620a968e0e36):** [Windows Build #41122709953](https://github.com/xianyumht-cmd/facm/actions/runs/41122709953), [Glass #41122709949](https://github.com/xianyumht-cmd/facm/actions/runs/41122709949), [UI Text #41122710150](https://github.com/xianyumht-cmd/facm/actions/runs/41122710150), [Mayhem #41122709948](https://github.com/xianyumht-cmd/facm/actions/runs/41122709948). Windows Release compiled with 0 warnings/errors; the separate existing ToolsModule CS0618 test-build warning remains. This is a compact native approximation, not Akari's exact responsive 20px card geometry or Tencent CN/Win10 DPI/lifecycle acceptance. Remaining: complete card layout, profile/rank/mastery and other pinned source gaps. PR remains Draft; no merge, release, updater or production GGman 3.5.78 change.

## Verified per-participant MatchCard summoner spell icons (Draft #357, 2026-10-31)

The native scoreboard now adds a dedicated two-slot spell column after equipment. Each participant retains the original two spell positions, including unknown or missing IDs; cached spell images are owner-drawn while rows without cached images show existing catalog names or explicit IDs. On Shown the dialog requests at most 24 distinct spell images from the existing local catalog callback, reusing the three-request gate and form-lifetime cancellation. Item and spell images have separate dialog-owned dictionaries, both disposed on close. The row tooltip and selected-player icon strip remain unchanged. Synthetic projection/GDI checks cover slot order, invalid/missing IDs, cached and missing images, and row isolation. Executable/synthetic [5d500d8](https://github.com/xianyumht-cmd/facm/commit/5d500d810b824bc0401b9b1cfd98f5135b6aae81) passed all four Windows workflows: [Windows Build #41115291642](https://github.com/xianyumht-cmd/facm/actions/runs/41115291642), [Glass #41115291684](https://github.com/xianyumht-cmd/facm/actions/runs/41115291684), [UI Text #41115291729](https://github.com/xianyumht-cmd/facm/actions/runs/41115291729), [Mayhem #41115291641](https://github.com/xianyumht-cmd/facm/actions/runs/41115291641). Windows Release compiled with 0 warnings/errors and league-player/dashboard/performance smoke passed; a separate existing ToolsModule CS0618 test-build warning remains; full per-player rune/augment icons, card geometry and Tencent CN/Win10 DPI acceptance remain outstanding. No new endpoint, timer, package, updater, merge, release or production change.

## MatchCard seven-slot item projection and bounded icon ownership (Draft #357, 2026-10-31)

`LeagueEncounterMatchScoreboardDialog.GetMatchRowItemSlots` keeps seven positional item slots (six equipment plus trinket), with a distinct optional eighth role-bound item. `GetMatchRowItemIds` continues to supply the older positive-only text preview/tooltip contract. Only the ListView equipment subitem (index 9) is owner-drawn, with empty-slot borders, cached icons and `#` for positive IDs whose icon is not loaded; if no icon is cached for a row, native text preview remains. The dialog loads at most 48 distinct positive slot IDs on Shown using the existing catalog `loadAsset` callback and shared three-request semaphore, and cancels/disposes owned images on close. No additional endpoint, background timer, dependency or long-lived cache. [83295d1](https://github.com/xianyumht-cmd/facm/commit/83295d1e2133801a8b3f09588ad57b1fba85b2bd) passed [Build #41106613429](https://github.com/xianyumht-cmd/facm/actions/runs/41106613429), [Glass #41106613213](https://github.com/xianyumht-cmd/facm/actions/runs/41106613213), [UI Text #41106613591](https://github.com/xianyumht-cmd/facm/actions/runs/41106613591), [Mayhem #41106613363](https://github.com/xianyumht-cmd/facm/actions/runs/41106613363). Full Akari card/spell/rune layout and physical DPI remain separate.

## MatchCard compact per-row equipment projection (Draft #357, 2026-10-31)

`LeagueEncounterMatchScoreboardDialog.FormatMatchRowItemPreview` projects the already-loaded participant's seven positive item slots and optional nonduplicated role-bound item into the existing native scoreboard. It displays up to two catalog names or `#ID` fallbacks plus localized `+N`; missing evidence stays `—`. The new column follows the performance-tag column without changing its index, style ownership or hover data. Default dialog and adjacent column widths accommodate the extra field. No new request, image-cache owner or background work. Executable/test candidate [3887a16](https://github.com/xianyumht-cmd/facm/commit/3887a16be792c33ccbb1e95a6264bcf658221a7c) passed [Windows Build #41088918374](https://github.com/xianyumht-cmd/facm/actions/runs/41088918374), [Glass #41088918316](https://github.com/xianyumht-cmd/facm/actions/runs/41088918316), [UI Text #41088918459](https://github.com/xianyumht-cmd/facm/actions/runs/41088918459), [Mayhem #41088918803](https://github.com/xianyumht-cmd/facm/actions/runs/41088918803). Full per-player item/spell/rune **image** slots and Tencent CN/Win10 DPI visual acceptance remain open.

## Selected MatchCard build mode boundary (Draft #357, 2026-10-30)

`LeagueEncounterMatchScoreboardDialog.IsAugmentMatchMode` centralizes the pinned CHERRY/KIWI versus ordinary-rune presentation rule for the existing per-row tooltip, selected-player icon strip and selected detail text. The same already-loaded participant/catalog snapshot supplies both paths. Icon loading remains selection-cancelable through the existing `_selectionVersion`, linked token and shared `IconRequestGate`; no new network/cache owner or resident task. Candidate [9d234e9](https://github.com/xianyumht-cmd/facm/commit/9d234e9c6100c380e3b28c62bbf2955a4e286e74) passed four Windows workflows ([Windows Build #41080822511](https://github.com/xianyumht-cmd/facm/actions/runs/41080822511), [Glass #41080822688](https://github.com/xianyumht-cmd/facm/actions/runs/41080822688), [UI Text #41080822469](https://github.com/xianyumht-cmd/facm/actions/runs/41080822469), [Mayhem #41080822407](https://github.com/xianyumht-cmd/facm/actions/runs/41080822407)). Native inline per-participant icon layout remains separate work.

## Native MatchCard row tag theme lifecycle (Draft #357, 2026-10-30)

`LeagueEncounterMatchScoreboardDialog` caches each participant's existing ordered tag entries beside its ListView item, so the existing `FacmThemeRuntime.ThemeChanged` notification can restyle first-tag cells without recomputing metric leaders or issuing requests. `StyleMatchRowTag` owns category foreground/background and neutral/target surfaces; its optional palette input supports deterministic light/dark synthetic assertions. The dialog unsubscribes on disposal, while the selected-player `LeagueMatchTagStrip` retains its independent theme owner. Executable `e05686c`, synthetic `27ea5c3`; four Windows CI gates passed ([Windows Build #41063014854](https://github.com/xianyumht-cmd/facm/actions/runs/41063014854), [Glass WebView2 #41063014796](https://github.com/xianyumht-cmd/facm/actions/runs/41063014796), [UI Text #41063014876](https://github.com/xianyumht-cmd/facm/actions/runs/41063014876), [Mayhem Source #41063014835](https://github.com/xianyumht-cmd/facm/actions/runs/41063014835)). This is a bounded native visual lifecycle fix, not full Vue card/DPI equivalence.

## Native MatchCard first-tag cell color ownership (Draft #357, 2026-10-30)

`LeagueEncounterMatchScoreboardDialog.StyleMatchRowTag` applies `LeagueMatchTagStrip.TagColor` to the first tag cell only, with `FacmDesignSystem.ReadableTextOn` and explicit neutral backgrounds for other cells, empty tags and target highlighting. `FormatMatchRowTagPreview` reuses `LeagueMatchTagStrip.ChipLabel` and source `+99` overflow cap. Existing ordered entries still feed full row hover and selected-player chip strip; no new data owner, request, timer or package. Executable [34bd54b](https://github.com/xianyumht-cmd/facm/commit/34bd54b2375273ef68c5438d769a99f92093cc46) passed [Windows Build #41055204048](https://github.com/xianyumht-cmd/facm/actions/runs/41055204048), [Glass WebView2 #41055204117](https://github.com/xianyumht-cmd/facm/actions/runs/41055204117), [UI Text #41055204061](https://github.com/xianyumht-cmd/facm/actions/runs/41055204061), [Mayhem Source #41055204047](https://github.com/xianyumht-cmd/facm/actions/runs/41055204047). This does not assert pixel parity or Tencent/Win10 DPI acceptance.

## Native MatchCard per-row tag preview (Draft #357, 2026-10-30)

`LeagueEncounterMatchScoreboardDialog` builds the existing `BuildCombinedMatchTagEntries` once for each bounded participant row, projecting the first ordered label (without parenthesized numeric detail) and the remaining count into a compact localized ListView column. The same entries supply the full hover tooltip; the selected-player `LeagueMatchTagStrip` remains independent. The column reuses `DynamicEncounterTagStrip` and `DynamicEncounterTagOverflow` text keys and redistributes existing column widths, with no new state owner, network call, timer or dependency. Executable [fb21a34](https://github.com/xianyumht-cmd/facm/commit/fb21a3465991adca2d959bb690316b6846b498af) passed [Windows Build #41047319125](https://github.com/xianyumht-cmd/facm/actions/runs/41047319125), [Glass #41047319131](https://github.com/xianyumht-cmd/facm/actions/runs/41047319131), [UI Text #41047319185](https://github.com/xianyumht-cmd/facm/actions/runs/41047319185), [Mayhem #41047319164](https://github.com/xianyumht-cmd/facm/actions/runs/41047319164); native Win10 DPI and full Akari `ManyTags` geometry remain unverified.

## Verified MatchCard per-row tag presentation (Draft #357, 2026-10-30)

The existing `LeagueEncounterMatchScoreboardDialog.BuildCombinedMatchTagEntries` remains the single source for multikill/performance priorities. The selected-player `LeagueMatchTagStrip` still owns clickable chips and overflow. Each scoreboard `ListViewItem.ToolTipText` now projects the same sorted labels into newline-separated hover details through `FormatMatchRowTagTooltip`, with no additional data loading or duplicated metric calculation. This is a native approximation of Akari's per-participant `ManyTags`, not pixel-equivalent inline tags. Executable `8c15697`, synthetic `e7b0c9f`; all four Windows CI gates passed (Build #41041087256, Glass #41041087173, UI Text #41041087150, Mayhem #41041087161).

## MatchCard roster identity boundary (Draft #357, 2026-10-30)

`LeagueEncounterMatchScoreboardDialog.BuildMatchPerformanceTagEntries` requires one positive, distinct participant ID per selected-match roster entry before computing leader tags, in addition to its existing team/subteam and metric-completeness checks. The guard rejects duplicate snapshot entries rather than silently deduplicating their contributions to team totals; valid bounded rosters keep the existing source-pinned match/team priority and percentage behavior. Executable `12068b6` and synthetic `964cbe6` passed all four Windows workflows (Build #41032588769, Glass #41032588835, UI Text #41032588942, Mayhem #41032588721). No new data owner or network request.

## MatchCard peer metric evidence boundary (Draft #357, 2026-10-30)

`LeagueEncounterMatchScoreboardDialog.BuildMatchPerformanceTagEntries` reuses one bounded selected-match roster for pinned Akari v1.5.1 leader tags. Its integer and floating leader helpers require complete nonnegative teammate metrics before calculating a share or emitting team labels, and require complete nonnegative, finite **all-roster** metrics before certifying a match-wide label. Invalid opponents leave valid team-only comparisons available; invalid teammates suppress the affected category entirely. This is pure presentation logic, not a new data request or normalization owner. Executable `4c97ab4` passed four Windows CI workflows; source-wide visual and Tencent/DPI acceptance remain separate.

## First-clear map early-kill overlay ownership (Draft #357, 2026-10-30)

The existing lazy `LeaguePlayerHistoryAnalysis` map refresh passes the same selected champion/team `LeagueJungleHistoryAggregate` early level-3/4 kill positions into `LeagueEventMap.SetFirstCampMap`; no new fetch or cache owner is introduced. `LeagueEventMap` normalizes and bounds the positions, renders source orange/purple X marks after observed camp circles, and treats early-only maps as valid instead of showing a false empty-camp panel. A subsequent selection replaces both arrays; switching to scatter or a selected event clears first-camp state. `DrawFirstCampEarlyKills` shares the existing diagonal-X primitive, scales with map bounds and DPI, and is covered by deterministic GDI/control smoke. [Executable 3d0c0ef](https://github.com/xianyumht-cmd/facm/commit/3d0c0ef099d51bea78431a95aa6e31cecc35bfd1) passed four Windows gates ([Windows Build #41020006376](https://github.com/xianyumht-cmd/facm/actions/runs/41020006376), [Glass #41020006377](https://github.com/xianyumht-cmd/facm/actions/runs/41020006377), [UI Text #41020006391](https://github.com/xianyumht-cmd/facm/actions/runs/41020006391), [Mayhem #41020006383](https://github.com/xianyumht-cmd/facm/actions/runs/41020006383)); real-client/DPI and pixel-level source visual parity remain deferred.

## First-clear camp tooltip ownership (Draft #357, 2026-10-30)

The existing `LeagueEventMap` owns a single WinForms `ToolTip` for first-camp markers; it does not create a new view or request owner. `BuildCampMarkers` carries the already-known per-side own/invade camp counts, matching side/kind totals and each actor side's known-first-camp denominator. `HitTestCampMarker` maps cursor position through the same DPI-aware centered map bounds as `OnPaint`, and `CampMarkerTooltip` formats source-shaped localized rows only for positive observed counts. Mode switches, mouse exit and disposal clear tooltip state; the existing jungle report remains independent. Executable [5c86f9b](https://github.com/xianyumht-cmd/facm/commit/5c86f9b2f1b8e1d27821ea9722aa61c06c4eb1f7) passed all four Windows workflows ([Windows Build #41014109064](https://github.com/xianyumht-cmd/facm/actions/runs/41014109064), [Glass #41014109161](https://github.com/xianyumht-cmd/facm/actions/runs/41014109161), [UI Text #41014109100](https://github.com/xianyumht-cmd/facm/actions/runs/41014109100), [Mayhem #41014108965](https://github.com/xianyumht-cmd/facm/actions/runs/41014108965)). The source's Vue popover layout and physical DPI behavior remain unverified; no new I/O, polling or runtime dependency.

## Verified first-clear camp-map markers and invasion outline (Draft #357, 2026-10-30)

The existing lazy `LeaguePlayerHistoryAnalysis` jungle tab owns a third, opt-in **first-camp** map view beside scatter and heat density. It passes its existing champion/team-filtered `LeagueJungleHistoryAggregate` into `LeagueEventMap.SetFirstCampMap` without another data fetch. `BuildCampMarkers` maps eight pinned physical jungle-camp coordinates to the existing `Camps` dictionary: physical side's `normal` starts are own; opposing side's `invade` starts draw the amber border. The renderer uses source camp colors, shares the Rift map and blue/red territory overlay, and keeps no-data and mode-switch resets independent of the timeline point-cloud state. The text report still owns detailed per-side camp counts; hover details were subsequently added at 5c86f9b. Executable [41ee0f5](https://github.com/xianyumht-cmd/facm/commit/41ee0f505c0bcc1484b0320d32dfb1280c44b904) passed [Windows Build #41008058455](https://github.com/xianyumht-cmd/facm/actions/runs/41008058455), [Glass #41008058460](https://github.com/xianyumht-cmd/facm/actions/runs/41008058460), [UI Text #41008058522](https://github.com/xianyumht-cmd/facm/actions/runs/41008058522), [Mayhem #41008058525](https://github.com/xianyumht-cmd/facm/actions/runs/41008058525); final Tencent CN/Win10 DPI acceptance deferred. No new network, timer, persistence or runtime dependency.

## First-clear report presentation parity candidate (Draft #357, four Windows CI passed 2026-10-30)

Four Windows workflows passed for executable 81e645f: [Windows Build #41002371825](https://github.com/xianyumht-cmd/facm/actions/runs/41002371825), [Glass #41002371841](https://github.com/xianyumht-cmd/facm/actions/runs/41002371841), [UI Text #41002371778](https://github.com/xianyumht-cmd/facm/actions/runs/41002371778), [Mayhem #41002371836](https://github.com/xianyumht-cmd/facm/actions/runs/41002371836). `LeagueJungleHistoryAnalysis.Report` retains existing `LeagueJungleHistoryAggregate.Camps` ownership and side/kind denominators. Its first-clear-only `FirstClearPercent` applies source `Math.round` integer percentages, rejecting missing/invalid totals; camp rows use descending count and source `red, blue, wolves, raptors` tie priority. This is a pure report projection with no additional network request, timer, persistence or dependency. Synthetic smoke is extended; Windows CI passed; real-client acceptance remains pending. Candidate [81e645f](https://github.com/xianyumht-cmd/facm/commit/81e645f963eaeb35b57ab334956333ab78c12e0b).

## Jungle first-clear side-denominator projection (Draft #357, CI verified 2026-10-30)

`LeagueJungleHistoryAggregate.Calculate` now records `BlueFirstCampGames` and `RedFirstCampGames` at the existing verified `StartCamp`/`StartBlue` ingestion guard, alongside the combined `FirstCampGames` and normal/invade `Camps` buckets. `LeagueJungleHistoryAnalysis.Report` projects blue/red coverage against side-specific analyzed games and per-camp shares against **known starts on that same side**; unknown starts never enter percentage denominators. `UiTextCatalog` owns the localized row. Source-pinned reference: `aggregate/jungle.ts#firstClearCamp`. Executable candidate [`f9faa3d`](https://github.com/xianyumht-cmd/facm/commit/f9faa3dd3b181b5677509bc131dbd75801672089); four Windows CI gates **passed** ([Windows Build #40991677822](https://github.com/xianyumht-cmd/facm/actions/runs/40991677822), [Glass #40991677895](https://github.com/xianyumht-cmd/facm/actions/runs/40991677895), [UI Text #40991677726](https://github.com/xianyumht-cmd/facm/actions/runs/40991677726), [Mayhem #40991677942](https://github.com/xianyumht-cmd/facm/actions/runs/40991677942)), Tencent/Win10 DPI acceptance deferred. No new I/O or background owner.

## Native source-bounded jungle zone-weight report (Draft #357, 2026-10-30)

`LeagueJungleHistoryAnalysis.Report` now displays the three raw `LeagueJungleHistoryAggregate.ZoneWeights` beside its source-pinned preference classification. `FormatZoneWeight` follows `MapPreferenceSummary.vue`'s `999+` display cap without changing actual weights, ratios, sampling or the existing map; invalid negative weights display `--`. The new `UiTextKeys.LeagueJungleHistoryZoneWeights` template is owned by the existing `UiTextCatalog`. The same on-demand report owner remains responsible; no added fetch, timer, persistence or dependency. [d0dd73d](https://github.com/xianyumht-cmd/facm/commit/d0dd73d94f4c6fc1e9fa36ca2d1042f0581426bf) passed four Windows workflows ([Windows Build #40985607519](https://github.com/xianyumht-cmd/facm/actions/runs/40985607519), [Glass #40985607466](https://github.com/xianyumht-cmd/facm/actions/runs/40985607466), [UI Text #40985607510](https://github.com/xianyumht-cmd/facm/actions/runs/40985607510), [Mayhem #40985607463](https://github.com/xianyumht-cmd/facm/actions/runs/40985607463)); real Tencent/Win10 DPI acceptance remains pending.

## Native multi-match jungle map preference projection (Draft #357, 2026-10-30)

`LeagueJungleHistoryAnalysis.ResolveMapPreference` is a pure report-side projection of the existing `LeagueJungleHistoryAggregate.ZoneWeights`; it follows the pinned Akari `jungle-pathing-analysis/preference.ts` combined-lane-first thresholds, then individual-lane dominance and balanced fallback. Missing or malformed zone weights return an explicit unknown preference. `Report` adds the localized label and percentage without changing aggregation, map rendering, fetch ownership, timeline payloads or persistent state. `UiTextCatalog` scatter legend and coverage labels now match `LeagueEventMap`'s already-verified lane-colored dots and X marks. [4e94053](https://github.com/xianyumht-cmd/facm/commit/4e9405309c98324992c9a14f9a321738b3306fa2) passed four Windows workflows ([Windows Build #40979773818](https://github.com/xianyumht-cmd/facm/actions/runs/40979773818), [Glass #40979773822](https://github.com/xianyumht-cmd/facm/actions/runs/40979773822), [UI Text #40979773902](https://github.com/xianyumht-cmd/facm/actions/runs/40979773902), [Mayhem #40979773814](https://github.com/xianyumht-cmd/facm/actions/runs/40979773814)); Tencent/Win10 DPI remains pending.

## Source-classified per-point jungle lane flow (Draft #357, 2026-10-30)

`LeagueJungleAnalysis.Calculate` captures `MapZone` for each bounded minute coordinate and `GankLane` for each accepted confirmed-gank coordinate in aligned `MinuteLanes`/`GankLanes` arrays. `LeagueJungleHistoryAggregate.Calculate` preserves those labels across its existing 40-match cap, inserting -1 for legacy coordinate-only samples. `LeaguePlayerHistoryAnalysis` passes the labels with the four existing map layers into `LeagueEventMap.SetPointCloud`. The map normalizes coordinates without reclassifying valid source labels, selects source-indexed 54/100 lane-balanced scatter points, renders source-lane colors and computes all bounded 7x7 heatmap contributions with the same labels; legacy labels use strict-gank/broad-minute geometry fallback. No new service owner, network call, timer, stored raw timeline or dependency. [executable 5b7357b](https://github.com/xianyumht-cmd/facm/commit/5b7357be06fce2f634603460e1d93c8914e07c85) passed [Windows Build #40973505970](https://github.com/xianyumht-cmd/facm/actions/runs/40973505970), [Glass #40973505908](https://github.com/xianyumht-cmd/facm/actions/runs/40973505908), [UI Text #40973505923](https://github.com/xianyumht-cmd/facm/actions/runs/40973505923), [Mayhem #40973505937](https://github.com/xianyumht-cmd/facm/actions/runs/40973505937); physical Tencent CN/Win10 DPI acceptance remains deferred.

## Strict gank lane versus broad minute-position zone (Draft #357, CI verified)

`LeagueJungleAnalysis.Calculate` already uses the pinned `GankLane` classifier to accept and count lane ganks; `MapZone` remains the source-equivalent broad classifier for minute positions. `LeagueEventMap.SetPointCloud` now uses `GankLaneIndex` (round-tripped normalized Rift coordinates, strict lane with broad fallback) when balancing and painting gank markers. `BuildHeatmap` assigns gank weight 5 to its strict lane and minute weight 1 to its broad zone; it still consumes all bounded points, independent of the 54/100 scatter limits. This fixes an inconsistent visual reclassification without changing stored timeline payloads, requests, ownership or runtime dependencies. Synthetic Windows smoke and four workflows passed for [962223a](https://github.com/xianyumht-cmd/facm/commit/962223a92a8f301313fdf68dd1c870597939f68b) ([Build #40966200301](https://github.com/xianyumht-cmd/facm/actions/runs/40966200301), [Glass #40966200319](https://github.com/xianyumht-cmd/facm/actions/runs/40966200319), [UI Text #40966200317](https://github.com/xianyumht-cmd/facm/actions/runs/40966200317), [Mayhem #40966200353](https://github.com/xianyumht-cmd/facm/actions/runs/40966200353)); explicit lane metadata and physical Tencent/DPI parity remain open.

## Lane-balanced jungle scatter rendering (Draft #357, CI verified)

`LeagueEventMap.SetPointCloud` now applies the pinned `GankPreferenceSummary.vue` 54-position/100-kill scatter budgets after normalizing the existing bounded point arrays. `BalanceByLane` implements `GankMap.vue`'s equal base quotas, capacity-aware redistribution, evenly spaced sampling and original-order reconstruction by **source indices**, retaining identical-coordinate observations. Only scatter arrays are sampled: `BuildHeatmap` continues to aggregate all bounded original points and `LeagueJungleHistoryAggregate` preserves raw counters and map coverage. The native `LaneIndex` remains geometric rather than source-labeled. Synthetic checks are in `LeagueEventMapSmokeTest`; **All four Windows workflows passed for executable 8f947d0:** [Windows Build #40957752108](https://github.com/xianyumht-cmd/facm/actions/runs/40957752108), [Glass WebView2 #40957752009](https://github.com/xianyumht-cmd/facm/actions/runs/40957752009), [UI Text Contract #40957752110](https://github.com/xianyumht-cmd/facm/actions/runs/40957752110), [Mayhem Source Probe #40957752125](https://github.com/xianyumht-cmd/facm/actions/runs/40957752125). Windows Release build logged 0 warnings/0 errors and Player/Dashboard/performance smoke passed. No new owner or background work.

## Jungle scatter marker ownership (Draft #357)

`LeagueEventMap` renders the existing compact Rift jungle-history positions as top/mid/bot translucent circles and lane-colored X gank markers, using three cached brushes and three pens per paint rather than per-point GDI allocation. `LaneIndex` maps normalized image coordinates back into the existing `LeagueJungleAnalysis.MapZone` geometric lane classifier; unlike pinned Akari's explicit `MapLanePoint.lane`, this is a best-effort coordinate projection. The original level-3/4 rings, weighted heatmap and single-event mode remain independent. Synthetic drawing/palette smoke and four Windows CI workflows passed for executable [94a33b1](https://github.com/xianyumht-cmd/facm/commit/94a33b13caa161b166dd94002d5dd05a9d9b1ba0); real client and DPI visual acceptance are pending.

## Jungle spatial side overlay (Draft #357)

`LeagueEventMap` draws the pinned `GankMap.vue` blue/red diagonal territory tint and dashed white dividing line only for Rift map 11's existing point-cloud owner, before scatter or heatmap markers. It does not alter the map's coordinates, source provenance, selection, I/O or single-event mode. `LeagueEventMapSmokeTest` checks polygon orientation. Executable [850d2d8](https://github.com/xianyumht-cmd/facm/commit/850d2d8e7faecec41c750b9dce6491bd4a8c6069) passed all four Windows workflows; live DPI and visual acceptance remain pending.

## Verified source-weighted jungle density mode in the existing map owner (Draft #357)

`LeagueEventMap` retains the source-confirmed scatter projection and adds an explicit user-toggleable, cached 7x7 weighted density projection for Rift map 11. Each minute sample contributes weight 1 and each lane-classified gank contributes weight 5; the fourteen heaviest cells use weighted centroids, dominant top/mid/bot zone colors and intensity-based opacity. The projection is recomputed only when the existing on-demand jungle sample changes, never during `OnPaint` or via a new network timer. `LeaguePlayerHistoryAnalysis` owns the toggle in the already-lazy jungle map tab; `LeagueEventMapSmokeTest` checks source-shaped weighting and toggling. Executable candidate [bf209a5](https://github.com/xianyumht-cmd/facm/commit/bf209a5967529d79c31e7a4186aae4e00c1a41c5) passed all four Windows CI gates; final Tencent/Win10 DPI remains deferred.

## Verified native MatchCard colored chips and bounded overflow (Draft #357)

## MatchCard overflow popover (Draft #357, 2026-10-29)

`LeagueMatchTagStrip` owns a single native `ContextMenuStrip` with a `ToolStripControlHost`-hosted `FlowLayoutPanel` of accessible, source-colored hidden-tag buttons. The panel wraps left-to-right and scrolls within a monitor-bounded viewport; `OverflowPanelSize` determines deterministic width and row/height bounds. The owner rebuilds/disposes the host on tag, size or font changes, and reapplies semantic colors on theme changes. No second data request or Gameflow owner is created. Executable `07c924b` passed four Windows workflows; final physical DPI acceptance remains open.


The selected-match native detail now renders the source-pinned priority stream as compact colored chips, with metric details on hover, keyboard-focusable `+N` overflow and a native expandable list of hidden labels. The accessible full tag stream is retained on the strip; the detail text no longer duplicates the same tag line. Layout recomputes on resize and selection changes, without timers, network requests or new dependencies. The palette follows the pinned LeagueAkari v1.5.1 light-mode category colors; exact CSS geometry, dark-theme shades and Tencent/Win10 DPI behavior still require final visual acceptance. Pure synthetic checks cover source ordering, chip-label extraction, palette categories and reserved overflow widths. **Executable [60c2e61](https://github.com/xianyumht-cmd/facm/commit/60c2e610632f6ecd49c15f88411a8c90cde1f583) passed all four Windows workflows:** [Build #40811955740](https://github.com/xianyumht-cmd/facm/actions/runs/40811955740), [Glass #40811955522](https://github.com/xianyumht-cmd/facm/actions/runs/40811955522), [UI Text #40811956281](https://github.com/xianyumht-cmd/facm/actions/runs/40811956281), [Mayhem #40811955541](https://github.com/xianyumht-cmd/facm/actions/runs/40811955541). Windows job `123244116680` confirms `Build succeeded`, 0 errors and Player/Dashboard/performance smoke. Initial chip candidate `1a851a1` failed the UI text contract for a literal `+N` label; localized registry fix `60c2e61` passed all four gates. PR #357 remains Draft; no merge, release, updater or production change.

## Verified unified MatchCard tag priority stream (Draft #357)

Pinned LeagueAkari 1.5.1 `src/renderer-shared/components/match-card/utils/tags.tsx#usePlayerTags` concatenates multikill, turret-area and other performance tags before sorting by descending priority. The native selected-player details now call `FormatCombinedMatchTags` once instead of rendering separate multikill/performance lines. Existing `FormatMultikillTags` and `FormatMatchPerformanceTags` remain testable compatibility formatters; the combined path shares their source-derived nullable predicates and one stable priority sort. Penta (20000), dynamic double/triple streak counts, fixed leader priorities and ties now interact in one accessible text stream. Turret-area tags are inserted before other performance tags, preserving pinned source order when a dynamic CS-advantage tag ties their priority. A missing/invalid team roster still allows independently evidenced multikills, without fabricating leader claims. Synthetic encounter smoke covers cross-family dynamic priorities, equal-priority source order, one-line rendering, sparse rosters and null selection. **Executable [6e2c229](https://github.com/xianyumht-cmd/facm/commit/6e2c2292649f81540f4e6ab13b4a80e003b04e87) passed all four Windows workflows:** [Build #40806545977](https://github.com/xianyumht-cmd/facm/actions/runs/40806545977), [Glass #40806545809](https://github.com/xianyumht-cmd/facm/actions/runs/40806545809), [UI Text #40806546078](https://github.com/xianyumht-cmd/facm/actions/runs/40806546078), [Mayhem #40806546172](https://github.com/xianyumht-cmd/facm/actions/runs/40806546172). Windows Build job `123226795020` confirms zero-error build and league-player/dashboard/performance smoke. No additional network work, timer, runtime dependency, updater or production change. Colored native ManyTags chips, hover/overflow and Tencent/Win10 DPI acceptance remain open; PR #357 stays Draft and GGman 3.5.78 unchanged.

## Native MatchCard turret-area kill tag projection

The existing `LeaguePlayerDataService.ParseParticipants` SGP branch reads optional `challenges.killsNearEnemyTurret` and `challenges.killsUnderOwnTurret` into nullable `LeaguePlayerMatchParticipant` fields; the pinned LCU adapter has neither metric. The selected-match scoreboard passes `LeaguePlayerMatchSummary.MapId` and `GameDurationSeconds` into `FormatMatchPerformanceTags`. That pure formatter applies Akari 1.5.1 map 11 (5/6-minute) and map 12 (1.5/1.5-minute) kill-rate thresholds, positive/known count guards, priorities 1660/1640 and source labels, without additional I/O, resident polling, window or runtime dependency. Synthetic coverage is in `LeagueEncounterHistorySmokeTest`. Executable [7a56cf5](https://github.com/xianyumht-cmd/facm/commit/7a56cf5b77484f08108328888bcc750fe5734a5a) passed [Windows Build #40800511750](https://github.com/xianyumht-cmd/facm/actions/runs/40800511750), [Glass #40800511704](https://github.com/xianyumht-cmd/facm/actions/runs/40800511704), [UI Text #40800511678](https://github.com/xianyumht-cmd/facm/actions/runs/40800511678), [Mayhem #40800511665](https://github.com/xianyumht-cmd/facm/actions/runs/40800511665); Windows Build job `123207226003` confirms zero-error compilation and Player/Dashboard/performance smoke. Colored chip/overflow fidelity and Tencent/Win10 DPI acceptance remain open.

## Selected-match SGP CS-advantage and knock-up tag projection

`LeaguePlayerDataService.ParseParticipants` projects nullable `challenges.maxCsAdvantageOnLaneOpponent` and `challenges.knockEnemyIntoTeamAndKill` from normalized SGP participants into `LeaguePlayerMatchParticipant`. The pinned Akari 1.5.1 participant adapter leaves both unavailable in LCU, so the native path does not invent local-client values. `LeagueEncounterMatchScoreboardDialog.FormatMatchPerformanceTags` applies the original CS advantage threshold 40 and dynamic priority 750 + 10 × advantage, and the knock-up-assisted kill threshold 6 and priority 660; the existing localized text catalog and ordered tag list own presentation. Finite-number/optional-count guards preserve sparse data and tests verify fractional count rounding, priority, below-threshold suppression and nested SGP normalization. Executable [`ccde0e4`](https://github.com/xianyumht-cmd/facm/commit/ccde0e4f821b302e96b084b7c887b4f97cfb6107) passed all four Windows workflows: [Build #40793557431](https://github.com/xianyumht-cmd/facm/actions/runs/40793557431), [Glass #40793557440](https://github.com/xianyumht-cmd/facm/actions/runs/40793557440), [UI Text #40793557432](https://github.com/xianyumht-cmd/facm/actions/runs/40793557432), and [Mayhem #40793557448](https://github.com/xianyumht-cmd/facm/actions/runs/40793557448). Windows Build job `123184390204` confirms `Build succeeded.`, `0 Error(s)`, `league-player`, `league-dashboard` and performance-budget smoke. No new request, cache, timer, dependency, window, release or production change. Colored ManyTags/overflow and Tencent/Win10 DPI remain pending.

## Selected-match damage/gold efficiency tag projection

`LeagueEncounterMatchScoreboardDialog.FormatMatchPerformanceTags` now derives source-pinned damage-to-gold efficiency from the same bounded `LeaguePlayerMatchParticipant` snapshot used by other MatchCard leader tags. Both `DamageAvailable` and `GoldAvailable` must be true, and measured counts nonnegative; `Math.Max(1, goldEarned)` mirrors Akari's `noZero` denominator. `AddMatchValueLeaderTag` handles all-match/team maxima, ties, percentage formatting, verified ordinary/Cherry group boundaries and missing comparison evidence. New localized UI text keys remain in the existing `LeagueEfficiencyUiText` owner, and encounter smoke exercises ranking and sparse-data behavior. **Executable [`823daf7`](https://github.com/xianyumht-cmd/facm/commit/823daf7ca661a139d0f5e6bb6ed36cf8ce30ba43) passed all four Windows workflows:** [Build #40786852227](https://github.com/xianyumht-cmd/facm/actions/runs/40786852227), [Glass #40786852061](https://github.com/xianyumht-cmd/facm/actions/runs/40786852061), [UI Text #40786852294](https://github.com/xianyumht-cmd/facm/actions/runs/40786852294), [Mayhem #40786852145](https://github.com/xianyumht-cmd/facm/actions/runs/40786852145). Windows Build job `123162094316` confirms build succeeded with zero errors and the Player, Dashboard and performance-contract smoke. No new network work, background polling, dependency or top-level window. Colored chips/overflow and Tencent/Win10 DPI acceptance remain open.

## Verified native MatchCard crowd-control leaders (Draft #357)

Pinned Akari 1.5.1 `match-card/utils/tags.tsx#computeCcTags` gives all-match/verified-team first `timeCCingOthers` priorities 1750/1700. The existing selected-match detail now projects nullable, finite nonnegative LCU/SGP control seconds from already-loaded participant statistics and emits match-first or Cherry/ordinary-team-first text tags, retaining ties and fractional seconds. Missing, negative or incomplete comparison evidence cannot create a false leader. Source-shaped synthetic cases cover priority, Cherry groups, ties and sparse values. **Executable [`2aa6c40`](https://github.com/xianyumht-cmd/facm/commit/2aa6c404d050b411306a9258e89d50ea15bb1287) passed all four Windows workflows:** [Build #40779777808](https://github.com/xianyumht-cmd/facm/actions/runs/40779777808), [Glass #40779777811](https://github.com/xianyumht-cmd/facm/actions/runs/40779777811), [UI Text #40779777859](https://github.com/xianyumht-cmd/facm/actions/runs/40779777859), [Mayhem #40779777906](https://github.com/xianyumht-cmd/facm/actions/runs/40779777906). Windows job `123138206071` confirms `Build succeeded`, zero errors, `league-player`, `league-dashboard` and performance-budget smoke. Live Tencent/Win10 DPI acceptance remains pending; PR #357 stays Draft, with no new request, dependency, production change or release.

## MatchCard kill and participation tag projection

The selected-match native detail surface reuses the parsed `LeaguePlayerMatchParticipant.Kills` and `Assists` fields and `LeagueCherryTeams.GroupId` to compute pinned match/team leader tags for kills (1200/1150) and kill participation (1100/1050). A team denominator sums kills only within the verified ordinary team or Cherry subteam, with conservative omission for zero/invalid evidence. `FormatMatchPerformanceTags` and its bounded numeric leader helper keep match-first precedence, positive ties, two-decimal percentages and text accessibility. There is no extra API call, persistent data or new UI owner. Source-shaped encounter smoke and four Windows workflows passed at executable `bf5f3ce`; source-wide tag styling/ordering and live Tencent/DPI acceptance remain separate.

## Selected-match tower/shield/solo/CS tag projection

The bounded `LeaguePlayerMatchParticipant` model now includes nullable tower damage, SGP-only shielding and SGP-only solo-kill challenges alongside the existing source-complete CS count. `LeaguePlayerDataService.ParseParticipants` reuses the already-loaded LCU or normalized SGP detail and preserves missing fields; it never adds a new request or cache. `LeagueEncounterMatchScoreboardDialog.FormatMatchPerformanceTags` extends the existing native selection text with pinned tower/shield match-or-team priorities, two-or-more solo kills and all-match CS leader tags. Existing group validation and complete-metric coverage prevent false claims on sparse ordinary/Cherry records; source-equivalent ties and measured team shares are retained. Synthetic encounter and regional SGP fixtures passed the four Windows CI workflows at executable `d5825a4`; source-wide chip layout, independent tag grouping, combined multikill ordering and live Tencent/DPI acceptance remain open.

## Selected-match leader-tag projection

`LeagueEncounterMatchScoreboardDialog.FormatMatchPerformanceTags` projects pinned Akari damage, healing, taken and gold match/team leader predicates from the existing bounded match-detail participant snapshot. It uses `LeagueCherryTeams.GroupId` for verified group ownership and complete per-metric coverage before issuing a leader claim, and computes team share from measured team members. The same scrollable native selection surface retains the previous multikill text and radar/damage bars. No new fetch, timer, cache, background worker or persistent model is introduced. Source-shaped encounter smoke and four Windows workflows remain the executable gate; Tencent/DPI and ManyTags presentation are not yet verified.

## Selected-match multikill tag projection

`LeaguePlayerDataService.ParseParticipants` now carries four nullable multikill counts from the same authenticated LCU or normalized SGP match-detail snapshot into `LeaguePlayerMatchParticipant`. `LeagueEncounterMatchScoreboardDialog.FormatMultikillTags` converts the nested source cumulative totals into exclusive positive counts, preserving unknown/contradictory values and pinned tag priorities, and includes the resulting line in the already-existing selected-player details. There is no additional read, cache, thread, window, settings record or account-data mutation. The remaining Akari tag groups and chip/overflow presentation are distinct unimplemented scope; Windows CI and Tencent/DPI acceptance must not be conflated.

## Selected-match seven-axis radar projection and UI ownership

`LeagueMatchRadarPanel` is a native, dialog-owned, lightweight tab sharing the selected `LeaguePlayerMatchParticipant` reference with the existing scoreboard, rune detail and damage bars. It reads only `LeagueEncounterMatchDetailResult.Participants` and already-derived team scores, with a 20-participant bound and stable Cherry/ordinary grouping from `LeagueCherryTeams.GroupId`. `Project` computes the pinned radar's seven raw values for each participant, their source-backed all-player maxima and complete-axis same-group averages; normalized fractions divide by the actual nonzero maximum, including fractional kill participation. `totalHeal` is a nullable detail-only field parsed by the existing bounded LCU/SGP stats path. Missing maxima, team groups or teammate evidence leave optional ratios unset; the GDI canvas does not connect through missing vertices. The parallel text breakdown includes raw values and normalized percentages for keyboard/accessibility inspection. `UpdateSelection` and standard WinForms control disposal own the short render lifecycle; no background task, extra API request or persisted data is introduced. The native source-shaped radar regression is part of `LeagueEncounterHistorySmokeTest` and passed Windows Build #40697850033 at final executable `18299e8`, alongside Glass #40697849826, UI Text #40697849957 and Mayhem #40697849820. Tencent/Win10 DPI remains a separate gate.

## Native MatchCard damage-bar rendering and evidence boundary

`LeagueEncounterMatchScoreboardDialog` shares its already-projected participant selection with two dialog-owned native `Panel.Paint` bars, embedded above the existing scrollable details without a new tab or window. The drawing code follows pinned `DamageBar.vue` colors and relative-to-match-maximum per-direction scaling, ordering larger measured segments first. The participant and both baselines are derived from the same selected-match snapshot, not a new LCU/SGP read. `DamageBarWidths` clips overfull or contradictory values to each bounded control width; missing source components contribute no painted segment, never a claimed zero. `FormatDamageTooltip` computes each known per-type share against its own direction's reported total and separately reports known relative-to-match-maximum percentages. The existing dialog-owned `_tooltips` and panel disposal handle resource lifetime. Pure geometry, textual evidence and pixel-paint regression checks are exercised by `LeagueEncounterHistorySmokeTest` and passed Windows Build #40690218061 at executable `ea9ce7a`, alongside Glass #40690218503, UI Text #40690217974 and Mayhem #40690218561; actual Tencent/Win10 DPI remains unverified.

## Separate outgoing and taken damage composition in selected MatchCard details

`LeaguePlayerDataService.ParseParticipants` reads only the already-fetched single-game summary and carries nullable physical/magic/true damage components for both dealt-to-champion and taken directions, together with nullable taken total. `LeagueEncounterMatchScoreboardDialog.FormatParticipantDamageDetails` presents each source value independently; it never fills missing components from arithmetic differences or uses a missing outgoing total as zero. On the SGP boundary, `NormalizeSgpGame` maps its pinned `magicalDamageTaken` spelling to the canonical LCU-compatible `magicDamageTaken` key, so the existing history summary and new detail projection share one interpretation without a new source path. All data remains dialog-scoped and subject to the existing Player session, region and cancellation checks. Tests cover LCU parsing, SGP alias precedence, separate directions, explicit zero and partial unknown. Windows compilation and regression smoke passed at `d2c8eee`; native Tencent/DPI acceptance remains unverified.

Executable `d2c8eee` passed Windows Build #40684668289, Glass #40684668313, UI Text #40684668099 and Mayhem #40684668335. The actual Windows job confirms Player/Dashboard performance smoke; live Tencent/DPI verification remains open.

## Selected-match participant rates from an existing detail snapshot

`LeagueEncounterMatchScoreboardDialog.FormatParticipantRates` projects the pinned five MatchCard metrics directly from the existing `LeagueEncounterMatchDetailResult` participant, team scores and duration, without loading another dataset. Teams resolve through the shared Cherry/ordinary grouping key; ambiguous groups remain unknown. `LeaguePlayerDataService.ParseParticipants` now preserves whether both CS source components were present, just as detailed participant damage and gold already preserve availability. Missing-value flags affect both rate formatting and the native scoreboard cells, so a sparse record never displays absent damage, gold or CS as measured zero. A valid zero stays zero; duration-sensitive denominators require positive seconds. `LeagueEncounterHistorySmokeTest` exercises source formulas, malformed/absent coverage and Cherry isolation. No changes to request gates, session fencing, timeline owners or app persistence. Windows compilation and source smoke passed at `9180ecc`; live Tencent/DPI acceptance remains outstanding.

Executable `9180ecc` passed Windows Build #40678323947, Glass #40678324157, UI Text #40678324163 and Mayhem #40678324041; Windows Player/Dashboard and performance smoke were confirmed in job logs. Native Tencent/DPI acceptance is still outstanding.

## Source-aligned selected-match team grouping (Draft #357)

`LeagueEncounterMatchScoreboardDialog` orders its existing in-memory `LeagueMatchTeamScore` cards and ListView participant groups together: ordinary teams by team ID, Cherry subteams by known positive placement then subteam ID, unknown placement last. Every participant remains in the original per-team order. Members without a verified group are retained in an explicit unknown section, without fallback to conventional 100/200 teams in Cherry. The rune player list is filled in exactly the same order as the ListView's backing Items so selecting a player in either tab remains synchronized. `LeagueEncounterHistorySmokeTest` exercises ordering and unknown/ordinary/Cherry membership. This is UI-only projection of the same authenticated, already-read detailed match; it adds no request, background owner or saved data. Windows CI and Tencent/DPI acceptance are independent gates.

Executable `99ed66e` passed Windows Build #40675854175, Glass #40675854203, UI Text #40675854254 and Mayhem #40675854184. The native League Player/Dashboard and performance smoke ran under Windows; this does not replace live Tencent/DPI observation.

## Source-backed KDA variation, kill efficiency and optional SGP pings in Player comparison

`LeagueHistoryChampionComparison` extends the same existing read-only, loaded/filtered Player sample to 29 rows, preserving the per-row known/eligible denominator. Source-pinned population KDA coefficient uses per-game KDA (`deaths=0` becomes denominator 1); `KillDamageEfficiency` validates a distinct, source-known participant roster and resolves Cherry subteam grouping before computing per-game team-normalized kills/damage (with source fallback 1 for verified zero team totals). The adapter projects only two compact ping fields: fourteen-field total and enemy-missing from SGP summary participant stats, never from LCU or partial sum; `CloneMatch` carries them through existing bounded page snapshots. All-non-null coverage prevents partial ping histories from masquerading as complete averages. No new network calls, source readers, persistence, timers or UI owners. Pure, parser and 29-row raster checks and executable `316bf26c` passed all four workflows (Windows #40672573253, Glass #40672573220, UI Text #40672573212, Mayhem #40672573229), including Player/performance smoke. Tencent/DPI acceptance remains pending.

## Bounded early-gank overlays within the same jungle map owner

Akari's two early kill-position arrays are sourced from the already parsed first four minutes of qualifying jungle timelines. `LeagueJungleAnalysis` now preserves up to 128 coordinates in each independent early time window, including located events without an eligible lane label; missing source positions remain absent. `LeagueJungleHistoryAggregate` applies the same distinct-game and champion filter as other plotted points, combines overflow separately and retains existing scalar coverage. One `LeagueEventMap` draws green level-3 and purple level-4 rings over the existing sample/gank dots, with no additional control, image, polling, read, cache or persistence. Raster tests compare each early layer to the bare embedded image. Executable `fab0a748` passed Windows Build #40669091889, Glass #40669091919, UI Text #40669092009 and Mayhem #40669091840, including Player/performance smoke. Tencent/DPI acceptance remains pending.

## Lazy native spatial plot of bounded jungle history

`LeagueJungleAnalysis` preserves at most fourteen map-11 minute positions and 128 lane-classified gank points per admitted game, plus an omitted-point count; **original unbounded lane counters and zone weights are unaffected**. `LeagueJungleHistoryAggregate` concatenates only deduplicated game-level compact samples, filtered by the chosen champion, with a maximum of forty successes per modal. The new position-distribution subtab is created only when opened and reuses `LeagueEventMap`'s embedded source map, coordinate normalization and WinForms drawing. Its scatter colors distinguish minute-frame samples from gank positions, not movement paths or statistical heat intensity. No extra network calls, background loop, cache, downloads, or release are involved. Deterministic geometry/raster/aggregation tests and all four Windows CI checks passed for executable `822143bd` (Build #40668114638, Glass #40668114523, UI Text #40668114566, Mayhem #40668114556), including Player/performance smoke. Live Tencent/DPI acceptance remains pending.

## Bounded multi-game Player jungle analysis

`LeagueJungleHistoryAnalysis` filters the currently selected Player history to original-source/region-valid, confirmed Rift jungler rows and deduplicates source/server/game keys. Its optional action shares the existing analysis modal's cancellation owner with statistical hydration, reads each selected LCU or originating SGP timeline via `LeaguePlayerDataService` and retains no more than forty compact `LeagueJungleAnalysis` projections. `LeagueJungleHistoryAggregate` groups all or a selected champion's samples into pooled-weight zone rates, counted ganks, known-only early signals, blue/red splits, inferred first camps by side/invasion and whole-match objectives with known-time averages. A third native tab shows exact coverage and source limitations. No new request owner, worker, cache, package or persistence. The pinned source is `analysis/player/aggregate/jungle.ts`; live Tencent/DPI acceptance and more complete time-specific layouts remain open. Executables `3e59938b`, `e1d57b7c` and hero-coverage correction `a99caafe` each passed four Windows CI checks, including Player/performance smoke.

The hero selector derives choices from all eligible source-checked games, while successful compact projections determine measured numerators. Coverage is recomputed per selected hero, and the current selection survives a summary-hydration refresh. No network work is triggered by switching the selector. Executable `a99caafe` passed all four Windows CI workflows and the Player/performance smoke; this does not establish real-client visual acceptance.

## Whole-timeline objective evidence in the jungle projection

The existing `LeagueJungleAnalysis` additionally scans captured elite-monster events, independently of the 14-minute pathing window. Known selected team 100/200 is required. Explicit valid event team wins; only absent team plus participant 1-10 permits the pinned ordinary-team fallback. Unknown objective ownership is retained separately and the first dragon's nullable attribution never changes after its first event. Team counts, selected-player solo kills and first event timestamps are modal-only values, adding no network, cache or runtime owner. Executable `44a92415` passed all four Windows workflows; live gameplay validation remains open.

## Selected timeline jungle projection

`LeagueJungleAnalysis` consumes the existing bounded `LeagueMatchTimeline` and a source-correlated participant summary. It admits only matching game IDs, Rift map 11 and a known jungle position/smite. Source-pinned frame/event projections retain weighted zone counts, gank-lane counts, sample/missing-position coverage, optional nearest camp/side and nullable early combat indicators. `LeagueMatchTimelinePanel` renders the result in a native text tab for its shared selected player; no new timeline fetch, cache, timer or owner is added. Changed sessions disable the new projection, missing fields stay unavailable, and the model never fills event positions from unrelated frame positions. Deterministic model checks are wired into the existing Player/performance smoke; Windows CI pending.

## Pure hero/aggregate comparison in Player analysis

`LeagueHistoryChampionComparison` projects 25 nullable values plus known/eligible counts over the same region/game-deduplicated modal sample. Team/game relative values require a unique participant roster and all selected denominator fields; Cherry uses validated subgroup membership. Per-minute values require duration and raw metric evidence; zero CS without parsed components is unknown. `LeagueHistoryChampionComparisonView` owns two native selectors and a list, preserves selected hero IDs when hydration refreshes the sample, and clears old values when the sample is cleared. It lives as a tab in the existing analysis modal, adding no service, request, persistent model, loop or dependency. Synthetic model and native render verification are included; CI pending.

## Mode-aware history analysis team membership

`LeagueCherryTeams.GroupId(LeaguePlayerMatchSummary, bool)` and the raw-parser `AnalysisTeamId` project the same validated Cherry subteam identity already used by the scoreboard. Player summary shares, compact metric baselines for both target and roster, teammate PUUID selection and quantified advanced filters now use that identity only when the root mode is CHERRY. Missing Cherry group fields invalidate team-relative evidence while retaining game-relative denominators; filters preserve unknown under NOT. Ordinary modes continue using raw teamId. These are pure projections with no new source reads or resource owner. Windows CI is pending for the correction.

Executable `71842b0dbe758d2f61a8c637c1cba472e3721fec` passed Windows Build #40657974668, Glass #40657974544, UI Text #40657974542 and Mayhem Source #40657974636; the actual live Mayhem probe step also succeeded. Windows logs confirm Player and performance smoke execution. No Tencent/DPI acceptance is implied.

## Bounded analysis-only history hydration

`LeaguePlayerHistoryHydration.cs` extends the existing Player service, sharing its request gate, source parsers and owner verifier. A modal freezes at most 1,000 current filtered summaries; a user action tries at most 20 unique source/server/game keys, each with a four-second attempt inside a 24-second batch. The original data source is strict: local game GET with no regional fallback, or selected-region SGP SUMMARY with no local probe. Target PUUID, game ID, source/region and retained known analysis fields must correlate before replacement. Account changes clear the whole batch; total deadline expiration or user cancellation cannot apply unverified partial results. Completed per-attempt data remain eligible only after a final owner check. The native analysis dialog owns cancellation and attempted-key state, recomputes its report/hero selector on verified completion, and awaits cleanup after closing. There is no cache write, history scan, persistent setting, new client, timer loop or worker. Deterministic fixtures run through the existing Player/performance smoke entry point; Windows CI passed at `71842b0d`.

# FACM Architecture

## Cherry placement evidence in on-demand hero reports (Draft #357 verified source)

`LeagueHistoryChampionBreakdown` keeps two placement coverages: positive Cherry placement for first-place and average, and an identity-complete, subteam-consistent participant roster for top-half classification. A reported half-field uses source `floor(subteamCount/2)`, so missing roster or placement is not treated as an actual poor finish. The projection remains pure and hero-scoped, with no new source request, persistence or observer. The source references are pinned `aggregate/win-loss.ts` and `match-history/cherry.ts`. Executable `9c5a215a` passed all four Windows workflows; Tencent game validation remains pending.

## Verified per-hero loaded Player analysis grouping

The first hero summary/mode/position continuation passed four Windows workflows at `9af4ced2`. Each hero owns optional group-specific summary statistics with independent denominators; source-incomplete matches remain unscored. No runtime owner, data request, cache or persisted setting changed.


## Akari 17-point scoring from existing loaded Player data

`LeagueHistoryAkariScore` in `LeaguePlayerHistoryAnalysis.cs` is an on-demand, pure aggregate over already-loaded, filtered, source-confirmed matches. It reuses bounded participant roster members and separates normal teamId from Cherry subteam ownership. The nine component formulas and outstanding/extraordinary minimum sample thresholds follow pinned League Akari 1.5.1 `src/shared/data-adapter/analysis/player/{constants.ts,scoring.ts,aggregate/akari.ts,single/summary.ts}`. Scoring requires nonnegative, finite damage/received damage/gold/vision/healing values across the actual team, known duration and verified win/loss result. Partial records are excluded from the scored subset instead of fabricating zero values; the UI reports scored N out of eligible M. Per-champion breakdowns use the identical scored-subset projection grouped by verified champion ID, independent scoreable-game denominators, and the original Akari performance thresholds. The native analysis dialog offers an accessible, on-demand hero selector and nine component details without new LCU/SGP reads or resident work. A sparse hero remains visible with an unavailable-score state. `LeaguePlayerSmokeTest.ValidateAkariScoring` covers the full-17 fixture, missing values, Cherry subteams, split champion groups, threshold isolation and sparse score coverage. Initial aggregate checkpoint passed Windows Build #40626482584 and Glass #40626482578; per-hero continuation `84feff3` passed Windows Build #40649452095 and Glass #40649452039.


## Postgame Player ranked refresh lifecycle (Draft #357)

`LeagueDashboardModule.ForwardGameflowState` forwards existing monitor snapshots into `LeaguePlayerPostgameRefreshBridge`; its detector emits a single postgame edge per observed match and resets at disconnect/disposal. The bridge owns neither a second monitor nor network requests. An open `LeaguePlayerProfileDialog` subscribes on Shown/unsubscribes on Dispose, dispatches onto its WinForms owner thread, checks frozen self/target/session/source, and refreshes its existing ranked/profile read. Requests already in flight coalesce through one pending flag. After an unchanged, present ranked snapshot, one cancelable three-second retry may run; closing the dialog or changing account cancels/skips it. Deterministic detector and retry predicate tests run in the existing Player profile smoke suite. The authoritative `LeagueGameflowMonitor` now constructs `LeagueDashboardPhaseService` with optional queue capture enabled. The existing /lol-gameflow/v1/session route is read at most once in ChampSelect and, if unknown, once upon entering the game. Only a source-confirmed queue ID 420/440 or matching ranked queue type permits postgame notification. Unknown, malformed, nonranked or conflicting evidence cannot trigger ranked updates. Queue state is copied into the existing isolated Gameflow snapshots and reset at disconnect/lobby/queue transition. The phase service defaults to `captureRankedQueue=false` for other owners, preserving `LeagueLiveDataService`'s one-phase-plus-one-session request contract and performance smoke. No new timer or background process.


## Player role and dated-window performance projection

`LeaguePlayerHistoryAnalysis` now also averages optional kill participation and team damage-taken share from already-resolved match summaries; missing source ratios are excluded rather than assumed zero. Its valid-match subset yields position groups only for explicitly recognized LCU/normalized SGP top, jungle, middle, bottom or utility positions, and it compares the newest five to the previous five dated, confirmed outcomes only if both samples exist. Neither source window is fetched implicitly. The existing dialog renders these through the unified UI text registry; role aliases and synthetic positive/negative/unknown scenarios are covered by the Player smoke suite. Source-pinned Akari `SummaryPane.vue` confirms participation and damage-taken aggregates; this native extension does not assert full Akari analysis parity.


## Loaded Player history analytics and result classification

`LeaguePlayerHistoryAnalysis` is a pure, bounded projection over the caller's already-loaded match list. The native self and remote Player history surfaces reuse the current simple/advanced filtered snapshot without another LCU/SGP operation or resident observer. Source-confirmed `WinResult` distinguishes win, loss, remake and abort; incomplete statistics can still preserve explicit abort/remake labels, but ordinary win/loss needs complete participant evidence. Aggregate denominators exclude unverified and non-matched results. Region/game-ID deduplication, optional metric averages, and conservative dated streak handling avoid fabricated data. Both surfaces use the existing `UiTextCatalog` contract for new strings. `LeaguePlayerDataService.BuildChampionStats` and `LeagueSimpleMatchHistoryFilter` use compatible source-confirmed result restrictions. Native modal is created and disposed on demand, with no added HTTP client, timer or package.

## Player challenge and mastery transport

`ILeagueSgpPlayerChallengesApi` adds one typed read to the existing regional client: POST `/challenges-client/v2/all-player-data/?puuid=...` with `[]` and the League-session credential, using exact configured common hosts and existing region/session/response bounds. The Player gate validates owner before/after, exact returned PUUID and bounded unique challenge IDs before exposing the lazy collection/challenge panel. No local rank/mastery cross-region fallback is implied.

`ILeagueMasteryReadApi` adds the pinned top-eight POST to the existing LCU read-client pool. Its fixed route/body, safe target and expected-session checks restrict it to mastery cache refresh, with no general write capability. The full-list GET and source top envelope remain distinct; score is never synthesized from an incomplete list. Native checkbox navigation selects the source contract, with one dialog-owned request at a time and shared champion-name metadata.

## Selected Player profile details

`LeaguePlayerDataService` now has a profile-details partial that shares its existing request semaphore and authenticated client. A user-triggered overview reads the selected target profile, same-region ranked stats and cosmetic profile between current-account/session fences. Optional endpoint attempts have independent four-second deadlines inside an overall bounded request. Full mastery is a separate lazy GET, validates returned PUUIDs and unique positive champion IDs, and returns a sorted bounded snapshot. No snapshot is stored in the signed-in quick caches. `LeaguePlayerProfileDialog` freezes target, region and originating session, clears stale results, cancels on close and reuses native tabs/lists/search. Existing self and remote-history controls open the same dialog; no worker, timer, HTTP client or package is added.

## Selected-match rune detail projection (Draft #357)

Verified at executable `0c8fdc786df0c05baa77e294ab22006e89b5d789` by Windows Build, Glass, UI Text and Mayhem Source CI. Live Tencent/Win10 acceptance remains pending.

`LeaguePlayerDataService.ParseParticipants` creates detail-only `LeaguePlayerMatchParticipant` snapshots carrying six nullable signed `perkNVar1..3` triplets and three optional SGP stat-shard IDs. The existing SGP `NormalizeSgpGame` maps source nested `perks.styles[].selections[]` and `statPerks` to the same flat LCU-compatible keys before parsing; absent values remain nullable, never zero-filled. `LeagueBuildAdvisorDataService.ParseLocalCatalog` maps bounded `perks.json` `endOfGameStatDescs` alongside the existing names/icons; clones deep-copy each description array. `LeagueEncounterMatchScoreboardDialog` uses one synchronized participant selection across scoreboard and on-demand Rune Details tab, substitutes verified values in source templates, strips markup for native plain-text rendering, and reuses the existing selection-cancelled icon strip. No new request owner, polling loop, persisted data, runtime dependency or production service.

## On-demand regional SGP transport (Akari 1.5.1 Draft #357)

`LeagueClientModule` owns one disposable, idle-until-called `LeagueSgpMatchHistoryApiClient`. Its exact pinned built-in catalog includes ten Tencent and sixteen international entries, explicit common/history hosts and region-path overrides. Current client region determines eligible targets: Tencent can explicitly address another catalogued Tencent server; international clients remain in their own configured server. Standard TLS, no redirects/cookies, an eight-second deadline covering headers **and body**, 16 MiB response bounds and session-plus-region checks protect each read. History/SUMMARY/DETAILS use transient Entitlements access tokens; the bounded summoner-ledge JSON POST uses the separate League-session token. Neither credential is persisted or logged. DETAILS is the timeline transport contract, not a participant-summary substitute; the timeline presentation is still unfinished.

`LeaguePlayerDataService` retains its one request semaphore and account fences. A shared SGP normalizer preserves flat participant statistics, nested challenges, verified identities, fixed primary slots 0–3 / secondary slots 4–5 and team objectives before passing data to existing match/filter/scoreboard parsers. Missing selections stay unknown; duplicate participant IDs/PUUIDs are rejected. Explicit game-detail reads can fall back to the regional SUMMARY endpoint with signed-in-owner checks and exact game-ID verification. The shared Player history browser now selects eligible regions and Automatic/LCU/SGP sources for profiles, regular pages and bounded collections. Regional profiles are correlated by exact requested PUUID; cross-region source selection bypasses local target lookups. Per-match source/server provenance survives detached clones and guards current-region replay writes. Sparse-page hydration and timeline presentation remain open. No resident polling, process or second filter engine is introduced.

## Player quick-cache session provenance and timeout recovery

Quick profile and page cache entries retain their original `LeagueClientSession` reference in memory; page clones carry an internal nonserialized origin reference. Cache access and asynchronous enrichment compare session identity **and** region/platform before reusing or storing data. A same-PUUID region switch cannot reuse a previous server's quick page, and a collection holds one originating session for all its windows. Services without a session provider retain the existing fixture/legacy caller contracts.

Own-account history now separates its three/four-second local attempt from an eight-second regional fallback deadline. A local timeout may trigger fallback with a fresh linked token; explicit caller cancellation propagates and never starts another attempt. Exact target and signed-in-owner fences still apply to regional results, along with safe PUUID/offset bounds. This adds no timer owner beyond the existing request-scoped deadlines and no extra steady-state LCU read.

## Selected-match timeline ownership (Draft #357)

A successful `LeagueEncounterMatchDetailResult` supplies a lazy timeline delegate holding frozen owner/game/source/server metadata and the originating client session. Both encountered-game and ordinary Player scoreboards reuse it. `LeaguePlayerDataService.LoadMatchTimelineAsync` serializes one LCU timeline or regional SGP DETAILS read between before/after current-PUUID checks; a twelve-second deadline and originating session check fence the result. The parser accepts at most 600 frames, 20 participants/frame and 10,000 events within the existing 16 MiB response limit, preserves source frame statistics and event fields, validates game/participant IDs and chronology, and stably orders equal-timestamp events. Invalid payloads return unavailable rather than fabricated zeroes.

`LeagueMatchTimelinePanel` owns only its scoreboard-linked cancellation and one transient parsed timeline. Opening its tab triggers the first read; successful data is reused until the scoreboard closes, and failures expose explicit retry. Participant/event filters, per-frame growth and item events use virtual ListViews. No timeline enters the fast history cache, filesystem or background Gameflow loop. `LeagueMatchTimelineChartPanel` derives five metric series from that same parsed timeline and lets users select individual participants or team averages. Its GDI renderer draws timestamp-scaled curves and hover values without timers, third-party packages or browser controls. Missing fields create gaps; averages use only present verified metric values. `LeagueTimelineFrameStats` exposes the pinned 23 champion-stat rows with a frame slider, keeping signed decimals and missing values distinct. `LeagueTimelineBuilds` projects per-player 30-second purchase groups, evolution-aware skill levels and both source anvil IDs into the same virtual list. No inventory simulator is required by the pinned Builds tab. `LeagueEventMap` renders selected event positions directly from the existing timeline dictionary. Its three source images and MIT notice are embedded once in the executable; each on-demand control owns one disposable bitmap. Map 11/12/21 domains, inverted Y and clipping follow pinned `game-map.ts`. Missing/invalid coordinates never become zeroes. Selection and filter changes clear old markers synchronously; no network or asynchronous worker is used. `LeagueDeathDamage` projects selected CHAMPION_KILL arrays into independent received/dealt directions with source entity and A/P/Q/W/E/R/other buckets. Missing components propagate unknown totals instead of zero; valid empty arrays remain zero. A bounded native dialog shows those values and explicit victim-to-peer direction, requesting only optional catalogued champion icons through the existing asset loader. The captured session predicate is checked before/after those requests; dialog cancellation and disposal own all bitmaps. No timeline refetch or account-cache write occurs. Cherry subteams remain required work.

For Cherry matches, `LeaguePlayerDataService` preserves LCU `stats.playerSubteamId` / `stats.subteamPlacement` (and their SGP normalized equivalents) independently from `teamId`. `LeagueCherryTeams` is the pure grouping/placement contract used by both the native scoreboard and `LeagueMatchTimelineChartPanel`: verified positive subteam IDs identify teams, and only unanimous positive placement evidence yields a displayed rank. Unknown or conflicting fields remain unknown; no fallback to red/blue ownership or default first place is allowed. Cherry team cards omit unrelated Summoner's Rift team-objective and ban metadata while ordinary team scorecards are unchanged. Snapshot clones retain the new provenance without introducing any request or persistent record.

## Shared Player scoreboard and sparse completion (Draft #357)

The Player module injects its existing `LeaguePlayerDataService` into `LeagueEncounterMatchDetailService`, then supplies that reader and the existing guarded `MayhemImageCache` loader to current/remote Player forms. The same native scoreboard now opens from their explicit selected-row action or double-click. The reader freezes game ID, target, source and server, checks current session and self identity before/after data and metadata loads, and disposes UI requests with the invoking form. Cross-region detail does not manufacture encounter records or submit regional game IDs to current-region replay.

An explicit page/collection read completes only sparse participant/core-stat summaries, serially under the already-held Player gate and a four-second optional budget. Completion replaces a row only after exact game-ID, target and core-stat validation; failure preserves the original unknown row. Caller account fences run after completion before publishing results. Each match retains actual source/server and preferred source through detached copies, so choosing LCU never silently enables SGP completion. The lightweight own-page background enrichment continues to honor its existing activity budget. No new timer, process, full-game persistence or detail fanout on idle startup is introduced.

## Replay selection provenance across Player histories (Akari 1.5.1 Draft #357)

`LeaguePlayerModule` constructs one lightweight `LeagueEncounterReplayService` wrapper over the existing `LeagueClientModule` read API, typed writer and on-demand current-session getter. `LeaguePlayerForm` and `LeagueRemotePlayerHistoryForm` keep only their last **fresh, successful** authenticated history page's `LeagueClientSession` for explicit selected-row replay; restored cached pages do not acquire a replay permission until refreshed. Missing replay metadata on a compact page triggers one six-second deadline-bound `LeaguePlayerDataService.LoadMatchDetailAsync` for the selected game only, using the same LCU transport and verified target PUUID. Both forward self PUUID, selected target PUUID and a match summary to `ExecuteForHistoryAsync`, which snapshots replay fields and rejects a changed original session/region before delegating to the existing owner-checked create/metadata/read/action chain. The remote list associates its transient match instance with `ListViewItem.Tag`; the own-account virtual list uses the selected visible `_rows` index. Both buttons are click-only, disable while busy and discard stale async UI results. No additional history reader, match-data persistence or LCU transport was added.

## Encountered-match replay owner (Akari 1.5.1 Draft #357)

`LeagueEncounterReplayService` has one on-demand execution path from a match scoreboard button, separate from the existing authenticated match-detail read. It checks the current LCU session, region/platform, current signed-in PUUID, selected match ID and on-demand replay configuration; the typed `ILeagueReplayWriteApi` implemented by `LeagueReplayWriteApiClient` permits exactly two POST forms: metadata create and one replay download/watch action. Re-checking account/session after metadata read prevents old saved-player records from acting on a newly logged-in player. Only positive game IDs enter fixed path templates; JSON bodies contain source-defined replay fields, not caller-controlled routes. `LeagueClientModule` owns and disposes the pooled authenticated writer; the dialog owns click cancellation and localized replay states. `gameCreation` is carried through the regular match-summary clone for replay end-time calculation. There is no new Gameflow observer, timer, persistence or background replay download manager.

## Encountered-match role-bound equipment (Draft #357)

`LeaguePlayerDataService.ParseParticipants` projects nullable `roleBoundItem` only from verified participant stats in the existing match-detail response. `LeagueEncounterMatchScoreboardDialog` presents that value separately from seven ordered equipment slots, uses the already-populated Build Advisor item catalog for optional name and icon, and reuses selection-scoped cancellation, bitmap ownership and request limits. A bound item already present in the normal slot list is not requested twice. Missing metadata remains a raw ID rather than starting another catalog fetch.

## Bounded participant-scope match evidence (Akari 1.5.1 Draft #357)

`LeaguePlayerDataService.ParseMatch` continues to validate the current owner/profile first, then projects a bounded `ParticipantRoster` only if the signed-in participant can be correlated with the LCU game. The roster requires 1–20 unique positive participant IDs; each independently owned `LeaguePlayerMatchSummary` holds only its own participant-scoped source fields, optional validated PUUID, team ID and existing game metadata. Per-member numeric team/game baselines are built together from one already-loaded roster to avoid quadratic lookups; no new detail GET, watcher, persistence, or network owner. `CloneMatch` deep-copies nested snapshots and their slot/metric arrays. `LeagueAdvancedMatchHistoryFilter` carries a selected participant plus an optional restricted participant set through AND/OR/NOT and six source-like scope wrappers (`player`, `anyone`, `everyone`, `all`, `allies`, `enemies`). Missing roster/identity/team data is a separate Unknown state, preserved under negation. `LeagueAdvancedMatchHistoryForm` adds one compact scope menu to its existing condition toolbar and edits a scope's target PUUID through the existing value field. Full SGP and live Windows client verification remain independent gates.

## Per-match relative metric baselines for advanced Player filters (Akari 1.5.1 Draft #357)

`LeaguePlayerDataService.BuildMetricBaselines` takes the already-returned LCU game participants and the verified current player's participant dictionary. For 24 source numeric metrics it retains `[team sum, team max, game sum, game max]` only when the own source metric is known; `NaN` marks missing team scope, never a derived zero. Unknown peer metrics are omitted from baselines as in the pinned Akari comparator; a legitimate all-zero denominator produces 0% during comparison. `LeaguePlayerMatchSummary.MetricBaselines` is private-to-match evidence and `ClonePage` deep-copies its dictionary/arrays to preserve account-cache isolation. `LeagueAdvancedMatchHistoryFilter.TryMeasuredRange` validates `min,max` and four optional source-mode prefixes. `MeasuredRange` resolves the correct existing numeric condition key, combines the own value with a validated corresponding baseline and preserves tri-state unknown on missing/invalid evidence. The existing native editor hints advertise those modes for numeric conditions, not KDA or percent-derived selectors. Complexity is bounded to one pass over at most 32 already-returned participants per metric; no extra LCU calls or persistent index.

## Nullable numeric evidence in advanced Player filters (Akari 1.5.1 Draft #357)

The existing single LCU history response now supplies 18 more nullable self-participant statistics to `LeaguePlayerMatchSummary`. `Metric` rejects absent, negative and nonfinite values; `ClonePage` copies every scalar with the current account-scoped cache. `LeagueAdvancedMatchHistoryFilter` compiles 27 new position, absolute statistic, KDA and percent conditions using invariant `min,max` parsing and inclusive bounds. The on-demand `LeagueAdvancedMatchHistoryForm` lists these kinds with localized decimal/percentage/position hints. Ratios are converted to displayed percent numbers before comparison, without clipping damage/gold efficiency or inferred incomplete team shares. Tri-state unknown survives NOT. There is no extra LCU game lookup, new watcher, cloud schema or stored expression state. Relative team/game comparators, player/team-scope quantifiers and SGP-origin fields remain separate architectural work.

## Source-shaped participant slot evidence in Player history (Akari 1.5.1 Draft #357)

The existing `LeaguePlayerDataService.ParseMatch` reads the already-correlated **self participant** from the loaded LCU history response and projects items, role-bound item, summoner spells, six rune selections, primary/secondary rune styles and augments to `LeaguePlayerMatchSummary`. Bounded `int[]` slot vectors use `-1` for an absent/invalid upstream field and `0` for an explicitly empty slot. `ClonePage` copies them independently of the account-scoped cache. `LeagueAdvancedMatchHistoryFilter` adds source-aligned participant membership predicates with an optional indexed `ID@slot` syntax, plus tri-state evidence for incomplete arrays and nullable role-bound item. The on-demand native tree editor reuses its existing validation, localization, and apply/reset ownership. No detail hydration, network requests, new background workers, or persistent data.

## Native advanced Player match filter (Akari 1.5.1 Draft #357)

`LeagueAdvancedMatchHistoryFilter` validates and defensively copies a bounded (40 nodes, depth 7) expression graph, then evaluates AND/OR/NOT and source-backed game/result/roster/stat predicates only on the `LeaguePlayerMatchSummary` page already loaded for the current account. Missing evidence remains unknown through negation. `LeagueAdvancedMatchHistoryForm` owns a disposable WinForms `TreeView` editor; applying a complete tree passes a detached copy into `LeaguePlayerForm`, which intersects it with the existing simple filters and updates the existing virtual list/stats without fetching more data. Account reset clears that local filter. No source fetch, settings/cloud schema, worker, timer, second LCU client or extra per-row network request. Full Akari 1.5.1 quantified participant and team predicates, item/perk/spell/augment filters, complete stats and provider/collection-mode coverage are separate pending tasks.

## Bounded remote-history pagination (Akari 1.5.1 Draft #357)

The on-demand `LeagueRemotePlayerHistoryForm` now owns only its current zero-based `startIndex` and selected `count` (10/20/30/40/50/100/200), the current-page `HasMore` signal, disabled-during-request navigation buttons and one close-cancelled in-flight action. It implements prev/next, numeric direct-page and retry controls in the same small native window, replacing rows only on a verified success. Failed page-size drafts are reverted; a changed authenticated account clears the view. `LeaguePlayerDataService.LoadRemotePlayerHistoryAsync` uses an optional validated `startIndex,count` to issue the exact source LCU inclusive range; it rejects overflow and count greater than 200 **before** sending any query, clips an oversized payload to requested rows, rechecks own PUUID before/after, and never touches the current-account caches. No second HTTP owner, page accumulation, polling, cloud data or mutable shared provider state is introduced. Akari's collection mode, SGP and cross-region advanced navigation remain separate implementation work.

## Native remote player profile and first history page (Akari 1.5.1 Draft #357)

After explicit Riot-ID resolution, `LeaguePlayerForm` offers a separate on-demand `LeagueRemotePlayerHistoryForm`; the latter owns only a linked per-window cancellation token, an ordinary read-only `ListView`, profile label and status. It requests `LeaguePlayerDataService.LoadRemotePlayerHistoryAsync` exactly once when shown. The service reuses `ILeagueClientApi` and its existing `_requestGate` to read authenticated self, target `/lol-summoner/v2/summoners/puuid/{puuid}`, target `/lol-match-history/v1/products/lol/{puuid}/matches?begIndex=0&endIndex=9` and self again. It requires the expected self PUUID on both sides and exact target PUUID/profile agreement before displaying the bounded page. Source-shaped optional participant stats show only when the match response contains evidence. The remote response never enters `_cachedProfile` or `_cachedPage`, so opening/closing a remote view cannot redirect the regular signed-in Player tab. There is no remote prefetch timer, extra HTTP owner, cloud/persistence schema, autoplay or implicit change to player-filter checkmarks. This first ten-match LCU page is not a full SGP cross-region remote player explorer; source-only tests cannot establish Tencent endpoint or DPI compatibility.

## Explicit Riot Client alias lookup (Akari 1.5.1 Draft #357)

`LeagueRiotAliasLookupApiClient` maintains a separate loopback-only authenticated Riot Client HTTPS pool (6-second request timeout, proxy disabled), not the LCU Basic credentials. `LeagueRiotClientSessionDiscovery` examines `LeagueClientUx` only on explicit user lookup and requires that the **same process** expose LCU port/token matching the current `LeagueClientSessionProvider` session before accepting its `riotclient-*` credentials. `LeaguePlayerDataService` applies a 10-second action deadline and existing serialized request gate; it requires one unambiguous alias PUUID, exact LCU `/lol-summoner/v2/summoners/puuid/{puuid}` agreement and the same authenticated self PUUID before/after. The Player form adds successful identities to selectable in-memory match-filter options, never silently selecting them, and clears them on account switch. Neither token nor user query is written to logs or settings. No permanent watcher is added. Remote SGP profile/history browsing and real Windows/Tencent acceptance remain unfinished.

## Searchable Player history filter option catalogs (Akari 1.5.1 Draft #357)

`LeaguePlayerDataService.TryGetCachedChampionNames()` returns a defensive snapshot of the existing globally cached, optional LCU champion-summary metadata (no new fetch owner). Explicitly opening the hero chooser invokes `LoadChampionOptionsAsync`, which reuses the same TTL, `_requestGate`, cancellation and maintenance budget as `EnrichChampionNamesAsync`; at most one existing metadata GET refreshes a cold cache, even with no match rows. The Player form's two on-demand native `ToolStripDropDown` menus have small editable text searches that narrow displayed options by localized hero name or ID, and verified match participant name or exact PUUID substring. Available champion options include all cache-known heroes, even when not present in the currently loaded history; unknown names remain numeric IDs. Selection state (`HashSet<int>` and ordinal PUUIDs) is deliberately independent of transient option search. A selected player's label stays in form memory through a same-account reload and resets on account change. Typing and list rebuilding are synchronous UI work over at most the LCU champion catalog and bounded 20-match rosters, without requests, timers or persistence. A separate explicit Riot ID button can add verified player options from the on-demand Riot Client transport; cross-region SGP is still unimplemented.

## Native Player-page simple history filter (Akari 1.5.1 Draft #357)

`LeaguePlayerDataService.ParseMatch` projects bounded observed `participants[].championId` and participant-ID-joined `participantIdentities[].player.puuid` from already-requested match-history responses. `LeaguePlayerMatchSummary.MatchChampionIds`, `MatchPlayers` and `ClonePage` retain defensive in-memory copies across the existing account-scoped Player cache; malformed, duplicate or ambiguous identities do not prove player membership. `LeagueSimpleMatchHistoryFilter` is a pure predicate over loaded matches: it checks verified own win/loss, inclusive source-time windows (3/12/24 hours; 3/7/30 days, with `createdUtc <= nowUtc`), and whether **every** selected hero and PUUID occurs among any participants of the **same** game. Unknown evidence cannot satisfy a positive filter. The native `LeaguePlayerForm` exposes two compact checkable multi-select dropdowns alongside win/loss and time controls in the existing horizontal scrolling row; selections filter its virtualized loaded match list and champion stats, while the unfiltered page and explicit load-more remain owned by `LeaguePlayerDataService`. Same-account refresh preserves selections, account switch invalidates them. The predicate adds no requests, timers or saved preferences; explicit Riot-ID lookup can supply extra candidate PUUIDs but not remote history. SGP-only position selection, advanced expression trees, full remote-player history, SGP, collection-mode scans and replay are still parity work.

## Encountered-match team bans and first objectives (Akari 1.5.1 Draft #357)

The same `LeaguePlayerDataService.ParseTeamScores` metadata join projects positive, bounded `bans[]` champion IDs and optional pick turns, plus nullable `firstBaron`, `firstDargon`/`firstDragon`, `firstTower` and `firstInhibitor` flags. Absent or duplicate team metadata does not produce invented bans or first-objective claims. The existing `LoadChampionNamesAsync` snapshot is passed through the account/session-checked `LeagueEncounterMatchDetailService`, so the team-ban labels reuse participant champion names without a second lookup. `LeagueEncounterMatchScoreboardDialog` keeps its small two-column team cards and displays detailed bans/first-objective ownership in the already-scrollable selected-detail area only when a team is explicitly clicked; player selection restores the original build details. Team-card and selection-icon tooltips use separate disposed owners, preventing icon-selection cleanup from erasing team summaries. No new network owner, background state, persistent schema or update path is created. Windows layout and actual Tencent match response acceptance are pending.

## On-demand encountered-match team objectives (Akari 1.5.1 Draft #357)

The existing `LeaguePlayerDataService.LoadMatchBreakdownAsync` combines source-equivalent objective fields (`baronKills`, `dragonKills`, `towerKills`, `riftHeraldKills`, `inhibitorKills`, `hordeKills`) with team-ID-grouped, already-validated participants from **one** LCU game-detail response. A duplicate metadata team ID disqualifies that ID's objectives; absent/invalid fields remain nullable, not defaulted to zero. Team K/D/A uses long totals; team damage/gold are present only with valid nonnegative numeric values for every returned member; inconsistent participant outcomes yield unknown instead of a fabricated winner. `LeagueEncounterMatchDetailService` returns this projection only behind the existing recorded-account/region/session fence. `LeagueEncounterMatchScoreboardDialog` adds native two-column team cards with scrolling and full-text tooltips ahead of the existing participant list. No new transport, maintenance catalog read, polling, persistence, Gameflow subscriber or lifetime owner is involved. Source-only fixture coverage is not a substitute for Tencent provider, DPI and completeness acceptance.

## On-demand encountered-match build catalog and icons (Akari 1.5.1 Draft #357)

`LeaguePlayerDataService.LoadMatchBreakdownAsync` projects fixed item/spell/perk IDs from the already-authenticated LCU game detail. It reuses `LeagueBuildAdvisorDataService.ParseLocalCatalog` for the optional per-module 30-minute client game-data name/icon catalog, requiring only the existing performance budget's maintenance permission; a game-sensitive state does not start catalog requests. `LeagueEncounterMatchDetailService` returns that optional catalog only after its own-account/region/session fence. The selected scoreboard row renders names when available and stays ID-correct otherwise. Its icon loader flows through the existing `LeagueEfficiencyModule` authenticated client and `MayhemImageCache`, allowing only bounded `lcu:/lol-game-data/assets/` references without parent traversal. Only the selected participant's slots create image tasks; selection and close cancel stale work and dispose per-form bitmaps. No new permanent network observer, process, or cloud/local persistence owner is introduced. Live Tencent catalog shape, bitmap loading and Win10/DPI presentation are still unverified.

## Encountered-game memory (Akari 1.5.1 Draft #357, partial)

One explicit **查看本场战绩** click in the existing `LeagueEncounterHistoryBrowserDialog` may call `LeagueEncounterMatchDetailService`. It creates no additional LCU transport, background task or watcher; `LeaguePlayerDataService` uses the already-owned authenticated `ILeagueClientApi` for bounded current-summoner reads before and after one game-detail read. The read is allowed only when the active client session still matches the recorded region/platform and the authenticated summoner PUUID equals the selected history record's self PUUID on both sides of the request; a changed session, account or unverified target participant discards the result. The dialog cancels on close and ignores results for no-longer-selected rows. The same single verified game response feeds `LeaguePlayerDataService.LoadMatchBreakdownAsync`, which reuses the target summary parser and projects up to 20 distinct-ID participants. An on-demand `LeagueEncounterMatchScoreboardDialog` displays the returned team/player/champion/KDA/CS/damage/gold/vision rows, then reveals selected player items, spells, perks/styles and augments. Unknown identities remain visibly unknown. The optional hero-name lookup reuses the existing thirty-minute metadata cache and game-phase performance budget; it never adds LCU maintenance requests during ChampSelect/InGame. This is a native source candidate, not SGP cross-region hydration or Akari's complete match-card UI.

`LeagueEncounterHistoryRecorder` is an event consumer of the **one existing** `LeagueDashboardModule` Gameflow monitor. Its `InProgress` episode makes at most three deadline-bound authenticated `/lol-gameflow/v1/session` + own-profile reads, reusing existing League Live and Player projections. A successful snapshot must contain a positive game ID, known signed-in PUUID and unique two-to-ten-player roster including self; otherwise it is not recorded. An end-of-game phase observation triggers one bounded local persistence action, with an authenticated account/session recheck immediately before disk mutation. No new polling service or background idle loop exists. `LeagueEncounterHistoryStore` isolates all records in bounded local JSON, keyed by self PUUID, target PUUID, region, platform and game ID (with empty region/platform only when session discovery did not supply them); it de-duplicates reobserved phases and supports exact-queue, time-ordered paged per-player browse/delete. Authenticated Gameflow queue type is captured when present, with a bounded compatibility fallback. `ReadAll` provides defensive copies only for the on-demand local saved-player index; it is not part of cloud-synchronized settings or the tagged-player Akari JSON exchange. Source-only tests cover current-game JSON projection, pagination and persistence; lifecycle/LCU timing and Tencent variations remain final integration work.

## Local player tags and ChampSelect reminders (Akari 1.5.1 Draft #357, partial)

`LeaguePlayerTagStore` is an isolated, synchronous, bounded JSON persistence owner under the native runtime data directory, rather than an extension of cloud-synchronized application settings. Its composite `(self PUUID, target PUUID, region, platform)` key prevents notes from one signed-in player or platform being presented for another. Reads are on demand; current-roster writes are native user actions from the Dynamic Match Messages context menu, guarded by `LeagueDynamicMessageService.IsCurrentAsync` (phase, session, signed-in account and roster). The `LeagueDynamicMessagePanel` displays tags alongside names without including them in generated dynamic-statistics text. The panel's **标记管理** menu opens `LeaguePlayerTagBrowserDialog` on demand, with an all-local-account tag-only view and an alternative saved-player overview that also includes encountered-only identities. `LeagueSavedPlayerOverview.Build` joins defensive snapshots from the two existing local files by the same composite identity, showing last-met time and encounter count with no extra persistent schema, worker or network access. Existing tags use revision-checked compare-and-set edit/delete; encountered-only entries can acquire a tag with a create-if-absent guard after their exact local history scope is confirmed. The overview also opens the existing paged history browser for any encountered player, with offline read/delete bound to the selected `(self, region, platform, target)` rather than a currently active roster. Current-match history actions retain their separate live-session guard. The manual import/export action reads/writes Akari 1.5.1-compatible `league-akari-tagged-players` JSON with explicit schema/version checking, scoped composite-key merge and no external/cloud transport. A 1 MiB file cap, 3,000-record cap, 120-character tag cap, fail-closed invalid-input checks and atomic replace with backup bound persistent data. Source-complete player profile/detail and historical match-summary presentation remain future parity work.

The `LeagueTaggedPlayerReminderController` is a **conditional consumer** of the same Gameflow feed, not a second poller. During connected `ChampSelect` it resolves account-local tags, current LCU roster and the uniquely identified champion-select chat room; an empty local tag store avoids all LCU traffic. One typed `ILeagueTaggedPlayerNoticeWriteApi` sends only a validated `celebration` payload via the existing authenticated writer pool, with a fresh room/roster and matching session check. It claims `(room ID, tagged player PUUID)` before a send and does not retry an uncertain chat response. Disconnection, phase exit, changed account or on-disk tag edits cancel active reads/writes. The module owns disposal. Real Tencent name visibility, platform discovery and delivery remain acceptance tasks; tag reminders are no longer an unimplemented code path.

## Jungle timeline projection (Akari 1.5.1 Draft #357)

`LeagueJungleTimelineAnalysis` is a pure calculation layer that accepts bounded match-history LCU or SGP timeline JSON, verified participant/team identifiers, Rift map ID and jungle role/Smite predicate. It follows the pinned Akari formulas for 14-minute zones, kill/gank weight, first camp, level-3/4 gank, dragons and epic monsters, with distinct-game aggregates. `LeaguePlayerDataService` carries map/participant/team/Smite metadata through its in-memory history and resolves one unresolved match through the existing authenticated detail route. `LeagueDynamicMessageService.LoadJungleAsync` performs explicit player-selected timeline reads within the existing phase/session-scoped request gate, bounded cancellation/deadlines and pre/post roster checks. Successfully parsed samples also populate a RAM-only 20-player cache, scoped to the authenticated client session, signed-in player and each player's exact history game/champion fingerprint; entries expire after ten minutes. New snapshots can therefore reuse matching history across ChampSelect/InProgress without weakening per-send roster validation. The native Dynamic Match Messages panel hosts a third player checklist for user-driven jungle analysis; `LeagueJungleMessageFormatter` projects per-champion/overall source metrics into bounded chat lines and the existing `LeagueEfficiencyModule` sender reuses the same guarded chat flow. Jungle toggles/name-display preference and nine independent rating/jungle/premade target shortcuts persist through the existing `LeagueDynamicMessageOptions` schema, while selection and timeline samples stay in session RAM. `LeagueEfficiencyModule` registers shortcuts through its existing native hotkey owner and serializes shortcut-triggered loads. If at least one jungle target shortcut is active, the existing Gameflow observer schedules one bounded, cancelable `ChampSelect` warmup for that target's participants (known junglers first), populating the same RAM cache; leaving the phase or disabling the hotkeys cancels it. In-game jungle triggers acquire only cache misses on demand before the existing foreground-only game sender. There is no additional background poller, persistent worker, token store or database. Large-batch source/provider responsiveness, UI visual acceptance and complete regional coverage remain future work.

## Historical premade inference source (Akari 1.5.1 Draft #357)

The same bounded on-demand snapshot now also feeds native current-player A/B premade labels, source-threshold win/loss team tags, member-sample win-rate/KDA, and player-card streak/high-win-rate/mixed-Flash/solo-kill tags. These are pure projections of already loaded histories; unknown outcomes, invalid game IDs and incomplete chronology fail closed. This is **partial** source parity because the full 21-tag ongoing-game card layout, per-tag visibility settings and rich popovers remain outstanding.


`LeaguePlayerDataService` extracts same-team historical identities only from participant/team-ID-correlated LCU match details and carries a bounded per-match PUUID array through its existing in-memory cloned pages. `LeaguePremadeInference` is a pure projection over a user-requested `LeagueDynamicMessageSnapshot`: it counts distinct known game IDs per same-current-side pair, uses a persisted 2–20 shared-match threshold (source default five), rejects contradictory same-current-side observations, and merges connected pairs into candidate groups. `LeaguePremadeMessageFormatter` transforms only selected, currently inferred groups into bounded side-targeted chat lines. The existing Dynamic Match Messages panel has separate transient player and group checklists and a persisted premade-name strategy; both modes share the same cancellable snapshot and guarded batch sender. No new requests, database, session owner, timer or background activity are added. Incomplete or untrusted identity data cannot create positive group evidence. Final Tencent provider and UI acceptance remain future integration work.

## On-demand dynamic rating message data

`LeagueDynamicMessageService` composes the existing Live parser and Player history/cache owners over the shared authenticated LCU read capability. It creates no monitor or thread, performs sequential bounded reads only after an explicit request, and retains a bounded in-memory snapshot. The initial snapshot caps history collection at 15 seconds; a target hotkey can subsequently call `EnsureHistoriesAsync` to complete only its missing target-side histories under the same authenticated single-request gate and outer 110-second action deadline. The manual `LeagueDynamicMessagePanel` also exposes a target-scoped explicit completion action for an unexpired partial snapshot, rebuilding group choices while preserving existing group checkmarks. Jungle analysis and the opt-in ChampSelect warmup recover absent history pages before retrieving timelines; the warmup order includes missing-history members after available known-role peers. A replacement request or phase/session/roster change invalidates the operation; neither shortcut nor manual UI can send a rating/premade batch with required histories missing, and sending revalidates the snapshot and serializes user-triggered line dispatch through existing chat/native senders. Optional per-match team-share statistics are parsed and cloned by the existing Player service. `LeagueDynamicMessageFormatter` provides deterministic source-pinned rating presentation without owning networking or input. The existing Quick Message form hosts `LeagueDynamicMessagePanel`, preserving fixed slots and their shortcuts. Dynamic options/three target shortcuts persist as bounded preferences; selected player IDs are held only for the matching phase/roster and clear on phase change. All network/input work cancels through existing Gameflow and module lifetime ownership.

## Automatic-selection queue context and calibrated delays

The existing `LeagueAutoPickBanController` enriches its bounded ChampSelect response with a sequential authenticated Gameflow session read. `LeagueAutoSelectContext` matches the pinned builtin groups by game mode, queue type and custom flag; each final write revalidates that combined context. Intent, bench and trade handling share this same phase owner and context fence. No additional Gameflow subscriber, timer or permanent network service is introduced. Native profiles retain legacy fallback keys while adding nine source groups and per-action opt-outs. Finite phase timestamps calibrate both staged delays; unknown/infinite timers preserve the configured delay. Profile settings are bounded to 72 unique mode/role keys and 32 KiB, and participate in recovery, portable/cloud settings and live controller reconfiguration.

## Native in-game respawn HUD lifecycle (Akari 1.5.1 Draft #357)

`LeagueEfficiencyModule` creates one opt-in `LeagueRespawnOverlayHost` with the existing LCU read client/session provider, and sends it shared `LeagueDashboardModule` Gameflow state. The host attaches a single UI-thread WinForms timer to `MainForm` lazily, **only samples while explicitly enabled in connected `InProgress`**, cancels its episode when phase/settings change and owns a bounded local Live Client Data reader only for an active episode. `LeagueRespawnTimerProjection.ReadCurrentAccount` maps authenticated current-summoner data to the Riot identity used by the local player list. The host tracks session identity across reads and refreshes self identity every 30 seconds; unidentified/missing input clears the display. `LeagueRespawnOverlayForm` is a click-through, no-activate topmost 170×46 native surface rendered only during a self death while the game executable is foreground. The independently opened Dashboard still retains its own visible-only status countdown; these two surfaces do not share a permanent backend. Cloud/local/portable settings roundtrip the default-off flag. The HUD is a source candidate; exclusive-fullscreen and Win10 visual/DPI/performance testing remain pending.

## Akari 1.5.1 in-game respawn source (Draft #357)

`LeagueLivePlayerListReader` is an owner-scoped, read-only HTTP client limited to `https://127.0.0.1:2999/liveclientdata/playerlist`, separate from the authenticated League Client transport. It disables proxy use and never globally changes certificate policy; response size/time are bounded. `LeagueRespawnTimerProjection` maps the returned list onto the current Dashboard account's Riot ID (legacy `summonerName` only when Riot ID is absent), derives current/initial death seconds, and rejects missing, malformed and cross-identity observations. `LeagueDashboardForm` owns and disposes the reader and a 1-second WinForms timer, started only while its status view is visible during `InProgress`. It shares the existing Dashboard phase snapshot and does not own a second Gameflow monitor or a game-wide background worker. The current UI is a small Dashboard line, not the final always-visible in-game Akari widget.

## Akari v1.5.1 lobby source preflight and immediate room notice (Draft #357)

`LeagueMatchmakingAutomationController` performs a one-off authenticated Gameflow-session and matchmaking-search-errors preflight **only for an otherwise eligible, not-already-claimed Lobby**, matching the pinned Akari custom-game and remaining-penalty vetoes. It does not run a permanent watcher. The existing phase and fingerprint write claim still fences retries. If custom-room announcements are explicitly enabled, a zero-delay start claims a separate per-Lobby notice fingerprint before sending one immediate `celebration` message through the existing room writer; the regular countdown remains phase-bound. Missing/partial LCU reads never invent custom-game or penalty status; regional correctness is subject to the owner's final live verification.

## Akari v1.5.1 room countdown messages (Draft #357)

`LeagueMatchmakingAutomationController` optionally announces scheduled queue-start countdowns using the existing per-Lobby cancellation token and `ILeagueLobbyNoticeWriteApi` capability already shared by friend-invitation chat. Only an explicitly enabled setting and positive start delay permit 1-second countdown ticks. Each outbound message reads a unique safe `customGame` conversation and rechecks the current Lobby fingerprint/leader before the narrowly authorized `celebration` POST. Mid-countdown cancellation is best-effort and bounded with a fresh short timeout, but is suppressed if the room or permission cannot be confirmed. No extra permanent Gameflow owner, thread, event socket or idle polling is introduced; the disabled code path is the original single delay. Local and cloud/portable snapshots persist the opt-in flag.

## Akari v1.5.1 pre-end sequence completion (Draft #357)

`LeaguePostGameAutomationController` owns the `missions-celebration` completion adjunct when auto return to Lobby is enabled. Existing Gameflow observations alone trigger a bounded two-read attempt in connected `PreEndOfGame`; a fresh matching `currentSequenceEvent` and unchanged phase/configuration are required before one narrow POST through `LeaguePostGameWriteApiClient`. Cancellation and an in-flight/attempted guard prevent stale or duplicate submissions. Disabling automatic return generates no sequence traffic; this does not add a persistent event socket or timer. It intentionally has Gameflow-observation latency compared with the pinned Akari WAMP event, which remains to be verified in the final Tencent acceptance.

## Akari v1.5.1 invitation-wait policy (Draft #357)

`LeagueMatchmakingAutomationController` receives the native, default-on `autoMatchmakingWaitForInvitees` preference through `LeagueEfficiencyModule`. The same already-read LCU Lobby invitation states determine whether a Pending invite blocks queue entry. Disabling the wait does not bypass leader/start/real-member gates. Changing it during a Lobby episode cancels/restarts the existing phase-scoped observer, without a new loop or client. INI and recovery persist the flag; portable and cloud snapshots use a nullable field so restoring an older cloud snapshot retains Akari's default-on behavior. Quick Tools shares a single compact row for auto matchmaking and invitation waiting; saving cloud settings while the page is open refreshes both controls.

## Akari v1.5.1 queue-stop policy ownership (Draft #357)

`LeagueMatchmakingStopController` remains owned by `LeagueEfficiencyModule` and activated only through the shared Gameflow phase feed. Both optional stop strategies require the authenticated LCU search to remain `Searching` and use effective queue time excluding low-priority penalty. The fixed-duration policy reads current queue time once, delays until the outstanding configured duration and checks again at its deadline; it does not add a periodic one-second loop. The estimated policy retains its existing phase-scoped polling cadence. Immediately before any DELETE, both strategies reread the current search state and threshold. Cancellation, account/phase change and final readback stay with the existing writer; no additional client, socket or persistent worker is introduced. No real CN LCU timing or low-end performance acceptance has yet occurred.

## Login chat-appearance restoration and offline-lock ownership (Akari v1.5.1 Draft #357)

`LeagueEfficiencyModule` owns one `LeagueLoginStatusRestoreController` backed by `LeaguePresenceService` and the existing authenticated LCU presence writer. When either explicit opt-in login setting is enabled, the current Gameflow subscription starts a single cancellable chat-ready task. It observes `/lol-chat/v1/me`, waits a bounded two-second settle, reads again and independently compares signature and ranked display. Writes are **serialized** into the same presence document so the two automations cannot replace one another with stale snapshots. Conditional pre-write checks preserve intervening user/client edits; each mutation receives two post-write readbacks; no additional login polling owner, session pool or private data logging is added. Per-episode completion is reset on actual disconnect and explicit settings changes. Stored settings have validated queue/tier/division and single-line bounded signature values in INI/recovery, cloud and portable snapshots; disabling both removes all login-restore LCU traffic. To cover **concurrent** manual Presence-page edits and the independent offline controller, `LeaguePresenceService` also uses a shared process-wide asynchronous gate around its full-document read/conditional-check/mutation/PUT transaction. It releases the gate before post-write readbacks. The local synthetic multi-writer fixture tests that queued services cannot take stale reads during the first PUT and that manual availability, ranked fields and signature survive concurrent requests; this is a source guard, not yet an external-client transaction guarantee.

`LeagueOfflineStatusLockController` is a **separate optional presence consumer** on the same Gameflow event feed. It does not host its own timer, WebSocket or connection detector. Only with the persisted opt-in switch enabled, a connected Gameflow tick fetches the current chat availability once. A previously observed `offline` that changed to `away`/`chat` triggers fresh confirmation followed by an exact-availability-conditional, authenticated `PUT /lol-chat/v1/me` through `LeaguePresenceService`, with the existing two readbacks. A newly connected user whose first observed state is online is never forcibly put offline. Disconnect and disable discard the previous availability baseline and cancel in-flight I/O. This polling-sampled transition differs from Akari's direct chat event reaction, potentially missing transient flips; exact event-driven equivalence and Chinese-client timing are pending. Quick Tools owns the option; both controllers stop with `LeagueEfficiencyModule.Dispose()`.

## Optional native room-chat notice after scheduled friend invitation (Akari 1.5.1 draft)

`LeagueFriendInvitationController` optionally sends the pinned-source `celebration` notice to an existing `customGame` chat conversation **only after a verified-successful outgoing invitation**. The option is selected explicitly in the on-demand friend list and exists in memory for the current lobby only; it defaults off and does not enter cloud/INI. When disabled, it adds no chat reads or writes. When enabled, the controller fetches `/lol-chat/v1/conversations` once after success, requires exactly one validated `type=customGame` conversation, rechecks the unchanged party/self identity and cancellation state, and sends no more than one notice per attempted friend invitation. The already opt-in leader-handoff controller also uses the same read/write capability only after a successful leader promotion and an unchanged party/self identity check, never announcing an uncertain or rejected promotion. The dedicated `ILeagueLobbyNoticeWriteApi` uses `LeagueMatchmakingWriteApiClient`'s existing authenticated session/HTTP pool with an exact validated conversation path and bounded `celebration` payload; the generic matchmaking route allowlist is unchanged. No chat history or user identifiers are logged. The first outgoing-invite notice slice passed all four Windows CI workflows at `fee88131`; the leader-handoff follow-up is a separate unmerged source candidate pending CI and final live Tencent validation.

## Native scheduled friend invitation (Akari v1.5.1, Draft #357)

`LeagueEfficiencyModule` alone subscribes to the Gameflow owner and passes the same phase state to `LeagueFriendInvitationController`. The on-demand `LeagueFriendInvitationForm` fetches `/lol-lobby/v2/lobby` and `/lol-chat/v1/friends` for user selection, binding at most five PUUIDs to the current party ID and self summoner ID without disk/cloud persistence. Only while a queue exists and an LCU lobby may still exist (`Lobby`, `Matchmaking`, `ReadyCheck`), the controller evaluates at a three-second minimum cadence on that existing event; it owns no timer, socket, listener or second session provider. Every outgoing invitation revalidates the current lobby and online friendship against fresh LCU reads. `LeagueClientModule` delegates `ILeagueLobbyInviteWriteApi` to its existing `LeagueMatchmakingWriteApiClient` and session pool. This typed capability accepts only a positive summoner ID, constructs `[{"toSummonerId":id}]` JSON itself, and posts only to `/lol-lobby/v2/lobby/invitations`; the generic bodyless matchmaking writer is not widened. Lobby/identity changes, phase exit, cancellation and disposal clear ephemeral state. The compact floating window, production updater and signed release are unchanged. All four Windows CI workflows passed on code `a250a07d`; actual Tencent client behavior and measured local performance remain unverified.

## Native received-invitation and lobby-leader automation (Akari 1.5.1 draft, 2026-10-25)

`LeagueLobbyInvitationController` is owned by the existing `LeagueEfficiencyModule`, which receives one shared `LeagueDashboardModule.GameflowStateChanged` feed. When either switch is on, connected `None`/`Lobby` ticks trigger one serialized, cancelable request batch with a monotonic three-second minimum cadence; disconnected/non-lobby phases perform zero LCU reads. No independent timer, Gameflow monitor, session discovery or HttpClient is created. Received invites are filtered by `state=Pending`, `canAcceptInvitation` and an ASCII-safe invitation ID; canonical, strictly validated `<DEFAULT>`/game-type strategies choose `accept`/`decline`/`ignore` and optionally veto processing when `/lol-chat/v1/me` indicates `away` or is unreadable. The exact actionable record is fetched again before POST. Leader skip runs only in `Lobby` when `localMember.isLeader`, selects ready non-self non-bot non-spectator member first, and rechecks party identity, membership and readiness before promoting. Both decisions deduplicate action attempts per episode without leaking invite or summoner identifiers to logs. Typed POST paths are an explicit extension of `LeagueMatchmakingWriteApiClient`'s allowlist.

Local `AppSettings`/LKG, `CloudSettingsSnapshot` and portable preferences share bounded `LeagueInvitationStrategies` canonical JSON. The already scrollable `LeagueEfficiencyForm` hosts opt-in toggles and per-mode policy selectors; it does **not** affect frozen compact Glass/orb geometry. Fake-LCU regression coverage is invoked through existing league dashboard smoke and Windows performance smoke. Actual CN region LCU acceptance and CPU measurements remain unverified. The source-pinned `autoInvitation` online friend invitations are a separate future slice.

## Mode/role auto-select priority profiles and phased writes (Akari 1.5.1 draft continuation)

`LeagueAutoSelectProfiles` validates and canonically serializes bounded pick/ban lists, mode (`default/rift/aram/mayhem`), local assigned Rift lane, strategy and delay. It is stored as a single optional `AppSettings.LeagueAutoSelectProfiles` line; the previous simple hero preferences remain last-choice fallbacks. A native on-demand `LeagueAutoSelectProfilesForm` edits a copy and commits through `LeagueEfficiencyModule` only on Save. Main compact layout, orb, authenticated LCU owner and gameflow observer are unchanged. For a local active ChampSelect action, the existing controller resolves priorities for exact mode/lane then mode-default and global-default, checks the current LCU availability list once, observes manual selections and re-reads the current phase/action before every write. `just-show` submits `completed=false` once; `show-and-lock-in` performs a separate cancelable wait and fresh preflight before `completed=true`; immediate lock submits once. The stage timer is bounded and canceled by the existing phase lifecycle. This is a partial behavioral mapping of pinned Akari v1.5.1, not the final queue/custom/pick-intent/bench strategy implementation. Real Win10/Tencent tests are postponed until the full functionality pass by owner request, while deterministic CI remains mandatory.

## Phase-scoped native ChampSelect automatic pick/ban (Akari 1.5.1 partial parity candidate, 2026-10-25)

`LeagueAutoPickBanController` is a child of existing `LeagueEfficiencyModule`, not a new top-level observer. It consumes the already-published `LeagueDashboardModule.GameflowStateChanged` and uses the existing `ILeagueClientApi` session read path. A single 2-second `CancellationTokenSource` task exists only during connected `ChampSelect` and only with valid, explicitly enabled pick/ban champion IDs. `LeagueClientModule` implements a narrow `ILeagueChampSelectActionWriteApi` backed by the same authenticated `LeagueClientSessionProvider`: type `pick`/`ban` only, numeric action ID and hero ID, `PATCH /lol-champ-select/v1/session/actions/{id}` only. The controller checks timer `BAN_PICK`, first unfinished group, local active action, pickable/bannable ID list and a fresh pre-write session. It rejects conflicting manual selections, deduplicates action writes by episode and cancels on status/configuration/lifetime changes. Its single-target immediate-lock behavior is only the first part of the exact Akari v1.5.1 parity backlog; no separate continuous Gameflow monitor or Electron dependency is added. Sanitized `CompactTraceLog` reports bounded operation stages and HTTP status; no raw session JSON or private data enters logs. Windows 10/Tencent live acceptance and resource profiling remain prerequisites for production.

## Native Gameflow reconnect automation (Akari 1.5.1 parity candidate, 2026-10-25)

`LeagueEfficiencyModule` retains the single existing `LeagueDashboardModule.GameflowStateChanged` subscription. The new `LeagueGameflowReconnectController` is a finite, opt-in consumer of that event, not an LCU poller or second session owner. Connected `Reconnect` schedules a cancelable 10-second delay; the controller performs one shared-LCU phase GET immediately before the command to avoid a stale Gameflow event causing a write. A typed `ILeagueGameflowReconnectWriteApi` in the existing `LeagueClientModule` delegates to the reused authenticated `LeagueClientWriteApiClient`, whose allowlist now admits **only `POST /lol-gameflow/v1/reconnect`** for this action, with no request body. A returned 2xx means submitted, not verified game reconnection. Canceled/stale/unauthorized/non-2xx outcomes stop rather than looping; the next separate Reconnect episode may attempt again. `AppSettings.LeagueAutoReconnectEnabled` defaults false and is controlled from the existing Quick Tools form; the frozen compact UI is unchanged. Per-operation sanitized `CompactTraceLog` steps cover schedule, preflight, write and cancellation, with no raw LCU payload. Win10/Tencent-client acceptance and CPU/RAM measurement remain pending.

## Draft Akari 1.5.1 follow-up: shared owners, no new background loops (2026-10-25)

The compact `CompactRiftRankingService` consumes one mixed-lane public ranked HTML table through `LeaguePublicDataTransport`, rejects non-Ranked/unknown-patch responses, filters each row by the local player's validated `CompactRiftRoleService` position, and caches only complete `rift:<role>` snapshots. Its eight-second first-fetch deadline is a transport budget, not a UI lifetime: parent `CompactLivePilotController` cancellation still terminates stale work on selection/role/page transitions. `CompactLiveSourceProbe` reuses these service calls and records sanitized trace outcomes so CI can distinguish a complete mode-qualified result from a mere HTTP 200. The approved native compact geometry and render classes are unchanged.

Auto matchmaking's existing phase-bounded `LeagueMatchmakingAutomationController` still owns the only Lobby GET and queue POST. It now extracts `invitations[].state=Pending` from that same GET; when any invitation is pending, it does **not** claim the current Lobby fingerprint or send POST. The existing 3-second Lobby retry observes settlement, retaining exactly-once search for the same queue/member fingerprint. No new LCU session, task, timer, settings schema, UI, account storage or external transport is introduced. User preference to enable auto matchmaking remains mandatory.

## Experimental Glass workbench renderer (2026-10-21; opt-in)

`MainForm` is **unchanged** and retains floating ball, tray, mutex and all business entry points. `Program.Main` has a pre-module, pre-mutex preview-only branch guarded by `UseGlassWorkbenchPreview=true`, the `--glass-preview` argument and `GGMAN_GLASS_PREVIEW=1`. That branch opens only `Presentation.Glass.GlassPreviewForm`; it does not initialize host, CloudBase, LCU, League, update checks, account settings or persistent app settings. The official instance may run simultaneously without interference. The standalone frameless, modeless WinForms host initializes WebView2 only while its window is open. Its HTML is the unmodified owner-approved `Presentation/Glass/GGman-Glass-Prototype.html`; the .NET Framework 4.8 project embeds it only when `UseGlassWorkbenchPreview=true`. Its native UI also requires `--glass-preview` and `GGMAN_GLASS_PREVIEW=1`. WebView2 opens an `about:blank` string-document from the embedded content and blocks external navigation, popups, downloads and permissions. The only JS messages allowed are `close` and `drag`; no token, account, URL, filesystem, LCU or CloudBase API is exposed. On closing the form, the WinForms-owned WebView2 control is disposed normally; verify the browser process tree actually exits on native Windows, rather than assuming disposal proves it. Browser userdata is isolated under LocalAppData/FACM/GlassPreviewWebView2.

The prototype has demonstration-only switches, match history and mock CloudBase/League statuses. The full existing WinForms LeagueHub and services continue to own all functional routes and mutable operations. A future true data and command adapter requires separate design, token validation, permissions and user acceptance. Whole-process-tree performance (not just GGman.exe), Win10 19045 rendering, DPI/IME/focus and true desktop backdrop are not yet verified.


## B5 extended visual owner boundaries (Draft PR #351)

`CleanupRepairForm` remains a `CleanupModule`/MainForm-owned task surface and adjusts existing help/status typography only. `GgmanCaptchaForm` keeps token/challenge state and disposable image lifetime while replacing visual button/field geometry. `GgmanStatsPrivacyForm` reparents only existing opt-in controls to a shared noninteractive `FacmGlassPanel`; privacy defaults and save/import authorization remain external. `LeagueProfileCustomizationForm` reparents already constructed native input/action controls into four local semantic surfaces; each control retains the original click/event subscription and cancellation generation. `LeagueItemSetForm`/`LeagueBuildApplyForm` reuse `FacmDesignSystem` and `FacmActionButton`; the latter's auto-toggle/status callbacks are critical and were explicitly restored after an intermediate CI failure. Both pet pickers retain asset download/activation and animated preview ownership and use theme-derived text/surfaces instead of a separate dark palette. `LeaguePersonalStatsForm` only changes nonfunctional type hierarchy. No new transport, persistent state or background service.

## B5 cleanup review and minor operation dialogs (Draft PR #351)

CleanupReviewForm retains its SafeCleanupService-supplied immutable plan, blocked/deletable row generation, explicit Confirmed/Cancel behavior and native keyboard access. Visual colors now reference `FacmDesignSystem` semantic roles instead of process-wide hardcoded dark static fields; the destructive confirm is visually distinguished through `FacmActionButton`. BackgroundOperationDialog retains its worker continuation and no-close-before-complete invariant while inheriting canonical text/surface tokens. GameLocatorSearchDialog retains its CancellationTokenSource and progress ownership but uses the canonical text and native semantic cancel button. Theme changes do not alter cleaning authorization or task execution semantics.

## B4 reusable presentation surfaces (2026-10-17, Draft PR #351)

`DesktopLauncherEnhancer` preserves four route bindings, onboarding and context state while styling its tiles with always-visible semantic surfaces and using standard ActionButtons for footer operations. `ThemePickerForm` keeps the same preview ThemeDefinitions and Accept/Cancel contract, but uses native reusable ActionButtons, paint-time font disposal and focus/contrast feedback. `OnlineCenterForm` changes only fixed dialog geometry/reading hierarchy; mandatory update guards, installer and announcement link ownership are unchanged. `GgmanAccountForm` retains the passwordless email challenge/auth state machine and session isolation; login/session cards are now more readable. `EscSettingsForm` wraps only the two visible local settings actions in a separate native GlassPanel; hidden cloud/probe controls remain hidden, service actions untouched. These are presentation changes; native pixel/DPI/keyboard proof has not been collected.

## B3 native strategy, match and recommendation surfaces (Draft PR #351)

`MayhemLookupForm` keeps its asynchronous OP.GG/Riot enrichment, bitmap rendering, copy/save and cancellation unchanged. The search/status controls are visually grouped behind a semantic surface; the scrollable preview sizes its PictureBox to the reading viewport minus stable vertical-scrollbar reservation and preserves scroll position on resize. `MayhemLookupLayoutPolicy` owns geometry, toolbar enclosure and preview-width smoke assertions. Semantic status roles survive theme switches. `LeagueLiveForm` and `LeagueBuildAdvisorForm` retain active League polling, player rows and recommendation ownership but draw canonical semantic surface/text roles and use reusable ActionButtons. `LeaguePlayerForm` adds a styled account summary overlay without changing virtual match rendering or service cache. `LeagueRecommendationForm` retains selection/auto-apply and data reading flows while correcting theme contrast and action typography. All changes remain presentation-owned; full native accessibility/DPI and screenshot comparisons have not been performed.


## B2 Presence and automation visual surface migration (2026-10-17, Draft)

The active `LeaguePresenceForm` retains its original services, option values and click handlers, but now arranges existing native controls within full-width, scrollable, semantically grouped status, signature, ranked and profile tasks. The resize handler controls row geometry, preserving its edit/action ownership. `LeagueEfficiencyForm` keeps its 18-row settings and handlers while promoting existing contextual help from hover-only to visible descriptions within hotkey, automation and parameter rows. The shared `LeagueSoftGlassSkin` legacy compact-density pass excludes both migrated surfaces; its explicit efficiency scrolling calculation remains active. Existing CloudBase/game/update ownership is unchanged. Keyboard, theme/DPI and visual evidence remain outstanding.

## B1 game-repair native presentation prototype (2026-10-17, Draft)

The existing `LeagueGameRepairForm` retains its exact `LeagueGameRepairService` and `LeagueEfficiencyModule` action handlers. Presentation is now locally owned by one scrollable layout with two task sections. Rows lay out native ActionButtons opposite readable title+hint content or stack when width is constrained; update messages flow into a single semantic result surface. `LeagueGameRepairLayout.ValidateForSmokeTest` checks layout breakpoints in `shell-ux`. `LeagueSoftGlassSkin` excludes this migrated page from legacy compact-density mutation without altering other pages. There is no new game or network owner, polling loop or background service. Native visual, keyboard, DPI and performance comparisons are outstanding.

## Precision Workbench B1 presentation ownership (2026-10-17, Draft only)

The persistent `LeagueHubForm` retains nine route IDs, a grouped navigation rail, existing child factories and guarded child disposal. Its navigation text and row rhythm now follow the first pilot typography scale. `LeagueDashboardForm` owns its local measured layout and one vertical scroller, reusing the existing data fields, `LeagueDashboardPhaseService`, `LeagueDashboardDetailsService`, timer and cancellation owner. Overview fields reflow from two columns to stacked status; metadata remains the same four rows with labels stacked on narrow canvases; Refresh and Close are the same native actions. No fake metric tiles or network refresh from layout handlers.

`LeagueSoftGlassSkin` excludes the Dashboard from legacy density mutation while retaining legacy page behavior. `FacmThemeRuntime` remains the global theme owner, and the two pilot forms subscribe only for scoped font/geometry refresh and unsubscribe on FormClosed. This is not a new theme engine or release feature. Native DPI/idempotence acceptance is not yet established. See DESIGN.md and the B1 operations matrix.

## Replacement-rule selection identity (PR #350, 2026-10-17)

The editor uses case-insensitive search but mode-specific selection identity: plain text keys are `OrdinalIgnoreCase`, replacement rule keys are `Ordinal` to match their persisted dictionary. This distinction applies to list rebuilds after Save/Discard navigation so `Foo` and `foo` cannot be interchanged.

## Editor list rebinding after save and conflict discard (PR #350, 2026-10-17)

`UiTextEditorPanel` keeps its rendered list entries consistent with `_draft` after a successful single-key Save, including the nonrefreshing `SaveLocal(false)` branch used by Save/Discard/Cancel navigation. When a pending selection change is resolved, `Filter` rebinds the requested key against the resulting profile before rendering the destination entry; it must not render a `next` object captured before the save. Discard rereads persisted state without writing or notifying cloud sync, refreshes visible values and rebuilds selection on navigation. A failed reread blocks leaving and preserves the visible draft. This addresses delayed/missed restore notifications without broadening the cloud write policy.

## UI text editor transaction and cloud restore consistency (PR #350 candidate, 2026-10-17)

`UiTextCustomizationStore.PrepareSingleEdit` is a pure candidate constructor: it compares the target key between the editor's captured baseline and the current persisted profile, rejects same-key divergence, clones current state and validates a single text/rule edit or reset. `UiTextEditorPanel` writes that independent candidate first, then updates its saved baseline and emits `NotifyUiTextSaved`; a validation or filesystem failure leaves its baseline untouched, so Discard has no hidden stale edits to publish. Normal UI editing still persists through the existing atomic, backed-up `Apply` path.

`GgmanAutoSyncService.RestoreText` performs the existing profile apply and then asks `UiTextEditorPanel.NotifyExternalRestore` to reload an expanded editor with no visible pending edits. Any attempted Save/Reset independently reads the latest profile, so unrelated changes survive if the editor was not refreshed. Same-key external changes veto local persistence instead of silently overwriting the remote-authoritative choice. This does not change CloudBase schema, CAS or registered authentication.


## League workbench lifetime and UI-text draft ownership (P1 correction candidate, 2026-10-16)

`LeagueSoftGlassSkin.Apply` supplies a persistent chrome policy specifically for `LeagueHubForm`; quick launcher and other transient surfaces keep their separate existing ownership. `LeagueHubForm` asks the embedded `LeaguePersonalStatsForm` to resolve editor draft state **before** replacing or disposing its child view and during FormClosing. `LeaguePersonalStatsForm` delegates to its `UiTextEditorPanel`; the editor itself guards content transitions (selection, filter/mode, new rule and collapse) and only calls `UiTextCustomizationStore.Apply` / `NotifyUiTextSaved` for an explicit Save choice. Draft loss protection is distinct from `GgmanAutoSyncService`'s remote-restore deferral.

Shared `FacmActionButton` derives text contrast from the effective painted enabled fill; `FacmDesignSystem` owns the contrast calculation. Normal native focus/cancel semantics are retained for the cleanup preview. This is a candidate change, not a claim of verified Windows runtime acceptance.


## Cloud-first selection for registered software and UI text (3.5.77)

`GgmanAutoSyncService.DecideCloudFirst` is the single selection function for `ggman_registered_app_settings` and `ggman_ui_text_profiles`. A non-empty registered remote row takes priority when local differs, including first login, restored versions and different prior owners. The automatic upload exception requires a deliberate `AppSettings.Saved` or `UiTextEditorPanel` local-save notification **and** a matched prior remote version+fingerprint checkpoint belonging to the same GGman UID. CloudBase RPC CAS remains the authoritative rejection of concurrent changes. Missing server rows are never background uploaded: the existing config center surfaces a `创建云端备份` action for the missing app/text category, which rereads the remote row before attempting initial CAS. An unsaved visible UI text edit defers that category's restore without blocking other game sync. `GgmanUnifiedSyncPanel` no longer presents ordinary differences as two equivalent conflicting versions; local app path, geometry, identity, token, and privacy settings remain unsynced.

## Manual publication when the League launcher remains running (3.5.76)

`GgmanUnifiedSyncPanel.PublishGameAsync` shows a deliberate overwrite confirmation and invokes `GgmanAutoSyncService.PublishGameProfileAsync`. That service refuses capture only if `GameProfileStore.IsGameProcessAbsent()` is false, not when `LeagueClient` / `LeagueClientUx` exists. `GameProfileStore.CaptureForUpload` repeats the actual game-process guard before and after reading ESC and the allowlisted lobby YAML leaves, preventing a fresh game startup from yielding an unchecked partial snapshot. The existing registered CloudBase `GetAsync` + compare-and-swap `SetAsync` and error handling remain unchanged. A running/locked YAML file may still yield an explicit read error; do not silently upload incomplete game profiles.

## Live lobby account-specific game-profile application (3.5.75)

`GgmanAutoSyncModule` reuses `LeagueDashboardModule.GameflowStateChanged` and `LeagueClientModule.TryGetBytesAsync` to observe the current signed-in LOL summoner once every few seconds while Gameflow is connected. The PUUID is hashed in memory, never logged or included in the cloud profile. A changed hash or transition to Lobby/None/EndOfGame schedules the already-running `GgmanAutoSyncService` timer promptly, without a second Gameflow poller. The service keys in-memory completion separately for ESC and lobby YAML by GGman session, local installation, current LOL account fingerprint and cloud revision. `GameProfileStore.RestoreEsc` refuses only an **active game process**, while `RestoreLobby` applies the allowlisted YAML leaves independently with backups and local verification; locked/unavailable YAML is retried and cannot block ESC. Registered CloudBase schema and manual-upload CAS remain unchanged. Native LCU writeback effectiveness must be confirmed separately.

## Registered manual game profiles (draft PR #345, not deployed)

`GgmanAutoSyncService` retains the registered account session and 90-second polling owner. Software preferences and `ui-text.ini` use automatic CAS syncing; game presets use a separate **manually published** registered-profile contract and never auto-upload from local ESC/YAML changes. `GameProfileStore` owns the exact YAML boolean allowlist, native game-folder mapping, snapshot validation, local backups and fail-closed process-absence checks. `GgmanGameProfileCloudClient` uses the existing registered token-refresh path with operator-deployed SQL 009 RPC CAS and account RLS. The `GgmanUnifiedSyncPanel` has an intentional combined upload action and a separate game-auto-restore checkbox. Restore while League is running is deferred; there is no claim of live LCU account-switch apply. Historical SQL 005 ESC snapshots remain untouched. Operator SQL 009 deployment, 11/11 read-only policy checks, rollback-only role-simulated A/B tests and four real HTTP 401 anonymous-denial tests have completed. Real registered bearer read/write and gameplay account-switch acceptance are pending; draft branch is not released.


## Runtime Companion guide evidence and layout

`LeagueRuntimeCompanionController` publishes selected hero guide snapshots to `LeagueRuntimeCompanionForm`. `MayhemAutomaticGuideService` resolves the hero and enriches `OpggMayhemService` with champion art, item builds, ARAM balance and augments. A selected complete current-patch top-ten snapshot is separate from the per-hero detail source; known old hero data is discarded but patchless hero data remains explicitly unverified. The selected top-ten supplies current stats only for heroes actually listed. `MayhemRankedAugmentService` tries OP.GG structured/rendered rows, then an existing bounded ARAMMayhem alternative when fewer than three entries are parsed; a richer list replaces the partial list, never an equal or smaller one. The WinForms companion keeps its fixed compact outer size and scrollable content, but sizes the base-ARAM title and status as a full-width block with measured bounded vertical height and denotes sparse augments, rather than clipping long content.

## Mayhem champion ranking source selection

`OpggMayhemService` concurrently reads Hexdata's CN-derived hero list, ARAMMayhem's hero/homepage, ARAMGG's public champion list, OP.GG's hero build and the existing Tencent official patch-note reader. `MayhemRankingSourceService` checks per-site patch labels and whole-list integrity, then selects the newest complete ten-entry snapshot. The source note identifies the ranking provider and patch (and warns when it differs from verified Tencent patch). Champion-specific build and augment enrichment retain their original independent service owners; the ranking selection does not reinterpret or average region-specific win rates. The live source probe is distinct from source-independent deterministic parser/selection fixtures. The six-hour GitHub Actions source probe performs additional bounded, parallel provider checks and records per-source patch, valid row count, and Tencent official-patch comparison in its job summary; the user-facing lookup does not gain a new polling loop. An unavailable Tencent patch is reported as unknown, not as a matching release. CI warns when complete/current ranking redundancy drops below two sources, while the end-to-end card smoke remains the actual fatal gate.

## Registered session renewal

`GgmanAccountSession` owns the process-memory registered login generation, access token and refresh token. Registered app settings, UI text, ESC profile and personal ranking RPC clients route their calls through `ExecuteWithRefreshAsync`: verify the original login generation, attempt the RPC, and only on HTTP 401 use a serialized `auth/v1/token` refresh before retrying exactly once. The refresh response must keep the exact original registered UID; a logout or new login makes stale continuations fail without updating current credentials. Cloud data revision compare-and-swap remains the authority for writes. Anonymous `CloudBaseClient` identity stays isolated.

## Product boundary

The maintained product is FACM 3.5.x lightweight: **WinForms + .NET Framework 4.8 + one FACM.exe**. The repository intentionally avoids restoring the retired 4.x WinUI/Core/Infrastructure/Platform/bootstrapper architecture.

## Solution

`FACM.sln` contains four current projects:

- `src/FACM` — main WinForms application.
- `src/FACM.ToolBundle` — validated embedded tool resources.
- `src/FACM.Updater` — small Windows updater used for atomic EXE replacement and rollback.
- `src/FACM.PetHost` — optional .NET 8/WPF VPet runtime source, validated separately.

The normal 3.5 build embeds ToolBundle but does **not** embed a self-contained PetHost ZIP.

## Main host

`Program.cs` creates one `FacmHost` and registers small modules around the existing 3.5 services. `ShellModule` owns the primary `MainForm`; the compact menu, tray and floating entry remain WinForms surfaces.

The module layer is an ownership/lifecycle boundary, not a separate 4.x application architecture. Do not split the product into a new Core/Infrastructure/Platform stack without a concrete 3.5 requirement.

## Cloud identity and sync

`CloudSyncModule` is a fail-soft consumer of Tencent CloudBase. It does not own UI and must never block GGman startup.

- `RuntimePaths.DataDirectory` is the application-local persistent data root; it is distinct from regenerable `runtime` data.
- `CloudIdentityStore` keeps a random stable `device_id` plus the CloudBase anonymous user id in `data/cloud-identity.json` and a last-known-good copy. Access tokens and refresh tokens are process memory only and are never persisted.
- `CloudBaseClient` uses the existing .NET Framework `System.Net.Http` stack and fixed HTTPS gateway for environment `ggman-d4gioqqcz434d9e4d`. Anonymous auth uses `x-device-id`; PostgreSQL requests use the returned access token.
- Remote work starts once from `Application.Idle` after the normal host/UI initialization path. Network failure, CloudBase downtime, auth failure, or RLS rejection is logged as a fail-soft skip and cannot disable League or other local features.
- P1 writes only the `ggman_devices` record (`device_id`, app version, OS version, last-seen timestamp), omits `owner_id`, and verifies the read-back owner against the authenticated CloudBase `sub`.
- PostgreSQL RLS remains the data-ownership boundary. Client code must not receive a service-role/API-key credential and must not supply `owner_id` itself.
- Settings sync, account-history sync, telemetry upload, recovery-code/hardware-fingerprint matching, and local SQLite are later scopes, not implicit P1 behavior.

### Automatic per-category registered configuration sync (shipped 3.5.67)

`GgmanAutoSyncModule` depends on `SettingsModule` and owns `GgmanAutoSyncService` for the whole application lifetime, not the My GGman page lifetime. A 5-second initial or post-login wakeup and periodic background polls reconcile the existing registered CloudBase RPCs for portable app settings (008), customized UI text (007) and ESC (005). Local `AutoConfigSyncEnabled` defaults on and is never included in portable cloud preferences; a single checkbox in `GgmanUnifiedSyncPanel` switches background behavior, with no usual manual cloud upload/restore buttons. The panel shows exceptional per-category conflict resolution only when a user must choose which side survives.

The service stores **only** per-category cloud revisions/content fingerprints and hashed owner identity in `data/account-auto-sync-state.json`. Each category also records the most recent local-account owner, preventing A/B sign-in on the same PC from silently sending A's local data into B's CloudBase row. Unchanged snapshots are no-ops, only local changes upload with CAS, only remote changes trigger a backed-up restore, concurrent changes pause that category. First login into a different cloud profile restores stock app preferences or empty text overrides but does not overwrite existing customizations without a conflict choice. ESC fingerprint ignores snapshot creation timestamps. Unsaved live text editor input is fenced, missing game directories skip ESC, and logout/disable cancels future work best-effort. All three categories remain independent; the worker does not promise atomic cloud transactions.

### Consolidated account configuration center (historical 3.5.66; superseded in 3.5.67)

Version 3.5.66 introduced `GgmanUnifiedSyncPanel` inside `LeaguePersonalStatsForm` and consolidated three manual cloud upload/restore workflows. It also added the registered-only portable preferences contract in SQL 008 and disabled anonymous software-settings auto-restore. **That manual button pair is no longer the current UI.** In 3.5.67 the same page hosts one default-on auto-sync checkbox backed by `GgmanAutoSyncService`, as specified above. Existing local ESC backup/restore and UI-text editing controls remain available; `LeagueClient/Config` YAML remains excluded.

### Registered account personal statistics migration (shipped in 3.5.64)

`LeaguePersonalStatsModule` continues storing local account history in `PersonalStatsStore` independently of CloudBase availability; it no longer invokes the anonymous leaderboard and enables local launch/account recording without old user-facing toggles. `GgmanRegisteredStatsClient` sends registered bearer-protected RPC requests for profile touch, per-UID deterministic account hash observation, explicit legacy count/day import, profile visibility and aggregate rank read. `GgmanStatsPrivacyForm` owns the import acknowledgement and ranking opt-out and retains existing `UsageTelemetryModule` consent (still separate/anonymous). The cloud migration `006_registered_personal_stats.sql` defines registered-only RLS tables and a tightly scoped aggregate-only SECURITY DEFINER function, leaving old device tables untouched. No user account names, raw PUUIDs, access tokens or device IDs are copied into registered statistics payloads. The operator applied SQL 006, verified RLS and catalog access, mock-role A/B isolation, and real no-credential/anonymous gateway rejection; v3.5.64 is signed and online. Real registered A/B and cross-PC field acceptance remain outstanding.

### Registered account UI (shipped in 3.5.61)

`LeaguePersonalStatsForm` embeds an optional account entry inside the League Hub. It creates `GgmanAccountForm` as an owned modal on the visible top-level host; the modal uses shared WinForms theme primitives, keeps signed-out email/OTP controls separate from the signed-in account management summary, and closes only after verified session establishment. The caller then refreshes the account-entry label. Registered tokens remain solely in `GgmanAccountSession` memory; closing the modal does not log out or change device-anonymous CloudBase clients, and (in 3.5.61) registered-only manual ESC cloud upload/restore was available after sign-in. Since 3.5.67, cloud configuration uses the background auto-sync worker described above. Failed verification leaves the dialog open; explicit logout calls the existing CloudBase sign-out endpoint before clearing the in-process identity.

### ESC real-gateway permission check (shipped in 3.5.61)

`GgmanEscCloudClient.CheckReadOnlyAccessAsync` uses the in-process registered account session to verify real RPC read access and separately probes the same read route without any bearer. `EscSettingsForm` exposes this manual non-mutating diagnostic and shows only success/failure plus the current snapshot revision. It does not validate a second registered principal or an authenticated anonymous principal; those are later external acceptance gates. No telemetry, persistence of auth tokens, background polling or direct write/restore is performed by the diagnostic.

### WeGame ESC game-config resolution correction (3.5.63)

`EscGameDirectoryLocator.FindValidatedConfig` tests an installation's `Game\\Config` before a legacy root `Config` and requires an actual allowlisted ESC file. Its parent-climb resolves game process, LeagueClient launcher, installation root and stale launcher-Config hints to the same in-game folder, while excluding `LeagueClient\\Config` YAML preferences from ESC. `EscSettingsBackup.FindConfigDirectory` first uses this same resolver before its legacy local fallback. A deterministic smoke fixture reproduces both WeGame Config folders. Cloud payloads, account RPC and active-game file handling are unchanged.

### ESC My GGman account-page controls and path resolution (3.5.62)

The existing `EscSettingsForm` is reused as a borderless non-top-level child surface within `LeaguePersonalStatsForm` below its privacy panel. The Workbench remains the sole navigation owner; old independent Settings/tray More entries are removed. The ESC surface runs a one-shot, cancellation-aware `EscGameDirectoryLocator` on show, using League process image path with WMI fallback, the configured game path, and registry uninstall hints in that order; all candidates are validated to actual local League Config directories without full-disk scanning. `EscSettingsBackup` no longer queries League process state before snapshot/recovery, but retains real file integrity/permission checks, local fallback and best-effort rollback. Disk restore while game is open is supported but game runtime state may overwrite it later. Existing registered account boundary, database RLS and cloud request protocol remain unchanged.

### ESC configuration snapshots (3.5.61 historical workflow; superseded by 3.5.67 automatic cloud sync)

`EscSettingsBackup` owns allowlisted League `Config` snapshot validation and local recovery. In 3.5.61, `EscSettingsForm` exposed manual local backup/restore and a signed-in-only cloud path from Settings/tray More. The cloud entry later moved to My GGman and is now automatic in 3.5.67; manual **local** backup/restore is retained. Registered `GgmanEscCloudClient` obtains the in-memory account bearer from `GgmanAccountSession`; it never reuses the anonymous `CloudBaseClient` session. CloudBase invoker RPCs use authenticated role, `auth.uid()` RLS and compare-and-swap `version` updates; direct REST callers cannot select an owner ID. The operator installed registered-only `005_esc_profiles.sql` and validated schema/RLS catalog grants; no-credential and anonymous-bearer live reads returned 401. Real registered A/B HTTP ownership and Riot restore remain field-verification items. See `docs/ESC-SETTINGS-BACKUP.md`.

### Personal stats and anonymous ranking

`LeaguePersonalStatsModule` is an event-driven consumer of the existing League Gameflow owner. It does not create a second phase poller. On connected Gameflow state changes it may read `/lol-summoner/v1/current-summoner`, keeps the last captured account hash as an episode fence, and records only when the observed account changes. It derives a device-scoped HMAC-SHA256 account key from the local random `device_id` and PUUID, then discards the raw PUUID.

- `PersonalStatsStore` persists long-lived local history under `data/personal-stats.json` with a last-known-good recovery copy. It stores active calendar days, first/last use timestamps and hashed account records only.
- Local personal stats are enabled by default. Cloud ranking is a separate opt-in setting and defaults off.
- Cloud account history uses `ggman_record_account`; clients never send `owner_id`. The SQL function derives ownership from `auth.uid()`.
- Global ranking uses `ggman_get_personal_stats`, a SECURITY DEFINER aggregate that returns only the current user's account count, rank, participant count and percentile. It does not expose other users' owner IDs or account hashes.
- `ggman_devices.ranking_opt_in` is the population gate. Turning ranking off removes the user from the aggregate population while keeping local history intact.
- Cloud failures remain fail-soft. The local profile continues to work when the migration, network or CloudBase service is unavailable.
- Full settings sync, general product telemetry, hardware fingerprints and raw Riot identifiers remain outside this scope.

## WinForms design system

FACM UI evolution stays inside the lightweight WinForms product. `ThemeCatalog` is the palette source, `FacmThemeRuntime` owns the active process theme, `FacmDesignSystem` owns semantic colors/geometry/common product styling, and `FacmWindowChrome` owns the normal top-level FACM window shell.

Shared interactive primitives live under `src/FACM/Theming/` and must preserve native WinForms behavior:

- `FacmActionButton` keeps `Button` click/focus/keyboard semantics while rendering primary/secondary/danger states from the shared palette.
- `FacmToggleSwitch` remains a `CheckBox`; `Checked` and `CheckedChanged` are the behavior contract.
- `FacmStatusBadge` displays semantic neutral/accent/success/warning/error states without introducing page-local palettes.
- `FacmNavButton` and `FacmPillButton` remain native `Button` controls, are keyboard reachable (`TabStop=true`), and show focus cues from the shared palette. Fix navigation behavior in these primitives rather than adding page-local workarounds.

New or materially redesigned product surfaces should use these shared tokens/primitives instead of adding private `Color.FromArgb(...)` design systems. Theme changes must refresh already-open shared controls. Visual refactors must not change feature routing, update semantics or League read/write ownership merely to achieve consistency.

### Current UI migration state

The design system is intentionally **in transition**, not fully unified yet:

- `LeagueHubForm` uses `FacmDesignSystem`, `FacmGlassPanel`, `FacmNavButton` and `FacmPillButton` for its outer shell.
- `LeagueDashboardForm` uses a primary connection/Gameflow status surface plus compact metadata rows instead of a six-card equal grid; its actions and status tones use shared primitives.
- `LeaguePlayerForm` keeps its dense ListView/virtualization structure but now uses shared semantic colors and `FacmActionButton` rather than a page-local dark palette.
- `OnlineCenterForm` and other newer surfaces use shared semantic primitives directly.
- `CompactMenuForm` still contains a legacy private fallback rendering layer (`ThemedPanel`, `ThemedButton`, gradient/theme decorations, raw `ThemeDefinition` radii), but the normal visible control-center path is owned by `DesktopLauncherEnhancer`. The enhancer hides the legacy body, overlays a flat `FacmDesignSystem.Canvas`, normalizes the visible header, uses the shared `WindowRadius`, and renders launcher tiles/context state with one restrained shared accent. Treat the hidden fallback renderer as compatibility debt, not as an approved second visual system.
- Other older League forms must be audited individually for page-local RGB colors, private button styling and rigid fixed geometry. Migrate high-value user surfaces first rather than mechanically rewriting every `Color.FromArgb` occurrence.
- Historical `ThemeCatalog` styles remain for palette compatibility, but shared visible product surfaces should not revive large glass radii, decorative dual-accent gradients, generic equal-card dashboards or pill-heavy navigation.

The target direction is one restrained modern Windows desktop product language influenced by Fluent/PowerToys interaction behavior while staying native WinForms. External design skills may inform audit criteria, but Web-only implementation advice (CSS/React/GSAP/etc.) does not define FACM architecture.

## League runtime

League features share one client/session boundary and one Gameflow monitor.

Important rules:

- Features consume the shared Gameflow state; do not create competing phase polling loops.
- Connected phase reads are authoritative. Process presence is only a fallback when LCU is temporarily unavailable.
- Cadence is activity-based: disconnected/reacquisition 3s, Queue/ReadyCheck 3s, ChampSelect about 2s, InGame 10s, ordinary client state about 5s.
- Lobby/ReadyCheck automation evaluates immediately when the relevant phase is observed.
- Stable Lobby membership uses a fingerprint to prevent duplicate search writes.
- Failed/ambiguous matchmaking writes reconcile `/lol-matchmaking/v1/search` before deciding to retry.
- ReadyCheck attempts use an episode fence; true failures can retry after a short delay, while a final local response prevents duplicate writes.

### Runtime Companion (task PR #283)

The Runtime Companion is a narrow transient **consumer/orchestration surface**, not another League runtime.

- `LeagueHubModule` remains the automatic Champion Select episode owner. It decides when one companion instance may exist and when leaving Champion Select closes it.
- `LeagueLiveModule` constructs the companion from the already-initialized Live/Bench services; it does not create another League session.
- `LeagueRuntimeCompanionController` projects the existing Bench, Build Advisor and Mayhem owners into defensively copied presentation snapshots. Generation/cancellation rules reject stale champion/build/guide work.
- build recommendation reads reuse `LeagueBuildAdvisorModule.RuntimeCompanionReadService` and the module-owned shared `CachingOpggBuildApi`. The same OP.GG payload may project up to three source-ordered alternatives for supported categories; expansion is presentation-only and does not fan out another request.
- Bench swaps reuse `LeagueBenchQuickPickService`. Bench availability controls only the quick-swap strip; it does not gate ARAM/Mayhem guide relevance when a valid ChampSelect session/champion and mode are known. Explicit rune/summoner-spell actions reuse `LeagueBuildApplyService`; the first source row remains the apply default and the existing owner retains phase/champion/queue revalidation plus settled postcondition verification.
- core-build import reuses `LeagueItemSetService`; preparation is read-only, the user confirms explicitly, live context is revalidated before the first filesystem write, only FACM-owned recommendation files are changed, and the committed JSON is verified. Categories without a deliberately wired safe owner remain display-only.
- explicit quit-current-Champion-Select uses `LeagueChampSelectQuitService` and dedicated `ILeagueChampSelectQuitWriteApi`. The writer allowlists the primary `POST /lol-lobby-team-builder/champ-select/v1/session/quit` and one guarded `POST /lol-gameflow/v1/session/request-lobby` fallback after definite HTTP 400 with original party identity/roster observed. It never deletes/recreates a lobby or kills a client process. The service verifies settled Lobby phase, absent ChampSelect session, and matching original party ID/members. When original identity is unavailable the fallback is disabled; no second Gameflow poller is introduced.
- base ARAM balance is supplementary presentation data. `RiotGameDataService.EnrichAsync` is the single full-Mayhem enrichment owner: it starts `OpggAramBaseBalanceService.EnrichAsync` once in parallel with visual metadata, using that service's bounded ten-minute complete-result cache. `MayhemAutomaticGuideService` must not pre-call the balance service and then call Riot enrichment again.
- Bench availability is not a game-mode classifier. `LeagueQueueModePolicy` separates ordinary ARAM (queue 450 / ARAM) from ARAM Mayhem (observed global queue 2400, CN/WeGame queue 3270, or KIWI/ARAM_MAYHEM mode tokens). Ordinary ARAM requests only its version-bound base-balance supplement; Mayhem uses the full Mayhem guide/augment pipeline. Unsupported Bench modes fail closed instead of displaying Mayhem data.
- the companion renders base ARAM balance only when a real `BaseBalanceSummary` exists. `syncing`/`unavailable` states remain explicit warning states; missing data is omitted rather than rendered as a fake `0` or `no modifier` result.
- the transient window has no taskbar entry and keeps `ShowWithoutActivation`; pin/collapse/drag are presentation concerns only.

Window preferences are also shared ownership rather than Form-local state. `LeagueBuildAdvisorModule.RuntimeCompanionSettings` exposes the already-loaded `SettingsModule.Settings` object; `LeagueRuntimeCompanionWindowState` persists position, pin and collapse values through `AppSettings.Save()` and the existing last-known-good recovery file. It never opens a private settings file.

FACM already declares PerMonitorV2 awareness in `app.manifest`. Runtime Companion placement therefore occurs from the Form's `Shown` path, after WinForms has established DPI-scaled physical geometry. Saved coordinates may be negative for displays left of the primary monitor; restore and user drag are clamped to the chosen monitor's current working area. Expanded height is capped against physical working-area height after DPI scaling so 125/150/200% configurations do not reuse a 96-DPI pre-show size assumption.

### Champion Select dodge evidence

The 3.5.38 public field-test probe remains a **consumer** of `LeagueDashboardModule`'s shared Gameflow state. `LeagueDodgeProbeService` owns the episode lifecycle and `LeagueDodgeSideEvidenceProbe` owns short-lived read-only evidence correlation. Neither owns Gameflow or a separate League session.

The probe reads only local LCU GET endpoints:

- `/lol-matchmaking/v1/search` for `dodgeData`;
- `/lol-champ-select/v1/session` for visible `myTeam` / `theirTeam` identity and `chatDetails.chatRoomName`;
- `/lol-chat/v1/conversations` plus selected conversation `messages` / `participants` for room system/departure evidence;
- `/lol-lobby/v2/lobby` for positive party/lobby member departure evidence.

Normal sampling is bounded: conversation details are baselined once and the normal loop relies primarily on conversation `lastMessage`; only a confirmed dodge opens an approximately one-second high-frequency evidence burst. This is intentionally separate from the process-wide Gameflow cadence and does not create a second phase poller.

Tencent live evidence has shown `StrangerDodged` with `dodgerId=0`, a complete visible ally identity set, and hidden opponent identities. The classifier therefore uses positive evidence and fails closed. `StrangerDodged`, hidden opponent IDs, or the absence of an ally departure signal are not sufficient enemy evidence.

The probe is read-only by construction because it receives `ILeagueClientApi`, not a League write interface. It must not send chat, accept/decline ReadyCheck, start/cancel matchmaking, alter Champion Select, or introduce any LCU `POST`/`PUT`/`PATCH`/`DELETE` path.

## Mayhem / ChampSelect

Mayhem keeps the established 3.5 service/cache/network path. UI code must treat win-rate values as **0..100 percentage points** and must not multiply by 100 again.

Do not replace the current fast service with a 4.x data stack merely for architectural consistency. UI completeness, cancellation, bounded waits, cache behavior and fail-soft handling are the relevant contracts.

## Desktop entry and pets

`DesktopEntryGameflowPolicy` owns in-game suppression semantics:

- first InGame transition suppresses desktop entry surfaces;
- restore ownership is recorded only when Gameflow hid something that had been visible;
- repeated InGame observations do not repeatedly close a control center explicitly reopened by the user;
- leaving InGame restores only Gameflow-owned visibility.

`PetsModule`/`AnimalPetManager` expose active and visible state. `VPetHostClient` tracks requested visibility so hide/show intent survives host startup races.

## Update architecture

`OnlineService` reads version/announcement/mirror metadata. `UpdateInstaller` downloads the approved 3.5 Release EXE, verifies it and extracts the embedded `FACM.Updater.exe`. The updater waits for FACM to exit, atomically replaces the EXE, validates the result, restarts it and can roll back on early failure.

There is no current 4.x migration/bootstrapper mode. Unknown legacy JSON properties are ignored rather than used as runtime migration instructions.

## Build contracts

CI must enforce:

- ToolBundle input integrity and embedded resource presence.
- optional PetHost build/self-test.
- no `FACM.Resources.PetHost.zip` in ordinary FACM.exe.
- FACM.exe <10 MiB.
- host, League dashboard/automation, performance, updater, floating-ball, pet and Mayhem smoke tests.
- shared control primitive contract checks, including keyboard-reachable navigation, anti-regression geometry/chrome repaint rules.
- desktop launcher definition/geometry rules and shared compact geometry constraints.
- UI text contract.

`--facm-host-test` covers Runtime Companion settings serialization/recovery and deterministic DPI/multi-monitor window-state geometry. `--league-dashboard-test` covers Runtime Companion presentation/controller projection invariants in addition to the deterministic dodge-probe classifier/departure-text smoke. The Windows build remains the executable gate; real Tencent-client acceptance is still required before the task PR is considered shippable.

## State ownership rules

Prefer one owner per mutable runtime concern:

- one Gameflow monitor;
- one shell/MainForm;
- one updater replacement path;
- one desired pet visibility state;
- one online version manifest;
- one canonical 3.5 lightweight publisher;
- one shared settings object for Runtime Companion window preferences;
- one shared UI design-system direction rather than page-local theme engines.

When asynchronous work can finish after context changes, use cancellation/generation/fingerprint/postcondition checks rather than adding arbitrary sleeps.


## Floating-ball-first quick launcher (3.5.50 integration)

`MainForm` remains the single shell owner: floating ball and tray are the default entry, and `CompactMenuForm` is a transient anchored flyout. `DesktopLauncherEnhancer.Apply` transforms the prepared compact window into a two-row launcher **before** `MainForm.PositionMenu` and `Show`, avoiding first-frame geometry jumps. It now consumes typed `CompactMenuForm.LauncherTheme`, `LauncherOwner`, `LauncherSettings`, `LauncherCleanup`, and explicit menu actions instead of reflecting on private fields and methods. Four main action targets route via `LeagueHubUiBridge` to existing stable view IDs; footer actions retain the cleanup/repair, personalization and more-settings paths. Source-level visual adjustments do not create any new League Gameflow polling, LCU write owner, cloud dependency, persistent full-size dashboard or runtime resource. The legacy non-launcher CompactMenuForm path remains available as a guarded fallback.


## LOL workbench single-rail navigation (3.5.51)

`LeagueHubForm` owns one persistent grouped primary navigation rail with all nine existing stable `LeagueHubNavigation` view IDs, a client-status footer and one fill-width content canvas. The old global secondary tab strip and persistent context action dock have been removed; each view's factory, Gameflow owner, contextual launch through `LeagueHubUiBridge.RequestOpen(owner, viewId)`, and embedded child lifecycle remain unchanged. This is a transient workbench opened from the floating-ball-first shell, not a resident dashboard or separate League session. The main content area has no new polling or LCU writes. Navigation shows Match (dashboard/player/live), Guide (recommendation/mayhem), Automation (efficiency/presence/repair), and the separated My GGman view; internal section-key compatibility remains intact. The navigation rail compacts at narrow window widths and scrolls vertically if constrained by DPI.


## Player history page presentation (3.5.52)

`LeaguePlayerForm` continues to consume `LeaguePlayerDataService` through the existing profile/match history cache, pagination, progressive enrichment and lifetime cancellation contracts. Its UI layout now recalculates match/stats lists, footer buttons, empty/loading state, and seven match table column widths from the actual embedded form client size; the virtualized recent match ListView remains unchanged. Winner/loser semantic colors highlight only the result cell instead of coloring all visible match details. No new network requests, background polling, or data ownership were added. `LeaguePlayerSmokeTest` validates the layout bounds and responsive column-width constraints without creating a real League client. Native WinForms/DPI verification is still required after automated build checks.


## Recommendation workbench presentation (3.5.53)

`LeagueRecommendationForm` remains the single owner of recommendation display state, selection, guarded confirmation, refresh and routed League apply service calls. Its content is hosted inside a vertically scrollable WinForms panel with 1/2/3 responsive preview/choice columns; an independent fixed-height bottom action bar retains Refresh, Apply and explicit result feedback at narrow embedded dimensions. `LeagueRecommendationDesignEnhancer` styles labels inside the inner content panel by control identity rather than pre-refactor absolute Y positions, and refreshes semantic feedback tones on theme change. Shared `FacmDesignSystem` tokens replace legacy independent neon colors. No new Gameflow or network pollers, data owners, LCU writes, auto-apply timing changes or dependency bundles. Existing read/apply and preview smoke contracts remain valid, and a layout/status policy smoke covers breakpoints and semantic result colors.


## Mayhem lookup and legacy ChampSelect assistant UI (3.5.54)

`MayhemLookupForm` continues using the existing `MayhemLookupLayoutPolicy` for responsive query/actions/status/preview placement; no new layout owner or image pipeline. Query, cancel, save and copy now expose native accessible labels, pending cancellation uses a warning status, and user-visible dialog/file names use GGman branding. `MayhemLookupLayoutPolicy.ValidateForSmokeTest` covers narrow-width query/action and status/preview non-overlap. The separate 660px legacy `LeagueChampSelectAssistantForm` keeps its current automatic-show, ShowWithoutActivation, Bench-only gate, fixed compact/expanded sizes, drag logic and request/read/write owners, but now uses shared `FacmDesignSystem` surfaces/colors, shared native-looking action buttons and semantic swap/guide feedback. The modern `LeagueRuntimeCompanionForm` remains untouched, as do all gameflow and LCU pathways. These are bounded presentation/feedback changes, not a redraw of the runtime companion or a live-client screenshot validation.


## Real-time narrow companion scroll visibility (3.5.55)

`LeagueRuntimeCompanionForm` retains its fixed 320px-width nonactivating WinForms overlay, Gameflow-derived snapshot consumer and existing scrollable recommendation body. A thin decorative scroll-progress rail lives outside the scrolling body in a local dock-fill shell; it computes thumb geometry from the current viewport, content height and scroll offset, and hides itself when all recommendations fit. It is not an interactive scrollbar and adds no polling or network work. The original compact header remains a direct Form child so `LeagueRuntimeCompanionWindowState` still resolves pin/collapse controls and persists/restores position as before. Localized button accessible names follow their current action (including pin/unpin, collapse/expand, recommendation alternatives, augment pages, Bench pages), with original click handlers unchanged. The scroll-geometry helper has deterministic smoke assertions for top/mid/end and no-overflow. This change does not touch quit-from-ChampSelect, loadout/item-set writes or League data service ownership.


## Recommendation footer layout regression guard (3.5.56)

The Recommendation page's scroll body and fixed footer remain owned by `LeagueRecommendationForm`. `ResolveActionBarLayoutForSmokeTest` now determines status/Refresh/Apply rectangles and total action-bar height from the embedded client width; the bottom action bar switches from 69px single-row to 94px stacked status/buttons below 480px. `LayoutActionBar` applies exactly that policy. `LeagueBuildAdvisorSmokeTest.ValidateRecommendationPageLayout` proves footer elements are on-screen and nonoverlapping at 280, 320, 400, 479, 480, 680 and 920 logical pixels. It does not change recommendations, write confirmation, theme system, Gameflow, floating entry, League network calls or auto-apply lifecycle.


## Hub contextual launch without a throwaway Dashboard (3.5.56)

`LeagueHubForm` now resolves an optional initial route before its first `Shown` event and creates only that route's child. `LeagueHubUiBridge` passes a verified contextual route through the form's typed `SetInitialView` method immediately after construction rather than installing an additional `Shown` handler that previously opened Dashboard and instantly discarded it before showing the requested page. Invalid/empty requests still start on Dashboard. All nine route factory mappings, ownership, child close/dispose behavior and Gameflow observers remain unchanged. The existing Dashboard smoke verifies every contextual route and unknown-route fallback without launching a real League process.


## My GGman profile page presentation (3.5.57)

`LeaguePersonalStatsForm` remains the local-first owner of already-projected account counts, active-day statistics, recent account rows, cloud ranking opt-in, optional usage telemetry switch and status. The formerly 720px fixed main canvas is now hosted in a single scrollable WinForms area; four existing panels share a computed content width and the three top summary metrics allocate non-overlapping horizontal slots. Its content has enough height to preserve the status message and refresh button when the Hub's embedded viewport is shorter than the original standalone window. `LeaguePersonalStatsForm.ValidateForSmokeTest` verifies the width and metric bounds under narrow and wide host dimensions, wired into `FacmHostSmokeTest`. No new routing, API calls, identity changes, data migration, cloud ranking or privacy preference writes are introduced.


## Update Center readable state and release notes (3.5.58)

`OnlineCenterForm` remains the existing signed 3.5.x update dialog and keeps `OnlineService` as the sole metadata reader and `UpdateInstaller` as the download/signature/atomic-replacement owner. Its 560×620 client surface uses a slightly taller version card and shorter announcement card, with the same forced-update exit behavior. The version card now separates compact verification/download status from a selectable, read-only, independently scrollable multiline release-notes field; announcements retain their own scrollable region. `CanInstallUpdateForSmokeTest` gates manual/automatic update actions on a verified available manifest and no metadata error; `ResolveReleaseNotesForSmokeTest` exposes entire publisher notes without forcing multiline text into a clipped status label. On metadata failure, a fresh error-only snapshot prevents a stale available-update action; on installer failure, an explicit inline error and badge persist alongside the existing error dialog. `UpdateMirrorSmokeTest` covers these state contracts. No manifest schema, mirror choice, approved URL, download hash/signature, updater payload or compatibility asset changes.


## Fresh-install quick-access guidance (3.5.59)

`SettingsModule.IsFreshInstallation` is resolved before `AppSettings.Load` creates a new settings file. The decision requires no primary settings, no recovery settings and no legacy FACM settings; migrations and restored installations do not receive first-use UI. After shell initialization, `Program` opts `MainForm` into one initial lightweight introduction. `MainForm.HandleShown` schedules the existing `CompactMenuForm` launcher to open once, only if the shell is not in a suppressed gameflow episode or cleanup startup. `DesktopLauncherEnhancer` inserts a short native card above its existing four primary shortcut tiles, while shifting launcher/footer geometry together and preserving the floating-ball-first process entry, tray recovery and contextual launch routes. The card has two explicit choices: open the already-owned workbench or dismiss, which returns the launcher to its normal dimensions. An optional '使用指南' entry in the existing '设置' popup lets users reopen the same card later; no extra window, network request, custom persisted preference, new League observer or notification timer is introduced. The shared `UiTextKeys`/`UiTextCatalog` define all new public copy, and `ShellUxSmokeTest` proves fresh-vs-migrated eligibility and context/non-context layout bounds.


## Tray and legacy launcher entry semantics (3.5.60)

The compact desktop launcher remains the primary floating-ball entry; a ball click intentionally **toggles** its existing panel. By contrast, the tray's **Open control center** item and tray icon double-click now call `MainForm.EnsureMenuOpenAndActive` so an already-open panel is surfaced rather than unexpectedly dismissed. The tray's existing **More** group now exposes the same on-demand `使用指南` card as the launcher Settings popup via `MainForm.OpenGettingStarted`. The old compact League button directly invokes the typed `LeagueHubUiBridge.RequestOpen(owner, string.Empty)` path. `ShellMenuGroups.FindGroup` is now a pure menu lookup; the retired League dropdown returns null without indirectly scheduling a Hub window. Both active and legacy surfaces still target the single nine-route `LeagueHubForm`, with the existing modal lifecycle and nonactivating in-game companion unchanged.

## Akari 1.5.1 champion loadout parity candidate (Draft #357)

`LeagueChampionSpellPresets` and `LeagueChampionRunePresets` own independent bounded, mode-keyed catalogs; each can supply a ranked-default fallback. `LeagueBuildApplyForm` captures live LCU spell slots and all nine rune perk IDs through the existing `LeagueBuildApplyService`, without writes during capture. `LeagueAutoApplyController` merges the saved halves into a single plan, one stabilized one-shot decision and one already-existing ChampSelect-only two-second observation lifecycle. This implementation does not create a new background worker, change the 56px floating orb or alter the approved compact/secondary window geometry. For runes the existing apply service creates or reuses only application-owned pages; it rejects unsafe capacity. Local recovery, portable/cloud preferences and deterministic smoke assertions cover persistence. Tencent gameplay acceptance and real CPU/RAM measurement are intentionally deferred to the owner's final consolidated test.

## Akari 1.5.1 honor policies (Draft #357)

The existing `LeaguePostGameAutomationController` remains the only postgame owner. Its opt-in auto-honor action allocates up to the ballot's available votes to distinct eligible players according to `LeagueHonorStrategy` (party preference, party-only, any ally, no vote or ally/opponent), using one conditional read of Akari's end-of-game lobby-party endpoint when the choice depends on party membership. All writes still flow through `ILeaguePostGameWriteApi`: the primary Honor V2 path waits for target-specific readback **between votes**; the legacy fallback is selected only before a successful V2 vote and submits the ballot **once after the eligible honors**. An unverified V2 result blocks the rest of the batch. The native League Efficiency form uses an inline combo box in the existing honor row; local, cloud and portable settings store the same bounded strategy. Unknown settings normalize to party-preferred and automatic honor remains disabled by default. Live regional multi-vote and route acceptance remain unverified.

## Akari 1.5.1 login-time signature restore (Draft #357)

`LeagueLoginStatusRestoreController` belongs to `LeagueEfficiencyModule` and reuses its authoritative `GameflowStateChanged` subscription. Its opt-in configuration is stored by the existing `SettingsModule`, including INI/recovery, cloud and portable save/restore; the scrollable Quick Tools form keeps unsaved text drafts across asynchronous external preference refreshes. While connected and enabled, it tries `LeaguePresenceService.ReadAsync` at bounded intervals until chat-me exists, waits two seconds and rereads the status, then calls `ApplyStatusMessageIfUnchangedAsync` only if the message was not manually changed during that settle window. The existing presence writer sends a single user-authorized full presence PUT and verifies two post-write snapshots. The whole attempt is guarded by a generation token, cancels on disconnect or setting change, and never repeatedly rewrites a client override within one episode. No additional always-on worker or chat event WebSocket was introduced. This covers Akari's login-time signature action, not its login-time displayed-rank option or incoming-message autoreply.

## Akari 1.5.1 ARAM side notification (Draft #357)

`LeagueAramTeamSideController` is owned by `LeagueEfficiencyModule` and consumes its existing cloned Gameflow snapshots. It starts bounded, cancellable LCU reads only for enabled ChampSelect, with no independent polling timer; its first successful/uncertain chat submission exhausts the current episode until the phase exits. It independently checks `GET /lol-gameflow/v1/session` for `ARAM` or `KIWI`, `GET /lol-champ-select/v1/session` for an eligible bench-enabled local team `1` or `2`, and `GET /lol-chat/v1/conversations` for a unique safe `championSelect` conversation. All three are revalidated before a single POST. `ILeagueChampSelectSideWriteApi` is a narrow typed capability on the already-shared authenticated matchmaking transport, with local `celebration` or team-visible `chat` JSON. Settings are explicit, disabled by default, and restored through the existing cloud/INI infrastructure. Dynamic player identifiers, conversations and chat response bodies are not logged. Regional live semantics and UI scaling still need the consolidated owner test.


## Optional registered GGman account (Issue #313, released in 3.5.61)

`GgmanAccountForm` is an optional modal from `LeaguePersonalStatsForm` (“我的 GGman”). It uses the dedicated `GgmanEmailAuthClient` over the same CloudBase HTTPS gateway but does not pass credential-bearing sessions to the existing anonymous `CloudBaseClient`. Email flow is explicit: send → optional CloudBase `captcha_required` with bounded image/verify native modal and one `x-captcha-token` retry → verify six-digit OTP → CloudBase sign-in or sign-up → obtain registered subject UID. `GgmanAccountSession` stores a registered identity only in process memory, distinct from `CloudIdentityStore`'s anonymous `device_id`. Logout calls CloudBase signout and always clears local session. No new runtime pollers, server secrets, auth tables, persistent token files, or changes to League Gameflow/LCU session ownership. Existing anonymous device records, local personal stats and GGman preference sync intentionally do not migrate or merge. Production deployment occurred in 3.5.61 after owner-verified email sign-in; two-device UID, provider CAPTCHA challenge and logout revocation remain post-release acceptance items. See `docs/GGMAN-ACCOUNT-AUTH.md`.

## Optional LCU private-chat event owner (2026-10-26)

`LeagueEfficiencyModule` owns one `LeagueAutoReplyController` which also dispatches direct presence events to the existing offline-lock controller. Explicitly enabled non-empty replies or the separate offline-lock switch acquire one shared loopback TLS/WAMP stream; existing Gameflow observations start/recover/cancel it. After subscription, offline locking seeds its baseline with one presence GET, then consumes events instead of sampling presence on every Gameflow tick. The stream validates the HTTP WebSocket upgrade, buffers at most 64 KiB per event, drains oversized unrelated events, and dispatches sequentially for bounded backpressure. Certificate handling is scoped to that TLS stream for net48 compatibility. No new HttpClient pool, permanent polling task or dedicated OS thread is introduced. The private writer reuses the existing matchmaking pool while requiring the originating session and a safe URI segment. Reply delivery is submitted/unverified rather than inferred from status alone. Both settings off means no event connection, session discovery or message reads by this owner.

## Native quick messages (Akari 1.5.1 Draft #357)

`LeagueQuickMessageForm` belongs to the existing Quick Tools window, holds four editable user-initiated slots, shortcut capture through `LeagueHotkeyCaptureDialog`, explicit cancellation shortcut and per-line interval. `LeagueEfficiencyModule` owns settings, the existing `LeagueNativeHotkeyService` action IDs and one cancelable `LeagueInGameMessageSender`. During connected Lobby/ChampSelect, an on-demand `LeagueQuickMessageSender` resolves one matching `championSelect`/`customGame` conversation, rechecks phase/session, and delegates one `chat` POST to the pooled `LeagueMatchmakingWriteApiClient` with a session-match fence. During connected InProgress, a saved-message shortcut uses Win32 `SendInput` with foreground League-process, modifier-release and Gameflow checks at each step; phase departure/cancel/replacement/disposal abort the remaining text. Fixed texts, shortcuts and interval persist through INI/recovery/cloud/portable paths. No additional permanent worker, authenticated transport or Gameflow polling loop is added. Dynamic player-data-generated rating/jungle/premade messages remain mandatory parity work.

## Advanced history game-result evidence (Draft #357)

`LeaguePlayerDataService.ParseParticipantMatch` derives a nullable `WinResult` and `IsSurrender` from already-fetched match/participant fields, respecting Akari's abort → remake → early surrender → win/loss precedence. It also carries `GameType`. This evidence is projected into self and independently cloned roster snapshots. `LeagueAdvancedMatchHistoryFilter` uses tri-state evaluation for outcome-specific selectors and a fixed, read-only PvE queue set; missing result/surrender/game-type evidence stays unknown through NOT. Game-category predicates use root match context even inside participant quantifiers. The native expression editor exposes no-value kinds without changing networking, cache ownership or timers. Real-region response validation remains pending.

## Player history collection ownership (Draft #357)

`LeaguePlayerForm` and `LeagueRemotePlayerHistoryForm` each own one explicit, cancelable collection operation and their transient settings/result state. The shared native modal snapshots an active simple or advanced predicate; `LeaguePlayerDataService.CollectMatchesAsync` scans successive LCU windows under the **same** Player request semaphore, with a 12-second per-window deadline and two current-PUUID checks. For a remote target, the verified signed-in PUUID fences requests while an independently verified target PUUID supplies the history route and parser identity. Results are detached bounded `LeaguePlayerMatchPage` instances for the invoking window only, not the 45-second fast-history cache; stopping preserves completed windows, identity replacement discards them, and normal refresh/page reload restores the previous fast-path behavior. Filter updates recompute the in-memory rows locally. There is no new Gameflow subscription, session owner, timer, persistence or long-lived network connection. Current/self and explicitly selected remote LCU scans are present as source candidates; cross-region SGP collection remains open.
## 2026-11-08 — Workspace shards and warm WebView2 lifetime (candidate)

`FacmHost`/`IFacmModule` already provide dependency-ordered initialization, rollback,
timing and reverse disposal for the native GGman Core. UI modularity now builds on
that owner rather than adding another process or LCU monitor.
`UnifiedWorkspaceShardCatalog` registers `IUnifiedWorkspaceShard` definitions; each
definition owns its stable route, bounded WebView2 commands, page activation,
post-handshake refresh and route-exit cancellation. The current 23 routes all
have registered shards: Player/history, Mayhem/recommendation, live/bench,
dashboard/respawn, presence/profile customization, profile/repair, automation
settings, appearance/pets, cleanup, cloud and signed updates. Domain-specific
implementations live in separate `UnifiedWorkspace*Shards.cs` files. The navigation
allowlist delegates entirely to the catalog, and the unified form dispatches
feature commands only when their registered route is active. `CancelOutside` preserves shared history
while moving from basic to advanced Player, but cancels stale page reads, cross-region
details, recommendation applies, and live-bench work on other transitions and exit.
New UI features require a shard implementation and one registry entry; they do not
add another centralized routing branch. Backend state/writes continue to flow through
existing session-scoped `FacmHost` modules and allowlisted bridges. Previously
centralized dashboard, history/live, presence, repair, automation and appearance
adapters are now grouped into seven domain `UnifiedWorkspace*Page(s).cs` partials;
their page-owned cancellation sources and generation counters are colocated with
those methods. These remain one `UnifiedWorkspaceForm` type, not independently instantiated
service processes. Actual business state retains the existing backend owners.

The next Draft #364 slice starts replacing partial-form adapters with independently
instantiated, per-workspace business adapters. The dashboard adapter owns summary
and advanced respawn reads, while the live adapter owns LCU/SGP live-detail
reads. Each has its own cancellation source, request generation, snapshot-to-HTML
JSON projection and route-guarded publish callback. The form's corresponding
partials only open pages, lazily construct adapters and pass the existing
`LeagueDashboardModule`/`LeagueLiveModule` owners through. Neither adapter refers
to `UnifiedWorkspaceForm`, creates a WebView2, subscribes to Gameflow nor owns
an authenticated transport. Respawn/live session fencing remains, and dashboard
summary reads now also discard a session replaced during their await.
Static shard definitions never hold per-window requests. Remaining Player,
recommendation, presence and settings partial-form logic awaits extraction.

The desktop workbench displays a native, skin-colored loading surface while the
one WebView2 initializes and navigates its embedded offline HTML. The page sends
`shell-ready` after two animation-frame callbacks, in addition to a successful
tracked NavigationId; only then does the host uncover the browser. The existing
20-second watchdog, browser-failure fallback and forced-update guard remain.
An ordinary ball/HTML dismissal hides the workbench, returns home and cancels
page-owned reads without destroying WebView2; reopening reuses the same renderer.
Exit, browser failure, active download, required update and cleanup keep their
original protected lifetimes. The separate ChampSelect companion remains owned
by `LeagueHubModule`, not the desktop shard registry.
The updates shard preserves the forced-update command allowlist, including when
the updater is presented while another route is still active. Destructive cleanup
keeps its preview token and in-progress guard; cloud account hooks remain shared
by the one desktop host rather than duplicated per page.

The following Draft #364 adapter slice adds five per-workbench components:
`UnifiedWorkspaceHistoryAdapter` (recent history reads and advanced-list handoff),
`UnifiedWorkspaceMayhemAdapter` (guide ranking and cancellable image enrichment),
`UnifiedWorkspaceRecommendationAdapter` (champion build read plus explicit
session-fenced apply), `UnifiedWorkspacePresenceAdapter` (presence reads and
conditional writes), and `UnifiedWorkspaceProfileAdapter` (local personal-stats
subscription and JSON projection). Their route-scoped publishers are injected
by the Form; none constructs WebView2 or a second backend owner. Shard definitions
remain shared and stateless. The Form's history, guide, presence and profile
partials are now thin integration facades. Advanced match detail, regional
history, selected-match extras and profile customization retain tightly shared
Form state and remain the next extraction boundary, not five completed domains.

The following Draft #364 extraction moves that remaining boundary out of the
Form. `UnifiedWorkspaceHistoryAdapter` now owns both the basic/advanced history
snapshot, session and list projection. `UnifiedWorkspaceHistoryDetailAdapter`
owns **one** per-window cancellation source and generation for both local and
cross-region match detail requests, including serialized team/participant
evidence and selected-detail handoff. `UnifiedWorkspaceRegionalHistoryAdapter`
owns SGP server selection, Riot ID search, remote match cache and region request
generation. `UnifiedWorkspaceHistoryExtrasAdapter` owns the selected detail,
timeline, radar and replay requests with a separate cancellation generation.
`UnifiedWorkspaceProfileCustomizationAdapter` owns the personal background,
crest, challenge-token, emote and seasonal-banner catalog/write operations,
including captured presence session and allowed skin IDs. Only narrow
navigation/dispatch facades remain in the matching Form partials. All adapters
are ordinary per-workbench C# objects; native backend services, the one WebView2,
ChampSelect popup and shard registry lifetimes are unchanged.

The next Draft #364 adapter slice makes the configuration routes independent
per-workbench components as well. `UnifiedWorkspaceQuickMessageAdapter` owns
quick-message settings, status projection and the one cancellable send request;
`UnifiedWorkspaceAdvancedToolsAdapter` owns the typed reply/invitation/ARAM/
signature/rank/offline/respawn setting operations. The shared
`UnifiedWorkspaceAutomationAdapter` owns postgame honor/return, champion pick/
ban with an independently cancellable champion catalog, and matchmaking
configuration. The existing strict request codecs remain unchanged and the
Form's methods are limited to navigation and delegating to those adapters.
WebView2 route and message publishers are injected, and the native
`LeagueEfficiencyModule` remains the only feature backend.

## 2026-12-01 — Draft-scoped loadout transaction fences (candidate)

The existing Build Apply and Item Set write owners retain their serialization gates and ownership checks. Prepared loadout plans carry observed game/selection identity; recommended/preset fingerprints include draft identity. Explicit and opt-in application re-read context before each rune create/update/select/retry and spell PATCH/retry, and after settled verification. Known finite timer expiry and GAME_STARTING veto writes; missing/infinite timers retain phase checks. Item Set rechecks immediately before atomic file commit and never executes after an upstream context block. No new timer, HTTP owner or dependency. Live Tencent and latest-head CI are acceptance items, not inferred from source review.
