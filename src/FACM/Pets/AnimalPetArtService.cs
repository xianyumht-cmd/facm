using System;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FACM.Services;
using FACM.Mayhem;

namespace FACM.Pets
{
    internal static class AnimalPetArtService
    {
        private static readonly HttpClient Client = CreateClient();
        private static readonly SemaphoreSlim CacheGate = new SemaphoreSlim(1, 1);
        private static readonly string CacheDirectory = Path.Combine(RuntimePaths.RuntimeDirectory, "animal-art");

        public static async Task<Bitmap> LoadAsync(AnimalPetDefinition pet, CancellationToken token)
        {
            if (pet == null || string.IsNullOrWhiteSpace(pet.ArtworkUrl) || string.IsNullOrWhiteSpace(pet.ArtworkFileName))
                return null;

            await CacheGate.WaitAsync(token).ConfigureAwait(false);
            try { return await LoadCoreAsync(pet, token).ConfigureAwait(false); }
            finally { CacheGate.Release(); }
        }

        private static async Task<Bitmap> LoadCoreAsync(AnimalPetDefinition pet, CancellationToken token)
        {
            RuntimePaths.Initialize();
            Directory.CreateDirectory(CacheDirectory);
            if (!OwnedFileRetention.IsPlainDirectory(CacheDirectory) || Path.GetFileName(pet.ArtworkFileName) != pet.ArtworkFileName) return null;
            var path = Path.Combine(CacheDirectory, pet.ArtworkFileName);

            var cached = TryLoad(path);
            if (cached != null) return cached;

            try
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var request = new HttpRequestMessage(HttpMethod.Get, pet.ArtworkUrl))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(12));
                    using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                    {
                    response.EnsureSuccessStatusCode();
                    var bytes = await CancelableHttpContentReader.ReadBytesAsync(response.Content, deadline.Token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (bytes == null || bytes.Length < 512) return null;

                    if (!StorageCapacity.HasRoom(path, bytes.LongLength, StorageCapacity.OptionalReserveBytes)) return null;
                    var temporary = path + ".tmp";
                    try
                    {
                        if (File.Exists(temporary) && (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) != 0) return null;
                        File.WriteAllBytes(temporary, bytes);
                        if (File.Exists(path)) File.Replace(temporary, path, null);
                        else File.Move(temporary, path);
                    }
                    finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch { } }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                AppLog.Info("Animal artwork download skipped: " + pet.Id + "; " + exception.Message);
                return null;
            }

            return TryLoad(path);
        }

        internal static StorageSweepResult MaintainCache(CancellationToken token)
        {
            if (!CacheGate.Wait(0, token)) return new StorageSweepResult { State = "writer_busy" };
            try
            {
                var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pet in AnimalPetCatalog.All)
                    if (!string.IsNullOrWhiteSpace(pet.ArtworkFileName)) names.Add(pet.ArtworkFileName);
                var now = DateTime.UtcNow;
                return OwnedFileRetention.Sweep(CacheDirectory,
                    name => names.Contains(name) || (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
                        names.Contains(name.Substring(0, name.Length - 4))),
                    file => file.LastWriteTimeUtc < now.AddDays(-30) ||
                        file.Length > CancelableHttpContentReader.DefaultImageLimitBytes,
                    file => file.LastWriteTimeUtc > now, names.Count, 128L * 1024 * 1024, false, token);
            }
            finally { CacheGate.Release(); }
        }

        internal static string CachePathForSmokeTest(AnimalPetDefinition pet)
        {
            return pet == null ? string.Empty : Path.Combine(CacheDirectory, pet.ArtworkFileName ?? string.Empty);
        }

        private static Bitmap TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
                if (new FileInfo(path).Length > CancelableHttpContentReader.DefaultImageLimitBytes) throw new InvalidDataException();
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var source = Image.FromStream(stream))
                {
                    if ((long)source.Width * source.Height > 4096L * 4096) throw new InvalidDataException();
                    return new Bitmap(source);
                }
            }
            catch
            {
                try { File.Delete(path); } catch { }
                return null;
            }
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "FACM/3.1");
            return client;
        }
    }
}
