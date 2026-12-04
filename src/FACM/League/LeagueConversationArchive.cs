using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using FACM.Services;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueConversationArchive
    {
        internal const int DisplayLimit = 80;
        internal const int QueryLimit = 120;
        private const int Capacity = 1000;
        private const int MaxFileBytes = 32 * 1024 * 1024;
        private static readonly TimeSpan Retention = TimeSpan.FromDays(30);
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly object FileGate = new object();
        private const long ArchiveBudget = 128L * 1024 * 1024;
        private readonly string _directory;
        private readonly string _legacy;
        private readonly Func<DateTimeOffset> _clock;

        internal sealed class Row
        {
            public string Key { get; set; }
            public string Conversation { get; set; }
            public string Sender { get; set; }
            public string Body { get; set; }
            public string Timestamp { get; set; }
            public string ObservedChange { get; set; }
            public long SavedAt { get; set; }
        }

        internal sealed class View
        {
            internal Row[] Rows;
            internal int Matched;
            internal int Count;
            internal int Saved;
            internal string Query;
        }

        internal LeagueConversationArchive(string directory = null, Func<DateTimeOffset> clock = null)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _directory = directory ?? Path.Combine(RuntimePaths.DataDirectory, "conversation-archive");
            _legacy = directory == null && !string.IsNullOrWhiteSpace(local) ?
                Path.Combine(local, "GGman", "ConversationArchive") : null;
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        internal static bool Supports(string platform, string account)
        {
            return !string.IsNullOrEmpty(platform) && LeagueSocialManagementService.SafeId(account);
        }

        internal static bool ValidQuery(string query)
        {
            return query != null && query.Length <= QueryLimit && !query.Any(char.IsControl);
        }

        internal View Apply(string platform, string account, LeagueConversationSnapshot snapshot, string query,
            bool clear, string exportPath, CancellationToken token)
        {
            if (!Supports(platform, account) || !ValidQuery(query))
                throw new ArgumentException("Invalid conversation archive scope.");
            if (_directory == null || !Path.IsPathRooted(_directory)) throw new DirectoryNotFoundException();
            var key = Digest(platform + "\n" + account);
            var file = Path.Combine(_directory, Convert.ToBase64String(key).Replace('/', '_').Replace('+', '-').TrimEnd('=') + ".bin");
            lock (FileGate)
            {
                token.ThrowIfCancellationRequested();
                if (_legacy != null) MigrateAccount(Path.Combine(_legacy, Path.GetFileName(file)), file, key);
                if (clear)
                {
                    Delete(file);
                    return Search(Array.Empty<Row>(), query);
                }
                var now = _clock();
                var stored = Read(file, key);
                var cutoff = now.Subtract(Retention);
                var rows = stored.Where(x => x.SavedAt > cutoff.UtcTicks)
                    .ToDictionary(x => x.Key, StringComparer.Ordinal);
                var saved = 0;
                if (snapshot != null)
                {
                    var entry = snapshot.At(snapshot.IndexOf(snapshot.SelectedId));
                    foreach (var message in snapshot.Messages.Reverse<LeagueConversationMessage>().Take(Capacity))
                    {
                        var id = Convert.ToBase64String(Digest(entry.Id + "\n" + message.Id));
                        var old = rows.TryGetValue(id, out var prior) ? prior : null;
                        var utc = message.Time?.ToUniversalTime();
                        if (utc.HasValue && (utc.Value <= cutoff || utc.Value > now)) continue;
                        var timestamp = utc?.ToString("O", CultureInfo.InvariantCulture);
                        var body = new string(message.Body.Where(c => !char.IsControl(c) || c == '\n' || c == '\t').ToArray());
                        // A recycled message ID with a different timestamp is a fresh observation.
                        var sameObservation = old != null && old.Timestamp == timestamp;
                        rows[id] = new Row
                        {
                            Key = id, Conversation = Limit(string.IsNullOrEmpty(entry.Name) ? entry.Label : entry.Name, 250),
                            Sender = Limit(snapshot.SenderLabel(message), 150),
                            Body = body, Timestamp = timestamp,
                            ObservedChange = sameObservation ? (old.Body == body || timestamp == null ? old.ObservedChange :
                                now.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)) : null,
                            SavedAt = sameObservation ? old.SavedAt : utc?.UtcTicks ?? now.UtcTicks
                        };
                        saved++;
                    }
                }
                var retained = rows.Values.OrderByDescending(row => row.SavedAt).ThenBy(row => row.Key, StringComparer.Ordinal)
                    .Take(Capacity).ToArray();
                token.ThrowIfCancellationRequested();
                if (retained.Length == 0) Delete(file);
                else if (snapshot != null || retained.Length != stored.Count)
                    SaveArchive(file, key, retained, snapshot != null, token);
                var result = Search(retained, query);
                result.Saved = saved;
                if (exportPath != null && result.Matched > 0)
                {
                    var rowsForExport = Filter(retained, result.Query).Select(row => new
                        { conversation = row.Conversation, sender = row.Sender, timestamp = row.Timestamp, body = row.Body,
                            observedChange = row.ObservedChange });
                    var content = Serializer().Serialize(new { version = 1, messages = rowsForExport.ToArray() });
                    WriteAtomic(exportPath, Utf8.GetBytes(content), token);
                }
                return result;
            }
        }

        private static View Search(Row[] rows, string query)
        {
            query = query.Trim();
            var matching = Filter(rows, query).ToArray();
            return new View { Rows = matching.Take(DisplayLimit).ToArray(), Matched = matching.Length, Count = rows.Length, Query = query };
        }

        private static string Limit(string text, int max)
        {
            return text.Length <= max ? text : text.Substring(0, max);
        }

        private static IEnumerable<Row> Filter(IEnumerable<Row> rows, string query)
        {
            return rows.Where(row => row.Body.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                row.Sender.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                row.Conversation.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static List<Row> Read(string path, byte[] key)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                    !OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(path))) throw new InvalidDataException();
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Length <= 0 || stream.Length > MaxFileBytes) throw new InvalidDataException();
                    using (var reader = new BinaryReader(stream))
                    {
                        var data = ProtectedData.Unprotect(reader.ReadBytes((int)stream.Length), key, DataProtectionScope.CurrentUser);
                        var rows = Serializer().Deserialize<List<Row>>(Utf8.GetString(data));
                        if (rows == null || rows.Count > Capacity || rows.Any(x => x == null || x.Key?.Length != 44 ||
                            x.Conversation == null || x.Conversation.Length > 250 || x.Sender == null || x.Sender.Length > 150 ||
                            x.Body == null || x.Body.Length > 4096 || x.Timestamp?.Length > 40 ||
                            x.ObservedChange?.Length > 40 || x.SavedAt <= 0) ||
                            rows.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != rows.Count)
                            throw new InvalidDataException();
                        return rows;
                    }
                }
            }
            catch (FileNotFoundException) { return new List<Row>(); }
            catch (DirectoryNotFoundException) { return new List<Row>(); }
        }

        private static bool TryKey(string name, out byte[] key)
        {
            key = null;
            if (name.Length != 47 || !name.EndsWith(".bin", StringComparison.Ordinal)) return false;
            try
            {
                var encoded = name.Substring(0, 43);
                key = Convert.FromBase64String(encoded.Replace('_', '/').Replace('-', '+') + "=");
                return key.Length == 32 && Convert.ToBase64String(key).Replace('/', '_').Replace('+', '-').TrimEnd('=') == encoded;
            }
            catch (FormatException) { return false; }
        }

        private static bool RegularFileExists(string path)
        {
            try
            {
                var attrs = File.GetAttributes(path);
                if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
                    !OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(path))) throw new InvalidDataException();
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static void MigrateAccount(string source, string destination, byte[] key)
        {
            if (!RegularFileExists(source)) return;
            // Verify decryption before transferring ownership. A conflict is never overwritten.
            Read(source, key);
            if (!PortableFileMigration.CopyIfAbsent(source, destination, MaxFileBytes) ||
                !RegularFileExists(destination)) throw new IOException("聊天归档迁移未完成。");
            Read(destination, key);
            using (var left = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var right = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                if (left.Length != right.Length || !sha.ComputeHash(left).SequenceEqual(sha.ComputeHash(right)))
                    throw new IOException("聊天归档存在迁移冲突，已保留两份数据。");
                // Source is held against concurrent writes; the verified target remains open.
                File.Delete(source);
            }
        }

        private static long Measure(string directory, CancellationToken token)
        {
            if (string.IsNullOrEmpty(directory)) return 0;
            try { File.GetAttributes(directory); }
            catch (DirectoryNotFoundException) { return 0; }
            catch (FileNotFoundException) { return 0; }
            if (!OwnedFileRetention.IsPlainDirectory(directory)) throw new IOException("聊天归档目录不可用。");
            long bytes = 0;
            int examined = 0;
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
            {
                token.ThrowIfCancellationRequested();
                if (++examined > OwnedFileRetention.ScanLimit) throw new IOException("聊天归档容量无法完整核实。");
                if (TryKey(file.Name, out _) && (file.Attributes & FileAttributes.ReparsePoint) == 0)
                    bytes = checked(bytes + file.Length);
            }
            return bytes;
        }

        private void SaveArchive(string file, byte[] key, Row[] rows, bool adding, CancellationToken token)
        {
            var bytes = ProtectedData.Protect(Utf8.GetBytes(Serializer().Serialize(rows)), key, DataProtectionScope.CurrentUser);
            var oldBytes = RegularFileExists(file) ? new FileInfo(file).Length : 0;
            if (adding && bytes.LongLength > oldBytes &&
                Measure(_directory, token) + Measure(_legacy, token) - oldBytes + bytes.LongLength > ArchiveBudget)
                throw new IOException("聊天归档已达到容量上限，请先导出或删除不需要的记录。");
            WriteAtomic(file, bytes, token);
        }

        internal static StorageSweepResult MaintainArchives(CancellationToken token)
        {
            var store = new LeagueConversationArchive();
            if (!Monitor.TryEnter(FileGate)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var result = new StorageSweepResult();
                var watch = Stopwatch.StartNew();
                var cutoff = DateTimeOffset.UtcNow.Subtract(Retention).UtcTicks;
                foreach (var directory in new[] { store._directory, store._legacy })
                {
                    if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) continue;
                    if (!OwnedFileRetention.IsPlainDirectory(directory))
                    { result.State = "unsafe_directory"; continue; }
                    foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
                    {
                        token.ThrowIfCancellationRequested();
                        if (++result.Examined > OwnedFileRetention.ScanLimit || watch.Elapsed > TimeSpan.FromSeconds(3))
                        { result.State = "partial_scan_budget"; return result; }
                        if (!TryKey(file.Name, out var key)) continue;
                        try
                        {
                            if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                            { result.Skipped++; result.State = "partial_metadata"; continue; }
                            var before = file.Length;
                            result.ObservedFiles++; result.ObservedBytes += before;
                            var rows = Read(file.FullName, key);
                            var retained = rows.Where(row => row.SavedAt > cutoff).ToArray();
                            if (retained.Length == 0 && rows.Count > 0)
                            {
                                token.ThrowIfCancellationRequested();
                                Delete(file.FullName);
                                result.DeletedFiles++; result.DeletedBytes += before;
                            }
                            else if (retained.Length != rows.Count)
                            {
                                WriteAtomic(file.FullName, ProtectedData.Protect(
                                    Utf8.GetBytes(Serializer().Serialize(retained)), key, DataProtectionScope.CurrentUser), token);
                                result.DeletedBytes += Math.Max(0, before - new FileInfo(file.FullName).Length);
                            }
                            if (directory == store._legacy && File.Exists(file.FullName))
                                MigrateAccount(file.FullName, Path.Combine(store._directory, file.Name), key);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch { result.Skipped++; result.State = "partial_metadata"; }
                    }
                }
                if (Measure(store._directory, token) + Measure(store._legacy, token) > ArchiveBudget &&
                    result.State == "complete") result.State = "protected_over_budget";
                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch { return new StorageSweepResult { State = "unavailable" }; }
            finally { Monitor.Exit(FileGate); }
        }

        private static void WriteAtomic(string path, byte[] bytes, CancellationToken token)
        {
            if (bytes.Length > MaxFileBytes) throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(path)) ||
                (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                throw new IOException("归档路径不可用。");
            StorageCapacity.RequireRoom(path, bytes.LongLength, StorageCapacity.OptionalReserveBytes);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                token.ThrowIfCancellationRequested();
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }

        private static void Delete(string path)
        {
            try { File.Delete(path); }
            catch (DirectoryNotFoundException) { }
        }

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = MaxFileBytes, RecursionLimit = 10 };
        }

        private static byte[] Digest(string value)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(Utf8.GetBytes(value));
        }

    }
}
