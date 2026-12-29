using System;

namespace FACM.League
{
    internal sealed class LeagueQuickMessagePanelState
    {
        internal struct Result
        {
            internal bool Show, Hide;
            internal int SelectedSlot;
        }

        private readonly bool[] _previous = new bool[LeagueQuickMessagePanelPresets.SlotCount];
        private bool _held;
        internal bool Visible { get; private set; }

        internal static int Digit(int slot) { return (slot + 1) % 10; }

        internal void Reset()
        {
            _held = Visible = false;
            Array.Clear(_previous, 0, _previous.Length);
        }

        internal Result Tick(bool holdDown, bool eligible, bool[] digitsDown)
        {
            var result = new Result { SelectedSlot = -1 };
            if (!holdDown)
            {
                result.Hide = _held;
                Reset();
                return result;
            }
            if (!_held)
            {
                _held = true;
                result.Show = Visible = eligible;
            }
            if (Visible && !eligible)
            {
                result.Hide = true;
                Visible = false;
            }
            for (var i = 0; i < _previous.Length; i++)
            {
                var down = Visible && digitsDown[i];
                if (down && !_previous[i] && result.SelectedSlot < 0) result.SelectedSlot = i;
                _previous[i] = down;
            }
            return result;
        }
    }
}
