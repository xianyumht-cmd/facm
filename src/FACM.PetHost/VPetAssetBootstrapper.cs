using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using FACM.Services;

namespace FACM.PetHost;

internal static class PetHostPaths
{
    internal const string UpstreamCommit = "ac77ba144ed39f61624d93542c008b38be4d85aa";
    internal const string UpstreamShortCommit = "ac77ba14";

    private static readonly string DefaultRootDirectory = Path.Combine(AppContext.BaseDirectory, "runtime", "pethost");
    private static string _rootDirectory = Path.GetFullPath(DefaultRootDirectory);

    internal static string LegacyRootDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FACM",
        "PetHost");

    internal static string RootDirectory => _rootDirectory;
    internal static string AssetsDirectory => Path.Combine(RootDirectory, "Assets");
    internal static string AssetVersionDirectory => Path.Combine(AssetsDirectory, "vpet-" + UpstreamShortCommit);
    internal static string AssetStagingDirectory => Path.Combine(AssetsDirectory, ".vpet-" + UpstreamShortCommit + ".partial");
    internal static string PetDirectory => Path.Combine(AssetVersionDirectory, "pet");
    internal static string VupDirectory => Path.Combine(PetDirectory, "vup");
    internal static string PetConfigPath => Path.Combine(PetDirectory, "vup.lps");
    internal static string CacheDirectory => Path.Combine(RootDirectory, "Cache");
    internal static string CompletionMarker => Path.Combine(AssetVersionDirectory, ".facm-complete.json");
    internal static string LegacyMigrationMarker => Path.Combine(RootDirectory, ".legacy-localappdata-migrated-v1");

    internal static void ConfigureDataRoot(string? dataRoot)
    {
        var requested = string.IsNullOrWhiteSpace(dataRoot) ? DefaultRootDirectory : dataRoot;
        _rootDirectory = Path.GetFullPath(requested!);
    }
}

internal sealed class VPetAssetBootstrapper
{
    private const string Repository = "LorisYounger/VPet";
    private const string RepositoryPetPrefix = "VPet-Simulator.Windows/mod/0000_core/pet/";
    private const int DownloadConcurrency = 20;

    private static readonly string[] RequiredDirectoryPrefixes =
    {
        "vup/Default/", "vup/IDEL/", "vup/MOVE/", "vup/Raise/", "vup/StartUP/", "vup/Touch_Body/", "vup/Touch_Head/"
    };

    private static readonly HttpClient Http = CreateHttpClient();

    public async Task<string> EnsureAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(PetHostPaths.RootDirectory);
        Directory.CreateDirectory(PetHostPaths.AssetsDirectory);
        Directory.CreateDirectory(PetHostPaths.CacheDirectory);

        TryMigrateLegacyData(progress, cancellationToken);
        RetireOldAssetVersions(cancellationToken);

        if (IsComplete())
        {
            progress?.Report("高精度动作资源已缓存");
            return PetHostPaths.PetDirectory;
        }

        progress?.Report("正在核对 VPet 官方动作清单…");
        var entries = await GetRequiredEntriesAsync(cancellationToken).ConfigureAwait(false);
        if (!entries.Any(x => x.Path.Equals(RepositoryPetPrefix + "vup.lps", StringComparison.Ordinal)))
            throw new InvalidOperationException("VPet 上游资源清单缺少 vup.lps。固定版本可能已失效。");
        if (entries.Count < 20)
            throw new InvalidOperationException("VPet 最小动作集异常偏少，已拒绝继续启动以避免残缺桌宠。");

        var totalBytes = entries.Sum(x => Math.Max(0L, x.Size));
        if (totalBytes <= 0 || totalBytes > 700L * 1024L * 1024L)
            throw new InvalidOperationException("VPet 最小动作集大小异常，已拒绝自动下载。");

        OwnedTreeBudget.RequireRoom(PetHostPaths.AssetsDirectory, totalBytes, 2L * 1024 * 1024 * 1024,
            32L * 1024 * 1024, cancellationToken);
        RecoverInterruptedStage();
        var stageDirectory = PetHostPaths.AssetStagingDirectory;
        var stagePetDirectory = Path.Combine(stageDirectory, "pet");
        Directory.CreateDirectory(stagePetDirectory);
        if (!OwnedTreeBudget.IsPlainDirectory(stagePetDirectory)) throw new IOException("VPet staging directory is linked.");

        var completed = 0;
        foreach (var entry in entries)
        {
            var relative = entry.Path.Substring(RepositoryPetPrefix.Length);
            var destination = SafeLocalPath(stagePetDirectory, relative);
            if (IsDownloadedFileComplete(destination, entry.Size)) completed++;
        }

        if (completed > 0)
            progress?.Report($"继续上次进度 {completed}/{entries.Count} · 共约 {totalBytes / 1024d / 1024d:0.0} MB");
        else
            progress?.Report($"官方动作集 {entries.Count} 个文件 · 约 {totalBytes / 1024d / 1024d:0.0} MB");

        using var gate = new SemaphoreSlim(DownloadConcurrency, DownloadConcurrency);
        var tasks = entries.Select(async entry =>
        {
            var relative = entry.Path.Substring(RepositoryPetPrefix.Length);
            var destination = SafeLocalPath(stagePetDirectory, relative);
            if (IsDownloadedFileComplete(destination, entry.Size)) return;

            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (IsDownloadedFileComplete(destination, entry.Size)) return;
                var parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                if (!OwnedTreeBudget.IsPlainDirectory(parent!)) throw new IOException("VPet resource directory is linked.");
                await DownloadPinnedRawAsync(entry.Path, destination, entry.Size, cancellationToken).ConfigureAwait(false);
                var now = Interlocked.Increment(ref completed);
                if (now == entries.Count || now % 12 == 0) progress?.Report($"正在缓存高精度动作 {now}/{entries.Count}");
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        await Task.WhenAll(tasks).ConfigureAwait(false);

        foreach (var entry in entries)
        {
            var relative = entry.Path.Substring(RepositoryPetPrefix.Length);
            var destination = SafeLocalPath(stagePetDirectory, relative);
            if (!IsDownloadedFileComplete(destination, entry.Size))
                throw new InvalidOperationException("VPet 动作资源未完整下载：" + relative);
        }

        var notice = new StringBuilder()
            .AppendLine("FACM.PetHost VPet animation cache")
            .AppendLine("Source: https://github.com/LorisYounger/VPet")
            .AppendLine("Animation copyright: VUP-Simulator team")
            .AppendLine("Usage: upstream non-commercial animation authorization terms")
            .AppendLine("Pinned commit: " + PetHostPaths.UpstreamCommit)
            .AppendLine("FACM does not sell or relicense these animation assets.")
            .ToString();
        await File.WriteAllTextAsync(Path.Combine(stageDirectory, "VPET-ASSET-NOTICE.txt"), notice, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

        var marker = JsonSerializer.Serialize(new
        {
            source = "https://github.com/LorisYounger/VPet",
            commit = PetHostPaths.UpstreamCommit,
            files = entries.Count,
            bytes = totalBytes,
            cached_at_utc = DateTimeOffset.UtcNow
        }, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(stageDirectory, ".facm-complete.json"), marker, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        OwnedTreeBudget.TryWriteReceipt(stageDirectory, cancellationToken);

        string? retained = null;
        if (Directory.Exists(PetHostPaths.AssetVersionDirectory))
        {
            if (!OwnedTreeBudget.IsPlainDirectory(PetHostPaths.AssetVersionDirectory))
                throw new IOException("VPet asset directory contains a linked entry.");
            retained = Path.Combine(PetHostPaths.AssetsDirectory, ".retained-vpet-" + Guid.NewGuid().ToString("N"));
            Directory.Move(PetHostPaths.AssetVersionDirectory, retained);
        }
        try { Directory.Move(stageDirectory, PetHostPaths.AssetVersionDirectory); }
        catch
        {
            if (retained != null && !Directory.Exists(PetHostPaths.AssetVersionDirectory))
                Directory.Move(retained, PetHostPaths.AssetVersionDirectory);
            throw;
        }
        progress?.Report("VPet 高精度动作资源准备完成");
        return PetHostPaths.PetDirectory;
    }

    internal static bool IsComplete()
    {
        try
        {
            if (!File.Exists(PetHostPaths.CompletionMarker) || !File.Exists(PetHostPaths.PetConfigPath)) return false;
            if (!Directory.Exists(PetHostPaths.VupDirectory)) return false;
            var marker = File.ReadAllText(PetHostPaths.CompletionMarker);
            return marker.Contains(PetHostPaths.UpstreamCommit, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void TryMigrateLegacyData(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        try
        {
            var source = Path.GetFullPath(PetHostPaths.LegacyRootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var destination = Path.GetFullPath(PetHostPaths.RootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) return;
            if (!Directory.Exists(source) || File.Exists(PetHostPaths.LegacyMigrationMarker)) return;

            progress?.Report("正在把旧桌宠数据迁移到 FACM 目录…");
            CopyDirectoryVerified(source, destination, cancellationToken);
            File.WriteAllText(
                PetHostPaths.LegacyMigrationMarker,
                "Migrated from " + source + Environment.NewLine + DateTimeOffset.UtcNow.ToString("O"),
                Encoding.UTF8);

            progress?.Report("旧桌宠数据已迁移到 FACM\\runtime\\pethost");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Migration is an optimization. Never make the desktop pet unusable just because an old
            // LocalAppData cache cannot be copied; the normal download/cache path can rebuild safely.
            progress?.Report("旧桌宠缓存迁移未完成，将在 FACM 目录重新准备：" + TrimMigrationError(exception.Message));
        }
    }

    private static void CopyDirectoryVerified(string sourceRoot, string destinationRoot, CancellationToken cancellationToken)
    {
        var snapshot = OwnedTreeBudget.Inspect(sourceRoot, cancellationToken);
        OwnedTreeBudget.RequireRoom(destinationRoot, snapshot.Bytes, 2L * 1024 * 1024 * 1024,
            32L * 1024 * 1024, cancellationToken);
        Directory.CreateDirectory(destinationRoot);
        foreach (var sourceInfo in snapshot.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceFile = sourceInfo.FullName;
            var relative = Path.GetRelativePath(sourceRoot, sourceFile);
            var destinationFile = Path.Combine(destinationRoot, relative);
            var parent = Path.GetDirectoryName(destinationFile);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            if (!OwnedTreeBudget.IsPlainDirectory(parent!)) throw new IOException("VPet migration directory changed.");
            using var input = new FileStream(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = SHA256.HashData(input);
            var sourceLength = input.Length;
            if (!File.Exists(destinationFile))
            {
                var stage = destinationFile + ".migrate-" + Guid.NewGuid().ToString("N");
                try
                {
                    input.Position = 0;
                    using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { input.CopyTo(output); output.Flush(true); }
                    using (var verify = File.OpenRead(stage))
                        if (verify.Length != sourceLength || !SHA256.HashData(verify).SequenceEqual(hash))
                            throw new IOException("VPet migration verification failed.");
                    File.Move(stage, destinationFile);
                }
                finally { if (File.Exists(stage)) File.Delete(stage); }
            }
            if ((File.GetAttributes(destinationFile) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("VPet migration destination is linked.");
            using var target = File.OpenRead(destinationFile);
            if (target.Length != sourceLength || !SHA256.HashData(target).SequenceEqual(hash))
                throw new IOException("VPet migration conflict; both copies preserved.");
        }
    }

    private static string TrimMigrationError(string value)
    {
        value = (value ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        return value.Length <= 90 ? value : value.Substring(0, 89) + "…";
    }

    private static void RetireOldAssetVersions(CancellationToken token)
    {
        try
        {
            var processes = System.Diagnostics.Process.GetProcessesByName("FACM.PetHost");
            try { if (processes.Length > 1) return; }
            finally { foreach (var process in processes) process.Dispose(); }
            var root = PetHostPaths.AssetsDirectory;
            if (!OwnedTreeBudget.IsPlainDirectory(root)) return;
            var dirs = new DirectoryInfo(root).EnumerateDirectories().Take(65).ToArray();
            if (dirs.Length > 64) return;
            foreach (var dir in dirs)
            {
                token.ThrowIfCancellationRequested();
                if (!System.Text.RegularExpressions.Regex.IsMatch(dir.Name, "^vpet-[0-9a-f]{8}$") ||
                    string.Equals(dir.FullName, PetHostPaths.AssetVersionDirectory, StringComparison.OrdinalIgnoreCase) ||
                    dir.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-30) ||
                    !OwnedTreeBudget.IsPlainDirectory(dir.FullName)) continue;
                var marker = Path.Combine(dir.FullName, ".facm-complete.json");
                var notice = Path.Combine(dir.FullName, "VPET-ASSET-NOTICE.txt");
                if (!File.Exists(marker) || !File.Exists(notice) || new FileInfo(marker).Length > 4096 ||
                    !OwnedTreeBudget.VerifyReceipt(dir.FullName, token)) continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(marker));
                var meta = doc.RootElement;
                var commit = meta.GetProperty("commit").GetString();
                if (commit == null || commit.Length != 40 || !commit.StartsWith(dir.Name.Substring(5), StringComparison.Ordinal)) continue;
                var snapshot = OwnedTreeBudget.Inspect(dir.FullName, token);
                var content = OwnedTreeBudget.Inspect(Path.Combine(dir.FullName, "pet"), token);
                if (content.Files.Count != meta.GetProperty("files").GetInt32() ||
                    content.Bytes != meta.GetProperty("bytes").GetInt64() ||
                    snapshot.Files.Count != content.Files.Count + 3 ||
                    snapshot.Bytes != content.Bytes + new FileInfo(marker).Length + new FileInfo(notice).Length + 64) continue;
                OwnedTreeBudget.RetireVerified(dir.FullName, snapshot, token);
                break;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
    }

    private static void RecoverInterruptedStage()
    {
        if (Directory.Exists(PetHostPaths.AssetStagingDirectory)) return;
        try
        {
            var candidates = Directory.GetDirectories(PetHostPaths.AssetsDirectory, ".vpet-" + PetHostPaths.UpstreamShortCommit + ".partial-*")
                .Select(path => new DirectoryInfo(path)).OrderByDescending(info => info.LastWriteTimeUtc).ToArray();
            if (candidates.Length == 0) return;
            if (!OwnedTreeBudget.IsPlainDirectory(candidates[0].FullName)) return;
            Directory.Move(candidates[0].FullName, PetHostPaths.AssetStagingDirectory);
            // Other incomplete stages remain protected until their ownership is proven.
        }
        catch { }
    }

    private static bool IsDownloadedFileComplete(string destination, long expectedSize)
    {
        try
        {
            if (!File.Exists(destination) || !OwnedTreeBudget.IsPlainDirectory(Path.GetDirectoryName(destination)!) ||
                (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0) return false;
            var size = new FileInfo(destination).Length;
            return expectedSize > 0 ? size == expectedSize : size > 0;
        }
        catch { return false; }
    }

    private static async Task<List<GitTreeEntry>> GetRequiredEntriesAsync(CancellationToken cancellationToken)
    {
        var commitUri = new Uri($"https://api.github.com/repos/{Repository}/git/commits/{PetHostPaths.UpstreamCommit}");
        using var commitResponse = await Http.GetAsync(commitUri, cancellationToken).ConfigureAwait(false);
        commitResponse.EnsureSuccessStatusCode();
        await using var commitStream = await commitResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var commitJson = await JsonDocument.ParseAsync(commitStream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var treeSha = commitJson.RootElement.GetProperty("tree").GetProperty("sha").GetString();
        if (string.IsNullOrWhiteSpace(treeSha)) throw new InvalidOperationException("无法解析 VPet 固定提交的 tree SHA。");

        var treeUri = new Uri($"https://api.github.com/repos/{Repository}/git/trees/{treeSha}?recursive=1");
        using var treeResponse = await Http.GetAsync(treeUri, cancellationToken).ConfigureAwait(false);
        treeResponse.EnsureSuccessStatusCode();
        await using var treeStream = await treeResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var treeJson = await JsonDocument.ParseAsync(treeStream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (treeJson.RootElement.TryGetProperty("truncated", out var truncated) && truncated.GetBoolean())
            throw new InvalidOperationException("VPet Git tree 返回被截断，无法安全构建最小动作集。");

        var result = new List<GitTreeEntry>();
        foreach (var item in treeJson.RootElement.GetProperty("tree").EnumerateArray())
        {
            if (!string.Equals(item.GetProperty("type").GetString(), "blob", StringComparison.Ordinal)) continue;
            var path = item.GetProperty("path").GetString();
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith(RepositoryPetPrefix, StringComparison.Ordinal)) continue;
            var relative = path.Substring(RepositoryPetPrefix.Length);
            if (!relative.Equals("vup.lps", StringComparison.Ordinal) && !RequiredDirectoryPrefixes.Any(prefix => relative.StartsWith(prefix, StringComparison.Ordinal))) continue;
            long size = 0;
            if (item.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var parsedSize)) size = parsedSize;
            result.Add(new GitTreeEntry(path, size));
        }
        return result.OrderBy(x => x.Path, StringComparer.Ordinal).ToList();
    }

    private static async Task DownloadPinnedRawAsync(string repositoryPath, string destination, long expectedSize, CancellationToken cancellationToken)
    {
        var encodedPath = string.Join("/", repositoryPath.Split('/').Select(Uri.EscapeDataString));
        var uri = new Uri($"https://raw.githubusercontent.com/LorisYounger/VPet/{PetHostPaths.UpstreamCommit}/{encodedPath}");
        var temporary = destination + ".download";
        try
        {
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            if (expectedSize <= 0 || expectedSize > 64L * 1024 * 1024 ||
                (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value > expectedSize))
                throw new IOException("VPet resource size exceeds the pinned contract.");
            if (!OwnedTreeBudget.IsPlainDirectory(Path.GetDirectoryName(destination)!) ||
                (File.Exists(destination) && (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0) ||
                (File.Exists(temporary) && (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) != 0))
                throw new IOException("VPet resource path is linked.");
            await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (received + read > expectedSize) throw new IOException("VPet resource exceeds pinned size.");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;
                }
            }
            if (expectedSize > 0 && new FileInfo(temporary).Length != expectedSize) throw new IOException("下载文件大小不匹配：" + repositoryPath);
            File.Move(temporary, destination, true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    private static string SafeLocalPath(string root, string relative)
    {
        var normalized = relative.Replace('/', Path.DirectorySeparatorChar);
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(root, normalized));
        if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("检测到非法 VPet 资源路径：" + relative);
        return candidate;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FACM-PetHost/3.1");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private sealed record GitTreeEntry(string Path, long Size);
}
