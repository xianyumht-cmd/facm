using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.League
{
    internal static class LeagueFriendPresenceSmokeTest
    {
        internal static async Task ValidateAsync()
        {
            var scalar = char.ConvertFromUtf32(0x20000);
            Require(LeagueFriendPresenceReminder.NotificationLabel(" 开\u202e黑\n好友 ", " 123 ") == "开黑 好友#123" &&
                LeagueFriendPresenceReminder.NotificationLabel("\u202e\n", "123") == null &&
                LeagueFriendPresenceReminder.NotificationLabel(new string('a', 47) + scalar, null) == new string('a', 47) &&
                LeagueFriendPresenceReminder.NotificationLabel(new string('a', 46) + scalar, "123") == new string('a', 46) + scalar,
                "Tray names must stay on one line, preserve full Unicode scalars, and never render a nameless tag.");
            const string friendFrame = "[8,\"OnJsonApiEvent\",{\"eventType\":\"Update\",\"uri\":\"/lol-chat/v1/friends\",\"data\":[]}]";
            Require(LeagueChatEventStream.TryParse(friendFrame, out var message) && message.FriendsChanged &&
                message.ConversationId == null && !LeagueChatEventStream.TryParse(friendFrame.Replace("/friends", "/friend-counts"), out _) &&
                !LeagueChatEventStream.TryParse(friendFrame.Replace("Update", "Unknown"), out _),
                "Only valid collection notifications may request a friend presence read.");
            const string accountEvent = "[8,\"OnJsonApiEvent\",{\"eventType\":\"Update\",\"uri\":\"/lol-chat/v1/me\",\"data\":{\"availability\":\"chat\"}}]";
            Require(LeagueChatEventStream.TryParse(accountEvent, out message) && !message.SelfAccountBoundary &&
                LeagueChatEventStream.TryParse(accountEvent.Replace("Update", "Delete"), out message) && message.SelfAccountBoundary &&
                LeagueChatEventStream.TryParse(accountEvent.Replace("Update", "Create"), out message) && message.SelfAccountBoundary,
                "Only an explicit account create/delete event retires the baseline.");
            var largeRoster = friendFrame.Replace("[]", "[\"" + new string('x', 70000) + "\"]");
            Require(!LeagueChatEventStream.TryParse(largeRoster, out _) &&
                LeagueChatEventStream.TryParse(largeRoster, out message, true) && message.FriendsChanged &&
                !LeagueChatEventStream.TryParse(largeRoster.Replace("/friends", "/friend-counts"), out _, true),
                "Only the opted-in friend collection can exceed the ordinary frame limit.");
            var root = Path.Combine(Path.GetTempPath(), "ggman-presence-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(root, "settings.txt");
            var client = new Fixture();
            var session = client.Session;
            var deliveries = new List<string>();
            var guards = new List<Func<bool>>();
            var clock = Stopwatch.Frequency;
            var reminder = new LeagueFriendPresenceReminder(client, () => client.Session, () => client.Session,
                (text, guard) => { deliveries.Add(text); guards.Add(guard); }, path, () => clock);
            var social = new LeagueSocialManagementService(client, client, () => client.Session, reminder);
            var token = CancellationToken.None;
            try
            {
                Require(!reminder.HasPreferences && !File.Exists(path), "Friend reminders must be opt-in.");
                var view = await social.ReadAsync(token).ConfigureAwait(false);
                Require(view.At(1).PresenceReminder == false && view.At(2).PresenceReminder == null,
                    "Unverifiable friend keys became eligible for notifications.");
                Require(!LeagueSocialManagementService.TryBuild(view, LeagueSocialAction.FriendPresenceOn, 1, -1, "",
                    out _, out _, out _), "Local settings must not build a League Client mutation.");
                var saved = await social.ApplyAsync(view, LeagueSocialAction.FriendPresenceOn, 1, -1, "", token).ConfigureAwait(false);
                Require(saved.State == "confirmed" && reminder.HasPreferences &&
                    !File.ReadAllText(path).Contains("friend-puuid") && client.Writes == 0, "Preference was not saved locally and privately.");
                var reloaded = new LeagueFriendPresenceReminder(client, () => client.Session, () => client.Session, (_, __) => { }, path);
                var fresh = await new LeagueSocialManagementService(client, client, () => client.Session, reloaded)
                    .ReadAsync(token).ConfigureAwait(false);
                Require(fresh.At(1).PresenceReminder == true, "Saved preference did not survive restart.");
                using (var observer = new LeagueFriendPresenceReminder.Observer(reminder, session))
                using (var lifetime = new CancellationTokenSource())
                {
                    var unexpectedRoster = false;
                    client.OnAccountRead = () => client.Session = new LeagueClientSession(
                        "LeagueClientUx", 42, 5001, "replacement-fixture", "https", "smoke", "HN1", "TENCENT");
                    client.OnRosterRead = () => unexpectedRoster = true;
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    Require(!unexpectedRoster && deliveries.Count == 0,
                        "A replacement session returned while reading the account must not receive an old roster request.");
                    client.Session = session;
                    client.OnAccountRead = null;
                    client.OnRosterRead = null;
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    Require(deliveries.Count == 0, "Baseline generated a notification.");
                    client.Availability = "chat";
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    Require(deliveries.Count == 1 && deliveries[0].Contains("Watched") && guards[0](),
                        "Offline to online transition was not delivered.");
                    client.Availability = "away";
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    Require(deliveries.Count == 1, "Online availability changes duplicated notifications.");
                    clock += 5L * Stopwatch.Frequency - 1;
                    Require(guards[0](), "A still-current, unchanged observation expired before its UI budget.");
                    clock++;
                    Require(!guards[0](), "A late tray callback must not deliver a stale friend transition.");
                    client.OmitWatched = true;
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    Require(deliveries.Count == 1 && !guards[0](), "Disappearance was interpreted as offline.");
                    client.OmitWatched = false;
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    client.Availability = "offline";
                    await observer.SampleAsync(lifetime.Token).ConfigureAwait(false);
                    Require(deliveries.Count == 2 && guards[1](), "Online to offline transition was not delivered.");
                    client.Account = "other-puuid";
                    observer.VerifyAccount(resetBaseline: true);
                    Require(!guards[1](), "An account invalidation did not retire the queued notification.");
                    var other = await social.ReadAsync(token).ConfigureAwait(false);
                    Require(other.At(1).PresenceReminder == false, "Another account inherited the watch preference.");
                    var rejected = await social.ApplyAsync(saved.Snapshot, LeagueSocialAction.FriendPresenceOff, 1, -1, "", token)
                        .ConfigureAwait(false);
                    Require(rejected.State == "stale" && reminder.HasPreferences && client.Writes == 0,
                        "An account replacement could clear the earlier account's preference.");
                }
                client.Account = "self-puuid";
                client.Availability = "chat";
                using (var observer = new LeagueFriendPresenceReminder.Observer(reminder, session))
                {
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    Require(deliveries.Count == 2, "A reconnect reported an initial online friend as a transition.");
                    client.Availability = "offline";
                    client.OnRosterRead = () => observer.VerifyAccount(resetBaseline: true);
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    client.OnRosterRead = null;
                    Require(deliveries.Count == 2, "A delayed roster read notified across an account boundary.");
                    client.Availability = "chat";
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    Require(deliveries.Count == 2, "The fresh baseline was treated as a transition.");
                    observer.VerifyAccount();
                    client.Availability = "offline";
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    Require(deliveries.Count == 3 && guards[2](),
                        "An ordinary self-presence update suppressed a verified friend transition.");
                    observer.VerifyAccount(resetBaseline: true);
                    Require(!guards[2](), "A queued delivery survived an explicit account boundary.");
                    client.Availability = "chat";
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    client.Availability = "offline";
                    client.DelayConfirmation = true;
                    client.ConfirmationReads = 0;
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    Require(client.ConfirmationReads == 2 && deliveries.Count == 3,
                        "A response returned after its deadline still reported a friend transition.");
                    client.DelayConfirmation = false;
                    client.Availability = "chat";
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    Require(deliveries.Count == 3, "The timed-out sample became the next comparison baseline.");
                    client.Availability = "offline";
                    await observer.SampleAsync(token).ConfigureAwait(false);
                    Require(deliveries.Count == 4 && guards[3](), "Fresh presence notifications failed after a timeout.");
                    var reverted = await social.ApplyAsync(saved.Snapshot, LeagueSocialAction.FriendPresenceOff, 1, -1, "", token)
                        .ConfigureAwait(false);
                    Require(reverted.State == "confirmed" && reverted.Snapshot.At(1).PresenceReminder == false &&
                        !reminder.HasPreferences && client.Writes == 0, "Turning off the preference failed to remove it locally.");
                }
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class Fixture : ILeagueClientApi, ILeagueSocialWriteApi
        {
            internal LeagueClientSession Session = new LeagueClientSession("LeagueClientUx", 42, 5001, "fixture", "https", "smoke", "HN1", "TENCENT");
            internal string Account = "self-puuid", Availability = "offline";
            internal bool OmitWatched;
            internal int Writes;
            internal Action OnRosterRead, OnAccountRead;
            internal bool DelayConfirmation;
            internal int ConfirmationReads;

            public Task<byte[]> TryGetBytesAsync(string path, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var json = path == LeaguePostGameAutomationController.CurrentSummonerPath ? "{\"puuid\":\"" + Account + "\"}" :
                    path == LeaguePostGameAutomationController.GameflowPhasePath ? "\"Lobby\"" :
                    path == LeagueSocialManagementService.FriendsPath ?
                        (OmitWatched ? "[" : "[{\"id\":\"a-friend\",\"puuid\":\"friend-puuid\",\"gameName\":\"Watched\",\"availability\":\"" +
                            Availability + "\"},") + "{\"id\":\"b-friend\",\"gameName\":\"No identity\",\"availability\":\"chat\"}]" : "[]";
                if (path == LeagueSocialManagementService.FriendsPath) OnRosterRead?.Invoke();
                if (path == LeaguePostGameAutomationController.CurrentSummonerPath) OnAccountRead?.Invoke();
                if (DelayConfirmation && path == LeaguePostGameAutomationController.CurrentSummonerPath && ++ConfirmationReads == 2)
                    return ReturnAtDeadlineAsync(json, token);
                return Task.FromResult(Encoding.UTF8.GetBytes(json));
            }

            private static async Task<byte[]> ReturnAtDeadlineAsync(string json, CancellationToken token)
            {
                try { await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                return Encoding.UTF8.GetBytes(json);
            }

            public Task<LeagueClientWriteResponse> TryApplySocialAsync(LeagueSocialSnapshot expected,
                LeagueSocialAction action, int index, int group, string text, CancellationToken token)
            {
                Writes++;
                throw new InvalidOperationException("Presence smoke test must not issue a client write.");
            }
        }
    }
}
