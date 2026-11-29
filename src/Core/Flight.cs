using System;
using System.Collections.Generic;

namespace LaserEdit.Core
{
    /// <summary>Rocket and flight arithmetic for the Information tab (pure, unit-tested).</summary>
    public static class Flight
    {
        /// <summary>Standard gravity, as KSP uses for ISP (PhysicsGlobals.GravitationalAcceleration, ModuleEngines.g).</summary>
        public const double G0 = 9.80665;

        /// <summary>Delta-v of a burn from mass m0 to m1 at an effective ISP (s): Isp g0 ln(m0/m1).</summary>
        public static double DeltaV(double isp, double m0, double m1)
        {
            if (!(isp > 0) || !(m0 > 0) || !(m1 > 0) || m1 >= m0) return 0;
            return isp * G0 * Math.Log(m0 / m1);
        }

        /// <summary>The ISP of engines burning together: total thrust over total mass flow (each engine's flow is its
        /// thrust / (isp g0)). Engines with no thrust or ISP are left out; 0 if none.</summary>
        public static double CombinedIsp(IList<double> thrust, IList<double> isp)
        {
            double t = 0, flow = 0;
            for (int i = 0; i < thrust.Count; i++)
            {
                if (!(thrust[i] > 0) || !(isp[i] > 0)) continue;
                t += thrust[i];
                flow += thrust[i] / isp[i];
            }
            return flow > 0 ? t / flow : 0;
        }

        /// <summary>Thrust-to-weight: kN over (t × m/s²).</summary>
        public static double Twr(double thrustKN, double massT, double g) => massT > 0 && g > 0 ? thrustKN / (massT * g) : 0;

        /// <summary>Surface gravity at an altitude: GM / (R + h)².</summary>
        public static double Gravity(double gm, double radius, double altitude)
        {
            double r = radius + altitude;
            return r > 0 ? gm / (r * r) : 0;
        }

        /// <summary>KSP's dynamic pressure in kPa: ½ ρ v² / 1000 (FlightIntegrator: 0.0005 ρ v²).</summary>
        public static double DynamicPressureKPa(double density, double speed) => 0.0005 * density * speed * speed;

        /// <summary>Linear interpolation in a table with ascending x; clamped to the ends.</summary>
        public static double Interpolate(double[] xs, double[] ys, double x)
        {
            if (xs == null || ys == null || xs.Length == 0) return 0;
            if (x <= xs[0]) return ys[0];
            int n = Math.Min(xs.Length, ys.Length);
            if (x >= xs[n - 1]) return ys[n - 1];
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (xs[mid] <= x) lo = mid; else hi = mid; }
            double f = (x - xs[lo]) / (xs[hi] - xs[lo]);
            return ys[lo] + f * (ys[hi] - ys[lo]);
        }

        /// <summary>
        /// The lowest speed (m/s) at which the excess force (thrust minus drag, minus weight when climbing) falls to
        /// zero: the craft can't go faster. Sampled from 0 in steps, then refined by bisection.
        /// Returns 0 if there's no excess at a standstill, +∞ if there's still excess at vMax, NaN for bad input.
        /// </summary>
        public static double MaxSpeed(Func<double, double> excess, double vMax, double step)
        {
            if (excess == null || !(vMax > 0) || !(step > 0)) return double.NaN;
            double prevV = 0, prevF = excess(0);
            if (!(prevF > 0)) return 0;
            for (double v = step; v <= vMax + 1e-9; v += step)
            {
                double f = excess(v);
                if (!(f > 0))
                {
                    double lo = prevV, hi = v;
                    for (int i = 0; i < 40 && hi - lo > 1e-3; i++)
                    {
                        double mid = 0.5 * (lo + hi);
                        if (excess(mid) > 0) lo = mid; else hi = mid;
                    }
                    return 0.5 * (lo + hi);
                }
                prevV = v; prevF = f;
            }
            return double.PositiveInfinity;
        }
    }

    /// <summary>
    /// A craft's inertia tensor about a point, built from parts: each a point mass plus, optionally, a solid box of its
    /// own (size and orientation given). Tensors are row-major 3×3 arrays; axes are whatever frame the caller uses.
    /// </summary>
    public sealed class Inertia
    {
        public readonly double[] I = new double[9];
        public double Mass;

        /// <summary>Adds a part of mass m (t) whose centre is at r from the reference point.</summary>
        public void AddPoint(double m, double rx, double ry, double rz)
        {
            if (!(m > 0)) return;
            Mass += m;
            double r2 = rx * rx + ry * ry + rz * rz;
            double[] r = { rx, ry, rz };
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    I[i * 3 + j] += m * ((i == j ? r2 : 0) - r[i] * r[j]);
        }

        /// <summary>Adds a solid box's own inertia about its centre: sizes (sx, sy, sz) along its axes, which are the
        /// columns of the rotation matrix rot (row-major 3×3, box axes into the caller's frame).</summary>
        public void AddBox(double m, double sx, double sy, double sz, double[] rot)
        {
            if (!(m > 0)) return;
            double[] d = { m * (sy * sy + sz * sz) / 12, m * (sx * sx + sz * sz) / 12, m * (sx * sx + sy * sy) / 12 };
            // R D Rᵀ
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += rot[i * 3 + k] * d[k] * rot[j * 3 + k];
                    I[i * 3 + j] += s;
                }
        }

        /// <summary>The moment of inertia about a unit axis: aᵀ I a (t·m²).</summary>
        public double About(double ax, double ay, double az)
        {
            double[] a = { ax, ay, az };
            double s = 0;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    s += a[i] * I[i * 3 + j] * a[j];
            return s;
        }

        /// <summary>Angular acceleration in °/s² from a torque in kN·m about an axis with moment of inertia t·m².</summary>
        public static double DegreesPerSecond2(double torqueKNm, double moment) => moment > 0 ? torqueKNm / moment * 180 / Math.PI : 0;
    }

    /// <summary>Display helpers for the Information tab.</summary>
    public static class Units
    {
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>A value with about three significant figures and thousands separators: 1,234 / 12.3 / 0.0123.</summary>
        public static string Num(double v)
        {
            if (double.IsNaN(v)) return "-";
            if (double.IsPositiveInfinity(v)) return "∞";
            double a = Math.Abs(v);
            string f = a >= 100 ? "#,0" : a >= 10 ? "0.0" : a >= 1 ? "0.00" : a == 0 ? "0" : "0.000";
            string s = v.ToString(f, Inv);
            return s == "-0" || s == "-0.0" || s == "-0.00" || s == "-0.000" ? s.Substring(1) : s;
        }

        public static string Mass(double t) => t >= 1 || t == 0 ? Num(t) + " t" : Num(t * 1000) + " kg";
        public static string Force(double kN) => Math.Abs(kN) >= 1 || kN == 0 ? Num(kN) + " kN" : Num(kN * 1000) + " N";
        public static string Speed(double ms) => Num(ms) + " m/s";

        public static string Distance(double m)
        {
            if (Math.Abs(m) >= 10000) return Num(m / 1000) + " km";
            return Num(m) + " m";
        }

        public static string Time(double s)
        {
            if (double.IsNaN(s) || s <= 0) return "-";
            if (s < 60) return Num(s) + " s";
            int t = (int)Math.Round(s);
            if (t < 3600) return $"{t / 60}m {t % 60:00}s";
            return $"{t / 3600}h {t / 60 % 60:00}m";
        }

        /// <summary>A "nice" axis maximum and tick step for a graph: steps of 1, 2 or 5 × 10ⁿ, about `ticks` of them.</summary>
        public static void NiceAxis(double max, int ticks, out double niceMax, out double step)
        {
            if (!(max > 0) || double.IsInfinity(max)) { niceMax = 1; step = 1.0 / Math.Max(1, ticks); return; }
            double raw = max / Math.Max(1, ticks);
            double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double n = raw / p;
            step = (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * p;
            niceMax = Math.Ceiling(max / step - 1e-9) * step;
        }
    }
}
