using System;
using System.Globalization;
using System.IO;
using System.Text;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueQueueTaskbarIdentity
    {
        internal long Handle { get; }
        internal uint ProcessId { get; }
        internal long Started { get; }

        internal LeagueQueueTaskbarIdentity(long handle, uint processId, long started)
        { Handle = handle; ProcessId = processId; Started = started; }

        internal string Encode() => string.Join("|", Handle.ToString(CultureInfo.InvariantCulture),
            ProcessId.ToString(CultureInfo.InvariantCulture), Started.ToString(CultureInfo.InvariantCulture));

        internal static LeagueQueueTaskbarIdentity Parse(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 96) return null;
            var parts = value.Split('|');
            long handle, started;
            uint processId;
            if (parts.Length != 3 || !long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out handle) ||
                !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out processId) ||
                !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out started) ||
                handle == 0 || processId == 0 || started <= 0 || started > DateTime.MaxValue.Ticks) return null;
            return new LeagueQueueTaskbarIdentity(handle, processId, started);
        }
    }

    internal enum LeagueTaskbarRemoval { NotAttempted, Accepted, Unverified }

    internal interface ILeagueQueueTaskbarWindow
    {
        string Identity { get; }
        bool Current { get; }
        bool Gone { get; }
        bool Eligible { get; }
        LeagueTaskbarRemoval RemoveTab();
        bool AddTab();
    }

    // Owned by the existing native queue-window lock and one-shot follow-up worker.
    // Persist intent before DeleteTab; a restart can recover the exact window, not a replacement.
    internal sealed class LeagueQueueTaskbarPolicy
    {
        private readonly string _path;
        private readonly Func<string, ILeagueQueueTaskbarWindow> _resolve;
        private ILeagueQueueTaskbarWindow _owner, _attempted;
        private bool _initialized, _blocked, _active;
        private string _retireResult;
        private int _restoreAttempts;
        private const int RestoreLimit = 2;

        internal LeagueQueueTaskbarPolicy(string path, Func<string, ILeagueQueueTaskbarWindow> resolve)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
        }

        internal bool NeedsWork(ILeagueQueueTaskbarWindow target)
        {
            if (!_initialized) return true;
            if (_owner != null)
                return (!_active || !ReferenceEquals(_owner, target)) &&
                    (_restoreAttempts < RestoreLimit || CanRetireGoneOwner());
            return !_blocked && target != null && !ReferenceEquals(_attempted, target);
        }

        internal string Observe(ILeagueQueueTaskbarWindow target)
        {
            if (!_initialized)
            {
                Load();
                if (_owner != null && target != null &&
                    string.Equals(_owner.Identity, target.Identity, StringComparison.Ordinal))
                    _attempted = target;
            }
            if (_owner != null)
            {
                if (_active && ReferenceEquals(_owner, target)) return null;
                return Restore();
            }
            if (_blocked || target == null || ReferenceEquals(_attempted, target)) return null;
            _attempted = target;
            if (!target.Current || !target.Eligible || LeagueQueueTaskbarIdentity.Parse(target.Identity) == null) return "target-unavailable";
            if (!WriteIntent(target.Identity)) return "journal-blocked";
            _owner = target;
            _restoreAttempts = 0;
            _retireResult = null;
            var removal = LeagueTaskbarRemoval.Unverified;
            try
            {
                removal = target.Current && target.Eligible ? target.RemoveTab() : LeagueTaskbarRemoval.NotAttempted;
            }
            catch (Exception) { }
            _active = removal == LeagueTaskbarRemoval.Accepted;
            if (removal == LeagueTaskbarRemoval.NotAttempted)
            {
                _retireResult = "remove-not-attempted";
                return Restore();
            }
            return _active ? "remove-requested" : "remove-rejected";
        }

        internal string RequestRestore()
        {
            if (!_initialized || (_blocked && _owner == null)) Load();
            if (_owner == null) return _blocked ? "journal-blocked" : null;
            if (_restoreAttempts >= RestoreLimit) _restoreAttempts = 0;
            return Restore();
        }

        private bool CanRetireGoneOwner()
        {
            if (_owner == null || _retireResult != null) return false;
            try { return _owner.Gone; }
            catch (Exception) { return false; }
        }

        private string Restore()
        {
            _active = false;
            if (_restoreAttempts >= RestoreLimit)
            {
                // A later lifecycle observation can retire a vanished owner without another Shell call.
                // If clearing the journal fails, leave it for explicit recovery instead of polling.
                if (!CanRetireGoneOwner()) return "restore-rejected";
                _retireResult = "owner-gone";
            }
            else _restoreAttempts++;
            try
            {
                if (_retireResult == null)
                {
                    if (_owner.Gone) _retireResult = "owner-gone";
                    else if (!_owner.Current) return "owner-unavailable";
                    else if (!_owner.AddTab()) return "restore-rejected";
                    else _retireResult = "restored";
                }
                try { File.Delete(_path); }
                catch (Exception) { return "journal-clear-failed"; }
                var result = _retireResult;
                _owner = null;
                _restoreAttempts = 0;
                _retireResult = null;
                _blocked = false;
                return result;
            }
            catch (Exception) { return "restore-rejected"; }
        }

        private void Load()
        {
            _initialized = true;
            _blocked = false;
            try
            {
                using (var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length <= 0 || stream.Length > 96) { _blocked = true; return; }
                    using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), false))
                        _owner = _resolve(reader.ReadToEnd());
                }
                _blocked = _owner == null;
                _active = false;
                _restoreAttempts = 0;
                _retireResult = null;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception) { _blocked = true; }
        }

        private bool WriteIntent(string identity)
        {
            bool created = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (var stream = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    var bytes = Encoding.UTF8.GetBytes(identity);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                return true;
            }
            catch (Exception)
            {
                _blocked = true;
                if (created) try { File.Delete(_path); } catch (Exception) { }
                return false;
            }
        }

        private sealed class Fixture : ILeagueQueueTaskbarWindow
        {
            public string Identity { get; set; } = "100|200|300";
            public bool Current { get; set; } = true;
            public bool Gone { get; set; }
            public bool Eligible { get; set; } = true;
            internal int Removes, Adds;
            internal bool FailAdd, FailRemove, SkipRemove;
            public LeagueTaskbarRemoval RemoveTab()
            {
                if (SkipRemove) return LeagueTaskbarRemoval.NotAttempted;
                Removes++;
                return FailRemove ? LeagueTaskbarRemoval.Unverified : LeagueTaskbarRemoval.Accepted;
            }
            public bool AddTab() { Adds++; return !FailAdd; }
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "ggman-taskbar-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "owner.txt");
            try
            {
                var settings = AppSettings.ParseLines(new[] { "LeagueQueueMinimizeEnabled=True", "LeagueQueueTrayEnabled=True" });
                if (!settings.LeagueQueueTrayEnabled || Array.IndexOf(settings.BuildLines(), "LeagueQueueTrayEnabled=True") < 0 ||
                    new AppSettings().LeagueQueueTrayEnabled)
                    throw new InvalidOperationException("Tray preference must remain local and default off.");
                if (LeagueQueueTaskbarIdentity.Parse("0|1|2") != null || LeagueQueueTaskbarIdentity.Parse("1|0|2") != null ||
                    LeagueQueueTaskbarIdentity.Parse("1|2|-3") != null || LeagueQueueTaskbarIdentity.Parse("100|200|300")?.Encode() != "100|200|300")
                    throw new InvalidOperationException("Taskbar recovery identity codec accepted invalid data.");

                var first = new Fixture();
                var policy = new LeagueQueueTaskbarPolicy(path, value => value == first.Identity ? first : null);
                if (policy.Observe(first) != "remove-requested" || !File.Exists(path) || first.Removes != 1 ||
                    policy.NeedsWork(first))
                    throw new InvalidOperationException("Taskbar removal did not persist recovery intent before claiming the episode.");
                policy.Observe(first);
                if (first.Removes != 1) throw new InvalidOperationException("Repeated taskbar removal.");
                var restarted = new LeagueQueueTaskbarPolicy(path, value => value == first.Identity ? first : null);
                if (restarted.Observe(first) != "restored" || File.Exists(path) || first.Adds != 1 ||
                    restarted.NeedsWork(first))
                    throw new InvalidOperationException("Restart did not recover the exact old taskbar entry or rearmed it.");

                // Recovery resolves a different object for the persisted identity on startup.
                File.WriteAllText(path, first.Identity);
                var recovered = new Fixture { Identity = first.Identity };
                var sameWindow = new Fixture { Identity = first.Identity };
                restarted = new LeagueQueueTaskbarPolicy(path, value => recovered);
                if (restarted.Observe(sameWindow) != "restored" || recovered.Adds != 1 ||
                    restarted.NeedsWork(sameWindow) || sameWindow.Removes != 0)
                    throw new InvalidOperationException("Startup recovery rearmed the same native window identity.");

                File.WriteAllText(path, first.Identity);
                var differentWindow = new Fixture { Identity = "104|201|301" };
                restarted = new LeagueQueueTaskbarPolicy(path, value => recovered);
                if (restarted.Observe(differentWindow) != "restored" || recovered.Adds != 2 ||
                    !restarted.NeedsWork(differentWindow) || restarted.Observe(differentWindow) != "remove-requested" ||
                    differentWindow.Removes != 1 || restarted.RequestRestore() != "restored" || File.Exists(path))
                    throw new InvalidOperationException("Startup recovery suppressed an unrelated new queue window.");

                var next = new Fixture { Identity = "101|200|300" };
                policy = new LeagueQueueTaskbarPolicy(path, value => value == next.Identity ? next : null);
                policy.Observe(next);
                next.FailAdd = true;
                policy.Observe(null);
                policy.Observe(null);
                policy.Observe(null);
                if (next.Adds != 2 || policy.NeedsWork(null) || !File.Exists(path))
                    throw new InvalidOperationException("Taskbar recovery must retain failed lease and stop bounded retries.");
                next.FailAdd = false;
                if (policy.RequestRestore() != "restored" || next.Adds != 3 || File.Exists(path))
                    throw new InvalidOperationException("Explicit restore could not recover the retained taskbar lease.");

                policy = new LeagueQueueTaskbarPolicy(path, value => value == next.Identity ? next : null);
                policy.Observe(next);
                next.Current = false; next.Gone = true;
                if (policy.Observe(null) != "owner-gone" || next.Adds != 3 || File.Exists(path))
                    throw new InvalidOperationException("A gone window was targeted by taskbar restoration.");

                var departed = new Fixture { Identity = "102|200|300", FailAdd = true };
                policy = new LeagueQueueTaskbarPolicy(path, value => value == departed.Identity ? departed : null);
                policy.Observe(departed);
                policy.Observe(null);
                policy.Observe(null);
                if (policy.NeedsWork(null) || departed.Adds != 2 || !File.Exists(path))
                    throw new InvalidOperationException("Exhausted taskbar restoration must stop automatic Shell retries.");
                departed.Current = false; departed.Gone = true;
                if (!policy.NeedsWork(null) || policy.Observe(null) != "owner-gone" ||
                    departed.Adds != 2 || File.Exists(path) || policy.NeedsWork(null))
                    throw new InvalidOperationException("A later confirmed owner departure must retire the exhausted journal without a Shell call.");
                var replacement = new Fixture { Identity = "103|200|301" };
                if (!policy.NeedsWork(replacement) || policy.Observe(replacement) != "remove-requested" ||
                    replacement.Removes != 1 || policy.RequestRestore() != "restored" || File.Exists(path))
                    throw new InvalidOperationException("Retired owner must not block a new queue window.");

                File.WriteAllText(path, "invalid");
                policy = new LeagueQueueTaskbarPolicy(path, value => null);
                if (policy.Observe(first) != null || policy.NeedsWork(first) || first.Removes != 1 ||
                    policy.RequestRestore() != "journal-blocked")
                    throw new InvalidOperationException("Malformed recovery record allowed another removal.");
                File.Delete(path);
                policy = new LeagueQueueTaskbarPolicy(path, value => first);
                policy.Observe(null);
                File.WriteAllText(path, first.Identity);
                if (policy.Observe(first) != "journal-blocked" || first.Removes != 1)
                    throw new InvalidOperationException("Failed exclusive journal creation allowed taskbar removal.");
                File.Delete(path);

                var uncertain = new Fixture { FailRemove = true };
                policy = new LeagueQueueTaskbarPolicy(path, value => uncertain);
                if (policy.Observe(uncertain) != "remove-rejected" || !File.Exists(path) ||
                    !policy.NeedsWork(uncertain) || policy.Observe(uncertain) != "restored" ||
                    uncertain.Adds != 1 || File.Exists(path))
                    throw new InvalidOperationException("Ambiguous removal did not reconcile its journal.");

                var skipped = new Fixture { SkipRemove = true };
                policy = new LeagueQueueTaskbarPolicy(path, value => skipped);
                if (policy.Observe(skipped) != "remove-not-attempted" || skipped.Removes != 0 || skipped.Adds != 0 ||
                    File.Exists(path) || policy.NeedsWork(skipped))
                    throw new InvalidOperationException("Unissued shell removal must retire intent without adding a taskbar item.");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
