using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.League
{
    // One gate per active exact URL, including its waiting callers. Idle URL
    // entries are retired only after all holders and waiters release ownership.
    internal sealed class PublicDataFlightRegistry
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

        private sealed class Entry
        {
            internal readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
            internal int Users;
        }

        private sealed class Lease : IDisposable
        {
            private PublicDataFlightRegistry _owner;
            private readonly string _key;
            private readonly Entry _entry;

            internal Lease(PublicDataFlightRegistry owner, string key, Entry entry)
            {
                _owner = owner; _key = key; _entry = entry;
            }

            public void Dispose()
            {
                var owner = Interlocked.Exchange(ref _owner, null);
                if (owner == null) return;
                _entry.Gate.Release();
                owner.Release(_key, _entry);
            }
        }

        internal async Task<IDisposable> EnterAsync(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Entry entry;
            lock (_sync)
            {
                if (!_entries.TryGetValue(key, out entry))
                {
                    entry = new Entry();
                    _entries.Add(key, entry);
                }
                entry.Users++;
            }
            try
            {
                await entry.Gate.WaitAsync(token).ConfigureAwait(false);
                return new Lease(this, key, entry);
            }
            catch
            {
                Release(key, entry);
                throw;
            }
        }

        private void Release(string key, Entry entry)
        {
            lock (_sync)
            {
                if (--entry.Users != 0) return;
                _entries.Remove(key);
                entry.Gate.Dispose();
            }
        }

        internal static async Task ValidateForSmokeTestAsync()
        {
            var registry = new PublicDataFlightRegistry();
            var first = await registry.EnterAsync("https://op.gg/A", CancellationToken.None).ConfigureAwait(false);
            try
            {
                using (var canceled = new CancellationTokenSource())
                {
                    var waiting = registry.EnterAsync("https://op.gg/A", canceled.Token);
                    Require(!waiting.IsCompleted && registry._entries.Count == 1);
                    using (await registry.EnterAsync("https://op.gg/a", CancellationToken.None).ConfigureAwait(false))
                        Require(registry._entries.Count == 2);
                    canceled.Cancel();
                    try
                    {
                        await waiting.ConfigureAwait(false);
                        throw new InvalidOperationException("Canceled public data waiter entered.");
                    }
                    catch (OperationCanceledException) { }
                    Require(registry._entries.Count == 1);
                }
                var peer = registry.EnterAsync("https://op.gg/A", CancellationToken.None);
                Require(!peer.IsCompleted);
                first.Dispose();
                using (await peer.ConfigureAwait(false)) Require(registry._entries.Count == 1);
            }
            finally { first.Dispose(); }
            for (var i = 0; i < 1000; i++)
                using (await registry.EnterAsync("fixture:" + i, CancellationToken.None).ConfigureAwait(false)) { }
            Require(registry._entries.Count == 0);

            // Exercise actual concurrent holders/waiters and retire/reacquire
            // races, with a bounded test deadline rather than an indefinite hang.
            var active = 0;
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                var peers = new Task[16];
                for (var i = 0; i < peers.Length; i++)
                    peers[i] = Task.Run(async () =>
                    {
                        for (var j = 0; j < 32; j++)
                        {
                            using (await registry.EnterAsync("shared", timeout.Token).ConfigureAwait(false))
                            {
                                if (Interlocked.Increment(ref active) != 1)
                                    throw new InvalidOperationException("Public request gate lost exclusion.");
                                await Task.Yield();
                                Interlocked.Decrement(ref active);
                            }
                        }
                    });
                await Task.WhenAll(peers).ConfigureAwait(false);
            }
            Require(registry._entries.Count == 0 && active == 0);
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Public data flight lifetime contract failed.");
        }
    }
}
