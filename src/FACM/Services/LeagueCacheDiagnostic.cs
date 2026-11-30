using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FACM.Services
{
    // Explicit diagnostics only: bounded, read-only metadata census of the two
    // owned caches. No filenames or payloads are exported, no recursive scan.
    internal static class LeagueCacheDiagnostic
    {
        private const int ScanLimit = 2048;

        internal static void Append(StringBuilder output)
        {
            output.AppendLine("LeagueCacheSchema=1");
            AppendDirectory(output, Path.Combine(RuntimePaths.CacheDirectory, "league-public"), "public-data", ".bin", ScanLimit);
            AppendDirectory(output, Path.Combine(RuntimePaths.CacheDirectory, "mayhem-images"), "mayhem-images", ".img", ScanLimit);
        }

        private static void AppendDirectory(StringBuilder output, string directory, string lane, string extension, int limit)
        {
            var state = "complete";
            var examined = 0;
            var count = 0;
            long bytes = 0;
            try
            {
                // Directory.Exists conflates absence and denied access. Keep them distinct.
                var info = new DirectoryInfo(directory);
                foreach (var file in info.EnumerateFiles())
                {
                    if (examined >= limit) { state = "partial_scan_limit"; break; }
                    examined++;
                    try
                    {
                        if (!string.Equals(file.Extension, extension, StringComparison.OrdinalIgnoreCase)) continue;
                        var name = Path.GetFileNameWithoutExtension(file.Name);
                        if (name.Length != 64 || name.Any(ch => !Uri.IsHexDigit(ch))) continue;
                        if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                        { state = "partial_metadata"; continue; }
                        var size = file.Length;
                        bytes += size;
                        count++;
                    }
                    catch { state = "partial_metadata"; }
                }
            }
            catch (DirectoryNotFoundException) { state = examined == 0 ? "not_present" : "partial_metadata"; }
            catch { state = examined == 0 ? "unavailable" : "partial_metadata"; }
            output.AppendFormat(CultureInfo.InvariantCulture,
                "LeagueCache={0};State={1};Examined={2};ObservedEntries={3};ObservedBytes={4}",
                lane, state, examined, count, bytes).AppendLine();
        }

        internal static void ValidateForSmokeTest()
        {
            var root = Path.Combine(Path.GetTempPath(), "ggman-cache-census-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var builder = new StringBuilder();
                AppendDirectory(builder, Path.Combine(root, "missing"), "fixture", ".bin", 3);
                if (!builder.ToString().Contains("State=not_present;Examined=0;ObservedEntries=0;ObservedBytes=0"))
                    throw new InvalidOperationException("Absent cache census is not distinguishable.");
                File.WriteAllBytes(Path.Combine(root, new string('a', 64) + ".bin"), new byte[7]);
                File.WriteAllBytes(Path.Combine(root, new string('b', 64) + ".bin"), new byte[9]);
                File.WriteAllBytes(Path.Combine(root, "unrelated-private-name.bin"), new byte[100]);
                File.WriteAllBytes(Path.Combine(root, new string('c', 64) + ".img"), new byte[50]);
                Directory.CreateDirectory(Path.Combine(root, "nested"));
                File.WriteAllBytes(Path.Combine(root, "nested", new string('d', 64) + ".bin"), new byte[100]);
                builder.Clear();
                AppendDirectory(builder, root, "fixture", ".bin", 4);
                if (!builder.ToString().Contains("State=complete;Examined=4;ObservedEntries=2;ObservedBytes=16") ||
                    builder.ToString().Contains("unrelated-private-name") || builder.ToString().Contains(root))
                    throw new InvalidOperationException("Cache census lost ownership or privacy boundaries.");
                builder.Clear();
                AppendDirectory(builder, root, "fixture", ".bin", 1);
                if (!builder.ToString().Contains("State=partial_scan_limit;Examined=1;"))
                    throw new InvalidOperationException("Cache census exceeded scan bound.");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
