using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Performance;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueBuildApplyService : IDisposable
    {
        internal const string MySelectionPath = "/lol-champ-select/v1/session/my-selection";
        internal const string PerkInventoryPath = "/lol-perks/v1/inventory";
        internal const string PerkPagesPath = "/lol-perks/v1/pages";
        internal const string PerkCreatePath = "/lol-perks/v1/pages/";
        internal const string PerkCurrentPagePath = "/lol-perks/v1/currentpage";
        internal const int FlashSpellId = 4;
        private const string OwnedRunePagePrefix = "[FACM]";
        private const int RuneSettleDelayMilliseconds = 180;
        private const int SpellStableConfirmationDelayMilliseconds = 180;
        private static readonly int[] SpellVerificationDelaysMilliseconds = { 90, 150, 250, 360, 500 };

        private readonly ILeagueClientApi _client;
        private readonly ILeagueClientWriteApi _writer;
        private readonly LeagueLiveDataService _live;
        private readonly IOpggBuildApi _opgg;
        private readonly bool _ownsOpgg;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
        private readonly SemaphoreSlim _applyGate = new SemaphoreSlim(1, 1);
        private bool _disposed;

        public LeagueBuildApplyService(
            ILeagueClientApi client,
            ILeagueClientWriteApi writer,
            PerformanceBudgetProvider budgets)
            : this(client, writer, budgets, new OpggBuildApiClient(), true)
        {
        }

        internal LeagueBuildApplyService(
            ILeagueClientApi client,
            ILeagueClientWriteApi writer,
            PerformanceBudgetProvider budgets,
            IOpggBuildApi opgg,
            bool ownsOpgg = false)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            if (budgets == null) throw new ArgumentNullException(nameof(budgets));
            _live = new LeagueLiveDataService(client, budgets);
            _opgg = opgg ?? throw new ArgumentNullException(nameof(opgg));
            _ownsOpgg = ownsOpgg;
        }

        /// <summary>
        /// Read-only preparation. This method never calls the LCU write boundary.
        /// It is safe to run only after the user has clicked the apply button, before confirmation.
        /// </summary>
        public async Task<LeagueBuildApplyPlan> PrepareAsync(
            LeagueBuildAdvisorSnapshot snapshot,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (!IsUsableChampSelectSnapshot(snapshot))
            {
                AppLog.Info("League loadout prepare skipped; reason=unusable-champ-select-snapshot");
                return null;
            }

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    var path = LeagueBuildAdvisorDataService.BuildPath(
                        snapshot.ChampionId,
                        snapshot.Mode,
                        snapshot.Position,
                        snapshot.Version);
                    var bytes = await _opgg.TryGetBytesAsync(path, timeout.Token).ConfigureAwait(false);
                    var plan = ParsePlan(bytes);
                    if (plan == null || (!plan.HasSpells && !plan.HasRunes))
                    {
                        AppLog.Info(
                            "League loadout prepare unavailable; champion=" + snapshot.ChampionId +
                            "; mode=" + (snapshot.Mode ?? string.Empty) +
                            "; position=" + (snapshot.Position ?? string.Empty));
                        return null;
                    }

                    plan.ChampionId = snapshot.ChampionId;
                    plan.GameId = snapshot.GameId;
                    plan.SelectionId = snapshot.SelectionId;
                    plan.ChampionName = snapshot.ChampionName;
                    plan.QueueId = snapshot.QueueId;
                    plan.QueueType = snapshot.QueueType;
                    plan.Mode = snapshot.Mode;
                    plan.Position = snapshot.Position;
                    plan.Version = snapshot.Version;
                    plan.SpellPreview = FindRecommendation(snapshot.Recommendation, "summoner-spells");
                    plan.RunePreview = FindRecommendation(snapshot.Recommendation, "runes");
                    AppLog.Info(
                        "League loadout prepared; champion=" + plan.ChampionId +
                        "; queue=" + plan.QueueId +
                        "; runes=" + plan.HasRunes.ToString().ToLowerInvariant() +
                        "; spells=" + plan.HasSpells.ToString().ToLowerInvariant());
                    return plan;
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    AppLog.Info("League loadout prepare unavailable; reason=timeout");
                    return null;
                }
            }
        }

        /// <summary>
        /// Explicit write operation. The caller must have already obtained user confirmation.
        /// Context is re-read immediately before the first write; any phase/champion drift blocks all writes.
        /// Success is reported only after the active rune page / spell selection remains correct after a short
        /// LCU settle window. A 2xx write response by itself is never treated as proof that the client applied it.
        /// </summary>
        public async Task<LeagueBuildApplyResult> ApplyAsync(
            LeagueBuildApplyPlan plan,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            await _applyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = new LeagueBuildApplyResult
                {
                    Status = "failed",
                    RuneStatus = plan.HasRunes ? "not-started" : "not-available",
                    SpellStatus = plan.HasSpells ? "not-started" : "not-available"
                };

                var live = await _live.RefreshAsync(cancellationToken).ConfigureAwait(false);
                result.BlockReason = ContextBlockReason(plan, live, null);
                if (result.BlockReason != null)
                {
                    result.Status = "blocked";
                    LogApplyResult(plan, result);
                    return result;
                }

                var mayhem = LeagueQueueModePolicy.IsAramMayhem(live.QueueId, live.GameMode);
                // Mayhem uses augments instead of ordinary rune pages. Reject unsupported
                // selections at the native write owner, including old UI and direct callers.
                if (plan.HasRunes)
                {
                    if (mayhem) result.RuneStatus = "mode-unavailable";
                    else await ApplyRunesAsync(plan, result, live, cancellationToken).ConfigureAwait(false);
                }
                if (plan.HasSpells && result.BlockReason == null)
                {
                    if (mayhem && (plan.Spell1Id == 3 || plan.Spell2Id == 3))
                        result.SpellStatus = "mode-unavailable";
                    else await ApplySpellsAsync(plan, result, live, cancellationToken).ConfigureAwait(false);
                }

                var allExpectedSucceeded = (!plan.HasRunes || result.RunesApplied) &&
                                           (!plan.HasSpells || result.SpellsApplied);
                if (allExpectedSucceeded && (plan.HasRunes || plan.HasSpells))
                    result.Status = "success";
                else if (result.AnyApplied)
                    result.Status = "partial";
                else
                    result.Status = result.BlockReason == null ? "failed" : "blocked";
                LogApplyResult(plan, result);
                return result;
            }
            finally
            {
                _applyGate.Release();
            }
        }

        /// <summary>
        /// Capture the user's current LCU spell slots for one champion/group preset. This is
        /// read-only and never fetches an external build or changes a rune page.
        /// </summary>
        internal async Task<LeagueRuneCatalog> LoadRuneCatalogAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    var styles = await _client.TryGetBytesAsync(
                        "/lol-game-data/assets/v1/perkstyles.json", timeout.Token).ConfigureAwait(false);
                    var perks = await _client.TryGetBytesAsync(
                        "/lol-game-data/assets/v1/perks.json", timeout.Token).ConfigureAwait(false);
                    return LeagueRuneCatalog.Parse(styles, perks);
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    return null;
                }
                catch (Exception error)
                {
                    AppLog.Info("League rune catalog unavailable: " + error.GetType().Name);
                    return null;
                }
            }
        }

        internal async Task<IReadOnlyList<LeagueRuneOption>> LoadSummonerSpellOptionsAsync(
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    var bytes = await _client.TryGetBytesAsync(
                        "/lol-game-data/assets/v1/summoner-spells.json", timeout.Token).ConfigureAwait(false);
                    return LeagueRuneCatalog.ParseSummonerSpells(bytes);
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    return Array.Empty<LeagueRuneOption>();
                }
                catch (Exception error)
                {
                    AppLog.Info("League spell catalog unavailable: " + error.GetType().Name);
                    return Array.Empty<LeagueRuneOption>();
                }
            }
        }

        internal async Task<IReadOnlyList<LeagueRuneOption>> LoadChampionOptionsAsync(
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    var bytes = await _client.TryGetBytesAsync(
                        "/lol-game-data/assets/v1/champion-summary.json", timeout.Token).ConfigureAwait(false);
                    return LeagueRuneCatalog.ParseChampions(bytes);
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    return Array.Empty<LeagueRuneOption>();
                }
                catch (Exception error)
                {
                    AppLog.Info("League champion catalog unavailable: " + error.GetType().Name);
                    return Array.Empty<LeagueRuneOption>();
                }
            }
        }

        internal async Task<bool> ValidatePresetContextAsync(
            LeagueBuildAdvisorSnapshot expected, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var current = await _live.RefreshAsync(timeout.Token).ConfigureAwait(false);
                return MatchesPresetCaptureContext(expected, current);
            }
        }

        internal async Task<LeagueBuildApplyPlan> CaptureCurrentSpellsAsync(
            LeagueBuildAdvisorSnapshot expected, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (expected == null || !expected.Connected || expected.ChampionId <= 0 ||
                expected.Activity != LeagueActivityLevel.ChampSelect)
                return null;

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var live = await _live.RefreshAsync(timeout.Token).ConfigureAwait(false);
                if (!MatchesPresetCaptureContext(expected, live)) return null;

                var current = ParseObject(await _client.TryGetBytesAsync(MySelectionPath, timeout.Token)
                    .ConfigureAwait(false));
                if (current == null) return null;
                var first = ReadInt(current, "spell1Id");
                var second = ReadInt(current, "spell2Id");
                if (first <= 0 || second <= 0 || first == second) return null;
                return new LeagueBuildApplyPlan
                {
                    ChampionId = expected.ChampionId,
                    GameId = live.GameId,
                    SelectionId = live.SelectionId,
                    QueueId = live.QueueId,
                    QueueType = live.QueueType,
                    Spell1Id = first,
                    Spell2Id = second
                };
            }
        }

        internal async Task<LeagueBuildApplyPlan> CaptureCurrentLoadoutAsync(
            LeagueBuildAdvisorSnapshot expected, CancellationToken cancellationToken)
        {
            var spells = await CaptureCurrentSpellsAsync(expected, cancellationToken).ConfigureAwait(false);
            var runes = await CaptureCurrentRunesAsync(expected, cancellationToken).ConfigureAwait(false);
            if (spells == null && runes == null) return null;

            // Both reads are independent. A final phase/hero recheck prevents saving a mixed
            // loadout after the local player changes champion between the two reads.
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var current = await _live.RefreshAsync(timeout.Token).ConfigureAwait(false);
                if (!MatchesPresetCaptureContext(expected, current)) return null;
            }
            if (spells == null) return runes;
            if (runes != null)
            {
                spells.PrimaryStyleId = runes.PrimaryStyleId;
                spells.SecondaryStyleId = runes.SecondaryStyleId;
                spells.PresetPerkIds.AddRange(runes.PresetPerkIds);
            }
            return spells;
        }

        internal async Task<LeagueBuildApplyPlan> CaptureCurrentRunesAsync(
            LeagueBuildAdvisorSnapshot expected, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (expected == null || !expected.Connected || expected.Activity != LeagueActivityLevel.ChampSelect ||
                expected.ChampionId <= 0) return null;

            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var before = await _live.RefreshAsync(timeout.Token).ConfigureAwait(false);
                if (!MatchesPresetCaptureContext(expected, before)) return null;

                var currentBytes = await _client.TryGetBytesAsync(PerkCurrentPagePath, timeout.Token)
                    .ConfigureAwait(false);
                if (currentBytes == null || currentBytes.Length == 0) return null;
                var currentPage = ParseObject(currentBytes);
                if (currentPage == null || ReadInt(currentPage, "primaryStyleId") <= 0 ||
                    ReadIntArray(ReadValue(currentPage, "selectedPerkIds")).Count != 9)
                {
                    var idText = Encoding.UTF8.GetString(currentBytes).Trim().Trim('"');
                    int pageId;
                    if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out pageId))
                        pageId = ReadInt(currentPage, "id");
                    if (pageId <= 0) return null;
                    var pagesBytes = await _client.TryGetBytesAsync(PerkPagesPath, timeout.Token)
                        .ConfigureAwait(false);
                    currentPage = ParseRunePages(pagesBytes).FirstOrDefault(row => ReadInt(row, "id") == pageId);
                }
                if (currentPage == null) return null;
                var selected = ReadIntArray(ReadValue(currentPage, "selectedPerkIds"));
                var primary = ReadInt(currentPage, "primaryStyleId");
                var secondary = ReadInt(currentPage, "subStyleId");
                if (primary <= 0 || secondary <= 0 || selected.Count != 9 ||
                    selected.Any(id => id <= 0 || id > 100000)) return null;

                var after = await _live.RefreshAsync(timeout.Token).ConfigureAwait(false);
                if (!MatchesPresetCaptureContext(expected, after)) return null;
                var plan = new LeagueBuildApplyPlan
                {
                    ChampionId = expected.ChampionId,
                    GameId = after.GameId,
                    SelectionId = after.SelectionId,
                    QueueId = expected.QueueId,
                    QueueType = expected.QueueType,
                    PrimaryStyleId = primary,
                    SecondaryStyleId = secondary
                };
                plan.PresetPerkIds.AddRange(selected);
                return plan;
            }
        }

        private static bool MatchesPresetCaptureContext(
            LeagueBuildAdvisorSnapshot expected, LeagueLiveSnapshot live)
        {
            if (expected == null || live == null || !live.Connected ||
                live.Activity != LeagueActivityLevel.ChampSelect) return false;
            var local = live.Players.FirstOrDefault(row => row.IsLocalPlayer);
            if (LeagueBuildAdvisorDataService.ResolveChampionId(live, local) != expected.ChampionId ||
                (expected.QueueId > 0 && live.QueueId != expected.QueueId) ||
                (!string.IsNullOrWhiteSpace(expected.QueueType) &&
                 !string.Equals(expected.QueueType, live.QueueType, StringComparison.OrdinalIgnoreCase)) ||
                (expected.GameId > 0 && live.GameId != expected.GameId) ||
                (!string.IsNullOrEmpty(expected.SelectionId) &&
                 !string.Equals(expected.SelectionId, live.SelectionId, StringComparison.Ordinal)))
                return false;
            var expectedGroup = LeagueChampionSpellPresets.GroupFor(
                expected.QueueId, expected.Mode, expected.Position, expected.GameMode, expected.QueueType);
            var actualGroup = LeagueChampionSpellPresets.GroupFor(
                live.QueueId, LeagueBuildAdvisorDataService.ResolveOpggMode(live.QueueId, live.GameMode),
                LeagueBuildAdvisorDataService.ResolveOpggPosition(
                    local == null ? null : local.Position, "ranked"), live.GameMode, live.QueueType);
            return !string.IsNullOrWhiteSpace(expectedGroup) &&
                   string.Equals(expectedGroup, actualGroup, StringComparison.Ordinal);
        }

        internal LeagueBuildApplyPlan ParsePlan(byte[] bytes)
        {
            var root = ParseObject(bytes);
            var data = ReadDictionary(root, "data");
            if (data == null) return null;

            var plan = new LeagueBuildApplyPlan();
            var spells = FirstDictionary(ReadValue(data, "summoner_spells"));
            var spellIds = ReadIntArray(ReadValue(spells, "ids"));
            if (spellIds.Count >= 2)
            {
                plan.Spell1Id = spellIds[0];
                plan.Spell2Id = spellIds[1];
            }

            var rune = FirstDictionary(ReadValue(data, "runes"));
            if (rune == null)
            {
                var page = FirstDictionary(ReadValue(data, "rune_pages"));
                rune = FirstDictionary(ReadValue(page, "builds")) ?? page;
            }
            else
            {
                rune = FirstDictionary(ReadValue(rune, "builds")) ?? rune;
            }

            if (rune != null)
            {
                plan.PrimaryStyleId = ReadInt(rune, "primary_page_id");
                plan.SecondaryStyleId = ReadInt(rune, "secondary_page_id");
                plan.PrimaryRuneIds.AddRange(ReadIntArray(ReadValue(rune, "primary_rune_ids")));
                plan.SecondaryRuneIds.AddRange(ReadIntArray(ReadValue(rune, "secondary_rune_ids")));
                plan.StatModIds.AddRange(ReadIntArray(ReadValue(rune, "stat_mod_ids")));
            }

            return plan;
        }

        internal static void PreserveFlashSlot(
            int oldSpell1Id,
            int oldSpell2Id,
            ref int newSpell1Id,
            ref int newSpell2Id)
        {
            if (newSpell1Id != FlashSpellId && newSpell2Id != FlashSpellId) return;

            if (oldSpell1Id == FlashSpellId && newSpell2Id == FlashSpellId)
            {
                var swap = newSpell1Id;
                newSpell1Id = newSpell2Id;
                newSpell2Id = swap;
            }
            else if (oldSpell2Id == FlashSpellId && newSpell1Id == FlashSpellId)
            {
                var swap = newSpell1Id;
                newSpell1Id = newSpell2Id;
                newSpell2Id = swap;
            }
        }

        // Fresh Champ Select evidence is mandatory. Finite expiry is a veto,
        // not write permission; missing/legacy or infinite timing retains phase checks.
        internal static string DraftWindowBlockReason(long gameId, string selectionId, LeagueLiveSnapshot live)
        {
            if (live == null || !live.Connected || live.Activity != LeagueActivityLevel.ChampSelect)
                return "champ-select-required";
            if ((gameId > 0 && live.GameId != gameId) ||
                (!string.IsNullOrEmpty(selectionId) &&
                 !string.Equals(selectionId, live.SelectionId, StringComparison.Ordinal)))
                return "draft-changed";
            if (string.Equals(live.TimerPhase, "GAME_STARTING", StringComparison.OrdinalIgnoreCase) ||
                (live.LoadoutDeadlineUtcMs.HasValue &&
                 live.LoadoutDeadlineUtcMs.Value <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                return "selection-closed";
            return null;
        }

        // An assigned ranked role may change before the first writer preflight, not just between writes.
        // Preserve existing mode restrictions and unknown-role fallback.
        internal static bool HasConflictingRecommendationPosition(string mode, string position, LeagueLiveSnapshot live, LeagueLivePlayerRow local)
        {
            if (live == null || local == null || !string.Equals(mode, "ranked", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(LeagueBuildAdvisorDataService.ResolveOpggMode(live.QueueId, live.GameMode), "ranked", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(position) || string.Equals(position, "all", StringComparison.OrdinalIgnoreCase))
                return false;
            var actual = LeagueBuildAdvisorDataService.ResolveOpggPosition(local.Position, mode);
            return actual != "all" && !string.Equals(position, actual, StringComparison.OrdinalIgnoreCase);
        }

        private static string ContextBlockReason(LeagueBuildApplyPlan plan, LeagueLiveSnapshot live, LeagueLiveSnapshot baseline)
        {
            var reason = DraftWindowBlockReason(plan.GameId, plan.SelectionId, live);
            if (reason != null) return reason;
            if (baseline != null)
            {
                reason = DraftWindowBlockReason(baseline.GameId, baseline.SelectionId, live);
                if (reason != null) return reason;
                var oldLocal = baseline.Players.FirstOrDefault(row => row.IsLocalPlayer);
                var newLocal = live.Players.FirstOrDefault(row => row.IsLocalPlayer);
                if (oldLocal != null && (newLocal == null ||
                    (!string.IsNullOrWhiteSpace(oldLocal.PuuId) &&
                     !string.Equals(oldLocal.PuuId, newLocal.PuuId, StringComparison.Ordinal))))
                    return "draft-changed";
                if (baseline.QueueId > 0 && live.QueueId != baseline.QueueId ||
                    !string.Equals(baseline.GameMode, live.GameMode, StringComparison.OrdinalIgnoreCase) ||
                    oldLocal != null && newLocal != null &&
                    !string.Equals(oldLocal.Position, newLocal.Position, StringComparison.OrdinalIgnoreCase))
                    return "queue-changed";
            }
            var local = live.Players.FirstOrDefault(row => row.IsLocalPlayer);
            if (plan.ChampionId <= 0 || LeagueBuildAdvisorDataService.ResolveChampionId(live, local) != plan.ChampionId)
                return "champion-changed";
            if (plan.QueueId > 0 && live.QueueId > 0 && live.QueueId != plan.QueueId ||
                !string.IsNullOrWhiteSpace(plan.QueueType) &&
                !string.Equals(plan.QueueType, live.QueueType, StringComparison.OrdinalIgnoreCase))
                return "queue-changed";
            if (!string.IsNullOrWhiteSpace(plan.PresetGroup))
            {
                var group = LeagueChampionSpellPresets.GroupFor(
                    live.QueueId, LeagueBuildAdvisorDataService.ResolveOpggMode(live.QueueId, live.GameMode),
                    LeagueBuildAdvisorDataService.ResolveOpggPosition(
                        local == null ? null : local.Position, "ranked"), live.GameMode, live.QueueType);
                if (!string.Equals(plan.PresetGroup, group, StringComparison.Ordinal))
                    return "preset-group-changed";
            }
            else if (HasConflictingRecommendationPosition(plan.Mode, plan.Position, live, local))
                return "queue-changed";
            return null;
        }

        private async Task<bool> CheckMutationContextAsync(LeagueBuildApplyPlan plan, LeagueBuildApplyResult result,
            LeagueLiveSnapshot baseline, CancellationToken token)
        {
            if (result.BlockReason != null) return false;
            var live = await _live.RefreshAsync(token).ConfigureAwait(false);
            result.BlockReason = ContextBlockReason(plan, live, baseline);
            token.ThrowIfCancellationRequested();
            return result.BlockReason == null;
        }

        private async Task ApplyRunesAsync(
            LeagueBuildApplyPlan plan,
            LeagueBuildApplyResult result,
            LeagueLiveSnapshot baseline,
            CancellationToken cancellationToken)
        {
            var inventoryBytes = await _client.TryGetBytesAsync(PerkInventoryPath, cancellationToken).ConfigureAwait(false);
            var inventory = ParseObject(inventoryBytes);
            if (inventory == null)
            {
                result.RuneStatus = "inventory-unavailable";
                return;
            }

            var canAddCustomPage = ReadBool(inventory, "canAddCustomPage");
            var pageName = BuildRunePageName(plan);
            var pagesBytes = await _client.TryGetBytesAsync(PerkPagesPath, cancellationToken).ConfigureAwait(false);
            var pages = ParseRunePages(pagesBytes);
            var ownedPage = FindOwnedRunePage(pages, pageName, exactNameOnly: true);
            if (ownedPage == null && !canAddCustomPage)
                ownedPage = FindOwnedRunePage(pages, pageName, exactNameOnly: false);

            var pageId = ownedPage == null ? 0 : ReadInt(ownedPage, "id");
            var reused = pageId > 0;
            if (!reused && !canAddCustomPage)
            {
                result.RuneSkippedNoCapacity = true;
                result.RuneStatus = pagesBytes == null ? "pages-unavailable" : "no-capacity";
                AppLog.Info(
                    "League rune apply skipped; reason=" + result.RuneStatus +
                    "; facmOwnedPage=false; action=free-one-custom-page-and-retry");
                return;
            }

            if (!reused)
            {
                var createJson = _json.Serialize(new Dictionary<string, object>
                {
                    { "name", pageName },
                    { "isEditable", true },
                    { "primaryStyleId", plan.PrimaryStyleId.ToString(CultureInfo.InvariantCulture) }
                });
                if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
                {
                    result.RuneStatus = "context-changed";
                    return;
                }
                var created = await _writer.TrySendJsonAsync(
                    "POST",
                    PerkCreatePath,
                    createJson,
                    cancellationToken).ConfigureAwait(false);
                if (created == null || !created.IsSuccessStatusCode)
                {
                    result.RuneStatus = "create-failed";
                    return;
                }

                var createdPage = ParseObject(created.Body);
                pageId = ReadInt(createdPage, "id");
                if (pageId <= 0)
                {
                    result.RuneStatus = "create-response-invalid";
                    return;
                }
                result.CreatedRunePageId = pageId;
            }
            else
            {
                AppLog.Info(
                    "League rune page reuse; pageId=" + pageId +
                    "; exact=" + string.Equals(ReadString(ownedPage, "name"), pageName, StringComparison.OrdinalIgnoreCase).ToString().ToLowerInvariant() +
                    "; capacity=" + canAddCustomPage.ToString().ToLowerInvariant());
            }

            var selected = plan.GetSelectedPerkIds();
            var pageJson = _json.Serialize(new Dictionary<string, object>
            {
                { "id", pageId },
                { "isRecommendationOverride", false },
                { "isTemporary", false },
                { "name", pageName },
                { "primaryStyleId", plan.PrimaryStyleId },
                { "subStyleId", plan.SecondaryStyleId },
                { "selectedPerkIds", selected.ToArray() }
            });
            if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
            {
                result.RuneStatus = "context-changed";
                return;
            }
            var updated = await _writer.TrySendJsonAsync(
                "PUT",
                PerkPagesPath + "/" + pageId.ToString(CultureInfo.InvariantCulture),
                pageJson,
                cancellationToken).ConfigureAwait(false);
            if (updated == null || !updated.IsSuccessStatusCode)
            {
                result.RuneStatus = "update-failed";
                return;
            }

            if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
            {
                result.RuneStatus = "context-changed";
                return;
            }
            if (!await TrySelectRunePageAsync(pageId, cancellationToken).ConfigureAwait(false))
            {
                result.RuneStatus = "select-failed";
                return;
            }

            if (!await VerifyRuneSelectionSettledAsync(
                    pageId,
                    plan.PrimaryStyleId,
                    plan.SecondaryStyleId,
                    selected,
                    cancellationToken).ConfigureAwait(false))
            {
                if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
                {
                    result.RuneStatus = "context-changed";
                    return;
                }
                AppLog.Warning("League rune selection did not settle after first write; pageId=" + pageId + "; retrying selection once.");
                if (!await TrySelectRunePageAsync(pageId, cancellationToken).ConfigureAwait(false) ||
                    !await VerifyRuneSelectionSettledAsync(
                        pageId,
                        plan.PrimaryStyleId,
                        plan.SecondaryStyleId,
                        selected,
                        cancellationToken).ConfigureAwait(false))
                {
                    result.RuneStatus = "verify-failed";
                    AppLog.Warning("League rune apply verification failed; pageId=" + pageId + "; FACM will not report success.");
                    return;
                }
            }

            if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
            {
                result.RuneStatus = "context-changed";
                return;
            }
            result.RunesApplied = true;
            result.RuneStatus = reused ? "applied-reused-owned-page" : "applied";
        }

        private async Task<bool> TrySelectRunePageAsync(int pageId, CancellationToken cancellationToken)
        {
            var response = await _writer.TrySendJsonAsync(
                "PUT",
                PerkCurrentPagePath,
                pageId.ToString(CultureInfo.InvariantCulture),
                cancellationToken).ConfigureAwait(false);
            return response != null && response.IsSuccessStatusCode;
        }

        private async Task<bool> VerifyRuneSelectionSettledAsync(
            int pageId,
            int primaryStyleId,
            int secondaryStyleId,
            IList<int> selected,
            CancellationToken cancellationToken)
        {
            await Task.Delay(RuneSettleDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            var currentBytes = await _client.TryGetBytesAsync(PerkCurrentPagePath, cancellationToken).ConfigureAwait(false);
            var pagesBytes = await _client.TryGetBytesAsync(PerkPagesPath, cancellationToken).ConfigureAwait(false);
            if (!VerifyCurrentRunePage(currentBytes, pageId)) return false;
            if (!VerifyRunePage(pagesBytes, pageId, primaryStyleId, secondaryStyleId, selected)) return false;

            // A second read catches Tencent LCU accepting the request and then immediately restoring an old page.
            await Task.Delay(RuneSettleDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            currentBytes = await _client.TryGetBytesAsync(PerkCurrentPagePath, cancellationToken).ConfigureAwait(false);
            return VerifyCurrentRunePage(currentBytes, pageId);
        }

        private async Task ApplySpellsAsync(
            LeagueBuildApplyPlan plan,
            LeagueBuildApplyResult result,
            LeagueLiveSnapshot baseline,
            CancellationToken cancellationToken)
        {
            var beforeBytes = await _client.TryGetBytesAsync(MySelectionPath, cancellationToken).ConfigureAwait(false);
            var before = ParseObject(beforeBytes);
            if (before == null)
            {
                result.SpellStatus = "selection-unavailable";
                return;
            }

            var oldSpell1 = ReadInt(before, "spell1Id");
            var oldSpell2 = ReadInt(before, "spell2Id");
            var newSpell1 = plan.Spell1Id;
            var newSpell2 = plan.Spell2Id;
            PreserveFlashSlot(oldSpell1, oldSpell2, ref newSpell1, ref newSpell2);
            var changed = oldSpell1 != newSpell1 || oldSpell2 != newSpell2;

            if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
            {
                result.SpellStatus = "context-changed";
                return;
            }
            if (changed && !await TryWriteSpellsAsync(newSpell1, newSpell2, cancellationToken).ConfigureAwait(false))
            {
                result.SpellStatus = "write-failed";
                return;
            }

            if (!await VerifySpellsSettledAsync(newSpell1, newSpell2, cancellationToken).ConfigureAwait(false))
            {
                if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
                {
                    result.SpellStatus = "context-changed";
                    return;
                }
                AppLog.Warning(
                    "League summoner-spell selection did not settle within verification window; expected=" +
                    newSpell1 + "/" + newSpell2 + "; retrying once.");
                if (!await TryWriteSpellsAsync(newSpell1, newSpell2, cancellationToken).ConfigureAwait(false) ||
                    !await VerifySpellsSettledAsync(newSpell1, newSpell2, cancellationToken).ConfigureAwait(false))
                {
                    result.SpellStatus = "verify-failed";
                    AppLog.Warning(
                        "League summoner-spell apply verification failed; expected=" + newSpell1 + "/" + newSpell2 +
                        "; FACM will not report success.");
                    return;
                }
            }

            if (!await CheckMutationContextAsync(plan, result, baseline, cancellationToken).ConfigureAwait(false))
            {
                result.SpellStatus = "context-changed";
                return;
            }
            result.SpellsApplied = true;
            result.SpellStatus = changed ? "applied" : "already-set";
        }

        private async Task<bool> TryWriteSpellsAsync(int spell1Id, int spell2Id, CancellationToken cancellationToken)
        {
            var spellJson = _json.Serialize(new Dictionary<string, object>
            {
                { "spell1Id", spell1Id },
                { "spell2Id", spell2Id }
            });
            var patched = await _writer.TrySendJsonAsync(
                "PATCH",
                MySelectionPath,
                spellJson,
                cancellationToken).ConfigureAwait(false);
            return patched != null && patched.IsSuccessStatusCode;
        }

        private async Task<bool> VerifySpellsSettledAsync(
            int expectedSpell1,
            int expectedSpell2,
            CancellationToken cancellationToken)
        {
            // Tencent LCU can acknowledge PATCH before my-selection reflects the new values.
            // Keep polling within a bounded progressive window instead of treating the first stale
            // 180ms read as a failed write. Once observed, require one more stable read before success.
            foreach (var delayMilliseconds in SpellVerificationDelaysMilliseconds)
            {
                await Task.Delay(delayMilliseconds, cancellationToken).ConfigureAwait(false);
                if (!await VerifySpellsOnceAsync(expectedSpell1, expectedSpell2, cancellationToken).ConfigureAwait(false))
                    continue;

                await Task.Delay(SpellStableConfirmationDelayMilliseconds, cancellationToken).ConfigureAwait(false);
                return await VerifySpellsOnceAsync(expectedSpell1, expectedSpell2, cancellationToken).ConfigureAwait(false);
            }

            return false;
        }

        private async Task<bool> VerifySpellsOnceAsync(
            int expectedSpell1,
            int expectedSpell2,
            CancellationToken cancellationToken)
        {
            var bytes = await _client.TryGetBytesAsync(MySelectionPath, cancellationToken).ConfigureAwait(false);
            var selection = ParseObject(bytes);
            if (selection == null) return false;
            return ReadInt(selection, "spell1Id") == expectedSpell1 && ReadInt(selection, "spell2Id") == expectedSpell2;
        }

        private bool VerifyCurrentRunePage(byte[] currentPageBytes, int pageId)
        {
            if (currentPageBytes == null || currentPageBytes.Length == 0) return false;
            var text = Encoding.UTF8.GetString(currentPageBytes).Trim();
            int directId;
            if (int.TryParse(text.Trim('"'), NumberStyles.Integer, CultureInfo.InvariantCulture, out directId))
                return directId == pageId;

            var current = ParseObject(currentPageBytes);
            return current != null && ReadInt(current, "id") == pageId;
        }

        private bool VerifyRunePage(
            byte[] pagesBytes,
            int pageId,
            int primaryStyleId,
            int secondaryStyleId,
            IList<int> selected)
        {
            var pages = ParseRunePages(pagesBytes);
            var page = pages.FirstOrDefault(row => ReadInt(row, "id") == pageId);
            if (page == null) return false;
            if (ReadInt(page, "primaryStyleId") != primaryStyleId) return false;
            if (ReadInt(page, "subStyleId") != secondaryStyleId) return false;
            var actual = ReadIntArray(ReadValue(page, "selectedPerkIds"));
            return actual.SequenceEqual(selected ?? Array.Empty<int>());
        }

        private List<Dictionary<string, object>> ParseRunePages(byte[] pagesBytes)
        {
            var output = new List<Dictionary<string, object>>();
            if (pagesBytes == null || pagesBytes.Length == 0) return output;
            object decoded;
            try { decoded = _json.DeserializeObject(Encoding.UTF8.GetString(pagesBytes)); }
            catch { return output; }
            output.AddRange(EnumerateDictionaries(decoded));
            return output;
        }

        private static Dictionary<string, object> FindOwnedRunePage(
            IEnumerable<Dictionary<string, object>> pages,
            string desiredName,
            bool exactNameOnly)
        {
            if (pages == null) return null;
            var owned = pages.Where(page =>
            {
                var name = ReadString(page, "name");
                return !string.IsNullOrWhiteSpace(name) &&
                       name.StartsWith(OwnedRunePagePrefix, StringComparison.OrdinalIgnoreCase) &&
                       ReadInt(page, "id") > 0;
            }).ToList();
            var exact = owned.FirstOrDefault(page =>
                string.Equals(ReadString(page, "name"), desiredName, StringComparison.OrdinalIgnoreCase));
            if (exact != null || exactNameOnly) return exact;
            return owned.FirstOrDefault();
        }

        private static void LogApplyResult(LeagueBuildApplyPlan plan, LeagueBuildApplyResult result)
        {
            if (result == null) return;
            AppLog.Info(
                "League loadout apply result; status=" + (result.Status ?? string.Empty) +
                "; trace=" + (plan == null ? string.Empty : plan.TraceId ?? string.Empty) +
                "; block=" + (result.BlockReason ?? string.Empty) +
                "; rune=" + (result.RuneStatus ?? string.Empty) +
                "; spell=" + (result.SpellStatus ?? string.Empty) +
                "; champion=" + (plan == null ? 0 : plan.ChampionId) +
                "; createdPageId=" + result.CreatedRunePageId);
        }

        private static bool IsUsableChampSelectSnapshot(LeagueBuildAdvisorSnapshot snapshot)
        {
            return snapshot != null &&
                   snapshot.Connected &&
                   snapshot.Activity == LeagueActivityLevel.ChampSelect &&
                   snapshot.ChampionId > 0 &&
                   !string.IsNullOrWhiteSpace(snapshot.Mode) &&
                   !string.IsNullOrWhiteSpace(snapshot.Position) &&
                   !string.IsNullOrWhiteSpace(snapshot.Version) &&
                   snapshot.Recommendation != null;
        }

        private static string FindRecommendation(LeagueBuildRecommendation recommendation, string category)
        {
            if (recommendation == null) return null;
            var row = recommendation.Rows.FirstOrDefault(item =>
                string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase));
            return row == null ? null : row.Recommendation;
        }

        private static string BuildRunePageName(LeagueBuildApplyPlan plan)
        {
            var champion = string.IsNullOrWhiteSpace(plan.ChampionName)
                ? "#" + plan.ChampionId.ToString(CultureInfo.InvariantCulture)
                : plan.ChampionName.Trim();
            var position = string.IsNullOrWhiteSpace(plan.Position) ||
                           string.Equals(plan.Position, "none", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : " - " + plan.Position.Trim();
            var value = OwnedRunePagePrefix + " " + champion + position;
            return value.Length <= 50 ? value : value.Substring(0, 50);
        }

        private Dictionary<string, object> ParseObject(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try { return _json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch { return null; }
        }

        private static Dictionary<string, object> ReadDictionary(Dictionary<string, object> source, string key)
        {
            return ReadValue(source, key) as Dictionary<string, object>;
        }

        private static object ReadValue(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? value : null;
        }

        private static int ReadInt(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            int parsed;
            return value != null && int.TryParse(
                       Convert.ToString(value, CultureInfo.InvariantCulture),
                       NumberStyles.Any,
                       CultureInfo.InvariantCulture,
                       out parsed)
                ? parsed
                : 0;
        }

        private static string ReadString(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            return value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static bool ReadBool(Dictionary<string, object> source, string key)
        {
            var value = ReadValue(source, key);
            bool parsed;
            return value != null && bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) && parsed;
        }

        private static List<int> ReadIntArray(object value)
        {
            var output = new List<int>();
            foreach (var item in EnumerateValues(value))
            {
                int parsed;
                if (item != null && int.TryParse(
                        Convert.ToString(item, CultureInfo.InvariantCulture),
                        NumberStyles.Any,
                        CultureInfo.InvariantCulture,
                        out parsed) && parsed > 0)
                    output.Add(parsed);
            }
            return output;
        }

        private static Dictionary<string, object> FirstDictionary(object value)
        {
            return EnumerateDictionaries(value).FirstOrDefault();
        }

        private static IEnumerable<object> EnumerateValues(object value)
        {
            if (value == null) yield break;
            var array = value as object[];
            if (array != null)
            {
                foreach (var item in array) yield return item;
                yield break;
            }
            var list = value as ArrayList;
            if (list != null)
            {
                foreach (var item in list) yield return item;
                yield break;
            }
            var enumerable = value as IEnumerable;
            if (enumerable != null && !(value is string))
            {
                foreach (var item in enumerable) yield return item;
            }
        }

        private static IEnumerable<Dictionary<string, object>> EnumerateDictionaries(object value)
        {
            var direct = value as Dictionary<string, object>;
            if (direct != null)
            {
                yield return direct;
                yield break;
            }
            foreach (var item in EnumerateValues(value))
            {
                var row = item as Dictionary<string, object>;
                if (row != null) yield return row;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _applyGate.Dispose();
            if (_ownsOpgg)
            {
                var disposable = _opgg as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LeagueBuildApplyService));
        }
    }
}
