using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal static class LeagueGameRepairSmokeTest
    {
        public static void Validate()
        {
            LeagueGameRepairLayout.ValidateForSmokeTest();
            ValidateQueueWindowPolicy();
            LeagueQueueTaskbarPolicy.ValidateForSmokeTest();
            ValidateLobbyPlacement();
            ValidateWindowAttributeChanges();
            ValidateWindowGeometryOwnership();
            ValidateUxRecovery();
            ValidateUxCrashWatch();
            ValidateIncidentProjection();
            Require(LeagueClientUxRepairWriteApiClient.TryUxAction("ux-low-on", out var field, out var desired) &&
                field == "potatoModeEnabled" && desired &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch(field, desired) == "{\"schemaVersion\":3,\"data\":{\"potatoModeEnabled\":true}}" &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch("unrelated", true) == null &&
                !LeagueClientUxRepairWriteApiClient.TryUxAction("ux-arbitrary", out _, out _),
                "UX setting writes must be fixed and single-field.");
            var ux = LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":3,\"data\":{\"potatoModeEnabled\":false,\"motionEffectsDisabled\":\"true\"}}");
            Require(LeagueClientUxRepairWriteApiClient.ReadFlag(ux, "potatoModeEnabled") == false &&
                LeagueClientUxRepairWriteApiClient.ReadFlag(ux, "motionEffectsDisabled") == null &&
                LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":2,\"data\":{}}") == null,
                "Never coerce unknown UX values or write another schema.");
            Require(LeagueClientUxRepairWriteApiClient.IsReadAction("ux-communication-status") &&
                !LeagueClientUxRepairWriteApiClient.IsReadAction("ux-chat-premade") &&
                !LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-chat-arbitrary"),
                "Communication status and mutation dispatch must remain distinct.");
            var communicationSchema = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(
                "{\"HUD\":{\"ChatChannelVisibility\":{\"default\":1},\"EmotePopupUIDisplayMode\":{\"default\":0},\"HideEnemySummonerEmotes\":{\"default\":false}}}") as System.Collections.Generic.Dictionary<string, object>;
            var communicationData = LeagueClientUxRepairWriteApiClient.ParseUxData(
                "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"ChatChannelVisibility\":\"2\",\"EmotePopupUIDisplayMode\":1,\"HideEnemySummonerEmotes\":true}}}", 1);
            Require(LeagueClientUxRepairWriteApiClient.ReadCommunicationValue(communicationData, communicationSchema, "ChatChannelVisibility") == "2" &&
                LeagueClientUxRepairWriteApiClient.ReadCommunicationValue(communicationData, communicationSchema, "EmotePopupUIDisplayMode") == "1" &&
                LeagueClientUxRepairWriteApiClient.ReadCommunicationValue(communicationData, communicationSchema, "HideEnemySummonerEmotes") == "true" &&
                LeagueClientUxRepairWriteApiClient.ReadCommunicationValue(null, communicationSchema, "ChatChannelVisibility") == null &&
                LeagueClientUxRepairWriteApiClient.ReadCommunicationValue(communicationData, null, "ChatChannelVisibility") == null &&
                LeagueClientUxRepairWriteApiClient.NormalizeCommunicationValue("ChatChannelVisibility", 3) == null &&
                LeagueClientUxRepairWriteApiClient.NormalizeCommunicationValue("HideEnemySummonerEmotes", "other") == null &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch("Other", "0") == null &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch("ChatChannelVisibility", "3") == null &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch("HideEnemySummonerEmotes", "1") == null,
                "Communication settings must reject unavailable fields and invalid values.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-chat-premade", out var cf0, out var cv0) && cf0 == "ChatChannelVisibility" && cv0 == "0" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf0, cv0) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"ChatChannelVisibility\":\"0\"}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-chat-premade"),
                "Communication action ux-chat-premade must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-chat-team", out var cf1, out var cv1) && cf1 == "ChatChannelVisibility" && cv1 == "1" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf1, cv1) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"ChatChannelVisibility\":\"1\"}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-chat-team"),
                "Communication action ux-chat-team must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-chat-all", out var cf2, out var cv2) && cf2 == "ChatChannelVisibility" && cv2 == "2" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf2, cv2) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"ChatChannelVisibility\":\"2\"}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-chat-all"),
                "Communication action ux-chat-all must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-emotes-on", out var cf3, out var cv3) && cf3 == "EmotePopupUIDisplayMode" && cv3 == "0" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf3, cv3) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"EmotePopupUIDisplayMode\":\"0\"}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-emotes-on"),
                "Communication action ux-emotes-on must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-emotes-silent", out var cf4, out var cv4) && cf4 == "EmotePopupUIDisplayMode" && cv4 == "1" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf4, cv4) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"EmotePopupUIDisplayMode\":\"1\"}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-emotes-silent"),
                "Communication action ux-emotes-silent must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-emotes-off", out var cf5, out var cv5) && cf5 == "EmotePopupUIDisplayMode" && cv5 == "2" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf5, cv5) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"EmotePopupUIDisplayMode\":\"2\"}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-emotes-off"),
                "Communication action ux-emotes-off must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-enemy-emotes-hide", out var cf6, out var cv6) && cf6 == "HideEnemySummonerEmotes" && cv6 == "true" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf6, cv6) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"HideEnemySummonerEmotes\":true}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-enemy-emotes-hide"),
                "Communication action ux-enemy-emotes-hide must use its source-backed single-field patch.");
            Require(LeagueClientUxRepairWriteApiClient.TryCommunicationAction("ux-enemy-emotes-show", out var cf7, out var cv7) && cf7 == "HideEnemySummonerEmotes" && cv7 == "false" &&
                LeagueClientUxRepairWriteApiClient.BuildCommunicationPatch(cf7, cv7) == "{\"schemaVersion\":1,\"data\":{\"HUD\":{\"HideEnemySummonerEmotes\":false}}}" && LeagueClientUxRepairWriteApiClient.IsUxSettingsAction("ux-enemy-emotes-show"),
                "Communication action ux-enemy-emotes-show must use its source-backed single-field patch.");
            var restrictions = new System.Collections.Generic.Dictionary<string, object> { { "PotatoModeForced", true } };
            Require(!LeagueClientUxRepairWriteApiClient.CanModifyUxSetting("potatoModeEnabled", restrictions) &&
                !LeagueClientUxRepairWriteApiClient.CanModifyUxSetting("motionEffectsDisabled", restrictions) &&
                LeagueClientUxRepairWriteApiClient.CanModifyUxSetting("closeLeagueClientDuringGame", restrictions) &&
                !LeagueClientUxRepairWriteApiClient.CanModifyUxSetting("potatoModeEnabled", null),
                "Do not bypass forced low-spec configuration or an unknown restriction.");
            var performance = new System.Collections.Generic.Dictionary<string, object>
                { { "potatoModeEnabled", false }, { "motionEffectsDisabled", true } };
            var forcedStatus = LeagueClientUxRepairWriteApiClient.DescribePerformanceSettings(performance, restrictions, true);
            var unknownStatus = LeagueClientUxRepairWriteApiClient.DescribePerformanceSettings(performance, null, false);
            Require(forcedStatus.Contains("低配：平台强制开启（本地设置：关闭）") &&
                forcedStatus.Contains("减少动画设置：开启（平台配置限制修改）") &&
                unknownStatus.Contains("低配：本地设置：关闭（实际状态未知）") &&
                unknownStatus.Contains("减少动画设置：开启（修改权限未知）") &&
                unknownStatus.Contains("技能预览：不支持"),
                "Separate platform-forced performance state, stored preferences and unavailable override evidence.");
            restrictions["PotatoModeForced"] = false;
            Require(LeagueClientUxRepairWriteApiClient.CanModifyUxSetting("motionEffectsDisabled", restrictions),
                "Explicit nonforced platform config permits motion settings.");
            Require(LeagueClientUxRepairWriteApiClient.DescribePerformanceSettings(performance, restrictions, true)
                    .Contains("低配：关闭；减少动画设置：开启；"),
                "An explicit nonforced config preserves separate local performance preferences.");
            Require(LeagueClientUxRepairWriteApiClient.TryUxAction("ux-preview-off", out var previewField, out var previewDisabled) &&
                previewField == "abilityPreviewsDisabled" && previewDisabled &&
                LeagueClientUxRepairWriteApiClient.TryUxAction("ux-preview-on", out _, out var enabledDisabled) && !enabledDisabled &&
                !LeagueClientUxRepairWriteApiClient.CanModifyUxSetting(previewField, null, false) &&
                !LeagueClientUxRepairWriteApiClient.CanModifyUxSetting(previewField, null) &&
                LeagueClientUxRepairWriteApiClient.CanModifyUxSetting(previewField, null, true),
                "Preview requires an explicit enabled config and inverted stored setting.");
            Require(LeagueClientUxRepairWriteApiClient.ParseBoolean("\"true\"") == null &&
                LeagueClientUxRepairWriteApiClient.ParseBoolean("false") == false,
                "Do not coerce client-config data.");
            var audio = LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":5,\"data\":{\"masterSoundEnabled\":true,\"musicEnabled\":true}}", 5);
            var muted = LeagueClientUxRepairWriteApiClient.ParseUxData(
                "{\"schemaVersion\":5,\"data\":{\"masterSoundEnabled\":false,\"loginMusicEnabled\":true}}", 5);
            var unknownGate = LeagueClientUxRepairWriteApiClient.ParseUxData(
                "{\"schemaVersion\":5,\"data\":{\"masterSoundEnabled\":true,\"loginMusicEnabled\":true}}", 5);
            var active = LeagueClientUxRepairWriteApiClient.ParseUxData(
                "{\"schemaVersion\":5,\"data\":{\"masterSoundEnabled\":true,\"musicEnabled\":true,\"loginMusicEnabled\":true}}", 5);
            Require(LeagueClientUxRepairWriteApiClient.DescribeAudioSettings(muted).Contains("登录：已保存开启（当前不生效）") &&
                LeagueClientUxRepairWriteApiClient.DescribeAudioSettings(unknownGate).Contains("登录：已保存开启（生效未知）") &&
                LeagueClientUxRepairWriteApiClient.DescribeAudioSettings(active).Contains("登录：开启"),
                "Stored channel preference, a disabled sound master, and unavailable master evidence must be distinct.");
            Require(LeagueClientUxRepairWriteApiClient.CanModifyAudio(audio) &&
                !LeagueClientUxRepairWriteApiClient.CanModifyAudio(null) &&
                !LeagueClientUxRepairWriteApiClient.CanModifyAudio(LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":5,\"data\":{\"masterSoundEnabled\":false,\"musicEnabled\":true}}", 5)) &&
                LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":3,\"data\":{}}", 5) == null &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch("clientAmbienceMusicEnabled", false) == "{\"schemaVersion\":5,\"data\":{\"clientAmbienceMusicEnabled\":false}}",
                "Audio settings require the audio schema and enabled parent channels.");
            foreach (var pair in new[] { new[] { "lobby", "clientAmbienceMusicEnabled" },
                new[] { "login", "loginMusicEnabled" }, new[] { "selection", "championSelectionMusicEnabled" } })
            {
                Require(LeagueClientUxRepairWriteApiClient.TryUxAction("ux-" + pair[0] + "-music-on", out var key, out var on) &&
                    key == pair[1] && on && LeagueClientUxRepairWriteApiClient.IsAudioField(key) &&
                    LeagueClientUxRepairWriteApiClient.TryUxAction("ux-" + pair[0] + "-music-off", out var offKey, out var off) &&
                    offKey == key && !off &&
                    LeagueClientUxRepairWriteApiClient.BuildUxPatch(key, on) == "{\"schemaVersion\":5,\"data\":{\"" + key + "\":true}}",
                    "Every music command uses the exact local audio field and boolean direction.");
            }
            Require(!LeagueClientUxRepairWriteApiClient.IsAudioField("abilityPreviewsDisabled") &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch("abilityPreviewsDisabled", false) == "{\"schemaVersion\":3,\"data\":{\"abilityPreviewsDisabled\":false}}" &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch("musicVolume", true) == null &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch("masterSoundEnabled", true) == null &&
                !LeagueClientUxRepairWriteApiClient.TryUxAction("ux-lobby-music-toggle", out _, out _),
                "Never send preview to audio or allow arbitrary audio settings writes.");
            var socialRule = new System.Collections.Generic.Dictionary<string, object> { { "FriendRequestToastsDisabled", true } };
            Require(LeagueClientUxRepairWriteApiClient.TryUxAction("ux-friend-toast-off", out var toastField, out var toastDisabled) &&
                toastDisabled && toastField == "friendRequestToastsDisabled" &&
                LeagueClientUxRepairWriteApiClient.SettingsPathFor("ux-friend-toast-off", toastField) ==
                    LeagueClientUxRepairWriteApiClient.ChatPreferencesPath &&
                LeagueClientUxRepairWriteApiClient.BuildUxPatch(toastField, true) ==
                    "{\"schemaVersion\":1,\"data\":{\"friendRequestToastsDisabled\":true}}" &&
                LeagueClientUxRepairWriteApiClient.IsReadAction("ux-friend-toast-status") &&
                !LeagueClientUxRepairWriteApiClient.CanModifyFriendRequestToast(socialRule) &&
                !LeagueClientUxRepairWriteApiClient.CanModifyFriendRequestToast(null),
                "Friend-request toast control follows the account chat schema and respects platform restrictions.");
            socialRule["FriendRequestToastsDisabled"] = "false";
            Require(!LeagueClientUxRepairWriteApiClient.CanModifyFriendRequestToast(socialRule),
                "A malformed platform rule cannot authorize a change.");
            socialRule["FriendRequestToastsDisabled"] = false;
            Require(LeagueClientUxRepairWriteApiClient.CanModifyFriendRequestToast(socialRule),
                "A known nonrestricting rule permits an explicit preference change.");
            Require(LeagueClientUxRepairWriteApiClient.IsReadAction("ux-notifications-status") &&
                !LeagueClientUxRepairWriteApiClient.IsReadAction("ux-invites-block") &&
                !LeagueClientUxRepairWriteApiClient.IsReadAction("ux-unknown"),
                "Only explicit status actions bypass the idle-phase mutation guard.");
            foreach (var pair in new[] { new[] { "ux-esports-off", "ux-esports-on", "disableEsportsNotifications" },
                new[] { "ux-collections-off", "ux-collections-on", "disableCollectionsNotifications" },
                new[] { "ux-invites-block", "ux-invites-allow", "blockNonFriendGameInvites" } })
            {
                Require(LeagueClientUxRepairWriteApiClient.TryUxAction(pair[0], out var flag, out var disable) &&
                    flag == pair[2] && disable && LeagueClientUxRepairWriteApiClient.IsNotificationField(flag) &&
                    LeagueClientUxRepairWriteApiClient.TryUxAction(pair[1], out var allowFlag, out var allow) &&
                    allowFlag == flag && !allow &&
                    LeagueClientUxRepairWriteApiClient.BuildUxPatch(flag, disable) == "{\"schemaVersion\":1,\"data\":{\"" + flag + "\":true}}",
                    "Notification preferences use the account schema, correct field and direction.");
            }
            Require(LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":1,\"data\":{\"blockNonFriendGameInvites\":false}}", 1) != null &&
                LeagueClientUxRepairWriteApiClient.ParseUxData("{\"schemaVersion\":3,\"data\":{}}", 1) == null &&
                !LeagueClientUxRepairWriteApiClient.SameAccount(null, null) &&
                !LeagueClientUxRepairWriteApiClient.SameAccount("fixture-a", "fixture-b") &&
                LeagueClientUxRepairWriteApiClient.SameAccount("fixture-a", "fixture-a") &&
                LeagueClientUxRepairWriteApiClient.ParseAccountPuuid("{\"puuid\":123}") == null,
                "Account preferences reject missing, changed and malformed identity or wrong schema.");
            Require(LeagueClientUxRepairWriteApiClient.ParseAccountPuuid("{\"puuid\":\"fixture-account_1\"}") == "fixture-account_1" &&
                LeagueClientUxRepairWriteApiClient.ParseAccountPuuid("{\"puuid\":\"fixture account\"}") == null &&
                !LeagueClientUxRepairWriteApiClient.SameAccount("fixture-a", "Fixture-a") &&
                !LeagueClientUxRepairWriteApiClient.SameAccount("bad value", "bad value"),
                "Account scope uses a valid opaque case-sensitive identity.");
            Require(LeagueClientUxRepairWriteApiClient.SettingsPathFor("ux-notifications-status", null) ==
                LeagueClientUxRepairWriteApiClient.NotificationsPath &&
                LeagueClientUxRepairWriteApiClient.SettingsPathFor("ux-invites-block", "blockNonFriendGameInvites") ==
                LeagueClientUxRepairWriteApiClient.NotificationsPath &&
                LeagueClientUxRepairWriteApiClient.SettingsPathFor("ux-audio-status", null) ==
                LeagueClientUxRepairWriteApiClient.AudioSettingsPath &&
                LeagueClientUxRepairWriteApiClient.SettingsPathFor("ux-status", null) ==
                LeagueClientUxRepairWriteApiClient.UxSettingsPath &&
                LeagueClientUxRepairWriteApiClient.SettingsPathFor("ux-unknown", "arbitrary") == null,
                "Account, local audio and local UX routes cannot be confused.");
            foreach (var action in new[] { "ux-notifications-status", "ux-esports-off", "ux-esports-on", "ux-collections-off", "ux-collections-on", "ux-invites-block", "ux-invites-allow", "ux-status", "ux-low-on", "ux-low-off", "ux-motion-on", "ux-motion-off", "ux-unload-on", "ux-unload-off", "ux-preview-on", "ux-preview-off", "ux-audio-status", "ux-lobby-music-on", "ux-lobby-music-off", "ux-login-music-on", "ux-login-music-off", "ux-selection-music-on", "ux-selection-music-off" })
                Require(LeagueGameRepairService.IsWindowAction(action), "UX settings must reach the existing repair dispatch.");
            Require(LeagueGameRepairService.ContentSizeMatches(new Size(1280, 720), new Size(1276, 716)) &&
                !LeagueGameRepairService.ContentSizeMatches(new Size(1280, 720), new Size(1152, 648)) &&
                !LeagueGameRepairService.ContentSizeMatches(Size.Empty, Size.Empty),
                "Outer geometry does not establish usable CEF content layout.");
            Require(LeagueGameRepairService.ContentLayoutMatches(new Rectangle(-1900, 30, 1280, 720),
                    new Rectangle(-1898, 32, 1278, 718)) &&
                !LeagueGameRepairService.ContentLayoutMatches(new Rectangle(-1900, 30, 1280, 720),
                    new Rectangle(-1800, 30, 1280, 720)),
                "CEF size alone cannot confirm its position within the root client area.");
            Require(LeagueGameRepairService.IsWindowAction("window-pin") && LeagueGameRepairService.IsWindowAction("window-reset") &&
                LeagueGameRepairService.IsWindowAction("window-next-monitor") && !LeagueGameRepairService.IsWindowAction("window-arbitrary"),
                "Only explicit lobby window actions may reach the native owner.");
            Require(LeagueGameRepairService.CenterWindow(new Rectangle(200, 300, 1280, 720), new Rectangle(-1920, 0, 1920, 1040)) ==
                new Rectangle(-1600, 160, 1280, 720), "Positioning preserves dimensions on a negative-coordinate monitor.");
            Require(LeagueGameRepairService.CenterWindow(new Rectangle(0, 0, 1280, 720), new Rectangle(0, 0, 800, 600)) == null,
                "Do not silently resize or move an oversized window offscreen.");
            Require(LeagueGameRepairService.CenterWindow(Rectangle.Empty, new Rectangle(0, 0, 1920, 1080)) == null,
                "Reject unknown window dimensions.");
            var switchBounds = new Rectangle(100, 140, 1280, 720);
            var smallDisplay = new Rectangle(-960, 40, 960, 600);
            Require(LeagueGameRepairService.CenterOnNextDisplay(switchBounds, smallDisplay) == new Rectangle(-960, 70, 960, 540) &&
                LeagueGameRepairService.CenterOnNextDisplay(switchBounds, new Rectangle(0, 0, 1920, 1040)) == new Rectangle(320, 160, 1280, 720) &&
                !LeagueGameRepairService.CenterOnNextDisplay(switchBounds, new Rectangle(0, 0, 639, 480)).HasValue &&
                !LeagueGameRepairService.CenterOnNextDisplay(new Rectangle(0, 0, 1200, 900), smallDisplay).HasValue,
                "Monitor switching may downsize supported geometry only if necessary and fully within the target work area.");
            var targetArea = new Rectangle(-1920, 0, 1920, 1040);
            var target = new Rectangle(-1600, 160, 1280, 720);
            Require(LeagueGameRepairService.ConfirmWindowPosition(target, target, targetArea) &&
                !LeagueGameRepairService.ConfirmWindowPosition(new Rectangle(-1700, 160, 1280, 720), target, targetArea) &&
                !LeagueGameRepairService.ConfirmWindowPosition(new Rectangle(-1600, 160, 1200, 675), target, targetArea),
                "Do not report a rejected center or DPI-resized window as the exact requested position.");
            Require(LeagueGameRepairService.ConfirmWindowOnDisplay(target, target, targetArea, "Display-A", "Display-A") &&
                !LeagueGameRepairService.ConfirmWindowOnDisplay(target, target, targetArea, "Display-B", "Display-A") &&
                !LeagueGameRepairService.ConfirmWindowOnDisplay(target, target, targetArea, null, null) &&
                !LeagueGameRepairService.ConfirmWindowOnDisplay(new Rectangle(-1600, 160, 1200, 675), target, targetArea,
                    "Display-A", "Display-A"),
                "Identical coordinates cannot establish the correct monitor; both device and size must be observed.");

            var hdWork = new Rectangle(0, 0, 1920, 1040);
            Require(LeagueWindowRepairPlanner.IsSane(new Rectangle(120, 80, 1280, 720), hdWork),
                "Native League repair rejected a normal 16:9 client window.");
            Require(!LeagueWindowRepairPlanner.IsSane(new Rectangle(120, 80, 500, 900), hdWork),
                "Native League repair accepted an obviously corrupted client window.");

            var preserveWidth = LeagueWindowRepairPlanner.Plan(
                new Rectangle(80, 60, 1500, 500), hdWork, null, 1.0);
            Require(preserveWidth.TargetBounds.Width == 1500 && Math.Abs(preserveWidth.TargetBounds.Height - 844) <= 1,
                "Native League repair did not preserve a trustworthy current width.");
            Require(string.Equals(preserveWidth.Reason, "preserve-current-width", StringComparison.Ordinal),
                "Native League repair lost width-preserving recovery diagnostics.");

            var largeWork = new Rectangle(1920, 0, 2560, 1400);
            var remembered = LeagueWindowRepairPlanner.Plan(
                new Rectangle(2200, 100, 420, 900), largeWork, new Size(1600, 900), 1.0);
            Require(remembered.TargetBounds.Size == new Size(1600, 900),
                "Native League repair did not prefer the last known sane size.");
            Require(string.Equals(remembered.Reason, "remembered-sane-size", StringComparison.Ordinal),
                "Native League repair lost remembered-size diagnostics.");

            var leftMonitor = new Rectangle(-2560, 0, 2560, 1400);
            var recentered = LeagueWindowRepairPlanner.Plan(
                new Rectangle(4000, 3000, 200, 200), leftMonitor, null, 1.0);
            Require(recentered.TargetBounds.Left >= leftMonitor.Left && recentered.TargetBounds.Right <= leftMonitor.Right,
                "Native League repair moved a client outside a negative-coordinate monitor.");
            Require(recentered.TargetBounds.Top >= leftMonitor.Top && recentered.TargetBounds.Bottom <= leftMonitor.Bottom,
                "Native League repair did not clamp to the target monitor working area.");

            Require(LeagueClientUxRepairWriteApiClient.IsAllowedRecoveryTarget("POST", LeagueClientUxRecovery.RestartPath) &&
                LeagueClientUxRepairWriteApiClient.IsAllowedRecoveryTarget("POST", LeagueClientUxRecovery.LaunchPath) &&
                LeagueClientUxRepairWriteApiClient.IsAllowedRecoveryTarget("POST", LeagueClientUxRecovery.StopPath),
                "Client UX recovery must authorize the bounded stop, launch and combined restart routes.");
            Require(!LeagueClientUxRepairWriteApiClient.IsAllowedRecoveryTarget("GET", "/riotclient/kill-and-restart-ux"),
                "Client UX repair writer accepted an unexpected method.");
            Require(!LeagueClientUxRepairWriteApiClient.IsAllowedRecoveryTarget("POST", "/lol-champ-select/v1/session/actions/1"),
                "Client UX repair writer leaked into Champ Select writes.");
            Require(LeaguePostGameWriteApiClient.IsAllowedTargetForSmokeTest("POST", LeaguePostGameWriteApiClient.PlayAgainPath),
                "Manual skip-settlement can no longer reuse the existing bounded post-game writer.");
        }

        private static void ValidateIncidentProjection()
        {
            const string start = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><EventData>";
            const string end = "</EventData></Event>";
            var now = new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);
            var scan = new LeagueClientIncidentScan { State = "complete" };
            var empty = LeagueGameRepairService.ProjectIncidentScan(scan);
            Require(empty.State == "none" && empty.Success && !empty.Changed &&
                empty.Message.Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentNone)) &&
                empty.Message.Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentDesktopUnknown)),
                "A complete scan without matching Windows records did not produce an explicit empty result.");
            scan.State = "limited";
            Require(LeagueGameRepairService.ProjectIncidentScan(scan).State == "limited", "A limited empty scan was presented as complete.");
            scan.State = "unavailable_EventLogException";
            var unavailableLog = LeagueGameRepairService.ProjectIncidentScan(scan, Array.Empty<LeagueProcessSnapshot>());
            Require(unavailableLog.State == "unavailable" && unavailableLog.Message.Contains(
                LeagueQueueText.Format(UiTextKeys.LeagueIncidentDesktopCounts, 0, 0, 0)),
                "A failed log scan hid valid desktop absence evidence or appeared complete.");

            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Application Error", 1000, start +
                "<Data Name='AppName'>LeagueClientUxRender.exe</Data><Data Name='AppPath'>fixture-private</Data>" + end, now.AddMinutes(-5)));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Application Error", 1000, start +
                "<Data Name='AppName'>LeagueClientUxRender.exe</Data>" + end, now.AddMinutes(-8)));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Application Hang", 1002, start +
                "<Data>LeagueClientUxRender.exe</Data>" + end, now.AddMinutes(-4)));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Application Error", 1000, start +
                "<Data Name='AppName'>LeagueClient.exe</Data><Data Name='ExceptionCode'>c0000005</Data>" + end, now.AddMinutes(-2)));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Application Error", 1000, start +
                "<Data Name='AppName'>RiotClientServices.exe</Data>" + end, now.AddMinutes(-1)));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Windows Error Reporting", 1001, start +
                "<Data Name='P1'>LeagueClientUx.exe</Data><Data Name='EventName'>APPCRASH</Data>" + end, now));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Windows Error Reporting", 1001, start +
                "<Data Name='P1'>LeagueClientUxRender.exe</Data><Data Name='EventName'>AppHangB1</Data>" + end, now));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Windows Error Reporting", 1001, start +
                "<Data Name='P1'>LeagueClientUxRender.exe</Data><Data Name='EventName'>APPCRASH</Data>" + end, now));
            var backend = new LeagueProcessSnapshot { Id = 12, StartedUtcTicks = 1, Name = "leagueclient" };
            var renderer = new LeagueProcessSnapshot { Id = 13, StartedUtcTicks = 2, Name = "LeagueClientUxRender" };
            var observed = LeagueGameRepairService.ProjectIncidentScan(scan, new[] { backend, renderer });
            var lines = observed.Message.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            var twoCrashRecords = LeagueQueueText.Format(UiTextKeys.LeagueIncidentRecordCount, 2);
            Require(observed.Success && !observed.Changed && observed.State == "limited" && lines.Length == 7 &&
                lines[0] == LeagueQueueText.Format(UiTextKeys.LeagueIncidentDesktopCounts, 1, 0, 1) &&
                lines[2].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentUx)) && lines[2].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentCrashReport)) &&
                lines[3].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentBackend)) && lines[3].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentCrash)) &&
                lines[4].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentRenderer)) && lines[4].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentHang)) &&
                lines[5].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentRenderer)) &&
                lines[5].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentCrash)) &&
                lines[5].Contains(now.AddMinutes(-5).ToLocalTime().ToString("MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)) &&
                lines[5].Contains(twoCrashRecords) && lines.Count(line => line.Contains(twoCrashRecords)) == 1 &&
                !observed.Message.Contains(LeagueQueueText.Format(UiTextKeys.LeagueIncidentRecordCount, 3)) &&
                lines[6] == UiTextRuntime.Text(UiTextKeys.LeagueIncidentLimited) && !observed.Message.Contains("fixture-private") &&
                !observed.Message.Contains("0xC0000005") && !observed.Message.Contains("EventLogException"),
                "Incident projection lost recency, component, scan completeness or privacy.");
            Require(LeagueGameRepairService.ProjectIncidentScan(scan, new[] { backend, backend }).Message.StartsWith(
                UiTextRuntime.Text(UiTextKeys.LeagueIncidentDesktopUnknown), StringComparison.Ordinal),
                "Ambiguous process inventory produced confident counts.");

            var qualifier = UiTextRuntime.Text(UiTextKeys.LeagueIncidentProcessesNewer);
            var newer = new LeagueProcessSnapshot { Id = 14, StartedUtcTicks = now.AddMinutes(-1).Ticks, Name = "LeagueClientUxRender" };
            var snapshot = LeagueGameRepairService.ProjectIncidentScan(scan, new[] { backend, newer });
            var qualifiedLines = snapshot.Message.Split(new[] { Environment.NewLine }, StringSplitOptions.None)
                .Where(line => line.Contains(qualifier)).ToArray();
            Require(qualifiedLines.Length == 2 && qualifiedLines.All(line => line.Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentRenderer))) &&
                !snapshot.Changed &&
                !LeagueGameRepairService.ProjectIncidentScan(scan, new[] { renderer, newer }).Message.Contains(qualifier) &&
                !LeagueGameRepairService.ProjectIncidentScan(scan, Array.Empty<LeagueProcessSnapshot>()).Message.Contains(qualifier),
                "A timing hint must not imply recovery, classify mixed lifetimes or infer a missing process.");
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Windows Error Reporting", 1001, start +
                "<Data Name='P1'>LeagueClient.exe</Data><Data Name='EventName'>AppHangXProcB1</Data>" + end, now.AddMinutes(-1)));
            scan.Incidents.Add(LeagueClientDiagnosticEvidence.ParseEvent("Windows Error Reporting", 1001, start +
                "<Data Name='P1'>LeagueClient.exe</Data><Data Name='EventName'>APPCRASH</Data>" + end, now));
            var supplemented = LeagueGameRepairService.ProjectIncidentScan(scan, new[] { backend, newer }).Message
                .Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            var backendLabel = UiTextRuntime.Text(UiTextKeys.LeagueIncidentBackend) + " · ";
            var backendLines = supplemented.Where(line => line.StartsWith(backendLabel, StringComparison.Ordinal)).ToArray();
            Require(backendLines.Length == 2 && backendLines[0].Contains(UiTextRuntime.Text(UiTextKeys.LeagueIncidentHangReport)) &&
                !backendLines[0].Contains(qualifier) &&
                backendLines[1].StartsWith(backendLabel + UiTextRuntime.Text(UiTextKeys.LeagueIncidentCrash) + " · ", StringComparison.Ordinal),
                "A WER hang can complement a direct crash, but a WER crash must not replace it.");

            try
            {
                LeagueClientDiagnosticEvidence.ReadRecentIncidents(now, new CancellationToken(true));
                throw new InvalidOperationException("Canceled incident scan returned an observation.");
            }
            catch (OperationCanceledException) { }
        }

        private static void ValidateUxCrashWatch()
        {
            var now = new DateTime(2026, 12, 7, 9, 30, 0, DateTimeKind.Utc);
            var backend = new LeagueProcessSnapshot { Id = 11, Name = "LeagueClient", StartedUtcTicks = now.AddMinutes(-3).Ticks };
            var ux = new LeagueProcessSnapshot { Id = 16, Name = "LeagueClientUx", StartedUtcTicks = now.AddMinutes(-2).Ticks };
            var session = new LeagueClientSession(backend.Name, backend.Id, 45000, "fixture", "https", "test");
            var desktop = new UxDesktop { Processes = new[] { backend, ux } };
            var recovery = new LeagueClientUxRecovery(desktop, _ => Task.CompletedTask);
            var watch = recovery.ArmCrashWatch(session, now);
            var xml = "<Event xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\"><EventData>" +
                "<Data Name=\"AppName\">LeagueClientUx.exe</Data><Data Name=\"ProcessId\">0x10</Data>" +
                "<Data Name=\"ProcessCreationTime\">0x" + new DateTime(ux.StartedUtcTicks, DateTimeKind.Utc).ToFileTimeUtc().ToString("x") +
                "</Data></EventData></Event>";
            var crash = LeagueClientDiagnosticEvidence.ParseEvent("Application Error", 1000, xml, now.AddSeconds(1));
            Require(LeagueClientUxRecovery.IsMatchingCrash(crash, watch, now.AddSeconds(2)) && !crash.ExportLine().Contains("0x10") &&
                !LeagueClientUxRecovery.IsMatchingCrash(crash, watch, now.AddSeconds(22)) &&
                !LeagueClientUxRecovery.IsMatchingCrash(LeagueClientDiagnosticEvidence.ParseEvent("Application Error", 1000,
                    xml.Replace("0x10", "0x11"), now.AddSeconds(1)), watch, now.AddSeconds(2)),
                "Only a fresh crash of the exact armed UX process qualifies; process IDs remain private.");
            var scan = new LeagueClientIncidentScan();
            desktop.Processes = new[] { backend };
            Func<DateTime, CancellationToken, LeagueClientIncidentScan> read = (_, __) => scan;
            string Wait() => recovery.WaitForWatchedCrashAsync(watch, read, () => now.AddSeconds(2),
                _ => Task.CompletedTask, CancellationToken.None).GetAwaiter().GetResult();
            Require(Wait() == "watch-ended", "A regular UX exit with no matching crash never launches.");
            scan.Incidents.Add(crash);
            Require(Wait() == "crash-observed" && recovery.CanLaunchAfterCrash(backend),
                "A fresh matching event and stable backend authorize a guarded launch.");
            desktop.Processes = new[] { backend, new LeagueProcessSnapshot { Id = 19, Name = ux.Name, StartedUtcTicks = now.Ticks } };
            Require(Wait() == "changed" && !recovery.CanLaunchAfterCrash(backend),
                "If the client already relaunched, the watcher must not stop or restart the replacement.");
            var calls = 0;
            var declined = recovery.RunAsync(session, () => true, _ => Task.FromResult("\"Lobby\""), (_, __) =>
            {
                calls++;
                return Task.FromResult<int?>(200);
            }, CancellationToken.None, CancellationToken.None, backend).GetAwaiter().GetResult();
            Require(declined.State == "changed" && calls == 0, "Automatic recovery never uses the manual restart route.");
            desktop.Processes = new[] { backend };
            var launched = recovery.RunAsync(session, () => true, _ => Task.FromResult("\"Lobby\""), (route, _) =>
            {
                Require(route == LeagueClientUxRecovery.LaunchPath, "Only launch after verified crash.");
                calls++;
                desktop.Processes = new[] { backend, new LeagueProcessSnapshot { Id = 19, Name = ux.Name, StartedUtcTicks = now.Ticks } };
                return Task.FromResult<int?>(204);
            }, CancellationToken.None, CancellationToken.None, backend).GetAwaiter().GetResult();
            Require(calls == 1 && launched.State == "started", "One supported launch must observe a replacement without retrying.");
        }

        private static void ValidateUxRecovery()
        {
            var backend = new LeagueProcessSnapshot { Id = 11, Name = "LeagueClient", StartedUtcTicks = 10 };
            var ux = new LeagueProcessSnapshot { Id = 12, Name = "LeagueClientUx", StartedUtcTicks = 12 };
            var next = new LeagueProcessSnapshot { Id = ux.Id, Name = ux.Name, StartedUtcTicks = 16 };
            var game = new LeagueProcessSnapshot { Id = 13, Name = "League of Legends(TM)", StartedUtcTicks = 17 };
            var session = new LeagueClientSession(ux.Name, ux.Id, 45000, "fixture", "https", "test");
            var backendSession = new LeagueClientSession(backend.Name, backend.Id, 45000, "fixture", "https", "test");
            var desktop = new UxDesktop { Processes = new[] { backend, ux } };
            LeagueProcessSnapshot visibleOwner = null;
            var windowChecks = 0;
            var recovery = new LeagueClientUxRecovery(desktop, token => Task.CompletedTask, observed =>
            {
                windowChecks++;
                return observed.Matches(visibleOwner);
            });
            string path = null;
            var sends = 0;
            LeagueGameRepairResult Run(Func<LeagueProcessSnapshot[]> after = null, int? reply = 200, string phase = "\"Lobby\"",
                Func<bool> current = null, LeagueClientSession owner = null)
            {
                desktop.Observe = null;
                path = null;
                sends = 0;
                return recovery.RunAsync(owner ?? session, current ?? (() => true), token => Task.FromResult(phase), (target, token) =>
                {
                    sends++;
                    path = target;
                    if (after != null) desktop.Observe = after;
                    return Task.FromResult(reply);
                }, CancellationToken.None, CancellationToken.None).GetAwaiter().GetResult();
            }

            Require(Run().State == "unconfirmed" && sends == 1 && path == LeagueClientUxRecovery.RestartPath,
                "An accepted restart without a replacement UX was reported as recovered.");
            var observations = 0;
            Require(Run(() => { observations++; return new[] { backend, next }; }, reply: null).State == "restarted" &&
                sends == 1 && observations == 8,
                "Restart readback must stay bounded when the replacement process has no visible window.");
            windowChecks = 0;
            visibleOwner = ux;
            var wrongWindow = Run(() => new[] { backend, next });
            Require(wrongWindow.Success && wrongWindow.Diagnostic.EndsWith(";window=unconfirmed") && windowChecks == 7,
                "A stale window of the previous process instance was accepted.");
            windowChecks = 0;
            visibleOwner = next;
            var visible = Run(() => new[] { backend, next });
            Require(visible.Success && visible.Diagnostic.EndsWith(";window=observed") &&
                visible.Message == UiTextRuntime.Text(UiTextKeys.LeagueUxRecoveryWindowObserved) && windowChecks == 1,
                "An observed replacement window was not distinguished from process-only confirmation.");
            visibleOwner = null;
            observations = 0;
            var delayedWindow = Run(() =>
            {
                if (++observations == 4) visibleOwner = next;
                return new[] { backend, next };
            });
            Require(delayedWindow.Diagnostic.EndsWith(";window=observed") && observations == 4 && sends == 1,
                "The existing readback budget must detect a visible window appearing after process startup.");
            visibleOwner = null;
            observations = 0;
            var vanished = Run(() => ++observations <= 2 ? new[] { backend, next } : new[] { backend },
                owner: backendSession);
            Require(vanished.State == "unconfirmed" && sends == 1 && path == LeagueClientUxRecovery.StopPath,
                "A briefly visible replacement process must not certify recovery or trigger another launch.");
            observations = 0;
            var singleReplacement = Run(() => ++observations == 1 ? new[] { backend, next } : new[] { backend },
                owner: backendSession);
            Require(singleReplacement.State == "unconfirmed" && observations == 8 && sends == 1 &&
                path == LeagueClientUxRecovery.StopPath,
                "A replacement seen just once still rules out a second launch during staged recovery.");
            visibleOwner = null;
            var olderUx = new LeagueProcessSnapshot { Id = 14, Name = ux.Name, StartedUtcTicks = 11 };
            Require(Run(() => new[] { backend, olderUx }).State == "unconfirmed" && sends == 1,
                "Another pre-existing UX was counted as a replacement.");
            Require(Run(reply: 408).State == "unconfirmed" && sends == 1 &&
                Run(() => new[] { backend, next }, reply: 408).State == "restarted" && sends == 1,
                "A timed-out recovery needs process readback instead of a definitive rejection or retry.");
            Require(Run(reply: 403).State == "rejected" && sends == 1,
                "An explicitly rejected restart was not surfaced.");
            Require(Run(reply: LeagueClientUxRecovery.NotSubmitted).State == "changed" && sends == 1,
                "A request stopped by the final owner check was reported as submitted.");
            Require(Run(phase: "\"ChampSelect\"").State == "protected" && sends == 0 &&
                Run(phase: null).State == "unavailable" && sends == 0,
                "UX recovery ran outside a verified safe phase.");
            var checks = 0;
            Require(Run(current: () => ++checks == 1).State == "changed" && sends == 0,
                "A replaced connection was allowed to dispatch recovery.");
            Require(Run(() => new[] { backend, ux, game }).State == "changed" && sends == 1,
                "An active game did not interrupt confirmation.");
            desktop.Processes = new[] { backend, ux, game };
            Require(Run().State == "protected" && sends == 0, "UX recovery dispatched while the game process was active.");
            desktop.Processes = new[] { backend };
            Require(Run(() => new[] { backend, next }, owner: backendSession).State == "started" && sends == 1 && path == LeagueClientUxRecovery.LaunchPath,
                "A verified missing UX did not use the launch-only route.");
            var replacedBackend = new LeagueProcessSnapshot { Id = backend.Id, Name = backend.Name, StartedUtcTicks = 22 };
            Require(Run(() => new[] { replacedBackend, next }, owner: backendSession).State == "changed" && sends == 1,
                "Recovery was confirmed against a replacement backend.");
            desktop.Processes = new[] { backend, ux, next };
            Require(Run().State == "unavailable" && sends == 0, "Ambiguous process inventory authorized recovery.");

            LeagueGameRepairResult Staged(string afterStopPhase, int? stopReply, int launchReply, bool cancelView, bool automaticRestart = false)
            {
                desktop.Observe = null;
                desktop.Processes = new[] { backend, ux };
                var phaseReads = 0;
                sends = 0;
                using (var view = new CancellationTokenSource())
                {
                    return recovery.RunAsync(backendSession, () => true,
                        token => Task.FromResult(++phaseReads == 1 ? "\"Lobby\"" : afterStopPhase), (target, token) =>
                        {
                            sends++;
                            if (sends == 1)
                            {
                                Require(target == LeagueClientUxRecovery.StopPath, "Owned staged recovery sent a wrong first command.");
                                desktop.Processes = automaticRestart ? new[] { backend, next } : new[] { backend };
                                if (cancelView) view.Cancel();
                                return Task.FromResult(stopReply);
                            }
                            Require(target == LeagueClientUxRecovery.LaunchPath && !token.IsCancellationRequested,
                                "Owned staged recovery lost its independent completion scope.");
                            if (launchReply == 200) desktop.Processes = new[] { backend, next };
                            return Task.FromResult<int?>(launchReply);
                        }, view.Token, CancellationToken.None).GetAwaiter().GetResult();
                }
            }
            Require(Staged("\"Lobby\"", null, 200, true).State == "restarted" && sends == 2,
                "Closing the view blocked completion after the first staged command.");
            Require(Staged("\"Matchmaking\"", 200, 200, false).State == "incomplete" && sends == 1,
                "Staged recovery launched after the client entered matchmaking.");
            Require(Staged("\"None\"", 200, 403, false).State == "incomplete" && sends == 2,
                "Rejected launch failed to report a previously verified stop.");
            Require(Staged("\"None\"", 200, 200, false, automaticRestart: true).State == "restarted" && sends == 1,
                "Staged recovery duplicated launch after the backend had already replaced the interface.");
            Require(Staged("\"Lobby\"", 408, 200, false).State == "incomplete" && sends == 1,
                "A timeout followed by a verified stop must not trigger another command.");
            Require(Staged("\"Lobby\"", 403, 200, false).State == "rejected" && sends == 1,
                "Staged recovery launched after an explicitly rejected stop.");
        }

        private sealed class UxDesktop : ILeagueDesktopPlatform
        {
            internal LeagueProcessSnapshot[] Processes;
            internal Func<LeagueProcessSnapshot[]> Observe;
            public IReadOnlyList<LeagueProcessSnapshot> GetProcesses(IReadOnlyCollection<string> names) =>
                Observe == null ? Processes : Observe();
            public bool Kill(LeagueProcessSnapshot target) => throw new InvalidOperationException("UX recovery terminated a process directly.");
        }

        private static void ValidateWindowAttributeChanges()
        {
            var state = new LeagueWindowAttributeChange<int>(value => value == -2);
            var fixture = new AttributeFixture { Value = -1 };
            Require(state.Apply(217, fixture.Read, fixture.Write, out var changed) && changed && state.Pending &&
                state.Apply(179, fixture.Read, fixture.Write, out changed) && changed &&
                state.Restore(fixture.Read, fixture.Write, out changed) && changed && fixture.Value == -1 && !state.Pending,
                "Repeated alpha changes restore the original ordinary window, not an arbitrary 100% layer.");
            fixture.Value = 240;
            Require(state.Apply(217, fixture.Read, fixture.Write, out _) && state.Pending &&
                state.Restore(fixture.Read, fixture.Write, out _) && fixture.Value == 240, "Existing alpha is preserved.");
            Require(state.Apply(217, fixture.Read, fixture.Write, out _), "Second alpha change failed.");
            fixture.Value = 200;
            Require(state.Restore(fixture.Read, fixture.Write, out changed) && !changed && fixture.Value == 200 && !state.Pending,
                "External alpha change takes precedence over an obsolete restore.");
            fixture.Value = -1; fixture.FailReadAfterWrite = true;
            Require(!state.Apply(217, fixture.Read, fixture.Write, out _) && state.Pending,
                "Unreadable readback keeps the possible mutation restorable.");
            fixture.FailReadAfterWrite = false; fixture.ReadBlocked = false;
            Require(state.Restore(fixture.Read, fixture.Write, out _) && fixture.Value == -1 && !state.Pending,
                "Later observed desired alpha can restore the original state.");
            fixture.Value = -1; fixture.PartialWrite = true;
            Require(!state.Apply(217, fixture.Read, fixture.Write, out changed) && changed && state.Pending && fixture.Value == -2,
                "A failed alpha initialization remains owned and recoverable.");
            fixture.PartialWrite = false;
            Require(state.Restore(fixture.Read, fixture.Write, out changed) && changed && fixture.Value == -1 && !state.Pending,
                "Restoring an owned incomplete layer removes it rather than forcing an arbitrary alpha.");
            fixture.Value = 7; fixture.RejectWrite = true;
            Require(!state.Apply(0, fixture.Read, fixture.Write, out _) && !state.Pending && fixture.Value == 7,
                "Rejected frame write leaves the original intact.");
        }

        private static void ValidateWindowGeometryOwnership()
        {
            var state = new LeagueWindowAttributeChange<Rectangle>();
            var original = new Rectangle(20, 30, 1280, 720);
            var first = new Rectangle(80, 90, 1280, 720);
            var second = new Rectangle(160, 180, 1152, 648);
            var observed = original;
            var blocked = false;
            var writes = 0;
            LeagueWindowAttributeRead<Rectangle> read = (out Rectangle value) => { value = observed; return !blocked; };
            Func<Rectangle, bool> write = value => { writes++; observed = value; return true; };
            Require(state.Apply(first, read, write, out _) && state.Pending, "Own the initial actual geometry.");
            Require(!state.Apply(second, read, value => { blocked = true; return false; }, out _) && state.Pending,
                "Unreadable second write must retain the previous applied geometry.");
            blocked = false;
            Require(state.Restore(read, write, out _) && observed == original && !state.Pending,
                "A rejected second adjustment still restores the original geometry.");
            Require(!state.Apply(second, read, value => { observed = value; blocked = true; return true; }, out _) && state.Pending,
                "Unobserved geometry mutation remains restorable.");
            blocked = false;
            Require(state.Restore(read, write, out _) && observed == original && !state.Pending,
                "Later observed requested geometry restores the original.");
            Require(state.Apply(first, read, write, out _), "Establish owned geometry again.");
            observed = second;
            var count = writes;
            Require(state.Restore(read, write, out _) && writes == count && observed == second,
                "Do not overwrite a later manual adjustment.");
            var manual = new Rectangle(240, 250, 1280, 720);
            foreach (var acknowledged in new[] { false, true })
            {
                observed = original;
                Require(state.Apply(first, read, write, out _), "Establish an owned change before a racing adjustment.");
                Require(!state.Apply(second, read, value => { observed = manual; return acknowledged; }, out _) &&
                    !state.Pending, "A racing manual geometry is not owned just because it appeared during write readback.");
                count = writes;
                Require(state.Restore(read, write, out _) && writes == count && observed == manual,
                    "Restore leaves the unexplained manual geometry untouched.");
            }
            observed = original;
            Require(state.Apply(first, read, write, out _), "Establish owned geometry for restore preparation.");
            count = writes;
            var checks = 0;
            LeagueWindowAttributeRead<Rectangle> temporarilyUnreadable = (out Rectangle value) =>
            { value = observed; return ++checks == 1; };
            Require(!state.Restore(temporarilyUnreadable, write, out _) && state.Pending && writes == count && observed == first,
                "An unreadable final window check must preserve the original restore record without writing.");
            checks = 0;
            LeagueWindowAttributeRead<Rectangle> manualDuringRestore = (out Rectangle value) =>
            { if (++checks == 2) observed = manual; value = observed; return true; };
            Require(state.Restore(manualDuringRestore, write, out var restoreChanged) && !restoreChanged &&
                !state.Pending && writes == count && observed == manual,
                "A manual move during restore preparation must take precedence over the stored window position.");
            var pin = new LeagueWindowAttributeChange<bool>();
            var pinned = false;
            LeagueWindowAttributeRead<bool> readPin = (out bool value) => { value = pinned; return !blocked; };
            Require(!pin.Apply(true, readPin, value => { pinned = value; blocked = true; return true; }, out _) && pin.Pending,
                "An unobserved pin request retains original state.");
            blocked = false;
            Require(pin.Restore(readPin, value => { pinned = value; return true; }, out _) && !pinned && !pin.Pending,
                "Restore the same observed pin even after failed readback.");
        }

        private sealed class AttributeFixture
        {
            internal int Value;
            internal bool ReadBlocked, FailReadAfterWrite, RejectWrite, PartialWrite;
            internal bool Read(out int value) { value = Value; return !ReadBlocked; }
            internal bool Write(int value)
            {
                if (RejectWrite) return false;
                if (PartialWrite) { Value = -2; return false; }
                Value = value; ReadBlocked = FailReadAfterWrite; return true;
            }
        }

        private static void ValidateLobbyPlacement()
        {
            var working = new Rectangle(-1920, 0, 1920, 1040);
            var changedArea = new Rectangle(-1920, 0, 1920, 1000);
            Require(LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, new[] { ("DISPLAY2", working) }) &&
                !LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, new[] { ("DISPLAY2", changedArea) }) &&
                !LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, new[] { ("DISPLAY1", working) }) &&
                !LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, new[] { ("DISPLAY2", working), ("DISPLAY2", working) }),
                "A changed, missing or ambiguous monitor work area must invalidate the planned window move.");
            var attached = new[] { ("DISPLAY1", new Rectangle(0, 0, 1920, 1040)), ("DISPLAY2", working) };
            Require(LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, attached, "target",
                    device => device == "DISPLAY2" ? "target" : "other") &&
                !LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, attached, "target", _ => "target") &&
                !LeagueGameRepairService.IsCurrentWorkingArea("DISPLAY2", working, attached, "target",
                    device => device == "DISPLAY1" ? "target" : null),
                "Restore must recheck a globally unique physical monitor without writing to a reassigned display.");
            Require(LeagueGameRepairService.CanSaveLobbyPlacement("DISPLAY2", working, "target", attached,
                    device => device == "DISPLAY2" ? "target" : "other") &&
                !LeagueGameRepairService.CanSaveLobbyPlacement("DISPLAY2", working, null, attached, _ => null) &&
                !LeagueGameRepairService.CanSaveLobbyPlacement("DISPLAY2", working, "target", attached, _ => "target") &&
                !LeagueGameRepairService.CanSaveLobbyPlacement("DISPLAY2", working, "target", attached,
                    device => device == "DISPLAY1" ? "target" : "replacement") &&
                !LeagueGameRepairService.CanSaveLobbyPlacement("DISPLAY2", working, "target",
                    new[] { ("DISPLAY2", new Rectangle(1, 1, 800, 600)) }, _ => "target"),
                "Saving placement must reject unknown, duplicate or reassigned monitors and changed working areas.");

            var left = new Rectangle(-1920, 0, 1920, 1040);
            var saved = LeagueLobbyWindowPlacement.Capture("DISPLAY2", new Rectangle(-1600, 160, 1280, 720), left);
            Require(saved != null && LeagueLobbyWindowPlacement.Parse(saved.Encode()).Resolve(left) == new Rectangle(-1600, 160, 1280, 720),
                "Local placement round-trips negative-coordinate monitor bounds.");
            var small = new Rectangle(0, 0, 960, 600);
            var fitted = saved.Resolve(small);
            Require(fitted.HasValue && small.Contains(fitted.Value) && fitted.Value.Width == 960 && fitted.Value.Height == 540,
                "Remembered geometry fits a changed monitor while preserving aspect.");
            Require(saved.Resolve(new Rectangle(0, 0, 600, 350)) == null &&
                LeagueLobbyWindowPlacement.Parse("DISPLAY2|10001|0|1280|720") == null &&
                LeagueLobbyWindowPlacement.Parse("DISPLAY2|0|0|2147483647|720") == null &&
                LeagueLobbyWindowPlacement.Capture("DISPLAY2", new Rectangle(-2100, 0, 1280, 720), left) == null,
                "Invalid saved geometry and inaccessible monitors are rejected.");
            var original = new Rectangle(-1600, 160, 1280, 720);
            var bigger = LeagueLobbyWindowPlacement.Scale(original, left, true);
            var smaller = LeagueLobbyWindowPlacement.Scale(original, left, false);
            Require(bigger.HasValue && bigger.Value.Size == new Size(1408, 792) && left.Contains(bigger.Value) &&
                smaller.HasValue && smaller.Value.Size == new Size(1152, 648), "Resize only proportionally within the working area.");
            Require(!LeagueLobbyWindowPlacement.Scale(new Rectangle(-100, 10, 1280, 720),
                    new Rectangle(0, 0, 1280, 720), true).HasValue &&
                !LeagueLobbyWindowPlacement.Scale(new Rectangle(-100, 10, 640, 360), left, false).HasValue &&
                LeagueLobbyWindowPlacement.Scale(new Rectangle(0, 0, 1280, 720),
                    new Rectangle(0, 0, 1360, 765), true)?.Size == new Size(1360, 765),
                "A resize at the limit must not move an unchanged window; a smaller available step may still resize.");
            var firstMonitor = LeagueLobbyWindowPlacement.MonitorKey("MONITOR-DEVICE-ONE");
            var secondMonitor = LeagueLobbyWindowPlacement.MonitorKey("MONITOR-DEVICE-TWO");
            Require(firstMonitor == LeagueLobbyWindowPlacement.MonitorKey("monitor-device-one") &&
                firstMonitor != secondMonitor && !firstMonitor.Contains("DEVICE-ONE") &&
                LeagueLobbyWindowPlacement.MonitorKey("") == null, "Device keys should be normalized and not expose interface names.");
            var scoped = LeagueLobbyWindowPlacement.Capture(firstMonitor, new Rectangle(-1600, 160, 1280, 720), left);
            var restored = LeagueLobbyWindowPlacement.Parse(scoped.Encode());
            Require(restored.HasMonitorInterface && restored.FindDisplay(new[] { secondMonitor, firstMonitor }) == 1 &&
                restored.FindDisplay(new[] { secondMonitor, null }) == -1 &&
                restored.FindDisplay(new[] { firstMonitor, firstMonitor }) == -1 &&
                LeagueLobbyWindowPlacement.Parse("monitor-v1:bad|0|0|1280|720") == null,
                "Renumbered displays preserve the target; disconnected or ambiguous devices never substitute another monitor.");
            Require(!saved.HasMonitorInterface && saved.FindDisplay(new[] { "DISPLAY1", "display2" }) == -1 &&
                saved.FindDisplay(new[] { "DISPLAY1", "DISPLAY3" }) == -1 &&
                saved.FindDisplay(new[] { "DISPLAY2", "display2" }) == -1,
                "Legacy placements must not restore to a possibly renumbered display, even with a unique GDI name.");
            var settings = FACM.Services.AppSettings.ParseLines(new[] { "LeagueLobbyWindowPlacement=" + saved.Encode() });
            Require(settings.LeagueLobbyWindowPlacement == saved.Encode() &&
                Array.IndexOf(settings.BuildLines(), "LeagueLobbyWindowPlacement=" + saved.Encode()) >= 0 &&
                FACM.Services.AppSettings.ParseLines(new[] { "LeagueLobbyWindowPlacement=bad" }).LeagueLobbyWindowPlacement == string.Empty,
                "Placement survives local settings round-trip and malformed records are cleared.");
        }

        private static void ValidateQueueWindowPolicy()
        {
            var settings = FACM.Services.AppSettings.ParseLines(new[] { "LeagueQueueMinimizeEnabled=True" });
            Require(settings.LeagueQueueMinimizeEnabled &&
                System.Array.IndexOf(settings.BuildLines(), "LeagueQueueMinimizeEnabled=True") >= 0 &&
                !FACM.Services.AppSettings.ParseLines(new string[0]).LeagueQueueMinimizeEnabled,
                "Queue minimize is a default-off local persisted setting.");
            var window = new QueueFixture();
            var policy = new LeagueQueueWindowPolicy();
            policy.Observe(false, () => window);
            Require(window.MinimizeCalls == 0, "Disabled automation never touches the lobby.");
            policy.Observe(true, () => window);
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 1 && window.RestoreCalls == 0, "One request per queue episode.");
            window.IsMinimized = true;
            policy.Observe(true, () => window);
            policy.Observe(false, () => window);
            policy.Observe(false, () => window);
            Require(window.RestoreCalls == 1, "Restore the same owned window once after leaving queue.");
            window.IsMinimized = false;
            policy.Observe(false, () => window);
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 2, "New queue episode can minimize again.");
            window.IsMinimized = true;
            policy.Observe(true, () => window);
            window.IsMinimized = false;
            policy.Observe(true, () => window);
            policy.Observe(true, () => window);
            policy.Observe(false, () => window);
            Require(window.MinimizeCalls == 2 && window.RestoreCalls == 1, "Manual restoration wins without re-minimizing.");
            window.IsMinimized = true;
            policy.Observe(true, () => window);
            policy.Observe(false, () => window);
            Require(window.MinimizeCalls == 2 && window.RestoreCalls == 1, "A previously minimized lobby is never restored by this owner.");
            window.IsMinimized = false;
            policy.Observe(true, () => window);
            policy.Observe(false, () => window);
            Require(window.RestoreCalls == 2, "Leaving queue before async minimize readback still requests nonactivating restoration.");
            window.IsMinimized = false;
            policy.Observe(false, () => window);
            policy.Observe(false, () => window);
            policy.Observe(false, () => window);
            policy.Observe(true, () => window);
            window.IsCurrent = false;
            var replacement = new QueueFixture();
            policy.Observe(false, () => replacement);
            Require(replacement.RestoreCalls == 0 && window.RestoreCalls == 2, "Never restore a replacement HWND.");
            policy.Observe(true, () => replacement);
            replacement.IsMinimized = true; replacement.FailRestore = true;
            policy.Observe(false, () => replacement);
            policy.Observe(false, () => replacement);
            policy.Observe(false, () => replacement);
            Require(replacement.RestoreCalls == 2, "Rejected restoration is bounded.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            var lookups = 0;
            policy.Observe(true, () => { lookups++; return null; });
            policy.Observe(true, () => { lookups++; return null; });
            Require(policy.Observe(true, () => { lookups++; return window; }) == "minimize-requested" &&
                window.MinimizeCalls == 1 && lookups == 3, "A late available window can be found within a bounded episode budget.");
            window.IsMaximized = true;
            Require(policy.Observe(false, () => window) == "manual-window-change" && window.RestoreCalls == 0,
                "An observed manual maximize is not forcibly restored to a normal window.");
            policy = new LeagueQueueWindowPolicy(); lookups = 0;
            for (var i = 0; i < 10; i++) policy.Observe(true, () => { lookups++; return null; });
            Require(lookups == 3, "Unresolved target lookup never becomes a resident search loop.");
            policy.Observe(false, null);
            policy.Observe(true, () => { lookups++; return null; });
            Require(lookups == 4, "A distinct queue episode receives a fresh lookup budget.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window);
            Require(policy.NeedsObservation, "An accepted async minimize requires bounded local readback.");
            for (var i = 0; i < 3; i++) policy.Observe(true, () => window);
            Require(!policy.NeedsObservation && window.MinimizeCalls == 1, "Unobserved minimize cannot cause an endless timer or a second minimize.");
            window.IsMinimized = true;
            policy.Observe(false, () => window);
            Require(policy.NeedsObservation && window.RestoreCalls == 1, "Phase exit arms restoration readback.");
            for (var i = 0; i < 3; i++) policy.Observe(false, () => window);
            Require(window.RestoreCalls == 2 && policy.NeedsObservation, "Accepted but unobserved restore gets one bounded retry.");
            for (var i = 0; i < 3; i++) policy.Observe(false, () => window);
            Require(!policy.NeedsObservation && window.RestoreCalls == 2, "Unconfirmed restore stops follow-ups without claiming completion.");
            window.IsMinimized = false;
            Require(policy.Observe(false, null) == "restore-state-normal", "A later observation can reconcile the same owned window.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window);
            policy.Observe(false, () => window);
            policy.Observe(false, () => window);
            window.IsMinimized = true;
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 1 && policy.NeedsObservation, "Late minimize remains owned even when a new queue starts.");
            window.IsMinimized = false;
            policy.Observe(true, () => window);
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 1 && !policy.NeedsObservation, "Do not overlap a new minimize with an unresolved earlier restore.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture(); replacement = new QueueFixture();
            policy.Observe(true, () => window);
            window.IsMinimized = true;
            Require(policy.Observe(false, null) == "restore-requested", "The old episode has an in-flight restore.");
            window.IsCurrent = false;
            Require(policy.Observe(true, () => replacement) == "owner-lost", "A replaced HWND ends the old ownership.");
            policy.Observe(true, () => replacement);
            Require(replacement.MinimizeCalls == 0 && replacement.RestoreCalls == 0,
                "Losing the old HWND while its restore overlaps a new queue must not minimize the replacement in that episode.");
            policy.Observe(false, null);
            policy.Observe(true, () => replacement);
            Require(replacement.MinimizeCalls == 1, "A confirmed exit permits minimize in the next distinct queue episode.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window, false);
            for (var i = 0; i < 20; i++) policy.Observe(true, () => window, false);
            Require(policy.NeedsObservation && window.MinimizeCalls == 1, "Unrelated settings notifications do not exhaust the timed minimize budget.");
            window.IsMinimized = true;
            policy.Observe(false, () => window, false);
            for (var i = 0; i < 20; i++) policy.Observe(false, () => window, false);
            Require(policy.NeedsObservation && window.RestoreCalls == 1, "Unrelated notifications cannot accelerate the timed restoration retry.");
            for (var i = 0; i < 3; i++) policy.Observe(false, () => window, true);
            Require(window.RestoreCalls == 2, "Timed follow-ups can retry the accepted but unobserved restore.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window);
            window.IsMinimized = true; window.FailRestore = true;
            policy.Observe(false, null);
            policy.Observe(false, null);
            window.IsMinimized = false;
            Require(policy.Observe(false, null) == "restore-state-normal", "Rejected restoration can later reconcile a manually restored window.");
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 2, "A reconciled failed restore does not block a later queue episode.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window);
            window.IsMinimized = true;
            Require(policy.RequestRestore() == "restore-requested" && window.RestoreCalls == 1,
                "Explicit restore uses the owned window and requests nonactivating restoration.");
            Require(policy.RequestRestore() == "restore-pending" && window.RestoreCalls == 1,
                "Repeated explicit restore cannot duplicate an unresolved request.");
            window.IsMinimized = false;
            policy.Observe(true, () => window);
            policy.Observe(false, null, true, false);
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 1 && policy.RequestRestore() == "no-owned-window",
                "Unknown phase or same queue must not rearm after an explicit restore.");
            policy.Observe(false, null);
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 2, "Positive queue exit rearms the next episode.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window);
            window.IsMinimized = true; window.FailRestore = true;
            policy.Observe(false, null, true, false);
            policy.Observe(false, null, true, false);
            Require(!policy.NeedsObservation && window.RestoreCalls == 2, "Automatic retry remains bounded.");
            window.FailRestore = false;
            Require(policy.RequestRestore() == "restore-requested" && window.RestoreCalls == 3 && policy.NeedsObservation,
                "Explicit retry can recover a failed restoration of the same owned window.");
            window.IsCurrent = false;
            Require(policy.RequestRestore() == "owner-lost" && window.RestoreCalls == 3,
                "Explicit restore must never target a replaced window.");
            policy = new LeagueQueueWindowPolicy(); lookups = 0;
            policy.Observe(true, () => { lookups++; return null; });
            Require(policy.NeedsObservation, "Unresolved lookup should receive a bounded follow-up.");
            policy.Observe(false, null, true, false);
            Require(!policy.NeedsObservation, "Phase loss must retire unresolved lookup, not keep a timer alive.");
            policy.Observe(true, () => { lookups++; return null; });
            Require(lookups == 1, "Unknown phase must not reopen unresolved lookup budget.");
            policy.Observe(false, null);
            policy.Observe(true, () => { lookups++; return null; });
            Require(lookups == 2, "Confirmed exit must reopen lookup budget.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture(); lookups = 0;
            Require(policy.RequestRestore() == "no-owned-window", "A restore before any queue does not suppress later automation.");
            policy.Observe(true, () => { lookups++; return null; });
            Require(policy.NeedsObservation && policy.RequestRestore() == "pending-minimize-cancelled" &&
                !policy.NeedsObservation && policy.RequestRestore() == "no-owned-window",
                "Restore must cancel a pending minimize search without pretending to restore an untouched window.");
            policy.Observe(true, () => { lookups++; return window; });
            policy.Observe(false, null, true, false);
            policy.Observe(true, () => { lookups++; return window; });
            Require(lookups == 1 && window.MinimizeCalls == 0 && window.RestoreCalls == 0,
                "Neither a late window nor brief phase loss may override the explicit cancel.");
            policy.Observe(false, null);
            policy.Observe(true, () => window);
            Require(window.MinimizeCalls == 1, "A confirmed new queue can still honor the enabled minimize setting.");

            Require(!LeagueGameRepairService.CanRearmQueueWindow(null) &&
                !LeagueGameRepairService.CanRearmQueueWindow(new LeagueDashboardPhaseState { Connected = true, Phase = "Unknown" }) &&
                !LeagueGameRepairService.CanRearmQueueWindow(new LeagueDashboardPhaseState { Connected = false, Phase = "Lobby" }) &&
                !LeagueGameRepairService.CanRearmQueueWindow(new LeagueDashboardPhaseState { Connected = true, Phase = "Matchmaking" }) &&
                LeagueGameRepairService.CanRearmQueueWindow(new LeagueDashboardPhaseState { Connected = true, Phase = "ReadyCheck" }) &&
                LeagueGameRepairService.IsWindowAction("queue-restore"),
                "Only a positive phase exit rearms the window policy; the manual route is allowlisted.");

            policy = new LeagueQueueWindowPolicy(); window = new QueueFixture();
            policy.Observe(true, () => window);
            window.IsMinimized = true;
            Require(policy.Stop() == "shutdown-restore-requested-unverified" && window.RestoreCalls == 1 &&
                !policy.NeedsObservation, "Shutdown restores the same owned window best-effort, without claiming readback.");
        }

        private sealed class QueueFixture : ILeagueQueueWindow
        {
            internal bool IsCurrent = true, IsMinimized, IsMaximized, FailRestore;
            internal int MinimizeCalls, RestoreCalls;
            public bool Current => IsCurrent;
            public bool Minimized => IsMinimized;
            public bool Normal => IsCurrent && !IsMinimized && !IsMaximized;
            public bool Minimize() { MinimizeCalls++; return true; }
            public bool Restore() { RestoreCalls++; return !FailRestore; }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
