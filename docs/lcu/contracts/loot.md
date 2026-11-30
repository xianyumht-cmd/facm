# Loot and inventory — Tencent 16.23

Member: `rcp-fe-lol-loot.js`. Evidence recorded in [playbook §5.2](../FEATURE-PLAYBOOK.md) and [ledger](../CAPABILITY-LEDGER.md); the complete member was reread through the pinned source-text JSONL in the subsequent 2026-11-29 development batch. [Historical route page](../source-index/recorded/rcp-fe-lol-loot.md).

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

## Newly reviewed source contracts and candidate behavior

| Operation | Source semantics | Source character locator |
|---|---|---|
| Key fragments | Exact recipeName MATERIAL_key_fragment_forge only; maximumCraftCount uses available count divided by slot quantity, decorated states fill for that maximum; craftCount comes from decorated quantity and is passed to craft. GGman candidate requires fixed one-slot deterministic definition, exact full count, no truncation, fresh matching balances and no overflow. | 139312, 141703–142437, 615865–616420, 618738, 151033–151600 |
| Random FORGE | Flexible crafter includes FORGE and supports output definitions without a specific display item, then reveals actual craft results. GGman candidate permits only explicit empty/table-only definitions, single request, concrete receipt items and exact count readback. LOOTTABLE is an existing GGman/schema marker, not a literal found in this FE. Mixed/malformed/unknown definitions remain preview-only. | 3110, 514205, 617156–617600, 618738, 547877–548300 |
| Rental | redeem_rental and redeem share the item redeemer and bodyless lootName request. Context menu uses lootId and entries actionType/enabled/essenceType/essenceQuantity. Duration favors rentalGames over rentalSeconds. FE displays redeemed playerLoot confirmation. Candidate checks unique enabled no-charge entry and explicit rental type/status/duration, consumes one item, requires ALREADY_RENTED plus identity/count and exact receipt; no claim of permanent ownership. | 3577, 149780, 245664–247500, 551785, 800430–800970, 813382–813495 |

All three are implementation candidates with new regression fixtures; actual Tencent catalog, menu, receipt and inventory status shapes remain subject to consolidated live verification. Other larger batches and remaining output variants are open. Do not equate source semantics or synthetic fixture success with production entitlement.

### Asset overview (explicit reward refresh)

Navigation 574000–574600 observes `/lol-inventory/v2/inventory/{inventoryType}` and tests `itemId` plus `ownershipType == OWNED`; existing GGman store ownership parsing already uses CHAMPION and CHAMPION_SKIN. TFT 592750–593250 names the RP wallet, Jade 176800–177900 reads dynamic wallet keys, and loot 794300–795000 / 802100–803000 selects the authoritative blue essence source. Candidate reuses these parsers for distinct permanently owned champion/skin counts, RP and configured blue essence, independently nullable on missing data. The existing explicit reward refresh reads four resources concurrently and only reads the blue wallet when configured; account/phase revalidation precedes publication. Display-only values are separate from mutation inventories, with no additional background polling or new storefront operation. Actual lobby inline placement and live verification remain open.

Asset overview now independently reads inventory ownership and wallet balances after an explicit refresh even when the loot inventory read fails. Partial data does not confirm the loot refresh, and the final account/phase fence still applies. A known zero balance is not a missing value.

### Read-only asset overview

An explicit asset overview uses the existing ownership, RP, blue essence, loot and mission readers without the loot refresh POST. Both presentation surfaces expose the same overview rows: distinct owned counts, known wallets, loot and mission statistics, and other observed CURRENCY inventory rows (blue essence excluded from duplicate display; no arbitrary currency aliases). Missing data remains unknown, zero remains zero, output is bounded, and session/phase verification precedes publication. No background requests are added. Actual League Client lobby placement remains open.

### Explicit counted new-mark clearing

Original loot 799800–800180 (`updateNewCountByCategory`, `updateNewLootItemStatus`) counts new inventory-map entries and sends DELETE `/lol-loot/v1/player-loot/{lootId}/new-notification` for a single item; the local optimistic null flag is not server confirmation. Candidate adds a counted explicit batch, stable lootId order, maximum eight positive-count known new marks per click; includes eligible rows beyond display limit. The same single-item DELETE is used, never an invented bulk route. Recheck exact batch identity/count/type/name before execution and each subsequent target against the latest account-fenced map; stop on changed or ambiguous state. Confirm only explicit false at matching count/identity, preserve unresolved fences and restore an explicitly rejected unchanged mark. No inventory consumption or new poller. Final complete presentation read and partial confirmed count. Exact-head CI and live verification pending.

Second-pass: single mark clearing now uses the same loot identity (ID/name/type/count) and rejection readback contract as batch. All verified full inventory reads reconcile pending flags; ordinary insight snapshots only project the fence. The final batch presentation rechecks already confirmed marks and reports a contradictory same-quantity new flag as unresolved. Mid-batch item changes stop further writes, with explicit new intent required. Pending mark count is visible; no new background requests.

### Mixed named/table forge candidate

Original flexible crafter 615865–618900 previews output and sends the selected craft count, then reveals the combined actual `added`/`redeemed` deltas (547877–548300). Extend the existing explicitly recognized table-marker parser to a well-formed mixed named/table definition (marker remains supplemental, not a literal in this FE). A single explicit request previews named quantities plus random result, validates at least the named quantity in concrete receipt identities (random results may add more of the same item), checks actual inventory and retains the spending fence on incomplete receipt. No table identity is treated as inventory or a guarantee of a particular random outcome. Invalid, duplicate or ambiguous output definitions remain non-writable. Exact upgrade receipt and deterministic craft checks stay unchanged. Actual mixed Tencent catalog/receipt still live-unverified.

Receipt second-pass: `lootId` and `lootName` must form an unambiguous mapping within the combined added/redeemed receipt. Repeated deltas for the same exact identity aggregate; a different ID sharing one name cannot satisfy a mixed named minimum. This applies to all receipt-driven recipe types.

### Complete loot inventory navigation

The original inventory map source (796000–796400, 802600–802750) supplies full holdings keyed by lootId. Candidate projects observed nonzero/unknown holdings into 500-row pages sorted by category/name/lootId, without changing map identity or mutation authority. Explicit navigation re-reads the same resources, preserves account/phase, clamps after shrink and does not send refresh POST. Fresh operation readback preserves page context. Full map remains available for counted marks and recipes; ambiguous counts continue to disable affected actions. Recipe inspection additionally revalidates name/type/count, not count alone.

Second-pass: pending mark records retain the observed name/type/count so a different item identity cannot reconcile the older request. Explicit HTTP rejection of craft, mass or redeem now re-reads current inventory under the same account/phase fence; rejection clears the spending fence only after matching unchanged inventory (entire positive inventory for craft/mass, exact item state for redeem). Contradictory exact deterministic deltas are reported as observed, while unresolved or receipt-driven contradictory changes retain the fence. No new mutation route or automatic retry.

### Complete recipe navigation

Original flexible-crafter recipe/slot state (140698–144500) and ordered slot submission (151033–151600) remain authoritative. The candidate scans all returned recipe IDs (existing parser bound) before projecting 100 definitions in original order; only the displayed page expands slot options. Any duplicate/invalid ID disables write authority across pages. Each page read and craft revalidates source item identity and count, exact fresh recipe and material selection; reordering cannot redirect stale ordinals. Native and Glass use revision-bound page actions. No new API or background read.

Second-pass: explicit inventory and recipe page navigation clears the page-local search, matching Native; ordinary mark actions preserve it. Pre-write balance comparison for recipe and mass operations now includes observed item identity, ownership, redemption state and rental flag, not just quantity. A changed selected source still reports an unresolved spend when a spending fence is present. Failed browser reward fixture at df1f9848 is tracked, with exact-head revalidation required.

### Scoped milestone directory and group authority

Re-read original loot offsets 141018–141400 (first recipe group), 590684–593000 (counter and whole group claim), 152002–152907 (COMPLETED claimProgress and claimedMilestones). Candidate retains a small direct catalog, projects large catalogs as group directories and unavailable-catalog fallback as observed item directories, then resolves selected item recipes and exact selected group. Directory and group detail pages are bounded at 500 rows; the complete selected group (up to 1,000 tiers) remains the claim authority even when a ready tier is on a different page. Only current source group membership, fresh matching ready set and same account/phase authorize a request; no new endpoint. Explicit rejection requires current unchanged ready set without matching terminal receipt; success requires exact receipt and counter. Return restores root page. Large fallback items are read on demand rather than fan-out across the entire list.

Second-pass: pending claim reconciliation requires the same selected tier reward fingerprints, not just IDs and terminal receipt; a bounded account/session settled-tier ledger prevents stale counter regressions from authorizing another whole-group write. A genuinely different ready tier remains independently eligible. Explicit rejection restores authority only after revalidating source membership and exact ready set. Unknown or changed definitions remain fenced. Single-item discovery reuses the observed item list.

Large directory parsing retains the existing 4 MiB catalog limit; small response parsers keep their 64 KiB limit. Large group directories skip unnecessary tier projections.

### Explicit collection ownership overview

Shared-components 1519600–1520500 defines the inventory type names and `/lol-inventory/v2/inventory` base, and 1613200–1615400 observes each type, filters `ownershipType == OWNED`, and deduplicates `itemId`. The explicit asset view now reads seven additional source-defined collection types (SUMMONER_ICON, EMOTE, WARD_SKIN, ACHIEVEMENT_TITLE, NEXUS_FINISHER, PORTRAIT, REGALIA_BANNER), in batches of at most four, using the existing owned-content parser. Missing or malformed per-type data remains unknown without suppressing other counts, while an observed empty collection is zero. Both Native and Glass use the same display rows. Ordinary loot refresh retains the existing basic asset reads only; no new storefront, purchase, pass, polling or entitlement modification. Final account/phase validation precedes publication. CI/live validation pending.
