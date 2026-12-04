using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using FACM.Services;

namespace FACM
{
    internal static class StorageManagementUi
    {
        private static int _busy;

        internal static async Task OpenAsync(IWin32Window owner, Func<bool> current, bool includeCensus)
        {
            if (Interlocked.Exchange(ref _busy, 1) != 0) return;
            try
            {
                var preview = await Task.Run(() =>
                {
                    var groups = new List<StorageGroupObservation>();
                    if (includeCensus)
                        StorageCensus.Capture(RuntimePaths.BaseDirectory,
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), CancellationToken.None, groups);
                    return Tuple.Create(groups, StorageManualCleanup.Preview(CancellationToken.None));
                });
                if (!current()) return;
                var ticket = preview.Item2;
                var text = new System.Text.StringBuilder();
                if (includeCensus)
                {
                    long bytes = 0;
                    var partial = false;
                    foreach (var group in preview.Item1)
                    {
                        bytes += group.Bytes;
                        partial |= group.State != "complete" && group.State != "not_present";
                    }
                    text.AppendLine((partial ? "已观测至少 " : "已盘点数据 ") + (bytes / 1048576d).ToString("F2") + " MiB"); // ui-text-contract: allow
                }
                text.AppendLine("本次仅预览可安全回收的受管理日志、诊断包与公开缓存。"); // ui-text-contract: allow
                text.AppendLine(StorageManualCleanup.Format(ticket));
                text.AppendLine("主要配置、聊天归档、历史备份、游戏文件和更新恢复文件不参与手动清理。"); // ui-text-contract: allow
                if (ticket.Count == 0)
                {
                    MessageBox.Show(owner, text.ToString(), "软件存储管理", MessageBoxButtons.OK, MessageBoxIcon.Information); // ui-text-contract: allow
                    return;
                }
                text.AppendLine("确认清理以上已预览的项目？文件变化时将跳过相应类别。"); // ui-text-contract: allow
                if (MessageBox.Show(owner, text.ToString(), "确认软件存储清理", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes || // ui-text-contract: allow
                    !current()) return;
                var receipt = await Task.Run(() => StorageManualCleanup.Confirm(ticket, CancellationToken.None));
                if (!current()) return;
                var result = "已回收 " + receipt.DeletedFiles + " 项 / " + (receipt.DeletedBytes / 1048576d).ToString("F2") + " MiB"; // ui-text-contract: allow
                if (receipt.State != "complete") result += "\r\n部分项目已变化、被占用或需要重新扫描。"; // ui-text-contract: allow
                MessageBox.Show(owner, result, "软件存储管理", MessageBoxButtons.OK, MessageBoxIcon.Information); // ui-text-contract: allow
            }
            catch (Exception error)
            {
                AppLog.Info("Manual storage management deferred: " + error.GetType().Name);
                if (current()) MessageBox.Show(owner, "暂时无法完成软件存储统计。", "软件存储管理", MessageBoxButtons.OK, MessageBoxIcon.Warning); // ui-text-contract: allow
            }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
    }
}
