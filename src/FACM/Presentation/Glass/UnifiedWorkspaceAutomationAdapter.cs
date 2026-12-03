using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspaceAutomationAdapter
    {
        private readonly Func<string, bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<LeagueEfficiencyModule> _owner;
        private readonly UiTextCatalog _ui;
        private CancellationTokenSource _championCancellation;
        private int _championGeneration;
        private string _profileBaseline;
        private bool _profileReviewActive;
        private CancellationTokenSource _profileReadCancellation;

        internal UnifiedWorkspaceAutomationAdapter(Func<string, bool> canPublish,
            Action<string> publish, Func<LeagueEfficiencyModule> owner, UiTextCatalog ui)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        }

        internal void SyncPostgame()
        {
            if (!_canPublish("postgame-settings")) return;
            var module = _owner();
            if (module == null) return;
            var keys = new[]
            {
                LeagueEfficiencyUiTextKeys.HonorPreferParty,
                LeagueEfficiencyUiTextKeys.HonorOnlyParty,
                LeagueEfficiencyUiTextKeys.HonorAnyAlly,
                LeagueEfficiencyUiTextKeys.HonorOptOut,
                LeagueEfficiencyUiTextKeys.HonorIncludingOpponent
            };
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "postgame-settings",
                autoHonor = module.AutoHonorEnabled, autoReturn = module.AutoReturnLobbyEnabled,
                strategy = module.AutoHonorStrategy,
                voteLimit = module.AutoHonorVoteLimit,
                maxVoteLimit = LeagueHonorStrategy.MaxVoteLimit,
                strategies = LeagueHonorStrategy.Choices.Select((value, index) => new
                {
                    value,
                    label = LeagueEfficiencyText.Get(_ui, keys[Math.Min(index, keys.Length - 1)])
                }).ToArray()
            }));
        }

        internal void ApplyPostgame(string json)
        {
            if (!_canPublish("postgame-settings")) return;
            UnifiedPostgameChange input;
            if (!UnifiedWorkspaceSettingsContract.TryParsePostgame(json, out input))
            { PostPostgameResult(LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.SaveFailed)); return; }
            var module = _owner();
            if (module == null) return;
            try
            {
                var saved = module.UpdatePostGameSettings(input.AutoHonor, input.AutoReturn, input.Strategy, input.VoteLimit);
                PostPostgameResult(LeagueEfficiencyText.Get(_ui,
                    saved ? LeagueEfficiencyUiTextKeys.PostGameSaved : LeagueEfficiencyUiTextKeys.SaveFailed));
            }
            catch (Exception exception)
            {
                AppLog.Error("Unified postgame save failed", exception);
                PostPostgameResult(LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.SaveFailed));
            }
        }

        private void PostPostgameResult(string message)
        {
            if (_canPublish("postgame-settings"))
                _publish(new JavaScriptSerializer().Serialize(new { type = "postgame-result", message }));
        }

        internal void SyncAutoSelection()
        {
            if (!_canPublish("auto-selection")) return;
            var module = _owner();
            if (module == null) return;
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "auto-selection",
                autoPick = module.AutoPickEnabled, autoBan = module.AutoBanEnabled,
                pickId = module.AutoPickChampionId, banId = module.AutoBanChampionId,
                paused = module.AutoSelectTemporarilyDisabled,
                champions = new object[0]
            }));
        }

        internal void StartChampionCatalog()
        {
            CancelChampionCatalog();
            if (!_canPublish("auto-selection")) return;
            var module = _owner();
            if (module == null) return;
            var source = new CancellationTokenSource();
            _championCancellation = source;
            ReadChampionCatalogAsync(module, source, _championGeneration);
        }

        private async void ReadChampionCatalogAsync(LeagueEfficiencyModule module,
            CancellationTokenSource source, int generation)
        {
            try
            {
                var champions = await module.LoadChampionsAsync(source.Token);
                if (!ChampionCurrent(module, source, generation)) return;
                _publish(new JavaScriptSerializer().Serialize(new
                {
                    type = "auto-selection-catalog",
                    champions = (champions ?? new LeagueProfileChampionOption[0])
                        .Where(item => item != null && item.Id > 0 && item.Id <= 10000)
                        .Select(item => new { id = item.Id, name = item.Name }).ToArray()
                }));
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AppLog.Info("Unified auto-select champion directory unavailable: " + exception.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_championCancellation, source)) _championCancellation = null;
                source.Dispose();
            }
        }

        private bool ChampionCurrent(LeagueEfficiencyModule module, CancellationTokenSource source,
            int generation)
        {
            return _canPublish("auto-selection") && !source.IsCancellationRequested &&
                generation == _championGeneration && ReferenceEquals(source, _championCancellation) &&
                ReferenceEquals(module, _owner());
        }

        internal void CancelChampionCatalog()
        {
            _championGeneration++;
            var source = _championCancellation;
            _championCancellation = null;
            if (source != null && !source.IsCancellationRequested) source.Cancel();
        }

        internal void ClearProfileReview()
        {
            _profileReviewActive = false;
            _profileBaseline = null;
            var previous = _profileReadCancellation;
            _profileReadCancellation = null;
            previous?.Cancel();
        }

        internal async void ReadProfiles()
        {
            ClearProfileReview();
            if (!_canPublish("auto-selection")) return;
            var module = _owner();
            if (module == null)
            {
                PostProfileResult(false, false, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionFailed));
                return;
            }
            var source = new CancellationTokenSource();
            _profileReadCancellation = source;
            try
            {
                try { await LeagueAutoSelectGroupCatalog.TryRefreshAsync(source.Token); }
                catch (OperationCanceledException) when (source.IsCancellationRequested) { return; }
                catch (Exception exception)
                { AppLog.Info("Auto-select group directory unavailable: " + exception.GetType().Name); }
                if (source.IsCancellationRequested || !ReferenceEquals(_profileReadCancellation, source) ||
                    !_canPublish("auto-selection") || !ReferenceEquals(module, _owner())) return;
                var baseline = module.AutoSelectProfilesJson;
                var profiles = LeagueAutoSelectProfiles.Parse(baseline);
                if (!string.IsNullOrWhiteSpace(baseline))
                {
                    var raw = new JavaScriptSerializer { MaxJsonLength = LeagueAutoSelectProfiles.MaxSerializedLength }
                        .DeserializeObject(baseline) as object[];
                    if (raw == null || raw.Length != profiles.Count)
                        throw new ArgumentException("Existing selection profiles are not readable.");
                }
                _profileBaseline = baseline;
                _profileReviewActive = true;
                PublishProfiles(module, profiles, false);
            }
            catch (Exception exception)
            {
                AppLog.Info("Advanced selection profile read rejected: " + exception.GetType().Name);
                if (ReferenceEquals(_profileReadCancellation, source))
                {
                    _profileReviewActive = false;
                    PostProfileResult(false, false, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionFailed));
                }
            }
            finally
            {
                if (ReferenceEquals(_profileReadCancellation, source)) _profileReadCancellation = null;
                source.Dispose();
            }
        }

        private void PublishProfiles(LeagueEfficiencyModule module, IEnumerable<LeagueAutoSelectProfile> profiles, bool imported)
        {
            if (!_canPublish("auto-selection")) return;
            var keys = new[] { LeagueEfficiencyUiTextKeys.ProfileModeDefault, LeagueEfficiencyUiTextKeys.ProfileModeRift,
                LeagueEfficiencyUiTextKeys.ProfileModeAram, LeagueEfficiencyUiTextKeys.ProfileModeMayhem,
                LeagueEfficiencyUiTextKeys.ProfileModeRanked, LeagueEfficiencyUiTextKeys.ProfileModeNormal,
                LeagueEfficiencyUiTextKeys.ProfileModeCherry, LeagueEfficiencyUiTextKeys.ProfileModeUrf,
                LeagueEfficiencyUiTextKeys.ProfileModeOneForAll, LeagueEfficiencyUiTextKeys.ProfileModeUltbook,
                LeagueEfficiencyUiTextKeys.ProfileModeBot, LeagueEfficiencyUiTextKeys.ProfileModeCustom };
            var modes = LeagueAutoSelectProfiles.Modes.Select((id, index) =>
                Tuple.Create(id, LeagueEfficiencyText.Get(_ui, keys[index])))
                .Concat(LeagueAutoSelectGroupCatalog.RemoteGroups).GroupBy(x => x.Item1).Select(g => g.First());
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "selection-profiles", profiles = profiles.ToArray(), imported,
                modes = modes.Select(m => new
                {
                    id = m.Item1, label = m.Item2,
                    roles = m.Item1 == "rift" || m.Item1 == "ranked" || m.Item1 == "custom" ||
                        LeagueAutoSelectGroupCatalog.SupportsRoles(m.Item1),
                    bench = m.Item1 == "default" || m.Item1 == "aram" || m.Item1 == "mayhem" ||
                        LeagueAutoSelectGroupCatalog.SupportsBench(m.Item1),
                    noBan = LeagueAutoSelectGroupCatalog.SpecialAllowed(m.Item1, module.AutoSelectServerId, false, -1),
                    bravery = LeagueAutoSelectGroupCatalog.SpecialAllowed(m.Item1, module.AutoSelectServerId, true, -3)
                }).ToArray()
            }));
        }

        internal static string ValidateProfileDraft(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > LeagueAutoSelectProfiles.MaxSerializedLength)
                throw new ArgumentException("Invalid profile draft.");
            var raw = new JavaScriptSerializer { MaxJsonLength = LeagueAutoSelectProfiles.MaxSerializedLength }
                .DeserializeObject(json) as object[];
            var parsed = LeagueAutoSelectProfiles.Parse(json);
            if (raw == null || raw.Length != parsed.Count)
                throw new ArgumentException("Invalid profile draft.");
            var properties = typeof(LeagueAutoSelectProfile).GetProperties();
            foreach (var item in raw)
            {
                var fields = item as Dictionary<string, object>;
                if (fields == null || fields.Count != properties.Length)
                    throw new ArgumentException("Invalid profile fields.");
                foreach (var property in properties)
                {
                    if (!fields.TryGetValue(property.Name, out var value) || value == null)
                        throw new ArgumentException("Missing profile field.");
                    if (property.PropertyType == typeof(List<int>))
                    {
                        if (!(value is object[] list) || list.Any(x => !(x is int)))
                            throw new ArgumentException("Invalid priority list.");
                    }
                    else if (value.GetType() != property.PropertyType)
                        throw new ArgumentException("Invalid profile field type.");
                }
            }
            return LeagueAutoSelectProfiles.Serialize(parsed);
        }

        internal void EditProfiles(string action, string json)
        {
            if (!_canPublish("auto-selection")) return;
            var module = _owner();
            if (module == null) return;
            try
            {
                if (!_profileReviewActive || !string.Equals(_profileBaseline, module.AutoSelectProfilesJson, StringComparison.Ordinal))
                    throw new InvalidOperationException("Profile settings changed during review.");
                var canonical = ValidateProfileDraft(json);
                var profiles = LeagueAutoSelectProfiles.Parse(canonical);
                if (action == "import")
                {
                    var incoming = LeagueAkariAutoSelectTransfer.Import(Clipboard.GetText(), profiles);
                    PublishProfiles(module, incoming, true);
                    return;
                }
                if (action == "export")
                {
                    Clipboard.SetText(LeagueAkariAutoSelectTransfer.Export(profiles));
                    PostProfileResult(true, false, LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.AdvancedExportReady));
                    return;
                }
                if (action != "save") return;
                module.UpdateAutoSelectProfiles(canonical);
                ClearProfileReview();
                PostProfileResult(true, true, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionSaved));
            }
            catch (Exception exception)
            {
                AppLog.Info("Advanced selection profile operation rejected: " + exception.GetType().Name);
                PostProfileResult(false, false, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionFailed));
            }
        }

        private void PostProfileResult(bool ok, bool saved, string message)
        {
            if (_canPublish("auto-selection"))
                _publish(new JavaScriptSerializer().Serialize(new { type = "selection-profiles-result", ok, saved, message }));
        }

        internal void ApplyAutoSelection(string json)
        {
            if (!_canPublish("auto-selection")) return;
            UnifiedAutoSelectionChange input;
            if (!UnifiedWorkspaceSettingsContract.TryParseAutoSelection(json, out input))
            { PostSelectionResult(false, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionInvalid)); return; }
            var module = _owner();
            if (module == null) return;
            try
            {
                module.UpdateAutoSelectSettings(input.AutoPick, input.PickId, input.AutoBan, input.BanId);
                PostSelectionResult(true, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionSaved));
            }
            catch (ArgumentException)
            {
                PostSelectionResult(false, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionMissingChampion));
            }
            catch (Exception exception)
            {
                AppLog.Error("Unified auto-select settings save failed", exception);
                PostSelectionResult(false, UiTextRuntime.Text(UiTextKeys.UnifiedSelectionFailed));
            }
        }

        internal void ApplySelectionPause(string value)
        {
            if (!_canPublish("auto-selection") || (value != "true" && value != "false")) return;
            var module = _owner();
            if (module == null) return;
            try { module.UpdateAutoSelectTemporaryPause(value == "true"); SyncAutoSelection(); }
            catch (Exception exception) { AppLog.Error("Unified auto-select pause failed", exception); }
        }

        private void PostSelectionResult(bool ok, string message)
        {
            if (_canPublish("auto-selection"))
                _publish(new JavaScriptSerializer().Serialize(new { type = "selection-result", ok, message }));
        }

        internal void SyncMatchmaking()
        {
            if (!_canPublish("matchmaking-settings")) return;
            var module = _owner();
            if (module == null) return;
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "matchmaking-settings",
                autoSearch = module.AutoMatchmakingEnabled,
                autoAccept = module.AutoAcceptEnabled,
                readyReminder = module.ReadyReminderEnabled,
                minParty = module.AutoMatchmakingMinPartySize,
                queueDelayMs = module.AutoMatchmakingStartDelayMs,
                acceptDelayMs = module.AutoAcceptDelayMs,
                stopPolicy = module.AutoMatchmakingStopPolicy,
                stopAfterMs = module.AutoMatchmakingStopAfterMs,
                waitForInvitees = module.AutoMatchmakingWaitForInvitees,
                roomNotices = module.AutoMatchmakingRoomNotices,
                policies = new[]
                {
                    new { value = LeagueMatchmakingStopPolicyCodec.Never, label = UiTextRuntime.Text(UiTextKeys.UnifiedMatchmakingStopNever) },
                    new { value = LeagueMatchmakingStopPolicyCodec.Fixed, label = UiTextRuntime.Text(UiTextKeys.UnifiedMatchmakingStopFixed) },
                    new { value = LeagueMatchmakingStopPolicyCodec.Estimated, label = UiTextRuntime.Text(UiTextKeys.UnifiedMatchmakingStopEstimated) }
                }
            }));
        }

        internal void ApplyMatchmaking(string request)
        {
            if (!_canPublish("matchmaking-settings")) return;
            var module = _owner();
            if (module == null) return;
            UnifiedMatchmakingChange setting;
            if (!UnifiedWorkspaceSettingsContract.TryParseMatchmaking(request, out setting))
            { PostMatchmakingResult(false, UiTextRuntime.Text(UiTextKeys.UnifiedMatchmakingInvalid)); return; }
            try
            {
                module.UpdateMatchmakingSettings(setting.AutoSearch, setting.AutoAccept,
                    setting.MinParty, setting.QueueDelayMs, setting.AcceptDelayMs,
                    setting.StopPolicy, setting.StopAfterMs,
                    setting.WaitForInvitees, setting.RoomNotices, setting.ReadyReminder);
                SyncMatchmaking();
                PostMatchmakingResult(true, UiTextRuntime.Text(UiTextKeys.UnifiedMatchmakingSaved));
            }
            catch (Exception exception)
            {
                AppLog.Error("Unified matchmaking settings save failed", exception);
                PostMatchmakingResult(false, UiTextRuntime.Text(UiTextKeys.UnifiedMatchmakingFailed));
            }
        }

        private void PostMatchmakingResult(bool ok, string message)
        {
            if (_canPublish("matchmaking-settings"))
                _publish(new JavaScriptSerializer().Serialize(new { type = "matchmaking-result", ok, message }));
        }

        internal static void ValidateForSmokeTest()
        {
            var sample = LeagueAutoSelectProfiles.Serialize(new[] { new LeagueAutoSelectProfile { Picks = new List<int> { 22, 51 } } });
            if (ValidateProfileDraft(sample) != sample || ValidateProfileDraft("[]") != "[]")
                throw new InvalidOperationException("Advanced selection profile round trip failed.");
            foreach (var invalid in new[] { "{}", "null", "[{}]", "[{} , {}]", "[{\"Mode\":\"invalid\"}]", "[{\"Picks\":[22,22]}]", sample.Replace("\"PickEnabled\":true", "\"PickEnabled\":\"true\"") })
            {
                var rejected = false;
                try { ValidateProfileDraft(invalid); }
                catch (ArgumentException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("Invalid selection profile was accepted.");
            }
            var posts = 0;
            var adapter = new UnifiedWorkspaceAutomationAdapter(
                delegate(string route) { return route == "auto-selection"; },
                delegate { posts++; }, () => null, UiTextCatalog.Load());
            adapter.SyncPostgame();
            adapter.SyncMatchmaking();
            adapter.StartChampionCatalog();
            adapter.CancelChampionCatalog();
            if (posts != 0 || adapter._championGeneration != 2)
                throw new InvalidOperationException("Automation adapter route or cancel isolation failed.");
        }
    }
}
