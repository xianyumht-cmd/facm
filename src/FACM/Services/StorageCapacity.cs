using System;
using System.IO;

namespace FACM.Services
{
    internal sealed class InsufficientStorageException : IOException
    {
        internal InsufficientStorageException() : base("可用磁盘空间不足或无法确认，请释放空间后重试。") { }
    }

    internal static class StorageCapacity
    {
        internal const long OptionalReserveBytes = 16L * 1024 * 1024;
        internal const long UpdateReserveBytes = 32L * 1024 * 1024;

        internal static bool Fits(long available, long requested, long reserve)
        {
            return available >= 0 && requested >= 0 && reserve >= 0 &&
                available >= reserve && requested <= available - reserve;
        }

        internal static bool HasRoom(string path, long requested, long reserve)
        {
            try
            {
                var volume = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
                return Fits(volume.AvailableFreeSpace, requested, reserve);
            }
            catch { return false; }
        }

        internal static void RequireRoom(string path, long requested, long reserve)
        {
            if (!HasRoom(path, requested, reserve)) throw new InsufficientStorageException();
        }

        internal static void ValidateForSmokeTest()
        {
            if (!Fits(100, 80, 20) || Fits(99, 80, 20) || Fits(long.MaxValue, long.MaxValue, 1) ||
                Fits(10, -1, 0) || Fits(10, 0, -1))
                throw new InvalidOperationException("Storage reservation boundary changed.");
        }
    }
}
