using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace FACM.League
{
    internal sealed class LeagueHighlightStore
    {
        private static readonly Regex MediaName = new Regex(@"^capture-[0-9]{17}-[0-9]+-[0-9]+-[0-9a-f]{32}\.(png|avi)$", RegexOptions.CultureInvariant);
        private static readonly Regex PendingName = new Regex(@"^\.pending-[0-9a-f]{32}$", RegexOptions.CultureInvariant);
        internal const int MaxFiles = 60;
        internal const long MaxBytes = 256L * 1024 * 1024;
        private readonly string _directory;

        internal LeagueHighlightStore(string directory = null)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _directory = directory ?? (string.IsNullOrWhiteSpace(local) ? null : Path.Combine(local, "GGman", "Highlights"));
        }

        internal string ExistingDirectory => Directory.Exists(_directory) && IsRegularDirectory(_directory) &&
            IsRegularDirectory(Path.GetDirectoryName(_directory)) ? _directory : null;

        internal string PrepareDirectory()
        {
            if (_directory == null) return null;
            var parent = Path.GetDirectoryName(_directory);
            if (!IsRegularDirectory(parent) || !IsRegularDirectory(_directory)) return null;
            Directory.CreateDirectory(_directory);
            return ExistingDirectory;
        }

        internal string Begin()
        {
            var directory = PrepareDirectory();
            if (directory == null) return null;
            var stale = DateTime.UtcNow.AddHours(-1);
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles(".pending-*", SearchOption.TopDirectoryOnly))
                if ((file.Attributes & FileAttributes.ReparsePoint) == 0 && PendingName.IsMatch(file.Name) && file.LastWriteTimeUtc < stale)
                    file.Delete();
            return Path.Combine(directory, ".pending-" + Guid.NewGuid().ToString("N"));
        }

        internal bool Commit(string temporary, long game, int eventId, string extension, CancellationToken token,
            Func<Action, bool> publish = null)
        {
            token.ThrowIfCancellationRequested();
            if (ExistingDirectory == null || (extension != ".png" && extension != ".avi")) return false;
            var length = new FileInfo(temporary).Length;
            if (length <= 0 || length > MaxBytes) return false;
            var files = new DirectoryInfo(_directory).EnumerateFiles("capture-*", SearchOption.TopDirectoryOnly)
                .Where(file => (file.Attributes & FileAttributes.ReparsePoint) == 0 && MediaName.IsMatch(file.Name))
                .OrderBy(file => file.Name, StringComparer.Ordinal).ToList();
            var cutoff = DateTime.UtcNow.AddDays(-7).ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            var bytes = files.Sum(file => file.Length);
            for (var index = 0; index < files.Count; index++)
            {
                if (files.Count - index < MaxFiles && bytes + length <= MaxBytes &&
                    string.CompareOrdinal(files[index].Name.Substring(8, 17), cutoff) >= 0) break;
                token.ThrowIfCancellationRequested();
                bytes -= files[index].Length;
                files[index].Delete();
            }
            var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            var name = string.Format(CultureInfo.InvariantCulture, "capture-{0}-{1}-{2}-{3}{4}", stamp, game, eventId, Guid.NewGuid().ToString("N"), extension);
            void Move()
            {
                token.ThrowIfCancellationRequested();
                File.Move(temporary, Path.Combine(_directory, name));
            }
            if (publish != null) return publish(Move);
            Move();
            return true;
        }

        private static bool IsRegularDirectory(string path) => !string.IsNullOrEmpty(path) &&
            (!Directory.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0);
    }
}
