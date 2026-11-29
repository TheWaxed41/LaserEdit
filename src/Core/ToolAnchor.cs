namespace LaserEdit.Core
{
    /// <summary>Where the move/rotate tool sits on a part. Auto is the stock placement (the part's origin for the move
    /// tool, the attachment point for the rotate tool). The others are points on the part's bounding box in the part's
    /// own axes: Top/Bottom along its length (+Y/-Y), Right/Left across it (+X/-X), Front/Back (+Z/-Z).</summary>
    public enum ToolAnchor { Auto, Center, Left, Right, Back, Front, Top, Bottom }

    public static class ToolAnchors
    {
        public static readonly ToolAnchor[] All =
            { ToolAnchor.Auto, ToolAnchor.Center, ToolAnchor.Left, ToolAnchor.Right, ToolAnchor.Back, ToolAnchor.Front, ToolAnchor.Top, ToolAnchor.Bottom };

        /// <summary>The anchor point inside the box (min..max, in the part's local axes). Auto gives the part's origin
        /// (0, 0, 0); the caller uses stock behaviour for it.</summary>
        public static void Point(ToolAnchor a, double[] min, double[] max, out double x, out double y, out double z)
        {
            x = (min[0] + max[0]) * 0.5; y = (min[1] + max[1]) * 0.5; z = (min[2] + max[2]) * 0.5;
            switch (a)
            {
                case ToolAnchor.Auto: x = y = z = 0; break;
                case ToolAnchor.Left: x = min[0]; break;
                case ToolAnchor.Right: x = max[0]; break;
                case ToolAnchor.Back: z = min[2]; break;
                case ToolAnchor.Front: z = max[2]; break;
                case ToolAnchor.Top: y = max[1]; break;
                case ToolAnchor.Bottom: y = min[1]; break;
            }
        }

        public static ToolAnchor Parse(string s, ToolAnchor fallback = ToolAnchor.Auto)
        {
            foreach (var a in All) if (string.Equals(a.ToString(), s, System.StringComparison.OrdinalIgnoreCase)) return a;
            return fallback;
        }
    }

    /// <summary>The Tanks section: every tank holding a resource set to the same fill.</summary>
    public static class TankFill
    {
        /// <summary>The amount for a tank of the given capacity at a fill percentage (clamped to 0..100).</summary>
        public static double Amount(double maxAmount, double percent)
        {
            if (!(maxAmount > 0)) return 0;
            double f = percent < 0 ? 0 : percent > 100 ? 1 : percent / 100;
            return maxAmount * f;
        }

        /// <summary>The craft-wide fill in percent: total amount over total capacity (0 when there's no capacity).</summary>
        public static double Percent(double amount, double maxAmount) => maxAmount > 0 ? 100 * amount / maxAmount : 0;
    }
}
