using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace FACM.League
{
    [Flags]
    internal enum LeagueHighlightOptions
    {
        FirstBlood = 1, Ace = 2, Objective = 4, Picture = 8, Clip = 16, Multikill = 32
    }

    internal sealed class LeagueHighlightEvent
    {
        internal int Id;
        internal double Time;
        internal string Name;
        internal LeagueHighlightOptions Trigger;
    }

    internal enum LeagueHighlightObservation { Live, Unavailable, FeedChanged, Ended }

    internal sealed class LeagueHighlightEvents
    {
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 512 * 1024, RecursionLimit = 16 };
        private LeagueHighlightEvent _start;
        private LeagueHighlightEvent _cursor;
        private bool _gap;

        internal static bool Valid(LeagueHighlightOptions options) => ((int)options & ~63) == 0 &&
            (options & (LeagueHighlightOptions.FirstBlood | LeagueHighlightOptions.Ace | LeagueHighlightOptions.Objective | LeagueHighlightOptions.Multikill)) != 0 &&
            (options & (LeagueHighlightOptions.Picture | LeagueHighlightOptions.Clip)) != 0;

        internal LeagueHighlightObservation Observe(byte[] bytes, LeagueHighlightOptions options, out LeagueHighlightEvent selected)
        {
            selected = null;
            var events = Read(bytes);
            if (events == null || events.Count == 0 || events[0].Name != "GameStart")
            {
                _gap = true;
                return LeagueHighlightObservation.Unavailable;
            }
            var start = events[0];
            if (_start != null && (start.Id != _start.Id || start.Time != _start.Time))
                return LeagueHighlightObservation.FeedChanged;
            var last = events[events.Count - 1];
            if (events.Exists(item => item.Name == "GameEnd")) return LeagueHighlightObservation.Ended;
            if (_cursor != null)
            {
                var previous = events.Find(item => item.Id == _cursor.Id);
                if (previous == null || previous.Time != _cursor.Time || previous.Name != _cursor.Name) return LeagueHighlightObservation.FeedChanged;
                if (!_gap)
                {
                    // A cumulative response can include several triggers after one poll interval.
                    for (var i = events.Count - 1; i >= 0 && events[i].Id > previous.Id && last.Time - events[i].Time <= 3; i--)
                    {
                        if ((options & events[i].Trigger) == 0) continue;
                        selected = events[i];
                        break;
                    }
                }
            }
            _start = start;
            _cursor = last;
            _gap = false;
            return LeagueHighlightObservation.Live;
        }

        internal void SkipBacklog() { _gap = true; }

        private List<LeagueHighlightEvent> Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 512 * 1024) return null;
            try
            {
                var data = _json.DeserializeObject(new UTF8Encoding(false, true).GetString(bytes)) as Dictionary<string, object>;
                if (data == null || !data.TryGetValue("Events", out var raw) || !(raw is object[] rows) || rows.Length > 4096) return null;
                var events = new List<LeagueHighlightEvent>(rows.Length);
                foreach (var row in rows)
                {
                    if (!(row is Dictionary<string, object> entry) || !entry.TryGetValue("EventID", out var rawId) || !(rawId is int id) || id < 0 ||
                        !entry.TryGetValue("EventName", out var rawName) || !(rawName is string name) || name.Length == 0 || name.Length > 48 ||
                        !entry.TryGetValue("EventTime", out var rawTime) ||
                        !(rawTime is int || rawTime is decimal || rawTime is double)) return null;
                    var time = Convert.ToDouble(rawTime, CultureInfo.InvariantCulture);
                    var previous = events.Count == 0 ? null : events[events.Count - 1];
                    if (double.IsNaN(time) || time < 0 || time > 43200 || previous != null && (id <= previous.Id || time < previous.Time || name == "GameStart")) return null;
                    events.Add(new LeagueHighlightEvent { Id = id, Name = name, Time = time, Trigger = Trigger(name, entry) });
                }
                return events;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static LeagueHighlightOptions Trigger(string name, Dictionary<string, object> entry)
        {
            switch (name)
            {
                case "FirstBlood": return LeagueHighlightOptions.FirstBlood;
                case "Ace": return LeagueHighlightOptions.Ace;
                case "Multikill":
                    return entry.TryGetValue("KillStreak", out var raw) && raw is int count && count >= 3 && count <= 5
                        ? LeagueHighlightOptions.Multikill : 0;
                case "BaronKill": case "DragonKill": case "HeraldKill": case "HordeKill": return LeagueHighlightOptions.Objective;
                default: return 0;
            }
        }
    }
}
