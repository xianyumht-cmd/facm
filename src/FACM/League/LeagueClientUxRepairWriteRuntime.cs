using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal interface ILeagueClientUxRepairWriteApi
    {
        Task<LeagueGameRepairResult> TryRestartUxAsync(CancellationToken cancellationToken);
    }

    internal interface ILeagueClientUxCrashRecoveryApi
    {
        Task<LeagueGameRepairResult> WatchForUxCrashAsync(CancellationToken token);
    }

    internal interface ILeagueClientUxSettingsApi
    {
        Task<LeagueGameRepairResult> ApplyUxSettingAsync(string action, CancellationToken token);
    }

    /// <summary>
    /// Dedicated repair writer. It shares LeagueClientModule's single session provider and exposes
    /// no arbitrary path API: writes are restricted to client UX restart and typed local UX/audio and account notification settings.
    /// </summary>
    internal sealed class LeagueClientUxRepairWriteApiClient : ILeagueClientUxRepairWriteApi, ILeagueClientUxCrashRecoveryApi, ILeagueClientUxSettingsApi, IDisposable
    {
        private readonly LeagueClientSessionProvider _sessions;
        private readonly SemaphoreSlim _lobbyLifecycleGate;
        private readonly LeagueSessionHttpClientPool _clients = new LeagueSessionHttpClientPool();
        private readonly LeagueClientUxRecovery _recovery = new LeagueClientUxRecovery(
            new WindowsLeagueDesktopPlatform(), windowObserved: LeagueGameRepairService.ObserveRecoveredUxWindow);
        private volatile bool _disposed;
        private int _crashWatchActive;
        private readonly CancellationTokenSource _crashWatchLifetime = new CancellationTokenSource();
        private readonly SemaphoreSlim _settingsGate = new SemaphoreSlim(1, 1);

        public LeagueClientUxRepairWriteApiClient(LeagueClientSessionProvider sessions, SemaphoreSlim lobbyLifecycleGate)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
            _lobbyLifecycleGate = lobbyLifecycleGate ?? throw new ArgumentNullException(nameof(lobbyLifecycleGate));
        }

        public Task<LeagueGameRepairResult> TryRestartUxAsync(CancellationToken cancellationToken) =>
            TryRestartUxCoreAsync(cancellationToken);

        public async Task<LeagueGameRepairResult> WatchForUxCrashAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_disposed) return LeagueClientUxRecovery.Result("unavailable");
            if (Interlocked.CompareExchange(ref _crashWatchActive, 1, 0) != 0)
                return LeagueClientUxRecovery.Result("busy");
            try
            {
                using (var source = CancellationTokenSource.CreateLinkedTokenSource(token, _crashWatchLifetime.Token))
                {
                    source.CancelAfter(TimeSpan.FromSeconds(145));
                    var ct = source.Token;
                    return await Task.Run(async () =>
                    {
                        var original = _sessions.TryGetCachedSession();
                        var watch = _recovery.ArmCrashWatch(original, DateTime.UtcNow);
                        if (watch == null) return LeagueClientUxRecovery.Result("unavailable");
                        using (var lease = _clients.Acquire(original))
                        {
                            var phase = await ReadUxAsync(lease.Client, original, PhasePath, ct, 256, cachedOnly: true).ConfigureAwait(false);
                            if (!LeagueClientUxRecovery.IsIdlePhase(phase) || !SameRecoverySession(original))
                                return LeagueClientUxRecovery.Result("protected");
                        }
                        var state = await _recovery.WaitForWatchedCrashAsync(watch,
                            LeagueClientDiagnosticEvidence.ReadRecentIncidents, () => DateTime.UtcNow,
                            wait => Task.Delay(TimeSpan.FromSeconds(2), wait), ct).ConfigureAwait(false);
                        if (state != "crash-observed") return LeagueClientUxRecovery.Result(state);
                        return await TryRestartUxCoreAsync(ct, watch.Backend, original).ConfigureAwait(false);
                    }, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            { return LeagueClientUxRecovery.Result("watch-ended"); }
            catch (Exception error) when (!(error is OperationCanceledException))
            {
                AppLog.Info("League crash recovery watch unavailable: " + error.GetType().Name);
                return LeagueClientUxRecovery.Result("unavailable");
            }
            finally { Volatile.Write(ref _crashWatchActive, 0); }
        }

        private async Task<LeagueGameRepairResult> TryRestartUxCoreAsync(CancellationToken cancellationToken,
            LeagueProcessSnapshot crashBackend = null, LeagueClientSession former = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await _settingsGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
                return LeagueClientUxRecovery.Result("busy");
            var submitted = false;
            var ownsLifecycle = false;
            try
            {
                ownsLifecycle = _lobbyLifecycleGate.Wait(0);
                if (!ownsLifecycle) return LeagueClientUxRecovery.Result("busy");
                if (_disposed) return LeagueClientUxRecovery.Result("unavailable");
                var session = _sessions.TryGetCachedSession();
                if (crashBackend != null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!_recovery.CanLaunchAfterCrash(crashBackend)) return LeagueClientUxRecovery.Result("changed");
                    if (session != null && session.ProcessId != crashBackend.Id &&
                        !LeagueEncounterReplayService.SessionMatches(former, session))
                        return LeagueClientUxRecovery.Result("changed");
                    if (session == null || session.ProcessId != crashBackend.Id)
                        session = _sessions.GetSession(forceRefresh: true);
                    if (session?.ProcessId != crashBackend.Id) return LeagueClientUxRecovery.Result("unavailable");
                }
                if (session == null || _disposed) return LeagueClientUxRecovery.Result("unavailable");
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
                using (var preflight = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token))
                using (var lease = _clients.Acquire(session))
                {
                    var client = lease.Client;
                    return await Task.Run(() => _recovery.RunAsync(session,
                        () => SameRecoverySession(session),
                        token => ReadUxAsync(client, session, PhasePath, token, 256, cachedOnly: true), async (path, token) =>
                        {
                            token.ThrowIfCancellationRequested();
                            if (crashBackend != null && (path != LeagueClientUxRecovery.LaunchPath ||
                                !_recovery.CanLaunchAfterCrash(crashBackend) || preflight.IsCancellationRequested))
                                return LeagueClientUxRecovery.NotSubmitted;
                            submitted = true;
                            return await PostRecoveryAsync(client, session, path, token).ConfigureAwait(false);
                        }, preflight.Token, deadline.Token, crashBackend), preflight.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                AppLog.Info("League UX recovery observation unavailable: " + error.GetType().Name);
                return LeagueClientUxRecovery.Result(submitted ? "unconfirmed" : "unavailable");
            }
            finally
            {
                if (ownsLifecycle) _lobbyLifecycleGate.Release();
                _settingsGate.Release();
            }
        }

        private bool SameRecoverySession(LeagueClientSession expected) =>
            !_disposed && LeagueEncounterReplayService.SessionMatches(expected, _sessions.TryGetCachedSession());

        private async Task<int?> PostRecoveryAsync(HttpClient client, LeagueClientSession session, string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!IsAllowedRecoveryTarget("POST", path) || !SameRecoverySession(session))
                return LeagueClientUxRecovery.NotSubmitted;
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Post, path))
                using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    return (int)response.StatusCode;
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
            catch (HttpRequestException) { return null; }
        }

        internal const string UxSettingsPath = "/lol-settings/v1/local/lol-user-experience";
        internal const string AudioSettingsPath = "/lol-settings/v1/local/lol-audio";
        internal const string NotificationsPath = "/lol-settings/v2/account/LCUPreferences/lol-notifications";
        internal const string ChatPreferencesPath = "/lol-settings/v2/account/LCUPreferences/lol-chat";
        private const string SocialConfigPath = "/lol-platform-config/v1/namespaces/LcuSocial";
        private const string FriendRequestToastField = "friendRequestToastsDisabled";
        private const string SocialToastRule = "FriendRequestToastsDisabled";
        internal const string CommunicationSettingsPath = "/lol-settings/v2/account/GamePreferences/game-settings";
        private const string GameSettingsReadyPath = "/lol-game-settings/v1/ready";
        private const string GameSettingsSchemaPath = "/lol-game-settings/v1/game-settings-schema";
        private const int GameSettingsMaxLength = 512 * 1024;
        private const string CurrentSummonerPath = "/lol-summoner/v1/current-summoner";
        private const string AbilityPreviewConfigPath = "/lol-client-config/v3/client-config/lol.client_settings.champ_select.enable_ability_previews";
        private const string ReadyPath = "/lol-settings/v2/ready";
        private const string OverridesPath = "/lol-platform-config/v1/namespaces/LcuUxSettings";
        private const string PhasePath = "/lol-gameflow/v1/gameflow-phase";

        internal static bool TryUxAction(string action, out string field, out bool desired)
        {
            field = null; desired = false;
            switch (action)
            {
                case "ux-low-on": field = "potatoModeEnabled"; desired = true; break;
                case "ux-low-off": field = "potatoModeEnabled"; break;
                case "ux-motion-on": field = "motionEffectsDisabled"; desired = true; break;
                case "ux-motion-off": field = "motionEffectsDisabled"; break;
                case "ux-unload-on": field = "closeLeagueClientDuringGame"; desired = true; break;
                case "ux-unload-off": field = "closeLeagueClientDuringGame"; break;
                case "ux-preview-on": field = "abilityPreviewsDisabled"; break;
                case "ux-preview-off": field = "abilityPreviewsDisabled"; desired = true; break;
                case "ux-lobby-music-on": field = "clientAmbienceMusicEnabled"; desired = true; break;
                case "ux-lobby-music-off": field = "clientAmbienceMusicEnabled"; break;
                case "ux-login-music-on": field = "loginMusicEnabled"; desired = true; break;
                case "ux-login-music-off": field = "loginMusicEnabled"; break;
                case "ux-selection-music-on": field = "championSelectionMusicEnabled"; desired = true; break;
                case "ux-selection-music-off": field = "championSelectionMusicEnabled"; break;
                case "ux-esports-off": field = "disableEsportsNotifications"; desired = true; break;
                case "ux-esports-on": field = "disableEsportsNotifications"; break;
                case "ux-collections-off": field = "disableCollectionsNotifications"; desired = true; break;
                case "ux-collections-on": field = "disableCollectionsNotifications"; break;
                case "ux-invites-block": field = "blockNonFriendGameInvites"; desired = true; break;
                case "ux-invites-allow": field = "blockNonFriendGameInvites"; break;
                case "ux-friend-toast-off": field = FriendRequestToastField; desired = true; break;
                case "ux-friend-toast-on": field = FriendRequestToastField; break;
                case "ux-friend-toast-status":
                case "ux-notifications-status":
                case "ux-audio-status":
                case "ux-status": return true;
                default: return false;
            }
            return true;
        }

        internal static bool IsNotificationField(string field) =>
            field == "disableEsportsNotifications" || field == "disableCollectionsNotifications" ||
            field == "blockNonFriendGameInvites";

        internal static bool TryCommunicationAction(string action, out string field, out string desired)
        {
            field = null;
            desired = null;
            switch (action)
            {
                case "ux-communication-status": return true;
                case "ux-chat-premade": field = "ChatChannelVisibility"; desired = "0"; return true;
                case "ux-chat-team": field = "ChatChannelVisibility"; desired = "1"; return true;
                case "ux-chat-all": field = "ChatChannelVisibility"; desired = "2"; return true;
                case "ux-emotes-on": field = "EmotePopupUIDisplayMode"; desired = "0"; return true;
                case "ux-emotes-silent": field = "EmotePopupUIDisplayMode"; desired = "1"; return true;
                case "ux-emotes-off": field = "EmotePopupUIDisplayMode"; desired = "2"; return true;
                case "ux-enemy-emotes-hide": field = "HideEnemySummonerEmotes"; desired = "true"; return true;
                case "ux-enemy-emotes-show": field = "HideEnemySummonerEmotes"; desired = "false"; return true;
                default: return false;
            }
        }

        internal static bool IsUxSettingsAction(string action) =>
            TryUxAction(action, out _, out _) || TryCommunicationAction(action, out _, out _);

        internal static bool IsReadAction(string action) =>
            action == "ux-communication-status" || (TryUxAction(action, out var field, out _) && field == null);

        internal static string NormalizeCommunicationValue(string field, object value)
        {
            if (field == "HideEnemySummonerEmotes")
            {
                if (value is bool flag) return flag ? "true" : "false";
                if (value is int number && (number == 0 || number == 1)) return number == 1 ? "true" : "false";
                if (value is string raw && (raw == "0" || raw == "1")) return raw == "1" ? "true" : "false";
                return null;
            }
            if (field != "ChatChannelVisibility" && field != "EmotePopupUIDisplayMode") return null;
            if (value is int index && index >= 0 && index <= 2) return index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (value is string text && (text == "0" || text == "1" || text == "2")) return text;
            return null;
        }

        private static Dictionary<string, object> ObjectAt(Dictionary<string, object> data, string key) =>
            data != null && data.TryGetValue(key, out var value) ? value as Dictionary<string, object> : null;

        internal static string ReadCommunicationValue(Dictionary<string, object> data, Dictionary<string, object> schema, string field)
        {
            // Require a recognized live schema field and an explicit stored value.
            // An absent field is not proof that the account uses the schema default.
            var definition = ObjectAt(ObjectAt(schema, "HUD"), field);
            if (definition == null || !definition.TryGetValue("default", out var defaultValue) ||
                NormalizeCommunicationValue(field, defaultValue) == null) return null;
            var hud = ObjectAt(data, "HUD");
            return hud != null && hud.TryGetValue(field, out var value) ? NormalizeCommunicationValue(field, value) : null;
        }

        internal static string BuildCommunicationPatch(string field, string desired)
        {
            if (field == "HideEnemySummonerEmotes")
            {
                if (desired != "true" && desired != "false") return null;
            }
            else
            {
                if (NormalizeCommunicationValue(field, desired) == null) return null;
                desired = "\"" + desired + "\"";
            }
            return "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"" + field + "\":" + desired + "}}}";
        }

        private static string CommunicationLabel(string field, string value)
        {
            if (field == "ChatChannelVisibility") return value == "0" ? "仅开黑队伍" : value == "1" ? "己方" : value == "2" ? "所有人" : "未知";
            if (field == "EmotePopupUIDisplayMode") return value == "0" ? "显示" : value == "1" ? "静音" : value == "2" ? "关闭显示" : "未知";
            return value == "true" ? "隐藏" : value == "false" ? "显示" : "未知";
        }

        internal static string ParseAccountPuuid(string json)
        {
            var data = ParseObject(json);
            if (data == null || !data.TryGetValue("puuid", out var raw) || !(raw is string value) ||
                !LeagueDynamicMessageService.SafePuuid(value)) return null;
            return value;
        }

        internal static bool SameAccount(string expected, string current) =>
            LeagueDynamicMessageService.SafePuuid(expected) && LeagueDynamicMessageService.SafePuuid(current) &&
            string.Equals(expected, current, StringComparison.Ordinal);

        internal static string SettingsPathFor(string action, string field)
        {
            if (field == FriendRequestToastField || (field == null && action == "ux-friend-toast-status")) return ChatPreferencesPath;
            if (IsNotificationField(field) || (field == null && action == "ux-notifications-status")) return NotificationsPath;
            if (IsAudioField(field) || (field == null && action == "ux-audio-status")) return AudioSettingsPath;
            if (field == "potatoModeEnabled" || field == "motionEffectsDisabled" || field == "closeLeagueClientDuringGame" ||
                field == "abilityPreviewsDisabled" || (field == null && action == "ux-status")) return UxSettingsPath;
            return null;
        }

        internal static bool IsAudioField(string field) =>
            field == "clientAmbienceMusicEnabled" || field == "loginMusicEnabled" || field == "championSelectionMusicEnabled";

        internal static bool CanModifyFriendRequestToast(Dictionary<string, object> socialConfig) =>
            socialConfig != null && (!socialConfig.ContainsKey(SocialToastRule) || ReadFlag(socialConfig, SocialToastRule) == false);

        internal static string DescribeFriendRequestToast(Dictionary<string, object> preferences, Dictionary<string, object> socialConfig)
        {
            var label = socialConfig == null || socialConfig.ContainsKey(SocialToastRule) && !ReadFlag(socialConfig, SocialToastRule).HasValue
                ? UiTextKeys.LeagueUxFriendToastRuleUnknown : ReadFlag(socialConfig, SocialToastRule) == true
                    ? UiTextKeys.LeagueUxFriendToastForcedOff : null;
            return UiTextRuntime.Text(UiTextKeys.LeagueUxFriendToastStored).Replace("{0}",
                PreviewStatus(ReadFlag(preferences, FriendRequestToastField))) +
                (label == null ? string.Empty : "；" + UiTextRuntime.Text(label));
        }

        internal static bool CanModifyAudio(Dictionary<string, object> data) =>
            ReadFlag(data, "masterSoundEnabled") == true && ReadFlag(data, "musicEnabled") == true;

        internal static string DescribeAudioSettings(Dictionary<string, object> data)
        {
            var master = ReadFlag(data, "masterSoundEnabled");
            var music = ReadFlag(data, "musicEnabled");
            var global = master == false || music == false ? (bool?)false :
                master == true && music == true ? (bool?)true : null;
            return "总声音：" + StatusText(master) + "；总音乐：" + StatusText(music) +
                "；大厅：" + DescribeAudioChannel(data, "clientAmbienceMusicEnabled", global) +
                "；登录：" + DescribeAudioChannel(data, "loginMusicEnabled", global) +
                "；选人：" + DescribeAudioChannel(data, "championSelectionMusicEnabled", global) +
                (global == false ? "；总声音或总音乐关闭，子项不生效" :
                    global == null ? "；总开关状态未知，无法确认子项生效" : "");
        }

        private static string DescribeAudioChannel(Dictionary<string, object> data, string key, bool? global)
        {
            var saved = ReadFlag(data, key);
            if (!saved.HasValue) return "设置值未知";
            if (!saved.Value || global == true) return StatusText(saved);
            return global == false ? "已保存开启（当前不生效）" : "已保存开启（生效未知）";
        }

        internal static bool? ParseBoolean(string json)
        {
            var value = (json ?? "").Trim();
            return value == "true" ? (bool?)true : value == "false" ? (bool?)false : null;
        }

        internal static Dictionary<string, object> ParseUxData(string json, int expectedSchema = 3, int maxLength = 32768)
        {
            var root = ParseObject(json, maxLength);
            if (root == null || !root.TryGetValue("schemaVersion", out var schema) ||
                !(schema is int version) || version != expectedSchema ||
                !root.TryGetValue("data", out var data)) return null;
            return data as Dictionary<string, object>;
        }

        private static Dictionary<string, object> ParseObject(string json, int maxLength = 32768)
        {
            if (string.IsNullOrEmpty(json) || json.Length > maxLength) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = maxLength, RecursionLimit = 24 }.DeserializeObject(json) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static bool? ReadFlag(Dictionary<string, object> data, string key) =>
            data != null && data.TryGetValue(key, out var raw) && raw is bool value ? (bool?)value : null;

        internal static string BuildUxPatch(string field, bool desired)
        {
            var audio = IsAudioField(field);
            var notification = IsNotificationField(field) || field == FriendRequestToastField;
            if (!audio && !notification && field != "potatoModeEnabled" && field != "motionEffectsDisabled" &&
                field != "closeLeagueClientDuringGame" && field != "abilityPreviewsDisabled") return null;
            return "{\"schemaVersion\":" + (notification ? "1" : audio ? "5" : "3") + ",\"data\":{\"" + field + "\":" + (desired ? "true" : "false") + "}}";
        }

        internal static bool CanModifyUxSetting(string field, Dictionary<string, object> overrides, bool? previewAvailable = null)
        {
            if (field == "closeLeagueClientDuringGame") return true;
            if (field == "abilityPreviewsDisabled") return previewAvailable == true;
            if (field != "potatoModeEnabled" && field != "motionEffectsDisabled") return false;
            return overrides != null && (!overrides.ContainsKey("PotatoModeForced") ||
                ReadFlag(overrides, "PotatoModeForced") == false);
        }

        private static string PreviewStatus(bool? disabled) => StatusText(disabled.HasValue ? (bool?)!disabled.Value : null);
        private static string StatusText(bool? value) => !value.HasValue ? "未知" : value.Value ? "开启" : "关闭";
        internal static string DescribePerformanceSettings(Dictionary<string, object> data,
            Dictionary<string, object> overrides, bool? previewAvailable)
        {
            var forced = ReadFlag(overrides, "PotatoModeForced");
            var overrideKnown = forced.HasValue || (overrides != null && !overrides.ContainsKey("PotatoModeForced"));
            var savedLow = StatusText(ReadFlag(data, "potatoModeEnabled"));
            var low = forced == true ? "平台强制开启（本地设置：" + savedLow + "）" :
                overrideKnown ? savedLow : "本地设置：" + savedLow + "（实际状态未知）";
            return "低配：" + low +
                "；减少动画设置：" + StatusText(ReadFlag(data, "motionEffectsDisabled")) +
                (forced == true ? "（平台配置限制修改）" : !overrideKnown ? "（修改权限未知）" : "") +
                "；游戏中关闭大厅：" + StatusText(ReadFlag(data, "closeLeagueClientDuringGame")) +
                "；技能预览：" + (previewAvailable == true ? PreviewStatus(ReadFlag(data, "abilityPreviewsDisabled")) :
                    previewAvailable == false ? "不支持" : "可用性未知");
        }

        private static LeagueGameRepairResult UxResult(bool ok, bool changed, string state, string message) =>
            new LeagueGameRepairResult { Success = ok, Changed = changed, State = state, Message = message, Diagnostic = "ux-settings:" + state };

        private bool SameSession(LeagueClientSession expected) =>
            !_disposed && LeagueEncounterReplayService.SessionMatches(expected, _sessions.GetSession());

        private async Task<string> ReadUxAsync(HttpClient client, LeagueClientSession session, string path,
            CancellationToken token, int maxLength = 32768, bool cachedOnly = false)
        {
            if (!(cachedOnly ? SameRecoverySession(session) : SameSession(session))) return null;
            using (var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                {
                    if (cachedOnly) return null;
                    _sessions.Invalidate(session);
                    // Do not continue this operation even if discovery returns the same credentials.
                    throw new HttpRequestException("Client settings authorization rejected.");
                }
                if (!response.IsSuccessStatusCode) return null;
                return await FACM.Mayhem.CancelableHttpContentReader.ReadStringAsync(response.Content, token, maxLength).ConfigureAwait(false);
            }
        }

        public async Task<LeagueGameRepairResult> ApplyUxSettingAsync(string action, CancellationToken token)
        {
            if (TryCommunicationAction(action, out var communicationField, out var communicationValue))
                return await ApplyCommunicationSettingAsync(communicationField, communicationValue, token).ConfigureAwait(false);
            if (!TryUxAction(action, out var field, out var desired))
                return UxResult(false, false, "invalid", "客户端设置操作无效");
            if (!await _settingsGate.WaitAsync(0, token).ConfigureAwait(false))
                return UxResult(false, false, "busy", "客户端设置正在处理中");
            var submitted = false;
            try
            {
                var session = _sessions.GetSession();
                if (session == null || _disposed) return UxResult(false, false, "unavailable", "客户端未连接");
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var lease = _clients.Acquire(session))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(8));
                    var ct = deadline.Token;
                    var client = lease.Client;
                    var ready = await ReadUxAsync(client, session, ReadyPath, ct).ConfigureAwait(false);
                    if ((ready ?? "").Trim() != "true" || !SameSession(session))
                        return UxResult(false, false, "unavailable", "客户端设置尚未就绪");
                    var audio = action == "ux-audio-status" || IsAudioField(field);
                    var toast = action == "ux-friend-toast-status" || field == FriendRequestToastField;
                    var notification = toast || action == "ux-notifications-status" || IsNotificationField(field);
                    var path = SettingsPathFor(action, field);
                    if (path == null) return UxResult(false, false, "invalid", "客户端设置操作无效");
                    var schema = notification ? 1 : audio ? 5 : 3;
                    var account = notification ? ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false)) : null;
                    if (notification && account == null)
                        return UxResult(false, false, "unavailable", "当前账号身份未确认");
                    var data = ParseUxData(await ReadUxAsync(client, session, path, ct).ConfigureAwait(false), schema);
                    if (data == null || !SameSession(session))
                        return UxResult(false, false, "unavailable", "无法读取当前客户端设置");
                    if (notification && !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "stale", "当前账号已变化，请重新查询");
                    if (toast)
                    {
                        var socialConfig = ParseObject(await ReadUxAsync(client, session, SocialConfigPath, ct).ConfigureAwait(false));
                        if (!SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))) ||
                            !SameSession(session)) return UxResult(false, false, "stale", "当前账号已变化，请重新查询");
                        if (field == null) return UxResult(true, false, "observed", DescribeFriendRequestToast(data, socialConfig));
                        if (!CanModifyFriendRequestToast(socialConfig))
                            return UxResult(false, false, "restricted", DescribeFriendRequestToast(data, socialConfig));
                    }
                    var needsOverrides = !audio && !notification && (field == null || field == "potatoModeEnabled" || field == "motionEffectsDisabled");
                    var needsPreview = !audio && !notification && (field == null || field == "abilityPreviewsDisabled");
                    var overrides = needsOverrides ? ParseObject(await ReadUxAsync(client, session, OverridesPath, ct).ConfigureAwait(false)) : null;
                    var previewAvailable = needsPreview ? ParseBoolean(await ReadUxAsync(client, session, AbilityPreviewConfigPath, ct).ConfigureAwait(false)) : null;
                    if (!SameSession(session)) return UxResult(false, false, "stale", "客户端连接已变化");
                    if (field == null && notification)
                        return UxResult(true, false, "observed", "赛事通知：" + PreviewStatus(ReadFlag(data, "disableEsportsNotifications")) +
                            "；收藏通知：" + PreviewStatus(ReadFlag(data, "disableCollectionsNotifications")) +
                            "；陌生人邀请屏蔽：" + StatusText(ReadFlag(data, "blockNonFriendGameInvites")));
                    if (field == null && audio)
                        return UxResult(true, false, "observed", DescribeAudioSettings(data));
                    if (field == null)
                        return UxResult(true, false, "observed", DescribePerformanceSettings(data, overrides, previewAvailable));
                    if (!notification && (audio ? !CanModifyAudio(data) : !CanModifyUxSetting(field, overrides, previewAvailable)))
                        return UxResult(false, false, "restricted", audio ? "请先开启客户端总声音及音乐，未修改" : "客户端设置受限制，未修改");
                    var before = ReadFlag(data, field);
                    if (!before.HasValue) return UxResult(false, false, "unavailable", "当前设置值未知，未修改");
                    if (before.Value == desired) return UxResult(true, false, "unchanged", "客户端设置已处于目标状态");
                    // Revalidate the selected field and platform restriction before the final phase guard.
                    var latest = ParseUxData(await ReadUxAsync(client, session, path, ct).ConfigureAwait(false), schema);
                    var latestValue = ReadFlag(latest, field);
                    if (!SameSession(session) || !latestValue.HasValue)
                        return UxResult(false, false, "stale", "客户端设置已变化，请重新查询");
                    if (toast && !CanModifyFriendRequestToast(ParseObject(await ReadUxAsync(client, session, SocialConfigPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "restricted", UiTextRuntime.Text(UiTextKeys.LeagueUxFriendToastNoWrite));
                    if (audio && !CanModifyAudio(latest))
                        return UxResult(false, false, "restricted", "客户端总声音或音乐状态已变化，未修改");
                    if (needsOverrides && !CanModifyUxSetting(field, ParseObject(await ReadUxAsync(client, session, OverridesPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "restricted", "客户端配置已变化，未修改");
                    if (needsPreview && !CanModifyUxSetting(field, null, ParseBoolean(await ReadUxAsync(client, session, AbilityPreviewConfigPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "restricted", "技能预览可用性已变化，未修改");
                    if (notification && !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "stale", "当前账号已变化，未修改");
                    if (!SameSession(session)) return UxResult(false, false, "stale", "客户端连接已变化");
                    if (latestValue == desired) return UxResult(true, false, "unchanged", "客户端设置已处于目标状态");
                    if (latestValue != before) return UxResult(false, false, "stale", "客户端设置已变化，请重新查询");
                    if (notification && !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "stale", "当前账号已变化，未修改");
                    var phase = (await ReadUxAsync(client, session, PhasePath, ct).ConfigureAwait(false) ?? "").Trim();
                    if ((phase != "\"None\"" && phase != "\"Lobby\"") || !SameSession(session))
                        return UxResult(false, false, "restricted", "请在空闲大厅修改客户端设置");
                    using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), path))
                    {
                        request.Content = new StringContent(BuildUxPatch(field, desired), Encoding.UTF8, "application/json");
                        ct.ThrowIfCancellationRequested();
                        if (!SameSession(session)) return UxResult(false, false, "stale", "客户端连接已变化");
                        submitted = true;
                        using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                                    _sessions.Invalidate(session);
                                // A server error after submission cannot establish that persistence did not happen.
                                if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout)
                                    return UxResult(false, false, "unverified", "修改结果尚未确认，请先查询设置");
                                return UxResult(false, false, "rejected", "客户端拒绝设置修改");
                            }
                        }
                    }
                    // Two bounded reads only; never resend a PATCH because persistence has not caught up.
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        if (attempt != 0) await Task.Delay(250, ct).ConfigureAwait(false);
                        if (!SameSession(session)) break;
                        if (notification && !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))))
                            break;
                        var observed = ParseUxData(await ReadUxAsync(client, session, path, ct).ConfigureAwait(false), schema);
                        if (!SameSession(session)) break;
                        if (notification && !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))))
                            break;
                        if (!SameSession(session)) break;
                        if (ReadFlag(observed, field) != desired) continue;
                        if (toast)
                        {
                            var socialConfig = ParseObject(await ReadUxAsync(client, session, SocialConfigPath, ct).ConfigureAwait(false));
                            if (!SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))) ||
                                !SameSession(session)) break;
                            if (!CanModifyFriendRequestToast(socialConfig))
                                return UxResult(false, true, "partial", DescribeFriendRequestToast(observed, socialConfig));
                        }
                        // The stored value and the current eligibility are separate evidence.
                        if (audio && !CanModifyAudio(observed))
                            return UxResult(false, true, "partial", "设置已更新，但总声音或音乐已关闭");
                        if (needsPreview && !CanModifyUxSetting(field, null, ParseBoolean(
                            await ReadUxAsync(client, session, AbilityPreviewConfigPath, ct).ConfigureAwait(false))))
                            return UxResult(false, true, "partial", "设置已更新，但技能预览当前可用性未确认");
                        if (needsOverrides && !CanModifyUxSetting(field, ParseObject(
                            await ReadUxAsync(client, session, OverridesPath, ct).ConfigureAwait(false))))
                            return UxResult(false, true, "partial", "设置已更新，但客户端强制配置状态未确认");
                        if (!SameSession(session)) break;
                        return UxResult(true, true, "confirmed", "已确认客户端设置更新");
                    }
                    return UxResult(false, false, "unverified", "已请求修改，客户端设置尚未确认，请先查询设置");
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                return UxResult(false, false, submitted ? "unverified" : "unavailable", submitted ? "修改结果尚未确认，请先查询设置" : "客户端设置读取超时");
            }
            catch (Exception)
            {
                return UxResult(false, false, submitted ? "unverified" : "unavailable", submitted ? "修改结果尚未确认，请先查询设置" : "客户端设置不可用");
            }
            finally { _settingsGate.Release(); }
        }

        private async Task<LeagueGameRepairResult> ApplyCommunicationSettingAsync(string field, string desired, CancellationToken token)
        {
            if (!await _settingsGate.WaitAsync(0, token).ConfigureAwait(false))
                return UxResult(false, false, "busy", "客户端设置正在处理中");
            var submitted = false;
            try
            {
                var session = _sessions.GetSession();
                if (session == null || _disposed) return UxResult(false, false, "unavailable", "客户端未连接");
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var lease = _clients.Acquire(session))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(10));
                    var ct = deadline.Token;
                    var client = lease.Client;
                    if (ParseBoolean(await ReadUxAsync(client, session, ReadyPath, ct).ConfigureAwait(false)) != true ||
                        ParseBoolean(await ReadUxAsync(client, session, GameSettingsReadyPath, ct).ConfigureAwait(false)) != true)
                        return UxResult(false, false, "unavailable", "账号游戏设置尚未就绪");
                    var account = ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false));
                    if (account == null) return UxResult(false, false, "unavailable", "当前账号身份未确认");
                    var schema = ParseObject(await ReadUxAsync(client, session, GameSettingsSchemaPath, ct, GameSettingsMaxLength).ConfigureAwait(false), GameSettingsMaxLength);
                    var data = ParseUxData(await ReadUxAsync(client, session, CommunicationSettingsPath, ct, GameSettingsMaxLength).ConfigureAwait(false), 1, GameSettingsMaxLength);
                    if (schema == null || data == null || !SameSession(session))
                        return UxResult(false, false, "unavailable", "账号游戏设置不可读取");
                    if (!SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))) || !SameSession(session))
                        return UxResult(false, false, "stale", "当前账号已变化，请重新查询");
                    if (field == null)
                    {
                        var chat = ReadCommunicationValue(data, schema, "ChatChannelVisibility");
                        var emotes = ReadCommunicationValue(data, schema, "EmotePopupUIDisplayMode");
                        var enemy = ReadCommunicationValue(data, schema, "HideEnemySummonerEmotes");
                        return UxResult(chat != null || emotes != null || enemy != null, false, "observed",
                            "账号游戏偏好：聊天：" + CommunicationLabel("ChatChannelVisibility", chat) +
                            "；表情：" + CommunicationLabel("EmotePopupUIDisplayMode", emotes) +
                            "；敌方表情：" + CommunicationLabel("HideEnemySummonerEmotes", enemy));
                    }
                    var patch = BuildCommunicationPatch(field, desired);
                    var before = ReadCommunicationValue(data, schema, field);
                    if (patch == null || before == null)
                        return UxResult(false, false, "unavailable", "当前设置值或原生设置定义未知，未修改");
                    if (before == desired)
                        return UxResult(true, false, "unchanged", "账号游戏偏好已处于目标状态");
                    var latest = ParseUxData(await ReadUxAsync(client, session, CommunicationSettingsPath, ct, GameSettingsMaxLength).ConfigureAwait(false), 1, GameSettingsMaxLength);
                    var latestValue = ReadCommunicationValue(latest, schema, field);
                    if (!SameSession(session) || latestValue == null)
                        return UxResult(false, false, "stale", "账号游戏设置已变化，请重新查询");
                    if (!SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))) || !SameSession(session))
                        return UxResult(false, false, "stale", "当前账号已变化，未修改");
                    if (latestValue == desired)
                        return UxResult(true, false, "unchanged", "账号游戏偏好已处于目标状态");
                    if (latestValue != before)
                        return UxResult(false, false, "stale", "账号游戏设置已变化，请重新查询");
                    var phase = (await ReadUxAsync(client, session, PhasePath, ct).ConfigureAwait(false) ?? "").Trim();
                    if ((phase != "\"None\"" && phase != "\"Lobby\"") || !SameSession(session))
                        return UxResult(false, false, "restricted", "请在空闲大厅修改账号游戏偏好");
                    using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), CommunicationSettingsPath))
                    {
                        request.Content = new StringContent(patch, Encoding.UTF8, "application/json");
                        ct.ThrowIfCancellationRequested();
                        if (!SameSession(session)) return UxResult(false, false, "stale", "客户端连接已变化");
                        submitted = true;
                        using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                                    _sessions.Invalidate(session);
                                if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout)
                                    return UxResult(false, false, "unverified", "修改结果尚未确认，请先查询设置");
                                return UxResult(false, false, "rejected", "客户端拒绝账号游戏偏好修改");
                            }
                        }
                    }
                    // Never repeat the write. Check the settled account value, not an HTTP success alone.
                    string settled = null;
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        if (attempt != 0) await Task.Delay(250, ct).ConfigureAwait(false);
                        if (!SameSession(session) ||
                            !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))))
                            return UxResult(false, false, "unverified", "账号或连接已变化，修改结果尚未确认");
                        var observed = ParseUxData(await ReadUxAsync(client, session, CommunicationSettingsPath, ct, GameSettingsMaxLength).ConfigureAwait(false), 1, GameSettingsMaxLength);
                        if (!SameSession(session) ||
                            !SameAccount(account, ParseAccountPuuid(await ReadUxAsync(client, session, CurrentSummonerPath, ct).ConfigureAwait(false))) || !SameSession(session))
                            return UxResult(false, false, "unverified", "账号或连接已变化，修改结果尚未确认");
                        settled = ReadCommunicationValue(observed, schema, field);
                    }
                    return settled == desired
                        ? UxResult(true, true, "confirmed", "已确认账号游戏偏好更新：" + CommunicationLabel(field, settled))
                        : UxResult(false, false, "unverified", "已请求修改，账号游戏偏好尚未确认，请先查询设置");
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                return UxResult(false, false, submitted ? "unverified" : "unavailable", submitted ? "修改结果尚未确认，请先查询设置" : "账号游戏设置读取超时");
            }
            catch (Exception)
            {
                return UxResult(false, false, submitted ? "unverified" : "unavailable", submitted ? "修改结果尚未确认，请先查询设置" : "账号游戏设置不可用");
            }
            finally { _settingsGate.Release(); }
        }

        internal static bool IsAllowedRecoveryTarget(string method, string path)
        {
            return string.Equals((method ?? string.Empty).Trim(), "POST", StringComparison.OrdinalIgnoreCase) &&
                   (string.Equals(NormalizePath(path), LeagueClientUxRecovery.RestartPath, StringComparison.Ordinal) ||
                    string.Equals(NormalizePath(path), LeagueClientUxRecovery.StopPath, StringComparison.Ordinal) ||
                    string.Equals(NormalizePath(path), LeagueClientUxRecovery.LaunchPath, StringComparison.Ordinal));
        }

        private static string NormalizePath(string path)
        {
            var value = (path ?? string.Empty).Trim();
            if (value.Length == 0) return "/";
            return value.StartsWith("/", StringComparison.Ordinal) ? value : "/" + value;
        }

        public void Dispose()
        {
            _crashWatchLifetime.Cancel();
            if (_disposed) return;
            _disposed = true;
            _clients.Dispose();
        }
    }
}
