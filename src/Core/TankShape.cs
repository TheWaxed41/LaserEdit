using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LaserEdit.Core
{
    public enum TankSection { Round, Rectangle }

    /// <summary>One end of a procedural tank: round (a radius) or a rectangle (width along x, depth along z) with
    /// rounded corners.</summary>
    public sealed class TankEnd
    {
        public TankSection Type;
        public double Radius = 0.625, Width = 1.25, Depth = 1.25, Corner = 0.1;

        public TankEnd Clone() => (TankEnd)MemberwiseClone();

        /// <summary>Half the extent along x (what the side view shows).</summary>
        public double HalfWidth => Type == TankSection.Round ? Radius : Width / 2;
        public double HalfDepth => Type == TankSection.Round ? Radius : Depth / 2;

        /// <summary>Sets the half-width along x, keeping the shape's proportions for a rectangle's depth unchanged.</summary>
        public void SetHalfWidth(double h)
        {
            if (Type == TankSection.Round) Radius = h; else Width = 2 * h;
        }
    }

    /// <summary>
    /// A procedural tank: a bottom and a top section (each round or a rounded rectangle), a height, an optional sideways
    /// offset of the top, and up to two points the side passes through (a curve through them, in the side view's
    /// half-width). Part space: y up the tank's axis, the bottom centre at (0, -H/2, 0), the top centre at
    /// (OffsetX, H/2, OffsetZ). Sections are blended point by point (Loop), then scaled so the half-width follows the
    /// curve.
    /// </summary>
    public sealed class TankShape
    {
        public const int Quarter = 16, Ring = 4 * Quarter;
        public const double Min = 0.01, MaxSize = 20, MaxHeight = 40, MaxOffset = 20, MinGap = 0.01;

        public double Height = 1.875;
        public TankEnd Bottom = new TankEnd(), Top = new TankEnd();
        public double OffsetX, OffsetZ;
        /// <summary>Curve points: height above the bottom (m) and half-width (m), sorted by height; Count 0-2.</summary>
        public readonly List<double[]> Points = new List<double[]>();

        public static TankShape Default() => new TankShape();

        public TankShape Clone()
        {
            var c = new TankShape { Height = Height, Bottom = Bottom.Clone(), Top = Top.Clone(), OffsetX = OffsetX, OffsetZ = OffsetZ };
            foreach (var p in Points) c.Points.Add(new[] { p[0], p[1] });
            return c;
        }

        // ---------------- Sections ----------------

        /// <summary>An end's outline: Ring points counter-clockwise seen from above (x right, z up), starting on +x.
        /// Each quarter has the same structure (side, corner arc, side) so two ends blend point by point.</summary>
        public static double[,] Loop(TankEnd e)
        {
            var q = new double[Quarter + 1, 2];
            if (e.Type == TankSection.Round)
                for (int j = 0; j <= Quarter; j++)
                {
                    double a = Math.PI / 2 * j / Quarter;
                    q[j, 0] = e.Radius * Math.Cos(a); q[j, 1] = e.Radius * Math.Sin(a);
                }
            else
            {
                double a = e.Width / 2, b = e.Depth / 2, c = Math.Max(0, Math.Min(e.Corner, Math.Min(a, b)));
                for (int j = 0; j <= 4; j++) { q[j, 0] = a; q[j, 1] = (b - c) * j / 4; }
                for (int j = 4; j <= 12; j++)
                {
                    double t = Math.PI / 2 * (j - 4) / 8;
                    q[j, 0] = a - c + c * Math.Cos(t); q[j, 1] = b - c + c * Math.Sin(t);
                }
                for (int j = 12; j <= 16; j++) { q[j, 0] = (a - c) * (16 - j) / 4; q[j, 1] = b; }
            }
            var loop = new double[Ring, 2];
            for (int j = 0; j < Quarter; j++)
            {
                loop[j, 0] = q[j, 0]; loop[j, 1] = q[j, 1];
                loop[Quarter + j, 0] = -q[Quarter - j, 0]; loop[Quarter + j, 1] = q[Quarter - j, 1];
                loop[2 * Quarter + j, 0] = -q[j, 0]; loop[2 * Quarter + j, 1] = -q[j, 1];
                loop[3 * Quarter + j, 0] = q[Quarter - j, 0]; loop[3 * Quarter + j, 1] = -q[Quarter - j, 1];
            }
            return loop;
        }

        /// <summary>The half-width (along x) at height h above the bottom: the curve through the ends and the points.</summary>
        public double HalfWidthAt(double h)
        {
            var xs = new List<double> { 0 }; var ys = new List<double> { Bottom.HalfWidth };
            foreach (var p in Points) { xs.Add(p[0]); ys.Add(p[1]); }
            xs.Add(Height); ys.Add(Top.HalfWidth);
            return Spline(xs, ys, Math.Max(0, Math.Min(Height, h)));
        }

        /// <summary>A Catmull-Rom curve (non-uniform: tangents from the neighbours' secant) through (xs, ys), xs increasing.</summary>
        static double Spline(List<double> xs, List<double> ys, double x)
        {
            int n = xs.Count;
            int i = 0;
            while (i < n - 2 && x > xs[i + 1]) i++;
            double x0 = xs[i], x1 = xs[i + 1], h = x1 - x0;
            if (h <= 0) return ys[i];
            double m0 = Tangent(xs, ys, i), m1 = Tangent(xs, ys, i + 1);
            double t = (x - x0) / h, t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h * m0 + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h * m1;
        }

        static double Tangent(List<double> xs, List<double> ys, int i)
        {
            int n = xs.Count;
            if (n == 2) return (ys[1] - ys[0]) / (xs[1] - xs[0]);
            if (i == 0) return (ys[1] - ys[0]) / (xs[1] - xs[0]);
            if (i == n - 1) return (ys[n - 1] - ys[n - 2]) / (xs[n - 1] - xs[n - 2]);
            return (ys[i + 1] - ys[i - 1]) / (xs[i + 1] - xs[i - 1]);
        }

        /// <summary>The section at height fraction t (0 bottom, 1 top), centred on the axis (add Centre for part space).</summary>
        public double[,] SectionAt(double t, double[,] bottom = null, double[,] top = null)
        {
            bottom = bottom ?? Loop(Bottom); top = top ?? Loop(Top);
            double straight = Bottom.HalfWidth + (Top.HalfWidth - Bottom.HalfWidth) * t;
            double k = Points.Count == 0 || straight <= 0 ? 1 : HalfWidthAt(t * Height) / straight;
            var s = new double[Ring, 2];
            for (int j = 0; j < Ring; j++)
            {
                s[j, 0] = (bottom[j, 0] + (top[j, 0] - bottom[j, 0]) * t) * k;
                s[j, 1] = (bottom[j, 1] + (top[j, 1] - bottom[j, 1]) * t) * k;
            }
            return s;
        }

        /// <summary>The axis at height fraction t: x, y, z in part space.</summary>
        public void Centre(double t, out double x, out double y, out double z)
        {
            x = OffsetX * t; y = -Height / 2 + Height * t; z = OffsetZ * t;
        }

        static double Area(double[,] s)
        {
            double a = 0;
            for (int j = 0; j < Ring; j++)
            {
                int k = (j + 1) % Ring;
                a += s[j, 0] * s[k, 1] - s[k, 0] * s[j, 1];
            }
            return Math.Abs(a) / 2;
        }

        static double Perimeter(double[,] s)
        {
            double p = 0;
            for (int j = 0; j < Ring; j++)
            {
                int k = (j + 1) % Ring;
                double dx = s[k, 0] - s[j, 0], dz = s[k, 1] - s[j, 1];
                p += Math.Sqrt(dx * dx + dz * dz);
            }
            return p;
        }

        /// <summary>Distance from the axis to the side at height fraction t, in direction angle phi (radians, from +x
        /// towards +z).</summary>
        public double SurfaceDistance(double t, double phi)
        {
            var s = SectionAt(t);
            double dx = Math.Cos(phi), dz = Math.Sin(phi), best = 0;
            for (int j = 0; j < Ring; j++)
            {
                int k = (j + 1) % Ring;
                // ray (0,0) + r (dx, dz) against the segment s[j] -> s[k]
                double ex = s[k, 0] - s[j, 0], ez = s[k, 1] - s[j, 1];
                double den = dx * ez - dz * ex;
                if (Math.Abs(den) < 1e-12) continue;
                double r = (s[j, 0] * ez - s[j, 1] * ex) / den;
                double u = (s[j, 0] * dz - s[j, 1] * dx) / den;
                if (r > 0 && u >= -1e-9 && u <= 1 + 1e-9) best = Math.Max(best, r);
            }
            return best;
        }

        // ---------------- Numbers ----------------

        public double Volume(int steps = 64)
        {
            var b = Loop(Bottom); var t = Loop(Top);
            double sum = 0;
            for (int i = 0; i <= steps; i++)
            {
                double w = i == 0 || i == steps ? 1 : i % 2 == 1 ? 4 : 2;
                sum += w * Area(SectionAt((double)i / steps, b, t));
            }
            return sum * Height / steps / 3;
        }

        /// <summary>The outside area: side and both ends.</summary>
        public double SurfaceArea(int steps = 32)
        {
            var b = Loop(Bottom); var t = Loop(Top);
            double area = Area(b) + Area(t);
            var prev = SectionAt(0, b, t);
            for (int i = 1; i <= steps; i++)
            {
                double f = (double)i / steps;
                var cur = SectionAt(f, b, t);
                Centre((double)(i - 1) / steps, out double px, out double py, out double pz);
                Centre(f, out double cx, out double cy, out double cz);
                for (int j = 0; j < Ring; j++)
                {
                    int k = (j + 1) % Ring;
                    double[] a = { prev[j, 0] + px, py, prev[j, 1] + pz }, bb = { prev[k, 0] + px, py, prev[k, 1] + pz },
                        c = { cur[k, 0] + cx, cy, cur[k, 1] + cz }, d = { cur[j, 0] + cx, cy, cur[j, 1] + cz };
                    area += Tri(a, bb, c) + Tri(a, c, d);
                }
                prev = cur;
            }
            return area;
        }

        static double Tri(double[] a, double[] b, double[] c)
        {
            double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            return Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2;
        }

        /// <summary>A stack node size for an end (stock: 0 = 0.625 m, 1 = 1.25 m, 2 = 2.5 m, 3 = 3.75 m, 4 = 5 m).</summary>
        public static int NodeSize(TankEnd e)
        {
            double d = 2 * Math.Max(e.HalfWidth, e.HalfDepth);
            if (d < 0.9) return 0;
            if (d < 1.9) return 1;
            if (d < 3.1) return 2;
            if (d < 4.4) return 3;
            return 4;
        }

        /// <summary>Why this shape isn't allowed, or null. Nothing may be zero.</summary>
        public string Problem()
        {
            if (!(Height >= Min && Height <= MaxHeight)) return $"Height must be {Min}-{MaxHeight} m";
            foreach (var (e, name) in new[] { (Bottom, "bottom"), (Top, "top") })
            {
                if (e.Type == TankSection.Round)
                {
                    if (!(e.Radius >= Min && e.Radius <= MaxSize / 2)) return $"The {name} radius must be {Min}-{MaxSize / 2} m";
                }
                else
                {
                    if (!(e.Width >= 2 * Min && e.Width <= MaxSize)) return $"The {name} width must be {2 * Min}-{MaxSize} m";
                    if (!(e.Depth >= 2 * Min && e.Depth <= MaxSize)) return $"The {name} depth must be {2 * Min}-{MaxSize} m";
                    if (!(e.Corner >= Min && e.Corner <= Math.Min(e.Width, e.Depth) / 2 + 1e-9)) return $"The {name} corner radius must be {Min} m up to half the width and depth";
                }
            }
            if (!(Math.Abs(OffsetX) <= MaxOffset && Math.Abs(OffsetZ) <= MaxOffset)) return $"The offset must be within {MaxOffset} m";
            if (Points.Count > 2) return "At most two curve points";
            double last = 0;
            foreach (var p in Points)
            {
                if (!(p[0] >= last + MinGap)) return "Curve points must be inside the height, in order (bottom to top)";
                if (!(p[1] >= Min && p[1] <= MaxSize)) return $"A curve point's half-width must be {Min}-{MaxSize} m";
                last = p[0];
            }
            if (Points.Count > 0 && !(Height >= last + MinGap)) return "Curve points must be inside the height, in order (bottom to top)";
            for (int i = 0; i <= 100; i++)
                if (!(HalfWidthAt(Height * i / 100) >= Min / 2)) return "The curve goes through the axis: move a point out";
            return null;
        }

        // ---------------- Save format ----------------
        // "H;bottom;top;offX,offZ;h,w;h,w" with an end as "R,r" or "Q,w,d,c" (Q: rectangle)

        public string Serialize()
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(Height.ToString("R", ci));
            foreach (var e in new[] { Bottom, Top })
                sb.Append(';').Append(e.Type == TankSection.Round
                    ? "R," + e.Radius.ToString("R", ci)
                    : "Q," + e.Width.ToString("R", ci) + "," + e.Depth.ToString("R", ci) + "," + e.Corner.ToString("R", ci));
            sb.Append(';').Append(OffsetX.ToString("R", ci)).Append(',').Append(OffsetZ.ToString("R", ci));
            foreach (var p in Points) sb.Append(';').Append(p[0].ToString("R", ci)).Append(',').Append(p[1].ToString("R", ci));
            return sb.ToString();
        }

        public static bool TryParse(string text, out TankShape shape)
        {
            shape = null;
            if (string.IsNullOrEmpty(text)) return false;
            var parts = text.Split(';');
            if (parts.Length < 4 || parts.Length > 6) return false;
            var s = new TankShape();
            if (!Num(parts[0], out s.Height)) return false;
            if (!End(parts[1], s.Bottom) || !End(parts[2], s.Top)) return false;
            var off = parts[3].Split(',');
            if (off.Length != 2 || !Num(off[0], out s.OffsetX) || !Num(off[1], out s.OffsetZ)) return false;
            for (int i = 4; i < parts.Length; i++)
            {
                var p = parts[i].Split(',');
                if (p.Length != 2 || !Num(p[0], out double h) || !Num(p[1], out double w)) return false;
                s.Points.Add(new[] { h, w });
            }
            shape = s;
            return true;
        }

        static bool End(string text, TankEnd e)
        {
            var p = text.Split(',');
            if (p.Length == 2 && p[0] == "R") { e.Type = TankSection.Round; return Num(p[1], out e.Radius); }
            if (p.Length == 4 && p[0] == "Q")
            {
                e.Type = TankSection.Rectangle;
                return Num(p[1], out e.Width) && Num(p[2], out e.Depth) && Num(p[3], out e.Corner);
            }
            return false;
        }

        static bool Num(string s, out double v)
            => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
    }

    /// <summary>Builds a procedural tank's mesh (side in Surface, the two ends in Edges) and its collision hull.</summary>
    public static class TankMesh
    {
        public static MeshData Build(TankShape s)
        {
            var m = new MeshData();
            int rings = s.Points.Count > 0 ? 32 : 1;
            var b = TankShape.Loop(s.Bottom); var t = TankShape.Loop(s.Top);
            var secs = new double[rings + 1][,];
            for (int r = 0; r <= rings; r++) secs[r] = s.SectionAt((double)r / rings, b, t);

            // side: Ring + 1 vertices per ring (a seam), u along the outline, v up the side (metres / UvScale)
            int[] start = new int[rings + 1];
            double v = 0;
            for (int r = 0; r <= rings; r++)
            {
                double f = (double)r / rings;
                s.Centre(f, out double cx, out double cy, out double cz);
                if (r > 0)
                {
                    s.Centre((double)(r - 1) / rings, out double px, out double py, out double pz);
                    double w0 = s.HalfWidthAt(s.Height * (r - 1) / rings), w1 = s.HalfWidthAt(s.Height * f);
                    v += Math.Sqrt((cy - py) * (cy - py) + (w1 - w0) * (w1 - w0)) / WingMesh.SurfaceTile;
                }
                start[r] = m.VertexCount;
                double u = 0;
                for (int j = 0; j <= TankShape.Ring; j++)
                {
                    int jj = j % TankShape.Ring;
                    if (j > 0)
                    {
                        int pj = j - 1;
                        double dx = secs[r][jj, 0] - secs[r][pj, 0], dz = secs[r][jj, 1] - secs[r][pj, 1];
                        u += Math.Sqrt(dx * dx + dz * dz) / WingMesh.SurfaceTile;
                    }
                    m.Add(secs[r][jj, 0] + cx, cy, secs[r][jj, 1] + cz, u, v);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int j = 0; j < TankShape.Ring; j++)
                {
                    int a = start[r] + j, bb = a + 1, c = start[r + 1] + j + 1, d = start[r + 1] + j;
                    // outward: the loop runs counter-clockwise seen from above (+y), x right and z up the page.
                    m.Surface.Add(a); m.Surface.Add(c); m.Surface.Add(bb);
                    m.Surface.Add(a); m.Surface.Add(d); m.Surface.Add(c);
                }

            // ends: a fan from the centre
            for (int e = 0; e < 2; e++)
            {
                int r = e == 0 ? 0 : rings;
                s.Centre(e, out double cx, out double cy, out double cz);
                int centre = m.Add(cx, cy, cz, 0.5, 0.5);
                int first = m.VertexCount;
                for (int j = 0; j < TankShape.Ring; j++)
                    m.Add(secs[r][j, 0] + cx, cy, secs[r][j, 1] + cz, 0.5 + secs[r][j, 0] / WingMesh.SurfaceTile, 0.5 + secs[r][j, 1] / WingMesh.SurfaceTile);
                for (int j = 0; j < TankShape.Ring; j++)
                {
                    int a = first + j, bb = first + (j + 1) % TankShape.Ring;
                    if (e == 1) { m.Edges.Add(centre); m.Edges.Add(bb); m.Edges.Add(a); }
                    else { m.Edges.Add(centre); m.Edges.Add(a); m.Edges.Add(bb); }
                }
            }
            return m;
        }

        /// <summary>The collision hull's points (convex: PhysX wraps them): 16 per ring, up to 7 rings.</summary>
        public static MeshData Hull(TankShape s)
        {
            var m = new MeshData();
            int rings = s.Points.Count > 0 ? 6 : 1;
            var b = TankShape.Loop(s.Bottom); var t = TankShape.Loop(s.Top);
            int n = TankShape.Ring / 4;
            for (int r = 0; r <= rings; r++)
            {
                double f = (double)r / rings;
                var sec = s.SectionAt(f, b, t);
                s.Centre(f, out double cx, out double cy, out double cz);
                for (int j = 0; j < TankShape.Ring; j += 4) m.Add(sec[j, 0] + cx, cy, sec[j, 1] + cz, 0, 0);
            }
            for (int r = 0; r < rings; r++)
                for (int j = 0; j < n; j++)
                {
                    int a = r * n + j, bb = r * n + (j + 1) % n, c = (r + 1) * n + (j + 1) % n, d = (r + 1) * n + j;
                    m.Surface.Add(a); m.Surface.Add(c); m.Surface.Add(bb);
                    m.Surface.Add(a); m.Surface.Add(d); m.Surface.Add(c);
                }
            for (int e = 0; e < 2; e++)
            {
                int o = (e == 0 ? 0 : rings) * n;
                for (int j = 1; j < n - 1; j++)
                {
                    if (e == 1) { m.Surface.Add(o); m.Surface.Add(o + j + 1); m.Surface.Add(o + j); }
                    else { m.Surface.Add(o); m.Surface.Add(o + j); m.Surface.Add(o + j + 1); }
                }
            }
            return m;
        }
    }
}
