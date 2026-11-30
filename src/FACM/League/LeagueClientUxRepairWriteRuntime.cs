using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal interface ILeagueClientUxRepairWriteApi
    {
        Task<LeagueClientWriteResponse> TryRestartUxAsync(CancellationToken cancellationToken);
    }

    internal interface ILeagueClientUxSettingsApi
    {
        Task<LeagueGameRepairResult> ApplyUxSettingAsync(string action, CancellationToken token);
    }

    /// <summary>
    /// Dedicated repair writer. It shares LeagueClientModule's single session provider and exposes
    /// no arbitrary path API: writes are restricted to client UX restart and three typed local settings.
    /// </summary>
    internal sealed class LeagueClientUxRepairWriteApiClient : ILeagueClientUxRepairWriteApi, ILeagueClientUxSettingsApi, IDisposable
    {
        internal const string RestartUxPath = "/riotclient/kill-and-restart-ux";

        private readonly LeagueClientSessionProvider _sessions;
        private readonly LeagueSessionHttpClientPool _clients = new LeagueSessionHttpClientPool();
        private bool _disposed;
        private readonly SemaphoreSlim _settingsGate = new SemaphoreSlim(1, 1);

        public LeagueClientUxRepairWriteApiClient(LeagueClientSessionProvider sessions)
        {
            _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        }

        public async Task<LeagueClientWriteResponse> TryRestartUxAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var session = _sessions.GetSession();
            if (session == null) return null;

            LeagueSessionHttpClientPool.Lease lease;
            try { lease = _clients.Acquire(session); }
            catch (ObjectDisposedException) { return null; }

            using (lease)
            {
                try
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Post, RestartUxPath))
                    using (var response = await lease.Client.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken).ConfigureAwait(false))
                    {
                        if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                            _sessions.Invalidate(session);
                        return new LeagueClientWriteResponse
                        {
                            StatusCode = (int)response.StatusCode,
                            Body = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false)
                        };
                    }
                }
                catch (OperationCanceledException)
                {
                    if (cancellationToken.IsCancellationRequested) throw;
                    _sessions.Invalidate(session);
                    return null;
                }
                catch (HttpRequestException)
                {
                    _sessions.Invalidate(session);
                    return null;
                }
                catch (ObjectDisposedException) { return null; }
                catch
                {
                    _sessions.Invalidate(session);
                    return null;
                }
            }
        }

        internal const string UxSettingsPath = "/lol-settings/v1/local/lol-user-experience";
        private const string ReadyPath = "/lol-settings/v2/ready";
        private const string OverridesPath = "/lol-platform-config/v1/namespaces/LcuUxSettings";
        private const string PhasePath = "/lol-gameflow/v1/gameflow-phase";

        internal static bool TryUxAction(string action, out string field, out bool desired)
        {
            field = null; desired = false;
            switch (action)
            {
                case "ux-low-on": field = "potatoModeEnabled"; desired = true; break;
                case "ux-low-off": field = "potatoModeEnabled"; break;
                case "ux-motion-on": field = "motionEffectsDisabled"; desired = true; break;
                case "ux-motion-off": field = "motionEffectsDisabled"; break;
                case "ux-unload-on": field = "closeLeagueClientDuringGame"; desired = true; break;
                case "ux-unload-off": field = "closeLeagueClientDuringGame"; break;
                case "ux-status": return true;
                default: return false;
            }
            return true;
        }

        internal static Dictionary<string, object> ParseUxData(string json)
        {
            var root = ParseObject(json);
            if (root == null || !root.TryGetValue("schemaVersion", out var schema) ||
                !(schema is int version) || version != 3 ||
                !root.TryGetValue("data", out var data)) return null;
            return data as Dictionary<string, object>;
        }

        private static Dictionary<string, object> ParseObject(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 32768) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = 32768, RecursionLimit = 24 }.DeserializeObject(json) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static bool? ReadFlag(Dictionary<string, object> data, string key) =>
            data != null && data.TryGetValue(key, out var raw) && raw is bool value ? (bool?)value : null;

        internal static string BuildUxPatch(string field, bool desired)
        {
            if (field != "potatoModeEnabled" && field != "motionEffectsDisabled" && field != "closeLeagueClientDuringGame") return null;
            return "{\"schemaVersion\":3,\"data\":{\"" + field + "\":" + (desired ? "true" : "false") + "}}";
        }

        internal static bool CanModifyUxSetting(string field, Dictionary<string, object> overrides)
        {
            if (field == "closeLeagueClientDuringGame") return true;
            if (field != "potatoModeEnabled" && field != "motionEffectsDisabled") return false;
            return overrides != null && (!overrides.ContainsKey("PotatoModeForced") ||
                ReadFlag(overrides, "PotatoModeForced") == false);
        }

        private static string StatusText(bool? value) => !value.HasValue ? "未知" : value.Value ? "开启" : "关闭";
        private static LeagueGameRepairResult UxResult(bool ok, bool changed, string state, string message) =>
            new LeagueGameRepairResult { Success = ok, Changed = changed, State = state, Message = message, Diagnostic = "ux-settings:" + state };

        private bool SameSession(LeagueClientSession expected) =>
            !_disposed && LeagueEncounterReplayService.SessionMatches(expected, _sessions.GetSession());

        private static async Task<string> ReadUxAsync(HttpClient client, string path, CancellationToken token)
        {
            using (var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode) return null;
                return await FACM.Mayhem.CancelableHttpContentReader.ReadStringAsync(response.Content, token, 32768).ConfigureAwait(false);
            }
        }

        public async Task<LeagueGameRepairResult> ApplyUxSettingAsync(string action, CancellationToken token)
        {
            if (!TryUxAction(action, out var field, out var desired))
                return UxResult(false, false, "invalid", "客户端设置操作无效");
            if (!await _settingsGate.WaitAsync(0, token).ConfigureAwait(false))
                return UxResult(false, false, "busy", "客户端设置正在处理中");
            var submitted = false;
            try
            {
                var session = _sessions.GetSession();
                if (session == null || _disposed) return UxResult(false, false, "unavailable", "客户端未连接");
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var lease = _clients.Acquire(session))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(8));
                    var ct = deadline.Token;
                    var client = lease.Client;
                    var ready = await ReadUxAsync(client, ReadyPath, ct).ConfigureAwait(false);
                    if ((ready ?? "").Trim() != "true" || !SameSession(session))
                        return UxResult(false, false, "unavailable", "客户端设置尚未就绪");
                    var data = ParseUxData(await ReadUxAsync(client, UxSettingsPath, ct).ConfigureAwait(false));
                    if (data == null || !SameSession(session))
                        return UxResult(false, false, "unavailable", "无法读取当前客户端设置");
                    var overrides = ParseObject(await ReadUxAsync(client, OverridesPath, ct).ConfigureAwait(false));
                    if (!SameSession(session)) return UxResult(false, false, "stale", "客户端连接已变化");
                    var forced = ReadFlag(overrides, "PotatoModeForced");
                    var overrideKnown = overrides != null && (!overrides.ContainsKey("PotatoModeForced") || forced.HasValue);
                    if (field == null)
                        return UxResult(true, false, "observed", "低配：" + StatusText(forced == true ? true : ReadFlag(data, "potatoModeEnabled")) +
                            "；减少动画：" + StatusText(ReadFlag(data, "motionEffectsDisabled")) +
                            "；游戏中关闭大厅：" + StatusText(ReadFlag(data, "closeLeagueClientDuringGame")) +
                            (!overrideKnown ? "；强制配置未知" : forced == true ? "；低配受客户端强制配置限制" : ""));
                    if (!CanModifyUxSetting(field, overrides))
                        return UxResult(false, false, "restricted", "客户端低配或动画设置受限制，未修改");
                    var before = ReadFlag(data, field);
                    if (!before.HasValue) return UxResult(false, false, "unavailable", "当前设置值未知，未修改");
                    if (before.Value == desired) return UxResult(true, false, "unchanged", "客户端设置已处于目标状态");
                    // Revalidate the selected field and platform restriction before the final phase guard.
                    var latest = ParseUxData(await ReadUxAsync(client, UxSettingsPath, ct).ConfigureAwait(false));
                    var latestValue = ReadFlag(latest, field);
                    if (!SameSession(session) || !latestValue.HasValue)
                        return UxResult(false, false, "stale", "客户端设置已变化，请重新查询");
                    if (latestValue == desired) return UxResult(true, false, "unchanged", "客户端设置已处于目标状态");
                    if (latestValue != before) return UxResult(false, false, "stale", "客户端设置已变化，请重新查询");
                    if (field != "closeLeagueClientDuringGame" &&
                        !CanModifyUxSetting(field, ParseObject(await ReadUxAsync(client, OverridesPath, ct).ConfigureAwait(false))))
                        return UxResult(false, false, "restricted", "客户端配置已变化，未修改");
                    var phase = (await ReadUxAsync(client, PhasePath, ct).ConfigureAwait(false) ?? "").Trim();
                    if ((phase != "\"None\"" && phase != "\"Lobby\"") || !SameSession(session))
                        return UxResult(false, false, "restricted", "请在空闲大厅修改客户端设置");
                    using (var request = new HttpRequestMessage(new HttpMethod("PATCH"), UxSettingsPath))
                    {
                        request.Content = new StringContent(BuildUxPatch(field, desired), Encoding.UTF8, "application/json");
                        ct.ThrowIfCancellationRequested();
                        if (!SameSession(session)) return UxResult(false, false, "stale", "客户端连接已变化");
                        submitted = true;
                        using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                                    _sessions.Invalidate(session);
                                return UxResult(false, false, "rejected", "客户端拒绝设置修改");
                            }
                        }
                    }
                    // Two bounded reads only; never resend a PATCH because persistence has not caught up.
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        if (attempt != 0) await Task.Delay(250, ct).ConfigureAwait(false);
                        if (!SameSession(session)) break;
                        var observed = ParseUxData(await ReadUxAsync(client, UxSettingsPath, ct).ConfigureAwait(false));
                        if (!SameSession(session)) break;
                        if (ReadFlag(observed, field) == desired)
                            return UxResult(true, true, "confirmed", "已确认客户端设置更新");
                    }
                    return UxResult(false, false, "unverified", "已请求修改，客户端设置尚未确认，请先查询设置");
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                return UxResult(false, false, submitted ? "unverified" : "unavailable", submitted ? "修改结果尚未确认，请先查询设置" : "客户端设置读取超时");
            }
            catch (Exception)
            {
                return UxResult(false, false, submitted ? "unverified" : "unavailable", submitted ? "修改结果尚未确认，请先查询设置" : "客户端设置不可用");
            }
            finally { _settingsGate.Release(); }
        }

        internal static bool IsAllowedTargetForSmokeTest(string method, string path)
        {
            return string.Equals((method ?? string.Empty).Trim(), "POST", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(NormalizePath(path), RestartUxPath, StringComparison.Ordinal);
        }

        private static string NormalizePath(string path)
        {
            var value = (path ?? string.Empty).Trim();
            if (value.Length == 0) return "/";
            return value.StartsWith("/", StringComparison.Ordinal) ? value : "/" + value;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _clients.Dispose();
        }
    }
}
