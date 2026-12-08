using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FACM.Performance;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueAutoApplyDecision
    {
        public bool ShouldExecute { get; set; }
        public string Fingerprint { get; set; }
        public string Reason { get; set; }
    }

    /// <summary>
    /// Pure state machine: no HTTP, disk, WinForms or timers. It turns repeated observations into
    /// at-most-once decisions after the same actionable context has stayed stable long enough.
    /// </summary>
    internal sealed class LeagueAutoApplyCoordinator
    {
        internal static readonly TimeSpan DefaultStabilityWindow = TimeSpan.FromMilliseconds(1500);
        private readonly TimeSpan _stabilityWindow;
        private TimeSpan _pendingWindow;
        internal const int MinimumDelayMs = 1000;
        internal const int MaximumDelayMs = 15000;
        internal static int NormalizeDelay(int value) => Math.Max(MinimumDelayMs, Math.Min(MaximumDelayMs, value));
        private string _pendingFingerprint;
        private DateTime _pendingSinceUtc = DateTime.MinValue;
        private string _attemptedFingerprint;

        public LeagueAutoApplyCoordinator()
            : this(DefaultStabilityWindow)
        {
        }

        internal LeagueAutoApplyCoordinator(TimeSpan stabilityWindow)
        {
            _stabilityWindow = stabilityWindow < TimeSpan.Zero ? TimeSpan.Zero : stabilityWindow;
        }

        public LeagueAutoApplyDecision Observe(
            LeagueBuildAdvisorSnapshot snapshot,
            bool enabled,
            DateTime utcNow, TimeSpan? configuredWindow = null)
        {
            var window = configuredWindow ?? _stabilityWindow;
            if (!enabled)
            {
                ClearPending();
                return No("disabled");
            }

            var fingerprint = BuildFingerprint(snapshot);
            if (string.IsNullOrWhiteSpace(fingerprint))
            {
                ClearPending();
                return No("not-actionable");
            }

            if (string.Equals(_attemptedFingerprint, fingerprint, StringComparison.Ordinal))
                return No("already-attempted", fingerprint);

            if (!string.Equals(_pendingFingerprint, fingerprint, StringComparison.Ordinal) ||
                _pendingWindow != window || utcNow < _pendingSinceUtc)
            {
                ClearPending();
                if (!FitsWindow(snapshot, utcNow, window)) return No("selection-closed", fingerprint);
                _pendingFingerprint = fingerprint;
                _pendingSinceUtc = utcNow;
                _pendingWindow = window;
                return No("stabilizing", fingerprint);
            }

            var remaining = window - (utcNow - _pendingSinceUtc);
            if (!FitsWindow(snapshot, utcNow, remaining))
            {
                ClearPending();
                return No("selection-closed", fingerprint);
            }
            if (remaining > TimeSpan.Zero) return No("stabilizing", fingerprint);

            _attemptedFingerprint = fingerprint;
            ClearPending();
            return new LeagueAutoApplyDecision
            {
                ShouldExecute = true,
                Fingerprint = fingerprint,
                Reason = "stable"
            };
        }

        public void CancelPending()
        {
            ClearPending();
        }

        public void ReleaseAttempt(string fingerprint)
        {
            if (!string.IsNullOrWhiteSpace(fingerprint) &&
                string.Equals(_attemptedFingerprint, fingerprint, StringComparison.Ordinal))
                _attemptedFingerprint = null;
        }

        internal static bool FitsWindow(LeagueBuildAdvisorSnapshot snapshot, DateTime now, TimeSpan remaining)
        {
            if (snapshot == null || string.Equals(snapshot.TimerPhase, "GAME_STARTING", StringComparison.OrdinalIgnoreCase)) return false;
            if (!snapshot.LoadoutDeadlineUtcMs.HasValue) return true;
            var nowMs = new DateTimeOffset(now.ToUniversalTime()).ToUnixTimeMilliseconds();
            return snapshot.LoadoutDeadlineUtcMs.Value - nowMs >
                Math.Max(0, remaining.TotalMilliseconds) + LeagueAutoSelectContext.PhaseWriteReserveMs;
        }

        internal static string BuildFingerprint(LeagueBuildAdvisorSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.Connected ||
                snapshot.Activity != LeagueActivityLevel.ChampSelect ||
                snapshot.ChampionId <= 0 || snapshot.Recommendation == null ||
                !string.Equals(snapshot.Status, "ready", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(snapshot.Mode) ||
                string.IsNullOrWhiteSpace(snapshot.Position) ||
                string.IsNullOrWhiteSpace(snapshot.Version))
                return null;

            var recommendation = new StringBuilder();
            foreach (var row in snapshot.Recommendation.Rows
                .Where(item => item != null)
                .OrderBy(item => item.Category ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                recommendation.Append('|');
                recommendation.Append(row.Category ?? string.Empty);
                recommendation.Append('=');
                recommendation.Append(row.Recommendation ?? string.Empty);
            }

            return snapshot.GameId.ToString(CultureInfo.InvariantCulture) + ":" +
                   (snapshot.SelectionId ?? string.Empty).Length + ":" + (snapshot.SelectionId ?? string.Empty) + ":" +
                   snapshot.ChampionId.ToString(CultureInfo.InvariantCulture) + ":" +
                   snapshot.QueueId.ToString(CultureInfo.InvariantCulture) + ":" +
                   (snapshot.QueueType ?? string.Empty) + ":" +
                   (snapshot.Mode ?? string.Empty).Trim().ToLowerInvariant() + ":" +
                   (snapshot.Position ?? string.Empty).Trim().ToLowerInvariant() + ":" +
                   (snapshot.Version ?? string.Empty).Trim() + recommendation;
        }

        private static LeagueAutoApplyDecision No(string reason, string fingerprint = null)
        {
            return new LeagueAutoApplyDecision
            {
                ShouldExecute = false,
                Fingerprint = fingerprint,
                Reason = reason
            };
        }

        private void ClearPending()
        {
            _pendingFingerprint = null;
            _pendingSinceUtc = DateTime.MinValue;
        }
    }

    internal sealed class LeagueAutoApplyAttemptResult
    {
        public string Status { get; set; }
        public string BuildStatus { get; set; }
        public string ItemSetStatus { get; set; }

        internal static LeagueAutoApplyAttemptResult Aggregate(
            bool buildExpected,
            LeagueBuildApplyResult build,
            bool itemSetExpected,
            LeagueItemSetWriteResult itemSet)
        {
            var result = new LeagueAutoApplyAttemptResult
            {
                BuildStatus = build == null ? (buildExpected ? "failed" : "not-available") : build.Status,
                ItemSetStatus = itemSet == null ? (itemSetExpected ? "failed" : "not-available") : itemSet.Status
            };

            var expected = (buildExpected ? 1 : 0) + (itemSetExpected ? 1 : 0);
            if (expected == 0)
            {
                result.Status = "failed";
                return result;
            }

            var buildComplete = !buildExpected ||
                (build != null && string.Equals(build.Status, "success", StringComparison.OrdinalIgnoreCase));
            var itemSetComplete = !itemSetExpected || (itemSet != null && itemSet.Succeeded);
            var anySucceeded = (build != null && build.AnyApplied) || (itemSet != null && itemSet.Succeeded);

            if (buildComplete && itemSetComplete)
                result.Status = "success";
            else if (anySucceeded)
                result.Status = "partial";
            else
                result.Status = "failed";
            return result;
        }
    }

    internal interface ILeagueAutoApplyExecutor : IDisposable
    {
        Task<LeagueAutoApplyAttemptResult> ExecuteAsync(
            LeagueBuildAdvisorSnapshot snapshot,
            CancellationToken cancellationToken);
    }

    /// <summary>
    /// One stable-context transaction. It uses one structured OP.GG payload for both Gate 2 and
    /// Gate 3 plan parsers, then delegates all writes to their already-hardened apply services.
    /// </summary>
    internal sealed class LeagueAutoApplyExecutor : ILeagueAutoApplyExecutor
    {
        private readonly LeagueBuildApplyService _buildApply;
        private readonly LeagueItemSetService _itemSet;
        private readonly IOpggBuildApi _opgg;
        private readonly bool _ownsOpgg;

        public LeagueAutoApplyExecutor(
            LeagueBuildApplyService buildApply,
            LeagueItemSetService itemSet)
            : this(buildApply, itemSet, new OpggBuildApiClient(), true)
        {
        }

        internal LeagueAutoApplyExecutor(
            LeagueBuildApplyService buildApply,
            LeagueItemSetService itemSet,
            IOpggBuildApi opgg,
            bool ownsOpgg = false)
        {
            _buildApply = buildApply ?? throw new ArgumentNullException(nameof(buildApply));
            _itemSet = itemSet ?? throw new ArgumentNullException(nameof(itemSet));
            _opgg = opgg ?? throw new ArgumentNullException(nameof(opgg));
            _ownsOpgg = ownsOpgg;
        }

        public async Task<LeagueAutoApplyAttemptResult> ExecuteAsync(
            LeagueBuildAdvisorSnapshot snapshot,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(LeagueAutoApplyCoordinator.BuildFingerprint(snapshot)))
                return LeagueAutoApplyAttemptResult.Aggregate(false, null, false, null);

            byte[] bytes;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var path = LeagueBuildAdvisorDataService.BuildPath(
                    snapshot.ChampionId,
                    snapshot.Mode,
                    snapshot.Position,
                    snapshot.Version);
                bytes = await _opgg.TryGetBytesAsync(path, timeout.Token).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes == null || bytes.Length == 0)
                return LeagueAutoApplyAttemptResult.Aggregate(true, null, true, null);

            var buildPlan = DecorateBuildPlan(_buildApply.ParsePlan(bytes), snapshot);
            var itemSetPlan = DecorateItemSetPlan(_itemSet.ParsePlan(bytes), snapshot);
            var buildExpected = buildPlan != null && (buildPlan.HasRunes || buildPlan.HasSpells);
            var itemSetExpected = itemSetPlan != null && itemSetPlan.HasItems;

            LeagueBuildApplyResult buildResult = null;
            LeagueItemSetWriteResult itemSetResult = null;

            if (buildExpected)
            {
                buildResult = await _buildApply.ApplyAsync(buildPlan, cancellationToken).ConfigureAwait(false);
                // A blocked Gate 2 recheck means the Champ Select context drifted. Do not proceed to disk.
                if (buildResult != null && (buildResult.BlockReason != null ||
                    string.Equals(buildResult.Status, "blocked", StringComparison.OrdinalIgnoreCase)))
                    return LeagueAutoApplyAttemptResult.Aggregate(true, buildResult, itemSetExpected, null);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (itemSetExpected)
                itemSetResult = await _itemSet.ApplyAsync(itemSetPlan, cancellationToken).ConfigureAwait(false);

            return LeagueAutoApplyAttemptResult.Aggregate(
                buildExpected,
                buildResult,
                itemSetExpected,
                itemSetResult);
        }

        public void Dispose()
        {
            if (_ownsOpgg)
            {
                var disposable = _opgg as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private static LeagueBuildApplyPlan DecorateBuildPlan(
            LeagueBuildApplyPlan plan,
            LeagueBuildAdvisorSnapshot snapshot)
        {
            if (plan == null || snapshot == null) return null;
            plan.ChampionId = snapshot.ChampionId;
            plan.ChampionName = snapshot.ChampionName;
            plan.QueueId = snapshot.QueueId;
            plan.QueueType = snapshot.QueueType;
            plan.GameId = snapshot.GameId;
            plan.SelectionId = snapshot.SelectionId;
            plan.Mode = snapshot.Mode;
            plan.Position = snapshot.Position;
            plan.Version = snapshot.Version;
            return plan;
        }

        private static LeagueItemSetPlan DecorateItemSetPlan(
            LeagueItemSetPlan plan,
            LeagueBuildAdvisorSnapshot snapshot)
        {
            if (plan == null || snapshot == null) return null;
            plan.ChampionId = snapshot.ChampionId;
            plan.ChampionName = snapshot.ChampionName;
            plan.QueueId = snapshot.QueueId;
            plan.Mode = snapshot.Mode;
            plan.Position = snapshot.Position;
            plan.Version = snapshot.Version;
            plan.GameId = snapshot.GameId;
            plan.SelectionId = snapshot.SelectionId;
            plan.Uid = BuildItemSetUid(plan);
            plan.Title = BuildItemSetTitle(plan);
            return plan;
        }

        private static string BuildItemSetUid(LeagueItemSetPlan plan)
        {
            return LeagueItemSetService.FilePrefix +
                   plan.ChampionId.ToString(CultureInfo.InvariantCulture) + "-" +
                   SafeSegment(plan.Mode) + "-global-all-" +
                   SafeSegment(plan.Position) + "-" +
                   SafeSegment(plan.Version);
        }

        private static string BuildItemSetTitle(LeagueItemSetPlan plan)
        {
            var champion = string.IsNullOrWhiteSpace(plan.ChampionName)
                ? "#" + plan.ChampionId.ToString(CultureInfo.InvariantCulture)
                : plan.ChampionName.Trim();
            var title = "[OP.GG] " + champion;
            if (!string.IsNullOrWhiteSpace(plan.Mode)) title += " - " + plan.Mode.Trim();
            if (!string.IsNullOrWhiteSpace(plan.Position) &&
                !string.Equals(plan.Position, "none", StringComparison.OrdinalIgnoreCase))
                title += " - " + plan.Position.Trim();
            return title.Length <= 100 ? title : title.Substring(0, 100);
        }

        private static string SafeSegment(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "_";
            var input = value.Trim();
            var output = new StringBuilder(input.Length);
            foreach (var ch in input)
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                    (ch >= '0' && ch <= '9') || ch == '-' || ch == '_' || ch == '.')
                    output.Append(ch);
                else
                    output.Append('_');
            }
            return output.Length == 0 ? "_" : output.ToString();
        }
    }

    internal sealed class LeagueAutoApplyStatusChangedEventArgs : EventArgs
    {
        public LeagueAutoApplyStatusChangedEventArgs(string status, string fingerprint)
        {
            Status = status ?? string.Empty;
            Fingerprint = fingerprint;
        }

        public string Status { get; private set; }
        public string Fingerprint { get; private set; }
    }

    internal static class LeagueAutoApplyStatusDispatcher
    {
        internal static int DispatchSafely(
            object sender,
            EventHandler<LeagueAutoApplyStatusChangedEventArgs> handler,
            string status,
            string fingerprint)
        {
            if (handler == null) return 0;

            var failures = 0;
            foreach (var entry in handler.GetInvocationList())
            {
                var subscriber = entry as EventHandler<LeagueAutoApplyStatusChangedEventArgs>;
                if (subscriber == null) continue;
                try
                {
                    subscriber(sender, new LeagueAutoApplyStatusChangedEventArgs(status, fingerprint));
                }
                catch (Exception exception)
                {
                    failures++;
                    AppLog.Info(
                        "League auto apply status subscriber failed; handler=" + Describe(subscriber) +
                        "; error=" + exception.GetType().Name + ": " + exception.Message);
                }
            }
            return failures;
        }

        private static string Describe(Delegate subscriber)
        {
            if (subscriber == null || subscriber.Method == null) return "unknown";
            var type = subscriber.Method.DeclaringType;
            return (type == null ? "unknown" : type.Name) + "." + subscriber.Method.Name;
        }
    }

    /// <summary>
    /// Lifecycle owner for the optional background observation loop. Disabled means no League/OP.GG
    /// polling at all. When enabled, it reuses the existing global gameflow/performance phase signal:
    /// outside Champ Select this Gate does not issue its own advisor/OP.GG observation requests.
    /// </summary>
    internal sealed class LeagueAutoApplyController : IDisposable
    {
        internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

        private readonly object _sync = new object();
        private readonly AppSettings _settings;
        private readonly PerformanceBudgetProvider _budgets;
        private readonly LeagueBuildAdvisorDataService _readService;
        private readonly ILeagueAutoApplyExecutor _executor;
        private readonly LeagueAutoApplyCoordinator _coordinator;
        private readonly LeagueChampionSpellPresetCoordinator _presetCoordinator = new LeagueChampionSpellPresetCoordinator();
        private readonly LeagueLiveDataService _presetLive;
        private readonly LeagueBuildApplyService _presetApply;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private Task _loopTask;
        private CancellationTokenSource _activeApply;
        private bool _disposed;
        private string _lastStatus;

        public LeagueAutoApplyController(
            AppSettings settings,
            PerformanceBudgetProvider budgets,
            LeagueBuildAdvisorDataService readService,
            LeagueBuildApplyService buildApply,
            LeagueItemSetService itemSet)
            : this(settings, budgets, readService, new LeagueAutoApplyExecutor(buildApply, itemSet), new LeagueAutoApplyCoordinator())
        {
        }

        internal LeagueAutoApplyController(
            AppSettings settings,
            PerformanceBudgetProvider budgets,
            LeagueBuildAdvisorDataService readService,
            ILeagueAutoApplyExecutor executor,
            LeagueAutoApplyCoordinator coordinator,
            LeagueLiveDataService presetLive = null,
            LeagueBuildApplyService presetApply = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _budgets = budgets ?? throw new ArgumentNullException(nameof(budgets));
            _readService = readService ?? throw new ArgumentNullException(nameof(readService));
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
            _presetLive = presetLive;
            _presetApply = presetApply;
            _lastStatus = settings.LeagueAutoApplyRecommended ? "waiting" : "disabled";
            _lastSavedLoadout = LeagueAutomationPresets.Read(settings) & (LeagueAutomation.Recommend | LeagueAutomation.Loadout);
            AppSettings.Saved += HandleAutomationPresetSaved;
        }

        public event EventHandler<LeagueAutoApplyStatusChangedEventArgs> StatusChanged;

        public bool Enabled
        {
            get { return _settings.LeagueAutoApplyRecommended; }
        }

        internal bool PresetsEnabled { get { return _settings.LeagueChampionSpellPresetsEnabled; } }
        private bool RecommendationCanRun => Enabled && _settings.AutomationCanRun(LeagueAutomation.Recommend);
        private bool PresetsCanRun => PresetsEnabled && _settings.AutomationCanRun(LeagueAutomation.Loadout);

        private void HandleAutomationPresetSaved(AppSettings settings)
        {
            if (!ReferenceEquals(settings, _settings)) return;
            var current = LeagueAutomationPresets.Read(settings) & (LeagueAutomation.Recommend | LeagueAutomation.Loadout);
            if (current == _lastSavedLoadout) return;
            _lastSavedLoadout = current;
            _coordinator.CancelPending();
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            Publish(Enabled || PresetsEnabled ? "waiting" : "disabled", null);
        }

        private LeagueAutomation _lastSavedLoadout;
        internal int LoadoutDelayMs => LeagueAutoApplyCoordinator.NormalizeDelay(_settings.LeagueAutoLoadoutDelayMs);

        internal void SetLoadoutDelayMs(int value)
        {
            ThrowIfDisposed();
            value = LeagueAutoApplyCoordinator.NormalizeDelay(value);
            if (value == LoadoutDelayMs) return;
            lock (_sync)
            {
                var previous = _settings.LeagueAutoLoadoutDelayMs;
                _settings.LeagueAutoLoadoutDelayMs = value;
                if (!_settings.TrySave())
                {
                    _settings.LeagueAutoLoadoutDelayMs = previous;
                    throw new InvalidOperationException("Loadout timing persistence failed.");
                }
            }
            // Active writes keep their existing transaction fences. The next observation
            // restarts only a pending stability window, never an already-consumed attempt.
            Publish(LastStatus, null);
        }

        internal LeagueChampionSpellPreset FindPreset(LeagueBuildAdvisorSnapshot snapshot)
        {
            if (snapshot == null) return null;
            var group = LeagueChampionSpellPresets.GroupFor(snapshot.QueueId, snapshot.Mode, snapshot.Position, snapshot.GameMode, snapshot.QueueType);
            return LeagueChampionSpellPresets.Resolve(_settings.LeagueChampionSpellPresets, snapshot.ChampionId, group);
        }

        internal LeagueChampionRunePreset FindRunePreset(LeagueBuildAdvisorSnapshot snapshot)
        {
            if (snapshot == null) return null;
            var group = LeagueChampionSpellPresets.GroupFor(snapshot.QueueId, snapshot.Mode, snapshot.Position, snapshot.GameMode, snapshot.QueueType);
            return LeagueChampionRunePresets.Resolve(_settings.LeagueChampionRunePresets, snapshot.ChampionId, group);
        }

        internal static LeagueBuildApplyPlan MakePresetPlan(LeagueBuildAdvisorSnapshot snapshot,
            LeagueChampionSpellPreset spells, LeagueChampionRunePreset runes)
        {
            if (snapshot == null || (spells == null && runes == null)) return null;
            var group = LeagueChampionSpellPresets.GroupFor(
                snapshot.QueueId, snapshot.Mode, snapshot.Position, snapshot.GameMode, snapshot.QueueType);
            if (string.IsNullOrWhiteSpace(group) ||
                spells != null && !MatchesPresetGroup(spells.Group, group) ||
                runes != null && !MatchesPresetGroup(runes.Group, group))
                return null;
            var plan = new LeagueBuildApplyPlan
            {
                ChampionId = snapshot.ChampionId,
                GameId = snapshot.GameId,
                SelectionId = snapshot.SelectionId,
                QueueId = snapshot.QueueId,
                QueueType = snapshot.QueueType,
                PresetGroup = group,
                Mode = snapshot.Mode,
                Position = snapshot.Position,
                Version = snapshot.Version
            };
            if (spells != null)
            {
                plan.Spell1Id = spells.Spell1Id;
                plan.Spell2Id = spells.Spell2Id;
            }
            if (runes != null)
            {
                plan.PrimaryStyleId = runes.PrimaryStyleId;
                plan.SecondaryStyleId = runes.SecondaryStyleId;
                plan.PresetPerkIds.AddRange(runes.SelectedPerkIds);
            }
            return plan;
        }

        private static bool MatchesPresetGroup(string saved, string current)
        {
            return string.Equals(saved, current, StringComparison.Ordinal) ||
                   current.StartsWith("ranked-", StringComparison.Ordinal) &&
                   string.Equals(saved, "ranked-default", StringComparison.Ordinal);
        }

        internal string ExportAkariChampionPresets()
        {
            return LeagueAkariChampionPresetTransfer.Export(
                ListRunePresets(), ListSpellPresets(), PresetsEnabled);
        }

        internal void ImportAkariChampionPresets(LeagueAkariChampionPresetBundle bundle)
        {
            ThrowIfDisposed();
            if (bundle == null || !bundle.HasRunes && !bundle.HasSpells && !bundle.HasEnabled)
                throw new ArgumentException("Invalid champion preset import.");
            if (bundle.HasEnabled && bundle.Enabled && (_presetLive == null || _presetApply == null))
                throw new InvalidOperationException("Champion preset LCU service is unavailable.");
            var runes = bundle.HasRunes ? LeagueChampionRunePresets.Parse(bundle.Runes) : null;
            var spells = bundle.HasSpells ? LeagueChampionSpellPresets.Parse(bundle.Spells) : null;
            if (bundle.HasRunes && (runes.Count != bundle.RuneCount ||
                    !string.Equals(LeagueChampionRunePresets.Serialize(runes), bundle.Runes, StringComparison.Ordinal)) ||
                bundle.HasSpells && (spells.Count != bundle.SpellCount ||
                    !string.Equals(LeagueChampionSpellPresets.Serialize(spells), bundle.Spells, StringComparison.Ordinal)))
                throw new ArgumentException("Invalid champion preset catalog.");
            var oldRunes = _settings.LeagueChampionRunePresets;
            var oldSpells = _settings.LeagueChampionSpellPresets;
            var oldEnabled = _settings.LeagueChampionSpellPresetsEnabled;
            var oldRecommended = _settings.LeagueAutoApplyRecommended;
            try
            {
                if (bundle.HasRunes) _settings.LeagueChampionRunePresets = bundle.Runes;
                if (bundle.HasSpells) _settings.LeagueChampionSpellPresets = bundle.Spells;
                if (bundle.HasEnabled)
                {
                    _settings.LeagueChampionSpellPresetsEnabled = bundle.Enabled;
                    if (bundle.Enabled) _settings.LeagueAutoApplyRecommended = false;
                }
                _settings.Save();
            }
            catch
            {
                _settings.LeagueChampionRunePresets = oldRunes;
                _settings.LeagueChampionSpellPresets = oldSpells;
                _settings.LeagueChampionSpellPresetsEnabled = oldEnabled;
                _settings.LeagueAutoApplyRecommended = oldRecommended;
                throw;
            }
            lock (_sync) _presetCoordinator.Cancel();
            _coordinator.CancelPending();
            CancelActiveApply();
            if (bundle.HasEnabled)
                Publish(Enabled ? "waiting" : "disabled", null);
        }

        internal IReadOnlyList<LeagueChampionSpellPreset> ListSpellPresets()
        {
            return LeagueChampionSpellPresets.Parse(_settings.LeagueChampionSpellPresets);
        }

        internal void SaveSpellPresetByKey(LeagueChampionSpellPreset preset)
        {
            if (preset == null || !LeagueChampionSpellPresets.ValidGroup(preset.Group))
                throw new ArgumentException("Invalid champion spell preset.");
            _settings.LeagueChampionSpellPresets = LeagueChampionSpellPresets.Upsert(
                _settings.LeagueChampionSpellPresets, preset);
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
        }

        internal void RemoveSpellPresetByKey(int championId, string group)
        {
            if (championId <= 0 || !LeagueChampionSpellPresets.ValidGroup(group))
                throw new ArgumentException("Invalid champion spell preset key.");
            _settings.LeagueChampionSpellPresets = LeagueChampionSpellPresets.Remove(
                _settings.LeagueChampionSpellPresets, championId, group);
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
        }

        internal IReadOnlyList<LeagueChampionRunePreset> ListRunePresets()
        {
            return LeagueChampionRunePresets.Parse(_settings.LeagueChampionRunePresets);
        }

        internal void SaveRunePresetByKey(LeagueChampionRunePreset preset)
        {
            if (preset == null || !LeagueChampionSpellPresets.ValidGroup(preset.Group))
                throw new ArgumentException("Invalid champion rune preset.");
            var updated = LeagueChampionRunePresets.Upsert(_settings.LeagueChampionRunePresets, preset);
            _settings.LeagueChampionRunePresets = updated;
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
        }

        internal void RemoveRunePresetByKey(int championId, string group)
        {
            if (championId <= 0 || !LeagueChampionSpellPresets.ValidGroup(group))
                throw new ArgumentException("Invalid champion rune preset key.");
            _settings.LeagueChampionRunePresets = LeagueChampionRunePresets.Remove(
                _settings.LeagueChampionRunePresets, championId, group);
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
        }

        internal void SaveEditedRunePreset(LeagueBuildAdvisorSnapshot snapshot,
            LeagueChampionRunePreset preset)
        {
            var group = snapshot == null ? null : LeagueChampionSpellPresets.GroupFor(
                snapshot.QueueId, snapshot.Mode, snapshot.Position, snapshot.GameMode, snapshot.QueueType);
            if (preset == null || string.IsNullOrWhiteSpace(group) ||
                snapshot.Activity != LeagueActivityLevel.ChampSelect ||
                preset.ChampionId != snapshot.ChampionId ||
                !string.Equals(preset.Group, group, StringComparison.Ordinal))
                throw new ArgumentException("Rune preset context changed.");

            var updated = LeagueChampionRunePresets.Upsert(_settings.LeagueChampionRunePresets, preset);
            _settings.LeagueChampionRunePresets = updated;
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
            AppLog.Info("League rune preset edited; champion=" + preset.ChampionId + "; group=" + group);
        }

        internal void SavePreset(LeagueBuildAdvisorSnapshot snapshot, LeagueBuildApplyPlan current)
        {
            var group = snapshot == null ? null : LeagueChampionSpellPresets.GroupFor(snapshot.QueueId, snapshot.Mode, snapshot.Position, snapshot.GameMode, snapshot.QueueType);
            if (string.IsNullOrWhiteSpace(group) || current == null || (!current.HasSpells && !current.HasRunes) ||
                current.ChampionId != snapshot.ChampionId || current.QueueId != snapshot.QueueId)
                throw new InvalidOperationException("Champion selection is not available for a loadout preset.");
            var spellValue = current.HasSpells ? LeagueChampionSpellPresets.Upsert(
                _settings.LeagueChampionSpellPresets, new LeagueChampionSpellPreset
                {
                    ChampionId = current.ChampionId, Group = group,
                    Spell1Id = current.Spell1Id, Spell2Id = current.Spell2Id
                }) : _settings.LeagueChampionSpellPresets;
            var runeValue = current.HasRunes ? LeagueChampionRunePresets.Upsert(
                _settings.LeagueChampionRunePresets, new LeagueChampionRunePreset
                {
                    ChampionId = current.ChampionId, Group = group,
                    PrimaryStyleId = current.PrimaryStyleId, SecondaryStyleId = current.SecondaryStyleId,
                    SelectedPerkIds = current.GetSelectedPerkIds()
                }) : _settings.LeagueChampionRunePresets;
            _settings.LeagueChampionSpellPresets = spellValue;
            _settings.LeagueChampionRunePresets = runeValue;
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
            AppLog.Info("League loadout preset saved; champion=" + current.ChampionId + "; group=" + group +
                        "; spells=" + current.HasSpells + "; runes=" + current.HasRunes);
        }

        internal void RemovePreset(LeagueBuildAdvisorSnapshot snapshot)
        {
            if (snapshot == null) return;
            var group = LeagueChampionSpellPresets.GroupFor(snapshot.QueueId, snapshot.Mode, snapshot.Position, snapshot.GameMode, snapshot.QueueType);
            if (string.IsNullOrWhiteSpace(group)) return;
            var existing = FindPreset(snapshot);
            var existingRunes = FindRunePreset(snapshot);
            if (existing == null && existingRunes == null) return;
            if (existing != null)
                _settings.LeagueChampionSpellPresets = LeagueChampionSpellPresets.Remove(
                    _settings.LeagueChampionSpellPresets, snapshot.ChampionId, existing.Group);
            if (existingRunes != null)
                _settings.LeagueChampionRunePresets = LeagueChampionRunePresets.Remove(
                    _settings.LeagueChampionRunePresets, snapshot.ChampionId, existingRunes.Group);
            lock (_sync) _presetCoordinator.Cancel();
            CancelActiveApply();
            _settings.Save();
            AppLog.Info("League loadout preset removed; champion=" + snapshot.ChampionId + "; group=" + group);
        }

        internal void SetPresetsEnabled(bool enabled)
        {
            ThrowIfDisposed();
            if (enabled && (_presetLive == null || _presetApply == null))
                throw new InvalidOperationException("Champion preset LCU service is unavailable.");
            if (_settings.LeagueChampionSpellPresetsEnabled == enabled) return;
            _settings.LeagueChampionSpellPresetsEnabled = enabled;
            if (enabled) _settings.LeagueAutoApplyRecommended = false;
            _settings.Save();
            lock (_sync) _presetCoordinator.Cancel();
            _coordinator.CancelPending();
            CancelActiveApply();
            Publish(Enabled ? "waiting" : "disabled", null);
            AppLog.Info("League spell preset automation=" + (enabled ? "enabled" : "disabled"));
        }

        public string LastStatus
        {
            get { lock (_sync) { return _lastStatus; } }
        }

        public void Start()
        {
            ThrowIfDisposed();
            lock (_sync)
            {
                if (_loopTask != null) return;
                _loopTask = Task.Run(() => LoopAsync(_lifetime.Token));
            }
            Publish(Enabled ? "waiting" : "disabled", null);
        }

        public void SetEnabled(bool enabled)
        {
            ThrowIfDisposed();
            if (_settings.LeagueAutoApplyRecommended == enabled)
            {
                Publish(enabled ? "waiting" : "disabled", null);
                return;
            }

            _settings.LeagueAutoApplyRecommended = enabled;
            if (enabled)
            {
                _settings.LeagueChampionSpellPresetsEnabled = false;
                lock (_sync) _presetCoordinator.Cancel();
                CancelActiveApply();
            }
            _settings.Save();
            if (!enabled)
            {
                _coordinator.CancelPending();
                CancelActiveApply();
                Publish("disabled", null);
            }
            else
            {
                Publish("waiting", null);
            }
        }

        internal async Task RunOneIterationAsync(DateTime utcNow, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (!RecommendationCanRun && !PresetsCanRun)
            {
                _coordinator.Observe(null, false, utcNow);
                lock (_sync) _presetCoordinator.Cancel();
                return;
            }

            if (!ShouldObserveForBudget(_budgets.Current))
            {
                _coordinator.CancelPending();
                lock (_sync) _presetCoordinator.Cancel();
                return;
            }

            if (PresetsCanRun)
            {
                await RunPresetIterationAsync(utcNow, cancellationToken).ConfigureAwait(false);
                return;
            }

            var snapshot = await _readService.RefreshAsync(false, cancellationToken).ConfigureAwait(false);
            if (!RecommendationCanRun)
            {
                _coordinator.Observe(null, false, utcNow);
                return;
            }
            if (!ShouldObserveForBudget(_budgets.Current))
            {
                _coordinator.CancelPending();
                return;
            }

            LeagueAutoApplyDecision decision;
            CancellationTokenSource active;
            lock (_sync)
            {
                if (!RecommendationCanRun || !ShouldObserveForBudget(_budgets.Current)) return;
                decision = _coordinator.Observe(snapshot, true, DateTime.UtcNow,
                    TimeSpan.FromMilliseconds(LoadoutDelayMs));
                if (!decision.ShouldExecute) return;
                active = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
                _activeApply = active;
            }

            try
            {
                Publish("applying", decision.Fingerprint);
                var result = await _executor.ExecuteAsync(snapshot, active.Token).ConfigureAwait(false);
                Publish(result == null ? "failed" : result.Status, decision.Fingerprint);
            }
            catch (OperationCanceledException)
            {
                if (!RecommendationCanRun || !ShouldObserveForBudget(_budgets.Current))
                {
                    _coordinator.ReleaseAttempt(decision.Fingerprint);
                    Publish(RecommendationCanRun ? "waiting" : "disabled", decision.Fingerprint);
                }
                else if (!_lifetime.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    Publish("failed", decision.Fingerprint);
                }
                else
                {
                    throw;
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("League OP.GG auto apply failed", exception);
                Publish("failed", decision.Fingerprint);
            }
            finally
            {
                lock (_sync)
                {
                    if (ReferenceEquals(_activeApply, active)) _activeApply = null;
                }
                active.Dispose();
            }
        }

        private async Task RunPresetIterationAsync(DateTime utcNow, CancellationToken cancellationToken)
        {
            if (_presetLive == null || _presetApply == null) return;
            var snapshot = LeagueChampionSpellPresets.FromLive(
                await _presetLive.RefreshAsync(cancellationToken).ConfigureAwait(false));
            if (!PresetsCanRun || !ShouldObserveForBudget(_budgets.Current))
            {
                lock (_sync) _presetCoordinator.Cancel();
                return;
            }

            var preset = FindPreset(snapshot);
            var runePreset = FindRunePreset(snapshot);
            var plan = MakePresetPlan(snapshot, preset, runePreset);
            LeagueAutoApplyDecision decision;
            CancellationTokenSource active;
            lock (_sync)
            {
                if (!PresetsCanRun || !ShouldObserveForBudget(_budgets.Current)) return;
                decision = _presetCoordinator.Observe(snapshot, plan, true, DateTime.UtcNow,
                    TimeSpan.FromMilliseconds(LoadoutDelayMs));
                if (!decision.ShouldExecute || plan == null) return;
                active = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
                _activeApply = active;
            }
            var trace = Guid.NewGuid().ToString("N").Substring(0, 12);
            var clock = Stopwatch.StartNew();
            try
            {
                plan.TraceId = trace;
                AppLog.Info("League loadout preset apply start; trace=" + trace +
                            "; champion=" + plan.ChampionId +
                            "; spells=" + plan.HasSpells + "; runes=" + plan.HasRunes);
                var result = await _presetApply.ApplyAsync(plan, active.Token).ConfigureAwait(false);
                AppLog.Info("League loadout preset apply finish; trace=" + trace +
                            "; result=" + (result == null ? "failed" : result.Status) +
                            "; spell=" + (result == null ? "unavailable" : result.SpellStatus) +
                            "; rune=" + (result == null ? "unavailable" : result.RuneStatus) +
                            "; ms=" + clock.ElapsedMilliseconds);
            }
            catch (OperationCanceledException)
            {
                AppLog.Info("League loadout preset apply cancelled; trace=" + trace +
                            "; ms=" + clock.ElapsedMilliseconds);
                if (cancellationToken.IsCancellationRequested) throw;
            }
            catch (Exception exception)
            {
                AppLog.Error("League loadout preset apply failed; trace=" + trace, exception);
            }
            finally
            {
                lock (_sync)
                {
                    if (ReferenceEquals(_activeApply, active)) _activeApply = null;
                }
                active.Dispose();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _lifetime.Cancel(); } catch { }
            AppSettings.Saved -= HandleAutomationPresetSaved;
            CancelActiveApply();
            try
            {
                var loop = _loopTask;
                if (loop != null) loop.Wait(TimeSpan.FromSeconds(1));
            }
            catch { }
            _executor.Dispose();
            _lifetime.Dispose();
        }

        internal static bool ShouldObserveForBudget(PerformanceBudget budget)
        {
            return budget != null && string.Equals(budget.Name, "champ-select", StringComparison.OrdinalIgnoreCase);
        }

        private async Task LoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    if ((RecommendationCanRun || PresetsCanRun) && ShouldObserveForBudget(_budgets.Current))
                        await RunOneIterationAsync(DateTime.UtcNow, cancellationToken).ConfigureAwait(false);
                    else
                    {
                        _coordinator.CancelPending();
                        lock (_sync) _presetCoordinator.Cancel();
                    }
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) return;
                }
                catch (Exception exception)
                {
                    AppLog.Error("League OP.GG auto apply observer failed", exception);
                    Publish("failed", null);
                }

                try
                {
                    await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private void CancelActiveApply()
        {
            CancellationTokenSource active;
            lock (_sync) { active = _activeApply; }
            if (active == null) return;
            try { active.Cancel(); } catch { }
        }

        private void Publish(string status, string fingerprint)
        {
            EventHandler<LeagueAutoApplyStatusChangedEventArgs> handler;
            lock (_sync)
            {
                _lastStatus = status ?? string.Empty;
                handler = StatusChanged;
            }
            LeagueAutoApplyStatusDispatcher.DispatchSafely(this, handler, status, fingerprint);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LeagueAutoApplyController));
        }
    }
}
