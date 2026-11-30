using System;
using System.Threading;

namespace FACM.Presentation.Glass
{
    // Coalesce background snapshot signals, never queue copies of obsolete UI payloads.
    internal sealed class CompanionSnapshotDispatch
    {
        private const int Idle = 0, Scheduled = 1, Stopped = 2;
        private int _state;

        internal bool TrySchedule() => Interlocked.CompareExchange(ref _state, Scheduled, Idle) == Idle;

        // Release the slot before reading the latest state: a concurrent producer
        // can request exactly one additional UI dispatch while rendering is in progress.
        internal bool TryDrain() => Interlocked.CompareExchange(ref _state, Idle, Scheduled) == Scheduled;

        internal void CancelScheduled() => Interlocked.CompareExchange(ref _state, Idle, Scheduled);

        internal void Stop() => Interlocked.Exchange(ref _state, Stopped);

        internal static void ValidateForSmokeTest()
        {
            var dispatch = new CompanionSnapshotDispatch();
            if (!dispatch.TrySchedule()) throw new InvalidOperationException("Snapshot dispatch did not arm.");
            for (var i = 0; i < 1000; i++)
                if (dispatch.TrySchedule()) throw new InvalidOperationException("Duplicate snapshot dispatch armed.");
            if (!dispatch.TryDrain() || dispatch.TryDrain() || !dispatch.TrySchedule())
                throw new InvalidOperationException("Snapshot dispatch could not reconcile a newer state.");
            dispatch.CancelScheduled();
            if (!dispatch.TrySchedule()) throw new InvalidOperationException("Failed UI enqueue retained the dispatch slot.");
            dispatch.Stop();
            dispatch.CancelScheduled();
            if (dispatch.TryDrain() || dispatch.TrySchedule())
                throw new InvalidOperationException("Stopped snapshot dispatch was rearmed.");
        }
    }
}
