# Objectives and missions — Tencent 16.23

Member: `rcp-fe-lol-objectives.js`. Recorded [playbook §5.3–5.4](../FEATURE-PLAYBOOK.md) and [ledger](../CAPABILITY-LEDGER.md); no independent reread in this bootstrap.

| Operation | Recorded contract | Source character locator |
|---|---|---|
| Objective groups | GET /lol-objectives/v1/objectives/lol; categories, groups, missions, time windows; progress.currentProgress / totalCount. | 84466–92700 |
| Single claim | PUT /lol-missions/v1/player/{missionId} with rewardGroups array; SELECT_REWARDS, sequence ordering and first nonempty rewardGroup; pending/completed not claimable. | 25464, 30838, 30700–31350 |
| Viewed | PUT /lol-missions/v1/player with missionIds and seriesIds; markMissionsViewed, not series selection. | 143309–143700 |
| Series selection / bulk rewards | Actual series selection and POST /lol-rewards/v1/select-bulk body, eligibility and receipts remain separate research targets. | Not established |

Distinguish visible mission states and confirmed rewards. HTTP success or route presence alone is not proof.
