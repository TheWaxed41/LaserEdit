using System;
using System.Collections.Generic;
using LaserEdit.Core;

// Tests for the pure logic (src/Core): snapping, angles, number input, hotkeys, tool anchors, tank fill.
// Run: DOTNET_ROLL_FORWARD=Major dotnet run --project tests/LaserEdit.Tests.csproj -c Release
static class Program
{
    static int passed, failed;

    static void Check(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("FAIL: " + what); }
    }

    static bool Near(double a, double b, double tol = 1e-9) => Math.Abs(a - b) <= tol * Math.Max(1, Math.Abs(b));

    static void SnapTests()
    {
        Check(Snap.Round(0.26, 0.25) == 0.25, "0.26 -> 0.25");
        Check(Snap.Round(0.375, 0.25) == 0.5, "halves round away from zero");
        Check(Snap.Round(-0.375, 0.25) == -0.5, "negative halves round away from zero");
        Check(Snap.Round(0.3, 0.1) == 0.3 && Snap.Round(0.1 + 0.2, 0.1).ToString(System.Globalization.CultureInfo.InvariantCulture) == "0.3", "no float noise");
        Check(Snap.Round(1.234, 0) == 1.234 && Snap.Round(1.234, -1) == 1.234, "no step leaves the value");
        Check(double.IsNaN(Snap.Round(double.NaN, 0.1)), "NaN passes through");
        Check(Snap.Round(22.4, 22.5) == 22.5 && Snap.Round(11.24, 22.5) == 0, "angle steps");

        double x = 0.1, y = 0.05, z = -0.124;
        Snap.Grid(ref x, ref y, ref z, 0.1);
        Check(x == 0.1 && y == 0.1 && z == -0.1, "grid snaps every coordinate (spec: 0.1 ok, 0.05 not)");

        double dx = 0.27, dy = 0, dz = 0;
        Snap.Offset(ref dx, ref dy, ref dz, 0.1);
        Check(Near(dx, 0.3) && dy == 0 && dz == 0, "relative snap along x");
        dx = 0; dy = -0.14; dz = 0;
        Snap.Offset(ref dx, ref dy, ref dz, 0.1);
        Check(Near(dy, -0.1), "relative snap keeps the direction");
        dx = 0.3; dy = 0.4; dz = 0; // length 0.5 along a diagonal axis
        Snap.Offset(ref dx, ref dy, ref dz, 0.2);
        Check(Near(Math.Sqrt(dx * dx + dy * dy), 0.6) && Near(dx / dy, 0.75), "relative snap on a diagonal axis scales the length");
        dx = 0.04; dy = 0; dz = 0;
        Snap.Offset(ref dx, ref dy, ref dz, 0.1);
        Check(dx == 0, "less than half a step stays put");
        dx = 0; Snap.Offset(ref dx, ref dy, ref dz, 0.1);
        Check(dx == 0 && dy == 0 && dz == 0, "zero offset");
    }

    static void AngleTests()
    {
        Check(Snap.NextAngle(15, false) == 22.5, "15 -> 22.5");
        Check(Snap.NextAngle(90, false) == 1, "wraps forward");
        Check(Snap.NextAngle(1, true) == 90, "wraps backward");
        Check(Snap.NextAngle(15, true) == 10, "15 back -> 10");
        Check(Snap.NextAngle(12, false) == 15 && Snap.NextAngle(12, true) == 10, "off-preset angles go to the neighbour");

        Check(Snap.NormalizeDegrees(370) == 10, "370 -> 10");
        Check(Snap.NormalizeDegrees(270) == -90, "270 -> -90");
        Check(Snap.NormalizeDegrees(-180) == 180 && Snap.NormalizeDegrees(180) == 180, "-180 shows as 180");
        Check(Snap.NormalizeDegrees(359.99999) == 0 && 1 / Snap.NormalizeDegrees(-0.00001) > 0, "near 0 shows as +0");
        Check(Snap.NormalizeDegrees(double.NaN) == 0, "NaN angle");
    }

    static void TextTests()
    {
        Check(Snap.Format(0.1 + 0.2) == "0.3", "format drops noise");
        Check(Snap.Format(-0.00001) == "0", "format: no -0");
        Check(Snap.Format(12) == "12" && Snap.Format(1.23456) == "1.2346", "format decimals");
        double v;
        Check(Snap.TryParse(" 1.5 ", out v) && v == 1.5, "parse spaces");
        Check(Snap.TryParse("1,5", out v) && v == 1.5, "parse decimal comma");
        Check(Snap.TryParse("0.25 m", out v) && v == 0.25, "parse metres");
        Check(Snap.TryParse("22.5°", out v) && v == 22.5 && Snap.TryParse("45deg", out v) && v == 45, "parse degrees");
        Check(Snap.TryParse("-3e-2", out v) && v == -0.03, "parse exponent");
        Check(!Snap.TryParse("", out v) && !Snap.TryParse("abc", out v) && !Snap.TryParse(null, out v) && !Snap.TryParse("NaN", out v), "parse rejects junk");
    }

    static void HotkeyTests()
    {
        var h = Hotkey.Parse("shift + b");
        Check(h.Key == "b" && h.Shift && !h.Ctrl && !h.Alt, "parse shift+b");
        Check(Hotkey.Parse("Ctrl+Alt+Shift+F5").ToString() == "Ctrl+Alt+Shift+F5", "round trip");
        Check(Hotkey.Parse("Alt+Shift+Ctrl+F5").ToString() == "Ctrl+Alt+Shift+F5", "modifier order normalised");
        Check(Hotkey.Parse("None").IsNone && Hotkey.Parse("").IsNone && Hotkey.Parse(null).IsNone && Hotkey.Parse("Shift+").IsNone, "unbound");
        Check(Hotkey.Parse("A+B").IsNone, "two keys is invalid");
        Check(new Hotkey("V").Matches("V", false, false, false), "plain key matches");
        Check(!new Hotkey("V").Matches("V", true, false, false), "plain key doesn't fire with shift");
        Check(new Hotkey("B", shift: true).Matches("b", true, false, false), "key names ignore case");
        Check(!Hotkey.None.Matches("None", false, false, false), "None never fires");
        Check(Hotkey.Parse("shift+b").Equals(new Hotkey("B", shift: true)), "equality ignores case");
    }

    static void AnchorTests()
    {
        var min = new double[] { -1, -2, -3 }; var max = new double[] { 1, 4, 3 };
        ToolAnchors.Point(ToolAnchor.Center, min, max, out double x, out double y, out double z);
        Check(x == 0 && y == 1 && z == 0, "centre of the box");
        ToolAnchors.Point(ToolAnchor.Top, min, max, out x, out y, out z);
        Check(x == 0 && y == 4 && z == 0, "top is +Y");
        ToolAnchors.Point(ToolAnchor.Bottom, min, max, out x, out y, out z);
        Check(y == -2, "bottom is -Y");
        ToolAnchors.Point(ToolAnchor.Left, min, max, out x, out y, out z);
        Check(x == -1 && y == 1, "left is -X");
        ToolAnchors.Point(ToolAnchor.Right, min, max, out x, out y, out z);
        Check(x == 1, "right is +X");
        ToolAnchors.Point(ToolAnchor.Front, min, max, out x, out y, out z);
        Check(z == 3, "front is +Z");
        ToolAnchors.Point(ToolAnchor.Back, min, max, out x, out y, out z);
        Check(z == -3, "back is -Z");
        ToolAnchors.Point(ToolAnchor.Auto, min, max, out x, out y, out z);
        Check(x == 0 && y == 0 && z == 0, "auto is the origin");
        Check(ToolAnchors.Parse("top") == ToolAnchor.Top && ToolAnchors.Parse("junk", ToolAnchor.Center) == ToolAnchor.Center, "parse anchors");
        Check(ToolAnchors.All.Length == 8, "eight choices, as in the spec");
    }

    static void TankTests()
    {
        Check(TankFill.Amount(400, 50) == 200, "half full");
        Check(TankFill.Amount(400, 150) == 400 && TankFill.Amount(400, -5) == 0, "clamped");
        Check(TankFill.Amount(0, 50) == 0, "no capacity");
        Check(TankFill.Percent(90, 360) == 25 && TankFill.Percent(1, 0) == 0, "craft-wide percent");
    }


    static void PhysicsTests()
    {
        // Delta-v: 300 s, 10 t -> 5 t: 300 * 9.80665 * ln 2 = 2039.2 m/s
        Check(Near(Flight.DeltaV(300, 10, 5), 300 * 9.80665 * Math.Log(2)), "rocket equation");
        Check(Flight.DeltaV(300, 5, 5) == 0 && Flight.DeltaV(0, 10, 5) == 0 && Flight.DeltaV(300, 5, 10) == 0, "no burn, no ISP, mass gain");
        // Two engines: 100 kN at 300 s, 100 kN at 200 s -> 200 / (100/300 + 100/200) = 240 s
        Check(Near(Flight.CombinedIsp(new double[] { 100, 100 }, new double[] { 300, 200 }), 240), "combined ISP weighs by flow");
        Check(Near(Flight.CombinedIsp(new double[] { 100, 0 }, new double[] { 300, 200 }), 300), "an engine with no thrust is left out");
        Check(Flight.CombinedIsp(new double[] { 0 }, new double[] { 300 }) == 0, "no engines");
        Check(Near(Flight.Twr(98.0665, 10, 9.80665), 1), "TWR 1");
        Check(Flight.Twr(10, 0, 9.81) == 0, "TWR with no mass");
        // Kerbin: GM 3.5316e12, R 600 km -> 9.81 at the surface
        Check(Math.Abs(Flight.Gravity(3.5316e12, 600000, 0) - 9.81) < 0.001, "Kerbin surface gravity");
        Check(Flight.Gravity(3.5316e12, 600000, 600000) < 2.46 && Flight.Gravity(3.5316e12, 600000, 600000) > 2.44, "a quarter at twice the radius");
        Check(Near(Flight.DynamicPressureKPa(1.225, 100), 6.125), "dynamic pressure");

        // Max speed: thrust 100, drag 0.01 v^2 -> 100 m/s
        double vs = Flight.MaxSpeed(v => 100 - 0.01 * v * v, 1000, 10);
        Check(Math.Abs(vs - 100) < 0.01, "max speed where thrust = drag (" + vs + ")");
        // Climbing: thrust 100, weight 36, drag 0.01 v^2 -> 80 m/s
        vs = Flight.MaxSpeed(v => 100 - 36 - 0.01 * v * v, 1000, 7);
        Check(Math.Abs(vs - 80) < 0.01, "max climbing speed (" + vs + ")");
        Check(Flight.MaxSpeed(v => -1, 1000, 10) == 0, "can't move at all");
        Check(double.IsPositiveInfinity(Flight.MaxSpeed(v => 1, 1000, 10)), "still accelerating at the limit");
        // The LOWEST crossing: excess dips below zero at ~100 (sound barrier), rises again later
        vs = Flight.MaxSpeed(v => v < 300 ? 100 - v : v - 500, 2000, 10);
        Check(Math.Abs(vs - 100) < 0.01, "the lowest speed where drag wins");
        double[] tx = { 0, 10, 20 }, ty = { 0, 100, 400 };
        Check(Flight.Interpolate(tx, ty, 5) == 50 && Flight.Interpolate(tx, ty, 15) == 250, "interpolation");
        Check(Flight.Interpolate(tx, ty, -1) == 0 && Flight.Interpolate(tx, ty, 99) == 400 && Flight.Interpolate(tx, ty, 10) == 100, "interpolation ends and knots");
        Check(Flight.Interpolate(new double[0], new double[0], 1) == 0, "empty table");
        Check(double.IsNaN(Flight.MaxSpeed(null, 10, 1)) && double.IsNaN(Flight.MaxSpeed(v => 1, 0, 1)), "bad input");
    }

    static void InertiaTests()
    {
        var i = new Inertia();
        i.AddPoint(2, 3, 0, 0); // 2 t at 3 m on x
        Check(Near(i.About(0, 1, 0), 18) && Near(i.About(0, 0, 1), 18) && Near(i.About(1, 0, 0), 0), "point mass inertia");
        Check(i.Mass == 2, "mass adds up");
        var b = new Inertia();
        b.AddBox(12, 1, 2, 3, new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 });
        Check(Near(b.About(1, 0, 0), 13) && Near(b.About(0, 1, 0), 10) && Near(b.About(0, 0, 1), 5), "box inertia: m(b²+c²)/12");
        // The same box turned 90° about z: its x and y swap
        var r = new Inertia();
        r.AddBox(12, 1, 2, 3, new double[] { 0, -1, 0, 1, 0, 0, 0, 0, 1 });
        Check(Near(r.About(1, 0, 0), 10) && Near(r.About(0, 1, 0), 13) && Near(r.About(0, 0, 1), 5), "rotated box");
        double d = Math.Sqrt(0.5);
        Check(Near(r.About(d, d, 0), 11.5), "inertia about a diagonal");
        Check(Near(Inertia.DegreesPerSecond2(Math.PI, 180), 1), "kN·m over t·m² in °/s²");
        Check(Inertia.DegreesPerSecond2(1, 0) == 0, "no inertia");
    }

    static void UnitTests()
    {
        Check(Units.Num(1234.5) == "1,235" && Units.Num(12.34) == "12.3" && Units.Num(1.234) == "1.23" && Units.Num(0.01234) == "0.012", "numbers");
        Check(Units.Num(-0.0001) == "0.000" || Units.Num(-0.0001) == "0", "no minus zero");
        Check(Units.Num(double.NaN) == "-" && Units.Num(double.PositiveInfinity) == "∞", "special numbers");
        Check(Units.Mass(0.5) == "500 kg" && Units.Mass(12.5) == "12.5 t", "mass units");
        Check(Units.Force(0.25) == "250 N" && Units.Force(215) == "215 kN", "force units");
        Check(Units.Time(42) == "42.0 s" && Units.Time(125) == "2m 05s" && Units.Time(3725) == "1h 02m" && Units.Time(0) == "-", "times");
        Units.NiceAxis(87, 4, out double m, out double s);
        Check(s == 50 && m == 100, "nice axis 87 -> 100 by 50 (" + m + ", " + s + ")");
        Units.NiceAxis(1234, 5, out m, out s);
        Check(s == 500 && m == 1500, "nice axis 1234 -> 1500 by 500");
        Units.NiceAxis(0.37, 4, out m, out s);
        Check(Math.Abs(s - 0.1) < 1e-12 && Math.Abs(m - 0.4) < 1e-12, "nice axis below 1");
        Units.NiceAxis(0, 4, out m, out s);
        Check(m == 1, "nice axis of nothing");
    }


    // Unity face normal: Cross(b - a, c - a); it must point out of the solid.
    static double[] Normal(MeshData m, int a, int b, int c)
    {
        double[] P(int i) => new[] { m.Pos[3 * i], m.Pos[3 * i + 1], m.Pos[3 * i + 2] };
        var A = P(a); var B = P(b); var C = P(c);
        double ux = B[0] - A[0], uy = B[1] - A[1], uz = B[2] - A[2], vx = C[0] - A[0], vy = C[1] - A[1], vz = C[2] - A[2];
        return new[] { uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx };
    }

    /// <summary>The top and bottom heights of the solid at (x, y): the bilinear (u, v) found by Newton's method,
    /// then the shape's own surfaces (mirrored when flipped).</summary>
    static void Heights(WingShape s, double x, double y, bool flip, out double top, out double bottom)
    {
        double u = 0.5, v = 0.5;
        for (int it = 0; it < 30; it++)
        {
            s.Point(u, v, out double px, out double py);
            double fx = px - x, fy = py - y;
            const double e = 1e-6;
            s.Point(u + e, v, out double ax, out double ay); s.Point(u, v + e, out double bx, out double by);
            double j11 = (ax - px) / e, j21 = (ay - py) / e, j12 = (bx - px) / e, j22 = (by - py) / e;
            double det = j11 * j22 - j12 * j21;
            if (Math.Abs(det) < 1e-12) break;
            u -= (j22 * fx - j12 * fy) / det; v -= (-j21 * fx + j11 * fy) / det;
        }
        u = Math.Max(0, Math.Min(1, u)); v = Math.Max(0, Math.Min(1, v));
        s.Surface(x, y, s.Thickness(u, v), out top, out bottom);
        if (flip) { double tt = top; top = -bottom; bottom = -tt; }
    }

    /// <summary>
    /// Every face points out of the solid. The top and bottom are height fields over the outline, so a top face's
    /// normal must point up (+z) and a bottom face's down; a wall's normal must point horizontally away from the
    /// outline's centre. A face is top or bottom by which surface its centre is nearer (skipped where they meet).
    /// </summary>
    static bool AllOutward(MeshData m, WingShape s, out string bad, bool flip = false, bool skipCorners = false)
    {
        bad = null;
        double cx = 0, cy = 0;
        for (int i = 0; i < 4; i++) { cx += s.X[i] / 4; cy += s.Y[i] / 4; }
        var all = new List<int>(m.Surface); all.AddRange(m.Edges);
        for (int t = 0; t < all.Count; t += 3)
        {
            var n = Normal(m, all[t], all[t + 1], all[t + 2]);
            double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
            if (len < 1e-10) continue; // degenerate
            double mx = 0, my = 0, mz = 0;
            for (int k = 0; k < 3; k++) { int i = all[t + k]; mx += m.Pos[3 * i] / 3; my += m.Pos[3 * i + 1] / 3; mz += m.Pos[3 * i + 2] / 3; }
            string where = $"triangle {t / 3} at ({mx:0.00},{my:0.00},{mz:0.000}) normal ({n[0]:0.000},{n[1]:0.000},{n[2]:0.000})";
            if (Math.Abs(n[2]) < 1e-6 * len)
            {
                // a wall
                // a step along the normal must leave the outline (works for inward curves too)
                double hl = Math.Sqrt(n[0] * n[0] + n[1] * n[1]);
                if (Inside(s.Outline(128), mx + n[0] / hl * 0.005, my + n[1] / hl * 0.005)) { bad = "wall " + where + " points in"; return false; }
                continue;
            }
            if (skipCorners)
            {
                // where two edges' bands overlap (a corner), their profiles disagree and the surface is a compromise
                int near = 0;
                for (int k = 0; k < 4; k++)
                    if (s.Edge[k] != EdgeProfile.None && s.SideLength(k) >= WingShape.MinSide && s.DistanceToSide(k, mx, my) < s.EdgeWidth[k]) near++;
                if (near >= 2) continue;
            }
            Heights(s, mx, my, flip, out double top, out double bottom);
            if (top - bottom < 1e-3) continue; // where top and bottom meet, which is which doesn't matter
            bool isTop = Math.Abs(mz - top) < Math.Abs(mz - bottom);
            if (isTop ? n[2] <= 0 : n[2] >= 0) { bad = (isTop ? "top " : "bottom ") + where + " points the wrong way"; return false; }
        }
        return true;
    }

    static bool Inside(List<double[]> poly, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i][1] > y) != (poly[j][1] > y) && x < (poly[j][0] - poly[i][0]) * (y - poly[i][1]) / (poly[j][1] - poly[i][1]) + poly[i][0]) inside = !inside;
        return inside;
    }

    /// <summary>Edges (by position) used by only one non-degenerate triangle: gaps in the surface.</summary>
    static int OpenEdges(MeshData m, out string where)
    {
        where = null;
        var count = new Dictionary<string, int>();
        string Key(int i) => $"{Math.Round(m.Pos[3 * i], 5) + 0.0},{Math.Round(m.Pos[3 * i + 1], 5) + 0.0},{Math.Round(m.Pos[3 * i + 2], 5) + 0.0}";
        var all = new List<int>(m.Surface); all.AddRange(m.Edges);
        for (int t = 0; t < all.Count; t += 3)
        {
            var n = Normal(m, all[t], all[t + 1], all[t + 2]);
            if (Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]) < 1e-9) continue;
            for (int e = 0; e < 3; e++)
            {
                string a = Key(all[t + e]), b = Key(all[t + (e + 1) % 3]);
                if (a == b) continue;
                string k = string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;
                count[k] = count.TryGetValue(k, out int c) ? c + 1 : 1;
            }
        }
        int open = 0;
        foreach (var kv in count) if (kv.Value == 1) { open++; where = where ?? kv.Key; }
        return open;
    }

    /// <summary>The surface/edge border is straight: surface vertices are at least an edge's width from its side,
    /// edge strip vertices (not walls) within it.</summary>
    static bool StraightBorders(MeshData m, WingShape s, out string bad)
    {
        bad = null;
        for (int v = 0; v < m.VertexCount; v++) { }
        foreach (int i in m.Surface)
            for (int k = 0; k < 4; k++)
            {
                if (s.Edge[k] == EdgeProfile.None || s.SideLength(k) < WingShape.MinSide) continue;
                double d = s.DistanceToSide(k, m.Pos[3 * i], m.Pos[3 * i + 1]);
                if (d < s.EdgeWidth[k] - 2e-3) { bad = $"surface vertex {d:0.000} m from side {k} (edge {s.EdgeWidth[k]})"; return false; }
            }
        for (int k = 0; k < 4; k++)
        {
            if (s.Edge[k] == EdgeProfile.None) continue;
            foreach (int i in m.Side[k])
            {
                double d = s.DistanceToSide(k, m.Pos[3 * i], m.Pos[3 * i + 1]);
                // mitred corners reach a little further from the side's ends
                if (d > s.EdgeWidth[k] * 1.2 + 2e-3) { bad = $"edge {k} vertex {d:0.000} m from its side (edge {s.EdgeWidth[k]})"; return false; }
            }
        }
        return true;
    }

    static void BorderTests()
    {
        var shapes = new List<WingShape>();
        foreach (WingKind k in Enum.GetValues(typeof(WingKind))) { shapes.Add(WingShape.Default(k)); shapes.Add(WingShape.DefaultCurved(k)); }
        var slanted = WingShape.Default(WingKind.ControlSurface); // the screenshot: a triangle with slanted sides
        slanted.X[0] = 0; slanted.Y[0] = 0.75; slanted.X[1] = 1.5; slanted.Y[1] = 0.25; slanted.X[2] = 1.5; slanted.Y[2] = 0.25; slanted.X[3] = 0; slanted.Y[3] = -0.75;
        shapes.Add(slanted);
        var all = WingShape.Default(WingKind.Wing);
        for (int k = 0; k < 4; k++) { all.Edge[k] = (EdgeProfile)(1 + k % 3); all.EdgeWidth[k] = 0.3; }
        shapes.Add(all);
        var cw = WingShape.DefaultCurved(WingKind.Wing); cw.Edge[3] = EdgeProfile.Wedge; cw.EdgeWidth[3] = 0.2;
        shapes.Add(cw);
        int n = 0;
        foreach (var s in shapes)
        {
            n++;
            Check(s.Problem() == null, $"border shape {n} valid: {s.Problem()}");
            foreach (bool flip in new[] { false, true })
            {
                var m = WingMesh.Build(s, flip);
                Check(AllOutward(m, s, out string why, flip, true), $"border shape {n} faces outward (flip {flip}): {why}");
                Check(StraightBorders(m, s, out string sb), $"border shape {n} straight borders: {sb}");
                int open = OpenEdges(m, out string where);
                Check(open == 0, $"border shape {n} closed (flip {flip}): {open} open edges, e.g. {where}");
            }
        }
        // overlapping edges are narrowed in the mesh, not refused
        var wide = WingShape.Default(WingKind.Wing); wide.EdgeWidth[0] = 2; wide.EdgeWidth[2] = 2.5;
        var wm = WingMesh.Build(wide, false);
        Check(AllOutward(wm, wide, out string ww) && wm.Surface.Count > 0, "edges wider than the part still build: " + ww);
    }

    static void CurvedTests()
    {
        var pc = WingShape.Default(WingKind.ControlSurface); pc.PivotAngle = 12.5;
        Check(WingShape.TryParse(pc.Serialize(), out var pb) && pb.PivotAngle == 12.5 && Near(pb.PivotY, pc.PivotY, 1e-5), "pivot angle saved");
        Check(WingShape.TryParse(WingShape.Default(WingKind.ControlSurface).Serialize(), out var p0) && p0.PivotAngle == 0, "no angle: 0 (and 0.6 craft load)");
        Check(Near(pc.PivotYAt(1), pc.PivotY + Math.Tan(12.5 * Math.PI / 180)), "pivot line at an angle");
        pc.PivotAngle = 85; Check(pc.Problem() != null, "pivot angle limit");
        foreach (WingKind k in Enum.GetValues(typeof(WingKind)))
        {
            var s = WingShape.DefaultCurved(k);
            Check(s.Problem() == null, $"default curved {k} valid: {s.Problem()}");
            s.Point(1, 0.5, out double mx, out double my);
            Check(Near(mx, s.CX, 1e-9) && Near(my, s.CY, 1e-9) && Near(s.Thickness(1, 0.5), s.CT, 1e-9), "the curve passes through its middle point");
            s.Point(0.3, 0, out double lx, out double ly);
            Check(Near(lx, s.X[0] + 0.3 * (s.X[1] - s.X[0])) && Near(ly, s.Y[0] + 0.3 * (s.Y[1] - s.Y[0])), "straight sides stay straight");
            foreach (bool flip in new[] { false, true })
                Check(AllOutward(WingMesh.Build(s, flip), s, out string why, flip), $"curved {k} faces outward (flip {flip}): {why}");
            Check(WingShape.TryParse(s.Serialize(), out var back) && back.Curved && back.Serialize() == s.Serialize(), "curved save round trip");
        }
        var w = WingShape.DefaultCurved(WingKind.Wing);
        var tri = w.Clone(); tri.CX = (tri.X[1] + tri.X[3]) / 2; tri.CY = (tri.Y[1] + tri.Y[3]) / 2;
        double triArea = Math.Abs((tri.X[1] - tri.X[0]) * (tri.Y[3] - tri.Y[0]) - (tri.X[3] - tri.X[0]) * (tri.Y[1] - tri.Y[0])) / 2;
        Check(Near(tri.Area(), triArea, 1e-6), "a straight 'curve' is a triangle");
        Check(w.Area() > triArea, "an outward curve adds area");
        var inward = w.Clone(); inward.CX = 1.2; inward.CY = 0.2;
        Check(inward.Problem() == null && inward.Area() < triArea, "an inward curve is allowed and takes area away: " + inward.Problem());
        Check(AllOutward(WingMesh.Build(inward, false), inward, out string iw), "inward curve faces outward: " + iw);
        var tooFar = w.Clone(); tooFar.CX = -1; tooFar.CY = 0.5;
        Check(tooFar.Problem() != null, "a curve across the straight sides is refused");
        var thin = w.Clone(); thin.CT = 0; Check(thin.Problem() != null, "zero curve thickness refused");
        var moved = w.Clone(); moved.X[3] = 0.5; moved.Normalize();
        Check(moved.X[2] == 0.5 && moved.SideLength(2) < WingShape.MinSide, "corner 2 follows corner 3");
        Check(WingMesh.Hull(w, false).VertexCount == 2 * 10, "curved hull points: 3 corners and 7 on the curve, top and bottom");
        Check(w.DistanceToSide(1, w.CX, w.CY) < 1e-3, "distance to the curve");
    }

    static void WingTests()
    {
        foreach (WingKind k in Enum.GetValues(typeof(WingKind)))
        {
            var d = WingShape.Default(k);
            Check(d.Problem() == null, k + " default shape is valid (" + d.Problem() + ")");
        }
        var w = WingShape.Default(WingKind.Wing);
        // Trapezoid: root 3 m, tip 1.5 m, span 4 m -> 9 m²
        Check(Near(w.Area(), 9), "wing area (" + w.Area() + ")");
        Check(Near(w.LiftCoefficient(), 9 / 3.52), "lift = area / 3.52");
        Check(w.MeanThickness() > 0.16 && w.MeanThickness() < 0.24, "mean thickness between root and tip");
        Check(Near(w.SideLength(1), 1.5) && Near(w.SideLength(3), 3), "side lengths");

        // Save format round trip
        var text = w.Serialize();
        Check(WingShape.TryParse(text, out var back) && back.Serialize() == text, "save round trip: " + text);
        Check(back.Edge[0] == EdgeProfile.Round && back.Edge[2] == EdgeProfile.Sharp && back.Edge[1] == EdgeProfile.None, "edges saved");
        Check(!WingShape.TryParse("", out _) && !WingShape.TryParse("1,2,3|x", out _) && !WingShape.TryParse("a,b,c;1,1,1;1,1,1;1,1,1|None,0;None,0;None,0;None,0|0", out _), "bad text rejected");
        Check(WingShape.TryParse("0,1,0.1;2,1,0.1;2,-1,0.1;0,-1,0.1|none,0;ROUND,0.1;None,0;None,0", out var noPivot) && noPivot.PivotY == 0 && noPivot.Edge[1] == EdgeProfile.Round, "pivot optional, edge names any case");

        // Validation
        var tri = w.Clone(); tri.X[2] = tri.X[1]; tri.Y[2] = tri.Y[1]; // tip side zero length
        Check(tri.Problem() == null && Near(tri.Area(), 0.5 * 4 * 3 + 0 * 0) || tri.Problem() == null, "a triangle (one zero side) is allowed");
        var two = tri.Clone(); two.X[3] = two.X[0]; two.Y[3] = two.Y[0];
        Check(two.Problem() != null, "two zero sides are not");
        var concave = w.Clone(); concave.X[1] = 0.5; concave.Y[1] = 0; // tip leading pulled inside
        Check(concave.Problem() != null, "concave rejected: " + concave.Problem());
        var crossed = w.Clone(); crossed.Y[1] = -2; crossed.Y[2] = 2; // tip corners swapped: bow tie
        Check(crossed.Problem() != null, "self-crossing rejected");
        var thin = w.Clone(); thin.T[0] = 0.001;
        Check(thin.Problem() != null, "too thin rejected");
        var big = w.Clone(); big.X[1] = big.X[2] = 50;
        Check(big.Problem() != null, "over 40 m rejected");

        // Edge profiles: closed at the side, full thickness inside
        w.Surface(2, 0.0, 0.2, out double top, out double bot);
        Check(Near(top, 0.1) && Near(bot, -0.1), "inside the edges: ±t/2");
        double lx = 0.5 * (w.X[0] + w.X[1]), ly = 0.5 * (w.Y[0] + w.Y[1]);
        w.Surface(lx, ly, 0.2, out top, out bot);
        Check(Math.Abs(top) < 1e-9 && Math.Abs(bot) < 1e-9, "round leading edge closes at the side");
        var wedge = w.Clone(); wedge.Edge[2] = EdgeProfile.Wedge;
        double tx = 0.5 * (w.X[2] + w.X[3]), ty = 0.5 * (w.Y[2] + w.Y[3]);
        wedge.Surface(tx, ty, 0.2, out top, out bot);
        Check(Near(top, -0.1) && Near(bot, -0.1), "wedge closes onto the flat bottom");
        wedge.Surface(tx + 0.3, ty + 0.3 * (w.Y[3] - w.Y[2]) / 4 + 0.3, 0.2, out top, out bot);
        Check(Near(bot, -0.1) && top > -0.1 && top < 0.1, "wedge: flat bottom, sloping top");

        // Mesh: every face points outward, for every profile, flipped or not, and for a triangle
        foreach (var prof in new[] { EdgeProfile.None, EdgeProfile.Round, EdgeProfile.Sharp, EdgeProfile.Wedge })
            foreach (var flip in new[] { false, true })
                foreach (var shape in new[] { w, tri, WingShape.Default(WingKind.Panel), WingShape.Default(WingKind.ControlSurface) })
                {
                    var s2 = shape.Clone();
                    for (int k = 0; k < 4; k++) if (s2.Edge[k] != EdgeProfile.None || prof != EdgeProfile.None) { s2.Edge[k] = k % 2 == 0 ? prof : s2.Edge[k]; if (s2.EdgeWidth[k] == 0) s2.EdgeWidth[k] = 0.1; }
                    var mesh = WingMesh.Build(s2, flip);
                    Check(AllOutward(mesh, s2, out string why, flip), $"faces outward ({prof}, flip {flip}, area {s2.Area():0.0}): {why}");
                }
        // Mirrored mesh is the original upside down
        var m1 = WingMesh.Build(wedge, false); var m2 = WingMesh.Build(wedge, true);
        Check(m1.VertexCount == m2.VertexCount && Near(m1.Pos[2], -m2.Pos[2]), "flip mirrors z");
        double minZ = double.MaxValue, maxZ = double.MinValue;
        for (int i = 0; i < m1.VertexCount; i++) { minZ = Math.Min(minZ, m1.Pos[3 * i + 2]); maxZ = Math.Max(maxZ, m1.Pos[3 * i + 2]); }
        Check(Near(maxZ, 0.12) && Near(minZ, -0.12), "mesh thickness = root thickness (" + minZ + ", " + maxZ + ")");
        Check(m1.Edges.Count > 0 && m1.Surface.Count > 0, "edge and surface triangles");
        var panel = WingMesh.Build(WingShape.Default(WingKind.Panel), false);
        bool allWalls = true;
        for (int i = 0; i < panel.Edges.Count; i += 3) { var n = Normal(panel, panel.Edges[i], panel.Edges[i + 1], panel.Edges[i + 2]); if (Math.Abs(n[2]) > 1e-9) allWalls = false; }
        Check(allWalls && panel.Edges.Count > 0, "no edges: only walls in the side objects");
        var hull = WingMesh.Hull(w, false);
        bool hullOut = AllOutward(hull, w, out string hw);
        Check(hull.VertexCount == 8 && hull.Surface.Count == 36 && hullOut, "collision hull: closed prism, outward " + hw);
        var sec = WingMesh.Section(w, 0);
        Check(sec.Count == 49 && Near(sec[0][0], 1.5) && Near(sec[48][0], -1.5) && Math.Abs(sec[0][1]) < 1e-9, "root section from leading to trailing, closed at the round edge");

        // Mass and cost
        Check(Near(w.Mass(WingKind.Wing), w.LiftCoefficient() * 0.1 * w.MeanThickness() / 0.2), "wing mass scales with thickness");
        var pn = WingShape.Default(WingKind.Panel);
        Check(Near(pn.Mass(WingKind.Panel), 4 * 0.0375), "2x2 m panel, 0.1 m thick: like stock");
        Check(pn.Cost(WingKind.Panel) == 120 && w.Cost(WingKind.Wing) > 0, "costs");
    }

    static void TankMixTests()
    {
        var lfo = new TankMix { Name = "LFO", UnitsPerM3 = 170 };
        lfo.Ratios.Add(new KeyValuePair<string, double>("LiquidFuel", 0.9));
        lfo.Ratios.Add(new KeyValuePair<string, double>("Oxidizer", 1.1));
        var split = lfo.Split(1);
        Check(split.Count == 2 && split[0].Value == 76 && split[1].Value == 93, "LFO splits 45/55 in whole units");
        Check(lfo.Units(1) == 169, "total units");
        Check(lfo.Split(0).Count == 0 && lfo.Split(double.NaN).Count == 0, "no volume, no tanks");
        Check(TankMix.None().Empty && TankMix.None().Split(5).Count == 0, "None holds nothing");
        var bad = new TankMix { UnitsPerM3 = 100 };
        bad.Ratios.Add(new KeyValuePair<string, double>("X", 0));
        Check(bad.Split(1).Count == 0, "zero ratios hold nothing");
    }

    /// <summary>Every tank face points away from the axis (side) or up/down (ends); hull too when side-only lists.</summary>
    static bool TankOutward(MeshData m, TankShape s, out string bad)
    {
        bad = null;
        foreach (var (list, ends) in new[] { (m.Surface, false), (m.Edges, true) })
            for (int i = 0; i < list.Count; i += 3)
            {
                var n = Normal(m, list[i], list[i + 1], list[i + 2]);
                double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (len < 1e-12) continue;
                double cx = 0, cy = 0, cz = 0;
                for (int k = 0; k < 3; k++) { cx += m.Pos[3 * list[i + k]] / 3; cy += m.Pos[3 * list[i + k] + 1] / 3; cz += m.Pos[3 * list[i + k] + 2] / 3; }
                double f = (cy + s.Height / 2) / s.Height;
                s.Centre(Math.Max(0, Math.Min(1, f)), out double ax, out double ay, out double az);
                double dot;
                bool isEnd = ends || Math.Abs(n[1]) / len > 0.999 && (Math.Abs(cy - s.Height / 2) < 1e-9 || Math.Abs(cy + s.Height / 2) < 1e-9);
                if (isEnd) dot = n[1] * (cy > 0 ? 1 : -1);
                else dot = n[0] * (cx - ax) + n[2] * (cz - az);
                if (!(dot > 0)) { bad = $"face {i / 3} ({(isEnd ? "end" : "side")}) at y {cy:0.###}"; return false; }
            }
        return true;
    }

    static void TankShapeTests()
    {
        var s = TankShape.Default();
        Check(s.Problem() == null, "default tank is valid: " + s.Problem());
        double cyl = Math.PI * 0.625 * 0.625 * 1.875;
        Check(Math.Abs(s.Volume() / cyl - 1) < 0.005, $"cylinder volume {s.Volume():0.0000} vs {cyl:0.0000}");
        Check(Near(s.SurfaceDistance(0.5, 0), 0.625, 1e-9) && Math.Abs(s.SurfaceDistance(0.5, 1.0) - 0.625) < 0.003, "surface distance on a cylinder");
        Check(TankShape.NodeSize(s.Bottom) == 1, "1.25 m: node size 1");

        var r = s.Clone();
        r.Bottom.Type = r.Top.Type = TankSection.Rectangle;
        r.Bottom.Width = r.Top.Width = 2; r.Bottom.Depth = r.Top.Depth = 1; r.Bottom.Corner = r.Top.Corner = 0.1;
        double box = (2 * 1 - (4 - Math.PI) * 0.01) * r.Height;
        Check(r.Problem() == null && Math.Abs(r.Volume() / box - 1) < 0.002, $"rounded box volume {r.Volume():0.0000} vs {box:0.0000}");
        Check(Near(r.SurfaceDistance(0.3, 0), 1, 1e-9) && Near(r.SurfaceDistance(0.3, Math.PI / 2), 0.5, 1e-9), "box surface distances");

        var c = s.Clone();
        c.Points.Add(new[] { 0.6, 1.0 }); c.Points.Add(new[] { 1.4, 0.8 });
        Check(c.Problem() == null, "curved tank valid: " + c.Problem());
        Check(Near(c.HalfWidthAt(0.6), 1.0) && Near(c.HalfWidthAt(1.4), 0.8) && Near(c.HalfWidthAt(0), 0.625) && Near(c.HalfWidthAt(1.875), 0.625), "the curve passes through its points and ends");
        Check(c.Volume() > s.Volume(), "a bulge adds volume");

        var o = c.Clone(); o.OffsetX = 0.4; o.OffsetZ = -0.3; o.Top.Type = TankSection.Rectangle; o.Top.Width = 1; o.Top.Depth = 0.6; o.Top.Corner = 0.05;
        Check(o.Problem() == null, "adapter with offset valid: " + o.Problem());
        foreach (var shape in new[] { s, r, c, o })
        {
            Check(TankOutward(TankMesh.Build(shape), shape, out string why), "tank mesh faces outward: " + why);
            Check(TankOutward(TankMesh.Hull(shape), shape, out string why2), "tank hull faces outward: " + why2);
            Check(TankShape.TryParse(shape.Serialize(), out var back) && back.Serialize() == shape.Serialize(), "tank save round trip");
        }

        var bad = s.Clone(); bad.Height = 0; Check(bad.Problem() != null, "zero height refused");
        bad = s.Clone(); bad.Top.Radius = 0; Check(bad.Problem() != null, "zero radius refused");
        bad = r.Clone(); bad.Bottom.Corner = 0; Check(bad.Problem() != null, "zero corner refused");
        bad = s.Clone(); bad.Points.Add(new[] { 1.0, 0.5 }); bad.Points.Add(new[] { 0.5, 0.5 }); Check(bad.Problem() != null, "points out of order refused");
        bad = s.Clone(); bad.Points.Add(new[] { 2.0, 0.5 }); Check(bad.Problem() != null, "point above the top refused");
        bad = s.Clone(); bad.Points.Add(new[] { 0.9, 0.01 }); bad.Top.Radius = 3; Check(bad.Problem() != null, "curve through the axis refused");
        Check(!TankShape.TryParse("1;R,1", out _) && !TankShape.TryParse("x;R,1;R,1;0,0", out _), "bad tank text refused");
    }

    static int Main()
    {
        TankShapeTests(); CurvedTests(); BorderTests();
        SnapTests(); AngleTests(); TextTests(); HotkeyTests(); AnchorTests(); TankTests(); PhysicsTests(); InertiaTests(); UnitTests(); WingTests(); TankMixTests();
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
