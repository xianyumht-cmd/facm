using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;
using FACM.Mayhem;

namespace FACM.Pets
{
    internal sealed class PetSetupProgress
    {
        public string Message { get; set; }
        public int Percent { get; set; }
    }

    internal sealed class PetActivationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string PersonaId { get; set; }
        public string EnginePath { get; set; }
        public string ModelPath { get; set; }
    }

    internal static class DesktopHomunculusManager
    {
        private const string ReleaseApi = "https://api.github.com/repos/not-elm/desktop-homunculus/releases/latest";
        private const string ReleasesApi = "https://api.github.com/repos/not-elm/desktop-homunculus/releases?per_page=10";
        private const string BackendOverrideEnvironment = "FACM_DESKTOP_PET_WGPU_BACKEND";
        private static readonly string EngineDirectory = Path.Combine(RuntimePaths.RuntimeDirectory, "desktop-homunculus");
        private static readonly string ModelsDirectory = Path.Combine(RuntimePaths.RuntimeDirectory, "pet-models");
        private static readonly HttpClient DownloadClient = CreateDownloadClient();
        private static readonly SemaphoreSlim ActivationGate = new SemaphoreSlim(1, 1);
        private const long InstallerLimit = 512L * 1024 * 1024;
        private const long ModelLimit = 128L * 1024 * 1024;

        public static async Task<PetActivationResult> ActivateAsync(PetDefinition pet, IProgress<PetSetupProgress> progress, CancellationToken token)
        {
            await ActivationGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                RuntimePaths.Initialize();
                Directory.CreateDirectory(EngineDirectory);
                Directory.CreateDirectory(ModelsDirectory);

                Report(progress, "正在检查桌宠组件...", 2);
                var enginePath = await EnsureEngineReadyAsync(progress, token).ConfigureAwait(false);
                Report(progress, "正在准备 " + pet.Name + "...", 58);
                var modelPath = await EnsureModelAsync(pet, progress, token).ConfigureAwait(false);

                Report(progress, "正在加载桌宠...", 88);
                using (var client = new DesktopHomunculusClient())
                {
                    await client.ImportVrmAsync(modelPath, pet, token).ConfigureAwait(false);
                    Report(progress, "正在启动桌宠...", 94);
                    await client.ActivatePersonaAsync(pet, token).ConfigureAwait(false);
                }

                Report(progress, "桌宠已启动", 100);
                AppLog.Info("Desktop pet activated: " + pet.PersonaId + "; engine=" + enginePath + "; model=" + modelPath);
                return new PetActivationResult
                {
                    Success = true,
                    PersonaId = pet.PersonaId,
                    EnginePath = enginePath,
                    ModelPath = modelPath
                };
            }
            catch (OperationCanceledException)
            {
                CleanupFailedEngineProcesses();
                return Failure("操作已取消。");
            }
            catch (Exception exception)
            {
                CleanupFailedEngineProcesses();
                AppLog.Error("Open-source 3D pet activation failed", exception);
                return Failure("桌宠启动失败，已保留默认悬浮球。稍后可再次尝试。");
            }
            finally
            {
                ActivationGate.Release();
            }
        }

        public static async Task<PetActivationResult> TryRestoreAsync(PetDefinition pet, CancellationToken token)
        {
            try
            {
                var enginePath = FindInstalledEngine();
                using (var client = new DesktopHomunculusClient())
                {
                    if (!await client.IsReadyAsync(token).ConfigureAwait(false))
                    {
                        if (string.IsNullOrWhiteSpace(enginePath)) return Failure("桌宠组件尚未安装。");
                        StartEngine(enginePath);
                        if (!await WaitForApiAsync(TimeSpan.FromSeconds(20), token).ConfigureAwait(false))
                        {
                            StopEngineProcesses("restore startup failed");
                            return Failure("桌宠组件未能正常启动。");
                        }
                    }
                }

                var modelPath = GetModelPath(pet);
                if (!File.Exists(modelPath)) return Failure("桌宠资源尚未下载。");
                using (var client = new DesktopHomunculusClient())
                {
                    await client.ImportVrmAsync(modelPath, pet, token).ConfigureAwait(false);
                    await client.ActivatePersonaAsync(pet, token).ConfigureAwait(false);
                }

                return new PetActivationResult
                {
                    Success = true,
                    PersonaId = pet.PersonaId,
                    EnginePath = enginePath ?? FindInstalledEngine(),
                    ModelPath = modelPath
                };
            }
            catch (OperationCanceledException)
            {
                CleanupFailedEngineProcesses();
                return Failure("恢复已取消。");
            }
            catch (Exception exception)
            {
                CleanupFailedEngineProcesses();
                AppLog.Info("Desktop pet restore skipped: " + exception.Message);
                return Failure("桌宠暂时无法恢复。");
            }
        }

        public static async Task SubscribeClicksAsync(string personaId, Action clicked, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using (var client = new DesktopHomunculusClient())
                        await client.SubscribeClicksAsync(personaId, clicked, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception exception)
                {
                    AppLog.Info("Desktop pet event stream reconnecting: " + exception.Message);
                }

                try
                {
                    await Task.Delay(1500, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public static async Task<bool> IsReadyAsync(CancellationToken token)
        {
            try
            {
                using (var client = new DesktopHomunculusClient())
                    return await client.IsReadyAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return false;
            }
        }

        public static string FindInstalledEngine()
        {
            return DesktopHomunculusLocator.Find();
        }

        public static void CleanupFailedEngineProcesses()
        {
            if (!HasEngineFailureWindow()) return;
            StopEngineProcesses("detected crashed or unresponsive desktop pet window");
        }

        public static void OpenEngine()
        {
            var path = FindInstalledEngine();
            if (string.IsNullOrWhiteSpace(path))
                throw new FileNotFoundException("桌宠组件尚未安装，请先选择并应用一个桌宠。 ");
            StartEngine(path);
        }

        private static async Task<string> EnsureEngineReadyAsync(IProgress<PetSetupProgress> progress, CancellationToken token)
        {
            using (var client = new DesktopHomunculusClient())
            {
                if (await client.IsReadyAsync(token).ConfigureAwait(false))
                {
                    Report(progress, "桌宠组件已就绪", 18);
                    return FindInstalledEngine() ?? "running";
                }
            }

            CleanupFailedEngineProcesses();
            var installed = FindInstalledEngine();
            if (!string.IsNullOrWhiteSpace(installed))
            {
                Report(progress, "正在启动已安装的桌宠组件...", 20);
                StartEngine(installed);
                if (await WaitForApiAsync(TimeSpan.FromSeconds(20), token).ConfigureAwait(false)) return installed;
                StopEngineProcesses("installed desktop pet did not become ready");
                throw new InvalidOperationException("桌宠组件暂时无法启动。");
            }

            Report(progress, "首次使用：正在获取桌宠组件...", 4);
            var installer = await DownloadInstallerAsync(progress, token).ConfigureAwait(false);
            var installStartedUtc = DateTime.UtcNow;
            Report(progress, "正在安装桌宠组件...", 42);
            InstallMsi(installer, token);

            Report(progress, "正在确认安装结果...", 48);
            installed = DesktopHomunculusLocator.WaitForInstalledExecutable(installStartedUtc, TimeSpan.FromSeconds(18), token);
            if (string.IsNullOrWhiteSpace(installed))
            {
                AppLog.Info("MSI completed successfully but executable discovery returned no result. Installer=" + installer);
                throw new FileNotFoundException("桌宠组件安装后未能定位启动程序。", installer);
            }

            Report(progress, "正在首次启动桌宠组件...", 52);
            StartEngine(installed);
            if (!await WaitForApiAsync(TimeSpan.FromSeconds(30), token).ConfigureAwait(false))
            {
                StopEngineProcesses("freshly installed desktop pet did not become ready");
                throw new InvalidOperationException("桌宠组件已安装，但当前电脑无法正常启动透明桌宠窗口。");
            }
            return installed;
        }

        private static async Task<string> DownloadInstallerAsync(IProgress<PetSetupProgress> progress, CancellationToken token)
        {
            Directory.CreateDirectory(EngineDirectory);
            var release = await ReadReleaseAsync(token).ConfigureAwait(false);
            if (release == null) throw new InvalidOperationException("暂时无法获取桌宠组件下载信息。");

            var asset = FindWindowsInstaller(release);
            if (asset == null) throw new InvalidOperationException("当前发布版本没有可用的 Windows 安装包。");
            var url = ReadString(asset, "browser_download_url");
            var name = ReadString(asset, "name");
            var expectedSize = ReadLong(asset, "size");
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("桌宠组件下载信息不完整。");

            var target = Path.Combine(EngineDirectory, SanitizeFileName(name));
            if (!OwnedTreeBudget.IsPlainDirectory(EngineDirectory)) throw new IOException("桌宠安装目录不可用。");
            if (File.Exists(target))
            {
                var cached = new FileInfo(target);
                if ((cached.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("桌宠安装包路径不可用。");
                if (cached.Length >= 1024L * 1024L && cached.Length <= InstallerLimit && (expectedSize <= 0 || cached.Length == expectedSize)) return target;
            }

            if (expectedSize > InstallerLimit) throw new InvalidDataException("桌宠安装包超过容量限制。");
            MaintainInstallersCore(target, token);
            var temporary = target + ".download";
            try
            {
                TryDelete(temporary);
                await DownloadFileAsync(url, temporary, 6, 40, progress, "正在下载桌宠组件", token).ConfigureAwait(false);
                var length = new FileInfo(temporary).Length;
                if (length < 1024L * 1024L || (expectedSize > 0 && length != expectedSize))
                    throw new InvalidDataException("桌宠组件下载不完整或大小异常。");
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
                return target;
            }
            finally { TryDelete(temporary); }
        }

        private static async Task<Dictionary<string, object>> ReadReleaseAsync(CancellationToken token)
        {
            var latest = await ReadJsonAsync(ReleaseApi, token).ConfigureAwait(false) as Dictionary<string, object>;
            if (latest != null) return latest;
            var releases = await ReadJsonAsync(ReleasesApi, token).ConfigureAwait(false) as object[];
            if (releases == null) return null;
            return releases.OfType<Dictionary<string, object>>().FirstOrDefault(item => FindWindowsInstaller(item) != null);
        }

        private static Dictionary<string, object> FindWindowsInstaller(Dictionary<string, object> release)
        {
            if (release == null) return null;
            object value;
            if (!release.TryGetValue("assets", out value)) return null;
            var assets = value as object[];
            if (assets == null) return null;
            return assets
                .OfType<Dictionary<string, object>>()
                .Select(item => new { Item = item, Name = ReadString(item, "name") ?? string.Empty })
                .Where(item => item.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.Name.IndexOf("x64", StringComparison.OrdinalIgnoreCase) >= 0 || item.Name.IndexOf("amd64", StringComparison.OrdinalIgnoreCase) >= 0)
                .ThenByDescending(item => item.Name.IndexOf("windows", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(item => item.Item)
                .FirstOrDefault();
        }

        private static async Task<string> EnsureModelAsync(PetDefinition pet, IProgress<PetSetupProgress> progress, CancellationToken token)
        {
            Directory.CreateDirectory(ModelsDirectory);
            var path = GetModelPath(pet);
            if (IsValidVrm(path)) return path;

            var temporary = path + ".download";
            try
            {
                TryDelete(temporary);
                await DownloadFileAsync(pet.ModelUrl, temporary, 60, 87, progress, "正在下载 " + pet.Name, token).ConfigureAwait(false);
                if (!IsValidVrm(temporary)) throw new InvalidDataException("下载的桌宠资源格式无效。");
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { TryDelete(temporary); }

            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                AppLog.Info("Downloaded pet model " + pet.OriginalName + "; sha256=" + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty));
            return path;
        }

        private static string GetModelPath(PetDefinition pet)
        {
            return Path.Combine(ModelsDirectory, pet.Id + ".vrm");
        }

        private static bool IsValidVrm(string path)
        {
            try
            {
                if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                    new FileInfo(path).Length < 512L * 1024L || new FileInfo(path).Length > ModelLimit) return false;
                var bytes = new byte[4];
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Read(bytes, 0, bytes.Length) != bytes.Length) return false;
                }
                return bytes[0] == (byte)'g' && bytes[1] == (byte)'l' && bytes[2] == (byte)'T' && bytes[3] == (byte)'F';
            }
            catch
            {
                return false;
            }
        }

        private static async Task<bool> WaitForApiAsync(TimeSpan timeout, CancellationToken token)
        {
            var end = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < end)
            {
                token.ThrowIfCancellationRequested();
                using (var client = new DesktopHomunculusClient())
                {
                    if (await client.IsReadyAsync(token).ConfigureAwait(false)) return true;
                }
                if (HasEngineFailureWindow())
                {
                    AppLog.Info("Desktop pet startup failed before API became ready; a crash or unresponsive window was detected.");
                    StopEngineProcesses("startup failure window detected");
                    return false;
                }
                await Task.Delay(650, token).ConfigureAwait(false);
            }
            return false;
        }

        private static void StartEngine(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || string.Equals(path, "running", StringComparison.OrdinalIgnoreCase)) return;
            if (!File.Exists(path)) throw new FileNotFoundException("桌宠启动程序不存在。", path);

            CleanupFailedEngineProcesses();
            if (HasRunningEngineProcess()) return;

            var backend = ResolveWindowsBackend();
            var startInfo = new ProcessStartInfo
            {
                FileName = path,
                WorkingDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
                UseShellExecute = false,
                CreateNoWindow = false
            };
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                startInfo.EnvironmentVariables["WGPU_BACKEND"] = backend;
                startInfo.EnvironmentVariables["WGPU_POWER_PREF"] = "high";
            }

            var started = Process.Start(startInfo);
            if (started != null)
            {
                try
                {
                    AppLog.Info("Desktop pet engine process started: pid=" + started.Id + "; path=" + path + "; WGPU_BACKEND=" + backend);
                }
                finally
                {
                    started.Dispose();
                }
            }
        }

        private static string ResolveWindowsBackend()
        {
            var configured = Environment.GetEnvironmentVariable(BackendOverrideEnvironment);
            if (!string.IsNullOrWhiteSpace(configured)) return configured.Trim();
            return "dx12";
        }

        private static bool HasRunningEngineProcess()
        {
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (!IsEngineProcess(process)) continue;
                    if (process.HasExited) continue;
                    var title = process.MainWindowTitle ?? string.Empty;
                    if (title.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    return true;
                }
                catch
                {
                }
                finally
                {
                    process.Dispose();
                }
            }
            return false;
        }

        private static bool HasEngineFailureWindow()
        {
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (!IsEngineProcess(process) || process.HasExited) continue;
                    var title = process.MainWindowTitle ?? string.Empty;
                    if (title.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    if (!string.IsNullOrWhiteSpace(title) && !process.Responding) return true;
                }
                catch
                {
                }
                finally
                {
                    process.Dispose();
                }
            }
            return false;
        }

        private static bool IsEngineProcess(Process process)
        {
            if (process == null) return false;
            try
            {
                var name = process.ProcessName ?? string.Empty;
                if (name.IndexOf("homunculus", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                var path = process.MainModule == null ? null : process.MainModule.FileName;
                return !string.IsNullOrWhiteSpace(path) && path.IndexOf("homunculus", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static void StopEngineProcesses(string reason)
        {
            var stopped = 0;
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (!IsEngineProcess(process) || process.HasExited) continue;
                    process.Kill();
                    stopped++;
                }
                catch
                {
                }
                finally
                {
                    process.Dispose();
                }
            }
            if (stopped > 0) AppLog.Info("Stopped " + stopped + " desktop pet process(es): " + reason);
        }

        private static void InstallMsi(string installer, CancellationToken token)
        {
            using (var process = Process.Start(new ProcessStartInfo
            {
                FileName = "msiexec.exe",
                Arguments = "/i \"" + installer + "\" /passive /norestart",
                UseShellExecute = true,
                Verb = "runas"
            }))
            {
                if (process == null) throw new InvalidOperationException("无法启动桌宠安装程序。");
                while (!process.WaitForExit(500)) token.ThrowIfCancellationRequested();
                if (process.ExitCode != 0 && process.ExitCode != 3010 && process.ExitCode != 1641)
                    throw new InvalidOperationException("桌宠组件安装失败，代码 " + process.ExitCode + "。");
                AppLog.Info("Desktop pet MSI completed with exit code " + process.ExitCode + "; installer=" + installer);
            }
        }

        private static async Task<object> ReadJsonAsync(string url, CancellationToken token)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                using (var response = await DownloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        AppLog.Info("Desktop pet release endpoint returned HTTP " + (int)response.StatusCode + ": " + url);
                        return null;
                    }
                    var text = await CancelableHttpContentReader.ReadStringAsync(response.Content, token, 2 * 1024 * 1024).ConfigureAwait(false);
                    return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }.DeserializeObject(text);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                AppLog.Info("Desktop pet release lookup failed: " + exception.Message);
                return null;
            }
        }

        private static async Task DownloadFileAsync(string url, string target, int startPercent, int endPercent, IProgress<PetSetupProgress> progress, string message, CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            using (var response = await DownloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength;
                var limit = target.EndsWith(".msi.download", StringComparison.OrdinalIgnoreCase) ? InstallerLimit : ModelLimit;
                var directory = Path.GetDirectoryName(target);
                if (!OwnedTreeBudget.IsPlainDirectory(directory) ||
                    (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0))
                    throw new IOException("桌宠资源目录不可用。");
                if (total.HasValue && total.Value > limit) throw new InvalidDataException("桌宠下载超过容量限制。");
                OwnedTreeBudget.RequireRoom(directory, total ?? limit, limit == InstallerLimit ? 2L * InstallerLimit : 10L * ModelLimit,
                    StorageCapacity.OptionalReserveBytes, token);
                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    var buffer = new byte[81920];
                    long received = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
                    {
                        if (received + read > limit) throw new InvalidDataException("桌宠下载超过容量限制。");
                        await output.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                        received += read;
                        var ratio = total.HasValue && total.Value > 0 ? Math.Min(1D, received / (double)total.Value) : 0D;
                        var percent = startPercent + (int)Math.Round((endPercent - startPercent) * ratio);
                        var sizeText = (received / 1024D / 1024D).ToString("0.0") + " MB";
                        if (total.HasValue) sizeText += " / " + (total.Value / 1024D / 1024D).ToString("0.0") + " MB";
                        Report(progress, message + "  " + sizeText, percent);
                    }
                }
            }
        }

        private static bool ManagedInstaller(string name)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(name,
                @"^desktop[-_ ]?homunculus[-_ .][a-zA-Z0-9_. -]+\.msi(?:\.download)?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }

        private static StorageSweepResult MaintainInstallersCore(string protectedPath, CancellationToken token)
        {
            var now = DateTime.UtcNow;
            return OwnedFileRetention.Sweep(EngineDirectory, ManagedInstaller,
                file => file.LastWriteTimeUtc < now.AddDays(file.Name.EndsWith(".download", StringComparison.OrdinalIgnoreCase) ? -1 : -30),
                file => string.Equals(file.FullName, protectedPath, StringComparison.OrdinalIgnoreCase) || file.LastWriteTimeUtc > now,
                2, 2L * InstallerLimit, false, token);
        }

        internal static StorageSweepResult MaintainDownloads(CancellationToken token)
        {
            if (!ActivationGate.Wait(0, token)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var now = DateTime.UtcNow;
                var models = new HashSet<string>(PetCatalog.All.Select(pet => pet.Id + ".vrm.download"), StringComparer.OrdinalIgnoreCase);
                return MaintainInstallersCore(null, token).Include(OwnedFileRetention.Sweep(ModelsDirectory, name => models.Contains(name),
                    file => file.LastWriteTimeUtc < now.AddDays(-1), file => file.LastWriteTimeUtc > now,
                    int.MaxValue, long.MaxValue, false, token));
            }
            finally { ActivationGate.Release(); }
        }

        private static string ReadString(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : null;
        }

        private static long ReadLong(Dictionary<string, object> source, string key)
        {
            object value;
            if (source == null || !source.TryGetValue(key, out value) || value == null) return 0;
            long number;
            return long.TryParse(Convert.ToString(value), out number) ? number : 0;
        }

        private static string SanitizeFileName(string value)
        {
            foreach (var invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
            return value;
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        private static HttpClient CreateDownloadClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FACM/3.1 (+https://github.com/xianyumht-cmd/facm)");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json,application/octet-stream;q=0.9,*/*;q=0.5");
            return client;
        }

        private static PetActivationResult Failure(string message)
        {
            return new PetActivationResult { Success = false, ErrorMessage = message };
        }

        private static void Report(IProgress<PetSetupProgress> progress, string message, int percent)
        {
            if (progress != null) progress.Report(new PetSetupProgress { Message = message, Percent = Math.Max(0, Math.Min(100, percent)) });
        }
    }
}
