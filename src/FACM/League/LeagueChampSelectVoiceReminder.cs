using System;
using System.Threading.Tasks;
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
        private readonly object _speechSync = new object();
        private SpeechSynthesizer _speech;
        private Prompt _prompt;
        private bool _attemptedSpeech, _active, _disposed;

        internal LeagueChampSelectVoiceReminder(Func<LeagueClientSession> cachedOwner)
        {
            _cachedOwner = cachedOwner;
        }

        private sealed class Thresholds
        {
            private LeagueBenchQuickPickState _draft;
            private string _phase;
            private LeagueChampSelectActionSetSample _actionSet;
            private int _seen;
            private int? _previous;

            internal void Suspend() { _previous = null; }
            internal void Reset() { _draft = null; _phase = null; _actionSet = null; _seen = 0; Suspend(); }

            internal int Observe(LeagueBenchQuickPickState draft, string phase, int remaining, int mask, out bool changed)
            {
                var identity = CompareDraft(_draft, draft);
                changed = false;
                var rank = PhaseRank(phase);
                if (identity < 0 || rank == 0 || identity == 0 && rank < PhaseRank(_phase))
                {
                    Suspend();
                    return -1;
                }
                changed = identity > 0 || _phase != phase;
                var actionSet = phase == "BAN_PICK" ? draft.TimerActionSet : null;
                if (changed)
                {
                    _draft = draft;
                    _phase = phase;
                    _actionSet = actionSet;
                    _seen = 0;
                    _previous = null;
                }
                else if (_actionSet != null)
                {
                    var progression = actionSet == null ? -1 : actionSet.Compare(_actionSet);
                    if (progression < 0 || progression > 0 && remaining <= 3250)
                    {
                        Suspend();
                        return -1;
                    }
                    if (progression > 0)
                    {
                        changed = true;
                        _actionSet = actionSet;
                        _seen = 0;
                        _previous = null;
                    }
                }
                else if (actionSet != null) _actionSet = actionSet;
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

            private static int PhaseRank(string phase)
            {
                switch (phase)
                {
                    case "PLANNING": return 1;
                    case "BAN_PICK": return 2;
                    case "FINALIZATION": return 3;
                    case "GAME_STARTING": return 4;
                    default: return 0;
                }
            }

            // A missing queue or alternate ID is not proof of a new selection.
            private static int CompareDraft(LeagueBenchQuickPickState first, LeagueBenchQuickPickState second)
            {
                if (first == null) return 1;
                if (first.ClientSession != null && second.ClientSession != null &&
                    !LeagueEncounterReplayService.SessionMatches(first.ClientSession, second.ClientSession)) return 1;
                var bothGames = first.GameId > 0 && second.GameId > 0;
                var bothSelections = !string.IsNullOrEmpty(first.SelectionId) && !string.IsNullOrEmpty(second.SelectionId);
                var sameGame = bothGames && first.GameId == second.GameId;
                var sameSelection = bothSelections && string.Equals(first.SelectionId, second.SelectionId, StringComparison.Ordinal);
                if (sameGame && bothSelections && !sameSelection || sameSelection && bothGames && !sameGame) return -1;
                if (bothGames && !sameGame || bothSelections && !sameSelection) return 1;
                return (sameGame || sameSelection) && first.LocalPlayerCellId == second.LocalPlayerCellId &&
                    (first.QueueId <= 0 || second.QueueId <= 0 || first.QueueId == second.QueueId) ? 0 : -1;
            }
        }

        internal static string ResolveVoicePhase(LeagueBenchQuickPickState state, LeagueChampSelectTimerSample sample)
        {
            if (state == null || sample?.Precise != true || !ReferenceEquals(state.TimerSample, sample)) return null;
            if (state.TimerPayloadPresent)
                return state.TimerPhase == sample.Phase ? sample.Phase : null;

            // MergeObservedTimer rejects changed or unknown BAN_PICK sets before retaining the sample.
            // The display may retain a timer with no action set, but speech needs positive current context.
            return sample.Phase == "BAN_PICK" && state.TimerActionSetsPresent && state.TimerActionSet != null
                ? sample.Phase : null;
        }

        internal void Observe(LeagueRuntimeCompanionSnapshot snapshot, AppSettings settings, Func<bool> isChampSelect, long stamp)
        {
            if (_disposed) return;
            var mask = (settings?.LeagueChampSelectVoiceMask ?? 0) & 7;
            var state = snapshot?.QuickPickState;
            var sample = snapshot?.TimerSample;
            var phase = ResolveVoicePhase(state, sample);
            var remaining = phase == null ? null : sample.VoiceRemainingAt(stamp);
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
            var digit = _thresholds.Observe(state, phase, remaining.Value, mask, out changed);
            if (digit < 0) { Suspend(); return; }
            if (changed) CancelSpeech();
            _active = true;
            if (remaining.Value > 3500) EnsureSpeech();
            if (digit == 0) return;
            SpeechSynthesizer speech;
            lock (_speechSync) speech = _speech;
            if (speech == null) return;
            try
            {
                if ((_prompt == null || _prompt.IsCompleted) && speech.State == SynthesizerState.Ready)
                    _prompt = speech.SpeakAsync(digit.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception error) { AppLog.Info("Champ Select voice unavailable: " + error.GetType().Name); }
        }

        private void EnsureSpeech()
        {
            if (_attemptedSpeech || _disposed) return;
            _attemptedSpeech = true;
            _ = Task.Run(PrepareSpeech);
        }

        private void PrepareSpeech()
        {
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
                lock (_speechSync)
                {
                    if (!_disposed) { _speech = speech; speech = null; }
                }
            }
            catch (Exception error) { AppLog.Info("Champ Select voice setup unavailable: " + error.GetType().Name); }
            finally { try { speech?.Dispose(); } catch (Exception) { } }
        }

        internal void ShowMenu(Control anchor, Point location, AppSettings settings, UiTextCatalog ui, Action changed = null)
        {
            if (_disposed || settings == null || anchor == null || anchor.IsDisposed) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem(LeagueRuntimeCompanionText.Get(ui, LeagueRuntimeCompanionUiTextKeys.VoiceReminder)) { Enabled = false });
            for (int second = 3; second >= 1; second--)
            {
                var bit = 1 << (second - 1);
                string label;
                try { label = string.Format(CultureInfo.CurrentCulture, LeagueRuntimeCompanionText.Get(ui, LeagueRuntimeCompanionUiTextKeys.VoiceReminderSecond), second); }
                catch (FormatException) { label = second.ToString(CultureInfo.InvariantCulture) + "s"; }
                var item = new ToolStripMenuItem(label)
                { Checked = (settings.LeagueChampSelectVoiceMask & bit) != 0 };
                item.Click += delegate
                {
                    if (_disposed || anchor.IsDisposed) return;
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
            SpeechSynthesizer speech;
            lock (_speechSync) speech = _speech;
            try { if (speech != null && _prompt != null && !_prompt.IsCompleted) speech.SpeakAsyncCancel(_prompt); }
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
            SpeechSynthesizer speech;
            lock (_speechSync)
            {
                _disposed = true;
                speech = _speech;
                _speech = null;
            }
            try { speech?.Dispose(); } catch (Exception) { }
            _prompt = null;
        }

        private static void ValidateActionSetProgression()
        {
            var policy = new Thresholds();
            Func<string, LeagueBenchQuickPickState> draft = json =>
                LeagueLiveDataService.ParseBenchPayload(System.Text.Encoding.UTF8.GetBytes(
                    "{\"gameId\":123,\"queueId\":420,\"localPlayerCellId\":1,\"actions\":" + json + "}"));
            var first = draft("[[{\"id\":1,\"completed\":false},{\"id\":2,\"completed\":false}],[{\"id\":3,\"completed\":false}]]");
            var partial = draft("[[{\"id\":1,\"completed\":true},{\"id\":2,\"completed\":false}],[{\"id\":3,\"completed\":false}]]");
            var second = draft("[[{\"id\":1,\"completed\":true},{\"id\":2,\"completed\":true}],[{\"id\":3,\"completed\":false}]]");
            var malformed = draft("[[{\"id\":1,\"completed\":true}],[{\"id\":1,\"completed\":false}]]");
            bool changed;
            if (first.TimerActionSet == null || partial.TimerActionSet.Compare(first.TimerActionSet) != 0 ||
                second.TimerActionSet.Compare(first.TimerActionSet) != 1 || malformed.TimerActionSet != null ||
                policy.Observe(first, "BAN_PICK", 3100, 7, out changed) != 0 ||
                policy.Observe(first, "BAN_PICK", 2990, 7, out changed) != 3 ||
                policy.Observe(partial, "BAN_PICK", 3500, 7, out changed) != 0 || changed ||
                policy.Observe(partial, "BAN_PICK", 2990, 7, out changed) != 0 ||
                policy.Observe(second, "BAN_PICK", 1800, 7, out changed) != -1 ||
                policy.Observe(second, "BAN_PICK", 10000, 7, out changed) != 0 || !changed ||
                policy.Observe(second, "BAN_PICK", 2990, 7, out changed) != 3 ||
                policy.Observe(first, "BAN_PICK", 3100, 7, out changed) != -1 ||
                policy.Observe(second, "BAN_PICK", 2990, 7, out changed) != 0)
                throw new InvalidOperationException("Champ Select voice repeated a simultaneous group or missed verified forward action-set progression.");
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
            var compatible = new LeagueBenchQuickPickState { SessionAvailable = true, GameId = 1, LocalPlayerCellId = 1 };
            var ambiguous = new LeagueBenchQuickPickState { SessionAvailable = true, SelectionId = "unknown-alternate", LocalPlayerCellId = 1 };
            if (policy.Observe(compatible, "FINALIZATION", 3100, 7, out changed) != 0 || changed ||
                policy.Observe(ambiguous, "FINALIZATION", 2900, 7, out changed) != -1 || changed ||
                policy.Observe(draft, "FINALIZATION", 1990, 7, out changed) != 0 || changed ||
                policy.Observe(draft, "BAN_PICK", 3300, 7, out changed) != -1 || changed ||
                policy.Observe(draft, "FINALIZATION", 1990, 7, out changed) != 0 || changed)
                throw new InvalidOperationException("Unproven alternate identity or regressed phase rearmed a consumed speech threshold.");
            var next = new LeagueBenchQuickPickState { SessionAvailable = true, GameId = 2, QueueId = 420, LocalPlayerCellId = 1 };
            if (policy.Observe(next, "FINALIZATION", 2900, 7, out changed) != 0 || !changed ||
                policy.Observe(next, "FINALIZATION", 1990, 7, out changed) != 2)
                throw new InvalidOperationException("Champ Select voice failed independent draft rearm.");
            ValidateActionSetProgression();
        }
    }
}
