# League Client UX performance settings — 16.23 Tencent

Source: pinned original archive blob ae94f171d251ee7877e50a4d2c34a58623e49be8, lossless text parts `rcp-fe-lol-settings/00000000.jsonl` (general settings controller/mixin) and `rcp-fe-lol-shared-components/00096000.jsonl` (UX settings bootstrap, observers, profiles, approximate offset 98169). Client checks `/lol-settings/v2/ready`, reads `/lol-settings/v1/local/lol-user-experience` and `/lol-platform-config/v1/namespaces/LcuUxSettings`; local UX initialization uses PATCH to the same settings endpoint, schemaVersion 3 with a partial data object.

| Property | Meaning | Guard |
|---|---|---|
| potatoModeEnabled | Low-spec profile disables large-area animation and parallel video streaming | Platform PotatoModeForced must not be true; unknown/malformed config refuses modification |
| motionEffectsDisabled | General settings motion-effects switch | Same disable guard as low-spec control in the original general settings UI |
| closeLeagueClientDuringGame | Client unload profile during game | Explicit idle-phase setting only |

The shared components derive the low/high and unload/load profiles from actual settings. The general settings controller declares abilityPreviewsDisabled. Its route reads /lol-client-config/v3/client-config/lol.client_settings.champ_select.enable_ability_previews and the template renders the control only when enabled. Candidate requires explicit boolean true, including before PATCH, and inverts the user-facing enabled state. Audio controller in settings first part (around 53314) uses schema 5, local lol-audio, shared saveDefaultSetting; audio plugin part 00096000 observes /lol-settings/v1/local/lol-audio and applies music-client-ambience, music-login, music-champ-selection channel settings. Candidate uses schema-5 partial mutation for clientAmbienceMusicEnabled, loginMusicEnabled and championSelectionMusicEnabled, with explicit true masterSoundEnabled and musicEnabled as required by the template. Unknown or old schemas are not migrated. Field acceptance of the audio PATCH remains pending.

Example single-field PATCH body:

```json
{"schemaVersion":3,"data":{"potatoModeEnabled":true}}
```

The read-only Native/Glass status distinguishes a platform-forced low-spec profile from the saved local preference. With unavailable platform config it reports effective low-spec as unknown; the separate motion setting is a stored value, not measured animation behavior.

Current candidate requires a known boolean value and schema 3, same session, ready and observed idle phase; performs one write, up to two readbacks, reports unverified without repeating. No arbitrary keys, replacement of whole configuration, changes to system security settings, or claims about measured performance. Source and deterministic tests are separate from Tencent field acceptance.

## Account notification preferences

Original `rcp-fe-lol-settings/00000000.jsonl` around 48843 defines `disableEsportsNotifications`, `disableCollectionsNotifications` and `blockNonFriendGameInvites`, account namespace `lol-notifications`, schema 1. Original `rcp-fe-rpcs/00000000.jsonl` command `SET_BLOCK_NONFRIENDS_INVITES` sends partial schema-1 data to `/lol-settings/v2/account/LCUPreferences/lol-notifications`; its `s.e` export maps to the PATCH transport. Candidate scopes all three typed fields to this account endpoint, checks current summoner identity before/after read and mutation, and retains the existing idle-phase gate and bounded readback. No account identity is exposed to the UI or logs. Other startup popups remain unimplemented; actual notification effect and reverse write acceptance require live validation.


The separate friend-request popup preference is `friendRequestToastsDisabled` in account `LCUPreferences/lol-chat`. Settings JS offsets 25391, 50300, 51084, 52260 and 182885 establish the binding, inverse toggle, regional restriction and schema-1 partial PATCH. The existing idle-lobby account fence also scopes this action. The candidate refuses a write under forced or unconfirmed configuration, checks the saved value, and does not suppress arbitrary popups or modify the language filter.
