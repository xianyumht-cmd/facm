using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal interface ILeagueMatchmakingWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendAsync(
            string method,
            string path,
            CancellationToken cancellationToken);
    }

    internal interface ILeagueScopedMatchmakingWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendScopedAsync(string method, string path,
            LeagueClientSession expected, CancellationToken token);
        Task<LeagueClientWriteResponse> TrySendScopedNoticeAsync(string conversationId, string message,
            LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueLobbyRoomWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyRoomAsync(LeagueLobbyRoomAction action, long value,
            LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueLobbyCustomWriteApi
    {
        Task<LeagueClientWriteResponse> TryCreateCustomAsync(LeagueLobbyRoomAction action, long value,
            LeagueLobbyCustomOptions options, LeagueClientSession expected, CancellationToken token);
    }

    internal interface ILeagueLobbyLockedJoinWriteApi
    {
        Task<LeagueClientWriteResponse> TryJoinLockedRoomAsync(LeagueLobbyRoomSnapshot snapshot,
            long value, string password, CancellationToken token);
    }

    internal interface ILeagueLobbyRoomChoiceWriteApi
    {
        Task<LeagueClientWriteResponse> TryApplyRoomChoiceAsync(LeagueLobbyRoomSnapshot snapshot,
            LeagueLobbyRoomAction action, long value, string uuid, CancellationToken token);
    }

    internal interface ILeagueLobbyInviteWriteApi
    {
        Task<LeagueClientWriteResponse> TryInviteAsync(long summonerId, CancellationToken cancellationToken);
    }

    internal interface ILeagueLobbyNoticeWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendNoticeAsync(string conversationId, string message, CancellationToken cancellationToken);
    }

    internal interface ILeagueChampSelectSideWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendSideAsync(
            string conversationId, string message, bool visibleToTeam, CancellationToken cancellationToken);
    }

    internal interface ILeagueQuickMessageWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendQuickMessageAsync(
            LeagueClientSession session, string conversationId, string message, CancellationToken cancellationToken);
    }

    internal interface ILeagueTaggedPlayerNoticeWriteApi
    {
        Task<LeagueClientWriteResponse> TrySendTaggedNoticeAsync(
            LeagueClientSession session, string conversationId, string message, CancellationToken token);
    }

    internal sealed class LeagueMatchmakingWriteApiClient : ILeagueMatchmakingWriteApi, ILeagueScopedMatchmakingWriteApi, ILeagueLobbyRoomWriteApi, ILeagueLobbyRoomChoiceWriteApi, ILeagueLobbyCustomWriteApi, ILeagueLobbyLockedJoinWriteApi, ILeagueLootWriteApi, ILeagueLootCraftWriteApi, ILeagueMassDisenchantWriteApi, ILeagueMissionWriteApi, ILeagueSeriesOptWriteApi, ILeagueProgressRewardWriteApi, ILeagueGenericGrantWriteApi, ILeagueEventRewardWriteApi, ILeagueStoreCatalogWriteApi, ILeagueStorePurchaseWriteApi, ILeagueSocialWriteApi, ILeagueConversationWriteApi, ILeagueFriendConversationWriteApi, ILeaguePostgameSocialWriteApi, ILeagueLobbyInviteWriteApi, ILeagueLobbyNoticeWriteApi, ILeagueChampSelectSideWriteApi, ILeaguePrivateChatWriteApi, ILeagueQuickMessageWriteApi, ILeagueTaggedPlayerNoticeWriteApi, IDisposable
    {
        internal const string SearchPath = "/lol-lobby/v2/lobby/matchmaking/search";
        internal const string AcceptPath = "/lol-matchmaking/v1/ready-check/accept";
        internal const string InvitationsPrefix = "/lol-lobby/v2/received-invitations/";
        internal const string PromotePrefix = "/lol-lobby/v2/lobby/members/";
        internal const string OutgoingInvitationsPath = "/lol-lobby/v2/lobby/invitations";
        internal const string ConversationsPrefix = "/lol-chat/v1/conversations/";

        private readonly LeagueClientSessionProvider _sessions;
        private readonly LeagueSessionHttpClientPool _clients = new LeagueSessionHttpClientPool();
        private bool _disposed;

        public LeagueMatchmakingWriteApiClient(LeagueClientSessionProvider sessions)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        }

        public async Task<LeagueClientWriteResponse> TrySendAsync(
            string method,
            string path,
            CancellationToken cancellationToken)
        {
            var verb = (method ?? string.Empty).Trim().ToUpperInvariant();
            var normalizedPath = NormalizePath(path);
            if (!IsAllowedTarget(verb, normalizedPath))
                throw new ArgumentException("LCU write target is not allowed by the Gate 7 transport.", nameof(path));

            return await SendAllowedAsync(verb, normalizedPath, null, cancellationToken).ConfigureAwait(false);
        }

        public Task<LeagueClientWriteResponse> TrySendScopedAsync(string method, string path,
            LeagueClientSession expected, CancellationToken token)
        {
            var verb = (method ?? string.Empty).Trim().ToUpperInvariant();
            var normalizedPath = NormalizePath(path);
            if (expected == null || !IsAllowedTarget(verb, normalizedPath))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(verb, normalizedPath, null, token, expected);
        }

        public Task<LeagueClientWriteResponse> TrySendScopedNoticeAsync(string conversationId, string message,
            LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !IsSafeConversationId(conversationId))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", ConversationsPrefix + conversationId + "/messages",
                BuildRoomNoticeJson(conversationId, message), token, expected);
        }

        public Task<LeagueClientWriteResponse> TryApplyRoomAsync(LeagueLobbyRoomAction action, long value,
            LeagueClientSession expected, CancellationToken token)
        {
            string method, path, body;
            if (expected == null || !TryBuildRoomRequest(action, value, out method, out path, out body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(method, path, body, token, expected);
        }

        internal static bool TryBuildLootRequest(LeagueLootAction action, string id, out string method, out string path)
        {
            method = path = null;
            if (action == LeagueLootAction.Refresh && id == null)
            { method = "POST"; path = LeagueRewardsOverviewService.RefreshPath; return true; }
            if (action == LeagueLootAction.Acknowledge && LeagueLobbyRoomService.SafeSegment(id))
            { method = "DELETE"; path = LeagueRewardsOverviewService.PlayerLootPath + "/" + id + "/new-notification"; return true; }
            if (action == LeagueLootAction.MilestoneClaim && LeagueLobbyRoomService.SafeSegment(id))
            { method = "POST"; path = LeagueRewardsOverviewService.MilestoneGroupPath + id + "/claim"; return true; }
            if (action == LeagueLootAction.Redeem && LeagueLobbyRoomService.SafeSegment(id))
            { method = "POST"; path = LeagueRewardsOverviewService.PlayerLootPath + "/" + id + "/redeem"; return true; }
            return false;
        }

        internal static bool TryBuildMissionRequest(LeagueLootAction action, string id, string group, out string path, out string body)
        {
            path = body = null;
            if (!LeagueLobbyRoomService.SafeSegment(id)) return false;
            var serializer = new JavaScriptSerializer();
            if (action == LeagueLootAction.MissionClaim && !string.IsNullOrWhiteSpace(group) &&
                group.Length <= 128 && !group.Any(char.IsControl))
            {
                path = "/lol-missions/v1/player/" + id;
                body = serializer.Serialize(new { rewardGroups = new[] { group } });
                return true;
            }
            if (action == LeagueLootAction.MissionViewed && group == null)
            {
                return TryBuildMissionViewedRequest(new[] { id }, out path, out body);
            }
            return false;
        }

        internal static bool TryBuildMissionViewedRequest(string[] ids, out string path, out string body)
        {
            path = body = null;
            if (ids == null || ids.Length == 0 || ids.Length > LeagueRewardsOverviewService.MaxMissionBatch ||
                ids.Any(x => !LeagueLobbyRoomService.SafeSegment(x)) ||
                ids.Distinct(StringComparer.Ordinal).Count() != ids.Length) return false;
            path = "/lol-missions/v1/player";
            body = new JavaScriptSerializer().Serialize(new { missionIds = ids, seriesIds = new string[0] });
            return true;
        }

        public Task<LeagueClientWriteResponse> TryMarkMissionsViewedAsync(string[] ids, LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !TryBuildMissionViewedRequest(ids, out var path, out var body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("PUT", path, body, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryApplyMissionAsync(LeagueLootAction action, string id, string group,
            LeagueClientSession expected, CancellationToken token)
        {
            string path, body;
            if (expected == null || !TryBuildMissionRequest(action, id, group, out path, out body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("PUT", path, body, token, expected);
        }

        internal static bool TryBuildSeriesOptRequest(string id, bool numeric, out string body)
        {
            body = null;
            if (!LeagueLobbyRoomService.SafeSegment(id)) return false;
            object value = id;
            if (numeric)
            {
                if (!int.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ||
                    number <= 0 || number.ToString(System.Globalization.CultureInfo.InvariantCulture) != id) return false;
                value = number;
            }
            body = new JavaScriptSerializer().Serialize(new { option = "OPT_IN", seriesId = value });
            return true;
        }

        public Task<LeagueClientWriteResponse> TryOptSeriesAsync(string id, bool numeric, LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !TryBuildSeriesOptRequest(id, numeric, out var body)) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("PUT", LeagueRewardsOverviewService.SeriesOptPath, body, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryClaimEventRewardsAsync(string id, LeagueClientSession expected, CancellationToken token)
        {
            var path = LeagueProgressRewardSource.EventRewardPath(id, true);
            if (expected == null || path == null) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", path, null, token, expected);
        }

        internal static bool TryBuildGenericGrantRequest(LeagueProgressSelection selection, out string path, out string body)
        {
            path = body = null;
            if (!LeagueProgressRewardSource.ValidSelections(new[] { selection })) return false;
            path = LeagueProgressRewardSource.SingleSelectPath(selection.GrantId);
            body = new JavaScriptSerializer().Serialize(new { grantId = selection.GrantId, rewardGroupId = selection.GroupId, selections = selection.RewardIds });
            return true;
        }

        public Task<LeagueClientWriteResponse> TrySelectGrantAsync(LeagueProgressSelection selected, LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !TryBuildGenericGrantRequest(selected, out var path, out var body)) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", path, body, token, expected);
        }

        internal static bool TryBuildProgressRewardRequest(LeagueProgressSelection[] selections, out string body)
        {
            body = null;
            if (!LeagueProgressRewardSource.ValidSelections(selections)) return false;
            body = new JavaScriptSerializer().Serialize(selections.Select(x => new
            {
                grantId = x.GrantId, rewardGroupId = x.GroupId, selections = x.RewardIds
            }).ToArray());
            return true;
        }

        public Task<LeagueClientWriteResponse> TryPurchaseStoreAsync(LeagueStorePurchasePlan plan, LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !string.Equals(expected.Region, "TENCENT", StringComparison.OrdinalIgnoreCase) ||
                !LeagueStoreCatalogSource.TryBuildRequest(plan, out var body)) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", LeagueStoreCatalogSource.PurchasePath, body, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryRefreshStoreCatalogAsync(LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", LeagueStoreCatalogSource.DigestPath, null, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryClaimProgressRewardsAsync(LeagueProgressSelection[] selections,
            LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !TryBuildProgressRewardRequest(selections, out var body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", LeagueProgressRewardSource.SelectPath, body, token, expected);
        }

        internal static bool TryBuildMassRequest(LeagueLootRecipe plan, out string body)
        {
            body = null;
            if (plan == null || plan.Type != "MASS_DISENCHANT" || plan.MaxRepeat != 1 || plan.MassEntries == null ||
                plan.MassEntries.Length == 0 || plan.MassEntries.Length > LeagueRewardsOverviewService.MaxCraftRepeat ||
                plan.Inputs == null || plan.Outputs == null || plan.MassOptions == null ||
                plan.MassCap < 1 || plan.MassCap > LeagueRewardsOverviewService.MaxCraftRepeat) return false;
            var entries = plan.MassEntries;
            if (entries.Any(x => x == null || !LeagueLobbyRoomService.SafeSegment(x.LootId) ||
                !LeagueLobbyRoomService.SafeSegment(x.LootName) || x.LootName != x.LootId || !LeagueLobbyRoomService.SafeSegment(x.RecipeName) ||
                !LeagueLobbyRoomService.SafeSegment(x.CurrencyId) || x.Repeat <= 0 || x.Repeat > LeagueRewardsOverviewService.MaxCraftRepeat ||
                x.UnitValue <= 0 || x.UnitValue > int.MaxValue || x.LootId == x.CurrencyId) ||
                entries.Sum(x => x.Repeat) > plan.MassCap ||
                entries.Any(x => x.Repeat > x.Maximum || !plan.MassOptions.Any(option => x.SameOption(option))) ||
                entries.Select(x => x.LootName).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
                entries.Select(x => x.LootId).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
                plan.Inputs.Count != entries.Length || entries.Any(x => !plan.Inputs.TryGetValue(x.LootId, out var n) || n != x.Repeat) ||
                plan.Outputs.Keys.Any(plan.Inputs.ContainsKey)) return false;
            var gains = entries.GroupBy(x => x.CurrencyId, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Sum(y => y.UnitValue * y.Repeat));
            if (gains.Count != plan.Outputs.Count || gains.Any(x => !plan.Outputs.TryGetValue(x.Key, out var n) || n != x.Value || n > int.MaxValue)) return false;
            body = new JavaScriptSerializer().Serialize(entries.Select(x => new { recipeName = x.RecipeName,
                lootNames = new[] { x.LootName }, repeat = x.Repeat }).ToArray());
            return true;
        }

        public Task<LeagueClientWriteResponse> TryMassDisenchantAsync(LeagueLootRecipe plan, LeagueClientSession expected, CancellationToken token)
        {
            if (expected == null || !TryBuildMassRequest(plan, out var body)) return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", "/lol-loot/v1/craft/mass", body, token, expected);
        }

        internal static bool TryBuildCraftRequest(LeagueLootRecipe recipe, int repeat, out string path, out string body)
        {
            path = body = null;
            if (recipe == null || recipe.HasSlotPicker || !LeagueLobbyRoomService.SafeSegment(recipe.Id) ||
                recipe.Inputs == null || recipe.Inputs.Count == 0 || recipe.Outputs == null ||
                recipe.SlotIds == null || recipe.SlotIds.Length == 0 || recipe.SlotIds.Length > 8 ||
                recipe.Requirement != "" ||
                recipe.ReceiptDriven != (LeagueRewardsOverviewService.UsesCraftReceipt(recipe.Type) ||
                    recipe.Type == "FORGE" && recipe.ReceiptDriven && !recipe.ForceMaximum) ||
                (!recipe.ReceiptDriven && (recipe.Outputs.Count == 0 || (recipe.Type != "FORGE" && recipe.Type != "DISENCHANT"))) ||
                (recipe.ReceiptDriven && (recipe.Outputs.Count != 0 || repeat > (recipe.Type == "OPEN" ? 10 : 1))) ||
                recipe.ForceMaximum && (recipe.Type != "FORGE" || recipe.SlotIds.Length != 1 || recipe.Inputs.Count != 1 || recipe.ReceiptDriven) ||
                !recipe.AcceptsRepeat(repeat)) return false;
            if (recipe.SlotIds.Any(x => !LeagueLobbyRoomService.SafeSegment(x) || !recipe.Inputs.ContainsKey(x)) ||
                recipe.Inputs.Any(x => !LeagueLobbyRoomService.SafeSegment(x.Key) || x.Value <= 0 ||
                    !recipe.SlotIds.Contains(x.Key, StringComparer.Ordinal)) ||
                recipe.Outputs.Any(x => !LeagueLobbyRoomService.SafeSegment(x.Key) || x.Value <= 0 ||
                    recipe.Inputs.ContainsKey(x.Key) || x.Key.StartsWith("LOOTTABLE", StringComparison.OrdinalIgnoreCase))) return false;
            path = "/lol-loot/v1/recipes/" + recipe.Id + "/craft?repeat=" + repeat.ToString(CultureInfo.InvariantCulture);
            body = new JavaScriptSerializer().Serialize(recipe.SlotIds);
            return true;
        }

        public Task<LeagueClientWriteResponse> TryCraftLootAsync(LeagueLootRecipe recipe, int repeat,
            LeagueClientSession expected, CancellationToken token)
        {
            string path, body;
            if (expected == null || !TryBuildCraftRequest(recipe, repeat, out path, out body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", path, body, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryApplyLootAsync(LeagueLootAction action, string id,
            LeagueClientSession expected, CancellationToken token)
        {
            string method, path;
            if (expected == null || !TryBuildLootRequest(action, id, out method, out path))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(method, path, null, token, expected);
        }

        public Task<LeagueClientWriteResponse> TryCreateCustomAsync(LeagueLobbyRoomAction action, long value,
            LeagueLobbyCustomOptions options, LeagueClientSession expected, CancellationToken token)
        {
            string method, path, body;
            if (expected == null || options == null || !TryBuildRoomRequest(action, value, out method, out path, out body, options))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(method, path, body, token, expected);
        }

        internal static bool TryBuildRoomRequest(LeagueLobbyRoomAction action, long value,
            out string method, out string path, out string body, LeagueLobbyCustomOptions options = null)
        {
            method = path = body = null;
            if (options != null && (!LeagueLobbyRoomService.IsCustomCreation(action) || !options.Valid)) return false;
            const string lobby = LeagueLiveDataService.LobbyPath;
            switch (action)
            {
                case LeagueLobbyRoomAction.Queue:
                    if (!LeagueLobbyRoomService.IsQueueId(value)) return false;
                    method = "POST";
                    path = lobby;
                    body = "{\"queueId\":" + value.ToString(CultureInfo.InvariantCulture) + "}";
                    return true;
                case LeagueLobbyRoomAction.CustomCreate:
                    if (value != 5) return false;
                    method = "POST"; path = lobby;
                    body = new JavaScriptSerializer().Serialize(new
                    {
                        customGameLobby = new
                        {
                            configuration = new { gameMode = "CLASSIC", gameMutator = "", gameServerRegion = "",
                                mapId = 11, mutators = new { id = 1 }, spectatorPolicy = "NotAllowed", teamSize = 5 },
                            lobbyName = options?.Name ?? LeagueLobbyRoomService.CustomRoomName, lobbyPassword = options?.Password
                        },
                        isCustom = true
                    });
                    return true;
                case LeagueLobbyRoomAction.CustomQueue:
                    if (!LeagueLobbyRoomService.ValidCustomQueueValue(value)) return false;
                    method = "POST"; path = lobby;
                    body = new JavaScriptSerializer().Serialize(new
                    {
                        queueId = value / 100,
                        isCustom = true,
                        customGameLobby = new
                        {
                            lobbyName = options?.Name ?? LeagueLobbyRoomService.CustomRoomName, lobbyPassword = options?.Password ?? "",
                            configuration = new { teamSize = value % 100 / 10,
                                spectatorPolicy = LeagueLobbyRoomService.CustomPolicy(value % 10) }
                        }
                    });
                    return true;
                case LeagueLobbyRoomAction.CustomStart:
                    if (value != 0) return false;
                    method = "POST"; path = LeagueLobbyRoomService.CustomStartPath;
                    return true;
                case LeagueLobbyRoomAction.Leave:
                    if (value != 0) return false;
                    method = "DELETE";
                    path = lobby;
                    return true;
                case LeagueLobbyRoomAction.Positions:
                    if (!LeagueLobbyRoomService.ValidRolePair(value)) return false;
                    method = "PUT";
                    path = "/lol-lobby/v1/lobby/members/localMember/position-preferences";
                    body = new JavaScriptSerializer().Serialize(new
                    {
                        firstPreference = LeagueLobbyRoomService.RoleName(value / 10),
                        secondPreference = LeagueLobbyRoomService.RoleName(value % 10)
                    });
                    return true;
                case LeagueLobbyRoomAction.SwitchCustomTeam:
                    if (value != 100 && value != 200) return false;
                    method = "POST";
                    path = lobby + (value == 100 ? "/team/TEAM1" : "/team/TEAM2");
                    return true;
                case LeagueLobbyRoomAction.Spectator:
                    if (value != 0) return false;
                    method = "POST";
                    path = lobby + "/team/SPECTATOR";
                    return true;
                case LeagueLobbyRoomAction.Kick:
                case LeagueLobbyRoomAction.Promote:
                case LeagueLobbyRoomAction.GrantInvite:
                case LeagueLobbyRoomAction.RevokeInvite:
                    if (value <= 0) return false;
                    method = "POST";
                    path = lobby + "/members/" + value.ToString(CultureInfo.InvariantCulture) +
                        (action == LeagueLobbyRoomAction.Kick ? "/kick" : action == LeagueLobbyRoomAction.Promote
                            ? "/promote" : action == LeagueLobbyRoomAction.GrantInvite ? "/grant-invite" : "/revoke-invite");
                    return true;
                default: return false;
            }
        }

        public Task<LeagueClientWriteResponse> TryJoinLockedRoomAsync(LeagueLobbyRoomSnapshot snapshot,
            long value, string password, CancellationToken token)
        {
            if (!TryBuildLockedRoomJoin(snapshot, value, password, out var path, out var body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync("POST", path, body, token, snapshot.Owner);
        }

        internal static bool TryBuildLockedRoomJoin(LeagueLobbyRoomSnapshot snapshot, long value,
            string password, out string path, out string body)
        {
            path = body = null;
            if (snapshot?.Owner == null || !snapshot.CanJoinListedRoom(value, true) ||
                !LeagueLobbyRoomService.ValidJoinPassword(password)) return false;
            path = "/lol-lobby/v2/party/" + snapshot.ListedRoom(value).Party + "/join";
            body = new JavaScriptSerializer().Serialize(new { asSpectator = false, lobbyPassword = password });
            return true;
        }

        public Task<LeagueClientWriteResponse> TryApplyRoomChoiceAsync(LeagueLobbyRoomSnapshot snapshot,
            LeagueLobbyRoomAction action, long value, string uuid, CancellationToken token)
        {
            string method, path, body;
            if (!TryBuildRoomChoiceRequest(snapshot, action, value, uuid, out method, out path, out body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(method, path, body, token, snapshot.Owner);
        }

        internal static bool TryBuildRoomChoiceRequest(LeagueLobbyRoomSnapshot snapshot, LeagueLobbyRoomAction action,
            long value, string uuid, out string method, out string path, out string body)
        {
            method = path = body = null;
            if (snapshot == null || snapshot.Owner == null || !LeagueLobbyRoomService.IsChoiceAction(action) ||
                !snapshot.Allows(action, value) || action == LeagueLobbyRoomAction.JoinLockedListedRoom) return false;
            if (action == LeagueLobbyRoomAction.JoinListedRoom)
            {
                var party = snapshot.ListedRoom(value).Party;
                method = "POST"; path = "/lol-lobby/v2/party/" + party + "/join";
                body = "{\"asSpectator\":false}"; return true;
            }
            if (action == LeagueLobbyRoomAction.JoinFriend)
            {
                var party = snapshot.Friends.Single(x => x.Id == value).Party;
                if (!LeagueLobbyRoomService.SafeSegment(party)) return false;
                method = "POST"; path = "/lol-lobby/v2/party/" + party + "/join"; return true;
            }
            if (action == LeagueLobbyRoomAction.InviteFriend || action == LeagueLobbyRoomAction.InviteRecent)
            {
                method = "POST"; path = OutgoingInvitationsPath; body = BuildOutgoingInvitationJson(value); return true;
            }
            const string bots = "/lol-lobby/v1/lobby/custom/bots";
            if (action == LeagueLobbyRoomAction.BotPosition)
            {
                var selected = snapshot.BotForPosition(value);
                if (selected == null || !LeagueLobbyRoomService.SafeSegment(selected.Id) ||
                    !LeagueLobbyRoomService.SafeSegment(selected.Uuid)) return false;
                method = "POST"; path = bots + "/" + selected.Id + "/" + selected.Uuid;
                body = new JavaScriptSerializer().Serialize(new
                {
                    championId = selected.Champion, botDifficulty = LeagueLobbyRoomService.DifficultyName(selected.Difficulty),
                    teamId = selected.Team.ToString(CultureInfo.InvariantCulture),
                    position = LeagueLobbyRoomService.RoleName(value % 10), botUuid = selected.Uuid
                });
                return true;
            }
            LeagueLobbyBot target = null;
            if (action != LeagueLobbyRoomAction.BotAdd)
            {
                var index = action == LeagueLobbyRoomAction.BotRemove ? value : value / 1000000;
                target = snapshot.Bots[(int)index - 1];
                if (!LeagueLobbyRoomService.SafeSegment(target.Id) || !LeagueLobbyRoomService.SafeSegment(target.Uuid)) return false;
            }
            if (action == LeagueLobbyRoomAction.BotRemove)
            {
                method = "DELETE"; path = bots + "/" + target.Id + "/" + target.Uuid + "/" +
                    target.Team.ToString(CultureInfo.InvariantCulture); return true;
            }
            Guid parsed;
            if (!Guid.TryParseExact(uuid, "D", out parsed) || parsed == Guid.Empty) return false;
            method = "POST";
            path = target == null ? bots : bots + "/" + target.Id + "/" + target.Uuid;
            body = new JavaScriptSerializer().Serialize(new
            {
                championId = value % 1000000 / 100,
                botDifficulty = LeagueLobbyRoomService.DifficultyName((int)(value % 10)),
                teamId = (value % 100 / 10 * 100).ToString(CultureInfo.InvariantCulture),
                position = target == null ? snapshot.BotAddPosition(value) : target.Position,
                botUuid = uuid
            });
            return true;
        }

        public Task<LeagueClientWriteResponse> TryApplyConversationAsync(LeagueConversationSnapshot expected,
            LeagueConversationAction action, string id, string message, CancellationToken token)
        {
            string method, path, body;
            if (!LeagueConversationService.TryBuild(expected, action, id, message, out method, out path, out body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(method, path, body, token, expected.Owner);
        }

        public Task<LeagueClientWriteResponse> TryApplyPostgameSocialAsync(LeaguePostgameSocialSnapshot snapshot,
            int index, LeaguePostgameSocialAction action, string[] categories, string comment, CancellationToken token)
        {
            return LeaguePostgameSocialService.TryBuild(snapshot, index, action, categories, comment, out var method, out var path, out var body)
                ? SendAllowedAsync(method, path, body, token, snapshot.Owner) : Task.FromResult<LeagueClientWriteResponse>(null);
        }

        public Task<LeagueClientWriteResponse> TryCreateFriendConversationAsync(LeagueFriendConversation target, CancellationToken token)
        {
            return target == null ? Task.FromResult<LeagueClientWriteResponse>(null) :
                SendAllowedAsync("POST", LeagueConversationService.Path, target.CreateBody(), token, target.Owner);
        }

        public Task<LeagueClientWriteResponse> TryApplySocialAsync(LeagueSocialSnapshot expected,
            LeagueSocialAction action, int index, int group, string text, CancellationToken token)
        {
            string method, path, body;
            if (!LeagueSocialManagementService.TryBuild(expected, action, index, group, text, out method, out path, out body))
                return Task.FromResult<LeagueClientWriteResponse>(null);
            return SendAllowedAsync(method, path, body, token, expected.Owner);
        }

        public Task<LeagueClientWriteResponse> TryInviteAsync(long summonerId, CancellationToken cancellationToken)
        {
            if (!IsAllowedOutgoingInviteForSmokeTest(summonerId))
                throw new ArgumentOutOfRangeException(nameof(summonerId));
            var body = BuildOutgoingInvitationJson(summonerId);
            return SendAllowedAsync("POST", OutgoingInvitationsPath, body, cancellationToken);
        }

        public Task<LeagueClientWriteResponse> TrySendNoticeAsync(
            string conversationId, string message, CancellationToken cancellationToken)
        {
            if (!IsSafeConversationId(conversationId)) throw new ArgumentException("Invalid room conversation.", nameof(conversationId));
            return SendAllowedAsync("POST", ConversationsPrefix + conversationId + "/messages",
                BuildRoomNoticeJson(conversationId, message), cancellationToken);
        }

        public Task<LeagueClientWriteResponse> TrySendSideAsync(
            string conversationId, string message, bool visibleToTeam, CancellationToken cancellationToken)
        {
            if (!IsSafeChampionSelectConversationId(conversationId))
                throw new ArgumentException("Invalid champion-select conversation.", nameof(conversationId));
            return SendAllowedAsync("POST", ConversationsPrefix + conversationId + "/messages",
                BuildSideMessageJson(conversationId, message, visibleToTeam), cancellationToken);
        }

        public Task<LeagueClientWriteResponse> TryReplyAsync(LeagueClientSession session,
            string conversationId, string text, CancellationToken token)
        {
            if (session == null || !LeagueChatEventStream.SafeId(conversationId) || LeagueAutoReplyController.NormalizeText(text) != text || text.Length == 0)
                throw new ArgumentException("Invalid private reply.");
            return SendAllowedAsync("POST", ConversationsPrefix + conversationId + "/messages",
                new JavaScriptSerializer().Serialize(new { body = text, fromPid = "", fromSummonerId = 0,
                    id = conversationId, isHistorical = false, timestamp = "", type = "chat" }), token, session);
        }

        public Task<LeagueClientWriteResponse> TrySendQuickMessageAsync(
            LeagueClientSession session, string conversationId, string message, CancellationToken token)
        {
            if (session == null || !IsSafeConversationId(conversationId) ||
                LeagueQuickMessagePresets.NormalizeMessage(message) != message || message.Length == 0)
                throw new ArgumentException("Invalid quick message.");
            return SendAllowedAsync("POST", ConversationsPrefix + conversationId + "/messages",
                new JavaScriptSerializer().Serialize(new { body = message, fromPid = "", fromSummonerId = 0,
                    id = conversationId, isHistorical = false, timestamp = "", type = "chat" }), token, session);
        }

        public Task<LeagueClientWriteResponse> TrySendTaggedNoticeAsync(
            LeagueClientSession session, string conversationId, string message, CancellationToken token)
        {
            if (session == null) throw new ArgumentException("Authenticated client session required.", nameof(session));
            return SendAllowedAsync("POST", ConversationsPrefix + conversationId + "/messages",
                BuildTaggedNoticeJson(conversationId, message), token, session);
        }

        internal static string BuildTaggedNoticeJson(string conversationId, string message)
        {
            if (!IsSafeChampionSelectConversationId(conversationId) ||
                !LeagueTaggedPlayerReminderController.SafeReminder(message))
                throw new ArgumentException("Invalid tagged-player reminder.");
            return new JavaScriptSerializer().Serialize(new
            {
                body = message, fromPid = "", fromSummonerId = 0,
                id = conversationId, isHistorical = false, timestamp = "", type = "celebration"
            });
        }

        internal static bool IsSafeChampionSelectConversationId(string id)
        {
            return IsSafeConversationId(id) && id.IndexOf("lol-champ-select", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static string BuildSideMessageJson(string id, string message, bool visibleToTeam)
        {
            if (!IsSafeChampionSelectConversationId(id)) throw new ArgumentException("Invalid champion-select conversation.", nameof(id));
            if (string.IsNullOrWhiteSpace(message) || message.Length > 128 || message.Any(char.IsControl))
                throw new ArgumentException("Invalid side message.", nameof(message));
            return new JavaScriptSerializer().Serialize(new
            {
                body = message,
                fromPid = "",
                fromSummonerId = 0,
                id,
                isHistorical = false,
                timestamp = "",
                type = visibleToTeam ? "chat" : "celebration"
            });
        }

        internal static string BuildRoomNoticeJson(string conversationId, string message)
        {
            if (!IsSafeConversationId(conversationId)) throw new ArgumentException("Invalid room conversation.", nameof(conversationId));
            if (string.IsNullOrWhiteSpace(message) || message.Length > 128 || message.Any(char.IsControl))
                throw new ArgumentException("Invalid room notification.", nameof(message));
            return new JavaScriptSerializer().Serialize(new
            {
                body = message,
                fromPid = "",
                fromSummonerId = 0,
                id = conversationId,
                isHistorical = false,
                timestamp = "",
                type = "celebration"
            });
        }

        internal static bool IsSafeConversationId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 180) return false;
            foreach (var c in value)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') &&
                    !(c >= '0' && c <= '9') && c != '-' && c != '_' && c != '.' && c != '@' && c != '~') return false;
            return true;
        }

        internal static string BuildOutgoingInvitationJson(long summonerId)
        {
            if (!IsAllowedOutgoingInviteForSmokeTest(summonerId))
                throw new ArgumentOutOfRangeException(nameof(summonerId));
            return "[{\"toSummonerId\":" + summonerId.ToString(CultureInfo.InvariantCulture) + "}]";
        }

        private async Task<LeagueClientWriteResponse> SendAllowedAsync(
            string verb, string normalizedPath, string json, CancellationToken cancellationToken, LeagueClientSession expectedSession = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var session = _sessions.GetSession();
            if (session == null || expectedSession != null && !LeagueEncounterReplayService.SessionMatches(expectedSession, session)) return null;

            LeagueSessionHttpClientPool.Lease lease;
            try { lease = _clients.Acquire(session); }
            catch (ObjectDisposedException) { return null; }

            using (lease)
            {
                try
                {
                    using (var request = new HttpRequestMessage(new HttpMethod(verb), normalizedPath))
                    {
                        if (json != null)
                            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                        using (var response = await lease.Client.SendAsync(
                            request,
                            HttpCompletionOption.ResponseHeadersRead,
                            cancellationToken).ConfigureAwait(false))
                        {
                            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                                _sessions.Invalidate(session);
                            return new LeagueClientWriteResponse
                            {
                                StatusCode = (int)response.StatusCode,
                                Body = response.Content == null ? new byte[0] : await FACM.Mayhem.CancelableHttpContentReader.ReadBytesAsync(
                                    response.Content, cancellationToken, FACM.Mayhem.CancelableHttpContentReader.DefaultTextLimitBytes).ConfigureAwait(false)
                            };
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    _sessions.Invalidate(session);
                    return null;
                }
                catch (HttpRequestException)
                {
                    _sessions.Invalidate(session);
                    return null;
                }
                catch (ObjectDisposedException) { return null; }
                catch
                {
                    _sessions.Invalidate(session);
                    return null;
                }
            }
        }

        internal static bool IsAllowedTargetForSmokeTest(string method, string path)
        {
            return IsAllowedTarget((method ?? string.Empty).Trim().ToUpperInvariant(), NormalizePath(path));
        }

        internal static bool IsAllowedOutgoingInviteForSmokeTest(long summonerId)
        {
            return summonerId > 0;
        }

        private static bool IsAllowedTarget(string verb, string path)
        {
            if (string.Equals(path, SearchPath, StringComparison.Ordinal))
                return string.Equals(verb, "POST", StringComparison.Ordinal) ||
                       string.Equals(verb, "DELETE", StringComparison.Ordinal);
            if (string.Equals(path, AcceptPath, StringComparison.Ordinal))
                return string.Equals(verb, "POST", StringComparison.Ordinal);
            if (string.Equals(verb, "POST", StringComparison.Ordinal) && path.StartsWith(InvitationsPrefix, StringComparison.Ordinal))
            {
                var segment = path.Substring(InvitationsPrefix.Length);
                var slash = segment.LastIndexOf('/');
                if (slash <= 0) return false;
                var action = segment.Substring(slash + 1);
                return (action == "accept" || action == "decline") && IsSafeInvitationId(segment.Substring(0, slash));
            }
            if (string.Equals(verb, "POST", StringComparison.Ordinal) &&
                path.StartsWith(PromotePrefix, StringComparison.Ordinal) &&
                path.EndsWith("/promote", StringComparison.Ordinal))
            {
                var segment = path.Substring(PromotePrefix.Length, path.Length - PromotePrefix.Length - "/promote".Length);
                long summonerId;
                return long.TryParse(segment, out summonerId) && summonerId > 0 &&
                    string.Equals(summonerId.ToString(System.Globalization.CultureInfo.InvariantCulture), segment, StringComparison.Ordinal);
            }
            return false;
        }

        internal static bool IsSafeInvitationId(string invitationId)
        {
            if (string.IsNullOrEmpty(invitationId) || invitationId.Length > 90) return false;
            foreach (var character in invitationId)
                if (!(character >= '0' && character <= '9') &&
                    !(character >= 'A' && character <= 'Z') &&
                    !(character >= 'a' && character <= 'z') && character != '-') return false;
            return true;
        }

        private static string NormalizePath(string path)
        {
            var value = (path ?? string.Empty).Trim();
            if (value.Length == 0) return "/";
            return value.StartsWith("/", StringComparison.Ordinal) ? value : "/" + value;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _clients.Dispose();
        }
    }
}
