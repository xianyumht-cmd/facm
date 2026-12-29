using System;
using System.Threading;
using System.Linq;
using System.Web.Script.Serialization;
using FACM.AppHost.Modules;
using FACM.League;
using FACM.Services;

namespace FACM.Presentation.Glass
{
    internal sealed class UnifiedWorkspaceQuickMessageAdapter
    {
        private readonly Func<bool> _canPublish;
        private readonly Action<string> _publish;
        private readonly Func<LeagueEfficiencyModule> _owner;
        private CancellationTokenSource _cancellation;
        private int _generation;

        internal UnifiedWorkspaceQuickMessageAdapter(Func<bool> canPublish,
            Action<string> publish, Func<LeagueEfficiencyModule> owner)
        {
            _canPublish = canPublish ?? throw new ArgumentNullException(nameof(canPublish));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        internal void Sync()
        {
            if (!_canPublish()) return;
            var module = _owner();
            if (module == null) { PostResult("unavailable"); return; }
            _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "quick-message-settings",
                randomKey = module.RandomMessageKey,
                randomLibrary = module.RandomMessageLibrary,
                panelKey = module.QuickMessagePanelKey,
                panelSlots = LeagueQuickMessagePanelPresets.Parse(module.QuickMessagePanelPresetsJson),
                panelLabel = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelTab),
                panelHint = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelHint),
                panelLimit = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelLimit),
                panelOff = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelOff),
                panelSave = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelSave),
                panelKeyLabel = LeagueEfficiencyText.Get(null, LeagueEfficiencyUiTextKeys.QuickMessagePanelKey),
                presets = LeagueQuickMessagePresets.Parse(module.QuickMessagePresetsJson),
                hotkeys = LeagueQuickMessageHotkeys.Parse(module.QuickMessageHotkeysJson),
                intervalMs = module.QuickMessageIntervalMs
            }));
        }

        private static bool TryParsePanel(string raw, out string key, out string json)
        {
            key = json = null;
            if (string.IsNullOrWhiteSpace(raw) || raw.Length > 4096) return false;
            var values = new JavaScriptSerializer { RecursionLimit = 4 }.DeserializeObject(raw) as object[];
            if (values == null || values.Length != LeagueQuickMessagePanelPresets.SlotCount + 1 ||
                values.Any(v => !(v is string))) return false;
            var slots = values.Skip(1).Cast<string>().ToArray();
            if (slots.Any(s => s.Length > LeagueQuickMessagePanelPresets.MaximumMessageLength ||
                s.Any(c => char.IsControl(c) || c == '\u2028' || c == '\u2029') || LeagueQuickMessagePanelPresets.NormalizeMessage(s) != s.Trim())) return false;
            key = (string)values[0];
            json = LeagueQuickMessagePanelPresets.Save(slots);
            return true;
        }

        internal void SaveRandom(string raw)
        {
            if (!_canPublish()) return;
            var status = "invalid";
            try
            {
                var separator = raw.IndexOf(':');
                var module = _owner();
                if (module != null && separator >= 0 && separator <= 3 && raw.Length > separator + 1)
                    status = module.TrySaveRandomMessages(raw.Substring(0, separator), raw.Substring(separator + 1));
            }
            catch (Exception exception)
            {
                AppLog.Info("Random library save failed: " + exception.GetType().Name);
                status = "failed";
            }
            if (_canPublish()) _publish(new JavaScriptSerializer().Serialize(new
            { type = "quick-random-result", status }));
        }

        internal void SavePanel(string raw)
        {
            if (!_canPublish()) return;
            var saved = false;
            string key, json, error;
            try
            {
                var module = _owner();
                saved = module != null && TryParsePanel(raw, out key, out json) &&
                    module.TrySaveQuickMessagePanelSettings(key, json, out error);
            }
            catch (Exception exception)
            {
                AppLog.Info("Panel save rejected: " + exception.GetType().Name);
            }
            if (_canPublish()) _publish(new JavaScriptSerializer().Serialize(new
            {
                type = "quick-panel-result", saved,
                message = LeagueEfficiencyText.Get(null, saved ? LeagueEfficiencyUiTextKeys.QuickMessagePanelSaved :
                    LeagueEfficiencyUiTextKeys.QuickMessagePanelSaveFailed)
            }));
        }

        internal void Save(string raw)
        {
            if (!_canPublish()) return;
            UnifiedQuickMessageChange change;
            if (!UnifiedWorkspaceQuickMessageContract.TryParse(raw, out change))
            { PostResult("invalid"); return; }
            var module = _owner();
            if (module == null) { PostResult("unavailable"); return; }
            try
            {
                string error;
                if (!module.TrySaveQuickMessageSettings(change.Presets, change.Hotkeys,
                    change.IntervalMs, out error))
                {
                    AppLog.Info("Quick message binding rejected by native hotkey owner.");
                    PostResult("hotkey-conflict"); return;
                }
                PostResult("saved");
            }
            catch (Exception exception)
            {
                AppLog.Info("Unified quick message save failed: " + exception.GetType().Name);
                PostResult("failed");
            }
        }

        internal async void Send(int index)
        {
            if (!_canPublish() || index < 0 || index >= LeagueQuickMessagePresets.SlotCount ||
                _cancellation != null) return;
            var module = _owner();
            if (module == null) { PostResult("unavailable"); return; }
            var messages = LeagueQuickMessagePresets.Parse(module.QuickMessagePresetsJson);
            if (string.IsNullOrWhiteSpace(messages[index]))
            { PostResult("unsaved"); return; }
            var source = new CancellationTokenSource();
            _cancellation = source;
            var generation = _generation;
            PostResult("sending");
            try
            {
                var sent = await module.SendQuickMessageAsync(messages[index], source.Token);
                if (Current(module, source, generation))
                    PostResult(sent ? "sent" : "unavailable");
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AppLog.Info("Unified quick message send skipped: " + exception.GetType().Name);
                if (Current(module, source, generation)) PostResult("failed");
            }
            finally
            {
                if (ReferenceEquals(_cancellation, source)) _cancellation = null;
                source.Dispose();
            }
        }

        private bool Current(LeagueEfficiencyModule module, CancellationTokenSource source, int generation)
        {
            return _canPublish() && !source.IsCancellationRequested &&
                generation == _generation && ReferenceEquals(source, _cancellation) &&
                ReferenceEquals(module, _owner());
        }

        private void PostResult(string status)
        {
            if (_canPublish()) _publish(new JavaScriptSerializer().Serialize(new
            { type = "quick-message-result", status }));
        }

        internal void Cancel()
        {
            _generation++;
            var source = _cancellation;
            _cancellation = null;
            if (source != null && !source.IsCancellationRequested) source.Cancel();
        }

        internal static void ValidateForSmokeTest()
        {
            var messages = 0;
            var hidden = new UnifiedWorkspaceQuickMessageAdapter(() => false,
                delegate { throw new InvalidOperationException("Hidden quick message published."); }, () => null);
            var visible = new UnifiedWorkspaceQuickMessageAdapter(() => true,
                delegate(string json)
                {
                    if (!json.Contains("\"type\":\"quick-message-result\""))
                        throw new InvalidOperationException("Quick message status contract changed.");
                    messages++;
                }, () => null);
            string key, json;
            var data = new[] { "Ctrl", "one", "", "", "", "", "", "", "", "", "ten" };
            var serializer = new JavaScriptSerializer();
            if (!TryParsePanel(serializer.Serialize(data), out key, out json) || key != "Ctrl" ||
                LeagueQuickMessagePanelPresets.Parse(json)[9] != "ten" || TryParsePanel("[]", out key, out json))
                throw new InvalidOperationException("Panel slot contract failed.");
            data[1] = "a\nb";
            if (TryParsePanel(serializer.Serialize(data), out key, out json))
                throw new InvalidOperationException("Multiline panel text accepted.");
            hidden.SaveRandom("F8:[]");
            hidden.SavePanel("[]");
            hidden.Sync();
            visible.Sync();
            visible.Send(0);
            hidden.Cancel();
            visible.Cancel();
            if (messages != 2 || hidden._generation != 1 || visible._generation != 1)
                throw new InvalidOperationException("Quick message adapter isolation failed.");
        }
    }
}
