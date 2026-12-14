using System;
using System.Drawing;
using System.Windows.Forms;
using FACM.Services;
using FACM.Theming;

namespace FACM
{
    internal sealed class CleanupReviewForm : Form
    {
        private readonly Button _execute;
        private readonly Button _cancel;

        public bool Confirmed { get; private set; }

        public CleanupReviewForm(CleanupSummary summary)
        {
            if (summary == null) throw new ArgumentNullException(nameof(summary));

            Text = CleanupRepairUiText.ReviewTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            Font = new Font(FacmThemeRuntime.Current.FontName, 9.5F);
            DoubleBuffered = true;
            var entries = string.Format(CleanupRepairUiText.EntryCounts, summary.FileCount, summary.DirectoryCount);
            ClientSize = MeasureReviewSize(entries);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(12, 10, 12, 10)
            };
            // Give extra room to the counters, never to the footer or the opposite card.
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 146));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            AddMetric(layout, 0, 0, CleanupRepairUiText.EligibleItems, summary.EligibleCount.ToString());
            AddMetric(layout, 1, 0, CleanupRepairUiText.ProtectedItems, summary.ProtectedCount.ToString());
            AddMetric(layout, 0, 1, CleanupRepairUiText.SpaceEstimate, SafeCleanupService.FormatBytes(summary.EstimatedBytes));
            AddMetric(layout, 1, 1, CleanupRepairUiText.FilesAndDirectories, entries);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
                Padding = new Padding(0, 6, 0, 0), Margin = Padding.Empty
            };
            _execute = new FacmActionButton
            {
                Text = CleanupRepairUiText.ConfirmCleanup, Size = new Size(100, 32),
                Tone = FacmButtonTone.Danger, Enabled = summary.EligibleCount > 0, TabIndex = 1
            };
            _execute.Click += delegate
            {
                Confirmed = true;
                DialogResult = DialogResult.OK;
            };
            _cancel = new FacmActionButton
            {
                Text = CleanupRepairUiText.CancelReview, Size = new Size(88, 32), Tone = FacmButtonTone.Secondary,
                TabIndex = 0, DialogResult = DialogResult.Cancel
            };
            actions.Controls.Add(_execute);
            actions.Controls.Add(_cancel);
            layout.Controls.Add(actions, 0, 2);
            layout.SetColumnSpan(actions, 2);
            Controls.Add(layout);
            CancelButton = _cancel;
            ActiveControl = _cancel;
        }

        private Size MeasureReviewSize(string entries)
        {
            // The 316 x 196 layout leaves 124 x 28 logical pixels for each metric value.
            // Measure the complete formatted count at the current DPI, then let WinForms
            // scale the logical result once. Wrap beyond the compact dialog width cap.
            var scale = Math.Max(1F, CurrentAutoScaleDimensions.Width / 96F);
            var single = TextRenderer.MeasureText(entries, Font);
            var extraWidth = Math.Min(96, Math.Max(0, (int)Math.Ceiling(single.Width / scale) + 4 - 124));
            var available = (int)Math.Floor((124 + extraWidth - 4) * scale);
            var wrapped = TextRenderer.MeasureText(entries, Font, new Size(available, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            var extraHeight = Math.Max(0, (int)Math.Ceiling(wrapped.Height / scale) + 8 - 28);
            return new Size(316 + extraWidth, 196 + extraHeight);
        }

        private static void AddMetric(TableLayoutPanel layout, int column, int row, string name, string value)
        {
            var pair = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                BackColor = FacmDesignSystem.Surface, Padding = new Padding(8, 5, 8, 5)
            };
            pair.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            pair.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            pair.Controls.Add(new Label
            {
                Text = name, Dock = DockStyle.Fill, ForeColor = FacmDesignSystem.TextMuted, Margin = Padding.Empty
            }, 0, 0);
            pair.Controls.Add(new Label
            {
                Text = value, Dock = DockStyle.Fill, ForeColor = FacmDesignSystem.Text, Margin = Padding.Empty
            }, 0, 1);
            layout.Controls.Add(pair, column, row);
        }

        internal static void ValidateLayoutForSmokeTest()
        {
            foreach (var scale in new[] { 1F, 1.5F, 2F })
            {
                var summary = new CleanupSummary(new[]
                {
                    new CleanupTarget { FileCount = 10000, DirectoryCount = 423, EstimatedBytes = 1820000000 }
                }, 10000);
                using (var review = new CleanupReviewForm(summary))
                {
                    review.Scale(new SizeF(scale, scale));
                    review.PerformLayout();
                    foreach (var button in new[] { review._execute, review._cancel })
                    {
                        var flow = button.Parent;
                        var layout = flow.Parent;
                        flow.PerformLayout();
                        var absolute = new Rectangle(layout.Left + flow.Left + button.Left,
                            layout.Top + flow.Top + button.Top, button.Width, button.Height);
                        if (!button.Enabled || !flow.ClientRectangle.Contains(button.Bounds) ||
                            !review.ClientRectangle.Contains(absolute))
                            throw new InvalidOperationException("Cleanup confirmation buttons clipped at the tested DPI scale.");
                    }
                }
            }
        }
    }
}
