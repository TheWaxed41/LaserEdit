using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LaserEdit.Core
{
    /// <summary>The profile of an edge band along one side of a procedural wing/panel/control surface.</summary>
    public enum EdgeProfile { None, Round, Sharp, Wedge }

    /// <summary>Which procedural part a shape belongs to (it decides lift, mass and defaults).</summary>
    public enum WingKind { Wing, ControlSurface, Panel }

    /// <summary>
    /// A flat procedural part's shape: a convex four-cornered outline in the part's XY plane (x = span, away from the
    /// part it's attached to; y = chord, towards the nose), a thickness at each corner (Z, centred on the plane), and an
    /// edge on any side. One side may have zero length (a triangle). Corners in order: 0 root leading, 1 tip leading,
    /// 2 tip trailing, 3 root trailing; side k runs from corner k to corner k+1 (0 leading, 1 tip, 2 trailing, 3 root).
    /// Edges lie inside the outline: the outline is the exact silhouette.
    /// </summary>
    public sealed class WingShape
    {
        public const int N = 4;
        public const double MaxSide = 40, MinThickness = 0.01, MaxThickness = 3, MinSide = 1e-4;
        public static readonly string[] CornerNames = { "Root leading", "Tip leading", "Tip trailing", "Root trailing" };
        public static readonly string[] SideNames = { "Leading", "Tip", "Trailing", "Root" };

        public readonly double[] X = new double[N], Y = new double[N], T = new double[N];
        public readonly EdgeProfile[] Edge = new EdgeProfile[N];
        public readonly double[] EdgeWidth = new double[N];
        /// <summary>Control surfaces: the pivot line, parallel to the span (x) axis at this chord position.</summary>
        public double PivotY;

        public static WingShape Default(WingKind kind)
        {
            var s = new WingShape();
            switch (kind)
            {
                case WingKind.Panel:
                    s.Set(0, 0, 1, 0.1); s.Set(1, 2, 1, 0.1); s.Set(2, 2, -1, 0.1); s.Set(3, 0, -1, 0.1);
                    break;
                case WingKind.ControlSurface:
                    s.Set(0, 0, 0.6, 0.12); s.Set(1, 1.5, 0.3, 0.08); s.Set(2, 1.5, -0.6, 0.08); s.Set(3, 0, -0.9, 0.12);
                    s.Edge[0] = EdgeProfile.Round; s.EdgeWidth[0] = 0.12;
                    s.Edge[2] = EdgeProfile.Sharp; s.EdgeWidth[2] = 0.35;
                    s.PivotY = 0.6 - 0.25 * 1.5;
                    break;
                default:
                    s.Set(0, 0, 1.5, 0.24); s.Set(1, 4, 0.5, 0.16); s.Set(2, 4, -1, 0.16); s.Set(3, 0, -1.5, 0.24);
                    s.Edge[0] = EdgeProfile.Round; s.EdgeWidth[0] = 0.24;
                    s.Edge[2] = EdgeProfile.Sharp; s.EdgeWidth[2] = 0.6;
                    break;
            }
            return s;
        }

        void Set(int i, double x, double y, double t) { X[i] = x; Y[i] = y; T[i] = t; }

        public WingShape Clone()
        {
            var s = new WingShape();
            CopyTo(s);
            return s;
        }

        public void CopyTo(WingShape s)
        {
            Array.Copy(X, s.X, N); Array.Copy(Y, s.Y, N); Array.Copy(T, s.T, N);
            Array.Copy(Edge, s.Edge, N); Array.Copy(EdgeWidth, s.EdgeWidth, N);
            s.PivotY = PivotY;
        }

        // ---------------- Geometry ----------------

        public double SideLength(int k)
        {
            int j = (k + 1) % N;
            double dx = X[j] - X[k], dy = Y[j] - Y[k];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Area of the outline (m²), by the shoelace formula.</summary>
        public double Area()
        {
            double a = 0;
            for (int i = 0; i < N; i++) { int j = (i + 1) % N; a += X[i] * Y[j] - X[j] * Y[i]; }
            return Math.Abs(a) / 2;
        }

        /// <summary>Mean thickness over the outline: the bilinear thickness averaged over the area (exact for a
        /// parallelogram, close otherwise), sampled.</summary>
        public double MeanThickness()
        {
            const int n = 16;
            double sumW = 0, sumT = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    double u = (i + 0.5) / n, v = (j + 0.5) / n;
                    double w = Jacobian(u, v);
                    sumW += w; sumT += w * Thickness(u, v);
                }
            return sumW > 0 ? sumT / sumW : (T[0] + T[1] + T[2] + T[3]) / 4;
        }

        /// <summary>Point of the bilinear patch: u from root (0) to tip (1), v from leading (0) to trailing (1).</summary>
        public void Point(double u, double v, out double x, out double y)
        {
            double a = (1 - u) * (1 - v), b = u * (1 - v), c = u * v, d = (1 - u) * v;
            x = a * X[0] + b * X[1] + c * X[2] + d * X[3];
            y = a * Y[0] + b * Y[1] + c * Y[2] + d * Y[3];
        }

        public double Thickness(double u, double v)
            => (1 - u) * (1 - v) * T[0] + u * (1 - v) * T[1] + u * v * T[2] + (1 - u) * v * T[3];

        double Jacobian(double u, double v)
        {
            const double e = 1e-4;
            Point(u + e, v, out double x1, out double y1); Point(u - e, v, out double x0, out double y0);
            Point(u, v + e, out double x3, out double y3); Point(u, v - e, out double x2, out double y2);
            double ax = (x1 - x0) / (2 * e), ay = (y1 - y0) / (2 * e), bx = (x3 - x2) / (2 * e), by = (y3 - y2) / (2 * e);
            return Math.Abs(ax * by - ay * bx);
        }

        /// <summary>Distance from a point to side k (a segment).</summary>
        public double DistanceToSide(int k, double px, double py)
        {
            int j = (k + 1) % N;
            double ax = X[k], ay = Y[k], bx = X[j] - ax, by = Y[j] - ay;
            double len2 = bx * bx + by * by;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * bx + (py - ay) * by) / len2)) : 0;
            double dx = px - (ax + t * bx), dy = py - (ay + t * by);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// The top and bottom surface heights (z) at a point whose bilinear thickness is t: ±t/2 inside, shaped by each
        /// side's edge within its width. Round: an ellipse; Sharp: a parabolic taper to a point (biconvex); Wedge: the
        /// bottom stays flat and the top comes down to it. The lowest top and highest bottom of all sides win.
        /// </summary>
        public void Surface(double px, double py, double t, out double top, out double bottom)
        {
            double h = t / 2;
            top = h; bottom = -h;
            for (int k = 0; k < N; k++)
            {
                if (Edge[k] == EdgeProfile.None || !(EdgeWidth[k] > 0) || SideLength(k) < MinSide) continue;
                double s = DistanceToSide(k, px, py) / EdgeWidth[k];
                if (s >= 1) continue;
                double tk, bk;
                switch (Edge[k])
                {
                    case EdgeProfile.Round:
                        { double f = Math.Sqrt(Math.Max(0, 1 - (1 - s) * (1 - s))); tk = h * f; bk = -h * f; break; }
                    case EdgeProfile.Sharp:
                        { double f = 1 - (1 - s) * (1 - s); tk = h * f; bk = -h * f; break; }
                    default: // Wedge
                        { double f = 1 - (1 - s) * (1 - s); tk = -h + 2 * h * f; bk = -h; break; }
                }
                if (tk < top) top = tk;
                if (bk > bottom) bottom = bk;
            }
            if (top < bottom) { double m = (top + bottom) / 2; top = bottom = m; }
        }

        // ---------------- Validation ----------------

        /// <summary>Why this shape isn't allowed, or null: sizes within the limits, at most one side of zero length,
        /// convex (so the surface never folds over itself), edges no wider than the part.</summary>
        public string Problem()
        {
            int zero = 0;
            for (int k = 0; k < N; k++)
            {
                if (double.IsNaN(X[k]) || double.IsNaN(Y[k]) || double.IsNaN(T[k])) return "Not a number";
                if (T[k] < MinThickness - 1e-9 || T[k] > MaxThickness + 1e-9) return $"Thickness must be {MinThickness}-{MaxThickness} m";
                double len = SideLength(k);
                if (len > MaxSide + 1e-9) return $"Sides can be at most {MaxSide} m";
                if (len < MinSide) zero++;
                if (EdgeWidth[k] < 0 || EdgeWidth[k] > MaxSide) return "Edge width out of range";
            }
            if (zero > 1) return "Only one side can have zero length";
            if (Area() < 1e-4) return "The shape has no area";
            // Convex: every turn the same way (zero-length sides skipped).
            int sign = 0;
            for (int i = 0; i < N; i++)
            {
                int a = i, b = (i + 1) % N, c = (i + 2) % N;
                if (SideLength(a) < MinSide) continue;
                if (SideLength(b) < MinSide) c = (i + 3) % N;
                double cross = (X[b] - X[a]) * (Y[c] - Y[b]) - (Y[b] - Y[a]) * (X[c] - X[b]);
                if (Math.Abs(cross) < 1e-9) continue;
                int sg = cross > 0 ? 1 : -1;
                if (sign == 0) sign = sg;
                else if (sg != sign) return "The shape must stay convex (no inward corners)";
            }
            if (sign == 0) return "The corners are in a line";
            return null;
        }

        // ---------------- Lift, mass, volume ----------------

        /// <summary>Stock-equivalent lift (deflectionLiftCoeff): area / 3.52 m², as B9 Procedural Wings uses.</summary>
        public double LiftCoefficient() => Area() / 3.52;

        /// <summary>Mass in tonnes: wings 0.1 t and control surfaces 0.12 t per lift unit at 0.2 m mean thickness,
        /// structural panels 0.0375 t/m² at 0.1 m (stock structural panels); scaled with thickness (a quarter to 3×).</summary>
        public double Mass(WingKind kind)
        {
            double t = MeanThickness();
            switch (kind)
            {
                case WingKind.Panel: return Area() * 0.0375 * Clamp(t / 0.1, 0.25, 10);
                case WingKind.ControlSurface: return LiftCoefficient() * 0.12 * Clamp(t / 0.2, 0.25, 3);
                default: return LiftCoefficient() * 0.1 * Clamp(t / 0.2, 0.25, 3);
            }
        }

        public double Cost(WingKind kind) => kind == WingKind.Panel ? Area() * 30 : LiftCoefficient() * (kind == WingKind.ControlSurface ? 150 : 125);

        /// <summary>The volume inside (m³), from the mean thickness and area, less the edges' taper (about 15%).</summary>
        public double Volume() => Area() * MeanThickness() * 0.85;

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        // ---------------- Save format ----------------

        /// <summary>"x,y,t;x,y,t;x,y,t;x,y,t|edge,width;...;...;...|pivot", invariant culture.</summary>
        public string Serialize()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < N; i++) { if (i > 0) sb.Append(';'); sb.Append(F(X[i])).Append(',').Append(F(Y[i])).Append(',').Append(F(T[i])); }
            sb.Append('|');
            for (int i = 0; i < N; i++) { if (i > 0) sb.Append(';'); sb.Append(Edge[i]).Append(',').Append(F(EdgeWidth[i])); }
            sb.Append('|').Append(F(PivotY));
            return sb.ToString();
        }

        public static bool TryParse(string text, out WingShape shape)
        {
            shape = null;
            if (string.IsNullOrEmpty(text)) return false;
            var parts = text.Split('|');
            if (parts.Length < 2) return false;
            var s = new WingShape();
            var corners = parts[0].Split(';');
            if (corners.Length != N) return false;
            for (int i = 0; i < N; i++)
            {
                var c = corners[i].Split(',');
                if (c.Length != 3 || !P(c[0], out s.X[i]) || !P(c[1], out s.Y[i]) || !P(c[2], out s.T[i])) return false;
            }
            var edges = parts[1].Split(';');
            if (edges.Length != N) return false;
            for (int i = 0; i < N; i++)
            {
                var e = edges[i].Split(',');
                if (e.Length != 2 || !P(e[1], out s.EdgeWidth[i])) return false;
                try { s.Edge[i] = (EdgeProfile)Enum.Parse(typeof(EdgeProfile), e[0], true); } catch { return false; }
            }
            if (parts.Length > 2 && !P(parts[2], out s.PivotY)) return false;
            shape = s;
            return true;
        }

        static string F(double v) => Math.Round(v, 5).ToString("R", CultureInfo.InvariantCulture);
        static bool P(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
    }

    /// <summary>A triangle mesh as plain arrays (no Unity): positions, UVs, and triangles split into the surface and
    /// the edge bands (two materials).</summary>
    public sealed class MeshData
    {
        public readonly List<double> Pos = new List<double>();   // x, y, z per vertex
        public readonly List<double> Uv = new List<double>();    // u, v per vertex
        public readonly List<int> Surface = new List<int>(), Edges = new List<int>();
        public int VertexCount => Pos.Count / 3;

        public int Add(double x, double y, double z, double u, double v)
        {
            Pos.Add(x); Pos.Add(y); Pos.Add(z); Uv.Add(u); Uv.Add(v);
            return VertexCount - 1;
        }
    }

    /// <summary>Builds a procedural part's mesh and its collision hull from a WingShape.</summary>
    public static class WingMesh
    {
        /// <summary>Texture metres per UV unit (one texture tile covers this many metres).</summary>
        public const double UvScale = 2.0;

        /// <summary>
        /// The visible mesh: top and bottom surfaces on a grid that is dense inside the edge bands, and walls along
        /// sides without an edge. flip mirrors it top to bottom (a mirror-symmetry counterpart). Triangles inside an
        /// edge band go in Edges, the rest in Surface. Winding: Unity's (clockwise seen from outside).
        /// </summary>
        public static MeshData Build(WingShape s, bool flip, int bandSteps = 6, int midSteps = 8)
        {
            var m = new MeshData();
            var us = Samples(s, 3, 1, bandSteps, midSteps, true);
            int nu = us.Count;
            var grid = new List<double[]>[nu];
            int nv = 0;
            for (int i = 0; i < nu; i++)
            {
                var vs = Samples(s, 0, 2, bandSteps, midSteps, false, us[i]);
                nv = vs.Count;
                grid[i] = new List<double[]>(nv);
                foreach (var v in vs)
                {
                    s.Point(us[i], v, out double x, out double y);
                    double t = s.Thickness(us[i], v);
                    s.Surface(x, y, t, out double top, out double bottom);
                    grid[i].Add(new[] { x, y, top, bottom, EdgeFactor(s, x, y) });
                }
            }
            // The v samples depend on u only through their band fractions; every row has the same count.
            for (int side = 0; side < 2; side++)
            {
                bool topSide = side == 0;
                var idx = new int[nu, nv];
                for (int i = 0; i < nu; i++)
                    for (int j = 0; j < nv; j++)
                    {
                        var g = grid[i][j];
                        double z = topSide ? g[2] : g[3];
                        if (flip) z = -z;
                        idx[i, j] = m.Add(g[0], g[1], z, g[0] / UvScale, g[1] / UvScale);
                    }
                // Top seen from +z (or from -z when flipped); bottom the other way.
                bool up = topSide != flip;
                for (int i = 0; i + 1 < nu; i++)
                    for (int j = 0; j + 1 < nv; j++)
                    {
                        int a = idx[i, j], b = idx[i + 1, j], c = idx[i + 1, j + 1], d = idx[i, j + 1];
                        bool edge = grid[i][j][4] < 0.999 || grid[i + 1][j][4] < 0.999 || grid[i + 1][j + 1][4] < 0.999 || grid[i][j + 1][4] < 0.999;
                        var list = edge ? m.Edges : m.Surface;
                        Quad(list, a, b, c, d, Orientation(s) > 0 ? up : !up);
                    }
            }
            // Walls along sides with no edge (their top and bottom don't meet).
            Wall(m, s, grid, nu, nv, flip, 0);
            Wall(m, s, grid, nu, nv, flip, 1);
            Wall(m, s, grid, nu, nv, flip, 2);
            Wall(m, s, grid, nu, nv, flip, 3);
            return m;
        }

        /// <summary>+1 if the corners go counter-clockwise seen from +z, -1 if clockwise.</summary>
        static int Orientation(WingShape s)
        {
            double a = 0;
            for (int i = 0; i < WingShape.N; i++) { int j = (i + 1) % WingShape.N; a += s.X[i] * s.Y[j] - s.X[j] * s.Y[i]; }
            return a >= 0 ? 1 : -1;
        }

        static void Quad(List<int> t, int a, int b, int c, int d, bool up)
        {
            // Unity's face normal is Cross(b - a, c - a): for a quad a-b-c-d going counter-clockwise seen from +z,
            // (a, b, c) faces +z (checked by the tests: every face points outward).
            if (up) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            else { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
        }

        /// <summary>0 at a side that has an edge, 1 outside every edge band.</summary>
        static double EdgeFactor(WingShape s, double x, double y)
        {
            double f = 1;
            for (int k = 0; k < WingShape.N; k++)
            {
                if (s.Edge[k] == EdgeProfile.None || !(s.EdgeWidth[k] > 0) || s.SideLength(k) < WingShape.MinSide) continue;
                f = Math.Min(f, s.DistanceToSide(k, x, y) / s.EdgeWidth[k]);
            }
            return f;
        }

        static void Wall(MeshData m, WingShape s, List<double[]>[] grid, int nu, int nv, bool flip, int side)
        {
            if (s.Edge[side] != EdgeProfile.None && s.EdgeWidth[side] > 0) return;
            if (s.SideLength(side) < WingShape.MinSide) return;
            // The boundary row/column of the grid along that side, in corner order k -> k+1.
            var pts = new List<double[]>();
            switch (side)
            {
                case 0: for (int i = 0; i < nu; i++) pts.Add(grid[i][0]); break;             // leading: v = 0, root -> tip
                case 1: for (int j = 0; j < nv; j++) pts.Add(grid[nu - 1][j]); break;        // tip: u = 1, leading -> trailing
                case 2: for (int i = nu - 1; i >= 0; i--) pts.Add(grid[i][nv - 1]); break;   // trailing: v = 1, tip -> root
                default: for (int j = nv - 1; j >= 0; j--) pts.Add(grid[0][j]); break;       // root: u = 0, trailing -> leading
            }
            double along = 0;
            bool ccw = Orientation(s) > 0;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var p = pts[k]; var q = pts[k + 1];
                double len = Math.Sqrt((q[0] - p[0]) * (q[0] - p[0]) + (q[1] - p[1]) * (q[1] - p[1]));
                if (len < 1e-9) continue;
                double zt1 = flip ? -p[2] : p[2], zb1 = flip ? -p[3] : p[3], zt2 = flip ? -q[2] : q[2], zb2 = flip ? -q[3] : q[3];
                int a = m.Add(p[0], p[1], zb1, along / WingMesh.UvScale, zb1 / WingMesh.UvScale);
                int b = m.Add(q[0], q[1], zb2, (along + len) / WingMesh.UvScale, zb2 / WingMesh.UvScale);
                int c = m.Add(q[0], q[1], zt2, (along + len) / WingMesh.UvScale, zt2 / WingMesh.UvScale);
                int d = m.Add(p[0], p[1], zt1, along / WingMesh.UvScale, zt1 / WingMesh.UvScale);
                along += len;
                // Facing outward: with the outline counter-clockwise, outward is to the right of p -> q.
                bool flipWinding = ccw == flip;
                if (!flipWinding) { m.Surface.Add(a); m.Surface.Add(b); m.Surface.Add(c); m.Surface.Add(a); m.Surface.Add(c); m.Surface.Add(d); }
                else { m.Surface.Add(a); m.Surface.Add(c); m.Surface.Add(b); m.Surface.Add(a); m.Surface.Add(d); m.Surface.Add(c); }
            }
        }

        /// <summary>
        /// Parameter samples across the patch in one direction (u: root side 3 to tip side 1; v: leading side 0 to
        /// trailing side 2), dense inside the two sides' edge bands. The band fraction is the edge width over the
        /// patch's length in that direction (at the given other parameter). Always the same count, for a regular grid.
        /// </summary>
        static List<double> Samples(WingShape s, int sideA, int sideB, int bandSteps, int midSteps, bool alongU, double other = 0.5)
        {
            double length;
            if (alongU)
            {
                // span length: mean of the leading and trailing lines
                length = (s.SideLength(0) + s.SideLength(2)) / 2;
            }
            else
            {
                s.Point(other, 0, out double x0, out double y0);
                s.Point(other, 1, out double x1, out double y1);
                length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            }
            double fa = Band(s, sideA, length), fb = Band(s, sideB, length);
            if (fa + fb > 0.98) { double k = 0.98 / (fa + fb); fa *= k; fb *= k; }
            var list = new List<double>();
            // Side A band: from 0, closer together near the outside (where round edges curve fastest).
            for (int i = 0; i < bandSteps; i++)
            {
                double s01 = (double)i / bandSteps;
                list.Add(fa * (1 - Math.Cos(s01 * Math.PI / 2)));
            }
            for (int i = 0; i <= midSteps; i++) list.Add(fa + (1 - fa - fb) * i / midSteps);
            for (int i = bandSteps - 1; i >= 0; i--)
            {
                double s01 = (double)i / bandSteps;
                list.Add(1 - fb * (1 - Math.Cos(s01 * Math.PI / 2)));
            }
            return list;
        }

        static double Band(WingShape s, int side, double length)
        {
            if (s.Edge[side] == EdgeProfile.None || !(s.EdgeWidth[side] > 0) || !(length > 0)) return 0;
            return Math.Min(0.49, s.EdgeWidth[side] / length);
        }

        /// <summary>The collision hull: the outline at ±(corner thickness)/2, 8 points, as a closed convex prism
        /// (12 triangles; a zero-length side just gives degenerate ones).</summary>
        public static MeshData Hull(WingShape s, bool flip)
        {
            var m = new MeshData();
            for (int i = 0; i < WingShape.N; i++) m.Add(s.X[i], s.Y[i], (flip ? -1 : 1) * s.T[i] / 2, 0, 0);
            for (int i = 0; i < WingShape.N; i++) m.Add(s.X[i], s.Y[i], (flip ? 1 : -1) * s.T[i] / 2, 0, 0);
            int[] tris = { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7 };
            m.Surface.AddRange(tris);
            for (int k = 0; k < WingShape.N; k++)
            {
                int j = (k + 1) % WingShape.N;
                m.Surface.AddRange(new[] { k, j, j + 4, k, j + 4, k + 4 });
            }
            return m;
        }

        /// <summary>A chordwise section at span fraction u, for the blueprint's side view: (y, top, bottom) from the
        /// leading to the trailing side.</summary>
        public static List<double[]> Section(WingShape s, double u, int steps = 48)
        {
            var list = new List<double[]>();
            for (int i = 0; i <= steps; i++)
            {
                double v = (double)i / steps;
                s.Point(u, v, out double x, out double y);
                s.Surface(x, y, s.Thickness(u, v), out double top, out double bottom);
                list.Add(new[] { y, top, bottom });
            }
            return list;
        }
    }
}
