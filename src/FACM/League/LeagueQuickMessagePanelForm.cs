using System;
using System.Drawing;
using System.Windows.Forms;
using FACM.Theming;

namespace FACM.League
{
    internal sealed partial class LeagueQuickMessagePanelForm : Form
    {
        internal const int PanelStyles = 0x08000000 | 0x80 | 0x08;
#if !GLASS_WORKBENCH_PREVIEW
        internal bool Ready { get { return true; } }
        private readonly Label[] _rows = new Label[LeagueQuickMessagePanelPresets.SlotCount];
#endif
        internal event Action<int> SlotClicked;

        internal LeagueQuickMessagePanelForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            // WS_EX_TOPMOST is applied in CreateParams. Setting Form.TopMost here
            // also calls SetWindowPos on handle creation and can activate the panel.
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Opacity = 0.94;
            BackColor = FacmDesignSystem.Border;
            Font = new Font(FacmThemeRuntime.Current.FontName, 10F);
#if GLASS_WORKBENCH_PREVIEW
            ClientSize = new Size(412, 380);
            InitializePanelBrowser();
#else
            ClientSize = new Size(400, 341);
            for (var i = 0; i < _rows.Length; i++)
            {
                var slot = i;
                var row = new Label
                {
                    Bounds = new Rectangle(1, 1 + i * 34, 398, 33),
                    Padding = new Padding(12, 0, 8, 0),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true, UseMnemonic = false,
                    BackColor = FacmDesignSystem.Surface, ForeColor = FacmDesignSystem.Text
                };
                row.MouseEnter += delegate { if (row.Tag is int) row.BackColor = FacmDesignSystem.SurfaceHover; };
                row.MouseLeave += delegate { row.BackColor = FacmDesignSystem.Surface; };
                row.MouseClick += (sender, e) =>
                {
                    if (row.Tag is int && e.Button == MouseButtons.Left) SlotClicked?.Invoke(slot);
                };
                Controls.Add(row);
                _rows[i] = row;
            }
#endif
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= PanelStyles;
                return parameters;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // WM_MOUSEACTIVATE: accept the click without taking keyboard focus.
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            base.WndProc(ref m);
        }

#if !GLASS_WORKBENCH_PREVIEW
        internal void SetItems(string[] presets)
        {
            for (var i = 0; i < _rows.Length; i++)
            {
                var row = _rows[i];
                var available = !string.IsNullOrEmpty(presets[i]);
                row.Tag = available ? (object)i : null;
                row.ForeColor = available ? FacmDesignSystem.Text : FacmDesignSystem.Disabled;
                row.Cursor = available ? Cursors.Hand : Cursors.Default;
                row.BackColor = FacmDesignSystem.Surface;
                row.Text = LeagueQuickMessagePanelState.Digit(i) + "     " + (available ? presets[i] : "—");
            }
        }

#endif
        internal void ShowPanel()
        {
            if (!Ready) return;
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Left + Math.Max(0, (area.Width - Width) / 2),
                Math.Max(area.Top, area.Bottom - Height - 160));
            Show();
        }

        internal void HidePanel() { Hide(); }
    }
}
