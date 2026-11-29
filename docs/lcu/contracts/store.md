# Store and team boost — Tencent 16.23

Members to inspect: `rcp-fe-lol-store.js`, `rcp-fe-lol-champ-select.js`. Historical [playbook §5.1 and §1.7](../FEATURE-PLAYBOOK.md); no independent source reread in this bootstrap.

| Operation | Recorded contract | Remaining source review |
|---|---|---|
| Bulk purchases | POST /lol-shoppefront/v1/bulk-purchases; purchaseItems entries contain catalogEntryId, paymentOptions, quantity and storeId; purchaseTimeOut 10000. Poll /lol-shoppefront/v1/purchases/{token}; recorded overall timeout 12 seconds. | Exact catalog bindings, payment options, prices, ownership, eligibility, terminal status and readback. |
| Team boost | GET /lol-champ-select/v1/team-boost; POST /lol-champ-select/v1/team-boost/purchase; reported RP balance and allowBattleBoost gate. | Exact purchase request and result, price/availability refresh, current session and phase. |

Purchases require explicit user intent and verified current cost/eligibility. No arbitrary IDs or retry of ambiguous outcomes. Record exact member and character offsets on review. No production feature or live acceptance claimed here.
