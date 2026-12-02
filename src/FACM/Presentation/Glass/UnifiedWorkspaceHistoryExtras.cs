using System;
using System.Globalization;
using FACM.AppHost.Modules;
using FACM.League;

namespace FACM.Presentation.Glass
{
    internal sealed partial class UnifiedWorkspaceForm
    {
        private UnifiedWorkspaceHistoryExtrasAdapter _historyExtrasAdapter;

        private UnifiedWorkspaceHistoryExtrasAdapter HistoryExtrasAdapter
        {
            get
            {
                if (_historyExtrasAdapter == null)
                    _historyExtrasAdapter = new UnifiedWorkspaceHistoryExtrasAdapter(
                        delegate { return CanPublishOnRoute("player-advanced"); },
                        delegate(string json) { _browser.CoreWebView2.PostWebMessageAsJson(json); });
                return _historyExtrasAdapter;
            }
        }

        private void RememberAdvancedMatchDetail(string id,
            LeagueEncounterMatchDetailResult detail, LeagueClientSession session, string saveRevision)
        {
            HistoryExtrasAdapter.Remember(id, detail, session, saveRevision);
        }

        private void ClearAdvancedMatchDetail()
        {
            if (_historyExtrasAdapter != null) _historyExtrasAdapter.Clear();
        }

        internal void ReadAdvancedRadar(string raw)
        {
            HistoryExtrasAdapter.ReadRadar(LeagueHubUiBridge.UnifiedPlayer, raw);
        }

        internal void ReadAdvancedTimeline(string requestedId)
        {
            HistoryExtrasAdapter.ReadTimeline(LeagueHubUiBridge.UnifiedPlayer, requestedId);
        }

        internal void StartAdvancedReplay(string requestedId)
        {
            HistoryExtrasAdapter.StartReplay(LeagueHubUiBridge.UnifiedPlayer,
                HistoryAdapter.Snapshot, requestedId);
        }

        internal void ReadAdvancedReplayFolder()
        {
            HistoryExtrasAdapter.ReadReplayFolder(LeagueHubUiBridge.UnifiedPlayer,
                HistoryAdapter.Snapshot);
        }

        internal void SaveAdvancedMatch(string command, bool png)
        {
            if (string.IsNullOrEmpty(command) || command.Length > 52) return;
            var fields = command.Split(':');
            long gameId;
            Guid revision;
            if (fields.Length != 2 || fields[0].Length > 19 ||
                !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out gameId) || gameId <= 0 ||
                !Guid.TryParseExact(fields[1], "N", out revision))
                return;
            HistoryExtrasAdapter.SaveMatch(this, LeagueHubUiBridge.UnifiedPlayer, fields[0], revision.ToString("N"), png,
                () => CanPublishOnRoute("player-advanced") && !RequiresForcedOnlineUpdate && !HasActiveCleanup);
        }
    }
}
