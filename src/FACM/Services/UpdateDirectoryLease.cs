using System;
using System.IO;

namespace FACM.Services
{
    internal static class UpdateDirectoryLease
    {
        internal static FileStream Acquire(string directory)
        {
            Directory.CreateDirectory(directory);
            for (var item = new DirectoryInfo(directory); item != null; item = item.Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Update lease directory is linked.");
            var path = Path.Combine(directory, "update-transaction.lock");
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Update lease file is linked.");
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "GGman-UpdateLease-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (Acquire(root))
                {
                    var rejected = false;
                    try { using (Acquire(root)) { } }
                    catch (IOException) { rejected = true; }
                    if (!rejected) throw new InvalidOperationException("Update directory lease admitted two writers.");
                }
                using (Acquire(root)) { }
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}
