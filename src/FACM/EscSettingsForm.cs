using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.Online;
using FACM.Services;
using FACM.Theming;

namespace FACM
{
    internal sealed class EscSettingsForm : Form
    {
        private readonly UiTextCatalog _ui;
        private const int DirectoryTop = 130;
        private readonly TextBox _directory;
        private readonly Label _status;
        private readonly Button[] _actions;
        private readonly FacmGlassPanel _actionsSurface;
        private readonly Button _probe;
        private readonly Button _browse;
        private readonly Button _autoDetect;
        private readonly Label _note;
        private readonly CheckBox _autoApply;
        private readonly Button _legacyRestore;
        private bool _syncingAuto;
        private readonly string _configuredGameRoot;
        private bool _detecting;
        private int _directoryChoiceVersion;
        private int _detectionChoiceVersion;
        private bool DirectoryPending => _detecting && _detectionChoiceVersion == _directoryChoiceVersion;
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private bool _busy;

        internal EscSettingsForm(UiTextCatalog ui, string suggestedGameRoot)
        {
            _ui = ui ?? UiTextCatalog.Load();
            _configuredGameRoot = suggestedGameRoot;
            Text = _ui.AppName + " · " + _ui.Get(UiTextKeys.EscSettingsTitle);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font(FacmThemeRuntime.Current.FontName, 9F);
            BackColor = FacmDesignSystem.Canvas;
            ForeColor = FacmDesignSystem.Text;
            ShowInTaskbar = false;
            ClientSize = new Size(630, 380);
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;

            var title = NewLabel(_ui.Get(UiTextKeys.EscSettingsTitle), 16, 15, 590, 34, true);
            var hint = NewLabel(_ui.Get(UiTextKeys.EscPrimaryHint), 16, 49, 596, 41);
            var folderLabel = NewLabel(_ui.Get(UiTextKeys.EscSettingsFolder), 16, 102, 580, 22);
            _directory = new TextBox
            {
                Location = new Point(16, DirectoryTop),
                Size = new Size(357, 26),
                ReadOnly = true,
                TabStop = true
            };
            _directory.Text = EscGameDirectoryLocator.ResolveCandidate(suggestedGameRoot) ?? string.Empty;

            _autoDetect = NewButton(UiTextKeys.EscSettingsDetect, 381, 127, 112);
            _autoDetect.Click += async delegate { await DetectDirectoryAsync(); };
            _browse = NewButton(UiTextKeys.EscSettingsBrowse, 507, 127, 107);
            _browse.Click += delegate
            {
                using (var picker = new FolderBrowserDialog
                {
                    Description = _ui.Get(UiTextKeys.EscSettingsFolder),
                    ShowNewFolderButton = false,
                    SelectedPath = Directory.Exists(_directory.Text) ? _directory.Text : string.Empty
                })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var selected = EscGameDirectoryLocator.ResolveCandidate(picker.SelectedPath);
                        if (selected == null)
                            throw new InvalidOperationException(_ui.Get(UiTextKeys.EscSettingsNotFound));
                        AcceptManualDirectory(selected);
                    }
                    catch (Exception exception) { ShowFailure(exception); }
                }
            };

            _actions = new[]
            {
                NewButton(UiTextKeys.EscPrimarySave, 16, 180, 141),
                NewButton(UiTextKeys.EscPrimaryApply, 169, 180, 141),
                NewButton(UiTextKeys.EscSettingsCloudUpload, 322, 180, 141),
                NewButton(UiTextKeys.EscSettingsCloudRestore, 475, 180, 139)
            };
            var authenticated = GgmanAccountSession.Current != null;
            _actions[2].Enabled = authenticated;
            _actions[3].Enabled = authenticated;
            _actions[2].Visible = false;
            _actions[3].Visible = false;
            _actions[0].Click += async delegate { await RunPrimaryAsync(true); };
            _actions[1].Click += async delegate { await RunPrimaryAsync(false); };
            _actions[2].Click += async delegate { await TransferCloudAsync(true); };
            _actions[3].Click += async delegate { await TransferCloudAsync(false); };

            _actionsSurface = new FacmGlassPanel
            {
                BackColor = FacmDesignSystem.Surface,
                DrawBorder = true,
                Radius = FacmDesignSystem.CardRadius,
                TabStop = false
            };

            _probe = NewButton(UiTextKeys.EscSettingsProbe, 16, 231, 160);
            _probe.Enabled = authenticated;
            _probe.Visible = false;
            _probe.Click += async delegate { await ProbeCloudAsync(); };

            _autoApply = new CheckBox
            {
                Text = _ui.Get(UiTextKeys.EscPrimaryAuto),
                AccessibleName = _ui.Get(UiTextKeys.EscPrimaryAuto),
                Checked = LocalEscSyncService.Current?.Enabled == true,
                Enabled = LocalEscSyncService.Current != null,
                AutoSize = false
            };
            _autoApply.CheckedChanged += delegate
            {
                if (_syncingAuto) return;
                var service = LocalEscSyncService.Current;
                if (service == null) return;
                var requested = _autoApply.Checked;
                service.SetEnabled(requested);
                RefreshAutoApply();
                if (requested != service.Enabled) SetStatus(_ui.Get(UiTextKeys.EscPrimaryFailed));
            };
            _legacyRestore = NewButton(UiTextKeys.EscPrimaryLegacy, 450, 243, 164);
            _legacyRestore.Click += delegate { RestoreLocal(); };
            _note = NewLabel(_ui.Get(UiTextKeys.EscPrimaryNote), 16, 280, 590, 30);
            _note.ForeColor = FacmDesignSystem.TextMuted;
            _status = NewLabel(_ui.Get(UiTextKeys.EscSettingsReady), 16, 312, 595, 55);
            _status.AutoEllipsis = true;

            Controls.Add(title);
            Controls.Add(hint);
            Controls.Add(folderLabel);
            Controls.Add(_directory);
            Controls.Add(_autoDetect);
            Controls.Add(_browse);
            Controls.Add(_actionsSurface);
            foreach (var action in _actions) Controls.Add(action);
            _actionsSurface.Controls.Add(_actions[0]);
            _actionsSurface.Controls.Add(_actions[1]);
            Controls.Add(_probe);
            Controls.Add(_autoApply);
            Controls.Add(_legacyRestore);
            Controls.Add(_note);
            Controls.Add(_status);
            Activated += delegate { if (!_busy) SetBusy(false); };
            ClientSizeChanged += delegate { LayoutEscPanel(); };
            Shown += async delegate { await DetectDirectoryAsync(); };
            Disposed += delegate { _cancellation.Cancel(); _cancellation.Dispose(); };
            LayoutEscPanel();
        }

        private void AcceptManualDirectory(string selected)
        {
            // Even re-selecting the same validated path supersedes a pending lookup.
            _directoryChoiceVersion++;
            _directory.Text = selected;
            SetStatus(_ui.Get(UiTextKeys.ShellDirectoryReady));
            RefreshAccountActions();
        }

        private Task DetectDirectoryAsync()
        {
            return DetectDirectoryCoreAsync(() => Task.Run(() =>
                EscGameDirectoryLocator.Find(_configuredGameRoot, _cancellation.Token), _cancellation.Token));
        }

        private async Task DetectDirectoryCoreAsync(Func<Task<string>> locate)
        {
            if (_busy || _detecting || IsDisposed) return;
            _detecting = true;
            _detectionChoiceVersion = _directoryChoiceVersion;
            RefreshAccountActions();
            SetStatus(_ui.Get(UiTextKeys.EscSettingsDetecting));
            try
            {
                var found = await locate();
                if (IsDisposed || _cancellation.IsCancellationRequested || _busy || !DirectoryPending) return;
                if (!string.IsNullOrWhiteSpace(found))
                {
                    _directory.Text = found;
                    SetStatus(_ui.Get(UiTextKeys.EscSettingsDetected));
                }
                else
                    SetStatus(_ui.Get(UiTextKeys.EscSettingsNotFound));
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                if (!IsDisposed && !_cancellation.IsCancellationRequested && !_busy && DirectoryPending)
                    ShowFailure(exception);
            }
            finally
            {
                _detecting = false;
                RefreshAccountActions();
            }
        }

        // The directory row's Y is scaled only by WinForms. Use this existing
        // anchor so a later reflow never compounds scaling or resets rows to 96 DPI.
        private int ScaledRow(int value)
        {
            return (int)Math.Round(value * Math.Max(1d, _directory.Top / (double)DirectoryTop));
        }

        private int ExtraActionRow(int width)
        {
            // Reserve room for the longer of the two local configuration actions.
            return (width - 76) / 2 < ScaledRow(112) ? ScaledRow(41) : 0;
        }

        private int ExtraRecoveryRow(int width)
        {
            // Below the combined minimum for the checkbox and restore button, stack them.
            return width - 46 < ScaledRow(124) + ScaledRow(84) ? ScaledRow(40) : 0;
        }

        internal void ArrangeEmbedded(int left, int top, int width)
        {
            SetBounds(left, top, width, ScaledRow(352) + ExtraActionRow(width) + ExtraRecoveryRow(width));
            LayoutEscPanel();
        }

        private void LayoutEscPanel()
        {
            if (_directory == null || _actions == null || _probe == null) return;
            var width = Math.Max(390, ClientSize.Width);
            // Keep a usable path field and both actions fully inside the narrow card.
            var maxAction = (width - _directory.Left - 100 - 8 - 14 - 16) / 2;
            var browseWidth = Math.Min(maxAction, ScaledRow(107));
            var detectWidth = Math.Min(maxAction, ScaledRow(112));
            _browse.SetBounds(width - 16 - browseWidth, ScaledRow(127), browseWidth, ScaledRow(35));
            _autoDetect.SetBounds(_browse.Left - 14 - detectWidth, _browse.Top, detectWidth, _browse.Height);
            _directory.Width = _autoDetect.Left - _directory.Left - 8;
            var extra = ExtraActionRow(width);
            _actionsSurface.SetBounds(16, ScaledRow(174), width - 32, ScaledRow(66) + extra);
            var inner = _actionsSurface.Width - 32;
            var buttonWidth = extra == 0 ? (inner - 12) / 2 : inner;
            _actions[0].SetBounds(16, ScaledRow(16), buttonWidth, ScaledRow(35));
            _actions[1].SetBounds(extra == 0 ? 28 + buttonWidth : 16, ScaledRow(16) + extra, buttonWidth, ScaledRow(35));
            var recovery = ExtraRecoveryRow(width);
            var restoreWidth = recovery > 0 ? width - 32 : Math.Min(ScaledRow(164), width - 46 - ScaledRow(124));
            _autoApply.SetBounds(16, ScaledRow(246) + extra,
                recovery > 0 ? width - 32 : width - 46 - restoreWidth, ScaledRow(30));
            extra += recovery;
            _legacyRestore.SetBounds(width - 16 - restoreWidth, ScaledRow(243) + extra, restoreWidth, ScaledRow(32));
            _note.SetBounds(16, ScaledRow(280) + extra, width - 32, ScaledRow(30));
            _status.SetBounds(16, ScaledRow(312) + extra, width - 32, Math.Max(ScaledRow(34), ClientSize.Height - ScaledRow(316) - extra));
        }

        private Label NewLabel(string text, int x, int y, int width, int height, bool heading = false)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, height),
                Font = new Font(Font.FontFamily, heading ? 15F : 9.5F,
                    heading ? FontStyle.Bold : FontStyle.Regular),
                AutoEllipsis = false,
                ForeColor = FacmDesignSystem.Text,
                BackColor = Color.Transparent
            };
        }

        private Button NewButton(string key, int x, int y, int width)
        {
            return new FacmActionButton
            {
                Text = _ui.Get(key),
                Location = new Point(x, y),
                Size = new Size(width, 35),
                Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold),
                AccessibleName = _ui.Get(key),
                Tone = (key == UiTextKeys.EscSettingsCloudUpload ||
                    key == UiTextKeys.EscSettingsLocalSave || key == UiTextKeys.EscPrimarySave)
                        ? FacmButtonTone.Primary : FacmButtonTone.Secondary
            };
        }

        internal string CurrentConfigDirectory
        {
            get { return _directory.Text; }
        }

        private string RequireDirectory()
        {
            return EscSettingsBackup.FindConfigDirectory(_directory.Text);
        }

        private async Task RunPrimaryAsync(bool save)
        {
            if (_busy || IsDisposed) return;
            var service = LocalEscSyncService.Current;
            if (service == null) { SetStatus(_ui.Get(UiTextKeys.EscPrimaryUnavailable)); return; }
            if (save && File.Exists(Path.Combine(RuntimePaths.BaseDirectory, "esc-primary.json")) &&
                MessageBox.Show(this, _ui.Get(UiTextKeys.EscPrimaryConfirm), Text, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            SetBusy(true);
            try
            {
                var result = await service.ExecuteAsync(save, _directory.Text);
                if (IsDisposed) return;
                var key = result == "saved" ? UiTextKeys.EscPrimarySaved :
                    result == "applied" ? UiTextKeys.EscPrimaryApplied :
                    result == "unchanged" ? UiTextKeys.EscPrimaryUnchanged :
                    result == "missing" ? UiTextKeys.EscPrimaryMissing :
                    result == "conflict" ? UiTextKeys.EscPrimaryConflict :
                    result == "directory-missing" ? UiTextKeys.EscSettingsNotFound :
                    result == "unavailable" ? UiTextKeys.EscPrimaryUnavailable :
                    result == "cancelled" ? UiTextKeys.EscSettingsCancelled : UiTextKeys.EscPrimaryFailed;
                SetStatus(_ui.Get(key));
            }
            catch (Exception error) { if (!IsDisposed) ShowFailure(error); }
            finally { if (!IsDisposed) SetBusy(false); }
        }

        private void RefreshAutoApply()
        {
            if (_autoApply == null) return;
            _syncingAuto = true;
            try
            {
                var service = LocalEscSyncService.Current;
                _autoApply.Checked = service?.Enabled == true;
                _autoApply.Enabled = !_busy && service != null;
            }
            finally { _syncingAuto = false; }
        }

        private void RestoreLocal()
        {
            try
            {
                var directory = RequireDirectory();
                using (var picker = new OpenFileDialog
                {
                    Title = _ui.Get(UiTextKeys.EscSettingsPickBackup),
                    Filter = "GGman ESC backup (*.json)|*.json",
                    Multiselect = false,
                    CheckFileExists = true,
                    InitialDirectory = Path.Combine(RuntimePaths.DataDirectory, "esc-backups")
                })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    var bundle = EscSettingsBackup.ReadLocal(picker.FileName);
                    ApplyAfterConfirmation(bundle, directory);
                }
            }
            catch (Exception exception) { ShowFailure(exception); }
        }

        private void ApplyAfterConfirmation(EscSettingsBundle bundle, string directory)
        {
            var names = string.Join("、", bundle.Files.Select(file => file.Name));
            var prompt = string.Format(_ui.Get(UiTextKeys.EscSettingsRestoreConfirm), names);
            if (MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                SetStatus(_ui.Get(UiTextKeys.EscSettingsCancelled));
                return;
            }
            var recovery = EscSettingsBackup.Restore(bundle, directory);
            SetStatus(string.Format(_ui.Get(UiTextKeys.EscSettingsRestored), recovery));
        }

        private async Task ProbeCloudAsync()
        {
            if (_busy || IsDisposed) return;
            GgmanAccountIdentity account;
            try { account = GgmanEscCloudClient.RequireRegisteredSession(); }
            catch (Exception exception) { ShowFailure(exception); return; }

            SetBusy(true);
            try
            {
                using (var client = new GgmanEscCloudClient())
                {
                    var revision = await client.CheckReadOnlyAccessAsync(account, _cancellation.Token);
                    if (IsDisposed || _cancellation.IsCancellationRequested) return;
                    AssertSessionStillValid(account);
                    SetStatus(string.Format(_ui.Get(UiTextKeys.EscSettingsProbePassed),
                        revision == 0 ? _ui.Get(UiTextKeys.EscSettingsProbeEmpty) :
                            revision.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) SetStatus(_ui.Get(UiTextKeys.EscSettingsCancelled));
            }
            catch (Exception exception) { if (!IsDisposed) ShowFailure(exception); }
            finally { if (!IsDisposed) SetBusy(false); }
        }

        private async Task TransferCloudAsync(bool upload)
        {
            if (_busy || IsDisposed) return;
            GgmanAccountIdentity account;
            EscSettingsBundle local = null;
            string directory;
            try
            {
                account = GgmanEscCloudClient.RequireRegisteredSession();
                directory = RequireDirectory();
                if (upload)
                {
                    local = EscSettingsBackup.Capture(directory);
                    EscSettingsBackup.SaveLocal(local, "before-upload");
                }
            }
            catch (Exception exception) { ShowFailure(exception); return; }

            SetBusy(true);
            try
            {
                using (var client = new GgmanEscCloudClient())
                {
                    var existing = await client.GetAsync(account, _cancellation.Token);
                    if (IsDisposed || _cancellation.IsCancellationRequested) return;
                    AssertSessionStillValid(account);
                    if (upload)
                    {
                        var message = string.Format(_ui.Get(UiTextKeys.EscSettingsUploadConfirm),
                            existing == null ? 0L : existing.Version,
                            string.Join("、", local.Files.Select(file => file.Name)));
                        if (MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        {
                            SetStatus(_ui.Get(UiTextKeys.EscSettingsCancelled));
                            return;
                        }
                        AssertSessionStillValid(account);
                        var revision = await client.SetAsync(account, local,
                            existing == null ? 0L : existing.Version, _cancellation.Token);
                        if (!IsDisposed)
                            SetStatus(string.Format(_ui.Get(UiTextKeys.EscSettingsUploaded), revision));
                    }
                    else if (existing == null)
                    {
                        SetStatus(_ui.Get(UiTextKeys.EscSettingsCloudEmpty));
                    }
                    else
                    {
                        AssertSessionStillValid(account);
                        var names = string.Join("、", existing.Bundle.Files.Select(file => file.Name));
                        var prompt = string.Format(_ui.Get(UiTextKeys.EscSettingsCloudRestoreConfirm),
                            existing.Version, existing.UpdatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), names);
                        if (MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        {
                            SetStatus(_ui.Get(UiTextKeys.EscSettingsCancelled));
                            return;
                        }
                        AssertSessionStillValid(account);
                        var recovery = EscSettingsBackup.Restore(existing.Bundle, directory);
                        SetStatus(string.Format(_ui.Get(UiTextKeys.EscSettingsRestored), recovery));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) SetStatus(_ui.Get(UiTextKeys.EscSettingsCancelled));
            }
            catch (Exception exception) { if (!IsDisposed) ShowFailure(exception); }
            finally { if (!IsDisposed) SetBusy(false); }
        }

        private static void AssertSessionStillValid(GgmanAccountIdentity expected)
        {
            var current = GgmanAccountSession.Current;
            if (expected == null || current == null ||
                !string.Equals(current.UserId, expected.UserId, StringComparison.Ordinal) ||
                !string.Equals(current.AccessToken, expected.AccessToken, StringComparison.Ordinal))
                throw new InvalidOperationException(UiTextRuntime.Text(UiTextKeys.EscSettingsSessionChanged));
        }

        internal void RefreshAccountActions()
        {
            if (!IsDisposed && !_busy) SetBusy(false);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            var directoryReady = !busy && !DirectoryPending;
            for (var index = 0; index < _actions.Length; index++)
                _actions[index].Enabled = directoryReady && (index < 2 || GgmanAccountSession.Current != null);
            _probe.Enabled = !busy && GgmanAccountSession.Current != null;
            _legacyRestore.Enabled = directoryReady;
            RefreshAutoApply();
            _browse.Enabled = !busy;
            _autoDetect.Enabled = !busy && !_detecting;
            if (busy) SetStatus(_ui.Get(UiTextKeys.EscSettingsBusy));
        }

        private void SetStatus(string value)
        {
            _status.Text = value ?? string.Empty;
        }

        private void ShowFailure(Exception exception)
        {
            SetStatus(string.Format(_ui.Get(UiTextKeys.EscSettingsOperationFailed), exception.Message));
        }
    }
}
