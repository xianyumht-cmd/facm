# Startup readiness — 16.23 Tencent

Original pinned archive blob ae94f171d251ee7877e50a4d2c34a58623e49be8. Navigation source text rcp-fe-lol-navigation/01344000.jsonl implements waitForLogin, waitForConfigReady, waitForSettingsReady and waitForSummonerReady. Common-libs part 01248000 also waits on summoner readiness before fetching current identity.

| Gate | Read endpoint | Confirmed condition |
|---|---|---|
| Login | /lol-login/v1/session | state equals SUCCEEDED |
| Platform config | /lol-platform-config/v1/initial-configuration-complete | true |
| Settings | /lol-settings/v2/ready | true |
| Summoner | /lol-summoner/v1/summoner-requests-ready | true |

Explicit diagnostics only; no raw body, no login or account mutation, no credentials exported. Unknown login state is classified as not succeeded, not a specific authentication error. Ordered assessment marks the first unconfirmed gate, not necessarily the root cause. Readiness can change during collection and is not visual first-frame evidence. Optional Riot process counts do not establish Tencent launcher presence. Actual field acceptance remains open.
