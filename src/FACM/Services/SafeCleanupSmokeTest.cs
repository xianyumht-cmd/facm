using System;
using System.Globalization;
using System.IO;
using System.Linq;
using FACM.Configuration;

namespace FACM.Services
{
    internal static class SafeCleanupSmokeTest
    {
        internal static void Validate()
        {
            var fixture = Path.Combine(Path.GetTempPath(), "ggman-cleanup-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                foreach (var count in new[] { 0, 4, 350, 351, 432, 1000, 10000 })
                    ValidateScale(Path.Combine(fixture, count.ToString(CultureInfo.InvariantCulture)), count);
                ValidateExecutionChanges(Path.Combine(fixture, "changes"));
            }
            finally { Directory.Delete(fixture, true); }
        }

        private static void ValidateScale(string fixture, int count)
        {
            var game = CreateFixture(fixture, out var logs, out var container);
            var protectedDirectory = Path.Combine(container, CleanupProfile.PreservedChildFolderName);
            Directory.CreateDirectory(protectedDirectory);
            var retained = Path.Combine(protectedDirectory, "keep.fixture");
            File.WriteAllBytes(retained, new byte[1]);
            if (count > 0)
            {
                var nonLog = Path.Combine(container, "cache-fixture");
                Directory.CreateDirectory(nonLog);
                File.WriteAllBytes(Path.Combine(nonLog, "same.fixture"), new byte[7]);
                for (var i = 1; i < count; i++)
                    File.WriteAllBytes(Path.Combine(logs, "trace-" + i.ToString(CultureInfo.InvariantCulture) + ".log"), new byte[7]);
            }

            var plan = Scan(fixture, game);
            var summary = plan.Summary;
            Require(summary.EligibleCount == count && summary.ProtectedCount == 1 &&
                summary.FileCount == count && summary.DirectoryCount == (count == 0 ? 0 : 1) &&
                summary.EstimatedBytes == count * 7L, "Cleanup scan did not retain the full mixed plan.");
            var result = SafeCleanupService.ExecuteCore(plan, true, false);
            Require(result.DeletedTargets == count && result.DeletedFiles == count &&
                result.DeletedDirectories == summary.DirectoryCount && result.FailedTargets == 0 &&
                result.ProtectedTargets == 1 && !result.IsPartial && File.Exists(retained),
                "Cleanup execution differed from the reviewed scope or touched the preserved directory.");
            Require(!Directory.EnumerateFiles(logs).Any() && Scan(fixture, game).Summary.EligibleCount == 0,
                "Cleanup execution left eligible fixture targets behind.");
        }

        private static void ValidateExecutionChanges(string fixture)
        {
            var game = CreateFixture(fixture, out var logs, out var container);
            var missing = Path.Combine(logs, "missing.log");
            var changed = Path.Combine(logs, "changed.log");
            var locked = Path.Combine(logs, "locked.log");
            File.WriteAllText(missing, "fixture");
            File.WriteAllText(changed, "fixture");
            File.WriteAllText(locked, "fixture");
            var tree = Path.Combine(container, "count-fixture");
            Directory.CreateDirectory(tree);
            var original = Path.Combine(tree, "original.fixture");
            File.WriteAllText(original, "fixture");

            var plan = Scan(fixture, game);
            Require(plan.Summary.FileCount == 4, "Cleanup execution fixture scan drifted.");
            try
            {
                SafeCleanupService.ExecuteCore(plan, true, true);
                throw new InvalidOperationException("Cleanup ran while related processes were active.");
            }
            catch (InvalidOperationException error) when (error.Message == "相关进程正在运行。") { }
            var restricted = new CleanupPlan(game, new[]
            {
                new CleanupTarget { Path = locked, Rule = CleanupRuleKind.ProgramDataDirectory }
            });
            try
            {
                SafeCleanupService.ExecuteCore(restricted, false, false);
                throw new InvalidOperationException("Cleanup ignored the administrator gate.");
            }
            catch (UnauthorizedAccessException) { }
            Require(File.Exists(locked), "Rejected cleanup touched the fixture.");

            File.Delete(missing);
            File.Delete(changed);
            Directory.CreateDirectory(changed);
            File.Delete(original);
            var child = Path.Combine(tree, "new-child");
            Directory.CreateDirectory(child);
            File.WriteAllText(Path.Combine(child, "one.fixture"), "fixture");
            File.WriteAllText(Path.Combine(child, "two.fixture"), "fixture");
            var windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            using (windows ? File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null)
            {
                var result = SafeCleanupService.ExecuteCore(plan, true, false);
                Require(result.MissingTargets == 1 && result.FailedTargets == (windows ? 2 : 1) &&
                    result.DeletedTargets == (windows ? 1 : 2) && result.DeletedFiles == (windows ? 2 : 3) &&
                    result.DeletedDirectories == 2 && Directory.Exists(changed),
                    "Cleanup did not report observed deletes, missing targets and partial failure accurately.");
            }
        }

        private static CleanupPlan Scan(string fixture, string root) => SafeCleanupService.ScanTargets(root,
            Path.Combine(fixture, "program-files"), Path.Combine(fixture, "program-data"));

        private static string CreateFixture(string fixture, out string logs, out string container)
        {
            var game = Path.Combine(fixture, "game");
            logs = Path.Combine(game, CleanupProfile.LogFolderRelativePath);
            container = Path.Combine(game, CleanupProfile.CleanupContainerRelativePath);
            Directory.CreateDirectory(logs);
            Directory.CreateDirectory(container);
            return game;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
