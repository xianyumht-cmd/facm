using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Speech.Synthesis;
using System.Windows.Forms;
using FACM.Services;

namespace FACM.League
{
    // The Live module owns this across native/browser surface replacement.
    internal sealed class LeagueChampSelectVoiceReminder : IDisposable
    {
        private readonly Func<LeagueClientSession> _cachedOwner;
        private readonly Thresholds _thresholds = new Thresholds();
        private SpeechSynthesizer _speech;
        private bool _attemptedSpeech, _active, _disposed;

        internal LeagueChampSelectVoiceReminder(Func<LeagueClientSession> cachedOwner)
        {
            _cachedOwner = cachedOwner;
        }

        private sealed class Thresholds
        {
            private LeagueBenchQuickPickState _draft;
            private string _phase;
            private int _seen;
            private int? _previous;

            internal void Suspend() { _previous = null; }
            internal void Reset() { _draft = null; _phase = null; _seen = 0; Suspend(); }

            internal int Observe(LeagueBenchQuickPickState draft, string phase, int remaining, int mask, out bool changed)
            {
                changed = _draft == null || !_draft.SameDraft(draft) || _phase != phase;
                if (changed)
                {
                    _draft = draft;
                    _phase = phase;
                    _seen = 0;
                    _previous = null;
                }
                var digit = 0;
                for (int second = 3; second >= 1; second--)
                {
                    var bit = 1 << (second - 1);
                    var threshold = second * 1000;
                    if (remaining > threshold || (_seen & bit) != 0) continue;
                    _seen |= bit;
                    if ((mask & bit) != 0 && _previous > threshold && remaining >= threshold - 250)
                        digit = second;
                }
                _previous = remaining;
                return digit;
            }
        }

        internal void Observe(LeagueRuntimeCompanionSnapshot snapshot, AppSettings settings, Func<bool> isChampSelect, long stamp)
        {
            if (_disposed) return;
            var mask = (settings?.LeagueChampSelectVoiceMask ?? 0) & 7;
            var state = snapshot?.QuickPickState;
            var sample = snapshot?.TimerSample;
            var remaining = sample?.Precise == true ? sample.RemainingAt(stamp) : null;
            if (mask == 0 || remaining.GetValueOrDefault() <= 0 || state?.ClientSession == null ||
                !state.SessionAvailable || state.LocalPlayerCellId < 0 ||
                (state.GameId <= 0 && string.IsNullOrEmpty(state.SelectionId)) ||
                isChampSelect == null || !isChampSelect() ||
                !LeagueEncounterReplayService.SessionMatches(state.ClientSession, _cachedOwner()))
            {
                Suspend();
                return;
            }
            bool changed;
            var digit = _thresholds.Observe(state, snapshot.TimerPhase, remaining.Value, mask, out changed);
            if (changed) CancelSpeech();
            _active = true;
            if (remaining.Value > 3500) EnsureSpeech();
            if (digit == 0 || _speech == null) return;
            try
            {
                if (_speech.State == SynthesizerState.Ready)
                    _speech.SpeakAsync(digit.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception error) { AppLog.Info("Champ Select voice unavailable: " + error.GetType().Name); }
        }

        private void EnsureSpeech()
        {
            if (_attemptedSpeech || _disposed) return;
            _attemptedSpeech = true;
            SpeechSynthesizer speech = null;
            try
            {
                speech = new SpeechSynthesizer();
                var voices = speech.GetInstalledVoices().Where(x => x.Enabled).ToArray();
                var voice = voices.FirstOrDefault(x => x.VoiceInfo.Culture.TwoLetterISOLanguageName == "zh") ??
                    voices.FirstOrDefault(x => x.VoiceInfo.Culture.TwoLetterISOLanguageName == "en");
                if (voice == null) return;
                speech.SelectVoice(voice.VoiceInfo.Name);
                speech.SetOutputToDefaultAudioDevice();
                _speech = speech;
                speech = null;
            }
            catch (Exception error) { AppLog.Info("Champ Select voice setup unavailable: " + error.GetType().Name); }
            finally { speech?.Dispose(); }
        }

        internal void ShowMenu(Control anchor, Point location, AppSettings settings, UiTextCatalog ui, Action changed = null)
        {
            if (_disposed || settings == null || anchor == null || anchor.IsDisposed) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem(LeagueRuntimeCompanionText.Get(ui, LeagueRuntimeCompanionUiTextKeys.VoiceReminder)) { Enabled = false });
            for (int second = 3; second >= 1; second--)
            {
                var bit = 1 << (second - 1);
                var item = new ToolStripMenuItem(string.Format(CultureInfo.CurrentCulture,
                    LeagueRuntimeCompanionText.Get(ui, LeagueRuntimeCompanionUiTextKeys.VoiceReminderSecond), second))
                { Checked = (settings.LeagueChampSelectVoiceMask & bit) != 0 };
                item.Click += delegate
                {
                    settings.LeagueChampSelectVoiceMask = (settings.LeagueChampSelectVoiceMask ^ bit) & 7;
                    settings.Save();
                    Suspend();
                    if (settings.LeagueChampSelectVoiceMask != 0) EnsureSpeech();
                    changed?.Invoke();
                };
                menu.Items.Add(item);
            }
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(anchor, location);
        }

        private void CancelSpeech()
        {
            try { if (_speech != null && _speech.State != SynthesizerState.Ready) _speech.SpeakAsyncCancelAll(); }
            catch (Exception) { }
        }

        internal void Suspend()
        {
            _thresholds.Suspend();
            if (_active) CancelSpeech();
            _active = false;
        }

        internal void Reset() { Suspend(); _thresholds.Reset(); }

        public void Dispose()
        {
            if (_disposed) return;
            Reset();
            _disposed = true;
            _speech?.Dispose();
            _speech = null;
        }

        internal static void ValidateForSmokeTest()
        {
            var policy = new Thresholds();
            var draft = new LeagueBenchQuickPickState { SessionAvailable = true, GameId = 1, QueueId = 420, LocalPlayerCellId = 1 };
            bool changed;
            if (policy.Observe(draft, "BAN_PICK", 3100, 7, out changed) != 0 || !changed ||
                policy.Observe(draft, "BAN_PICK", 2950, 7, out changed) != 3 || changed ||
                policy.Observe(draft, "BAN_PICK", 3200, 7, out changed) != 0 ||
                policy.Observe(draft, "BAN_PICK", 2950, 7, out changed) != 0 ||
                policy.Observe(draft, "BAN_PICK", 1980, 5, out changed) != 0 ||
                policy.Observe(draft, "BAN_PICK", 990, 5, out changed) != 1)
                throw new InvalidOperationException("Champ Select voice threshold or deduplication drifted.");
            policy.Suspend();
            if (policy.Observe(draft, "BAN_PICK", 3300, 7, out changed) != 0 ||
                policy.Observe(draft, "BAN_PICK", 2990, 7, out changed) != 0 ||
                policy.Observe(draft, "FINALIZATION", 3100, 7, out changed) != 0 || !changed ||
                policy.Observe(draft, "FINALIZATION", 2700, 7, out changed) != 0 ||
                policy.Observe(draft, "FINALIZATION", 1990, 7, out changed) != 2)
                throw new InvalidOperationException("Champ Select voice replayed a missed or suspended threshold.");
            var next = new LeagueBenchQuickPickState { SessionAvailable = true, GameId = 2, QueueId = 420, LocalPlayerCellId = 1 };
            if (policy.Observe(next, "FINALIZATION", 2900, 7, out changed) != 0 || !changed ||
                policy.Observe(next, "FINALIZATION", 1990, 7, out changed) != 2)
                throw new InvalidOperationException("Champ Select voice failed independent draft rearm.");
        }
    }
}
