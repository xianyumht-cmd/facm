using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Linq;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.Mayhem
{
    /// <summary>
    /// A small, local-only cache for the public Mayhem top-ten ranking.
    /// Cached results are not asserted to be the latest Chinese patch.
    /// No account data, tokens, LCU metadata or personal statistics are stored.
    /// </summary>
    internal static class MayhemCompactRankingCache
    {
        internal static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(20);
        internal static readonly TimeSpan MaximumAge = TimeSpan.FromHours(24);
        private const int SchemaVersion = 1;
        private const int MaximumFileBytes = 32768;
        private static readonly object CacheGate = new object();

        internal sealed class Entry
        {
            internal MayhemRankingSnapshot Ranking;
            internal DateTime SavedUtc;
            internal bool Fresh;
        }

        private sealed class CacheDocument
        {
            public int Schema { get; set; }
            public string Mode { get; set; }
            public string Source { get; set; }
            public string Patch { get; set; }
            public string SavedUtc { get; set; }
            public List<MayhemTopChampion> TopTen { get; set; }
            public List<MayhemTopChampion> AllChampions { get; set; }
        }

        internal static string DefaultFilePath
        {
            get
            {
                return Path.Combine(RuntimePaths.CacheDirectory, "mayhem-top10-v1.json");
            }
        }

        private static string LegacyFilePath
        {
            get
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return string.IsNullOrEmpty(local) ? null : Path.Combine(local, "GGman", "cache", "mayhem-top10-v1.json");
            }
        }

        internal static Entry TryLoad(string path = null, DateTime? utcNow = null)
        {
            lock (CacheGate)
            {
                if (path == null)
                {
                    path = DefaultFilePath;
                    var legacy = LegacyFilePath;
                    if (!File.Exists(path) && legacy != null && TryLoadCore(legacy, utcNow) != null)
                        PortableFileMigration.MoveVerified(legacy, path, MaximumFileBytes, CancellationToken.None);
                }
                return TryLoadCore(path, utcNow);
            }
        }

        private static Entry TryLoadCore(string path, DateTime? utcNow)
        {
            try
            {
                if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                    !OwnedFileRetention.IsPlainDirectory(Path.GetDirectoryName(path))) return null;
                var json = ReadBoundedJson(path);
                if (json == null) return null;
                var record = new JavaScriptSerializer().Deserialize<CacheDocument>(json);
                if (record == null || record.Schema != SchemaVersion ||
                    !string.Equals(record.Mode, "aram-mayhem", StringComparison.Ordinal) ||
                    !IsApprovedSource(record.Source)) return null;

                DateTime saved;
                if (!DateTime.TryParseExact(record.SavedUtc, "o",
                    CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out saved))
                    return null;
                saved = saved.ToUniversalTime();
                var now = (utcNow ?? DateTime.UtcNow).ToUniversalTime();
                var age = now - saved;
                if (age < TimeSpan.FromMinutes(-5) || age > MaximumAge) return null;
                var ranking = new MayhemRankingSnapshot
                {
                    Source = record.Source,
                    Patch = record.Patch,
                    TopTen = record.TopTen,
                    AllChampions = record.AllChampions
                };
                if (!MayhemRankingSourceService.IsComplete(ranking)) return null;
                if (!MayhemRankingSourceService.IsExpandedValid(ranking))
                    ranking.AllChampions = null;
                return new Entry { Ranking = ranking, SavedUtc = saved, Fresh = age >= TimeSpan.Zero && age <= FreshFor };
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (Exception) { return null; } // Corrupt/untrusted local cache is never fatal.
        }

        private static string ReadBoundedJson(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                var length = stream.Length;
                if (length <= 0 || length > MaximumFileBytes) return null;
                var bytes = new byte[(int)length];
                var offset = 0;
                while (offset < bytes.Length)
                {
                    var read = stream.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0) return null;
                    offset += read;
                }
                if (stream.ReadByte() != -1) return null;
                // Preserve compatibility with UTF-8 BOM files without permitting
                // an unbounded StreamReader or a path-level check/read race.
                var start = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
                return new UTF8Encoding(false, true).GetString(bytes, start, bytes.Length - start);
            }
        }

        internal static bool TrySave(MayhemRankingSnapshot ranking, string path = null, DateTime? savedUtc = null)
        {
            lock (CacheGate) return TrySaveCore(ranking, path, savedUtc);
        }

        private static bool TrySaveCore(MayhemRankingSnapshot ranking, string path, DateTime? savedUtc)
        {
            if (!MayhemRankingSourceService.IsComplete(ranking) ||
                !IsApprovedSource(ranking.Source)) return false;
            path = path ?? DefaultFilePath;
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var document = new CacheDocument
                {
                    Schema = SchemaVersion, Mode = "aram-mayhem",
                    Source = ranking.Source, Patch = ranking.Patch,
                    SavedUtc = (savedUtc ?? DateTime.UtcNow).ToUniversalTime()
                        .ToString("o", CultureInfo.InvariantCulture),
                    TopTen = ranking.TopTen,
                    AllChampions = MayhemRankingSourceService.IsExpandedValid(ranking) ?
                        ranking.AllChampions : null
                };
                var json = new JavaScriptSerializer().Serialize(document);
                if (Encoding.UTF8.GetByteCount(json) > MaximumFileBytes) return false;
                var directory = Path.GetDirectoryName(path);
                if (string.IsNullOrWhiteSpace(directory)) return false;
                Directory.CreateDirectory(directory);
                if (!OwnedFileRetention.IsPlainDirectory(directory) ||
                    !StorageCapacity.HasRoom(path, Encoding.UTF8.GetByteCount(json), StorageCapacity.OptionalReserveBytes) ||
                    (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)) return false;
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (Exception) { return false; }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static StorageSweepResult MaintainCache(CancellationToken token)
        {
            if (!Monitor.TryEnter(CacheGate)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var now = DateTime.UtcNow;
                var result = new StorageSweepResult();
                foreach (var path in new[] { DefaultFilePath, LegacyFilePath })
                {
                    if (string.IsNullOrEmpty(path)) continue;
                    var name = Path.GetFileName(path);
                    result.Include(OwnedFileRetention.Sweep(Path.GetDirectoryName(path),
                        candidate => candidate == name,
                        file => TryLoadCore(file.FullName, now) == null,
                        file => file.LastWriteTimeUtc > now, 1, MaximumFileBytes, false, token));
                    result.Include(OwnedFileRetention.Sweep(Path.GetDirectoryName(path),
                        candidate => candidate.StartsWith(name + ".", StringComparison.Ordinal) &&
                            candidate.Length == name.Length + 37 && candidate.EndsWith(".tmp", StringComparison.Ordinal) &&
                            candidate.Substring(name.Length + 1, 32).All(Uri.IsHexDigit),
                        file => file.LastWriteTimeUtc < now.AddDays(-1), file => file.LastWriteTimeUtc > now,
                        int.MaxValue, long.MaxValue, false, token));
                }
                return result;
            }
            finally { Monitor.Exit(CacheGate); }
        }

        private static bool IsApprovedSource(string source)
        {
            return string.Equals(source, "Hexdata", StringComparison.Ordinal) ||
                   string.Equals(source, "ARAMGG", StringComparison.Ordinal) ||
                   string.Equals(source, "ARAMMayhem", StringComparison.Ordinal);
        }

        internal static void ValidateForSmokeTest()
        {
            var path = Path.Combine(Path.GetTempPath(),
                "ggman-ranking-fixture-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var source = new MayhemRankingSnapshot
                {
                    Source = "Hexdata", Patch = "26.21", TopTen = new List<MayhemTopChampion>()
                };
                for (var i = 0; i < 10; i++)
                    source.TopTen.Add(new MayhemTopChampion {
                        Rank = i + 1, Name = "Champion" + i, Slug = "champion" + i,
                        Tier = "A", WinRate = 50 + i
                    });
                source.AllChampions = new List<MayhemTopChampion>(source.TopTen);
                for (int i = 10; i < 28; i++)
                    source.AllChampions.Add(new MayhemTopChampion {
                        Rank = i + 1, Name = "Champion" + i, Slug = "champion" + i,
                        Tier = null, WinRate = 50 + i
                    });
                var now = new DateTime(2026, 10, 24, 12, 0, 0, DateTimeKind.Utc);
                if (!TrySave(source, path, now)) throw new InvalidOperationException("Compact rank cache write failed.");
                var fresh = TryLoad(path, now.AddMinutes(5));
                if (fresh == null || !fresh.Fresh || fresh.Ranking.TopTen.Count != 10 ||
                    !MayhemRankingSourceService.IsExpandedValid(fresh.Ranking) ||
                    MayhemRankingSourceService.FindRank(fresh.Ranking, "Champion19").Rank != 20)
                    throw new InvalidOperationException("Valid compact rank cache was rejected.");
                var stale = TryLoad(path, now.AddHours(2));
                if (stale == null || stale.Fresh)
                    throw new InvalidOperationException("Valid historical rank lost its stale label.");
                if (TryLoad(path, now.AddHours(25)) != null)
                    throw new InvalidOperationException("Expired cache was displayed as active ranking.");
                source.AllChampions[14] = source.AllChampions[0];
                if (!TrySave(source, path, now)) throw new InvalidOperationException("Top ten save rejected with invalid optional full roster.");
                var invalidExpanded = TryLoad(path, now);
                if (invalidExpanded == null || invalidExpanded.Ranking.AllChampions != null)
                    throw new InvalidOperationException("Invalid optional full roster was incorrectly persisted.");

                var invalidSource = new MayhemRankingSnapshot
                {
                    Source = "invalid", Patch = source.Patch, TopTen = source.TopTen
                };
                if (TrySave(invalidSource, path, now))
                    throw new InvalidOperationException("Untrusted ranking provider reached disk.");
                File.WriteAllText(path, "{\"Schema\":1,\"TopTen\":[]}");
                if (TryLoad(path, now) != null)
                    throw new InvalidOperationException("Corrupt rank cache was accepted.");
                using (var stream = File.Create(path)) stream.SetLength(MaximumFileBytes + 1L);
                if (TryLoad(path, now) != null)
                    throw new InvalidOperationException("Oversized ranking cache was accepted.");
                if (!TrySave(source, path, now))
                    throw new InvalidOperationException("Rank cache did not recover after oversized input.");
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
