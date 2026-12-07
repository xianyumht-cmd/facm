using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.Theming;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueSocialPanel : FlowLayoutPanel
    {
        private sealed class Choice
        {
            internal int Index;
            public string Label { get; set; }
        }
        private readonly LeagueEfficiencyModule _module;
        private readonly Func<bool> _canOpenChat;
        private readonly Func<LeagueConversationSnapshot, bool> _presentChat;
        private readonly FlowLayoutPanel _body;
        private readonly ComboBox _target, _group, _filter, _sort;
        private readonly TextBox _text, _search;
        private readonly CheckBox _onlineOnly;
        private readonly Label _status, _activity;
        private readonly Button _refresh;
        private readonly Button _batchAdd, _batchUnmark, _batchDelete;
        private readonly ListBox _batch;
        private readonly FlowLayoutPanel _batchPanel;
        private readonly System.Collections.Generic.Dictionary<LeagueSocialAction, Button> _actions =
            new System.Collections.Generic.Dictionary<LeagueSocialAction, Button>();
        private CancellationTokenSource _request;
        private LeagueSocialSnapshot _snapshot;
        private LeagueFriendRosterView _roster;
        private bool _populating;

        internal LeagueSocialPanel(LeagueEfficiencyModule module, Func<bool> canOpenChat, Func<LeagueConversationSnapshot, bool> presentChat)
        {
            _module = module; _canOpenChat = canOpenChat; _presentChat = presentChat;
            Dock = DockStyle.Top; AutoSize = true; WrapContents = false; FlowDirection = FlowDirection.TopDown;
            BackColor = FacmDesignSystem.Canvas; Padding = new Padding(4, 8, 4, 8);
            _refresh = ButtonFor(UiTextRuntime.Text(UiTextKeys.LeagueSocialManage));
            _refresh.Click += async delegate { await ExecuteAsync(null); };
            Controls.Add(_refresh);
            _body = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, Visible = false };
            _target = new ComboBox { Width = 260, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialTarget) };
            _filter = new ComboBox { Width = 260, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueFriendChatFilter) };
            var searchLabel = UiTextRuntime.Text(UiTextKeys.LeagueSocialSearch);
            _search = new TextBox { Width = 260, MaxLength = 128, AccessibleName = searchLabel };
            _sort = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList,
                AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialSort) };
            _sort.Items.AddRange(new object[] { UiTextRuntime.Text(UiTextKeys.LeagueSocialSortDefault),
                UiTextRuntime.Text(UiTextKeys.LeagueSocialSortName), UiTextRuntime.Text(UiTextKeys.LeagueSocialSortPresence),
                UiTextRuntime.Text(UiTextKeys.LeagueSocialSortRank),
                UiTextRuntime.Text(UiTextKeys.LeagueSocialSortObservedOnline) });
            _sort.SelectedIndex = 0;
            _onlineOnly = new CheckBox { AutoSize = true, ForeColor = FacmDesignSystem.Text, Text = UiTextRuntime.Text(UiTextKeys.LeagueSocialOnlineOnly) };
            _group = new ComboBox { Width = 160, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialGroup) };
            _text = new TextBox { Width = 260, MaxLength = 128, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialInput) };
            _status = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted };
            _activity = new Label { AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = FacmDesignSystem.TextMuted };
            _body.Controls.Add(new Label { Text = searchLabel, AutoSize = true });
            _body.Controls.Add(_search); _body.Controls.Add(_sort); _body.Controls.Add(_filter); _body.Controls.Add(_onlineOnly);
            _body.Controls.Add(_target); _body.Controls.Add(_activity); _body.Controls.Add(_group); _body.Controls.Add(_text);
            AddRow(new[] { LeagueSocialAction.Request, LeagueSocialAction.Accept, LeagueSocialAction.Reject, LeagueSocialAction.Cancel });
            AddRow(new[] { LeagueSocialAction.CreateGroup, LeagueSocialAction.RenameGroup, LeagueSocialAction.RemoveGroup });
            AddRow(new[] { LeagueSocialAction.ToggleGroup, LeagueSocialAction.PrioritizeGroup });
            AddRow(new[] { LeagueSocialAction.MoveFriend, LeagueSocialAction.SetNote, LeagueSocialAction.RemoveFriend });
            _batchAdd = ButtonFor(UiTextRuntime.Text(UiTextKeys.LeagueSocialBatchAdd));
            _batchUnmark = ButtonFor(UiTextRuntime.Text(UiTextKeys.LeagueSocialBatchRemoveChoice));
            _batchDelete = ButtonFor(UiTextRuntime.Text(UiTextKeys.LeagueSocialBatchDelete));
            _batch = new ListBox { Width = 260, Height = 78, IntegralHeight = false, DisplayMember = "Label",
                AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialBatchTitle) };
            _batchPanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Visible = false };
            var batchActions = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            batchActions.Controls.Add(_batchUnmark); batchActions.Controls.Add(_batchDelete);
            _batchPanel.Controls.Add(_batch); _batchPanel.Controls.Add(batchActions);
            _body.Controls.Add(_batchAdd); _body.Controls.Add(_batchPanel);
            _batchAdd.Click += delegate
            {
                var choice = _target.SelectedItem as Choice;
                if (!_batchAdd.Enabled || choice == null) return;
                _batch.Items.Add(choice);
                _batch.SelectedIndex = _batch.Items.Count - 1;
                UpdateEnabled();
            };
            _batchUnmark.Click += delegate
            {
                if (!_batchUnmark.Enabled) return;
                _batch.Items.RemoveAt(_batch.SelectedIndex);
                UpdateEnabled();
            };
            _batchDelete.Click += async delegate { if (_batchDelete.Enabled) await ExecuteAsync(null, true); };
            _batch.SelectedIndexChanged += delegate { UpdateEnabled(); };
            AddRow(new[] { LeagueSocialAction.FriendPresenceOn, LeagueSocialAction.FriendPresenceOff });
            AddRow(new[] { LeagueSocialAction.OpenFriendChat });
            AddRow(new[] { LeagueSocialAction.Block, LeagueSocialAction.Unblock });
            _body.Controls.Add(_status); Controls.Add(_body);
            _target.SelectedIndexChanged += delegate
            {
                if (!_populating) SelectTarget();
            };
            _group.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _filter.SelectedIndexChanged += delegate
            {
                if (!_populating) PopulateTargets(0, true);
            };
            _sort.SelectedIndexChanged += delegate { RefreshTargets(); };
            _search.TextChanged += delegate { RefreshTargets(); };
            _onlineOnly.CheckedChanged += delegate { RefreshTargets(); };
            _text.TextChanged += delegate { UpdateEnabled(); };
            UpdateEnabled();
        }
        private static Button ButtonFor(string label)
        {
            return new Button { Text = label, AutoSize = true, MinimumSize = new Size(70, 30), FlatStyle = FlatStyle.Flat,
                BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
        }
        internal static string LabelFor(LeagueSocialAction action)
        {
            switch (action)
            {
                case LeagueSocialAction.Request: return UiTextRuntime.Text(UiTextKeys.LeagueSocialRequest);
                case LeagueSocialAction.Accept: return UiTextRuntime.Text(UiTextKeys.LeagueSocialAccept);
                case LeagueSocialAction.Reject: return UiTextRuntime.Text(UiTextKeys.LeagueSocialReject);
                case LeagueSocialAction.Cancel: return UiTextRuntime.Text(UiTextKeys.LeagueSocialCancel);
                case LeagueSocialAction.CreateGroup: return UiTextRuntime.Text(UiTextKeys.LeagueSocialCreateGroup);
                case LeagueSocialAction.RenameGroup: return UiTextRuntime.Text(UiTextKeys.LeagueSocialRenameGroup);
                case LeagueSocialAction.RemoveGroup: return UiTextRuntime.Text(UiTextKeys.LeagueSocialRemoveGroup);
                case LeagueSocialAction.PrioritizeGroup: return UiTextRuntime.Text(UiTextKeys.LeagueSocialPrioritizeGroup);
                case LeagueSocialAction.ToggleGroup: return UiTextRuntime.Text(UiTextKeys.LeagueSocialToggleGroup);
                case LeagueSocialAction.MoveFriend: return UiTextRuntime.Text(UiTextKeys.LeagueSocialMove);
                case LeagueSocialAction.SetNote: return UiTextRuntime.Text(UiTextKeys.LeagueSocialNote);
                case LeagueSocialAction.RemoveFriend: return UiTextRuntime.Text(UiTextKeys.LeagueSocialRemove);
                case LeagueSocialAction.Block: return UiTextRuntime.Text(UiTextKeys.LeagueSocialBlock);
                case LeagueSocialAction.Unblock: return UiTextRuntime.Text(UiTextKeys.LeagueSocialUnblock);
                case LeagueSocialAction.FriendPresenceOn: return UiTextRuntime.Text(UiTextKeys.LeagueFriendPresenceEnable);
                case LeagueSocialAction.FriendPresenceOff: return UiTextRuntime.Text(UiTextKeys.LeagueFriendPresenceDisable);
                case LeagueSocialAction.OpenFriendChat: return UiTextRuntime.Text(UiTextKeys.LeagueFriendChatOpen);
                default: return "";
            }
        }
        private void AddRow(LeagueSocialAction[] actions)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            foreach (var action in actions)
            {
                var captured = action;
                var button = ButtonFor(LabelFor(action));
                button.Click += async delegate { await ExecuteAsync(captured); };
                _actions.Add(action, button); row.Controls.Add(button);
            }
            _body.Controls.Add(row);
        }
        private static int Selected(ComboBox combo, int fallback)
        {
            var choice = combo.SelectedItem as Choice;
            return choice == null ? fallback : choice.Index;
        }
        private string InputFor(LeagueSocialAction action)
        {
            if (LeagueSocialManagementService.IsPresenceAction(action) || action == LeagueSocialAction.OpenFriendChat) return string.Empty;
            return action == LeagueSocialAction.SetNote ? _text.Text : _text.Text.Trim();
        }
        private void UpdateEnabled()
        {
            if (_populating) return;
            var idle = _request == null;
            _refresh.Enabled = idle;
            _target.Enabled = idle && _target.Items.Count > 0;
            _group.Enabled = _text.Enabled = idle && _snapshot != null;
            _search.Enabled = _sort.Enabled = _onlineOnly.Enabled = idle && _snapshot?.Friends != null;
            _filter.Enabled = idle && _snapshot?.Friends != null && _filter.Items.Count > 1;
            var choiceIndex = Selected(_target, 0);
            _batchAdd.Enabled = idle && _batch.Items.Count < LeagueSocialManagementService.MaximumBatchRemoval &&
                LeagueSocialManagementService.CanQueueRemoval(_snapshot, _snapshot?.At(choiceIndex)) &&
                !_batch.Items.Cast<Choice>().Any(choice => choice.Index == choiceIndex);
            _batchPanel.Visible = _batch.Items.Count > 0;
            _batch.Enabled = idle;
            _batchDelete.Enabled = idle && _batch.Items.Count > 0;
            _batchUnmark.Enabled = idle && _batch.SelectedIndex >= 0;
            foreach (var action in _actions)
            {
                string method, path, body;
                var index = choiceIndex;
                if (action.Key == LeagueSocialAction.OpenFriendChat)
                    action.Value.Enabled = idle && LeagueFriendConversation.From(_snapshot, index, Selected(_filter, -1)) != null;
                else
                    action.Value.Enabled = idle && (LeagueSocialManagementService.IsPresenceAction(action.Key)
                        ? LeagueSocialManagementService.CanSetPresence(_snapshot?.At(index), action.Key)
                        : LeagueSocialManagementService.TryBuild(_snapshot, action.Key, index,
                            Selected(_group, -1), InputFor(action.Key), out method, out path, out body));
            }
        }
        private void Render(LeagueSocialSnapshot snapshot, string status, int? selected = null)
        {
            var sameOwner = _snapshot?.SameOwner(snapshot) == true && snapshot.Friends != null;
            var previousFilter = sameOwner ? Selected(_filter, -1) : -1;
            _snapshot = snapshot; _roster = new LeagueFriendRosterView(snapshot); _body.Visible = true;
            _populating = true;
            try
            {
                if (!sameOwner) { _search.Clear(); _sort.SelectedIndex = 0; _onlineOnly.Checked = false; }
                _filter.Items.Clear(); _group.Items.Clear(); _batch.Items.Clear();
                if (snapshot != null)
                {
                    _filter.Items.Add(new Choice { Index = -1, Label = UiTextRuntime.Text(UiTextKeys.LeagueFriendChatAll) });
                    foreach (var row in snapshot.SelectableGroups())
                    {
                        _group.Items.Add(new Choice { Index = row.Group.Value, Label = row.Name });
                        _filter.Items.Add(new Choice { Index = row.Group.Value, Label = row.Name });
                    }
                    _filter.SelectedItem = _filter.Items.Cast<Choice>().FirstOrDefault(x => x.Index == previousFilter) ?? _filter.Items[0];
                }
            }
            finally { _populating = false; }
            PopulateTargets(selected.GetValueOrDefault(), !selected.HasValue && (!sameOwner ||
                string.IsNullOrWhiteSpace(_search.Text) && previousFilter < 0 && _sort.SelectedIndex == 0 && !_onlineOnly.Checked));
            _status.Text = status ?? (snapshot == null ? UiTextRuntime.Text(UiTextKeys.LeagueSocialUnavailable) :
                "好友 " + (snapshot.Friends == null ? "—" : snapshot.Friends.Count.ToString()) +
                " · 请求 " + (snapshot.Requests == null ? "—" : snapshot.Requests.Count.ToString()) +
                " · 屏蔽 " + (snapshot.Blocked == null ? "—" : snapshot.Blocked.Count.ToString()));
            UpdateEnabled();
        }
        private void RefreshTargets()
        {
            if (!_populating) PopulateTargets(Selected(_target, 0), false, true);
        }
        private void PopulateTargets(int selected, bool selectFirst, bool preserveDraft = false)
        {
            _populating = true;
            _target.BeginUpdate();
            try
            {
                _target.Items.Clear();
                if (_roster != null)
                    _target.Items.AddRange(_roster.Filter((LeagueFriendRosterSort)_sort.SelectedIndex,
                        Selected(_filter, -1), _search.Text, _onlineOnly.Checked).Select(index => new Choice
                        { Index = index, Label = _roster.At(index).RosterLabel }).ToArray());
                _target.SelectedItem = _target.Items.Cast<Choice>().FirstOrDefault(x => x.Index == selected);
                if (selectFirst && _target.SelectedIndex < 0 && _target.Items.Count > 0) _target.SelectedIndex = 0;
            }
            finally { _target.EndUpdate(); _populating = false; }
            if (preserveDraft && selected > 0 && Selected(_target, 0) == selected) UpdateEnabled();
            else SelectTarget();
        }
        private void SelectTarget()
        {
            var row = _snapshot?.At(Selected(_target, 0));
            _populating = true;
            try
            {
                _group.SelectedIndex = -1;
                _text.Text = row?.Kind == "friend" ? row.Note ?? string.Empty : string.Empty;
                if (row?.Kind == "friend")
                    for (var i = 0; i < _group.Items.Count; i++)
                        if (((Choice)_group.Items[i]).Index == row.Group) { _group.SelectedIndex = i; break; }
                _activity.Text = row?.Activity?.Describe(row.Availability) ?? (_snapshot?.Friends != null && _target.Items.Count == 0 &&
                    (!string.IsNullOrWhiteSpace(_search.Text) || Selected(_filter, -1) >= 0 || _onlineOnly.Checked)
                    ? UiTextRuntime.Text(UiTextKeys.LeagueSocialNoMatches) : string.Empty);
            }
            finally { _populating = false; }
            UpdateEnabled();
        }
        private async Task ExecuteAsync(LeagueSocialAction? action, bool removeBatch = false)
        {
            if (IsDisposed || !Visible || _request != null) return;
            if (action == LeagueSocialAction.OpenFriendChat && !_canOpenChat())
            {
                _status.Text = UiTextRuntime.Text(UiTextKeys.LeagueFriendChatBusy);
                return;
            }
            var source = new CancellationTokenSource(); _request = source;
            _body.Visible = true; _status.Text = UiTextRuntime.Text(UiTextKeys.LeagueSocialLoading); UpdateEnabled();
            try
            {
                if (removeBatch)
                {
                    var indices = _batch.Items.Cast<Choice>().Select(choice => choice.Index).ToArray();
                    var result = await _module.RemoveFriendsAsync(_snapshot, indices, source.Token);
                    if (Current(source)) Render(result.Snapshot, result.Status());
                }
                else if (action.HasValue)
                {
                    var index = Selected(_target, 0);
                    var presenceAction = LeagueSocialManagementService.IsPresenceAction(action.Value);
                    var openingChat = action == LeagueSocialAction.OpenFriendChat;
                    var selected = presenceAction || openingChat ? _snapshot?.At(index) : null;
                    var result = await _module.ApplySocialAsync(_snapshot, action.Value, index,
                        openingChat ? Selected(_filter, -1) : presenceAction ? -1 : Selected(_group, -1), InputFor(action.Value), source.Token);
                    if (Current(source))
                    {
                        int? selectedIndex = presenceAction || openingChat
                            ? LeagueFriendRosterView.ResolveSelection(_snapshot, result.Snapshot, selected) : (int?)null;
                        var status = result.Conversation != null && !_presentChat(result.Conversation)
                            ? UiTextRuntime.Text(UiTextKeys.LeagueFriendChatBusy) : LeagueSocialManagementService.Status(result.State);
                        _text.Clear(); Render(result.Snapshot, status, selectedIndex);
                    }
                }
                else
                {
                    var previous = _snapshot;
                    var selected = previous?.At(Selected(_target, 0));
                    var snapshot = await _module.ReadSocialAsync(source.Token);
                    if (Current(source)) Render(snapshot, null, selected?.Kind == "friend"
                        ? LeagueFriendRosterView.ResolveSelection(previous, snapshot, selected) : (int?)null);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (Current(source)) Render(null, UiTextRuntime.Text(UiTextKeys.LeagueSocialUnavailable)); }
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
        internal void CancelSocial()
        {
            var prior = _request; _request = null; if (prior != null) prior.Cancel();
            _snapshot = null;
            _roster = null;
            if (IsDisposed) return;
            _body.Visible = false;
            _populating = true;
            try
            {
                _text.Clear(); _search.Clear(); _sort.SelectedIndex = 0; _onlineOnly.Checked = false; _activity.Text = string.Empty;
                _target.Items.Clear(); _group.Items.Clear(); _filter.Items.Clear(); _batch.Items.Clear();
            }
            finally { _populating = false; }
            UpdateEnabled();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) CancelSocial();
            base.Dispose(disposing);
        }
    }
}
