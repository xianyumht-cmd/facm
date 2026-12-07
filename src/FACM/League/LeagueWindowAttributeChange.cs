using System;
using System.Collections.Generic;

namespace FACM.League
{
    internal delegate bool LeagueWindowAttributeRead<T>(out T value);

    // Preserve both the last observed and requested value until an uncertain write is reconciled.
    internal class LeagueWindowAttributeChange<T> where T : struct
    {
        private readonly Func<T, bool> _isOwnedPartial;
        private T? _original, _applied, _requested;

        internal LeagueWindowAttributeChange(Func<T, bool> isOwnedPartial = null) { _isOwnedPartial = isOwnedPartial; }
        internal bool Pending => _original.HasValue;
        private static bool Same(T left, T right) => EqualityComparer<T>.Default.Equals(left, right);

        private bool Reconcile(T observed)
        {
            if (!Pending) return true;
            if (Same(observed, _original.Value)) { Clear(); return true; }
            if (_requested.HasValue)
            {
                if (!IsAttributed(observed)) return false;
                _applied = observed;
                _requested = null;
                return true;
            }
            if (!Same(observed, _applied.Value)) Clear();
            return true;
        }

        internal bool Apply(T desired, LeagueWindowAttributeRead<T> read, Func<T, bool> write, out bool changed)
        {
            changed = false;
            if (!read(out var before) || !Reconcile(before)) return false;
            if (Same(before, desired)) return true;
            if (!Pending) _original = before;
            _applied = before;
            _requested = desired;
            var sent = write(desired);
            if (!read(out var observed)) return false;
            changed = !Same(observed, before);
            ObserveWrite(observed);
            return sent && Same(observed, desired);
        }

        internal bool Restore(LeagueWindowAttributeRead<T> read, Func<T, bool> write, out bool changed)
        {
            changed = false;
            if (!Pending) return true;
            if (!read(out var before) || !Reconcile(before)) return false;
            if (!Pending) return true;
            // A manual change between reconciliation and restore must take precedence.
            if (!read(out var live)) return false;
            if (!Same(live, before)) return Reconcile(live) && !Pending;
            var original = _original.Value;
            _requested = original;
            var sent = write(original);
            if (!read(out var observed)) return false;
            changed = !Same(observed, before);
            ObserveWrite(observed);
            return sent && Same(observed, original);
        }

        private bool IsAttributed(T observed) => Same(observed, _requested.Value) ||
            Same(observed, _applied.Value) || _isOwnedPartial?.Invoke(observed) == true;

        private void ObserveWrite(T observed)
        {
            // A value seen after our call is not necessarily a value written by us.
            if (Same(observed, _original.Value) || !IsAttributed(observed)) Clear();
            else { _applied = observed; _requested = null; }
        }

        internal void Clear() { _original = _applied = _requested = null; }
    }

    internal sealed class LeagueWindowAttributeChange : LeagueWindowAttributeChange<int> { }
}
