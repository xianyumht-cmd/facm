using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost;
using FACM.League;
using FACM.Mayhem;
using FACM.Services;

namespace FACM.AppHost.Modules
{
    internal sealed class LeagueEfficiencyModule : IFacmModule
    {
        public const string ModuleId = "league-efficiency";
        public const string ExitGameAction = "exit-game";
        public const string CloseLobbyAction = "close-lobby";
        public const string QuickMessageActionPrefix = "quick-message-";
        public const string DynamicMessagePrefix = "dynamic-rating-";
        public const string JungleMessagePrefix = "dynamic-jungle-";
        public const string PremadeMessagePrefix = "dynamic-premade-";
        public const string QuickMessageCancelAction = "quick-message-cancel";

        private static readonly IReadOnlyList<string> ModuleDependencies = new[]
        {
            SettingsModule.ModuleId,
            LeagueClientModule.ModuleId,
            LeagueDashboardModule.ModuleId
        };

        private static readonly Dictionary<string, int> ActionIds = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { ExitGameAction, 0x5A11 },
            { CloseLobbyAction, 0x5A12 },
            { QuickMessageActionPrefix + "1", 0x5A13 },
            { QuickMessageActionPrefix + "2", 0x5A14 },
            { QuickMessageActionPrefix + "3", 0x5A15 },
            { QuickMessageActionPrefix + "4", 0x5A16 },
            { QuickMessageCancelAction, 0x5A17 },
            { DynamicMessagePrefix + "friendly", 0x5A18 },
            { DynamicMessagePrefix + "enemy", 0x5A19 },
            { DynamicMessagePrefix + "all", 0x5A1A },
            { JungleMessagePrefix + "friendly", 0x5A1B },
            { JungleMessagePrefix + "enemy", 0x5A1C },
            { JungleMessagePrefix + "all", 0x5A1D },
            { PremadeMessagePrefix + "friendly", 0x5A1E },
            { PremadeMessagePrefix + "enemy", 0x5A1F },
            { PremadeMessagePrefix + "all", 0x5A20 }
        };

        private readonly SettingsModule _settingsModule;
        private readonly LeagueClientModule _leagueClient;
        private readonly LeagueDashboardModule _dashboard;
        private readonly LeaguePlayerTagStore _playerTags;
        private readonly LeagueEncounterHistoryStore _encounterHistory;
        private readonly LeagueEncounterMatchDetailService _encounterDetails;
        private readonly LeagueEncounterReplayService _encounterReplay;
        private LeagueEncounterHistoryRecorder _encounterRecorder;
        private LeagueTaggedPlayerReminderController _tagReminders;
        private readonly object _honorSync = new object();
        private readonly object _junglePrefetchSync = new object();
        private LeagueNativeHotkeyService _hotkeys;
        private LeagueEfficiencyActionService _actions;
        private LeaguePostGameAutomationController _postGame;
        private LeagueMatchmakingAutomationController _matchmaking;
        private LeagueReadyReminderController _readyReminder;
        private LeagueMatchmakingStopController _matchmakingStop;
        private readonly LeagueLobbyRoomService _lobbyRoom;
        private readonly LeagueSocialManagementService _social;
        private readonly LeagueFriendPresenceReminder _friendPresence;
        private readonly LeagueConversationService _conversations;
        private readonly LeaguePostgameSocialService _postgameSocial;
        private LeagueGameflowReconnectController _reconnect;
        private LeagueAutoPickBanController _autoSelect;
        private LeagueLobbyInvitationController _lobbyInvitations;
        private LeagueFriendInvitationController _friendInvitations;
        private LeagueAramTeamSideController _aramSide;
        private LeagueLoginStatusRestoreController _loginSignature;
        private LeagueOfflineStatusLockController _offlineLock;
        private LeagueAutoReplyController _autoReply;
        private LeagueRespawnOverlayHost _respawnOverlay;
        private LeagueInGameMessageSender _inGameMessages;
        private LeagueQuickMessagePanelHost _quickMessagePanel;
        private string[] _occupiedKeys = new string[0];
        private string _appliedQuickMessageHotkeys;
        private string _appliedDynamicOptions;
        private LeagueDynamicMessageService _dynamicMessages;
        private string _dynamicObservedPhase;
        private LeagueHonorAttemptStatus _lastHonorStatus;
        private bool _autoSelectTemporarilyDisabled;
        private int _presetShortcutRunning;
        private CancellationTokenSource _junglePrefetchCancellation;
        private bool _junglePrefetchAttempted;
        private int _junglePrefetchAttempts;
        private DateTime _junglePrefetchLastAttemptUtc;
        private bool _disposed;

        public LeagueEfficiencyModule(SettingsModule settingsModule, LeagueClientModule leagueClient, LeagueDashboardModule dashboard)
        {
            _settingsModule = settingsModule ?? throw new ArgumentNullException(nameof(settingsModule));
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            _dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
            _lobbyRoom = new LeagueLobbyRoomService(_leagueClient, (ILeagueLobbyRoomWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession);
            _friendPresence = new LeagueFriendPresenceReminder(_leagueClient, () => _leagueClient.CurrentSession,
                () => _leagueClient.CachedSession, (message, guard) => FriendPresenceReminder?.Invoke(message, guard));
            _social = new LeagueSocialManagementService(_leagueClient, (ILeagueSocialWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession, _friendPresence);
            _conversations = new LeagueConversationService(_leagueClient, (ILeagueConversationWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession, friendWriter: _leagueClient, readSocial: _social.ReadFriendDirectoryAsync);
            _postgameSocial = new LeaguePostgameSocialService(_leagueClient, _leagueClient, () => _leagueClient.CurrentSession);
            _playerTags = LeaguePlayerTagStore.CreateDefault();
            _encounterHistory = LeagueEncounterHistoryStore.CreateDefault();
            _encounterDetails = new LeagueEncounterMatchDetailService(_leagueClient,
                _dashboard.BudgetProvider, () => _leagueClient.CurrentSession);
            _encounterReplay = new LeagueEncounterReplayService(_leagueClient,
                (ILeagueReplayWriteApi)_leagueClient, () => _leagueClient.CurrentSession);
        }

        public string Id { get { return ModuleId; } }
        public IReadOnlyList<string> Dependencies { get { return ModuleDependencies; } }

        public event Action<LeagueHonorAttemptStatus> HonorStatusChanged;
        internal event Action<Func<bool>> ReadyReminder;
        internal event Action<string, Func<bool>> FriendPresenceReminder;
        public event Action DynamicMessageContextChanged;

        public LeagueHonorAttemptStatus LastHonorStatus
        {
            get
            {
                lock (_honorSync) return _lastHonorStatus == null ? null : _lastHonorStatus.Clone();
            }
        }

        public void Initialize()
        {
            if (_settingsModule.Settings == null)
                throw new InvalidOperationException("Settings module must initialize before League Efficiency.");

            _actions = new LeagueEfficiencyActionService(new WindowsLeagueDesktopPlatform(),
                _leagueClient, () => _leagueClient.CurrentSession, lobbyLifecycleGate: _leagueClient.LobbyLifecycleGate);
            _inGameMessages = new LeagueInGameMessageSender(new LeagueNativeGameMessageInput(),
                () => _dashboard.CurrentGameflowState);
            _hotkeys = new LeagueNativeHotkeyService(ActionIds);
            _hotkeys.HotkeyPressed += HandleHotkey;
            _quickMessagePanel = new LeagueQuickMessagePanelHost(
                () => _dashboard.CurrentGameflowState, SendPanelQuickMessage,
                text => SendPanelTextAsync(text).Forget("League random quick message"));

            string error;
            if (!TryApplyBindings(
                    _settingsModule.Settings.LeagueExitGameHotkey,
                    _settingsModule.Settings.LeagueCloseLobbyHotkey,
                    false,
                    out error))
                AppLog.Warning("League efficiency saved hotkeys were not registered: " + error);
            ConfigureQuickMessagePanel();

            _postGame = new LeaguePostGameAutomationController(_leagueClient,
                (ILeaguePostGameWriteApi)_leagueClient, () => _leagueClient.CurrentSession);
            _postGame.HonorAttemptCompleted += HandleHonorAttemptCompleted;
            _postGame.Configure(AutoHonorEnabled, AutoReturnLobbyEnabled, AutoHonorStrategy, AutoHonorVoteLimit);

            var matchmakingWriter = (ILeagueMatchmakingWriteApi)_leagueClient;
            _matchmaking = new LeagueMatchmakingAutomationController(_leagueClient, matchmakingWriter,
                (ILeagueLobbyNoticeWriteApi)_leagueClient, new LeagueMatchmakingSystemClock(),
                () => _leagueClient.CurrentSession);
            _matchmaking.Configure(AutoMatchmakingEnabled, AutoAcceptEnabled, AutoMatchmakingMinPartySize, AutoMatchmakingStartDelayMs, AutoAcceptDelayMs, AutoMatchmakingWaitForInvitees, AutoMatchmakingRoomNotices);
            _readyReminder = new LeagueReadyReminderController(_leagueClient, () => _leagueClient.CurrentSession,
                () => _leagueClient.CachedSession, () => Active(ReadyReminderEnabled, LeagueAutomation.Reminder), () => _dashboard.CurrentGameflowState, guard => ReadyReminder?.Invoke(guard));
            _matchmakingStop = new LeagueMatchmakingStopController(_leagueClient, matchmakingWriter,
                () => _leagueClient.CurrentSession);
            ConfigureMatchmakingStopController();
            _reconnect = new LeagueGameflowReconnectController(_leagueClient,
                (ILeagueGameflowReconnectWriteApi)_leagueClient, () => _leagueClient.CachedSession);
            _reconnect.Configure(AutoReconnectEnabled);
            _autoSelect = new LeagueAutoPickBanController(_leagueClient,
                (ILeagueChampSelectActionWriteApi)_leagueClient, (ILeagueBenchSwapWriteApi)_leagueClient,
                (ILeagueChampionTradeWriteApi)_leagueClient, () => _leagueClient.CurrentSession);
            ConfigureAutoSelect();
            _lobbyInvitations = new LeagueLobbyInvitationController(_leagueClient,
                matchmakingWriter, (ILeagueLobbyNoticeWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession, _lobbyRoom);
            ConfigureLobbyInvitations();
            _friendInvitations = new LeagueFriendInvitationController(_leagueClient,
                (ILeagueLobbyInviteWriteApi)_leagueClient, (ILeagueLobbyNoticeWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession);
            _aramSide = new LeagueAramTeamSideController(_leagueClient, (ILeagueChampSelectSideWriteApi)_leagueClient);
            ConfigureAramTeamSide();
            _loginSignature = new LeagueLoginStatusRestoreController(
                new LeaguePresenceService(_leagueClient, (ILeaguePresenceWriteApi)_leagueClient));
            ConfigureLoginSignature();
            _offlineLock = new LeagueOfflineStatusLockController(
                new LeaguePresenceService(_leagueClient, (ILeaguePresenceWriteApi)_leagueClient),
                sessionProvider: () => _leagueClient.CurrentSession);
            _offlineLock.Configure(LockOfflineStatusEnabled);
            _autoReply = new LeagueAutoReplyController(_leagueClient, (ILeaguePrivateChatWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession, _offlineLock, _friendPresence);
            ConfigureAutoReply();
            _respawnOverlay = new LeagueRespawnOverlayHost(_leagueClient, () => _leagueClient.CurrentSession);
            _respawnOverlay.Configure(RespawnOverlayEnabled, _dashboard.CurrentGameflowState);
            _dynamicMessages = new LeagueDynamicMessageService(_leagueClient, _dashboard.BudgetProvider,
                () => _leagueClient.CurrentSession, () => _dashboard.CurrentGameflowState, _leagueClient);
            _encounterRecorder = new LeagueEncounterHistoryRecorder(_leagueClient, _dashboard.BudgetProvider,
                () => _leagueClient.CurrentSession, _encounterHistory);
            _tagReminders = new LeagueTaggedPlayerReminderController(_leagueClient,
                (ILeagueTaggedPlayerNoticeWriteApi)_leagueClient, () => _leagueClient.CurrentSession,
                _playerTags, _dashboard.BudgetProvider);
            AppSettings.Saved += HandleAppSettingsSaved;

            _dashboard.GameflowStateChanged += HandleGameflowState;
            var current = _dashboard.CurrentGameflowState;
            if (current != null)
            {
                _postGame.Observe(current);
                _matchmaking.Observe(current);
                _readyReminder.ObserveAsync(current).Forget("League ready reminder");
                _matchmakingStop.Observe(current);
                _reconnect.Observe(current);
                _autoSelect.Observe(current);
                _lobbyInvitations.Observe(current);
                _friendInvitations.Observe(current);
                _aramSide.Observe(current);
                _loginSignature.Observe(current);
                _autoReply.Observe(current);
                _respawnOverlay.Observe(current);
                _quickMessagePanel.Observe(current);
                _encounterRecorder.Observe(current);
                _tagReminders.Observe(current);
                ConfigureJunglePrefetch(current);
            }
        }

        public Form CreateForm(UiTextCatalog ui)
        {
            ThrowIfDisposed();
            return new LeagueEfficiencyForm(this, ui);
        }

        public string ExitGameHotkey { get { return _settingsModule.Settings.LeagueExitGameHotkey ?? string.Empty; } }
        public string CloseLobbyHotkey { get { return _settingsModule.Settings.LeagueCloseLobbyHotkey ?? string.Empty; } }
        public bool AutoHonorEnabled { get { return _settingsModule.Settings.LeagueAutoHonorTeammateEnabled; } }
        public string AutoHonorStrategy { get { return LeagueHonorStrategy.Normalize(_settingsModule.Settings.LeagueAutoHonorStrategy); } }
        internal int AutoHonorVoteLimit { get { return LeagueHonorStrategy.NormalizeVoteLimit(_settingsModule.Settings.LeagueAutoHonorVoteLimit); } }
        public bool AutoReturnLobbyEnabled { get { return _settingsModule.Settings.LeagueAutoReturnLobbyEnabled; } }
        public bool AutoMatchmakingEnabled { get { return _settingsModule.Settings.LeagueAutoMatchmakingEnabled; } }
        public bool AutoAcceptEnabled { get { return _settingsModule.Settings.LeagueAutoAcceptEnabled; } }
        public bool ReadyReminderEnabled { get { return _settingsModule.Settings.LeagueReadyReminderEnabled; } }
        public bool AutoReconnectEnabled { get { return _settingsModule.Settings.LeagueAutoReconnectEnabled; } }
        public bool AutoAramTeamSideEnabled { get { return _settingsModule.Settings.LeagueAutoAramTeamSideEnabled; } }
        public bool AutoAramTeamSideVisibleToTeam { get { return _settingsModule.Settings.LeagueAutoAramTeamSideVisibleToTeam; } }
        public bool AutoLoginStatusMessageEnabled { get { return _settingsModule.Settings.LeagueAutoLoginStatusMessageEnabled; } }
        public string AutoLoginStatusMessage { get { return _settingsModule.Settings.LeagueAutoLoginStatusMessage ?? string.Empty; } }
        public bool AutoLoginRankedStatusEnabled { get { return _settingsModule.Settings.LeagueAutoLoginRankedStatusEnabled; } }
        public string AutoLoginRankedQueue { get { return _settingsModule.Settings.LeagueAutoLoginRankedQueue; } }
        public string AutoLoginRankedTier { get { return _settingsModule.Settings.LeagueAutoLoginRankedTier; } }
        public string AutoLoginRankedDivision { get { return _settingsModule.Settings.LeagueAutoLoginRankedDivision; } }
        public bool LockOfflineStatusEnabled { get { return _settingsModule.Settings.LeagueLockOfflineStatusEnabled; } }
        public bool RespawnOverlayEnabled { get { return _settingsModule.Settings.LeagueRespawnOverlayEnabled; } }

        public string QuickMessagePresetsJson { get { return _settingsModule.Settings.LeagueQuickMessagePresets; } }
        public string QuickMessageHotkeysJson { get { return _settingsModule.Settings.LeagueQuickMessageHotkeys; } }
        public int QuickMessageIntervalMs { get { return _settingsModule.Settings.LeagueQuickMessageIntervalMs; } }

        public string QuickMessagePanelKey
        {
            get { return LeagueQuickMessagePanelKey.Normalize(_settingsModule.Settings.LeagueQuickMessagePanelKey); }
        }

        public string QuickMessagePanelPresetsJson
        {
            get { return LeagueQuickMessagePanelPresets.NormalizeJson(_settingsModule.Settings.LeagueQuickMessagePanelPresets); }
        }

        public bool TrySaveQuickMessagePanelSettings(string keyText, string presetsJson, out string error)
        {
            ThrowIfDisposed();
            LeagueQuickMessagePanelKey key;
            if (!LeagueQuickMessagePanelKey.TryParse(keyText, out key, out error)) return false;
            var settings = _settingsModule.Settings;
            var oldKey = settings.LeagueQuickMessagePanelKey;
            var oldMessages = settings.LeagueQuickMessagePanelPresets;
            settings.LeagueQuickMessagePanelKey = key.ToString();
            settings.LeagueQuickMessagePanelPresets = LeagueQuickMessagePanelPresets.NormalizeJson(presetsJson);
            if (!settings.TrySave())
            {
                settings.LeagueQuickMessagePanelKey = oldKey;
                settings.LeagueQuickMessagePanelPresets = oldMessages;
                error = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelSaveFailed);
                return false;
            }
            ConfigureQuickMessagePanel();
            return true;
        }

        private void ConfigureQuickMessagePanel()
        {
            var key = QuickMessagePanelKey;
            if (key.Length == 0 && !string.IsNullOrWhiteSpace(_settingsModule.Settings.LeagueQuickMessagePanelKey))
                AppLog.Warning("Unsupported quick-message panel key. Panel disabled.");
            _quickMessagePanel?.Configure(key, QuickMessagePanelPresetsJson, RandomMessageKey, RandomMessageLibrary);
        }

        internal string RandomMessageKey
        {
            get
            {
                var key = LeagueRandomMessages.NormalizeKey(_settingsModule.Settings.LeagueRandomMessageKey);
                return _occupiedKeys.Contains(key) ? "" : key;
            }
        }

        internal string RandomMessageLibrary
        {
            get { return _settingsModule.Settings.LeagueRandomMessageLibrary; }
        }

        internal string TrySaveRandomMessages(string key, string library)
        {
            ThrowIfDisposed();
            string[] entries;
            if (key == null || key != LeagueRandomMessages.NormalizeKey(key) ||
                !LeagueRandomMessages.TryRead(library, out entries)) return "invalid";
            if (_occupiedKeys.Contains(key)) return "conflict";
            if (key.Length > 0 && entries.Length == 0) return "empty";
            var settings = _settingsModule.Settings;
            var oldKey = settings.LeagueRandomMessageKey;
            var oldLibrary = settings.LeagueRandomMessageLibrary;
            settings.LeagueRandomMessageKey = key;
            settings.LeagueRandomMessageLibrary = LeagueRandomMessages.NormalizeJson(library);
            if (!settings.TrySave())
            {
                settings.LeagueRandomMessageKey = oldKey;
                settings.LeagueRandomMessageLibrary = oldLibrary;
                return "failed";
            }
            ConfigureQuickMessagePanel();
            return "saved";
        }

        private void SendPanelQuickMessage(int index)
        {
            SendPanelQuickMessageAsync(index).Forget("League quick-message panel");
        }

        private async Task SendPanelQuickMessageAsync(int index)
        {
            if (_disposed || QuickMessagePanelKey.Length == 0 ||
                !LeagueQuickMessagePanelHost.InGame(_dashboard.CurrentGameflowState)) return;
            var messages = LeagueQuickMessagePanelPresets.Parse(QuickMessagePanelPresetsJson);
            if (index < 0 || index >= messages.Length || messages[index].Length == 0) return;
            await SendPanelTextAsync(messages[index]).ConfigureAwait(false);
        }

        private async Task SendPanelTextAsync(string text)
        {
            var panel = _quickMessagePanel;
            if (_disposed || panel == null || !LeagueQuickMessagePanelHost.InGame(_dashboard.CurrentGameflowState)) return;
            var version = panel.Version;
            await _inGameMessages.SendAsync(text, QuickMessageIntervalMs,
                selectionCurrent: () => panel.Version == version).ConfigureAwait(false);
        }

        public bool TrySaveQuickMessageSettings(string presets, string hotkeys, int interval, out string error)
        {
            ThrowIfDisposed();
            var normalizedKeys = LeagueQuickMessageHotkeys.NormalizeJson(hotkeys);
            if (!TryApplyBindings(ExitGameHotkey, CloseLobbyHotkey, normalizedKeys, false, out error)) return false;
            _settingsModule.Settings.LeagueQuickMessageHotkeys = normalizedKeys;
            _settingsModule.Settings.LeagueQuickMessagePresets = LeagueQuickMessagePresets.NormalizeJson(presets);
            _settingsModule.Settings.LeagueQuickMessageIntervalMs = Math.Max(0, Math.Min(5000, interval));
            _settingsModule.Settings.Save();
            return true;
        }

        public string DynamicMessageOptionsJson { get { return LeagueDynamicMessageOptions.Save(LeagueDynamicMessageOptions.Parse(_settingsModule.Settings.LeagueDynamicMessageOptions)); } }

        public bool TrySaveDynamicMessageOptions(LeagueDynamicMessageOptions options, out string error)
        {
            ThrowIfDisposed();
            var json = LeagueDynamicMessageOptions.Save(options);
            if (!TryApplyBindings(ExitGameHotkey, CloseLobbyHotkey, QuickMessageHotkeysJson, false, out error, json)) return false;
            _settingsModule.Settings.LeagueDynamicMessageOptions = json;
            _settingsModule.Settings.Save();
            return true;
        }

        internal string InsightPhase
        {
            get
            {
                var state = _dashboard.CurrentGameflowState;
                return state != null && state.Connected ? state.Phase : null;
            }
        }

        internal async Task<LeaguePostgameReview> ReadPostgameReviewAsync(LeaguePostgameReviewContext context, CancellationToken token)
        {
            ThrowIfDisposed();
            if (InsightPhase != "EndOfGame" || !await _leagueClient.IsCurrentPostgameReviewAsync(context, token).ConfigureAwait(false)) return null;
            var result = await _encounterDetails.ReadPostgameReviewAsync(context, token).ConfigureAwait(false);
            if (result == null || _disposed || InsightPhase != "EndOfGame" ||
                !await _leagueClient.IsCurrentPostgameReviewAsync(context, token).ConfigureAwait(false)) return null;
            return !_disposed && InsightPhase == "EndOfGame" ? result : null;
        }

        internal bool CanShowPostgameReview(LeaguePostgameReviewContext context) =>
            !_disposed && InsightPhase == "EndOfGame" && context != null &&
            LeagueEncounterReplayService.SessionMatches(context.Owner, _leagueClient.CachedSession);

        internal bool CanDismissPostgameStats(LeaguePostgameSocialSnapshot snapshot) =>
            !_disposed && InsightPhase == "EndOfGame" && _postGame?.CanDismissStats(snapshot) == true;

        internal Task<string> DismissPostgameStatsAsync(LeaguePostgameSocialSnapshot snapshot, CancellationToken token) =>
            CanDismissPostgameStats(snapshot) ? _postGame.DismissStatsAsync(snapshot, token) : Task.FromResult("stale");

        internal Task<LeaguePostgameSocialResult> ReadPostgameSocialAsync(CancellationToken token)
        {
            ThrowIfDisposed();
            return _postgameSocial.ReadAsync(token);
        }

        internal Task<LeaguePostgameSocialResult> ApplyPostgameSocialAsync(LeaguePostgameSocialSnapshot snapshot,
            int selected, LeaguePostgameSocialAction action, string[] categories, string comment, CancellationToken token)
        {
            ThrowIfDisposed();
            return _postgameSocial.ApplyAsync(snapshot, selected, action, categories, comment, token);
        }

        internal Task<LeagueConversationSnapshot> ReadConversationsAsync(CancellationToken token)
        {
            ThrowIfDisposed();
            return _conversations.ReadAsync(token);
        }

        internal Task<LeagueConversationResult> ApplyConversationAsync(LeagueConversationSnapshot expected, LeagueConversationAction action,
            int index, string message, CancellationToken token)
        {
            ThrowIfDisposed();
            return _conversations.ApplyAsync(expected, action, index, message, token);
        }

        internal Task<LeagueConversationResult> ArchiveConversationsAsync(LeagueConversationSnapshot expected, LeagueConversationArchiveAction action,
            int index, string query, string exportPath, CancellationToken token, string deleteStamp = null)
        {
            ThrowIfDisposed();
            return _conversations.ArchiveAsync(expected, action, index, query, exportPath, token, deleteStamp);
        }

        internal Task<LeagueSocialSnapshot> ReadSocialAsync(CancellationToken token)
        {
            ThrowIfDisposed();
            return _social.ReadAsync(token);
        }

        internal Task<LeagueFriendRemovalResult> RemoveFriendsAsync(LeagueSocialSnapshot expected, int[] indices,
            CancellationToken token)
        {
            ThrowIfDisposed();
            return _social.RemoveFriendsAsync(expected, indices, token);
        }

        internal async Task<LeagueSocialResult> ApplySocialAsync(LeagueSocialSnapshot expected, LeagueSocialAction action,
            int index, int group, string text, CancellationToken token)
        {
            ThrowIfDisposed();
            if (action == LeagueSocialAction.OpenFriendChat)
            {
                if (text != string.Empty) return new LeagueSocialResult { State = "stale" };
                var target = LeagueFriendConversation.From(expected, index, group);
                var opened = await _conversations.OpenFriendAsync(target, token).ConfigureAwait(false);
                return new LeagueSocialResult { State = opened.State, Snapshot = opened.State == "stale" ? null : expected,
                    Conversation = opened.Snapshot };
            }
            var result = await _social.ApplyAsync(expected, action, index, group, text, token).ConfigureAwait(false);
            if (result.State == "confirmed" && LeagueSocialManagementService.IsPresenceAction(action) && !_disposed)
            {
                _autoReply?.RefreshFriendPresence();
                _autoReply?.Observe(_dashboard.CurrentGameflowState);
            }
            return result;
        }

        internal Task<LeagueLobbyRoomSnapshot> ReadLobbyRoomAsync(CancellationToken token)
        {
            ThrowIfDisposed();
            return _lobbyRoom.ReadAsync(token);
        }

        internal Task<LeagueLobbyRoomResult> ApplyLobbyRoomAsync(LeagueLobbyRoomSnapshot expected,
            LeagueLobbyRoomAction action, long value, CancellationToken token, LeagueLobbyCustomOptions options = null)
        {
            ThrowIfDisposed();
            return _lobbyRoom.ApplyAsync(expected, action, value, token, options);
        }

        internal async Task<LeagueLootActionResult> ApplyLootActionAsync(LeagueRewardsOverview expected, LeagueLootAction action,
            LeagueRewardDetail selected, CancellationToken token, int recipeIndex = 0, int repeat = 0,
            IReadOnlyDictionary<int, int> materialSelection = null)
        {
            ThrowIfDisposed();
            if (expected == null || expected.Phase != InsightPhase) return new LeagueLootActionResult { State = "stale" };
            var result = await _leagueClient.ApplyLootActionAsync(expected, action, selected, token, recipeIndex, repeat, materialSelection).ConfigureAwait(false);
            return !_disposed && expected.Phase == InsightPhase ? result : new LeagueLootActionResult { State = "stale" };
        }

        internal async Task<LeagueInsightSnapshot> ReadInsightsAsync(string phase, CancellationToken token)
        {
            ThrowIfDisposed();
            if (string.IsNullOrEmpty(phase) || !string.Equals(phase, InsightPhase, StringComparison.Ordinal)) return null;
            var result = await _leagueClient.ReadInsightsAsync(phase, token).ConfigureAwait(false);
            return !_disposed && string.Equals(phase, InsightPhase, StringComparison.Ordinal) ? result : null;
        }

        public Task<LeagueDynamicMessageSnapshot> LoadDynamicMessagesAsync(CancellationToken token,
            int? historyLoadCount = null, string historyTagPreference = null,
            bool? queryInLobbyPhase = null, int? historyConcurrency = null)
        {
            ThrowIfDisposed();
            var options = LeagueDynamicMessageOptions.Parse(DynamicMessageOptionsJson);
            return _dynamicMessages.LoadAsync(token,
                historyLoadCount ?? options.MatchHistoryLoadCount,
                historyTagPreference ?? options.MatchHistoryTagPreference,
                queryInLobbyPhase ?? options.QueryInLobbyPhase,
                historyConcurrency ?? options.HistoryConcurrency);
        }

        public Task<bool> HydrateDynamicPlayerHistoryAsync(
            LeagueDynamicMessageSnapshot snapshot, string playerPuuid, CancellationToken token,
            int? detailLoadCount = null)
        {
            ThrowIfDisposed();
            var options = LeagueDynamicMessageOptions.Parse(DynamicMessageOptionsJson);
            return _dynamicMessages.HydrateHistoryAsync(snapshot, playerPuuid, token,
                detailLoadCount ?? options.GameDetailsLoadCount);
        }

        public Task<int> PrefetchDynamicRosterCardHistoryAsync(
            LeagueDynamicMessageSnapshot snapshot, int pagesPerPlayer, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.PrefetchRosterCardHistoryAsync(snapshot, pagesPerPlayer, token);
        }

        public Task<int> PrefetchDynamicRosterDetailsAsync(
            LeagueDynamicMessageSnapshot snapshot, int requestBudget, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.PrefetchRosterDetailsAsync(snapshot, requestBudget, token);
        }

        public Task<IReadOnlyList<LeaguePlayerMatchSummary>> LoadDynamicHistoryPageAsync(
            LeagueDynamicMessageSnapshot snapshot, string playerPuuid, int startIndex,
            CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.LoadHistoryPageAsync(snapshot, playerPuuid, startIndex, token);
        }

        // Reuse the ongoing-game authenticated player-data owner for full 1000-row
        // filtered collection; no second LCU/SGP transport or background poller.
        public Form CreateDynamicPlayerCollectionForm(UiTextCatalog ui,
            LeagueDynamicMessageSnapshot snapshot, string targetPuuid, string targetName,
            int championId, string position, string mode = "")
        {
            ThrowIfDisposed();
            if ((mode != "" && mode != "NORMAL" && mode != "CHERRY") ||
                snapshot?.Session == null || _dynamicMessages == null ||
                !LeagueDynamicMessageService.SafePuuid(snapshot.SelfPuuid) ||
                !LeagueDynamicMessageService.SafePuuid(targetPuuid) ||
                !snapshot.Players.Any(p => p?.Player != null &&
                    string.Equals(p.Player.PuuId, targetPuuid, StringComparison.Ordinal)) ||
                !LeagueEncounterReplayService.SessionMatches(snapshot.Session,
                    _leagueClient.CurrentSession))
                return null;
            return new LeagueRemotePlayerHistoryForm(_dynamicMessages.PlayerHistoryService, ui,
                new LeaguePlayerProfile { PuuId = snapshot.SelfPuuid }, targetPuuid, targetName,
                () => LeagueEncounterReplayService.SessionMatches(snapshot.Session,
                    _leagueClient.CurrentSession) ? _leagueClient.CurrentSession : null,
                (expected, self, target, match, token) =>
                    _encounterReplay.ExecuteForHistoryAsync(expected, self, target, match, token),
                (expected, self, target, match, token) =>
                    _encounterDetails.ReadHistoryAsync(expected, self, target, match, token),
                LoadEncounterAssetAsync, championId, position, mode, true);
        }

        public Form CreateDynamicPlayerProfileForm(UiTextCatalog ui,
            LeagueDynamicMessageSnapshot snapshot, string targetPuuid, string targetName)
        {
            ThrowIfDisposed();
            if (snapshot?.Session == null || snapshot.HistoricalStandalone ||
                snapshot.HistoricalOriginalRoster.Count > 0 || _dynamicMessages == null ||
                !LeagueDynamicMessageService.SafePuuid(snapshot.SelfPuuid) ||
                !LeagueDynamicMessageService.SafePuuid(targetPuuid) ||
                !snapshot.Players.Any(p => p?.Player != null &&
                    string.Equals(p.Player.PuuId, targetPuuid, StringComparison.Ordinal)) ||
                !LeagueEncounterReplayService.SessionMatches(snapshot.Session,
                    _leagueClient.CurrentSession))
                return null;
            return new LeaguePlayerProfileDialog(_dynamicMessages.PlayerHistoryService, ui,
                snapshot.SelfPuuid, targetPuuid, targetName, snapshot.Session,
                () => LeagueEncounterReplayService.SessionMatches(snapshot.Session,
                    _leagueClient.CurrentSession) ? _leagueClient.CurrentSession : null,
                null, LeaguePlayerHistorySource.Automatic, LoadEncounterAssetAsync);
        }

        public Task<bool> LoadDynamicMasteryAsync(LeagueDynamicMessageSnapshot snapshot,
            string playerPuuid, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.LoadMasteryAsync(snapshot, playerPuuid, token);
        }

        public Task<bool> CompleteDynamicHistoriesAsync(LeagueDynamicMessageSnapshot snapshot,
            ISet<string> selected, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.EnsureHistoriesAsync(snapshot, selected, token);
        }

        public IReadOnlyDictionary<string, string> ReadPlayerTags(LeagueDynamicMessageSnapshot snapshot)
        {
            ThrowIfDisposed();
            var session = _leagueClient.CurrentSession;
            return snapshot != null && snapshot.Session != null && session != null && snapshot.Session.Matches(session)
                ? _playerTags.ReadTags(snapshot.SelfPuuid, session.Region, session.PlatformId)
                : new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public IReadOnlyDictionary<string, int> ReadPlayerEncounterCounts(LeagueDynamicMessageSnapshot snapshot)
        {
            ThrowIfDisposed();
            var session = _leagueClient.CurrentSession;
            if (snapshot == null || snapshot.Session == null || session == null ||
                !snapshot.Session.Matches(session) || !LeagueDynamicMessageService.SafePuuid(snapshot.SelfPuuid))
                return new Dictionary<string, int>(StringComparer.Ordinal);
            return LeagueEncounterTagProjection.Project(_encounterHistory.ReadAll(), snapshot.SelfPuuid,
                session.Region, session.PlatformId, snapshot.Players.Where(p => p?.Player != null)
                    .Select(p => p.Player.PuuId), snapshot.Players,
                    LeagueSgpMatchHistoryApiClient.CurrentServerId(session));
        }

        public int ImportPlayerTags(string path)
        {
            ThrowIfDisposed();
            var count = _playerTags.ImportAkariJson(path);
            if (count > 0) _tagReminders?.TagsChanged();
            return count;
        }

        public int ExportPlayerTags(string path)
        {
            ThrowIfDisposed();
            return _playerTags.ExportAkariJson(path);
        }

        public IReadOnlyList<LeaguePlayerTagRecord> ReadStoredPlayerTags()
        {
            ThrowIfDisposed();
            return _playerTags.ReadAllTags();
        }

        public IReadOnlyList<LeagueSavedPlayerOverviewRecord> ReadSavedPlayerOverview()
        {
            ThrowIfDisposed();
            return LeagueSavedPlayerOverview.Build(_playerTags.ReadAllTags(), _encounterHistory.ReadAll());
        }

        public bool TryEditStoredPlayerTag(LeaguePlayerTagRecord expected, string tag)
        {
            ThrowIfDisposed();
            var changed = _playerTags.TryEditStoredTag(expected, tag);
            if (changed) _tagReminders?.TagsChanged();
            return changed;
        }

        public bool TryTagEncounteredPlayer(LeagueSavedPlayerOverviewRecord selected, string tag)
        {
            ThrowIfDisposed();
            if (selected == null || selected.EncounterCount == 0 ||
                !string.IsNullOrEmpty(selected.Tag) || string.IsNullOrWhiteSpace(tag)) return false;
            if (_encounterHistory.QueryPlayer(selected.SelfPuuid, selected.Puuid,
                selected.Region, selected.PlatformId).Total == 0) return false;
            var created = _playerTags.TryCreateStoredTag(selected.SelfPuuid, selected.Puuid,
                selected.Region, selected.PlatformId, tag);
            if (created) _tagReminders?.TagsChanged();
            return created;
        }

        public LeagueEncounterHistoryPage QueryStoredPlayerEncounters(LeagueSavedPlayerOverviewRecord selected,
            int page, int pageSize, string queueType = null, bool newestFirst = true)
        {
            ThrowIfDisposed();
            if (selected == null) return new LeagueEncounterHistoryPage {
                Records = new LeagueEncounterRecord[0], Page = page, PageSize = pageSize };
            return _encounterHistory.QueryPlayer(selected.SelfPuuid, selected.Puuid, selected.Region,
                selected.PlatformId, page, pageSize, queueType, newestFirst);
        }

        public bool DeleteStoredPlayerEncounter(LeagueSavedPlayerOverviewRecord selected, long gameId)
        {
            ThrowIfDisposed();
            return selected != null && _encounterHistory.DeleteGame(gameId, selected.SelfPuuid,
                selected.Puuid, selected.Region, selected.PlatformId);
        }

        public Task<LeagueEncounterMatchDetailResult> LoadEncounterMatchDetailAsync(
            LeagueEncounterRecord record, CancellationToken token)
        {
            ThrowIfDisposed();
            return _encounterDetails.ReadAsync(record, token);
        }

        public Task<LeagueEncounterMatchDetailResult> LoadDynamicPlayerMatchDetailAsync(
            LeagueDynamicMessageSnapshot snapshot, string targetPuuid,
            LeaguePlayerMatchSummary match, CancellationToken token)
        {
            ThrowIfDisposed();
            if (snapshot?.Session == null || match == null || match.GameId <= 0 ||
                !LeagueDynamicMessageService.SafePuuid(snapshot.SelfPuuid) ||
                !LeagueDynamicMessageService.SafePuuid(targetPuuid) ||
                !snapshot.Players.Any(p => p?.Player != null &&
                    string.Equals(p.Player.PuuId, targetPuuid, StringComparison.Ordinal)) ||
                !string.IsNullOrEmpty(match.PuuId) &&
                    !string.Equals(match.PuuId, targetPuuid, StringComparison.Ordinal) ||
                !LeagueEncounterReplayService.SessionMatches(snapshot.Session,
                    _leagueClient.CurrentSession))
                return Task.FromResult(new LeagueEncounterMatchDetailResult {
                    Status = LeagueEncounterMatchDetailStatus.Unavailable
                });
            return _encounterDetails.ReadHistoryAsync(snapshot.Session, snapshot.SelfPuuid,
                targetPuuid, match, token);
        }

        public Task<LeagueEncounterReplayResult> ExecuteEncounterReplayAsync(
            LeagueEncounterRecord record, LeaguePlayerMatchSummary match, CancellationToken token)
        {
            ThrowIfDisposed();
            return _encounterReplay.ExecuteAsync(record, match, token);
        }

        public Task<Bitmap> LoadEncounterAssetAsync(string reference, CancellationToken token)
        {
            ThrowIfDisposed();
            if (!IsSafeEncounterAssetReference(reference)) return Task.FromResult<Bitmap>(null);
            return MayhemImageCache.GetAsync(reference, _leagueClient, token);
        }

        internal static bool IsSafeEncounterAssetReference(string reference)
        {
            if (string.IsNullOrWhiteSpace(reference) || reference.Length > 256 ||
                !reference.StartsWith("lcu:/lol-game-data/assets/", StringComparison.OrdinalIgnoreCase) ||
                reference.IndexOf("..", StringComparison.Ordinal) >= 0)
                return false;
            foreach (var character in reference.Substring(4))
            {
                if (!((character >= 'a' && character <= 'z') ||
                    (character >= 'A' && character <= 'Z') ||
                    (character >= '0' && character <= '9') ||
                    character == '/' || character == '_' || character == '-' || character == '.'))
                    return false;
            }
            return true;
        }

        public IReadOnlyList<LeagueEncounterRecord> ReadPlayerEncounters(LeagueDynamicMessageSnapshot snapshot,
            string playerPuuid)
        {
            return QueryPlayerEncounters(snapshot, playerPuuid, 1, 40).Records;
        }

        public LeagueEncounterHistoryPage QueryPlayerEncounters(LeagueDynamicMessageSnapshot snapshot,
            string playerPuuid, int page, int pageSize, string queueType = null, bool newestFirst = true)
        {
            ThrowIfDisposed();
            var session = _leagueClient.CurrentSession;
            if (snapshot == null || snapshot.Session == null || session == null ||
                !snapshot.Session.Matches(session) || !LeagueDynamicMessageService.SafePuuid(playerPuuid) ||
                !snapshot.Players.Any(p => p != null && p.Player != null && p.Player.PuuId == playerPuuid))
                return new LeagueEncounterHistoryPage { Records = new LeagueEncounterRecord[0],
                    Page = page, PageSize = pageSize };
            return _encounterHistory.QueryPlayer(snapshot.SelfPuuid, playerPuuid, session.Region,
                session.PlatformId, page, pageSize, queueType, newestFirst);
        }

        public bool DeletePlayerEncounter(LeagueDynamicMessageSnapshot snapshot, string playerPuuid, long gameId)
        {
            ThrowIfDisposed();
            var session = _leagueClient.CurrentSession;
            if (snapshot == null || snapshot.Session == null || session == null ||
                !snapshot.Session.Matches(session) || !LeagueDynamicMessageService.SafePuuid(playerPuuid) ||
                !snapshot.Players.Any(p => p != null && p.Player != null && p.Player.PuuId == playerPuuid)) return false;
            return _encounterHistory.DeleteGame(gameId, snapshot.SelfPuuid, playerPuuid,
                session.Region, session.PlatformId);
        }

        public async Task<bool> UpdatePlayerTagAsync(LeagueDynamicMessageSnapshot snapshot,
            string playerPuuid, string tag, CancellationToken token)
        {
            ThrowIfDisposed();
            if (snapshot == null || snapshot.Session == null || !LeagueDynamicMessageService.SafePuuid(playerPuuid) ||
                !snapshot.Players.Any(p => p != null && p.Player != null && p.Player.PuuId == playerPuuid) ||
                !await _dynamicMessages.IsCurrentAsync(snapshot, token).ConfigureAwait(false)) return false;
            var session = _leagueClient.CurrentSession;
            if (session == null || !snapshot.Session.Matches(session)) return false;
            _playerTags.SetTag(snapshot.SelfPuuid, playerPuuid, session.Region, session.PlatformId, tag);
            _tagReminders?.TagsChanged();
            return true;
        }

        public Task<bool> LoadJungleMessagesAsync(LeagueDynamicMessageSnapshot snapshot, string selectedPuuid, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.LoadJungleAsync(snapshot, selectedPuuid, token);
        }

        public Task<bool> LoadPrivacyMessagesAsync(LeagueDynamicMessageSnapshot snapshot,
            string selectedPuuid, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.LoadPrivacyAsync(snapshot, selectedPuuid, token);
        }

        public Task<bool> LoadEarlyGankMessagesAsync(LeagueDynamicMessageSnapshot snapshot,
            string selectedPuuid, CancellationToken token)
        {
            ThrowIfDisposed();
            return _dynamicMessages.LoadEarlyGankAsync(snapshot, selectedPuuid, token);
        }

        public ISet<string> DynamicSelection(LeagueDynamicMessageSnapshot snapshot) { return _dynamicMessages?.Selection(snapshot); }
        public void SelectDynamicPlayers(LeagueDynamicMessageSnapshot snapshot, IEnumerable<string> selected) { _dynamicMessages?.Select(snapshot, selected); }

        public Task<bool> SendDynamicMessagesAsync(LeagueDynamicMessageSnapshot snapshot, LeagueDynamicMessageOptions options,
            ISet<string> selected, CancellationToken token)
        {
            ThrowIfDisposed();
            if (LeagueDynamicMessageService.SelectedNeedsHistory(snapshot, selected)) return Task.FromResult(false);
            var lines = LeagueDynamicMessageFormatter.Build(snapshot, options, selected);
            return _dynamicMessages.SendAsync(snapshot, lines, QuickMessageIntervalMs, (line, cancellation) =>
                snapshot.Phase == "InProgress" ? _inGameMessages.SendAsync(line, QuickMessageIntervalMs, cancellation) :
                SendQuickMessageAsync(line, cancellation), token);
        }

        public Task<bool> SendPremadeMessagesAsync(LeagueDynamicMessageSnapshot snapshot, LeagueDynamicMessageOptions options,
            ISet<string> selectedGroups, CancellationToken token)
        {
            ThrowIfDisposed();
            if (options != null && LeagueDynamicMessageService.TargetNeedsHistory(snapshot, options.Target))
                return Task.FromResult(false);
            var lines = LeaguePremadeMessageFormatter.Build(snapshot, options, selectedGroups);
            return _dynamicMessages.SendAsync(snapshot, lines, QuickMessageIntervalMs, (line, cancellation) =>
                snapshot.Phase == "InProgress" ? _inGameMessages.SendAsync(line, QuickMessageIntervalMs, cancellation) :
                SendQuickMessageAsync(line, cancellation), token);
        }

        public Task<bool> SendJungleMessagesAsync(LeagueDynamicMessageSnapshot snapshot, LeagueDynamicMessageOptions options,
            ISet<string> selectedPlayers, CancellationToken token)
        {
            ThrowIfDisposed();
            var lines = LeagueJungleMessageFormatter.Build(snapshot, options, selectedPlayers);
            return _dynamicMessages.SendAsync(snapshot, lines, QuickMessageIntervalMs, (line, cancellation) =>
                snapshot.Phase == "InProgress" ? _inGameMessages.SendAsync(line, QuickMessageIntervalMs, cancellation) :
                SendQuickMessageAsync(line, cancellation), token);
        }

        private async Task SendPresetShortcutAsync(string preset, string target)
        {
            if (target != "friendly" && target != "enemy" && target != "all") return;
            if (Interlocked.Exchange(ref _presetShortcutRunning, 1) != 0) return;
            try
            {
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(110)))
                {
                    var options = LeagueDynamicMessageOptions.Parse(DynamicMessageOptionsJson);
                    options.Target = target;
                    var snapshot = await LoadDynamicMessagesAsync(deadline.Token).ConfigureAwait(false);
                    if (snapshot == null || _disposed) return;
                    var selectedPlayers = LeagueDynamicMessageService.TargetPlayers(snapshot, target);
                    if (preset == "rating")
                    {
                        if (!await _dynamicMessages.EnsureHistoriesAsync(snapshot, selectedPlayers, deadline.Token).ConfigureAwait(false)) return;
                        await SendDynamicMessagesAsync(snapshot, options,
                            selectedPlayers, deadline.Token).ConfigureAwait(false);
                    }
                    else if (preset == "premade")
                    {
                        if (!await _dynamicMessages.EnsureHistoriesAsync(snapshot, selectedPlayers, deadline.Token).ConfigureAwait(false)) return;
                        var groups = LeaguePremadeInference.Infer(snapshot).Select(LeaguePremadeMessageFormatter.GroupKey);
                        await SendPremadeMessagesAsync(snapshot, options,
                            new HashSet<string>(groups, StringComparer.Ordinal), deadline.Token).ConfigureAwait(false);
                    }
                    else if (preset == "jungle")
                    {
                        foreach (var player in LeagueDynamicMessageService.JunglePrefetchOrder(snapshot)
                            .Where(p => selectedPlayers.Contains(p.Player.PuuId)))
                        {
                            if (deadline.IsCancellationRequested || _disposed) return;
                            if (!await LoadJungleMessagesAsync(snapshot, player.Player.PuuId, deadline.Token).ConfigureAwait(false))
                                return;
                        }
                        await SendJungleMessagesAsync(snapshot, options, selectedPlayers, deadline.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally { Interlocked.Exchange(ref _presetShortcutRunning, 0); }
        }

        public Task<bool> SendQuickMessageAsync(string message, CancellationToken token)
        {
            ThrowIfDisposed();
            var sender = new LeagueQuickMessageSender(_leagueClient, (ILeagueQuickMessageWriteApi)_leagueClient,
                () => _leagueClient.CurrentSession, () => _dashboard.CurrentGameflowState);
            return sender.SendChatAsync(message, token);
        }

        public void UpdateRespawnOverlayEnabled(bool enabled)
        {
            ThrowIfDisposed();
            _settingsModule.Settings.LeagueRespawnOverlayEnabled = enabled;
            _settingsModule.Settings.Save();
            _respawnOverlay?.Configure(enabled, _dashboard.CurrentGameflowState);
        }
        public bool AutoHandleInvitationsEnabled { get { return _settingsModule.Settings.LeagueAutoHandleInvitationsEnabled; } }
        public bool SkipInvitationsWhenAway { get { return _settingsModule.Settings.LeagueSkipInvitationsWhenAway; } }
        public bool AutoSkipLeaderEnabled { get { return _settingsModule.Settings.LeagueAutoSkipLeaderEnabled; } }
        public string InvitationStrategiesJson { get { return _settingsModule.Settings.LeagueInvitationStrategies; } }
        public int ScheduledFriendInvitationCount { get { return _friendInvitations == null ? 0 : _friendInvitations.PendingCount; } }
        public bool AnnounceFriendInvitations { get { return _friendInvitations != null && _friendInvitations.AnnounceEnabled; } }

        public bool SetFriendInvitationAnnouncement(string lobbyKey, bool enabled)
        {
            ThrowIfDisposed();
            return _friendInvitations != null && _friendInvitations.SetAnnounce(lobbyKey, enabled);
        }

        public Task<LeagueFriendInvitationCatalog> LoadInvitationFriendsAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return _friendInvitations.LoadCatalogAsync(cancellationToken);
        }

        public bool SetScheduledFriendInvitation(string lobbyKey, string puuid, bool selected)
        {
            ThrowIfDisposed();
            if (!_friendInvitations.SetScheduled(lobbyKey, puuid, selected)) return false;
            _friendInvitations.Observe(_dashboard.CurrentGameflowState);
            return true;
        }
        public bool AutoPickEnabled { get { return _settingsModule.Settings.LeagueAutoPickEnabled; } }
        public bool AutoSelectTemporarilyDisabled { get { return _autoSelectTemporarilyDisabled; } }
        public bool AutoBanEnabled { get { return _settingsModule.Settings.LeagueAutoBanEnabled; } }
        public int AutoPickChampionId { get { return _settingsModule.Settings.LeagueAutoPickChampionId; } }
        public int AutoBanChampionId { get { return _settingsModule.Settings.LeagueAutoBanChampionId; } }
        public string AutoSelectProfilesJson { get { return _settingsModule.Settings.LeagueAutoSelectProfiles; } }
        public string AutoSelectServerId
        {
            get { return LeagueSgpMatchHistoryApiClient.CurrentServerId(_leagueClient.CurrentSession); }
        }
        public int AutoMatchmakingMinPartySize { get { return _settingsModule.Settings.LeagueAutoMatchmakingMinPartySize; } }
        public bool AutoMatchmakingWaitForInvitees { get { return _settingsModule.Settings.LeagueAutoMatchmakingWaitForInvitees; } }
        public bool AutoMatchmakingRoomNotices { get { return _settingsModule.Settings.LeagueAutoMatchmakingRoomNotices; } }
        public int AutoMatchmakingStartDelayMs { get { return _settingsModule.Settings.LeagueAutoMatchmakingStartDelayMs; } }
        public int AutoAcceptDelayMs { get { return _settingsModule.Settings.LeagueAutoAcceptDelayMs; } }
        public string AutoMatchmakingStopPolicy { get { return LeagueMatchmakingStopPolicyCodec.Normalize(_settingsModule.Settings.LeagueAutoMatchmakingStopPolicy); } }
        public int AutoMatchmakingStopAfterMs { get { return _settingsModule.Settings.LeagueAutoMatchmakingStopAfterMs; } }

        public Task<LeagueEfficiencyActionResult> RunExitGameAsync()
        {
            ThrowIfDisposed();
            if (_actions == null) throw new InvalidOperationException("League Efficiency action service is not initialized.");
            return _actions.ExitGameAsync();
        }

        internal async Task<LeagueGameRepairResult> RunLaunchRecoveryAsync(CancellationToken token)
        {
            ThrowIfDisposed();
            token.ThrowIfCancellationRequested();
            var state = _dashboard.CurrentGameflowState;
            var key = UiTextKeys.LeagueReconnectUnavailable;
            if (state != null && state.Connected &&
                string.Equals(state.Phase, "GameStart", StringComparison.OrdinalIgnoreCase))
            {
                var age = DateTime.UtcNow - state.UpdatedAtUtc;
                var launch = age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(20)
                    ? state.LaunchStatus : LeagueGameLaunchStatus.Unobservable;
                key = launch == LeagueGameLaunchStatus.ProcessMissing ? UiTextKeys.LeagueLaunchProcessMissing :
                    launch == LeagueGameLaunchStatus.ProcessPresent ? UiTextKeys.LeagueLaunchProcessPresent :
                    launch == LeagueGameLaunchStatus.Observing ? UiTextKeys.LeagueLaunchObserving :
                    UiTextKeys.LeagueLaunchUnobservable;
            }
            else if (_reconnect != null)
            {
                switch (await _reconnect.RequestAsync(state, token).ConfigureAwait(false))
                {
                    case LeagueReconnectOutcome.Submitted: key = UiTextKeys.LeagueReconnectSubmitted; break;
                    case LeagueReconnectOutcome.AlreadyRequested: key = UiTextKeys.LeagueReconnectAlreadyRequested; break;
                    case LeagueReconnectOutcome.Rejected: key = UiTextKeys.LeagueReconnectRejected; break;
                    case LeagueReconnectOutcome.Unconfirmed: key = UiTextKeys.LeagueReconnectUnconfirmed; break;
                    case LeagueReconnectOutcome.ClientRepairing: key = UiTextKeys.LeagueReconnectClientRepairing; break;
                }
            }
            return new LeagueGameRepairResult
            {
                Success = key == UiTextKeys.LeagueReconnectSubmitted,
                Message = UiTextRuntime.Text(key)
            };
        }

        public Task<LeagueEfficiencyActionResult> RunCloseLobbyAsync()
        {
            ThrowIfDisposed();
            if (_actions == null) throw new InvalidOperationException("League Efficiency action service is not initialized.");
            return _actions.CloseLobbyAsync();
        }

        public bool TryUpdateBindings(string exitGame, string closeLobby, out string error)
        {
            return TryApplyBindings(exitGame, closeLobby, true, out error);
        }

        public string ExportAkariGameflowSettings()
        {
            ThrowIfDisposed();
            return LeagueAkariGameflowTransfer.Export(_settingsModule.Settings);
        }

        public bool TryImportAkariGameflowSettings(string json, out string error)
        {
            ThrowIfDisposed();
            Dictionary<string, object> values;
            if (!LeagueAkariGameflowTransfer.TryParse(json, out values, out error)) return false;
            LeagueAkariGameflowTransfer.ApplyValidated(_settingsModule.Settings, values);
            _settingsModule.Settings.Save();
            return true;
        }

        public bool UpdatePostGameSettings(bool autoHonor, bool autoReturn, string honorStrategy, int? honorVoteLimit = null)
        {
            ThrowIfDisposed();
            if (honorVoteLimit < 0 || honorVoteLimit > LeagueHonorStrategy.MaxVoteLimit) return false;
            var settings = _settingsModule.Settings;
            var previousHonor = settings.LeagueAutoHonorTeammateEnabled;
            var previousStrategy = settings.LeagueAutoHonorStrategy;
            var previousVoteLimit = settings.LeagueAutoHonorVoteLimit;
            var previousReturn = settings.LeagueAutoReturnLobbyEnabled;
            settings.LeagueAutoHonorTeammateEnabled = autoHonor;
            settings.LeagueAutoHonorStrategy = LeagueHonorStrategy.Normalize(honorStrategy);
            settings.LeagueAutoHonorVoteLimit = honorVoteLimit ?? previousVoteLimit;
            settings.LeagueAutoReturnLobbyEnabled = autoReturn;
            if (!settings.TrySave())
            {
                settings.LeagueAutoHonorTeammateEnabled = previousHonor;
                settings.LeagueAutoHonorStrategy = previousStrategy;
                settings.LeagueAutoHonorVoteLimit = previousVoteLimit;
                settings.LeagueAutoReturnLobbyEnabled = previousReturn;
                return false;
            }
            if (_postGame != null)
            {
                _postGame.Configure(autoHonor, autoReturn, AutoHonorStrategy, AutoHonorVoteLimit);
                var current = _dashboard.CurrentGameflowState;
                if (current != null) _postGame.Observe(current);
            }
            return true;
        }

        public void UpdateReconnectSetting(bool enabled)
        {
            ThrowIfDisposed();
            _settingsModule.Settings.LeagueAutoReconnectEnabled = enabled;
            _settingsModule.Settings.Save();
            if (_reconnect == null) return;
            _reconnect.Configure(enabled);
            _reconnect.Observe(_dashboard.CurrentGameflowState);
        }

        public void UpdateAramTeamSideSettings(bool enabled, bool visibleToTeam)
        {
            ThrowIfDisposed();
            _settingsModule.Settings.LeagueAutoAramTeamSideEnabled = enabled;
            _settingsModule.Settings.LeagueAutoAramTeamSideVisibleToTeam = visibleToTeam;
            _settingsModule.Settings.Save();
            ConfigureAramTeamSide();
            _aramSide?.Observe(_dashboard.CurrentGameflowState);
        }

        private void ConfigureAramTeamSide()
        {
            _aramSide?.Configure(AutoAramTeamSideEnabled, AutoAramTeamSideVisibleToTeam);
        }

        public void UpdateLoginStatusMessage(bool enabled, string message)
        {
            ThrowIfDisposed();
            _settingsModule.Settings.LeagueAutoLoginStatusMessageEnabled = enabled;
            _settingsModule.Settings.LeagueAutoLoginStatusMessage = LeagueLoginStatusRestoreController.NormalizeSavedMessage(message);
            _settingsModule.Settings.Save();
            ConfigureLoginSignature();
            _loginSignature?.Observe(_dashboard.CurrentGameflowState);
        }

        public void UpdateLoginRankedStatus(bool enabled, string queue, string tier, string division)
        {
            ThrowIfDisposed();
            string safeQueue;
            string safeTier;
            string safeDivision;
            if (!LeaguePresenceService.TryNormalizeRankedStatusForSmokeTest(
                queue, tier, division, out safeQueue, out safeTier, out safeDivision))
                throw new ArgumentException("Invalid automatic displayed-rank setting.");
            _settingsModule.Settings.LeagueAutoLoginRankedStatusEnabled = enabled;
            _settingsModule.Settings.LeagueAutoLoginRankedQueue = safeQueue;
            _settingsModule.Settings.LeagueAutoLoginRankedTier = safeTier;
            _settingsModule.Settings.LeagueAutoLoginRankedDivision = safeDivision;
            _settingsModule.Settings.Save();
            ConfigureLoginSignature();
            _loginSignature?.Observe(_dashboard.CurrentGameflowState);
        }

        public bool AutoReplyEnabled { get { return _settingsModule.Settings.LeagueAutoReplyEnabled; } }
        public bool AutoReplyAwayOnly { get { return _settingsModule.Settings.LeagueAutoReplyAwayOnly; } }
        public string AutoReplyText { get { return _settingsModule.Settings.LeagueAutoReplyText ?? ""; } }

        public void UpdateAutoReply(bool enabled, bool awayOnly, string text)
        {
            ThrowIfDisposed();
            _settingsModule.Settings.LeagueAutoReplyEnabled = enabled;
            _settingsModule.Settings.LeagueAutoReplyAwayOnly = awayOnly;
            _settingsModule.Settings.LeagueAutoReplyText = LeagueAutoReplyController.NormalizeText(text);
            _settingsModule.Settings.Save();
        }

        private void ConfigureAutoReply()
        {
            _autoReply?.Configure(AutoReplyEnabled, AutoReplyAwayOnly, AutoReplyText, LockOfflineStatusEnabled);
            _autoReply?.Observe(_dashboard.CurrentGameflowState);
        }

        public void UpdateLockOfflineStatus(bool enabled)
        {
            ThrowIfDisposed();
            _settingsModule.Settings.LeagueLockOfflineStatusEnabled = enabled;
            _settingsModule.Settings.Save();
            _offlineLock?.Configure(enabled);
            ConfigureAutoReply();
        }

        private void ConfigureLoginSignature()
        {
            _loginSignature?.Configure(AutoLoginStatusMessageEnabled, AutoLoginStatusMessage,
                AutoLoginRankedStatusEnabled, AutoLoginRankedQueue, AutoLoginRankedTier, AutoLoginRankedDivision);
        }

        public void UpdateInvitationSettings(bool handleInvitations, bool skipWhenAway, string policiesJson, bool autoSkipLeader)
        {
            ThrowIfDisposed();
            var canonical = LeagueInvitationPolicies.NormalizeJson(policiesJson);
            if (!string.Equals(canonical, policiesJson, StringComparison.Ordinal))
                throw new ArgumentException("Invalid lobby invitation policies.", nameof(policiesJson));
            _settingsModule.Settings.LeagueAutoHandleInvitationsEnabled = handleInvitations;
            _settingsModule.Settings.LeagueSkipInvitationsWhenAway = skipWhenAway;
            _settingsModule.Settings.LeagueInvitationStrategies = canonical;
            _settingsModule.Settings.LeagueAutoSkipLeaderEnabled = autoSkipLeader;
            _settingsModule.Settings.Save();
            ConfigureLobbyInvitations();
            _lobbyInvitations?.Observe(_dashboard.CurrentGameflowState);
        }

        private readonly object _presetGate = new object();
        private string _presetPhase;

        internal string AutomationPresetName => LeagueAutomationPresets.Current(_settingsModule.Settings);
        internal LeagueAutomationPresets.Preview PreviewAutomationPreset(string key) =>
            LeagueAutomationPresets.Resolve(_settingsModule.Settings, key);

        internal string ApplyAutomationPreset(string key, Func<LeagueAutomationPresets.Preview, bool> confirm)
        {
            var preview = PreviewAutomationPreset(key);
            if (preview == null || !preview.Changed) return UiTextRuntime.Text(UiTextKeys.AutomationPresetUnchanged);
            if (preview.NeedsConfirmation && !confirm(preview)) return UiTextRuntime.Text(UiTextKeys.AutomationPresetCanceled);
            lock (_presetGate)
            {
                var current = PreviewAutomationPreset(key);
                if (current == null || current.Previous != preview.Previous || current.Mask != preview.Mask)
                    return UiTextRuntime.Text(UiTextKeys.AutomationPresetStale);
                var previousPhase = _presetPhase;
                _presetPhase = AutomationPhase(_dashboard.CurrentGameflowState);
                var settings = _settingsModule.Settings;
                if (!LeagueAutomationPresets.Apply(settings, current, settings.TrySave))
                {
                    _presetPhase = previousPhase;
                    return UiTextRuntime.Text(UiTextKeys.AutomationPresetFailed);
                }
                return settings.AutomationDeferred != 0 ? UiTextRuntime.Text(UiTextKeys.AutomationPresetDeferred) : UiTextRuntime.Text(UiTextKeys.AutomationPresetSaved);
            }
        }

        private static string AutomationPhase(LeagueDashboardPhaseState state) =>
            state?.Connected == true ? state.Phase : null;

        private bool Active(bool enabled, LeagueAutomation bit) =>
            enabled && _settingsModule.Settings.AutomationCanRun(bit);

        private void ConfigurePresetOwners(bool startCurrent)
        {
            _postGame?.Configure(Active(AutoHonorEnabled, LeagueAutomation.Honor),
                Active(AutoReturnLobbyEnabled, LeagueAutomation.Return), AutoHonorStrategy, AutoHonorVoteLimit);
            _reconnect?.Configure(Active(AutoReconnectEnabled, LeagueAutomation.Reconnect), startCurrent);
            _matchmaking?.Configure(Active(AutoMatchmakingEnabled, LeagueAutomation.Search),
                Active(AutoAcceptEnabled, LeagueAutomation.Accept), AutoMatchmakingMinPartySize,
                AutoMatchmakingStartDelayMs, AutoAcceptDelayMs, AutoMatchmakingWaitForInvitees,
                AutoMatchmakingRoomNotices, startCurrent);
            ConfigureMatchmakingStopController();
            ConfigureAutoSelect(startCurrent);
            ConfigureLobbyInvitations();
        }

        private void ConfigureLobbyInvitations()
        {
            _lobbyInvitations?.Configure(Active(AutoHandleInvitationsEnabled, LeagueAutomation.Invitations), SkipInvitationsWhenAway,
                InvitationStrategiesJson, Active(AutoSkipLeaderEnabled, LeagueAutomation.Leader));
        }

        private void HandleAppSettingsSaved(AppSettings settings)
        {
            if (_disposed || _lobbyInvitations == null || !ReferenceEquals(settings, _settingsModule.Settings)) return;
            _readyReminder?.RefreshSettings();
            var quickKeys = LeagueQuickMessageHotkeys.NormalizeJson(settings.LeagueQuickMessageHotkeys);
            if (!string.Equals(quickKeys, _appliedQuickMessageHotkeys, StringComparison.Ordinal) ||
                !string.Equals(DynamicMessageOptionsJson, _appliedDynamicOptions, StringComparison.Ordinal))
            {
                string hotkeyError;
                if (!TryApplyBindings(ExitGameHotkey, CloseLobbyHotkey, quickKeys, false, out hotkeyError))
                    AppLog.Warning("League quick-message hotkey settings could not be applied: " + hotkeyError);
            }
            // Cloud restore updates the same Settings object. Reconfigure all opt-in
            // gameflow owners, including post-game and reconnect, before observing the phase.
            ConfigurePresetOwners(settings.AutomationDeferred == 0);
            _postGame?.Observe(_dashboard.CurrentGameflowState);
            _reconnect?.Observe(_dashboard.CurrentGameflowState);
            _matchmaking?.Observe(_dashboard.CurrentGameflowState);
            _matchmakingStop?.Observe(_dashboard.CurrentGameflowState);
            _autoSelect?.Observe(_dashboard.CurrentGameflowState);
            _lobbyInvitations.Observe(_dashboard.CurrentGameflowState);
            ConfigureAramTeamSide();
            _aramSide?.Observe(_dashboard.CurrentGameflowState);
            ConfigureLoginSignature();
            _loginSignature?.Observe(_dashboard.CurrentGameflowState);
            _offlineLock?.Configure(LockOfflineStatusEnabled);
            ConfigureAutoReply();
            _respawnOverlay?.Configure(RespawnOverlayEnabled, _dashboard.CurrentGameflowState);
            ConfigureQuickMessagePanel();
            ConfigureJunglePrefetch(_dashboard.CurrentGameflowState);
        }

        public Task<IReadOnlyList<LeagueProfileChampionOption>> LoadChampionsAsync(System.Threading.CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            return new LeagueProfileCustomizationService(_leagueClient, (ILeagueProfileWriteApi)_leagueClient)
                .LoadChampionsAsync(cancellationToken);
        }

        public void UpdateAutoSelectSettings(bool autoPick, int pickId, bool autoBan, int banId)
        {
            ThrowIfDisposed();
            var profiles = LeagueAutoSelectProfiles.Parse(AutoSelectProfilesJson);
            if (autoPick && pickId <= 0 && !profiles.Any(p => p.Picks.Count > 0) ||
                autoBan && banId <= 0 && !profiles.Any(p => p.Bans.Count > 0))
                throw new ArgumentException("Enabled auto-select requires a configured champion.");
            _settingsModule.Settings.LeagueAutoPickEnabled = autoPick;
            _settingsModule.Settings.LeagueAutoBanEnabled = autoBan;
            _settingsModule.Settings.LeagueAutoPickChampionId = Math.Max(0, Math.Min(10000, pickId));
            _settingsModule.Settings.LeagueAutoBanChampionId = Math.Max(0, Math.Min(10000, banId));
            _settingsModule.Settings.Save();
            ConfigureAutoSelect();
            _autoSelect?.Observe(_dashboard.CurrentGameflowState);
        }

        public void UpdateAutoSelectTemporaryPause(bool paused)
        {
            ThrowIfDisposed();
            _autoSelectTemporarilyDisabled = paused;
            _autoSelect?.SetTemporarilyDisabled(paused);
        }

        private void ConfigureAutoSelect(bool startCurrent = true)
        {
            _autoSelect?.Configure(Active(AutoPickEnabled, LeagueAutomation.Pick), AutoPickChampionId,
                Active(AutoBanEnabled, LeagueAutomation.Ban), AutoBanChampionId, AutoSelectProfilesJson, startCurrent);
        }

        public void UpdateAutoSelectProfiles(string profiles)
        {
            ThrowIfDisposed();
            var canonical = LeagueAutoSelectProfiles.Serialize(LeagueAutoSelectProfiles.Parse(profiles));
            if (!string.Equals(canonical, profiles, StringComparison.Ordinal))
                throw new ArgumentException("Invalid automatic-selection profile configuration.");
            _settingsModule.Settings.LeagueAutoSelectProfiles = canonical;
            _settingsModule.Settings.Save();
            ConfigureAutoSelect();
            _autoSelect?.Observe(_dashboard.CurrentGameflowState);
        }

        public void UpdateMatchmakingSettings(
            bool autoSearch,
            bool autoAccept,
            int minimumPartySize,
            int searchStartDelayMs,
            int acceptDelayMs,
            string stopPolicy,
            int stopAfterMs,
            bool waitForInvitees,
            bool roomNotices,
            bool? readyReminder = null)
        {
            ThrowIfDisposed();
            minimumPartySize = Math.Max(1, Math.Min(5, minimumPartySize));
            searchStartDelayMs = Math.Max(0, Math.Min(60000, searchStartDelayMs));
            acceptDelayMs = Math.Max(0, Math.Min(15000, acceptDelayMs));
            stopPolicy = LeagueMatchmakingStopPolicyCodec.Normalize(stopPolicy);
            stopAfterMs = Math.Max(1000, Math.Min(600000, stopAfterMs));
            _settingsModule.Settings.LeagueAutoMatchmakingEnabled = autoSearch;
            _settingsModule.Settings.LeagueAutoMatchmakingWaitForInvitees = waitForInvitees;
            _settingsModule.Settings.LeagueAutoMatchmakingRoomNotices = roomNotices;
            _settingsModule.Settings.LeagueAutoAcceptEnabled = autoAccept;
            if (readyReminder.HasValue)
            {
                _settingsModule.Settings.LeagueReadyReminderEnabled = readyReminder.Value;
                _readyReminder?.RefreshSettings();
            }
            _settingsModule.Settings.LeagueAutoMatchmakingMinPartySize = minimumPartySize;
            _settingsModule.Settings.LeagueAutoMatchmakingStartDelayMs = searchStartDelayMs;
            _settingsModule.Settings.LeagueAutoAcceptDelayMs = acceptDelayMs;
            _settingsModule.Settings.LeagueAutoMatchmakingStopPolicy = stopPolicy;
            _settingsModule.Settings.LeagueAutoMatchmakingStopAfterMs = stopAfterMs;
            _settingsModule.Settings.Save();
            if (_matchmaking != null)
                _matchmaking.Configure(autoSearch, autoAccept, minimumPartySize, searchStartDelayMs, acceptDelayMs, waitForInvitees, roomNotices);
            ConfigureMatchmakingStopController();

            var current = _dashboard.CurrentGameflowState;
            if (current != null)
            {
                if (_matchmaking != null) _matchmaking.Observe(current);
                if (_matchmakingStop != null) _matchmakingStop.Observe(current);
            }
        }

        private void ConfigureMatchmakingStopController()
        {
            if (_matchmakingStop == null) return;
            // The stop strategy belongs to the auto-matchmaking workflow. Turning auto matchmaking
            // off also turns this automatic DELETE behavior off, even when an old policy is saved.
            var effective = Active(AutoMatchmakingEnabled, LeagueAutomation.Search)
                ? AutoMatchmakingStopPolicy
                : LeagueMatchmakingStopPolicyCodec.Never;
            _matchmakingStop.Configure(effective, AutoMatchmakingStopAfterMs);
        }

        private bool TryApplyBindings(string exitGame, string closeLobby, bool persist, out string error)
        {
            return TryApplyBindings(exitGame, closeLobby, QuickMessageHotkeysJson, persist, out error);
        }

        private bool TryApplyBindings(string exitGame, string closeLobby, string quickJson, bool persist, out string error, string dynamicJson = null)
        {
            ThrowIfDisposed();
            LeagueHotkeyBinding exitBinding;
            LeagueHotkeyBinding lobbyBinding;
            if (!LeagueHotkeyBinding.TryParse(exitGame, out exitBinding, out error)) return false;
            if (!LeagueHotkeyBinding.TryParse(closeLobby, out lobbyBinding, out error)) return false;

            var requested = new Dictionary<string, LeagueHotkeyBinding>(StringComparer.Ordinal)
            {
                { ExitGameAction, exitBinding },
                { CloseLobbyAction, lobbyBinding }
            };
            var quick = LeagueQuickMessageHotkeys.Parse(quickJson);
            for (var i = 0; i < LeagueQuickMessagePresets.SlotCount; i++)
            {
                LeagueHotkeyBinding binding;
                if (!LeagueHotkeyBinding.TryParse(quick[i], out binding, out error)) return false;
                requested[QuickMessageActionPrefix + (i + 1)] = binding;
            }
            LeagueHotkeyBinding cancel;
            if (!LeagueHotkeyBinding.TryParse(quick[LeagueQuickMessagePresets.SlotCount], out cancel, out error)) return false;
            requested[QuickMessageCancelAction] = cancel;
            var dynamicOptions = LeagueDynamicMessageOptions.Parse(dynamicJson ?? DynamicMessageOptionsJson);
            var dynamicKeys = new[] { dynamicOptions.FriendlyShortcut, dynamicOptions.EnemyShortcut, dynamicOptions.AllShortcut };
            var jungleKeys = new[] { dynamicOptions.JungleFriendlyShortcut, dynamicOptions.JungleEnemyShortcut, dynamicOptions.JungleAllShortcut };
            var premadeKeys = new[] { dynamicOptions.PremadeFriendlyShortcut, dynamicOptions.PremadeEnemyShortcut, dynamicOptions.PremadeAllShortcut };
            var targets = new[] { "friendly", "enemy", "all" };
            for (var index = 0; index < targets.Length; index++)
            {
                LeagueHotkeyBinding binding;
                if (!LeagueHotkeyBinding.TryParse(dynamicKeys[index], out binding, out error)) return false;
                requested[DynamicMessagePrefix + targets[index]] = binding;
                if (!LeagueHotkeyBinding.TryParse(jungleKeys[index], out binding, out error)) return false;
                requested[JungleMessagePrefix + targets[index]] = binding;
                if (!LeagueHotkeyBinding.TryParse(premadeKeys[index], out binding, out error)) return false;
                requested[PremadeMessagePrefix + targets[index]] = binding;
            }
            if (!_hotkeys.TryApply(requested, out error)) return false;
            _occupiedKeys = requested.Values.Where(binding => binding.Enabled &&
                binding.Modifiers == LeagueHotkeyModifiers.None).Select(binding => binding.ToString()).ToArray();

            _appliedDynamicOptions = LeagueDynamicMessageOptions.Save(dynamicOptions);
            _appliedQuickMessageHotkeys = LeagueQuickMessageHotkeys.NormalizeJson(quickJson);

            if (persist)
            {
                _settingsModule.Settings.LeagueExitGameHotkey = exitBinding.ToString();
                _settingsModule.Settings.LeagueCloseLobbyHotkey = lobbyBinding.ToString();
                _settingsModule.Settings.LeagueQuickMessageHotkeys = _appliedQuickMessageHotkeys;
                _settingsModule.Settings.Save();
            }
            return true;
        }

        private void HandleHonorAttemptCompleted(LeagueHonorAttemptStatus status)
        {
            if (_disposed || status == null) return;
            var copy = status.Clone();
            lock (_honorSync) _lastHonorStatus = copy;
            var handler = HonorStatusChanged;
            if (handler != null)
            {
                try { handler(copy.Clone()); }
                catch (Exception exception) { AppLog.Info("League honor UI observer skipped: " + exception.Message); }
            }
        }

        private void HandleGameflowState(LeagueDashboardPhaseState state)
        {
            if (_disposed) return;
            lock (_presetGate)
            {
                var settings = _settingsModule.Settings;
                if (settings.AutomationDeferred != 0 &&
                    !string.Equals(_presetPhase, AutomationPhase(state), StringComparison.Ordinal) &&
                    state?.Connected == true && !string.IsNullOrEmpty(state.Phase))
                {
                    settings.AutomationDeferred = 0;
                    ConfigurePresetOwners(false);
                }
            }
            _encounterRecorder?.Observe(state);
            _tagReminders?.Observe(state);
            _dynamicMessages?.Observe(state);
            ConfigureJunglePrefetch(state);
            var dynamicPhase = state != null && state.Connected ? state.Phase : null;
            if (_dynamicObservedPhase != dynamicPhase)
            {
                _dynamicObservedPhase = dynamicPhase;
                try { DynamicMessageContextChanged?.Invoke(); }
                catch (Exception exception) { AppLog.Info("Dynamic message view skipped: " + exception.GetType().Name); }
            }
            if (state == null || !state.Connected || state.Phase != "InProgress") _inGameMessages?.Cancel();
            if (_postGame != null) _postGame.Observe(state);
            if (_matchmaking != null) _matchmaking.Observe(state);
            _readyReminder?.ObserveAsync(state).Forget("League ready reminder");
            if (_matchmakingStop != null) _matchmakingStop.Observe(state);
            if (_reconnect != null) _reconnect.Observe(state);
            if (_autoSelect != null) _autoSelect.Observe(state);
            if (_lobbyInvitations != null) _lobbyInvitations.Observe(state);
            if (_friendInvitations != null) _friendInvitations.Observe(state);
            if (_aramSide != null) _aramSide.Observe(state);
            if (_loginSignature != null) _loginSignature.Observe(state);
            _autoReply?.Observe(state);
            _respawnOverlay?.Observe(state);
            _quickMessagePanel?.Observe(state);
        }

        private void ConfigureJunglePrefetch(LeagueDashboardPhaseState state)
        {
            var options = LeagueDynamicMessageOptions.Parse(_appliedDynamicOptions);
            var eligible = !_disposed && _dynamicMessages != null && state != null && state.Connected &&
                state.Phase == "ChampSelect" && LeagueDynamicMessageService.JunglePrefetchEnabled(options);
            CancellationTokenSource toCancel = null;
            CancellationTokenSource toStart = null;
            CancellationToken startToken = CancellationToken.None;
            lock (_junglePrefetchSync)
            {
                if (!eligible)
                {
                    toCancel = _junglePrefetchCancellation;
                    _junglePrefetchCancellation = null;
                    _junglePrefetchAttempted = false;
                    _junglePrefetchAttempts = 0;
                    _junglePrefetchLastAttemptUtc = DateTime.MinValue;
                }
                else if (!_junglePrefetchAttempted && _junglePrefetchAttempts < 2 &&
                    DateTime.UtcNow - _junglePrefetchLastAttemptUtc >= TimeSpan.FromSeconds(5))
                {
                    _junglePrefetchAttempted = true;
                    _junglePrefetchAttempts++;
                    _junglePrefetchLastAttemptUtc = DateTime.UtcNow;
                    _junglePrefetchCancellation = toStart = new CancellationTokenSource(TimeSpan.FromSeconds(110));
                    startToken = toStart.Token;
                }
            }
            if (toCancel != null)
            {
                try { toCancel.Cancel(); }
                catch (ObjectDisposedException) { }
            }
            if (toStart != null)
                Task.Run(() => PrefetchJungleAsync(toStart, options, startToken)).Forget("League jungle history prefetch");
        }

        private async Task PrefetchJungleAsync(CancellationTokenSource owner, LeagueDynamicMessageOptions options, CancellationToken token)
        {
            var retryUnavailableRoster = false;
            try
            {
                var snapshot = await LoadDynamicMessagesAsync(token).ConfigureAwait(false);
                if (snapshot == null)
                {
                    retryUnavailableRoster = !token.IsCancellationRequested;
                    return;
                }
                if (snapshot.Phase != "ChampSelect" || token.IsCancellationRequested) return;
                var selected = new HashSet<string>(StringComparer.Ordinal);
                if (!string.IsNullOrEmpty(options.JungleAllShortcut))
                    selected.UnionWith(LeagueDynamicMessageService.TargetPlayers(snapshot, "all"));
                else
                {
                    if (!string.IsNullOrEmpty(options.JungleFriendlyShortcut))
                        selected.UnionWith(LeagueDynamicMessageService.TargetPlayers(snapshot, "friendly"));
                    if (!string.IsNullOrEmpty(options.JungleEnemyShortcut))
                        selected.UnionWith(LeagueDynamicMessageService.TargetPlayers(snapshot, "enemy"));
                }
                var completed = 0;
                foreach (var player in LeagueDynamicMessageService.JunglePrefetchOrder(snapshot))
                {
                    token.ThrowIfCancellationRequested();
                    if (!selected.Contains(player.Player.PuuId)) continue;
                    if (!await LoadJungleMessagesAsync(snapshot, player.Player.PuuId, token).ConfigureAwait(false))
                    {
                        if (token.IsCancellationRequested) break;
                        continue;
                    }
                    completed++;
                }
                if (!token.IsCancellationRequested)
                    AppLog.Info("League jungle history prefetch: " + completed + " player(s) prepared.");
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) when (_disposed) { }
            catch (Exception exception)
            {
                AppLog.Warning("League jungle history prefetch stopped: " + exception.GetType().Name);
            }
            finally
            {
                lock (_junglePrefetchSync)
                    if (ReferenceEquals(_junglePrefetchCancellation, owner))
                    {
                        _junglePrefetchCancellation = null;
                        if (retryUnavailableRoster) _junglePrefetchAttempted = false;
                    }
                owner.Dispose();
            }
        }

        private void HandleHotkey(string action)
        {
            if (_disposed || _actions == null) return;
            if (string.Equals(action, ExitGameAction, StringComparison.Ordinal))
                RunQuietly(_actions.ExitGameAsync(), "League exit-game hotkey");
            else if (string.Equals(action, CloseLobbyAction, StringComparison.Ordinal))
                RunQuietly(_actions.CloseLobbyAsync(), "League close-lobby hotkey");
            else if (string.Equals(action, QuickMessageCancelAction, StringComparison.Ordinal))
            {
                _inGameMessages?.Cancel();
                _dynamicMessages?.Cancel();
            }
            else if (action != null && action.StartsWith(DynamicMessagePrefix, StringComparison.Ordinal))
                SendPresetShortcutAsync("rating", action.Substring(DynamicMessagePrefix.Length)).Forget("League dynamic message shortcut");
            else if (action != null && action.StartsWith(JungleMessagePrefix, StringComparison.Ordinal))
                SendPresetShortcutAsync("jungle", action.Substring(JungleMessagePrefix.Length)).Forget("League jungle message shortcut");
            else if (action != null && action.StartsWith(PremadeMessagePrefix, StringComparison.Ordinal))
                SendPresetShortcutAsync("premade", action.Substring(PremadeMessagePrefix.Length)).Forget("League premade message shortcut");
            else if (action != null && action.StartsWith(QuickMessageActionPrefix, StringComparison.Ordinal))
            {
                int slot;
                if (int.TryParse(action.Substring(QuickMessageActionPrefix.Length), out slot) &&
                    slot > 0 && slot <= LeagueQuickMessagePresets.SlotCount)
                    SendSavedQuickMessageAsync(slot - 1).Forget("League quick-message shortcut");
            }
        }

        private async Task SendSavedQuickMessageAsync(int index)
        {
            var text = LeagueQuickMessagePresets.Parse(QuickMessagePresetsJson)[index];
            if (string.IsNullOrEmpty(text) || _disposed) return;
            var phase = _dashboard.CurrentGameflowState;
            if (phase != null && phase.Connected && phase.Phase == "InProgress")
                await _inGameMessages.SendAsync(text, QuickMessageIntervalMs).ConfigureAwait(false);
            else
                await SendQuickMessageAsync(text, CancellationToken.None).ConfigureAwait(false);
        }

        private static async void RunQuietly(Task<LeagueEfficiencyActionResult> task, string operation)
        {
            try
            {
                var result = await task.ConfigureAwait(true);
                AppLog.Info(operation + ": " + (result == null ? "no-result" : result.Status + "/" + result.Detail));
            }
            catch (Exception exception)
            {
                AppLog.Error(operation + " failed", exception);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LeagueEfficiencyModule));
            if (_hotkeys == null) throw new InvalidOperationException("League Efficiency module is not initialized.");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _actions?.Dispose();
            CancellationTokenSource junglePrefetch;
            lock (_junglePrefetchSync)
            {
                junglePrefetch = _junglePrefetchCancellation;
                _junglePrefetchCancellation = null;
                _junglePrefetchAttempted = false;
                _junglePrefetchAttempts = 0;
            }
            if (junglePrefetch != null)
            {
                try { junglePrefetch.Cancel(); }
                catch (ObjectDisposedException) { }
            }
            DynamicMessageContextChanged = null;
            _readyReminder?.Dispose();
            ReadyReminder = null;
            FriendPresenceReminder = null;
            _dynamicMessages?.Dispose();
            _encounterRecorder?.Dispose();
            _autoReply?.Dispose();
            _tagReminders?.Dispose();
            _respawnOverlay?.Dispose();
            _quickMessagePanel?.Dispose();
            _quickMessagePanel = null;
            _inGameMessages?.Dispose();
            AppSettings.Saved -= HandleAppSettingsSaved;
            _dashboard.GameflowStateChanged -= HandleGameflowState;
            if (_loginSignature != null)
            {
                _loginSignature.Dispose();
                _loginSignature = null;
            }
            if (_offlineLock != null)
            {
                _offlineLock.Dispose();
                _offlineLock = null;
            }
            if (_aramSide != null)
            {
                _aramSide.Dispose();
                _aramSide = null;
            }
            if (_friendInvitations != null)
            {
                _friendInvitations.Dispose();
                _friendInvitations = null;
            }
            if (_lobbyInvitations != null)
            {
                _lobbyInvitations.Dispose();
                _lobbyInvitations = null;
            }
            if (_autoSelect != null)
            {
                _autoSelect.Dispose();
                _autoSelect = null;
            }
            if (_reconnect != null)
            {
                _reconnect.Dispose();
                _reconnect = null;
            }
            if (_matchmakingStop != null)
            {
                _matchmakingStop.Dispose();
                _matchmakingStop = null;
            }
            if (_matchmaking != null)
            {
                _matchmaking.Dispose();
                _matchmaking = null;
            }
            if (_postGame != null)
            {
                _postGame.HonorAttemptCompleted -= HandleHonorAttemptCompleted;
                _postGame.Dispose();
                _postGame = null;
            }
            if (_hotkeys != null)
            {
                _hotkeys.HotkeyPressed -= HandleHotkey;
                _hotkeys.Dispose();
                _hotkeys = null;
            }
            lock (_honorSync) _lastHonorStatus = null;
            HonorStatusChanged = null;
            _actions = null;
        }
    }
}
