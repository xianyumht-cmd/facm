using System;
using System.Threading;

namespace FACM.Services
{
    internal sealed class CleanupReviewReceipt
    {
        internal CleanupSummary Summary { get; }
        internal string Token { get; }

        internal CleanupReviewReceipt(CleanupSummary summary, string token)
        {
            Summary = summary;
            Token = token;
        }
    }

    internal sealed class CleanupConfirmation
    {
        internal const string Expired = "preview-expired";
        internal const string ContextChanged = "context-changed";
        internal const string GameRunning = "game-running";

        internal CleanupResult Result { get; }
        internal string Rejection { get; }

        internal CleanupConfirmation(CleanupResult result, string rejection = null)
        {
            Result = result;
            Rejection = rejection;
        }
    }

    internal sealed class CleanupReviewSession
    {
        private readonly object _sync = new object();
        private readonly Func<string, CleanupPlan> _scan;
        private readonly Func<string, string> _resolveValidRoot;
        private readonly Func<bool> _administrator;
        private readonly Func<bool> _gameRunning;
        private readonly Func<CleanupPlan, CleanupResult> _execute;
        private readonly Func<DateTime> _utcNow;
        private int _revision;
        private CleanupPlan _plan;
        private string _token;
        private DateTime _expires;
        private Timer _expiryTimer;

        internal CleanupReviewSession(Func<string, CleanupPlan> scan, Func<string, string> resolveValidRoot,
            Func<bool> administrator, Func<bool> gameRunning, Func<CleanupPlan, CleanupResult> execute,
            Func<DateTime> utcNow = null)
        {
            _scan = scan;
            _resolveValidRoot = resolveValidRoot;
            _administrator = administrator;
            _gameRunning = gameRunning;
            _execute = execute;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        internal int Reset()
        {
            lock (_sync) return ResetLocked();
        }

        private int ResetLocked()
        {
            _expiryTimer?.Dispose();
            _expiryTimer = null;
            _plan = null;
            _token = null;
            return ++_revision;
        }

        internal CleanupReviewReceipt Prepare(string selectedRoot, int revision)
        {
            lock (_sync)
            {
                if (revision != _revision) return null;
            }
            var plan = _scan(selectedRoot);
            lock (_sync)
            {
                if (plan == null || revision != _revision) return null;
                if (plan.Summary.EligibleCount > 0)
                {
                    _plan = plan;
                    _token = Guid.NewGuid().ToString("N");
                    _expires = _utcNow().Add(SafeCleanupService.ReviewLifetime);
                    _expiryTimer?.Dispose();
                    _expiryTimer = new Timer(_ => Expire(revision), null, SafeCleanupService.ReviewLifetime, Timeout.InfiniteTimeSpan);
                }
                return new CleanupReviewReceipt(plan.Summary, _token);
            }
        }

        private void Expire(int revision)
        {
            lock (_sync)
            {
                if (revision == _revision) ResetLocked();
            }
        }

        internal CleanupConfirmation Confirm(string token, string selectedRoot)
        {
            CleanupPlan plan;
            lock (_sync)
            {
                plan = token != null && token.Length == 32 && string.Equals(_token, token, StringComparison.Ordinal) &&
                    _utcNow() < _expires ? _plan : null;
                ResetLocked();
            }

            if (plan == null) return new CleanupConfirmation(null, CleanupConfirmation.Expired);
            if (!_administrator() || !string.Equals(_resolveValidRoot(selectedRoot), plan.GameRoot, StringComparison.OrdinalIgnoreCase))
                return new CleanupConfirmation(null, CleanupConfirmation.ContextChanged);
            if (_gameRunning()) return new CleanupConfirmation(null, CleanupConfirmation.GameRunning);
            return new CleanupConfirmation(_execute(plan));
        }
    }
}
