using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using FACM.Services;
using System.Text.RegularExpressions;

namespace FACM.Presentation.Glass
{
    internal sealed class GgKingGroupInvite
    {
        internal readonly string Invitation;
        internal readonly string Group;

        internal GgKingGroupInvite(string group, string invitation)
        {
            Group = group;
            Invitation = invitation;
        }

        internal static GgKingGroupInvite Current()
        {
            return new GgKingGroupInvite(UiTextRuntime.Text(UiTextKeys.GroupInviteNumber),
                UiTextRuntime.Text(UiTextKeys.GroupInviteUrl));
        }

        internal bool Valid
        {
            get
            {
                return Regex.IsMatch(Group ?? "", @"\A[1-9][0-9]{4,11}\z") &&
                    Regex.IsMatch(Invitation ?? "", @"\Ahttps://qm\.qq\.com/q/[a-zA-Z0-9_-]{1,128}/?\z");
            }
        }

        internal bool StillCurrent()
        {
            var latest = Current();
            return Group == latest.Group && Invitation == latest.Invitation;
        }

        private static string Format(string key, params object[] values)
        {
            var text = UiTextRuntime.Text(key);
            try { return string.Format(text, values); }
            catch (FormatException) { return text; }
        }

        internal string WebCopy()
        {
            var button = UiTextRuntime.Text(UiTextKeys.GroupInviteButton);
            var name = UiTextRuntime.Text(UiTextKeys.GroupInviteName);
            return new JavaScriptSerializer().Serialize(new
            {
                type = "group-invite-text", button,
                title = Format(UiTextKeys.GroupInviteTooltip, name, Group),
                accessible = Format(UiTextKeys.GroupInviteAccessible, button, name),
                web = UiTextRuntime.Text(UiTextKeys.GroupInviteWebButton),
                opening = UiTextRuntime.Text(UiTextKeys.GroupInviteOpening),
                desktop = UiTextRuntime.Text(UiTextKeys.GroupInviteDesktop),
                browser = UiTextRuntime.Text(UiTextKeys.GroupInviteBrowser),
                failed = Format(UiTextKeys.GroupInviteFailed, Group),
                invalid = UiTextRuntime.Text(UiTextKeys.GroupInviteInvalid)
            });
        }

        internal async Task<string> ResolveAsync()
        {
            if (!Valid) return null;
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) })
            using (var response = await client.GetAsync(Invitation, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400) return null;
                return DesktopLink(response.Headers.Location);
            }
        }

        internal string DesktopLink(Uri location)
        {
            if (location == null || !location.IsAbsoluteUri || location.Scheme != "https" ||
                location.Host != "qun.qq.com" || !location.IsDefaultPort || location.UserInfo.Length != 0 ||
                location.AbsolutePath != "/universal-share/share" || location.Query.Length > 8192) return null;
            string ticket = null, data = null;
            foreach (var part in location.Query.TrimStart('?').Split('&'))
            {
                if (part.StartsWith("authKey=", StringComparison.Ordinal)) ticket = WebUtility.UrlDecode(part.Substring(8));
                if (part.StartsWith("busi_data=", StringComparison.Ordinal)) data = WebUtility.UrlDecode(part.Substring(10));
            }
            if (string.IsNullOrWhiteSpace(ticket) || ticket.Length > 512 || string.IsNullOrEmpty(data)) return null;
            var serializer = new JavaScriptSerializer { RecursionLimit = 5 };
            var fields = serializer.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Convert.FromBase64String(data)));
            object code;
            if (fields == null || !fields.TryGetValue("groupCode", out code) || code as string != Group) return null;
            var payload = serializer.Serialize(new
            {
                groupUin = Group, timeStamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                authKey = ticket, auth = ""
            });
            return "tencent://groupwpa/?subcmd=all&param=" +
                BitConverter.ToString(Encoding.UTF8.GetBytes(payload)).Replace("-", "") + "&jump_from=";
        }

        internal static bool HasDesktopHandler()
        {
            using (var key = Registry.ClassesRoot.OpenSubKey(@"tencent\shell\open\command"))
                return !string.IsNullOrWhiteSpace(key?.GetValue(null) as string);
        }

        internal static void ValidateForSmokeTest()
        {
            var prefix = "https://qun.qq.com/universal-share/share?authKey=test&busi_data=";
            Func<string, string> data = id => Uri.EscapeDataString(Convert.ToBase64String(
                Encoding.UTF8.GetBytes("{\"groupCode\":\"" + id + "\"}")));
            var invite = new GgKingGroupInvite("12345678", "https://qm.qq.com/q/test_1");
            var target = invite.DesktopLink(new Uri(prefix + data(invite.Group)));
            if (target == null || !target.StartsWith("tencent://groupwpa/?subcmd=all&param=", StringComparison.Ordinal) ||
                !invite.Valid || new GgKingGroupInvite("no", invite.Invitation).Valid ||
                new GgKingGroupInvite(invite.Group, "https://qm.qq.com.example.org/q/test").Valid ||
                invite.DesktopLink(new Uri(prefix + data("1"))) != null ||
                invite.DesktopLink(new Uri(prefix.Replace("qun.qq.com", "example.org") + data(invite.Group))) != null)
                throw new InvalidOperationException("Unexpected QQ group invitation target.");
        }
    }

    internal sealed partial class UnifiedWorkspaceForm
    {
        private bool _openingGroup;
        private void SyncGroupInvite()
        {
            if (!_ready || _closing || IsDisposed || !Visible || _browserUnavailable || !_navigation.IsHome) return;
            try { _browser.CoreWebView2?.PostWebMessageAsJson(GgKingGroupInvite.Current().WebCopy()); }
            catch (InvalidOperationException) { }
        }
        private bool CanOpenGroup()
        {
            return !IsDisposed && !_closing && !_browserUnavailable && Visible && _ready &&
                _navigation.IsHome && !RequiresForcedOnlineUpdate && !HasActiveCleanup && !OnlineInstalling;
        }

        private async void OpenGroupInvite(bool webOnly)
        {
            if (_openingGroup || !CanOpenGroup()) return;
            _openingGroup = true;
            var result = "failed";
            try
            {
                var invite = GgKingGroupInvite.Current();
                if (!invite.Valid) { result = "invalid"; return; }
                var desktop = await invite.ResolveAsync();
                if (!CanOpenGroup()) return;
                if (desktop == null || !invite.StillCurrent()) { result = "invalid"; return; }
                if (!webOnly)
                {
                    try
                    {
                        if (GgKingGroupInvite.HasDesktopHandler())
                        {
                            Process.Start(new ProcessStartInfo(desktop) { UseShellExecute = true })?.Dispose();
                            result = "desktop";
                            return;
                        }
                    }
                    catch (Exception) { /* Fall back to the original group invitation. */ }
                }
                if (!CanOpenGroup()) return;
                Process.Start(new ProcessStartInfo(invite.Invitation) { UseShellExecute = true })?.Dispose();
                result = "browser";
            }
            catch (Exception) { result = "failed"; }
            finally
            {
                _openingGroup = false;
                if (CanOpenGroup())
                {
                    try { _browser.CoreWebView2.PostWebMessageAsString("group-invite:" + result); }
                    catch (InvalidOperationException) { }
                }
            }
        }
    }
}
