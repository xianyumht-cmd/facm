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
            internal int OmittedByCapacity;
            internal bool PreservedVerifiedRows;
            internal string Query, DeleteStamp;
            internal int Removed;
        }

        internal LeagueConversationArchive(string directory = null, Func<DateTimeOffset> clock = null, string legacyDirectory = null)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _directory = directory ?? Path.Combine(RuntimePaths.DataDirectory, "conversation-archive");
            _legacy = legacyDirectory ?? (directory == null && !string.IsNullOrWhiteSpace(local) ?
                Path.Combine(local, "GGman", "ConversationArchive") : null);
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
            bool clear, string exportPath, CancellationToken token, string deleteStamp = null)
        {
            if (!Supports(platform, account) || !ValidQuery(query))
                throw new ArgumentException("Invalid conversation archive scope.");
            if (_directory == null || !Path.IsPathRooted(_directory)) throw new DirectoryNotFoundException();
            var key = Digest(platform + "\n" + account);
            var file = Path.Combine(_directory, Convert.ToBase64String(key).Replace('/', '_').Replace('+', '-').TrimEnd('=') + ".bin");
            lock (FileGate)
            {
                token.ThrowIfCancellationRequested();
                if (_legacy != null) MigrateAccount(Path.Combine(_legacy, Path.GetFileName(file)), file, key, token);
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
                if (deleteStamp != null)
                {
                    if (string.IsNullOrWhiteSpace(query) || clear || snapshot != null || exportPath != null)
                        throw new ArgumentException("A scoped deletion requires a prior nonempty search.");
                    var visibleBefore = rows.Values.Where(row => row.SavedAt <= now.UtcTicks)
                        .OrderByDescending(row => row.SavedAt).ThenBy(row => row.Key, StringComparer.Ordinal).ToArray();
                    var before = Search(visibleBefore, query);
                    if (before.Matched == 0 || before.DeleteStamp != deleteStamp) return before;
                    var selectedKeys = new HashSet<string>(Filter(visibleBefore, before.Query).Select(row => row.Key), StringComparer.Ordinal);
                    var remaining = stored.Where(row => !selectedKeys.Contains(row.Key))
                        .OrderByDescending(row => row.SavedAt).ThenBy(row => row.Key, StringComparer.Ordinal).ToArray();
                    token.ThrowIfCancellationRequested();
                    if (remaining.Length == 0) Delete(file);
                    else SaveArchive(file, key, remaining, false, token);
                    var after = Search(remaining.Where(row => row.SavedAt > cutoff.UtcTicks && row.SavedAt <= now.UtcTicks).ToArray(), query);
                    after.Removed = selectedKeys.Count;
                    return after;
                }
                var candidates = snapshot == null ? null : new HashSet<string>(StringComparer.Ordinal);
                var preservedVerifiedRows = false;
                if (snapshot != null)
                {
                    var entry = snapshot.At(snapshot.IndexOf(snapshot.SelectedId));
                    foreach (var message in snapshot.Messages.Reverse<LeagueConversationMessage>().Take(Capacity))
                    {
                        var id = Convert.ToBase64String(Digest(entry.Id + "\n" + message.Id));
                        var old = rows.TryGetValue(id, out var prior) ? prior : null;
                        var utc = message.Time?.ToUniversalTime();
                        if (utc.HasValue && (utc.Value <= cutoff || utc.Value > now)) continue;
                        // A row hidden by a clock rollback must not be replaced even if the
                        // incoming row now provides a timestamp older than the rolled-back clock.
                        if (old != null && old.SavedAt > now.UtcTicks)
                        {
                            preservedVerifiedRows = true;
                            continue;
                        }
                        if (old?.Timestamp != null && (!utc.HasValue ||
                            DateTimeOffset.TryParseExact(old.Timestamp, "O", CultureInfo.InvariantCulture, DateTimeStyles.None,
                                out var previousTime) && utc.Value < previousTime))
                        {
                            // A late page can still carry the older observation for a recycled message ID.
                            preservedVerifiedRows = true;
                            continue;
                        }
                        var timestamp = utc?.ToString("O", CultureInfo.InvariantCulture);
                        var body = new string(message.Body.Where(c => !char.IsControl(c) || c == '\n' || c == '\t').ToArray());
                        var conversation = Limit(string.IsNullOrEmpty(entry.Name) ? entry.Label : entry.Name, 250);
                        var sender = Limit(snapshot.SenderLabel(message), 150);
                        // A row with undecodable text must neither replace verified history
                        // nor prevent the remaining rows from being saved.
                        if (!CanEncodeText(body) || !CanEncodeText(conversation) || !CanEncodeText(sender))
                        {
                            preservedVerifiedRows |= old != null;
                            continue;
                        }
                        // A recycled message ID with a different timestamp is a fresh observation.
                        var sameObservation = old != null && old.Timestamp == timestamp;
                        if (sameObservation && old.Body != body &&
                            DateTimeOffset.TryParseExact(old.ObservedChange, "O", CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out var lastChange) && lastChange > now)
                        {
                            // A rolled-back clock cannot order a conflicting body against the last verified edit.
                            preservedVerifiedRows = true;
                            continue;
                        }
                        var updated = new Row
                        {
                            Key = id, Conversation = conversation, Sender = sender,
                            Body = body, Timestamp = timestamp,
                            ObservedChange = sameObservation ? (old.Body == body || timestamp == null ? old.ObservedChange :
                                now.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)) : null,
                            SavedAt = sameObservation ? old.SavedAt : utc?.UtcTicks ?? now.UtcTicks
                        };
                        rows[id] = Unchanged(old, updated) ? old : updated;
                        candidates.Add(id);
                    }
                }
                var retained = rows.Values.OrderByDescending(row => row.SavedAt).ThenBy(row => row.Key, StringComparer.Ordinal)
                    .Take(Capacity).ToArray();
                // Accepted messages can still lose admission to newer rows at the per-account limit.
                var saved = candidates == null ? 0 : retained.Count(row => candidates.Contains(row.Key));
                token.ThrowIfCancellationRequested();
                if (retained.Length == 0) Delete(file);
                // A repeated save of identical observations can acknowledge the retained rows
                // without rewriting the encrypted file or touching its modification time.
                else if (retained.Length != stored.Count || !retained.SequenceEqual(stored))
                    SaveArchive(file, key, retained, saved > 0, token);
                // A wall-clock rollback should not display or export future-dated rows,
                // but it also must not delete them from the protected local archive.
                var visible = retained.Where(row => row.SavedAt <= now.UtcTicks).ToArray();
                var result = Search(visible, query);
                result.Saved = saved;
                result.OmittedByCapacity = (candidates?.Count ?? 0) - saved;
                result.PreservedVerifiedRows = preservedVerifiedRows;
                if (exportPath != null && result.Matched > 0)
                {
                    var rowsForExport = Filter(visible, result.Query).Select(row => new
                        { conversation = row.Conversation, sender = row.Sender, timestamp = row.Timestamp, body = row.Body,
                            observedChange = row.ObservedChange });
                    var content = Serializer().Serialize(new { version = 1, messages = rowsForExport.ToArray() });
                    WriteAtomic(exportPath, Utf8.GetBytes(content), token);
                }
                return result;
            }
        }

        private static bool Unchanged(Row old, Row updated)
        {
            return old != null && old.Key == updated.Key && old.Conversation == updated.Conversation &&
                old.Sender == updated.Sender && old.Body == updated.Body && old.Timestamp == updated.Timestamp &&
                old.ObservedChange == updated.ObservedChange && old.SavedAt == updated.SavedAt;
        }

        private static View Search(Row[] rows, string query)
        {
            query = query.Trim();
            var matching = Filter(rows, query).ToArray();
            return new View { Rows = matching.Take(DisplayLimit).ToArray(), Matched = matching.Length, Count = rows.Length, Query = query,
                DeleteStamp = query.Length > 0 && matching.Length > 0 ?
                    Convert.ToBase64String(Digest(Serializer().Serialize(new { query, matching }))) : null };
        }

        private static bool CanEncodeText(string value)
        {
            for (var i = 0; i < value.Length; i++)
            {
                if (char.IsHighSurrogate(value[i]))
                {
                    if (++i == value.Length || !char.IsLowSurrogate(value[i])) return false;
                }
                else if (char.IsLowSurrogate(value[i])) return false;
            }
            return true;
        }

        private static string Limit(string text, int max)
        {
            if (text.Length <= max) return text;
            // The byte encoder is strict: never leave half a supplementary character in a clipped label.
            if (max > 0 && char.IsHighSurrogate(text[max - 1]) && char.IsLowSurrogate(text[max])) max--;
            return text.Substring(0, max);
        }

        private static IEnumerable<Row> Filter(IEnumerable<Row> rows, string query)
        {
            var needle = LeagueSearchText.FoldWidth(query);
            if (needle.Length == 0) return rows;
            bool Matches(string field) => LeagueSearchText.FoldWidth(field).IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
            return rows.Where(row => Matches(row.Body) || Matches(row.Sender) || Matches(row.Conversation));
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

        private static void MigrateAccount(string source, string destination, byte[] key, CancellationToken token)
        {
            if (!RegularFileExists(source)) return;
            // Never transfer an archive whose account key cannot decrypt its contents.
            Read(source, key);
            if (RegularFileExists(destination)) Read(destination, key);
            if (!PortableFileMigration.MoveVerified(source, destination, MaxFileBytes, token))
                throw new IOException("聊天归档迁移未完成或存在冲突，已保留原数据。");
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
                if (!TryKey(file.Name, out _)) continue;
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("聊天归档包含不可核实的文件。");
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
            return new LeagueConversationArchive().Maintain(token);
        }

        private StorageSweepResult Maintain(CancellationToken token)
        {
            var store = this;
            if (!Monitor.TryEnter(FileGate)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var result = new StorageSweepResult();
                var watch = Stopwatch.StartNew();
                var cutoff = _clock().Subtract(Retention).UtcTicks;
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
                                MigrateAccount(file.FullName, Path.Combine(store._directory, file.Name), key, token);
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

        internal static void ValidateForSmokeTest()
        {
            // A supplementary glyph crossing the limit must not invalidate the encrypted archive or export.
            const string glyph = "\U0001F41D";
            foreach (var limit in new[] { 150, 250 })
            {
                var prefix = new string('x', limit - 1);
                var clipped = Limit(prefix + glyph + "tail", limit);
                var fitting = new string('x', limit - 2) + glyph;
                if (clipped != prefix || Limit(fitting + "tail", limit) != fitting ||
                    Utf8.GetString(Utf8.GetBytes(clipped)) != prefix ||
                    Utf8.GetString(Utf8.GetBytes(fitting)) != fitting)
                    throw new InvalidOperationException("Conversation archive clipped a Unicode character.");
            }

            var root = Path.Combine(Path.GetTempPath(), "GGman-ArchiveRetention-" + Guid.NewGuid().ToString("N"));
            var portable = Path.Combine(root, "portable");
            var legacy = Path.Combine(root, "legacy");
            Directory.CreateDirectory(legacy);
            Directory.CreateDirectory(portable);
            try
            {
                var now = DateTimeOffset.UtcNow;
                var key = Digest("fixture\\naccount");
                var name = Convert.ToBase64String(key).Replace('/', '_').Replace('+', '-').TrimEnd('=') + ".bin";
                var source = Path.Combine(legacy, name);
                var target = Path.Combine(portable, name);
                var rows = new[]
                {
                    new Row { Key = Convert.ToBase64String(Digest("old")), Conversation = "fixture", Sender = "fixture",
                        Body = "expired", SavedAt = now.AddDays(-31).UtcTicks },
                    new Row { Key = Convert.ToBase64String(Digest("new")), Conversation = "fixture", Sender = "fixture",
                        Body = "recent", SavedAt = now.AddDays(-1).UtcTicks }
                };
                WriteAtomic(source, ProtectedData.Protect(Utf8.GetBytes(Serializer().Serialize(rows)), key,
                    DataProtectionScope.CurrentUser), CancellationToken.None);
                var otherKey = Digest("invalid");
                var invalid = Path.Combine(legacy, Convert.ToBase64String(otherKey).Replace('/', '_').Replace('+', '-').TrimEnd('=') + ".bin");
                File.WriteAllBytes(invalid, new byte[] { 1, 2, 3 });
                var store = new LeagueConversationArchive(portable, () => now, legacy);
                store.Maintain(CancellationToken.None);
                var kept = Read(target, key);
                if (File.Exists(source) || !File.Exists(invalid) || kept.Count != 1 || kept[0].Body != "recent")
                    throw new InvalidOperationException("Archive maintenance lost live or unreadable history.");
                store.Maintain(CancellationToken.None);
                if (Read(target, key).Count != 1) throw new InvalidOperationException("Archive maintenance is not idempotent.");

                const string platform = "fixture", account = "account";
                var message = new LeagueConversationMessage { Id = "one", Body = "initial", Time = now.AddHours(-1) };
                var snapshot = new LeagueConversationSnapshot
                {
                    SelectedId = "chat",
                    Entries = new List<LeagueConversationEntry> { new LeagueConversationEntry { Id = "chat", Name = "fixture" } },
                    Messages = new List<LeagueConversationMessage> { message }
                };
                var token = CancellationToken.None;
                store.Apply(platform, account, snapshot, "", false, null, token);
                var verifiedTime = message.Time;
                message.Body = "verified change";
                var verified = store.Apply(platform, account, snapshot, "", false, null, token).Rows.Single();
                message.Time = null;
                message.Body = "untimed response";
                var preserved = store.Apply(platform, account, snapshot, "", false, null, token);
                var original = preserved.Rows.Single();
                if (verified.ObservedChange == null || !preserved.PreservedVerifiedRows || preserved.Saved != 0 ||
                    original.Body != verified.Body || original.Timestamp != verified.Timestamp ||
                    original.ObservedChange != verified.ObservedChange || original.SavedAt != verified.SavedAt)
                    throw new InvalidOperationException("An untimed response replaced a verified archive record.");
                message.Time = verifiedTime;
                message.Body = "next verified change";
                var fresh = store.Apply(platform, account, snapshot, "", false, null, token);
                if (fresh.PreservedVerifiedRows || fresh.Saved != 1 || fresh.Rows.Single().Body != message.Body)
                    throw new InvalidOperationException("A timestamped response did not resume updating the archive.");
                message.Time = now.AddMinutes(-30);
                message.Body = "new message with recycled ID";
                var recycled = store.Apply(platform, account, snapshot, "", false, null, token).Rows.Single();
                if (recycled.Body != message.Body || recycled.ObservedChange != null)
                    throw new InvalidOperationException("A newer recycled ID is not an edit to the previous message.");
                message.Time = verifiedTime;
                message.Body = "late older page";
                var late = store.Apply(platform, account, snapshot, "", false, null, token);
                if (!late.PreservedVerifiedRows || late.Saved != 0 || late.Rows.Single().Body != recycled.Body ||
                    late.Rows.Single().Timestamp != recycled.Timestamp || late.Rows.Single().SavedAt != recycled.SavedAt)
                    throw new InvalidOperationException("A late older page overwrote the newer archived message.");

                var clock = now;
                var rollbackStore = new LeagueConversationArchive(portable, () => clock);
                message.Id = "untimed-rollback";
                message.Time = null;
                message.Body = "original untimed archive row";
                var baseline = rollbackStore.Apply(platform, account, snapshot, message.Body, false, null, token);
                if (baseline.Saved != 1 || baseline.Rows.Single().SavedAt != now.UtcTicks)
                    throw new InvalidOperationException("Could not seed an untimed archive row before rollback.");

                clock = now.AddMinutes(-5);
                message.Body = "unverified rollback replacement";
                var export = Path.Combine(root, "rollback.json");
                var rollback = rollbackStore.Apply(platform, account, snapshot, message.Body, false, export, token);
                if (rollback.Saved != 0 || !rollback.PreservedVerifiedRows || rollback.Matched != 0 || File.Exists(export))
                    throw new InvalidOperationException("An untimed refresh replaced a hidden archive row during rollback.");

                message.Time = clock.AddMinutes(-1);
                var newlyTimed = rollbackStore.Apply(platform, account, snapshot, message.Body, false, export, token);
                if (newlyTimed.Saved != 0 || !newlyTimed.PreservedVerifiedRows || newlyTimed.Matched != 0 || File.Exists(export))
                    throw new InvalidOperationException("A newly timestamped refresh replaced a hidden archive row during rollback.");

                clock = now;
                var recovered = rollbackStore.Apply(platform, account, null, "original untimed archive row", false, null, token);
                if (recovered.Rows.Single().SavedAt != now.UtcTicks)
                    throw new InvalidOperationException("Clock recovery did not restore the original untimed archive row.");

                message.Id = "timed-rollback";
                message.Time = now.AddHours(-1);
                message.Body = "first timed archive body";
                rollbackStore.Apply(platform, account, snapshot, message.Body, false, null, token);
                message.Body = "confirmed edit before rollback";
                var edit = rollbackStore.Apply(platform, account, snapshot, message.Body, false, null, token).Rows.Single();
                if (edit.ObservedChange == null)
                    throw new InvalidOperationException("Could not seed a confirmed observation time for the archive edit.");

                clock = now.AddMinutes(-5);
                message.Body = "conflicting body after rollback";
                var held = rollbackStore.Apply(platform, account, snapshot, "", false, null, token);
                var preservedEdit = held.Rows.Single(row => row.Key == edit.Key);
                if (held.Saved != 0 || !held.PreservedVerifiedRows || preservedEdit.Body != edit.Body ||
                    preservedEdit.ObservedChange != edit.ObservedChange)
                    throw new InvalidOperationException("A rolled-back clock rewrote the confirmed body or edit timestamp.");

                clock = now.AddMinutes(1);
                var resumed = rollbackStore.Apply(platform, account, snapshot, message.Body, false, null, token);
                var resumedEdit = resumed.Rows.Single();
                if (resumed.Saved != 1 || resumed.PreservedVerifiedRows ||
                    resumedEdit.Body != message.Body || resumedEdit.ObservedChange == edit.ObservedChange)
                    throw new InvalidOperationException("A recovered clock did not allow a new archived edit.");

                message.Body = "malformed \ud800";
                var validUnicode = new LeagueConversationMessage { Id = "valid-unicode", Body = "箭头 \U0001f680",
                    Time = now.AddMinutes(-3) };
                snapshot.Messages.Add(validUnicode);
                var mixedUnicodeRows = rollbackStore.Apply(platform, account, snapshot, "", false, null, token);
                if (mixedUnicodeRows.Saved != 1 || !mixedUnicodeRows.PreservedVerifiedRows ||
                    mixedUnicodeRows.Rows.Single(row => row.Key == resumedEdit.Key).Body != resumedEdit.Body ||
                    mixedUnicodeRows.Rows.Count(row => row.Body == validUnicode.Body) != 1)
                    throw new InvalidOperationException("Malformed archive text must not overwrite a row or block a valid peer.");
                snapshot.Messages.Remove(validUnicode);

                const string deleteAccount = "delete-fixture";
                message.Id = "deletable"; message.Time = now.AddMinutes(-1); message.Body = "remove this record";
                var deletionPreview = rollbackStore.Apply(platform, deleteAccount, snapshot, "remove this", false, null, token);
                message.Id = "retained"; message.Body = "leave this record";
                rollbackStore.Apply(platform, deleteAccount, snapshot, "", false, null, token);
                message.Id = "changed-match"; message.Body = "remove this additional record";
                rollbackStore.Apply(platform, deleteAccount, snapshot, "", false, null, token);
                var changedMatches = rollbackStore.Apply(platform, deleteAccount, null, "remove this", false, null, token, deletionPreview.DeleteStamp);
                if (changedMatches.Removed != 0 || changedMatches.Matched != 2)
                    throw new InvalidOperationException("Changed archive matches must not be deleted without a new preview.");
                var removedMatches = rollbackStore.Apply(platform, deleteAccount, null, "remove this", false, null, token, changedMatches.DeleteStamp);
                if (removedMatches.Removed != 2 || removedMatches.Matched != 0 || removedMatches.Count != 1 ||
                    rollbackStore.Apply(platform, deleteAccount, null, "", false, null, token).Rows.Single().Body != "leave this record")
                    throw new InvalidOperationException("Scoped archive deletion must preserve unmatched history.");

                const string crowdedAccount = "crowded";
                var crowdedKey = Digest(platform + "\n" + crowdedAccount);
                var crowdedName = Convert.ToBase64String(crowdedKey).Replace('/', '_').Replace('+', '-').TrimEnd('=') + ".bin";
                var crowdedPath = Path.Combine(portable, crowdedName);
                var seed = Enumerable.Range(0, Capacity).Select(i => new Row
                {
                    Key = Convert.ToBase64String(Digest("capacity-" + i.ToString(CultureInfo.InvariantCulture))),
                    Conversation = "fixture", Sender = "fixture", Body = "already saved",
                    SavedAt = now.AddMinutes(-10).AddSeconds(-i).UtcTicks
                }).ToArray();
                WriteAtomic(crowdedPath, ProtectedData.Protect(Utf8.GetBytes(Serializer().Serialize(seed)), crowdedKey,
                    DataProtectionScope.CurrentUser), token);
                var originalBytes = File.ReadAllBytes(crowdedPath);
                message.Id = "older-at-capacity";
                message.Time = now.AddDays(-2);
                message.Body = "older at capacity";
                var omitted = store.Apply(platform, crowdedAccount, snapshot, message.Body, false, null, token);
                if (omitted.Saved != 0 || omitted.OmittedByCapacity != 1 || omitted.Matched != 0 || omitted.Count != Capacity ||
                    LeagueConversationService.ArchiveSaveState(omitted) != "archive-capacity" ||
                    !File.ReadAllBytes(crowdedPath).SequenceEqual(originalBytes))
                    throw new InvalidOperationException("An older message discarded by the archive cap reported success or rewrote the archive.");

                snapshot.Messages.Add(new LeagueConversationMessage { Id = "new-at-capacity", Body = "new at capacity", Time = now.AddMinutes(-1) });
                var mixed = store.Apply(platform, crowdedAccount, snapshot, "at capacity", false, null, token);
                var persisted = Read(crowdedPath, crowdedKey);
                if (mixed.Saved != 1 || mixed.OmittedByCapacity != 1 || mixed.Matched != 1 || persisted.Count != Capacity ||
                    LeagueConversationService.ArchiveSaveState(mixed) != "archive-capacity" ||
                    !persisted.Any(row => row.Body == "new at capacity") || persisted.Any(row => row.Body == message.Body))
                    throw new InvalidOperationException("A partial archive save did not distinguish the persisted and omitted messages.");

            }
            finally { Directory.Delete(root, true); }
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
