using System;
using System.Drawing;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FACM.League
{
    internal sealed class LeagueLobbyWindowPlacement
    {
        private const int Unit = 10000;
        private const string MonitorPrefix = "monitor-v1:";
        internal string Display;
        internal int X, Y, Width, Height;
        internal bool HasMonitorInterface => Display?.StartsWith(MonitorPrefix, StringComparison.Ordinal) == true;

        internal static string MonitorKey(string deviceInterface)
        {
            if (string.IsNullOrWhiteSpace(deviceInterface) || deviceInterface.Length >= 127) return null;
            using (var hash = SHA256.Create())
                return MonitorPrefix + BitConverter.ToString(hash.ComputeHash(
                    Encoding.UTF8.GetBytes(deviceInterface.ToUpperInvariant()))).Replace("-", "");
        }

        internal int FindDisplay(string[] keys)
        {
            // A legacy GDI number can be reassigned to a different physical device.
            // Keep the old record readable, but do not use it to move a window.
            if (!HasMonitorInterface) return -1;
            var match = -1;
            for (var i = 0; i < keys.Length; i++)
            {
                if (!string.Equals(Display, keys[i], StringComparison.OrdinalIgnoreCase)) continue;
                if (match >= 0) return -1;
                match = i;
            }
            return match;
        }

        internal static LeagueLobbyWindowPlacement Capture(string display, Rectangle bounds, Rectangle area)
        {
            if (!ValidDisplay(display) || !ValidSize(bounds.Size) || !area.Contains(bounds)) return null;
            return new LeagueLobbyWindowPlacement { Display = display, Width = bounds.Width, Height = bounds.Height,
                X = Ratio(bounds.Left - area.Left, area.Width - bounds.Width),
                Y = Ratio(bounds.Top - area.Top, area.Height - bounds.Height) };
        }

        private static int Ratio(int offset, int travel) => travel <= 0 ? 0 : (int)Math.Round(offset * (double)Unit / travel);
        private static bool ValidDisplay(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 128 &&
            name.IndexOfAny(new[] { '|', '\r', '\n', '\0' }) < 0;
        private static bool ValidSize(Size size) => size.Width >= 640 && size.Height >= 360 && size.Width <= 16384 &&
            size.Height <= 16384 && Math.Abs(size.Width / (double)size.Height - 16.0 / 9.0) <= 0.045;

        private static bool ValidMonitorKey(string key)
        {
            if (!key.StartsWith(MonitorPrefix, StringComparison.Ordinal)) return true;
            if (key.Length != MonitorPrefix.Length + 64) return false;
            for (var i = MonitorPrefix.Length; i < key.Length; i++)
                if ((key[i] < '0' || key[i] > '9') && (key[i] < 'A' || key[i] > 'F')) return false;
            return true;
        }

        internal static LeagueLobbyWindowPlacement Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw.Length > 200) return null;
            var parts = raw.Split('|');
            if (parts.Length != 5 || !ValidDisplay(parts[0]) || !ValidMonitorKey(parts[0]) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var x) ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var y) ||
                !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var width) ||
                !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var height) ||
                x > Unit || y > Unit || !ValidSize(new Size(width, height))) return null;
            return new LeagueLobbyWindowPlacement { Display = parts[0], X = x, Y = y, Width = width, Height = height };
        }

        internal string Encode() => string.Join("|", Display, X.ToString(CultureInfo.InvariantCulture),
            Y.ToString(CultureInfo.InvariantCulture), Width.ToString(CultureInfo.InvariantCulture), Height.ToString(CultureInfo.InvariantCulture));

        internal Rectangle? Resolve(Rectangle area)
        {
            var size = Fit(new Size(Width, Height), area, 1.0);
            if (!size.HasValue) return null;
            var value = size.Value;
            return new Rectangle(area.Left + (int)Math.Round((area.Width - value.Width) * (double)X / Unit),
                area.Top + (int)Math.Round((area.Height - value.Height) * (double)Y / Unit), value.Width, value.Height);
        }

        private static Size? Fit(Size current, Rectangle area, double requested)
        {
            if (!ValidSize(current) || area.Width < 640 || area.Height < 360) return null;
            var min = Math.Max(640.0 / current.Width, 360.0 / current.Height);
            var max = Math.Min(Math.Min(area.Width, 16384) / (double)current.Width,
                Math.Min(area.Height, 16384) / (double)current.Height);
            if (max < min) return null;
            var factor = Math.Max(min, Math.Min(max, requested));
            var size = new Size((int)Math.Round(current.Width * factor), (int)Math.Round(current.Height * factor));
            return ValidSize(size) && size.Width <= area.Width && size.Height <= area.Height ? size : (Size?)null;
        }

        internal static Size? FitForDisplaySwitch(Size current, Rectangle area) => Fit(current, area, 1.0);

        internal static Rectangle? Scale(Rectangle current, Rectangle area, bool larger)
        {
            var size = Fit(current.Size, area, larger ? 1.1 : 0.9);
            // At a size limit, an unchanged size is not a successful resize. Do not
            // clamp the window's location as a side effect of a no-op.
            if (!size.HasValue || size.Value == current.Size ||
                (larger && (size.Value.Width < current.Width || size.Value.Height < current.Height)) ||
                (!larger && (size.Value.Width > current.Width || size.Value.Height > current.Height))) return null;
            var value = size.Value;
            var left = current.Left + (current.Width - value.Width) / 2;
            var top = current.Top + (current.Height - value.Height) / 2;
            return new Rectangle(Math.Max(area.Left, Math.Min(left, area.Right - value.Width)),
                Math.Max(area.Top, Math.Min(top, area.Bottom - value.Height)), value.Width, value.Height);
        }
    }
}
