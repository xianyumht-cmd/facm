using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;
using FACM.Theming;

namespace FACM
{
    /// <summary>
    /// Turns CompactMenuForm into a launcher surface: the control center answers only “what do I
    /// want to open?”. Business state, directory selection and repair guidance live inside their
    /// product pages. Shortcuts flow left-to-right like desktop icons and wrap only when needed.
    /// A direct floating-entry click can additionally expose the already-owned League context;
    /// tray/external control-center opens remain the generic four-shortcut home.
    /// </summary>
    internal static class DesktopLauncherEnhancer
    {
        internal const int TileCount = 4;
        internal const int LauncherColumns = 2;
        private const int BaseWidth = 420;
        private const int BaseHeight = 680;
        private const int CompactBaseHeight = 286;
        private const int ContextCompactBaseHeight = 388;
        private const int WelcomeExtraHeight = 122;
        private const int TileBaseWidth = 183;
        private const int TileBaseHeight = 66;
        private const int TileGapX = 10;
        private const int TileGapY = 8;
        private const string LauncherName = "FACM.DesktopLauncher";
        private const string ContextName = "FACM.DesktopLauncher.Context";
        private const string BackdropName = "FACM.DesktopLauncher.Backdrop";
        private const ControlStyles DesktopTileStyles =
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
            ControlStyles.Selectable;

        private static int _contextualOpenArmed;

        public static void ArmContextualOpen()
        {
            Interlocked.Exchange(ref _contextualOpenArmed, 1);
        }

        public static void CancelContextualOpen()
        {
            Interlocked.Exchange(ref _contextualOpenArmed, 0);
        }

        public static bool Apply(CompactMenuForm menu)
        {
            if (menu == null || menu.IsDisposed) return false;
            if (menu.Controls.Find(LauncherName, true).Length > 0) return true;

            var contextual = Interlocked.Exchange(ref _contextualOpenArmed, 0) != 0;
            var theme = menu.LauncherTheme;
            if (theme == null) return false;
            var ui = UiTextCatalog.Load();
            var settings = menu.LauncherSettings;
            var welcome = menu.LauncherOwner != null && menu.LauncherOwner.GettingStartedVisible;

            var scaleX = menu.ClientSize.Width / (float)BaseWidth;
            var scaleY = menu.ClientSize.Height / (float)BaseHeight;
            Func<int, int> sx = value => Math.Max(1, (int)Math.Round(value * scaleX));
            Func<int, int> sy = value => Math.Max(1, (int)Math.Round(value * scaleY));

            var header = menu.Controls.Cast<Control>()
                .Where(control => control.Top <= sy(2) && control.Height <= sy(86))
                .OrderByDescending(control => control.Width)
                .FirstOrDefault();

            foreach (Control control in menu.Controls)
            {
                if (!ReferenceEquals(control, header)) control.Visible = false;
            }

            var compactBaseHeight = ResolveLauncherHeightForSmokeTest(contextual, welcome);
            var compactHeight = sy(compactBaseHeight);
            menu.ClientSize = new Size(menu.ClientSize.Width, compactHeight);
            menu.BackColor = FacmDesignSystem.Canvas;
            FacmDesignSystem.Round(menu, FacmDesignSystem.WindowRadius);

            var backdrop = new Panel
            {
                Name = BackdropName,
                Dock = DockStyle.Fill,
                BackColor = FacmDesignSystem.Canvas,
                TabStop = false
            };
            menu.Controls.Add(backdrop);
            backdrop.SendToBack();

            if (header != null)
            {
                header.Visible = true;
                header.Width = menu.ClientSize.Width;
                NormalizeHeader(header);
                header.BringToFront();
            }

            var launcherTop = ResolveLauncherTopForSmokeTest(contextual, welcome);
            if (welcome)
            {
                var welcomePanel = new Panel
                {
                    Name = "FACM.DesktopLauncher.Welcome",
                    Location = new Point(sx(16), sy(contextual ? 184 : 78)),
                    Size = new Size(Math.Max(120, menu.ClientSize.Width - sx(32)), sy(114)),
                    BackColor = FacmDesignSystem.Surface,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                var titleLabel = new Label
                {
                    Text = ui.Get(UiTextKeys.ShellGettingStartedTitle),
                    Location = new Point(sx(12), sy(6)),
                    Size = new Size(welcomePanel.Width - sx(24), sy(23)),
                    BackColor = Color.Transparent,
                    ForeColor = FacmDesignSystem.Text,
                    Font = new Font(FacmThemeRuntime.Current.FontName, 9.5F, FontStyle.Bold)
                };
                var hintLabel = new Label
                {
                    Text = ui.Get(UiTextKeys.ShellGettingStartedHint),
                    Location = new Point(sx(12), sy(30)),
                    Size = new Size(welcomePanel.Width - sx(24), sy(39)),
                    BackColor = Color.Transparent,
                    ForeColor = FacmDesignSystem.TextMuted
                };
                var start = new FacmActionButton
                {
                    Text = ui.Get(UiTextKeys.ShellGettingStartedOpen),
                    Location = new Point(sx(12), sy(76)),
                    Size = new Size(sx(134), sy(29)),
                    Tone = FacmButtonTone.Primary,
                    AccessibleName = ui.Get(UiTextKeys.ShellGettingStartedOpen)
                };
                start.Click += delegate
                {
                    menu.LauncherOwner.DismissGettingStarted(false);
                    OpenLeague(menu, false);
                };
                var dismiss = new FacmActionButton
                {
                    Text = ui.Get(UiTextKeys.ShellGettingStartedDismiss),
                    Location = new Point(sx(157), sy(76)),
                    Size = new Size(sx(94), sy(29)),
                    Tone = FacmButtonTone.Secondary,
                    AccessibleName = ui.Get(UiTextKeys.ShellGettingStartedDismiss)
                };
                dismiss.Click += delegate { menu.LauncherOwner.DismissGettingStarted(true); };
                welcomePanel.Controls.Add(titleLabel);
                welcomePanel.Controls.Add(hintLabel);
                welcomePanel.Controls.Add(start);
                welcomePanel.Controls.Add(dismiss);
                menu.Controls.Add(welcomePanel);
                welcomePanel.BringToFront();
            }
            if (contextual)
            {
                var contextCard = new LauncherContextCard(theme, settings, LeagueShellContextState.Current)
                {
                    Name = ContextName,
                    Location = new Point(sx(16), sy(78)),
                    Size = new Size(Math.Max(120, menu.ClientSize.Width - sx(32)), sy(96)),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                menu.Controls.Add(contextCard);
                contextCard.BringToFront();
            }

            var launcher = new LauncherFlowPanel
            {
                Name = LauncherName,
                Location = new Point(sx(16), sy(launcherTop)),
                Size = new Size(Math.Max(120, menu.ClientSize.Width - sx(32)), sy(151)),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoScroll = false,
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            AddTile(launcher, theme, sx, sy, "L", LeagueHubText.Get(ui, LeagueHubUiTextKeys.Title),
                (Action)delegate { OpenLeague(menu, contextual); });
            AddTile(launcher, theme, sx, sy, "战", LeagueHubText.Get(ui, LeagueHubUiTextKeys.Player), // ui-text-contract: allow icon glyph
                (Action)delegate { OpenView(menu, LeagueHubNavigation.Player); });
            AddTile(launcher, theme, sx, sy, "海", LeagueHubText.Get(ui, LeagueHubUiTextKeys.Mayhem), // ui-text-contract: allow icon glyph
                (Action)delegate { OpenView(menu, LeagueHubNavigation.Mayhem); });
            AddTile(launcher, theme, sx, sy, "工", LeagueHubText.Get(ui, LeagueHubUiTextKeys.Efficiency), // ui-text-contract: allow icon glyph
                (Action)delegate { OpenView(menu, LeagueHubNavigation.Efficiency); });

            menu.Controls.Add(launcher);
            launcher.BringToFront();

            var footer = new FlowLayoutPanel
            {
                Location = new Point(sx(16), sy(ResolveFooterTopForSmokeTest(contextual, welcome))),
                Size = new Size(Math.Max(120, menu.ClientSize.Width - sx(32)), sy(38)),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = FacmDesignSystem.Canvas,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            AddFooterAction(footer, sx, sy, CleanupRepairUiText.LauncherTitle,
                delegate(Control anchor) { OpenCleanupRepair(menu); });
            AddFooterAction(footer, sx, sy, ui.Get(UiTextKeys.ShellPersonalization),
                delegate(Control anchor) { menu.ShowLauncherPersonalization(anchor); });
            AddFooterAction(footer, sx, sy, ui.Get(UiTextKeys.ShellMoreSettings),
                delegate(Control anchor) { menu.ShowLauncherMore(anchor); });
            menu.Controls.Add(footer);
            footer.BringToFront();
            return true;
        }

        internal static int ResolveLauncherHeightForSmokeTest(bool contextual, bool welcome)
        {
            return (contextual ? ContextCompactBaseHeight : CompactBaseHeight) +
                   (welcome ? WelcomeExtraHeight : 0);
        }

        internal static int ResolveLauncherTopForSmokeTest(bool contextual, bool welcome)
        {
            return (contextual ? 184 : 82) + (welcome ? WelcomeExtraHeight : 0);
        }

        internal static int ResolveFooterTopForSmokeTest(bool contextual, bool welcome)
        {
            return (contextual ? 339 : 237) + (welcome ? WelcomeExtraHeight : 0);
        }

        internal static void ValidateDefinitionForSmokeTest()
        {
            if (TileCount != 4) throw new InvalidOperationException("Control-center launcher must expose exactly four primary desktop shortcuts.");
            if (LauncherColumns != 2) throw new InvalidOperationException("Control-center launcher must display four shortcuts in two balanced rows.");
            if (ContextCompactBaseHeight <= CompactBaseHeight)
                throw new InvalidOperationException("Contextual launcher must reserve room for the state card without shrinking the four shortcuts.");
            if ((DesktopTileStyles & ControlStyles.SupportsTransparentBackColor) == 0)
                throw new InvalidOperationException("Desktop launcher tiles must support transparent backgrounds before assigning Color.Transparent.");
            if (LauncherColumns * (TileBaseWidth + TileGapX) > BaseWidth - 32)
                throw new InvalidOperationException("Default control-center width cannot fit two launcher shortcuts per row.");
            if (FacmDesignSystem.WindowRadius > 12 || FacmDesignSystem.ControlRadius > 6)
                throw new InvalidOperationException("Desktop launcher escaped the shared compact geometry contract.");

            ArmContextualOpen();
            CancelContextualOpen();
            LeagueShellContextRouter.ValidateForSmokeTest();
        }

        private static void NormalizeHeader(Control header)
        {
            if (header == null || header.IsDisposed) return;
            header.BackColor = FacmDesignSystem.Canvas;

            foreach (Control child in header.Controls)
            {
                var label = child as Label;
                if (label != null)
                {
                    label.BackColor = Color.Transparent;
                    if (string.Equals(label.Text, "G", StringComparison.Ordinal))
                    {
                        label.BackColor = FacmDesignSystem.Accent;
                        label.ForeColor = Color.White;
                        FacmDesignSystem.Round(label, Math.Max(4, FacmDesignSystem.ControlRadius + 1));
                    }
                    else if (string.Equals(label.Text, "×", StringComparison.Ordinal))
                    {
                        label.ForeColor = FacmDesignSystem.TextMuted;
                    }
                    else
                    {
                        label.ForeColor = label.Font != null && label.Font.Size >= 12F
                            ? FacmDesignSystem.Text
                            : FacmDesignSystem.TextMuted;
                    }
                    continue;
                }

                // The old administrator/status badge is a legacy ThemedButton. The launcher is a
                // navigation surface, so this secondary status does not belong in its compact header.
                if (string.Equals(child.GetType().Name, "ThemedButton", StringComparison.Ordinal))
                    child.Visible = false;
            }
        }

        private static void OpenCleanupRepair(CompactMenuForm menu)
        {
            if (menu == null || menu.IsDisposed) return;
            try
            {
                var owner = menu.LauncherOwner;
                var settings = menu.LauncherSettings;
                var cleanup = menu.LauncherCleanup;
                if (owner == null || settings == null || cleanup == null) return;

                using (var form = new CleanupRepairForm(owner, settings, cleanup))
                {
                    form.TopMost = true;
                    menu.Close();
                    form.ShowDialog();
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Cleanup/repair launcher action failed", exception);
            }
        }

        private static void OpenLeague(CompactMenuForm menu, bool contextual)
        {
            if (menu == null || menu.IsDisposed) return;
            var owner = menu.LauncherOwner;
            if (!contextual || owner == null)
            {
                LeagueHubUiBridge.RequestOpen();
                return;
            }

            var action = LeagueShellContextRouter.Resolve(LeagueShellContextState.Current);
            if (action == LeagueShellContextAction.Live)
            {
                LeagueLiveUiBridge.RequestOpen(owner);
                return;
            }
            if (action == LeagueShellContextAction.Efficiency)
            {
                LeagueEfficiencyUiBridge.RequestOpen(owner);
                return;
            }
            if (action == LeagueShellContextAction.Dashboard)
            {
                LeagueDashboardUiBridge.RequestOpen(owner);
                return;
            }

            LeagueHubUiBridge.RequestOpen();
        }

        private static void OpenView(CompactMenuForm menu, string viewId)
        {
            if (menu == null || menu.IsDisposed) return;
            var owner = menu.LauncherOwner;
            if (owner == null || owner.IsDisposed) return;
            LeagueHubUiBridge.RequestOpen(owner, viewId);
        }

        private static void AddFooterAction(
            FlowLayoutPanel parent,
            Func<int, int> sx,
            Func<int, int> sy,
            string text,
            Action<Control> action)
        {
            var button = new FacmActionButton
            {
                Text = text,
                Size = new Size(sx(119), sy(31)),
                Margin = new Padding(0, 0, sx(5), 0),
                Tone = FacmButtonTone.Secondary,
                Cursor = Cursors.Hand,
                Font = new Font(FacmThemeRuntime.Current.FontName, 9F),
                TabStop = true,
                AccessibleName = text
            };
            button.Click += delegate { if (action != null) action(button); };
            parent.Controls.Add(button);
        }

        private static void AddTile(
            FlowLayoutPanel parent,
            ThemeDefinition theme,
            Func<int, int> sx,
            Func<int, int> sy,
            string glyph,
            string title,
            Action click)
        {
            AddTile(parent, theme, sx, sy, glyph, title, delegate(Control control) { if (click != null) click(); });
        }

        private static void AddTile(
            FlowLayoutPanel parent,
            ThemeDefinition theme,
            Func<int, int> sx,
            Func<int, int> sy,
            string glyph,
            string title,
            Action<Control> click)
        {
            var tile = new DesktopTile(theme, glyph, title)
            {
                Size = new Size(sx(TileBaseWidth), sy(TileBaseHeight)),
                Margin = new Padding(0, 0, sx(TileGapX), sy(TileGapY)),
                AccessibleName = title
            };
            tile.Click += delegate { if (click != null) click(tile); };
            parent.Controls.Add(tile);
        }

        private sealed class LauncherFlowPanel : FlowLayoutPanel
        {
            public LauncherFlowPanel()
            {
                SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer, true);
                BackColor = FacmDesignSystem.Canvas;
            }
        }

        private sealed class LauncherContextCard : Control
        {
            private readonly ThemeDefinition _theme;
            private readonly string _leagueStatus;
            private readonly string _automationStatus;
            private readonly string _contextHint;
            private readonly string _directoryHint;

            public LauncherContextCard(ThemeDefinition theme, AppSettings settings, LeagueDashboardPhaseState state)
            {
                _theme = theme ?? throw new ArgumentNullException(nameof(theme));
                _leagueStatus = DesktopLauncherContextUiText.LeagueStatus(state);
                _automationStatus = DesktopLauncherContextUiText.AutomationStatus(settings);
                _contextHint = DesktopLauncherContextUiText.ContextHint(state);
                _directoryHint = settings == null || string.IsNullOrWhiteSpace(settings.GamePath)
                    ? DesktopLauncherContextUiText.DirectoryMissing
                    : string.Empty;
                // The painted status summary is readable information, not a launcher action.
                TabStop = false;
                SetStyle(ControlStyles.Selectable, false);
                AccessibleRole = AccessibleRole.StaticText;
                AccessibleName = string.Join(Environment.NewLine,
                    new[] { _leagueStatus, _automationStatus, _contextHint, _directoryHint }
                        .Where(line => !string.IsNullOrWhiteSpace(line)));
                SetStyle(
                    ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                    true);
                BackColor = FacmDesignSystem.Canvas;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                using (var path = FacmDesignSystem.RoundedRectangle(bounds, FacmDesignSystem.CardRadius))
                using (var fill = new SolidBrush(FacmDesignSystem.Surface))
                using (var border = new Pen(FacmDesignSystem.BorderSoft, 1F))
                {
                    e.Graphics.FillPath(fill, path);
                    e.Graphics.DrawPath(border, path);
                }

                var left = 12;
                var width = Math.Max(1, Width - 24);
                using (var titleFont = new Font(_theme.FontName, 9.5F, FontStyle.Bold))
                using (var detailFont = new Font(_theme.FontName, 9F, FontStyle.Bold))
                using (var hintFont = new Font(_theme.FontName, 8.5F, FontStyle.Regular))
                {
                    TextRenderer.DrawText(e.Graphics, _leagueStatus, titleFont,
                        new Rectangle(left, 9, width, 20), FacmDesignSystem.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(e.Graphics, _automationStatus, detailFont,
                        new Rectangle(left, 31, width, 18), FacmDesignSystem.TextMuted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(e.Graphics, _contextHint, hintFont,
                        new Rectangle(left, 51, width, 18), FacmDesignSystem.Accent,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    if (!string.IsNullOrWhiteSpace(_directoryHint))
                    {
                        TextRenderer.DrawText(e.Graphics, _directoryHint, hintFont,
                            new Rectangle(left, 71, width, 17), FacmDesignSystem.Warning,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    }
                }
            }
        }

        private sealed class DesktopTile : Control
        {
            private readonly ThemeDefinition _theme;
            private readonly string _glyph;
            private bool _hovered;
            private bool _pressed;

            public DesktopTile(ThemeDefinition theme, string glyph, string title)
            {
                _theme = theme;
                _glyph = glyph ?? string.Empty;
                Text = title ?? string.Empty;
                Cursor = Cursors.Hand;
                TabStop = true;
                AccessibleRole = AccessibleRole.PushButton;
                AccessibleDefaultActionDescription = UiTextRuntime.Text(UiTextKeys.Open);
                SetStyle(DesktopTileStyles, true);
                BackColor = Color.Transparent;

                MouseEnter += delegate { _hovered = true; Invalidate(); };
                MouseLeave += delegate { _hovered = false; _pressed = false; Invalidate(); };
                MouseDown += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button != MouseButtons.Left) return;
                    _pressed = true;
                    Invalidate();
                };
                MouseUp += delegate { _pressed = false; Invalidate(); };
            }

            protected override AccessibleObject CreateAccessibilityInstance()
            {
                return new DesktopTileAccessibleObject(this);
            }

            private sealed class DesktopTileAccessibleObject : Control.ControlAccessibleObject
            {
                public DesktopTileAccessibleObject(DesktopTile tile) : base(tile) { }

                public override void DoDefaultAction()
                {
                    var tile = (DesktopTile)Owner;
                    if (tile.IsDisposed || tile.Disposing || !tile.IsHandleCreated ||
                        tile.InvokeRequired || !tile.CanSelect) return;
                    tile.OnClick(EventArgs.Empty);
                }
            }

            protected override void OnGotFocus(EventArgs e)
            {
                base.OnGotFocus(e);
                Invalidate();
            }

            protected override void OnLostFocus(EventArgs e)
            {
                base.OnLostFocus(e);
                Invalidate();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
                {
                    OnClick(EventArgs.Empty);
                    e.Handled = true;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

                var full = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                var tileFill = _pressed
                    ? FacmDesignSystem.Blend(FacmDesignSystem.SurfaceHover, FacmDesignSystem.Accent, 0.10F)
                    : (_hovered || Focused ? FacmDesignSystem.SurfaceHover : FacmDesignSystem.Surface);
                using (var path = FacmDesignSystem.RoundedRectangle(full, FacmDesignSystem.CardRadius))
                using (var brush = new SolidBrush(tileFill))
                using (var pen = new Pen(Focused ? FacmDesignSystem.Accent : FacmDesignSystem.BorderSoft, 1F))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);
                }
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(full, -3, -3),
                        FacmDesignSystem.Text, tileFill);

                var iconSize = Math.Max(32, Math.Min(38, Height - 16));
                var icon = new Rectangle(9, (Height - iconSize) / 2, iconSize, iconSize);
                using (var iconPath = FacmDesignSystem.RoundedRectangle(icon, FacmDesignSystem.ControlRadius))
                using (var iconBrush = new SolidBrush(FacmDesignSystem.Blend(FacmDesignSystem.Surface, FacmDesignSystem.Accent, 0.16F)))
                    e.Graphics.FillPath(iconBrush, iconPath);

                using (var glyphFont = new Font(_theme.FontName, 12F, FontStyle.Bold))
                {
                    TextRenderer.DrawText(e.Graphics, _glyph, glyphFont, icon,
                        FacmDesignSystem.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }

                var titleBounds = new Rectangle(icon.Right + 10, 0, Math.Max(1, Width - icon.Right - 17), Height);
                using (var titleFont = new Font(_theme.FontName, 9.5F, FontStyle.Bold))
                {
                    TextRenderer.DrawText(e.Graphics, Text, titleFont, titleBounds,
                        FacmDesignSystem.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }
        }
    }
}
