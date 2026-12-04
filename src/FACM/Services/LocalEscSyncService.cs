using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FACM.Online;

namespace FACM.Services
{
    internal sealed class LocalEscSyncService : IDisposable
    {
        private readonly AppSettings _settings;
        private readonly LocalEscProfileStore _store;
        private readonly Func<CancellationToken, string> _locate;
        private readonly Func<int, CancellationToken, Task> _delay;
        private readonly Func<bool> _persistSettings;
        private readonly object _observation = new object();
        private readonly SemaphoreSlim _operations = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private CancellationTokenSource _pending;
        private string _account;
        private string _result = "idle";
        private bool _disposed;

        internal static LocalEscSyncService Current { get; private set; }
        internal event Action Changed;

        internal LocalEscSyncService(AppSettings settings)
            : this(settings, RuntimePaths.BaseDirectory, token => EscGameDirectoryLocator.Find(settings.GamePath, token),
                (milliseconds, token) => Task.Delay(milliseconds, token), () => settings.TrySave())
        { }

        private LocalEscSyncService(AppSettings settings, string root, Func<CancellationToken, string> locate,
            Func<int, CancellationToken, Task> delay, Func<bool> persistSettings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _store = new LocalEscProfileStore(root);
            _locate = locate;
            _delay = delay;
            _persistSettings = persistSettings;
            if (Current != null) throw new InvalidOperationException("Local ESC sync already initialized.");
            Current = this;
        }

        internal bool Enabled { get { return _settings.LocalEscAutoApplyEnabled; } }

        private bool CloudConflict
        {
            get { return !_settings.LocalOnlyMode && _settings.GameAutoRestoreEnabled &&
                GgmanAccountSession.Current != null; }
        }

        internal object Snapshot()
        {
            EscSettingsBundle primary = null;
            var invalid = false;
            try { primary = _store.Read(); }
            catch (Exception) { invalid = true; }
            string result;
            lock (_observation) result = _result;
            return new
            {
                type = "local-esc-state",
                enabled = _settings.LocalEscAutoApplyEnabled,
                exists = primary != null,
                invalid,
                savedAt = primary?.CreatedAtUtc,
                files = primary?.Files.Count ?? 0,
                conflict = CloudConflict,
                result
            };
        }

        private string Publish(string result)
        {
            lock (_observation)
            {
                if (_disposed) return result;
                _result = result;
            }
            var changed = Changed;
            if (changed != null)
                foreach (Action handler in changed.GetInvocationList())
                    try { handler(); } catch (Exception error)
                    { AppLog.Info("Local ESC state notification deferred: " + error.GetType().Name); }
            return result;
        }

        internal void SetEnabled(bool enabled)
        {
            if (_disposed) return;
            if (enabled && CloudConflict) { Publish("conflict"); return; }
            var prior = _settings.LocalEscAutoApplyEnabled;
            if (prior == enabled) return;
            _settings.LocalEscAutoApplyEnabled = enabled;
            if (!_persistSettings())
            {
                _settings.LocalEscAutoApplyEnabled = prior;
                Publish("settings-failed");
                return;
            }
            lock (_observation)
            {
                _account = null;
                _pending?.Cancel();
            }
            Publish(enabled ? "enabled" : "disabled");
        }

        internal async Task<string> ExecuteAsync(bool save, string selectedDirectory = null)
        {
            if (_disposed) return "unavailable";
            lock (_observation) _pending?.Cancel();
            try
            {
                return await ExecuteCoreAsync(save, _lifetime.Token, selectedDirectory).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { return "cancelled"; }
            catch (Exception error)
            {
                AppLog.Info("Local ESC action failed: " + error.GetType().Name);
                return Publish("failed");
            }
        }

        private async Task<string> ExecuteCoreAsync(bool save, CancellationToken token, string selectedDirectory = null)
        {
            await _operations.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!save && CloudConflict) return Publish("conflict");
                if (!save && _store.Read() == null) return Publish("missing");
                Publish("working");
                var directory = await Task.Run(() => string.IsNullOrWhiteSpace(selectedDirectory)
                    ? _locate(token) : EscGameDirectoryLocator.ResolveCandidate(selectedDirectory), token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(directory)) return Publish("directory-missing");
                token.ThrowIfCancellationRequested();
                if (save)
                {
                    await Task.Run(() => _store.Save(directory), token).ConfigureAwait(false);
                    return Publish("saved");
                }
                else
                {
                    var changed = await Task.Run(() =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (CloudConflict) throw new InvalidOperationException("Cloud restore is enabled.");
                        return _store.Apply(directory, token);
                    }, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return Publish(changed ? "applied" : "unchanged");
                }
            }
            finally { _operations.Release(); }
        }

        // Called by the existing bounded summoner observer, including local-only mode.
        internal Task ObserveAccount(string account)
        {
            CancellationTokenSource source;
            lock (_observation)
            {
                if (_disposed) return Task.CompletedTask;
                if (!_settings.LocalEscAutoApplyEnabled || CloudConflict) account = null;
                if (string.Equals(_account, account, StringComparison.Ordinal)) return Task.CompletedTask;
                _account = account;
                _pending?.Cancel();
                if (string.IsNullOrEmpty(account)) return Task.CompletedTask;
                source = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _pending = source;
            }
            return ApplyOnLoginAsync(source);
        }

        private async Task ApplyOnLoginAsync(CancellationTokenSource source)
        {
            try
            {
                var token = source.Token;
                await _delay(2000, token).ConfigureAwait(false);
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    token.ThrowIfCancellationRequested();
                    if (!_settings.LocalEscAutoApplyEnabled || CloudConflict) return;
                    try
                    {
                        var result = await ExecuteCoreAsync(false, token).ConfigureAwait(false);
                        if (result != "directory-missing" || attempt == 2) return;
                        await _delay(1500, token).ConfigureAwait(false);
                    }
                    catch (IOException) when (attempt < 2)
                    {
                        await _delay(1500, token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                lock (_observation)
                    if (ReferenceEquals(_pending, source) && _settings.LocalEscAutoApplyEnabled)
                        Publish("cancelled");
            }
            catch (Exception error)
            {
                AppLog.Info("Local ESC automatic application failed: " + error.GetType().Name);
                lock (_observation)
                    if (ReferenceEquals(_pending, source)) Publish("failed");
            }
            finally
            {
                lock (_observation)
                {
                    if (ReferenceEquals(_pending, source)) _pending = null;
                    source.Dispose();
                }
            }
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-LocalEscLogin-" + Guid.NewGuid().ToString("N"));
            var directory = Path.Combine(root, "Game", "Config");
            Directory.CreateDirectory(directory);
            try
            {
                var file = Path.Combine(directory, "input.ini");
                File.WriteAllText(file, "[Game]\\nA=1\\n");
                var settings = new AppSettings { LocalOnlyMode = true };
                var saveAccepted = true;
                using (var service = new LocalEscSyncService(settings, root, token => directory,
                    (milliseconds, token) => Task.Delay(0, token), () => saveAccepted))
                {
                    service.ExecuteAsync(true).GetAwaiter().GetResult();
                    File.WriteAllText(file, "[Game]\\nA=2\\n");
                    service.ObserveAccount("A").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=2"))
                        throw new InvalidOperationException("Local ESC automatic application was not opt-in.");
                    saveAccepted = false;
                    service.SetEnabled(true);
                    if (settings.LocalEscAutoApplyEnabled)
                        throw new InvalidOperationException("Failed setting write enabled local ESC.");
                    saveAccepted = true;
                    service.SetEnabled(true);
                    if (!AppSettings.ParseLines(settings.BuildLines()).LocalEscAutoApplyEnabled)
                        throw new InvalidOperationException("Local ESC setting did not round-trip.");
                    service.ObserveAccount("A").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=1"))
                        throw new InvalidOperationException("First verified account did not restore local ESC.");
                    File.WriteAllText(file, "[Game]\\nA=3\\n");
                    service.ObserveAccount("A").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=3"))
                        throw new InvalidOperationException("Duplicate observation overwrote current settings.");
                    service.ObserveAccount("B").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=1"))
                        throw new InvalidOperationException("Account switch did not restore local ESC.");
                    File.WriteAllText(file, "[Game]\\nA=4\\n");
                    service.ObserveAccount("A").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=1"))
                        throw new InvalidOperationException("Return to previous account was not a new observation.");
                    File.WriteAllText(file, "[Game]\\nA=5\\n");
                    service.ObserveAccount(null).GetAwaiter().GetResult();
                    service.ObserveAccount("A").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=1"))
                        throw new InvalidOperationException("Reconnect was not a new observation.");
                    service.SetEnabled(false);
                    File.WriteAllText(file, "[Game]\\nA=6\\n");
                    service.ObserveAccount("C").GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=6"))
                        throw new InvalidOperationException("Disabled local ESC wrote files.");
                }

                settings.LocalEscAutoApplyEnabled = true;
                using (var service = new LocalEscSyncService(settings, root, token => directory,
                    (milliseconds, token) => Task.Delay(Timeout.Infinite, token), () => true))
                {
                    var pending = service.ObserveAccount("A");
                    service.ObserveAccount(null).GetAwaiter().GetResult();
                    pending.GetAwaiter().GetResult();
                    if (!File.ReadAllText(file).Contains("A=6"))
                        throw new InvalidOperationException("Disconnected account wrote files after cancellation.");
                }
            }
            finally { Directory.Delete(root, true); }
        }

        public void Dispose()
        {
            lock (_observation)
            {
                if (_disposed) return;
                _disposed = true;
                _pending?.Cancel();
                _lifetime.Cancel();
                Current = null;
            }
        }
    }
}
