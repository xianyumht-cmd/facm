# HLMD reviewed operation contracts

Read alongside the [source locator](../source-index/README.md), [feature playbook](../FEATURE-PLAYBOOK.md) and [capability ledger](../CAPABILITY-LEDGER.md). New findings must name the archive version, member, exact symbol or zero-based Unicode code-point offset, route/method, body, eligibility, response, readback, event/lifecycle and uncertainty. Historical prose coordinates require verification against the source before reuse. Source semantics, implementation CI and live Tencent behavior are separate evidence states.

The [accepted lobby-core review](lobby-core-review.md) is the durable source contract and development baseline for B1, B4, D4, I2, I3, I7 and I8. Use its verified anchors, historical boundaries and [consolidated field checklist](../WINDOWS-FIELD-VALIDATION.md).

| Domain | Entry |
|---|---|
| Loot, inventory and crafting | [loot](loot.md) |
| Objectives, missions and Kiwi progress rewards | [objectives](objectives.md) |
| Store and explicit purchases | [store](store.md) |
| Champion selection, rooms, social and postgame | [playbook sections 1–4](../FEATURE-PLAYBOOK.md), [open source re-audit](../CAPABILITY-LEDGER.md) |

Public pages contain summarized interface contracts and provenance, not reconstructed client JS. Preserve owner-retained product goals and explicit exclusions in the master plan.

## Actual client performance settings

See [UX settings](ux-settings.md) for the reviewed local schema, source offsets, explicit partial mutation and guard contract.

## Startup diagnostics

See [startup readiness](startup-readiness.md) for original navigation gates and bounded evidence projection.

## Client UX recovery (B10)

The [historical 16.23 experiment](../README.md) reports successful UX recovery after separate `kill-ux` and `launch-ux` commands, and a combined command that produced no restart. The original frontend archive contains no direct call site for those commands. Bodyless `POST /riotclient/launch-ux` applies when UX is absent and the authenticated LCU owner is the surviving backend. A unique UX on that backend is stopped by one bodyless `POST /riotclient/kill-ux`. After two absence observations, a fresh `None` or `Lobby` response and the original owner and process inventory gate one launch request. A replacement already observed twice completes the action directly. The pre-existing `POST /riotclient/kill-and-restart-ux` applies when the authenticated session points to the unique UX. All commands require the matching desktop scope and game-process absence. Two matching replacement observations use PID, executable name and creation time on the original backend. The transaction has a twelve-second deadline. A verified stop with incomplete recovery has its own outcome. Live Tencent route behavior, visible readiness, and renderer and whole-client crash recovery require further evidence.

The Windows repair view reads the Application log on demand for providers `Application Error` (1000) and `Application Hang` (1002), using the diagnostics ZIP's fixed executable and XML projection. It displays at most one latest matching record per backend, UX and renderer in a 15-minute window, including when LCU is offline. Event count and wall-clock budgets are shared with the export reader. The repair view shows component, category and time from the machine log. The separate current-desktop sample shows counts for the same three process families. Both sources preserve unknown state independently. Event-to-session correlation, root cause and field coverage remain separate acceptance items. The shared B10/B11 lifecycle gate covers the complete close or recover operation through readback.

## Matchmaking observation (C5)

Tencent 16.23 original `rcp-fe-lol-parties.js` offsets 202650–202850 bind `matchmakingSearch` to `/lol-matchmaking/v1/search` and lobby `matchmakingSearchState` to `/lol-lobby/v2/lobby/matchmaking/search-state`. Offsets 204128–205900 define `Searching` and `Found`, `isInQueue` as their OR, and low-priority flags from `lowPriorityData.penaltyTime`, `penaltyTimeRemaining`, and the independent `reason == QUEUE_DELAY` comparison; 198765 uses lobby `gameConfig.queueId`. GGman uses its existing read-only search duration projection, optional lobby queue identity when missing, and actual observed ReadyCheck/Found; no new write or user identity persistence. Search duration accuracy, CN identity availability and timer transitions require field verification. This is not a calibrated regional matchmaking model.

C2 follow-up: offset 186533 maps `currentPartyMembers` to `lobby.members` and 202924–204128 filters search-state errors by `penalizedSummonerId` in those members; longest known remaining penalty is derived from that filtered list. Scoped candidate checks stable party, queue, local member and member set around error retrieval. No user identities in projected result/logs; no assumption that absent/invalid fields prove eligibility.

## Service incident ticker (B7)

Original Tencent 16.23 `rcp-fe-lol-navigation.js`: offsets 1007406–1007536 bind `/lol-service-status` + `/v1/ticker-messages`; 1149610–1151800 observe that exact route, rank `info`, `warn`, `error` by weight, and keep local shutdown notifications separate. Offsets 1028000–1032000 render incident `heading` and `message`; 1029792–1030009 observe `/lol-service-status/v1/lcu-status` for `humanReadableUrl` only. Exported historical endpoints use `/v1/ticker/messages` and `/v1/lcu/status`; do not silently substitute those for actual source binding. GGman candidate performs one bounded read-only GET of the source ticker route per explicit applicable insight, counts recognized severities and unknown rows, and displays at most two bounded plain-text labels, each with its own reported severity. Identical text is shown once at the highest observed severity without changing row counts. Empty array means no reported notices, not regional service health. Source-derived binding does not establish live Tencent GET support, regional coverage, maintenance timing, population or latency.

Navigation offsets 1143508–1143660 bind `/lol-shutdown/v1/notification`; offsets 1145476–1145930 treat the default or case-insensitive `PlatformMaintenance` reason as a maintenance notice. Positive `countdown` produces a warning and zero/negative produces the elapsed branch. GGman displays the branch and observation timestamp alongside the independently read ticker. It accepts finite JSON numbers and keeps other reasons, absent notification values and malformed values out of the maintenance display. The warning consumer establishes the sign check. The separate status ticker in the same member (decoded 1150530–1150680) formats countdown below 60 as seconds and otherwise divides by 60 for minutes. GGman shows finite positive seconds rounded up at the read time only. It does not run a local countdown or infer regional scope or an absolute maintenance schedule. Both reads use bounded response sizes and failures leave the shared session available for other reads.

Queue timing re-audit: original `rcp-fe-lol-parties.js` offsets 1541167–1541470 read numeric `timeInQueue` and `estimatedQueueTime`, then use the existing seconds formatter for the official elapsed/estimate display. Offset 1540600 context skips explicit Error search updates. This confirms the primary timing fields; GGman retains its documented legacy flag/alternate estimate compatibility. Targeted lexical scan of all 19 parts found no queried population-field name; that is not evidence that every possible source or schema lacks population.

## Ready-check reminders (C3)

Original Tencent 16.23 `rcp-fe-lol-navigation.js` offsets 1136921–1138358 observe `/lol-matchmaking/v1/ready-check` and `/lol-gameflow/v1/session`, derive state, player response (`None`, `Accepted`, `Declined`) and `suppressUx`; absent data suppresses the original UI. The original component at 1032000–1035500 plays notification audio at intro. GGman read-only candidate requires canonical ReadyCheck and positive `InProgress` / `None` (state spelling also in existing matchmaking fixtures); unknown/malformed, suppressed and final evidence do not alert. A monotonic one-second budget begins at the ready-check GET and also covers queued UI delivery; it does not assume an upstream countdown unit. No changes to automatic acceptance or original LCU state. Direct GET availability, timer semantics and notification latency on the live Tencent client remain to be verified; optional phone delivery is not implemented.

## Lobby window commands (C4)

Original Tencent 16.23 navigation source offsets 466309–466430 check windowMinimized and call internal Window.Show; offset 469400–469435 invokes Window.Minimize from the native client header. These are internal client bridge calls, not a verified authorized external API or tray-hide mechanism. GGman retains its existing Win32 identity-scoped nonactivating minimize/restore owner and explicit tray recovery. No invocation of the client-internal bridge, hidden-window enumeration, or speculative LCU write.

C4 optional tray-mode follow-up: Windows Shell [ITaskbarList](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-itaskbarlist), [DeleteTab](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-itaskbarlist-deletetab), and [AddTab](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-itaskbarlist-addtab) provide a documented taskbar-item mechanism distinct from internal Riot window commands. HRESULT success is not an independent visual readback. GGman candidate operates only on its already observed unique minimized RCLIENT identity, journals recovery before requesting deletion, and restores through the same identity. No actual HWND hiding; live Windows validation required.


## Saved lobby display placement (B12)

[EnumDisplayDevicesW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumdisplaydevicesw) with EDD_GET_DEVICE_INTERFACE_NAME links an active GDI monitor to its Windows monitor interface. When exactly one active monitor is observable, GGman saves a digest of that interface in the existing device field, not the raw interface name. The match survives GDI renumbering while the same Windows interface exists. Restore refuses missing or nonunique matches and rechecks the selected target before moving the window. Legacy device-name records are still readable. This is not a hardware serial and does not promise identity across a new port, driver, remote desktop or reinstall. Live hotplug, DPI and CEF behavior remain field checks.

## Champ Select timer (D5)

Original Tencent 16.23 rcp-fe-lol-champ-select.js offsets 104886–105127 compute timeRemainingInMs from adjustedTimeLeftInPhase and internalNowInEpochMs, subtracting current wall-clock age and clamping at zero; when source epoch is absent the original returns adjustedTimeLeftInPhase. Offsets 609829–610327 play phase/action-dependent local tick sounds. GGman display candidate validates epoch and duration, uses a bounded monotonic sample for tenths, falls back to static whole seconds without epoch, and expires after three seconds without a fresh read. The display never authorizes a mutation; existing raw timer and action contracts are unchanged. Voice and live timing remain open.


D5 voice uses existing precise display samples and explicit local threshold preferences, not additional LCU reads. Original client sound threshold logic is evidence for the reminder context, not a TTS API. Speech uses installed Windows voices; no cloud speech. Threshold crossings are bounded and deduplicated by observed draft and timer phase; missed thresholds are not replayed. Live audio and same-phase action-cycle coverage remain unverified.


D5 action-set source: original champ-select JS offsets 162000–164176 selects the first nonempty set not entirely completed, then filters active incomplete members; currentPhaseHasActions recognizes BAN_PICK and specific finalization ceremonies. The candidate uses the ordered prefix of action ID sets and strict completion evidence for BAN_PICK only. A compatible fallback that omits the timer may keep voice eligibility only when that response independently confirms the same BAN_PICK action set. It keeps the original sample timestamp, adds no timer deadline for actions, and does not infer FINALIZATION from an omitted timer. Partial simultaneous-set completion does not rearm; later set must prove earlier prefix and a fresh countdown. No mutation authority. Finalization-specific ceremony timing and actual client behavior remain open.


Owner clarification 2026-12-01: C3 phone delivery is excluded; retain local desktop ready-check channels. The prior phone-delivery open item is superseded, not a new matrix exclusion.


## Champ Select mute (D6)

Original Tencent 16.23 rcp-fe-lol-champ-select.js offsets 501700–502450 summoner-overlay toggleMute POSTs /lol-champ-select/v1/toggle-player-muted with summonerId, puuid, obfuscatedSummonerId and obfuscatedPuuid; it uses one isMuted property and no emote-specific request field. Original /lol-champ-select/v1/session binding occurs at offsets 44537 and 489989. Keep the historically verified legacy toggle route even for TeamBuilder; use fresh current muted-players evidence, clicked draft/owner and same read route for each bounded explicit operation; unidentified slots do not permit a speculative toggle. No independent emote mute contract established by this source. Do not claim all chat/voice/emotes muted or synthesize hidden identity.


D6 independent emote evidence: original rcp-fe-lol-settings.js offsets 103143 and 103509 describe in-game HUD EmotePopupUIDisplayMode (on/mute sound/off) and HideEnemySummonerEmotes. These are distinct global game preferences, not fields of the champion-select toggle. No verified authorized per-selection emote mutation/readback or source-backed persistence contract established here; no changes to game files or game process. Exact tuple comparison plus same-field alias ambiguity prevents toggling a possibly already-muted identity. Do not equate these settings with player-specific selection mute.

## Game launch observation and reconnect (E2)

Tencent 16.23 `rcp-fe-lol-navigation.js` offsets 1450490 and 1454150–1455610 bind `/lol-gameflow`, submit a bodyless `POST /lol-gameflow/v1/reconnect` and read `/v1/session` for the game ID and phase. At 1460900–1461120 and 1462440–1463000 the navigation owner observes `/patcher/v1/product-state` and `/lol-gameflow/v1/session`; `FailedToLaunch` and `Reconnect` select the reconnect surface unless a patcher row reports `action: Repairing` (1463765). `GameStart` selects the game-started presentation. GGman requires fresh same-phase, same positive game ID and same local session on both sides of the patcher check for manual and opt-in automatic reconnect. Automatic reconnect retains its bounded delayed Reconnect-only attempt. Unavailable evidence or an active repair prevents dispatch. The scoped transport records a response without consuming an unbounded body. Subsequent `InProgress` is separate phase evidence. Actual playable recovery and 16.23 patcher payload compatibility remain Windows/Tencent field checks.

## Loading matchup evidence (E3)

Navigation offsets 1460900–1461120 and 1462440–1463000 establish the `/lol-gameflow/v1/session` loading window. Champ-select offset 100918 uses assigned-position evidence in the draft, while postgame offsets 355046–355170 treat selected position as separate from detected position. Neither source guarantees positions in every live Gameflow roster. The existing FACM Gameflow reader supplies explicit `gameData.teamOne/teamTwo` selected positions when present. GGman uses only an authenticated local row and one opponent explicitly reporting that position for ranked solo/flex. OP.GG Global sample and version are independently labelled. No inference from unreported roles, champion defaults or private opponent identity. The existing one-shot prefetch may wait up to one second for a competing Advisor refresh, then rechecks the loading window and session. It does not retry or fetch once that window ends. Actual coverage depends on the 16.23 Tencent payload and the provider supplying a sample for that champion pair.

## Postgame scoreboard and vote pool (G3/G5)

Tencent 16.23 `rcp-fe-lol-postgame.js` offsets 494990–496880 use `votePool.votes - honoredPlayers.length`; at 497842–499890 the ceremony submits deliberate partial ballots through `submitBallot`. Offsets 176350–176643 show the bodyless `POST /lol-honor/v1/ballot` and direct honor route. FACM retains its verified V2 and legacy transports, limits selections using the observed ballot and verifies completion by observing the phase. The flat `numVotes` compatibility field is treated as remaining votes. Offsets 374770–377350 distinguish scoreboard play-again and the fallback `POST /lol-end-of-game/v1/state/dismiss-stats`. FACM requires a positively unsupported play-again response, the same observed positive game ID, an eligible scoreboard phase, and settled honor before attempting the fallback. Receipt success alone does not certify lobby or dismissal.

## Ranked settlement and rating-trend evidence (G2)

`rcp-fe-lol-postgame.js` 16.23 binds `/lol-ranked/v1/current-lp-change-notification`, ranked stats and the end-of-game block at decoded offsets 158550–160250. Offsets 97650–99460 read the notice game ID, LP total and delta, promotion state, compensation and AFK/placement fields. Offsets 105800–109150 distinguish ordinary points, promotions/demotions, placement series and skipped updates. The local team is selected by `isPlayerTeam`, with `isWinningTeam` used for the displayed result. FACM joins positive game ID, ranked queue, owner and verified account, retains official LP as its own value, and keeps the descriptive estimate scoped to ordinary settlements. The extracted client exposes no official hidden-rating conversion.

## Local conversation archive (H1)

Tencent 16.23 `rcp-fe-lol-social.js` decoded offsets 173000–173430 and 1257550–1258220 close or unobserve the selected conversation's encoded messages resource as the conversation and UI retire. Offsets 1263090–1263570 show the ordinary chat message fields and posting resource. The archive consumes only a fresh, authenticated read of that conversation's existing message list with the current identity and phase still verified. The explicit archive, search, export and delete commands affect local application data. The source observations do not establish user-visible message-recall or deletion semantics for H2.

## Friend roster browsing and details (B5/B6)

Tencent 16.23 `rcp-fe-lol-social.js` offsets 179660–182900 and 1279900–1281160 establish the availability order and roster presentation. At 1282210–1282510 the original search uses name, note and Riot ID. Offsets 1101680–1102010 and 1102380–1102940 bind level and reported tier/division/queue. Offsets 1104900–1107100 and 1107080–1109500 establish party visibility, game status, mode, queue and numeric map; champion ID appears at 1143195–1143300. The party visibility codes are at 1118318. GGman keeps missing presence unknown and uses local substring search. Native and Glass friend selectors show the same localized activity or availability cue without changing the searchable identity/notes or command indices. Detailed game fields still require selection. The source's `lol.timeStamp` describes game start, so it provides no verified online-duration ordering. Observed party type is presentation evidence; joining uses the existing separate eligibility checks.

The native per-friend `DELETE /lol-chat/v1/friends/{id}` appears at offsets 181660–181747. GGman's explicit batch sends at most eight serial calls through that verified single-friend operation, checking current owner, exact target identity and observed roster absence after each. It stops after an unconfirmed step. There is no inferred bulk route.

## Friend presence reminders (H4)

Tencent 16.23 `rcp-fe-lol-social.js` decoded offsets 179660–180570 establish the friends resource, presence sort values and presentation normalization. The event inventory identifies `OnJsonApiEvent_lol-chat_v1_friends` for `/lol-chat/v1/friends`. The shared aggregate event serves as an invalidation, and GGman confirms a freshly read roster scoped to the same client and signed-in account. Explicit offline is distinct from missing or ambiguous roster evidence. Initial snapshots, reconnects, subscription edits and explicit account create/delete events establish a fresh baseline. A roster read or queued alert from before that boundary is discarded. An ordinary self-presence update still verifies the signed-in account without dropping a valid baseline. Actual Tencent event delivery remains unverified.

## Private auto-reply safety (H6)

Tencent 16.23 `rcp-fe-lol-social.js` decoded offsets 176700–177030 and 1263090–1263570 show the private chat message fields, including explicit false `isHistorical`, and the encoded conversation messages resource. GGman requires positive live create evidence and a verified private conversation. A local rolling attempt budget and account-bound replay state constrain its existing configurable reply. This path provides no evidence of a League Client-wide keyword filter.

Tencent 16.23 `rcp-fe-lol-settings.js` offsets 49700–50130, 50400–51200 and 51900–52340 distinguish the built-in language filter from custom terms: account `lol-chat.chatFilterDisabled`, regional `LcuSocial.ForceChatFilter` and game preference `Chat.EnableChatFilter`. GGman keyword visibility is a local transcript projection over the displayed body, with no LCU settings writes. The verified native setting is a boolean; a supported native custom-keyword contract remains open.

## Group-filtered one-to-one friend chat (H5)

Tencent 16.23 `rcp-fe-lol-social.js` decoded offsets 1262130–1263020 use the friend ID as the key for an existing chat or `POST /lol-chat/v1/conversations` with `{id: String(friend.id), type: "chat"}`. At 532625 the participant resource and friend lookup bind the active conversation ID to a roster row. GGman also requires fresh account, group, block list and peer evidence from its existing reads. A create receipt alone does not open a composer or permit send. This observed route covers explicit one-to-one communication. Consent-based multi-recipient behavior remains open.

## Explicit League Client exit (B11)

Tencent 16.23 `rcp-fe-ember-libs.js` at decoded offset 1618384 issues a bodyless `POST /process-control/v1/process/quit` from the League patcher notification. The ProcessControl endpoint also appears in the recorded remoting schema. GGman scopes this command to the observed authenticated League owner when there is no observed game process, and checks the Windows lobby cohort independently. The implementation distinguishes receipt and process exit. The existing lobby-only close remains an explicit compatibility action for the original PID, process creation time and executable. Actual Tencent launcher restart and full close behavior still require field observation.

## Configured Windows crash dump folders (I9)

Windows Error Reporting documents `DumpFolder` under the machine LocalDumps registry key, with per-executable values overriding global values. GGman reads only the allowlisted League Client keys on explicit diagnostics export, accepts local-volume directories with valid paths and applies the existing age and minidump limits. Configured registry roots outside the supported scope and redirected paths produce sanitized status labels. A configured source that cannot be read or a matching dump that cannot be inspected prevents a complete scan. The summary distinguishes partial coverage, no usable source, a known missing folder and a bound-limited scan without exposing paths. [Microsoft WER LocalDumps documentation](https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps)

Windows SDK declarations define `MINIDUMP_SYSTEM_INFO`, `MINIDUMP_EXCEPTION_STREAM`, `MINIDUMP_THREAD_LIST`, and `MINIDUMP_MODULE`. The exported architecture refers to the recorded system architecture. Fault access uses documented operation values 0, 1 and 8. Fault thread evidence reports a unique match and in-file descriptor bounds, and module build evidence reports PE timestamp and image size for only a known module. Resolved function names and unwind frames require additional evidence. [Microsoft Windows SDK header](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/minidumpapiset.h)

## Explicit postgame player actions (G4)

Tencent 16.23 `rcp-fe-lol-postgame.js` offsets 163000–163215 identify Gameflow phase, game ID and custom-game evidence; 188375–188590 binds `/lol-player-report-sender/v1/reported-players/gameId/{gameId}` to a list of reported PUUIDs; 355580–356590 derives stock scoreboard action eligibility. At 191942–192208 the friend request is `POST /lol-chat/v2/friend-requests` with `{direction:"out",puuid}`. The block form at 193690–193810 sends `{summonerId}` to `POST /lol-chat/v1/blocked-players`. At 191255–191458 the stock unblock step chooses the matching PUUID's block record and deletes its URL-encoded ID. GGman exposes that step separately from requesting friendship.

`rcp-fe-lol-shared-components.js` offsets 922900–923170 construct the report body with `comment`, `gameId`, `categories`, `offenderSummonerId`, and `offenderPuuid`. Offsets 1464890–1465220 and 1465650–1465920 establish the actual `POST /lol-player-report-sender/v1/end-of-game-reports` route. The form accepts up to three categories and 255 comment characters, with team-voice gating at 919050–919690 and categories at 923660–925590. A submission is never inferred solely from an HTTP receipt. `LeaguePostgameSocialService` verifies local match/owner and fresh scoreboard identity, then observes the matching outgoing request/friend, block record, or reported PUUID. The current surfaces are GGman's postgame summary. Actual League Client inline placement and Tencent field acceptance remain open.

## Postgame team totals (G1)

Tencent 16.23 `rcp-fe-lol-postgame.js` offsets 4915–5265 define `TOTAL_DAMAGE_DEALT_TO_CHAMPIONS`, `GOLD_EARNED`, `MINIONS_KILLED` and `NEUTRAL_MINIONS_KILLED` as separate scoreboard statistics. The same enum defines TOTAL_DAMAGE_TAKEN at 5063 and VISION_SCORE at 5206; the controller uses VISION_SCORE in its category list at 349339. GGman compares damage, gold, combined CS, damage taken and vision totals per metric for verified two-team CLASSIC and ARAM matches. Damage taken and vision are separate optional lines and are not inferred from other metrics. Missing values suppress only the affected comparison. The existing Gameflow and scoreboard game-ID checks apply to this projection without additional reads. An actual League Client placement and additional metrics remain open.

## Current-match timeline and reference rating (G1)

Tencent 16.23 `rcp-fe-lol-match-history.js` offsets 88290–88640 pair `GET /lol-match-history/v1/games/{gameId}` with `GET /lol-match-history/v1/game-timelines/{gameId}`. Offsets 120620–122943 establish supported building/monster events and that the team on a destroyed building is its defending team. The objective labels are restricted to known values from offset 123188 and the existing timeline contracts. At 250797 the game-details source has `firstBloodKill`. For a legacy timeline this flag must identify one player in a verified same-game roster and agree with the timeline's first rival-player kill. An unknown or contradictory side retains the event without attribution.

`totalHeal` at 252188, `visionScore` at 24234, and the two minion fields at 22859 support the fields used by the existing pinned Akari single-match score. GGman shows a reference MVP only for the full same-match, same-account CLASSIC/ARAM roster with proven outcomes, combat, lane and jungle CS, damage, gold, healing and vision evidence. The compact review shows the highest score at displayed precision, individual component scores for a sole winner, or the scoring weights for a tie. Both reads are on demand, locally sourced, and independently bounded. Actual League Client inline placement and Tencent field behavior remain open.

## Live roster team labels and scores (F1)

Tencent 16.23 `rcp-fe-lol-navigation.js` at 1460890–1461160 observes the Gameflow session. The pinned Akari `src/shared/types/league-client/gameflow.ts` records `gameData.gameId`, `teamOne`, `teamTwo`, `puuid`, `summonerName`, and `summonerInternalName`. Its `src/shared/http-api-axios-helper/game-client/index.ts` and `src/shared/types/game-client/index.ts` establish `GET /liveclientdata/playerlist`, the Riot ID and legacy identity fields, `level`, `team`, and `scores.kills/deaths/assists/creepScore/wardScore`. GGman corroborates the current account and a second roster participant within the current Gameflow scope before showing scores. The loopback player list has no game ID. The actual Tencent payload and League Client placement still require field verification.

## Per-match capture triggers (F2)

The pinned Akari `src/shared/http-api-axios-helper/game-client/index.ts#getEventData` reads `GET /liveclientdata/eventdata`. The [published Rift sample](https://github.com/nelcolon/lol-vod-review/blob/main/packages/schema/fixtures/eventdata.sr-2026-01.json), blob `18d31dafb6fbd3fa9258830c54bb4ae305411cbb`, has an `Events` array with `EventID`, `EventTime` and `EventName`. It contains `GameStart`, `FirstBlood`, `Ace`, `BaronKill`, `DragonKill`, `HeraldKill`, `HordeKill` and `GameEnd`. Exact names select the supported trigger groups. GGman observes the root Gameflow session as the separate source of match and account ownership. Client-only foreground capture uses the Windows [PrintWindow contract](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow). Exact Tencent renderer capture and performance remain unverified.

## Arena postgame subteams (G1)

Tencent 16.23 `rcp-fe-lol-postgame.js` offsets 157510–158215 group the legacy eogStatsBlock roster by `stats.PLAYER_SUBTEAM` and sort by `stats.PLAYER_SUBTEAM_PLACEMENT`. At 161580–161700 the source observes `/lol-end-of-game/v1/gameclient-eog-stats-block`. Offsets 365300–365820 identify this as the alternate when the legacy block is unavailable. Offsets 367000–368660 map `statsBlock.players` using `PUUID`, `summonerId` or `playerId`, `subteamId`, `subteamStanding`, `damageDealtToChampions`, `goldEarned`, and combat counts. GGman requires a verified current CHERRY EndOfGame context for the alternate route and checks the game IDs present in the envelope and block. It pairs members using explicit source subteam IDs, reports consistent standings, and compares against the uniquely highest-placed other subteam. Tencent field acceptance remains open.

## Arena trio sizing and reference MVP (G1)

Tencent 16.23 `rcp-fe-lol-match-history.js` offsets 25240–25630 and 244760–244970 define `CHERRY_SIZE_3_QUEUES` as 1740, 1750, 1751, 1753, 1756, 1759, 1562 and 1565. Offsets 179950–180740 read participant-level `playerSubteamId` and `subteamPlacement`, and 245280–245390 and 285340–285480 use the same names in nested statistics. GGman verifies the queue against Gameflow and uses the source size in both legacy and game-client summaries. Where present, the two history forms must agree. The existing Akari scorer uses verified subteams and the explicit source `win` flags. No win is inferred from placement, and incomplete inputs suppress the score. Timeline attribution may use the matching roster's killer ID. In Arena that ID resolves a subteam, even when the event's faction team field represents another grouping.
