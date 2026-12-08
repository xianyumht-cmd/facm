using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using FACM.League;
using FACM.Mayhem;
using FACM.Services;
using FACM.Theming;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FACM.Presentation.Glass
{
    // The short-lived Champion Select overlay is separate from the desktop workbench.
    // All game data and writes remain owned by LeagueRuntimeCompanionController.
    internal sealed class LeagueRuntimeCompanionWebForm : Form
    {
        private const string HtmlResource = "FACM.Presentation.Glass.GGman-Runtime-Companion.html";
        private const int ExpandedHeight = 442;
        private const int CollapsedHeight = 46;
        private const int StartupTimeoutMs = 20000;

        private readonly LeagueRuntimeCompanionController _controller;
        private readonly AppSettings _settings;
        private readonly LeagueChampSelectVoiceReminder _voice;
        private readonly Func<bool> _isChampSelect;
        private readonly System.Windows.Forms.Timer _voiceTimer;
        private LeagueRuntimeCompanionSnapshot _voiceSnapshot;
        private readonly UiTextCatalog _ui = UiTextCatalog.Load();
        private readonly WebView2 _web;
        private readonly System.Windows.Forms.Timer _refreshTimer;
        private readonly System.Windows.Forms.Timer _startupTimer;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 2097152 };
        private bool _starting;
        private bool _resourcesReleased;
        private Task<CoreWebView2Environment> _environmentCreation;
        private readonly CancellationToken _lifetimeToken;
        private bool _ready;
        private bool _documentReady;
        private bool _navigationSucceeded;
        private bool _navigationPending;
        private bool _navigationStarted;
        private ulong _navigationId;
        private bool _unavailable;
        private bool _refreshing;
        private bool _busy;
        private bool _collapsed;
        private bool _dragging;
        private Point _dragStart;
        private Point _windowStart;
        private string _lastIconKey;
        private int _iconGeneration;
        private int _assetGeneration;
        private MayhemChampionResult _publishedGuide;
        private int _publishedGuideChampionId;
        private readonly CompanionVisualCatalog _visualCatalog = new CompanionVisualCatalog();
        private readonly HashSet<string> _requestedAssets = new HashSet<string>(StringComparer.Ordinal);
        private readonly SemaphoreSlim _assetGate = new SemaphoreSlim(1, 1);
        private readonly CompanionVisualRequestScope _iconRequests = new CompanionVisualRequestScope();
        private readonly CompanionVisualRequestScope _assetRequests = new CompanionVisualRequestScope();
        private readonly CompanionSnapshotDispatch _snapshotDispatch = new CompanionSnapshotDispatch();
        private LeagueRuntimeCompanionSnapshot _swapSnapshot;
        private LeagueDraftSwapObservation[] _swapItems = Array.Empty<LeagueDraftSwapObservation>();
        private int _swapListRevision;
        private DateTime _swapListExpires;

        internal event Action BrowserUnavailable;

        internal LeagueRuntimeCompanionWebForm(
            LeagueBenchQuickPickService bench,
            ILeagueClientApi leagueClient,
            LeagueBuildAdvisorDataService advisor,
            LeagueBuildApplyService apply,
            LeagueItemSetService items,
            LeaguePlayerDataService player,
            AppSettings settings, LeagueChampSelectVoiceReminder voice = null, Func<bool> isChampSelect = null)
        {
            _lifetimeToken = _lifetime.Token;
            _controller = new LeagueRuntimeCompanionController(bench, leagueClient, advisor, apply, items, player, isChampSelect);
            _settings = settings;
            _voice = voice;
            _isChampSelect = isChampSelect;
            Text = UiTextRuntime.Text(UiTextKeys.AppName);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            ControlBox = false;
            TopMost = settings == null || settings.LeagueRuntimeCompanionPinned;
            BackColor = FacmThemeRuntime.Current.Background;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(360, ExpandedHeight);
            Opacity = 0d;
            _collapsed = settings != null && settings.LeagueRuntimeCompanionCollapsed;
            if (_collapsed) ClientSize = new Size(ClientSize.Width, CollapsedHeight);

            _web = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = FacmThemeRuntime.Current.Background
            };
            Controls.Add(_web);

            _voiceTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _voiceTimer.Tick += delegate { ObserveVoice(); };
            _refreshTimer = new System.Windows.Forms.Timer { Interval = 850 };
            _refreshTimer.Tick += async delegate { await RefreshAsync(); };
            _startupTimer = new System.Windows.Forms.Timer { Interval = StartupTimeoutMs };
            _startupTimer.Tick += delegate { FailBrowser("startup timed out"); };
            _controller.SnapshotChanged += HandleSnapshotChanged;
            FacmThemeRuntime.ThemeChanged += HandleSkinChanged;
            Shown += async delegate
            {
                PositionOnScreen();
                _startupTimer.Start();
                await StartBrowserAsync();
            };
            FormClosed += HandleClosed;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        private void PositionOnScreen()
        {
            var saved = _settings != null &&
                LeagueRuntimeCompanionWindowState.HasSavedPosition(_settings);
            var screen = saved
                ? Screen.FromPoint(new Point(_settings.LeagueRuntimeCompanionX, _settings.LeagueRuntimeCompanionY))
                : Screen.FromPoint(Cursor.Position);
            var area = screen.WorkingArea;
            FitToMonitor(area);
            var desired = saved
                ? new Point(_settings.LeagueRuntimeCompanionX, _settings.LeagueRuntimeCompanionY)
                : new Point(area.Right - Width - 18, area.Top + 90);
            Location = Constrain(desired);
        }

        private void FitToMonitor(Rectangle area)
        {
            var dpi = LeagueRuntimeCompanionWindowState.ResolveDpiScale(this);
            var width = Math.Min((int)Math.Round(360 * dpi), Math.Max(200, area.Width - 24));
            var height = _collapsed
                ? Math.Min((int)Math.Round(CollapsedHeight * dpi), Math.Max(36, area.Height - 24))
                : Math.Min((int)Math.Round(ExpandedHeight * dpi),
                    LeagueRuntimeCompanionWindowState.ResolveExpandedHeight(area.Height, dpi));
            ClientSize = new Size(width, Math.Max(36, height));
        }

        private Point Constrain(Point desired)
        {
            var area = Screen.FromPoint(desired).WorkingArea;
            return new Point(
                Math.Max(area.Left, Math.Min(area.Right - Width, desired.X)),
                Math.Max(area.Top, Math.Min(area.Bottom - Height, desired.Y)));
        }

        private async Task StartBrowserAsync()
        {
            if (_starting || IsDisposed) return;
            _starting = true;
            AppLog.Info("Runtime Companion WebView2 initialization started.");
            try
            {
                _environmentCreation = UnifiedWebView2Bundle.GetEnvironmentAsync();
                var environment = await _environmentCreation;
                if (IsDisposed || _unavailable) return;
                await _web.EnsureCoreWebView2Async(environment);
                if (IsDisposed || _unavailable || _web.CoreWebView2 == null) return;

                var core = _web.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsWebMessageEnabled = true;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                {
                    if (_navigationPending && !_navigationStarted)
                    {
                        _navigationStarted = true;
                        _navigationId = args.NavigationId;
                        return;
                    }
                    args.Cancel = true;
                    AppLog.Info("Runtime Companion blocked external navigation; id=" + args.NavigationId);
                };
                core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args)
                {
                    if (_unavailable || IsDisposed || !_navigationStarted || args.NavigationId != _navigationId)
                        return;
                    _navigationPending = false;
                    if (!args.IsSuccess)
                    {
                        FailBrowser("navigation failed: " + args.WebErrorStatus);
                        return;
                    }
                    _navigationSucceeded = true;
                    CompleteReady();
                };
                core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args)
                {
                    args.Handled = true;
                };
                core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs args)
                {
                    args.State = CoreWebView2PermissionState.Deny;
                };
                core.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs args)
                {
                    args.Cancel = true;
                };
                core.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs args)
                {
                    if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                        args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                        FailBrowser("browser process failed: " + args.ProcessFailedKind);
                };
                core.WebMessageReceived += HandleWebMessage;
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(HtmlResource))
                {
                    if (stream == null) throw new InvalidOperationException("Embedded companion HTML missing.");
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        _navigationPending = true;
                        core.NavigateToString(reader.ReadToEnd());
                    }
                }
            }
            catch (Exception error)
            {
                AppLog.Error("Runtime Companion WebView2 startup failed", error);
                FailBrowser("startup exception");
            }
        }

        private void CompleteReady()
        {
            if (!_documentReady || !_navigationSucceeded || _ready || _unavailable || IsDisposed) return;
            _startupTimer.Stop();
            _ready = true;
            AppLog.Info("Runtime Companion WebView2 HTML content ready.");
            Post(new { type = "window", collapsed = _collapsed, pinned = TopMost,
                voiceLabel = Copy(LeagueRuntimeCompanionUiTextKeys.VoiceReminder) });
            SyncSkin();
            _refreshTimer.Start();
            _ = RefreshAsync();
        }

        private void FailBrowser(string reason)
        {
            if (_unavailable || IsDisposed) return;
            _unavailable = true;
            _iconRequests.Stop();
            _assetRequests.Stop();
            UnifiedWebView2Bundle.InvalidateEnvironment(_environmentCreation);
            _startupTimer.Stop();
            _refreshTimer.Stop();
            AppLog.Info("Runtime Companion WebView2 fallback: " + reason);
            var handler = BrowserUnavailable;
            if (handler != null) handler();
            if (!IsDisposed) Close();
        }

        private void HandleSkinChanged(object sender, EventArgs e)
        {
            if (IsDisposed || _unavailable) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(delegate { HandleSkinChanged(sender, e); })); }
                catch (InvalidOperationException) { }
                return;
            }
            SyncSkin();
        }

        private void SyncSkin()
        {
            var skin = FacmThemeRuntime.Current;
            BackColor = skin.Background;
            _web.DefaultBackgroundColor = skin.Background;
            if (!_ready) return;
            Post(new
            {
                type = "skin",
                id = skin.Id,
                light = skin.IsLight,
                background = ColorTranslator.ToHtml(skin.Background),
                surface = ColorTranslator.ToHtml(skin.Surface),
                surfaceRaised = ColorTranslator.ToHtml(skin.SurfaceSecondary),
                text = ColorTranslator.ToHtml(skin.TextPrimary),
                muted = ColorTranslator.ToHtml(skin.TextMuted),
                accent = ColorTranslator.ToHtml(skin.Accent),
                border = ColorTranslator.ToHtml(skin.Border),
                warning = ColorTranslator.ToHtml(skin.Warning)
            });
        }

        private void HandleSnapshotChanged(object sender, LeagueRuntimeCompanionUpdateEventArgs args)
        {
            if (!_ready || IsDisposed || _unavailable || !_snapshotDispatch.TrySchedule()) return;
            try
            {
                // Several independent request completions may arrive before the UI processes a message.
                BeginInvoke(new Action(DrainLatestSnapshot));
            }
            catch (ObjectDisposedException) { _snapshotDispatch.CancelScheduled(); }
            catch (InvalidOperationException) { _snapshotDispatch.CancelScheduled(); }
        }

        private void DrainLatestSnapshot()
        {
            if (!_snapshotDispatch.TryDrain() || !_ready || IsDisposed || _unavailable) return;
            try { PublishSnapshot(_controller.CurrentSnapshot); }
            catch (ObjectDisposedException) { }
            catch (Exception error) { AppLog.Info("Runtime Companion snapshot publish unavailable: " + error.GetType().Name); }
        }

        private void PublishSnapshot(LeagueRuntimeCompanionSnapshot snapshot)
        {
            if (!_ready || _unavailable || IsDisposed || snapshot == null) return;
            if (snapshot.HasVisibleChampSelectContext && Opacity < 1d) Opacity = 1d;
            var build = snapshot.Build;
            if (build != null && snapshot.LocalChampionId > 0 && build.ChampionId != snapshot.LocalChampionId)
                build = null;
            var recommendation = build == null ? null : build.Recommendation;
            var guide = snapshot.HasGuide ? snapshot.Guide : null;
            var ids = snapshot.BenchEnabled && snapshot.BenchChampionIds != null
                ? snapshot.BenchChampionIds.Where(id => id > 0).Distinct().ToArray()
                : new int[0];
            // The current champion portrait shares the same local LCU icon cache as bench portraits,
            // but must not be added to the selectable bench choices.
            var iconIds = snapshot.LocalChampionId > 0 && !ids.Contains(snapshot.LocalChampionId)
                ? new[] { snapshot.LocalChampionId }.Concat(ids).Take(20).ToArray()
                : ids;
            if (_visualCatalog.Update(snapshot.LocalChampionId, guide, recommendation))
            {
                _requestedAssets.Clear();
                _assetGeneration++;
                _assetRequests.Renew();
                Post(new { type = "assets-reset", generation = _assetGeneration });
            }
            var guideChanged = snapshot.LocalChampionId != _publishedGuideChampionId ||
                !ReferenceEquals(guide, _publishedGuide);
            var augmentRows = _visualCatalog.AugmentRows;
            _voiceSnapshot = snapshot;
            ObserveVoice();
            var timerStamp = System.Diagnostics.Stopwatch.GetTimestamp();
            var timerSample = snapshot.SessionAvailable ? snapshot.TimerSample : null;
            if (!Post(new
            {
                type = "snapshot",
                assetGeneration = _assetGeneration,
                guideChanged,
                connected = snapshot.SessionAvailable,
                draftObservationWarning = snapshot.DraftObservationInterrupted ? Copy(LeagueRuntimeCompanionUiTextKeys.DraftObservationInterrupted) : null,
                composition = snapshot.Composition == null ? null : new { title = Copy(LeagueRuntimeCompanionUiTextKeys.Composition),
                    summary = snapshot.Composition.Summary, evidence = snapshot.Composition.Evidence, warnings = snapshot.Composition.Warnings },
                canQuit = _controller.SupportsChampSelectQuit && snapshot.CanQuit,
                canMute = _controller.SupportsChampSelectMute && snapshot.SessionAvailable,
                canDraftSwap = _controller.SupportsDraftSwaps && snapshot.SessionAvailable,
                swapLabel = Copy(LeagueRuntimeCompanionUiTextKeys.SwapMenu),
                canReadTeamBoost = snapshot.QuickPickState?.CanReadTeamBoost == true,
                teamBoostLabel = Copy(LeagueRuntimeCompanionUiTextKeys.TeamBoostQuote),
                canChooseMastery = snapshot.CanChooseMastery,
                masteryLabel = Copy(LeagueRuntimeCompanionUiTextKeys.MasteryChoose),
                canReroll = _controller.SupportsReroll && snapshot.CanReroll,
                rerolls = snapshot.RerollsRemaining,
                rerollLabel = Copy(LeagueRuntimeCompanionUiTextKeys.RerollShort),
                championId = snapshot.LocalChampionId,
                name = build == null ? string.Empty : build.ChampionName,
                timerMs = timerSample?.RemainingAt(timerStamp),
                timerValidForMs = timerSample?.ValidFor(timerStamp) ?? 0,
                timerPrecise = timerSample?.Precise == true,
                phase = snapshot.TimerPhase,
                bench = snapshot.BenchEnabled,
                benchSurface = snapshot.HasBenchSurface,
                guideKind = snapshot.GuideKind.ToString(),
                allowsRunes = snapshot.AllowsRunes,
                canApply = snapshot.CanApplyBuild,
                canApplyLoadout = _controller.SupportsBuildApply,
                canApplyItems = _controller.SupportsItemSetApply,
                buildRevision = snapshot.BuildRevision,
                choices = ids,
                benchSlots = snapshot.BenchSlots,
                benchEpoch = snapshot.BenchEpoch,
                currentTier = snapshot.CurrentChampionTier,
                benchRatings = ids.Where(id => snapshot.BenchRankLabel(id) != null)
                    .Select(id => new { id, label = snapshot.BenchRankLabel(id), detail = snapshot.BenchRating(id).Detail }).ToArray(),
                benchRankingPatch = snapshot.BenchRanking?.Patch,
                benchRankingSource = snapshot.BenchRanking?.Source,
                selectable = ids.Where(snapshot.CanChoose).ToArray(),
                initialPick = snapshot.InitialCardSelection,
                choiceRevision = snapshot.ChoiceRevision,
                busy = _busy,
                teams = snapshot.Players == null ? new object[0] : snapshot.Players
                    .Where(p => p != null && (p.Side == "ally" || p.Side == "enemy" &&
                        (p.ChampionId > 0 || !string.IsNullOrWhiteSpace(p.AccountName))))
                    .OrderBy(p => p.Side).ThenBy(p => p.CellId).Take(12).Select(p => new {
                    side = p.Side, championId = p.ChampionId, name = p.AccountName,
                    intent = p.Side == "ally" ? p.ChampionPickIntent : 0,
                    position = p.Position, local = p.IsLocalPlayer
                }).ToArray(),
                build = build == null ? null : new
                {
                    source = build.Source, mode = build.Mode, status = build.Status,
                    version = build.Version, position = build.Position,
                    tier = recommendation == null ? null : recommendation.Tier,
                    rank = recommendation == null ? 0 : recommendation.Rank,
                    winRate = recommendation == null ? null : recommendation.WinRate,
                    rows = recommendation == null ? new object[0] : recommendation.Rows.Take(30).Select(row => new {
                        category = row.Category, title = row.Recommendation, evidence = row.Evidence,
                        iconCount = row.IconReferences == null ? 0 : Math.Min(9, row.IconReferences.Count)
                    }).ToArray()
                },
                recent = snapshot.RecentChampion == null ? null : new {
                    status = snapshot.RecentChampion.Status,
                    games = snapshot.RecentChampion.ChampionGames,
                    wins = snapshot.RecentChampion.Wins,
                    kills = snapshot.RecentChampion.AverageKills,
                    deaths = snapshot.RecentChampion.AverageDeaths,
                    assists = snapshot.RecentChampion.AverageAssists
                },
                guide = guide == null || !guideChanged ? null : new {
                    champion = guide.ChampionName,
                    tier = guide.Tier, rank = guide.Rank,
                    winRate = guide.WinRate, pickRate = guide.PickRate,
                    summary = guide.MayhemBalanceSummary ?? guide.BaseBalanceSummary,
                    skills = guide.SkillOrder,
                    starter = guide.StarterItems == null ? new string[0] : guide.StarterItems.Take(5).Select(x => x.Name).ToArray(),
                    boots = guide.BootItems == null ? new string[0] : guide.BootItems.Take(3).Select(x => x.Name).ToArray(),
                    core = guide.CoreItems == null ? new string[0] : guide.CoreItems.Take(8).ToArray(),
                    augments = augmentRows.Select((x, index) => new {
                        id = x.Id, assetKey = "augment:" + index, rank = x.Rank, name = x.Name, rarity = x.RarityKind,
                        winRate = x.WinRate, pickRate = x.PickRate, games = x.Games, description = x.Description
                    }).ToArray()
                },
                guideLoading = snapshot.GuideLoading,
                buildLoading = snapshot.BuildLoading,
                guideError = snapshot.GuideError,
                buildError = snapshot.BuildError
            })) return;
            // Only advance the delta baseline after a successful bridge post.
            _publishedGuide = guide;
            _publishedGuideChampionId = snapshot.LocalChampionId;
            var key = string.Join(",", iconIds);
            if (!string.Equals(key, _lastIconKey, StringComparison.Ordinal))
            {
                _lastIconKey = key;
                _iconGeneration++;
                _iconRequests.Renew();
                _ = LoadIconsAsync(iconIds, _iconGeneration);
            }
        }

        private async Task LoadIconsAsync(int[] ids, int generation)
        {
            using (var request = _iconRequests.Acquire())
            {
                if (request == null || !Current(generation)) return;
                foreach (var id in ids.Take(20))
                {
                    if (!Current(generation)) return;
                    try
                    {
                        var bytes = await _controller.LoadBenchChampionIconAsync(id, request.Token);
                        if (!Current(generation)) return;
                        var value = await MayhemThumbnailProjection.FromBenchBytesAsync(bytes, request.Token);
                        if (!Current(generation)) return;
                        if (value != null) Post(new { type = "icon", id, value });
                    }
                    catch (OperationCanceledException) { return; }
                    catch (ObjectDisposedException) { return; }
                    catch (Exception e) { AppLog.Info("Runtime Companion icon unavailable: " + e.GetType().Name); }
                }
            }
        }

        private bool CurrentAsset(int generation)
        {
            return !IsDisposed && !_unavailable && _ready && !_lifetimeToken.IsCancellationRequested && generation == _assetGeneration;
        }

        private async Task LoadRequestedAssetsAsync(string command)
        {
            if (command.Length > 2048) return;
            var parts = command.Split(new[] { ':' }, 3);
            int generation;
            if (parts.Length != 3 || !int.TryParse(parts[1], out generation) || !CurrentAsset(generation)) return;
            var assets = new List<KeyValuePair<string, string>>();
            foreach (var key in parts[2].Split(',').Take(24))
            {
                string reference;
                if (_visualCatalog.TryGetReference(key, out reference) && _requestedAssets.Add(key))
                    assets.Add(new KeyValuePair<string, string>(key, reference));
            }
            if (assets.Count == 0) return;
            using (var request = _assetRequests.Acquire())
            {
                if (request == null || !CurrentAsset(generation)) return;
                try { await _assetGate.WaitAsync(request.Token); }
                catch (OperationCanceledException) { return; }
                try
                {
                    foreach (var asset in assets)
                    {
                        if (!CurrentAsset(generation)) return;
                        try
                        {
                            using (var image = await _controller.LoadGuideAssetAsync(asset.Value, request.Token))
                            {
                                if (!CurrentAsset(generation) || image == null) continue;
                                var value = await MayhemThumbnailProjection.FromGuideAsync(image, false, request.Token);
                                if (!CurrentAsset(generation)) return;
                                if (value != null) Post(new { type = "asset", generation, key = asset.Key, value });
                            }
                        }
                        catch (OperationCanceledException) { return; }
                        catch (ObjectDisposedException) { return; }
                        catch (Exception e) { AppLog.Info("Runtime Companion visual unavailable: " + e.GetType().Name); }
                    }
                }
                finally { _assetGate.Release(); }
            }
        }

        private bool Current(int generation)
        {
            return !IsDisposed && !_unavailable && _ready &&
                !_lifetimeToken.IsCancellationRequested && generation == _iconGeneration;
        }

        private async Task RefreshAsync()
        {
            if (!_ready || _refreshing || IsDisposed || _unavailable || _lifetimeToken.IsCancellationRequested) return;
            _refreshing = true;
            try { await _controller.RefreshAsync(_lifetimeToken); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (Exception e) { AppLog.Info("Runtime Companion HTML refresh skipped: " + e.GetType().Name); }
            finally { _refreshing = false; }
        }

        private string Copy(string key)
        {
            return LeagueRuntimeCompanionText.Get(_ui, key);
        }

        private bool Post(object payload)
        {
            if (!_ready || IsDisposed || _unavailable || _web.CoreWebView2 == null) return false;
            try
            {
                _web.CoreWebView2.PostWebMessageAsJson(_json.Serialize(payload));
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        private void ObserveVoice()
        {
            if (_resourcesReleased) return;
            var stamp = System.Diagnostics.Stopwatch.GetTimestamp();
            _voice?.Observe(_voiceSnapshot, _settings, _isChampSelect, stamp);
            if (_voice != null && _settings != null && (_settings.LeagueChampSelectVoiceMask & 7) != 0 &&
                _voiceSnapshot?.TimerSample?.RemainingAt(stamp) > 0)
            {
                if (!_voiceTimer.Enabled) _voiceTimer.Start();
            }
            else _voiceTimer.Stop();
        }

        private void HandleWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (IsDisposed || _unavailable) return;
            string command;
            try { command = e.TryGetWebMessageAsString(); }
            catch (ArgumentException) { return; }
            if (command == "shell-ready")
            {
                _documentReady = true;
                CompleteReady();
                return;
            }
            if (!_ready || string.IsNullOrWhiteSpace(command)) return;
            if (command.StartsWith("asset-request:", StringComparison.Ordinal)) { _ = LoadRequestedAssetsAsync(command); return; }
            if (command == "close") { Close(); return; }
            if (command == "timer-voice")
            {
                if (_voice != null && _settings != null)
                    _voice.ShowMenu(this, new Point(100, 25), _settings, _ui, ObserveVoice);
                return;
            }
            if (command == "pin")
            {
                TopMost = !TopMost;
                if (_settings != null) { _settings.LeagueRuntimeCompanionPinned = TopMost; _settings.Save(); }
                Post(new { type = "window", collapsed = _collapsed, pinned = TopMost });
                return;
            }
            if (command == "collapse")
            {
                _collapsed = !_collapsed;
                FitToMonitor(Screen.FromRectangle(Bounds).WorkingArea);
                Location = Constrain(Location);
                if (_settings != null) { _settings.LeagueRuntimeCompanionCollapsed = _collapsed; _settings.Save(); }
                Post(new { type = "window", collapsed = _collapsed, pinned = TopMost });
                return;
            }
            if (command.StartsWith("drag-start:", StringComparison.Ordinal))
            {
                Point pos;
                if (!TryPoint(command.Substring(11), out pos)) return;
                _dragging = true;
                _dragStart = pos;
                _windowStart = Location;
                return;
            }
            if (command.StartsWith("drag-move:", StringComparison.Ordinal) && _dragging)
            {
                Point pos;
                if (TryPoint(command.Substring(10), out pos))
                    Location = Constrain(new Point(_windowStart.X + pos.X - _dragStart.X,
                        _windowStart.Y + pos.Y - _dragStart.Y));
                return;
            }
            if (command == "drag-end")
            {
                _dragging = false;
                SaveLocation();
                return;
            }
            if (command == "quit:yes") { _ = QuitAsync(); return; }
            if (command.StartsWith("mute:all:", StringComparison.Ordinal))
            {
                int revision;
                if (int.TryParse(command.Substring(9), out revision) && revision == _controller.CurrentSnapshot.ChoiceRevision)
                    _ = MuteAllAsync();
                return;
            }
            if (command == "draft-swaps:read") { _ = ReadDraftSwapsAsync(); return; }
            if (command == "team-boost:read") { _ = ReadTeamBoostAsync(); return; }
            if (command.StartsWith("draft-swaps:apply:", StringComparison.Ordinal))
            {
                var parts = command.Split(':');
                int revision, index, action;
                if (parts.Length == 5 && int.TryParse(parts[2], out revision) &&
                    int.TryParse(parts[3], out index) && int.TryParse(parts[4], out action) &&
                    Enum.IsDefined(typeof(LeagueDraftSwapAction), action))
                    _ = HandleDraftSwapAsync(revision, index, (LeagueDraftSwapAction)action);
                return;
            }
            if (command.StartsWith("reroll:", StringComparison.Ordinal) || command.StartsWith("mastery-choice:", StringComparison.Ordinal))
            {
                var mastery = command.StartsWith("mastery-choice:", StringComparison.Ordinal);
                int revision;
                if (int.TryParse(command.Substring(mastery ? 15 : 7), out revision)) _ = RerollOrMasteryAsync(revision, mastery);
                return;
            }
            if (command.StartsWith("swap:", StringComparison.Ordinal) ||
                command.StartsWith("pick:", StringComparison.Ordinal))
            {
                int id, revision;
                var parts = command.Split(':');
                if (parts.Length == 3 && int.TryParse(parts[1], out id) &&
                    int.TryParse(parts[2], out revision))
                    _ = SwapAsync(id, parts[0] == "pick", revision);
                return;
            }
            if (command.StartsWith("apply:", StringComparison.Ordinal))
            {
                var parts = command.Split(':');
                int revision;
                if (parts.Length == 3 && int.TryParse(parts[2], out revision) &&
                    (parts[1] == "runes" || parts[1] == "spells" || parts[1] == "items"))
                    _ = ApplyBuildAsync(parts[1], revision);
            }
        }

        private static bool TryPoint(string value, out Point point)
        {
            point = Point.Empty;
            var values = value.Split(',');
            int x, y;
            if (values.Length != 2 || !int.TryParse(values[0], out x) ||
                !int.TryParse(values[1], out y)) return false;
            point = new Point(x, y);
            return true;
        }

        private void SaveLocation()
        {
            if (_settings == null) return;
            _settings.LeagueRuntimeCompanionX = Left;
            _settings.LeagueRuntimeCompanionY = Top;
            _settings.Save();
        }

        private async Task SwapAsync(int championId, bool initialPick, int revision)
        {
            if (_busy || championId <= 0) return;
            var state = _controller.CurrentSnapshot;
            if (!state.SessionAvailable || !state.CanChoose(championId) ||
                state.InitialCardSelection != initialPick || state.ChoiceRevision != revision) return;
            _busy = true;
            PublishSnapshot(state);
            Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.WebSwapBusy) });
            try
            {
                var result = await _controller.TryChooseAsync(championId, state, _lifetimeToken);
                Post(new { type = "status", message = result != null && result.Success ?
                    Copy(LeagueRuntimeCompanionUiTextKeys.WebSwapSuccess) : Copy(LeagueRuntimeCompanionUiTextKeys.WebSwapRejected) });
                await RefreshAsync();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Runtime Companion HTML swap failed: " + error.GetType().Name);
                Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.WebSwapFailed) });
            }
            finally { _busy = false; PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private async Task ApplyBuildAsync(string target, int revision)
        {
            if (_busy) return;
            var snapshot = _controller.CurrentSnapshot;
            if (!snapshot.CanApplyBuild || snapshot.BuildRevision != revision ||
                (target == "runes" && !snapshot.AllowsRunes) ||
                (target == "items" ? !_controller.SupportsItemSetApply : !_controller.SupportsBuildApply)) return;
            _busy = true;
            PublishSnapshot(snapshot);
            try
            {
                if (target == "items")
                {
                    var items = await _controller.PrepareItemSetAsync(revision, _lifetimeToken);
                    if (items == null || !items.HasItems)
                    {
                        Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.ItemSetUnavailable) });
                        return;
                    }
                    var result = await _controller.ApplyItemSetAsync(items, revision, _lifetimeToken);
                    Post(new { type = "status", message = result != null && result.Succeeded ?
                        Copy(LeagueRuntimeCompanionUiTextKeys.ItemSetSucceeded) :
                        Copy(LeagueRuntimeCompanionUiTextKeys.ItemSetFailed) });
                }
                else
                {
                    var kind = target == "runes" ? LeagueRuntimeCompanionApplyTarget.Runes :
                        LeagueRuntimeCompanionApplyTarget.SummonerSpells;
                    var preparation = await _controller.PrepareApplyAsync(kind, revision, _lifetimeToken);
                    if (preparation == null || !preparation.IsUsable)
                    {
                        Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.WebApplyMissing) });
                        return;
                    }
                    var result = await _controller.ApplyPreparedAsync(preparation, _lifetimeToken);
                    var applied = result != null && (kind == LeagueRuntimeCompanionApplyTarget.Runes ?
                        result.RunesApplied : result.SpellsApplied);
                    Post(new { type = "status", message = applied ?
                        Copy(LeagueRuntimeCompanionUiTextKeys.WebApplySuccess) :
                        Copy(LeagueRuntimeCompanionUiTextKeys.WebApplyRejected) });
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                AppLog.Info("Runtime Companion HTML apply failed: " + e.GetType().Name);
                Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.WebApplyFailed) });
            }
            finally
            {
                _busy = false;
                if (!IsDisposed && !_lifetimeToken.IsCancellationRequested)
                {
                    PublishSnapshot(_controller.CurrentSnapshot);
                    _ = RefreshAsync();
                }
            }
        }

        private async Task QuitAsync()
        {
            if (_busy || !_controller.SupportsChampSelectQuit || !_controller.CurrentSnapshot.CanQuit) return;
            _busy = true;
            PublishSnapshot(_controller.CurrentSnapshot);
            try
            {
                var result = await _controller.QuitChampSelectAsync(_lifetimeToken);
                Post(new { type = "status", message = result != null && result.Success ?
                    Copy(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectSucceeded) : Copy(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectBlocked) });
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                AppLog.Info("Runtime Companion HTML quit failed: " + e.GetType().Name);
                Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectFailed) });
            }
            finally { _busy = false; PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private async Task ReadTeamBoostAsync()
        {
            if (_busy) return;
            var expected = _controller.CurrentSnapshot;
            if (expected.QuickPickState?.CanReadTeamBoost != true) return;
            _busy = true;
            PublishSnapshot(expected);
            try
            {
                var quote = await _controller.ReadTeamBoostQuoteAsync(expected, _lifetimeToken);
                var latest = _controller.CurrentSnapshot.QuickPickState;
                if (!IsDisposed && latest?.CanReadTeamBoost == true && expected.QuickPickState.SameDraft(latest))
                    Post(new { type = "status", message = LeagueRuntimeCompanionText.FormatTeamBoost(quote, Copy) });
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Runtime Companion HTML boost quote failed: " + error.GetType().Name);
                if (!IsDisposed) Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.TeamBoostUnavailable) });
            }
            finally { _busy = false; if (!IsDisposed) PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private async Task ReadDraftSwapsAsync()
        {
            if (_busy || !_controller.SupportsDraftSwaps) return;
            _busy = true;
            var expected = _controller.CurrentSnapshot;
            PublishSnapshot(expected);
            try
            {
                _swapItems = await _controller.ReadDraftSwapsAsync(expected, _lifetimeToken);
                _swapSnapshot = expected;
                _swapListExpires = DateTime.UtcNow.AddSeconds(10);
                _swapListRevision++;
                Post(new { type = "draft-swaps", revision = _swapListRevision, choiceRevision = expected.ChoiceRevision,
                    empty = Copy(LeagueRuntimeCompanionUiTextKeys.SwapNone),
                    rows = _swapItems.Select((item, index) => new { index,
                        label = Copy(LeagueRuntimeCompanionText.SwapKindKey(item.Kind)) +
                            (item.Kind == LeagueDraftSwapKind.Champion && item.RequestedChampionId > 0
                                ? " #" + item.RequestedChampionId.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty) +
                            (item.IsProposal ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                Copy(LeagueRuntimeCompanionUiTextKeys.SwapTargetFormat), item.TargetCellId + 1) +
                                (string.IsNullOrWhiteSpace(item.TargetName) ? string.Empty : " · " + item.TargetName) : string.Empty),
                        actions = new[] { LeagueDraftSwapAction.Accept, LeagueDraftSwapAction.Decline, LeagueDraftSwapAction.Cancel, LeagueDraftSwapAction.Clear, LeagueDraftSwapAction.Request }
                            .Where(item.Allows).Select(action => new { value = (int)action,
                                label = Copy(LeagueRuntimeCompanionText.SwapActionKey(action)) }).ToArray() }).ToArray() });
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                _swapItems = Array.Empty<LeagueDraftSwapObservation>();
                AppLog.Info("Runtime Companion HTML swap list failed: " + error.GetType().Name);
                Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.SwapUnverified) });
            }
            finally { _busy = false; PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private async Task HandleDraftSwapAsync(int revision, int index, LeagueDraftSwapAction action)
        {
            if (_busy || revision != _swapListRevision || DateTime.UtcNow > _swapListExpires ||
                _swapSnapshot == null || _swapSnapshot.ChoiceRevision != _controller.CurrentSnapshot.ChoiceRevision ||
                index < 0 || index >= _swapItems.Length || !_swapItems[index].Allows(action)) return;
            var item = _swapItems[index];
            var expected = _swapSnapshot;
            _swapItems = Array.Empty<LeagueDraftSwapObservation>();
            _swapSnapshot = null;
            _busy = true;
            PublishSnapshot(_controller.CurrentSnapshot);
            try
            {
                var result = await _controller.TryHandleDraftSwapAsync(expected, item, action, _lifetimeToken);
                Post(new { type = "status", message = Copy(result.Success ? LeagueRuntimeCompanionUiTextKeys.SwapConfirmed :
                    LeagueRuntimeCompanionUiTextKeys.SwapUnverified) });
                await _controller.RefreshAsync(_lifetimeToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Runtime Companion HTML swap failed: " + error.GetType().Name);
                Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.SwapUnverified) });
            }
            finally { _busy = false; PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private async Task RerollOrMasteryAsync(int revision, bool mastery)
        {
            var expected = _controller.CurrentSnapshot;
            if (_busy || expected.ChoiceRevision != revision ||
                (mastery ? !expected.CanChooseMastery : !_controller.SupportsReroll || !expected.CanReroll)) return;
            var success = mastery ? LeagueRuntimeCompanionUiTextKeys.MasteryChosen : LeagueRuntimeCompanionUiTextKeys.RerollSuccess;
            var unverified = mastery ? LeagueRuntimeCompanionUiTextKeys.MasteryUnavailable : LeagueRuntimeCompanionUiTextKeys.RerollUnverified;
            _busy = true;
            PublishSnapshot(expected);
            try
            {
                var result = mastery ? await _controller.TryChooseMasteryAsync(expected, _lifetimeToken) :
                    await _controller.TryRerollAsync(expected, _lifetimeToken);
                Post(new { type = "status", message = Copy(result.Success ? success : unverified) });
                await _controller.RefreshAsync(_lifetimeToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                AppLog.Info("Runtime Companion HTML bench choice failed: " + e.GetType().Name);
                Post(new { type = "status", message = Copy(unverified) });
            }
            finally { _busy = false; PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private async Task MuteAllAsync()
        {
            if (_busy || !_controller.SupportsChampSelectMute || !_controller.CurrentSnapshot.SessionAvailable) return;
            _busy = true;
            PublishSnapshot(_controller.CurrentSnapshot);
            try
            {
                var result = await _controller.MuteAllChampSelectAsync(_lifetimeToken);
                Post(new { type = "status", message = result == null ? Copy(LeagueRuntimeCompanionUiTextKeys.MuteChampSelectFailed) : result.Summary });
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                AppLog.Info("Runtime Companion HTML mute failed: " + e.GetType().Name);
                Post(new { type = "status", message = Copy(LeagueRuntimeCompanionUiTextKeys.MuteChampSelectFailed) });
            }
            finally { _busy = false; PublishSnapshot(_controller.CurrentSnapshot); }
        }

        private void HandleClosed(object sender, FormClosedEventArgs args) { ReleaseCompanionResources(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseCompanionResources();
            base.Dispose(disposing);
        }

        private void ReleaseCompanionResources()
        {
            if (_resourcesReleased) return;
            _resourcesReleased = true;
            _snapshotDispatch.Stop();
            _ready = false;
            _unavailable = true;
            _assetGeneration++;
            _iconRequests.Stop();
            _assetRequests.Stop();
            _startupTimer.Stop();
            _refreshTimer.Stop();
            _controller.SnapshotChanged -= HandleSnapshotChanged;
            FacmThemeRuntime.ThemeChanged -= HandleSkinChanged;
            _startupTimer.Dispose();
            _refreshTimer.Dispose();
            _voiceTimer.Stop();
            _voiceTimer.Dispose();
            _voice?.Suspend();
            _voiceSnapshot = null;
            _iconGeneration++;
            try { _lifetime.Cancel(); }
            catch (ObjectDisposedException) { }
            _controller.Dispose();
            _lifetime.Dispose();
            if (_web.CoreWebView2 != null)
            {
                try { _web.CoreWebView2.WebMessageReceived -= HandleWebMessage; _web.CoreWebView2.Stop(); }
                catch (InvalidOperationException) { }
            }
            _web.Dispose();
        }
    }
}
