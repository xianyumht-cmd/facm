using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Online;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    // The single workbench owns online view state; the signed updater remains the only installer.
    internal sealed class UnifiedWorkspaceOnlineAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<CancellationToken, Task<OnlineSnapshot>> _fetch;
        private readonly Func<bool> _centerAvailable;
        private readonly Action _exit;
        private readonly AppSettings _settings;
        private readonly Action _installSettled;
        private CancellationTokenSource _read;
        private CancellationTokenSource _install;
        private int _generation;
        private OnlineSnapshot _snapshot;
        private DateTime _checkedUtc;
        private bool _installing;
        private bool _forceRequired;
        private bool _automaticPrompt;

        internal bool IsInstalling { get { return _installing; } }
        internal bool RequiresForce { get { return _forceRequired; } }

        internal UnifiedWorkspaceOnlineAdapter(Func<bool> canPublish, Action<string> publish,
            Func<CancellationToken, Task<OnlineSnapshot>> fetch, Func<bool> centerAvailable,
            Action exit, AppSettings settings, Action installSettled = null)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _fetch = fetch ?? throw new ArgumentNullException(nameof(fetch));
            _centerAvailable = centerAvailable ?? throw new ArgumentNullException(nameof(centerAvailable));
            _exit = exit ?? throw new ArgumentNullException(nameof(exit));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _installSettled = installSettled;
        }

        internal void Present(OnlineSnapshot snapshot, bool force, bool automatic)
        {
            if (_installing) return;
            _forceRequired |= force || (snapshot != null && snapshot.ForceUpdateRequired);
            _automaticPrompt = !_forceRequired && automatic;
            CancelRead();
            // Re-presenting the same cached prompt is not a new version check.
            if (snapshot == null || !ReferenceEquals(_snapshot, snapshot)) _checkedUtc = DateTime.UtcNow;
            _snapshot = snapshot ?? new OnlineSnapshot();
            SendState(_snapshot);
            CompleteAnnouncementAsync(_snapshot);
        }

        private async void CompleteAnnouncementAsync(OnlineSnapshot expected)
        {
            var pending = expected == null ? null : expected.AnnouncementPending;
            if (pending == null) return;
            try
            {
                var announcement = await pending;
                if (!ReferenceEquals(expected, _snapshot)) return;
                expected.Announcement = announcement;
                expected.AnnouncementPending = null;
                SendState(expected, announcementOnly: true);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            { AppLog.Info("Unified announcement fetch failed: " + exception.GetType().Name); }
        }

        internal void ExitForced()
        {
            if (!_forceRequired) return;
            if (_installing) CancelInstallation();
            _exit();
        }

        internal void OpenAnnouncementLink()
        {
            if (!_canPublish() || _installing) return;
            var announcement = _snapshot == null ? null : _snapshot.Announcement;
            var url = announcement == null || !announcement.Enabled ? null : announcement.LinkUrl;
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
                return;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified announcement link failed: " + exception.GetType().Name);
                PostStatus("link-failed");
            }
        }

        internal void SyncInitialState()
        {
            if (_snapshot != null && _read == null) SendState(_snapshot);
            else StartRead();
        }

        internal void StartRead()
        {
            if (!_canPublish() || _installing) return;
            CancelRead();
            _snapshot = null;
            _checkedUtc = DateTime.MinValue;
            PostStatus("checking");
            var source = new CancellationTokenSource();
            _read = source;
            ReadAsync(source, _generation);
        }

        private async void ReadAsync(CancellationTokenSource source, int generation)
        {
            try
            {
                var snapshot = await _fetch(source.Token);
                if (!ReadCurrent(source, generation)) return;
                _snapshot = snapshot;
                _checkedUtc = DateTime.UtcNow;
                _forceRequired |= snapshot != null && snapshot.ForceUpdateRequired;
                SendState(snapshot);
                CompleteAnnouncementAsync(snapshot);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AppLog.Info("Unified online check failed: " + exception.GetType().Name);
                if (ReadCurrent(source, generation)) PostStatus("unavailable");
            }
            finally
            {
                if (ReferenceEquals(_read, source)) _read = null;
                source.Dispose();
            }
        }

        private bool ReadCurrent(CancellationTokenSource source, int generation)
        {
            return _canPublish() && !source.IsCancellationRequested &&
                ReferenceEquals(source, _read) && generation == _generation;
        }

        private static bool IsInstallCheckExpired(DateTime checkedUtc, DateTime nowUtc)
        {
            return nowUtc - checkedUtc > TimeSpan.FromMinutes(10);
        }

        private void SendState(OnlineSnapshot snapshot, bool announcementOnly = false)
        {
            if (!_canPublish()) return;
            var announcement = snapshot == null || snapshot.Announcement == null ||
                !snapshot.Announcement.Enabled ? null : snapshot.Announcement;
            Uri link;
            var hasAnnouncementLink = announcement != null &&
                Uri.TryCreate(announcement.LinkUrl, UriKind.Absolute, out link) &&
                link.Scheme == Uri.UriSchemeHttps;
            var notice = announcement == null ? null : new { title = announcement.Title, body = announcement.Body };
            if (announcementOnly || _installing)
            {
                _publish(new JavaScriptSerializer().Serialize(new
                {
                    type = "online-announcement", announcementLink = hasAnnouncementLink, announcement = notice
                }));
                return;
            }
            var eligible = OnlineCenterForm.CanInstallUpdateForSmokeTest(snapshot);
            var expired = eligible && IsInstallCheckExpired(_checkedUtc, DateTime.UtcNow);
            var canInstall = eligible && !expired && _centerAvailable();
            var automaticPrompt = _automaticPrompt && canInstall;
            _automaticPrompt = false;
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "online-state",
                current = snapshot == null || snapshot.CurrentVersion == null ? null : snapshot.CurrentVersion.ToString(),
                latest = snapshot == null || snapshot.LatestVersion == null ? null : snapshot.LatestVersion.ToString(),
                error = snapshot == null || !string.IsNullOrWhiteSpace(snapshot.ErrorMessage),
                available = snapshot != null && snapshot.UpdateAvailable,
                forced = _forceRequired || (snapshot != null && snapshot.ForceUpdateRequired),
                canInstall, automaticPrompt, expired,
                notes = snapshot == null || snapshot.Update == null ? null : snapshot.Update.ReleaseNotes,
                source = snapshot == null ? null : snapshot.MetadataSourceName,
                autoEnabled = _settings.AutoUpdateEnabled,
                announcementLink = hasAnnouncementLink,
                announcement = notice
            }));
        }

        internal void ApplyAutoSetting(string value)
        {
            if (!_canPublish() || _installing || _forceRequired ||
                (value != "true" && value != "false")) return;
            try
            {
                _settings.AutoUpdateEnabled = value == "true";
                _settings.Save();
                if (_snapshot != null) SendState(_snapshot);
                else PostStatus("saved");
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified update preference save failed: " + exception.GetType().Name);
                PostStatus("failed");
            }
        }

        internal async void Install()
        {
            if (!_canPublish() || _installing || !_centerAvailable() ||
                !OnlineCenterForm.CanInstallUpdateForSmokeTest(_snapshot)) return;
            if (IsInstallCheckExpired(_checkedUtc, DateTime.UtcNow))
            { PostStatus("expired"); return; }
            var manifest = _snapshot.Update;
            _installing = true;
            var source = new CancellationTokenSource();
            _install = source;
            PostStatus("downloading");
            try
            {
                var progress = new Progress<int>(value =>
                {
                    if (_canPublish() && ReferenceEquals(_install, source)) PostProgress(value);
                });
                var package = await UpdateInstaller.DownloadAsync(manifest, progress, source.Token);
                if (!_canPublish() || source.IsCancellationRequested ||
                    !ReferenceEquals(_install, source)) return;
                PostStatus("installing");
                UpdateInstaller.StartReplacement(package);
                _exit();
            }
            catch (OperationCanceledException) { PostStatus("canceled"); }
            catch (Exception exception)
            {
                AppLog.Error("Unified signed update failed", exception);
                PostStatus("failed");
            }
            finally
            {
                if (ReferenceEquals(_install, source)) _install = null;
                _installing = false;
                source.Dispose();
                if (_installSettled != null) _installSettled();
            }
        }

        internal void CancelInstallation()
        {
            var source = _install;
            if (source != null && !source.IsCancellationRequested) source.Cancel();
        }

        private void PostProgress(int percent)
        {
            if (_canPublish())
                _publish(new JavaScriptSerializer().Serialize(new
                { type = "online-progress", percent = Math.Max(0, Math.Min(100, percent)) }));
        }

        private void PostStatus(string status)
        {
            if (_canPublish())
                _publish(new JavaScriptSerializer().Serialize(new { type = "online-status", status }));
        }

        internal void CancelRead()
        {
            _generation++;
            var read = _read;
            _read = null;
            if (read != null && !read.IsCancellationRequested) read.Cancel();
            var install = _install;
            _install = null;
            if (install != null && !install.IsCancellationRequested) install.Cancel();
        }

        internal static void ValidateForSmokeTest()
        {
            var posts = 0;
            var adapter = new UnifiedWorkspaceOnlineAdapter(() => true,
                delegate { posts++; }, delegate(CancellationToken token) { return Task.FromResult<OnlineSnapshot>(null); },
                () => false, delegate { }, new AppSettings());
            adapter.Present(null, true, true);
            if (!adapter.RequiresForce || adapter.IsInstalling || posts != 1)
                throw new InvalidOperationException("Forced update adapter state changed.");
            adapter.CancelRead();
            var messages = new List<Dictionary<string, object>>();
            var serializer = new JavaScriptSerializer();
            var notices = new UnifiedWorkspaceOnlineAdapter(() => true,
                json => messages.Add(serializer.Deserialize<Dictionary<string, object>>(json)),
                token => Task.FromResult<OnlineSnapshot>(null), () => true, delegate { }, new AppSettings());
            var snapshot = new OnlineSnapshot
            {
                AnnouncementPending = Task.FromResult(new AnnouncementManifest { Enabled = true, Body = "notice" })
            };
            notices.Present(snapshot, false, false);
            if (messages.Count != 2 || !Equals(messages[0]["type"], "online-state") ||
                !Equals(messages[1]["type"], "online-announcement") || messages[1].Count != 3 ||
                !Equals(messages[1]["announcementLink"], false) ||
                !Equals(((Dictionary<string, object>)messages[1]["announcement"])["body"], "notice"))
                throw new InvalidOperationException("Announcement completion replaced the update lifecycle.");
            notices._installing = true;
            notices.SyncInitialState();
            if (messages.Count != 3 || !Equals(messages[2]["type"], "online-announcement"))
                throw new InvalidOperationException("Update sync reset an active installation.");
            var validUntil = DateTime.UtcNow;
            var checkedUtc = validUntil.AddMinutes(-10);
            if (IsInstallCheckExpired(checkedUtc, validUntil) || !IsInstallCheckExpired(checkedUtc, validUntil.AddTicks(1)))
                throw new InvalidOperationException("Update check lifetime boundary changed.");
            messages.Clear();
            var candidate = new OnlineSnapshot { UpdateAvailable = true, Update = new UpdateManifest() };
            var lease = new UnifiedWorkspaceOnlineAdapter(() => true,
                json => messages.Add(serializer.Deserialize<Dictionary<string, object>>(json)),
                token => Task.FromResult(new OnlineSnapshot { UpdateAvailable = true, Update = new UpdateManifest() }),
                () => true, delegate { }, new AppSettings());
            lease.Present(candidate, true, false);
            lease._checkedUtc = DateTime.UtcNow.AddMinutes(-11);
            lease.SyncInitialState();
            lease.Present(candidate, false, true);
            lease.StartRead();
            if (messages.Count != 5 || !Equals(messages[0]["canInstall"], true) || lease.IsInstalling ||
                !Equals(messages[1]["expired"], true) || !Equals(messages[1]["canInstall"], false) ||
                !Equals(messages[2]["expired"], true) || !Equals(messages[2]["canInstall"], false) ||
                !Equals(messages[2]["forced"], true) || !Equals(messages[3]["status"], "checking") ||
                !Equals(messages[4]["expired"], false) || !Equals(messages[4]["canInstall"], true) ||
                !Equals(messages[4]["forced"], true))
                throw new InvalidOperationException("Cached update state renewed an expired installation check.");
            lease.Present(new OnlineSnapshot { ErrorMessage = "offline" }, false, false);
            if (messages.Count != 6 || !Equals(messages[5]["canInstall"], false) ||
                !Equals(messages[5]["expired"], false) || !Equals(messages[5]["forced"], true))
                throw new InvalidOperationException("An unavailable update bypassed mandatory mode.");
            var inactive = new UnifiedWorkspaceOnlineAdapter(() => false,
                delegate { throw new InvalidOperationException("Inactive online adapter published."); },
                delegate(CancellationToken token) { return Task.FromResult<OnlineSnapshot>(null); },
                () => false, delegate { }, new AppSettings());
            inactive.StartRead();
            if (inactive._read != null || inactive._generation != 0)
                throw new InvalidOperationException("Update adapter route isolation changed.");
        }
    }
}
