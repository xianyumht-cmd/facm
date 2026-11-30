using System;
using System.Threading;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    // UI owner rotates scopes as the displayed reference set changes. Each request
    // retains a lease until all asynchronous token users have returned.
    internal sealed class CompanionVisualRequestScope
    {
        private Epoch _current;
        private bool _stopped;

        internal void Renew()
        {
            if (_stopped) return;
            var prior = _current;
            _current = new Epoch();
            if (prior != null) prior.Retire();
        }

        internal Lease Acquire()
        {
            return _current == null ? null : _current.Acquire();
        }

        internal void Clear()
        {
            var prior = _current;
            _current = null;
            if (prior != null) prior.Retire();
        }

        internal void Stop()
        {
            _stopped = true;
            Clear();
        }

        internal sealed class Epoch
        {
            private readonly object _sync = new object();
            private readonly CancellationTokenSource _source = new CancellationTokenSource();
            private int _leases;
            private bool _retired, _canceling, _disposed;

            internal Lease Acquire()
            {
                lock (_sync)
                {
                    if (_retired) return null;
                    _leases++;
                    return new Lease(this, _source.Token);
                }
            }

            internal void Retire()
            {
                lock (_sync)
                {
                    if (_retired) return;
                    _retired = true;
                    _canceling = true;
                }
                try { _source.Cancel(); }
                catch (AggregateException error)
                { AppLog.Info("Companion visual cancellation callback unavailable: " + error.GetType().Name); }
                finally
                {
                    lock (_sync)
                    {
                        _canceling = false;
                        DisposeIfSettled();
                    }
                }
            }

            internal void Release()
            {
                lock (_sync)
                {
                    _leases--;
                    DisposeIfSettled();
                }
            }

            private void DisposeIfSettled()
            {
                if (!_retired || _canceling || _leases != 0 || _disposed) return;
                _disposed = true;
                _source.Dispose();
            }
        }

        internal sealed class Lease : IDisposable
        {
            private Epoch _owner;
            internal CancellationToken Token { get; private set; }

            internal Lease(Epoch owner, CancellationToken token)
            {
                _owner = owner;
                Token = token;
            }

            public void Dispose()
            {
                var owner = Interlocked.Exchange(ref _owner, null);
                if (owner != null) owner.Release();
            }
        }

        internal static void ValidateForSmokeTest()
        {
            var scope = new CompanionVisualRequestScope();
            Require(scope.Acquire() == null);
            scope.Renew();
            var first = scope.Acquire();
            var peer = scope.Acquire();
            Require(first != null && peer != null && first.Token == peer.Token);
            var callbacks = 0;
            using (first.Token.Register(() => { callbacks++; first.Dispose(); }))
            {
                scope.Renew();
                Require(first.Token.IsCancellationRequested && peer.Token.IsCancellationRequested && callbacks == 1);
                // A canceled generation's source remains usable until its last
                // asynchronous consumer has finished registering callbacks.
                using (peer.Token.Register(() => callbacks++)) Require(callbacks == 2);
                peer.Dispose();
                first.Dispose();
            }
            using (var current = scope.Acquire())
            {
                Require(current != null && !current.Token.IsCancellationRequested);
                using (current.Token.Register(() => callbacks++))
                {
                    scope.Stop();
                    scope.Stop();
                    scope.Renew();
                    Require(current.Token.IsCancellationRequested && callbacks == 3 && scope.Acquire() == null);
                }
            }

            var waiting = new CompanionVisualRequestScope();
            waiting.Renew();
            using (var gate = new SemaphoreSlim(0, 1))
            using (var request = waiting.Acquire())
            {
                var task = gate.WaitAsync(request.Token);
                waiting.Renew();
                try
                {
                    task.GetAwaiter().GetResult();
                    throw new InvalidOperationException("Obsolete visual request acquired a blocked gate.");
                }
                catch (OperationCanceledException) { }
            }
            waiting.Stop();

            var reusable = new CompanionVisualRequestScope();
            reusable.Renew();
            using (var old = reusable.Acquire())
            {
                reusable.Clear();
                Require(old.Token.IsCancellationRequested && reusable.Acquire() == null);
                reusable.Clear();
                reusable.Renew();
                using (var fresh = reusable.Acquire())
                {
                    Require(fresh != null && !fresh.Token.IsCancellationRequested && fresh.Token != old.Token);
                    using (old.Token.Register(delegate { })) { }
                }
            }
            reusable.Stop();
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Companion visual request lifetime contract failed.");
        }
    }
}
