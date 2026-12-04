using System;
using System.IO;
using System.Threading;

namespace FACM.Services
{
    internal sealed class LocalEscProfileStore
    {
        private readonly string _primary;
        private readonly string _recovery;
        private readonly object _gate = new object();

        internal LocalEscProfileStore(string root)
        {
            _primary = Path.Combine(root, "esc-primary.json");
            _recovery = Path.Combine(root, "esc-recovery.json");
        }

        internal EscSettingsBundle Read()
        {
            lock (_gate)
                return File.Exists(_primary) ? EscSettingsBackup.ReadLocal(_primary) : null;
        }

        internal void Save(string directory)
        {
            lock (_gate)
            {
                var snapshot = EscSettingsBackup.Capture(directory);
                if (!GameProfileStore.MatchesEsc(EscSettingsBackup.Capture(directory), snapshot))
                    throw new IOException("读取期间游戏配置发生变化，请重试。");
                EscSettingsBackup.SaveFixed(snapshot, _primary);
            }
        }

        internal bool Apply(string directory, CancellationToken token)
        {
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                var primary = Read();
                if (primary == null)
                    throw new InvalidOperationException("请先保存主要游戏配置。");
                var current = EscSettingsBackup.Capture(directory);
                if (GameProfileStore.MatchesEsc(current, primary)) return false;
                token.ThrowIfCancellationRequested();
                EscSettingsBackup.Restore(primary, directory, _recovery, token);
                return true;
            }
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-LocalEsc-" + Guid.NewGuid().ToString("N"));
            var config = Path.Combine(root, "Game", "Config");
            Directory.CreateDirectory(config);
            try
            {
                var store = new LocalEscProfileStore(root);
                if (store.Read() != null) throw new InvalidOperationException("Unexpected primary.");
                var file = Path.Combine(config, "input.ini");
                File.WriteAllText(file, "[Game]\nA=1\n");
                File.WriteAllText(Path.Combine(config, "game.cfg"), "[General]\nWindowMode=2\n");
                File.WriteAllText(Path.Combine(config, "PersistedSettings.json"), "{}");
                store.Save(config);
                var primaryPath = Path.Combine(root, "esc-primary.json");
                var recoveryPath = Path.Combine(root, "esc-recovery.json");
                var original = File.ReadAllBytes(primaryPath);
                if (store.Read().Files.Count != 3 || store.Apply(config, CancellationToken.None))
                    throw new InvalidOperationException("Primary snapshot or unchanged check failed.");
                File.WriteAllText(file, "[Game]\nA=2\n");
                var reopened = new LocalEscProfileStore(root);
                if (!reopened.Apply(config, CancellationToken.None) ||
                    !File.ReadAllText(file).Contains("A=1") ||
                    !GameProfileStore.MatchesEsc(reopened.Read(), EscSettingsBackup.Capture(config)))
                    throw new InvalidOperationException("Local primary restore failed.");
                var backup = EscSettingsBackup.ReadLocal(recoveryPath);
                if (!System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(
                    backup.Files.Find(x => x.Name == "input.ini").Data)).Contains("A=2"))
                    throw new InvalidOperationException("Recovery snapshot did not retain previous configuration.");
                File.WriteAllText(file, "[Game]\nA=3\n");
                using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    try { reopened.Apply(config, CancellationToken.None); throw new InvalidOperationException("Locked source accepted."); }
                    catch (IOException) { }
                }
                if (!File.ReadAllText(file).Contains("A=3") || !reopened.Apply(config, CancellationToken.None) ||
                    !System.Linq.Enumerable.SequenceEqual(original, File.ReadAllBytes(primaryPath)))
                    throw new InvalidOperationException("Primary changed without explicit save.");
                if (Directory.Exists(Path.Combine(root, "data")) || Directory.GetFiles(root).Length != 2)
                    throw new InvalidOperationException("Local sync created unexpected storage.");
                // The second file can be readable yet refuse replacement. The first write must roll back.
                var persisted = Path.Combine(config, "PersistedSettings.json");
                var game = Path.Combine(config, "game.cfg");
                File.WriteAllText(persisted, "{\"changed\":true}");
                File.WriteAllText(game, "[General]\nWindowMode=1\n");
                var beforeFailure = File.ReadAllBytes(persisted);
                using (var locked = new FileStream(game, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { reopened.Apply(config, CancellationToken.None); throw new InvalidOperationException("Partially locked restore accepted."); }
                    catch (IOException) { }
                }
                if (!System.Linq.Enumerable.SequenceEqual(beforeFailure, File.ReadAllBytes(persisted)) ||
                    !File.ReadAllText(game).Contains("WindowMode=1"))
                    throw new InvalidOperationException("Partial restore failed to roll back the earlier file.");
                File.WriteAllText(primaryPath, "{}");
                try { reopened.Apply(config, CancellationToken.None); throw new InvalidOperationException("Corrupt primary accepted."); }
                catch (ArgumentException) { }
                catch (InvalidDataException) { }
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
