using System;

namespace LaserEdit.Core
{
    /// <summary>Snapping arithmetic for the move and rotate tools (pure, unit-tested).</summary>
    public static class Snap
    {
        /// <summary>The angles the snap-angle hotkey cycles through, in degrees.</summary>
        public static readonly double[] AnglePresets = { 1, 2.5, 5, 10, 15, 22.5, 30, 45, 90 };

        /// <summary>The distances offered next to the move-snap field, in metres.</summary>
        public static readonly double[] DistancePresets = { 0.01, 0.05, 0.1, 0.25, 0.5, 1 };

        /// <summary>
        /// Rounds <paramref name="value"/> to the nearest multiple of <paramref name="step"/> (halves away from zero).
        /// A step of zero or less leaves the value as it is. Used both for offsets (relative snap: the distance moved
        /// since the drag started) and for absolute grid coordinates (grid mode).
        /// </summary>
        public static double Round(double value, double step)
        {
            if (!(step > 0) || double.IsNaN(value) || double.IsInfinity(value)) return value;
            double r = Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
            // Clean float noise (0.30000000000000004 -> 0.3) at a precision well below any useful step.
            return Math.Round(r, 9);
        }

        /// <summary>Snaps a point to a cubic grid of the given size whose lines pass through the origin.</summary>
        public static void Grid(ref double x, ref double y, ref double z, double size)
        {
            x = Round(x, size); y = Round(y, size); z = Round(z, size);
        }

        /// <summary>
        /// Relative snap of a drag: the offset vector (dx, dy, dz), which lies along the dragged axis, is scaled so
        /// that its length is the nearest multiple of the step. Its direction is kept.
        /// </summary>
        public static void Offset(ref double dx, ref double dy, ref double dz, double step)
        {
            double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!(step > 0) || len < 1e-12) return;
            double snapped = Round(len, step);
            double k = snapped / len;
            dx *= k; dy *= k; dz *= k;
        }

        /// <summary>The next preset angle after (or before, going backwards) the current one, wrapping round.
        /// An angle that isn't a preset goes to the nearest preset in that direction.</summary>
        public static double NextAngle(double current, bool backwards)
        {
            var p = AnglePresets;
            if (!backwards)
            {
                for (int i = 0; i < p.Length; i++) if (p[i] > current + 1e-6) return p[i];
                return p[0];
            }
            for (int i = p.Length - 1; i >= 0; i--) if (p[i] < current - 1e-6) return p[i];
            return p[p.Length - 1];
        }

        /// <summary>An angle in degrees brought into (-180, 180], rounded to 1e-4 so -0.00001 shows as 0.</summary>
        public static double NormalizeDegrees(double a)
        {
            if (double.IsNaN(a) || double.IsInfinity(a)) return 0;
            a %= 360;
            if (a <= -180) a += 360;
            else if (a > 180) a -= 360;
            a = Math.Round(a, 4);
            if (a == -180) a = 180;
            return a == 0 ? 0 : a; // no "-0"
        }

        /// <summary>A length for display and editing: up to 4 decimals, trailing zeros dropped, invariant culture.</summary>
        public static string Format(double v, int decimals = 4)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            double r = Math.Round(v, decimals);
            if (r == 0) r = 0; // no "-0"
            return r.ToString("0." + new string('#', decimals), System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Reads a number typed by the player: invariant culture, a decimal comma accepted, surrounding
        /// spaces and a trailing unit ("m", "°", "deg", "%") ignored.</summary>
        public static bool TryParse(string text, out double value)
        {
            value = 0;
            if (text == null) return false;
            string t = text.Trim();
            foreach (var unit in new[] { "deg", "°", "m", "%" })
                if (t.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) { t = t.Substring(0, t.Length - unit.Length).TrimEnd(); break; }
            if (t.IndexOf('.') < 0) t = t.Replace(',', '.');
            return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
