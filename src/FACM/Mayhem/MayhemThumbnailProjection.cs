using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace FACM.Mayhem
{
    // Shared small visual projection for the workbench and runtime companion.
    // The caller retains ownership of a supplied Bitmap until the task settles.
    // No UI object or native image survives the worker except its encoded text.
    internal static class MayhemThumbnailProjection
    {
        private const long MaximumSourcePixels = 4096L * 4096L;
        private const int MaximumBenchBytes = 2 * 1024 * 1024;
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(2, 2);

        internal static Task<string> FromBenchBytesAsync(byte[] bytes, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaximumBenchBytes)
                return Task.FromResult<string>(null);
            return RunAsync(() =>
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var image = Image.FromStream(stream, true, true))
                    return Encode(image, 36, 24576, false);
            }, token);
        }

        internal static Task<string> FromGuideAsync(Bitmap image, bool workbench, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (image == null) return Task.FromResult<string>(null);
            return RunAsync(() => Encode(image, workbench ? 48 : 28, workbench ? 24576 : 22000, workbench), token);
        }

        private static async Task<string> RunAsync(Func<string> project, CancellationToken token)
        {
            await Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    string result;
                    try { result = project(); }
                    catch (ArgumentException) { result = null; }
                    catch (System.Runtime.InteropServices.ExternalException) { result = null; }
                    catch (OutOfMemoryException) { result = null; } // GDI+ may report malformed data this way.
                    token.ThrowIfCancellationRequested();
                    return result;
                }, token).ConfigureAwait(false);
            }
            finally { Gate.Release(); }
        }

        private static bool ValidDimensions(int width, int height)
        {
            return width > 0 && height > 0 && (long)width * height <= MaximumSourcePixels;
        }

        private static string Encode(Image source, int size, int maxBytes, bool highQuality)
        {
            if (!ValidDimensions(source.Width, source.Height)) return null;
            using (var thumb = new Bitmap(size, size))
            using (var output = new MemoryStream())
            {
                using (var graphics = Graphics.FromImage(thumb))
                {
                    if (highQuality) graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, new Rectangle(0, 0, size, size));
                }
                thumb.Save(output, ImageFormat.Png);
                if (output.Length > maxBytes) return null;
                return "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
            }
        }

        internal static void ValidateForSmokeTest()
        {
            ValidateAsync().GetAwaiter().GetResult();
        }

        private static async Task ValidateAsync()
        {
            var token = CancellationToken.None;
            using (var image = new Bitmap(16, 16))
            using (var stream = new MemoryStream())
            {
                image.SetPixel(0, 0, Color.Red);
                image.Save(stream, ImageFormat.Png);
                var png = stream.ToArray();
                RequireSize(await FromBenchBytesAsync(png, token).ConfigureAwait(false), 36, 24576);
                RequireSize(await FromGuideAsync(image, false, token).ConfigureAwait(false), 28, 22000);
                RequireSize(await FromGuideAsync(image, true, token).ConfigureAwait(false), 48, 24576);
                if (image.Width != 16 || image.GetPixel(0, 0) != Color.FromArgb(Color.Red.ToArgb()))
                    throw new InvalidOperationException("Thumbnail projection took caller image ownership.");
                if (await FromBenchBytesAsync(new byte[MaximumBenchBytes + 1], token).ConfigureAwait(false) != null ||
                    await FromBenchBytesAsync(new byte[128], token).ConfigureAwait(false) != null ||
                    ValidDimensions(int.MaxValue, int.MaxValue) || ValidDimensions(0, 1))
                    throw new InvalidOperationException("Invalid thumbnail source accepted.");
                await Gate.WaitAsync(token).ConfigureAwait(false);
                await Gate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    using (var canceled = new CancellationTokenSource())
                    {
                        var waiting = FromGuideAsync(image, true, canceled.Token);
                        if (waiting.IsCompleted) throw new InvalidOperationException("Thumbnail gate did not bound parallel work.");
                        canceled.Cancel();
                        try
                        {
                            await waiting.ConfigureAwait(false);
                            throw new InvalidOperationException("Canceled thumbnail waiter returned.");
                        }
                        catch (OperationCanceledException) { }
                    }
                }
                finally { Gate.Release(2); }
                RequireSize(await FromGuideAsync(image, true, token).ConfigureAwait(false), 48, 24576);
            }
        }

        private static void RequireSize(string data, int size, int limit)
        {
            const string prefix = "data:image/png;base64,";
            if (data == null || !data.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidOperationException("Thumbnail PNG contract changed.");
            var bytes = Convert.FromBase64String(data.Substring(prefix.Length));
            using (var stream = new MemoryStream(bytes, false))
            using (var image = Image.FromStream(stream))
                if (bytes.Length > limit || image.Width != size || image.Height != size)
                    throw new InvalidOperationException("Thumbnail dimensions or byte limit changed.");
        }
    }
}
