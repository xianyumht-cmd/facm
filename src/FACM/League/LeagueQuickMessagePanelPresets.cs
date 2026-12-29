using System;
using System.Linq;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal static class LeagueQuickMessagePanelPresets
    {
        internal const int SlotCount = 10;
        internal const int MaximumMessageLength = 120;
        internal const int MaximumJsonLength = 4000;

        internal static string NormalizeMessage(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > MaximumMessageLength ||
                value.Any(c => char.IsControl(c) || c == '\u2028' || c == '\u2029')) return "";
            return value.Trim();
        }

        internal static string[] Parse(string json)
        {
            if (!string.IsNullOrWhiteSpace(json) && json.Length <= MaximumJsonLength)
            {
                try
                {
                    var values = new JavaScriptSerializer { RecursionLimit = 4 }.DeserializeObject(json) as object[];
                    if (values != null && values.Length == SlotCount && values.All(v => v == null || v is string))
                        return values.Select(v => NormalizeMessage(v as string)).ToArray();
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            return Enumerable.Repeat("", SlotCount).ToArray();
        }

        internal static string NormalizeJson(string json) { return Save(Parse(json)); }

        internal static string Save(string[] slots)
        {
            if (slots == null || slots.Length != SlotCount) throw new ArgumentException(nameof(slots));
            // Single-line settings JSON only needs to escape quotes and backslashes.
            return "[" + string.Join(",", slots.Select(s => Quote(NormalizeMessage(s)))) + "]";
        }

        internal static string Quote(string normalized)
        {
            return "\"" + normalized.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
}
