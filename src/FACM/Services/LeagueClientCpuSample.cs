using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace FACM.Services
{
    // One short, explicit-export-only sample. CPU percent is normalized to machine logical processors.
    internal static class LeagueClientCpuSample
    {
        private const int SampleDelayMs = 500;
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

        internal static void Append(StringBuilder output, string[] names, int processLimit)
        {
            try
            {
                var first = Capture(names, processLimit);
                var any = false;
                foreach (var group in first) any |= group.Samples.Count != 0;
                if (any) Thread.Sleep(SampleDelayMs);
                var second = Capture(names, processLimit);
                var capacity = Math.Max(1, Environment.ProcessorCount);
                output.AppendLine("CpuSampleScope=machine_logical_processor_normalized;LogicalProcessors=" + capacity.ToString(CultureInfo.InvariantCulture));
                for (var i = 0; i < first.Length; i++)
                {
                    var a = first[i]; var b = second[i];
                    var matched = 0; double total = 0;
                    foreach (var pair in a.Samples)
                    {
                        var prior = pair.Value;
                        if (!b.Samples.TryGetValue(pair.Key, out var later) || prior.Start != later.Start) continue;
                        var elapsed = (later.Tick - prior.Tick) * 1000.0 / Stopwatch.Frequency;
                        var percent = Calculate(prior.CpuMs, later.CpuMs, elapsed, capacity);
                        if (!percent.HasValue) continue;
                        total += percent.Value;
                        matched++;
                    }
                    var complete = a.Complete && b.Complete && matched == a.Detected && matched == b.Detected;
                    output.Append("CpuGroup=").Append(a.Name).Append(";Before=").Append(a.Detected.ToString(CultureInfo.InvariantCulture))
                        .Append(";After=").Append(b.Detected.ToString(CultureInfo.InvariantCulture))
                        .Append(";Matched=").Append(matched.ToString(CultureInfo.InvariantCulture))
                        .Append(";State=").Append(complete ? (matched == 0 ? "not_running" : "complete") : "partial")
                        .Append(";MachineCpuPercent=").AppendLine(matched == 0 ? "unknown" : total.ToString("F2", CultureInfo.InvariantCulture));
                }
            }
            catch (Exception error) { output.AppendLine("CpuSample=unavailable_" + error.GetType().Name); }
        }

        private static Group[] Capture(string[] names, int limit)
        {
            var result = new Group[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                var group = result[i] = new Group { Name = names[i] };
                Process[] processes = null;
                try
                {
                    processes = Process.GetProcessesByName(group.Name);
                    group.Detected = processes.Length;
                    foreach (var process in processes)
                    {
                        if (group.Samples.Count >= limit) break;
                        try
                        {
                            var sample = new Sample { Id = process.Id, Start = process.StartTime.ToUniversalTime().Ticks,
                                CpuMs = process.TotalProcessorTime.TotalMilliseconds, Tick = Stopwatch.GetTimestamp() };
                            if (!process.HasExited) group.Samples[sample.Id] = sample;
                        }
                        catch (Exception) { }
                    }
                    group.Complete = group.Samples.Count == group.Detected;
                }
                catch (Exception) { group.Complete = false; }
                finally { if (processes != null) foreach (var process in processes) process.Dispose(); }
            }
            return result;
        }

        internal static double? Calculate(double before, double after, double elapsedMs, int processors)
        {
            if (processors <= 0 || elapsedMs < 100 || elapsedMs > 10000 || before < 0 || after < before ||
                double.IsNaN(before) || double.IsNaN(after) || double.IsNaN(elapsedMs)) return null;
            var percent = (after - before) / elapsedMs / processors * 100.0;
            // A small scheduling/readout tolerance; larger inconsistent observations are unknown.
            if (double.IsInfinity(percent) || percent > 105) return null;
            return Math.Min(100, percent);
        }

        internal static void ValidateForSmokeTest()
        {
            if (Calculate(100, 600, 500, 4) != 25 ||
                Calculate(100, 100, 500, 4) != 0 ||
                Calculate(600, 100, 500, 4).HasValue ||
                Calculate(100, 600, 0, 4).HasValue ||
                Calculate(100, 600, 500, 0).HasValue ||
                Calculate(0, 5000, 500, 4).HasValue)
                throw new InvalidOperationException("League client CPU sample normalization failed.");
        }
    }
}
