using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.Services;
using FACM.Theming;

namespace FACM.League
{
    internal sealed class LeagueEfficiencyForm : Form
    {
        private readonly LeagueEfficiencyModule _module;
        private readonly UiTextCatalog _ui;
        private readonly TextBox _exitGame;
        private readonly TextBox _closeLobby;
        private readonly CheckBox _autoHonor;
        private readonly ComboBox _honorStrategy;
        private readonly NumericUpDown _honorVoteLimit;
        private readonly CheckBox _autoReturn;
        private readonly CheckBox _autoSearch;
        private readonly CheckBox _waitForInvitees;
        private readonly CheckBox _roomNotices;
        private readonly CheckBox _autoAccept;
        private readonly CheckBox _readyReminder;
        private readonly CheckBox _autoReconnect;
        private readonly CheckBox _respawnOverlay;
        private readonly CheckBox _autoAramTeamSide;
        private readonly CheckBox _aramTeamSideVisibleToTeam;
        private readonly TextBox _loginSignature;
        private readonly CheckBox _autoLoginSignature;
        private readonly CheckBox _autoLoginRanked;
        private readonly ComboBox _loginRankQueue;
        private readonly ComboBox _loginRankTier;
        private readonly ComboBox _loginRankDivision;
        private readonly CheckBox _offlineLock;
        private readonly CheckBox _autoReply, _replyAway;
        private readonly TextBox _replyText;
        private readonly CheckBox _autoHandleInvitations;
        private readonly CheckBox _skipInvitationsWhenAway;
        private readonly CheckBox _autoSkipLeader;
        private readonly ComboBox _invitationGameType;
        private readonly ComboBox _invitationAction;
        private readonly Dictionary<string, string> _invitationPolicies;
        private readonly CheckBox _autoPick;
        private readonly CheckBox _autoBan;
        private readonly CheckBox _autoSelectPause;
        private readonly ComboBox _pickChampion;
        private readonly ComboBox _banChampion;
        private readonly CancellationTokenSource _catalogRequest = new CancellationTokenSource();
        private readonly NumericUpDown _minPartySize;
        private readonly NumericUpDown _matchmakingDelaySeconds;
        private readonly NumericUpDown _acceptDelaySeconds;
        private readonly ComboBox _stopPolicy;
        private readonly NumericUpDown _stopAfterSeconds;
        private readonly Label _help;
        private Action _refreshAutomationPreset;
        private readonly Label _status;
        private readonly Label _honorStatus;
        private readonly Label _invitationStatus;
        private bool _loading = true;
        private bool _loginSignatureDirty;
        private TableLayoutPanel _settingsRoot, _insightsRoot;
        private LeagueLobbyRoomPanel _roomPanel;
        private LeagueSocialPanel _socialPanel;
        private LeagueConversationPanel _conversationPanel;
        private LeaguePostgameSocialPanel _postgameSocialPanel;
        private Button _postgameReviewButton;
        private TextBox _postgameReviewText;
        private FlowLayoutPanel _postgameReviewNavigation;
        private Button _postgameReviewPrevious, _postgameReviewNext, _postgameReviewFilter;
        private bool _postgameReviewPersonalOnly;
        private LeaguePostgameReviewContext _postgameReview;
        private LeaguePostgameReview _postgameReviewResult;
        private int _postgameReviewPage;
        private CancellationTokenSource _postgameReviewRequest;
        private ComboBox _rewardKind;
        private TextBox _rewardFilter;
        private ListBox _rewardDetails;
        private Label _rewardSummary;
        private LeagueRewardsOverview _rewardData;
        private Button _lootRefresh, _assetRead, _seriesRead, _rewardPrevious, _rewardNext, _seriesDetails, _lootAcknowledge, _lootAcknowledgeBatch, _lootRecipes, _lootCraft, _lootRedeem, _lootMilestones, _objectivesRead, _missionClaim, _missionClaimBatch, _missionViewed, _missionViewedAll, _seriesOpt, _milestoneClaim, _massPreview, _progressRead, _progressClaim, _eventRead, _eventClaim, _storeRead, _storePreview, _storeBuy;
        private NumericUpDown _craftRepeat, _massQuantity;
        private CheckedListBox _grantChoices;
        private Button _grantClaim, _grantDetails;
        private LeagueGenericGrantChoice _grantPlan;
        private FlowLayoutPanel _massEditor, _slotEditor;
        private LeagueLootRecipe _slotCatalog;
        private readonly List<ComboBox> _slotInputs = new List<ComboBox>();
        private bool _updatingSlots;
        private ComboBox _massItems;
        private TextBox _massSearch;
        private Label _massSelectionText;
        private LeagueLootRecipe _massCatalog;
        private readonly Dictionary<int, int> _massSelection = new Dictionary<int, int>();
        private bool _updatingMassEditor;
        private Label _craftCost;
        private Label _lootStatus;
        private readonly Dictionary<string, Label> _insightLabels = new Dictionary<string, Label>();
        private CancellationTokenSource _insightRequest;
        private string _shownInsightPhase;
        private bool _insightsOpen;
        private static readonly Dictionary<string, string> RankedDisplayKeys =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "RANKED_SOLO_5x5", LeaguePresenceUiTextKeys.RankedQueueSolo },
                { "RANKED_FLEX_SR", LeaguePresenceUiTextKeys.RankedQueueFlex },
                { "CHERRY", LeaguePresenceUiTextKeys.RankedQueueArena },
                { "RANKED_TFT", LeaguePresenceUiTextKeys.RankedQueueTft },
                { "RANKED_TFT_TURBO", LeaguePresenceUiTextKeys.RankedQueueTftTurbo },
                { "RANKED_TFT_DOUBLE_UP", LeaguePresenceUiTextKeys.RankedQueueTftDoubleUp },
                { "RANKED_FLEX_TT", LeaguePresenceUiTextKeys.RankedQueueFlex3v3 },
                { "IRON", LeaguePresenceUiTextKeys.RankedTierIron },
                { "BRONZE", LeaguePresenceUiTextKeys.RankedTierBronze },
                { "SILVER", LeaguePresenceUiTextKeys.RankedTierSilver },
                { "GOLD", LeaguePresenceUiTextKeys.RankedTierGold },
                { "PLATINUM", LeaguePresenceUiTextKeys.RankedTierPlatinum },
                { "EMERALD", LeaguePresenceUiTextKeys.RankedTierEmerald },
                { "DIAMOND", LeaguePresenceUiTextKeys.RankedTierDiamond },
                { "MASTER", LeaguePresenceUiTextKeys.RankedTierMaster },
                { "GRANDMASTER", LeaguePresenceUiTextKeys.RankedTierGrandmaster },
                { "CHALLENGER", LeaguePresenceUiTextKeys.RankedTierChallenger }
            };

        public LeagueEfficiencyForm(LeagueEfficiencyModule module, UiTextCatalog ui)
        {
            _module = module ?? throw new ArgumentNullException(nameof(module));
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));

            Text = T(LeagueEfficiencyUiTextKeys.WindowTitle);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 760);
            MinimumSize = new Size(680, 650);
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            Font = new Font(FacmThemeRuntime.Current.FontName, 9F);
            FacmWindowChrome.SetSubtitle(this, T(LeagueEfficiencyUiTextKeys.Hint));

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24),
                ColumnCount = 1,
                RowCount = 34,
                BackColor = FacmDesignSystem.Canvas,
                AutoScroll = true
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            for (var row = 0; row < 5; row++) root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            for (var row = 0; row < 4; row++) root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            for (var row = 0; row < 3; row++) root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Insert(root.RowStyles.Count - 1, new RowStyle(SizeType.Absolute, 82));
            root.RowCount = root.RowStyles.Count;

            _settingsRoot = root;
            var titleBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124F));
            titleBar.Controls.Add(new Label
            {
                Text = T(LeagueEfficiencyUiTextKeys.Title),
                Dock = DockStyle.Fill,
                Font = new Font(Font.FontFamily, 18F, FontStyle.Bold),
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            var openInsights = CreateButton(T(LeagueEfficiencyUiTextKeys.InsightOpen), 116, FacmButtonTone.Secondary);
            openInsights.Click += delegate { ShowInsights(); };
            titleBar.Controls.Add(openInsights, 1, 0);
            root.Controls.Add(titleBar, 0, 0);
            _help = new Label
            {
                Text = T(LeagueEfficiencyUiTextKeys.Hint),
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.TopLeft,
                AutoEllipsis = true
            };
            root.RowStyles[1].Height = 184;
            var presetPanel = CreateAutomationPresetPanel();
            root.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.HotkeySection)), 0, 2);

            _exitGame = AddHotkeyRow(root, 3, T(LeagueEfficiencyUiTextKeys.ExitGame), T(LeagueEfficiencyUiTextKeys.ExitGameHint), _module.ExitGameHotkey);
            _closeLobby = AddHotkeyRow(root, 4, T(LeagueEfficiencyUiTextKeys.CloseLobby), T(LeagueEfficiencyUiTextKeys.CloseLobbyHint), _module.CloseLobbyHotkey);

            var hotkeyFooter = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = FacmDesignSystem.Canvas
            };
            hotkeyFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            hotkeyFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122));
            hotkeyFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            _status = new Label
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var save = CreateButton(T(LeagueEfficiencyUiTextKeys.Save), 140, FacmButtonTone.Primary);
            save.Click += delegate { SaveBindings(); };
            var closeLobby = CreateButton(UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseRun), 112, FacmButtonTone.Secondary);
            closeLobby.Click += async delegate
            {
                closeLobby.Enabled = false;
                _status.Text = UiTextRuntime.Text(UiTextKeys.LeagueLobbyClosePending);
                try
                {
                    var result = await _module.RunCloseLobbyAsync();
                    if (!IsDisposed && Visible) _status.Text = result.LobbyMessage;
                }
                catch (Exception error)
                {
                    AppLog.Info("Native close-lobby failed: " + error.GetType().Name);
                    if (!IsDisposed && Visible) _status.Text = UiTextRuntime.Text(UiTextKeys.LeagueLobbyCloseUnconfirmed);
                }
                finally { if (!IsDisposed) closeLobby.Enabled = true; }
            };
            hotkeyFooter.Controls.Add(_status, 0, 0);
            hotkeyFooter.Controls.Add(closeLobby, 1, 0);
            hotkeyFooter.Controls.Add(save, 2, 0);
            root.Controls.Add(hotkeyFooter, 0, 5);

            _honorStatus = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true,
                Text = FormatHonorStatus(_module.LastHonorStatus)
            };
            root.Controls.Add(CreatePostGameHeader(), 0, 6);
            _autoHonor = AddAutomationRow(root, 7, T(LeagueEfficiencyUiTextKeys.AutoHonor), T(LeagueEfficiencyUiTextKeys.AutoHonorHint), _module.AutoHonorEnabled);
            var honorRow = (TableLayoutPanel)_autoHonor.Parent;
            honorRow.ColumnCount = 2;
            honorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            honorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 208));
            foreach (Control child in honorRow.Controls)
                if (honorRow.GetRow(child) == 1) honorRow.SetColumnSpan(child, 2);
            _honorStrategy = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = T(LeagueEfficiencyUiTextKeys.HonorStrategyTitle),
                BackColor = FacmDesignSystem.CanvasRaised,
                ForeColor = FacmDesignSystem.Text,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(4, 3, 4, 3)
            };
            _honorStrategy.Items.AddRange(new object[]
            {
                T(LeagueEfficiencyUiTextKeys.HonorPreferParty),
                T(LeagueEfficiencyUiTextKeys.HonorOnlyParty),
                T(LeagueEfficiencyUiTextKeys.HonorAnyAlly),
                T(LeagueEfficiencyUiTextKeys.HonorOptOut),
                T(LeagueEfficiencyUiTextKeys.HonorIncludingOpponent)
            });
            _honorStrategy.SelectedIndex = Math.Max(0, Array.IndexOf(LeagueHonorStrategy.Choices, _module.AutoHonorStrategy));
            honorRow.Controls.Add(_honorStrategy, 1, 0);
            root.RowStyles[7].Height += 36;
            honorRow.RowCount = 3;
            honorRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            var honorVoteLabel = new Label
            {
                Text = T(LeagueEfficiencyUiTextKeys.HonorVoteLimit),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _honorVoteLimit = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = LeagueHonorStrategy.MaxVoteLimit,
                Value = _module.AutoHonorVoteLimit,
                AccessibleName = honorVoteLabel.Text
            };
            honorRow.Controls.Add(honorVoteLabel, 0, 2);
            honorRow.Controls.Add(_honorVoteLimit, 1, 2);
            _autoReturn = AddAutomationRow(root, 8, T(LeagueEfficiencyUiTextKeys.AutoReturn), T(LeagueEfficiencyUiTextKeys.AutoReturnHint), _module.AutoReturnLobbyEnabled);
            _autoHonor.CheckedChanged += PostGameSettingChanged;
            _honorStrategy.SelectedIndexChanged += PostGameSettingChanged;
            _honorVoteLimit.ValueChanged += PostGameSettingChanged;
            _autoReturn.CheckedChanged += PostGameSettingChanged;

            root.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.NextGameSection)), 0, 9);
            _autoSearch = AddAutomationRow(root, 10, T(LeagueEfficiencyUiTextKeys.AutoMatchmaking), T(LeagueEfficiencyUiTextKeys.AutoMatchmakingHint), _module.AutoMatchmakingEnabled);
            var searchRow = (TableLayoutPanel)_autoSearch.Parent;
            searchRow.ColumnCount = 2;
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            foreach (Control child in searchRow.Controls)
                if (searchRow.GetRow(child) == 1) searchRow.SetColumnSpan(child, 2);
            _waitForInvitees = new FacmToggleSwitch
            {
                Text = T(LeagueEfficiencyUiTextKeys.WaitForInvitees),
                Checked = _module.AutoMatchmakingWaitForInvitees,
                Dock = DockStyle.Fill,
                Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
                AccessibleName = T(LeagueEfficiencyUiTextKeys.WaitForInvitees)
            };
            WireHelp(_waitForInvitees, T(LeagueEfficiencyUiTextKeys.WaitForInviteesHint));
            searchRow.Controls.Add(_waitForInvitees, 1, 0);
            _autoAccept = AddAutomationRow(root, 11, T(LeagueEfficiencyUiTextKeys.AutoAccept), T(LeagueEfficiencyUiTextKeys.AutoAcceptHint), _module.AutoAcceptEnabled);
            var acceptRow = (TableLayoutPanel)_autoAccept.Parent;
            acceptRow.ColumnCount = 2;
            acceptRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            acceptRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            foreach (Control child in acceptRow.Controls)
                if (acceptRow.GetRow(child) == 1) acceptRow.SetColumnSpan(child, 2);
            _roomNotices = new FacmToggleSwitch
            {
                Text = T(LeagueEfficiencyUiTextKeys.MatchmakingRoomNotices),
                Checked = _module.AutoMatchmakingRoomNotices,
                Dock = DockStyle.Fill,
                Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
                AccessibleName = T(LeagueEfficiencyUiTextKeys.MatchmakingRoomNotices)
            };
            WireHelp(_roomNotices, T(LeagueEfficiencyUiTextKeys.MatchmakingRoomNoticesHint));
            acceptRow.Controls.Add(_roomNotices, 1, 0);
            _autoSearch.CheckedChanged += MatchmakingSettingChanged;
            _waitForInvitees.CheckedChanged += MatchmakingSettingChanged;
            _autoAccept.CheckedChanged += MatchmakingSettingChanged;
            _roomNotices.CheckedChanged += MatchmakingSettingChanged;
            _minPartySize = AddNumberRow(root, 12, T(LeagueEfficiencyUiTextKeys.MinPartySize), T(LeagueEfficiencyUiTextKeys.MinPartySizeHint), 1m, 5m, 1m, _module.AutoMatchmakingMinPartySize, string.Empty);
            _matchmakingDelaySeconds = AddNumberRow(root, 13, T(LeagueEfficiencyUiTextKeys.MatchmakingDelay), T(LeagueEfficiencyUiTextKeys.MatchmakingDelayHint), 0m, 60m, 1m, _module.AutoMatchmakingStartDelayMs / 1000m, string.Empty);
            _acceptDelaySeconds = AddNumberRow(root, 14, T(LeagueEfficiencyUiTextKeys.AcceptDelay), T(LeagueEfficiencyUiTextKeys.AcceptDelayHint), 0m, 15m, 0.5m, _module.AutoAcceptDelayMs / 1000m, string.Empty);
            _stopPolicy = AddChoiceRow(
                root,
                15,
                T(LeagueEfficiencyUiTextKeys.MatchmakingStopPolicy),
                T(LeagueEfficiencyUiTextKeys.MatchmakingStopPolicyHint),
                new[]
                {
                    T(LeagueEfficiencyUiTextKeys.MatchmakingStopNever),
                    T(LeagueEfficiencyUiTextKeys.MatchmakingStopFixed),
                    T(LeagueEfficiencyUiTextKeys.MatchmakingStopEstimated)
                },
                StopPolicyIndex(_module.AutoMatchmakingStopPolicy));
            _stopAfterSeconds = AddNumberRow(
                root,
                16,
                T(LeagueEfficiencyUiTextKeys.MatchmakingStopAfter),
                T(LeagueEfficiencyUiTextKeys.MatchmakingStopAfterHint),
                1m,
                600m,
                1m,
                _module.AutoMatchmakingStopAfterMs / 1000m,
                string.Empty);
            _minPartySize.ValueChanged += MatchmakingSettingChanged;
            _matchmakingDelaySeconds.ValueChanged += MatchmakingSettingChanged;
            _acceptDelaySeconds.ValueChanged += MatchmakingSettingChanged;
            _stopPolicy.SelectedIndexChanged += MatchmakingSettingChanged;
            _stopAfterSeconds.ValueChanged += MatchmakingSettingChanged;
            _autoReconnect = AddAutomationRow(root, 17, T(LeagueEfficiencyUiTextKeys.AutoReconnect),
                T(LeagueEfficiencyUiTextKeys.AutoReconnectHint), _module.AutoReconnectEnabled);
            _autoReconnect.CheckedChanged += ReconnectSettingChanged;

            root.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.AutoSelectSection)), 0, 18);
            _autoPick = AddAutomationRow(root, 19, T(LeagueEfficiencyUiTextKeys.AutoPick),
                T(LeagueEfficiencyUiTextKeys.AutoPickHint), _module.AutoPickEnabled);
            _pickChampion = AddChoiceRow(root, 20, T(LeagueEfficiencyUiTextKeys.AutoPickChampion),
                T(LeagueEfficiencyUiTextKeys.AutoPickChampionHint), null, 0);
            _autoBan = AddAutomationRow(root, 21, T(LeagueEfficiencyUiTextKeys.AutoBan),
                T(LeagueEfficiencyUiTextKeys.AutoBanHint), _module.AutoBanEnabled);
            _banChampion = AddChoiceRow(root, 22, T(LeagueEfficiencyUiTextKeys.AutoBanChampion),
                T(LeagueEfficiencyUiTextKeys.AutoBanChampionHint), null, 0);
            SetChampionChoices(_pickChampion, _module.AutoPickChampionId, null);
            SetChampionChoices(_banChampion, _module.AutoBanChampionId, null);
            _autoPick.CheckedChanged += AutoSelectSettingChanged;
            _autoBan.CheckedChanged += AutoSelectSettingChanged;
            _pickChampion.SelectedIndexChanged += AutoSelectSettingChanged;
            _banChampion.SelectedIndexChanged += AutoSelectSettingChanged;

            var advanced = CreateButton(T(LeagueEfficiencyUiTextKeys.AdvancedOpen), 240, FacmButtonTone.Secondary);
            advanced.Margin = new Padding(0, 8, 0, 8);
            advanced.Click += delegate
            {
                using (var dialog = new LeagueAutoSelectProfilesForm(_module, _ui)) dialog.ShowDialog(this);
            };
            root.Controls.Add(advanced, 0, 23);
            _autoSelectPause = AddAutomationRow(root, 24, T(LeagueEfficiencyUiTextKeys.AutoSelectPause),
                T(LeagueEfficiencyUiTextKeys.AutoSelectPauseHint), _module.AutoSelectTemporarilyDisabled);
            _autoSelectPause.CheckedChanged += delegate
            {
                if (!_loading) _module.UpdateAutoSelectTemporaryPause(_autoSelectPause.Checked);
            };

            _invitationPolicies = LeagueInvitationPolicies.Parse(_module.InvitationStrategiesJson);
            var invitationHeader = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = FacmDesignSystem.Canvas,
                Margin = Padding.Empty
            };
            invitationHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            invitationHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            invitationHeader.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.LobbyInvitationSection)), 0, 0);
            _invitationStatus = new Label
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleRight,
                AutoEllipsis = true
            };
            invitationHeader.Controls.Add(_invitationStatus, 1, 0);
            root.Controls.Add(invitationHeader, 0, 25);
            _autoHandleInvitations = AddAutomationRow(root, 26,
                T(LeagueEfficiencyUiTextKeys.HandleInvitations),
                T(LeagueEfficiencyUiTextKeys.HandleInvitationsHint), _module.AutoHandleInvitationsEnabled);
            _invitationGameType = AddChoiceRow(root, 27,
                T(LeagueEfficiencyUiTextKeys.InvitationGameType),
                T(LeagueEfficiencyUiTextKeys.InvitationGameTypeHint), LeagueInvitationPolicies.GameTypes, 0);
            _invitationGameType.FormattingEnabled = true;
            _invitationGameType.Format += delegate(object sender, ListControlConvertEventArgs e)
            {
                if (string.Equals(e.ListItem as string, "<DEFAULT>", StringComparison.OrdinalIgnoreCase))
                    e.Value = T(LeagueEfficiencyUiTextKeys.ProfileModeDefault);
            };
            _invitationAction = AddChoiceRow(root, 28,
                T(LeagueEfficiencyUiTextKeys.InvitationAction),
                T(LeagueEfficiencyUiTextKeys.InvitationActionHint), new[]
                {
                    T(LeagueEfficiencyUiTextKeys.InvitationIgnore),
                    T(LeagueEfficiencyUiTextKeys.InvitationAccept),
                    T(LeagueEfficiencyUiTextKeys.InvitationDecline)
                }, 0);
            _skipInvitationsWhenAway = AddAutomationRow(root, 29,
                T(LeagueEfficiencyUiTextKeys.SkipInvitationsWhenAway),
                T(LeagueEfficiencyUiTextKeys.SkipInvitationsWhenAwayHint), _module.SkipInvitationsWhenAway);
            _autoSkipLeader = AddAutomationRow(root, 30,
                T(LeagueEfficiencyUiTextKeys.AutoSkipLeader),
                T(LeagueEfficiencyUiTextKeys.AutoSkipLeaderHint), _module.AutoSkipLeaderEnabled);
            _autoHandleInvitations.CheckedChanged += InvitationSettingChanged;
            _skipInvitationsWhenAway.CheckedChanged += InvitationSettingChanged;
            _autoSkipLeader.CheckedChanged += InvitationSettingChanged;
            _invitationGameType.SelectedIndexChanged += delegate { RefreshInvitationAction(); };
            _invitationAction.SelectedIndexChanged += InvitationSettingChanged;
            RefreshInvitationAction();

            var scheduleFriends = CreateButton(T(LeagueEfficiencyUiTextKeys.FriendInviteOpen), 240, FacmButtonTone.Secondary);
            scheduleFriends.Margin = new Padding(0, 8, 0, 8);
            scheduleFriends.Click += delegate
            {
                using (var dialog = new LeagueFriendInvitationForm(_module, _ui)) dialog.ShowDialog(this);
            };
            root.Controls.Add(scheduleFriends, 0, 31);

            root.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.AramTeamSideSection)), 0, 32);
            _autoAramTeamSide = AddAutomationRow(root, 33, T(LeagueEfficiencyUiTextKeys.AramTeamSide),
                T(LeagueEfficiencyUiTextKeys.AramTeamSideHint), _module.AutoAramTeamSideEnabled);
            _aramTeamSideVisibleToTeam = AddAutomationRow(root, 34, T(LeagueEfficiencyUiTextKeys.AramTeamSideVisible),
                T(LeagueEfficiencyUiTextKeys.AramTeamSideVisibleHint), _module.AutoAramTeamSideVisibleToTeam);
            _autoAramTeamSide.CheckedChanged += AramSideSettingChanged;
            _aramTeamSideVisibleToTeam.CheckedChanged += AramSideSettingChanged;
            UpdateAramTeamSideControlStates();

            root.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.LoginSignatureSection)), 0, 35);
            _loginSignature = AddLoginSignatureRow(root, 36);
            _autoLoginSignature = AddAutomationRow(root, 37,
                T(LeagueEfficiencyUiTextKeys.LoginSignatureAuto),
                T(LeagueEfficiencyUiTextKeys.LoginSignatureAutoHint), _module.AutoLoginStatusMessageEnabled);
            _autoLoginSignature.CheckedChanged += LoginSignatureSettingChanged;
            _autoLoginRanked = AddAutomationRow(root, 38,
                T(LeagueEfficiencyUiTextKeys.LoginRankAuto),
                T(LeagueEfficiencyUiTextKeys.LoginRankAutoHint), _module.AutoLoginRankedStatusEnabled);
            _loginRankQueue = AddChoiceRow(root, 39, T(LeagueEfficiencyUiTextKeys.LoginRankQueue),
                T(LeagueEfficiencyUiTextKeys.LoginRankQueueHint), LeaguePresenceService.RankedQueues.ToArray(),
                RankIndex(LeaguePresenceService.RankedQueues, _module.AutoLoginRankedQueue));
            _loginRankTier = AddChoiceRow(root, 40, T(LeagueEfficiencyUiTextKeys.LoginRankTier),
                T(LeagueEfficiencyUiTextKeys.LoginRankTierHint), LeaguePresenceService.RankedTiers.ToArray(),
                RankIndex(LeaguePresenceService.RankedTiers, _module.AutoLoginRankedTier));
            EnableLocalizedRankDisplay(_loginRankQueue);
            EnableLocalizedRankDisplay(_loginRankTier);
            _loginRankDivision = AddChoiceRow(root, 41, T(LeagueEfficiencyUiTextKeys.LoginRankDivision),
                T(LeagueEfficiencyUiTextKeys.LoginRankDivisionHint), LeaguePresenceService.RankedDivisions.ToArray(),
                RankIndex(LeaguePresenceService.RankedDivisions, _module.AutoLoginRankedDivision));
            _autoLoginRanked.CheckedChanged += LoginRankSettingChanged;
            _loginRankQueue.SelectedIndexChanged += LoginRankSettingChanged;
            _loginRankTier.SelectedIndexChanged += LoginRankSettingChanged;
            _loginRankDivision.SelectedIndexChanged += LoginRankSettingChanged;
            UpdateRankSettingControlStates();
            _offlineLock = AddAutomationRow(root, 42, T(LeagueEfficiencyUiTextKeys.OfflineLock),
                T(LeagueEfficiencyUiTextKeys.OfflineLockHint), _module.LockOfflineStatusEnabled);
            _offlineLock.CheckedChanged += delegate
            {
                if (_loading) return;
                _module.UpdateLockOfflineStatus(_offlineLock.Checked);
                _status.ForeColor = FacmDesignSystem.Success;
                _status.Text = T(LeagueEfficiencyUiTextKeys.OfflineLockSaved);
            };

            _autoReply = AddAutomationRow(root, 43, T(LeagueEfficiencyUiTextKeys.AutoReply),
                T(LeagueEfficiencyUiTextKeys.AutoReplyHint), _module.AutoReplyEnabled);
            _replyAway = AddAutomationRow(root, 44, T(LeagueEfficiencyUiTextKeys.ReplyAway),
                T(LeagueEfficiencyUiTextKeys.ReplyAwayHint), _module.AutoReplyAwayOnly);
            _replyText = AddTextSettingRow(root, 45, T(LeagueEfficiencyUiTextKeys.ReplyText),
                T(LeagueEfficiencyUiTextKeys.AutoReplyHint), _module.AutoReplyText);
            _replyText.MaxLength = 500;
            _autoReply.CheckedChanged += ReplySettingChanged;
            _replyAway.CheckedChanged += ReplySettingChanged;
            _replyText.Leave += ReplySettingChanged;

            _respawnOverlay = AddAutomationRow(root, 46, T(LeagueEfficiencyUiTextKeys.RespawnOverlay),
                T(LeagueEfficiencyUiTextKeys.RespawnOverlayHint), _module.RespawnOverlayEnabled);
            _respawnOverlay.CheckedChanged += delegate
            {
                if (_loading) return;
                _module.UpdateRespawnOverlayEnabled(_respawnOverlay.Checked);
                _status.ForeColor = FacmDesignSystem.Success;
                _status.Text = T(LeagueEfficiencyUiTextKeys.RespawnOverlaySaved);
            };

            root.RowStyles.Insert(47, new RowStyle(SizeType.Absolute, 66));
            root.RowCount = root.RowStyles.Count;
            var quickMessages = CreateButton(T(LeagueEfficiencyUiTextKeys.QuickMessageOpen), 240, FacmButtonTone.Secondary);
            quickMessages.Margin = new Padding(0, 8, 0, 8);
            quickMessages.Click += delegate
            {
                using (var dialog = new LeagueQuickMessageForm(_module, _ui)) dialog.ShowDialog(this);
            };
            WireHelp(quickMessages, T(LeagueEfficiencyUiTextKeys.QuickMessageHint));
            root.Controls.Add(quickMessages, 0, 47);
            root.RowStyles.Insert(48, new RowStyle(SizeType.Absolute, 82));
            root.RowCount = root.RowStyles.Count;
            _readyReminder = AddAutomationRow(root, 48, UiTextRuntime.Text(UiTextKeys.LeagueReadyReminderTitle),
                UiTextRuntime.Text(UiTextKeys.LeagueReadyReminderHint), _module.ReadyReminderEnabled);
            _readyReminder.CheckedChanged += MatchmakingSettingChanged;

            _module.HonorStatusChanged += HandleHonorStatusChanged;
            _module.DynamicMessageContextChanged += HandleInsightContextChanged;
            AppSettings.Saved += HandleSettingsSaved;
            FormClosed += HandleFormClosed;
            InstallSectionJump(root, presetPanel);
            Controls.Add(root);
            VisibleChanged += delegate
            {
                if (!Visible) { CancelInsightRead(); _roomPanel?.CancelRoom(); _socialPanel?.CancelSocial(); _conversationPanel?.CancelConversation(); _postgameSocialPanel?.Cancel(); }
                else if (_insightsOpen) RefreshInsights();
            };
            root.SizeChanged += delegate { if (Visible) ReflowSettingRows(root); };
            Shown += delegate { BeginInvoke(new Action(delegate { ReflowSettingRows(root); })); };
            _loading = false;
            UpdateMatchmakingControlStates();
            _ = LoadChampionCatalogAsync();
        }

        private Control CreateAutomationPresetPanel()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = new Label { Dock = DockStyle.Fill, ForeColor = FacmDesignSystem.Text };
            var selection = new ComboBox { Width = 166, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = UiTextRuntime.Text(UiTextKeys.AutomationPresetTitle) };
            selection.Items.AddRange(new object[] { UiTextRuntime.Text(UiTextKeys.AutomationPresetCustom), UiTextRuntime.Text(UiTextKeys.AutomationPresetBasic), UiTextRuntime.Text(UiTextKeys.AutomationPresetSemi), UiTextRuntime.Text(UiTextKeys.AutomationPresetFull), UiTextRuntime.Text(UiTextKeys.AutomationPresetOff), UiTextRuntime.Text(UiTextKeys.AutomationPresetUndo) });
            selection.SelectedIndex = 0;
            var apply = CreateButton(UiTextRuntime.Text(UiTextKeys.AutomationPresetApply), 95, FacmButtonTone.Primary);
            var outcome = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted, Margin = new Padding(6, 6, 0, 0) };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            actions.Controls.Add(selection);
            actions.Controls.Add(apply);
            actions.Controls.Add(outcome);
            var preview = new Label { Dock = DockStyle.Fill, ForeColor = FacmDesignSystem.TextMuted };
            Func<string> key = () => selection.SelectedIndex > 0 ? LeagueAutomationPresets.Keys[selection.SelectedIndex - 1] : null;
            _refreshAutomationPreset = () =>
            {
                var choice = _module.PreviewAutomationPreset(key());
                heading.Text = UiTextRuntime.Text(UiTextKeys.AutomationPresetTitle) + " · " + _module.AutomationPresetName;
                preview.Text = LeagueAutomationPresets.Describe(choice);
                apply.Enabled = choice?.Changed == true;
            };
            selection.SelectedIndexChanged += delegate { outcome.Text = string.Empty; _refreshAutomationPreset(); };
            apply.Click += delegate
            {
                outcome.Text = _module.ApplyAutomationPreset(key(), choice =>
                    MessageBox.Show(this, LeagueAutomationPresets.Confirmation + Environment.NewLine +
                        LeagueAutomationPresets.Describe(choice), UiTextRuntime.Text(UiTextKeys.AutomationPresetApply), MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
                _refreshAutomationPreset();
            };
            panel.Controls.Add(heading, 0, 0);
            panel.Controls.Add(actions, 0, 1);
            panel.Controls.Add(preview, 0, 2);
            _refreshAutomationPreset();
            return panel;
        }

        private void ShowInsights()
        {
            if (_insightsRoot == null)
            {
                _insightsRoot = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1,
                    RowCount = 11, AutoScroll = true, BackColor = FacmDesignSystem.Canvas
                };
                _insightsRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                _insightsRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
                var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
                var back = CreateButton(T(LeagueEfficiencyUiTextKeys.InsightBack), 120, FacmButtonTone.Secondary);
                back.Click += delegate
                {
                    _insightsOpen = false;
                    _roomPanel?.CancelRoom();
                    _socialPanel?.CancelSocial();
                    _conversationPanel?.CancelConversation();
                    _postgameSocialPanel?.Cancel();
                    CancelInsightRead();
                    _insightsRoot.Hide();
                    _settingsRoot.Show();
                };
                var refresh = CreateButton(T(LeagueEfficiencyUiTextKeys.InsightRefresh), 100, FacmButtonTone.Secondary);
                refresh.Click += delegate { RefreshInsights(); };
                actions.Controls.Add(back);
                actions.Controls.Add(refresh);
                _insightsRoot.Controls.Add(actions, 0, 0);
                _roomPanel = new LeagueLobbyRoomPanel(_module, _ui);
                _insightsRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _insightsRoot.Controls.Add(_roomPanel, 0, 1);
                _conversationPanel = new LeagueConversationPanel(_module);
                _socialPanel = new LeagueSocialPanel(_module, () => _conversationPanel.CanPresentFriend,
                    _conversationPanel.PresentFriend);
                _insightsRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _insightsRoot.Controls.Add(_socialPanel, 0, 2);
                _insightsRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                _insightsRoot.Controls.Add(_conversationPanel, 0, 3);
                var keys = new[] { "penalty", "queue", "server", "friends", "rewards", "ranked", "postgame" };
                var titles = new[] { LeagueEfficiencyUiTextKeys.InsightPenalty, LeagueEfficiencyUiTextKeys.InsightQueue,
                    LeagueEfficiencyUiTextKeys.InsightServer, LeagueEfficiencyUiTextKeys.InsightFriends, LeagueEfficiencyUiTextKeys.InsightRewards,
                    LeagueEfficiencyUiTextKeys.InsightRanked, LeagueEfficiencyUiTextKeys.InsightPostgame };
                for (var i = 0; i < keys.Length; i++)
                {
                    _insightsRoot.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2, Padding = new Padding(4, 8, 4, 8) };
                    row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                    row.Controls.Add(SectionLabel(T(titles[i])), 0, 0);
                    var value = new Label { AutoSize = true, Dock = DockStyle.Top, ForeColor = FacmDesignSystem.Text,
                        UseMnemonic = false, Margin = new Padding(0, 4, 0, 4), Text = T(LeagueEfficiencyUiTextKeys.InsightLoading) };
                    row.Controls.Add(value, 0, 1);
                    if (keys[i] == "postgame")
                    {
                        row.RowCount = 6;
                        _postgameReviewButton = CreateButton(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAction), 144, FacmButtonTone.Secondary);
                        _postgameReviewButton.Visible = false;
                        _postgameReviewButton.Click += async delegate { await ReadPostgameReviewAsync(); };
                        row.Controls.Add(_postgameReviewButton, 0, 2);
                        _postgameReviewText = new TextBox { Dock = DockStyle.Top, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                            Height = 120, Visible = false, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewAction),
                            BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
                        row.Controls.Add(_postgameReviewText, 0, 3);
                        _postgameReviewNavigation = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top,
                            Visible = false, Margin = Padding.Empty };
                        _postgameReviewPrevious = CreateButton(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewPrevious), 90, FacmButtonTone.Secondary);
                        _postgameReviewNext = CreateButton(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewNext), 90, FacmButtonTone.Secondary);
                        _postgameReviewPrevious.Click += delegate { TurnPostgameReviewPage(-1); };
                        _postgameReviewNext.Click += delegate { TurnPostgameReviewPage(1); };
                        _postgameReviewNavigation.Controls.Add(_postgameReviewPrevious);
                        _postgameReviewNavigation.Controls.Add(_postgameReviewNext);
                        _postgameReviewFilter = CreateButton(UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewOnlyMine), 120, FacmButtonTone.Secondary);
                        _postgameReviewFilter.Click += delegate
                        {
                            if (_postgameReviewResult?.CanFilterPersonal != true ||
                                !_module.CanShowPostgameReview(_postgameReview)) return;
                            _postgameReviewPersonalOnly = !_postgameReviewPersonalOnly;
                            RenderPostgameReviewPage(1);
                        };
                        _postgameReviewNavigation.Controls.Add(_postgameReviewFilter);
                        row.Controls.Add(_postgameReviewNavigation, 0, 4);
                        _postgameSocialPanel = new LeaguePostgameSocialPanel(_module);
                        row.Controls.Add(_postgameSocialPanel, 0, 5);
                    }
                    if (keys[i] == "rewards")
                    {
                        row.RowCount = 8;
                        _rewardSummary = new Label { AutoSize = true, Dock = DockStyle.Top, ForeColor = FacmDesignSystem.TextMuted };
                        var choices = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
                        _rewardKind = new ComboBox { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
                        _rewardKind.Items.AddRange(new object[] { T(LeagueEfficiencyUiTextKeys.RewardLoot), T(LeagueEfficiencyUiTextKeys.RewardMissions), T(LeagueEfficiencyUiTextKeys.LootRecipes), T(LeagueEfficiencyUiTextKeys.LootMilestones), T(LeagueEfficiencyUiTextKeys.ProgressRewards), T(LeagueEfficiencyUiTextKeys.StoreCatalog), T(LeagueEfficiencyUiTextKeys.AssetOverview) });
                        _rewardKind.SelectedIndex = 0;
                        _rewardFilter = new TextBox { Width = 150, MaxLength = 80, AccessibleName = T(LeagueEfficiencyUiTextKeys.RewardSearch) };
                        choices.Controls.Add(_rewardKind); choices.Controls.Add(_rewardFilter); choices.Controls.Add(_rewardSummary);
                        _rewardDetails = new ListBox { Dock = DockStyle.Top, Height = 140, HorizontalScrollbar = true,
                            BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
                        _rewardKind.SelectedIndexChanged += delegate { RenderRewardDetails(); };
                        _rewardFilter.TextChanged += delegate { RenderRewardDetails(); };
                        row.Controls.Add(choices, 0, 2);
                        row.Controls.Add(_rewardDetails, 0, 3);
                        var lootActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
                        _assetRead = CreateButton(T(LeagueEfficiencyUiTextKeys.AssetOverview), 100, FacmButtonTone.Secondary);
                        _assetRead.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.AssetOverview); };
                        _seriesRead = CreateButton(T(LeagueEfficiencyUiTextKeys.SeriesCatalog), 100, FacmButtonTone.Secondary);
                        _seriesRead.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.SeriesCatalog); };
                        _rewardPrevious = CreateButton(T(LeagueEfficiencyUiTextKeys.SeriesPrevious), 80, FacmButtonTone.Secondary);
                        _rewardPrevious.Click += async delegate { await ExecuteLootAsync(_rewardKind.SelectedIndex == 3 ? LeagueLootAction.MilestonePagePrevious :
                            _rewardKind.SelectedIndex == 2 ? LeagueLootAction.RecipePagePrevious :
                            _rewardKind.SelectedIndex == 0 ? LeagueLootAction.LootPagePrevious :
                            _rewardKind.SelectedIndex == 4 ? (_rewardData?.EventCatalogLoaded == true ? LeagueLootAction.EventPagePrevious : LeagueLootAction.GrantPagePrevious) :
                            (_rewardData?.MissionPageCount ?? 0) > 1 ? LeagueLootAction.MissionPagePrevious : LeagueLootAction.SeriesPagePrevious); };
                        _rewardNext = CreateButton(T(LeagueEfficiencyUiTextKeys.SeriesNext), 80, FacmButtonTone.Secondary);
                        _rewardNext.Click += async delegate { await ExecuteLootAsync(_rewardKind.SelectedIndex == 3 ? LeagueLootAction.MilestonePageNext :
                            _rewardKind.SelectedIndex == 2 ? LeagueLootAction.RecipePageNext :
                            _rewardKind.SelectedIndex == 0 ? LeagueLootAction.LootPageNext :
                            _rewardKind.SelectedIndex == 4 ? (_rewardData?.EventCatalogLoaded == true ? LeagueLootAction.EventPageNext : LeagueLootAction.GrantPageNext) :
                            (_rewardData?.MissionPageCount ?? 0) > 1 ? LeagueLootAction.MissionPageNext : LeagueLootAction.SeriesPageNext); };
                        _seriesDetails = CreateButton(T(LeagueEfficiencyUiTextKeys.SeriesDetails), 100, FacmButtonTone.Secondary);
                        _seriesDetails.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.SeriesDetails); };
                        _lootRefresh = CreateButton(T(LeagueEfficiencyUiTextKeys.LootRefresh), 100, FacmButtonTone.Secondary);
                        _lootMilestones = CreateButton(T(LeagueEfficiencyUiTextKeys.LootReadMilestones), 100, FacmButtonTone.Secondary);
                        _lootMilestones.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Milestones); };
                        _massPreview = CreateButton(T(LeagueEfficiencyUiTextKeys.MassPreview), 100, FacmButtonTone.Secondary);
                        _massPreview.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.MassPreview); };
                        _milestoneClaim = CreateButton(T(LeagueEfficiencyUiTextKeys.MilestoneClaim), 145, FacmButtonTone.Primary);
                        _milestoneClaim.Click += async delegate { await ExecuteLootAsync(_rewardData?.CanInspectMilestone(_rewardDetails.SelectedItem as LeagueRewardDetail) == true ?
                            LeagueLootAction.MilestoneInspect : LeagueLootAction.MilestoneClaim); };
                        _progressRead = CreateButton(T(LeagueEfficiencyUiTextKeys.ProgressRead), 120, FacmButtonTone.Secondary);
                        _grantDetails = CreateButton(T(LeagueEfficiencyUiTextKeys.GenericGrantDetails), 120, FacmButtonTone.Secondary);
                        _grantDetails.Click += async delegate { await ExecuteLootAsync(_rewardData?.CanInspectEvent(_rewardDetails.SelectedItem as LeagueRewardDetail) == true ? LeagueLootAction.EventDetails : LeagueLootAction.GenericGrantDetails); };
                        _grantClaim = CreateButton(T(LeagueEfficiencyUiTextKeys.GenericGrantClaim), 120, FacmButtonTone.Primary);
                        _grantClaim.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.GenericGrantClaim); };
                        _progressClaim = CreateButton(T(LeagueEfficiencyUiTextKeys.ProgressClaim), 130, FacmButtonTone.Primary);
                        _progressRead.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.ProgressRewards); };
                        _progressClaim.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.ProgressClaim); };
                        _eventRead = CreateButton(T(LeagueEfficiencyUiTextKeys.EventRead), 120, FacmButtonTone.Secondary);
                        _eventClaim = CreateButton(T(LeagueEfficiencyUiTextKeys.EventClaim), 145, FacmButtonTone.Primary);
                        _eventRead.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.EventRewards); };
                        _eventClaim.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.EventClaim); };
                        _storeRead = CreateButton(T(LeagueEfficiencyUiTextKeys.StoreRead), 120, FacmButtonTone.Secondary);
                        _storeRead.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.StoreCatalog); };
                        _storePreview = CreateButton(T(LeagueEfficiencyUiTextKeys.StorePreview), 100, FacmButtonTone.Secondary);
                        _storeBuy = CreateButton(T(LeagueEfficiencyUiTextKeys.StoreBuy), 160, FacmButtonTone.Primary);
                        _storePreview.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.StorePreview); };
                        _storeBuy.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.StorePurchase); };
                        _objectivesRead = CreateButton(T(LeagueEfficiencyUiTextKeys.ObjectivesRead), 100, FacmButtonTone.Secondary);
                        _missionClaim = CreateButton(T(LeagueEfficiencyUiTextKeys.MissionClaim), 100, FacmButtonTone.Primary);
                        _missionClaimBatch = CreateButton(T(LeagueEfficiencyUiTextKeys.MissionClaimBatch), 160, FacmButtonTone.Primary);
                        _missionClaimBatch.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.MissionClaimBatch); };
                        _missionViewed = CreateButton(T(LeagueEfficiencyUiTextKeys.MissionViewed), 100, FacmButtonTone.Secondary);
                        _seriesOpt = CreateButton(T(LeagueEfficiencyUiTextKeys.SeriesOpt), 100, FacmButtonTone.Primary);
                        _seriesOpt.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.SeriesOpt); };
                        _missionViewedAll = CreateButton(T(LeagueEfficiencyUiTextKeys.MissionViewedAll), 155, FacmButtonTone.Secondary);
                        _objectivesRead.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Objectives); };
                        _missionClaim.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.MissionClaim); };
                        _missionViewed.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.MissionViewed); };
                        _missionViewedAll.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.MissionViewedAll); };
                        _lootAcknowledge = CreateButton(T(LeagueEfficiencyUiTextKeys.LootAcknowledge), 126, FacmButtonTone.Secondary);
                        _lootAcknowledgeBatch = CreateButton(T(LeagueEfficiencyUiTextKeys.LootAcknowledgeBatch), 160, FacmButtonTone.Secondary);
                        _lootAcknowledgeBatch.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.AcknowledgeBatch); };
                        _lootRecipes = CreateButton(T(LeagueEfficiencyUiTextKeys.LootInspectRecipes), 100, FacmButtonTone.Secondary);
                        _lootRedeem = CreateButton(T(LeagueEfficiencyUiTextKeys.LootRedeem), 90, FacmButtonTone.Primary);
                        _lootRedeem.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Redeem); };
                        _lootCraft = CreateButton(T(LeagueEfficiencyUiTextKeys.LootCraft), 80, FacmButtonTone.Primary);
                        _craftRepeat = new NumericUpDown { Minimum = 1, Maximum = LeagueRewardsOverviewService.MaxCraftRepeat,
                            Value = 1, Width = 60, AccessibleName = T(LeagueEfficiencyUiTextKeys.LootCraftRepeat) };
                        _craftCost = new Label { AutoSize = true, ForeColor = FacmDesignSystem.Text };
                        _lootStatus = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted };
                        _lootRecipes.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Recipes); };
                        _lootCraft.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Craft); };
                        _craftRepeat.ValueChanged += delegate { UpdateLootActions(); };
                        _lootRefresh.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Refresh); };
                        _lootAcknowledge.Click += async delegate { await ExecuteLootAsync(LeagueLootAction.Acknowledge); };
                        _rewardDetails.SelectedIndexChanged += delegate { _craftRepeat.Value = 1; UpdateLootActions(); };
                        lootActions.Controls.Add(_lootRefresh); lootActions.Controls.Add(_lootAcknowledge); lootActions.Controls.Add(_lootAcknowledgeBatch); lootActions.Controls.Add(_lootRecipes);
                        lootActions.Controls.Add(_craftRepeat); lootActions.Controls.Add(_lootCraft); lootActions.Controls.Add(_craftCost);
                        lootActions.Controls.Add(_lootRedeem);
                        lootActions.Controls.Add(_lootMilestones);
                        lootActions.Controls.Add(_massPreview);
                        lootActions.Controls.Add(_milestoneClaim);
                        lootActions.Controls.Add(_objectivesRead);
                        lootActions.Controls.Add(_seriesRead);
                        lootActions.Controls.Add(_rewardPrevious);
                        lootActions.Controls.Add(_rewardNext);
                        lootActions.Controls.Add(_missionClaim);
                        lootActions.Controls.Add(_missionClaimBatch);
                        lootActions.Controls.Add(_missionViewed);
                        lootActions.Controls.Add(_missionViewedAll);
                        lootActions.Controls.Add(_seriesOpt);
                        lootActions.Controls.Add(_seriesDetails);
                        lootActions.Controls.Add(_assetRead);
                        lootActions.Controls.Add(_progressRead);
                        lootActions.Controls.Add(_progressClaim);
                        lootActions.Controls.Add(_eventRead);
                        lootActions.Controls.Add(_eventClaim);
                        lootActions.Controls.Add(_grantDetails);
                        lootActions.Controls.Add(_grantClaim);
                        lootActions.Controls.Add(_storeRead);
                        lootActions.Controls.Add(_storePreview);
                        lootActions.Controls.Add(_storeBuy);
                        lootActions.Controls.Add(_lootStatus);
                        _massEditor = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Visible = false, WrapContents = true };
                        _massSearch = new TextBox { Width = 100, MaxLength = 80, AccessibleName = T(LeagueEfficiencyUiTextKeys.MassSearch) };
                        _massItems = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = T(LeagueEfficiencyUiTextKeys.MassItem) };
                        _massQuantity = new NumericUpDown { Minimum = 0, Maximum = LeagueRewardsOverviewService.MaxCraftRepeat,
                            Width = 58, AccessibleName = T(LeagueEfficiencyUiTextKeys.MassQuantity) };
                        _massSelectionText = new Label { AutoSize = true, ForeColor = FacmDesignSystem.Text, MaximumSize = new Size(340, 0) };
                        _massEditor.Controls.Add(_massSearch); _massEditor.Controls.Add(_massItems);
                        _massEditor.Controls.Add(_massQuantity); _massEditor.Controls.Add(_massSelectionText);
                        _massSearch.TextChanged += delegate { PopulateMassItems(); };
                        _massItems.SelectedIndexChanged += delegate { SyncMassQuantity(); };
                        _massQuantity.ValueChanged += delegate { ChangeMassQuantity(); };
                        _slotEditor = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Visible = false, WrapContents = true };
                        row.Controls.Add(_massEditor, 0, 4);
                        row.Controls.Add(_slotEditor, 0, 5);
                        _grantChoices = new CheckedListBox { Dock = DockStyle.Top, Height = 110, CheckOnClick = true, HorizontalScrollbar = true,
                            BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text, Visible = false,
                            AccessibleName = T(LeagueEfficiencyUiTextKeys.GenericGrantChoices) };
                        _grantChoices.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
                        {
                            if (_grantPlan == null || _grantClaim == null) return;
                            if (_grantPlan.AllRewards) { e.NewValue = e.CurrentValue; return; }
                            var count = _grantChoices.CheckedIndices.Count + (e.NewValue == CheckState.Checked ? 1 : 0) - (e.CurrentValue == CheckState.Checked ? 1 : 0);
                            if (count > _grantPlan.Maximum) { e.NewValue = e.CurrentValue; return; }
                            _grantClaim.Enabled = _insightRequest == null && count >= _grantPlan.Minimum && count <= _grantPlan.Maximum;
                        };
                        row.Controls.Add(_grantChoices, 0, 6);
                        row.Controls.Add(lootActions, 0, 7);
                        UpdateLootActions();
                    }
                    _insightLabels.Add(keys[i], value);
                    _insightsRoot.Controls.Add(row, 0, i + 4);
                }
                _insightsRoot.SizeChanged += delegate { ReflowInsightLabels(); };
                Controls.Add(_insightsRoot);
            }
            _insightsOpen = true;
            _settingsRoot.Hide();
            _insightsRoot.Show();
            _insightsRoot.BringToFront();
            ReflowInsightLabels();
            RefreshInsights();
        }

        private bool _reflowingInsightLabels;

        private void ReflowInsightLabels()
        {
            var root = _insightsRoot;
            if (_reflowingInsightLabels || root == null || root.IsDisposed || root.ClientSize.Width < 160) return;
            _reflowingInsightLabels = true;
            try
            {
                root.SuspendLayout();
                foreach (var label in _insightLabels.Values)
                {
                    var row = label.Parent as TableLayoutPanel;
                    if (row == null || label.IsDisposed) continue;
                    var width = ResolveInsightLabelWidth(root.ClientSize.Width, root.Padding.Horizontal,
                        SystemInformation.VerticalScrollBarWidth, row.Padding.Horizontal + row.Margin.Horizontal + label.Margin.Horizontal);
                    if (label.MaximumSize.Width != width) label.MaximumSize = new Size(width, 0);
                }
            }
            finally
            {
                root.ResumeLayout(true);
                _reflowingInsightLabels = false;
            }
        }

        internal static int ResolveInsightLabelWidth(int clientWidth, int rootPadding, int scrollbar, int rowInsets)
        {
            return Math.Max(1, clientWidth - rootPadding - scrollbar - rowInsets);
        }

        private void HandleInsightContextChanged()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (!IsDisposed && Visible && _insightsOpen &&
                        !string.Equals(_shownInsightPhase, _module.InsightPhase, StringComparison.Ordinal))
                    {
                        _roomPanel?.ObservePhase(_module.InsightPhase);
                        _socialPanel?.CancelSocial();
                        _conversationPanel?.CancelConversation();
                        RefreshInsights();
                    }
                }));
            }
            catch (InvalidOperationException) { }
        }

        private void RenderRewardDetails()
        {
            if (_rewardDetails == null || _rewardDetails.IsDisposed) return;
            var data = _rewardData;
            _rewardSummary.Text = data == null ? string.Empty : data.DetailSummary;
            _rewardKind.Enabled = _rewardFilter.Enabled = _rewardDetails.Enabled = data != null && data.Available;
            IEnumerable<object> rows = data == null ? null :
                _rewardKind.SelectedIndex == 6 ? (IEnumerable<object>)data.AssetRows :
                _rewardKind.SelectedIndex == 5 ? (IEnumerable<object>)data.StoreCatalog :
                _rewardKind.SelectedIndex == 4 ? (IEnumerable<object>)data.ProgressRewards :
                _rewardKind.SelectedIndex == 3 ? (IEnumerable<object>)data.Milestones :
                _rewardKind.SelectedIndex == 2 ? (IEnumerable<object>)data.Recipes :
                _rewardKind.SelectedIndex == 1 ? (IEnumerable<object>)data.Missions : data.Loot;
            var filter = _rewardFilter.Text.Trim();
            _rewardDetails.BeginUpdate();
            try
            {
                _rewardDetails.Items.Clear();
                if (data != null && data.Available)
                {
                    if (rows == null) _rewardDetails.Items.Add(LeagueRewardsOverviewService.DetailUnavailable);
                    else
                    {
                        foreach (var row in rows)
                            if (row.ToString().IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                                _rewardDetails.Items.Add(row);
                        if (_rewardDetails.Items.Count == 0) _rewardDetails.Items.Add(LeagueRewardsOverviewService.DetailEmpty);
                    }
                }
            }
            finally { _rewardDetails.EndUpdate(); }
            UpdateLootActions();
        }

        private void UpdateLootActions()
        {
            if (_lootRefresh == null || _lootRefresh.IsDisposed) return;
            var idle = _insightRequest == null;
            _lootRefresh.Enabled = idle && _rewardData != null && _rewardData.CanRefresh;
            _lootMilestones.Enabled = _massPreview.Enabled = _assetRead.Enabled = _lootRefresh.Enabled;
            _lootMilestones.Text = T((_rewardData?.MilestoneRootPage ?? 0) > 0 ? LeagueEfficiencyUiTextKeys.MilestoneBack : LeagueEfficiencyUiTextKeys.LootReadMilestones);
            _milestoneClaim.Visible = _rewardKind.SelectedIndex == 3;
            var milestone = _rewardDetails.SelectedItem as LeagueRewardDetail;
            var inspectMilestone = _rewardData?.CanInspectMilestone(milestone) == true;
            _milestoneClaim.Enabled = idle && _rewardKind.SelectedIndex == 3 && _rewardData != null &&
                (inspectMilestone || _rewardData.CanClaimMilestone(milestone));
            _milestoneClaim.Text = inspectMilestone ? T(LeagueEfficiencyUiTextKeys.MilestoneInspect) :
                _milestoneClaim.Enabled ? string.Format(T(LeagueEfficiencyUiTextKeys.MilestoneClaimCount), milestone.MilestoneClaimCount) :
                T(LeagueEfficiencyUiTextKeys.MilestoneClaim);
            _progressRead.Enabled = _eventRead.Enabled = _lootRefresh.Enabled;
            _progressRead.Text = T((_rewardData?.GrantDetailReturnPage ?? 0) > 0 ? LeagueEfficiencyUiTextKeys.GenericGrantBack : LeagueEfficiencyUiTextKeys.ProgressRead);
            _storeRead.Enabled = _lootRefresh.Enabled;
            var storeItem = _rewardDetails.SelectedItem as LeagueRewardDetail;
            _storePreview.Visible = _storeBuy.Visible = _rewardKind.SelectedIndex == 5;
            _storePreview.Enabled = idle && _storePreview.Visible && _rewardData != null && _rewardData.CanPreviewStore(storeItem) && storeItem.StorePlan == null;
            _storeBuy.Enabled = idle && _storeBuy.Visible && _rewardData != null && _rewardData.CanBuyStore(storeItem);
            _storeBuy.Text = _storeBuy.Enabled ? string.Format(T(LeagueEfficiencyUiTextKeys.StoreBuyPrice), storeItem.StorePlan.Label) : T(LeagueEfficiencyUiTextKeys.StoreBuy);
            _storeBuy.Width = Math.Max(160, Math.Min(300, TextRenderer.MeasureText(_storeBuy.Text, _storeBuy.Font).Width + 24));
            var progress = _rewardDetails.SelectedItem as LeagueRewardDetail;
            var inspectEvent = _rewardData?.CanInspectEvent(progress) == true;
            _grantDetails.Visible = _rewardKind.SelectedIndex == 4 && (inspectEvent || _rewardData?.CanInspectGeneric(progress) == true);
            _grantDetails.Text = T(inspectEvent ? LeagueEfficiencyUiTextKeys.EventDetails : LeagueEfficiencyUiTextKeys.GenericGrantDetails);
            _eventRead.Text = T((_rewardData?.EventDetailReturnPage ?? 0) > 0 ? LeagueEfficiencyUiTextKeys.GenericGrantBack : LeagueEfficiencyUiTextKeys.EventRead);
            _grantDetails.Enabled = idle && _grantDetails.Visible;
            UpdateGrantChoices(_rewardKind.SelectedIndex == 4 && _rewardData?.CanChooseGeneric(progress) == true ? progress.GenericChoice : null, idle);
            var eventDetailsOpen = (_rewardData?.EventDetailReturnPage ?? 0) > 0;
            _progressClaim.Visible = !eventDetailsOpen && _rewardKind.SelectedIndex == 4 && _grantPlan == null && progress?.EventId == null;
            _eventClaim.Visible = !eventDetailsOpen && _rewardKind.SelectedIndex == 4 && progress?.EventId != null;
            _eventClaim.Enabled = idle && _eventClaim.Visible && _rewardData?.CanClaimEvent(progress) == true;
            _eventClaim.Text = _eventClaim.Enabled ? string.Format(T(LeagueEfficiencyUiTextKeys.EventClaimCount), progress.EventRewardCount.Value) :
                T(LeagueEfficiencyUiTextKeys.EventClaim);
            _progressClaim.Enabled = idle && _rewardKind.SelectedIndex == 4 && _rewardData != null && _rewardData.CanClaimProgress(progress);
            _progressClaim.Text = _progressClaim.Enabled ? string.Format(T(LeagueEfficiencyUiTextKeys.ProgressClaimCount), progress.ProgressSelections.Length) :
                T(LeagueEfficiencyUiTextKeys.ProgressClaim);
            _objectivesRead.Enabled = _seriesRead.Enabled = _lootRefresh.Enabled;
            var grantPage = _rewardKind.SelectedIndex == 4;
            var eventPage = grantPage && _rewardData?.EventCatalogLoaded == true;
            var missionPage = _rewardKind.SelectedIndex == 1 && (_rewardData?.MissionPageCount ?? 0) > 1;
            var lootPage = _rewardKind.SelectedIndex == 0;
            var recipePage = _rewardKind.SelectedIndex == 2;
            var milestonePage = _rewardKind.SelectedIndex == 3;
            _rewardPrevious.Visible = _rewardNext.Visible = milestonePage ? (_rewardData?.MilestonePageCount ?? 0) > 1 : recipePage ? (_rewardData?.RecipePageCount ?? 0) > 1 : lootPage ? (_rewardData?.LootPageCount ?? 0) > 1 : grantPage ? (eventPage ? (_rewardData?.EventPageCount ?? 0) > 1 : (_rewardData?.GrantPageCount ?? 0) > 1) :
                missionPage || _rewardKind.SelectedIndex == 1 && (_rewardData?.SeriesPageCount ?? 0) > 1;
            _rewardPrevious.Enabled = idle && _rewardPrevious.Visible && (milestonePage ? _rewardData?.CanPageMilestones(-1) : recipePage ? _rewardData?.CanPageRecipes(-1) : lootPage ? _rewardData?.CanPageLoot(-1) : grantPage ? (eventPage ? _rewardData?.CanPageEvents(-1) : _rewardData?.CanPageGrants(-1)) :
                missionPage ? _rewardData?.CanPageMissions(-1) : _rewardData?.CanPageSeries(-1)) == true;
            _rewardNext.Enabled = idle && _rewardNext.Visible && (milestonePage ? _rewardData?.CanPageMilestones(1) : recipePage ? _rewardData?.CanPageRecipes(1) : lootPage ? _rewardData?.CanPageLoot(1) : grantPage ? (eventPage ? _rewardData?.CanPageEvents(1) : _rewardData?.CanPageGrants(1)) :
                missionPage ? _rewardData?.CanPageMissions(1) : _rewardData?.CanPageSeries(1)) == true;
            _missionClaim.Visible = _missionClaimBatch.Visible = _missionViewed.Visible = _missionViewedAll.Visible = _rewardKind.SelectedIndex == 1;
            var claimCount = _rewardData?.MissionClaimBatch.Length ?? 0;
            _missionClaimBatch.Enabled = idle && _missionClaimBatch.Visible && claimCount > 0;
            _missionClaimBatch.Text = claimCount > 0 ? string.Format(T(LeagueEfficiencyUiTextKeys.MissionClaimBatchCount), claimCount) :
                T(LeagueEfficiencyUiTextKeys.MissionClaimBatch);
            _seriesOpt.Visible = _rewardKind.SelectedIndex == 1 && (_rewardDetails.SelectedItem as LeagueRewardDetail)?.SeriesId != null;
            _seriesDetails.Visible = _seriesOpt.Visible;
            _seriesDetails.Enabled = idle && _seriesDetails.Visible && _rewardData != null && _rewardData.CanInspectSeries(_rewardDetails.SelectedItem as LeagueRewardDetail);
            _seriesOpt.Enabled = idle && _seriesOpt.Visible && _rewardData != null && _rewardData.CanOptSeries(_rewardDetails.SelectedItem as LeagueRewardDetail);
            var viewCount = _rewardData?.MissionViewBatch.Length ?? 0;
            _missionViewedAll.Enabled = idle && _rewardKind.SelectedIndex == 1 && viewCount > 0;
            var viewTotal = _rewardData?.MissionViewBatchTotal ?? 0;
            _missionViewedAll.Text = viewCount > 0 ? viewTotal > viewCount ?
                string.Format(T(LeagueEfficiencyUiTextKeys.MissionViewedPartialCount), viewCount, viewTotal) :
                string.Format(T(LeagueEfficiencyUiTextKeys.MissionViewedAllCount), viewCount) : T(LeagueEfficiencyUiTextKeys.MissionViewedAll);
            _missionClaim.Enabled = idle && _rewardKind.SelectedIndex == 1 && _rewardData != null &&
                _rewardData.CanClaimMission(_rewardDetails.SelectedItem as LeagueRewardDetail);
            _missionViewed.Enabled = idle && _rewardKind.SelectedIndex == 1 && _rewardData != null &&
                _rewardData.CanMarkMission(_rewardDetails.SelectedItem as LeagueRewardDetail);
            _lootAcknowledge.Enabled = idle && _rewardKind.SelectedIndex == 0 && _rewardData != null &&
                _rewardData.CanAcknowledge(_rewardDetails.SelectedItem as LeagueRewardDetail);
            var recipe = _rewardDetails.SelectedItem as LeagueLootRecipe;
            var index = _rewardData?.Recipes == null || recipe == null ? 0 : Array.IndexOf(_rewardData.Recipes, recipe) + 1;
            _lootRecipes.Visible = _lootAcknowledge.Visible = _lootAcknowledgeBatch.Visible = _rewardKind.SelectedIndex == 0;
            var markCount = _rewardData?.LootMarkBatch.Length ?? 0;
            _lootAcknowledgeBatch.Enabled = idle && _lootAcknowledgeBatch.Visible && markCount > 0;
            _lootAcknowledgeBatch.Text = markCount > 0 ? string.Format(T(LeagueEfficiencyUiTextKeys.LootAcknowledgeBatchCount), markCount) :
                T(LeagueEfficiencyUiTextKeys.LootAcknowledgeBatch);
            _lootRedeem.Visible = _rewardKind.SelectedIndex == 0;
            var redeemItem = _rewardDetails.SelectedItem as LeagueRewardDetail;
            _lootRedeem.Text = T(redeemItem?.RentalRedeemable == true ? LeagueEfficiencyUiTextKeys.LootRent : LeagueEfficiencyUiTextKeys.LootRedeem);
            _lootRedeem.Enabled = idle && _rewardData != null && _rewardData.CanRedeem(redeemItem);
            _lootRecipes.Enabled = idle && _rewardData != null && _rewardKind.SelectedIndex == 0 &&
                _rewardData.CanInspectRecipe(_rewardDetails.SelectedItem as LeagueRewardDetail);
            _craftRepeat.Visible = _lootCraft.Visible = _craftCost.Visible = _rewardKind.SelectedIndex == 2;
            _craftRepeat.Enabled = idle && recipe != null && !recipe.IsMass && recipe.MaxRepeat > 0;
            _craftRepeat.Visible = _rewardKind.SelectedIndex == 2 && (recipe == null || !recipe.IsMass);
            _lootCraft.Text = T(CraftActionKey(recipe));
            UpdateMassEditor(_rewardKind.SelectedIndex == 2 && recipe?.MassOptions != null ? recipe : null, idle);
            var massPlan = _massCatalog == null ? null : LeagueRewardsOverviewService.SelectMassPlan(_massCatalog, _rewardData, _massSelection);
            UpdateSlotEditor(_rewardKind.SelectedIndex == 2 && recipe?.HasSlotPicker == true ? recipe : null, idle);
            var plan = _slotCatalog == null ? recipe : LeagueRewardsOverviewService.SelectSlotPlan(_slotCatalog, _rewardData, ReadSlotSelection());
            var max = Math.Max(1, plan?.MaxRepeat ?? 0);
            if (_craftRepeat.Maximum != max) _craftRepeat.Maximum = max;
            if (plan?.ForceMaximum == true && plan.MaxRepeat > 0 && _craftRepeat.Value != max) _craftRepeat.Value = max;
            _craftRepeat.Enabled = idle && plan != null && !plan.IsMass && !plan.ForceMaximum && plan.MaxRepeat > 0;
            _lootCraft.Enabled = idle && _rewardData != null && _rewardKind.SelectedIndex == 2 &&
                _rewardData.CanCraft(index, (int)_craftRepeat.Value) && (_massCatalog == null || massPlan != null) &&
                plan != null && plan.AcceptsRepeat((int)_craftRepeat.Value);
            _craftCost.Visible = _rewardKind.SelectedIndex == 2 && _massCatalog == null;
            _craftCost.Text = plan != null && plan.AcceptsRepeat((int)_craftRepeat.Value) ?
                string.Join(" · ", plan.Inputs.Select(x => string.Format(T(LeagueEfficiencyUiTextKeys.LootCraftCost),
                    plan.MaterialNames[x.Key], x.Value * (int)_craftRepeat.Value))) : string.Empty;
        }

        private void UpdateGrantChoices(LeagueGenericGrantChoice plan, bool idle)
        {
            if (_grantChoices == null || _grantClaim == null) return;
            if (!ReferenceEquals(_grantPlan, plan))
            {
                _grantPlan = null;
                _grantChoices.Items.Clear();
                if (plan != null)
                {
                    _grantChoices.Items.AddRange(plan.Labels.Cast<object>().ToArray());
                    if (plan.AllRewards)
                        for (var i = 0; i < plan.Labels.Length; i++) _grantChoices.SetItemChecked(i, true);
                }
                _grantPlan = plan;
            }
            _grantChoices.Visible = _grantClaim.Visible = plan != null;
            _grantChoices.Enabled = idle && plan != null;
            _grantClaim.Text = T(plan?.AllRewards == true ? LeagueEfficiencyUiTextKeys.GenericGrantClaimAll : LeagueEfficiencyUiTextKeys.GenericGrantClaim);
            var count = _grantChoices.CheckedIndices.Count;
            _grantClaim.Enabled = idle && plan != null && count >= plan.Minimum && count <= plan.Maximum;
        }

        private void UpdateSlotEditor(LeagueLootRecipe catalog, bool idle)
        {
            if (_slotEditor == null) return;
            _slotEditor.Visible = catalog != null;
            _slotEditor.Enabled = idle && catalog?.MaxRepeat > 0;
            if (ReferenceEquals(_slotCatalog, catalog)) return;
            _slotCatalog = catalog;
            _updatingSlots = true;
            _slotEditor.SuspendLayout();
            try
            {
                foreach (Control control in _slotEditor.Controls.Cast<Control>().ToArray()) control.Dispose();
                _slotInputs.Clear();
                if (catalog == null) return;
                for (var i = 0; i < catalog.SlotChoices.Length; i++)
                {
                    var options = catalog.SlotChoices[i];
                    var input = new ComboBox { Width = 230, DropDownStyle = ComboBoxStyle.DropDownList,
                        AccessibleName = string.Format(T(LeagueEfficiencyUiTextKeys.LootSlot), i + 1, catalog.SlotQuantities[i]) };
                    input.Items.Add(T(LeagueEfficiencyUiTextKeys.LootChooseMaterial));
                    input.Items.AddRange(options.Select(x => (object)(x.Name + " · " + x.Count)).ToArray());
                    input.SelectedIndex = options.Length == 1 ? 1 : 0;
                    input.Enabled = options.Length > 1;
                    input.SelectedIndexChanged += delegate { if (!_updatingSlots) UpdateLootActions(); };
                    _slotInputs.Add(input);
                    _slotEditor.Controls.Add(new Label { AutoSize = true, ForeColor = FacmDesignSystem.Text,
                        Text = string.Format(T(LeagueEfficiencyUiTextKeys.LootSlot), i + 1, catalog.SlotQuantities[i]) });
                    _slotEditor.Controls.Add(input);
                }
            }
            finally { _slotEditor.ResumeLayout(); _updatingSlots = false; }
        }

        private Dictionary<int, int> ReadSlotSelection()
        {
            return _slotInputs.Select((input, i) => new { Index = i + 1, Option = input.SelectedIndex })
                .Where(x => x.Option > 0).ToDictionary(x => x.Index, x => x.Option);
        }

        private sealed class MassItemChoice
        {
            internal int Index;
            internal string Label;
            public override string ToString() { return Label; }
        }

        private void UpdateMassEditor(LeagueLootRecipe catalog, bool idle)
        {
            if (_massEditor == null) return;
            _massEditor.Visible = catalog != null;
            _massEditor.Enabled = idle;
            if (!ReferenceEquals(_massCatalog, catalog))
            {
                _massCatalog = catalog; _massSelection.Clear();
                if (catalog != null)
                    for (var i = 0; i < catalog.MassOptions.Length; i++)
                        if (catalog.MassOptions[i].Repeat > 0) _massSelection.Add(i + 1, catalog.MassOptions[i].Repeat);
                _updatingMassEditor = true;
                try { _massSearch.Clear(); } finally { _updatingMassEditor = false; }
                PopulateMassItems();
            }
            if (catalog == null) { _massSelectionText.Text = string.Empty; return; }
            var count = _massSelection.Values.Sum();
            var preview = LeagueRewardsOverviewService.SelectMassPlan(catalog, _rewardData, _massSelection);
            var summary = string.Format(T(LeagueEfficiencyUiTextKeys.MassCount), count, catalog.MassCap);
            var selected = string.Join(" · ", _massSelection.OrderBy(x => x.Key)
                .Select(x => catalog.MassOptions[x.Key - 1].Name + " ×" + x.Value));
            _massSelectionText.Text = summary + (preview == null ? "" : " · " + string.Join(" · ",
                preview.Outputs.Select(x => _rewardData.LootNames[x.Key] + " +" + x.Value))) +
                (selected.Length == 0 ? "" : Environment.NewLine + selected);
        }

        private void PopulateMassItems(int preferred = 0)
        {
            if (_massItems == null || _updatingMassEditor) return;
            _updatingMassEditor = true;
            _massItems.BeginUpdate();
            try
            {
                _massItems.Items.Clear();
                if (_massCatalog != null)
                {
                    var query = _massSearch.Text.Trim();
                    for (var i = 0; i < _massCatalog.MassOptions.Length; i++)
                    {
                        var item = _massCatalog.MassOptions[i];
                        if (item.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        _massSelection.TryGetValue(i + 1, out var count);
                        var entry = new MassItemChoice { Index = i + 1, Label = item.Name + " · " + count + "/" + item.Maximum };
                        var position = _massItems.Items.Add(entry);
                        if (entry.Index == preferred) _massItems.SelectedIndex = position;
                    }
                }
                if (_massItems.SelectedIndex < 0 && _massItems.Items.Count > 0) _massItems.SelectedIndex = 0;
            }
            finally { _massItems.EndUpdate(); _updatingMassEditor = false; }
            SyncMassQuantity();
        }

        private void SyncMassQuantity()
        {
            if (_updatingMassEditor || _massQuantity == null) return;
            var item = _massItems.SelectedItem as MassItemChoice;
            _updatingMassEditor = true;
            try
            {
                _massQuantity.Enabled = item != null && _massCatalog != null;
                _massQuantity.Value = 0;
                _massQuantity.Maximum = item == null || _massCatalog == null ? 0 : _massCatalog.MassOptions[item.Index - 1].Maximum;
                if (item != null && _massSelection.TryGetValue(item.Index, out var count)) _massQuantity.Value = count;
            }
            finally { _updatingMassEditor = false; }
        }

        private void ChangeMassQuantity()
        {
            if (_updatingMassEditor || _massCatalog == null || !(_massItems.SelectedItem is MassItemChoice item)) return;
            var count = (int)_massQuantity.Value;
            if (count == 0) _massSelection.Remove(item.Index); else _massSelection[item.Index] = count;
            PopulateMassItems(item.Index);
            UpdateLootActions();
        }

        private static string CraftActionKey(LeagueLootRecipe recipe)
        {
            switch (recipe?.Type)
            {
                case "MASS_DISENCHANT": return LeagueEfficiencyUiTextKeys.MassExecute;
                case "OPEN": return LeagueEfficiencyUiTextKeys.LootOpen;
                case "REROLL": return LeagueEfficiencyUiTextKeys.LootReroll;
                case "UPGRADE": case "TOKENSHARDUPGRADE": case "TOKENESSENCEUPGRADE": return LeagueEfficiencyUiTextKeys.LootUpgrade;
                case "DISENCHANT": return LeagueEfficiencyUiTextKeys.LootDisenchant;
                default: return LeagueEfficiencyUiTextKeys.LootCraft;
            }
        }

        private async Task ExecuteLootAsync(LeagueLootAction action)
        {
            if (IsDisposed || !Visible || !_insightsOpen || _insightRequest != null || _rewardData == null) return;
            var expected = _rewardData;
            var selected = action == LeagueLootAction.Acknowledge || action == LeagueLootAction.Recipes || action == LeagueLootAction.Redeem ||
                action == LeagueLootAction.MissionClaim || action == LeagueLootAction.MissionViewed || action == LeagueLootAction.SeriesOpt || action == LeagueLootAction.SeriesDetails ||
                action == LeagueLootAction.MilestoneClaim || action == LeagueLootAction.MilestoneInspect || action == LeagueLootAction.ProgressClaim || action == LeagueLootAction.GenericGrantClaim || action == LeagueLootAction.GenericGrantDetails ||
                action == LeagueLootAction.EventClaim || action == LeagueLootAction.EventDetails ||
                action == LeagueLootAction.StorePreview || action == LeagueLootAction.StorePurchase ?
                _rewardDetails.SelectedItem as LeagueRewardDetail : null;
            var recipe = _rewardDetails.SelectedItem as LeagueLootRecipe;
            var recipeIndex = action == LeagueLootAction.Craft && expected.Recipes != null && recipe != null ?
                Array.IndexOf(expected.Recipes, recipe) + 1 : 0;
            var repeat = action == LeagueLootAction.Craft ? (int)_craftRepeat.Value : 0;
            Dictionary<int, int> materialSelection = null;
            if (action == LeagueLootAction.GenericGrantClaim)
                materialSelection = _grantChoices.CheckedIndices.Cast<int>().ToDictionary(i => i + 1, i => 1);
            if (action == LeagueLootAction.Craft && recipe?.MassOptions != null)
            {
                materialSelection = new Dictionary<int, int>(_massSelection);
                if (LeagueRewardsOverviewService.SelectMassPlan(recipe, expected, materialSelection) == null) return;
            }
            else if (action == LeagueLootAction.Craft && recipe?.HasSlotPicker == true)
            {
                materialSelection = ReadSlotSelection();
                var plan = LeagueRewardsOverviewService.SelectSlotPlan(recipe, expected, materialSelection);
                if (plan == null || !plan.AcceptsRepeat(repeat)) return;
            }
            if (!expected.CanRefresh || action == LeagueLootAction.Acknowledge &&
                (_rewardKind.SelectedIndex != 0 || !expected.CanAcknowledge(selected)) ||
                action == LeagueLootAction.AcknowledgeBatch && (_rewardKind.SelectedIndex != 0 || expected.LootMarkBatch.Length == 0) ||
                action == LeagueLootAction.RecipePagePrevious && (_rewardKind.SelectedIndex != 2 || !expected.CanPageRecipes(-1)) ||
                action == LeagueLootAction.RecipePageNext && (_rewardKind.SelectedIndex != 2 || !expected.CanPageRecipes(1)) ||
                action == LeagueLootAction.LootPagePrevious && (_rewardKind.SelectedIndex != 0 || !expected.CanPageLoot(-1)) ||
                action == LeagueLootAction.LootPageNext && (_rewardKind.SelectedIndex != 0 || !expected.CanPageLoot(1)) ||
                action == LeagueLootAction.Recipes && (_rewardKind.SelectedIndex != 0 || !expected.CanInspectRecipe(selected)) ||
                action == LeagueLootAction.Redeem && (_rewardKind.SelectedIndex != 0 || !expected.CanRedeem(selected)) ||
                action == LeagueLootAction.Craft && (_rewardKind.SelectedIndex != 2 || !expected.CanCraft(recipeIndex, repeat)) ||
                action == LeagueLootAction.MissionClaim && (_rewardKind.SelectedIndex != 1 || !expected.CanClaimMission(selected)) ||
                action == LeagueLootAction.MissionViewed && (_rewardKind.SelectedIndex != 1 || !expected.CanMarkMission(selected)) ||
                action == LeagueLootAction.SeriesOpt && (_rewardKind.SelectedIndex != 1 || !expected.CanOptSeries(selected)) ||
                action == LeagueLootAction.SeriesDetails && (_rewardKind.SelectedIndex != 1 || !expected.CanInspectSeries(selected)) ||
                action == LeagueLootAction.MissionPagePrevious && (_rewardKind.SelectedIndex != 1 || !expected.CanPageMissions(-1)) ||
                action == LeagueLootAction.MissionPageNext && (_rewardKind.SelectedIndex != 1 || !expected.CanPageMissions(1)) ||
                action == LeagueLootAction.SeriesPagePrevious && (_rewardKind.SelectedIndex != 1 || !expected.CanPageSeries(-1)) ||
                action == LeagueLootAction.SeriesPageNext && (_rewardKind.SelectedIndex != 1 || !expected.CanPageSeries(1)) ||
                action == LeagueLootAction.MissionViewedAll && (_rewardKind.SelectedIndex != 1 || expected.MissionViewBatch.Length == 0) ||
                action == LeagueLootAction.MissionClaimBatch && (_rewardKind.SelectedIndex != 1 || expected.MissionClaimBatch.Length == 0) ||
                action == LeagueLootAction.MilestoneClaim && (_rewardKind.SelectedIndex != 3 || !expected.CanClaimMilestone(selected)) ||
                action == LeagueLootAction.MilestoneInspect && (_rewardKind.SelectedIndex != 3 || !expected.CanInspectMilestone(selected)) ||
                action == LeagueLootAction.MilestonePagePrevious && (_rewardKind.SelectedIndex != 3 || !expected.CanPageMilestones(-1)) ||
                action == LeagueLootAction.MilestonePageNext && (_rewardKind.SelectedIndex != 3 || !expected.CanPageMilestones(1)) ||
                action == LeagueLootAction.GrantPagePrevious && (_rewardKind.SelectedIndex != 4 || !expected.CanPageGrants(-1)) ||
                action == LeagueLootAction.GrantPageNext && (_rewardKind.SelectedIndex != 4 || !expected.CanPageGrants(1)) ||
                action == LeagueLootAction.ProgressClaim && (_rewardKind.SelectedIndex != 4 || !expected.CanClaimProgress(selected)) ||
                action == LeagueLootAction.EventClaim && (_rewardKind.SelectedIndex != 4 || !expected.CanClaimEvent(selected)) ||
                action == LeagueLootAction.EventDetails && (_rewardKind.SelectedIndex != 4 || !expected.CanInspectEvent(selected)) ||
                action == LeagueLootAction.EventPagePrevious && (_rewardKind.SelectedIndex != 4 || !expected.CanPageEvents(-1)) ||
                action == LeagueLootAction.EventPageNext && (_rewardKind.SelectedIndex != 4 || !expected.CanPageEvents(1)) ||
                action == LeagueLootAction.GenericGrantClaim && (_rewardKind.SelectedIndex != 4 || !expected.CanClaimGeneric(selected, materialSelection)) ||
                action == LeagueLootAction.GenericGrantDetails && (_rewardKind.SelectedIndex != 4 || !expected.CanInspectGeneric(selected)) ||
                action == LeagueLootAction.StorePreview && (_rewardKind.SelectedIndex != 5 || !expected.CanPreviewStore(selected)) ||
                action == LeagueLootAction.StorePurchase && (_rewardKind.SelectedIndex != 5 || !expected.CanBuyStore(selected))) return;
            var source = new CancellationTokenSource();
            _insightRequest = source;
            _lootStatus.Text = T(LeagueEfficiencyUiTextKeys.InsightLoading);
            UpdateLootActions();
            try
            {
                var result = await _module.ApplyLootActionAsync(expected, action, selected, source.Token, recipeIndex, repeat, materialSelection);
                if (IsDisposed || Disposing || !Visible || !_insightsOpen || source.IsCancellationRequested ||
                    !ReferenceEquals(_insightRequest, source) || expected.Phase != _module.InsightPhase) return;
                _rewardData = result.Rewards;
                if (_rewardData == null)
                    foreach (var entry in LeagueInsightPresentation.Project(null, expected.Phase))
                        _insightLabels[entry.Key].Text = entry.Value;
                if (action == LeagueLootAction.LootPagePrevious || action == LeagueLootAction.LootPageNext)
                { _rewardFilter.Clear(); _rewardKind.SelectedIndex = 0; }
                if (action == LeagueLootAction.Recipes || action == LeagueLootAction.Craft || action == LeagueLootAction.MassPreview ||
                    action == LeagueLootAction.RecipePagePrevious || action == LeagueLootAction.RecipePageNext)
                {
                    _rewardFilter.Clear();
                    _rewardKind.SelectedIndex = _rewardData?.Recipes != null ? 2 : 0;
                    _craftRepeat.Value = 1;
                }
                if (action == LeagueLootAction.Objectives || action == LeagueLootAction.MissionPagePrevious || action == LeagueLootAction.MissionPageNext ||
                    action == LeagueLootAction.SeriesCatalog || action == LeagueLootAction.SeriesPagePrevious ||
                    action == LeagueLootAction.SeriesPageNext || action == LeagueLootAction.MissionClaim ||
                    action == LeagueLootAction.MissionViewed || action == LeagueLootAction.MissionViewedAll || action == LeagueLootAction.MissionClaimBatch ||
                    action == LeagueLootAction.SeriesOpt || action == LeagueLootAction.SeriesDetails)
                {
                    _rewardFilter.Clear();
                    _rewardKind.SelectedIndex = 1;
                }
                if (action == LeagueLootAction.Milestones || action == LeagueLootAction.MilestoneClaim || action == LeagueLootAction.MilestoneInspect ||
                    action == LeagueLootAction.MilestonePagePrevious || action == LeagueLootAction.MilestonePageNext)
                {
                    _rewardFilter.Clear();
                    _rewardKind.SelectedIndex = 3;
                }
                if (action == LeagueLootAction.ProgressRewards || action == LeagueLootAction.ProgressClaim || action == LeagueLootAction.GenericGrantClaim ||
                    action == LeagueLootAction.GrantPagePrevious || action == LeagueLootAction.GrantPageNext || action == LeagueLootAction.GenericGrantDetails ||
                    action == LeagueLootAction.EventRewards || action == LeagueLootAction.EventClaim || action == LeagueLootAction.EventDetails ||
                    action == LeagueLootAction.EventPagePrevious || action == LeagueLootAction.EventPageNext)
                {
                    _rewardFilter.Clear();
                    _rewardKind.SelectedIndex = 4;
                }
                if (action == LeagueLootAction.StoreCatalog || action == LeagueLootAction.StorePreview || action == LeagueLootAction.StorePurchase)
                {
                    _rewardFilter.Clear();
                    _rewardKind.SelectedIndex = 5;
                }
                if (action == LeagueLootAction.AssetOverview) { _rewardFilter.Clear(); _rewardKind.SelectedIndex = 6; }
                _insightLabels["rewards"].Text = _rewardData?.Summary ?? LeagueRewardsOverview.Unavailable.Summary;
                _lootStatus.Text = result.Message;
                RenderRewardDetails();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Loot action unavailable: " + error.GetType().Name);
                if (!IsDisposed && !Disposing && ReferenceEquals(_insightRequest, source))
                {
                    _rewardData = null;
                    _lootStatus.Text = new LeagueLootActionResult { State = "unverified" }.Message;
                    RenderRewardDetails();
                }
            }
            finally
            {
                if (ReferenceEquals(_insightRequest, source)) { _insightRequest = null; UpdateLootActions(); }
                source.Dispose();
            }
        }

        private async Task ReadPostgameReviewAsync()
        {
            var expected = _postgameReview;
            if (expected == null || _postgameReviewRequest != null) return;
            var source = new CancellationTokenSource();
            _postgameReviewRequest = source;
            ClearPostgameReviewPages();
            _postgameReviewButton.Enabled = false;
            _postgameReviewText.Text = UiTextRuntime.Text(UiTextKeys.LeagueSocialLoading);
            _postgameReviewText.Show();
            try
            {
                var review = await _module.ReadPostgameReviewAsync(expected, source.Token);
                if (ReferenceEquals(_postgameReviewRequest, source) && !_postgameReviewText.IsDisposed && !source.IsCancellationRequested)
                {
                    _postgameReviewResult = review;
                    if (review == null) _postgameReviewText.Text = UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewUnavailable);
                    else RenderPostgameReviewPage(1);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Postgame review unavailable: " + error.GetType().Name);
                if (ReferenceEquals(_postgameReviewRequest, source) && !_postgameReviewText.IsDisposed)
                    _postgameReviewText.Text = UiTextRuntime.Text(UiTextKeys.LeaguePostgameReviewUnavailable);
            }
            finally
            {
                if (ReferenceEquals(_postgameReviewRequest, source))
                {
                    _postgameReviewRequest = null;
                    if (!_postgameReviewButton.IsDisposed) _postgameReviewButton.Enabled = true;
                }
                source.Dispose();
            }
        }

        private void TurnPostgameReviewPage(int step)
        {
            var page = _postgameReviewPage + step;
            if (_postgameReviewResult == null || page < 1 || page > _postgameReviewResult.PageCountFor(_postgameReviewPersonalOnly) ||
                !_module.CanShowPostgameReview(_postgameReview)) return;
            RenderPostgameReviewPage(page);
        }

        private void RenderPostgameReviewPage(int page)
        {
            var review = _postgameReviewResult;
            _postgameReviewPage = page;
            var pages = review.PageCountFor(_postgameReviewPersonalOnly);
            _postgameReviewText.Lines = review.Rating.Concat(review.Economy).Concat(new[] { review.PageStatus(page, _postgameReviewPersonalOnly) })
                .Concat(review.EventsAtPage(page, _postgameReviewPersonalOnly))
                .Where(line => !string.IsNullOrEmpty(line)).ToArray();
            _postgameReviewText.SelectionStart = 0;
            _postgameReviewText.ScrollToCaret();
            _postgameReviewPrevious.Enabled = page > 1;
            _postgameReviewNext.Enabled = page < pages;
            _postgameReviewPrevious.Visible = _postgameReviewNext.Visible = pages > 1;
            _postgameReviewFilter.Visible = review.CanFilterPersonal;
            _postgameReviewFilter.Text = UiTextRuntime.Text(_postgameReviewPersonalOnly ?
                UiTextKeys.LeaguePostgameReviewShowAll : UiTextKeys.LeaguePostgameReviewOnlyMine);
            _postgameReviewNavigation.Visible = pages > 1 || review.CanFilterPersonal;
        }

        private void ClearPostgameReviewPages()
        {
            _postgameReviewResult = null;
            _postgameReviewPage = 0;
            _postgameReviewPersonalOnly = false;
            if (_postgameReviewNavigation != null && !_postgameReviewNavigation.IsDisposed) _postgameReviewNavigation.Hide();
        }

        private void CancelInsightRead()
        {
            var review = _postgameReviewRequest;
            _postgameReviewRequest = null;
            _postgameReview = null;
            ClearPostgameReviewPages();
            review?.Cancel();
            if (_postgameReviewButton != null && !_postgameReviewButton.IsDisposed) _postgameReviewButton.Hide();
            if (_postgameReviewText != null && !_postgameReviewText.IsDisposed)
            {
                _postgameReviewText.Clear();
                _postgameReviewText.Hide();
            }
            var previous = _insightRequest;
            _insightRequest = null;
            if (previous != null) previous.Cancel();
            _shownInsightPhase = null;
            _rewardData = null;
            if (_lootStatus != null && !_lootStatus.IsDisposed) _lootStatus.Text = string.Empty;
            if (_rewardFilter != null && !_rewardFilter.IsDisposed) _rewardFilter.Clear();
            if (_rewardKind != null && !_rewardKind.IsDisposed) _rewardKind.SelectedIndex = 0;
            RenderRewardDetails();
            foreach (var label in _insightLabels.Values)
                if (!label.IsDisposed) label.Text = T(LeagueEfficiencyUiTextKeys.InsightLoading);
        }

        private async void RefreshInsights()
        {
            if (IsDisposed || Disposing || !Visible || !_insightsOpen) return;
            CancelInsightRead();
            var phase = _module.InsightPhase;
            _postgameSocialPanel?.ObservePhase(phase);
            _shownInsightPhase = phase;
            var source = new CancellationTokenSource();
            _insightRequest = source;
            try
            {
                LeagueInsightSnapshot snapshot = null;
                try { snapshot = await _module.ReadInsightsAsync(phase, source.Token); }
                catch (OperationCanceledException) { return; }
                catch (Exception e) { AppLog.Info("Native insight view unavailable: " + e.GetType().Name); }
                if (IsDisposed || Disposing || !Visible || !_insightsOpen || source.IsCancellationRequested ||
                    !ReferenceEquals(_insightRequest, source) || !string.Equals(phase, _module.InsightPhase, StringComparison.Ordinal)) return;
                foreach (var entry in LeagueInsightPresentation.Project(snapshot, phase))
                    _insightLabels[entry.Key].Text = entry.Value;
                _postgameReview = snapshot?.PostgameReview;
                _postgameReviewButton.Visible = _postgameReviewButton.Enabled = _postgameReview != null;
                _rewardData = phase == "None" || phase == "Lobby" ? snapshot?.Rewards : null;
                RenderRewardDetails();
            }
            finally
            {
                if (ReferenceEquals(_insightRequest, source)) { _insightRequest = null; UpdateLootActions(); }
                source.Dispose();
            }
        }

        internal static bool RankedDisplayCoverageForSmokeTest()
        {
            return LeaguePresenceService.RankedQueues.All(value => RankedDisplayKeys.ContainsKey(value)) &&
                LeaguePresenceService.RankedTiers.All(value => RankedDisplayKeys.ContainsKey(value));
        }

        private void EnableLocalizedRankDisplay(ComboBox combo)
        {
            combo.FormattingEnabled = true;
            combo.Format += delegate(object sender, ListControlConvertEventArgs e)
            {
                var value = e.ListItem as string;
                string key;
                if (string.IsNullOrWhiteSpace(value) || !RankedDisplayKeys.TryGetValue(value, out key)) return;
                var label = LeaguePresenceText.Get(_ui, key);
                if (string.Equals(label, value, StringComparison.OrdinalIgnoreCase))
                    LeaguePresenceText.DefaultsForSmokeTest().TryGetValue(key, out label);
                if (!string.IsNullOrWhiteSpace(label)) e.Value = label;
            };
        }

        private bool _reflowingSettingRows;

        private void InstallSectionJump(TableLayoutPanel root, Control presetPanel)
        {
            var sections = root.Controls.Cast<Control>()
                .Select(control => new
                {
                    Control = control,
                    Label = control as Label ?? (control as TableLayoutPanel)?.Controls
                        .OfType<Label>().FirstOrDefault(label => label.Font.Bold && label.Font.Size >= 10.5F)
                })
                .Where(item => item.Label != null && item.Label.Font.Bold &&
                    item.Label.Font.Size >= 10.5F && item.Label.Font.Size < 15F &&
                    root.GetPositionFromControl(item.Control).Row >= 2)
                .OrderBy(item => root.GetPositionFromControl(item.Control).Row)
                .ToArray();
            var jump = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty, BackColor = Color.Transparent
            };
            jump.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            jump.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 214F));
            root.Controls.Remove(_help);
            jump.Controls.Add(_help, 0, 0);
            var selector = new ComboBox
            {
                Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text,
                AccessibleName = T(LeagueEfficiencyUiTextKeys.Title),
                Margin = new Padding(5, 10, 2, 10)
            };
            foreach (var section in sections) selector.Items.Add(section.Label.Text);
            selector.SelectedIndexChanged += delegate
            {
                if (selector.SelectedIndex >= 0 && selector.SelectedIndex < sections.Length)
                    root.ScrollControlIntoView(sections[selector.SelectedIndex].Control);
            };
            if (selector.Items.Count > 0) selector.SelectedIndex = 0;
            jump.Controls.Add(selector, 1, 0);
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.Controls.Add(jump, 0, 0);
            header.Controls.Add(presetPanel, 0, 1);
            root.Controls.Add(header, 0, 1);
        }

        internal static int RequiredSettingRowHeightForSmokeTest(int titleHeight, int hintHeight)
        {
            return Math.Max(82, Math.Max(0, titleHeight) + Math.Max(0, hintHeight) + 30);
        }

        private static Label FindSettingHint(Control control)
        {
            if (control == null) return null;
            var label = control as Label;
            if (label != null && string.Equals(label.Tag as string, "ggman-setting-hint", StringComparison.Ordinal))
                return label;
            foreach (Control child in control.Controls)
            {
                var result = FindSettingHint(child);
                if (result != null) return result;
            }
            return null;
        }

        private void ReflowSettingRows(TableLayoutPanel root)
        {
            if (_reflowingSettingRows || root.IsDisposed || root.ClientSize.Width < 200) return;
            _reflowingSettingRows = true;
            try
            {
                root.SuspendLayout();
                for (var row = 0; row < root.RowStyles.Count; row++)
                {
                    if (root.RowStyles[row].SizeType != SizeType.Absolute) continue;
                    var control = root.GetControlFromPosition(0, row);
                    var hint = FindSettingHint(control);
                    if (hint == null || string.IsNullOrWhiteSpace(hint.Text)) continue;
                    var hintWidth = Math.Max(100, hint.Width > 20 ? hint.Width :
                        root.ClientSize.Width - root.Padding.Horizontal - 370);
                    var size = TextRenderer.MeasureText(hint.Text, hint.Font,
                        new Size(hintWidth, 4096), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    var table = hint.Parent as TableLayoutPanel;
                    var titleHeight = table != null && table.RowStyles.Count > 0
                        ? (int)Math.Ceiling(table.RowStyles[0].Height) : 35;
                    root.RowStyles[row].Height = RequiredSettingRowHeightForSmokeTest(titleHeight, size.Height);
                }
                LeagueSoftGlassSkin.ConfigureEfficiencyScrollSurfaceForSmokeTest(root);
            }
            finally
            {
                root.ResumeLayout(true);
                _reflowingSettingRows = false;
            }
        }

        private Control CreatePostGameHeader()
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = FacmDesignSystem.Canvas,
                Margin = Padding.Empty
            };
            panel.ColumnCount = 4;
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
            panel.Controls.Add(SectionLabel(T(LeagueEfficiencyUiTextKeys.PostGameSection)), 0, 0);
            panel.Controls.Add(_honorStatus, 1, 0);
            var import = CreateButton(T(LeagueEfficiencyUiTextKeys.AdvancedImportAkari), 104, FacmButtonTone.Secondary);
            var export = CreateButton(T(LeagueEfficiencyUiTextKeys.AdvancedExportAkari), 104, FacmButtonTone.Secondary);
            import.Click += delegate { ImportAkariGameflow(); };
            export.Click += delegate { ExportAkariGameflow(); };
            panel.Controls.Add(import, 2, 0);
            panel.Controls.Add(export, 3, 0);
            return panel;
        }

        private Label SectionLabel(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                Font = new Font(Font.FontFamily, 11F, FontStyle.Bold),
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        private Control CreateSettingDescription(string title, string hint)
        {
            var copy = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.Transparent
            };
            copy.RowStyles.Add(new RowStyle(SizeType.Absolute, 27F));
            copy.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var heading = new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent,
                Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var description = new Label
            {
                Text = hint ?? string.Empty,
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                Font = new Font(Font.FontFamily, 9F),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = false,
                Tag = "ggman-setting-hint"
            };
            copy.Controls.Add(heading, 0, 0);
            copy.Controls.Add(description, 0, 1);
            WireHelp(copy, hint);
            WireHelp(heading, hint);
            WireHelp(description, hint);
            return copy;
        }

        private TextBox AddHotkeyRow(TableLayoutPanel parent, int row, string title, string hint, string value)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 4),
                BackColor = FacmDesignSystem.Surface,
                Padding = new Padding(12, 7, 12, 7)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));

            var titleLabel = CreateSettingDescription(title, hint);
            panel.Controls.Add(titleLabel, 0, 0);

            var box = new TextBox
            {
                Text = value ?? string.Empty,
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 3, 6, 3),
                BackColor = FacmDesignSystem.CanvasRaised,
                ForeColor = FacmDesignSystem.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            panel.Controls.Add(box, 1, 0);

            var capture = CreateButton(T(LeagueEfficiencyUiTextKeys.Capture), 68, FacmButtonTone.Secondary);
            capture.Click += delegate
            {
                using (var dialog = new LeagueHotkeyCaptureDialog(_ui))
                {
                    dialog.TopMost = true;
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        box.Text = dialog.Binding == null ? string.Empty : dialog.Binding.ToString();
                }
            };
            panel.Controls.Add(capture, 2, 0);

            var clear = CreateButton(T(LeagueEfficiencyUiTextKeys.Clear), 68, FacmButtonTone.Secondary);
            clear.Click += delegate { box.Text = string.Empty; };
            panel.Controls.Add(clear, 3, 0);

            WireHelp(panel, hint);
            WireHelp(titleLabel, hint);
            WireHelp(box, hint);
            WireHelp(capture, hint);
            WireHelp(clear, hint);
            parent.Controls.Add(panel, 0, row);
            return box;
        }

        private CheckBox AddAutomationRow(TableLayoutPanel parent, int row, string title, string hint, bool value)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0, 4, 0, 4),
                BackColor = FacmDesignSystem.Surface,
                Padding = new Padding(12, 7, 12, 7)
            };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 35F));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var check = new FacmToggleSwitch
            {
                Text = title,
                Checked = value,
                Dock = DockStyle.Fill,
                Font = new Font(Font.FontFamily, 10F, FontStyle.Bold)
            };
            panel.Controls.Add(check, 0, 0);
            var description = new Label
            {
                Text = hint ?? string.Empty,
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                Font = new Font(Font.FontFamily, 9F),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            description.AutoEllipsis = false;
            description.Tag = "ggman-setting-hint";
            panel.Controls.Add(description, 0, 1);
            WireHelp(description, hint);
            WireHelp(panel, hint);
            WireHelp(check, hint);
            parent.Controls.Add(panel, 0, row);
            return check;
        }

        private NumericUpDown AddNumberRow(
            TableLayoutPanel parent,
            int row,
            string title,
            string hint,
            decimal minimum,
            decimal maximum,
            decimal increment,
            decimal value,
            string suffix)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 4),
                BackColor = FacmDesignSystem.Surface,
                Padding = new Padding(12, 7, 12, 7)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            var titleLabel = CreateSettingDescription(title, hint);
            var input = new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Increment = increment,
                DecimalPlaces = increment < 1m ? 1 : 0,
                Value = Math.Max(minimum, Math.Min(maximum, value)),
                Dock = DockStyle.Fill,
                Margin = new Padding(4, 2, 4, 2),
                BackColor = FacmDesignSystem.CanvasRaised,
                ForeColor = FacmDesignSystem.Text,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Right
            };
            var unit = new Label
            {
                Text = suffix ?? string.Empty,
                Dock = DockStyle.Fill,
                ForeColor = FacmDesignSystem.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            panel.Controls.Add(titleLabel, 0, 0);
            panel.Controls.Add(input, 1, 0);
            panel.Controls.Add(unit, 2, 0);
            WireHelp(panel, hint);
            WireHelp(titleLabel, hint);
            WireHelp(input, hint);
            WireHelp(unit, hint);
            parent.Controls.Add(panel, 0, row);
            return input;
        }

        private ComboBox AddChoiceRow(
            TableLayoutPanel parent,
            int row,
            string title,
            string hint,
            string[] choices,
            int selectedIndex)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 4),
                BackColor = FacmDesignSystem.Surface,
                Padding = new Padding(12, 7, 12, 7)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
            var titleLabel = CreateSettingDescription(title, hint);
            var input = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = FacmDesignSystem.CanvasRaised,
                ForeColor = FacmDesignSystem.Text,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(4, 2, 4, 2)
            };
            if (choices != null) input.Items.AddRange(choices);
            input.SelectedIndex = input.Items.Count == 0 ? -1 : Math.Max(0, Math.Min(input.Items.Count - 1, selectedIndex));
            panel.Controls.Add(titleLabel, 0, 0);
            panel.Controls.Add(input, 1, 0);
            WireHelp(panel, hint);
            WireHelp(titleLabel, hint);
            WireHelp(input, hint);
            parent.Controls.Add(panel, 0, row);
            return input;
        }

        private void WireHelp(Control control, string text)
        {
            if (control == null) return;
            control.MouseEnter += delegate
            {
                if (_help != null && !_help.IsDisposed) _help.Text = text;
            };
            control.MouseLeave += delegate
            {
                if (_help != null && !_help.IsDisposed) _help.Text = T(LeagueEfficiencyUiTextKeys.Hint);
            };
        }

        private FacmActionButton CreateButton(string text, int width, FacmButtonTone tone)
        {
            return new FacmActionButton
            {
                Text = text,
                Width = width,
                Height = 30,
                Dock = DockStyle.Fill,
                Tone = tone,
                Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold),
                Margin = new Padding(4, 2, 4, 2)
            };
        }

        private void SaveBindings()
        {
            string error;
            if (_module.TryUpdateBindings(_exitGame.Text, _closeLobby.Text, out error))
            {
                _exitGame.Text = _module.ExitGameHotkey;
                _closeLobby.Text = _module.CloseLobbyHotkey;
                _status.ForeColor = FacmDesignSystem.Success;
                _status.Text = T(LeagueEfficiencyUiTextKeys.Saved);
            }
            else
            {
                _status.ForeColor = FacmDesignSystem.Warning;
                _status.Text = string.Format(T(LeagueEfficiencyUiTextKeys.SaveFailed), error ?? string.Empty);
            }
        }

        private void ImportAkariGameflow()
        {
            try
            {
                var json = Clipboard.GetText();
                Dictionary<string, object> parsed;
                string error;
                if (!LeagueAkariGameflowTransfer.TryParse(json, out parsed, out error))
                    throw new InvalidOperationException(error);
                if (!_module.TryImportAkariGameflowSettings(json, out error))
                    throw new InvalidOperationException(error);
                RefreshPostGameSettingsFromModule();
                RefreshMatchmakingSettingsFromModule();
                RefreshReconnectSettingsFromModule();
                RefreshInvitationSettingsFromModule();
                RefreshAramTeamSideSettingsFromModule();
                _status.ForeColor = FacmDesignSystem.Success;
                _status.Text = T(LeagueEfficiencyUiTextKeys.GameflowImportReady);
            }
            catch (Exception)
            {
                _status.ForeColor = FacmDesignSystem.Warning;
                _status.Text = T(LeagueEfficiencyUiTextKeys.AdvancedTransferFailed);
            }
        }

        private void ExportAkariGameflow()
        {
            try
            {
                Clipboard.SetText(_module.ExportAkariGameflowSettings());
                _status.ForeColor = FacmDesignSystem.Success;
                _status.Text = T(LeagueEfficiencyUiTextKeys.GameflowExportReady);
            }
            catch (Exception)
            {
                _status.ForeColor = FacmDesignSystem.Warning;
                _status.Text = T(LeagueEfficiencyUiTextKeys.AdvancedTransferFailed);
            }
        }

        private void PostGameSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            var saved = _module.UpdatePostGameSettings(_autoHonor.Checked, _autoReturn.Checked,
                LeagueHonorStrategy.Choices[Math.Max(0, _honorStrategy.SelectedIndex)], (int)_honorVoteLimit.Value);
            if (!saved) RefreshPostGameSettingsFromModule();
            _status.ForeColor = saved ? FacmDesignSystem.Success : FacmDesignSystem.Warning;
            _status.Text = T(saved ? LeagueEfficiencyUiTextKeys.PostGameSaved : LeagueEfficiencyUiTextKeys.SaveFailed);
        }

        private void MatchmakingSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateMatchmakingControlStates();
            _module.UpdateMatchmakingSettings(
                _autoSearch.Checked,
                _autoAccept.Checked,
                Decimal.ToInt32(_minPartySize.Value),
                Decimal.ToInt32(_matchmakingDelaySeconds.Value * 1000m),
                Decimal.ToInt32(_acceptDelaySeconds.Value * 1000m),
                SelectedStopPolicy(),
                Decimal.ToInt32(_stopAfterSeconds.Value * 1000m),
                _waitForInvitees.Checked,
                _roomNotices.Checked,
                _readyReminder.Checked);
            _status.ForeColor = FacmDesignSystem.Success;
            _status.Text = T(LeagueEfficiencyUiTextKeys.NextGameSaved);
        }

        private void ReconnectSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            _module.UpdateReconnectSetting(_autoReconnect.Checked);
            _status.ForeColor = FacmDesignSystem.Success;
            _status.Text = T(LeagueEfficiencyUiTextKeys.NextGameSaved);
        }

        private void AramSideSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateAramTeamSideControlStates();
            _module.UpdateAramTeamSideSettings(_autoAramTeamSide.Checked, _aramTeamSideVisibleToTeam.Checked);
            _status.ForeColor = FacmDesignSystem.Success;
            _status.Text = T(LeagueEfficiencyUiTextKeys.NextGameSaved);
        }

        private void UpdateAramTeamSideControlStates()
        {
            if (_aramTeamSideVisibleToTeam != null)
                _aramTeamSideVisibleToTeam.Enabled = _autoAramTeamSide != null && _autoAramTeamSide.Checked;
        }

        private TextBox AddTextSettingRow(TableLayoutPanel parent, int row, string title, string hint, string value)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = new Padding(0, 4, 0, 4), BackColor = FacmDesignSystem.Surface, Padding = new Padding(12, 7, 12, 7) };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            panel.Controls.Add(CreateSettingDescription(title, hint), 0, 0);
            var input = new TextBox { Text = value, Dock = DockStyle.Fill, Margin = new Padding(4, 14, 4, 4),
                BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text,
                BorderStyle = BorderStyle.FixedSingle, AccessibleName = title };
            panel.Controls.Add(input, 1, 0);
            WireHelp(panel, hint);
            WireHelp(input, hint);
            parent.Controls.Add(panel, 0, row);
            return input;
        }

        private TextBox AddLoginSignatureRow(TableLayoutPanel parent, int row)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 4),
                BackColor = FacmDesignSystem.Surface,
                Padding = new Padding(12, 7, 12, 7)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            var title = T(LeagueEfficiencyUiTextKeys.LoginSignatureText);
            var hint = T(LeagueEfficiencyUiTextKeys.LoginSignatureTextHint);
            panel.Controls.Add(CreateSettingDescription(title, hint), 0, 0);
            var input = new TextBox
            {
                Text = _module.AutoLoginStatusMessage,
                MaxLength = LeaguePresenceService.MaximumStatusMessageLength,
                Dock = DockStyle.Fill,
                Margin = new Padding(4, 14, 4, 4),
                BackColor = FacmDesignSystem.CanvasRaised,
                ForeColor = FacmDesignSystem.Text,
                BorderStyle = BorderStyle.FixedSingle,
                AccessibleName = title
            };
            input.TextChanged += delegate { if (!_loading) _loginSignatureDirty = true; };
            panel.Controls.Add(input, 1, 0);
            var save = CreateButton(T(LeagueEfficiencyUiTextKeys.LoginSignatureSave), 104, FacmButtonTone.Secondary);
            save.Margin = new Padding(4, 12, 0, 4);
            save.Click += delegate { SaveLoginSignatureSetting(); };
            panel.Controls.Add(save, 2, 0);
            WireHelp(panel, hint);
            WireHelp(input, hint);
            WireHelp(save, hint);
            parent.Controls.Add(panel, 0, row);
            return input;
        }

        private void LoginSignatureSettingChanged(object sender, EventArgs e)
        {
            if (!_loading) SaveLoginSignatureSetting();
        }

        private void SaveLoginSignatureSetting()
        {
            if (_loading) return;
            _module.UpdateLoginStatusMessage(_autoLoginSignature.Checked, _loginSignature.Text);
            _loginSignatureDirty = false;
            _status.ForeColor = FacmDesignSystem.Success;
            _status.Text = T(LeagueEfficiencyUiTextKeys.LoginSignatureSaved);
        }

        private static int RankIndex(System.Collections.Generic.IReadOnlyList<string> choices, string value)
        {
            for (var index = 0; index < choices.Count; index++)
                if (string.Equals(choices[index], value, StringComparison.OrdinalIgnoreCase)) return index;
            return 0;
        }

        private void UpdateRankSettingControlStates()
        {
            var enabled = _autoLoginRanked.Checked;
            _loginRankQueue.Enabled = enabled;
            _loginRankTier.Enabled = enabled;
            var tier = _loginRankTier.SelectedItem as string;
            _loginRankDivision.Enabled = enabled && tier != "MASTER" &&
                tier != "GRANDMASTER" && tier != "CHALLENGER";
        }

        private void LoginRankSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateRankSettingControlStates();
            _module.UpdateLoginRankedStatus(_autoLoginRanked.Checked,
                _loginRankQueue.SelectedItem as string, _loginRankTier.SelectedItem as string,
                _loginRankDivision.SelectedItem as string);
            _status.ForeColor = FacmDesignSystem.Success;
            _status.Text = T(LeagueEfficiencyUiTextKeys.LoginRankSaved);
        }

        private void RefreshInvitationAction()
        {
            var gameType = _invitationGameType == null ? null : _invitationGameType.SelectedItem as string;
            var action = LeagueInvitationPolicies.Resolve(_invitationPolicies, gameType);
            var previouslyLoading = _loading;
            _loading = true;
            try
            {
                _invitationAction.SelectedIndex = action == LeagueInvitationPolicies.Accept ? 1 :
                    action == LeagueInvitationPolicies.Decline ? 2 : 0;
            }
            finally { _loading = previouslyLoading; }
            UpdateInvitationControlStates();
        }

        private void HandleSettingsSaved(AppSettings settings)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                // Cloud-first restores can happen while this page is open. Rebind from the
                // actual settings object on the UI thread instead of retaining stale strategies.
                BeginInvoke(new Action(delegate
                {
                    _refreshAutomationPreset?.Invoke();
                    RefreshPostGameSettingsFromModule();
                    RefreshMatchmakingSettingsFromModule();
                    RefreshReconnectSettingsFromModule();
                    RefreshAutoSelectSettingsFromModule();
                    RefreshInvitationSettingsFromModule();
                    RefreshAramTeamSideSettingsFromModule();
                    RefreshLoginSignatureSettingsFromModule();
                    RefreshLoginRankSettingsFromModule();
                    RefreshOfflineLockSettingsFromModule();
                    RefreshReplySettingsFromModule();
                    RefreshRespawnOverlayFromModule();
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void RefreshPostGameSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            _loading = true;
            try
            {
                _autoHonor.Checked = _module.AutoHonorEnabled;
                _autoReturn.Checked = _module.AutoReturnLobbyEnabled;
                _honorStrategy.SelectedIndex = Math.Max(0,
                    Array.IndexOf(LeagueHonorStrategy.Choices, _module.AutoHonorStrategy));
                _honorVoteLimit.Value = _module.AutoHonorVoteLimit;
            }
            finally { _loading = false; }
        }

        private void RefreshReconnectSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            _loading = true;
            try { _autoReconnect.Checked = _module.AutoReconnectEnabled; }
            finally { _loading = false; }
        }

        private void RefreshMatchmakingSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            _loading = true;
            try
            {
                _autoSearch.Checked = _module.AutoMatchmakingEnabled;
                _waitForInvitees.Checked = _module.AutoMatchmakingWaitForInvitees;
                _roomNotices.Checked = _module.AutoMatchmakingRoomNotices;
                _autoAccept.Checked = _module.AutoAcceptEnabled;
                _readyReminder.Checked = _module.ReadyReminderEnabled;
                _minPartySize.Value = Math.Max(_minPartySize.Minimum, Math.Min(_minPartySize.Maximum, _module.AutoMatchmakingMinPartySize));
                _matchmakingDelaySeconds.Value = Math.Max(_matchmakingDelaySeconds.Minimum,
                    Math.Min(_matchmakingDelaySeconds.Maximum, _module.AutoMatchmakingStartDelayMs / 1000m));
                _acceptDelaySeconds.Value = Math.Max(_acceptDelaySeconds.Minimum,
                    Math.Min(_acceptDelaySeconds.Maximum, _module.AutoAcceptDelayMs / 1000m));
                _stopPolicy.SelectedIndex = StopPolicyIndex(_module.AutoMatchmakingStopPolicy);
                _stopAfterSeconds.Value = Math.Max(_stopAfterSeconds.Minimum,
                    Math.Min(_stopAfterSeconds.Maximum, _module.AutoMatchmakingStopAfterMs / 1000m));
            }
            finally { _loading = false; }
            UpdateMatchmakingControlStates();
        }

        private void RefreshAutoSelectSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            _loading = true;
            try
            {
                _autoPick.Checked = _module.AutoPickEnabled;
                _autoBan.Checked = _module.AutoBanEnabled;
                SelectSavedChampion(_pickChampion, _module.AutoPickChampionId);
                SelectSavedChampion(_banChampion, _module.AutoBanChampionId);
            }
            finally { _loading = false; }
        }

        private static void SelectSavedChampion(ComboBox combo, int id)
        {
            if (combo == null) return;
            for (var i = 0; i < combo.Items.Count; i++)
            {
                var option = combo.Items[i] as ChampionChoice;
                if (option != null && option.Id == id)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            if (id <= 0) return;
            combo.Items.Add(new ChampionChoice { Id = id, Name = "#" + id });
            combo.SelectedIndex = combo.Items.Count - 1;
        }

        private void RefreshInvitationSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            var saved = LeagueInvitationPolicies.Parse(_module.InvitationStrategiesJson);
            if (_autoHandleInvitations.Checked == _module.AutoHandleInvitationsEnabled &&
                _skipInvitationsWhenAway.Checked == _module.SkipInvitationsWhenAway &&
                _autoSkipLeader.Checked == _module.AutoSkipLeaderEnabled &&
                LeagueInvitationPolicies.Serialize(_invitationPolicies) == LeagueInvitationPolicies.Serialize(saved)) return;
            _loading = true;
            try
            {
                _invitationPolicies.Clear();
                foreach (var item in saved) _invitationPolicies[item.Key] = item.Value;
                _autoHandleInvitations.Checked = _module.AutoHandleInvitationsEnabled;
                _skipInvitationsWhenAway.Checked = _module.SkipInvitationsWhenAway;
                _autoSkipLeader.Checked = _module.AutoSkipLeaderEnabled;
                RefreshInvitationAction();
            }
            finally { _loading = false; }
        }

        private void RefreshAramTeamSideSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            if (_autoAramTeamSide.Checked == _module.AutoAramTeamSideEnabled &&
                _aramTeamSideVisibleToTeam.Checked == _module.AutoAramTeamSideVisibleToTeam) return;
            _loading = true;
            try
            {
                _autoAramTeamSide.Checked = _module.AutoAramTeamSideEnabled;
                _aramTeamSideVisibleToTeam.Checked = _module.AutoAramTeamSideVisibleToTeam;
                UpdateAramTeamSideControlStates();
            }
            finally { _loading = false; }
        }

        private void RefreshLoginSignatureSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading || _loginSignatureDirty) return;
            _loading = true;
            try
            {
                _loginSignature.Text = _module.AutoLoginStatusMessage;
                _autoLoginSignature.Checked = _module.AutoLoginStatusMessageEnabled;
            }
            finally { _loading = false; }
        }

        private void RefreshLoginRankSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading) return;
            _loading = true;
            try
            {
                _autoLoginRanked.Checked = _module.AutoLoginRankedStatusEnabled;
                _loginRankQueue.SelectedIndex = RankIndex(LeaguePresenceService.RankedQueues, _module.AutoLoginRankedQueue);
                _loginRankTier.SelectedIndex = RankIndex(LeaguePresenceService.RankedTiers, _module.AutoLoginRankedTier);
                _loginRankDivision.SelectedIndex = RankIndex(LeaguePresenceService.RankedDivisions, _module.AutoLoginRankedDivision);
                UpdateRankSettingControlStates();
            }
            finally { _loading = false; }
        }

        private void ReplySettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            _module.UpdateAutoReply(_autoReply.Checked, _replyAway.Checked, _replyText.Text);
        }

        private void RefreshReplySettingsFromModule()
        {
            if (_loading || _replyText.Focused) return;
            _loading = true;
            try
            {
                _autoReply.Checked = _module.AutoReplyEnabled;
                _replyAway.Checked = _module.AutoReplyAwayOnly;
                _replyText.Text = _module.AutoReplyText;
            }
            finally { _loading = false; }
        }

        private void RefreshRespawnOverlayFromModule()
        {
            if (IsDisposed || Disposing || _loading ||
                _respawnOverlay.Checked == _module.RespawnOverlayEnabled) return;
            _loading = true;
            try { _respawnOverlay.Checked = _module.RespawnOverlayEnabled; }
            finally { _loading = false; }
        }

        private void RefreshOfflineLockSettingsFromModule()
        {
            if (IsDisposed || Disposing || _loading || _offlineLock.Checked == _module.LockOfflineStatusEnabled) return;
            _loading = true;
            try { _offlineLock.Checked = _module.LockOfflineStatusEnabled; }
            finally { _loading = false; }
        }

        private void UpdateInvitationControlStates()
        {
            var enabled = _autoHandleInvitations != null && _autoHandleInvitations.Checked;
            if (_invitationGameType != null) _invitationGameType.Enabled = enabled;
            if (_invitationAction != null) _invitationAction.Enabled = enabled;
            if (_skipInvitationsWhenAway != null) _skipInvitationsWhenAway.Enabled = enabled;
        }

        private void InvitationSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            if (ReferenceEquals(sender, _invitationAction))
            {
                var gameType = _invitationGameType.SelectedItem as string;
                if (string.IsNullOrEmpty(gameType)) return;
                _invitationPolicies[gameType] = _invitationAction.SelectedIndex == 1 ? LeagueInvitationPolicies.Accept :
                    _invitationAction.SelectedIndex == 2 ? LeagueInvitationPolicies.Decline : LeagueInvitationPolicies.Ignore;
            }
            UpdateInvitationControlStates();
            try
            {
                _module.UpdateInvitationSettings(_autoHandleInvitations.Checked, _skipInvitationsWhenAway.Checked,
                    LeagueInvitationPolicies.Serialize(_invitationPolicies), _autoSkipLeader.Checked);
                _status.ForeColor = FacmDesignSystem.Success;
                _status.Text = T(LeagueEfficiencyUiTextKeys.LobbyInvitationSaved);
                _invitationStatus.ForeColor = FacmDesignSystem.Success;
                _invitationStatus.Text = T(LeagueEfficiencyUiTextKeys.LobbyInvitationSaved);
            }
            catch (Exception exception)
            {
                _status.ForeColor = FacmDesignSystem.Warning;
                _status.Text = string.Format(T(LeagueEfficiencyUiTextKeys.SaveFailed), exception.GetType().Name);
                _invitationStatus.ForeColor = FacmDesignSystem.Warning;
                _invitationStatus.Text = _status.Text;
            }
        }

        private sealed class ChampionChoice
        {
            public int Id;
            public string Name;
            public override string ToString() { return Name ?? string.Empty; }
        }

        private void SetChampionChoices(
            ComboBox combo, int selectedId, IReadOnlyList<LeagueProfileChampionOption> champions)
        {
            combo.BeginUpdate();
            try
            {
                combo.Items.Clear();
                combo.Items.Add(new ChampionChoice { Id = 0, Name = T(LeagueEfficiencyUiTextKeys.ChampionNotSet) });
                var selectedIndex = 0;
                if (champions != null)
                {
                    foreach (var champion in champions)
                    {
                        if (champion == null || champion.Id <= 0 || string.IsNullOrWhiteSpace(champion.Name)) continue;
                        combo.Items.Add(new ChampionChoice { Id = champion.Id, Name = champion.Name });
                        if (champion.Id == selectedId) selectedIndex = combo.Items.Count - 1;
                    }
                }
                if (selectedId > 0 && selectedIndex == 0)
                {
                    combo.Items.Add(new ChampionChoice { Id = selectedId, Name = "#" + selectedId });
                    selectedIndex = combo.Items.Count - 1;
                }
                combo.SelectedIndex = selectedIndex;
            }
            finally { combo.EndUpdate(); }
        }

        private async Task LoadChampionCatalogAsync()
        {
            try
            {
                var champions = await _module.LoadChampionsAsync(_catalogRequest.Token);
                if (_catalogRequest.IsCancellationRequested || IsDisposed || Disposing) return;
                if (champions == null || champions.Count == 0)
                {
                    _help.Text = T(LeagueEfficiencyUiTextKeys.ChampionCatalogUnavailable);
                    return;
                }
                _loading = true;
                try
                {
                    SetChampionChoices(_pickChampion, SelectedChampionId(_pickChampion), champions);
                    SetChampionChoices(_banChampion, SelectedChampionId(_banChampion), champions);
                }
                finally { _loading = false; }
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                if (!IsDisposed && !Disposing)
                {
                    _help.Text = T(LeagueEfficiencyUiTextKeys.ChampionCatalogUnavailable);
                    AppLog.Info("Champion catalog loading skipped: " + exception.GetType().Name);
                }
            }
        }

        private static int SelectedChampionId(ComboBox combo)
        {
            var choice = combo == null ? null : combo.SelectedItem as ChampionChoice;
            return choice == null ? 0 : choice.Id;
        }

        private void AutoSelectSettingChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            var pickId = SelectedChampionId(_pickChampion);
            var banId = SelectedChampionId(_banChampion);
            var profiles = LeagueAutoSelectProfiles.Parse(_module.AutoSelectProfilesJson);
            var missingPick = _autoPick.Checked && pickId <= 0 &&
                !profiles.Any(profile => profile.Picks.Count > 0);
            var missingBan = _autoBan.Checked && banId <= 0 &&
                !profiles.Any(profile => profile.Bans.Count > 0);
            var missingChampion = missingPick || missingBan;
            if (missingChampion)
            {
                _loading = true;
                try
                {
                    if (missingPick) _autoPick.Checked = false;
                    if (missingBan) _autoBan.Checked = false;
                }
                finally { _loading = false; }
            }
            try
            {
                _module.UpdateAutoSelectSettings(_autoPick.Checked, pickId, _autoBan.Checked, banId);
                _status.ForeColor = missingChampion ? FacmDesignSystem.Warning : FacmDesignSystem.Success;
                _status.Text = missingChampion ? T(LeagueEfficiencyUiTextKeys.ChampionNotSet) :
                    T(LeagueEfficiencyUiTextKeys.AutoSelectSaved);
            }
            catch (Exception exception)
            {
                _status.ForeColor = FacmDesignSystem.Warning;
                _status.Text = T(LeagueEfficiencyUiTextKeys.SaveFailed).Replace("{0}", exception.GetType().Name);
            }
        }

        private void UpdateMatchmakingControlStates()
        {
            var autoSearch = _autoSearch != null && _autoSearch.Checked;
            if (_waitForInvitees != null) _waitForInvitees.Enabled = autoSearch;
            if (_roomNotices != null) _roomNotices.Enabled = autoSearch;
            if (_minPartySize != null) _minPartySize.Enabled = autoSearch;
            if (_matchmakingDelaySeconds != null) _matchmakingDelaySeconds.Enabled = autoSearch;
            if (_stopPolicy != null) _stopPolicy.Enabled = autoSearch;
            if (_stopAfterSeconds != null)
                _stopAfterSeconds.Enabled = autoSearch && _stopPolicy != null && _stopPolicy.SelectedIndex == 1;
            if (_acceptDelaySeconds != null) _acceptDelaySeconds.Enabled = _autoAccept != null && _autoAccept.Checked;
        }

        private string SelectedStopPolicy()
        {
            if (_stopPolicy == null) return LeagueMatchmakingStopPolicyCodec.Never;
            if (_stopPolicy.SelectedIndex == 1) return LeagueMatchmakingStopPolicyCodec.Fixed;
            if (_stopPolicy.SelectedIndex == 2) return LeagueMatchmakingStopPolicyCodec.Estimated;
            return LeagueMatchmakingStopPolicyCodec.Never;
        }

        private static int StopPolicyIndex(string value)
        {
            var normalized = LeagueMatchmakingStopPolicyCodec.Normalize(value);
            if (normalized == LeagueMatchmakingStopPolicyCodec.Fixed) return 1;
            if (normalized == LeagueMatchmakingStopPolicyCodec.Estimated) return 2;
            return 0;
        }

        private void HandleHonorStatusChanged(LeagueHonorAttemptStatus status)
        {
            if (IsDisposed || Disposing) return;
            try
            {
                if (!IsHandleCreated) return;
                BeginInvoke(new Action(delegate { ApplyHonorStatus(status); }));
            }
            catch (InvalidOperationException) { }
        }

        private void ApplyHonorStatus(LeagueHonorAttemptStatus status)
        {
            if (_honorStatus == null || _honorStatus.IsDisposed) return;
            _honorStatus.Text = FormatHonorStatus(status);
            var state = status == null ? string.Empty : status.State ?? string.Empty;
            if (string.Equals(state, "success", StringComparison.Ordinal))
                _honorStatus.ForeColor = FacmDesignSystem.Success;
            else if (string.Equals(state, "failed", StringComparison.Ordinal))
                _honorStatus.ForeColor = FacmDesignSystem.Warning;
            else if (string.Equals(state, "unknown", StringComparison.Ordinal))
                _honorStatus.ForeColor = FacmDesignSystem.Warning;
            else
                _honorStatus.ForeColor = FacmDesignSystem.TextMuted;
        }

        private string FormatHonorStatus(LeagueHonorAttemptStatus status)
        {
            if (status == null) return T(LeagueEfficiencyUiTextKeys.HonorLastNone);
            var time = status.CompletedAtUtc == default(DateTime)
                ? DateTime.Now.ToString("HH:mm")
                : status.CompletedAtUtc.ToLocalTime().ToString("HH:mm");
            if (string.Equals(status.State, "success", StringComparison.Ordinal))
                return string.Format(T(LeagueEfficiencyUiTextKeys.HonorLastSuccess), time);
            if (string.Equals(status.State, "skipped", StringComparison.Ordinal))
                return string.Format(T(LeagueEfficiencyUiTextKeys.HonorLastSkipped), time);
            if (string.Equals(status.State, "unknown", StringComparison.Ordinal))
                return string.Format(T(LeagueEfficiencyUiTextKeys.HonorLastUnknown), time);
            return string.Format(T(LeagueEfficiencyUiTextKeys.HonorLastFailed), time);
        }

        private void HandleFormClosed(object sender, FormClosedEventArgs e)
        {
            _insightsOpen = false;
            _roomPanel?.CancelRoom();
            _socialPanel?.CancelSocial();
            _conversationPanel?.CancelConversation();
            _postgameSocialPanel?.Cancel();
            CancelInsightRead();
            _module.DynamicMessageContextChanged -= HandleInsightContextChanged;
            _catalogRequest.Cancel();
            _catalogRequest.Dispose();
            _module.HonorStatusChanged -= HandleHonorStatusChanged;
            AppSettings.Saved -= HandleSettingsSaved;
        }

        private string T(string key) { return LeagueEfficiencyText.Get(_ui, key); }
    }

    internal sealed class LeagueHotkeyCaptureDialog : Form
    {
        private readonly UiTextCatalog _ui;
        private readonly Label _prompt;

        public LeagueHotkeyCaptureDialog(UiTextCatalog ui)
        {
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            Text = LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.CaptureTitle);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(430, 150);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            Font = new Font(FacmThemeRuntime.Current.FontName, 9F);
            FacmWindowChrome.SetSubtitle(this, LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.CapturePrompt));
            _prompt = new Label
            {
                Text = LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.CapturePrompt),
                Dock = DockStyle.Fill,
                Padding = new Padding(20),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent
            };
            Controls.Add(_prompt);
            KeyDown += HandleKeyDown;
        }

        public LeagueHotkeyBinding Binding { get; private set; }

        private void HandleKeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode == Keys.Escape && !e.Control && !e.Alt && !e.Shift)
            {
                Binding = LeagueHotkeyBinding.Disabled;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            var candidate = LeagueHotkeyBinding.FromKeyEvent(e.KeyData);
            string parsedError;
            LeagueHotkeyBinding parsed;
            if (!LeagueHotkeyBinding.TryParse(candidate.ToString(), out parsed, out parsedError) || !parsed.Enabled)
            {
                _prompt.ForeColor = FacmDesignSystem.Warning;
                _prompt.Text = LeagueEfficiencyText.Get(_ui, LeagueEfficiencyUiTextKeys.CaptureUnsafe);
                return;
            }
            Binding = parsed;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
