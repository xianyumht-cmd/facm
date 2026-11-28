using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.Theming;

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
            _refresh = ButtonFor("社交管理");
            _refresh.Click += async delegate { await ExecuteAsync(null); };
            Controls.Add(_refresh);
            _body = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, Visible = false };
            _target = new ComboBox { Width = 260, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "社交对象" };
            _group = new ComboBox { Width = 160, DisplayMember = "Label", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "目标分组" };
            _text = new TextBox { Width = 260, MaxLength = 128, AccessibleName = "好友名称、备注或分组名称" };
            _status = new Label { AutoSize = true, ForeColor = FacmDesignSystem.TextMuted };
            _body.Controls.Add(_target); _body.Controls.Add(_group); _body.Controls.Add(_text);
            AddRow(new[] { LeagueSocialAction.Request, LeagueSocialAction.Accept, LeagueSocialAction.Reject, LeagueSocialAction.Cancel });
            AddRow(new[] { LeagueSocialAction.CreateGroup, LeagueSocialAction.RenameGroup, LeagueSocialAction.RemoveGroup });
            AddRow(new[] { LeagueSocialAction.MoveFriend, LeagueSocialAction.SetNote, LeagueSocialAction.RemoveFriend });
            AddRow(new[] { LeagueSocialAction.Block, LeagueSocialAction.Unblock });
            _body.Controls.Add(_status); Controls.Add(_body);
            _target.SelectedIndexChanged += delegate { UpdateEnabled(); };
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
                case LeagueSocialAction.Request: return "添加好友";
                case LeagueSocialAction.Accept: return "接受请求";
                case LeagueSocialAction.Reject: return "拒绝请求";
                case LeagueSocialAction.Cancel: return "取消请求";
                case LeagueSocialAction.CreateGroup: return "新建分组";
                case LeagueSocialAction.RenameGroup: return "重命名分组";
                case LeagueSocialAction.RemoveGroup: return "删除空分组";
                case LeagueSocialAction.MoveFriend: return "移动好友";
                case LeagueSocialAction.SetNote: return "保存备注";
                case LeagueSocialAction.RemoveFriend: return "删除好友";
                case LeagueSocialAction.Block: return "屏蔽玩家";
                case LeagueSocialAction.Unblock: return "解除屏蔽";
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
        private void UpdateEnabled()
        {
            var idle = _request == null;
            _refresh.Enabled = idle;
            _target.Enabled = _group.Enabled = _text.Enabled = idle && _snapshot != null;
            foreach (var action in _actions)
            {
                string method, path, body;
                action.Value.Enabled = idle && LeagueSocialManagementService.TryBuild(_snapshot, action.Key,
                    Selected(_target, 0), Selected(_group, -1), _text.Text.Trim(), out method, out path, out body);
            }
        }
        private void Render(LeagueSocialSnapshot snapshot, string status)
        {
            _snapshot = snapshot; _body.Visible = true;
            _target.Items.Clear(); _group.Items.Clear();
            if (snapshot != null)
            {
                var index = 0;
                foreach (var row in snapshot.Rows) _target.Items.Add(new Choice { Index = ++index, Label = row.Label });
                if (snapshot.Groups != null)
                    foreach (var row in snapshot.Groups.Where(x => x.Meta == false && x.Group.HasValue))
                        _group.Items.Add(new Choice { Index = row.Group.Value, Label = row.Name });
            }
            if (_target.Items.Count > 0) _target.SelectedIndex = 0;
            if (_group.Items.Count > 0) _group.SelectedIndex = 0;
            _status.Text = status ?? (snapshot == null ? "社交状态不可用" :
                "好友 " + (snapshot.Friends == null ? "—" : snapshot.Friends.Count.ToString()) +
                " · 请求 " + (snapshot.Requests == null ? "—" : snapshot.Requests.Count.ToString()) +
                " · 屏蔽 " + (snapshot.Blocked == null ? "—" : snapshot.Blocked.Count.ToString()));
            UpdateEnabled();
        }
        private async Task ExecuteAsync(LeagueSocialAction? action)
        {
            if (IsDisposed || !Visible || _request != null) return;
            var source = new CancellationTokenSource(); _request = source;
            _body.Visible = true; _status.Text = "读取中…"; UpdateEnabled();
            try
            {
                if (action.HasValue)
                {
                    var result = await _module.ApplySocialAsync(_snapshot, action.Value, Selected(_target, 0),
                        Selected(_group, -1), _text.Text.Trim(), source.Token);
                    if (Current(source)) { _text.Clear(); Render(result.Snapshot, LeagueSocialManagementService.Status(result.State)); }
                }
                else
                {
                    var snapshot = await _module.ReadSocialAsync(source.Token);
                    if (Current(source)) Render(snapshot, null);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (Current(source)) Render(null, "社交状态不可用"); }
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
