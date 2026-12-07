using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspaceConversationAdapter
    {
        private const string Prefix = "room:chat:";
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<LeagueEfficiencyModule> _owner;
        private CancellationTokenSource _request;
        private LeagueConversationSnapshot _snapshot;
        private LeagueConversationArchive.View _archiveView;
        private int _revision;
        internal UnifiedWorkspaceConversationAdapter(Func<bool> canPublish, Action<string> publish, Func<LeagueEfficiencyModule> owner)
        { _canPublish = canPublish; _publish = publish; _owner = owner; }
        internal bool CanPresentFriend => _canPublish() && _request == null;

        internal bool PresentFriend(LeagueEfficiencyModule module, LeagueConversationSnapshot snapshot)
        {
            if (!CanPresentFriend || !ReferenceEquals(module, _owner()) || snapshot?.Friend == null) return false;
            Publish(module, snapshot, UiTextRuntime.Text(UiTextKeys.LeagueFriendChatOpened), "friend-chat-open");
            return true;
        }
        private sealed class Command
        {
            public Command() { }
            public int Revision { get; set; }
            public int Index { get; set; }
            public string Action { get; set; }
            public string Message { get; set; }
        }
        private sealed class ArchiveCommand
        {
            public ArchiveCommand() { }
            public int Revision { get; set; }
            public int Index { get; set; }
            public string Action { get; set; }
            public string Query { get; set; }
            public bool Confirm { get; set; }
        }
        private static bool ParseArchive(string message, out ArchiveCommand command, out LeagueConversationArchiveAction action)
        {
            const string route = Prefix + "archive:";
            command = null; action = LeagueConversationArchiveAction.Search;
            if (message == null || message.Length > 2048 || !message.StartsWith(route, StringComparison.Ordinal)) return false;
            try { command = new JavaScriptSerializer { MaxJsonLength = 2048, RecursionLimit = 6 }
                .Deserialize<ArchiveCommand>(message.Substring(route.Length)); }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            return command != null && command.Revision > 0 && LeagueConversationArchive.ValidQuery(command.Query) &&
                Enum.TryParse(command.Action, false, out action) && Enum.IsDefined(typeof(LeagueConversationArchiveAction), action) &&
                action.ToString() == command.Action && (action == LeagueConversationArchiveAction.Clear) == command.Confirm &&
                (action != LeagueConversationArchiveAction.ClearMatches || !string.IsNullOrWhiteSpace(command.Query)) &&
                (action == LeagueConversationArchiveAction.Save ? command.Index > 0 && command.Index <= 1000 : command.Index == 0);
        }
        private static bool Parse(string message, out Command command, out LeagueConversationAction action)
        {
            command = null; action = LeagueConversationAction.View;
            if (message == null || message.Length > 4096 || !message.StartsWith(Prefix + "apply:", StringComparison.Ordinal)) return false;
            try { command = new JavaScriptSerializer { MaxJsonLength = 4096, RecursionLimit = 8 }
                .Deserialize<Command>(message.Substring((Prefix + "apply:").Length)); }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            return command != null && command.Revision > 0 && command.Index > 0 && command.Index <= 1000 &&
                command.Message != null && command.Message.Length <= LeagueQuickMessagePresets.MaximumMessageLength &&
                Enum.TryParse(command.Action, false, out action) && Enum.IsDefined(typeof(LeagueConversationAction), action) &&
                action.ToString() == command.Action && (action != LeagueConversationAction.Send ||
                    command.Message.Length > 0 && LeagueQuickMessagePresets.NormalizeMessage(command.Message) == command.Message);
        }
        internal static bool Recognizes(string message)
        {
            Command command; LeagueConversationAction action;
            return message == Prefix + "read" || Parse(message, out command, out action) || ParseArchive(message, out _, out _);
        }
        internal async void Handle(string message)
        {
            if (!_canPublish() || _request != null) return;
            var module = _owner();
            if (module == null) { Publish(null, null, UiTextRuntime.Text(UiTextKeys.LeagueSocialUnavailable)); return; }
            var read = message == Prefix + "read";
            var archive = ParseArchive(message, out var archiveCommand, out var archiveAction);
            Command command = null; var action = LeagueConversationAction.View;
            if (archive)
            {
                if (_snapshot == null || archiveCommand.Revision != _revision)
                { Publish(module, null, LeagueConversationService.Status("stale")); return; }
            }
            else if (!read)
            {
                if (!Parse(message, out command, out action)) return;
                var target = _snapshot?.At(command.Index);
                if (command.Revision != _revision || target == null || !_snapshot.Allows(action, target.Id))
                { Publish(module, null, LeagueConversationService.Status("stale")); return; }
            }
            var expected = _snapshot; var source = new CancellationTokenSource(); _request = source;
            _publish("{\"type\":\"conversation-loading\"}");
            try
            {
                if (read)
                {
                    var snapshot = await module.ReadConversationsAsync(source.Token);
                    if (Current(module, source)) Publish(module, snapshot, null);
                }
                else if (archive)
                {
                    string exportPath = null;
                    if (archiveAction == LeagueConversationArchiveAction.Export)
                    {
                        // Run the system dialog after WebView2 returns from its message callback.
                        await Task.Yield();
                        if (!Current(module, source)) return;
                        exportPath = LeagueConversationPanel.ChooseArchiveExport(Form.ActiveForm);
                        if (!Current(module, source)) return;
                        if (exportPath == null) { _publish("{\"type\":\"conversation-archive-cancelled\"}"); return; }
                    }
                    string deleteStamp = null;
                    if (archiveAction == LeagueConversationArchiveAction.ClearMatches)
                    {
                        var preview = _archiveView;
                        await Task.Yield();
                        if (!Current(module, source)) return;
                        if (preview?.Query != archiveCommand.Query.Trim() ||
                            !LeagueConversationPanel.ConfirmClearMatches(Form.ActiveForm, preview))
                        { if (Current(module, source)) _publish("{\"type\":\"conversation-archive-cancelled\"}"); return; }
                        if (!Current(module, source) || !ReferenceEquals(preview, _archiveView)) return;
                        deleteStamp = preview.DeleteStamp;
                    }
                    var result = await module.ArchiveConversationsAsync(expected, archiveAction, archiveCommand.Index, archiveCommand.Query,
                        exportPath, source.Token, deleteStamp);
                    if (Current(module, source))
                        Publish(module, result.Snapshot, LeagueConversationService.Status(result.State), result.State, result.Archive);
                }
                else
                {
                    var result = await module.ApplyConversationAsync(expected, action, command.Index, command.Message, source.Token);
                    if (Current(module, source)) Publish(module, result.Snapshot, LeagueConversationService.Status(result.State), result.State);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (Current(module, source))
                    Publish(module, null, UiTextRuntime.Text(archive ? UiTextKeys.LeagueArchiveFailed : UiTextKeys.LeagueSocialUnavailable));
            }
            finally
            {
                if (ReferenceEquals(_request, source)) _request = null;
                source.Dispose();
            }
        }
        private bool Current(LeagueEfficiencyModule module, CancellationTokenSource source)
        {
            return _canPublish() && ReferenceEquals(_request, source) && !source.IsCancellationRequested && ReferenceEquals(module, _owner());
        }
        private void Publish(LeagueEfficiencyModule module, LeagueConversationSnapshot state, string status, string result = null,
            LeagueConversationArchive.View archive = null)
        {
            if (!_canPublish()) return;
            var resetDisplayKeywords = _snapshot?.SameOwner(state) != true;
            _snapshot = state; _archiveView = archive; _revision++;
            _publish(new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }.Serialize(new
            {
                type = "conversation-state", revision = _revision, available = state != null, result,
                friendTarget = state?.Friend != null,
                resetDisplayKeywords,
                status = status ?? (state == null ? UiTextRuntime.Text(UiTextKeys.LeagueSocialUnavailable) : ""),
                active = state == null ? "" : state.ActiveLabel,
                selected = state == null ? 0 : state.IndexOf(state.SelectedId ?? state.ActiveId),
                detailIndex = state == null ? 0 : state.IndexOf(state.SelectedId),
                archiveAvailable = LeagueConversationArchive.Supports(LeagueQueueHistory.Platform(state?.Owner), state?.Self),
                archive = archive == null ? null : new
                {
                    query = archive.Query, matched = archive.Matched, count = archive.Count, canClearMatches = archive.DeleteStamp != null,
                    summaryTemplate = UiTextRuntime.Text(UiTextKeys.LeagueArchiveResults),
                    moreMatchesTemplate = UiTextRuntime.Text(UiTextKeys.LeagueArchiveMoreMatches),
                    rows = archive.Rows.Select(row => new { conversation = row.Conversation, sender = row.Sender,
                        time = row.Timestamp, body = LeagueConversationService.DisplayBody(row.Body),
                        note = row.ObservedChange == null ? null : UiTextRuntime.Text(UiTextKeys.LeagueArchiveObservedChange) }).ToArray()
                },
                historyKnown = state != null && state.Messages != null,
                historyLimited = state != null && state.Messages != null && state.Messages.Count > 80,
                rows = state == null ? new object[0] : state.Entries.Select((x, i) => new
                {
                    index = i + 1, label = x.Label, canActivate = state.Allows(LeagueConversationAction.Activate, x.Id),
                    canDeactivate = state.Allows(LeagueConversationAction.Deactivate, x.Id),
                    canSend = state.Allows(LeagueConversationAction.Send, x.Id)
                }).ToArray(),
                members = state == null || state.Members == null ? null : state.Members.Select(x =>
                    string.IsNullOrWhiteSpace(x.Name) ? UiTextRuntime.Text(UiTextKeys.LeagueConversationUnknownMember) : x.Name).ToArray(),
                history = state == null ? new object[0] : state.VisibleMessages().Select(x => new
                {
                    sender = state.SenderLabel(x), time = x.Time.HasValue ? x.Time.Value.ToLocalTime().ToString("HH:mm") : "",
                    body = LeagueConversationService.DisplayBody(x.Body), self = x.IsSelf(state)
                }).ToArray(),
                presets = module == null || state == null ? new string[0] : LeagueQuickMessagePresets.Parse(module.QuickMessagePresetsJson)
                    .Where(x => x.Length > 0).ToArray()
            }));
        }
        internal void Cancel(bool publish)
        {
            var source = _request; _request = null; _snapshot = null; _archiveView = null; _revision++;
            if (source != null) source.Cancel();
            if (publish && _canPublish()) _publish("{\"type\":\"conversation-reset\"}");
        }
        internal static void ValidateForSmokeTest()
        {
            const string good = "room:chat:apply:{\"Revision\":2,\"Index\":1,\"Action\":\"Send\",\"Message\":\"hello\"}";
            const string clear = "room:chat:archive:{\"Revision\":2,\"Index\":0,\"Action\":\"Clear\",\"Query\":\"\",\"Confirm\":true}";
            if (!Recognizes("room:chat:read") || !Recognizes(good) ||
                Recognizes(good.Replace("\"Send\"", "\"99\"")) || Recognizes(good.Replace("\"Index\":1", "\"Index\":0")) ||
                Recognizes(good.Replace("\"hello\"", "\"\"")) || Recognizes("room:chat:apply:{broken") ||
                !Recognizes(clear) || Recognizes(clear.Replace("true", "false")) || Recognizes(clear.Replace("\"Index\":0", "\"Index\":1")) ||
                Recognizes(clear.Replace("\"Clear\"", "\"4\"")))
                throw new InvalidOperationException("Conversation command contract changed.");
        }
    }
}
