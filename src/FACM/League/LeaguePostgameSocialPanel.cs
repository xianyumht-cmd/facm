using System;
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
    internal sealed class LeaguePostgameSocialPanel : FlowLayoutPanel
    {
        private readonly LeagueEfficiencyModule _module;
        private readonly ComboBox _players;
        private readonly CheckedListBox _reasons;
        private readonly TextBox _comment;
        private readonly Button _load, _friend, _block, _unblock, _report, _dismiss;
        private readonly Label _status, _reasonsLabel, _commentLabel;
        private LeaguePostgameSocialSnapshot _snapshot;
        private string[] _categoryIds = Array.Empty<string>();
        private CancellationTokenSource _request;
        private bool _dismissing;

        internal LeaguePostgameSocialPanel(LeagueEfficiencyModule module)
        {
            _module = module;
            Dock = DockStyle.Top; AutoSize = true; FlowDirection = FlowDirection.TopDown; WrapContents = false;
            _load = Button(UiTextKeys.LeaguePostgameSocialTitle, null);
            _dismiss = MakeButton(UiTextKeys.LeaguePostgameDismissStats);
            _dismiss.Click += async delegate { await ExecuteAsync(null, true); };
            _players = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = TextFor(UiTextKeys.LeaguePostgameSocialSelect) };
            _friend = Button(UiTextKeys.LeaguePostgameSocialRequest, LeaguePostgameSocialAction.Request);
            _block = Button(UiTextKeys.LeaguePostgameSocialBlock, LeaguePostgameSocialAction.Block);
            _unblock = Button(UiTextKeys.LeaguePostgameSocialUnblock, LeaguePostgameSocialAction.Unblock);
            _report = Button(UiTextKeys.LeaguePostgameSocialReport, LeaguePostgameSocialAction.Report);
            _status = MakeLabel();
            _reasonsLabel = MakeLabel(UiTextKeys.LeaguePostgameSocialReasons);
            _commentLabel = MakeLabel(UiTextKeys.LeaguePostgameSocialComment);
            _reasons = new CheckedListBox { Width = 260, Height = 106, CheckOnClick = true,
                AccessibleName = TextFor(UiTextKeys.LeaguePostgameSocialReasons) };
            _comment = new TextBox { Width = 260, Height = 44, Multiline = true, MaxLength = LeaguePostgameSocialService.CommentLimit,
                AccessibleName = TextFor(UiTextKeys.LeaguePostgameSocialComment) };
            _players.SelectedIndexChanged += delegate { ClearDraft(); UpdateControls(); };
            _comment.TextChanged += delegate { UpdateControls(); };
            _reasons.ItemCheck += (_, change) =>
            {
                var current = _reasons.CheckedItems.Count;
                if (change.NewValue == CheckState.Checked && current >= 3) change.NewValue = change.CurrentValue;
                var count = current + (change.NewValue == CheckState.Checked ? 1 : 0) - (change.CurrentValue == CheckState.Checked ? 1 : 0);
                _report.Enabled = _request == null && Selected?.CanReport == true && count > 0 &&
                    LeaguePostgameSocialService.ValidComment(_comment.Text);
            };
            Controls.AddRange(new Control[] { _load, _dismiss, _players, _friend, _block, _unblock,
                _reasonsLabel, _reasons, _commentLabel, _comment, _report, _status });
            ObservePhase(null);
        }

        private static string TextFor(string key) => UiTextRuntime.Text(key);
        private LeaguePostgameSocialPlayer Selected => _snapshot?.At(_players.SelectedIndex);
        private static Label MakeLabel(string key = null) => new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted,
            MaximumSize = new Size(260, 0), Text = key == null ? string.Empty : TextFor(key) };
        private static Button MakeButton(string key) => new Button { AutoSize = true, Text = TextFor(key),
            MinimumSize = new Size(72, 30), BackColor = FacmDesignSystem.CanvasRaised,
            ForeColor = FacmDesignSystem.Text, FlatStyle = FlatStyle.Flat };

        private Button Button(string key, LeaguePostgameSocialAction? action)
        {
            var result = MakeButton(key);
            result.Click += async delegate { await ExecuteAsync(action); };
            return result;
        }

        internal void ObservePhase(string phase)
        {
            if (IsDisposed) return;
            if (phase != "EndOfGame")
            {
                if (!_dismissing) Cancel();
                else Render(null, string.Empty);
            }
            Visible = phase == "EndOfGame";
        }

        internal void Cancel()
        {
            var pending = _request;
            _request = null;
            _dismissing = false;
            pending?.Cancel();
            Render(null, string.Empty);
        }

        private void ClearDraft()
        {
            for (var i = 0; i < _reasons.Items.Count; i++)
                if (_reasons.GetItemChecked(i)) _reasons.SetItemChecked(i, false);
            _comment.Clear();
        }

        private void Render(LeaguePostgameSocialSnapshot snapshot, string status)
        {
            if (IsDisposed) return;
            _snapshot = snapshot;
            _players.Items.Clear();
            _reasons.Items.Clear();
            _comment.Clear();
            _categoryIds = LeaguePostgameSocialService.Categories(snapshot?.VoiceCategory == true).ToArray();
            _reasons.Items.AddRange(_categoryIds.Select(LeaguePostgameSocialService.CategoryText).Cast<object>().ToArray());
            if (snapshot?.Players.Length > 0)
            {
                _players.Items.Add(TextFor(UiTextKeys.LeaguePostgameSocialSelect));
                _players.Items.AddRange(snapshot.Players.Select(x => (object)x.Label).ToArray());
                _players.SelectedIndex = 0;
            }
            _status.Text = snapshot?.Players.Length == 0 && string.IsNullOrEmpty(status)
                ? TextFor(UiTextKeys.LeaguePostgameSocialNoPlayers) : status;
            UpdateControls();
        }

        private void UpdateControls()
        {
            var player = Selected;
            var idle = _request == null;
            _load.Enabled = idle;
            _dismiss.Enabled = idle && _module.CanDismissPostgameStats(_snapshot);
            _players.Visible = _players.Items.Count > 1;
            _players.Enabled = idle;
            _friend.Visible = _block.Visible = _unblock.Visible = player != null;
            _friend.Enabled = idle && player?.CanRequest == true;
            _block.Enabled = idle && player?.CanBlock == true;
            _unblock.Enabled = idle && player?.CanUnblock == true;
            _reasonsLabel.Visible = _reasons.Visible = _commentLabel.Visible = _comment.Visible = _report.Visible = player?.CanReport == true;
            _reasons.Enabled = _comment.Enabled = idle;
            _report.Enabled = idle && player?.CanReport == true && _reasons.CheckedItems.Count > 0 &&
                LeaguePostgameSocialService.ValidComment(_comment.Text);
        }

        private async Task ExecuteAsync(LeaguePostgameSocialAction? action, bool dismiss = false)
        {
            if (IsDisposed || !Visible || _request != null || _module.InsightPhase != "EndOfGame") return;
            var selected = _players.SelectedIndex;
            var snapshot = _snapshot;
            if (dismiss && !_module.CanDismissPostgameStats(snapshot)) return;
            var reporting = action == LeaguePostgameSocialAction.Report;
            var categories = reporting ? _reasons.CheckedIndices.Cast<int>().Select(i => _categoryIds[i]).ToArray() : null;
            var comment = reporting ? _comment.Text : string.Empty;
            using (var source = new CancellationTokenSource())
            {
                _request = source;
                _dismissing = dismiss;
                _status.Text = TextFor(UiTextKeys.LeagueSocialLoading);
                UpdateControls();
                try
                {
                    if (dismiss)
                    {
                        var outcome = await _module.DismissPostgameStatsAsync(snapshot, source.Token);
                        if (ReferenceEquals(_request, source) && !source.IsCancellationRequested && !IsDisposed && Visible && _module.InsightPhase == "EndOfGame")
                            Render(snapshot, LeaguePostgameSocialService.StatusText(outcome));
                        return;
                    }
                    var result = action.HasValue
                        ? await _module.ApplyPostgameSocialAsync(snapshot, selected, action.Value, categories, comment, source.Token)
                        : await _module.ReadPostgameSocialAsync(source.Token);
                    if (ReferenceEquals(_request, source) && !source.IsCancellationRequested && !IsDisposed && Visible && _module.InsightPhase == "EndOfGame")
                        Render(result.Snapshot, LeaguePostgameSocialService.StatusText(result.Status));
                }
                catch (OperationCanceledException) { }
                catch (Exception)
                {
                    if (ReferenceEquals(_request, source) && !IsDisposed)
                        Render(null, LeaguePostgameSocialService.StatusText(action.HasValue || dismiss ? "unverified" : "unavailable"));
                }
                finally
                {
                    if (ReferenceEquals(_request, source)) { _request = null; _dismissing = false; if (!IsDisposed) UpdateControls(); }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Cancel();
            base.Dispose(disposing);
        }
    }
}
