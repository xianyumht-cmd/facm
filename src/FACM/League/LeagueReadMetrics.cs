using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;

namespace FACM.League
{
    // Fixed-cardinality, process-lifetime aggregates. No path, account, URL,
    // request body, response body, or per-request history is retained.
    internal sealed class LeagueReadMetrics
    {
        internal static readonly LeagueReadMetrics Public = new LeagueReadMetrics();
        internal static readonly LeagueReadMetrics Local = new LeagueReadMetrics();
        private readonly object _sync = new object();
        private long _started, _active, _httpSends, _direct, _fresh, _stale, _unavailable, _canceled, _bytes, _elapsedTicks;
        private long _since;

        internal enum Outcome { Direct, Fresh, Stale, Unavailable, Canceled }

        internal long Begin()
        {
            lock (_sync)
            {
                var now = Stopwatch.GetTimestamp();
                if (_started == 0) _since = now;
                _started++;
                _active++;
                return now;
            }
        }

        internal void HttpSend()
        {
            lock (_sync) _httpSends++;
        }

        internal void Finish(long started, Outcome outcome, int bytes)
        {
            var elapsed = Math.Max(0L, Stopwatch.GetTimestamp() - started);
            lock (_sync)
            {
                _active--;
                switch (outcome)
                {
                    case Outcome.Direct: _direct++; break;
                    case Outcome.Fresh: _fresh++; break;
                    case Outcome.Stale: _stale++; break;
                    case Outcome.Canceled: _canceled++; break;
                    default: _unavailable++; break;
                }
                _bytes += Math.Max(0, bytes);
                _elapsedTicks += elapsed;
            }
        }

        internal void Append(StringBuilder output, string lane)
        {
            long started, active, sends, direct, fresh, stale, unavailable, canceled, bytes, ticks;
            double elapsedSeconds;
            lock (_sync)
            {
                started = _started; active = _active; sends = _httpSends;
                direct = _direct; fresh = _fresh; stale = _stale;
                unavailable = _unavailable; canceled = _canceled; bytes = _bytes; ticks = _elapsedTicks;
                elapsedSeconds = started == 0 ? 0d :
                    Math.Max(0d, (Stopwatch.GetTimestamp() - _since) / (double)Stopwatch.Frequency);
            }
            output.AppendFormat(CultureInfo.InvariantCulture,
                "ReadAggregate={0};Scope=since_first_use;WindowSeconds={1:F3};Started={2};Active={3};HttpSendAttempts={4};Direct={5};FreshCache={6};StaleCache={7};Unavailable={8};CallerCanceled={9};ReturnedBytes={10};CompletedElapsedMs={11:F0}",
                lane, elapsedSeconds, started, active, sends, direct, fresh, stale, unavailable, canceled, bytes,
                ticks * 1000d / Stopwatch.Frequency).AppendLine();
        }

        internal static void AppendDiagnostics(StringBuilder output)
        {
            output.AppendLine("ReadAggregateSchema=1");
            Local.Append(output, "shared-lcu-read");
            Public.Append(output, "public-data-read");
        }

        internal static void ValidateForSmokeTest()
        {
            var metrics = new LeagueReadMetrics();
            var empty = new StringBuilder();
            metrics.Append(empty, "fixture");
            if (!empty.ToString().Contains(";WindowSeconds=0.000;Started=0;Active=0;HttpSendAttempts=0;"))
                throw new InvalidOperationException("Unused read aggregate reports an observation window.");
            var started = metrics.Begin();
            metrics.HttpSend();
            metrics.HttpSend();
            metrics.Finish(started, Outcome.Direct, 25);
            metrics.Finish(metrics.Begin(), Outcome.Fresh, 10);
            metrics.Finish(metrics.Begin(), Outcome.Stale, 5);
            metrics.Finish(metrics.Begin(), Outcome.Unavailable, 0);
            metrics.Finish(metrics.Begin(), Outcome.Canceled, 0);
            var pending = metrics.Begin();
            var text = new StringBuilder();
            metrics.Append(text, "fixture");
            if (!text.ToString().Contains(";Started=6;Active=1;HttpSendAttempts=2;Direct=1;FreshCache=1;StaleCache=1;Unavailable=1;CallerCanceled=1;ReturnedBytes=40;"))
                throw new InvalidOperationException("Read aggregate projection lost outcome or in-flight accounting.");
            metrics.Finish(pending, Outcome.Direct, 1);
            var tasks = new Task[8];
            for (var i = 0; i < tasks.Length; i++)
                tasks[i] = Task.Run(() =>
                {
                    for (var j = 0; j < 100; j++)
                    {
                        var start = metrics.Begin();
                        metrics.HttpSend();
                        metrics.Finish(start, Outcome.Direct, 1);
                    }
                });
            Task.WhenAll(tasks).GetAwaiter().GetResult();
            text.Clear();
            metrics.Append(text, "fixture");
            if (!text.ToString().Contains(";Started=806;Active=0;HttpSendAttempts=802;Direct=802;FreshCache=1;StaleCache=1;Unavailable=1;CallerCanceled=1;ReturnedBytes=841;"))
                throw new InvalidOperationException("Concurrent read aggregates lost counts.");
        }
    }
}
