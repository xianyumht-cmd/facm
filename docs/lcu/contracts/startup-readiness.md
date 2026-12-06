# Startup readiness — 16.23 Tencent

Original pinned archive blob ae94f171d251ee7877e50a4d2c34a58623e49be8. Navigation source text rcp-fe-lol-navigation/01344000.jsonl implements waitForLogin, waitForConfigReady, waitForSettingsReady and waitForSummonerReady. Common-libs part 01248000 also waits on summoner readiness before fetching current identity.

| Gate | Read endpoint | Confirmed condition |
|---|---|---|
| Login | /lol-login/v1/session | state equals SUCCEEDED |
| Platform config | /lol-platform-config/v1/initial-configuration-complete | true |
| Settings | /lol-settings/v2/ready | true |
| Summoner | /lol-summoner/v1/summoner-requests-ready | true |

The Native dashboard and Glass client-status page run the same observation on demand and show the four gate results. The views share one diagnostic slot through the current LeagueClientModule owner. Discovery waits up to three seconds, and the ordered local HTTP reads have a separate four-second deadline. A local API authorization rejection prevents any further reads in the attempt. A session change during the observation discards its previous evidence. Leaving the view cancels the request and prevents late publication. The diagnostics ZIP retains the original outcome codes and elapsed-time fields.

The same login response also carries recognized, client-reported evidence. In the original navigation member, offset 470261 handles `state == IN_PROGRESS`. Offsets 1143482–1144825 observe `error.messageId` for `LOGGED_IN_ELSEWHERE`, `PLATFORM_SHUT_DOWN_WARNING`, `PLATFORM_SHUT_DOWN` and `LEAGUE_TOKEN_EXPIRED`. The error list at 1339380–1341000 also includes `ACCOUNT_BANNED`. GGman reads the session once and projects these fixed reasons or a generic unrecognized-error label. Gate readiness stays independent of the reported message. The optional ZIP field `StartupLoginEvidence` contains only the fixed classification.

Original navigation offsets 1359589–1361778 observe `/lol-login/v1/login-queue-state` and display the login queue. Offsets 1367724–1368397 interpret `estimatedPositionInQueue`, `maxDisplayedPosition`, `approximateWaitTimeSeconds` and `maxDisplayedWaitTimeSeconds`. If login is pending, the JSON session is null, or the client reports the recognized FAILED state without an error reason, GGman can attempt one optional GET after the four gates while the same deadline permits it. Authorization rejection, completed login, and any non-null login error payload skip the queue read. Unrecognized or malformed errors report only a generic classification without exporting details. Numeric position and wait are independent, their client display caps are honored, and only `StartupLoginQueue=reported` is added to the ZIP when either metric is available. The observed plugin resource establishes the display contract. External GET availability and login queue response freshness require live Tencent verification.

Explicit diagnostics only; no raw body, no login or account mutation, no credentials exported. Unknown login state is classified as not succeeded, not a specific authentication error. Ordered assessment marks the first unconfirmed gate, not necessarily the root cause. Readiness can change during collection and is not visual first-frame evidence. Optional Riot process counts do not establish Tencent launcher presence. Actual field acceptance remains open.

Per-gate elapsed milliseconds measure request/response observation, not time from launch or first rendered frame. Complete means all four responses yielded recognized readiness states, including a known false; partial means evidence is missing. Existing event projection also accepts RiotClientServices.exe, RiotClientUx.exe and RiotClientUxRender.exe and marks riot_launcher scope. These are optional Riot launcher names, not Tencent launcher detection or proof of incident causality. Launcher dumps remain outside the collector.
