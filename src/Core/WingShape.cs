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
        /// <summary>Curved parts: corner 2 is corner 3 (hidden), side 1 is the curve, side 2 has no length.</summary>
        public static readonly string[] CurvedCornerNames = { "Corner (root leading)", "Leading end", "", "Root trailing" };
        public static readonly string[] CurvedSideNames = { "Leading", "Curved", "", "Root" };

        public readonly double[] X = new double[N], Y = new double[N], T = new double[N];
        public readonly EdgeProfile[] Edge = new EdgeProfile[N];
        public readonly double[] EdgeWidth = new double[N];
        /// <summary>Control surfaces: the pivot line, parallel to the span (x) axis at this chord position.</summary>
        public double PivotY;
        /// <summary>Control surfaces: the pivot line's angle from the span axis, degrees (positive turns it towards the
        /// nose as it goes out); it crosses x = 0 at PivotY.</summary>
        public double PivotAngle;
        public const double MaxPivotAngle = 80;

        /// <summary>Where the pivot line is (its chord position) at span position x.</summary>
        public double PivotYAt(double x) => PivotY + x * Math.Tan(PivotAngle * Math.PI / 180);

        /// <summary>
        /// A curved part: two straight sides meeting at corner 0 (side 0 to corner 1, side 3 from corner 3), and a curve
        /// (side 1) from corner 1 to corner 3, through (CX, CY) at its middle, a quadratic Bezier. Corner 2 is kept on
        /// corner 3 (Normalize), so side 2 has no length. CT is the thickness at the curve's middle. A curved control
        /// surface turns about one of its straight sides (Hinge: 0 leading or 3 root).
        /// </summary>
        public bool Curved;
        public double CX, CY, CT;
        public int Hinge;

        /// <summary>Keeps a curved shape's hidden corner 2 on corner 3, and the hinge on a straight side.</summary>
        public void Normalize()
        {
            if (!Curved) return;
            X[2] = X[3]; Y[2] = Y[3]; T[2] = T[3];
            Edge[2] = EdgeProfile.None; EdgeWidth[2] = 0;
            if (Hinge != 0 && Hinge != 3) Hinge = 0;
        }

        public string CornerName(int i) => (Curved ? CurvedCornerNames : CornerNames)[i];
        public string SideName(int k) => (Curved ? CurvedSideNames : SideNames)[k];

        /// <summary>The curve's Bezier control point (the curve passes through CX, CY at its middle).</summary>
        void Control(out double qx, out double qy, out double qt)
        {
            qx = 2 * CX - (X[1] + X[2]) / 2; qy = 2 * CY - (Y[1] + Y[2]) / 2; qt = 2 * CT - (T[1] + T[2]) / 2;
        }

        /// <summary>A point of the curve (side 1), v from corner 1 (0) to corner 2 (1).</summary>
        public void CurvePoint(double v, out double x, out double y, out double t)
        {
            Control(out double qx, out double qy, out double qt);
            double a = (1 - v) * (1 - v), b = 2 * v * (1 - v), c = v * v;
            x = a * X[1] + b * qx + c * X[2]; y = a * Y[1] + b * qy + c * Y[2]; t = a * T[1] + b * qt + c * T[2];
        }

        /// <summary>Side k as a polyline (2 points when straight, the curve sampled when curved).</summary>
        public List<double[]> SidePolyline(int k, int steps = 32)
        {
            var list = new List<double[]>();
            int j = (k + 1) % N;
            if (Curved && k == 1)
                for (int i = 0; i <= steps; i++) { CurvePoint((double)i / steps, out double x, out double y, out _); list.Add(new[] { x, y }); }
            else { list.Add(new[] { X[k], Y[k] }); list.Add(new[] { X[j], Y[j] }); }
            return list;
        }

        /// <summary>The outline as a polygon (the curve sampled), corner 0 first, without repeating the start.</summary>
        public List<double[]> Outline(int steps = 32)
        {
            var list = new List<double[]>();
            for (int k = 0; k < N; k++)
            {
                var pl = SidePolyline(k, steps);
                for (int i = 0; i + 1 < pl.Count; i++) list.Add(pl[i]);
            }
            return list;
        }

        /// <summary>The default curved shape of a kind: a rounded tip.</summary>
        public static WingShape DefaultCurved(WingKind kind)
        {
            var s = new WingShape { Curved = true };
            switch (kind)
            {
                case WingKind.Panel:
                    s.Set(0, 0, 1, 0.1); s.Set(1, 1.5, 1, 0.1); s.Set(3, 0, -1, 0.1); s.CX = 1.6; s.CY = -0.4; s.CT = 0.1;
                    break;
                case WingKind.ControlSurface:
                    s.Set(0, 0, 0.6, 0.12); s.Set(1, 1.2, 0.5, 0.08); s.Set(3, 0, -0.9, 0.12); s.CX = 1.25; s.CY = -0.45; s.CT = 0.08;
                    s.Edge[0] = EdgeProfile.Round; s.EdgeWidth[0] = 0.12;
                    s.Edge[1] = EdgeProfile.Sharp; s.EdgeWidth[1] = 0.3;
                    s.Hinge = 0;
                    break;
                default:
                    s.Set(0, 0, 1.5, 0.24); s.Set(1, 3, 1.0, 0.16); s.Set(3, 0, -1.5, 0.24); s.CX = 3.0; s.CY = -0.6; s.CT = 0.16;
                    s.Edge[0] = EdgeProfile.Round; s.EdgeWidth[0] = 0.24;
                    s.Edge[1] = EdgeProfile.Sharp; s.EdgeWidth[1] = 0.6;
                    break;
            }
            s.Normalize();
            return s;
        }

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
            s.PivotY = PivotY; s.PivotAngle = PivotAngle;
            s.Curved = Curved; s.CX = CX; s.CY = CY; s.CT = CT; s.Hinge = Hinge;
        }

        // ---------------- Geometry ----------------

        public double SideLength(int k)
        {
            if (Curved && k == 1)
            {
                var pl = SidePolyline(1);
                double len = 0;
                for (int i = 1; i < pl.Count; i++) len += Math.Sqrt((pl[i][0] - pl[i - 1][0]) * (pl[i][0] - pl[i - 1][0]) + (pl[i][1] - pl[i - 1][1]) * (pl[i][1] - pl[i - 1][1]));
                return len;
            }
            int j = (k + 1) % N;
            double dx = X[j] - X[k], dy = Y[j] - Y[k];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Area of the outline (m²), by the shoelace formula.</summary>
        public double Area() => Math.Abs(SignedArea());

        /// <summary>Shoelace area of the outline: positive when it runs counter-clockwise seen from +z.</summary>
        public double SignedArea()
        {
            double a = 0;
            if (!Curved) { for (int i = 0; i < N; i++) { int j = (i + 1) % N; a += X[i] * Y[j] - X[j] * Y[i]; } return a / 2; }
            var o = Outline(64);
            for (int i = 0; i < o.Count; i++) { int j = (i + 1) % o.Count; a += o[i][0] * o[j][1] - o[j][0] * o[i][1]; }
            return a / 2;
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
            if (Curved)
            {
                // Coons patch: the tip boundary (u = 1) is the curve instead of the straight line from corner 1 to 2
                CurvePoint(v, out double cx, out double cy, out _);
                x += u * (cx - (X[1] + (X[2] - X[1]) * v));
                y += u * (cy - (Y[1] + (Y[2] - Y[1]) * v));
            }
        }

        public double Thickness(double u, double v)
        {
            double t = (1 - u) * (1 - v) * T[0] + u * (1 - v) * T[1] + u * v * T[2] + (1 - u) * v * T[3];
            if (Curved) { CurvePoint(v, out _, out _, out double ct); t += u * (ct - (T[1] + (T[2] - T[1]) * v)); }
            return t;
        }

        /// <summary>The signed Jacobian of Point at (u, v) (positive where the patch keeps the outline's orientation
        /// counter-clockwise).</summary>
        public double SignedJacobian(double u, double v)
        {
            const double e = 1e-4;
            Point(u + e, v, out double x1, out double y1); Point(u - e, v, out double x0, out double y0);
            Point(u, v + e, out double x3, out double y3); Point(u, v - e, out double x2, out double y2);
            double ax = (x1 - x0) / (2 * e), ay = (y1 - y0) / (2 * e), bx = (x3 - x2) / (2 * e), by = (y3 - y2) / (2 * e);
            return ax * by - ay * bx;
        }

        double Jacobian(double u, double v) => Math.Abs(SignedJacobian(u, v));

        /// <summary>Distance from a point to side k (a segment).</summary>
        public double DistanceToSide(int k, double px, double py)
        {
            if (Curved && k == 1)
            {
                var pl = SidePolyline(1, 48);
                double best = double.MaxValue;
                for (int i = 1; i < pl.Count; i++) best = Math.Min(best, Segment(pl[i - 1][0], pl[i - 1][1], pl[i][0], pl[i][1], px, py));
                return best;
            }
            int j = (k + 1) % N;
            double ax = X[k], ay = Y[k], bx = X[j] - ax, by = Y[j] - ay;
            double len2 = bx * bx + by * by;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * bx + (py - ay) * by) / len2)) : 0;
            double dx = px - (ax + t * bx), dy = py - (ay + t * by);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        static double Segment(double ax, double ay, double bx, double by, double px, double py)
        {
            double ex = bx - ax, ey = by - ay, len2 = ex * ex + ey * ey;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * ex + (py - ay) * ey) / len2)) : 0;
            double dx = px - (ax + t * ex), dy = py - (ay + t * ey);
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

        /// <summary>The patch parameters (u, v) of a point in the outline (Newton's method from the nearest of a
        /// coarse grid of samples), clamped to 0-1.</summary>
        public void Locate(double x, double y, out double u, out double v)
        {
            u = 0.5; v = 0.5;
            double best = double.MaxValue;
            const int g = 8;
            for (int i = 0; i <= g; i++)
                for (int j = 0; j <= g; j++)
                {
                    Point((double)i / g, (double)j / g, out double px, out double py);
                    double d = (px - x) * (px - x) + (py - y) * (py - y);
                    if (d < best) { best = d; u = (double)i / g; v = (double)j / g; }
                }
            // keep off the edges of the patch, where a collapsed side makes the Jacobian vanish
            u = Math.Max(0.02, Math.Min(0.98, u)); v = Math.Max(0.02, Math.Min(0.98, v));
            for (int it = 0; it < 30; it++)
            {
                Point(u, v, out double px, out double py);
                double fx = px - x, fy = py - y;
                if (fx * fx + fy * fy < 1e-14) break;
                const double e = 1e-6;
                Point(u + e, v, out double ax, out double ay); Point(u, v + e, out double bx, out double by);
                double j11 = (ax - px) / e, j21 = (ay - py) / e, j12 = (bx - px) / e, j22 = (by - py) / e;
                double det = j11 * j22 - j12 * j21;
                if (Math.Abs(det) < 1e-12) break;
                double du = (j22 * fx - j12 * fy) / det, dv = (-j21 * fx + j11 * fy) / det;
                u = Math.Max(0, Math.Min(1, u - du)); v = Math.Max(0, Math.Min(1, v - dv));
            }
        }

        /// <summary>The thickness at a point of the outline.</summary>
        public double ThicknessAt(double x, double y)
        {
            Locate(x, y, out double u, out double v);
            return Thickness(u, v);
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
            if (double.IsNaN(PivotAngle) || Math.Abs(PivotAngle) > MaxPivotAngle + 1e-9) return $"The pivot's angle must be within {MaxPivotAngle}°";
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
            if (Curved)
            {
                if (double.IsNaN(CX) || double.IsNaN(CY) || double.IsNaN(CT)) return "Not a number";
                if (CT < MinThickness - 1e-9 || CT > MaxThickness + 1e-9) return $"Thickness must be {MinThickness}-{MaxThickness} m";
                if (Thickness(1, 0.25) < MinThickness / 2 || Thickness(1, 0.75) < MinThickness / 2) return "The curve's thickness goes below zero";
                // The surface mustn't fold over itself (a curve bent across the straight sides)
                double orient = SignedArea();
                const int n = 16;
                for (int i = 1; i < n; i++)
                    for (int j = 1; j < n; j++)
                        if (SignedJacobian((double)i / n, (double)j / n) * orient <= 0) return "The curve bends too far: it would cross the straight sides";
            }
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
            if (PivotAngle != 0) sb.Append(',').Append(F(PivotAngle));
            if (Curved) sb.Append('|').Append(F(CX)).Append(',').Append(F(CY)).Append(',').Append(F(CT)).Append(',').Append(Hinge);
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
            if (parts.Length > 2)
            {
                var pv = parts[2].Split(',');
                if (!P(pv[0], out s.PivotY) || (pv.Length > 1 && !P(pv[1], out s.PivotAngle)) || pv.Length > 2) return false;
            }
            if (parts.Length > 3)
            {
                var c = parts[3].Split(',');
                if (c.Length != 4 || !P(c[0], out s.CX) || !P(c[1], out s.CY) || !P(c[2], out s.CT) || !int.TryParse(c[3], out s.Hinge)) return false;
                s.Curved = true;
                s.Normalize();
            }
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
        /// <summary>Wings: each side's edge strip (and its wall), also in Edges. One object each, for textures.</summary>
        public readonly List<int>[] Side = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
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

        /// <summary>B9 Procedural Wings' edge texture layout: the strip wraps from the bottom's inner line, round the
        /// outside, to the top's inner line over these v values; walls (sides without an edge) use the bar between
        /// WallV0 and WallV1. One texture tile per metre along an edge, one per 4 m on the surface.</summary>
        public const double WrapV0 = -0.573, WrapV1 = -0.077, WallV0 = 0.185, WallV1 = 0.425, SurfaceTile = 4, EdgeTile = 1;

        /// <summary>
        /// The visible mesh, in regions with straight borders: the flat middle (Surface: a Coons grid inside the
        /// edges' inner lines) and, per side, its edge strip between the outline and the inner line (mitred where two
        /// edges meet) or, with no edge, its wall (Side[k]; all of them in Edges too). Heights come from
        /// WingShape.Surface, so the regions meet without gaps. flip mirrors it top to bottom (a mirror-symmetry
        /// counterpart). UVs: the surface in metres / SurfaceTile; edges along their length / EdgeTile and round the
        /// profile (WrapV0-WrapV1); walls bottom to top (WallV0-WallV1).
        /// </summary>
        public static MeshData Build(WingShape shape, bool flip, int bandSteps = 6, int midSteps = 12)
        {
            var s = shape.Clone();
            s.Normalize();
            var m = new MeshData();
            const int N = WingShape.N;
            bool ccw = s.SignedArea() >= 0;
            double orient = ccw ? 1 : -1;

            var zero = new bool[N];
            for (int k = 0; k < N; k++) zero[k] = s.SideLength(k) < WingShape.MinSide;
            int nu = midSteps, nv = s.Curved ? Math.Max(midSteps, 24) : midSteps;
            int Count(int k) => k == 0 || k == 2 ? nu : nv;

            // Outer polylines and the edge widths actually used (scaled down if the edges would overlap).
            var outer = new List<double[]>[N];
            for (int k = 0; k < N; k++) outer[k] = s.SidePolyline(k, 48); // the curve as DistanceToSide samples it
            var w = new double[N];
            for (int k = 0; k < N; k++) w[k] = !zero[k] && s.Edge[k] != EdgeProfile.None && s.EdgeWidth[k] > 0 ? s.EdgeWidth[k] : 0;
            List<double[]>[] inner = null;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                inner = InnerLines(outer, w, zero, orient);
                if (InnerValid(outer, inner, zero, orient)) break;
                for (int k = 0; k < N; k++) w[k] *= 0.85;
                if (attempt == 39) { for (int k = 0; k < N; k++) w[k] = 0; inner = InnerLines(outer, w, zero, orient); }
            }
            for (int k = 0; k < N; k++) s.EdgeWidth[k] = w[k] > 0 ? w[k] : s.EdgeWidth[k];
            for (int k = 0; k < N; k++) if (w[k] <= 0) s.Edge[k] = EdgeProfile.None;

            // Resample each side, outer and inner together (same segment and fraction: the strip's quads stay straight).
            var o = new double[N][][]; var inn = new double[N][][];
            for (int k = 0; k < N; k++) Resample(outer[k], inner[k], Count(k), out o[k], out inn[k]);

            double Z(double x, double y, bool top)
            {
                double t = s.ThicknessAt(x, y);
                s.Surface(x, y, t, out double tp, out double bt);
                double z = top ? tp : bt;
                return flip ? -z : z;
            }

            // ---- the flat middle: a Coons grid over the four inner lines ----
            var grid = new double[nu + 1, nv + 1][];
            for (int i = 0; i <= nu; i++)
                for (int j = 0; j <= nv; j++)
                {
                    double u = (double)i / nu, v = (double)j / nv;
                    var B = inn[0][i]; var T = inn[2][nu - i]; var L = inn[3][nv - j]; var R = inn[1][j];
                    var b0 = inn[0][0]; var b1 = inn[0][nu]; var t1 = inn[2][0]; var t0 = inn[2][nu];
                    double x = (1 - v) * B[0] + v * T[0] + (1 - u) * L[0] + u * R[0] - ((1 - u) * (1 - v) * b0[0] + u * (1 - v) * b1[0] + u * v * t1[0] + (1 - u) * v * t0[0]);
                    double y = (1 - v) * B[1] + v * T[1] + (1 - u) * L[1] + u * R[1] - ((1 - u) * (1 - v) * b0[1] + u * (1 - v) * b1[1] + u * v * t1[1] + (1 - u) * v * t0[1]);
                    grid[i, j] = new[] { x, y, Z(x, y, true), Z(x, y, false) };
                }
            var top = new int[nu + 1, nv + 1]; var bot = new int[nu + 1, nv + 1];
            for (int i = 0; i <= nu; i++)
                for (int j = 0; j <= nv; j++)
                {
                    var g = grid[i, j];
                    top[i, j] = m.Add(g[0], g[1], g[2], g[0] / SurfaceTile, g[1] / SurfaceTile);
                    bot[i, j] = m.Add(g[0], g[1], g[3], g[0] / SurfaceTile, g[1] / SurfaceTile);
                }
            bool upTop = !flip == ccw;
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    Quad(m.Surface, top[i, j], top[i + 1, j], top[i + 1, j + 1], top[i, j + 1], upTop);
                    Quad(m.Surface, bot[i, j], bot[i + 1, j], bot[i + 1, j + 1], bot[i, j + 1], !upTop);
                }

            // ---- edge strips: along the side (a), from the outline (b = 0) to the inner line (b = bandSteps) ----
            var fr = new double[bandSteps + 1];
            for (int b = 0; b <= bandSteps; b++) fr[b] = 1 - Math.Cos((double)b / bandSteps * Math.PI / 2); // denser outside
            // each strip's end lines (a = 0 and a = n), top and bottom heights, for the walls of neighbours
            var stripPts = new double[N][,][];
            for (int k = 0; k < N; k++)
            {
                if (zero[k] || w[k] <= 0) continue;
                int n = Count(k);
                var pts = new double[n + 1, bandSteps + 1][];
                double along = 0;
                for (int a = 0; a <= n; a++)
                {
                    if (a > 0) along += Dist(o[k][a], o[k][a - 1]);
                    for (int b = 0; b <= bandSteps; b++)
                    {
                        double x = o[k][a][0] + (inn[k][a][0] - o[k][a][0]) * fr[b], y = o[k][a][1] + (inn[k][a][1] - o[k][a][1]) * fr[b];
                        pts[a, b] = new[] { x, y, Z(x, y, true), Z(x, y, false), along };
                    }
                }
                stripPts[k] = pts;
                var it = new int[n + 1, bandSteps + 1]; var ib = new int[n + 1, bandSteps + 1];
                for (int a = 0; a <= n; a++)
                {
                    // round the profile: bottom from the inner line out, then the top back in
                    var cum = new double[2 * bandSteps + 2];
                    double total = 0;
                    var prof = new List<double[]>();
                    for (int b = bandSteps; b >= 0; b--) prof.Add(new[] { pts[a, b][0], pts[a, b][1], pts[a, b][3] });
                    for (int b = 0; b <= bandSteps; b++) prof.Add(new[] { pts[a, b][0], pts[a, b][1], pts[a, b][2] });
                    for (int q = 1; q < prof.Count; q++) { total += Dist3(prof[q], prof[q - 1]); cum[q] = total; }
                    double V(int q) => WrapV0 + (WrapV1 - WrapV0) * (total > 0 ? cum[q] / total : q / (double)(prof.Count - 1));
                    for (int b = 0; b <= bandSteps; b++)
                    {
                        var p = pts[a, b];
                        double uu = p[4] / EdgeTile;
                        ib[a, b] = m.Add(p[0], p[1], p[3], uu, V(bandSteps - b));
                        it[a, b] = m.Add(p[0], p[1], p[2], uu, V(bandSteps + 1 + b));
                    }
                }
                for (int a = 0; a < n; a++)
                    for (int b = 0; b < bandSteps; b++)
                    {
                        Quad(m.Side[k], it[a, b], it[a + 1, b], it[a + 1, b + 1], it[a, b + 1], upTop);
                        Quad(m.Side[k], ib[a, b], ib[a + 1, b], ib[a + 1, b + 1], ib[a, b + 1], !upTop);
                    }
            }

            // ---- walls on sides without an edge: along the side, through the neighbours' strip ends and the middle ----
            for (int k = 0; k < N; k++)
            {
                if (zero[k] || w[k] > 0) continue;
                var line = new List<double[]>(); // x, y, top z, bottom z
                int p = Prev(k, zero), q = Next(k, zero);
                if (stripPts[p] != null)
                {
                    int n = Count(p);
                    for (int b = 0; b <= bandSteps; b++) line.Add(stripPts[p][n, b]);
                }
                foreach (var g in Boundary(grid, k, nu, nv)) line.Add(g);
                if (stripPts[q] != null)
                    for (int b = bandSteps; b >= 0; b--) line.Add(stripPts[q][0, b]);
                double along = 0;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    var pa = line[i]; var pb = line[i + 1];
                    double len = Dist(pa, pb);
                    if (len < 1e-9) continue;
                    int a0 = m.Add(pa[0], pa[1], pa[3], along / EdgeTile, WallV0);
                    int b0 = m.Add(pb[0], pb[1], pb[3], (along + len) / EdgeTile, WallV0);
                    int b1 = m.Add(pb[0], pb[1], pb[2], (along + len) / EdgeTile, WallV1);
                    int a1 = m.Add(pa[0], pa[1], pa[2], along / EdgeTile, WallV1);
                    along += len;
                    // outward is to the right of travel when the outline runs counter-clockwise
                    if (ccw == flip) m.Side[k].AddRange(new[] { a0, b1, b0, a0, a1, b1 });
                    else m.Side[k].AddRange(new[] { a0, b0, b1, a0, b1, a1 });
                }
            }
            for (int k = 0; k < N; k++) m.Edges.AddRange(m.Side[k]);
            return m;
        }

        static double Dist(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
        static double Dist3(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

        static int Prev(int k, bool[] zero) { int p = (k + 3) % 4; while (zero[p]) p = (p + 3) % 4; return p; }
        static int Next(int k, bool[] zero) { int q = (k + 1) % 4; while (zero[q]) q = (q + 1) % 4; return q; }

        /// <summary>The middle grid's points along side k, in the side's direction (x, y, top z, bottom z).</summary>
        static IEnumerable<double[]> Boundary(double[,][] g, int k, int nu, int nv)
        {
            switch (k)
            {
                case 0: for (int i = 0; i <= nu; i++) yield return g[i, 0]; break;
                case 1: for (int j = 0; j <= nv; j++) yield return g[nu, j]; break;
                case 2: for (int i = nu; i >= 0; i--) yield return g[i, nv]; break;
                default: for (int j = nv; j >= 0; j--) yield return g[0, j]; break;
            }
        }

        /// <summary>Each side's inner line: its outline moved inward by its edge width (0: on the outline), each point
        /// where neighbouring offset lines cross (mitres), within a side and with the neighbouring sides. A side of
        /// zero length gets the single point where its neighbours' lines cross.</summary>
        static List<double[]>[] InnerLines(List<double[]>[] outer, double[] w, bool[] zero, double orient)
        {
            const int N = WingShape.N;
            // offset lines per segment: point and direction
            var lines = new List<double[]>[N];
            for (int k = 0; k < N; k++)
            {
                lines[k] = new List<double[]>();
                if (zero[k]) continue;
                var pl = outer[k];
                for (int i = 0; i + 1 < pl.Count; i++)
                {
                    double dx = pl[i + 1][0] - pl[i][0], dy = pl[i + 1][1] - pl[i][1], len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1e-12) { dx = 1; dy = 0; len = 1; }
                    dx /= len; dy /= len;
                    double nx = -dy * orient, ny = dx * orient; // inward (left when counter-clockwise)
                    lines[k].Add(new[] { pl[i][0] + nx * w[k], pl[i][1] + ny * w[k], dx, dy, nx, ny });
                }
            }
            var result = new List<double[]>[N];
            var trimEnd = new bool[N]; var trimStart = new bool[N];
            for (int k = 0; k < N; k++)
            {
                result[k] = new List<double[]>();
                if (zero[k]) continue;
                var L = lines[k];
                int p = Prev(k, zero), q = Next(k, zero);
                var lp = lines[p][lines[p].Count - 1]; var lq = lines[q][0];
                result[k].Add(Cross(lp, L[0], outer[k][0], w[k]));
                for (int i = 1; i < L.Count; i++) result[k].Add(Cross(L[i - 1], L[i], outer[k][i], w[k]));
                result[k].Add(Cross(L[L.Count - 1], lq, outer[k][outer[k].Count - 1], w[k]));
                // A curved side's inner line can run past a neighbour's (a wide edge on a tight curve): trim it where it
                // crosses the neighbour's offset line; the points past that collapse onto the crossing.
                trimEnd[k] = Trim(result[k], lq, true);
                trimStart[k] = Trim(result[k], lp, false);
            }
            // a trimmed end is where the neighbour's inner line starts too
            for (int k = 0; k < N; k++)
            {
                if (zero[k]) continue;
                int q = Next(k, zero);
                if (trimEnd[k]) result[q][0] = result[k][result[k].Count - 1];
                else if (trimStart[q]) result[k][result[k].Count - 1] = result[q][0];
            }
            for (int k = 0; k < N; k++)
                if (zero[k])
                {
                    var pt = result[Prev(k, zero)][result[Prev(k, zero)].Count - 1];
                    result[k].Add(pt); result[k].Add(pt);
                }
            return result;
        }

        /// <summary>Collapses the points of an inner line that lie outside a neighbour's offset line (line: point,
        /// direction, inward normal) onto where the line crosses it; fromEnd: the next side's (checked from the end).</summary>
        static bool Trim(List<double[]> pts, double[] line, bool fromEnd)
        {
            int n = pts.Count;
            if (n < 3) return false;
            double Side(double[] p) => (p[0] - line[0]) * line[4] + (p[1] - line[1]) * line[5];
            // walk from the shared corner inward until a point is inside the neighbour's line
            int first = fromEnd ? n - 2 : 1, step = fromEnd ? -1 : 1, last = fromEnd ? 0 : n - 1;
            int i = first;
            while (i != last && Side(pts[i]) < -1e-9) i += step;
            if (i == first) return false;
            // pts[i] is inside, pts[i - step] outside: the crossing between them
            var a = pts[i]; var b = pts[i - step];
            double sa = Side(a), sb = Side(b), f = sa / (sa - sb);
            var c = new[] { a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f };
            for (int j = i - step; j != (fromEnd ? n : -1); j -= step) pts[j] = c;
            return true;
        }

        /// <summary>Where two offset lines cross; if they're parallel, the point offset straight in.</summary>
        static double[] Cross(double[] a, double[] b, double[] at, double wk)
        {
            double den = a[2] * b[3] - a[3] * b[2];
            if (Math.Abs(den) < 1e-6) return new[] { at[0] + b[4] * wk, at[1] + b[5] * wk };
            double t = ((b[0] - a[0]) * b[3] - (b[1] - a[1]) * b[2]) / den;
            return new[] { a[0] + a[2] * t, a[1] + a[3] * t };
        }

        /// <summary>The inner lines keep each segment's direction and the outline's turning sense (no edges overlap).</summary>
        static bool InnerValid(List<double[]>[] outer, List<double[]>[] inner, bool[] zero, double orient)
        {
            var poly = new List<double[]>();
            for (int k = 0; k < WingShape.N; k++)
            {
                if (zero[k]) continue;
                for (int i = 0; i + 1 < outer[k].Count; i++)
                {
                    double ox = outer[k][i + 1][0] - outer[k][i][0], oy = outer[k][i + 1][1] - outer[k][i][1];
                    double ix = inner[k][i + 1][0] - inner[k][i][0], iy = inner[k][i + 1][1] - inner[k][i][1];
                    bool collapsed = ix * ix + iy * iy < 1e-14; // trimmed onto a neighbour's line
                    if (!collapsed && ox * ix + oy * iy <= 1e-9 * Math.Max(1, ox * ox + oy * oy) && ox * ox + oy * oy > 1e-12) { LastInvalid = $"side {k} segment {i}"; return false; }
                    poly.Add(inner[k][i]);
                }
            }
            double area = 0;
            for (int i = 0; i < poly.Count; i++) { int j = (i + 1) % poly.Count; area += poly[i][0] * poly[j][1] - poly[j][0] * poly[i][1]; }
            if (!(area * orient > 1e-6)) { LastInvalid = "area"; return false; }
            return true;
        }

        /// <summary>Why the last inner-line check failed (tests).</summary>
        public static string LastInvalid;

        /// <summary>Resamples a side's outline and inner line to n segments, evenly along the outline; each inner point
        /// is on the inner segment that matches its outer segment, at the same fraction.</summary>
        static void Resample(List<double[]> outer, List<double[]> inner, int n, out double[][] o, out double[][] inn)
        {
            o = new double[n + 1][]; inn = new double[n + 1][];
            var cum = new double[outer.Count];
            for (int i = 1; i < outer.Count; i++) cum[i] = cum[i - 1] + Dist(outer[i], outer[i - 1]);
            double total = cum[outer.Count - 1];
            int seg = 0;
            for (int a = 0; a <= n; a++)
            {
                double target = total * a / n;
                while (seg < outer.Count - 2 && cum[seg + 1] < target) seg++;
                double segLen = cum[seg + 1] - cum[seg];
                double f = segLen > 1e-12 ? Math.Max(0, Math.Min(1, (target - cum[seg]) / segLen)) : (double)a / n;
                if (total <= 1e-12) f = (double)a / n;
                o[a] = new[] { outer[seg][0] + (outer[seg + 1][0] - outer[seg][0]) * f, outer[seg][1] + (outer[seg + 1][1] - outer[seg][1]) * f };
                inn[a] = new[] { inner[seg][0] + (inner[seg + 1][0] - inner[seg][0]) * f, inner[seg][1] + (inner[seg + 1][1] - inner[seg][1]) * f };
            }
        }

        static void Quad(List<int> t, int a, int b, int c, int d, bool up)
        {
            // Unity's face normal is Cross(b - a, c - a): for a quad a-b-c-d going counter-clockwise seen from +z,
            // (a, b, c) faces +z (checked by the tests: every face points outward).
            if (up) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            else { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
        }

        /// <summary>The collision hull: the outline at ±(corner thickness)/2, 8 points, as a closed convex prism
        /// (12 triangles; a zero-length side just gives degenerate ones).</summary>
        public static MeshData Hull(WingShape s, bool flip)
        {
            var m = new MeshData();
            if (s.Curved)
            {
                // a prism over the outline (the curve in 8 steps); the convex collider wraps it
                const int steps = 8;
                var pts = new List<double[]>();
                pts.Add(new[] { s.X[0], s.Y[0], s.T[0] });
                pts.Add(new[] { s.X[1], s.Y[1], s.T[1] });
                for (int i = 1; i < steps; i++) { s.CurvePoint((double)i / steps, out double x, out double y, out double t); pts.Add(new[] { x, y, t }); }
                pts.Add(new[] { s.X[3], s.Y[3], s.T[3] });
                int n = pts.Count;
                foreach (var p in pts) m.Add(p[0], p[1], (flip ? -1 : 1) * p[2] / 2, 0, 0);
                foreach (var p in pts) m.Add(p[0], p[1], (flip ? 1 : -1) * p[2] / 2, 0, 0);
                bool ccw = s.SignedArea() > 0;
                for (int i = 1; i + 1 < n; i++)
                {
                    // top (+z unless flipped) and bottom fans from point 0
                    bool up = !flip == ccw;
                    if (up) m.Surface.AddRange(new[] { 0, i, i + 1, n, n + i + 1, n + i });
                    else m.Surface.AddRange(new[] { 0, i + 1, i, n, n + i, n + i + 1 });
                }
                for (int k = 0; k < n; k++)
                {
                    int j = (k + 1) % n;
                    bool outRight = ccw == !flip;
                    if (outRight) m.Surface.AddRange(new[] { k, j + n, j, k, k + n, j + n });
                    else m.Surface.AddRange(new[] { k, j, j + n, k, j + n, k + n });
                }
                return m;
            }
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
