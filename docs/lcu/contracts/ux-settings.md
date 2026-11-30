# League Client UX performance settings — 16.23 Tencent

Source: pinned original archive blob ae94f171d251ee7877e50a4d2c34a58623e49be8, lossless text parts `rcp-fe-lol-settings/00000000.jsonl` (general settings controller/mixin) and `rcp-fe-lol-shared-components/00096000.jsonl` (UX settings bootstrap, observers, profiles, approximate offset 98169). Client checks `/lol-settings/v2/ready`, reads `/lol-settings/v1/local/lol-user-experience` and `/lol-platform-config/v1/namespaces/LcuUxSettings`; local UX initialization uses PATCH to the same settings endpoint, schemaVersion 3 with a partial data object.

| Property | Meaning | Guard |
|---|---|---|
| potatoModeEnabled | Low-spec profile disables large-area animation and parallel video streaming | Platform PotatoModeForced must not be true; unknown/malformed config refuses modification |
| motionEffectsDisabled | General settings motion-effects switch | Same disable guard as low-spec control in the original general settings UI |
| closeLeagueClientDuringGame | Client unload profile during game | Explicit idle-phase setting only |

The shared components derive the low/high and unload/load profiles from actual settings. The general settings controller also declares abilityPreviewsDisabled, but availability is conditional on its model flag; no mutation added until its full eligibility path is reviewed.

Example single-field PATCH body:

```json
{"schemaVersion":3,"data":{"potatoModeEnabled":true}}
```

Current candidate requires a known boolean value and schema 3, same session, ready and observed idle phase; performs one write, up to two readbacks, reports unverified without repeating. No arbitrary keys, replacement of whole configuration, changes to system security settings, or claims about measured performance. Source and deterministic tests are separate from Tencent field acceptance.
