using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FACM.Services
{
    internal sealed class GgmanPortableSettingsProfile
    {
        public int SchemaVersion { get; set; } = 1;
        public CloudSettingsSnapshot Settings { get; set; }
    }

    internal static class GgmanPortableSettingsStore
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32768 };

        internal static GgmanPortableSettingsProfile Capture(AppSettings settings)
        {
            var selected = CloudSettingsSnapshot.Capture(settings);
            selected.LeaguePersonalStatsEnabled = true;
            selected.LeagueCloudRankingEnabled = false;
            return new GgmanPortableSettingsProfile { Settings = selected };
        }

        internal static string Serialize(GgmanPortableSettingsProfile data)
        {
            Validate(data);
            var json = Json.Serialize(data);
            if (Encoding.UTF8.GetByteCount(json) > 32768)
                throw new InvalidDataException("软件偏好数据超过云端限制。");
            return json;
        }

        internal static GgmanPortableSettingsProfile Deserialize(object raw)
        {
            var data = Json.ConvertToType<GgmanPortableSettingsProfile>(raw);
            Validate(data);
            return data;
        }

        internal static void Validate(GgmanPortableSettingsProfile value)
        {
            if (value == null || value.SchemaVersion != 1 || value.Settings == null)
                throw new InvalidDataException("云端 GGman 设置格式不受支持。");
            var s = value.Settings;
            if (s.LeagueExitGameHotkey == null || s.LeagueExitGameHotkey.Length > 100 ||
                (s.LeagueChampionSpellPresets != null && s.LeagueChampionSpellPresets.Length > 4096) ||
                (s.LeagueChampionRunePresets != null && s.LeagueChampionRunePresets.Length > 7500) ||
                (s.LeagueAutoLoginStatusMessage != null &&
                 (s.LeagueAutoLoginStatusMessage.Length > FACM.League.LeaguePresenceService.MaximumStatusMessageLength ||
                  s.LeagueAutoLoginStatusMessage != FACM.League.LeagueLoginStatusRestoreController.NormalizeSavedMessage(s.LeagueAutoLoginStatusMessage))) ||
                !ValidLoginRank(s) ||
                s.LeagueCloseLobbyHotkey == null || s.LeagueCloseLobbyHotkey.Length > 100 ||
                s.LeagueAutoMatchmakingStopPolicy == null ||
                s.LeagueAutoMatchmakingStopPolicy.Length > 20 ||
                !string.Equals(s.LeagueInvitationStrategies ?? "{}",
                    FACM.League.LeagueInvitationPolicies.NormalizeJson(s.LeagueInvitationStrategies), StringComparison.Ordinal) ||
                s.LeagueAutoMatchmakingMinPartySize < 1 ||
                s.LeagueAutoMatchmakingMinPartySize > 5 ||
                s.LeagueAutoMatchmakingStartDelayMs < 0 ||
                s.LeagueAutoMatchmakingStartDelayMs > 60000 ||
                s.LeagueAutoAcceptDelayMs < 0 || s.LeagueAutoAcceptDelayMs > 15000 ||
                (s.LeagueAutoLoadoutDelayMs.HasValue && s.LeagueAutoLoadoutDelayMs.Value !=
                    FACM.League.LeagueAutoApplyCoordinator.NormalizeDelay(s.LeagueAutoLoadoutDelayMs.Value)) ||
                s.LeagueAutoHonorVoteLimit < 0 || s.LeagueAutoHonorVoteLimit > FACM.League.LeagueHonorStrategy.MaxVoteLimit ||
                s.LeagueAutoMatchmakingStopAfterMs < 1000 ||
                s.LeagueAutoMatchmakingStopAfterMs > 600000 ||
                (s.LeagueAutoMatchmakingStopPolicy != "never" &&
                 s.LeagueAutoMatchmakingStopPolicy != "fixed" &&
                 s.LeagueAutoMatchmakingStopPolicy != "estimated"))
                throw new InvalidDataException("软件偏好包含不合法的自动化参数。");
        }

        private static bool ValidLoginRank(CloudSettingsSnapshot settings)
        {
            if (settings == null) return false;
            string queue;
            string tier;
            string division;
            return FACM.League.LeaguePresenceService.TryNormalizeRankedStatusForSmokeTest(
                settings.LeagueAutoLoginRankedQueue, settings.LeagueAutoLoginRankedTier,
                settings.LeagueAutoLoginRankedDivision, out queue, out tier, out division) ||
                (!settings.LeagueAutoLoginRankedStatusEnabled &&
                 string.IsNullOrEmpty(settings.LeagueAutoLoginRankedQueue) &&
                 string.IsNullOrEmpty(settings.LeagueAutoLoginRankedTier));
        }

        internal static string Restore(GgmanPortableSettingsProfile data, AppSettings settings)
        {
            Validate(data);
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            RuntimePaths.Initialize();
            var backupDir = Path.Combine(RuntimePaths.DataDirectory, "settings-backups");
            Directory.CreateDirectory(backupDir);
            var path = RuntimePaths.SettingsPath;
            if (!File.Exists(path)) throw new FileNotFoundException("没有找到本机软件配置。", path);
            var backup = Path.Combine(backupDir, "before-cloud-" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" +
                Guid.NewGuid().ToString("N").Substring(0, 8) + ".ini");
            File.Copy(path, backup, false);
            var s = data.Settings;
            settings.AutoUpdateEnabled = s.AutoUpdateEnabled;
            settings.ThemeId = FACM.Theming.ThemeCatalog.Get(s.ThemeId).Id;
            settings.PetStyleId = FACM.Pets.AnimalPetCatalog.Get(s.PetStyleId).Id;
            settings.AnimalPetEnabled = s.AnimalPetEnabled;
            settings.LeagueAutoApplyRecommended = s.LeagueAutoApplyRecommended;
            if (s.LeagueAutoLoadoutDelayMs.HasValue)
                settings.LeagueAutoLoadoutDelayMs = s.LeagueAutoLoadoutDelayMs.Value;
            settings.LeagueChampionSpellPresetsEnabled = s.LeagueChampionSpellPresetsEnabled;
            settings.LeagueChampionSpellPresets = s.LeagueChampionSpellPresets ?? string.Empty;
            settings.LeagueChampionRunePresets = s.LeagueChampionRunePresets ?? string.Empty;
            if (settings.LeagueChampionSpellPresetsEnabled) settings.LeagueAutoApplyRecommended = false;
            settings.LeagueExitGameHotkey = s.LeagueExitGameHotkey;
            settings.LeagueCloseLobbyHotkey = s.LeagueCloseLobbyHotkey;
            settings.LeagueAutoHonorTeammateEnabled = s.LeagueAutoHonorTeammateEnabled;
            settings.LeagueAutoHonorStrategy = FACM.League.LeagueHonorStrategy.Normalize(s.LeagueAutoHonorStrategy);
            if (s.LeagueAutoHonorVoteLimit.HasValue)
                settings.LeagueAutoHonorVoteLimit = s.LeagueAutoHonorVoteLimit.Value;
            settings.LeagueAutoReturnLobbyEnabled = s.LeagueAutoReturnLobbyEnabled;
            settings.LeagueAutoMatchmakingEnabled = s.LeagueAutoMatchmakingEnabled;
            settings.LeagueAutoMatchmakingWaitForInvitees = s.LeagueAutoMatchmakingWaitForInvitees ?? true;
            settings.LeagueAutoMatchmakingRoomNotices = s.LeagueAutoMatchmakingRoomNotices;
            settings.LeagueAutoAcceptEnabled = s.LeagueAutoAcceptEnabled;
            settings.LeagueAutoHandleInvitationsEnabled = s.LeagueAutoHandleInvitationsEnabled;
            settings.LeagueSkipInvitationsWhenAway = s.LeagueSkipInvitationsWhenAway;
            settings.LeagueInvitationStrategies = FACM.League.LeagueInvitationPolicies.NormalizeJson(s.LeagueInvitationStrategies);
            settings.LeagueAutoSkipLeaderEnabled = s.LeagueAutoSkipLeaderEnabled;
            settings.LeagueAutoAramTeamSideEnabled = s.LeagueAutoAramTeamSideEnabled;
            settings.LeagueAutoAramTeamSideVisibleToTeam = s.LeagueAutoAramTeamSideVisibleToTeam;
            settings.LeagueAutoLoginStatusMessageEnabled = s.LeagueAutoLoginStatusMessageEnabled;
            settings.LeagueAutoLoginStatusMessage = FACM.League.LeagueLoginStatusRestoreController.NormalizeSavedMessage(s.LeagueAutoLoginStatusMessage);
            string rankedQueue;
            string rankedTier;
            string rankedDivision;
            var validRank = FACM.League.LeaguePresenceService.TryNormalizeRankedStatusForSmokeTest(
                s.LeagueAutoLoginRankedQueue, s.LeagueAutoLoginRankedTier, s.LeagueAutoLoginRankedDivision,
                out rankedQueue, out rankedTier, out rankedDivision);
            settings.LeagueAutoLoginRankedStatusEnabled = s.LeagueAutoLoginRankedStatusEnabled && validRank;
            settings.LeagueAutoLoginRankedQueue = validRank ? rankedQueue : "RANKED_SOLO_5x5";
            settings.LeagueAutoLoginRankedTier = validRank ? rankedTier : "CHALLENGER";
            settings.LeagueAutoLoginRankedDivision = validRank ? rankedDivision : string.Empty;
            settings.LeagueAutoPickEnabled = s.LeagueAutoPickEnabled;
            settings.LeagueAutoBanEnabled = s.LeagueAutoBanEnabled;
            settings.LeagueAutoPickChampionId = Math.Max(0, Math.Min(10000, s.LeagueAutoPickChampionId));
            settings.LeagueAutoBanChampionId = Math.Max(0, Math.Min(10000, s.LeagueAutoBanChampionId));
            settings.LeagueAutoSelectProfiles = FACM.League.LeagueAutoSelectProfiles.Serialize(
                FACM.League.LeagueAutoSelectProfiles.Parse(s.LeagueAutoSelectProfiles));
            settings.LeagueAutoReplyEnabled = s.LeagueAutoReplyEnabled;
            settings.LeagueRespawnOverlayEnabled = s.LeagueRespawnOverlayEnabled;
            settings.LeagueDynamicMessageOptions = FACM.League.LeagueDynamicMessageOptions.Save(FACM.League.LeagueDynamicMessageOptions.Parse(s.LeagueDynamicMessageOptions));
            settings.LeagueQuickMessagePresets = FACM.League.LeagueQuickMessagePresets.NormalizeJson(s.LeagueQuickMessagePresets);
            settings.LeagueQuickMessagePanelKey = FACM.League.LeagueQuickMessagePanelKey.Normalize(s.LeagueQuickMessagePanelKey);
            settings.LeagueQuickMessagePanelPresets = s.LeagueQuickMessagePanelPresets == null ? string.Empty :
                FACM.League.LeagueQuickMessagePanelPresets.NormalizeJson(s.LeagueQuickMessagePanelPresets);
            settings.LeagueQuickMessageHotkeys = FACM.League.LeagueQuickMessageHotkeys.NormalizeJson(s.LeagueQuickMessageHotkeys);
            settings.LeagueQuickMessageIntervalMs = Math.Max(0, Math.Min(5000, s.LeagueQuickMessageIntervalMs ?? 500));
            settings.LeagueAutoReplyAwayOnly = s.LeagueAutoReplyAwayOnly;
            settings.LeagueAutoReplyText = FACM.League.LeagueAutoReplyController.NormalizeText(s.LeagueAutoReplyText);
            settings.LeagueLockOfflineStatusEnabled = s.LeagueLockOfflineStatusEnabled;
            settings.LeagueAutoMatchmakingMinPartySize = s.LeagueAutoMatchmakingMinPartySize;
            settings.LeagueAutoMatchmakingStartDelayMs = s.LeagueAutoMatchmakingStartDelayMs;
            settings.LeagueAutoAcceptDelayMs = s.LeagueAutoAcceptDelayMs;
            settings.LeagueAutoMatchmakingStopPolicy = s.LeagueAutoMatchmakingStopPolicy;
            settings.LeagueAutoMatchmakingStopAfterMs = s.LeagueAutoMatchmakingStopAfterMs;
            settings.LeagueRuntimeCompanionPinned = s.LeagueRuntimeCompanionPinned;
            settings.LeagueRuntimeCompanionCollapsed = s.LeagueRuntimeCompanionCollapsed;
            // Never rewrite local game paths, screen geometry, identity or privacy consent.
            settings.Save();
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                throw new IOException("GGman 软件设置未能成功写入，请从本地备份恢复。");
            var expected = CloudSettingsSnapshot.CreateHash(CloudSettingsSnapshot.Capture(settings));
            var actual = CloudSettingsSnapshot.CreateHash(
                CloudSettingsSnapshot.Capture(AppSettings.Load()));
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                throw new IOException("软件设置落盘验证失败；恢复前的配置已备份。");
            return backup;
        }

        internal static void ValidateForSmokeTest()
        {
            var app = new AppSettings
            {
                GamePath = @"E:\WeGameApps\英雄联盟",
                BallX = 400,
                LeagueRuntimeCompanionX = 900,
                LeagueAutoLoadoutDelayMs = 5500,
                LeaguePersonalStatsEnabled = true,
                LeagueCloudRankingEnabled = true,
                ThemeId = FACM.Theming.ThemeCatalog.DefaultThemeId,
                PetStyleId = FACM.Pets.AnimalPetCatalog.DefaultPetId
            };
            var local = Capture(app);
            var json = Serialize(local);
            if (json.Contains("WeGameApps") || json.Contains("BallX") ||
                json.Contains("CompanionX") || local.Settings.LeagueCloudRankingEnabled)
                throw new InvalidOperationException("Portable settings leaked machine or ranking preferences.");
            var remote = Deserialize(Json.DeserializeObject(json));
            if (remote.SchemaVersion != 1 || remote.Settings.ThemeId != local.Settings.ThemeId ||
                remote.Settings.LeagueAutoLoadoutDelayMs != 5500)
                throw new InvalidOperationException("Portable settings serialization drifted.");
            remote.Settings.LeagueAutoLoadoutDelayMs = null;
            Validate(remote); // Old registered payloads need no schema migration.
            remote.Settings.LeagueAutoLoadoutDelayMs = 15001;
            try
            {
                Validate(remote);
                throw new InvalidOperationException("Portable settings accepted an out-of-range loadout delay.");
            }
            catch (InvalidDataException) { }
        }
    }
}
