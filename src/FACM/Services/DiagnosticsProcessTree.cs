using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace FACM.Services
{
    internal static class DiagnosticsProcessTree
    {
        private sealed class Entry
        {
            internal int Id;
            internal int Parent;
            internal string Name;
        }

        internal static List<int> GetHostWebViewIds(int hostId) => SelectWebViewDescendants(hostId, ReadSnapshot());

        internal static bool IsHostWebView(Process process, DateTime hostStart) =>
            string.Equals(process.ProcessName, "msedgewebview2", StringComparison.OrdinalIgnoreCase) &&
            process.StartTime.ToUniversalTime() >= hostStart && !process.HasExited;

        internal static void AppendWebViewMetrics(StringBuilder builder)
        {
            try
            {
                using (var host = Process.GetCurrentProcess())
                {
                    var ids = GetHostWebViewIds(host.Id);
                    long working = 0, peak = 0, privateBytes = 0, threads = 0, handles = 0, cpuMs = 0;
                    int sampled = 0;
                    var hostStart = host.StartTime.ToUniversalTime();
                    var attempted = 0;
                    foreach (var id in ids)
                    {
                        if (attempted++ >= 64) break;
                        try
                        {
                            using (var process = Process.GetProcessById(id))
                            {
                                if (!IsHostWebView(process, hostStart)) continue;
                                var ws = process.WorkingSet64;
                                var peakWs = process.PeakWorkingSet64;
                                var priv = process.PrivateMemorySize64;
                                var count = process.Threads.Count;
                                var handleCount = process.HandleCount;
                                var totalCpu = (long)process.TotalProcessorTime.TotalMilliseconds;
                                if (process.HasExited) continue;
                                working += ws;
                                peak += peakWs;
                                privateBytes += priv;
                                threads += count;
                                handles += handleCount;
                                cpuMs += totalCpu;
                                sampled++;
                            }
                        }
                        catch (Exception) { }
                    }
                    AppendSnapshot(builder, ids.Count, sampled, ("WorkingSetSumBytes", working),
                        ("PrivateMemorySumBytes", privateBytes), ("ThreadSum", threads), ("HandleSum", handles),
                        ("IndividualPeakWorkingSetSumBytes", peak), ("TotalCpuSumMs", cpuMs));
                }
            }
            catch (Exception error)
            {
                builder.Append("WebViewMetricsState=unavailable_").AppendLine(error.GetType().Name);
            }
        }

        private static void AppendSnapshot(StringBuilder builder, int found, int sampled, params (string Name, long Sum)[] metrics)
        {
            var complete = found == sampled;
            builder.AppendLine("WebViewMetricsScope=host_descendants_snapshot");
            builder.Append("WebViewProcessCount=").AppendLine(found.ToString(CultureInfo.InvariantCulture));
            builder.Append("WebViewSampledCount=").AppendLine(sampled.ToString(CultureInfo.InvariantCulture));
            foreach (var (name, sum) in metrics)
            {
                var value = sum.ToString(CultureInfo.InvariantCulture);
                builder.Append("WebView").Append(name).Append('=').AppendLine(complete ? value : "unknown");
                if (!complete && sampled > 0)
                    builder.Append("WebViewSampled").Append(name).Append('=').AppendLine(value);
            }
            builder.Append("WebViewMetricsState=").AppendLine(complete ? "complete_snapshot" : "partial_snapshot");
        }

        private static List<int> SelectWebViewDescendants(int root, List<Entry> entries)
        {
            var children = new Dictionary<int, List<Entry>>();
            var unique = new HashSet<int>();
            foreach (var entry in entries)
            {
                if (entry.Id <= 0) continue;
                if (!unique.Add(entry.Id)) throw new InvalidOperationException("Process snapshot contains duplicate identity.");
                if (!children.TryGetValue(entry.Parent, out var list))
                    children.Add(entry.Parent, list = new List<Entry>());
                list.Add(entry);
            }
            // An enumerated tree that does not contain our still-running host
            // cannot establish a verified empty WebView process group.
            if (!unique.Contains(root)) throw new InvalidOperationException("Host missing from process snapshot.");
            var visited = new HashSet<int> { root };
            var pending = new Queue<int>();
            var result = new List<int>();
            pending.Enqueue(root);
            while (pending.Count != 0)
            {
                if (!children.TryGetValue(pending.Dequeue(), out var list)) continue;
                foreach (var child in list)
                {
                    if (!visited.Add(child.Id)) continue;
                    pending.Enqueue(child.Id);
                    if (string.Equals(child.Name, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase))
                        result.Add(child.Id);
                }
            }
            return result;
        }

        private static List<Entry> ReadSnapshot()
        {
            var snapshot = CreateToolhelp32Snapshot(2, 0);
            if (snapshot == new IntPtr(-1)) throw new InvalidOperationException("Process snapshot unavailable.");
            try
            {
                var result = new List<Entry>();
                var item = new ProcessEntry { Size = (uint)Marshal.SizeOf(typeof(ProcessEntry)) };
                if (!Process32First(snapshot, ref item)) throw new InvalidOperationException("Process snapshot empty.");
                do
                {
                    result.Add(new Entry { Id = (int)item.ProcessId, Parent = (int)item.ParentId, Name = item.Executable });
                    if (result.Count > 32768) throw new InvalidOperationException("Process snapshot limit exceeded.");
                    item.Size = (uint)Marshal.SizeOf(typeof(ProcessEntry));
                } while (Process32Next(snapshot, ref item));
                if (Marshal.GetLastWin32Error() != 18) throw new InvalidOperationException("Process snapshot incomplete.");
                return result;
            }
            finally { CloseHandle(snapshot); }
        }

        internal static void ValidateForSmokeTest()
        {
            var output = new StringBuilder();
            AppendSnapshot(output, 3, 1, ("PrivateMemorySumBytes", 42L), ("ThreadSum", 0L));
            var partial = output.ToString();
            if (!partial.Contains("WebViewMetricsState=partial_snapshot") ||
                !partial.Contains("WebViewPrivateMemorySumBytes=unknown") ||
                !partial.Contains("WebViewSampledPrivateMemorySumBytes=42") ||
                !partial.Contains("WebViewThreadSum=unknown") || !partial.Contains("WebViewSampledThreadSum=0"))
                throw new InvalidOperationException("Partial browser process metrics passed as complete totals.");
            output.Clear();
            AppendSnapshot(output, 3, 0, ("PrivateMemorySumBytes", 0L));
            if (!output.ToString().Contains("WebViewPrivateMemorySumBytes=unknown") ||
                output.ToString().Contains("WebViewSampledPrivateMemorySumBytes="))
                throw new InvalidOperationException("An unreadable browser group reported a zero sample.");
            output.Clear();
            AppendSnapshot(output, 0, 0, ("PrivateMemorySumBytes", 0L));
            if (!output.ToString().Contains("WebViewMetricsState=complete_snapshot") ||
                !output.ToString().Contains("WebViewPrivateMemorySumBytes=0"))
                throw new InvalidOperationException("A confirmed empty browser group lost its verified zero.");
            output.Clear();
            AppendSnapshot(output, 3, 3, ("PrivateMemorySumBytes", 100L));
            if (!output.ToString().Contains("WebViewPrivateMemorySumBytes=100") ||
                output.ToString().Contains("WebViewSampledPrivateMemorySumBytes="))
                throw new InvalidOperationException("Complete browser totals changed format or appeared twice.");

            var ids = SelectWebViewDescendants(1, new List<Entry>
            {
                new Entry { Id = 3, Parent = 2, Name = "msedgewebview2.exe" },
                new Entry { Id = 2, Parent = 1, Name = "msedgewebview2.exe" },
                new Entry { Id = 5, Parent = 4, Name = "msedgewebview2.exe" },
                new Entry { Id = 6, Parent = 1, Name = "other.exe" },
                new Entry { Id = 1, Parent = 0, Name = "host.exe" }
            });
            if (ids.Count != 2 || !ids.Contains(2) || !ids.Contains(3))
                throw new InvalidOperationException("Diagnostic browser scope included unrelated processes.");
            var empty = SelectWebViewDescendants(1, new List<Entry>
            {
                new Entry { Id = 1, Parent = 0, Name = "host.exe" },
                new Entry { Id = 3, Parent = 2, Name = "msedgewebview2.exe" }
            });
            if (empty.Count != 0)
                throw new InvalidOperationException("A verified empty host scope must stay empty.");
            try
            {
                SelectWebViewDescendants(1, new List<Entry>
                {
                    new Entry { Id = 2, Parent = 1, Name = "msedgewebview2.exe" }
                });
                throw new InvalidOperationException("A snapshot with no host accepted stale parent links.");
            }
            catch (InvalidOperationException error)
            {
                if (error.Message != "Host missing from process snapshot.") throw;
            }
            var chain = new List<Entry>();
            for (var id = 2048; id >= 2; id--)
                chain.Add(new Entry { Id = id, Parent = id - 1, Name = id == 2048 ? "msedgewebview2.exe" : "other.exe" });
            chain.Add(new Entry { Id = 1, Parent = 2048, Name = "host.exe" });
            var deep = SelectWebViewDescendants(1, chain);
            if (deep.Count != 1 || deep[0] != 2048)
                throw new InvalidOperationException("Diagnostic process traversal lost a reverse-ordered chain or failed to fence a cycle.");
            chain.Add(new Entry { Id = 2048, Parent = 5, Name = "msedgewebview2.exe" });
            try
            {
                SelectWebViewDescendants(1, chain);
                throw new InvalidOperationException("Duplicate process identity accepted.");
            }
            catch (InvalidOperationException error)
            {
                if (error.Message != "Process snapshot contains duplicate identity.") throw;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            internal uint Size, Usage, ProcessId;
            internal UIntPtr DefaultHeapId;
            internal uint ModuleId, Threads, ParentId;
            internal int Priority;
            internal uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Executable;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
        [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
