using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueHighlightForm : Form
    {
        internal LeagueHighlightForm(LeagueHighlightCapture capture, UiTextCatalog ui)
        {
            Text = ui.Get(UiTextKeys.LeagueHighlightTitle);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(456, 340);
            MinimumSize = Size;
            ShowInTaskbar = false;
            var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                AutoScroll = true, WrapContents = false, Padding = new Padding(14) };
            var hint = new Label { Text = ui.Get(UiTextKeys.LeagueHighlightConsent), AutoSize = true, MaximumSize = new Size(410, 0) };
            layout.Controls.Add(hint);
            var choices = new[] {
                Choice(LeagueHighlightOptions.FirstBlood, UiTextKeys.LeagueHighlightFirstBlood, true, ui),
                Choice(LeagueHighlightOptions.Ace, UiTextKeys.LeagueHighlightAce, true, ui),
                Choice(LeagueHighlightOptions.Objective, UiTextKeys.LeagueHighlightObjective, true, ui),
                Choice(LeagueHighlightOptions.Multikill, UiTextKeys.LeagueHighlightMultikill, false, ui),
                Choice(LeagueHighlightOptions.Picture, UiTextKeys.LeagueHighlightPicture, true, ui),
                Choice(LeagueHighlightOptions.Clip, UiTextKeys.LeagueHighlightClip, false, ui)
            };
            layout.Controls.AddRange(choices);
            var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(420, 0), Margin = Padding.Empty };
            var arm = Button(ui.Get(UiTextKeys.LeagueHighlightArm));
            var stop = Button(ui.Get(UiTextKeys.LeagueHighlightStop));
            var folder = Button(ui.Get(UiTextKeys.LeagueHighlightFolder));
            commands.Controls.AddRange(new Control[] { arm, stop, folder });
            layout.Controls.Add(commands);
            var status = new Label { AutoSize = true, MaximumSize = new Size(410, 0) };
            layout.Controls.Add(status);
            Controls.Add(layout);
            LeagueHighlightOptions Options() => choices.Where(item => item.Checked).Aggregate((LeagueHighlightOptions)0,
                (options, item) => options | (LeagueHighlightOptions)item.Tag);
            void RefreshStatus()
            {
                var current = capture.Current;
                string key;
                switch (current.Status)
                {
                    case "starting": key = UiTextKeys.LeagueHighlightStarting; break;
                    case "armed": key = UiTextKeys.LeagueHighlightArmed; break;
                    case "stopping": key = UiTextKeys.LeagueHighlightStopping; break;
                    case "unavailable": key = UiTextKeys.LeagueHighlightUnavailable; break;
                    default: key = UiTextKeys.LeagueHighlightOff; break;
                }
                status.Text = ui.Get(key) + " · " + string.Format(ui.Get(UiTextKeys.LeagueHighlightFormatCounts),
                    current.SavedPictures, current.SavedClips, current.Skipped);
                if (current.LastSkipTextKey != null)
                    status.Text += Environment.NewLine + ui.Get(current.LastSkipTextKey);
                if (current.LastResourceSummary != null) status.Text += Environment.NewLine + current.LastResourceSummary;
                arm.Enabled = !current.Running && LeagueHighlightEvents.Valid(Options());
                stop.Enabled = current.Running && current.Status != "stopping";
                foreach (var choice in choices) choice.Enabled = !current.Running;
            }
            arm.Click += delegate { capture.Arm(Options()); RefreshStatus(); };
            stop.Click += delegate { capture.Stop(); RefreshStatus(); };
            folder.Click += delegate { capture.OpenDirectory(); };
            foreach (var choice in choices) choice.CheckedChanged += delegate { RefreshStatus(); };
            void QueueRefresh()
            {
                if (!IsHandleCreated || IsDisposed) return;
                try { BeginInvoke(new Action(() => { if (!IsDisposed && !Disposing) RefreshStatus(); })); }
                catch (InvalidOperationException) { }
            }
            Shown += delegate { capture.StateChanged += QueueRefresh; RefreshStatus(); };
            FormClosed += delegate { capture.StateChanged -= QueueRefresh; };
            Disposed += delegate { capture.StateChanged -= QueueRefresh; };
            RefreshStatus();
        }

        private static CheckBox Choice(LeagueHighlightOptions option, string key, bool selected, UiTextCatalog ui) =>
            new CheckBox { Text = ui.Get(key), Tag = option, Checked = selected, AutoSize = true };

        private static Button Button(string label) => new Button { Text = label, AutoSize = true };
    }
}
