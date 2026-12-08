using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.Mayhem;
using FACM.Services;
using FACM.Theming;

namespace FACM.League
{
    /// <summary>
    /// Narrow Champion Select Runtime Companion presentation surface.
    ///
    /// The Form renders controller snapshots. It owns no Gameflow reader, OP.GG transport, Mayhem
    /// request orchestration or raw LCU/filesystem write path. Existing FACM owners remain authoritative.
    /// </summary>
    internal sealed class LeagueRuntimeCompanionForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);

        internal const int DesignWidth = 320;
        internal const int HeaderHeight = 36;
        internal const int ContextHeight = 82;
        internal const int BenchHeight = 104;
        internal const int BenchButtonHeight = 44;
        private const int BenchHostVerticalPadding = 2;
        private const int BenchControlVerticalMargin = 6;
        internal const int MinimumExpandedHeight = 360;
        internal const int MaximumExpandedHeight = 420;
        internal const int BodyContentWidth = 284;
        internal const int AugmentColumnTotalWidth = 268;
        private const int SectionWidth = 284;
        private const int SectionCaptionWidth = 72;
        private const int SectionContentX = 78;
        private const int SectionContentWidth = 206;
        private const int SectionActionContentWidth = 160;
        private const int RecommendationBaseHeight = 64;
        private const int MoreButtonTop = 33;
        private const int MoreButtonHeight = 24;
        private const int AlternativeRowHeight = 36;
        private const int AugmentPageSize = 5;
        private const int AugmentRowHeight = 36;
        private const int GuideTokenSize = 28;
        private const int GuideTokenGap = 4;
        private const int BenchColumns = 5;
        private const int BenchPageSize = 10;
        private const int SbHorz = 0;
        private const int SbVert = 1;

        private readonly LeagueRuntimeCompanionController _controller;
        private readonly UiTextCatalog _ui;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly System.Windows.Forms.Timer _countdownTimer;
        private LeagueRuntimeCompanionSnapshot _timerSnapshot;
        private bool _countdownReleased;
        private readonly AppSettings _voiceSettings;
        private readonly LeagueChampSelectVoiceReminder _voice;
        private readonly Func<bool> _isChampSelect;
        private readonly ToolTip _toolTip;
        private readonly Dictionary<int, Bitmap> _championIcons = new Dictionary<int, Bitmap>();

        private readonly Panel _header;
        private readonly Label _title;
        private readonly Label _status;
        private readonly Label _timerLabel;
        private readonly Button _quitButton;
        private readonly Button _muteButton;
        private readonly Button _pinButton;
        private readonly Button _collapseButton;
        private readonly Panel _context;
        private readonly Panel _benchHost;
        private readonly FlowLayoutPanel _benchPanel;
        private readonly Panel _body;
        private readonly Panel _bodyShell;
        private readonly Panel _scrollRail;
        private readonly Panel _scrollThumb;
        private readonly FlowLayoutPanel _sections;
        private readonly PictureBox _championIcon;
        private readonly Label _championTitle;
        private readonly Label _championMeta;
        private readonly Label _championStats;
        private readonly Label _contextStatus;
        private readonly RecommendationSection _recentUse;
        private readonly RecommendationSection _runes;
        private readonly RecommendationSection _spells;
        private readonly RecommendationSection _skills;
        private readonly RecommendationSection _starter;
        private readonly RecommendationSection _boots;
        private readonly RecommendationSection _core;
        private readonly RecommendationSection _counters;
        private readonly RecommendationSection _allyTeam;
        private readonly RecommendationSection _teamBoost;
        private readonly RecommendationSection _enemyTeam;
        private readonly RecommendationSection _composition;
        private LeagueDraftComposition _renderedComposition;
        private bool _renderedDraftWarning;
        private readonly Panel _aramBalanceSection;
        private readonly Label _aramBalanceText;
        private readonly Panel _aramBalanceRule;
        private readonly Panel _mayhemSection;
        private readonly Label _augmentTitle;
        private readonly FlowLayoutPanel _augmentRows;
        private readonly Button _augmentPrevButton;
        private readonly Button _augmentNextButton;
        private readonly Label _augmentPageLabel;
        private readonly Button _augmentAllButton;
        private readonly Button _augmentPrismButton;
        private readonly Button _augmentGoldButton;
        private readonly Button _augmentSilverButton;

        private bool _refreshing;
        private bool _actionBusy;
        private bool _surfaceConfirmed;
        private bool _collapsed;
        private bool _pinned = true;
        private int _expandedClientWidth;
        private int _expandedClientHeight;
        private int _collapsedClientHeight;
        private int _renderedChampionIconId;
        private int _renderedGuideChampionId;
        private MayhemChampionResult _renderedGuide;
        private string _renderedBuildFingerprint;
        private int _renderedBuildRevision;
        private Image _ownedGuideIcon;
        private bool _dragging;
        private Point _dragCursor;
        private Point _dragWindow;
        private IReadOnlyList<MayhemAugmentRow> _augmentSource = Array.Empty<MayhemAugmentRow>();
        private readonly List<Image> _ownedAugmentIcons = new List<Image>();
        private readonly List<Image> _ownedGuideSectionIcons = new List<Image>();
        private int _guideSectionRenderGeneration;
        private int _augmentPage;
        private int _augmentRenderGeneration;
        private string _augmentFilter = "all";
        private int _benchPage;
        private int _benchEpoch;
        private string _currentChampionTier;
        private string _benchRenderFingerprint;
        private string _draftTeamFingerprint;

        private sealed class BenchTarget
        {
            public int ChampionId { get; set; }
            public LeagueRuntimeCompanionSnapshot Snapshot { get; set; }
        }

        private sealed class RecommendationSection
        {
            public string Category { get; set; }
            public Panel Host { get; set; }
            public Label Value { get; set; }
            public FlowLayoutPanel Visuals { get; set; }
            public Label Evidence { get; set; }
            public Button Action { get; set; }
            public Button More { get; set; }
            public Panel Alternatives { get; set; }
            public Panel Rule { get; set; }
            public bool Expanded { get; set; }
            public bool GuideFallback { get; set; }
            public IReadOnlyList<LeagueBuildAdvisorRow> Rows { get; set; } = Array.Empty<LeagueBuildAdvisorRow>();
        }

        public LeagueRuntimeCompanionForm(
            LeagueBenchQuickPickService bench,
            ILeagueClientApi leagueClient,
            LeagueBuildAdvisorDataService advisor = null,
            LeagueBuildApplyService apply = null,
            LeagueItemSetService itemSet = null,
            LeaguePlayerDataService player = null, AppSettings voiceSettings = null,
            LeagueChampSelectVoiceReminder voice = null, Func<bool> isChampSelect = null)
        {
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            if (leagueClient == null) throw new ArgumentNullException(nameof(leagueClient));
            _controller = new LeagueRuntimeCompanionController(bench, leagueClient, advisor, apply, itemSet, player, isChampSelect);
            _ui = UiTextCatalog.Load();
            _voiceSettings = voiceSettings;
            _voice = voice;
            _isChampSelect = isChampSelect;

            Text = BuildWindowTitle();
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            ControlBox = false;
            TopMost = true;
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            Font = new Font(FacmThemeRuntime.Current.FontName, 9F);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Opacity = 0d;

            _expandedClientWidth = DesignWidth;
            _expandedClientHeight = ResolveExpandedHeight(Screen.FromPoint(Cursor.Position).WorkingArea.Height);
            _collapsedClientHeight = HeaderHeight;
            SetFixedClientSize(_expandedClientWidth, _expandedClientHeight);

            _header = new Panel
            {
                Dock = DockStyle.Top,
                Height = HeaderHeight,
                BackColor = FacmDesignSystem.Canvas,
                Cursor = Cursors.SizeAll
            };
            _title = new Label
            {
                Text = UiTextRuntime.Text(UiTextKeys.AppName),
                Location = new Point(10, 0),
                Size = new Size(80, HeaderHeight),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                ForeColor = FacmDesignSystem.Text,
                Font = new Font(FacmThemeRuntime.Current.FontName, 9F, FontStyle.Bold)
            };
            _timerLabel = new Label
            {
                Text = string.Empty,
                Location = new Point(94, 0),
                Size = new Size(60, HeaderHeight),
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                ForeColor = FacmDesignSystem.TextMuted,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F, FontStyle.Bold)
            };
            _status = new Label
            {
                Text = char.ConvertFromUtf32(0x25CF),
                Location = new Point(158, 0),
                Size = new Size(18, HeaderHeight),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoEllipsis = false,
                BackColor = Color.Transparent,
                ForeColor = FacmDesignSystem.TextMuted
            };
            _quitButton = CreateChromeButton(CompanionText(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectShort), 180, 32);
            _quitButton.ForeColor = FacmDesignSystem.Warning;
            _quitButton.Enabled = false;
            _quitButton.Click += async delegate { await QuitChampSelectAsync(); };
            _muteButton = CreateChromeButton(CompanionText(LeagueRuntimeCompanionUiTextKeys.MuteChampSelectShort), 148, 30);
            _muteButton.ForeColor = FacmDesignSystem.TextMuted;
            _muteButton.Enabled = false;
            _muteButton.Click += async delegate { await MuteAllChampSelectAsync(); };
            _pinButton = CreateChromeButton("↑", 216, 30);
            _pinButton.ForeColor = FacmDesignSystem.Accent;
            _pinButton.Click += delegate { TogglePin(); };
            _collapseButton = CreateChromeButton("−", 248, 30);
            _collapseButton.Click += delegate { SetCollapsed(!_collapsed); };
            var close = CreateChromeButton("×", 280, 32);
            close.Font = new Font("Segoe UI", 13F, FontStyle.Regular);
            close.Click += delegate { Close(); };

            _header.Controls.Add(_title);
            _header.Controls.Add(_timerLabel);
            _header.Controls.Add(_status);
            _header.Controls.Add(_quitButton);
            _header.Controls.Add(_muteButton);
            _header.Controls.Add(_pinButton);
            _header.Controls.Add(_collapseButton);
            _header.Controls.Add(close);
            WireDrag(_header);
            WireDrag(_title);

            _context = new Panel
            {
                Dock = DockStyle.Top,
                Height = ContextHeight,
                BackColor = FacmDesignSystem.CanvasRaised,
                Padding = new Padding(8, 6, 8, 6)
            };
            _championIcon = new PictureBox
            {
                Location = new Point(8, 11),
                Size = new Size(44, 44),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = FacmDesignSystem.SurfaceRaised
            };
            FacmDesignSystem.Round(_championIcon, FacmDesignSystem.ControlRadius);
            _championIcon.Paint += (sender, args) => DrawPortraitRating(
                args.Graphics, _championIcon.ClientRectangle, _championIcon.Font, _currentChampionTier);
            _championTitle = new Label
            {
                Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionWaiting),
                Location = new Point(60, 4),
                Size = new Size(252, 24),
                AutoEllipsis = true,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 11F, FontStyle.Bold)
            };
            _championMeta = new Label
            {
                Text = string.Empty,
                Location = new Point(60, 29),
                Size = new Size(252, 16),
                AutoEllipsis = true,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F)
            };
            _championStats = new Label
            {
                Text = string.Empty,
                Location = new Point(60, 46),
                Size = new Size(252, 16),
                AutoEllipsis = true,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F)
            };
            _contextStatus = new Label
            {
                Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildWaiting),
                Location = new Point(60, 63),
                Size = new Size(252, 15),
                AutoEllipsis = true,
                ForeColor = FacmDesignSystem.Accent,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F)
            };
            _context.Controls.Add(_championIcon);
            _context.Controls.Add(_championTitle);
            _context.Controls.Add(_championMeta);
            _context.Controls.Add(_championStats);
            _context.Controls.Add(_contextStatus);

            _benchHost = new Panel
            {
                Dock = DockStyle.Top,
                Height = BenchHeight,
                BackColor = FacmDesignSystem.Canvas,
                Padding = new Padding(8, BenchHostVerticalPadding, 8, BenchHostVerticalPadding),
                Visible = false
            };
            _benchPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoScroll = false,
                BackColor = FacmDesignSystem.Canvas,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            _benchHost.Controls.Add(_benchPanel);

            _body = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = FacmDesignSystem.Canvas,
                Padding = new Padding(8, 2, 8, 4)
            };
            _sections = new FlowLayoutPanel
            {
                Location = Point.Empty,
                Width = SectionWidth,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = FacmDesignSystem.Canvas,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            _recentUse = CreateRecommendationSection(
                "recent-use",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUse),
                null);
            _runes = CreateRecommendationSection(
                "runes",
                LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Runes),
                CompanionText(LeagueRuntimeCompanionUiTextKeys.ApplyShort));
            _spells = CreateRecommendationSection(
                "summoner-spells",
                LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Spells),
                CompanionText(LeagueRuntimeCompanionUiTextKeys.ApplyShort));
            _skills = CreateRecommendationSection(
                "skills",
                LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Skills),
                null);
            _starter = CreateRecommendationSection(
                "starter-items",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.StarterItems),
                null);
            _boots = CreateRecommendationSection(
                "boots",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.Boots),
                null);
            _core = CreateRecommendationSection(
                "core-items",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.CoreItems),
                CompanionText(LeagueRuntimeCompanionUiTextKeys.ImportShort));
            _counters = CreateRecommendationSection(
                "counters",
                LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Counters),
                null);
            _allyTeam = CreateRecommendationSection(
                "ally-team",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.AllyTeam),
                CompanionText(LeagueRuntimeCompanionUiTextKeys.SwapMenu));
            _enemyTeam = CreateRecommendationSection(
                "enemy-team",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.EnemyTeam),
                null);

            _composition = CreateRecommendationSection("composition", CompanionText(LeagueRuntimeCompanionUiTextKeys.Composition), null);
            _composition.Value.Height = 54;
            _composition.Evidence.Top = 60;

            _runes.Action.Click += async delegate { await ApplyLoadoutAsync(LeagueRuntimeCompanionApplyTarget.Runes, _runes); };
            _spells.Action.Click += async delegate { await ApplyLoadoutAsync(LeagueRuntimeCompanionApplyTarget.SummonerSpells, _spells); };
            _core.Action.Click += async delegate { await ImportItemSetAsync(); };
            _allyTeam.Action.Click += async delegate { await ShowDraftSwapsAsync(); };

            _sections.Controls.Add(_recentUse.Host);
            foreach (var section in RecommendationSections()) _sections.Controls.Add(section.Host);
            _sections.Controls.Add(_allyTeam.Host);
            _teamBoost = CreateRecommendationSection("team-boost",
                CompanionText(LeagueRuntimeCompanionUiTextKeys.TeamBoostQuote),
                CompanionText(LeagueRuntimeCompanionUiTextKeys.TeamBoostQuote));
            _teamBoost.Host.Visible = false;
            _teamBoost.Action.Click += async delegate { await ShowTeamBoostAsync(); };
            _sections.Controls.Add(_teamBoost.Host);
            _sections.Controls.Add(_enemyTeam.Host);
            _sections.Controls.Add(_composition.Host);

            _aramBalanceSection = new Panel
            {
                Width = SectionWidth,
                Height = 82,
                Margin = Padding.Empty,
                BackColor = FacmDesignSystem.Canvas,
                Visible = false
            };
            var aramBalanceTitle = new Label
            {
                Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.AramBaseBalance),
                Location = new Point(0, 4),
                Size = new Size(SectionWidth, 18),
                AutoEllipsis = false,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F, FontStyle.Bold)
            };
            _aramBalanceText = new Label
            {
                Text = string.Empty,
                Location = new Point(0, 26),
                Size = new Size(SectionWidth, 46),
                AutoEllipsis = false,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8.2F)
            };
            _aramBalanceRule = new Panel
            {
                Location = new Point(0, 81),
                Size = new Size(SectionWidth, 1),
                BackColor = FacmDesignSystem.BorderSoft
            };
            _aramBalanceSection.Controls.Add(aramBalanceTitle);
            _aramBalanceSection.Controls.Add(_aramBalanceText);
            _aramBalanceSection.Controls.Add(_aramBalanceRule);
            _sections.Controls.Add(_aramBalanceSection);

            _mayhemSection = new Panel
            {
                Width = SectionWidth, Height = 226, Margin = Padding.Empty,
                BackColor = FacmDesignSystem.Canvas, Visible = false
            };
            _augmentTitle = new Label
            {
                Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.MayhemAugments),
                Location = new Point(0, 7), Size = new Size(176, 20), AutoEllipsis = true,
                ForeColor = FacmDesignSystem.Text, BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 9F, FontStyle.Bold)
            };
            _augmentPrevButton = CreateInlineButton("‹", new Point(184, 3), new Size(24, 24));
            _augmentPageLabel = new Label
            {
                Location = new Point(208, 5), Size = new Size(48, 20), TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = FacmDesignSystem.TextMuted, BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 7.8F)
            };
            _augmentNextButton = CreateInlineButton("›", new Point(258, 3), new Size(24, 24));
            _augmentPrevButton.Click += delegate { SetAugmentPage(_augmentPage - 1); };
            _augmentNextButton.Click += delegate { SetAugmentPage(_augmentPage + 1); };
            _augmentAllButton = CreateInlineButton(MayhemUiCopy.AugmentAll, new Point(0, 35), new Size(44, 22));
            _augmentPrismButton = CreateInlineButton(MayhemUiCopy.Prism, new Point(50, 35), new Size(44, 22));
            _augmentGoldButton = CreateInlineButton(MayhemUiCopy.Gold, new Point(100, 35), new Size(44, 22));
            _augmentSilverButton = CreateInlineButton(MayhemUiCopy.Silver, new Point(150, 35), new Size(44, 22));
            foreach (var filter in new[] { _augmentAllButton, _augmentPrismButton, _augmentGoldButton, _augmentSilverButton })
                filter.Visible = false;
            _augmentAllButton.Click += delegate { SetAugmentFilter("all"); };
            _augmentPrismButton.Click += delegate { SetAugmentFilter("prism"); };
            _augmentGoldButton.Click += delegate { SetAugmentFilter("gold"); };
            _augmentSilverButton.Click += delegate { SetAugmentFilter("silver"); };
            var augmentRule = new Panel
            {
                Location = new Point(0, 31), Size = new Size(SectionWidth, 1), BackColor = FacmDesignSystem.BorderSoft
            };
            _augmentRows = new FlowLayoutPanel
            {
                Location = new Point(0, 38), Size = new Size(SectionWidth, AugmentPageSize * AugmentRowHeight),
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = false,
                Margin = Padding.Empty, Padding = Padding.Empty, BackColor = FacmDesignSystem.Canvas
            };
            _mayhemSection.Controls.Add(_augmentTitle);
            _mayhemSection.Controls.Add(_augmentPrevButton);
            _mayhemSection.Controls.Add(_augmentPageLabel);
            _mayhemSection.Controls.Add(_augmentNextButton);
            _mayhemSection.Controls.Add(_augmentAllButton);
            _mayhemSection.Controls.Add(_augmentPrismButton);
            _mayhemSection.Controls.Add(_augmentGoldButton);
            _mayhemSection.Controls.Add(_augmentSilverButton);
            _mayhemSection.Controls.Add(augmentRule);
            _mayhemSection.Controls.Add(_augmentRows);
            _sections.Controls.Add(_mayhemSection);
            _body.Controls.Add(_sections);

            _bodyShell = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = FacmDesignSystem.Canvas
            };
            _scrollRail = new Panel
            {
                Dock = DockStyle.Right,
                Width = 4,
                BackColor = FacmDesignSystem.CanvasRaised,
                Visible = false,
                TabStop = false
            };
            _scrollThumb = new Panel
            {
                BackColor = FacmDesignSystem.Accent,
                TabStop = false
            };
            _scrollRail.Controls.Add(_scrollThumb);
            _bodyShell.Controls.Add(_body);
            _bodyShell.Controls.Add(_scrollRail);

            _body.HandleCreated += delegate { HideNativeBodyScrollBars(); };
            _body.Layout += delegate { HideNativeBodyScrollBars(); UpdateScrollIndicator(); };
            _body.Scroll += delegate { UpdateScrollIndicator(); };
            _body.MouseWheel += delegate { UpdateScrollIndicator(); };
            _body.Resize += delegate { UpdateScrollIndicator(); };
            _sections.SizeChanged += delegate { HideNativeBodyScrollBars(); UpdateScrollIndicator(); };
            _scrollRail.Resize += delegate { UpdateScrollIndicator(); };

            Controls.Add(_bodyShell);
            Controls.Add(_benchHost);
            Controls.Add(_context);
            Controls.Add(_header);

            _toolTip = new ToolTip { ShowAlways = true, AutomaticDelay = 120 };
            _toolTip.SetToolTip(_status, CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildWaiting));
            _toolTip.SetToolTip(_body, CompanionText(LeagueRuntimeCompanionUiTextKeys.ScrollForMore));
            _toolTip.SetToolTip(_scrollRail, CompanionText(LeagueRuntimeCompanionUiTextKeys.ScrollForMore));
            _quitButton.AccessibleName = CompanionText(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectTooltip);
            _pinButton.AccessibleName = CompanionText(LeagueRuntimeCompanionUiTextKeys.Unpin);
            _collapseButton.AccessibleName = CompanionText(LeagueRuntimeCompanionUiTextKeys.Collapse);
            close.AccessibleName = _ui.Get(UiTextKeys.Close);
            _toolTip.SetToolTip(_quitButton, CompanionText(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectTooltip));
            _toolTip.SetToolTip(_augmentPrevButton, CompanionText(LeagueRuntimeCompanionUiTextKeys.PreviousPage));
            _toolTip.SetToolTip(_augmentNextButton, CompanionText(LeagueRuntimeCompanionUiTextKeys.NextPage));
            _augmentPrevButton.AccessibleName = CompanionText(LeagueRuntimeCompanionUiTextKeys.PreviousPage);
            _augmentNextButton.AccessibleName = CompanionText(LeagueRuntimeCompanionUiTextKeys.NextPage);
            _toolTip.SetToolTip(_pinButton, CompanionText(LeagueRuntimeCompanionUiTextKeys.Unpin));
            _toolTip.SetToolTip(_collapseButton, CompanionText(LeagueRuntimeCompanionUiTextKeys.Collapse));
            if (_voice != null && _voiceSettings != null)
            {
                _timerLabel.Cursor = Cursors.Hand;
                _timerLabel.AccessibleName = CompanionText(LeagueRuntimeCompanionUiTextKeys.VoiceReminder);
                _timerLabel.Click += delegate { _voice.ShowMenu(_timerLabel, new Point(0, _timerLabel.Height), _voiceSettings, _ui); };
            }
            _countdownTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _countdownTimer.Tick += delegate { RenderChampSelectTimer(_timerSnapshot); };
            _pollTimer = new System.Windows.Forms.Timer { Interval = 650 };
            _pollTimer.Tick += async delegate { await RefreshSnapshotAsync(); };
            _controller.SnapshotChanged += HandleSnapshotChanged;
            Shown += HandleShown;
            FormClosed += HandleClosed;
            Disposed += delegate { ReleaseCountdown(); };
            ResetRecommendationSections();
            HideRecommendationSection(_recentUse);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        internal static int ResolveExpandedHeight(int workingAreaHeight)
        {
            var usable = Math.Max(1, workingAreaHeight - 32);
            var compactCap = Math.Max(1, (int)Math.Round(workingAreaHeight * 0.70, MidpointRounding.AwayFromZero));
            var available = Math.Min(usable, compactCap);
            if (available < MinimumExpandedHeight) return available;
            return Math.Min(MaximumExpandedHeight, available);
        }

        private IEnumerable<RecommendationSection> RecommendationSections()
        {
            return new[] { _runes, _spells, _skills, _starter, _boots, _core, _counters };
        }

        private void HandleShown(object sender, EventArgs e)
        {
            _expandedClientWidth = ClientSize.Width;
            _expandedClientHeight = ClientSize.Height;
            _collapsedClientHeight = _header.Height;
            FacmDesignSystem.Round(this, FacmDesignSystem.WindowRadius);
            _pollTimer.Start();
            _ = RefreshSnapshotAsync();
        }

        private async Task RefreshSnapshotAsync()
        {
            if (_refreshing || IsDisposed || _lifetime.IsCancellationRequested) return;
            _refreshing = true;
            try
            {
                await _controller.RefreshAsync(_lifetime.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion refresh skipped: " + exception.Message);
                if (!IsDisposed)
                    SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildUnavailable), FacmDesignSystem.Warning);
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void HandleSnapshotChanged(object sender, LeagueRuntimeCompanionUpdateEventArgs e)
        {
            var snapshot = e == null ? null : e.Snapshot;
            if (snapshot == null || IsDisposed || _lifetime.IsCancellationRequested) return;
            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(delegate {
                        if (!IsDisposed && !_lifetime.IsCancellationRequested) ApplySnapshot(_controller.CurrentSnapshot);
                    }));
                    return;
                }
                ApplySnapshot(snapshot);
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void ApplySnapshot(LeagueRuntimeCompanionSnapshot snapshot)
        {
            if (snapshot == null || IsDisposed) return;

            _timerSnapshot = snapshot;
            RenderChampSelectTimer(snapshot);
            RenderDraftTeams(snapshot);
            RenderComposition(snapshot);
            RenderRecentChampion(snapshot);
            var hasContext = snapshot.HasVisibleChampSelectContext;
            if (hasContext && !_surfaceConfirmed)
            {
                _surfaceConfirmed = true;
                Opacity = 1d;
            }

            if (_currentChampionTier != snapshot.CurrentChampionTier)
            {
                _currentChampionTier = snapshot.CurrentChampionTier;
                _championIcon.Invalidate();
            }
            if (snapshot.HasBenchSurface) RenderBench(snapshot);
            else
            {
                _benchHost.Visible = false;
                ClearBenchButtons();
            }

            _renderedBuildRevision = snapshot.BuildRevision;
            if (snapshot.Build == null && _renderedBuildFingerprint != null)
            {
                _renderedBuildFingerprint = null;
                foreach (var section in RecommendationSections()) HideRecommendationSection(section);
                _championMeta.Text = string.Empty;
                _championStats.Text = string.Empty;
                _renderedGuide = null;
            }
            if (snapshot.Build != null)
                RenderBuild(snapshot.Build, snapshot.BuildLoading, snapshot.BuildError);
            else if (snapshot.BuildLoading)
                SetBuildLoadingState(snapshot.LocalChampionId);
            else if (!string.IsNullOrWhiteSpace(snapshot.BuildError))
                SetBuildUnavailableState();
            else if (hasContext && snapshot.LocalChampionId <= 0 && _renderedBuildFingerprint == null)
                SetChampionWaitingState();

            if (snapshot.GuideKind == LeagueRuntimeCompanionGuideKind.Mayhem)
                _runes.Host.Visible = false;
            SetActionButtonsEnabled(!_actionBusy);

            if (snapshot.GuideChampionId > 0 && snapshot.GuideChampionId != _renderedGuideChampionId)
            {
                _renderedGuideChampionId = snapshot.GuideChampionId;
                _renderedGuide = null;
            }

            if (snapshot.GuideLoading && snapshot.Build == null)
            {
                _contextStatus.ForeColor = FacmDesignSystem.Accent;
                _contextStatus.Text = MayhemUiCopy.ReadingLatest;
            }
            else if (!string.IsNullOrWhiteSpace(snapshot.GuideError) && snapshot.Build == null)
            {
                _contextStatus.ForeColor = FacmDesignSystem.Warning;
                _contextStatus.Text = snapshot.GuideError;
            }

            if (snapshot.HasGuide && !ReferenceEquals(_renderedGuide, snapshot.Guide))
            {
                _renderedGuide = snapshot.Guide;
                RenderGuideFallbackAndAugments(snapshot.Guide, snapshot.HasBuild);
            }
            else if (!snapshot.HasGuide && !snapshot.GuideLoading && _renderedGuide != null)
            {
                // Queue/mode changes or a failed version-bound refresh can withdraw a guide.
                // Clear only presentation that was owned by that guide so stale ARAM/Mayhem
                // content never survives into the next context.
                _renderedGuide = null;
                _renderedGuideChampionId = snapshot.GuideChampionId;
                ClearGuidePresentation();
            }

            var warning = CompanionText(LeagueRuntimeCompanionUiTextKeys.DraftObservationInterrupted);
            if (snapshot.DraftObservationInterrupted)
            {
                _renderedDraftWarning = true;
                _contextStatus.Text = warning;
                _contextStatus.ForeColor = FacmDesignSystem.Warning;
                SetStatus(warning, FacmDesignSystem.Warning);
            }
            else
            {
                if (_renderedDraftWarning && string.Equals(_contextStatus.Text, warning, StringComparison.Ordinal))
                {
                    _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildWaiting);
                    _contextStatus.ForeColor = FacmDesignSystem.TextMuted;
                    SetStatus(_contextStatus.Text, FacmDesignSystem.TextMuted);
                }
                _renderedDraftWarning = false;
                if (!hasContext)
                    SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildWaiting), FacmDesignSystem.TextMuted);
            }
        }

        private void RenderChampSelectTimer(LeagueRuntimeCompanionSnapshot snapshot)
        {
            if (_countdownReleased || IsDisposed) return;
            var sample = snapshot?.SessionAvailable == true ? snapshot.TimerSample : null;
            var stamp = System.Diagnostics.Stopwatch.GetTimestamp();
            var remaining = sample?.RemainingAt(stamp);
            _voice?.Observe(snapshot, _voiceSettings, _isChampSelect, stamp);
            if (!remaining.HasValue)
            {
                _countdownTimer.Stop();
                var empty = _voice != null && _voiceSettings != null ? "—" : string.Empty;
                if (_timerLabel.Text != empty)
                {
                    _timerLabel.Text = empty;
                    _toolTip.SetToolTip(_timerLabel, _voice != null && _voiceSettings != null ?
                        CompanionText(LeagueRuntimeCompanionUiTextKeys.VoiceReminder) : string.Empty);
                }
                return;
            }
            if (!_countdownTimer.Enabled) _countdownTimer.Start();
            var text = LeagueChampSelectTimerSample.Format(remaining.Value, sample.Precise);
            if (_timerLabel.Text != text)
            {
                _timerLabel.Text = text;
                _timerLabel.ForeColor = remaining.Value <= 5000 ? FacmDesignSystem.Warning : FacmDesignSystem.TextMuted;
                _toolTip.SetToolTip(_timerLabel, FirstNonEmpty(snapshot.TimerPhase, text) + " · " + text +
                    (_voice != null && _voiceSettings != null ? " · " + CompanionText(LeagueRuntimeCompanionUiTextKeys.VoiceReminder) : string.Empty));
            }
        }

        private void RenderRecentChampion(LeagueRuntimeCompanionSnapshot snapshot)
        {
            var recent = snapshot == null ? null : snapshot.RecentChampion;
            if (snapshot == null || snapshot.LocalChampionId <= 0 || recent == null ||
                recent.ChampionId != snapshot.LocalChampionId ||
                string.Equals(recent.Status, "unavailable", StringComparison.OrdinalIgnoreCase))
            {
                HideRecommendationSection(_recentUse);
                return;
            }

            _recentUse.Host.Visible = true;
            _recentUse.Value.Visible = true;
            _recentUse.Visuals.Visible = false;
            _recentUse.More.Visible = false;
            _recentUse.Alternatives.Visible = false;
            _recentUse.Alternatives.Height = 0;
            _recentUse.Host.Height = RecommendationBaseHeight;
            _recentUse.Rule.Top = RecommendationBaseHeight - 1;
            _recentUse.Rows = Array.Empty<LeagueBuildAdvisorRow>();

            if (string.Equals(recent.Status, "loading", StringComparison.OrdinalIgnoreCase))
            {
                _recentUse.Value.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUseLoading);
                _recentUse.Value.ForeColor = FacmDesignSystem.Accent;
                _recentUse.Evidence.Text = string.Empty;
                return;
            }

            _recentUse.Value.ForeColor = FacmDesignSystem.Text;
            if (!recent.HasStats)
            {
                _recentUse.Value.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUseEmpty);
                _recentUse.Evidence.Text = BuildRecentUseSampleText(recent);
                _recentUse.Evidence.ForeColor = FacmDesignSystem.TextMuted;
                _toolTip.SetToolTip(_recentUse.Evidence, BuildRecentUseTooltip(recent));
                return;
            }

            _recentUse.Value.Text = BuildRecentUseSampleText(recent);
            _recentUse.Evidence.Text = BuildRecentUseEvidenceText(recent);
            _recentUse.Evidence.ForeColor = FacmDesignSystem.TextMuted;
            var tooltip = BuildRecentUseTooltip(recent);
            _toolTip.SetToolTip(_recentUse.Value, tooltip);
            _toolTip.SetToolTip(_recentUse.Evidence, tooltip);
        }

        private string BuildRecentUseSampleText(LeagueRuntimeCompanionRecentChampion recent)
        {
            if (recent == null) return string.Empty;
            return string.Format(
                CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUseSampleFormat),
                Math.Max(0, recent.SampleMatches).ToString(CultureInfo.InvariantCulture),
                Math.Max(0, recent.ChampionGames).ToString(CultureInfo.InvariantCulture));
        }

        private string BuildRecentUseEvidenceText(LeagueRuntimeCompanionRecentChampion recent)
        {
            if (recent == null || !recent.HasStats) return string.Empty;
            var winLoss = string.Format(
                CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUseWinLossFormat),
                Math.Max(0, recent.Wins).ToString(CultureInfo.InvariantCulture),
                Math.Max(0, recent.Losses).ToString(CultureInfo.InvariantCulture));
            var kda = string.Format(
                CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUseKdaFormat),
                recent.AverageKills.ToString("0.0", CultureInfo.InvariantCulture),
                recent.AverageDeaths.ToString("0.0", CultureInfo.InvariantCulture),
                recent.AverageAssists.ToString("0.0", CultureInfo.InvariantCulture));
            return winLoss + " · " + kda;
        }

        private string BuildRecentUseTooltip(LeagueRuntimeCompanionRecentChampion recent)
        {
            if (recent == null) return string.Empty;
            var parts = new List<string> { BuildRecentUseSampleText(recent) };
            if (recent.ResolvedMatches < recent.SampleMatches)
            {
                parts.Add(string.Format(
                    CompanionText(LeagueRuntimeCompanionUiTextKeys.RecentUseResolvedFormat),
                    Math.Max(0, recent.ResolvedMatches).ToString(CultureInfo.InvariantCulture),
                    Math.Max(0, recent.SampleMatches).ToString(CultureInfo.InvariantCulture)));
            }
            var evidence = BuildRecentUseEvidenceText(recent);
            if (!string.IsNullOrWhiteSpace(evidence)) parts.Add(evidence);
            return string.Join(" · ", parts.Where(value => !string.IsNullOrWhiteSpace(value)));
        }

        private void RenderDraftTeams(LeagueRuntimeCompanionSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.SessionAvailable)
            {
                _draftTeamFingerprint = null;
                HideRecommendationSection(_allyTeam);
                HideRecommendationSection(_enemyTeam);
                return;
            }

            var fingerprint = BuildDraftFingerprint(snapshot);
            if (string.Equals(_draftTeamFingerprint, fingerprint, StringComparison.Ordinal)) return;
            _draftTeamFingerprint = fingerprint;
            RenderDraftTeamSection(_allyTeam, snapshot.Players, "ally", snapshot.AllyBans == null ? 0 : snapshot.AllyBans.Count, true, fingerprint);
            RenderDraftTeamSection(_enemyTeam, snapshot.Players, "enemy", snapshot.EnemyBans == null ? 0 : snapshot.EnemyBans.Count, false, fingerprint);
            HideNativeBodyScrollBars();
        }

        private void RenderComposition(LeagueRuntimeCompanionSnapshot snapshot)
        {
            var value = snapshot.SessionAvailable ? snapshot.Composition : null;
            if (ReferenceEquals(_renderedComposition, value)) return;
            _renderedComposition = value;
            if (value == null)
            {
                HideRecommendationSection(_composition);
                return;
            }
            _composition.Host.Visible = true;
            _composition.Host.Height = 84;
            _composition.Rule.Top = 83;
            _composition.Value.Visible = true;
            _composition.Value.Text = value.Summary;
            _composition.Evidence.Text = value.Warnings;
            _toolTip.SetToolTip(_composition.Value, value.Summary + "\n" + value.Evidence);
            _toolTip.SetToolTip(_composition.Evidence, value.Warnings + "\n" + value.Evidence);
        }

        private async Task ShowTeamBoostAsync()
        {
            if (_actionBusy || IsDisposed) return;
            var expected = _controller.CurrentSnapshot;
            if (expected.QuickPickState?.CanReadTeamBoost != true) return;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            try
            {
                var quote = await _controller.ReadTeamBoostQuoteAsync(expected, _lifetime.Token);
                var latest = _controller.CurrentSnapshot.QuickPickState;
                if (!IsDisposed && latest?.CanReadTeamBoost == true && expected.QuickPickState.SameDraft(latest))
                    SetStatus(LeagueRuntimeCompanionText.FormatTeamBoost(quote, CompanionText), FacmDesignSystem.TextMuted);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Runtime Companion boost quote failed: " + error.GetType().Name);
                if (!IsDisposed) SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.TeamBoostUnavailable), FacmDesignSystem.TextMuted);
            }
            finally { _actionBusy = false; if (!IsDisposed) SetActionButtonsEnabled(true); }
        }

        private async Task ShowDraftSwapsAsync()
        {
            if (_actionBusy || IsDisposed || !_controller.SupportsDraftSwaps) return;
            var expected = _controller.CurrentSnapshot;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            LeagueDraftSwapObservation[] items = Array.Empty<LeagueDraftSwapObservation>();
            try { items = await _controller.ReadDraftSwapsAsync(expected, _lifetime.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception exception) { AppLog.Info("Runtime Companion swap list failed: " + exception.GetType().Name); }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed) SetActionButtonsEnabled(true);
            }
            if (IsDisposed || !_controller.CurrentSnapshot.SessionAvailable) return;
            if (items.Length == 0)
            {
                SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.SwapNone), FacmDesignSystem.TextMuted);
                return;
            }
            var menu = new ContextMenuStrip();
            foreach (var item in items)
            {
                var group = new ToolStripMenuItem(CompanionText(LeagueRuntimeCompanionText.SwapKindKey(item.Kind)) +
                    (item.Kind == LeagueDraftSwapKind.Champion && item.RequestedChampionId > 0
                        ? " #" + item.RequestedChampionId.ToString(CultureInfo.InvariantCulture) : string.Empty) +
                    (item.IsProposal ? string.Format(CultureInfo.InvariantCulture,
                        CompanionText(LeagueRuntimeCompanionUiTextKeys.SwapTargetFormat), item.TargetCellId + 1) +
                        (string.IsNullOrWhiteSpace(item.TargetName) ? string.Empty : " · " + item.TargetName) : string.Empty));
                foreach (var action in new[] { LeagueDraftSwapAction.Accept, LeagueDraftSwapAction.Decline, LeagueDraftSwapAction.Cancel, LeagueDraftSwapAction.Clear, LeagueDraftSwapAction.Request })
                {
                    if (!item.Allows(action)) continue;
                    var choice = new ToolStripMenuItem(CompanionText(LeagueRuntimeCompanionText.SwapActionKey(action)));
                    choice.Click += async delegate { await HandleDraftSwapAsync(expected, item, action); };
                    group.DropDownItems.Add(choice);
                }
                menu.Items.Add(group);
            }
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(_allyTeam.Action, new Point(0, _allyTeam.Action.Height));
        }

        private async Task HandleDraftSwapAsync(LeagueRuntimeCompanionSnapshot expected, LeagueDraftSwapObservation item, LeagueDraftSwapAction action)
        {
            if (_actionBusy || IsDisposed) return;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            try
            {
                var result = await _controller.TryHandleDraftSwapAsync(expected, item, action, _lifetime.Token);
                if (!IsDisposed) SetStatus(CompanionText(result.Success ? LeagueRuntimeCompanionUiTextKeys.SwapConfirmed :
                    LeagueRuntimeCompanionUiTextKeys.SwapUnverified), result.Success ? FacmDesignSystem.Success : FacmDesignSystem.Warning);
                await _controller.RefreshAsync(_lifetime.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion swap action failed: " + exception.GetType().Name);
                if (!IsDisposed) SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.SwapUnverified), FacmDesignSystem.Warning);
            }
            finally { _actionBusy = false; if (!IsDisposed) SetActionButtonsEnabled(true); }
        }

        private static string BuildDraftFingerprint(LeagueRuntimeCompanionSnapshot snapshot)
        {
            if (snapshot == null) return string.Empty;
            var parts = new List<string>();
            foreach (var row in snapshot.Players ?? Array.Empty<LeagueLivePlayerRow>())
            {
                if (row == null) continue;
                parts.Add((row.Side ?? string.Empty) + ":" + row.CellId + ":" + row.ChampionId + ":" + row.ChampionPickIntent + ":" +
                          (row.Position ?? string.Empty) + ":" + (row.AccountName ?? string.Empty) + ":" + row.IsLocalPlayer);
            }
            parts.Add("ab:" + string.Join(",", snapshot.AllyBans ?? Array.Empty<int>()));
            parts.Add("eb:" + string.Join(",", snapshot.EnemyBans ?? Array.Empty<int>()));
            return string.Join("|", parts);
        }

        private void RenderDraftTeamSection(
            RecommendationSection section,
            IReadOnlyList<LeagueLivePlayerRow> players,
            string side,
            int banCount,
            bool allowIntent,
            string fingerprint)
        {
            if (section == null) return;
            var rows = (players ?? Array.Empty<LeagueLivePlayerRow>())
                .Where(row => row != null && string.Equals(row.Side, side, StringComparison.OrdinalIgnoreCase))
                .Where(row => allowIntent || row.ChampionId > 0 || !string.IsNullOrWhiteSpace(row.AccountName))
                .OrderBy(row => row.CellId)
                .Take(5)
                .ToList();
            if (rows.Count == 0)
            {
                HideRecommendationSection(section);
                return;
            }

            ClearSectionVisuals(section);
            section.Value.Text = string.Empty;
            section.Value.Visible = false;
            section.Host.Visible = true;
            section.More.Visible = false;
            section.Alternatives.Visible = false;
            section.Alternatives.Height = 0;
            section.Host.Height = RecommendationBaseHeight;
            section.Rule.Top = RecommendationBaseHeight - 1;
            section.Rows = Array.Empty<LeagueBuildAdvisorRow>();
            foreach (var row in rows)
                section.Visuals.Controls.Add(CreateDraftChampionToken(row, allowIntent, fingerprint));
            section.Visuals.Visible = section.Visuals.Controls.Count > 0;

            var picked = rows.Count(row => ResolveDraftChampionId(row, allowIntent) > 0);
            section.Evidence.ForeColor = FacmDesignSystem.TextMuted;
            section.Evidence.Text = picked.ToString(CultureInfo.InvariantCulture) + "/5 " +
                                    CompanionText(LeagueRuntimeCompanionUiTextKeys.DraftPickedShort) + " · " +
                                    CompanionText(LeagueRuntimeCompanionUiTextKeys.BanShort) + " " +
                                    Math.Max(0, banCount).ToString(CultureInfo.InvariantCulture);
            _toolTip.SetToolTip(section.Evidence, section.Evidence.Text);
        }

        private Control CreateDraftChampionToken(LeagueLivePlayerRow row, bool allowIntent, string fingerprint)
        {
            var host = new Panel
            {
                Size = new Size(GuideTokenSize, GuideTokenSize),
                Margin = new Padding(0, 2, GuideTokenGap, 0),
                BackColor = FacmDesignSystem.SurfaceRaised
            };
            FacmDesignSystem.Round(host, Math.Min(4, FacmDesignSystem.ControlRadius));
            var picture = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            var fallback = new Label
            {
                Dock = DockStyle.Fill,
                Text = ShortPosition(row == null ? null : row.Position),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 7.5F, FontStyle.Bold)
            };
            host.Controls.Add(picture);
            host.Controls.Add(fallback);
            fallback.BringToFront();
            var tooltip = BuildDraftPlayerTooltip(row);
            _toolTip.SetToolTip(host, tooltip);
            _toolTip.SetToolTip(picture, tooltip);
            _toolTip.SetToolTip(fallback, tooltip);
            var championId = ResolveDraftChampionId(row, allowIntent);
            if (championId > 0) _ = LoadDraftChampionIconAsync(picture, fallback, championId, fingerprint);
            return host;
        }

        private async Task LoadDraftChampionIconAsync(PictureBox picture, Label fallback, int championId, string fingerprint)
        {
            try
            {
                var bitmap = await LoadChampionBitmapAsync(championId);
                if (bitmap == null || IsDisposed || picture.IsDisposed ||
                    !string.Equals(_draftTeamFingerprint, fingerprint, StringComparison.Ordinal)) return;
                picture.Image = bitmap;
                if (fallback != null && !fallback.IsDisposed) fallback.Visible = false;
            }
            catch (OperationCanceledException) { } catch (ObjectDisposedException) { } catch { }
        }

        private string BuildDraftPlayerTooltip(LeagueLivePlayerRow row)
        {
            if (row == null) return string.Empty;
            var values = new List<string>();
            var position = ShortPosition(row.Position);
            if (!string.IsNullOrWhiteSpace(position)) values.Add(position);
            if (!string.IsNullOrWhiteSpace(row.AccountName)) values.Add(row.AccountName);
            if (row.IsLocalPlayer) values.Add(CompanionText(LeagueRuntimeCompanionUiTextKeys.LocalPlayer));
            return string.Join(" · ", values);
        }

        private static int ResolveDraftChampionId(LeagueLivePlayerRow row, bool allowIntent)
        {
            if (row == null) return 0;
            if (row.ChampionId > 0) return row.ChampionId;
            return allowIntent && row.ChampionPickIntent > 0 ? row.ChampionPickIntent : 0;
        }

        private string ShortPosition(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return CompanionText(LeagueRuntimeCompanionUiTextKeys.DraftUnknownPosition);
            switch (value.Trim().ToUpperInvariant())
            {
                case "TOP": return "上"; // ui-text-contract: allow
                case "JUNGLE": return "野"; // ui-text-contract: allow
                case "MIDDLE":
                case "MID": return "中"; // ui-text-contract: allow
                case "BOTTOM":
                case "ADC": return "下"; // ui-text-contract: allow
                case "UTILITY":
                case "SUPPORT": return "辅"; // ui-text-contract: allow
                default: return value.Length <= 2 ? value : value.Substring(0, 1).ToUpperInvariant();
            }
        }

        private void RenderBuild(LeagueBuildAdvisorSnapshot build, bool loading, string error)
        {
            if (build == null) return;
            var fingerprint = BuildFingerprint(build);
            var changed = !string.Equals(_renderedBuildFingerprint, fingerprint, StringComparison.Ordinal);
            if (changed)
            {
                _renderedBuildFingerprint = fingerprint;
                ResetRecommendationSections();
                _renderedGuide = null;
            }

            var championId = build.ChampionId > 0 ? build.ChampionId : 0;
            if (championId > 0)
            {
                if (!string.IsNullOrWhiteSpace(build.ChampionName))
                    _championTitle.Text = build.ChampionName;
                else
                {
                    _championTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionResolving);
                    _ = ResolveBuildChampionNameAsync(championId, fingerprint);
                }
                EnsureLocalChampionIcon(championId);
            }
            else
            {
                _championTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionWaiting);
                DetachChampionImage();
                _renderedChampionIconId = 0;
            }

            _championMeta.Text = BuildContextMeta(build);
            _championStats.Text = BuildStats(build.Recommendation);

            if (build.Recommendation != null)
            {
                foreach (var section in RecommendationSections())
                    ApplyBuildRows(section, FindBuildRows(build.Recommendation, section.Category));
            }
            SetActionButtonsEnabled(!_actionBusy);

            if (string.Equals(build.Status, "ready", StringComparison.OrdinalIgnoreCase))
            {
                var cacheSuffix = build.FromCache
                    ? " · " + CompanionText(LeagueRuntimeCompanionUiTextKeys.SourceCache)
                    : string.Empty;
                _contextStatus.ForeColor = FacmDesignSystem.Success;
                _contextStatus.Text = FirstNonEmpty(build.Source, LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Ready)) + cacheSuffix;
                if (!_actionBusy) SetStatus(LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Ready), FacmDesignSystem.Success);
            }
            else if (loading)
            {
                _contextStatus.ForeColor = FacmDesignSystem.Accent;
                _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildLoading);
                if (!_actionBusy) SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildLoading), FacmDesignSystem.Accent);
            }
            else if (string.Equals(build.Status, "waiting-champion", StringComparison.OrdinalIgnoreCase))
            {
                SetChampionWaitingState();
            }
            else if (!string.IsNullOrWhiteSpace(error) ||
                     string.Equals(build.Status, "opgg-unavailable", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(build.Status, "timeout", StringComparison.OrdinalIgnoreCase))
            {
                SetBuildUnavailableState();
            }
            else
            {
                _contextStatus.ForeColor = FacmDesignSystem.TextMuted;
                _contextStatus.Text = LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Waiting);
                if (!_actionBusy) SetStatus(LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Waiting), FacmDesignSystem.TextMuted);
            }
        }

        private async Task ApplyLoadoutAsync(
            LeagueRuntimeCompanionApplyTarget target,
            RecommendationSection section)
        {
            if (_actionBusy || section == null || section.Action == null || IsDisposed || _lifetime.IsCancellationRequested) return;
            var revision = _renderedBuildRevision;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            section.Evidence.ForeColor = FacmDesignSystem.Accent;
            section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.Preparing);
            SetStatus(T(LeagueBuildApplyUiTextKeys.Preparing), FacmDesignSystem.Accent);
            try
            {
                var preparation = await _controller.PrepareApplyAsync(target, revision, _lifetime.Token);
                if (preparation == null || !preparation.IsUsable)
                {
                    section.Evidence.ForeColor = FacmDesignSystem.Warning;
                    section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.NoLoadout);
                    SetStatus(T(LeagueBuildApplyUiTextKeys.NoLoadout), FacmDesignSystem.Warning);
                    return;
                }

                var result = await _controller.ApplyPreparedAsync(preparation, _lifetime.Token);
                if (IsDisposed || _lifetime.IsCancellationRequested) return;
                RenderApplyResult(section, result);
                await _controller.RefreshAsync(_lifetime.Token);
            }
            catch (OperationCanceledException)
            {
                if (!_lifetime.IsCancellationRequested)
                {
                    section.Evidence.ForeColor = FacmDesignSystem.Warning;
                    section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.ContextChanged);
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Runtime Companion loadout apply failed", exception);
                if (!IsDisposed)
                {
                    section.Evidence.ForeColor = FacmDesignSystem.Error;
                    section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.WriteFailed);
                    SetStatus(T(LeagueBuildApplyUiTextKeys.WriteFailed), FacmDesignSystem.Error);
                }
            }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed) SetActionButtonsEnabled(true);
            }
        }

        private async Task MuteAllChampSelectAsync()
        {
            if (_actionBusy || IsDisposed || _lifetime.IsCancellationRequested || !_controller.SupportsChampSelectMute) return;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            _contextStatus.ForeColor = FacmDesignSystem.TextMuted;
            _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.MuteChampSelectBusy);
            try
            {
                var result = await _controller.MuteAllChampSelectAsync(_lifetime.Token);
                var ok = result != null && !result.NotInChampSelect && !result.StateUnavailable && result.Failed == 0;
                _contextStatus.ForeColor = ok ? FacmDesignSystem.Success : FacmDesignSystem.Warning;
                _contextStatus.Text = result == null ? CompanionText(LeagueRuntimeCompanionUiTextKeys.MuteChampSelectFailed) : result.Summary;
                SetStatus(_contextStatus.Text, _contextStatus.ForeColor);
                AppLog.Info("Runtime Companion mute Champion Select: " +
                            (result == null ? "no-result" : result.Summary));
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                _contextStatus.ForeColor = FacmDesignSystem.Error;
                _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.MuteChampSelectFailed);
                SetStatus(_contextStatus.Text, FacmDesignSystem.Error);
                AppLog.Info("Runtime Companion mute Champion Select failed: " + exception.Message);
            }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed) SetActionButtonsEnabled(true);
            }
        }

        private async Task QuitChampSelectAsync()
        {
            if (_actionBusy || IsDisposed || _lifetime.IsCancellationRequested || !_controller.SupportsChampSelectQuit || !_controller.CurrentSnapshot.CanQuit) return;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            _contextStatus.ForeColor = FacmDesignSystem.Warning;
            _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectBusy);
            SetStatus(_contextStatus.Text, FacmDesignSystem.Warning);
            try
            {
                var result = await _controller.QuitChampSelectAsync(_lifetime.Token);
                if (result != null && result.Success)
                {
                    _contextStatus.ForeColor = FacmDesignSystem.Success;
                    _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectSucceeded);
                    SetStatus(_contextStatus.Text, FacmDesignSystem.Success);
                    AppLog.Info("Runtime Companion quit Champion Select: success; phase=" + (result.PhaseAfter ?? "-") + "; lobbyPreserved=" + result.LobbyPreserved.ToString().ToLowerInvariant());
                    Close();
                    return;
                }

                var blocked = result != null && result.Status == LeagueChampSelectQuitStatus.NotInChampSelect;
                _contextStatus.ForeColor = blocked ? FacmDesignSystem.Warning : FacmDesignSystem.Error;
                _contextStatus.Text = CompanionText(blocked
                    ? LeagueRuntimeCompanionUiTextKeys.QuitChampSelectBlocked
                    : LeagueRuntimeCompanionUiTextKeys.QuitChampSelectFailed);
                SetStatus(_contextStatus.Text, _contextStatus.ForeColor);
                AppLog.Info("Runtime Companion quit Champion Select: " + (result == null ? "no-result" : result.Status.ToString()) +
                            "; http=" + (result == null ? "0" : result.StatusCode.ToString(CultureInfo.InvariantCulture)) +
                            "; lobbyPreserved=" + (result != null && result.LobbyPreserved).ToString().ToLowerInvariant());
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                _contextStatus.ForeColor = FacmDesignSystem.Error;
                _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.QuitChampSelectFailed);
                SetStatus(_contextStatus.Text, FacmDesignSystem.Error);
                AppLog.Info("Runtime Companion quit Champion Select failed: " + exception.Message);
            }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed) SetActionButtonsEnabled(true);
            }
        }

        private async Task ImportItemSetAsync()
        {
            if (_actionBusy || IsDisposed || _lifetime.IsCancellationRequested || !_controller.SupportsItemSetApply) return;
            var revision = _renderedBuildRevision;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            _core.Evidence.ForeColor = FacmDesignSystem.Accent;
            _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetPreparing);
            SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetPreparing), FacmDesignSystem.Accent);
            try
            {
                var plan = await _controller.PrepareItemSetAsync(revision, _lifetime.Token);
                if (plan == null || !plan.HasItems)
                {
                    _core.Evidence.ForeColor = FacmDesignSystem.Warning;
                    _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetUnavailable);
                    SetStatus(_core.Evidence.Text, FacmDesignSystem.Warning);
                    return;
                }

                var result = await _controller.ApplyItemSetAsync(plan, revision, _lifetime.Token);
                if (IsDisposed || _lifetime.IsCancellationRequested) return;
                if (result != null && result.Succeeded)
                {
                    _core.Evidence.ForeColor = result.CleanupWarning ? FacmDesignSystem.Warning : FacmDesignSystem.Success;
                    _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetSucceeded);
                    SetStatus(_core.Evidence.Text, result.CleanupWarning ? FacmDesignSystem.Warning : FacmDesignSystem.Success);
                }
                else if (result != null && string.Equals(result.Status, "blocked", StringComparison.OrdinalIgnoreCase))
                {
                    _core.Evidence.ForeColor = FacmDesignSystem.Warning;
                    _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetBlocked);
                    SetStatus(_core.Evidence.Text, FacmDesignSystem.Warning);
                }
                else
                {
                    _core.Evidence.ForeColor = FacmDesignSystem.Error;
                    _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetFailed);
                    SetStatus(_core.Evidence.Text, FacmDesignSystem.Error);
                }
            }
            catch (OperationCanceledException)
            {
                if (!_lifetime.IsCancellationRequested)
                {
                    _core.Evidence.ForeColor = FacmDesignSystem.Warning;
                    _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetBlocked);
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Runtime Companion item-set import failed", exception);
                if (!IsDisposed)
                {
                    _core.Evidence.ForeColor = FacmDesignSystem.Error;
                    _core.Evidence.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ItemSetFailed);
                    SetStatus(_core.Evidence.Text, FacmDesignSystem.Error);
                }
            }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed) SetActionButtonsEnabled(true);
            }
        }

        private void RenderApplyResult(RecommendationSection section, LeagueBuildApplyResult result)
        {
            if (result == null)
            {
                section.Evidence.ForeColor = FacmDesignSystem.Error;
                section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.WriteFailed);
                SetStatus(T(LeagueBuildApplyUiTextKeys.WriteFailed), FacmDesignSystem.Error);
                return;
            }
            if (string.Equals(result.Status, "blocked", StringComparison.OrdinalIgnoreCase))
            {
                section.Evidence.ForeColor = FacmDesignSystem.Warning;
                section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.ContextChanged);
                SetStatus(T(LeagueBuildApplyUiTextKeys.ContextChanged), FacmDesignSystem.Warning);
                return;
            }
            if (string.Equals(result.Status, "success", StringComparison.OrdinalIgnoreCase))
            {
                section.Evidence.ForeColor = FacmDesignSystem.Success;
                section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.Succeeded);
                SetStatus(T(LeagueBuildApplyUiTextKeys.Succeeded), FacmDesignSystem.Success);
                return;
            }
            if (result.RuneSkippedNoCapacity)
            {
                section.Evidence.ForeColor = FacmDesignSystem.Warning;
                section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.RuneSlotFull);
                SetStatus(T(LeagueBuildApplyUiTextKeys.RuneSlotFull), FacmDesignSystem.Warning);
                return;
            }

            section.Evidence.ForeColor = result.AnyApplied ? FacmDesignSystem.Warning : FacmDesignSystem.Error;
            section.Evidence.Text = T(LeagueBuildApplyUiTextKeys.WriteFailed);
            SetStatus(
                T(result.AnyApplied ? LeagueBuildApplyUiTextKeys.Partial : LeagueBuildApplyUiTextKeys.WriteFailed),
                result.AnyApplied ? FacmDesignSystem.Warning : FacmDesignSystem.Error);
        }

        private void RestoreSectionEvidence(RecommendationSection section)
        {
            if (section == null || section.Rows == null || section.Rows.Count == 0) return;
            section.Evidence.ForeColor = FacmDesignSystem.TextMuted;
            section.Evidence.Text = section.Rows[0].Evidence ?? string.Empty;
        }

        private void SetActionButtonsEnabled(bool enabled)
        {
            var build = _controller.CurrentSnapshot;
            if (_quitButton != null)
                _quitButton.Enabled = enabled && _controller.SupportsChampSelectQuit && build.CanQuit;
            if (_muteButton != null)
                _muteButton.Enabled = enabled && _controller.SupportsChampSelectMute && build.SessionAvailable;
            if (_allyTeam.Action != null)
                _allyTeam.Action.Enabled = enabled && _controller.SupportsDraftSwaps && build.SessionAvailable;
            if (_teamBoost != null)
            {
                _teamBoost.Host.Visible = build.QuickPickState?.CanReadTeamBoost == true;
                _teamBoost.Action.Enabled = enabled && _teamBoost.Host.Visible;
            }
            var canApply = enabled && build.CanApplyBuild && build.BuildRevision == _renderedBuildRevision;
            if (_runes.Action != null)
                _runes.Action.Enabled = canApply && build.AllowsRunes && _controller.SupportsBuildApply && _runes.Host.Visible;
            if (_spells.Action != null)
                _spells.Action.Enabled = canApply && _controller.SupportsBuildApply && _spells.Host.Visible;
            if (_core.Action != null)
                _core.Action.Enabled = canApply && _controller.SupportsItemSetApply && _core.Host.Visible;
        }

        private void RenderGuideFallbackAndAugments(MayhemChampionResult result, bool hasBuildContext)
        {
            if (result == null) return;
            ResetGuideSectionIcons();
            RenderAramBaseBalance(result);
            if (!hasBuildContext)
            {
                if (!string.IsNullOrWhiteSpace(result.ChampionName))
                    _championTitle.Text = result.ChampionName;
                else if (_renderedGuideChampionId > 0)
                {
                    _championTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionResolving);
                    _ = ResolveGuideChampionNameAsync(_renderedGuideChampionId);
                }
                else
                    _championTitle.Text = MayhemUiCopy.Unknown;
                _championMeta.Text = BuildMayhemContextMeta(result);
                _championStats.Text = BuildMayhemStats(result);
                _contextStatus.ForeColor = FacmDesignSystem.Success;
                _contextStatus.Text = MayhemUiCopy.Completed;
                ApplyGuideFallbackIcons(_spells, result.SummonerSpells, BuildSpellText(result), 2);
                ApplyGuideFallbackSkills(_skills, result.SkillPriority, BuildSkillText(result));
                ApplyGuideFallbackIcons(_starter, result.StarterItems, BuildMayhemItemListText(result.StarterItems, 3), 3);
                ApplyGuideFallbackIcons(_boots, result.BootItems, BuildMayhemItemListText(result.BootItems, 2), 2);
                ApplyGuideFallbackIcons(_core, FirstMayhemCoreItems(result), BuildMayhemCoreText(result), 5);
                if (_renderedChampionIconId <= 0 && !string.IsNullOrWhiteSpace(result.ChampionIconUrl))
                    _ = LoadGuideChampionPictureAsync(result.ChampionIconUrl, _renderedGuideChampionId);
            }

            _augmentSource = (result.AugmentRows ?? new List<MayhemAugmentRow>())
                .Where(value => value != null && !string.IsNullOrWhiteSpace(value.Name))
                .OrderBy(value => value.Rank <= 0 ? int.MaxValue : value.Rank)
                .ThenBy(value => value.Name, StringComparer.OrdinalIgnoreCase)
                .Take(MayhemRankedAugmentService.MaximumRows).ToList().AsReadOnly();
            SetAugmentPage(0);
        }

        private void SetAugmentPage(int page)
        {
            var source = FilteredAugments();
            var pages = Math.Max(1, (int)Math.Ceiling(source.Count / (double)AugmentPageSize));
            _augmentPage = Math.Max(0, Math.Min(page, pages - 1));
            RenderAugmentPage();
        }

        private void SetAugmentFilter(string filter)
        {
            var normalized = string.IsNullOrWhiteSpace(filter) ? "all" : filter.Trim().ToLowerInvariant();
            if (normalized != "all" && !(_augmentSource ?? Array.Empty<MayhemAugmentRow>()).Any(row => row != null && row.RarityKind == normalized))
                normalized = "all";
            _augmentFilter = normalized;
            _augmentPage = 0;
            RenderAugmentPage();
        }

        private IReadOnlyList<MayhemAugmentRow> FilteredAugments()
        {
            var source = _augmentSource ?? Array.Empty<MayhemAugmentRow>();
            if (string.Equals(_augmentFilter, "all", StringComparison.Ordinal)) return source;
            return source.Where(row => row != null && string.Equals(row.RarityKind, _augmentFilter, StringComparison.Ordinal)).ToList().AsReadOnly();
        }

        private void UpdateAugmentFilterControls()
        {
            var source = _augmentSource ?? Array.Empty<MayhemAugmentRow>();
            var hasPrism = source.Any(row => row != null && row.RarityKind == "prism");
            var hasGold = source.Any(row => row != null && row.RarityKind == "gold");
            var hasSilver = source.Any(row => row != null && row.RarityKind == "silver");
            var showFilters = hasPrism || hasGold || hasSilver;
            if (!showFilters) _augmentFilter = "all";
            if (_augmentFilter == "prism" && !hasPrism) _augmentFilter = "all";
            if (_augmentFilter == "gold" && !hasGold) _augmentFilter = "all";
            if (_augmentFilter == "silver" && !hasSilver) _augmentFilter = "all";

            foreach (var button in new[] { _augmentAllButton, _augmentPrismButton, _augmentGoldButton, _augmentSilverButton })
                button.Visible = showFilters;
            _augmentPrismButton.Enabled = hasPrism;
            _augmentGoldButton.Enabled = hasGold;
            _augmentSilverButton.Enabled = hasSilver;
            StyleAugmentFilterButton(_augmentAllButton, "all");
            StyleAugmentFilterButton(_augmentPrismButton, "prism");
            StyleAugmentFilterButton(_augmentGoldButton, "gold");
            StyleAugmentFilterButton(_augmentSilverButton, "silver");

            _augmentRows.Location = new Point(0, showFilters ? 64 : 38);
            _mayhemSection.Height = showFilters ? 252 : 226;
        }

        private void StyleAugmentFilterButton(Button button, string filter)
        {
            if (button == null) return;
            var selected = string.Equals(_augmentFilter, filter, StringComparison.Ordinal);
            button.ForeColor = selected ? FacmDesignSystem.Accent : FacmDesignSystem.TextMuted;
            button.FlatAppearance.BorderColor = selected ? FacmDesignSystem.Accent : FacmDesignSystem.BorderSoft;
        }

        private void RenderAugmentPage()
        {
            DisposeAugmentRows();
            if (_augmentSource == null || _augmentSource.Count == 0)
            {
                _augmentTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.MayhemAugments);
                _augmentPageLabel.Text = string.Empty;
                _augmentPrevButton.Enabled = _augmentNextButton.Enabled = false;
                UpdateAugmentFilterControls();
                _mayhemSection.Visible = false;
                return;
            }
            UpdateAugmentFilterControls();
            _augmentTitle.Text = HasLimitedAugments(_augmentSource.Count)
                ? CompanionText(LeagueRuntimeCompanionUiTextKeys.MayhemAugmentsLimited)
                : CompanionText(LeagueRuntimeCompanionUiTextKeys.MayhemAugments);
            var source = FilteredAugments();
            var pages = Math.Max(1, (int)Math.Ceiling(source.Count / (double)AugmentPageSize));
            _augmentPage = Math.Max(0, Math.Min(_augmentPage, pages - 1));
            _augmentPageLabel.Text = (_augmentPage + 1).ToString(CultureInfo.InvariantCulture) + "/" + pages.ToString(CultureInfo.InvariantCulture);
            _augmentPrevButton.Enabled = _augmentPage > 0;
            _augmentNextButton.Enabled = _augmentPage + 1 < pages;
            var generation = ++_augmentRenderGeneration;
            foreach (var row in source.Skip(_augmentPage * AugmentPageSize).Take(AugmentPageSize))
                _augmentRows.Controls.Add(CreateAugmentRow(row, generation));
            _mayhemSection.Visible = _augmentRows.Controls.Count > 0;
            HideNativeBodyScrollBars();
        }

        private static bool HasLimitedAugments(int count)
        {
            return count > 0 && count < MayhemRankedAugmentService.MinimumUsableRows;
        }

        private Panel CreateAugmentRow(MayhemAugmentRow row, int generation)
        {
            var host = new Panel { Width = SectionWidth, Height = AugmentRowHeight, Margin = Padding.Empty, BackColor = FacmDesignSystem.Canvas };
            var icon = new PictureBox
            {
                Location = new Point(0, 5), Size = new Size(26, 26), SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = FacmDesignSystem.SurfaceRaised
            };
            FacmDesignSystem.Round(icon, Math.Min(4, FacmDesignSystem.ControlRadius));
            var title = new Label
            {
                Text = (row.Rank > 0 ? row.Rank.ToString(CultureInfo.InvariantCulture) + "  " : string.Empty) + row.Name,
                Location = new Point(34, 1), Size = new Size(178, 17), AutoEllipsis = true,
                ForeColor = FacmDesignSystem.Text, BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8.5F, FontStyle.Bold)
            };
            var rarityText = AugmentRarityLabel(row);
            var rarity = new Label
            {
                Text = rarityText, Location = new Point(216, 1), Size = new Size(68, 17), TextAlign = ContentAlignment.TopRight,
                AutoEllipsis = true, ForeColor = FacmDesignSystem.TextMuted, BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 7.4F)
            };
            var metrics = new Label
            {
                Text = BuildAugmentMetrics(row), Location = new Point(34, 18), Size = new Size(250, 16), AutoEllipsis = true,
                ForeColor = FacmDesignSystem.TextMuted, BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 7.5F)
            };
            var rule = new Panel { Location = new Point(0, AugmentRowHeight - 1), Size = new Size(SectionWidth, 1), BackColor = FacmDesignSystem.BorderSoft };
            host.Controls.Add(icon); host.Controls.Add(title); host.Controls.Add(rarity); host.Controls.Add(metrics); host.Controls.Add(rule);
            var detail = string.IsNullOrWhiteSpace(row.Description) ? row.Name : row.Name + Environment.NewLine + row.Description;
            _toolTip.SetToolTip(host, detail); _toolTip.SetToolTip(title, detail); _toolTip.SetToolTip(metrics, detail);
            if (!string.IsNullOrWhiteSpace(row.IconUrl)) _ = LoadAugmentIconAsync(icon, row.IconUrl, generation);
            return host;
        }

        private static string AugmentRarityLabel(MayhemAugmentRow row)
        {
            if (row == null) return string.Empty;
            switch (row.RarityKind)
            {
                case "prism": return MayhemUiCopy.Prism;
                case "gold": return MayhemUiCopy.Gold;
                case "silver": return MayhemUiCopy.Silver;
                default: return string.Empty;
            }
        }

        private static string BuildAugmentMetrics(MayhemAugmentRow row)
        {
            if (row == null) return string.Empty;
            var parts = new List<string>();
            if (row.WinRate.HasValue) parts.Add(MayhemUiCopy.WinShort + FormatRate(row.WinRate));
            if (row.PickRate.HasValue) parts.Add(MayhemUiCopy.PickShort + FormatRate(row.PickRate));
            if (row.Games.HasValue) parts.Add(row.Games.Value.ToString("N0", CultureInfo.InvariantCulture) + MayhemUiCopy.GamesSuffix);
            return string.Join(MayhemUiCopy.SeparatorDot, parts);
        }

        private async Task LoadAugmentIconAsync(PictureBox target, string reference, int generation)
        {
            try
            {
                var bitmap = await _controller.LoadGuideAssetAsync(reference, _lifetime.Token);
                if (bitmap == null) return;
                if (IsDisposed || target.IsDisposed || generation != _augmentRenderGeneration) { bitmap.Dispose(); return; }
                _ownedAugmentIcons.Add(bitmap);
                target.Image = bitmap;
            }
            catch (OperationCanceledException) { } catch (ObjectDisposedException) { } catch { }
        }

        private void DisposeAugmentRows()
        {
            _augmentRenderGeneration++;
            var controls = _augmentRows.Controls.Cast<Control>().ToArray();
            _augmentRows.Controls.Clear();
            foreach (var control in controls) control.Dispose();
            foreach (var image in _ownedAugmentIcons) image.Dispose();
            _ownedAugmentIcons.Clear();
        }

        private void ClearAugments()
        {
            _augmentSource = Array.Empty<MayhemAugmentRow>();
            _augmentPage = 0;
            _augmentFilter = "all";
            DisposeAugmentRows();
            _augmentPageLabel.Text = string.Empty;
            _augmentPrevButton.Enabled = _augmentNextButton.Enabled = false;
        }

        private async Task ResolveBuildChampionNameAsync(int championId, string fingerprint)
        {
            try
            {
                var name = await _controller.ResolveChampionNameAsync(championId, _lifetime.Token);
                if (string.IsNullOrWhiteSpace(name) || IsDisposed || _lifetime.IsCancellationRequested) return;
                if (!string.Equals(_renderedBuildFingerprint, fingerprint, StringComparison.Ordinal)) return;
                var snapshot = _controller.CurrentSnapshot;
                if (snapshot == null || snapshot.LocalChampionId != championId) return;
                _championTitle.Text = name;
            }
            catch (OperationCanceledException) { } catch (ObjectDisposedException) { } catch { }
        }

        private async Task ResolveGuideChampionNameAsync(int championId)
        {
            try
            {
                var name = await _controller.ResolveChampionNameAsync(championId, _lifetime.Token);
                if (!string.IsNullOrWhiteSpace(name) && !IsDisposed && championId == _renderedGuideChampionId)
                    _championTitle.Text = name;
            }
            catch (OperationCanceledException) { } catch (ObjectDisposedException) { } catch { }
        }

        private void HideNativeBodyScrollBars()
        {
            if (_body == null || !_body.IsHandleCreated) return;
            ShowScrollBar(_body.Handle, SbHorz, false);
            ShowScrollBar(_body.Handle, SbVert, false);
        }

        private void UpdateScrollIndicator()
        {
            if (_body == null || _sections == null || _scrollRail == null || _scrollRail.IsDisposed)
                return;
            var viewport = _body.ClientSize.Height;
            var content = _sections.Height + _body.Padding.Vertical;
            var bounds = ResolveScrollThumbForSmokeTest(viewport, content, -_body.AutoScrollPosition.Y);
            _scrollRail.Visible = !bounds.IsEmpty && !_collapsed;
            if (bounds.IsEmpty) return;
            _scrollThumb.Bounds = bounds;
        }

        internal static Rectangle ResolveScrollThumbForSmokeTest(int viewportHeight, int contentHeight, int scrollOffset)
        {
            if (viewportHeight <= 0 || contentHeight <= viewportHeight) return Rectangle.Empty;
            var thumbHeight = Math.Min(viewportHeight, Math.Max(24,
                (int)Math.Round(viewportHeight * (double)viewportHeight / contentHeight)));
            var maxOffset = Math.Max(1, contentHeight - viewportHeight);
            var offset = Math.Max(0, Math.Min(scrollOffset, maxOffset));
            var top = (int)Math.Round((viewportHeight - thumbHeight) * (double)offset / maxOffset);
            return new Rectangle(0, top, 4, thumbHeight);
        }

        private void RenderAramBaseBalance(MayhemChampionResult result)
        {
            if (!ShouldShowAramBaseBalance(result))
            {
                _aramBalanceSection.Visible = false;
                _aramBalanceText.Text = string.Empty;
                return;
            }

            _aramBalanceText.Text = result.BaseBalanceSummary.Trim();
            var measured = TextRenderer.MeasureText(
                _aramBalanceText.Text,
                _aramBalanceText.Font,
                new Size(SectionWidth, 2048),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            _aramBalanceText.Height = ResolveBalanceTextHeight(measured.Height);
            _aramBalanceSection.Height = _aramBalanceText.Bottom + 10;
            _aramBalanceRule.Top = _aramBalanceSection.Height - 1;
            _toolTip.SetToolTip(_aramBalanceText, _aramBalanceText.Text);
            var status = (result.BaseBalanceStatus ?? string.Empty).Trim();
            _aramBalanceText.ForeColor =
                string.Equals(status, "syncing", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "unavailable", StringComparison.OrdinalIgnoreCase)
                    ? FacmDesignSystem.Warning
                    : FacmDesignSystem.Text;
            _aramBalanceSection.Visible = true;
        }

        private static int ResolveBalanceTextHeight(int measuredHeight)
        {
            return Math.Min(240, Math.Max(46, measuredHeight + 6));
        }

        private static bool ShouldShowAramBaseBalance(MayhemChampionResult result)
        {
            return result != null && !string.IsNullOrWhiteSpace(result.BaseBalanceSummary);
        }

        private void SetBuildLoadingState(int championId)
        {
            if (championId > 0)
            {
                _championTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionResolving);
                EnsureLocalChampionIcon(championId);
            }
            else
            {
                _championTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionWaiting);
            }
            _championStats.Text = string.Empty;
            _contextStatus.ForeColor = FacmDesignSystem.Accent;
            _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildLoading);
            if (!_actionBusy) SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildLoading), FacmDesignSystem.Accent);
        }

        private void SetBuildUnavailableState()
        {
            _contextStatus.ForeColor = FacmDesignSystem.Warning;
            _contextStatus.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildUnavailable);
            if (!_actionBusy) SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildUnavailable), FacmDesignSystem.Warning);
        }

        private void SetChampionWaitingState()
        {
            _championTitle.Text = CompanionText(LeagueRuntimeCompanionUiTextKeys.ChampionWaiting);
            _championMeta.Text = string.Empty;
            _championStats.Text = string.Empty;
            _contextStatus.ForeColor = FacmDesignSystem.TextMuted;
            _contextStatus.Text = LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Waiting);
            if (!_actionBusy) SetStatus(CompanionText(LeagueRuntimeCompanionUiTextKeys.BuildWaiting), FacmDesignSystem.TextMuted);
        }

        private RecommendationSection CreateRecommendationSection(string category, string title, string actionText)
        {
            var host = new Panel
            {
                Width = SectionWidth,
                Height = RecommendationBaseHeight,
                Margin = Padding.Empty,
                BackColor = FacmDesignSystem.Canvas,
                Visible = false
            };
            var caption = new Label
            {
                Text = title ?? string.Empty,
                Location = new Point(0, 9),
                Size = new Size(SectionCaptionWidth, 20),
                AutoEllipsis = true,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F, FontStyle.Bold)
            };
            var value = new Label
            {
                Location = new Point(SectionContentX, 5),
                Size = new Size(actionText == null ? SectionContentWidth : SectionActionContentWidth, 31),
                AutoEllipsis = false,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8.8F)
            };
            var visuals = new FlowLayoutPanel
            {
                Location = new Point(SectionContentX, 4),
                Size = new Size(actionText == null ? SectionContentWidth : SectionActionContentWidth, 32),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent,
                Visible = false
            };
            var evidence = new Label
            {
                Location = new Point(SectionContentX, 38),
                Size = new Size(SectionContentWidth, 16),
                AutoEllipsis = true,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 7.8F)
            };
            Button action = null;
            if (!string.IsNullOrWhiteSpace(actionText))
            {
                action = CreateInlineButton(actionText, new Point(242, 6), new Size(42, 26));
                host.Controls.Add(action);
            }
            var more = CreateInlineButton(string.Empty, new Point(8, MoreButtonTop), new Size(58, MoreButtonHeight));
            more.Font = new Font(FacmThemeRuntime.Current.FontName, 7.6F);
            more.TextAlign = ContentAlignment.MiddleCenter;
            more.Padding = Padding.Empty;
            more.Visible = false;
            var alternatives = new Panel
            {
                Location = new Point(SectionContentX, RecommendationBaseHeight - 2),
                Size = new Size(SectionContentWidth, 0),
                BackColor = FacmDesignSystem.Canvas,
                Visible = false
            };
            var rule = new Panel
            {
                Location = new Point(0, RecommendationBaseHeight - 1),
                Size = new Size(SectionWidth, 1),
                BackColor = FacmDesignSystem.BorderSoft
            };

            var section = new RecommendationSection
            {
                Category = category,
                Host = host,
                Value = value,
                Visuals = visuals,
                Evidence = evidence,
                Action = action,
                More = more,
                Alternatives = alternatives,
                Rule = rule
            };
            more.Click += delegate { SetAlternativesExpanded(section, !section.Expanded); };
            if (action != null) action.AccessibleName = title + " · " + actionText;

            host.Controls.Add(caption);
            host.Controls.Add(value);
            host.Controls.Add(visuals);
            host.Controls.Add(evidence);
            host.Controls.Add(more);
            host.Controls.Add(alternatives);
            host.Controls.Add(rule);
            return section;
        }

        private Button CreateInlineButton(string text, Point location, Size size)
        {
            var button = new Button
            {
                Text = text ?? string.Empty,
                Location = location,
                Size = size,
                FlatStyle = FlatStyle.Flat,
                BackColor = FacmDesignSystem.Surface,
                ForeColor = FacmDesignSystem.Text,
                Cursor = Cursors.Hand,
                TabStop = true,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F)
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = FacmDesignSystem.BorderSoft;
            button.FlatAppearance.MouseOverBackColor = FacmDesignSystem.SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = FacmDesignSystem.SurfaceRaised;
            FacmDesignSystem.Round(button, Math.Min(5, FacmDesignSystem.ControlRadius));
            return button;
        }

        private void ApplyBuildRows(RecommendationSection section, IReadOnlyList<LeagueBuildAdvisorRow> rows)
        {
            if (section == null) return;
            var usable = (rows ?? Array.Empty<LeagueBuildAdvisorRow>())
                .Where(row => row != null && !string.IsNullOrWhiteSpace(row.Recommendation))
                .Take(3)
                .ToList()
                .AsReadOnly();
            var preservePrimaryIcons = SupportsBuildPrimaryIcons(section.Category) &&
                section.Visuals.Visible && section.Rows != null && section.Rows.Count > 0 &&
                usable.Count > 0 && string.Equals(section.Rows[0].Recommendation, usable[0].Recommendation, StringComparison.Ordinal);
            section.Rows = usable;
            section.GuideFallback = false;
            if (!preservePrimaryIcons) ClearSectionVisuals(section);
            section.Value.Visible = !preservePrimaryIcons;
            if (usable.Count == 0)
            {
                HideRecommendationSection(section);
                return;
            }

            section.Host.Visible = true;
            section.Value.Text = usable[0].Recommendation;
            var renderedIcons = preservePrimaryIcons || TryRenderBuildPrimaryIcons(section, usable[0]);
            section.Value.Visible = !renderedIcons;
            _toolTip.SetToolTip(section.Value, usable[0].Recommendation ?? string.Empty);
            if (!_actionBusy || section.Action == null)
                section.Evidence.Text = usable[0].Evidence ?? string.Empty;
            _toolTip.SetToolTip(section.Evidence, usable[0].Evidence ?? string.Empty);
            section.Evidence.ForeColor = FacmDesignSystem.TextMuted;
            section.More.Visible = usable.Count > 1;
            section.More.AccessibleName = ResolveMoreAccessibleName(section, section.Expanded);
            section.More.Text = section.Expanded
                ? CompanionText(LeagueRuntimeCompanionUiTextKeys.ShowLess)
                : CompanionText(LeagueRuntimeCompanionUiTextKeys.ShowMore) + " " + (usable.Count - 1).ToString(CultureInfo.InvariantCulture);
            RenderAlternatives(section);
        }

        private bool TryRenderBuildPrimaryIcons(RecommendationSection section, LeagueBuildAdvisorRow row)
        {
            if (section == null || row == null || !SupportsBuildPrimaryIcons(section.Category)) return false;

            if (string.Equals(section.Category, "skills", StringComparison.OrdinalIgnoreCase))
            {
                var skills = (row.Recommendation ?? string.Empty)
                    .Split(new[] { '>', '→' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => value.Trim())
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Take(4)
                    .ToArray();
                foreach (var skill in skills)
                    section.Visuals.Controls.Add(CreateGuideToken(skill, null, _guideSectionRenderGeneration));
                section.Visuals.Visible = section.Visuals.Controls.Count > 0;
                if (section.Visuals.Visible) _toolTip.SetToolTip(section.Visuals, row.Recommendation ?? string.Empty);
                return section.Visuals.Visible;
            }

            if (row.IconReferences == null || row.IconReferences.Count == 0) return false;
            var labels = (row.Recommendation ?? string.Empty).Split(new[] { " · " }, StringSplitOptions.None);
            var count = Math.Min(BuildPrimaryIconLimit(section.Category), row.IconReferences.Count);
            var compactRunes = string.Equals(section.Category, "runes", StringComparison.OrdinalIgnoreCase);
            var tokenSize = compactRunes ? 24 : GuideTokenSize;
            var tokenGap = compactRunes ? 3 : GuideTokenGap;
            for (var index = 0; index < count; index++)
            {
                var label = index < labels.Length ? labels[index] : row.Recommendation;
                section.Visuals.Controls.Add(CreateGuideToken(label, row.IconReferences[index], _guideSectionRenderGeneration, tokenSize, tokenGap));
            }
            section.Visuals.Visible = section.Visuals.Controls.Count > 0;
            if (section.Visuals.Visible) _toolTip.SetToolTip(section.Visuals, row.Recommendation ?? string.Empty);
            return section.Visuals.Visible;
        }

        private static bool SupportsBuildPrimaryIcons(string category)
        {
            return string.Equals(category, "runes", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "summoner-spells", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "skills", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "starter-items", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "boots", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "core-items", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "counters", StringComparison.OrdinalIgnoreCase);
        }

        private static int BuildPrimaryIconLimit(string category)
        {
            if (string.Equals(category, "runes", StringComparison.OrdinalIgnoreCase)) return 6;
            if (string.Equals(category, "skills", StringComparison.OrdinalIgnoreCase)) return 4;
            if (string.Equals(category, "summoner-spells", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(category, "starter-items", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(category, "boots", StringComparison.OrdinalIgnoreCase)) return 2;
            return 5;
        }

        private void SetAlternativesExpanded(RecommendationSection section, bool expanded)
        {
            if (section == null || section.Rows == null || section.Rows.Count <= 1) expanded = false;
            section.Expanded = expanded;
            section.More.AccessibleName = ResolveMoreAccessibleName(section, expanded);
            section.More.Text = expanded
                ? CompanionText(LeagueRuntimeCompanionUiTextKeys.ShowLess)
                : CompanionText(LeagueRuntimeCompanionUiTextKeys.ShowMore) + " " + Math.Max(0, section.Rows.Count - 1).ToString(CultureInfo.InvariantCulture);
            RenderAlternatives(section);
            _sections.PerformLayout();
            UpdateScrollIndicator();
        }

        private string ResolveMoreAccessibleName(RecommendationSection section, bool expanded)
        {
            var caption = section.Host.Controls.OfType<Label>().FirstOrDefault(label => label.Left == 0 && label.Top == 9);
            var title = caption == null ? section.Category : caption.Text;
            return title + " · " + CompanionText(
                expanded ? LeagueRuntimeCompanionUiTextKeys.ShowLess : LeagueRuntimeCompanionUiTextKeys.ShowMore);
        }

        private void RenderAlternatives(RecommendationSection section)
        {
            if (section == null) return;
            var old = section.Alternatives.Controls.Cast<Control>().ToArray();
            section.Alternatives.Controls.Clear();
            foreach (var control in old) control.Dispose();

            if (!section.Expanded || section.Rows == null || section.Rows.Count <= 1)
            {
                section.Alternatives.Visible = false;
                section.Alternatives.Height = 0;
                section.Host.Height = RecommendationBaseHeight;
                section.Rule.Top = section.Host.Height - 1;
                return;
            }

            var alternatives = section.Rows.Skip(1).Take(2).ToArray();
            for (var index = 0; index < alternatives.Length; index++)
            {
                var row = alternatives[index];
                var y = index * AlternativeRowHeight;
                var divider = new Panel
                {
                    Location = new Point(0, y),
                    Size = new Size(SectionContentWidth, 1),
                    BackColor = FacmDesignSystem.BorderSoft
                };
                var value = new Label
                {
                    Text = row.Recommendation ?? string.Empty,
                    Location = new Point(0, y + 3),
                    Size = new Size(SectionContentWidth, 17),
                    AutoEllipsis = true,
                    ForeColor = FacmDesignSystem.Text,
                    BackColor = Color.Transparent,
                    Font = new Font(FacmThemeRuntime.Current.FontName, 8.2F)
                };
                var evidence = new Label
                {
                    Text = row.Evidence ?? string.Empty,
                    Location = new Point(0, y + 19),
                    Size = new Size(SectionContentWidth, 15),
                    AutoEllipsis = true,
                    ForeColor = FacmDesignSystem.TextMuted,
                    BackColor = Color.Transparent,
                    Font = new Font(FacmThemeRuntime.Current.FontName, 7.6F)
                };
                section.Alternatives.Controls.Add(divider);
                section.Alternatives.Controls.Add(value);
                section.Alternatives.Controls.Add(evidence);
            }

            section.Alternatives.Height = alternatives.Length * AlternativeRowHeight;
            section.Alternatives.Visible = alternatives.Length > 0;
            section.Host.Height = RecommendationBaseHeight + section.Alternatives.Height;
            section.Rule.Top = section.Host.Height - 1;
        }

        private void HideRecommendationSection(RecommendationSection section)
        {
            section.Host.Visible = false;
            section.Value.Text = string.Empty;
            section.Value.Visible = true;
            ClearSectionVisuals(section);
            section.Evidence.Text = string.Empty;
            section.Rows = Array.Empty<LeagueBuildAdvisorRow>();
            section.Expanded = false;
            section.GuideFallback = false;
            section.More.Visible = false;
            section.Alternatives.Visible = false;
            section.Alternatives.Height = 0;
            section.Host.Height = RecommendationBaseHeight;
            section.Rule.Top = RecommendationBaseHeight - 1;
            if (section.Action != null) section.Action.Enabled = false;
        }

        private static void ApplyFallbackValue(RecommendationSection section, string value)
        {
            if (section == null || section.Host.Visible || string.IsNullOrWhiteSpace(value) ||
                string.Equals(value, MayhemUiCopy.NoValue, StringComparison.Ordinal)) return;
            section.Value.Visible = true;
            section.Value.Text = value;
            section.Evidence.Text = string.Empty;
            section.Host.Visible = true;
            section.Rows = new List<LeagueBuildAdvisorRow>
            {
                new LeagueBuildAdvisorRow { Category = section.Category, Recommendation = value }
            }.AsReadOnly();
            section.GuideFallback = true;
        }

        private void ApplyGuideFallbackIcons(RecommendationSection section, IEnumerable<MayhemBuildItem> items, string fallbackText, int maxItems)
        {
            if (section == null || section.Host.Visible || items == null || maxItems <= 0)
            {
                ApplyFallbackValue(section, fallbackText);
                return;
            }

            var values = items
                .Where(item => item != null && !string.IsNullOrWhiteSpace(FirstNonEmpty(item.Name, item.Id)))
                .Take(maxItems)
                .ToList();
            if (values.Count == 0)
            {
                ApplyFallbackValue(section, fallbackText);
                return;
            }

            section.Value.Visible = false;
            section.Value.Text = string.Empty;
            ClearSectionVisuals(section);
            foreach (var item in values)
                section.Visuals.Controls.Add(CreateGuideToken(FirstNonEmpty(item.Name, item.Id), item.IconUrl, _guideSectionRenderGeneration));
            section.Visuals.Visible = section.Visuals.Controls.Count > 0;
            section.Evidence.Text = fallbackText ?? string.Empty;
            _toolTip.SetToolTip(section.Evidence, fallbackText ?? string.Empty);
            section.Host.Visible = true;
            section.Rows = new List<LeagueBuildAdvisorRow>
            {
                new LeagueBuildAdvisorRow { Category = section.Category, Recommendation = fallbackText ?? string.Empty }
            }.AsReadOnly();
            section.GuideFallback = true;
        }

        private void ApplyGuideFallbackSkills(RecommendationSection section, IEnumerable<MayhemSkillPriority> skills, string fallbackText)
        {
            if (section == null || section.Host.Visible || skills == null)
            {
                ApplyFallbackValue(section, fallbackText);
                return;
            }
            var values = skills.Where(skill => skill != null).Take(4).ToList();
            if (values.Count == 0)
            {
                ApplyFallbackValue(section, fallbackText);
                return;
            }

            section.Value.Visible = false;
            section.Value.Text = string.Empty;
            ClearSectionVisuals(section);
            foreach (var skill in values)
                section.Visuals.Controls.Add(CreateGuideToken(FirstNonEmpty(skill.Key, skill.Name), skill.IconUrl, _guideSectionRenderGeneration));
            section.Visuals.Visible = section.Visuals.Controls.Count > 0;
            section.Evidence.Text = fallbackText ?? string.Empty;
            _toolTip.SetToolTip(section.Evidence, fallbackText ?? string.Empty);
            section.Host.Visible = true;
            section.Rows = new List<LeagueBuildAdvisorRow>
            {
                new LeagueBuildAdvisorRow { Category = section.Category, Recommendation = fallbackText ?? string.Empty }
            }.AsReadOnly();
            section.GuideFallback = true;
        }

        private Control CreateGuideToken(string text, string iconReference, int generation, int tokenSize = GuideTokenSize, int tokenGap = GuideTokenGap)
        {
            tokenSize = Math.Max(18, tokenSize);
            tokenGap = Math.Max(0, tokenGap);
            var host = new Panel
            {
                Size = new Size(tokenSize, tokenSize),
                Margin = new Padding(0, 2, tokenGap, 0),
                BackColor = FacmDesignSystem.SurfaceRaised
            };
            FacmDesignSystem.Round(host, Math.Min(4, FacmDesignSystem.ControlRadius));
            var picture = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            var fallback = new Label
            {
                Dock = DockStyle.Fill,
                Text = ShortGuideToken(text),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(FacmThemeRuntime.Current.FontName, 7.5F, FontStyle.Bold)
            };
            host.Controls.Add(picture);
            host.Controls.Add(fallback);
            fallback.BringToFront();
            _toolTip.SetToolTip(host, text ?? string.Empty);
            _toolTip.SetToolTip(picture, text ?? string.Empty);
            _toolTip.SetToolTip(fallback, text ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(iconReference))
                _ = LoadGuideSectionIconAsync(picture, fallback, iconReference, generation);
            return host;
        }

        private async Task LoadGuideSectionIconAsync(PictureBox picture, Label fallback, string reference, int generation)
        {
            try
            {
                var bitmap = await _controller.LoadGuideAssetAsync(reference, _lifetime.Token);
                if (bitmap == null) return;
                if (IsDisposed || picture.IsDisposed || generation != _guideSectionRenderGeneration)
                {
                    bitmap.Dispose();
                    return;
                }
                _ownedGuideSectionIcons.Add(bitmap);
                picture.Image = bitmap;
                if (fallback != null && !fallback.IsDisposed) fallback.Visible = false;
            }
            catch (OperationCanceledException) { } catch (ObjectDisposedException) { } catch { }
        }

        private static string ShortGuideToken(string value)
        {
            var text = (value ?? string.Empty).Trim();
            if (text.Length <= 2) return text;
            return text.Substring(0, 1);
        }

        private static void ClearSectionVisuals(RecommendationSection section)
        {
            if (section == null || section.Visuals == null) return;
            var controls = section.Visuals.Controls.Cast<Control>().ToArray();
            section.Visuals.Controls.Clear();
            foreach (var control in controls) control.Dispose();
            section.Visuals.Visible = false;
        }

        private void ResetGuideSectionIcons()
        {
            _guideSectionRenderGeneration++;
            foreach (var section in RecommendationSections()) ClearSectionVisuals(section);
            foreach (var image in _ownedGuideSectionIcons) image.Dispose();
            _ownedGuideSectionIcons.Clear();
        }

        private void ClearGuidePresentation()
        {
            ResetGuideSectionIcons();
            _aramBalanceSection.Visible = false;
            _aramBalanceText.Text = string.Empty;
            _mayhemSection.Visible = false;
            ClearAugments();
            foreach (var section in RecommendationSections())
            {
                if (section.GuideFallback) HideRecommendationSection(section);
            }
        }

        private void ResetRecommendationSections()
        {
            ResetGuideSectionIcons();
            foreach (var section in RecommendationSections()) HideRecommendationSection(section);
            _aramBalanceSection.Visible = false;
            _aramBalanceText.Text = string.Empty;
            _mayhemSection.Visible = false;
            ClearAugments();
        }

        private static IReadOnlyList<LeagueBuildAdvisorRow> FindBuildRows(LeagueBuildRecommendation recommendation, string category)
        {
            if (recommendation == null || recommendation.Rows == null) return Array.Empty<LeagueBuildAdvisorRow>();
            return recommendation.Rows
                .Where(row => row != null && string.Equals(row.Category, category, StringComparison.OrdinalIgnoreCase))
                .ToList()
                .AsReadOnly();
        }

        private void RenderBench(LeagueRuntimeCompanionSnapshot snapshot)
        {
            var ids = snapshot.BenchEnabled && snapshot.SessionAvailable
                ? (snapshot.BenchSlots.Count == 0 ? snapshot.BenchChampionIds : snapshot.BenchSlots)
                : Array.Empty<int>();
            if (_benchEpoch != snapshot.BenchEpoch)
            {
                ClearBenchButtons();
                _benchEpoch = snapshot.BenchEpoch;
            }
            var pages = Math.Max(1, (ids.Count + BenchPageSize - 1) / BenchPageSize);
            _benchPage = Math.Max(0, Math.Min(_benchPage, pages - 1));
            var rerollAvailable = _controller.SupportsReroll && snapshot.CanReroll;
            var masteryAvailable = snapshot.CanChooseMastery;
            var scale = LeagueRuntimeCompanionWindowState.ResolveDpiScale(this);
            var fingerprint = string.Join(",", ids) + "|" + _benchPage + "|" + snapshot.ChoiceRevision + "|" +
                rerollAvailable + "|" + masteryAvailable + "|" + string.Join(",", ids.Where(snapshot.CanChoose)) +
                "|" + _actionBusy + "|" + string.Join(",", ids.Select(id => snapshot.BenchRating(id)?.Detail)) + "|" + scale;
            if (string.Equals(_benchRenderFingerprint, fingerprint, StringComparison.Ordinal)) return;
            _benchRenderFingerprint = fingerprint;

            var pageIds = ids.Skip(_benchPage * BenchPageSize).Take(BenchPageSize).ToArray();
            var rows = (pageIds.Length + BenchColumns - 1) / BenchColumns;
            var actionRows = pages > 1 || rerollAvailable || masteryAvailable ? 1 : 0;
            _benchHost.Height = (int)Math.Round((BenchHostVerticalPadding * 2 +
                (rows + actionRows) * (BenchButtonHeight + BenchControlVerticalMargin)) * scale);
            _benchHost.Visible = rows + actionRows > 0 && !_collapsed;
            var old = _benchPanel.Controls.Cast<Control>().ToArray();
            var buttons = old.OfType<BenchPortraitButton>().ToDictionary(button => button.Slot);
            var keep = new HashSet<Control>();
            var size = (int)Math.Round(BenchButtonHeight * scale);
            var gap = (int)Math.Round(BenchControlVerticalMargin * scale);
            _benchPanel.SuspendLayout();
            for (var index = 0; index < pageIds.Length; index++)
            {
                var id = pageIds[index];
                Control control;
                if (id == 0)
                {
                    control = new Panel { TabStop = false };
                }
                else
                {
                    if (!buttons.TryGetValue(index, out var button) || button.ChampionId != id)
                    {
                        button = CreateBenchButton(id);
                        button.Slot = index;
                        button.MouseDown += (sender, args) =>
                        {
                            if (args.Button == MouseButtons.Left) button.Pressed = (button.Tag as BenchTarget)?.Snapshot;
                        };
                        button.MouseUp += delegate
                        {
                            if (button.IsHandleCreated) button.BeginInvoke(new Action(() => button.Pressed = null));
                        };
                        button.KeyDown += (sender, args) =>
                        {
                            if (args.KeyCode == Keys.Enter || args.KeyCode == Keys.Space) button.Pressed = null;
                        };
                        button.Click += async delegate
                        {
                            var target = button.Tag as BenchTarget;
                            var pressed = button.Pressed;
                            button.Pressed = null;
                            if (target != null && (pressed == null || pressed.ChoiceRevision == target.Snapshot.ChoiceRevision))
                                await SwapToAsync(id, target.Snapshot);
                        };
                        _ = LoadBenchIconAsync(button, id);
                    }
                    button.Tag = new BenchTarget { ChampionId = id, Snapshot = snapshot };
                    button.Enabled = !_actionBusy && snapshot.CanChoose(id);
                    button.RankLabel = snapshot.BenchRankLabel(id);
                    var detail = snapshot.BenchRating(id)?.Detail;
                    button.AccessibleName = BenchText(LeagueBenchQuickPickUiTextKeys.Tooltip) + " #" + id;
                    if (detail != null) button.AccessibleName += " · " + detail;
                    _toolTip.SetToolTip(button, button.AccessibleName);
                    button.Invalidate();
                    control = button;
                }
                keep.Add(control);
                control.Size = new Size(size, size);
                control.Margin = new Padding(0, 0, gap, gap);
                control.TabIndex = index;
                if (control.Parent != _benchPanel) _benchPanel.Controls.Add(control);
                _benchPanel.Controls.SetChildIndex(control, index);
                _benchPanel.SetFlowBreak(control, index % BenchColumns == BenchColumns - 1 || index == pageIds.Length - 1);
            }
            foreach (var control in old)
                if (!keep.Contains(control)) control.Dispose();
            if (rerollAvailable)
            {
                var reroll = CreateInlineButton(CompanionText(LeagueRuntimeCompanionUiTextKeys.RerollShort) +
                    " (" + snapshot.RerollsRemaining + ")", Point.Empty, new Size(86, BenchButtonHeight));
                reroll.Enabled = !_actionBusy;
                reroll.Click += async delegate { await RerollOrMasteryAsync(snapshot, false); };
                _benchPanel.Controls.Add(reroll);
            }
            if (masteryAvailable)
            {
                var mastery = CreateInlineButton(CompanionText(LeagueRuntimeCompanionUiTextKeys.MasteryChoose),
                    Point.Empty, new Size(86, BenchButtonHeight));
                mastery.Enabled = !_actionBusy;
                mastery.Click += async delegate { await RerollOrMasteryAsync(snapshot, true); };
                _benchPanel.Controls.Add(mastery);
            }
            if (pages > 1)
            {
                _benchPanel.Controls.Add(CreateBenchNavButton(false));
                _benchPanel.Controls.Add(CreateBenchNavButton(true));
            }
            foreach (var action in _benchPanel.Controls.OfType<Button>().Where(button => !(button is BenchPortraitButton)))
            {
                action.Size = new Size((int)Math.Round(action.Width * scale), size);
                action.Margin = new Padding(0, 0, gap, gap);
                action.TabIndex = BenchPageSize + _benchPanel.Controls.GetChildIndex(action);
            }
            _benchPanel.ResumeLayout();
        }

        private async Task RerollOrMasteryAsync(LeagueRuntimeCompanionSnapshot expected, bool mastery)
        {
            if (_actionBusy || IsDisposed || expected == null ||
                (mastery ? !expected.CanChooseMastery : !_controller.SupportsReroll || !expected.CanReroll)) return;
            var success = mastery ? LeagueRuntimeCompanionUiTextKeys.MasteryChosen : LeagueRuntimeCompanionUiTextKeys.RerollSuccess;
            var unverified = mastery ? LeagueRuntimeCompanionUiTextKeys.MasteryUnavailable : LeagueRuntimeCompanionUiTextKeys.RerollUnverified;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            foreach (var control in _benchPanel.Controls.OfType<Button>()) control.Enabled = false;
            try
            {
                var result = mastery ? await _controller.TryChooseMasteryAsync(expected, _lifetime.Token) :
                    await _controller.TryRerollAsync(expected, _lifetime.Token);
                if (!IsDisposed) SetStatus(CompanionText(result.Success ? success : unverified),
                    result.Success ? FacmDesignSystem.Success : FacmDesignSystem.Warning);
                await _controller.RefreshAsync(_lifetime.Token);
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion bench choice failed: " + exception.GetType().Name);
                if (!IsDisposed) SetStatus(CompanionText(unverified), FacmDesignSystem.Warning);
            }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed)
                {
                    SetActionButtonsEnabled(true);
                    _benchRenderFingerprint = null;
                    var current = _controller.CurrentSnapshot;
                    if (current.HasBenchSurface) RenderBench(current);
                }
            }
        }

        private Button CreateBenchNavButton(bool next)
        {
            var button = CreateInlineButton(next ? "›" : "‹", Point.Empty, new Size(20, BenchButtonHeight));
            button.Margin = new Padding(0, 1, 4, 1);
            button.Click += delegate
            {
                var snapshot = _controller.CurrentSnapshot;
                var count = Math.Max(snapshot.BenchChampionIds.Count, snapshot.BenchSlots.Count);
                var pages = Math.Max(1, (int)Math.Ceiling(count / (double)BenchPageSize));
                _benchPage = next ? Math.Min(pages - 1, _benchPage + 1) : Math.Max(0, _benchPage - 1);
                _benchRenderFingerprint = null;
                RenderBench(snapshot);
            };
            var pageLabel = CompanionText(next ? LeagueRuntimeCompanionUiTextKeys.NextPage : LeagueRuntimeCompanionUiTextKeys.PreviousPage);
            button.AccessibleName = pageLabel;
            _toolTip.SetToolTip(button, pageLabel);
            return button;
        }

        private void ClearBenchButtons()
        {
            if (_benchPanel.Controls.Count == 0) return;
            var controls = _benchPanel.Controls.Cast<Control>().ToArray();
            _benchPanel.Controls.Clear();
            foreach (var control in controls) control.Dispose();
            _benchRenderFingerprint = null;
            _benchPage = 0;
        }

        private static void DrawPortraitRating(Graphics graphics, Rectangle portrait, Font font, string tier)
        {
            if (string.IsNullOrWhiteSpace(tier) || portrait.Width <= 0 || portrait.Height <= 0) return;
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            var text = TextRenderer.MeasureText(graphics, tier, font, Size.Empty, flags);
            var bounds = new Rectangle(Math.Max(1, portrait.Right - text.Width - 6), 1,
                Math.Min(portrait.Width - 2, text.Width + 4), Math.Min(portrait.Height - 2, text.Height + 2));
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            graphics.FillRectangle(Brushes.Black, bounds);
            TextRenderer.DrawText(graphics, tier, font, bounds, Color.White,
                flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private sealed class BenchPortraitButton : Button
        {
            internal int Slot, ChampionId;
            internal string RankLabel;
            internal Bitmap Portrait;
            internal LeagueRuntimeCompanionSnapshot Pressed;

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Portrait != null)
                {
                    e.Graphics.DrawImage(Portrait, ClientRectangle);
                    if (!Enabled)
                    {
                        using (var shade = new SolidBrush(Color.FromArgb(110, BackColor)))
                            e.Graphics.FillRectangle(shade, ClientRectangle);
                    }
                }
                else TextRenderer.DrawText(e.Graphics, ChampionId.ToString(CultureInfo.InvariantCulture), Font,
                    ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                DrawPortraitRating(e.Graphics, ClientRectangle, Font, RankLabel);
                if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2, -2));
            }
        }

        private BenchPortraitButton CreateBenchButton(int championId)
        {
            var button = new BenchPortraitButton
            {
                Width = BenchButtonHeight,
                Height = BenchButtonHeight,
                Margin = new Padding(0, 1, 5, 1),
                FlatStyle = FlatStyle.Flat,
                BackColor = FacmDesignSystem.Surface,
                ForeColor = FacmDesignSystem.Text,
                ChampionId = championId,
                Text = string.Empty,
                ImageAlign = ContentAlignment.MiddleCenter,
                BackgroundImageLayout = ImageLayout.Zoom,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                TabStop = true,
                Font = new Font(FacmThemeRuntime.Current.FontName, 8F)
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.BorderColor = FacmDesignSystem.BorderSoft;
            button.FlatAppearance.MouseOverBackColor = FacmDesignSystem.SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = FacmDesignSystem.SurfaceRaised;
            button.Resize += delegate { FacmDesignSystem.Round(button, Math.Min(5, FacmDesignSystem.ControlRadius)); };
            FacmDesignSystem.Round(button, Math.Min(5, FacmDesignSystem.ControlRadius));
            return button;
        }

        private async Task LoadBenchIconAsync(BenchPortraitButton button, int championId)
        {
            try
            {
                var bitmap = await LoadChampionBitmapAsync(championId);
                if (bitmap == null || IsDisposed || button.IsDisposed) return;
                button.Portrait = bitmap;
                button.Invalidate();
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch
            {
            }
        }

        private void EnsureLocalChampionIcon(int championId)
        {
            if (championId <= 0 || championId == _renderedChampionIconId) return;
            _renderedChampionIconId = championId;
            DetachChampionImage();
            _ = LoadLocalChampionPictureAsync(championId);
        }

        private async Task LoadLocalChampionPictureAsync(int championId)
        {
            try
            {
                var bitmap = await LoadChampionBitmapAsync(championId);
                if (bitmap == null || IsDisposed || championId != _renderedChampionIconId) return;
                DisposeOwnedGuideIcon();
                _championIcon.Image = bitmap;
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch
            {
            }
        }

        private async Task<Bitmap> LoadChampionBitmapAsync(int championId)
        {
            Bitmap cached;
            if (_championIcons.TryGetValue(championId, out cached)) return cached;
            var bytes = await _controller.LoadBenchChampionIconAsync(championId, _lifetime.Token);
            if (bytes == null || bytes.Length == 0 || IsDisposed) return null;
            var bitmap = DecodeBitmap(bytes, new Size(44, 44));
            if (bitmap == null) return null;
            _championIcons[championId] = bitmap;
            return bitmap;
        }

        private async Task SwapToAsync(int championId, LeagueRuntimeCompanionSnapshot expected)
        {
            if (championId <= 0 || IsDisposed || _actionBusy || expected == null || !expected.CanChoose(championId)) return;
            _actionBusy = true;
            SetActionButtonsEnabled(false);
            foreach (var control in _benchPanel.Controls.OfType<Button>()) control.Enabled = false;
            SetStatus(BenchText(LeagueBenchQuickPickUiTextKeys.Swapping), FacmDesignSystem.Accent);
            try
            {
                var result = await _controller.TryChooseAsync(championId, expected, _lifetime.Token);
                if (IsDisposed) return;
                SetStatus(
                    result.Success ? BenchText(LeagueBenchQuickPickUiTextKeys.Success) : DescribeSwapFailure(result.Status),
                    result.Success ? FacmDesignSystem.Success : FacmDesignSystem.Warning);
                await _controller.RefreshAsync(_lifetime.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception exception)
            {
                AppLog.Info("Runtime Companion quick swap failed: " + exception.Message);
                if (!IsDisposed)
                    SetStatus(BenchText(LeagueBenchQuickPickUiTextKeys.Rejected), FacmDesignSystem.Warning);
            }
            finally
            {
                _actionBusy = false;
                if (!IsDisposed)
                {
                    SetActionButtonsEnabled(true);
                    _benchRenderFingerprint = null;
                    var current = _controller.CurrentSnapshot;
                    if (current.HasBenchSurface) RenderBench(current);
                }
            }
        }

        private async Task LoadGuideChampionPictureAsync(string reference, int championId)
        {
            try
            {
                var bytes = await _controller.LoadGuideChampionIconAsync(reference, _lifetime.Token);
                if (bytes == null || bytes.Length == 0 || IsDisposed || championId != _renderedGuideChampionId) return;
                var bitmap = DecodeBitmap(bytes, new Size(44, 44));
                if (bitmap == null) return;
                DetachChampionImage();
                _ownedGuideIcon = bitmap;
                _championIcon.Image = bitmap;
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch
            {
            }
        }

        private void DetachChampionImage()
        {
            _championIcon.Image = null;
            DisposeOwnedGuideIcon();
        }

        private void DisposeOwnedGuideIcon()
        {
            var owned = _ownedGuideIcon;
            _ownedGuideIcon = null;
            if (owned != null) owned.Dispose();
        }

        private void TogglePin()
        {
            _pinned = !_pinned;
            TopMost = _pinned;
            _pinButton.ForeColor = _pinned ? FacmDesignSystem.Accent : FacmDesignSystem.TextMuted;
            _pinButton.AccessibleName = CompanionText(
                _pinned ? LeagueRuntimeCompanionUiTextKeys.Unpin : LeagueRuntimeCompanionUiTextKeys.Pin);
            _toolTip.SetToolTip(
                _pinButton,
                CompanionText(_pinned ? LeagueRuntimeCompanionUiTextKeys.Unpin : LeagueRuntimeCompanionUiTextKeys.Pin));
            _pinButton.Invalidate();
        }

        private void SetCollapsed(bool collapsed)
        {
            if (_collapsed == collapsed) return;
            _collapsed = collapsed;
            _context.Visible = !collapsed;
            _benchHost.Visible = !collapsed && _controller.CurrentSnapshot.HasBenchSurface && _benchPanel.Controls.OfType<Button>().Any();
            _bodyShell.Visible = !collapsed;
            _collapseButton.Text = collapsed ? "+" : "−";
            _collapseButton.AccessibleName = CompanionText(
                collapsed ? LeagueRuntimeCompanionUiTextKeys.Expand : LeagueRuntimeCompanionUiTextKeys.Collapse);
            _toolTip.SetToolTip(
                _collapseButton,
                CompanionText(collapsed ? LeagueRuntimeCompanionUiTextKeys.Expand : LeagueRuntimeCompanionUiTextKeys.Collapse));
            SetFixedClientSize(
                _expandedClientWidth,
                collapsed ? _collapsedClientHeight : _expandedClientHeight);
            KeepInsideWorkingArea();
            FacmDesignSystem.Round(this, FacmDesignSystem.WindowRadius);
            UpdateScrollIndicator();
        }

        private void SetFixedClientSize(int width, int height)
        {
            MaximumSize = Size.Empty;
            MinimumSize = Size.Empty;
            ClientSize = new Size(width, height);
            MinimumSize = Size;
            MaximumSize = Size;
        }

        private void SetStatus(string text, Color color)
        {
            _status.Text = char.ConvertFromUtf32(0x25CF);
            _status.ForeColor = color;
            if (_toolTip != null) _toolTip.SetToolTip(_status, text ?? string.Empty);
        }

        private Button CreateChromeButton(string text, int x, int width)
        {
            var button = new Button
            {
                Text = text,
                Location = new Point(x, 4),
                Size = new Size(width, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = FacmDesignSystem.Canvas,
                ForeColor = FacmDesignSystem.TextMuted,
                Cursor = Cursors.Hand,
                TabStop = false,
                Font = new Font("Segoe UI", 10F, FontStyle.Regular)
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = FacmDesignSystem.SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = FacmDesignSystem.SurfaceRaised;
            return button;
        }

        private void WireDrag(Control control)
        {
            control.MouseDown += BeginDrag;
            control.MouseMove += ContinueDrag;
            control.MouseUp += EndDrag;
        }

        private void BeginDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragCursor = Cursor.Position;
            _dragWindow = Location;
        }

        private void ContinueDrag(object sender, MouseEventArgs e)
        {
            if (!_dragging || e.Button != MouseButtons.Left) return;
            var current = Cursor.Position;
            Location = new Point(_dragWindow.X + current.X - _dragCursor.X, _dragWindow.Y + current.Y - _dragCursor.Y);
        }

        private void EndDrag(object sender, MouseEventArgs e)
        {
            _dragging = false;
            KeepInsideWorkingArea();
        }

        private void KeepInsideWorkingArea()
        {
            var area = Screen.FromRectangle(Bounds).WorkingArea;
            Location = new Point(
                Math.Max(area.Left, Math.Min(Left, area.Right - Width)),
                Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
        }

        private void ReleaseCountdown()
        {
            if (_countdownReleased) return;
            _countdownReleased = true;
            _countdownTimer.Stop();
            _countdownTimer.Dispose();
            _voice?.Suspend();
            _timerSnapshot = null;
        }

        private void HandleClosed(object sender, FormClosedEventArgs e)
        {
            _pollTimer.Stop();
            _pollTimer.Dispose();
            ReleaseCountdown();
            _controller.SnapshotChanged -= HandleSnapshotChanged;
            try { _lifetime.Cancel(); }
            catch { }

            DetachChampionImage();
            ClearAugments();
            ResetGuideSectionIcons();
            foreach (var bitmap in _championIcons.Values) bitmap.Dispose();
            _championIcons.Clear();
            _toolTip.Dispose();
            _controller.Dispose();
            _lifetime.Dispose();
        }

        private string BuildWindowTitle()
        {
            return UiTextRuntime.Text(UiTextKeys.AppName) + " · " + LeagueRecommendationText.Get(_ui, LeagueRecommendationUiTextKeys.Title);
        }

        private string BenchText(string key)
        {
            return LeagueBenchQuickPickText.Get(_ui, key);
        }

        private string CompanionText(string key)
        {
            return LeagueRuntimeCompanionText.Get(_ui, key);
        }

        private string T(string key)
        {
            return LeagueAdvisorText.Get(_ui, key);
        }

        private static string BuildFingerprint(LeagueBuildAdvisorSnapshot build)
        {
            if (build == null) return null;
            return build.ChampionId.ToString(CultureInfo.InvariantCulture) + "|" +
                   (build.Mode ?? string.Empty) + "|" +
                   (build.Position ?? string.Empty) + "|" +
                   (build.Version ?? string.Empty) + "|" +
                   (build.Status ?? string.Empty);
        }

        private static string BuildContextMeta(LeagueBuildAdvisorSnapshot build)
        {
            if (build == null) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(build.Mode)) parts.Add(build.Mode.ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(build.Position) && !string.Equals(build.Position, "none", StringComparison.OrdinalIgnoreCase))
                parts.Add(build.Position.ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(build.Version)) parts.Add(build.Version);
            return string.Join(" · ", parts);
        }

        private string BuildStats(LeagueBuildRecommendation recommendation)
        {
            if (recommendation == null) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(recommendation.Tier)) parts.Add(recommendation.Tier);
            if (recommendation.Rank > 0)
                parts.Add(CompanionText(LeagueRuntimeCompanionUiTextKeys.RankShort) + " " + recommendation.Rank.ToString(CultureInfo.InvariantCulture));
            if (recommendation.WinRate.HasValue)
                parts.Add(CompanionText(LeagueRuntimeCompanionUiTextKeys.WinShort) + " " + FormatNormalizedRate(recommendation.WinRate));
            if (recommendation.PickRate.HasValue)
                parts.Add(CompanionText(LeagueRuntimeCompanionUiTextKeys.PickShort) + " " + FormatNormalizedRate(recommendation.PickRate));
            if (recommendation.BanRate.HasValue)
                parts.Add(CompanionText(LeagueRuntimeCompanionUiTextKeys.BanShort) + " " + FormatNormalizedRate(recommendation.BanRate));
            return string.Join(" · ", parts);
        }

        private static string BuildApplyContext(LeagueBuildAdvisorSnapshot snapshot)
        {
            if (snapshot == null) return string.Empty;
            var champion = string.IsNullOrWhiteSpace(snapshot.ChampionName)
                ? FormatChampionId(snapshot.ChampionId)
                : snapshot.ChampionName + " " + FormatChampionId(snapshot.ChampionId);
            return (snapshot.Phase ?? string.Empty) + " · " + champion + " · " +
                   (snapshot.Mode ?? string.Empty) + " / " + (snapshot.Position ?? string.Empty) + " · " +
                   (snapshot.Source ?? string.Empty) + " " + (snapshot.Version ?? string.Empty);
        }

        private static string BuildMayhemContextMeta(MayhemChampionResult result)
        {
            if (result == null) return MayhemUiCopy.CardSubtitle;
            var parts = new List<string> { MayhemUiCopy.CompactCardSubtitle };
            if (!string.IsNullOrWhiteSpace(result.Patch)) parts.Add(MayhemUiCopy.PatchPrefix + result.Patch);
            return string.Join(MayhemUiCopy.SeparatorDot, parts);
        }

        private static string BuildMayhemStats(MayhemChampionResult result)
        {
            if (result == null) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(result.Tier)) parts.Add(result.Tier);
            if (result.Rank.HasValue) parts.Add(MayhemUiCopy.RankPrefix + result.Rank.Value.ToString(CultureInfo.InvariantCulture));
            if (result.WinRate.HasValue)
                parts.Add(MayhemUiCopy.Win + result.WinRate.Value.ToString("0.0", CultureInfo.InvariantCulture) + "%");
            if (result.PickRate.HasValue)
                parts.Add(MayhemUiCopy.Pick + result.PickRate.Value.ToString("0.0", CultureInfo.InvariantCulture) + "%");
            return string.Join(MayhemUiCopy.SeparatorDot, parts);
        }

        private static string FormatChampionId(int value)
        {
            return "#" + value.ToString(CultureInfo.InvariantCulture);
        }

        private static string FormatNormalizedRate(double? rate)
        {
            if (!rate.HasValue) return string.Empty;
            var value = rate.Value;
            if (Math.Abs(value) <= 1.0) value *= 100.0;
            return value.ToString("0.0", CultureInfo.InvariantCulture) + "%";
        }

        private static Bitmap DecodeBitmap(byte[] bytes, Size size)
        {
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var source = Image.FromStream(stream, true, true))
                    return new Bitmap(source, size);
            }
            catch
            {
                return null;
            }
        }

        private static string BuildSkillText(MayhemChampionResult result)
        {
            var values = (result.SkillPriority ?? new List<MayhemSkillPriority>())
                .Where(value => value != null)
                .Select(value => FirstNonEmpty(value.Key, value.Name))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Take(4)
                .ToArray();
            if (values.Length > 0) return string.Join(" → ", values);
            return string.IsNullOrWhiteSpace(result.SkillOrder) ? MayhemUiCopy.NoValue : result.SkillOrder;
        }

        private static string BuildSpellText(MayhemChampionResult result)
        {
            var values = (result.SummonerSpells ?? new List<MayhemBuildItem>())
                .Where(value => value != null)
                .Select(value => FirstNonEmpty(value.Name, value.Id))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Take(2)
                .ToArray();
            return values.Length == 0 ? MayhemUiCopy.NoValue : string.Join(" + ", values);
        }

        private static string BuildMayhemItemListText(IEnumerable<MayhemBuildItem> items, int maxItems)
        {
            if (items == null || maxItems <= 0) return MayhemUiCopy.NoValue;
            var values = items
                .Where(item => item != null)
                .Select(item => FirstNonEmpty(item.Name, item.Id))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(maxItems)
                .ToArray();
            return values.Length == 0 ? MayhemUiCopy.NoValue : string.Join(MayhemUiCopy.CoreArrow, values);
        }

        private static IEnumerable<MayhemBuildItem> FirstMayhemCoreItems(MayhemChampionResult result)
        {
            if (result == null || result.CoreBuilds == null || result.CoreBuilds.Count == 0 || result.CoreBuilds[0] == null)
                return Array.Empty<MayhemBuildItem>();
            return result.CoreBuilds[0].Items ?? new List<MayhemBuildItem>();
        }

        private static string BuildMayhemCoreText(MayhemChampionResult result)
        {
            if (result == null) return MayhemUiCopy.NoValue;
            if (result.CoreBuilds != null && result.CoreBuilds.Count > 0 && result.CoreBuilds[0] != null)
            {
                var projected = BuildMayhemItemListText(result.CoreBuilds[0].Items, 5);
                if (!string.Equals(projected, MayhemUiCopy.NoValue, StringComparison.Ordinal)) return projected;
            }
            var legacy = (result.CoreItems ?? new List<string>())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .ToArray();
            return legacy.Length == 0 ? MayhemUiCopy.NoValue : string.Join(MayhemUiCopy.CoreArrow, legacy);
        }

        private static string BuildItemText(MayhemChampionResult result)
        {
            var values = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buildItems = (result.StarterItems ?? new List<MayhemBuildItem>())
                .Concat(result.BootItems ?? new List<MayhemBuildItem>())
                .Concat(result.CoreBuilds != null && result.CoreBuilds.Count > 0 && result.CoreBuilds[0] != null
                    ? result.CoreBuilds[0].Items ?? new List<MayhemBuildItem>()
                    : new List<MayhemBuildItem>());
            foreach (var item in buildItems)
            {
                if (item == null) continue;
                var value = FirstNonEmpty(item.Name, item.Id);
                if (string.IsNullOrWhiteSpace(value) || !seen.Add(value)) continue;
                values.Add(value);
                if (values.Count >= 12) break;
            }
            if (values.Count == 0)
            {
                foreach (var value in (result.CoreItems ?? new List<string>()).Where(value => !string.IsNullOrWhiteSpace(value)))
                {
                    if (!seen.Add(value)) continue;
                    values.Add(value);
                    if (values.Count >= 12) break;
                }
            }
            return values.Count == 0 ? MayhemUiCopy.NoValue : string.Join(" → ", values);
        }

        private static string FormatRate(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) + "%" : "—";
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null) return string.Empty;
            foreach (var value in values)
                if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
            return string.Empty;
        }

        private string DescribeSwapFailure(LeagueBenchSwapStatus status)
        {
            switch (status)
            {
                case LeagueBenchSwapStatus.TargetUnavailable:
                    return BenchText(LeagueBenchQuickPickUiTextKeys.Unavailable);
                case LeagueBenchSwapStatus.VerificationFailed:
                    return BenchText(LeagueBenchQuickPickUiTextKeys.VerifyFailed);
                case LeagueBenchSwapStatus.BenchDisabled:
                    return BenchText(LeagueBenchQuickPickUiTextKeys.Disabled);
                case LeagueBenchSwapStatus.SessionUnavailable:
                    return BenchText(LeagueBenchQuickPickUiTextKeys.Waiting);
                default:
                    return BenchText(LeagueBenchQuickPickUiTextKeys.Rejected);
            }
        }

        internal static void ValidateForSmokeTest()
        {
            if (DesignWidth < 300 || DesignWidth > 340)
                throw new InvalidOperationException("Runtime Companion width left the compact design contract.");
            if (ResolveExpandedHeight(728) < MinimumExpandedHeight || ResolveExpandedHeight(728) > MaximumExpandedHeight)
                throw new InvalidOperationException("Runtime Companion 768p working-area height policy is invalid.");
            if (ResolveExpandedHeight(2160) != MaximumExpandedHeight)
                throw new InvalidOperationException("Runtime Companion maximum height cap drifted.");
            if (HeaderHeight + ContextHeight + BenchHeight >= MinimumExpandedHeight)
                throw new InvalidOperationException("Runtime Companion fixed regions leave no useful scroll body.");
            var benchRequiredHeight = (BenchHostVerticalPadding * 2) + 2 * (BenchButtonHeight + BenchControlVerticalMargin);
            if (benchRequiredHeight > BenchHeight)
                throw new InvalidOperationException("Runtime Companion Bench controls exceed the fixed Bench host height.");
            if (AugmentColumnTotalWidth > BodyContentWidth)
                throw new InvalidOperationException("Runtime Companion compact content width contract drifted.");
            if (AugmentPageSize != 5 || BenchPageSize != 10 || BenchColumns != 5 ||
                BenchPageSize != 2 * BenchColumns || AugmentRowHeight < 32)
                throw new InvalidOperationException("Runtime Companion compact paging contract drifted.");
            if (new MayhemAugmentRow { Rarity = "kPrismatic" }.RarityKind != "prism" ||
                new MayhemAugmentRow { Rarity = "kGold" }.RarityKind != "gold" ||
                new MayhemAugmentRow { Rarity = "kSilver" }.RarityKind != "silver" ||
                new MayhemAugmentRow { Rarity = "kEventChoice" }.RarityKind != "other")
                throw new InvalidOperationException("Runtime Companion augment rarity mapping regressed.");
            if (RecommendationBaseHeight < 56 || SectionWidth != BodyContentWidth || AlternativeRowHeight > 48)
                throw new InvalidOperationException("Runtime Companion recommendation density contract drifted.");
            if (SectionCaptionWidth >= SectionContentX || SectionContentX + SectionContentWidth != SectionWidth)
                throw new InvalidOperationException("Runtime Companion caption/content columns overlap or leave the compact body width.");
            var compactBodyViewport = MaximumExpandedHeight - HeaderHeight - ContextHeight - BenchHeight;
            if (MaximumExpandedHeight != 420 || MinimumExpandedHeight != 360 || compactBodyViewport < RecommendationBaseHeight * 3)
                throw new InvalidOperationException("Runtime Companion compact vertical footprint no longer leaves a useful scroll body.");
            if (MoreButtonHeight < 22 || MoreButtonTop < 0 || MoreButtonTop + MoreButtonHeight > RecommendationBaseHeight - 1)
                throw new InvalidOperationException("Runtime Companion progressive-disclosure control is vertically clipped inside its recommendation row.");
            // The 420 px Akari-style surface intentionally does not force every Mayhem module into the first viewport.
            // Lower build/ARAM/augment content is reached through the existing body wheel scroll; module-local geometry
            // must remain valid, but total content height is allowed to exceed compactBodyViewport.
            if (GuideTokenSize * 5 + GuideTokenGap * 4 > 214)
                throw new InvalidOperationException("Runtime Companion guide icon density no longer fits the compact recommendation row.");
            if ((24 * 6) + (3 * 5) > SectionActionContentWidth)
                throw new InvalidOperationException("Runtime Companion grouped rune icons no longer fit beside the Apply action.");
            if (BuildPrimaryIconLimit("runes") != 6 || BuildPrimaryIconLimit("skills") != 4)
                throw new InvalidOperationException("Runtime Companion grouped rune/skill visual limits drifted.");

            var scrollTop = ResolveScrollThumbForSmokeTest(238, 1000, 0);
            var scrollMiddle = ResolveScrollThumbForSmokeTest(238, 1000, 381);
            var scrollBottom = ResolveScrollThumbForSmokeTest(238, 1000, 762);
            if (scrollTop.IsEmpty || scrollTop.Top != 0 || scrollTop.Height < 24 ||
                scrollMiddle.Top <= 0 || scrollMiddle.Bottom >= 238 ||
                scrollBottom.Bottom != 238 ||
                !ResolveScrollThumbForSmokeTest(238, 238, 0).IsEmpty)
                throw new InvalidOperationException("Runtime Companion scroll indicator geometry drifted.");

            LeagueRuntimeCompanionController.ValidateForSmokeTest();
            if (LeagueRuntimeCompanionText.DefaultsForSmokeTest().Count < 38)
                throw new InvalidOperationException("Runtime Companion localized copy is incomplete.");
            if (ResolveDraftChampionId(new LeagueLivePlayerRow { ChampionPickIntent = 58 }, true) != 58 ||
                ResolveDraftChampionId(new LeagueLivePlayerRow { ChampionPickIntent = 58 }, false) != 0)
                throw new InvalidOperationException("Runtime Companion draft intent visibility policy regressed.");

            var recommendation = new LeagueBuildRecommendation
            {
                Tier = "T1",
                Rank = 3,
                WinRate = 0.5432,
                PickRate = 0.123,
                BanRate = 0.045
            };
            recommendation.Rows.Add(new LeagueBuildAdvisorRow { Category = "runes", Recommendation = "Conqueror", Evidence = "pick 60.0%" });
            recommendation.Rows.Add(new LeagueBuildAdvisorRow { Category = "runes", Recommendation = "Press the Attack", Evidence = "pick 20.0%" });
            recommendation.Rows.Add(new LeagueBuildAdvisorRow { Category = "starter-items", Recommendation = "Doran's Blade", Evidence = "pick 55.0%" });
            var build = new LeagueBuildAdvisorSnapshot
            {
                ChampionId = 58,
                ChampionName = "Renekton",
                Mode = "ranked",
                Position = "top",
                Version = "16.18",
                Status = "ready",
                Recommendation = recommendation
            };
            var meta = BuildContextMeta(build);
            if (meta.IndexOf("RANKED", StringComparison.Ordinal) < 0 ||
                meta.IndexOf("TOP", StringComparison.Ordinal) < 0 ||
                meta.IndexOf("16.18", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Runtime Companion context projection is invalid.");
            var rows = FindBuildRows(recommendation, "runes");
            if (rows.Count != 2 || rows[0].Recommendation != "Conqueror" || FindBuildRows(recommendation, "core-items").Count != 0)
                throw new InvalidOperationException("Runtime Companion alternative recommendation mapping is invalid.");
            if (!string.Equals(FormatNormalizedRate(recommendation.WinRate), "54.3%", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion percentage formatting is invalid.");
            if (!string.Equals(FormatChampionId(58), "#58", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion champion-id token formatting is invalid.");

            var mayhem = new MayhemChampionResult
            {
                ChampionName = "Seraphine",
                Tier = "S+",
                Rank = 3,
                WinRate = 54.32,
                Patch = "26.18",
                SkillPriority = new List<MayhemSkillPriority>
                {
                    new MayhemSkillPriority { Key = "Q", Name = "Q" },
                    new MayhemSkillPriority { Key = "E", Name = "E" },
                    new MayhemSkillPriority { Key = "W", Name = "W" }
                },
                SummonerSpells = new List<MayhemBuildItem>
                {
                    new MayhemBuildItem { Name = "Flash" },
                    new MayhemBuildItem { Name = "Mark" }
                }
            };
            if (!string.Equals(BuildSkillText(mayhem), "Q → E → W", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion Mayhem skill fallback is invalid.");
            if (!string.Equals(BuildSpellText(mayhem), "Flash + Mark", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion Mayhem spell fallback is invalid.");
            mayhem.StarterItems = new List<MayhemBuildItem>
            {
                new MayhemBuildItem { Name = "Starter A" },
                new MayhemBuildItem { Name = "Starter B" }
            };
            mayhem.BootItems = new List<MayhemBuildItem>
            {
                new MayhemBuildItem { Name = "Boot A" }
            };
            mayhem.CoreBuilds = new List<MayhemBuildPath>
            {
                new MayhemBuildPath
                {
                    Rank = 1,
                    Items = new List<MayhemBuildItem>
                    {
                        new MayhemBuildItem { Name = "Core A" },
                        new MayhemBuildItem { Name = "Core B" }
                    }
                }
            };
            if (!string.Equals(BuildMayhemItemListText(mayhem.StarterItems, 3), "Starter A" + MayhemUiCopy.CoreArrow + "Starter B", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion Mayhem starter-item projection is invalid.");
            if (!string.Equals(BuildMayhemItemListText(mayhem.BootItems, 2), "Boot A", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion Mayhem boots projection is invalid.");
            if (!string.Equals(BuildMayhemCoreText(mayhem), "Core A" + MayhemUiCopy.CoreArrow + "Core B", StringComparison.Ordinal))
                throw new InvalidOperationException("Runtime Companion Mayhem core-build projection is invalid.");
            if (BuildMayhemStats(mayhem).IndexOf(MayhemUiCopy.RankPrefix, StringComparison.Ordinal) < 0 ||
                BuildMayhemStats(mayhem).IndexOf(MayhemUiCopy.Win, StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Runtime Companion Mayhem headline statistics are incomplete.");
            if (HasLimitedAugments(0) || !HasLimitedAugments(1) ||
                !HasLimitedAugments(2) || HasLimitedAugments(5))
                throw new InvalidOperationException("Runtime Companion augment completeness label regressed.");
            if (ResolveBalanceTextHeight(90) < 90 ||
                ResolveBalanceTextHeight(500) > 240 ||
                ResolveBalanceTextHeight(15) < 46)
                throw new InvalidOperationException("Runtime Companion ARAM balance text height is not bounded.");
            if (ShouldShowAramBaseBalance(mayhem))
                throw new InvalidOperationException("Runtime Companion rendered an empty ARAM balance section.");
            mayhem.BaseBalanceSummary = "基础 ARAM（完整）：造成伤害 +5%"; // ui-text-contract: allow
            if (!ShouldShowAramBaseBalance(mayhem))
                throw new InvalidOperationException("Runtime Companion lost available ARAM balance presentation.");
        }
    }
}
