using System;
using System.IO;

namespace FACM.Services
{
    internal static class PortablePaths
    {
        private static readonly string BaseDirectoryValue = RuntimePaths.BaseDirectory;

        public static string BaseDirectory
        {
            get { return BaseDirectoryValue; }
        }

        public static string File(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("File name is required.", nameof(name));
            return Path.Combine(BaseDirectoryValue, name);
        }

    }
}
