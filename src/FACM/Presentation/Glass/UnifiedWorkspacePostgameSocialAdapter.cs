using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspacePostgameSocialAdapter
    {
        private const string Read = "room:postgame:read";
        private const string Dismiss = "room:postgame:dismiss:";
        private const string Apply = "room:postgame:apply:";
        private readonly Func<bool> _active;
        private readonly Action<string> _publish;
        private readonly Func<LeagueEfficiencyModule> _owner;
        private LeaguePostgameSocialSnapshot _snapshot;
        private CancellationTokenSource _request;
        private bool _dismissing;
        private int _revision;

        internal UnifiedWorkspacePostgameSocialAdapter(Func<bool> active, Action<string> publish, Func<LeagueEfficiencyModule> owner)
        { _active = active; _publish = publish; _owner = owner; }

        private sealed class Command
        {
            internal int Revision, Index;
            internal LeaguePostgameSocialAction Action;
            internal string[] Categories;
            internal string Comment;
        }

        private static Command Parse(string message)
        {
            if (message == null || message.Length > 2048 || !message.StartsWith(Apply, StringComparison.Ordinal)) return null;
            Dictionary<string, object> values;
            try { values = new JavaScriptSerializer { MaxJsonLength = 2048, RecursionLimit = 6 }
                .Deserialize<Dictionary<string, object>>(message.Substring(Apply.Length)); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            if (values?.Count != 5 || !values.TryGetValue("revision", out var rawRevision) || !(rawRevision is int revision) || revision <= 0 ||
                !values.TryGetValue("index", out var rawIndex) || !(rawIndex is int index) || index <= 0 || index > LeaguePostgameSocialService.PlayerLimit ||
                !values.TryGetValue("action", out var rawAction) || !(rawAction is string word) ||
                !Enum.TryParse(word, false, out LeaguePostgameSocialAction action) || action.ToString() != word || !Enum.IsDefined(typeof(LeaguePostgameSocialAction), action) ||
                !values.TryGetValue("categories", out var rawCategories) || !(rawCategories is System.Collections.IList list) ||
                list.Count > 3 || !list.Cast<object>().All(x => x is string) ||
                !values.TryGetValue("comment", out var rawComment) || !(rawComment is string comment)) return null;
            var categories = list.Cast<string>().ToArray();
            if (action == LeaguePostgameSocialAction.Report ? !LeaguePostgameSocialService.ValidReport(categories, comment, true) :
                categories.Length != 0 || comment.Length != 0) return null;
            return new Command { Revision = revision, Index = index, Action = action, Categories = categories, Comment = comment };
        }

        private static bool TryDismiss(string message, out int revision)
        {
            revision = 0;
            if (message == null || !message.StartsWith(Dismiss, StringComparison.Ordinal) ||
                message.Length > Dismiss.Length + 10) return false;
            var digits = message.Substring(Dismiss.Length);
            return int.TryParse(digits, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out revision) && revision > 0 &&
                revision.ToString(System.Globalization.CultureInfo.InvariantCulture) == digits;
        }

        internal static bool Recognizes(string message) => message == Read || TryDismiss(message, out _) || Parse(message) != null;

        internal void ObservePhase(string phase)
        {
            if (phase != "EndOfGame")
            {
                if (!_dismissing) Cancel();
                else { _snapshot = null; _revision++; }
            }
            if (_active()) _publish(new JavaScriptSerializer().Serialize(new { type = "postgame-social-availability", available = phase == "EndOfGame" }));
        }

        internal void Cancel()
        {
            var previous = _request;
            _request = null;
            _dismissing = false;
            _snapshot = null;
            _revision++;
            previous?.Cancel();
        }

        internal async void Handle(string message)
        {
            if (!_active() || _request != null) return;
            var module = _owner();
            if (module?.InsightPhase != "EndOfGame") { ObservePhase(null); return; }
            var dismiss = TryDismiss(message, out var dismissRevision);
            var command = message == Read || dismiss ? null : Parse(message);
            if (dismiss ? dismissRevision != _revision || !module.CanDismissPostgameStats(_snapshot) :
                message != Read && (command == null || command.Revision != _revision ||
                _snapshot?.At(command.Index)?.Allows(command.Action) != true))
            { Publish(null, "stale"); return; }
            var expected = _snapshot;
            using (var source = new CancellationTokenSource())
            {
                _request = source;
                _dismissing = dismiss;
                _publish("{\"type\":\"postgame-social-loading\"}");
                try
                {
                    if (dismiss)
                    {
                        var outcome = await module.DismissPostgameStatsAsync(expected, source.Token);
                        if (Current(module, source)) Publish(expected, outcome);
                        return;
                    }
                    var result = command == null ? await module.ReadPostgameSocialAsync(source.Token) :
                        await module.ApplyPostgameSocialAsync(expected, command.Index, command.Action, command.Categories, command.Comment, source.Token);
                    if (Current(module, source)) Publish(result.Snapshot, result.Status);
                }
                catch (OperationCanceledException) { }
                catch (Exception) { if (Current(module, source)) Publish(null, command == null && !dismiss ? "unavailable" : "unverified"); }
                finally { if (ReferenceEquals(_request, source)) { _request = null; _dismissing = false; } }
            }
        }

        private bool Current(LeagueEfficiencyModule module, CancellationTokenSource source) => _active() &&
            ReferenceEquals(source, _request) && !source.IsCancellationRequested && ReferenceEquals(_owner(), module) && module.InsightPhase == "EndOfGame";

        private void Publish(LeaguePostgameSocialSnapshot snapshot, string status)
        {
            _snapshot = snapshot;
            var message = snapshot?.Players.Length == 0 && status == "ready" ? UiTextRuntime.Text(UiTextKeys.LeaguePostgameSocialNoPlayers) :
                LeaguePostgameSocialService.StatusText(status);
            _publish(new JavaScriptSerializer().Serialize(new {
                type = "postgame-social-state", revision = ++_revision, message,
                dismiss = _owner()?.CanDismissPostgameStats(snapshot) == true,
                dismissLabel = UiTextRuntime.Text(UiTextKeys.LeaguePostgameDismissStats),
                players = snapshot?.Players.Select((x, i) => new { index = i + 1, label = x.Label,
                    request = x.CanRequest, block = x.CanBlock, unblock = x.CanUnblock, report = x.CanReport }).ToArray(),
                categories = LeaguePostgameSocialService.Categories(snapshot?.VoiceCategory == true)
                    .Select(id => new { id, label = LeaguePostgameSocialService.CategoryText(id) }).ToArray()
            }));
        }

        internal static void ValidateForSmokeTest()
        {
            const string good = Apply + "{\"revision\":1,\"index\":2,\"action\":\"Report\",\"categories\":[\"LEAVING_AFK\"],\"comment\":\"\"}";
            if (!Recognizes(Read) || !Recognizes(Dismiss + "1") || Recognizes(Dismiss + "01") ||
                Recognizes(Dismiss + "1:901") || !Recognizes(good) || Recognizes(good.Replace("LEAVING_AFK", "OTHER")) ||
                Recognizes(good.Replace("\"Report\"", "\"3\"")) || Recognizes(good.Replace("\"index\":2", "\"index\":33")) ||
                Recognizes(good.Replace("\"revision\":1", "\"revision\":1,\"gameId\":42")) ||
                Recognizes(good.Replace("\"Report\"", "\"Block\"")))
                throw new InvalidOperationException("Postgame bridge accepted an unscoped or malformed operation.");
        }
    }
}
