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
                    builder.AppendLine("WebViewMetricsScope=host_descendants_snapshot");
                    Append(builder, "WebViewProcessCount", ids.Count);
                    Append(builder, "WebViewSampledCount", sampled);
                    Append(builder, "WebViewWorkingSetSumBytes", working);
                    Append(builder, "WebViewPrivateMemorySumBytes", privateBytes);
                    Append(builder, "WebViewThreadSum", threads);
                    Append(builder, "WebViewHandleSum", handles);
                    Append(builder, "WebViewIndividualPeakWorkingSetSumBytes", peak);
                    Append(builder, "WebViewTotalCpuSumMs", cpuMs);
                    builder.Append("WebViewMetricsState=").AppendLine(sampled == ids.Count ? "complete_snapshot" : "partial_snapshot");
                }
            }
            catch (Exception error)
            {
                builder.Append("WebViewMetricsState=unavailable_").AppendLine(error.GetType().Name);
            }
        }

        private static void Append(StringBuilder builder, string key, long value)
        {
            builder.Append(key).Append('=').AppendLine(value.ToString(CultureInfo.InvariantCulture));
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
            var ids = SelectWebViewDescendants(1, new List<Entry>
            {
                new Entry { Id = 3, Parent = 2, Name = "msedgewebview2.exe" },
                new Entry { Id = 2, Parent = 1, Name = "msedgewebview2.exe" },
                new Entry { Id = 5, Parent = 4, Name = "msedgewebview2.exe" },
                new Entry { Id = 6, Parent = 1, Name = "other.exe" }
            });
            if (ids.Count != 2 || !ids.Contains(2) || !ids.Contains(3))
                throw new InvalidOperationException("Diagnostic browser scope included unrelated processes.");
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
