using System;
using System.IO;
using System.Linq;

namespace FACM.Services
{
    internal static class PortableFileMigration
    {
        private static readonly object Gate = new object();

        // The legacy copy remains untouched. A preexisting portable file is never
        // replaced by a possibly older copy, and unavailable data is not "missing".
        internal static bool CopyIfAbsent(string legacy, string destination, int maximumBytes)
        {
            lock (Gate)
            {
                string stage = null;
                try
                {
                    if (maximumBytes <= 0 || string.IsNullOrWhiteSpace(destination)) return false;
                    destination = Path.GetFullPath(destination);
                    if (Exists(destination, out var attributes))
                        return (attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0 &&
                            OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(destination));
                    if (string.IsNullOrWhiteSpace(legacy)) return true;
                    legacy = Path.GetFullPath(legacy);
                    if (!Exists(legacy, out attributes)) return true;
                    if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
                        !OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(legacy))) return false;
                    if (string.Equals(legacy, destination, StringComparison.OrdinalIgnoreCase)) return true;

                    using (var input = new FileStream(legacy, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (input.Length > maximumBytes) return false;
                        var bytes = new byte[(int)input.Length];
                        for (var offset = 0; offset < bytes.Length;)
                        {
                            var read = input.Read(bytes, offset, bytes.Length - offset);
                            if (read == 0) return false;
                            offset += read;
                        }
                        if (input.ReadByte() != -1) return false;
                        var directory = Path.GetDirectoryName(destination);
                        if (!SafeExistingAncestor(directory)) return false;
                        Directory.CreateDirectory(directory);
                        if (!OwnedFileRetention.IsPlainDirectory(directory)) return false;
                        stage = destination + ".migrate-" + Guid.NewGuid().ToString("N");
                        using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            output.Write(bytes, 0, bytes.Length);
                            output.Flush(true);
                        }
                        if (!File.ReadAllBytes(stage).SequenceEqual(bytes) || Exists(destination, out _)) return false;
                        File.Move(stage, destination);
                        return true;
                    }
                }
                catch { return false; }
                finally
                {
                    try { if (stage != null && File.Exists(stage)) File.Delete(stage); }
                    catch { }
                }
            }
        }

        private static bool Exists(string path, out FileAttributes attributes)
        {
            try { attributes = File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { attributes = default(FileAttributes); return false; }
            catch (DirectoryNotFoundException) { attributes = default(FileAttributes); return false; }
        }

        private static bool SafeExistingAncestor(string path)
        {
            for (var directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
                if (Exists(directory.FullName, out var attributes))
                    return (attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == FileAttributes.Directory &&
                        OwnedFileRetention.IsPlainDirectory(directory.FullName);
            return false;
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-StorageMigration-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var legacy = Path.Combine(root, "legacy.txt");
                var target = Path.Combine(root, "data", "portable.txt");
                File.WriteAllText(legacy, "legacy");
                if (CopyIfAbsent(legacy, target, 1) || File.Exists(target))
                    throw new InvalidOperationException("Migration accepted an oversized source.");
                if (!CopyIfAbsent(legacy, target, 64) || File.ReadAllText(target) != "legacy" || !File.Exists(legacy))
                    throw new InvalidOperationException("Migration did not preserve and verify the source.");
                File.WriteAllText(target, "new");
                if (!CopyIfAbsent(legacy, target, 64) || File.ReadAllText(target) != "new")
                    throw new InvalidOperationException("Migration replaced an existing portable file.");
                if (!CopyIfAbsent(Path.Combine(root, "absent.txt"), Path.Combine(root, "absent-target.txt"), 64))
                    throw new InvalidOperationException("Absent migration source was not handled.");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
