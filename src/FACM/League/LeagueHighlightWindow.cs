using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace FACM.League
{
    internal sealed class LeagueHighlightWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr first, IntPtr second,
            uint flags, uint milliseconds, out IntPtr result);

        private readonly IntPtr _window;
        private readonly int _pid;
        private readonly DateTime _start;

        private LeagueHighlightWindow(IntPtr window, int pid, DateTime start) { _window = window; _pid = pid; _start = start; }

        internal string WorkerScope => string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", _window.ToInt64(), _pid, _start.Ticks);

        internal static LeagueHighlightWindow ParseWorkerScope(string[] args)
        {
            if (args.Length != 4 || !long.TryParse(args[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var handle) ||
                handle == 0 || IntPtr.Size == 4 && (handle < int.MinValue || handle > int.MaxValue) ||
                !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid <= 0 ||
                !long.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || ticks <= 0 || ticks > DateTime.MaxValue.Ticks)
                return null;
            return new LeagueHighlightWindow(new IntPtr(handle), pid, new DateTime(ticks, DateTimeKind.Utc));
        }

        internal static LeagueHighlightWindow FindUnique()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            var processes = Process.GetProcessesByName("League of Legends");
            try { return processes.Length == 1 ? FromProcess(processes[0], processes[0].MainWindowHandle) : null; }
            catch (InvalidOperationException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
            finally { foreach (var process in processes) process.Dispose(); }
        }

        internal static LeagueHighlightWindow FindForeground()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            try
            {
                var handle = GetForegroundWindow();
                if (handle == IntPtr.Zero || GetWindowThreadProcessId(handle, out var pid) == 0 || pid == 0 || IsIconic(handle)) return null;
                using (var process = Process.GetProcessById((int)pid))
                    return FromProcess(process, handle);
            }
            catch (InvalidOperationException) { return null; }
            catch (ArgumentException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        private static LeagueHighlightWindow FromProcess(Process process, IntPtr handle)
        {
            if (handle == IntPtr.Zero || !LeagueRespawnOverlayVisibility.IsGameProcess(process.ProcessName) || process.MainWindowHandle != handle ||
                !string.Equals(Path.GetFileName(process.MainModule?.FileName), "League of Legends.exe", StringComparison.OrdinalIgnoreCase)) return null;
            return new LeagueHighlightWindow(handle, process.Id, process.StartTime.ToUniversalTime());
        }

        internal bool Current()
        {
            var foreground = FindForeground();
            return foreground != null && foreground._window == _window && foreground._pid == _pid && foreground._start == _start;
        }

        internal bool Exists() => GetWindowThreadProcessId(_window, out var pid) != 0 && pid == (uint)_pid;

        internal Bitmap ReadFrame(int maxWidth, int maxHeight)
        {
            if (!Current() || SendMessageTimeout(_window, 0, IntPtr.Zero, IntPtr.Zero, 0x22, 300, out _) == IntPtr.Zero ||
                !Current() || !GetClientRect(_window, out var rect)) return null;
            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            if (width < 320 || height < 200 || (long)width * height > 8500000) return null;
            using (var source = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            {
                using (var graphics = Graphics.FromImage(source))
                {
                    // Capture requests only the verified target client area, with no desktop fallback.
                    var dc = graphics.GetHdc();
                    try { if (!PrintWindow(_window, dc, 3)) return null; }
                    finally { graphics.ReleaseHdc(dc); }
                }
                if (!Current() || !GetClientRect(_window, out var after) || after.Right - after.Left != width ||
                    after.Bottom - after.Top != height || !HasContent(source)) return null;
                var scale = Math.Min(1, Math.Min((double)maxWidth / width, (double)maxHeight / height));
                var output = new Bitmap((int)(width * scale), (int)(height * scale), PixelFormat.Format24bppRgb);
                try
                {
                    using (var graphics = Graphics.FromImage(output))
                    {
                        graphics.InterpolationMode = InterpolationMode.Bilinear;
                        graphics.DrawImage(source, 0, 0, output.Width, output.Height);
                    }
                    return output;
                }
                catch { output.Dispose(); throw; }
            }
        }

        private static bool HasContent(Bitmap frame)
        {
            var center = frame.GetPixel(frame.Width / 2, frame.Height / 2).ToArgb();
            for (var x = 1; x < 8; x++)
                for (var y = 1; y < 8; y++)
                    if (frame.GetPixel(frame.Width * x / 8, frame.Height * y / 8).ToArgb() != center) return true;
            return false;
        }
    }
}
