using System;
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

    static int Main()
    {
        SnapTests(); AngleTests(); TextTests(); HotkeyTests(); AnchorTests(); TankTests();
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
