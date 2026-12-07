# HLMD core lobby review

Owner accepted on 2026-12-03. Reviewed baseline `7f7db244` on [draft #371](https://github.com/xianyumht-cmd/facm/pull/371). The baseline's four PR checks passed. Source verification matched the [original upload](https://github.com/xianyumht-cmd/facm/commit/bb7451e98199d68f3763919c7c28e172ced695bf) and blob `ae94f171d251ee7877e50a4d2c34a58623e49be8`. It covered 43 JS members, 293 lossless parts, 26,556,263 original bytes and 44 locator files. This is the development baseline for these seven goals. Reopen an affected finding when its build, route, supported host contract, or runtime evidence changes.

The active branch originally predated the upload. A binary-limited text connector also returned empty or non-UTF-8 content. The recovered ZIP and committed text now cover the identical original members. The corpus contains the largest JS frame from each plugin with JS. Native host behavior, feature flags supplied at runtime and third-party iframe content need separate evidence. Recover a specific missing item only where it affects acceptance. See [archive provenance](../bundles/README.md) and the [text research entry](../source-index/README.md).

## B1 · Nonessential lobby promotion suppression · WP3, P0

Root cause is incomplete field research across distinct content owners. The activity center registers a navigation item, reads configured tabs, read state and build, and loads content per selected tab. The event hub observes the submenu feature flag, navigation buttons and event data separately. Disabling the submenu empties its list while other event handling remains. The store chooses the Tencent iframe or a local storefront. Featured-page telemetry identifies page names. Homepage banners, event promotions, esports marketing, skin recommendations, livestream promotions and store recommendations need separate visual and load evidence. A spectate plugin or a store telemetry label alone establishes no promotion owner.

The [landing report](../../../injected-agent/docs/GGMAN-UI改造-穿透与分阶段与控制台.md#把客户端落地页换成控制台可选可逆) records a read of the default `custom_landing_url` and confirms it was unchanged. The old script couples the alternate page to its experimental host. The [performance sample](../../../injected-agent/docs/AGENT-DESIGN.md#13-性能实测去广告到底能省多少) compared the home and Classic pages for 30 seconds while the marketing area appeared blank. Its roughly four-point CPU difference gives no causal evidence for disabling ads. Other historical routes remained proposals. Validate supported landing configuration first with default, changed and restored observations. Keep mandatory notices, navigation and ordinary store access. Measure visual suppression separately from avoided loading. This config experiment is independent of I3. Use the [consolidated field checklist](../WINDOWS-FIELD-VALIDATION.md).

## B4 · Real lobby layout · WP3, P1

Root cause is the missing verified user layout contract. The navigation API wraps item show/hide and delegates to an internal Ember service. The service checks registered IDs, holds items in memory, and falls back to an enabled item by priority on active-item removal. Built-in collections and store supply priorities 30 and 60. The store's config controls availability. The root template mounts the patcher/play control outside the ordinary navigation root. These facts establish who owns ordinary items and the distinct Play control. They leave external authority, user layout persistence and restoration open.

The [earlier B4](https://github.com/xianyumht-cmd/facm/commit/0cff8086d06662df9f26afbbc8f803588bf6a890) covered GGman launcher, theme, account and settings. The [inline workbench](https://github.com/xianyumht-cmd/facm/commit/d90da343) lived in GGman's own form. Continue with the source navigation owners and I3 or an independent supported layout interface. Prove hide/reorder, a custom entry, essential-route access, restart persistence, compatibility and default restoration. Test Play separately.

## D4 · Calibrated draft match estimate · WP4, P1

Root cause is model validity and sample coverage, with a separate in-page placement dependency. The official client observes obfuscated chat identifiers and builds the opponent collection from available slots. Displayed names depend on present name fields. The [current draft reader](../../../src/FACM/League/LeagueLiveDataService.cs#L909) preserves availability of actual fields, and [composition](../../../src/FACM/League/LeagueDraftComposition.cs#L99) uses allied slots to describe damage, durability, control and range. [Old intelligence](../../../injected-agent/docs/BATCH-A-情报面板.md) used a seven-player mock and last-20 personal results. [Premade evidence](../../../injected-agent/docs/BATCH-C-双排与踩坑名单.md) used a synthetic ten-player roster. The old [opponent aggregate](../../../injected-agent/dll/ggman_core.c#L2602) sums recent wins and games. Those results provide no calibrated match probability.

Use actual draft-time fields, fixed time holdouts and verified match outcomes. Compare a per-queue/phase baseline to visible ally and optionally visible opponent features. Record abstention, coverage, sample sizes and uncertainty, with explicit missingness. History export provides eligible outcome evidence but lacks draft-time visibility on its own. Required additional material is sanitized paired draft snapshots and outcomes. The [offline calibration study](../../../scripts/Test-HlmdDraftCalibration.py) implements the chronological comparison and consumes sanitized samples or locally paired My Matches exports. Draft capture uses the same-match scoreboard only when the two explicit team results agree on one winner. Exact eligible local history can fill an unavailable scoreboard outcome. G2 continues to read the displayed local result under its own ranked gates. The study is independent of I3. Actual draft placement still requires an authorized presentation surface.

## I2 · League Client developer diagnostics · WP3, P0

The [retail field report](../../../injected-agent/docs/FACM-注入实测报告.md) records 16.23.840.6595, Tencent NJ100, CEF 108, with no available DevTools target. The [startup parameter attempt](../README.md#L128) failed on the historical configuration. Native process execution recorded by that experiment established no browser connection. The common library uses its `hasDevTools` check for asynchronous scheduling. The plugin runner uses `data-env=debug` to determine whether to render a local error panel. Neither path exposes supported activation. Current [startup diagnostics](startup-readiness.md) and Windows event/process evidence address separate client state.

Record that the tested direct route failed. A supported current-version diagnostic contract or authorized developer build is the minimum external dependency. Verify a read-only page inspection or plugin error and correct target binding, reload and disconnect. I3 can proceed if its supported host offers a separate extension path.

## I3 · League Client page extension · WP3, P0

The plugin loader consumes an existing dependency graph, announces and receives built-in registration, and initializes graph-selected implementations. The activity center mounts and destroys its own Ember roots. These are concrete page lifecycles. External registration authority remains unverified. The [old HUD](../../../injected-agent/docs/INJECTION-PLATFORM.md#L85) was a native window with renderer lifetime and had no demonstrated page context. The existing [GGman WebView2 bridge](../../../src/FACM/Presentation/Glass/UnifiedWorkspaceForm.cs#L358) and Shards provide reusable business owners and fixture patterns in an owned host.

The missing dependency is one authorized host, the supported registration and version contract, and a named page slot. Validate one read-only mount and disposal across route changes, reload and account replacement before accepting a true page integration. The shared bridge must remain typed, allowlisted and reversible. Scope end-to-end acceptance to the actual host.

## I7 · League Client resources · WP7, P2

Navigation icon paths, the official music checkbox and URL/voice-channel playback, the collection background renderer and CSS font declarations establish separate owners. [Existing candidate settings](ux-settings.md) cover audio toggles, low-spec and motion settings with guarded readback. The [older theme work](https://github.com/xianyumht-cmd/facm/commit/3f041e1b) applies GGman palette tokens. The [visual integration report](../../../injected-agent/docs/GGMAN-视觉融合-客户端同款皮肤.md) and WAD proposal establish no supported custom resource registration or reversible native resource experiment.

Inventory owners, supported inputs and fallbacks separately for icon, sound, background and font. For each supported slot, obtain its versioned override or authorized page contract and one appropriate asset. Verify in-place rendering, missing-resource behavior and restoration after restart. Advance verified slots independently. Preserve protected client resources and mandatory content.

## I8 · Unowned cosmetic visual preview · P1

Collections opens official champion details. The modal reads champion inventory and passes ownership and optional `skinId`. The carousel derives from inventory skins with a disabled-ID filter, selects the initial specified skin when present, and updates viewed index and background on browse. Purchase handlers and ownership state belong to separate branches. The official picker also defines an unowned filter. The source supports visual presentation of unowned skins supplied to the lobby. Region, feature flag, disabled asset and actual entry behavior remain field questions.

The [current cosmetic catalog](../../../src/FACM/League/LeagueProfileCustomizationService.cs#L69) provides read-only metadata separately from its persistent profile-background operation. Verify the official Collections path with owned, eligible unowned and unavailable samples before considering new I3 placement. Compare inventory, equipment and availability across preview and exit. Keep the three user states explicit. See the [consolidated field checklist](../WINDOWS-FIELD-VALIDATION.md).

## Vendor evidence for in-client delivery

The [Riot developer portal's League Client API section](https://developer.riotgames.com/docs/lol#league-client-api) describes local client communications, says third-party use is not officially supported, and asks developers to list their endpoint use. The [general developer policies](https://developer.riotgames.com/policies/general#product-registration) separately describe product registration and review. Neither is an SDK or permission to install UI. Tencent's [official WeGame League assistant](https://www.wegame.com.cn/lol/) is evidence of a first-party branded product, not of an open extension point for this client. Public material checked on 2026-12-04 established no Tencent retail page-registration, layout, or resource-override contract for GGman. This is a bounded evidence gap, not a claim that no private approved program exists.

For each vendor-dependent item, record the operator's applicable authorization, target region and exact supported build, allowed capability and test environment before implementing against it. For I2 this means a developer diagnostics mechanism; for I3 a named page slot plus registration and disposal rules; for B4 a layout owner with persistence and restoration; for I7 a separately documented resource slot per asset type. A Riot Portal listing, a discovered endpoint, or the official partner's own feature cannot substitute for those artifacts. An isolated GGman surface can be tested independently but cannot close these native-client rows. Do not request user field testing merely to establish whether an integration is authorized.

## Implementation dependencies

WP3 keeps B1 landing configuration first and I2/I3 authorized surface discovery in parallel, with B4 using an established layout owner. WP4 keeps D4 model work independent from I3's real-page gate. WP6 supplies catalog evidence for I8. Its ordinary official entry can be tested independently of I3. WP7 advances I7 slot by slot. The [master plan](../PRODUCT-INTEGRATION-PLAN.md#10-execution-order) retains the original order and acceptance criteria. CI and isolated tests establish candidate behavior. Real-client placement and observed results are separate acceptance gates.

## Verified source anchors

Coordinates are zero-based Unicode code points in the exact UTF-8-decoded member of the pinned ZIP. Linked lines are one-based JSONL line numbers. Run the source text checker's `--check-review` to verify each symbol, offset and linked row against the original bytes.

| ZIP member | Code-point offset | Exact source anchor | Source row |
|---|---:|---|---|
| `rcp-fe-lol-navigation.js` | 135910 | `addItem(e,t){` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00096000.jsonl#L2) |
| `rcp-fe-lol-navigation.js` | 473844 | `navbar_collection` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00384000.jsonl#L4) |
| `rcp-fe-lol-navigation.js` | 494215 | `navbar_store` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00480000.jsonl#L1) |
| `rcp-fe-lol-navigation.js` | 518562 | `_createNavigationItem(){return this._navigationApi.addItem` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00480000.jsonl#L2) |
| `rcp-fe-lol-navigation.js` | 520058 | `_handleSettingsSuccess(){` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00480000.jsonl#L2) |
| `rcp-fe-lol-navigation.js` | 523559 | `_createEmberApplication(){if` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00480000.jsonl#L2) |
| `rcp-fe-lol-navigation.js` | 553948 | `getActivityCenterContent(t)` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/00480000.jsonl#L4) |
| `rcp-fe-lol-navigation.js` | 1129696 | `addMenuItem(e,t){` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/01056000.jsonl#L4) |
| `rcp-fe-lol-navigation.js` | 1171367 | `patcher-and-play-button` | [text](../source-text/16.23-tencent/rcp-fe-lol-navigation/01152000.jsonl#L1) |
| `rcp-fe-lol-event-hub.js` | 18189 | `observeSubmenuConfig(){` | [text](../source-text/16.23-tencent/rcp-fe-lol-event-hub/00000000.jsonl#L1) |
| `rcp-fe-lol-event-hub.js` | 18796 | `sortedNavEvents:` | [text](../source-text/16.23-tencent/rcp-fe-lol-event-hub/00000000.jsonl#L1) |
| `rcp-fe-lol-store.js` | 10404 | `tencent_storefront` | [text](../source-text/16.23-tencent/rcp-fe-lol-store/00000000.jsonl#L1) |
| `rcp-fe-lol-store.js` | 171204 | `@font-face` | [text](../source-text/16.23-tencent/rcp-fe-lol-store/00096000.jsonl#L4) |
| `rcp-fe-lol-champ-select.js` | 51411 | `v1/obfuscated-summoner-ids` | [text](../source-text/16.23-tencent/rcp-fe-lol-champ-select/00000000.jsonl#L3) |
| `rcp-fe-lol-champ-select.js` | 53430 | `theirTeamSummoners:` | [text](../source-text/16.23-tencent/rcp-fe-lol-champ-select/00000000.jsonl#L3) |
| `rcp-fe-plugin-runner.js` | 73428 | `this.context={graph:` | [text](../source-text/16.23-tencent/rcp-fe-plugin-runner/00000000.jsonl#L4) |
| `rcp-fe-plugin-runner.js` | 74047 | `r.registrationHandler=` | [text](../source-text/16.23-tencent/rcp-fe-plugin-runner/00000000.jsonl#L4) |
| `rcp-fe-plugin-runner.js` | 75074 | `n.requestPlugin=function` | [text](../source-text/16.23-tencent/rcp-fe-plugin-runner/00000000.jsonl#L4) |
| `rcp-fe-plugin-runner.js` | 84223 | `document.body.getAttribute("data-env")` | [text](../source-text/16.23-tencent/rcp-fe-plugin-runner/00000000.jsonl#L4) |
| `rcp-fe-common-libs.js` | 80453 | `hasDevTools:` | [text](../source-text/16.23-tencent/rcp-fe-common-libs/00000000.jsonl#L4) |
| `rcp-fe-lol-settings.js` | 230342 | `"clientAmbienceMusicEnabled"` | [text](../source-text/16.23-tencent/rcp-fe-lol-settings/00192000.jsonl#L2) |
| `rcp-fe-audio.js` | 100778 | `playSound(...t)` | [text](../source-text/16.23-tencent/rcp-fe-audio/00096000.jsonl#L1) |
| `rcp-fe-lol-collections.js` | 254372 | `ChampionDetails.show({championId:e,onCloseCallback:n})` | [text](../source-text/16.23-tencent/rcp-fe-lol-collections/00192000.jsonl#L3) |
| `rcp-fe-lol-champion-details.js` | 2544 | `createChampionDetailsComponent({` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00000000.jsonl#L1) |
| `rcp-fe-lol-champion-details.js` | 228548 | `summonerChampion.skins` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L2) |
| `rcp-fe-lol-champion-details.js` | 228715 | `activeSkinIndex:s.Ember.computed` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L2) |
| `rcp-fe-lol-champion-details.js` | 230529 | `currentBackgroundPath:s.Ember.computed` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L2) |
| `rcp-fe-lol-champion-details.js` | 230981 | `skinOwned:s.Ember.computed` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L2) |
| `rcp-fe-lol-champion-details.js` | 235511 | `updateActiveSkin(e,t){` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L2) |
| `rcp-fe-lol-champion-details.js` | 245049 | `uikit-background-switcher` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L3) |
| `rcp-fe-lol-skins-picker.js` | 33201 | `t.UNOWNED_SKIN_FILTER=e` | [text](../source-text/16.23-tencent/rcp-fe-lol-skins-picker/00000000.jsonl#L2) |
| `rcp-fe-lol-champ-select.js` | 920629 | `s.db.get("/system/v1/builds")` | [text](../source-text/16.23-tencent/rcp-fe-lol-champ-select/00864000.jsonl#L3) |
| `rcp-fe-lol-champion-details.js` | 226967 | `disabledChampionSkins:"/lol-platform-config/v1/namespaces/DisabledChampionSkins/DisabledChampionSkins"` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00192000.jsonl#L2) |
| `rcp-fe-lol-champion-details.js` | 307086 | `summonerChampion:"/lol-champions/v1/inventories/` | [text](../source-text/16.23-tencent/rcp-fe-lol-champion-details/00288000.jsonl#L1) |

The shared read-only lobby field export marks the overall B1/I8 probe as observed only when submenu configuration, disabled-skin coverage and the expected inventory catalog are all available. It distinguishes partial evidence from no evidence and keeps the per-source fields. This is not proof of visible suppression or rendered preview.
