# GGman UI integration and reachability ledger

Owner-approved 2026-12-03. Baseline v3.5.94, main 53ded3c0c0f030e83591342bcc9f7840eb77b102. Source, CI and Windows/Tencent field evidence are distinct. Existing product scope and eight HLMD exclusions remain unchanged.

## Baseline

23 registered routes; 267 static section buttons (excluding shell and generated controls), including 87 in efficiency and 55 in repair. Static route reachability from home: 7 one-step, 13 two-step, 3 three-step. All registered routes reachable statically; conditional controls and full functional parity not established. See [HLMD capability ledger](lcu/CAPABILITY-LEDGER.md).

## Execution queue

| ID | Priority | Source evidence and defect | Candidate / next acceptance |
|---|---|---|---|
| UI-01 | P0 | LeagueAutoSelectProfilesForm vs AutomationAdapter; misleading advanced-priority route | Candidate: structured inline advanced editor, mode/role, ordered lists, strategy/delay, intent, bench/trade/mastery and clipboard Akari transfer; explicit save and baseline fence. Uses the same throttled dynamic group catalog and cancels on exit; validates full typed draft and protects invalid/stale persisted config. Real Windows acceptance and exact-head CI pending. |
| UI-02 | P0 | LeaguePersonalStatsForm vs LocalProfileShard (refresh only) | Candidate ESC slice: root-local primary save/apply/automatic account-change application, Native/Glass shared owner; see [local ESC plan](LOCAL-ESC-SYNC-PLAN.md). CI and field acceptance pending. Account, privacy, ranking and text customization remain open. |
| UI-03 | P0 | CloudSyncShard lacks login command | Open: login/session prerequisite and local-only/conflict UX; provider availability separate. |
| UI-04 | P1 | LeaguePlayerForm, LeaguePlayerProfileDialog vs HistoryAdapter (100 loaded cap) | Open: time/multi-select filters, profile/rank/mastery/challenges; evaluate query limit separately from render limit. |
| UI-05 | P0 | LeagueHubModule dismissal after creation failure; no manual reopen | Candidate: Live page manual reopen through existing hub owner, positive ChampSelect/no-game guard, single existing surface, explicit close distinct from creation failure, one Native fallback on WebView2 creation failure. Runtime acceptance and CI pending. |
| UI-06 | P1 | LeagueFriendInvitationForm vs AdvancedToolsAdapter | Open: scheduled invitation configuration. |
| UI-07 | P1 | LeagueOngoingPlayerHistoryDialog; Akari source audit | Open: player-card navigation, advanced jungle analysis, existing service reuse. |
| UI-08 | P0 | More previously eight tiles | Candidate: searchable grouped index of all 23 existing routes; unchanged compact home; browser fixture pending. |
| UI-09 | P0 | EfficiencyShard/QuickToolsAdapter: room/social/chat/rewards nested | Open: distinct discoverable business pages preserving phase and write guards. |
| UI-10 | P1 | RepairShard / 55 buttons | Open: separate window, performance, settings, recovery groups. |
| UI-11 | P1 | Reward projection restricted to None/Lobby; hidden details | Open: visibility separate from eligibility and verified action results. |
| UI-12 | P1 | Browser and host contracts test individual behaviors | Candidate: all-route index, search, advanced editor order/save browser fixture and profile round-trip / malformed-input smoke; complete per-feature traceability still open. |

Maintain product feature -> source asset -> business owner -> Native / Glass -> route -> command -> verified result -> test -> release / field evidence. Preserve existing shared session, polling, cache and lifecycle ownership. No placeholder buttons or weakening authorization. Keep manual field acceptance separate from deterministic fixtures. Candidate changes do not count as production until signed publisher enables the manifest.

Next: UI-01 and UI-05, UI-02/UI-03, UI-09, UI-04/06/07/10/11/12. PR #374 remains separate.

Initial PR #376 Glass job 47048000482 failed at the former fixed 12-card count. Replaced that stale count with separate home=4 and More=23 unique-route checks; the no-subcaption constraint remains. Actual browser fixtures and build still must pass.

## Batch 1 release request

3.5.95 is requested as a nonforced signed release, scoped to UI-08, the advanced selection editor (UI-01), and companion recovery (UI-05). Publication is conditional on exact-head CI, review and the existing signed publisher; this request is not evidence of publication or real Windows/Tencent acceptance. Remaining tasks stay in this ledger. UI-02/UI-03 must preserve the default LocalOnlyMode and explicit cloud opt-in; do not enable cloud services implicitly to make an entry usable.

## 2026-12-03 — Approved sidebar V2

Owner approved V2: no brand header, persistent collapsible/searchable 37-entry navigation (23 existing Shards + 14 exact section destinations), and live session dashboard. Keep existing WebView2 host, skin, business contracts, cleanup and forced-update guards. First candidate commit implements sidebar and native size/route handshake. Home dashboard and validation are next; no release request until integrated.


## Sidebar V2 follow-through

The 14 section entries locate/read existing business UI; they do not imply separate Shards or full UI-09/11 completion. Other ledger tasks remain open. Verify both sizes, all routes, phase, theme, forced-update and cleanup fences.

V2 lifecycle review: same-route efficiency navigation cancels the old insight owner before re-entry; the shell resets prior subpage state. Navigation and sidebar resize are fenced during active cleanup or update install. Expanded shell has independent sidebar scroll and original page scroll; narrow view uses overlay, with compact shortcuts restored on collapse. Auto-pick rejects missing hero configuration using the existing settings owner.

PR #377 initial exact-head CI `7d8781d5`: Windows Build, UI Text, Mayhem passed; Glass job 144256912962 failed at the old visual-hierarchy smoke, which required the removed `status-home` markup and previous tile heights. V2 replaces that assertion with actual home structure, all 23 unique allowed primary routes, 14 unique allowed section destinations, four compact shortcuts and four persisted toggles, plus geometry regression at collapsed/expanded and DPI sizes. Existing functional, security, and navigation checks remain intact. New exact-head CI pending.
