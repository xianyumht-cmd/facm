using System;
using System.Linq;
using System.Web.Script.Serialization;

namespace FACM.League
{
    internal sealed class LeagueRandomMessages
    {
        internal const int MaxEntries = 500;
        internal const int MaxJsonLength = 8000;
        private readonly Random _random = new Random();
        private string _last;
        private bool _down;

        internal static int VirtualKey(string name)
        {
            for (var i = 1; i <= 12; i++)
                if (string.Equals(name, "F" + i, StringComparison.Ordinal)) return 0x6F + i;
            return 0;
        }

        internal static string NormalizeKey(string value)
        {
            var name = (value ?? "").Trim().ToUpperInvariant();
            return VirtualKey(name) == 0 ? "" : name;
        }

        internal static bool TryRead(string json, out string[] items)
        {
            items = new string[0];
            if (string.IsNullOrEmpty(json)) return true;
            if (json.Length > MaxJsonLength) return false;
            try
            {
                var array = new JavaScriptSerializer { RecursionLimit = 4 }.DeserializeObject(json) as object[];
                if (array == null || array.Length > MaxEntries || array.Any(v => !(v is string))) return false;
                var lines = array.Cast<string>().Select(LeagueQuickMessagePanelPresets.NormalizeMessage).ToArray();
                if (lines.Any(string.IsNullOrEmpty)) return false;
                items = lines.Distinct(StringComparer.Ordinal).ToArray();
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (FormatException) { return false; }
            catch (OverflowException) { return false; }
        }

        internal static string NormalizeJson(string json)
        {
            string[] items;
            if (!TryRead(json, out items)) return "[]";
            return "[" + string.Join(",", items.Select(LeagueQuickMessagePanelPresets.Quote)) + "]";
        }

        internal bool Pressed(bool down)
        {
            var edge = down && !_down;
            _down = down;
            return edge;
        }

        internal string Pick(string[] pool)
        {
            if (pool.Length == 0) return null;
            var skip = pool.Length == 1 ? -1 : Array.IndexOf(pool, _last);
            var index = _random.Next(pool.Length - (skip < 0 ? 0 : 1));
            if (skip >= 0 && index >= skip) index++;
            return _last = pool[index];
        }
    }
}
