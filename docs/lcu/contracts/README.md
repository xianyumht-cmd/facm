# HLMD reviewed operation contracts

Read alongside the [source locator](../source-index/README.md), [feature playbook](../FEATURE-PLAYBOOK.md) and [capability ledger](../CAPABILITY-LEDGER.md). Distilled from existing research, not a new claim of direct source inspection. New findings must name the archive version, member, exact symbol or character offset, route/method, body, eligibility, response, readback, event/lifecycle and uncertainty. Source semantics, implementation CI and live Tencent behavior are separate evidence states.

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

## Matchmaking observation (C5)

Tencent 16.23 original `rcp-fe-lol-parties.js` offsets 202650–202850 bind `matchmakingSearch` to `/lol-matchmaking/v1/search` and lobby `matchmakingSearchState` to `/lol-lobby/v2/lobby/matchmaking/search-state`. Offsets 204128–205900 define `Searching` and `Found`, `isInQueue` as their OR, and low-priority flags from `lowPriorityData.penaltyTime`, `penaltyTimeRemaining`, and the independent `reason == QUEUE_DELAY` comparison; 198765 uses lobby `gameConfig.queueId`. GGman uses its existing read-only search duration projection, optional lobby queue identity when missing, and actual observed ReadyCheck/Found; no new write or user identity persistence. Search duration accuracy, CN identity availability and timer transitions require field verification. This is not a calibrated regional matchmaking model.

C2 follow-up: offset 186533 maps `currentPartyMembers` to `lobby.members` and 202924–204128 filters search-state errors by `penalizedSummonerId` in those members; longest known remaining penalty is derived from that filtered list. Scoped candidate checks stable party, queue, local member and member set around error retrieval. No user identities in projected result/logs; no assumption that absent/invalid fields prove eligibility.
