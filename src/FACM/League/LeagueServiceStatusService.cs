using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using FACM.Services;

namespace FACM.League
{
    internal sealed class LeagueClientMaintenanceNotice
    {
        internal bool Upcoming { get; }
        internal int? RemainingSecondsAtObservation { get; }
        internal DateTime ObservedAtUtc { get; }

        internal LeagueClientMaintenanceNotice(double countdown, DateTime observedAtUtc)
        {
            Upcoming = countdown > 0;
            RemainingSecondsAtObservation = Upcoming ? (int?)Math.Ceiling(countdown) : null;
            ObservedAtUtc = observedAtUtc;
        }

        internal string Summary => UiTextRuntime.Text(Upcoming ? UiTextKeys.LeagueServiceMaintenanceUpcoming :
            UiTextKeys.LeagueServiceMaintenanceDue) + (RemainingSecondsAtObservation.HasValue
                ? " · " + LeagueQueueText.Format(UiTextKeys.LeagueServiceMaintenanceRemainingAtRead, RemainingSecondsAtObservation.Value)
                : string.Empty) + " · " + LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusObservedAt,
                ObservedAtUtc.ToLocalTime().ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }

    internal sealed class LeagueServiceStatus
    {
        internal bool Available;
        internal int InfoCount, WarningCount, ErrorCount, UnknownCount;
        internal DateTime? ObservedAtUtc;
        internal KeyValuePair<int, string>[] Labels = Array.Empty<KeyValuePair<int, string>>();

        internal string Summary
        {
            get
            {
                var total = InfoCount + WarningCount + ErrorCount;
                var text = !Available ? UiTextRuntime.Text(UiTextKeys.LeagueServiceNoticeUnknown) :
                    total == 0 ? UiTextRuntime.Text(UiTextKeys.LeagueServiceNoticeNone) :
                    LeagueQueueText.Format(UiTextKeys.LeagueServiceNoticeCounts, ErrorCount, WarningCount, InfoCount);
                if (UnknownCount > 0)
                    text += " · " + LeagueQueueText.Format(UiTextKeys.LeagueServiceNoticePartial, UnknownCount);
                if (Labels.Length > 0)
                    text += " · " + string.Join(" · ", Labels.Select(label => LeagueQueueText.Format(
                        label.Key == 3 ? UiTextKeys.LeagueServiceErrorLabel : label.Key == 2
                            ? UiTextKeys.LeagueServiceWarningLabel : UiTextKeys.LeagueServiceInfoLabel, label.Value)));
                if (ObservedAtUtc.HasValue)
                    text += " · " + LeagueQueueText.Format(UiTextKeys.LeagueQueueStatusObservedAt,
                        ObservedAtUtc.Value.ToLocalTime().ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                return text;
            }
        }
    }

    // Current client's incident feed; absence of notices is not a regional health measurement.
    internal sealed class LeagueServiceStatusService
    {
        internal const string TickerPath = "/lol-service-status/v1/ticker-messages";
        internal const string ShutdownPath = "/lol-shutdown/v1/notification";
        private const int TickerLimit = 256 * 1024;
        private const int ShutdownLimit = 4096;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly ILeagueClientApi _reader;

        internal LeagueServiceStatusService(ILeagueClientApi reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        internal async Task<LeagueServiceStatus> ReadAsync(CancellationToken token)
        {
            var bytes = await ReadNoticeBytesAsync(TickerPath, TickerLimit, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return Parse(bytes, DateTime.UtcNow);
        }

        internal async Task<LeagueClientMaintenanceNotice> ReadMaintenanceAsync(CancellationToken token)
        {
            var bytes = await ReadNoticeBytesAsync(ShutdownPath, ShutdownLimit, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return ParseMaintenance(bytes, DateTime.UtcNow);
        }

        private Task<byte[]> ReadNoticeBytesAsync(string path, int limit, CancellationToken token)
        {
            // An unavailable notice feed is independent of an otherwise usable LCU session.
            return _reader is LeagueClientApiClient client ? client.TryGetServiceObservationAsync(path, limit, token) :
                _reader.TryGetBytesAsync(path, token);
        }

        internal static LeagueClientMaintenanceNotice ParseMaintenance(byte[] bytes, DateTime observedAtUtc)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > ShutdownLimit) return null;
            try
            {
                var row = new JavaScriptSerializer { MaxJsonLength = ShutdownLimit, RecursionLimit = 8 }
                    .DeserializeObject(StrictUtf8.GetString(bytes)) as Dictionary<string, object>;
                if (row == null || !row.TryGetValue("countdown", out var raw) ||
                    !(raw is int || raw is long || raw is decimal || raw is double)) return null;
                if (row.TryGetValue("reason", out var reason) && reason != null &&
                    (!(reason is string name) || (name.Length != 0 &&
                        !string.Equals(name, "PlatformMaintenance", StringComparison.OrdinalIgnoreCase)))) return null;
                var countdown = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                if (double.IsNaN(countdown) || double.IsInfinity(countdown) || countdown > int.MaxValue) return null;
                return new LeagueClientMaintenanceNotice(countdown, observedAtUtc);
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static LeagueServiceStatus Parse(byte[] bytes, DateTime observedAtUtc)
        {
            var result = new LeagueServiceStatus();
            if (bytes == null || bytes.Length == 0 || bytes.Length > TickerLimit) return result;
            object[] rows;
            try
            {
                rows = new JavaScriptSerializer { MaxJsonLength = TickerLimit, RecursionLimit = 32 }
                    .DeserializeObject(StrictUtf8.GetString(bytes)) as object[];
            }
            catch (ArgumentException) { return result; }
            catch (InvalidOperationException) { return result; }
            if (rows == null || rows.Length > 128) return result;
            result.ObservedAtUtc = observedAtUtc;
            var labels = new List<KeyValuePair<int, string>>();
            foreach (var row in rows)
            {
                var entry = row as Dictionary<string, object>;
                int weight;
                switch (ReadString(entry, "severity"))
                {
                    case "info": result.InfoCount++; weight = 1; break;
                    case "warn": result.WarningCount++; weight = 2; break;
                    case "error": result.ErrorCount++; weight = 3; break;
                    default: result.UnknownCount++; continue;
                }
                var heading = PlainLabel(ReadString(entry, "heading"));
                var detail = PlainLabel(ReadString(entry, "message"));
                var label = heading == null ? detail : detail == null || detail == heading
                    ? heading : heading + "：" + detail;
                if (label != null) labels.Add(new KeyValuePair<int, string>(weight, label));
            }
            result.Available = rows.Length == 0 || result.InfoCount + result.WarningCount + result.ErrorCount > 0;
            result.Labels = labels.OrderByDescending(x => x.Key).GroupBy(x => x.Value, StringComparer.Ordinal)
                .Select(group => group.First()).Take(2).ToArray();
            return result;
        }

        private static string ReadString(Dictionary<string, object> row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value as string : null;
        }

        private static string PlainLabel(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.IndexOf('<') >= 0 || value.IndexOf('>') >= 0) return null;
            var text = new StringBuilder();
            for (var index = 0; index < value.Length;)
            {
                var ch = value[index];
                var length = char.IsHighSurrogate(ch) && index + 1 < value.Length &&
                    char.IsLowSurrogate(value[index + 1]) ? 2 : 1;
                if (length == 1 && char.IsSurrogate(ch))
                { index++; continue; }
                var category = CharUnicodeInfo.GetUnicodeCategory(value, index);
                if (char.IsWhiteSpace(ch))
                {
                    if (text.Length > 0 && text.Length < 80 && text[text.Length - 1] != ' ') text.Append(' ');
                }
                else if (category != UnicodeCategory.Control && category != UnicodeCategory.Format)
                {
                    if (text.Length + length > 80) return text.ToString().TrimEnd() + "…";
                    text.Append(value, index, length);
                }
                index += length;
            }
            return text.Length == 0 ? null : text.ToString().TrimEnd();
        }
    }
}
