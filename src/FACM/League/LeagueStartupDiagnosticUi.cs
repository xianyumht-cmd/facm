using System;
using System.Collections.Generic;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueStartupDiagnosticUi
    {
        private static readonly string[] StageLabels = {
            UiTextKeys.LeagueStartupLogin, UiTextKeys.LeagueStartupPlatformConfig,
            UiTextKeys.LeagueStartupSettings, UiTextKeys.LeagueStartupSummoner
        };

        internal string Summary { get; }
        internal IReadOnlyList<string> Rows { get; }

        internal LeagueStartupDiagnosticUi(UiTextCatalog ui, LeagueStartupProbeResult result)
        {
            if (result.Outcome != LeagueStartupProbeOutcome.Observed)
            {
                Summary = ui.Get(OutcomeLabel(result.Outcome));
                Rows = Array.Empty<string>();
                return;
            }

            var rows = new string[result.Stages.Count];
            var firstIncomplete = -1;
            for (var index = 0; index < rows.Length; index++)
            {
                var label = StageStatusLabel(result.Stages[index]);
                if (firstIncomplete < 0 && label != UiTextKeys.LeagueStartupReady) firstIncomplete = index;
                rows[index] = ui.Get(StageLabels[index]) + " · " + ui.Get(label);
                if (index == 0 && result.LoginEvidence != LeagueStartupLoginEvidence.None)
                    rows[index] += " · " + ui.Get(LoginEvidenceLabel(result.LoginEvidence));
            }
            if (result.Assessment == "authorization_rejected")
                Summary = ui.Get(UiTextKeys.LeagueStartupAccessRejected);
            else if (firstIncomplete >= 0)
                Summary = ui.Get(UiTextKeys.LeagueStartupFirstIncomplete).Replace("{0}", ui.Get(StageLabels[firstIncomplete]));
            else
                Summary = ui.Get(UiTextKeys.LeagueStartupAllReady);
            Rows = Array.AsReadOnly(rows);
        }

        private static string LoginEvidenceLabel(LeagueStartupLoginEvidence evidence)
        {
            switch (evidence)
            {
                case LeagueStartupLoginEvidence.InProgress: return UiTextKeys.LeagueStartupLoginInProgress;
                case LeagueStartupLoginEvidence.LoggedInElsewhere: return UiTextKeys.LeagueStartupLoginElsewhere;
                case LeagueStartupLoginEvidence.PlatformShutdownWarning: return UiTextKeys.LeagueStartupLoginShutdownWarning;
                case LeagueStartupLoginEvidence.PlatformShutdown: return UiTextKeys.LeagueStartupLoginShutdown;
                case LeagueStartupLoginEvidence.SessionExpired: return UiTextKeys.LeagueStartupLoginExpired;
                case LeagueStartupLoginEvidence.AccountBanned: return UiTextKeys.LeagueStartupLoginAccountBanned;
                default: return UiTextKeys.LeagueStartupLoginUnknownError;
            }
        }

        private static string OutcomeLabel(LeagueStartupProbeOutcome outcome)
        {
            switch (outcome)
            {
                case LeagueStartupProbeOutcome.NoConnection: return UiTextKeys.LeagueStartupNoConnection;
                case LeagueStartupProbeOutcome.DiscoveryTimeout: return UiTextKeys.LeagueStartupDiscoveryTimeout;
                case LeagueStartupProbeOutcome.ConnectionChanged: return UiTextKeys.LeagueStartupConnectionChanged;
                case LeagueStartupProbeOutcome.Busy: return UiTextKeys.LeagueStartupBusy;
                default: return UiTextKeys.LeagueStartupUnavailable;
            }
        }

        private static string StageStatusLabel(string state)
        {
            switch (state)
            {
                case "succeeded":
                case "ready": return UiTextKeys.LeagueStartupReady;
                case "not_succeeded":
                case "not_ready": return UiTextKeys.LeagueStartupNotReady;
                case "authorization_rejected": return UiTextKeys.LeagueStartupRejected;
                case "endpoint_unavailable": return UiTextKeys.LeagueStartupMissing;
                case "transport_error":
                case "http_error": return UiTextKeys.LeagueStartupTransport;
                case "timeout": return UiTextKeys.LeagueStartupTimeout;
                case "not_run_deadline":
                case "not_run_authorization_rejected": return UiTextKeys.LeagueStartupSkipped;
                default: return UiTextKeys.LeagueStartupUnknown;
            }
        }
    }
}
