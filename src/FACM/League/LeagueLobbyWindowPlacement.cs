using System;
using System.Drawing;
using System.Globalization;

namespace FACM.League
{
    internal sealed class LeagueLobbyWindowPlacement
    {
        private const int Unit = 10000;
        internal string Display;
        internal int X, Y, Width, Height;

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

        internal static LeagueLobbyWindowPlacement Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw.Length > 200) return null;
            var parts = raw.Split('|');
            if (parts.Length != 5 || !ValidDisplay(parts[0]) ||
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

        internal static Rectangle? Scale(Rectangle current, Rectangle area, bool larger)
        {
            var size = Fit(current.Size, area, larger ? 1.1 : 0.9);
            if (!size.HasValue || (larger && size.Value.Width < current.Width) ||
                (!larger && size.Value.Width > current.Width)) return null;
            var value = size.Value;
            var left = current.Left + (current.Width - value.Width) / 2;
            var top = current.Top + (current.Height - value.Height) / 2;
            return new Rectangle(Math.Max(area.Left, Math.Min(left, area.Right - value.Width)),
                Math.Max(area.Top, Math.Min(top, area.Bottom - value.Height)), value.Width, value.Height);
        }
    }
}
