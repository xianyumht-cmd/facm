using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;

namespace FACM.League
{
    internal enum LeagueHighlightFrameRequest : byte { Picture = 1, Clip = 2, Both = 3 }

    internal sealed class LeagueHighlightFrame
    {
        internal int Width, Height;
        internal byte[] Png, Jpeg;
    }

    // PrintWindow is synchronous and can block in the target. Keep it in an owned, killable helper.
    internal sealed class LeagueHighlightWorker : IDisposable
    {
        internal const string Argument = "--league-highlight-worker";
        private const int Hello = 0x3148464c;
        private const int MaxPng = 8 * 1024 * 1024;
        private const int MaxJpeg = 1024 * 1024;
        private readonly StreamWriter _commands;
        private readonly Stream _packets;
        private Process _process;

        private LeagueHighlightWorker(Process process)
        {
            _process = process;
            _commands = process.StandardInput;
            _packets = process.StandardOutput.BaseStream;
        }

        internal static Task<LeagueHighlightWorker> StartAsync(LeagueHighlightWindow window, CancellationToken token) =>
            StartAsync(window.WorkerScope, token);

        private static async Task<LeagueHighlightWorker> StartAsync(string scope, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var executable = typeof(LeagueHighlightWorker).Assembly.Location;
            Process process = null;
            LeagueHighlightWorker worker = null;
            try
            {
                process = Process.Start(new ProcessStartInfo(executable, Argument + " " + scope)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    WorkingDirectory = Path.GetDirectoryName(executable)
                });
                if (process == null || !ChildProcessJob.TryAssign(process)) return null;
                worker = new LeagueHighlightWorker(process);
                process = null;
                if (!await worker.AwaitAsync(ReadHelloAsync(worker._packets), 2000, token).ConfigureAwait(false)) return null;
                var ready = worker;
                worker = null;
                return ready;
            }
            catch (Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (IOException) { return null; }
            finally { worker?.Dispose(); StopProcess(process); }
        }

        internal (long? CpuMs, long? PeakWorkingSetBytes) ReadResourceSample()
        {
            var process = _process;
            if (process == null) return (null, null);
            long? cpu = null, peak = null;
            try { cpu = Math.Max(0L, (long)process.TotalProcessorTime.TotalMilliseconds); }
            catch (Exception error) when (error is InvalidOperationException || error is Win32Exception) { }
            try { process.Refresh(); if (process.PeakWorkingSet64 > 0) peak = process.PeakWorkingSet64; }
            catch (Exception error) when (error is InvalidOperationException || error is Win32Exception) { }
            return (cpu, peak);
        }

        internal async Task<LeagueHighlightFrame> ReadFrameAsync(LeagueHighlightFrameRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_process == null) return null;
            return await AwaitAsync(RequestAsync(request), 750, token).ConfigureAwait(false);
        }

        private async Task<LeagueHighlightFrame> RequestAsync(LeagueHighlightFrameRequest request)
        {
            await _commands.WriteAsync((char)('0' + (int)request)).ConfigureAwait(false);
            await _commands.FlushAsync().ConfigureAwait(false);
            return await ReadPacketAsync(_packets, request).ConfigureAwait(false);
        }

        private async Task<T> AwaitAsync<T>(Task<T> pending, int milliseconds, CancellationToken token)
        {
            try
            {
                return await AwaitDeadlineAsync(pending, milliseconds, token, Dispose).ConfigureAwait(false);
            }
            catch (IOException) { Dispose(); return default(T); }
            catch (ObjectDisposedException) { return default(T); }
        }

        internal static async Task<T> AwaitDeadlineAsync<T>(Task<T> pending, int milliseconds, CancellationToken token, Action retire)
        {
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                if (await Task.WhenAny(pending, Task.Delay(milliseconds, timer.Token)).ConfigureAwait(false) == pending && !token.IsCancellationRequested)
                {
                    timer.Cancel();
                    var result = await pending.ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return result;
                }
                _ = pending.ContinueWith(fault => { var error = fault.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                retire();
                token.ThrowIfCancellationRequested();
                return default(T);
            }
        }

        private static async Task<bool> ReadHelloAsync(Stream input)
        {
            var bytes = await ReadExactlyAsync(input, 4).ConfigureAwait(false);
            return bytes != null && BitConverter.ToInt32(bytes, 0) == Hello;
        }

        internal static async Task<LeagueHighlightFrame> ReadPacketAsync(Stream input, LeagueHighlightFrameRequest request)
        {
            var header = await ReadExactlyAsync(input, 16).ConfigureAwait(false);
            if (header == null) return null;
            var width = BitConverter.ToInt32(header, 0);
            var height = BitConverter.ToInt32(header, 4);
            var pngLength = BitConverter.ToInt32(header, 8);
            var jpegLength = BitConverter.ToInt32(header, 12);
            var pictureOnly = request == LeagueHighlightFrameRequest.Picture;
            if (width <= 0 || width > (pictureOnly ? 1920 : 960) || height <= 0 || height > (pictureOnly ? 1080 : 540) ||
                !ValidMediaLengths(request, pngLength, jpegLength)) return null;
            var png = pngLength == 0 ? null : await ReadExactlyAsync(input, pngLength).ConfigureAwait(false);
            var jpeg = jpegLength == 0 ? null : await ReadExactlyAsync(input, jpegLength).ConfigureAwait(false);
            if (pngLength != 0 && (png == null || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4e || png[3] != 0x47) ||
                jpegLength != 0 && (jpeg == null || jpeg[0] != 0xff || jpeg[1] != 0xd8 || jpeg[jpeg.Length - 2] != 0xff || jpeg[jpeg.Length - 1] != 0xd9)) return null;
            return new LeagueHighlightFrame { Width = width, Height = height, Png = png, Jpeg = jpeg };
        }

        private static bool ValidMediaLengths(LeagueHighlightFrameRequest request, int png, int jpeg)
        {
            var validPng = png >= 8 && png <= MaxPng;
            var validJpeg = jpeg >= 4 && jpeg <= MaxJpeg;
            if (request == LeagueHighlightFrameRequest.Picture) return validPng && jpeg == 0;
            if (request == LeagueHighlightFrameRequest.Clip) return png == 0 && validJpeg;
            return request == LeagueHighlightFrameRequest.Both &&
                (validPng && (jpeg == 0 || validJpeg) || png == 0 && validJpeg);
        }

        private static async Task<byte[]> ReadExactlyAsync(Stream input, int size)
        {
            var buffer = new byte[size];
            var offset = 0;
            while (offset < size)
            {
                var read = await input.ReadAsync(buffer, offset, size - offset).ConfigureAwait(false);
                if (read == 0) return null;
                offset += read;
            }
            return buffer;
        }

        internal static int Run(string[] args)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || !Console.IsInputRedirected || !Console.IsOutputRedirected) return 2;
            var window = LeagueHighlightWindow.ParseWorkerScope(args);
            if (window == null) return 2;
            try
            {
                using (var input = new StreamReader(Console.OpenStandardInput(), Console.InputEncoding, true))
                using (var output = new BinaryWriter(Console.OpenStandardOutput()))
                {
                    output.Write(Hello);
                    output.Flush();
                    // One worker serves at most the first frame and 17 clip frames.
                    for (var index = 0; index < 18; index++)
                    {
                        var encoded = input.Read();
                        if (encoded == -1) return 0;
                        var command = encoded - '0';
                        if (command < (byte)LeagueHighlightFrameRequest.Picture || command > (byte)LeagueHighlightFrameRequest.Both) return 2;
                        var request = (LeagueHighlightFrameRequest)command;
                        if (!WriteFrame(output, window, request)) return 0;
                    }
                }
                return 0;
            }
            catch (IOException) { return 2; }
            catch (ExternalException) { return 2; }
        }

        internal static async Task<bool> VerifyTransportOnWindowsAsync()
        {
            // Valid command arguments with an identity that cannot be a real foreground game.
            using (var worker = await StartAsync("1 1 1", CancellationToken.None).ConfigureAwait(false))
            {
                if (worker == null) return false;
                var frame = await worker.ReadFrameAsync(LeagueHighlightFrameRequest.Picture, CancellationToken.None).ConfigureAwait(false);
                if (frame != null || worker._process == null || !worker._process.WaitForExit(2000) || worker._process.ExitCode != 0) return false;
            }
            using (var worker = await StartAsync("1 1 1", CancellationToken.None).ConfigureAwait(false))
            {
                if (worker == null) return false;
                using (var observer = Process.GetProcessById(worker._process.Id))
                {
                    // Open a separate handle before the owner's timeout closes its own.
                    if (observer.Handle == IntPtr.Zero) return false;
                    var missing = await worker.AwaitAsync(ReadPacketAsync(worker._packets, LeagueHighlightFrameRequest.Picture),
                        30, CancellationToken.None).ConfigureAwait(false);
                    return missing == null && worker._process == null && observer.WaitForExit(2000);
                }
            }
        }

        private static bool WriteFrame(BinaryWriter output, LeagueHighlightWindow window, LeagueHighlightFrameRequest request)
        {
            var pictureOnly = request == LeagueHighlightFrameRequest.Picture;
            using (var frame = window.ReadFrame(pictureOnly ? 1920 : 960, pictureOnly ? 1080 : 540))
            {
                if (frame == null) return false;
                var png = request == LeagueHighlightFrameRequest.Clip ? Array.Empty<byte>() : TryEncode(frame, ImageFormat.Png, MaxPng);
                var jpeg = pictureOnly ? Array.Empty<byte>() : TryEncode(frame, ImageFormat.Jpeg, MaxJpeg);
                if (!ValidMediaLengths(request, png.Length, jpeg.Length) || !window.Current()) return false;
                output.Write(frame.Width);
                output.Write(frame.Height);
                output.Write(png.Length);
                output.Write(jpeg.Length);
                output.Write(png);
                output.Write(jpeg);
                output.Flush();
                return true;
            }
        }

        private static byte[] TryEncode(Bitmap frame, ImageFormat format, int limit)
        {
            try
            {
                using (var output = new MemoryStream())
                {
                    frame.Save(output, format);
                    return output.Length <= limit ? output.ToArray() : Array.Empty<byte>();
                }
            }
            catch (Exception error) when (error is ExternalException || error is ArgumentException ||
                error is InvalidOperationException || error is IOException)
            { return Array.Empty<byte>(); }
        }

        public void Dispose()
        {
            var process = Interlocked.Exchange(ref _process, null);
            if (process == null) return;
            StopProcess(process);
            var commandPipe = _commands.BaseStream;
            try { _commands.Dispose(); }
            catch (IOException) { commandPipe?.Dispose(); }
            catch (InvalidOperationException) { commandPipe?.Dispose(); }
            finally { _packets.Dispose(); }
        }

        private static void StopProcess(Process process)
        {
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            finally { process.Dispose(); }
        }
    }
}
