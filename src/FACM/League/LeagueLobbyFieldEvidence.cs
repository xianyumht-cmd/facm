using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Performance;

namespace FACM.League
{
    internal sealed class LeagueLobbyFieldEvidence
    {
        internal const string EventSubmenuPath = "/lol-client-config/v3/client-config/lol.client_settings.event_hub.submenu";
        internal const string DisabledSkinsPath = "/lol-platform-config/v1/namespaces/DisabledChampionSkins/DisabledChampionSkins";
        internal const int SampleChampion = 22;

        private readonly ILeagueClientApi _client;
        private readonly Func<LeagueClientSession> _session;
        private readonly Func<bool> _eligible;
        private readonly LeaguePlayerDataService _player;

        internal LeagueLobbyFieldEvidence(ILeagueClientApi client, Func<LeagueClientSession> session, Func<bool> eligible,
            LeaguePlayerDataService player)
        {
            _client = client;
            _session = session;
            _eligible = eligible;
            _player = player;
        }

        internal async Task<string> CaptureAsync()
        {
            if (!_eligible()) return "LobbyFieldProbe=idle_lobby_required";
            var owner = _session();
            if (owner == null) return "LobbyFieldProbe=client_unavailable";

            using (var budget = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            {
                var token = budget.Token;
                try
                {
                    var summoner = await ReadSummonerAsync(token).ConfigureAwait(false);
                    if (summoner <= 0) return "LobbyFieldProbe=account_unavailable";
                    if (!IsCurrent(owner))
                        return "LobbyFieldProbe=context_changed";
                    var config = await ReadAsync(EventSubmenuPath, token).ConfigureAwait(false);
                    if (!IsCurrent(owner)) return "LobbyFieldProbe=context_changed";
                    var disabled = await ReadAsync(DisabledSkinsPath, token).ConfigureAwait(false);
                    if (!IsCurrent(owner)) return "LobbyFieldProbe=context_changed";
                    // The desktop session can stay the same while the signed-in summoner changes.
                    var beforeInventory = await ReadSummonerAsync(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (beforeInventory != summoner || !IsCurrent(owner)) return "LobbyFieldProbe=context_changed";
                    var skins = await ReadAsync("/lol-champions/v1/inventories/" +
                        summoner.ToString(CultureInfo.InvariantCulture) + "/champions/" +
                        SampleChampion.ToString(CultureInfo.InvariantCulture), token).ConfigureAwait(false);
                    if (!IsCurrent(owner)) return "LobbyFieldProbe=context_changed";
                    var confirmed = await ReadSummonerAsync(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (confirmed != summoner || !IsCurrent(owner))
                        return "LobbyFieldProbe=context_changed";
                    return Describe(config, skins, disabled);
                }
                catch (OperationCanceledException) { return "LobbyFieldProbe=timeout"; }
                catch (Exception error)
                {
                    FACM.Services.AppLog.Info("Lobby field probes unavailable: " + error.GetType().Name);
                    return "LobbyFieldProbe=unavailable";
                }
            }
        }

        private bool IsCurrent(LeagueClientSession owner)
        {
            return _eligible() && LeagueEncounterReplayService.SessionMatches(owner, _session());
        }

        private async Task<long> ReadSummonerAsync(CancellationToken token)
        {
            var data = await _client.TryGetBytesAsync(LeaguePostGameAutomationController.CurrentSummonerPath, token).ConfigureAwait(false);
            return _player.ParseProfile(data)?.SummonerId ?? 0;
        }

        private async Task<object> ReadAsync(string path, CancellationToken token)
        {
            // Independent optional sources do not invalidate each other; the caller still checks
            // the account, session and idle phase before any result may enter the export.
            var bytes = await LeagueInsightService.ReadGroupAsync(
                ct => _client.TryGetBytesAsync(path, ct), token).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 256 * 1024) return null;
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 32 }
                    .DeserializeObject(new UTF8Encoding(false, true).GetString(bytes));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static string Describe(object config, object inventory, object disabledData)
        {
            var enabled = Get(config, "enabled") as bool?;
            var disabled = disabledData as object[];
            var haveDisabledList = disabled != null && disabled.Length <= 4096 && disabled.All(value => value is int && (int)value > 0);
            var skins = Get(inventory, "skins") as object[];
            var haveCatalog = Get(inventory, "id") is int id && id == SampleChampion && skins != null && skins.Length <= 128;
            var observedSources = (enabled.HasValue ? 1 : 0) + (haveDisabledList ? 1 : 0) + (haveCatalog ? 1 : 0);
            var builder = new StringBuilder();
            builder.Append("LobbyFieldProbe=").AppendLine(observedSources == 3 ? "observed" : observedSources == 0 ? "unavailable" : "partial");
            builder.Append("B1EventSubmenuConfig=").AppendLine(enabled.HasValue ? enabled.Value ? "enabled" : "disabled" : "unavailable");
            builder.AppendLine("B1EventSubmenuScope=config_only");
            var disabledIds = haveDisabledList ? new HashSet<int>(disabled.Cast<int>()) : null;
            builder.Append("I8DisabledSkinList=").AppendLine(haveDisabledList ? "observed" : "unavailable");
            if (!haveCatalog)
            {
                builder.AppendLine("I8CatalogSample=unavailable");
                return builder.ToString();
            }

            var duplicates = new HashSet<int>(skins.Select(skin => Get(skin, "id")).OfType<int>()
                .Where(skinId => skinId > 0 && skinId / 1000 == SampleChampion)
                .GroupBy(skinId => skinId).Where(group => group.Count() > 1).Select(group => group.Key));
            var owned = 0;
            var unownedWithArt = 0;
            var unownedWithoutArt = 0;
            var excluded = 0;
            var ownedDisabled = 0;
            var unknown = 0;
            foreach (var skin in skins)
            {
                if (!(Get(skin, "id") is int skinId) || skinId <= 0 || skinId / 1000 != SampleChampion || duplicates.Contains(skinId))
                {
                    unknown++;
                    continue;
                }
                var disabledByConfig = disabledIds?.Contains(skinId) == true;
                if (disabledByConfig) excluded++;
                var status = Get(Get(skin, "ownership"), "owned") as bool?;
                if (status == true)
                {
                    // A platform restriction changes availability, not ownership.
                    owned++;
                    if (disabledByConfig) ownedDisabled++;
                }
                else if (status == false)
                {
                    if (disabledByConfig) continue;
                    if (HasSplashReference(skin)) unownedWithArt++;
                    else { unownedWithoutArt++; unknown++; }
                }
                else unknown++;
            }
            builder.AppendLine("I8CatalogSample=inventory_only");
            builder.Append("I8OwnedRows=").AppendLine(owned.ToString(CultureInfo.InvariantCulture));
            builder.Append("I8UnownedRowsWithArtReference=").AppendLine(unownedWithArt.ToString(CultureInfo.InvariantCulture));
            builder.Append("I8UnownedRowsWithoutVerifiedArtReference=").AppendLine(unownedWithoutArt.ToString(CultureInfo.InvariantCulture));
            builder.Append("I8RowsExcludedByConfig=").AppendLine(haveDisabledList
                ? excluded.ToString(CultureInfo.InvariantCulture) : "unavailable");
            builder.Append("I8OwnedRowsListedDisabled=").AppendLine(haveDisabledList
                ? ownedDisabled.ToString(CultureInfo.InvariantCulture) : "unavailable");
            builder.Append("I8UnqualifiedRows=").AppendLine(unknown.ToString(CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        private static object Get(object value, string key) =>
            value is IDictionary<string, object> obj && obj.TryGetValue(key, out var result) ? result : null;

        private static bool HasSplashReference(object skin) => SafeSplashReference(skin) != null;

        internal static string SafeSplashReference(object skin)
        {
            const string prefix = "/lol-game-data/assets/";
            var path = Get(skin, "uncenteredSplashPath") as string;
            if (string.IsNullOrEmpty(path) || path.Length > 256 || !path.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var segments = path.Substring(prefix.Length).Split('/');
            var leaf = segments[segments.Length - 1];
            var dot = leaf.LastIndexOf('.');
            if (dot <= 0 || !LeagueLobbyRoomService.SafeSegment(leaf.Substring(0, dot)) ||
                segments.Take(segments.Length - 1).Any(segment => !LeagueLobbyRoomService.SafeSegment(segment))) return null;
            switch (leaf.Substring(dot + 1).ToLowerInvariant())
            {
                case "jpg": case "jpeg": case "png": case "webp": return path;
                default: return null;
            }
        }

        internal static void ValidateForSmokeTest()
        {
            ValidateCaptureStopsAfterContextChange();
            ValidateInventoryOwner();
            ValidateIndependentSources();
            var json = new JavaScriptSerializer();
            var config = json.DeserializeObject("{\"enabled\":false}");
            var disabled = json.DeserializeObject("[22002]");
            var sample = json.DeserializeObject("{\"id\":22,\"skins\":[" +
                "{\"id\":22001,\"ownership\":{\"owned\":true}}," +
                "{\"id\":22002,\"ownership\":{\"owned\":false},\"uncenteredSplashPath\":\"/lol-game-data/assets/disabled.jpg\"}," +
                "{\"id\":22003,\"ownership\":{\"owned\":false},\"uncenteredSplashPath\":\"/lol-game-data/assets/preview.jpg\"}," +
                "{\"id\":22004,\"uncenteredSplashPath\":\"/lol-game-data/assets/unknown.jpg\"}]}");
            var evidence = Describe(config, sample, disabled);
            foreach (var expected in new[] { "LobbyFieldProbe=observed", "B1EventSubmenuConfig=disabled", "I8OwnedRows=1", "I8UnownedRowsWithArtReference=1",
                "I8RowsExcludedByConfig=1", "I8UnqualifiedRows=1" })
                if (!evidence.Contains(expected)) throw new InvalidOperationException("Lobby field projection changed.");
            var noConfig = Describe(config, sample, null);
            var emptyConfig = Describe(config, sample, Array.Empty<object>());
            if (!noConfig.Contains("LobbyFieldProbe=partial") || !noConfig.Contains("I8DisabledSkinList=unavailable") ||
                !noConfig.Contains("I8RowsExcludedByConfig=unavailable") ||
                !noConfig.Contains("I8UnownedRowsWithArtReference=2") ||
                !emptyConfig.Contains("I8DisabledSkinList=observed") ||
                !emptyConfig.Contains("I8RowsExcludedByConfig=0"))
                throw new InvalidOperationException("Unknown disabled-skin coverage became a confirmed empty list.");
            var occupiedDisabled = Describe(config, sample, json.DeserializeObject("[22001,22002]"));
            if (!occupiedDisabled.Contains("I8OwnedRows=1") || !occupiedDisabled.Contains("I8OwnedRowsListedDisabled=1") ||
                !occupiedDisabled.Contains("I8RowsExcludedByConfig=2") ||
                !occupiedDisabled.Contains("I8UnownedRowsWithArtReference=1") ||
                !noConfig.Contains("I8OwnedRowsListedDisabled=unavailable"))
                throw new InvalidOperationException("A disabled skin must not erase confirmed ownership or imply a usable preview.");
            var duplicate = json.DeserializeObject("{\"id\":22,\"skins\":[" +
                "{\"id\":22003,\"ownership\":{\"owned\":true}}," +
                "{\"id\":22003,\"ownership\":{\"owned\":false},\"uncenteredSplashPath\":\"/lol-game-data/assets/preview.jpg\"}]}");
            var duplicateEvidence = Describe(config, duplicate, disabled);
            if (!duplicateEvidence.Contains("I8OwnedRows=0") ||
                !duplicateEvidence.Contains("I8UnownedRowsWithArtReference=0") ||
                !duplicateEvidence.Contains("I8UnqualifiedRows=2") || duplicateEvidence.Contains("22003"))
                throw new InvalidOperationException("Ambiguous duplicate skin ownership was counted or disclosed.");
            var unusableArt = new[] { "/lol-game-data/assets/", "/lol-game-data/assets/folder/",
                "/lol-game-data/assets/folder//preview.png", "/lol-game-data/assets/preview.html",
                "/lol-game-data/assets/preview.jpg#anchor", "/lol-game-data/assets/%2e/preview.jpg" };
            var badArtEvidence = Describe(config, new Dictionary<string, object>
            {
                ["id"] = 22,
                ["skins"] = unusableArt.Select((path, index) => (object)new Dictionary<string, object>
                {
                    ["id"] = 22010 + index, ["uncenteredSplashPath"] = path,
                    ["ownership"] = new Dictionary<string, object> { ["owned"] = false }
                }).ToArray()
            }, Array.Empty<object>());
            if (!badArtEvidence.Contains("I8UnownedRowsWithArtReference=0") ||
                !badArtEvidence.Contains("I8UnownedRowsWithoutVerifiedArtReference=6") ||
                badArtEvidence.Contains("/lol-game-data/"))
                throw new InvalidOperationException("Incomplete artwork references were counted or exposed.");
            var unobserved = Describe(json.DeserializeObject("{\"enabled\":\"false\"}"),
                json.DeserializeObject("{\"id\":23,\"skins\":[]}"), json.DeserializeObject("[null]"));
            if (evidence.Contains(".jpg") || evidence.Contains("22003") ||
                !unobserved.Contains("LobbyFieldProbe=unavailable") || !unobserved.Contains("I8CatalogSample=unavailable"))
                throw new InvalidOperationException("Lobby field export disclosed raw inventory or lost availability.");
        }

        private static void ValidateCaptureStopsAfterContextChange()
        {
            foreach (var changedRead in new[] { 0, 2, 3, 4, 5 })
            {
                var owner = new LeagueClientSession("fixture", 1, 12345, "fixture-only", "https", "smoke");
                var replacement = new LeagueClientSession("fixture", 2, 12345, "fixture-only", "https", "smoke");
                var current = owner;
                var eligible = true;
                var api = new CaptureFixture(read =>
                {
                    if (read != changedRead) return;
                    if (changedRead == 3) current = replacement;
                    else eligible = false;
                });
                var service = new LeagueLobbyFieldEvidence(api, () => current, () => eligible,
                    new LeaguePlayerDataService(api, new PerformanceBudgetProvider()));
                var actual = service.CaptureAsync().GetAwaiter().GetResult();
                if (changedRead == 0
                    ? api.Reads != 6 || !actual.Contains("B1EventSubmenuConfig=enabled")
                    : api.Reads != changedRead || actual != "LobbyFieldProbe=context_changed")
                    throw new InvalidOperationException("Lobby field capture did not respect its context boundary.");
            }
        }

        private static void ValidateInventoryOwner()
        {
            foreach (var changedAt in new[] { 2, 3 })
            {
                var owner = new LeagueClientSession("fixture", 1, 12345, "fixture-only", "https", "smoke");
                var api = new CaptureFixture(_ => { }) { ChangedAtSummonerRead = changedAt };
                var service = new LeagueLobbyFieldEvidence(api, () => owner, () => true,
                    new LeaguePlayerDataService(api, new PerformanceBudgetProvider()));
                var actual = service.CaptureAsync().GetAwaiter().GetResult();
                if (actual != "LobbyFieldProbe=context_changed" ||
                    api.SummonerReads != changedAt || api.InventoryReads != (changedAt == 2 ? 0 : 1))
                    throw new InvalidOperationException("Lobby diagnostic used an outdated or unconfirmed inventory owner.");
            }
        }

        private static void ValidateIndependentSources()
        {
            var owner = new LeagueClientSession("fixture", 1, 12345, "fixture-only", "https", "smoke");
            foreach (var failedRead in new[] { 2, 3, 5 })
            {
                var api = new CaptureFixture(_ => { }) { FailedAtRead = failedRead };
                var service = new LeagueLobbyFieldEvidence(api, () => owner, () => true,
                    new LeaguePlayerDataService(api, new PerformanceBudgetProvider()));
                var actual = service.CaptureAsync().GetAwaiter().GetResult();
                if (api.Reads != 6 || !actual.Contains("LobbyFieldProbe=partial") ||
                    !actual.Contains("B1EventSubmenuConfig=" + (failedRead == 2 ? "unavailable" : "enabled")) ||
                    !actual.Contains("I8DisabledSkinList=" + (failedRead == 3 ? "unavailable" : "observed")) ||
                    !actual.Contains("I8CatalogSample=" + (failedRead == 5 ? "unavailable" : "inventory_only")))
                    throw new InvalidOperationException("An optional field source failure suppressed independently verified evidence.");
            }
            var eligible = true;
            var changed = new CaptureFixture(read => { if (read == 2) eligible = false; }) { FailedAtRead = 2 };
            var guarded = new LeagueLobbyFieldEvidence(changed, () => owner, () => eligible,
                new LeaguePlayerDataService(changed, new PerformanceBudgetProvider()));
            if (guarded.CaptureAsync().GetAwaiter().GetResult() != "LobbyFieldProbe=context_changed" || changed.Reads != 2)
                throw new InvalidOperationException("A failed optional source must not bypass the context boundary.");
        }

        private sealed class CaptureFixture : ILeagueClientApi
        {
            private readonly Action<int> _afterRead;
            internal int Reads { get; private set; }
            internal int SummonerReads { get; private set; }
            internal int InventoryReads { get; private set; }
            internal int ChangedAtSummonerRead { get; set; }
            internal int FailedAtRead { get; set; }

            internal CaptureFixture(Action<int> afterRead) { _afterRead = afterRead; }

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (path == "/lol-champions/v1/inventories/123/champions/22") InventoryReads++;
                var json = path == LeaguePostGameAutomationController.CurrentSummonerPath ? (++SummonerReads == ChangedAtSummonerRead ? "{\"summonerId\":456}" : "{\"summonerId\":123}")
                    : path == EventSubmenuPath ? "{\"enabled\":true}"
                    : path == DisabledSkinsPath ? "[]"
                    : "{\"id\":22,\"skins\":[]}";
                _afterRead(++Reads);
                if (Reads == FailedAtRead) throw new System.IO.IOException("Fixture source unavailable.");
                return Task.FromResult(Encoding.UTF8.GetBytes(json));
            }
        }
    }
}
