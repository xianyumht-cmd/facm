# Objectives, missions and progress rewards — Tencent 16.23

Directly reviewed pinned exact-source members: `rcp-fe-lol-objectives.js` (152,879 code points), `rcp-fe-lol-kiwi-hub.js` (85,942 code points), and shared-components slices. See [playbook §5.3–5.4](../FEATURE-PLAYBOOK.md) and [ledger](../CAPABILITY-LEDGER.md). All source offsets are zero-based Unicode code points.

| Operation | Source contract | Source locator |
|---|---|---|
| Objective groups | GET /lol-objectives/v1/objectives/lol; categories, groups, missions, time windows; progress.currentProgress / totalCount. | objectives 84466–92700 |
| Single claim | PUT /lol-missions/v1/player/{missionId} with rewardGroups array; SELECT_REWARDS, sequence ordering and first nonempty rewardGroup; pending/completed not claimable. | objectives 25464, 30838, 30700–31350 |
| Viewed batch | PUT /lol-missions/v1/player with missionIds containing new missions and batched viewed IDs, seriesIds empty; not reward claim or series selection. Candidate submits the complete eligible snapshot, validates fresh IDs/windows and reconciles each observed flag. | objectives 143309–143700, markMissionsViewed |
| Series opt-in | Observe GET /lol-missions/v1/series; PUT /lol-missions/v2/player/opt with option=OPT_IN and seriesId. The shared handler can display official confirmation before writing. | shared-components 825800–827000, 830537; missionsSeriesOpt |
| Generic grant selection | Observe /lol-rewards/v1/grants, retain PENDING_SELECTION with info.id/rewardGroupId and rewardGroup rewards; POST /lol-rewards/v1/grants/{grantId}/select forwards caller payload. | shared-components 832832–833226, addRewardsListeners |

Series eligibility and readback fields and generic grant selection strategy still need source/runtime evidence. The shared-components bridge alone is not an authorization to choose arbitrary groups.

### Explicit mission reward-group choice

TFT 609657–610480 (`isSelectable`, `updateRewardSelection`, `celebrate`) uses distinct rewardGroup values to determine selection, then sends the user's selected group as rewardGroups:[group] to PUT /lol-missions/v1/player/{missionId}. The objectives card uses its default first group; this source-confirmed alternative selection path uses the same API. Candidate projects each distinct nonempty group of SELECT_REWARDS as an explicit choice row with all its reward items and unconditional items, orders for presentation by sequence, fingerprints the complete reward list, and rechecks the exact mission/window/choice before one write. All options of one mission share the pending identity; batch viewed/counts deduplicate mission IDs. Nonselectable or pending/completed missions retain one row. No arbitrary ID, no auto-choice, no live claim. TFT 605389–605620 confirms series id/internalName resolution; 346062–346180 maps an event-config dailyLoginSeriesId to OPT_IN. Generic series opt-in eligibility/readback still not established.

## Kiwi Hub track-bound bulk selection

| Evidence | Source contract and locator |
|---|---|
| Static tracks | GET /lol-game-data/assets/v1/kiwi-hub.json; first root progressTrack.id and modesObjectiveGroupList.ModesObjectiveGroups[].displayData.progressTrack.id. `initStaticData` (about 74250–74950). |
| Track state | GET /lol-reward-track/register/{id} during source initialization, observe /lol-progression/v1/groups/{id}/instanceData counters[0].counterValue and /lol-reward-track/{id}/reward-track/items. `initObservedData` (75100–76050). |
| Groups and grants | GET /lol-rewards/v1/groups and /lol-rewards/v1/grants. Map group.id to rewards and grant.info.rewardGroupId to actual grant. Group title data in localizations.title. `initObservedData`, 54073–54480, 75241, 75371. |
| Gate | First rewardOptions entry's rewardGroupId, positive progressRequired <= counterValue, actual grant.info.status == PENDING_SELECTION and grant.rewardGroup.rewards; visible milestones have first thumbIconPath. Lock and prerequisite boon mapping use reached rewardOptions[].rewardItemId. `_updateProgressionMilestones`, `_unlockGroupsForReward`, `_getGroupMilestoneStatus`, `isGroupLocked` (78800–79020, 80280–83500). |
| Bulk request | POST /lol-rewards/v1/select-bulk with an array of {grantId: grant.info.id, rewardGroupId: first reward option's group, selections: grant.rewardGroup.rewards.map(id)} for claimable visible milestones of one track. `claimProgressionRewards` 78561–78820; `_convertMilestoneToGrantSelectionRequest` 80039–80200. |
| Readback | Source recomputes status from actual grants; no explicit bulk receipt interpretation in this member. Candidate compares exact selected identities to observed nonpending status, reports counts without asserting fulfillment/ownership, and fences unresolved identities. |

Candidate uses only source-discovered track IDs and matching group/grant reward identities, locks and prerequisite rules, explicit read/claim, both UI surfaces and bounded on-demand concurrency. No polling or arbitrary IDs. Limits (16 tracks, 128 grant groups and 1,024 reward IDs; batches are never silently truncated) are product guardrails, not claimed official limits. Actual Tencent catalog, terminal enum and receipt shapes remain live-unverified. Source semantics, CI and live validation are distinct.

### Series catalog and series-scoped mission counts

Shared-components 825800–827000 and 830537–830700 observes the series list and mission list by internal series name. TFT 605389–605620 resolves internalName to id. The candidate reads the catalog and on-demand scoped mission lists, validates distinct safe identities, shows observed title or internalName and total/completed counts in the existing mission presentation. No automatic opt-in, and these rows cannot authorize mission claim/viewed actions. The 16-series detail budget and four concurrent reads are product limits; larger catalogs are displayed without fan-out and marked limited. Participation eligibility/status and generic grant-selection strategy remain open.

### Independent pending grant catalog

Shared-components 832832–833226 observes `/lol-rewards/v1/grants`, filters `PENDING_SELECTION`, and projects group localizations and rewards. The candidate exposes pending grants outside known Kiwi track groups in the existing progress reward view; when track configuration is unavailable, observed grants remain visible without write authority. Track-bound selection rules are unchanged. Group title and reward names are taken from observed localizations, with bounded rows and explicit partial counts. No generic grant write is authorized until the caller's selection strategy is established. Series catalog reads also remain independent of the grouped objectives response.

### Configured TFT daily mission participation

TFT 593336 and 600062 observe `/lol-tft/v1/tft/events` and map `subNavTabs` to `eventsData`; the event component `_optInDailyLoginMissions` (346062–346180) takes `eventData.dailyLoginSeriesId`, resolves `internalName` through the series catalog (605389–605620), then sends PUT `/lol-missions/v2/player/opt` with `{option:"OPT_IN",seriesId}`. Candidate exposes an explicit click only for a matching currently observed daily series, preserves string/numeric ID wire type, revalidates the selected mapping and account/phase, and fences accepted or ambiguous requests within the current session/account. Source confirms request success, not a general authoritative enrollment state; after submission refresh catalog/scoped missions and label acceptance without claiming enrollment. Arbitrary other series and generic grant selection remain open. Both Native and Glass use the same service and revision-scoped row selection. No auto-enrollment or new poller.

### Series-scoped mission detail projection

The observed series-mission GET used by shared-components (830537–830700) is now consumed for individual mission titles, observed status, and legacy progress/reward projections already used by GGman for `/lol-missions/v1/missions`. The grouped objectives resource retains exclusive authority for claim/viewed writes. Scoped rows have a distinct identity and omit duplicate grouped missions; the full series count remains separate. The existing 16-series detail budget now reads the first bounded page rather than suppressing all details when more series exist; the 500-row presentation bound reports limited data. Missing or malformed scoped resources do not invent progress or authority.

### Targeted series details and grouped operation isolation

The shared-components series-scoped GET is available through an explicit selected series action, including catalog entries beyond the initial 16-series detail fan-out. Fresh series id/internalName/type are matched before the single scoped read; the selected catalog row plus up to 499 child rows are published after account/phase revalidation. Child rows never inherit grouped-objective write authority. Ordinary grouped claim/viewed operations re-read only grouped objectives before and after their writes, avoiding unrelated series/event calls and deadline contention. Existing full catalog refresh remains available. No new protocol or automatic mutation.

### Generic single-grant explicit selection

HLMD shared-components 832832–833226 forwards the caller's reward selection to POST `/lol-rewards/v1/grants/{grantId}/select` and observes pending grants. Kiwi 80039–80200 independently establishes grantId/rewardGroupId/selections identifiers. The supplemental public KebsCS/lcu-and-riotclient-api `lcu/swagger.json`, Git blob `4cc9e1d6f0c58fe5075f518207db3744623240e7` (not a Tencent live response), confirms the same single request DTO, `rewardStrategy` enum ALL/RANDOM/SELECTION, `selectionStrategyConfig.minSelectionsAllowed/maxSelectionsAllowed`, group active/child IDs, reward quantity and grant `selectedIds` plus PENDING_SELECTION/PENDING_FULFILLMENT/FULFILLED/FAILED. Candidate only enables explicit SELECTION groups with observed active flag, empty child groups, exact valid min/max and named positive-quantity options, matching independent `/groups` definition and empty selectedIds. Fully discovered Kiwi groups are excluded (no generic path around track locks); incomplete track discovery retains read-only display. Both UIs collect explicit bounded ordinals, revalidate current complete choice fingerprint and account/phase, send a single typed request, share the progress pending fence, and observe exact selected IDs plus authoritative status without claiming item ownership. Unknown/ambiguous status, random or nested groups, incomplete definitions remain non-writable. Tencent live response compatibility remains open. Series opt pre/post reads now reuse selected-series scope instead of unrelated series fan-out.
