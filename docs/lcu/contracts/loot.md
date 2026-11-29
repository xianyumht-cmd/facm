# Loot and inventory — Tencent 16.23

Member: `rcp-fe-lol-loot.js`. Evidence recorded in [playbook §5.2](../FEATURE-PLAYBOOK.md) and [ledger](../CAPABILITY-LEDGER.md); this bootstrap did not independently reread the member. [Historical route page](../source-index/recorded/rcp-fe-lol-loot.md).

| Operation | Recorded contract | Source character locator |
|---|---|---|
| Inventory | Official keyed player-loot-map; compatibility conversion uses lootId keys. Do not conflate lootId and lootName. | 796000–796400, 802600–802750 |
| Craft | Ordered selected lootIds array, repeat query parameter. Recipe slot array order, aggregate quantities when the same material occurs multiple times. | 140900–144500, 151033–151600; resetRecipeSlotStates, decoratedRecipeSlotStates, autofillSlots |
| Open | Single-open exceptions, otherwise at most 10 per original multi-open interaction. | 5450–6200, 643526–644500 |
| Receipt | added and redeemed represent reported deltas; auto-redemption receipt is not proof of permanent ownership. | 547877–548300 |
| Mass disenchant | POST /lol-loot/v1/craft/mass; array of recipeName, lootNames (inventory-map keys), repeat; enabled gate, category/config/recipe lookups and currency result. | 497770, 794220–794430, 805116–808500, 706300–707000 |
| Direct redeem | POST /lol-loot/v1/player-loot/{lootName}/redeem, bodyless; use item lootName, not map key. | 800901 |
| Milestone | Recipe lootMilestoneIds[0], counter lootMilestonesId/counterValue/readyToClaimMilestones; whole-group bodyless claim with COMPLETED + claimedMilestones. | 141018, 590684–593000, 152002–152907, 797005, 801076 |
| Blue essence | When currenciesUsingCapWallets contains CURRENCY_champion, use /lol-inventory/v1/wallet/lol_blue_essence field lol_blue_essence. | 794300–795000, 802100–803000 |
| Refresh / new mark | POST /lol-loot/v1/refresh; DELETE /lol-loot/v1/player-loot/{lootId}/new-notification. Exact inventory and flag readback are GGman verification rules. | Playbook §5.2; exact offsets not recorded here |

Open questions: forced-maximum key-fragment forge, exact discriminator and repeat rule (139312, 141703–142437); general random FORGE, larger batches and rental redemption. Recheck call chains, eligibility, receipts and ownership semantics. Do not claim verified from type names.
