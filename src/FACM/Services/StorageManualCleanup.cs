using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using FACM.League;
using FACM.Mayhem;

namespace FACM.Services
{
    internal static class StorageManualCleanup
    {
        private static readonly string[] Names = { "日志", "诊断包", "公共数据缓存", "海斗图片缓存" };

        internal sealed class Ticket
        {
            internal readonly DateTime CreatedUtc = DateTime.UtcNow;
            internal readonly StorageSweepResult[] Lanes;
            internal int Used;
            internal Ticket(StorageSweepResult[] lanes) { Lanes = lanes; }
            internal int Count => Lanes.Sum(x => x.PlanHash == null ? 0 : x.PlannedFiles);
            internal long Bytes => Lanes.Sum(x => x.PlanHash == null ? 0L : x.PlannedBytes);
        }

        private static StorageSweepResult Run(int index, bool preview, string expected, CancellationToken token)
        {
            try
            {
                switch (index)
                {
                    case 0: return AppLog.MaintainDailyLogs(RuntimePaths.LogsDirectory, DateTime.Now, preview, token, expected);
                    case 1: return DiagnosticsExportService.MaintainManagedBundles(RuntimePaths.DiagnosticsDirectory,
                        DateTime.UtcNow, null, preview, token, expected);
                    case 2: return LeaguePublicDataTransport.MaintainDiskCache(token, preview, expected);
                    case 3: return MayhemImageCache.MaintainDiskCache(token, preview, expected);
                    default: return new StorageSweepResult { State = "unavailable" };
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { return new StorageSweepResult { State = "unavailable" }; }
        }

        internal static Ticket Preview(CancellationToken token)
        {
            var lanes = new StorageSweepResult[Names.Length];
            for (var i = 0; i < lanes.Length; i++) lanes[i] = Run(i, true, null, token);
            return new Ticket(lanes);
        }

        internal static StorageSweepResult Confirm(Ticket ticket, CancellationToken token)
        {
            if (ticket == null || Interlocked.Exchange(ref ticket.Used, 1) != 0 ||
                DateTime.UtcNow < ticket.CreatedUtc || DateTime.UtcNow - ticket.CreatedUtc > TimeSpan.FromMinutes(2))
                return new StorageSweepResult { State = "plan_expired" };
            var result = new StorageSweepResult();
            for (var i = 0; i < ticket.Lanes.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var planned = ticket.Lanes[i];
                if (planned.PlanHash == null || planned.PlannedFiles == 0) continue;
                result.Include(Run(i, false, planned.PlanHash, token));
            }
            return result;
        }

        internal static string Format(Ticket ticket)
        {
            var result = new StringBuilder();
            for (var i = 0; i < ticket.Lanes.Length; i++)
            {
                var lane = ticket.Lanes[i];
                result.Append(Names[i]).Append("：");
                if (lane.PlanHash == null && lane.State != "not_present") result.AppendLine("暂不可完整核实");
                else
                {
                    result.Append(lane.PlannedFiles).Append(" 项 / ")
                        .Append((lane.PlannedBytes / 1048576d).ToString("F2", CultureInfo.InvariantCulture)).Append(" MiB");
                    if (lane.State != "complete" && lane.State != "not_present") result.Append("（部分可回收）");
                    result.AppendLine();
                }
            }
            return result.ToString();
        }
    }
}
