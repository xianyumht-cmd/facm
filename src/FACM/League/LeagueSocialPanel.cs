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
        private readonly FlowLayoutPanel _body;
        private readonly ComboBox _target, _group;
        private readonly TextBox _text;
        private readonly Label _status;
        private readonly Button _refresh;
        private readonly System.Collections.Generic.Dictionary<LeagueSocialAction, Button> _actions =
            new System.Collections.Generic.Dictionary<LeagueSocialAction, Button>();
        private CancellationTokenSource _request;
        private LeagueSocialSnapshot _snapshot;

        internal LeagueSocialPanel(LeagueEfficiencyModule module)
        {
            _module = module;
            Dock = DockStyle.Top; AutoSize = true; WrapContents = false; FlowDirection = FlowDirection.TopDown;
            BackColor = FacmDesignSystem.Canvas; Padding = new Padding(4, 8, 4, 8);
            _refresh = ButtonFor(UiTextRuntime.Text(UiTextKeys.LeagueSocialManage));
            _refresh.Click += async delegate { await ExecuteAsync(null); };
            Controls.Add(_refresh);
            _body = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, Visible = false };
            _target = new ComboBox { Width = 260, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialTarget) };
            _group = new ComboBox { Width = 160, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialGroup) };
            _text = new TextBox { Width = 260, MaxLength = 128, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueSocialInput) };
            _status = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted };
            _body.Controls.Add(_target); _body.Controls.Add(_group); _body.Controls.Add(_text);
            AddRow(new[] { LeagueSocialAction.Request, LeagueSocialAction.Accept, LeagueSocialAction.Reject, LeagueSocialAction.Cancel });
            AddRow(new[] { LeagueSocialAction.CreateGroup, LeagueSocialAction.RenameGroup, LeagueSocialAction.RemoveGroup });
            AddRow(new[] { LeagueSocialAction.ToggleGroup });
            AddRow(new[] { LeagueSocialAction.MoveFriend, LeagueSocialAction.SetNote, LeagueSocialAction.RemoveFriend });
            AddRow(new[] { LeagueSocialAction.FriendPresenceOn, LeagueSocialAction.FriendPresenceOff });
            AddRow(new[] { LeagueSocialAction.Block, LeagueSocialAction.Unblock });
            _body.Controls.Add(_status); Controls.Add(_body);
            _target.SelectedIndexChanged += delegate
            {
                var row = _snapshot?.At(Selected(_target, 0));
                _group.SelectedIndex = -1;
                if (row != null && row.Kind == "friend")
                {
                    _text.Text = row.Note ?? string.Empty;
                    for (var i = 0; i < _group.Items.Count; i++)
                        if (((Choice)_group.Items[i]).Index == row.Group) _group.SelectedIndex = i;
                }
                else _text.Clear();
                UpdateEnabled();
            };
            _group.SelectedIndexChanged += delegate { UpdateEnabled(); };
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
                case LeagueSocialAction.ToggleGroup: return UiTextRuntime.Text(UiTextKeys.LeagueSocialToggleGroup);
                case LeagueSocialAction.MoveFriend: return UiTextRuntime.Text(UiTextKeys.LeagueSocialMove);
                case LeagueSocialAction.SetNote: return UiTextRuntime.Text(UiTextKeys.LeagueSocialNote);
                case LeagueSocialAction.RemoveFriend: return UiTextRuntime.Text(UiTextKeys.LeagueSocialRemove);
                case LeagueSocialAction.Block: return UiTextRuntime.Text(UiTextKeys.LeagueSocialBlock);
                case LeagueSocialAction.Unblock: return UiTextRuntime.Text(UiTextKeys.LeagueSocialUnblock);
                case LeagueSocialAction.FriendPresenceOn: return UiTextRuntime.Text(UiTextKeys.LeagueFriendPresenceEnable);
                case LeagueSocialAction.FriendPresenceOff: return UiTextRuntime.Text(UiTextKeys.LeagueFriendPresenceDisable);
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
            if (LeagueSocialManagementService.IsPresenceAction(action)) return string.Empty;
            return action == LeagueSocialAction.SetNote ? _text.Text : _text.Text.Trim();
        }
        private void UpdateEnabled()
        {
            var idle = _request == null;
            _refresh.Enabled = idle;
            _target.Enabled = _group.Enabled = _text.Enabled = idle && _snapshot != null;
            foreach (var action in _actions)
            {
                string method, path, body;
                var index = Selected(_target, 0);
                action.Value.Enabled = idle && (LeagueSocialManagementService.IsPresenceAction(action.Key)
                    ? LeagueSocialManagementService.CanSetPresence(_snapshot?.At(index), action.Key)
                    : LeagueSocialManagementService.TryBuild(_snapshot, action.Key, index,
                        Selected(_group, -1), InputFor(action.Key), out method, out path, out body));
            }
        }
        private void Render(LeagueSocialSnapshot snapshot, string status, int selected = 0)
        {
            _snapshot = snapshot; _body.Visible = true;
            _target.Items.Clear(); _group.Items.Clear();
            if (snapshot != null)
            {
                var index = 0;
                foreach (var row in snapshot.Rows) _target.Items.Add(new Choice { Index = ++index, Label = row.Label });
                foreach (var row in snapshot.SelectableGroups())
                    _group.Items.Add(new Choice { Index = row.Group.Value, Label = row.Name });
            }
            _group.SelectedIndex = -1;
            if (_target.Items.Count > 0) _target.SelectedIndex = selected > 0 && selected <= _target.Items.Count ? selected - 1 : 0;
            _status.Text = status ?? (snapshot == null ? UiTextRuntime.Text(UiTextKeys.LeagueSocialUnavailable) :
                "好友 " + (snapshot.Friends == null ? "—" : snapshot.Friends.Count.ToString()) +
                " · 请求 " + (snapshot.Requests == null ? "—" : snapshot.Requests.Count.ToString()) +
                " · 屏蔽 " + (snapshot.Blocked == null ? "—" : snapshot.Blocked.Count.ToString()));
            UpdateEnabled();
        }
        private async Task ExecuteAsync(LeagueSocialAction? action)
        {
            if (IsDisposed || !Visible || _request != null) return;
            var source = new CancellationTokenSource(); _request = source;
            _body.Visible = true; _status.Text = UiTextRuntime.Text(UiTextKeys.LeagueSocialLoading); UpdateEnabled();
            try
            {
                if (action.HasValue)
                {
                    var index = Selected(_target, 0);
                    var presenceAction = LeagueSocialManagementService.IsPresenceAction(action.Value);
                    var selected = presenceAction ? _snapshot?.At(index) : null;
                    var result = await _module.ApplySocialAsync(_snapshot, action.Value, index,
                        presenceAction ? -1 : Selected(_group, -1), InputFor(action.Value), source.Token);
                    if (Current(source))
                    {
                        var selectedIndex = selected == null ? 0 : result.Snapshot?.Friends?.FindIndex(row =>
                            row.Id == selected.Id && row.Puuid == selected.Puuid) + 1 ?? 0;
                        _text.Clear(); Render(result.Snapshot, LeagueSocialManagementService.Status(result.State), selectedIndex);
                    }
                }
                else
                {
                    var snapshot = await _module.ReadSocialAsync(source.Token);
                    if (Current(source)) Render(snapshot, null);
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
            if (!IsDisposed) { _text.Clear(); _target.Items.Clear(); _group.Items.Clear(); _body.Visible = false; UpdateEnabled(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) CancelSocial();
            base.Dispose(disposing);
        }
    }
}
