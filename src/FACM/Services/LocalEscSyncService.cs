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
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _store = new LocalEscProfileStore(RuntimePaths.BaseDirectory);
            if (Current != null) throw new InvalidOperationException("Local ESC sync already initialized.");
            Current = this;
        }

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

        private void Publish(string result)
        {
            lock (_observation)
            {
                if (_disposed) return;
                _result = result;
            }
            var changed = Changed;
            if (changed == null) return;
            foreach (Action handler in changed.GetInvocationList())
                try { handler(); } catch (Exception error)
                { AppLog.Info("Local ESC state notification deferred: " + error.GetType().Name); }
        }

        internal void SetEnabled(bool enabled)
        {
            if (_disposed) return;
            if (enabled && CloudConflict) { Publish("conflict"); return; }
            var prior = _settings.LocalEscAutoApplyEnabled;
            if (prior == enabled) return;
            _settings.LocalEscAutoApplyEnabled = enabled;
            if (!_settings.TrySave())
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

        internal async Task ExecuteAsync(bool save)
        {
            if (_disposed) return;
            try
            {
                await ExecuteCoreAsync(save, _lifetime.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Local ESC action failed: " + error.GetType().Name);
                Publish("failed");
            }
        }

        private async Task ExecuteCoreAsync(bool save, CancellationToken token)
        {
            await _operations.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!save && CloudConflict) { Publish("conflict"); return; }
                if (!save && _store.Read() == null) { Publish("missing"); return; }
                Publish("working");
                var directory = await Task.Run(() =>
                    EscGameDirectoryLocator.Find(_settings.GamePath, token), token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(directory)) { Publish("directory-missing"); return; }
                token.ThrowIfCancellationRequested();
                if (save)
                {
                    await Task.Run(() => _store.Save(directory), token).ConfigureAwait(false);
                    Publish("saved");
                }
                else
                {
                    var changed = await Task.Run(() =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (CloudConflict) throw new InvalidOperationException("Cloud restore is enabled.");
                        return _store.Apply(directory, token);
                    }, token).ConfigureAwait(false);
                    Publish(changed ? "applied" : "unchanged");
                }
            }
            finally { _operations.Release(); }
        }

        // Called by the existing bounded summoner observer, including local-only mode.
        internal void ObserveAccount(string account)
        {
            CancellationTokenSource source;
            lock (_observation)
            {
                if (_disposed) return;
                if (!_settings.LocalEscAutoApplyEnabled || CloudConflict) account = null;
                if (string.Equals(_account, account, StringComparison.Ordinal)) return;
                _account = account;
                _pending?.Cancel();
                if (string.IsNullOrEmpty(account)) return;
                source = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                _pending = source;
            }
            _ = ApplyOnLoginAsync(source);
        }

        private async Task ApplyOnLoginAsync(CancellationTokenSource source)
        {
            try
            {
                var token = source.Token;
                await Task.Delay(2000, token).ConfigureAwait(false);
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    token.ThrowIfCancellationRequested();
                    if (!_settings.LocalEscAutoApplyEnabled || CloudConflict) return;
                    try
                    {
                        await ExecuteCoreAsync(false, token).ConfigureAwait(false);
                        return;
                    }
                    catch (IOException) when (attempt < 2)
                    {
                        await Task.Delay(1500, token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                AppLog.Info("Local ESC automatic application failed: " + error.GetType().Name);
                Publish("failed");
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
