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
    internal sealed class LeagueConversationPanel : FlowLayoutPanel
    {
        private sealed class Choice
        {
            internal int Index;
            public string Label { get; set; }
        }
        private readonly LeagueEfficiencyModule _module;
        private readonly FlowLayoutPanel _body;
        private readonly ComboBox _entries, _presets;
        private readonly TextBox _history, _message, _displayKeywords;
        private readonly TextBox _archiveQuery, _archiveHistory;
        private readonly Label _archiveCount;
        private readonly Button _archiveSave, _archiveSearch, _archiveExport, _archiveClear, _archiveClearMatches;
        private LeagueConversationArchive.View _archiveView;
        private readonly Label _active, _members, _status;
        private readonly Button _refresh, _view, _activate, _deactivate, _send, _usePreset;
        private LeagueConversationSnapshot _snapshot;
        private CancellationTokenSource _request;
        private bool _rendering;

        internal LeagueConversationPanel(LeagueEfficiencyModule module)
        {
            _module = module ?? throw new ArgumentNullException(nameof(module));
            Dock = DockStyle.Top; AutoSize = true; WrapContents = false; FlowDirection = FlowDirection.TopDown;
            BackColor = FacmDesignSystem.Canvas; Padding = new Padding(4, 8, 4, 8);
            _refresh = MakeButton(UiTextKeys.LeagueConversationManage);
            _refresh.Click += async delegate { await ExecuteAsync(null); };
            Controls.Add(_refresh);
            _body = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, Visible = false };
            _entries = new ComboBox { Width = 280, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = T(UiTextKeys.LeagueConversationSelect) };
            _presets = new ComboBox { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = T(UiTextKeys.LeagueConversationPreset) };
            _history = new TextBox { Width = 280, Height = 160, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                AccessibleName = T(UiTextKeys.LeagueConversationView), BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
            var keywordLabel = T(UiTextKeys.LeagueConversationDisplayKeywords);
            _displayKeywords = new TextBox { Width = 280, MaxLength = LeagueConversationSnapshot.DisplayKeywordLimit, AccessibleName = keywordLabel };
            _message = new TextBox { Width = 280, Height = 52, Multiline = true, MaxLength = LeagueQuickMessagePresets.MaximumMessageLength,
                AccessibleName = T(UiTextKeys.LeagueConversationMessage) };
            _active = new Label { AutoSize = true, MaximumSize = new Size(280, 0), ForeColor = FacmDesignSystem.TextMuted };
            _members = new Label { AutoSize = true, MaximumSize = new Size(280, 0), ForeColor = FacmDesignSystem.TextMuted };
            _status = new Label { AutoSize = true, MaximumSize = new Size(280, 0), ForeColor = FacmDesignSystem.TextMuted };
            _view = MakeButton(UiTextKeys.LeagueConversationView);
            _activate = MakeButton(UiTextKeys.LeagueConversationActivate);
            _deactivate = MakeButton(UiTextKeys.LeagueConversationDeactivate);
            _send = MakeButton(UiTextKeys.LeagueConversationSend);
            _usePreset = MakeButton(UiTextKeys.LeagueConversationUsePreset);
            _view.Click += async delegate { await ExecuteAsync(LeagueConversationAction.View); };
            _activate.Click += async delegate { await ExecuteAsync(LeagueConversationAction.Activate); };
            _deactivate.Click += async delegate { await ExecuteAsync(LeagueConversationAction.Deactivate); };
            _send.Click += async delegate { await ExecuteAsync(LeagueConversationAction.Send); };
            _usePreset.Click += delegate
            {
                if (_presets.SelectedItem is string) _message.Text = (string)_presets.SelectedItem;
            };
            _body.Controls.Add(_active); _body.Controls.Add(_entries);
            _body.Controls.Add(Row(_view, _activate, _deactivate)); _body.Controls.Add(_members);
            _body.Controls.Add(new Label { Text = keywordLabel, AutoSize = true, MaximumSize = new Size(280, 0), ForeColor = FacmDesignSystem.TextMuted });
            _body.Controls.Add(_displayKeywords);
            _body.Controls.Add(_history); _body.Controls.Add(Row(_presets, _usePreset));
            _body.Controls.Add(_message); _body.Controls.Add(_send); _body.Controls.Add(_status);
            _archiveSave = MakeButton(UiTextKeys.LeagueArchiveSave);
            _archiveSearch = MakeButton(UiTextKeys.LeagueArchiveSearch);
            _archiveExport = MakeButton(UiTextKeys.LeagueArchiveExport);
            _archiveClear = MakeButton(UiTextKeys.LeagueArchiveClear);
            _archiveClearMatches = MakeButton(UiTextKeys.LeagueArchiveClearMatches);
            _archiveQuery = new TextBox { Width = 280, MaxLength = LeagueConversationArchive.QueryLimit,
                AccessibleName = T(UiTextKeys.LeagueArchiveSearch) };
            _archiveHistory = new TextBox { Width = 280, Height = 160, Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, AccessibleName = T(UiTextKeys.LeagueArchiveSearch), Visible = false,
                BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
            _archiveCount = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted };
            _archiveSave.Click += async delegate { await ArchiveAsync(LeagueConversationArchiveAction.Save); };
            _archiveSearch.Click += async delegate { await ArchiveAsync(LeagueConversationArchiveAction.Search); };
            _archiveExport.Click += async delegate { await ArchiveAsync(LeagueConversationArchiveAction.Export); };
            _archiveClear.Click += async delegate { await ArchiveAsync(LeagueConversationArchiveAction.Clear); };
            _archiveClearMatches.Click += async delegate { await ArchiveAsync(LeagueConversationArchiveAction.ClearMatches); };
            _archiveQuery.TextChanged += delegate { UpdateEnabled(); };
            _body.Controls.Add(_archiveSave); _body.Controls.Add(_archiveQuery); _body.Controls.Add(Row(_archiveSearch, _archiveExport));
            _body.Controls.Add(_archiveClear); _body.Controls.Add(_archiveClearMatches); _body.Controls.Add(_archiveCount); _body.Controls.Add(_archiveHistory);
            Controls.Add(_body);
            _entries.SelectedIndexChanged += delegate
            {
                if (_rendering) return;
                _message.Clear();
                _status.Text = string.Empty;
                RenderDetail(); UpdateEnabled();
            };
            _displayKeywords.TextChanged += delegate { if (!_rendering) { RenderDetail(); RenderArchive(); } };
            _message.TextChanged += delegate { UpdateEnabled(); };
            _presets.SelectedIndexChanged += delegate { UpdateEnabled(); };
            UpdateEnabled();
        }
        private static string T(string key) { return UiTextRuntime.Text(key); }
        private static Button MakeButton(string key)
        {
            return new Button { Text = T(key), AutoSize = true, MinimumSize = new Size(70, 30), FlatStyle = FlatStyle.Flat,
                BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
        }
        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            row.Controls.AddRange(controls); return row;
        }
        private int Selected { get { var row = _entries.SelectedItem as Choice; return row == null ? 0 : row.Index; } }
        internal bool CanPresentFriend => !IsDisposed && Visible && _request == null;

        internal bool PresentFriend(LeagueConversationSnapshot snapshot)
        {
            if (!CanPresentFriend || snapshot?.Friend == null) return false;
            Render(snapshot, T(UiTextKeys.LeagueFriendChatOpened));
            _message.Clear();
            _message.Focus();
            return true;
        }
        private void UpdateEnabled()
        {
            var idle = _request == null;
            var row = _snapshot?.At(Selected);
            _refresh.Enabled = idle; _entries.Enabled = idle && _entries.Items.Count > 0;
            _view.Enabled = idle && row != null;
            _displayKeywords.Enabled = idle && (_archiveView?.Rows.Length > 0 ||
                row != null && row.Id == _snapshot.SelectedId && _snapshot.Messages?.Count > 0);
            _activate.Enabled = idle && row != null && _snapshot.Allows(LeagueConversationAction.Activate, row.Id);
            _deactivate.Enabled = idle && row != null && _snapshot.Allows(LeagueConversationAction.Deactivate, row.Id);
            _message.Enabled = _presets.Enabled = idle && row != null && _snapshot.Allows(LeagueConversationAction.Send, row.Id);
            _usePreset.Enabled = _presets.Enabled && _presets.SelectedIndex >= 0;
            _send.Enabled = _message.Enabled && LeagueQuickMessagePresets.NormalizeMessage(_message.Text).Length > 0;
            _archiveQuery.Enabled = idle && LeagueConversationArchive.Supports(LeagueQueueHistory.Platform(_snapshot?.Owner), _snapshot?.Self);
            _archiveSearch.Enabled = _archiveQuery.Enabled && LeagueConversationArchive.ValidQuery(_archiveQuery.Text);
            _archiveSave.Enabled = _archiveSearch.Enabled && row != null && row.Id == _snapshot.SelectedId && _snapshot.Messages?.Count > 0;
            _archiveExport.Enabled = _archiveSearch.Enabled && _archiveView?.Matched > 0 && _archiveView.Query == _archiveQuery.Text.Trim();
            _archiveClear.Enabled = _archiveQuery.Enabled;
            _archiveClearMatches.Enabled = _archiveSearch.Enabled && _archiveView?.DeleteStamp != null &&
                _archiveView.Query == _archiveQuery.Text.Trim();
        }
        private void RenderDetail()
        {
            _history.Clear(); _members.Text = string.Empty;
            var row = _snapshot?.At(Selected);
            if (row == null || _snapshot.SelectedId != row.Id) return;
            if (_snapshot.Members != null)
                _members.Text = T(UiTextKeys.LeagueConversationMembers) + " · " + string.Join("、", _snapshot.Members
                    .Select(x => string.IsNullOrWhiteSpace(x.Name) ? T(UiTextKeys.LeagueConversationUnknownMember) : x.Name));
            if (_snapshot.Messages == null) _history.Text = T(UiTextKeys.LeagueConversationHistoryUnknown);
            else if (_snapshot.Messages.Count == 0) _history.Text = T(UiTextKeys.LeagueConversationHistoryEmpty);
            else
            {
                var keywords = LeagueConversationSnapshot.DisplayKeywords(_displayKeywords.Text);
                var lines = new List<string>();
                var hidden = 0;
                if (_snapshot.Messages.Count > 80) lines.Add(T(UiTextKeys.LeagueConversationHistoryLimit));
                foreach (var message in _snapshot.VisibleMessages())
                {
                    var body = LeagueConversationService.DisplayBody(message.Body);
                    if (LeagueConversationSnapshot.HidesDisplayBody(body, keywords)) { hidden++; continue; }
                    lines.Add((message.Time.HasValue ? message.Time.Value.ToLocalTime().ToString("HH:mm") + " " : "") +
                        _snapshot.SenderLabel(message) + ": " + body);
                }
                if (hidden > 0) lines.Add(LeagueQueueText.Format(UiTextKeys.LeagueConversationHiddenCount, hidden));
                _history.Lines = lines.ToArray();
            }
        }
        private void Render(LeagueConversationSnapshot snapshot, string status)
        {
            var previous = _snapshot;
            var previousId = previous?.At(Selected)?.Id;
            var preserveDraft = previous != null && previous.SameOwner(snapshot) &&
                previousId != null && snapshot.SelectedId == previousId;
            _rendering = true;
            if (previous?.SameOwner(snapshot) != true)
            {
                ResetArchive();
                _displayKeywords.Clear();
            }
            _snapshot = snapshot; _body.Visible = true;
            if (!preserveDraft) _message.Clear();
            _entries.Items.Clear(); _presets.Items.Clear();
            _active.Text = snapshot == null ? T(UiTextKeys.LeagueSocialUnavailable) : snapshot.ActiveLabel;
            if (snapshot != null)
            {
                for (var i = 0; i < snapshot.Entries.Count; i++)
                    _entries.Items.Add(new Choice { Index = i + 1, Label = snapshot.Entries[i].Label });
                var preferred = snapshot.IndexOf(snapshot.SelectedId ?? snapshot.ActiveId);
                if (_entries.Items.Count > 0) _entries.SelectedIndex = preferred > 0 ? preferred - 1 : 0;
                foreach (var text in LeagueQuickMessagePresets.Parse(_module.QuickMessagePresetsJson).Where(x => x.Length > 0))
                    _presets.Items.Add(text);
                if (_presets.Items.Count > 0) _presets.SelectedIndex = 0;
            }
            _rendering = false;
            _status.Text = status ?? string.Empty;
            RenderDetail(); UpdateEnabled();
        }
        private async Task ExecuteAsync(LeagueConversationAction? action)
        {
            if (IsDisposed || !Visible || _request != null) return;
            var index = Selected; var expected = _snapshot;
            var message = LeagueQuickMessagePresets.NormalizeMessage(_message.Text);
            var source = new CancellationTokenSource(); _request = source;
            _body.Visible = true; _status.Text = T(UiTextKeys.LeagueSocialLoading); UpdateEnabled();
            try
            {
                if (action.HasValue)
                {
                    var result = await _module.ApplyConversationAsync(expected, action.Value, index, message, source.Token);
                    if (Current(source))
                    {
                        if (action == LeagueConversationAction.Send && result.State == "observed") _message.Clear();
                        Render(result.Snapshot, LeagueConversationService.Status(result.State));
                    }
                }
                else
                {
                    var snapshot = await _module.ReadConversationsAsync(source.Token);
                    if (Current(source)) Render(snapshot, null);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (Current(source)) Render(null, T(UiTextKeys.LeagueSocialUnavailable)); }
            finally
            {
                if (ReferenceEquals(_request, source)) { _request = null; if (!IsDisposed) UpdateEnabled(); }
                source.Dispose();
            }
        }
        private bool Current(CancellationTokenSource source)
        {
            return !IsDisposed && Visible && ReferenceEquals(_request, source) && !source.IsCancellationRequested;
        }
        internal static string ChooseArchiveExport(IWin32Window owner)
        {
            using (var dialog = new SaveFileDialog { Title = T(UiTextKeys.LeagueArchiveExport),
                FileName = "GGman-chat-history.json", DefaultExt = "json", AddExtension = true,
                Filter = T(UiTextKeys.LeagueArchiveExportFilter), OverwritePrompt = true, RestoreDirectory = true })
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
        }
        internal static bool ConfirmClearMatches(IWin32Window owner, LeagueConversationArchive.View view)
        {
            return owner != null && view?.DeleteStamp != null && view.Matched > 0 &&
                MessageBox.Show(owner, LeagueQueueText.Format(UiTextKeys.LeagueArchiveClearMatchesPrompt, view.Matched),
                    T(UiTextKeys.LeagueArchiveClearMatches), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private async Task ArchiveAsync(LeagueConversationArchiveAction action)
        {
            if (IsDisposed || !Visible || _request != null || _snapshot == null) return;
            var expected = _snapshot;
            var query = _archiveQuery.Text;
            var index = action == LeagueConversationArchiveAction.Save ? Selected : 0;
            string file = null, deleteStamp = null;
            if (action == LeagueConversationArchiveAction.ClearMatches)
            {
                var preview = _archiveView;
                if (preview?.Query != query.Trim() || !ConfirmClearMatches(FindForm(), preview) ||
                    !ReferenceEquals(preview, _archiveView) || _archiveQuery.Text != query) return;
                deleteStamp = preview.DeleteStamp;
            }
            else if (action == LeagueConversationArchiveAction.Export)
            {
                file = ChooseArchiveExport(FindForm());
                if (file == null) return;
            }
            else if (action == LeagueConversationArchiveAction.Clear &&
                MessageBox.Show(FindForm(), T(UiTextKeys.LeagueArchiveClearPrompt), T(UiTextKeys.LeagueArchiveClear),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (IsDisposed || !Visible || !ReferenceEquals(expected, _snapshot) || _request != null) return;
            var source = new CancellationTokenSource(); _request = source;
            _status.Text = T(UiTextKeys.LeagueSocialLoading); UpdateEnabled();
            try
            {
                var result = await _module.ArchiveConversationsAsync(expected, action, index, query, file, source.Token, deleteStamp);
                if (!Current(source)) return;
                Render(result.Snapshot, LeagueConversationService.Status(result.State));
                _archiveView = result.Archive;
                RenderArchive();
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (Current(source)) Render(null, T(UiTextKeys.LeagueArchiveFailed)); }
            finally
            {
                if (ReferenceEquals(_request, source)) { _request = null; if (!IsDisposed) UpdateEnabled(); }
                source.Dispose();
            }
        }
        private void RenderArchive()
        {
            _archiveHistory.Visible = _archiveView != null;
            if (_archiveView == null) { _archiveCount.Text = string.Empty; _archiveHistory.Clear(); return; }
            var keywords = LeagueConversationSnapshot.DisplayKeywords(_displayKeywords.Text);
            var lines = new List<string>();
            var hidden = 0;
            foreach (var row in _archiveView.Rows)
            {
                var body = LeagueConversationService.DisplayBody(row.Body);
                if (LeagueConversationSnapshot.HidesDisplayBody(body, keywords)) { hidden++; continue; }
                lines.Add((row.Timestamp ?? "") + " " + row.Conversation + " · " + row.Sender + ": " + body +
                    (row.ObservedChange == null ? string.Empty : " · " + T(UiTextKeys.LeagueArchiveObservedChange)));
            }
            _archiveCount.Text = LeagueQueueText.Format(UiTextKeys.LeagueArchiveResults,
                _archiveView.Count, _archiveView.Matched, lines.Count);
            if (hidden > 0) lines.Add(LeagueQueueText.Format(UiTextKeys.LeagueConversationHiddenCount, hidden));
            var notLoaded = _archiveView.Matched - _archiveView.Rows.Length;
            if (notLoaded > 0) lines.Add(LeagueQueueText.Format(UiTextKeys.LeagueArchiveMoreMatches, notLoaded));
            _archiveHistory.Lines = lines.ToArray();
        }
        private void ResetArchive()
        {
            _archiveView = null;
            _archiveQuery.Clear();
            _archiveCount.Text = string.Empty;
            _archiveHistory.Clear(); _archiveHistory.Visible = false;
        }
        internal void CancelConversation()
        {
            var prior = _request; _request = null; if (prior != null) prior.Cancel();
            _snapshot = null;
            if (!IsDisposed)
            {
                _entries.Items.Clear(); _presets.Items.Clear(); _history.Clear(); _message.Clear(); _displayKeywords.Clear();
                ResetArchive();
                _active.Text = _members.Text = _status.Text = string.Empty; _body.Visible = false; UpdateEnabled();
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) CancelConversation();
            base.Dispose(disposing);
        }
    }
}
