using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueQuickMessagePanelHost : IDisposable
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        private readonly object _sync = new object();
        private readonly Func<LeagueDashboardPhaseState> _phase;
        private readonly Action<int> _selected;
        private readonly Action<string> _sendRandom;
        private readonly LeagueRandomMessages _random = new LeagueRandomMessages();
        private int _randomKey;
        private string[] _pool = new string[0];
        private readonly LeagueQuickMessagePanelState _state = new LeagueQuickMessagePanelState();
        private readonly bool[] _digits = new bool[LeagueQuickMessagePanelPresets.SlotCount];
        private Control _owner;
        private Timer _timer;
        private LeagueQuickMessagePanelForm _form;
        private int _key, _version;
        internal int Version { get { lock (_sync) return _version; } }
        private string[] _items = new string[0];
        private bool _inGame, _disposed, _changed;

        internal LeagueQuickMessagePanelHost(Func<LeagueDashboardPhaseState> phase, Action<int> selected, Action<string> sendRandom)
        {
            _phase = phase;
            _selected = selected;
            _sendRandom = sendRandom;
            Observe(phase());
            Application.Idle += Attach;
            Application.ApplicationExit += Exit;
        }

        internal static bool InGame(LeagueDashboardPhaseState state)
        {
            return state != null && state.Connected && state.Phase == "InProgress";
        }

        internal void Observe(LeagueDashboardPhaseState state)
        {
            lock (_sync)
            {
                _inGame = InGame(state);
                if (!_inGame && _state.Visible) _changed = true;
                if (!_inGame) _version++;
            }
        }

        internal void Configure(string keyText, string presetsJson, string randomKey, string library)
        {
            LeagueQuickMessagePanelKey key;
            string error;
            var items = LeagueQuickMessagePanelPresets.Parse(presetsJson);
            var randomVk = LeagueRandomMessages.VirtualKey(randomKey);
            string[] pool;
            LeagueRandomMessages.TryRead(library, out pool);
            int vk = LeagueQuickMessagePanelKey.TryParse(keyText, out key, out error) ? (int)key.Vk : 0;
            Control owner;
            lock (_sync)
            {
                if (_disposed || (_key == vk && _items.SequenceEqual(items) &&
                    _randomKey == randomVk && _pool.SequenceEqual(pool))) return;
                _version++;
                _key = vk;
                _randomKey = randomVk;
                _pool = pool;
                _items = items;
                _changed = true;
                owner = _owner;
            }
            if (owner == null) return;
            try { owner.BeginInvoke(new Action(Apply)); }
            catch (InvalidOperationException) { }
        }

        private void Attach(object sender, EventArgs e)
        {
            var owner = Application.OpenForms.OfType<MainForm>().FirstOrDefault(f => !f.IsDisposed && f.IsHandleCreated);
            if (owner == null) return;
            lock (_sync)
            {
                if (_disposed || _owner != null) return;
                _owner = owner;
                _timer = new Timer { Interval = 30 };
                _timer.Tick += Poll;
            }
            Application.Idle -= Attach;
            Apply();
        }

        private void Apply()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _timer.Enabled = _key != 0 || _randomKey != 0;
                if (_changed)
                {
                    _state.Reset();
                    _random.Pressed(_randomKey != 0 && Down(_randomKey));
                    _form?.HidePanel();
                    if (_key == 0)
                    {
                        _form?.Dispose();
                        _form = null;
                    }
                    else
                    {
                        if (_form == null || _form.IsDisposed)
                        {
                            _form = new LeagueQuickMessagePanelForm();
                            _form.SlotClicked += Select;
                        }
                        _form.SetItems(_items);
                    }
                    _changed = false;
                    // A key already held at configuration time must first be released.
                    if (_key != 0 && Down(_key)) _state.Tick(true, false, _digits);
                }
            }
        }

        private static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

        private bool Eligible()
        {
            return _inGame && InGame(_phase()) && LeagueRespawnOverlayVisibility.IsGameForeground();
        }

        private void Poll(object sender, EventArgs e)
        {
            int slot;
            string randomText = null;
            lock (_sync)
            {
                if (_disposed) return;
                if (_changed) Apply();
                var held = _key != 0 && Down(_key);
                // Consume the edge even when ineligible, so returning to the game never sends a held key.
                if (_random.Pressed(_randomKey != 0 && Down(_randomKey)) && !held &&
                    !Down(0x10) && !Down(0x11) && !Down(0x12) && !Down(0x5B) && !Down(0x5C) && Eligible())
                    randomText = _random.Pick(_pool);
                var eligible = held && _form != null && _form.Ready && Eligible();
                if (eligible)
                    for (var i = 0; i < _digits.Length; i++)
                        _digits[i] = Down(0x30 + LeagueQuickMessagePanelState.Digit(i));
                var result = _state.Tick(held, eligible, _digits);
                if (result.Hide) _form?.HidePanel();
                if (result.Show) _form.ShowPanel();
                slot = result.SelectedSlot;
            }
            if (slot >= 0) Select(slot);
            else if (randomText != null) _sendRandom(randomText);
        }

        private void Select(int slot)
        {
            lock (_sync)
            {
                if (_disposed || _changed || !_state.Visible || !_form.Ready || !Down(_key) ||
                    !Eligible() || string.IsNullOrEmpty(_items[slot])) return;
            }
            _selected(slot);
        }

        private void Exit(object sender, EventArgs e) { Dispose(); }

        public void Dispose()
        {
            Control owner;
            lock (_sync)
            {
                if (_disposed) return;
                _version++;
                _disposed = true;
                owner = _owner;
            }
            Application.Idle -= Attach;
            Application.ApplicationExit -= Exit;
            if (owner == null) return;
            Action release = () =>
            {
                _timer.Stop();
                _timer.Dispose();
                _form?.Dispose();
            };
            try
            {
                if (owner.InvokeRequired) owner.BeginInvoke(release);
                else release();
            }
            catch (InvalidOperationException) { }
        }
    }
}
