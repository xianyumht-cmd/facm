# Store and team boost — Tencent 16.23

Reviewed exact 16.23 source text in `rcp-fe-lol-shared-components.js` and `rcp-fe-lol-jade.js`; offsets below are decoded character offsets. Historical [playbook §5.1 and §1.7](../FEATURE-PLAYBOOK.md). Team boost remains separate.

| Operation | Recorded contract | Remaining source review |
|---|---|---|
| Bulk purchases | POST /lol-shoppefront/v1/bulk-purchases; purchaseItems entries contain catalogEntryId, paymentOptions, quantity and storeId; purchaseTimeOut 10000. Poll /lol-shoppefront/v1/purchases/{token}; recorded overall timeout 12 seconds. | Exact catalog bindings, payment options, prices, ownership, eligibility, terminal status and readback. |
| Team boost | GET /lol-champ-select/v1/team-boost; POST /lol-champ-select/v1/team-boost/purchase; reported RP balance and allowBattleBoost gate. | Exact purchase request and result, price/availability refresh, current session and phase. |

Purchases require explicit user intent and verified current cost/eligibility. No arbitrary IDs or retry of ambiguous outcomes. Record exact member and character offsets on review. No production feature or live acceptance claimed here.

## Reviewed storefront catalog and purchase semantics

- Shared components 1618764–1620740: observe /lol-shoppefront/v1/stores/{shoppefrontId}, POST bodyless /lol-shoppefront/v1/store-digests, join catalogEntries and prerequisiteCatalogEntries by catalogEntryId. Store IDs include MYTHIC_SHOP, JADE_SHOP, JADE_BP and separate LOL_TRANSFER_SHOP. Category metadata 1616800–1618206.
- 1613379–1615350: wallet/{currency} keyed object; inventory/{type} rows with ownershipType OWNED and uuid matched to fulfillment.itemId. 1620931: velocity rule availableTokens. 1569280–1573991: limits and multiPurchase metadata. 1535000–1537500: parent skin/champion, bundle and custom validation.
- 1543157–1544000: first purchase unit payment key, payments[0].name/finalDelta, quantity=(fulfillment.delta or 1)*selected count; 1578113 supplies storeId. 1621121: bulk-purchases token followed by purchase observation and final GET, not a success response by itself. Jade 765660 onward uses separate quantity semantics and ownership cap, and 237886–238400 verifies BP token handling.

Candidate adds explicit on-demand directory for the first three stores only, price/balance/ownership/limit/expiry labels, bounded reads and local pagination/filter. Unknown or unsupported shapes are not treated as eligible. No spending path, purchase confirmation or real account acceptance claimed. Transfer store, team boost, complete prerequisites, purchase and receipt reconciliation remain open.

## First scoped purchase candidate

Shared-components 1609500–1611400 confirms localized generic item lookup at /lol-game-data-inventory/v1/items/contentIds/{itemId}, gipName, parentSkinId and bundleType. 1535000–1537500 confirms owned instance, prerequisite and extra validation. Candidate supports explicit single-entitlement Mythic offers for icons, emotes, wards and champions when the catalog has an empty prerequisite list, known limits, one purchase unit, quantity one, active expiry, no bundle, exact localized name and a known affordable payment option. Each payment key gets its own quote. Re-read exact offer, cost, current owned state, limits, wallet, account and phase before one typed POST; accept only a validated token and Success/Failure receipt. No replay on unknown outcome; successful receipt keeps the shared spending fence until ownership appears. Catalog refresh reconciles a known receipt even if the offer disappears. No persistent cross-restart transaction storage or real purchases performed. Other stores and product shapes remain required work, not removed scope.

## Source-linked skin/chroma prerequisite purchase candidate

Shared-components 1535000–1536400: itemId/1000 gives required champion content ID; parentSkinId is a numeric content ID, not an inventory UUID. 1613290–1615200 maps owned inventory separately by itemId and uuid. 1619463–1620400 links prerequisiteCatalogEntries by catalogEntryId; 1541723–1544000 includes unowned prerequisites, enumerates payment-key combinations and sums each currency. 1578113–1578400 applies the main catalog storeId to each subrequest. Candidate supports single-unit Mythic skin/chroma and explicit same-store direct prerequisite entitlements. It verifies numeric champion/parent ownership or a matching included entitlement, reads the linked item names, exposes a combined quote with per-item costs, rejects changed quotes, checks shared limits and aggregate balances, and sends all selected lines together. Missing parent without a linked offer stays unavailable (official disclaimer-based path is not implemented). Reconciliation requires ownership of every purchased entitlement. Local bounds: four direct prerequisites, 128 quote combinations; no nested chains or bundle-special pricing. Jade/BP, quantity, bundle/discount variants and live acceptance remain open.
