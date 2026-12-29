using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using FACM.Pets;
using FACM.Theming;

namespace FACM.Services
{
    internal sealed class CloudSettingsSnapshot
    {
        public bool AutoUpdateEnabled { get; set; }
        public string ThemeId { get; set; }
        public string PetStyleId { get; set; }
        public bool AnimalPetEnabled { get; set; }
        public bool LeagueAutoApplyRecommended { get; set; }
        public int? LeagueAutoLoadoutDelayMs { get; set; }
        public bool LeagueChampionSpellPresetsEnabled { get; set; }
        public string LeagueChampionSpellPresets { get; set; }
        public string LeagueChampionRunePresets { get; set; }
        public string LeagueExitGameHotkey { get; set; }
        public string LeagueCloseLobbyHotkey { get; set; }
        public bool LeagueAutoHonorTeammateEnabled { get; set; }
        public string LeagueAutoHonorStrategy { get; set; }
        public int? LeagueAutoHonorVoteLimit { get; set; }
        public bool LeagueAutoReturnLobbyEnabled { get; set; }
        public bool LeagueAutoMatchmakingEnabled { get; set; }
        public bool? LeagueAutoMatchmakingWaitForInvitees { get; set; }
        public bool LeagueAutoMatchmakingRoomNotices { get; set; }
        public bool LeagueAutoAcceptEnabled { get; set; }
        public bool LeagueAutoHandleInvitationsEnabled { get; set; }
        public bool LeagueSkipInvitationsWhenAway { get; set; } = false;
        public string LeagueInvitationStrategies { get; set; } = "{}";
        public bool LeagueAutoSkipLeaderEnabled { get; set; }
        public bool LeagueAutoAramTeamSideEnabled { get; set; }
        public bool LeagueAutoAramTeamSideVisibleToTeam { get; set; }
        public bool LeagueAutoLoginStatusMessageEnabled { get; set; }
        public string LeagueAutoLoginStatusMessage { get; set; }
        public bool LeagueAutoLoginRankedStatusEnabled { get; set; }
        public string LeagueAutoLoginRankedQueue { get; set; } = "RANKED_SOLO_5x5";
        public string LeagueAutoLoginRankedTier { get; set; } = "CHALLENGER";
        public string LeagueAutoLoginRankedDivision { get; set; } = string.Empty;
        public bool LeagueAutoPickEnabled { get; set; }
        public bool LeagueAutoBanEnabled { get; set; }
        public int LeagueAutoPickChampionId { get; set; }
        public int LeagueAutoBanChampionId { get; set; }
        public string LeagueAutoSelectProfiles { get; set; }
        public bool LeagueAutoReplyEnabled { get; set; }
        public bool LeagueAutoReplyAwayOnly { get; set; }
        public string LeagueAutoReplyText { get; set; }
        public bool LeagueLockOfflineStatusEnabled { get; set; }
        public bool LeagueRespawnOverlayEnabled { get; set; }
        public string LeagueDynamicMessageOptions { get; set; }
        public string LeagueQuickMessagePresets { get; set; }
        public string LeagueQuickMessagePanelKey { get; set; }
        public string LeagueQuickMessagePanelPresets { get; set; }
        public string LeagueQuickMessageHotkeys { get; set; }
        public int? LeagueQuickMessageIntervalMs { get; set; }
        public int LeagueAutoMatchmakingMinPartySize { get; set; }
        public int LeagueAutoMatchmakingStartDelayMs { get; set; }
        public int LeagueAutoAcceptDelayMs { get; set; }
        public string LeagueAutoMatchmakingStopPolicy { get; set; }
        public int LeagueAutoMatchmakingStopAfterMs { get; set; }
        public bool LeagueRuntimeCompanionPinned { get; set; }
        public bool LeagueRuntimeCompanionCollapsed { get; set; }
        public bool LeaguePersonalStatsEnabled { get; set; }
        public bool LeagueCloudRankingEnabled { get; set; }

        internal static CloudSettingsSnapshot Capture(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            return new CloudSettingsSnapshot
            {
                AutoUpdateEnabled = settings.AutoUpdateEnabled,
                ThemeId = ThemeCatalog.Get(settings.ThemeId).Id,
                PetStyleId = AnimalPetCatalog.Get(settings.PetStyleId).Id,
                AnimalPetEnabled = settings.AnimalPetEnabled,
                LeagueAutoApplyRecommended = settings.LeagueAutoApplyRecommended,
                LeagueAutoLoadoutDelayMs = FACM.League.LeagueAutoApplyCoordinator.NormalizeDelay(settings.LeagueAutoLoadoutDelayMs),
                LeagueChampionSpellPresetsEnabled = settings.LeagueChampionSpellPresetsEnabled,
                LeagueChampionSpellPresets = settings.LeagueChampionSpellPresets ?? string.Empty,
                LeagueChampionRunePresets = settings.LeagueChampionRunePresets ?? string.Empty,
                LeagueExitGameHotkey = settings.LeagueExitGameHotkey ?? string.Empty,
                LeagueCloseLobbyHotkey = settings.LeagueCloseLobbyHotkey ?? string.Empty,
                LeagueAutoHonorTeammateEnabled = settings.LeagueAutoHonorTeammateEnabled,
                LeagueAutoHonorStrategy = FACM.League.LeagueHonorStrategy.Normalize(settings.LeagueAutoHonorStrategy),
                LeagueAutoHonorVoteLimit = FACM.League.LeagueHonorStrategy.NormalizeVoteLimit(settings.LeagueAutoHonorVoteLimit),
                LeagueAutoReturnLobbyEnabled = settings.LeagueAutoReturnLobbyEnabled,
                LeagueAutoMatchmakingEnabled = settings.LeagueAutoMatchmakingEnabled,
                LeagueAutoMatchmakingWaitForInvitees = settings.LeagueAutoMatchmakingWaitForInvitees,
                LeagueAutoMatchmakingRoomNotices = settings.LeagueAutoMatchmakingRoomNotices,
                LeagueAutoAcceptEnabled = settings.LeagueAutoAcceptEnabled,
                LeagueAutoHandleInvitationsEnabled = settings.LeagueAutoHandleInvitationsEnabled,
                LeagueSkipInvitationsWhenAway = settings.LeagueSkipInvitationsWhenAway,
                LeagueInvitationStrategies = FACM.League.LeagueInvitationPolicies.NormalizeJson(settings.LeagueInvitationStrategies),
                LeagueAutoSkipLeaderEnabled = settings.LeagueAutoSkipLeaderEnabled,
                LeagueAutoAramTeamSideEnabled = settings.LeagueAutoAramTeamSideEnabled,
                LeagueAutoAramTeamSideVisibleToTeam = settings.LeagueAutoAramTeamSideVisibleToTeam,
                LeagueAutoLoginStatusMessageEnabled = settings.LeagueAutoLoginStatusMessageEnabled,
                LeagueAutoLoginStatusMessage = FACM.League.LeagueLoginStatusRestoreController.NormalizeSavedMessage(settings.LeagueAutoLoginStatusMessage),
                LeagueAutoLoginRankedStatusEnabled = settings.LeagueAutoLoginRankedStatusEnabled,
                LeagueAutoLoginRankedQueue = settings.LeagueAutoLoginRankedQueue,
                LeagueAutoLoginRankedTier = settings.LeagueAutoLoginRankedTier,
                LeagueAutoLoginRankedDivision = settings.LeagueAutoLoginRankedDivision,
                LeagueAutoPickEnabled = settings.LeagueAutoPickEnabled,
                LeagueAutoBanEnabled = settings.LeagueAutoBanEnabled,
                LeagueAutoPickChampionId = settings.LeagueAutoPickChampionId,
                LeagueAutoBanChampionId = settings.LeagueAutoBanChampionId,
                LeagueAutoSelectProfiles = settings.LeagueAutoSelectProfiles,
                LeagueAutoReplyEnabled = settings.LeagueAutoReplyEnabled,
                LeagueRespawnOverlayEnabled = settings.LeagueRespawnOverlayEnabled,
                LeagueDynamicMessageOptions = FACM.League.LeagueDynamicMessageOptions.Save(FACM.League.LeagueDynamicMessageOptions.Parse(settings.LeagueDynamicMessageOptions)),
                LeagueQuickMessagePresets = FACM.League.LeagueQuickMessagePresets.NormalizeJson(settings.LeagueQuickMessagePresets),
                LeagueQuickMessagePanelKey = FACM.League.LeagueQuickMessagePanelKey.Normalize(settings.LeagueQuickMessagePanelKey),
                LeagueQuickMessagePanelPresets = FACM.League.LeagueQuickMessagePanelPresets.NormalizeJson(settings.LeagueQuickMessagePanelPresets),
                LeagueQuickMessageHotkeys = FACM.League.LeagueQuickMessageHotkeys.NormalizeJson(settings.LeagueQuickMessageHotkeys),
                LeagueQuickMessageIntervalMs = Math.Max(0, Math.Min(5000, settings.LeagueQuickMessageIntervalMs)),
                LeagueAutoReplyAwayOnly = settings.LeagueAutoReplyAwayOnly,
                LeagueAutoReplyText = settings.LeagueAutoReplyText,
                LeagueLockOfflineStatusEnabled = settings.LeagueLockOfflineStatusEnabled,
                LeagueAutoMatchmakingMinPartySize = settings.LeagueAutoMatchmakingMinPartySize,
                LeagueAutoMatchmakingStartDelayMs = settings.LeagueAutoMatchmakingStartDelayMs,
                LeagueAutoAcceptDelayMs = settings.LeagueAutoAcceptDelayMs,
                LeagueAutoMatchmakingStopPolicy = settings.LeagueAutoMatchmakingStopPolicy ?? "never",
                LeagueAutoMatchmakingStopAfterMs = settings.LeagueAutoMatchmakingStopAfterMs,
                LeagueRuntimeCompanionPinned = settings.LeagueRuntimeCompanionPinned,
                LeagueRuntimeCompanionCollapsed = settings.LeagueRuntimeCompanionCollapsed,
                LeaguePersonalStatsEnabled = settings.LeaguePersonalStatsEnabled,
                LeagueCloudRankingEnabled = settings.LeagueCloudRankingEnabled
            };
        }

        internal void ApplyTo(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            settings.AutoUpdateEnabled = AutoUpdateEnabled;
            settings.ThemeId = ThemeCatalog.Get(ThemeId).Id;
            settings.PetStyleId = AnimalPetCatalog.Get(PetStyleId).Id;
            settings.AnimalPetEnabled = AnimalPetEnabled;
            settings.LeagueAutoApplyRecommended = LeagueAutoApplyRecommended;
            if (LeagueAutoLoadoutDelayMs.HasValue)
                settings.LeagueAutoLoadoutDelayMs = FACM.League.LeagueAutoApplyCoordinator.NormalizeDelay(LeagueAutoLoadoutDelayMs.Value);
            settings.LeagueChampionSpellPresetsEnabled = LeagueChampionSpellPresetsEnabled;
            settings.LeagueChampionSpellPresets = LeagueChampionSpellPresets != null && LeagueChampionSpellPresets.Length <= 4096
                ? LeagueChampionSpellPresets : string.Empty;
            settings.LeagueChampionRunePresets = LeagueChampionRunePresets != null && LeagueChampionRunePresets.Length <= 7500
                ? LeagueChampionRunePresets : string.Empty;
            if (settings.LeagueChampionSpellPresetsEnabled) settings.LeagueAutoApplyRecommended = false;
            settings.LeagueExitGameHotkey = LeagueExitGameHotkey ?? string.Empty;
            settings.LeagueCloseLobbyHotkey = LeagueCloseLobbyHotkey ?? string.Empty;
            settings.LeagueAutoHonorTeammateEnabled = LeagueAutoHonorTeammateEnabled;
            settings.LeagueAutoHonorStrategy = FACM.League.LeagueHonorStrategy.Normalize(LeagueAutoHonorStrategy);
            if (LeagueAutoHonorVoteLimit >= 0 && LeagueAutoHonorVoteLimit <= FACM.League.LeagueHonorStrategy.MaxVoteLimit)
                settings.LeagueAutoHonorVoteLimit = LeagueAutoHonorVoteLimit.Value;
            settings.LeagueAutoReturnLobbyEnabled = LeagueAutoReturnLobbyEnabled;
            settings.LeagueAutoMatchmakingEnabled = LeagueAutoMatchmakingEnabled;
            settings.LeagueAutoMatchmakingWaitForInvitees = LeagueAutoMatchmakingWaitForInvitees ?? true;
            settings.LeagueAutoMatchmakingRoomNotices = LeagueAutoMatchmakingRoomNotices;
            settings.LeagueAutoAcceptEnabled = LeagueAutoAcceptEnabled;
            settings.LeagueAutoHandleInvitationsEnabled = LeagueAutoHandleInvitationsEnabled;
            settings.LeagueSkipInvitationsWhenAway = LeagueSkipInvitationsWhenAway;
            settings.LeagueInvitationStrategies = FACM.League.LeagueInvitationPolicies.NormalizeJson(LeagueInvitationStrategies);
            settings.LeagueAutoSkipLeaderEnabled = LeagueAutoSkipLeaderEnabled;
            settings.LeagueAutoAramTeamSideEnabled = LeagueAutoAramTeamSideEnabled;
            settings.LeagueAutoAramTeamSideVisibleToTeam = LeagueAutoAramTeamSideVisibleToTeam;
            settings.LeagueAutoLoginStatusMessageEnabled = LeagueAutoLoginStatusMessageEnabled;
            settings.LeagueAutoLoginStatusMessage = FACM.League.LeagueLoginStatusRestoreController.NormalizeSavedMessage(LeagueAutoLoginStatusMessage);
            string rankedQueue;
            string rankedTier;
            string rankedDivision;
            var validRank = FACM.League.LeaguePresenceService.TryNormalizeRankedStatusForSmokeTest(
                LeagueAutoLoginRankedQueue, LeagueAutoLoginRankedTier, LeagueAutoLoginRankedDivision,
                out rankedQueue, out rankedTier, out rankedDivision);
            settings.LeagueAutoLoginRankedStatusEnabled = LeagueAutoLoginRankedStatusEnabled && validRank;
            settings.LeagueAutoLoginRankedQueue = validRank ? rankedQueue : "RANKED_SOLO_5x5";
            settings.LeagueAutoLoginRankedTier = validRank ? rankedTier : "CHALLENGER";
            settings.LeagueAutoLoginRankedDivision = validRank ? rankedDivision : string.Empty;
            settings.LeagueAutoPickEnabled = LeagueAutoPickEnabled;
            settings.LeagueAutoBanEnabled = LeagueAutoBanEnabled;
            settings.LeagueAutoPickChampionId = Math.Max(0, Math.Min(10000, LeagueAutoPickChampionId));
            settings.LeagueAutoBanChampionId = Math.Max(0, Math.Min(10000, LeagueAutoBanChampionId));
            settings.LeagueAutoSelectProfiles = FACM.League.LeagueAutoSelectProfiles.Serialize(
                FACM.League.LeagueAutoSelectProfiles.Parse(LeagueAutoSelectProfiles));
            settings.LeagueAutoReplyEnabled = LeagueAutoReplyEnabled;
            settings.LeagueRespawnOverlayEnabled = LeagueRespawnOverlayEnabled;
            settings.LeagueDynamicMessageOptions = FACM.League.LeagueDynamicMessageOptions.Save(FACM.League.LeagueDynamicMessageOptions.Parse(LeagueDynamicMessageOptions));
            settings.LeagueQuickMessagePresets = FACM.League.LeagueQuickMessagePresets.NormalizeJson(LeagueQuickMessagePresets);
            settings.LeagueQuickMessagePanelKey = FACM.League.LeagueQuickMessagePanelKey.Normalize(LeagueQuickMessagePanelKey);
            settings.LeagueQuickMessagePanelPresets = LeagueQuickMessagePanelPresets == null ? string.Empty :
                FACM.League.LeagueQuickMessagePanelPresets.NormalizeJson(LeagueQuickMessagePanelPresets);
            settings.LeagueQuickMessageHotkeys = FACM.League.LeagueQuickMessageHotkeys.NormalizeJson(LeagueQuickMessageHotkeys);
            settings.LeagueQuickMessageIntervalMs = Math.Max(0, Math.Min(5000, LeagueQuickMessageIntervalMs ?? 500));
            settings.LeagueAutoReplyAwayOnly = LeagueAutoReplyAwayOnly;
            settings.LeagueAutoReplyText = FACM.League.LeagueAutoReplyController.NormalizeText(LeagueAutoReplyText);
            settings.LeagueLockOfflineStatusEnabled = LeagueLockOfflineStatusEnabled;
            settings.LeagueAutoMatchmakingMinPartySize = LeagueAutoMatchmakingMinPartySize;
            settings.LeagueAutoMatchmakingStartDelayMs = LeagueAutoMatchmakingStartDelayMs;
            settings.LeagueAutoAcceptDelayMs = LeagueAutoAcceptDelayMs;
            settings.LeagueAutoMatchmakingStopPolicy = LeagueAutoMatchmakingStopPolicy ?? "never";
            settings.LeagueAutoMatchmakingStopAfterMs = LeagueAutoMatchmakingStopAfterMs;
            settings.LeagueRuntimeCompanionPinned = LeagueRuntimeCompanionPinned;
            settings.LeagueRuntimeCompanionCollapsed = LeagueRuntimeCompanionCollapsed;
            settings.LeaguePersonalStatsEnabled = LeaguePersonalStatsEnabled;
            settings.LeagueCloudRankingEnabled = LeaguePersonalStatsEnabled && LeagueCloudRankingEnabled;
        }

        internal static CloudSettingsSnapshot Deserialize(object value)
        {
            var serializer = new JavaScriptSerializer();
            return serializer.ConvertToType<CloudSettingsSnapshot>(value);
        }

        internal static string CreateHash(CloudSettingsSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var serializer = new JavaScriptSerializer();
            var json = serializer.Serialize(snapshot);
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(json));
                var builder = new StringBuilder(bytes.Length * 2);
                foreach (var value in bytes) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        internal static DateTime GetLocalSettingsWriteTimeUtc()
        {
            try
            {
                return File.Exists(RuntimePaths.SettingsPath)
                    ? File.GetLastWriteTimeUtc(RuntimePaths.SettingsPath)
                    : DateTime.MinValue;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        internal static void ValidateForSmokeTest()
        {
            var settings = AppSettings.ParseLines(new[]
            {
                "AutoUpdateEnabled=False",
                "ThemeId=" + ThemeCatalog.DefaultThemeId,
                "PetStyleId=" + AnimalPetCatalog.DefaultPetId,
                "AnimalPetEnabled=True",
                "LeagueAutoMatchmakingEnabled=True",
                "LeagueAutoMatchmakingWaitForInvitees=False",
                "LeagueAutoMatchmakingRoomNotices=True",
                "LeagueAutoAcceptEnabled=True",
                "LeagueAutoMatchmakingMinPartySize=3",
                "LeagueAutoMatchmakingStartDelayMs=1200",
                "LeagueAutoAcceptDelayMs=800",
                "LeagueAutoMatchmakingStopPolicy=fixed",
                "LeagueAutoMatchmakingStopAfterMs=45000",
                "LeagueRuntimeCompanionPinned=False",
                "LeagueRuntimeCompanionCollapsed=True",
                "LeaguePersonalStatsEnabled=True",
                "LeagueCloudRankingEnabled=True"
            });
            var snapshot = Capture(settings);
            if (snapshot.AutoUpdateEnabled || !snapshot.AnimalPetEnabled ||
                !snapshot.LeagueAutoMatchmakingEnabled || snapshot.LeagueAutoMatchmakingWaitForInvitees != false || !snapshot.LeagueAutoMatchmakingRoomNotices || snapshot.LeagueAutoMatchmakingMinPartySize != 3 ||
                snapshot.LeagueAutoMatchmakingStartDelayMs != 1200 || snapshot.LeagueAutoAcceptDelayMs != 800 ||
                snapshot.LeagueAutoMatchmakingStopAfterMs != 45000 || snapshot.LeagueRuntimeCompanionPinned ||
                !snapshot.LeagueRuntimeCompanionCollapsed || !snapshot.LeagueCloudRankingEnabled)
                throw new InvalidOperationException("Cloud settings snapshot capture drifted.");

            var roundTrip = new AppSettings();
            snapshot.ApplyTo(roundTrip);
            if (roundTrip.AutoUpdateEnabled || !roundTrip.AnimalPetEnabled ||
                !roundTrip.LeagueAutoMatchmakingEnabled || roundTrip.LeagueAutoMatchmakingWaitForInvitees || !roundTrip.LeagueAutoMatchmakingRoomNotices || roundTrip.LeagueAutoMatchmakingMinPartySize != 3 ||
                roundTrip.LeagueAutoMatchmakingStartDelayMs != 1200 || roundTrip.LeagueAutoAcceptDelayMs != 800 ||
                roundTrip.LeagueAutoMatchmakingStopAfterMs != 45000 || roundTrip.LeagueRuntimeCompanionPinned ||
                !roundTrip.LeagueRuntimeCompanionCollapsed || !roundTrip.LeagueCloudRankingEnabled)
                throw new InvalidOperationException("Cloud settings snapshot apply drifted.");

            if (string.IsNullOrWhiteSpace(CreateHash(snapshot)))
                throw new InvalidOperationException("Cloud settings snapshot hash is empty.");
            snapshot.LeagueAutoMatchmakingWaitForInvitees = null;
            roundTrip.LeagueReadyReminderEnabled = true;
            roundTrip.LeagueChampSelectVoiceMask = 5;
            snapshot.ApplyTo(roundTrip);
            if (!roundTrip.LeagueReadyReminderEnabled || roundTrip.LeagueChampSelectVoiceMask != 5)
                throw new InvalidOperationException("Cloud restore changed the device-local ready reminder choice.");
            if (!roundTrip.LeagueAutoMatchmakingWaitForInvitees)
                throw new InvalidOperationException("Legacy cloud snapshot must preserve default invitation waiting.");
        }
    }
}
