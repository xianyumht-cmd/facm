using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.League;
using FACM.Theming;

namespace FACM.Mayhem
{
    internal sealed class MayhemLookupForm : Form
    {
        private readonly ILeagueClientApi _leagueClient;
        private readonly TextBox _query;
        private readonly Button _search;
        private readonly Button _cancel;
        private readonly Button _saveImage;
        private readonly Button _copyImage;
        private readonly ProgressBar _progress;
        private readonly Label _status;
        private readonly Panel _imageHost;
        private readonly Panel _toolbarSurface;
        private readonly PictureBox _resultImage;
        private readonly System.Windows.Forms.Timer _elapsedTimer;
        private CancellationTokenSource _queryCancellation;
        private DateTime _queryStartedAt;
        private string _stageText = MayhemUiCopy.Ready;
        private bool _busy;
        private bool _resourcesReleased;
        private FacmStatusTone _statusTone = FacmStatusTone.Success;

        public MayhemLookupForm(ILeagueClientApi leagueClient)
        {
            _leagueClient = leagueClient ?? throw new ArgumentNullException(nameof(leagueClient));
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Text = MayhemUiCopy.WindowTitle;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(920, 700);
            ClientSize = new Size(1120, 820);
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            Font = new Font(FacmThemeRuntime.Current.FontName, 9F);

            var title = new Label
            {
                Text = MayhemUiCopy.WindowTitle,
                Location = new Point(24, 16),
                AutoSize = true,
                Font = new Font(FacmThemeRuntime.Current.FontName, 15F, FontStyle.Bold),
                ForeColor = FacmDesignSystem.Text
            };
            var hint = new Label
            {
                Text = MayhemUiCopy.PageHint,
                Location = new Point(26, 54),
                Size = new Size(980, 24),
                ForeColor = FacmDesignSystem.TextMuted,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = false,
                Font = new Font(FacmThemeRuntime.Current.FontName, 9.5F)
            };

            _query = new TextBox
            {
                Location = new Point(24, 90),
                Size = new Size(510, 36),
                Font = new Font(FacmThemeRuntime.Current.FontName, 11F),
                BackColor = FacmDesignSystem.CanvasRaised,
                ForeColor = FacmDesignSystem.Text,
                BorderStyle = BorderStyle.FixedSingle,
                TabStop = true,
                AccessibleName = MayhemUiCopy.EnterChampion,
                AccessibleDescription = MayhemUiCopy.PageHint
            };
            _query.KeyDown += QueryKeyDown;

            _search = CreateButton(MayhemUiCopy.Search, new Rectangle(546, 88, 100, 40), FacmButtonTone.Primary);
            _search.Click += async delegate { await SearchAsync(); };
            _cancel = CreateButton(MayhemUiCopy.Cancel, new Rectangle(656, 88, 92, 40), FacmButtonTone.Secondary);
            _cancel.Enabled = false;
            _cancel.Click += delegate { CancelCurrentQuery(); };
            _saveImage = CreateButton(MayhemUiCopy.SaveImage, new Rectangle(778, 88, 108, 40), FacmButtonTone.Secondary);
            _saveImage.Enabled = false;
            _saveImage.Click += SaveImage;
            _copyImage = CreateButton(MayhemUiCopy.CopyImage, new Rectangle(896, 88, 108, 40), FacmButtonTone.Secondary);
            _copyImage.Enabled = false;
            _copyImage.Click += CopyImage;

            _progress = new ProgressBar
            {
                Location = new Point(24, 139),
                Size = new Size(1080, 5),
                Style = ProgressBarStyle.Blocks,
                Minimum = 0,
                Maximum = 100,
                Value = 0
            };
            _status = new Label
            {
                Text = _stageText,
                Location = new Point(24, 151),
                Size = new Size(1080, 26),
                ForeColor = FacmDesignSystem.Success,
                Font = new Font(FacmThemeRuntime.Current.FontName, 9F, FontStyle.Bold),
                AutoEllipsis = true
            };

            _imageHost = new Panel
            {
                Location = new Point(24, 184),
                Size = new Size(1080, 612),
                AutoScroll = true,
                BackColor = FacmDesignSystem.Surface,
                BorderStyle = BorderStyle.None
            };
            _toolbarSurface = new Panel
            {
                BackColor = FacmDesignSystem.Surface,
                TabStop = false
            };
            _resultImage = new PictureBox
            {
                AccessibleName = MayhemUiCopy.WindowTitle,
                Location = new Point(12, 12),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = FacmDesignSystem.Surface
            };
            _imageHost.Controls.Add(_resultImage);
            _imageHost.Resize += delegate { ResizePreview(); };
            _resultImage.Image = CreateEmptyCard();

            _status.AccessibleName = MayhemUiCopy.WindowTitle;
            Controls.Add(_toolbarSurface);
            Controls.Add(title);
            Controls.Add(hint);
            Controls.Add(_query);
            Controls.Add(_search);
            Controls.Add(_cancel);
            Controls.Add(_saveImage);
            Controls.Add(_copyImage);
            Controls.Add(_progress);
            Controls.Add(_status);
            Controls.Add(_imageHost);
            _toolbarSurface.SendToBack();

            Resize += delegate { ApplyResponsiveLayout(); };
            ApplyResponsiveLayout();

            _elapsedTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _elapsedTimer.Tick += UpdateElapsed;
            AcceptButton = _search;
            FacmThemeRuntime.ThemeChanged += RefreshLookupPalette;
            FormClosing += delegate { CancelCurrentQuery(); };
            FormClosed += delegate { ReleaseLookupResources(); };
        }

        private void SetStatusTone(FacmStatusTone tone)
        {
            _statusTone = tone;
            ApplyStatusTone();
        }

        private void ApplyStatusTone()
        {
            if (_status == null || _status.IsDisposed) return;
            switch (_statusTone)
            {
                case FacmStatusTone.Success: _status.ForeColor = FacmDesignSystem.Success; break;
                case FacmStatusTone.Error: _status.ForeColor = FacmDesignSystem.Error; break;
                case FacmStatusTone.Warning: _status.ForeColor = FacmDesignSystem.Warning; break;
                case FacmStatusTone.Accent: _status.ForeColor = FacmDesignSystem.Accent; break;
                default: _status.ForeColor = FacmDesignSystem.TextMuted; break;
            }
        }

        private void RefreshLookupPalette(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                if (IsHandleCreated)
                    BeginInvoke(new Action(() => RefreshLookupPalette(sender, e)));
                return;
            }

            BackColor = FacmDesignSystem.Canvas;
            _toolbarSurface.BackColor = FacmDesignSystem.Surface;
            _imageHost.BackColor = FacmDesignSystem.Surface;
            _resultImage.BackColor = FacmDesignSystem.Surface;
            _query.BackColor = FacmDesignSystem.CanvasRaised;
            _query.ForeColor = FacmDesignSystem.Text;
            ApplyStatusTone();
        }

        private async Task SearchAsync()
        {
            if (_busy || _resourcesReleased || IsDisposed || Disposing) return;
            var text = _query.Text.Trim();
            if (text.Length == 0)
            {
                MessageBox.Show(this, MayhemUiCopy.EnterChampion, MayhemUiCopy.WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                _query.Focus();
                return;
            }

            var source = new CancellationTokenSource(TimeSpan.FromSeconds(13));
            var token = source.Token;
            _queryCancellation = source;
            _queryStartedAt = DateTime.UtcNow;
            _stageText = MayhemUiCopy.ReadingHero;

            try
            {
                SetBusy(true);
                var progress = new Progress<string>(message =>
                {
                    if (!OwnsQuery(source) || token.IsCancellationRequested) return;
                    _stageText = CleanProgressText(message);
                    UpdateStatusText();
                });
                var result = await OpggMayhemService.QueryAsync(text, progress, token);
                if (!OwnsQuery(source)) return;
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                {
                    _stageText = CleanErrorText(result.ErrorMessage);
                    SetStatusTone(FacmStatusTone.Error);
                    UpdateStatusText(false);
                    return;
                }

                _stageText = MayhemUiCopy.OrganizingAssets;
                UpdateStatusText();
                await RiotGameDataService.EnrichAsync(result, _leagueClient, token);
                if (!OwnsQuery(source)) return;
                token.ThrowIfCancellationRequested();

                _stageText = MayhemUiCopy.ReadingAugments;
                UpdateStatusText();
                await MayhemRankedAugmentService.EnrichAsync(result, token);
                if (!OwnsQuery(source)) return;
                token.ThrowIfCancellationRequested();
                await MayhemDecisionLocalizationService.EnrichAsync(result, _leagueClient, token);
                if (!OwnsQuery(source)) return;
                token.ThrowIfCancellationRequested();
                SanitizeResult(result);

                _stageText = MayhemUiCopy.Rendering;
                UpdateStatusText();
                var image = await MayhemCardRenderer.RenderAsync(result, _leagueClient, token);
                if (!CanPublishQuery(_queryCancellation, source,
                    _resourcesReleased || IsDisposed || Disposing, token))
                {
                    image?.Dispose();
                    token.ThrowIfCancellationRequested();
                    return;
                }
                SetResultImage(image);
                _saveImage.Enabled = true;
                _copyImage.Enabled = true;
                _stageText = MayhemUiCopy.Completed + " · " + DescribeAugmentSource(result);
                SetStatusTone(FacmStatusTone.Success);
                UpdateStatusText(false);
            }
            catch (OperationCanceledException)
            {
                if (OwnsQuery(source))
                {
                    var elapsed = DateTime.UtcNow - _queryStartedAt;
                    _stageText = elapsed.TotalSeconds >= 12.5 ? MayhemUiCopy.Timeout : MayhemUiCopy.QueryCanceled;
                    SetStatusTone(elapsed.TotalSeconds >= 12.5 ? FacmStatusTone.Error : FacmStatusTone.Neutral);
                    UpdateStatusText(false);
                }
            }
            catch (Exception exception)
            {
                Services.AppLog.Error("Mayhem card rendering failed", exception);
                if (OwnsQuery(source))
                {
                    _stageText = MayhemUiCopy.Failed;
                    SetStatusTone(FacmStatusTone.Error);
                    UpdateStatusText(false);
                }
            }
            finally
            {
                var owned = OwnsQuery(source);
                if (ReferenceEquals(_queryCancellation, source)) _queryCancellation = null;
                source.Dispose();
                if (owned) SetBusy(false);
            }
        }

        private bool OwnsQuery(CancellationTokenSource source) =>
            !_resourcesReleased && !IsDisposed && !Disposing && ReferenceEquals(_queryCancellation, source);

        private static bool CanPublishQuery(CancellationTokenSource current, CancellationTokenSource source,
            bool closed, CancellationToken token) =>
            !closed && source != null && ReferenceEquals(current, source) && !token.IsCancellationRequested;

        internal static void ValidateQueryLifetimeForSmokeTest()
        {
            using (var first = new CancellationTokenSource())
            using (var second = new CancellationTokenSource())
            {
                var token = first.Token;
                if (!CanPublishQuery(first, first, false, token) ||
                    CanPublishQuery(second, first, false, token) ||
                    CanPublishQuery(null, first, false, token) ||
                    CanPublishQuery(first, first, true, token))
                    throw new InvalidOperationException("Native guide query publication lost its ownership boundary.");
                first.Cancel();
                if (CanPublishQuery(first, first, false, token) ||
                    !CanPublishQuery(second, second, false, second.Token))
                    throw new InvalidOperationException("Canceled native guide result could publish or cancel its successor.");
            }
        }

        private void SetResultImage(Bitmap bitmap)
        {
            var old = _resultImage.Image;
            _resultImage.Image = bitmap;
            _imageHost.AutoScrollPosition = Point.Empty;
            ResizePreview();
            if (old != null) old.Dispose();
        }

        private void ApplyResponsiveLayout()
        {
            if (_query == null || _imageHost == null || IsDisposed) return;
            var layout = MayhemLookupLayoutPolicy.Resolve(ClientSize.Width, ClientSize.Height);
            _query.Bounds = layout.Query;
            _search.Bounds = layout.Search;
            _cancel.Bounds = layout.Cancel;
            _saveImage.Bounds = layout.Save;
            _copyImage.Bounds = layout.Copy;
            _progress.Bounds = layout.Progress;
            _status.Bounds = layout.Status;
            _imageHost.Bounds = layout.ImageHost;
            _toolbarSurface.Bounds = MayhemLookupLayoutPolicy.ResolveToolbarSurface(layout, ClientSize.Width);
            ResizePreview();
        }

        private void ResizePreview()
        {
            if (_imageHost == null || _resultImage == null || _imageHost.ClientSize.Width <= 0) return;
            var availableWidth = MayhemLookupLayoutPolicy.ResolvePreviewWidth(_imageHost.ClientSize.Width);
            var image = _resultImage.Image;
            var ratio = image != null && image.Width > 0
                ? image.Height / (double)image.Width
                : MayhemCardRenderer.CardHeight / (double)MayhemCardRenderer.CardWidth;
            var height = Math.Max(120, (int)Math.Round(availableWidth * ratio));
            var scrollY = Math.Max(0, _imageHost.VerticalScroll.Value);
            _imageHost.SuspendLayout();
            try
            {
                _imageHost.AutoScrollPosition = Point.Empty;
                _resultImage.Location = new Point(12, 12);
                _resultImage.Size = new Size(availableWidth, height);
                _imageHost.AutoScrollMinSize = new Size(0, height + 24);
            }
            finally
            {
                _imageHost.ResumeLayout(false);
                _imageHost.AutoScrollPosition = new Point(0, scrollY);
            }
        }

        private void SaveImage(object sender, EventArgs e)
        {
            if (_resultImage.Image == null) return;
            using (var dialog = new SaveFileDialog
            {
                Filter = MayhemUiCopy.SaveFilter,
                DefaultExt = "png",
                AddExtension = true,
                FileName = "GGman-" + MayhemUiCopy.SavePrefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".png"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    _resultImage.Image.Save(dialog.FileName, ImageFormat.Png);
                    _stageText = MayhemUiCopy.Saved;
                    SetStatusTone(FacmStatusTone.Success);
                    UpdateStatusText(false);
                }
                catch (Exception exception)
                {
                    Services.AppLog.Error("Save Mayhem card failed", exception);
                    MessageBox.Show(this, MayhemUiCopy.SaveFailed, MayhemUiCopy.WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void CopyImage(object sender, EventArgs e)
        {
            if (_resultImage.Image == null) return;
            try
            {
                using (var clone = new Bitmap(_resultImage.Image)) Clipboard.SetImage(clone);
                _stageText = MayhemUiCopy.Copied;
                SetStatusTone(FacmStatusTone.Success);
                UpdateStatusText(false);
            }
            catch (Exception exception)
            {
                Services.AppLog.Error("Copy Mayhem card failed", exception);
                MessageBox.Show(this, MayhemUiCopy.CopyFailed, MayhemUiCopy.WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void SanitizeResult(MayhemChampionResult result)
        {
            if (result == null) return;
            if (LooksLikeTechnicalFallback(result.BalanceSummary)) result.BalanceSummary = null;
            if (LooksLikeTechnicalFallback(result.SkillOrder)) result.SkillOrder = null;
            result.CoreItems = result.CoreItems.Where(value => !LooksLikeTechnicalFallback(value)).Take(5).ToList();
            result.Augments = result.Augments.Where(value => !LooksLikeTechnicalFallback(value)).Take(5).ToList();
            result.AugmentRows = result.AugmentRows
                .Where(value => value != null && !LooksLikeTechnicalFallback(value.Name))
                .Take(MayhemRankedAugmentService.MaximumRows)
                .ToList();
            while (result.CoreItemIconUrls.Count > result.CoreItems.Count) result.CoreItemIconUrls.RemoveAt(result.CoreItemIconUrls.Count - 1);
            while (result.AugmentIconUrls.Count > result.Augments.Count) result.AugmentIconUrls.RemoveAt(result.AugmentIconUrls.Count - 1);
        }

        private static string DescribeAugmentSource(MayhemChampionResult result)
        {
            if (result == null || result.AugmentRows.Count == 0) return MayhemUiCopy.BasicGenerated;
            if (string.Equals(result.AugmentSourceRoute, "fresh-cache", StringComparison.OrdinalIgnoreCase)) return MayhemUiCopy.FreshCache;
            if (string.Equals(result.AugmentSourceRoute, "stale-cache", StringComparison.OrdinalIgnoreCase) || result.AugmentSourceStale) return MayhemUiCopy.StaleCache;
            return MayhemUiCopy.LatestAugments;
        }

        private static bool LooksLikeTechnicalFallback(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var text = value.ToLowerInvariant();
            return text.Contains(MayhemUiCopy.TriggerDataSource) ||
                   text.Contains(MayhemUiCopy.TriggerUnparsed) ||
                   text.Contains(MayhemUiCopy.TriggerOpggPage) ||
                   text.Contains(MayhemUiCopy.TriggerPageNoData);
        }

        private static string CleanProgressText(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return MayhemUiCopy.Search;
            if (message.Contains(MayhemUiCopy.TriggerParallel)) return MayhemUiCopy.ReadingLatest;
            if (message.Contains(MayhemUiCopy.TriggerParseHero)) return MayhemUiCopy.Organizing;
            if (message.Contains(MayhemUiCopy.TriggerCache)) return MayhemUiCopy.ReadingCache;
            return message.Replace("OP.GG", MayhemUiCopy.ExternalGuide).Replace(MayhemUiCopy.TriggerDataSource, MayhemUiCopy.DataWord);
        }

        private static string CleanErrorText(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return MayhemUiCopy.Failed;
            if (message.Contains(MayhemUiCopy.TriggerSeconds)) return MayhemUiCopy.TimeoutShort;
            if (message.Contains(MayhemUiCopy.TriggerDataSource)) return MayhemUiCopy.NoData;
            return message;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _search.Enabled = !busy;
            _query.Enabled = !busy;
            _cancel.Enabled = busy;
            _search.Text = busy ? MayhemUiCopy.Searching : MayhemUiCopy.Search;
            _progress.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
            _progress.MarqueeAnimationSpeed = busy ? 24 : 0;
            if (!busy) _progress.Value = 0;
            if (busy)
            {
                SetStatusTone(FacmStatusTone.Accent);
                _elapsedTimer.Start();
            }
            else
                _elapsedTimer.Stop();
            UpdateStatusText(busy);
        }

        private void CancelCurrentQuery()
        {
            if (_resourcesReleased || _queryCancellation == null || _queryCancellation.IsCancellationRequested) return;
            _stageText = MayhemUiCopy.Canceling;
            SetStatusTone(FacmStatusTone.Warning);
            _queryCancellation.Cancel();
            _cancel.Enabled = false;
            UpdateStatusText();
        }

        // An active request disposes its source only after all awaited work settles.
        private void ReleaseLookupResources()
        {
            if (_resourcesReleased) return;
            _resourcesReleased = true;
            FacmThemeRuntime.ThemeChanged -= RefreshLookupPalette;
            try { _queryCancellation?.Cancel(); }
            finally
            {
                if (_elapsedTimer != null)
                {
                    _elapsedTimer.Stop();
                    _elapsedTimer.Dispose();
                }
                if (_resultImage != null && !_resultImage.IsDisposed)
                {
                    var image = _resultImage.Image;
                    _resultImage.Image = null;
                    image?.Dispose();
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            try { if (disposing) ReleaseLookupResources(); }
            finally { base.Dispose(disposing); }
        }

        private void UpdateElapsed(object sender, EventArgs e) { UpdateStatusText(); }

        private void UpdateStatusText(bool includeElapsed = true)
        {
            if (IsDisposed) return;
            if (includeElapsed && _busy)
            {
                var elapsed = DateTime.UtcNow - _queryStartedAt;
                _status.Text = _stageText + "  ·  " + elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";
            }
            else _status.Text = _stageText;
        }

        private void QueryKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (!_busy) _ = SearchAsync();
        }

        private static Button CreateButton(string text, Rectangle bounds, FacmButtonTone tone)
        {
            return new FacmActionButton
            {
                Text = text,
                AccessibleName = text,
                Location = bounds.Location,
                Size = bounds.Size,
                Tone = tone,
                TabStop = true,
                Font = new Font(FacmThemeRuntime.Current.FontName, 9.5F, FontStyle.Bold)
            };
        }

        private static Bitmap CreateEmptyCard()
        {
            var result = new MayhemChampionResult
            {
                ChampionName = MayhemUiCopy.EmptyCard,
                Patch = "—",
                Tier = "—",
                BalanceSummary = MayhemUiCopy.EmptyBalance
            };
            return MayhemCardRenderer.RenderForSmokeTest(result);
        }
    }
}
