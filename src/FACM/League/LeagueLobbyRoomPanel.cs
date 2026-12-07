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
    internal sealed class LeagueLobbyRoomPanel : FlowLayoutPanel
    {
        private sealed class Option
        {
            internal long Id;
            public string Label { get; set; }
        }

        private readonly LeagueEfficiencyModule _module;
        private readonly UiTextCatalog _ui;
        private readonly Button _refresh, _queue, _leave, _kick, _promote;
        private readonly ComboBox _queues, _members, _firstRole, _secondRole;
        private readonly Button _positions, _spectator, _grant, _revoke, _customCreate, _customStart, _customQueueCreate;
        private readonly ComboBox _customQueues, _customSize, _customPolicy;
        private readonly TextBox _customName, _customPassword;
        private readonly ComboBox _listedRooms;
        private readonly Button _joinListed, _joinLocked;
        private readonly Label _listedStatus;
        private readonly ComboBox _friends, _bots, _botChoice, _botTeam, _botRole;
        private readonly Button _changeBotRole, _inviteRecent, _switchBlue, _switchRed;
        private readonly ComboBox _recentInvitees;
        private readonly Button _joinFriend, _inviteFriend, _addBot, _editBot, _removeBot;
        private readonly Label _status, _description;
        private readonly FlowLayoutPanel _controls;
        private CancellationTokenSource _request;
        private LeagueLobbyRoomSnapshot _snapshot;

        internal LeagueLobbyRoomPanel(LeagueEfficiencyModule module, UiTextCatalog ui)
        {
            _module = module ?? throw new ArgumentNullException(nameof(module));
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;
            FlowDirection = FlowDirection.TopDown;
            WrapContents = false;
            Padding = new Padding(4, 8, 4, 8);
            BackColor = FacmDesignSystem.Canvas;
            _refresh = MakeButton(T(LeagueEfficiencyUiTextKeys.RoomManage));
            _refresh.Click += async delegate { await ExecuteAsync(null, 0); };
            Controls.Add(_refresh);
            _controls = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, Visible = false, Margin = Padding.Empty };
            _description = new Label { AutoSize = true, ForeColor = FacmDesignSystem.Text, Margin = new Padding(4, 4, 4, 4) };
            _status = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted, Margin = new Padding(4, 4, 4, 4) };
            _queues = MakeCombo();
            _members = MakeCombo();
            _firstRole = MakeCombo();
            _secondRole = MakeCombo();
            _firstRole.Width = _secondRole.Width = 88;
            _firstRole.AccessibleName = "首选位置";
            _secondRole.AccessibleName = "次选位置";
            for (var role = 0; role <= 6; role++)
            {
                _firstRole.Items.Add(new Option { Id = role, Label = LeagueLobbyRoomText.RoleLabel(role) });
                _secondRole.Items.Add(new Option { Id = role, Label = LeagueLobbyRoomText.RoleLabel(role) });
            }
            _positions = MakeButton("设置位置");
            _spectator = MakeButton("进入观战位");
            _switchBlue = MakeButton(UiTextRuntime.Text(UiTextKeys.LeagueRoomSwitchBlue));
            _switchRed = MakeButton(UiTextRuntime.Text(UiTextKeys.LeagueRoomSwitchRed));
            _switchBlue.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.SwitchCustomTeam, 100); };
            _switchRed.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.SwitchCustomTeam, 200); };
            _grant = MakeButton("授予邀请权限");
            _revoke = MakeButton("撤销邀请权限");
            _positions.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.Positions, Selected(_firstRole) * 10 + Selected(_secondRole)); };
            _spectator.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.Spectator, 0); };
            _grant.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.GrantInvite, Selected(_members)); };
            _revoke.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.RevokeInvite, Selected(_members)); };
            _queue = MakeButton(T(LeagueEfficiencyUiTextKeys.RoomQueue));
            _leave = MakeButton(T(LeagueEfficiencyUiTextKeys.RoomLeave));
            _kick = MakeButton(T(LeagueEfficiencyUiTextKeys.RoomKick));
            _promote = MakeButton(T(LeagueEfficiencyUiTextKeys.RoomPromote));
            _queue.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.Queue, Selected(_queues)); };
            _leave.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.Leave, 0); };
            _kick.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.Kick, Selected(_members)); };
            _promote.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.Promote, Selected(_members)); };
            _controls.Controls.Add(_description);
            _controls.Controls.Add(MakeRow(_queues, _queue, _leave));
            _customCreate = MakeButton("传统峡谷5v5");
            _customStart = MakeButton("开始选人");
            _customCreate.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.CustomCreate, 5); };
            _customStart.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.CustomStart, 0); };
            _controls.Controls.Add(MakeRow(_customCreate, _customStart));
            _customQueues = MakeCombo();
            _customSize = MakeCombo(); _customSize.Width = 70;
            _customPolicy = MakeCombo(); _customPolicy.Width = 105;
            for (var size = 1; size <= 5; size++)
                _customSize.Items.Add(new Option { Id = size, Label = size + "v" + size });
            for (var policy = 1; policy <= 4; policy++)
                _customPolicy.Items.Add(new Option { Id = policy, Label = LeagueLobbyRoomService.CustomPolicyLabel(policy) });
            _customSize.SelectedIndex = 4; _customPolicy.SelectedIndex = 0;
            _customName = new TextBox { Width = 145, MaxLength = 64, Text = LeagueLobbyRoomService.CustomRoomName, AccessibleName = "房间名称" };
            _customPassword = new TextBox { Width = 105, MaxLength = 32, UseSystemPasswordChar = true, AccessibleName = "房间密码（选填）" };
            _customQueueCreate = MakeButton("创建自定义");
            _customName.TextChanged += delegate { UpdateEnabled(); };
            _customPassword.TextChanged += delegate { UpdateEnabled(); };
            _controls.Controls.Add(MakeRow(_customName, _customPassword));
            _customQueueCreate.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.CustomQueue, CustomValue()); };
            foreach (var combo in new[] { _customQueues, _customSize, _customPolicy })
                combo.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _controls.Controls.Add(MakeRow(_customQueues, _customSize, _customPolicy));
            _controls.Controls.Add(_customQueueCreate);
            _listedRooms = MakeCombo();
            _listedRooms.Width = 250;
            _listedRooms.DropDownWidth = 350;
            _listedRooms.AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueRoomListedLabel);
            _listedStatus = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted };
            _controls.Controls.Add(_listedStatus);
            _joinListed = MakeButton(UiTextRuntime.Text(UiTextKeys.LeagueRoomListedJoin));
            _joinListed.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.JoinListedRoom, Selected(_listedRooms)); };
            _listedRooms.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _joinLocked = MakeButton(UiTextRuntime.Text(UiTextKeys.LeagueRoomJoinLocked));
            _joinLocked.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.JoinLockedListedRoom, Selected(_listedRooms)); };
            _controls.Controls.Add(MakeRow(_listedRooms));
            _controls.Controls.Add(MakeRow(_joinListed, _joinLocked));
            _controls.Controls.Add(MakeRow(_members, _kick, _promote));
            _controls.Controls.Add(MakeRow(_grant, _revoke));
            _controls.Controls.Add(MakeRow(_firstRole, _secondRole, _positions));
            _controls.Controls.Add(MakeRow(_spectator, _switchBlue, _switchRed));
            _members.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _firstRole.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _secondRole.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _friends = MakeCombo();
            _bots = MakeCombo();
            _botChoice = MakeCombo();
            _botTeam = MakeCombo();
            _botRole = MakeCombo();
            _botRole.Width = 100;
            _botRole.AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueRoomBotRole);
            for (var role = 1; role <= 5; role++)
                _botRole.Items.Add(new Option { Id = role, Label = LeagueLobbyRoomText.RoleLabel(role) });
            _changeBotRole = MakeButton(UiTextRuntime.Text(UiTextKeys.LeagueRoomChangeBotRole));
            _changeBotRole.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.BotPosition, Selected(_bots) * 10 + Selected(_botRole)); };
            _botTeam.Width = 78;
            _botTeam.Items.Add(new Option { Id = 1, Label = "蓝队" });
            _botTeam.Items.Add(new Option { Id = 2, Label = "红队" });
            _botTeam.SelectedIndex = 0;
            _joinFriend = MakeButton("加入好友队伍");
            _inviteFriend = MakeButton("邀请好友");
            _addBot = MakeButton("添加人机");
            _editBot = MakeButton("修改人机");
            _removeBot = MakeButton("移除人机");
            _joinFriend.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.JoinFriend, Selected(_friends)); };
            _inviteFriend.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.InviteFriend, Selected(_friends)); };
            _addBot.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.BotAdd, BotValue(false)); };
            _editBot.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.BotEdit, BotValue(true)); };
            _removeBot.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.BotRemove, Selected(_bots)); };
            _controls.Controls.Add(MakeRow(_friends, _joinFriend, _inviteFriend));
            _recentInvitees = MakeCombo();
            _recentInvitees.AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueRoomRecentPlayers);
            _recentInvitees.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _inviteRecent = MakeButton(UiTextRuntime.Text(UiTextKeys.LeagueRoomInviteRecent));
            _inviteRecent.Click += async delegate { await ExecuteAsync(LeagueLobbyRoomAction.InviteRecent, Selected(_recentInvitees)); };
            _controls.Controls.Add(MakeRow(_recentInvitees, _inviteRecent));
            _controls.Controls.Add(MakeRow(_botChoice, _botTeam, _addBot));
            _controls.Controls.Add(MakeRow(_bots, _editBot, _removeBot));
            _controls.Controls.Add(MakeRow(_botRole, _changeBotRole));
            foreach (var combo in new[] { _friends, _bots, _botChoice, _botTeam, _botRole })
                combo.SelectedIndexChanged += delegate { UpdateEnabled(); };
            _controls.Controls.Add(_status);
            Controls.Add(_controls);
            UpdateEnabled();
        }

        private static Button MakeButton(string text)
        {
            return new Button { Text = text, AutoSize = true, MinimumSize = new Size(76, 30),
                FlatStyle = FlatStyle.Flat, BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
        }

        private static ComboBox MakeCombo()
        {
            return new ComboBox { Width = 145, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = FacmDesignSystem.CanvasRaised, ForeColor = FacmDesignSystem.Text };
        }

        private static FlowLayoutPanel MakeRow(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Margin = Padding.Empty };
            row.Controls.AddRange(controls);
            return row;
        }

        private static long Selected(ComboBox combo)
        {
            var option = combo.SelectedItem as Option;
            return option == null ? 0 : option.Id;
        }

        private long BotValue(bool edit)
        {
            return (edit ? Selected(_bots) * 1000000L : 0) + Selected(_botChoice) + Selected(_botTeam) * 10;
        }

        private LeagueLobbyCustomOptions CustomOptions() { return new LeagueLobbyCustomOptions { Name = _customName.Text, Password = _customPassword.Text }; }

        private long CustomValue() { return Selected(_customQueues) * 100 + Selected(_customSize) * 10 + Selected(_customPolicy); }

        private void UpdateEnabled()
        {
            var idle = _request == null;
            _refresh.Enabled = idle;
            _listedRooms.Enabled = idle && _listedRooms.Items.Count > 0;
            _joinListed.Enabled = idle && _snapshot?.CanJoinListedRoom(Selected(_listedRooms)) == true;
            _joinLocked.Enabled = idle && _snapshot?.CanJoinListedRoom(Selected(_listedRooms), true) == true;
            _queues.Enabled = _queue.Enabled = idle && _snapshot != null && _snapshot.CanQueue;
            _leave.Enabled = idle && _snapshot != null && _snapshot.CanLeave;
            var canCreate = idle && _snapshot != null && (_snapshot.CanCreateCustom || _snapshot.CanCreateCustomQueue);
            _customName.Enabled = _customPassword.Enabled = canCreate;
            var validOptions = canCreate && CustomOptions().Valid;
            _customCreate.Enabled = validOptions && _snapshot.CanCreateCustom;
            _customStart.Enabled = idle && _snapshot != null && _snapshot.CanStartCustom;
            _customQueues.Enabled = _customSize.Enabled = _customPolicy.Enabled = idle && _snapshot != null && _snapshot.CanCreateCustomQueue;
            _customQueueCreate.Enabled = validOptions && _snapshot.AllowsCustomQueue(CustomValue());
            _members.Enabled = _kick.Enabled = _promote.Enabled = idle && _snapshot != null &&
                _snapshot.CanManageMembers && _members.Items.Count > 0;
            _firstRole.Enabled = _secondRole.Enabled = idle && _snapshot != null && _snapshot.CanSetPositions;
            _positions.Enabled = idle && _snapshot != null && _snapshot.Allows(LeagueLobbyRoomAction.Positions,
                Selected(_firstRole) * 10 + Selected(_secondRole));
            _spectator.Enabled = idle && _snapshot != null && _snapshot.CanSpectate;
            _switchBlue.Enabled = idle && _snapshot?.CanSwitchCustomTeam(100) == true;
            _switchRed.Enabled = idle && _snapshot?.CanSwitchCustomTeam(200) == true;
            _grant.Enabled = idle && _snapshot != null && _snapshot.Allows(LeagueLobbyRoomAction.GrantInvite, Selected(_members));
            _revoke.Enabled = idle && _snapshot != null && _snapshot.Allows(LeagueLobbyRoomAction.RevokeInvite, Selected(_members));
            _friends.Enabled = idle && _friends.Items.Count > 0;
            _recentInvitees.Enabled = idle && _recentInvitees.Items.Count > 0;
            _inviteRecent.Enabled = idle && _snapshot?.CanInviteRecent(Selected(_recentInvitees)) == true;
            _joinFriend.Enabled = idle && _snapshot != null && _snapshot.CanJoinFriend(Selected(_friends));
            _inviteFriend.Enabled = idle && _snapshot != null && _snapshot.CanInviteFriend(Selected(_friends));
            var bots = idle && _snapshot != null && _snapshot.CanManageBots;
            _botChoice.Enabled = _botTeam.Enabled = bots && _botChoice.Items.Count > 0;
            _bots.Enabled = bots && _bots.Items.Count > 0;
            _addBot.Enabled = bots && _snapshot.AllowsBot(LeagueLobbyRoomAction.BotAdd, BotValue(false));
            _editBot.Enabled = bots && Selected(_bots) > 0 && _snapshot.AllowsBot(LeagueLobbyRoomAction.BotEdit, BotValue(true));
            _removeBot.Enabled = bots && _snapshot.AllowsBot(LeagueLobbyRoomAction.BotRemove, Selected(_bots));
            _botRole.Enabled = bots && _snapshot.IsSpectator == false && Selected(_bots) > 0;
            _changeBotRole.Enabled = _botRole.Enabled &&
                _snapshot.AllowsBot(LeagueLobbyRoomAction.BotPosition, Selected(_bots) * 10 + Selected(_botRole));
        }

        private void Render(LeagueLobbyRoomSnapshot snapshot, string status)
        {
            _snapshot = snapshot;
            _listedRooms.Items.Clear();
            _listedStatus.Text = LeagueLobbyRoomText.ListedRoomsStatus(snapshot);
            _listedStatus.Visible = _listedStatus.Text.Length > 0;
            _listedRooms.Visible = _joinListed.Visible = _joinLocked.Visible = snapshot?.ListedRooms?.Count > 0;
            if (snapshot?.ListedRooms?.Count > 0)
            {
                _listedRooms.Items.AddRange(snapshot.ListedRooms.Select((x, i) => new Option { Id = i + 1, Label = x.Label }).ToArray());
            }
            if (snapshot == null || snapshot.Phase != "None") _customPassword.Clear();
            _controls.Visible = true;
            _description.Text = snapshot == null ? T(LeagueEfficiencyUiTextKeys.RoomUnavailable) :
                snapshot.Phase == "None" ? T(LeagueEfficiencyUiTextKeys.RoomNone) :
                snapshot.QueueName + " · " + snapshot.Members.Count + " 人" +
                (snapshot.IsLeader ? " · 队长" : "") + (snapshot.IsSpectator == true ? " · 观战" : "");
            _status.Text = string.IsNullOrEmpty(status) ? LeagueLobbyRoomText.CatalogStatus(snapshot) : status;
            _members.Items.Clear();
            _queues.Items.Clear();
            _customQueues.Items.Clear();
            _friends.Items.Clear();
            _recentInvitees.Items.Clear();
            if (snapshot?.RecentInvitees != null)
                _recentInvitees.Items.AddRange(snapshot.RecentInvitees.Where(x => snapshot.CanInviteRecent(x.Id))
                    .Select(x => new Option { Id = x.Id, Label = x.Name }).ToArray());
            _bots.Items.Clear();
            _botChoice.Items.Clear();
            _firstRole.SelectedIndex = snapshot == null ? 0 : snapshot.FirstRole;
            _secondRole.SelectedIndex = snapshot == null ? 0 : snapshot.SecondRole;
            if (snapshot != null)
            {
                if (snapshot.CustomQueues != null)
                    foreach (var entry in snapshot.CustomQueues.OrderBy(x => x.Key))
                        _customQueues.Items.Add(new Option { Id = entry.Key, Label = entry.Value.Name });
                if (_customQueues.Items.Count > 0) _customQueues.SelectedIndex = 0;
                if (snapshot.QueueChoices != null)
                    foreach (var row in snapshot.QueueChoices.OrderBy(x => x.Key))
                        _queues.Items.Add(new Option { Id = row.Key, Label = row.Value });
                if (_queues.Items.Count > 0) _queues.SelectedIndex = 0;
                for (var index = 0; index < _queues.Items.Count; index++)
                    if (((Option)_queues.Items[index]).Id == snapshot.QueueId) _queues.SelectedIndex = index;
                foreach (var member in snapshot.Members)
                    if (member.Id != snapshot.SelfId)
                        _members.Items.Add(new Option { Id = member.Id, Label = member.Name });
            }
            if (_members.Items.Count > 0) _members.SelectedIndex = 0;
            if (snapshot != null)
            {
                if (snapshot.Friends != null)
                    foreach (var friend in snapshot.Friends.Where(x => snapshot.CanJoinFriend(x.Id) || snapshot.CanInviteFriend(x.Id)))
                        _friends.Items.Add(new Option { Id = friend.Id, Label = friend.Name });
                if (snapshot.BotChoices != null)
                    foreach (var bot in snapshot.BotChoices)
                        _botChoice.Items.Add(new Option { Id = bot.Value, Label = bot.Name + " · " + LeagueLobbyRoomService.DifficultyLabel(bot.Difficulty) });
                if (snapshot.Bots != null)
                    for (var i = 0; i < snapshot.Bots.Count; i++)
                    {
                        var bot = snapshot.Bots[i];
                        _bots.Items.Add(new Option { Id = i + 1, Label = (bot.Team == 100 ? "蓝队" : "红队") + " · " +
                            (string.IsNullOrWhiteSpace(bot.Name) ? "#" + bot.Champion : bot.Name) });
                    }
            }
            foreach (var combo in new[] { _friends, _bots, _botChoice })
                if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            UpdateEnabled();
        }

        internal static string PromptJoinPassword(IWin32Window owner)
        {
            if (owner == null) return null;
            using (var dialog = new Form { Text = UiTextRuntime.Text(UiTextKeys.LeagueRoomJoinLocked),
                ClientSize = new Size(320, 125), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false })
            using (var password = new TextBox { Left = 15, Top = 34, Width = 286, MaxLength = 32,
                UseSystemPasswordChar = true, AccessibleName = UiTextRuntime.Text(UiTextKeys.LeagueRoomJoinPassword) })
            {
                var label = new Label { Left = 15, Top = 12, AutoSize = true, Text = password.AccessibleName };
                var accept = new Button { Left = 126, Top = 74, Width = 80, Enabled = false,
                    Text = UiTextRuntime.Text(UiTextKeys.LeagueRoomJoinConfirm), DialogResult = DialogResult.OK };
                var cancel = new Button { Left = 220, Top = 74, Width = 80,
                    Text = UiTextRuntime.Text(UiTextKeys.LeagueRoomJoinCancel), DialogResult = DialogResult.Cancel };
                password.TextChanged += delegate { accept.Enabled = LeagueLobbyRoomService.ValidJoinPassword(password.Text); };
                dialog.Controls.AddRange(new Control[] { label, password, accept, cancel });
                dialog.AcceptButton = accept; dialog.CancelButton = cancel; dialog.ActiveControl = password;
                var result = dialog.ShowDialog(owner) == DialogResult.OK && accept.Enabled ? password.Text : null;
                password.Clear();
                return result;
            }
        }

        private async Task ExecuteAsync(LeagueLobbyRoomAction? action, long value)
        {
            if (IsDisposed || !Visible || _request != null || (action.HasValue &&
                (_snapshot == null || !_snapshot.Allows(action.Value, value)))) return;
            var expected = _snapshot;
            var options = action.HasValue && LeagueLobbyRoomService.IsCustomCreation(action.Value) ? CustomOptions() : null;
            if (options != null && !options.Valid) return;
            if (action == LeagueLobbyRoomAction.JoinLockedListedRoom)
            {
                var password = PromptJoinPassword(FindForm());
                if (password == null || IsDisposed || !Visible || _request != null || !ReferenceEquals(_snapshot, expected)) return;
                options = new LeagueLobbyCustomOptions { Password = password };
            }
            var source = new CancellationTokenSource();
            _request = source;
            _customPassword.Clear();
            _controls.Visible = true;
            _status.Text = T(LeagueEfficiencyUiTextKeys.InsightLoading);
            UpdateEnabled();
            try
            {
                if (!action.HasValue)
                {
                    var snapshot = await _module.ReadLobbyRoomAsync(source.Token);
                    if (Current(source)) Render(snapshot, null);
                }
                else
                {
                    var result = await _module.ApplyLobbyRoomAsync(expected, action.Value, value, source.Token, options);
                    if (Current(source)) Render(result.Snapshot, LeagueLobbyRoomText.Status(result.State));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                AppLog.Info("Native lobby room unavailable: " + e.GetType().Name);
                if (Current(source)) Render(null, null);
            }
            finally
            {
                if (ReferenceEquals(_request, source))
                {
                    _request = null;
                    if (!IsDisposed) UpdateEnabled();
                }
                source.Dispose();
            }
        }

        private bool Current(CancellationTokenSource source)
        {
            return !IsDisposed && Visible && ReferenceEquals(_request, source) && !source.IsCancellationRequested;
        }

        internal void ObservePhase(string phase)
        {
            if (_request == null && _snapshot != null && _snapshot.Phase != phase)
                Render(null, LeagueLobbyRoomText.Status("stale"));
        }

        internal void CancelRoom()
        {
            var previous = _request;
            _request = null;
            if (previous != null) previous.Cancel();
            _snapshot = null;
            if (!IsDisposed) { _customPassword.Clear(); _customName.Text = LeagueLobbyRoomService.CustomRoomName; _controls.Visible = false; UpdateEnabled(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) CancelRoom();
            base.Dispose(disposing);
        }

        private string T(string key) { return LeagueEfficiencyText.Get(_ui, key); }
    }
}
