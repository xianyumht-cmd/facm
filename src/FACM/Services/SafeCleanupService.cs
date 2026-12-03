using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using FACM.Configuration;

namespace FACM.Services
{
    internal enum CleanupRuleKind
    {
        ProgramFilesDirectory,
        ProgramDataDirectory,
        ContainerChild,
        ExtraDirectory,
        LogFile
    }

    internal enum CleanupTargetKind
    {
        File,
        Directory
    }

    internal sealed class CleanupTarget
    {
        public string Path { get; set; }
        public CleanupRuleKind Rule { get; set; }
        public CleanupTargetKind Kind { get; set; }
        public long EstimatedBytes { get; set; }
        public int FileCount { get; set; }
        public int DirectoryCount { get; set; }
        public bool Blocked { get; set; }
    }

    internal sealed class CleanupSummary
    {
        public int EligibleCount { get; }
        public int ProtectedCount { get; }
        internal int BlockedTargetCount { get; }
        public long EstimatedBytes { get; }
        public long FileCount { get; }
        public long DirectoryCount { get; }

        internal CleanupSummary(IReadOnlyList<CleanupTarget> targets, int preservedCount)
        {
            ProtectedCount = preservedCount;
            foreach (var target in targets)
            {
                if (target.Blocked)
                {
                    ProtectedCount++;
                    BlockedTargetCount++;
                    continue;
                }
                EligibleCount++;
                EstimatedBytes += target.EstimatedBytes;
                FileCount += target.FileCount;
                DirectoryCount += target.DirectoryCount;
            }
        }
    }

    internal sealed class CleanupPlan
    {
        internal string GameRoot { get; }
        internal IReadOnlyList<CleanupTarget> Targets { get; }
        internal CleanupSummary Summary { get; }

        internal CleanupPlan(string gameRoot, CleanupTarget[] targets, int preservedCount = 0)
        {
            GameRoot = gameRoot;
            Targets = Array.AsReadOnly(targets);
            Summary = new CleanupSummary(Targets, preservedCount);
        }
    }

    internal sealed class CleanupResult
    {
        public long DeletedFiles { get; set; }
        public long DeletedDirectories { get; set; }
        public int DeletedTargets { get; set; }
        public int MissingTargets { get; set; }
        public int ProtectedTargets { get; set; }
        public int BlockedTargets { get; set; }
        public int FailedTargets { get; set; }
        public int AccessDeniedTargets { get; set; }

        public bool IsPartial => FailedTargets > 0 || BlockedTargets > 0;
    }

    internal static class SafeCleanupService
    {
        internal static readonly TimeSpan ReviewLifetime = TimeSpan.FromMinutes(2);
        private static int _executing;

        public static CleanupPlan CreatePlan(string selectedPath)
        {
            if (Application.MessageLoop)
            {
                return BackgroundOperationDialog.Run(
                    "FACM 清理预览",
                    "正在扫描清理目标并统计文件，请稍候…",
                    delegate { return CreatePlanCore(selectedPath); });
            }
            return CreatePlanCore(selectedPath);
        }

        private static CleanupPlan CreatePlanCore(string selectedPath)
        {
            CleanupProfile.Validate();
            var gameRoot = GameLocator.ResolveGameRoot(selectedPath);
            if (string.IsNullOrEmpty(gameRoot) || !GameLocator.IsValidGameRoot(gameRoot))
            {
                throw new InvalidOperationException("未能从所选目录解析出有效安装根目录。请检查开发者配置中的标记文件夹名。");
            }

            return ScanTargets(gameRoot, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        }

        internal static CleanupPlan ScanTargets(string gameRoot, string programFiles, string programData)
        {
            var candidates = new List<CleanupTarget>();
            var preserved = 0;
            if (!string.IsNullOrEmpty(programFiles))
                AddDirectoryCandidate(candidates, Path.Combine(programFiles, CleanupProfile.ProgramFilesFolderName),
                    CleanupRuleKind.ProgramFilesDirectory);
            if (!string.IsNullOrEmpty(programData))
                AddDirectoryCandidate(candidates, Path.Combine(programData, CleanupProfile.ProgramDataFolderName),
                    CleanupRuleKind.ProgramDataDirectory);

            var container = CombineInsideRoot(gameRoot, CleanupProfile.NormalizeRelativePath(
                CleanupProfile.CleanupContainerRelativePath,
                nameof(CleanupProfile.CleanupContainerRelativePath)));
            if (CanScanDirectory(container, ref preserved))
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(container, "*", SearchOption.TopDirectoryOnly))
                {
                    if (string.Equals(Path.GetFileName(entry), CleanupProfile.PreservedChildFolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        preserved++;
                        continue;
                    }

                    AddEntryCandidate(candidates, entry, CleanupRuleKind.ContainerChild);
                }
            }

            foreach (var relativePath in CleanupProfile.ExtraFolderRelativePaths)
            {
                AddDirectoryCandidate(
                    candidates,
                    CombineInsideRoot(gameRoot, relativePath),
                    CleanupRuleKind.ExtraDirectory);
            }

            var logDirectory = CombineInsideRoot(gameRoot, CleanupProfile.NormalizeRelativePath(
                CleanupProfile.LogFolderRelativePath,
                nameof(CleanupProfile.LogFolderRelativePath)));
            if (CanScanDirectory(logDirectory, ref preserved))
            {
                foreach (var log in Directory.EnumerateFiles(logDirectory, CleanupProfile.LogSearchPattern, SearchOption.TopDirectoryOnly))
                {
                    AddFileCandidate(candidates, log, CleanupRuleKind.LogFile);
                }
            }

            return new CleanupPlan(gameRoot, CollapseNestedTargets(candidates), preserved);
        }

        public static CleanupResult Execute(CleanupPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (Interlocked.Exchange(ref _executing, 1) != 0)
                throw new InvalidOperationException("已有清理操作正在执行。");
            try
            {
                Func<CleanupResult> execute = () => ExecuteCore(plan, ElevationService.IsAdministrator,
                    ProcessGuard.GetRunningRelatedProcesses().Count > 0);
                if (Application.MessageLoop)
                    return BackgroundOperationDialog.Run("FACM 正在清理", "正在安全删除已确认项目，请勿关闭程序…", execute);
                return execute();
            }
            finally { Interlocked.Exchange(ref _executing, 0); }
        }

        internal static CleanupResult ExecuteCore(CleanupPlan plan, bool administrator, bool relatedProcessesRunning)
        {
            CleanupProfile.Validate();
            if (relatedProcessesRunning) throw new InvalidOperationException("相关进程正在运行。");
            if (!administrator && plan.Targets.Any(target => !target.Blocked &&
                    (target.Rule == CleanupRuleKind.ProgramFilesDirectory || target.Rule == CleanupRuleKind.ProgramDataDirectory)))
                throw new UnauthorizedAccessException("清理系统目录需要管理员权限。");

            var result = new CleanupResult
            {
                ProtectedTargets = plan.Summary.ProtectedCount, BlockedTargets = plan.Summary.BlockedTargetCount
            };
            foreach (var target in plan.Targets.OrderByDescending(item => item.Path.Length))
            {
                if (target.Blocked) continue;
                try
                {
                    RevalidateTarget(plan.GameRoot, target);
                    if (!TryReadAttributes(target.Path, out var attributes))
                    {
                        result.MissingTargets++;
                        continue;
                    }
                    if (((attributes & FileAttributes.Directory) != 0) != (target.Kind == CleanupTargetKind.Directory))
                        throw new IOException("清理目标类型已变化。");

                    if (target.Kind == CleanupTargetKind.File) DeleteFile(target.Path, result);
                    else DeleteDirectoryTree(target.Path, result);
                    result.DeletedTargets++;
                }
                catch (UnauthorizedAccessException)
                {
                    result.FailedTargets++;
                    result.AccessDeniedTargets++;
                }
                catch (Exception)
                {
                    result.FailedTargets++;
                }
            }

            AppLog.Info("Cleanup completed; eligible=" + plan.Summary.EligibleCount + "; protected=" + result.ProtectedTargets +
                "; targetsDeleted=" + result.DeletedTargets + "; missing=" + result.MissingTargets +
                "; failed=" + result.FailedTargets + "; accessDenied=" + result.AccessDeniedTargets +
                "; filesDeleted=" + result.DeletedFiles + "; directoriesDeleted=" + result.DeletedDirectories);
            return result;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024L) return (bytes / 1024d).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / 1024d / 1024d).ToString("0.0") + " MB";
            return (bytes / 1024d / 1024d / 1024d).ToString("0.00") + " GB";
        }

        private static bool CanScanDirectory(string path, ref int protectedCount)
        {
            try
            {
                return TryReadAttributes(path, out var attributes) && (attributes & FileAttributes.Directory) != 0;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                protectedCount++;
                return false;
            }
        }

        private static void AddEntryCandidate(List<CleanupTarget> targets, string path, CleanupRuleKind rule)
        {
            if (File.Exists(path)) AddFileCandidate(targets, path, rule);
            else if (Directory.Exists(path)) AddDirectoryCandidate(targets, path, rule);
        }

        private static void AddFileCandidate(List<CleanupTarget> targets, string path, CleanupRuleKind rule)
        {
            if (!File.Exists(path)) return;
            var full = NormalizePath(path);
            var target = new CleanupTarget
            {
                Path = full,
                Rule = rule,
                Kind = CleanupTargetKind.File,
                FileCount = 1,
                DirectoryCount = 0
            };

            try
            {
                if (!TryReadAttributes(full, out var attributes) || (attributes & FileAttributes.Directory) != 0)
                    target.Blocked = true;
                else
                    target.EstimatedBytes = new FileInfo(full).Length;
            }
            catch (Exception) { target.Blocked = true; }

            targets.Add(target);
        }

        private static void AddDirectoryCandidate(List<CleanupTarget> targets, string path, CleanupRuleKind rule)
        {
            if (!Directory.Exists(path)) return;
            var full = NormalizePath(path);
            var target = new CleanupTarget
            {
                Path = full,
                Rule = rule,
                Kind = CleanupTargetKind.Directory,
                DirectoryCount = 1
            };

            InspectDirectory(target);
            targets.Add(target);
        }

        private static void InspectDirectory(CleanupTarget target)
        {
            var pending = new Stack<string>();
            pending.Push(target.Path);
            try
            {
                RequirePlainParents(target.Path);
                while (pending.Count > 0)
                {
                    var current = pending.Pop();
                    var attributes = File.GetAttributes(current);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        target.Blocked = true;
                        return;
                    }

                    foreach (var file in Directory.EnumerateFiles(current, "*", SearchOption.TopDirectoryOnly))
                    {
                        var fileAttributes = File.GetAttributes(file);
                        if ((fileAttributes & FileAttributes.ReparsePoint) != 0)
                        {
                            target.Blocked = true;
                            return;
                        }

                        target.FileCount++;
                        try { target.EstimatedBytes += new FileInfo(file).Length; } catch { }
                    }

                    foreach (var directory in Directory.EnumerateDirectories(current, "*", SearchOption.TopDirectoryOnly))
                    {
                        var directoryAttributes = File.GetAttributes(directory);
                        if ((directoryAttributes & FileAttributes.ReparsePoint) != 0)
                        {
                            target.Blocked = true;
                            return;
                        }

                        target.DirectoryCount++;
                        pending.Push(directory);
                    }
                }

            }
            catch (Exception) { target.Blocked = true; }
        }

        private static CleanupTarget[] CollapseNestedTargets(IEnumerable<CleanupTarget> candidates)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<CleanupTarget>();
            foreach (var candidate in candidates.OrderBy(target => target.Path.Length))
            {
                if (!paths.Add(candidate.Path)) continue;
                var covered = false;
                for (var parent = Path.GetDirectoryName(candidate.Path); !string.IsNullOrEmpty(parent);
                    parent = Path.GetDirectoryName(parent))
                {
                    // Blocked directory candidates cover their descendants too.
                    if (!directories.Contains(parent)) continue;
                    covered = true;
                    break;
                }
                if (covered) continue;
                result.Add(candidate);
                if (candidate.Kind == CleanupTargetKind.Directory) directories.Add(candidate.Path);
            }
            return result.ToArray();
        }

        private static void RevalidateTarget(string gameRoot, CleanupTarget target)
        {
            var actual = NormalizePath(target.Path);
            string expected;

            switch (target.Rule)
            {
                case CleanupRuleKind.ProgramFilesDirectory:
                    expected = NormalizePath(Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                        CleanupProfile.ProgramFilesFolderName));
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("系统目录规则校验失败。");
                    break;

                case CleanupRuleKind.ProgramDataDirectory:
                    expected = NormalizePath(Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                        CleanupProfile.ProgramDataFolderName));
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("公共数据目录规则校验失败。");
                    break;

                case CleanupRuleKind.ContainerChild:
                    var container = CombineInsideRoot(gameRoot, CleanupProfile.NormalizeRelativePath(
                        CleanupProfile.CleanupContainerRelativePath,
                        nameof(CleanupProfile.CleanupContainerRelativePath)));
                    if (!string.Equals(Path.GetDirectoryName(actual), container, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileName(actual), CleanupProfile.PreservedChildFolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("主体目录规则校验失败。");
                    }
                    break;

                case CleanupRuleKind.ExtraDirectory:
                    var allowedExtra = CleanupProfile.ExtraFolderRelativePaths
                        .Select(relative => CombineInsideRoot(gameRoot, relative));
                    if (!allowedExtra.Any(path => string.Equals(path, actual, StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new InvalidOperationException("指定文件夹规则校验失败。");
                    }
                    break;

                case CleanupRuleKind.LogFile:
                    var logDirectory = CombineInsideRoot(gameRoot, CleanupProfile.NormalizeRelativePath(
                        CleanupProfile.LogFolderRelativePath,
                        nameof(CleanupProfile.LogFolderRelativePath)));
                    if (!string.Equals(Path.GetDirectoryName(actual), logDirectory, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(Path.GetExtension(actual), ".log", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("日志文件规则校验失败。");
                    }
                    break;

                default:
                    throw new InvalidOperationException("未知清理规则。");
            }
        }

        private static void RequirePlainParents(string path)
        {
            for (var parent = Path.GetDirectoryName(path); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                RequirePlain(File.GetAttributes(parent));
        }

        private static void RequirePlain(FileAttributes attributes)
        {
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("拒绝处理重解析点。");
        }

        private static bool TryReadAttributes(string path, out FileAttributes attributes)
        {
            attributes = default(FileAttributes);
            try
            {
                RequirePlainParents(path);
                attributes = File.GetAttributes(path);
                RequirePlain(attributes);
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static void DeleteFile(string path, CleanupResult result)
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
            result.DeletedFiles++;
        }

        private static void DeleteDirectoryTree(string root, CleanupResult result)
        {
            var stack = new Stack<Tuple<string, bool>>();
            stack.Push(Tuple.Create(root, false));
            while (stack.Count > 0)
            {
                var item = stack.Pop();
                var path = item.Item1;
                if (!TryReadAttributes(path, out var attributes)) continue;
                if ((attributes & FileAttributes.Directory) == 0)
                    throw new IOException("清理目标类型已变化。");

                if (item.Item2)
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    Directory.Delete(path, false);
                    result.DeletedDirectories++;
                    continue;
                }

                stack.Push(Tuple.Create(path, true));
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly))
                {
                    if (!TryReadAttributes(file, out var fileAttributes)) continue;
                    if ((fileAttributes & FileAttributes.Directory) != 0)
                        throw new IOException("清理目标类型已变化。");
                    DeleteFile(file, result);
                }
                foreach (var directory in Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
                {
                    if (!TryReadAttributes(directory, out var directoryAttributes)) continue;
                    if ((directoryAttributes & FileAttributes.Directory) == 0)
                        throw new IOException("清理目标类型已变化。");
                    stack.Push(Tuple.Create(directory, false));
                }
            }
        }

        private static string CombineInsideRoot(string root, string relativePath)
        {
            var normalizedRoot = NormalizePath(root);
            var combined = NormalizePath(Path.Combine(normalizedRoot, relativePath));
            if (!IsInside(combined, normalizedRoot)) throw new InvalidOperationException("配置路径超出安装根目录。");
            return combined;
        }

        private static bool IsInside(string candidate, string parent)
        {
            var normalizedCandidate = NormalizePath(candidate);
            var normalizedParent = NormalizePath(parent);
            if (string.Equals(normalizedCandidate, normalizedParent, StringComparison.OrdinalIgnoreCase)) return false;
            return normalizedCandidate.StartsWith(normalizedParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizePath(string path)
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }
}
