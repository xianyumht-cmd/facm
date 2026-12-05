using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using FACM.League;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FACM.Services
{
    internal static class DiagnosticsShellAction
    {
        public const string ActionName = "FACM.More.Diagnostics";
        public const int Order = 80;
        private const int FieldOrder = 81;
        private static readonly SemaphoreSlim FieldExportGate = new SemaphoreSlim(1, 1);

        public static ToolStripMenuItem CreateMenuItem()
        {
            var ui = UiTextCatalog.Load();
            var item = new ToolStripMenuItem(DiagnosticsUiText.Get(ui, DiagnosticsUiTextKeys.Export))
            {
                Name = ActionName,
                Tag = Order
            };
            item.Click += async delegate { await ExportAsync(ui, false); };
            return item;
        }

        internal static ToolStripMenuItem CreateFieldMenuItem()
        {
            var ui = UiTextCatalog.Load();
            var item = new ToolStripMenuItem(ui.Get(UiTextKeys.LeagueFieldCaptureRun))
            {
                Name = "FACM.More.FieldDiagnostics",
                Tag = FieldOrder
            };
            item.Click += async delegate { await ExportAsync(ui, true); };
            return item;
        }

        internal static async Task<DiagnosticsExportReceipt> ExportFieldAsync()
        {
            if (!FieldExportGate.Wait(0)) return null;
            try
            {
                var module = LeagueHubUiBridge.UnifiedDashboard;
                return await Task.Run(async () =>
                {
                    var lobby = module == null ? "LobbyFieldProbe=unavailable" :
                        await module.ReadLobbyFieldEvidenceAsync().ConfigureAwait(false);
                    return DiagnosticsExportService.ExportFieldCurrent(lobby);
                }).ConfigureAwait(false);
            }
            finally { FieldExportGate.Release(); }
        }

        private static async Task ExportAsync(UiTextCatalog ui, bool field)
        {
            try
            {
                var receipt = field ? await ExportFieldAsync() :
                    await Task.Run(delegate { return DiagnosticsExportService.ExportCurrent(); });
                if (receipt == null) return;
                AppLog.Info(
                    "Diagnostics bundle exported; bytes=" + receipt.BundleBytes +
                    "; logs=" + receipt.LogFilesIncluded +
                    "; skipped=" + receipt.LogFilesSkipped);
                RevealInExplorer(receipt.BundlePath);
                MessageBox.Show(
                    string.Format(DiagnosticsUiText.Get(ui, DiagnosticsUiTextKeys.ExportSuccessFormat), receipt.BundlePath),
                    ui == null ? "FACM" : ui.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                AppLog.Error("Diagnostics bundle export failed", exception);
                MessageBox.Show(
                    string.Format(DiagnosticsUiText.Get(ui, DiagnosticsUiTextKeys.ExportFailedFormat), exception.Message),
                    ui == null ? "FACM" : ui.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        internal static void RevealInExplorer(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "/select,\"" + path + "\"",
                    UseShellExecute = true
                });
            }
            catch
            {
                // The bundle remains valid even if Explorer cannot be opened.
            }
        }
    }
}
