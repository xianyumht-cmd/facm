using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FACM.Services
{
    // One short, explicit-export-only sample. CPU percent is normalized to machine logical processors.
    internal static class LeagueClientCpuSample
    {
        private const int SampleDelayMs = 500;
        private const ushort AllProcessorGroups = ushort.MaxValue;

        // Count the whole machine rather than the processor group visible to the host.
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern uint GetActiveProcessorCount(ushort groupNumber);

        private static int StableMachineCapacity(uint before, uint after) =>
            before == after && before > 0 && before <= int.MaxValue ? (int)before : 0;

        private sealed class Sample
        {
            internal int Id;
            internal long Start;
            internal double CpuMs;
            internal long Tick;
        }

        private sealed class Group
        {
            internal string Name;
            internal readonly Dictionary<int, Sample> Samples = new Dictionary<int, Sample>();
            internal int Detected;
            internal bool Complete;
        }

        private struct MeasurementWindow
        {
            private bool _sampled;
            private long _firstStart, _lastStart, _firstEnd, _lastEnd;

            internal void Include(long start, long end)
            {
                if (!_sampled)
                {
                    _firstStart = _lastStart = start;
                    _firstEnd = _lastEnd = end;
                    _sampled = true;
                    return;
                }
                _firstStart = Math.Min(_firstStart, start);
                _lastStart = Math.Max(_lastStart, start);
                _firstEnd = Math.Min(_firstEnd, end);
                _lastEnd = Math.Max(_lastEnd, end);
            }

            internal bool Aligned => _sampled && _firstEnd > _lastStart &&
                (_lastStart - _firstStart) * 1000.0 / Stopwatch.Frequency <= 100 &&
                (_lastEnd - _firstEnd) * 1000.0 / Stopwatch.Frequency <= 100;
        }

        private sealed class LobbyCpu
        {
            internal int VerifiedGroups;
            private readonly HashSet<int> _processes = new HashSet<int>();
            private bool _duplicate;
            private double _total, _shortest = double.MaxValue, _longest;
            private MeasurementWindow _window;

            internal void Observe(Sample before, Sample after, double elapsed, double percent)
            {
                _duplicate |= !_processes.Add(before.Id);
                _total += percent;
                _shortest = Math.Min(_shortest, elapsed);
                _longest = Math.Max(_longest, elapsed);
                _window.Include(before.Tick, after.Tick);
            }

            internal void AppendTo(StringBuilder output, int expectedGroups)
            {
                var complete = expectedGroups > 0 && VerifiedGroups == expectedGroups;
                var measured = complete && !_duplicate && _window.Aligned
                    ? AggregatePercent(_total, _shortest, _longest) : null;
                output.Append("LeagueLobbyCpuApproxMachinePercent=")
                    .Append(measured?.ToString("F2", CultureInfo.InvariantCulture) ?? "unknown")
                    .Append(";State=").Append(!complete ? "partial" : _processes.Count == 0 ? "not_running" :
                        measured.HasValue ? "complete" : "inconsistent")
                    .Append(";VerifiedGroups=").Append(VerifiedGroups.ToString(CultureInfo.InvariantCulture))
                    .Append('/').AppendLine(expectedGroups.ToString(CultureInfo.InvariantCulture));
            }
        }

        internal static void Append(StringBuilder output, string[] names, int processLimit, int? desktop)
        {
            try
            {
                var initialCapacity = GetActiveProcessorCount(AllProcessorGroups);
                var first = Capture(names, processLimit, desktop);
                var any = false;
                foreach (var group in first) any |= group.Samples.Count != 0;
                if (any) Thread.Sleep(SampleDelayMs);
                var second = Capture(names, processLimit, desktop);
                var capacity = StableMachineCapacity(initialCapacity, GetActiveProcessorCount(AllProcessorGroups));
                if (capacity == 0)
                {
                    output.AppendLine("CpuSample=unavailable_machine_processor_capacity");
                    return;
                }
                output.AppendLine("CpuSampleScope=machine_logical_processor_normalized;LogicalProcessors=" + capacity.ToString(CultureInfo.InvariantCulture));
                output.AppendLine("GGmanWebViewCpuScope=host_descendants_snapshot");
                var lobby = new LobbyCpu();
                for (var i = 0; i < first.Length; i++)
                {
                    var a = first[i]; var b = second[i];
                    var matched = 0; double total = 0;
                    double shortest = double.MaxValue, longest = 0;
                    var window = new MeasurementWindow();
                    foreach (var pair in a.Samples)
                    {
                        var prior = pair.Value;
                        if (!b.Samples.TryGetValue(pair.Key, out var later) || prior.Start != later.Start) continue;
                        var elapsed = (later.Tick - prior.Tick) * 1000.0 / Stopwatch.Frequency;
                        var percent = Calculate(prior.CpuMs, later.CpuMs, elapsed, capacity);
                        if (!percent.HasValue) continue;
                        total += percent.Value;
                        window.Include(prior.Tick, later.Tick);
                        if (i < names.Length) lobby.Observe(prior, later, elapsed, percent.Value);
                        shortest = Math.Min(shortest, elapsed);
                        longest = Math.Max(longest, elapsed);
                        matched++;
                    }
                    var complete = a.Complete && b.Complete && matched == a.Detected && matched == b.Detected;
                    // Per-process samples can have slightly different intervals. Do not publish a physically
                    // inconsistent group total as if it were a machine-wide measurement.
                    var groupPercent = window.Aligned ? AggregatePercent(total, shortest, longest) : null;
                    var consistent = matched == 0 || groupPercent.HasValue;
                    output.Append("CpuGroup=").Append(a.Name).Append(";Before=").Append(a.Detected.ToString(CultureInfo.InvariantCulture))
                        .Append(";After=").Append(b.Detected.ToString(CultureInfo.InvariantCulture))
                        .Append(";Matched=").Append(matched.ToString(CultureInfo.InvariantCulture))
                        .Append(";State=").Append(!consistent ? "inconsistent" : complete ? (matched == 0 ? "not_running" : "complete") : "partial")
                        .Append(";IntervalMinMs=").Append(matched == 0 ? "unknown" : shortest.ToString("F0", CultureInfo.InvariantCulture))
                        .Append(";IntervalMaxMs=").Append(matched == 0 ? "unknown" : longest.ToString("F0", CultureInfo.InvariantCulture));
                    AppendUsage(output, groupPercent, complete);
                    if (i < names.Length && complete && consistent) lobby.VerifiedGroups++;
                }
                lobby.AppendTo(output, names.Length);
            }
            catch (Exception error) { output.AppendLine("CpuSample=unavailable_" + error.GetType().Name); }
        }

        private static void AppendUsage(StringBuilder output, double? matchedPercent, bool complete)
        {
            var measured = matchedPercent?.ToString("F2", CultureInfo.InvariantCulture);
            output.Append(";MachineCpuPercent=").Append(complete ? measured ?? "unknown" : "unknown");
            if (!complete && measured != null) output.Append(";MatchedMachineCpuPercent=").Append(measured);
            output.AppendLine();
        }

        private static Group[] Capture(string[] names, int limit, int? desktop)
        {
            var result = new Group[names.Length + 2];
            for (var i = 0; i < names.Length; i++)
            {
                var group = result[i] = new Group { Name = names[i] };
                Process[] processes = null;
                try
                {
                    processes = Process.GetProcessesByName(group.Name);
                    var scoped = LeagueClientDiagnosticEvidence.SelectDesktopProcesses(processes, desktop,
                        LeagueClientDiagnosticEvidence.ReadProcessSession, out var scopeComplete);
                    group.Detected = scoped.Count;
                    var attempted = 0;
                    foreach (var process in scoped)
                    {
                        if (attempted++ >= limit) break;
                        try
                        {
                            AddSample(group, process);
                        }
                        catch (Exception) { }
                    }
                    group.Complete = scopeComplete && group.Samples.Count == group.Detected;
                }
                catch (Exception) { group.Complete = false; }
                finally { if (processes != null) foreach (var process in processes) process.Dispose(); }
            }
            result[names.Length] = CaptureHost();
            result[names.Length + 1] = CaptureWebView(limit);
            return result;
        }

        private static void AddSample(Group group, Process process)
        {
            var sample = new Sample { Id = process.Id, Start = process.StartTime.ToUniversalTime().Ticks,
                CpuMs = process.TotalProcessorTime.TotalMilliseconds, Tick = Stopwatch.GetTimestamp() };
            if (!process.HasExited) group.Samples[sample.Id] = sample;
        }

        private static Group CaptureHost()
        {
            var group = new Group { Name = "GGmanHost", Detected = 1 };
            try
            {
                using (var host = Process.GetCurrentProcess()) AddSample(group, host);
                group.Complete = group.Samples.Count == 1;
            }
            catch (Exception) { group.Complete = false; }
            return group;
        }

        private static Group CaptureWebView(int limit)
        {
            var group = new Group { Name = "GGmanWebView" };
            try
            {
                using (var host = Process.GetCurrentProcess())
                {
                    var hostStart = host.StartTime.ToUniversalTime();
                    var ids = DiagnosticsProcessTree.GetHostWebViewIds(host.Id);
                    group.Detected = ids.Count;
                    var attempted = 0;
                    foreach (var id in ids)
                    {
                        if (attempted++ >= limit) break;
                        try
                        {
                            using (var process = Process.GetProcessById(id))
                                if (DiagnosticsProcessTree.IsHostWebView(process, hostStart)) AddSample(group, process);
                        }
                        catch (Exception) { }
                    }
                    group.Complete = group.Samples.Count == group.Detected;
                }
            }
            catch (Exception) { group.Complete = false; }
            return group;
        }

        internal static double? Calculate(double before, double after, double elapsedMs, int processors)
        {
            if (processors <= 0 || elapsedMs < 100 || elapsedMs > 10000 || before < 0 || after < before ||
                double.IsNaN(before) || double.IsNaN(after) || double.IsNaN(elapsedMs)) return null;
            var percent = (after - before) / elapsedMs / processors * 100.0;
            // A small scheduling/readout tolerance; larger inconsistent observations are unknown.
            if (double.IsInfinity(percent) || double.IsNaN(percent) || percent < 0 || percent > 105) return null;
            // Do not clamp each process before summing; that can hide an impossible group total.
            return percent;
        }

        private static double? AggregatePercent(double total, double shortest, double longest) =>
            total >= 0 && total <= 105 && longest - shortest <= 100 ? (double?)Math.Min(100, total) : null;

        internal static void ValidateForSmokeTest()
        {
            if (StableMachineCapacity(128, 128) != 128 ||
                StableMachineCapacity(64, 128) != 0 ||
                StableMachineCapacity(0, 0) != 0 ||
                StableMachineCapacity(uint.MaxValue, uint.MaxValue) != 0 ||
                Calculate(0, 500, 500, StableMachineCapacity(128, 128)) != 0.78125 ||
                Calculate(100, 600, 500, 4) != 25 ||
                Calculate(100, 100, 500, 4) != 0 ||
                Calculate(600, 100, 500, 4).HasValue ||
                Calculate(100, 600, 0, 4).HasValue ||
                Calculate(100, 600, 500, 0).HasValue ||
                Calculate(0, 5000, 500, 4).HasValue ||
                Calculate(double.PositiveInfinity, double.PositiveInfinity, 500, 4).HasValue ||
                Calculate(100, 200, double.PositiveInfinity, 4).HasValue ||
                AggregatePercent(Calculate(0, 2080, 500, 4).Value + Calculate(0, 40, 500, 4).Value, 500, 500).HasValue ||
                AggregatePercent(Calculate(0, 2080, 500, 4).Value, 500, 500) != 100 ||
                AggregatePercent(75, 500, 601).HasValue || AggregatePercent(0, 500, 500) != 0)
                throw new InvalidOperationException("League client CPU sample normalization failed.");
            var output = new StringBuilder();
            AppendUsage(output, 12.5, false);
            if (output.ToString().Trim() != ";MachineCpuPercent=unknown;MatchedMachineCpuPercent=12.50")
                throw new InvalidOperationException("Partial CPU coverage was reported as a complete group total.");
            output.Clear();
            AppendUsage(output, 0, true);
            if (output.ToString().Trim() != ";MachineCpuPercent=0.00")
                throw new InvalidOperationException("Known zero CPU usage was not preserved.");

            string RenderLobby(LobbyCpu lobby)
            {
                output.Clear();
                lobby.AppendTo(output, 3);
                return output.ToString().Trim();
            }
            var synthetic = new LobbyCpu { VerifiedGroups = 3 };
            if (RenderLobby(synthetic) != "LeagueLobbyCpuApproxMachinePercent=unknown;State=not_running;VerifiedGroups=3/3")
                throw new InvalidOperationException("No running lobby process must not look like measured zero.");
            var start = Stopwatch.Frequency;
            var end = start + Stopwatch.Frequency / 2;
            synthetic.Observe(new Sample { Id = 1, Tick = start }, new Sample { Id = 1, Tick = end }, 500, 12.5);
            synthetic.Observe(new Sample { Id = 2, Tick = start }, new Sample { Id = 2, Tick = end }, 500, 0);
            if (RenderLobby(synthetic) != "LeagueLobbyCpuApproxMachinePercent=12.50;State=complete;VerifiedGroups=3/3")
                throw new InvalidOperationException("Complete lobby CPU observations lost their aggregate.");
            synthetic.VerifiedGroups = 2;
            if (RenderLobby(synthetic) != "LeagueLobbyCpuApproxMachinePercent=unknown;State=partial;VerifiedGroups=2/3")
                throw new InvalidOperationException("An incomplete lobby must not publish an aggregate.");
            synthetic.VerifiedGroups = 3;
            synthetic.Observe(new Sample { Id = 2, Tick = start }, new Sample { Id = 2, Tick = end }, 500, 0);
            if (!RenderLobby(synthetic).Contains("unknown;State=inconsistent"))
                throw new InvalidOperationException("A duplicate process was counted across lobby groups.");
            var staggered = new LobbyCpu { VerifiedGroups = 3 };
            staggered.Observe(new Sample { Id = 1, Tick = start }, new Sample { Id = 1, Tick = end }, 500, 12.5);
            var shift = Stopwatch.Frequency / 4;
            var groupWindow = new MeasurementWindow();
            groupWindow.Include(start, end);
            groupWindow.Include(start + Stopwatch.Frequency / 20, end + Stopwatch.Frequency / 20);
            if (!groupWindow.Aligned)
                throw new InvalidOperationException("Near-aligned process measurements must retain their CPU group estimate.");
            groupWindow.Include(start + shift, end + shift);
            if (groupWindow.Aligned)
                throw new InvalidOperationException("Equal durations alone must not certify a staggered process group.");
            staggered.Observe(new Sample { Id = 2, Tick = start + shift }, new Sample { Id = 2, Tick = end + shift }, 500, 5);
            if (!RenderLobby(staggered).Contains("unknown;State=inconsistent"))
                throw new InvalidOperationException("Staggered measurements must not look like one lobby CPU observation.");
        }
    }
}
