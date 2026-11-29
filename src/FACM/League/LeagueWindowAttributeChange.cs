using System;

namespace FACM.League
{
    internal delegate bool LeagueWindowAttributeRead(out int value);

    // Each attribute is restored only while it still equals a value we applied.
    internal sealed class LeagueWindowAttributeChange
    {
        private int? _original, _applied;
        private bool _unverified;
        internal bool Pending => _original.HasValue;

        internal bool Apply(int desired, LeagueWindowAttributeRead read, Func<int, bool> write, out bool changed)
        {
            changed = false;
            if (!read(out var before)) return false;
            if (_unverified && Pending)
            {
                if (before != _applied && before != _original) return false;
                _unverified = false;
            }
            if (Pending && before != _applied) Clear();
            if (before == desired) return true;
            if (!Pending) _original = before;
            _applied = desired;
            _unverified = true;
            var sent = write(desired);
            if (!read(out var observed)) return false;
            changed = observed != before;
            if (observed == _original) Clear();
            else { _applied = observed; _unverified = false; }
            return sent && observed == desired;
        }

        internal bool Restore(LeagueWindowAttributeRead read, Func<int, bool> write, out bool changed)
        {
            changed = false;
            if (!Pending) return true;
            if (!read(out var before)) return false;
            if (before == _original) { Clear(); return true; }
            if (before != _applied)
            {
                if (_unverified) return false;
                Clear(); // A later manual or client change wins.
                return true;
            }
            var original = _original.Value;
            var sent = write(original);
            if (!read(out var observed)) { _unverified = true; return false; }
            changed = observed != before;
            if (observed == original) Clear();
            else { _applied = observed; _unverified = false; }
            return sent && observed == original;
        }

        internal void Clear() { _original = _applied = null; _unverified = false; }
    }
}
