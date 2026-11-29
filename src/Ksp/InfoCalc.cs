using System;
using System.Collections.Generic;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>The craft the Information tab describes: the editor's ship, or a vessel in flight.</summary>
    internal sealed class Craft
    {
        public List<Part> Parts;
        public Part Root;
        /// <summary>The craft's axes: up = forward (nose), right = pitch axis, forward = yaw axis (KSP's convention for
        /// a vessel's reference transform). The root part in the editor, the control part in flight.</summary>
        public Transform Axes;
        public VesselDeltaV DeltaV;
        public bool InFlight;

        public static Craft Editor()
        {
            var e = EditorLogic.fetch;
            if (e == null || e.ship == null || EditorLogic.RootPart == null || e.ship.parts.Count == 0) return null;
            return new Craft { Parts = e.ship.parts, Root = EditorLogic.RootPart, Axes = EditorLogic.RootPart.transform, DeltaV = e.ship.vesselDeltaV };
        }

        public static Craft Flight(Vessel v)
        {
            if (v == null || !v.loaded || v.parts.Count == 0 || v.rootPart == null) return null;
            return new Craft { Parts = v.parts, Root = v.rootPart, Axes = v.ReferenceTransform != null ? v.ReferenceTransform : v.rootPart.transform, DeltaV = v.VesselDeltaV, InFlight = true };
        }
    }

    /// <summary>The air and gravity at a planet and altitude.</summary>
    internal struct Conditions
    {
        public CelestialBody Body;
        public double Altitude, PressureKPa, Temperature, Density, SpeedOfSound, G;

        public double PressureAtm => PressureKPa * PhysicsGlobals.KpaToAtmospheres;
        public bool HasAir => Density > 0;

        public static Conditions At(CelestialBody body, double altitude)
        {
            var c = new Conditions { Body = body, Altitude = Math.Max(0, altitude) };
            c.G = Flight.Gravity(body.gravParameter, body.Radius, c.Altitude);
            if (body.atmosphere && c.Altitude < body.atmosphereDepth)
            {
                c.PressureKPa = FlightGlobals.getStaticPressure(c.Altitude, body);
                c.Temperature = FlightGlobals.getExternalTemperature(c.Altitude, body);
                c.Density = FlightGlobals.getAtmDensity(c.PressureKPa, c.Temperature, body);
                c.SpeedOfSound = body.GetSpeedOfSound(c.PressureKPa, c.Density);
            }
            if (!(c.SpeedOfSound > 0)) c.SpeedOfSound = 300;
            return c;
        }

        public static Conditions Vacuum(CelestialBody body, double altitude)
        {
            var c = At(body, altitude);
            c.PressureKPa = c.Density = 0;
            return c;
        }
    }

    /// <summary>Stock engine thrust and ISP (ModuleEngines.RequiredPropellantMass / ModifyFlow) at given conditions
    /// instead of the part's own: full throttle at the thrust limiter.</summary>
    internal static class EngineModel
    {
        public static double Isp(ModuleEngines e, double pAtm, double density, double mach, float throttle)
        {
            double isp = e.atmosphereCurve.Evaluate((float)pAtm);
            if (e.useThrottleIspCurve) isp *= e.GetThrottlingMult((float)pAtm, throttle);
            if (e.useAtmCurveIsp) isp *= e.atmCurveIsp.Evaluate((float)(density * 0.8163265147242933));
            if (e.useVelCurveIsp) isp *= e.velCurveIsp.Evaluate((float)mach);
            return isp;
        }

        static double FlowMult(ModuleEngines e, double density, double mach)
        {
            double m = 1;
            if (e.atmChangeFlow)
            {
                m = density * 0.8163265147242933;
                if (e.useAtmCurve) m = e.atmCurve.Evaluate((float)m);
            }
            if (e.useVelCurve) m *= e.velCurve.Evaluate((float)mach);
            if (e.useThrustCurve) m *= e.thrustCurve.Evaluate(1f); // full tank
            if (m > e.flowMultCap)
            {
                double over = m - e.flowMultCap;
                m = e.flowMultCap + over / (e.flowMultCapSharpness + over / e.flowMultCap);
            }
            return Math.Max(m, e.CLAMP);
        }

        /// <summary>Thrust in kN.</summary>
        public static double Thrust(ModuleEngines e, double pAtm, double density, double mach, out double isp)
        {
            float throttle = e.thrustPercentage * 0.01f;
            isp = Isp(e, pAtm, density, mach, throttle);
            double flow = e.maxFuelFlow * throttle * FlowMult(e, density, mach) * e.multFlow;
            double t = flow * isp * e.g * e.multIsp;
            return t > 0 && !double.IsNaN(t) ? t : 0;
        }
    }

    /// <summary>Everything the Information tab shows, computed in one go.</summary>
    internal sealed class InfoResult
    {
        public sealed class Stage
        {
            public int Number;
            public double DvAtm, DvVac, IspAtm, IspVac, TwrAtm, TwrVac, BurnTime, StartMass, EndMass;
        }

        public Conditions Air;
        public double Speed;
        public double WetMass, DryMass;
        public int PartCount;
        public readonly List<Stage> Stages = new List<Stage>();
        public double TotalDvAtm, TotalDvVac;
        public string DeltaVNote;

        public bool HasEngines;
        public double ThrustNow;                 // first stage's engines, standing still, at the conditions
        public double DragAtSpeed, MaxLevel, MaxClimb;
        public double[] GraphSpeeds, GraphDrag, GraphThrust, GraphWeight;

        public readonly double[] Inertia = new double[3];                 // pitch, yaw, roll (t·m²)
        public readonly double[] Wheels = new double[3], RcsVac = new double[3], RcsAtm = new double[3], Surfaces = new double[3]; // kN·m
        public double[] AccelAtm = new double[3], AccelVac = new double[3]; // °/s²
        public double[] ControlSpeeds;
        public double[][] ControlAccel;                                    // [axis][sample], °/s²

        public Vector3 CoM, CoL, CoT;            // from the root part, in the craft's axes (x right, y forward, z down)
        public bool HasCoL, HasCoT;
    }

    /// <summary>The Information tab's calculations. Stock models throughout: VesselDeltaV for staging and masses,
    /// FlightIntegrator's drag (drag cubes, pseudo-Reynolds, multipliers), ModuleLiftingSurface's lift and drag, the
    /// engines' flow and ISP curves, EditorMarker_CoL/CoT for the centres.</summary>
    internal static class InfoCalc
    {
        public const double GraphMaxSpeed = 3000, TableStep = 20;
        static readonly string[] AxisNames = { "pitch", "yaw", "roll" };

        public static InfoResult Run(Craft craft, CelestialBody body, double altitude, double speed, bool wheels, bool rcs, bool surfaces)
        {
            var r = new InfoResult { Air = Conditions.At(body, altitude), Speed = speed };
            var air = r.Air;
            var vac = Conditions.Vacuum(body, altitude);
            r.PartCount = craft.Parts.Count;

            // ---- Mass, centre of mass, inertia ----
            Vector3 com = Vector3.zero;
            double mass = 0, dry = 0;
            var points = new List<KeyValuePair<Part, double>>();
            foreach (var p in craft.Parts)
            {
                if (p == null) continue;
                double m = p.mass + p.GetResourceMass();
                mass += m; dry += p.mass;
                points.Add(new KeyValuePair<Part, double>(p, m));
                com += MassPoint(p) * (float)m;
            }
            if (mass > 0) com /= (float)mass;
            r.WetMass = mass; r.DryMass = dry;
            var inertia = new Inertia();
            foreach (var kv in points)
            {
                var p = kv.Key; double m = kv.Value;
                var d = MassPoint(p) - com;
                inertia.AddPoint(m, d.x, d.y, d.z);
                if (p.physicalSignificance == Part.PhysicalSignificance.FULL)
                {
                    PartMover.LocalBounds(p, out var bmin, out var bmax);
                    var size = bmax - bmin;
                    var t = p.GetReferenceTransform();
                    Vector3 cx = t.right, cy = t.up, cz = t.forward;
                    inertia.AddBox(m, size.x, size.y, size.z, new double[] { cx.x, cy.x, cz.x, cx.y, cy.y, cz.y, cx.z, cy.z, cz.z });
                }
            }
            Vector3[] axes = { craft.Axes.right, craft.Axes.forward, craft.Axes.up }; // pitch, yaw, roll
            for (int i = 0; i < 3; i++) r.Inertia[i] = inertia.About(axes[i].x, axes[i].y, axes[i].z);

            // ---- Stages: stock simulation, ISP and thrust redone at the conditions ----
            List<ModuleEngines> firstEngines = Stages(craft, r, air, vac);
            if (firstEngines.Count == 0) firstEngines = FallbackEngines(craft);
            r.HasEngines = firstEngines.Count > 0;
            r.ThrustNow = Thrust(firstEngines, air, 0);

            // ---- Aerodynamics ----
            var fwd = craft.Axes.up;
            var aero = new Aero(craft, fwd);
            if (air.HasAir)
            {
                r.DragAtSpeed = aero.Drag(air, speed);
                double weight = mass * air.G;
                // Drag is sampled every TableStep m/s (each sample sets every part's drag cubes) and interpolated.
                int nt = (int)(GraphMaxSpeed / TableStep);
                var tv = new double[nt + 1]; var td = new double[nt + 1];
                for (int i = 0; i <= nt; i++) { tv[i] = i * TableStep; td[i] = aero.Drag(air, tv[i]); }
                Func<double, double> drag = v => Flight.Interpolate(tv, td, v);
                r.MaxLevel = Flight.MaxSpeed(v => Thrust(firstEngines, air, v) - drag(v), GraphMaxSpeed, TableStep);
                r.MaxClimb = Flight.MaxSpeed(v => Thrust(firstEngines, air, v) - drag(v) - weight, GraphMaxSpeed, TableStep);
                double top = double.IsInfinity(r.MaxLevel) || double.IsNaN(r.MaxLevel) || r.MaxLevel <= 0 ? Math.Max(600, speed * 1.5) : r.MaxLevel * 1.4;
                top = Math.Min(GraphMaxSpeed, Math.Max(top, speed * 1.2));
                int n = 80;
                r.GraphSpeeds = new double[n + 1]; r.GraphDrag = new double[n + 1]; r.GraphThrust = new double[n + 1]; r.GraphWeight = new double[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    double v = top * i / n;
                    r.GraphSpeeds[i] = v;
                    r.GraphDrag[i] = drag(v);
                    r.GraphThrust[i] = Thrust(firstEngines, air, v);
                    r.GraphWeight[i] = weight + r.GraphDrag[i];
                }
            }
            aero.Restore();

            // ---- Control authority ----
            Torques(craft, com, axes, air, vac, r);
            double[] surf = air.HasAir ? aero.SurfaceTorque(com, axes, air, speed) : new double[3];
            for (int i = 0; i < 3; i++)
            {
                r.Surfaces[i] = surf[i];
                double atm = (wheels ? r.Wheels[i] : 0) + (rcs ? r.RcsAtm[i] : 0) + (surfaces ? surf[i] : 0);
                double vacT = (wheels ? r.Wheels[i] : 0) + (rcs ? r.RcsVac[i] : 0);
                r.AccelAtm[i] = Inertia.DegreesPerSecond2(atm, r.Inertia[i]);
                r.AccelVac[i] = Inertia.DegreesPerSecond2(vacT, r.Inertia[i]);
            }
            if (air.HasAir)
            {
                double top = r.GraphSpeeds != null ? r.GraphSpeeds[r.GraphSpeeds.Length - 1] : 600;
                int n = 60;
                r.ControlSpeeds = new double[n + 1];
                r.ControlAccel = new[] { new double[n + 1], new double[n + 1], new double[n + 1] };
                for (int i = 0; i <= n; i++)
                {
                    double v = top * i / n;
                    r.ControlSpeeds[i] = v;
                    var s = surfaces ? aero.SurfaceTorque(com, axes, air, v) : new double[3];
                    for (int a = 0; a < 3; a++)
                        r.ControlAccel[a][i] = Inertia.DegreesPerSecond2((wheels ? r.Wheels[a] : 0) + (rcs ? r.RcsAtm[a] : 0) + s[a], r.Inertia[a]);
                }
            }

            // ---- Centres, from the root part in the craft's axes ----
            var origin = craft.Root.transform.position;
            r.CoM = Local(craft, com - origin);
            try
            {
                var refVel = Quaternion.AngleAxis(1f, craft.Axes.right) * fwd * (float)Math.Max(1, speed);
                double p = air.HasAir ? air.PressureKPa : FlightGlobals.getStaticPressure(100, Planetarium.fetch.Home);
                double rho = air.HasAir ? air.Density : 1.2;
                var col = EditorMarker_CoL.FindCoL(craft.Root, refVel, altitude, p, rho);
                r.HasCoL = col.direction != Vector3.zero;
                if (r.HasCoL) r.CoL = Local(craft, col.origin - origin);
            }
            catch (Exception e) { Log.Warn("Centre of lift failed: " + e.Message); }
            try
            {
                var cot = EditorMarker_CoT.FindCoT(craft.Root);
                r.HasCoT = cot.direction != Vector3.zero;
                if (r.HasCoT) r.CoT = Local(craft, cot.origin - origin);
            }
            catch (Exception e) { Log.Warn("Centre of thrust failed: " + e.Message); }
            return r;
        }

        static Vector3 Local(Craft c, Vector3 world)
            => new Vector3(Vector3.Dot(world, c.Axes.right), Vector3.Dot(world, c.Axes.up), Vector3.Dot(world, c.Axes.forward));

        /// <summary>Where a part's mass is: its CoM, or (physicsless parts) its parent's, as the stock CoM marker.</summary>
        static Vector3 MassPoint(Part p)
        {
            var q = p.physicalSignificance == Part.PhysicalSignificance.NONE && p.parent != null ? p.parent : p;
            return q.transform.position + q.transform.rotation * q.CoMOffset;
        }

        // ---------------- Stages ----------------

        /// <summary>Fills the stage table and returns the engines of the first stage to fire.</summary>
        static List<ModuleEngines> Stages(Craft craft, InfoResult r, Conditions air, Conditions vac)
        {
            var first = new List<ModuleEngines>();
            var vdv = craft.DeltaV;
            if (vdv == null || !vdv.IsReady || vdv.OperatingStageInfo == null)
            {
                r.DeltaVNote = vdv == null ? "Stock delta-v is off (KSP settings > General: delta-v calculations)." : "Stock delta-v is still being calculated.";
                return first;
            }
            int firstStage = int.MinValue;
            foreach (var s in vdv.OperatingStageInfo)
            {
                if (s == null) continue;
                var st = new InfoResult.Stage { Number = s.stage, DvVac = s.deltaVinVac, IspVac = s.ispVac, BurnTime = s.stageBurnTime, StartMass = s.startMass, EndMass = s.endMass };
                double dvAtm = 0;
                if (s.deltaVCalcs != null)
                    foreach (var c in s.deltaVCalcs)
                    {
                        if (c == null) continue;
                        Combined(c.activeEngines, air, out double t, out double isp);
                        dvAtm += Flight.DeltaV(isp, c.startMass, c.endMass);
                    }
                st.DvAtm = dvAtm;
                Combined(s.enginesActiveInStage, air, out double thrustAtm, out double ispAtm);
                Combined(s.enginesActiveInStage, vac, out double thrustVac, out double _);
                st.IspAtm = ispAtm;
                st.TwrAtm = Flight.Twr(thrustAtm, s.startMass, air.G);
                st.TwrVac = Flight.Twr(thrustVac, s.startMass, air.G);
                if (st.DvVac > 0.05 || st.DvAtm > 0.05 || thrustVac > 0)
                {
                    r.Stages.Add(st);
                    r.TotalDvAtm += st.DvAtm; r.TotalDvVac += st.DvVac;
                }
                if (s.enginesActiveInStage != null && s.enginesActiveInStage.Count > 0 && s.stage > firstStage)
                {
                    firstStage = s.stage;
                    first.Clear();
                    foreach (var e in s.enginesActiveInStage) if (e?.engine != null) first.Add(e.engine);
                }
            }
            r.Stages.Sort((a, b) => b.Number.CompareTo(a.Number));
            return first;
        }

        static void Combined(List<DeltaVEngineInfo> engines, Conditions k, out double thrust, out double isp)
        {
            thrust = 0; isp = 0;
            if (engines == null) return;
            var t = new List<double>(); var i = new List<double>();
            foreach (var e in engines)
            {
                if (e?.engine == null) continue;
                t.Add(EngineModel.Thrust(e.engine, k.PressureAtm, k.Density, 0, out double ei));
                i.Add(ei);
            }
            foreach (var x in t) thrust += x;
            isp = Flight.CombinedIsp(t, i);
        }

        /// <summary>Without stock delta-v: the engines in the highest stage (multi-mode engines in their current mode).</summary>
        static List<ModuleEngines> FallbackEngines(Craft craft)
        {
            var list = new List<ModuleEngines>();
            int best = int.MinValue;
            foreach (var p in craft.Parts)
            {
                if (p == null) continue;
                var multi = p.FindModuleImplementing<MultiModeEngine>();
                foreach (var e in p.FindModulesImplementing<ModuleEngines>())
                {
                    if (multi != null && e.engineID != multi.mode) continue;
                    if (p.inverseStage > best) { best = p.inverseStage; list.Clear(); }
                    if (p.inverseStage == best) list.Add(e);
                }
            }
            return list;
        }

        static double Thrust(List<ModuleEngines> engines, Conditions k, double speed)
        {
            double t = 0, mach = speed / k.SpeedOfSound;
            foreach (var e in engines) t += EngineModel.Thrust(e, k.PressureAtm, k.Density, mach, out double _);
            return t;
        }

        // ---------------- Torques: wheels and RCS ----------------

        static void Torques(Craft craft, Vector3 com, Vector3[] axes, Conditions air, Conditions vac, InfoResult r)
        {
            foreach (var p in craft.Parts)
            {
                if (p == null) continue;
                foreach (var w in p.FindModulesImplementing<ModuleReactionWheel>())
                {
                    if (!w.isEnabled || !w.moduleIsEnabled) continue;
                    if (w.wheelState == ModuleReactionWheel.WheelState.Disabled || w.wheelState == ModuleReactionWheel.WheelState.Broken) continue;
                    double k = w.authorityLimiter * 0.01;
                    r.Wheels[0] += w.PitchTorque * k; r.Wheels[1] += w.YawTorque * k; r.Wheels[2] += w.RollTorque * k;
                }
                foreach (var rcs in p.FindModulesImplementing<ModuleRCS>())
                {
                    if (!rcs.isEnabled || !rcs.moduleIsEnabled || !rcs.rcsEnabled || rcs.thrusterTransforms == null) continue;
                    double ispVac = rcs.atmosphereCurve.Evaluate(0f);
                    double ispAtm = rcs.atmosphereCurve.Evaluate((float)air.PressureAtm);
                    double power = rcs.thrusterPower * rcs.thrustPercentage * 0.01;
                    bool[] use = { rcs.enablePitch, rcs.enableYaw, rcs.enableRoll };
                    for (int a = 0; a < 3; a++)
                    {
                        if (!use[a]) continue;
                        double pos = 0, neg = 0;
                        foreach (var t in rcs.thrusterTransforms)
                        {
                            if (t == null || !t.gameObject.activeInHierarchy) continue;
                            var dir = -(rcs.useZaxis ? t.forward : t.up);
                            double tq = Vector3.Dot(Vector3.Cross(t.position - com, dir), axes[a]);
                            if (tq > 0) pos += tq; else neg -= tq;
                        }
                        double both = Math.Min(pos, neg); // the authority available both ways
                        r.RcsVac[a] += both * power;
                        r.RcsAtm[a] += ispVac > 0 ? both * power * ispAtm / ispVac : 0;
                    }
                }
            }
        }

        // ---------------- Aerodynamics ----------------

        /// <summary>Stock drag (FlightIntegrator.UpdateAerodynamics) and lift-surface forces for the craft flying
        /// straight along its nose, at any speed.</summary>
        sealed class Aero
        {
            readonly Craft craft;
            readonly Vector3 fwd;
            readonly List<Part> cubeParts = new List<Part>();
            readonly List<ModuleLiftingSurface> surfaces = new List<ModuleLiftingSurface>();
            readonly Dictionary<ModuleLiftingSurface, Transform> bases = new Dictionary<ModuleLiftingSurface, Transform>();

            public Aero(Craft craft, Vector3 fwd)
            {
                this.craft = craft; this.fwd = fwd;
                foreach (var p in craft.Parts)
                {
                    if (p == null) continue;
                    if (!p.DragCubes.None)
                    {
                        if (!craft.InFlight)
                        {
                            // In flight FlightIntegrator keeps these current; in the editor they're brought up to date
                            // the way it does when a vessel is loaded (weights, then occlusion by the attached parts).
                            try
                            {
                                p.DragCubes.ForceUpdate(true, true);
                                p.DragCubes.SetDragWeights();
                                p.DragCubes.SetPartOcclusion();
                            }
                            catch (Exception e) { Log.Warn($"Drag cubes of {p.partInfo?.name} failed: {e.Message}"); continue; }
                        }
                        cubeParts.Add(p);
                    }
                    foreach (var s in p.FindModulesImplementing<ModuleLiftingSurface>())
                    {
                        surfaces.Add(s);
                        var t = string.IsNullOrEmpty(s.transformName) ? null : p.FindModelTransform(s.transformName);
                        bases[s] = t != null ? t : p.partTransform;
                    }
                }
            }

            /// <summary>Total drag in kN at a speed (m/s), at the conditions.</summary>
            public double Drag(Conditions k, double v)
            {
                if (!k.HasAir || v <= 0) return 0;
                double q = Flight.DynamicPressureKPa(k.Density, v), mach = v / k.SpeedOfSound;
                double re = PhysicsGlobals.DragCurvePseudoReynolds.Evaluate((float)(k.Density * v));
                double sum = 0;
                foreach (var p in craft.Parts)
                {
                    if (p == null || p.ShieldedFromAirstream) continue;
                    double area;
                    if ((p.dragModel == Part.DragModel.DEFAULT || p.dragModel == Part.DragModel.CUBE) && !p.DragCubes.None)
                    {
                        p.DragCubes.SetDrag(-p.partTransform.InverseTransformDirection(fwd), (float)mach);
                        area = p.DragCubes.AreaDrag * PhysicsGlobals.DragCubeMultiplier;
                    }
                    else area = p.maximum_drag;
                    sum += q * area * re * PhysicsGlobals.DragMultiplier;
                }
                double qPa = q * 1000;
                foreach (var s in surfaces)
                {
                    if (!s.useInternalDragModel || s.part.ShieldedFromAirstream) continue;
                    var lv = LiftVector(s);
                    float dot = Vector3.Dot(fwd, lv);
                    float abs = s.omnidirectional ? Mathf.Abs(dot) : Mathf.Clamp01(dot);
                    sum += s.dragCurve.Evaluate(abs) * s.dragMachCurve.Evaluate((float)mach) * s.deflectionLiftCoeff * qPa * PhysicsGlobals.LiftDragMultiplier;
                }
                return sum;
            }

            Vector3 LiftVector(ModuleLiftingSurface s)
            {
                var b = bases[s];
                var lv = s.transformDir == ModuleLiftingSurface.TransformDir.Z ? b.forward : s.transformDir == ModuleLiftingSurface.TransformDir.Y ? b.up : b.right;
                return lv * s.transformSign;
            }

            /// <summary>Lift (kN) of a surface whose lift vector is lv, flying along fwd (ModuleLiftingSurface.GetLiftVector).</summary>
            Vector3 Lift(ModuleLiftingSurface s, Vector3 lv, double qPa, float mach)
            {
                float dot = Vector3.Dot(fwd, lv);
                float abs = s.omnidirectional ? Mathf.Abs(dot) : Mathf.Clamp01(dot);
                float c = Mathf.Sign(dot) * s.liftCurve.Evaluate(abs) * s.liftMachCurve.Evaluate(mach) * s.deflectionLiftCoeff;
                if (c == 0 || float.IsNaN(c)) return Vector3.zero;
                var f = -lv * (float)(qPa * PhysicsGlobals.LiftMultiplier * c);
                return s.perpendicularOnly ? Vector3.ProjectOnPlane(f, -fwd) : f;
            }

            /// <summary>The torque (kN·m) control surfaces give at full deflection about each axis (pitch, yaw,
            /// roll), each surface deflecting the helpful way for each axis it isn't set to ignore.</summary>
            public double[] SurfaceTorque(Vector3 com, Vector3[] axes, Conditions k, double v)
            {
                var t = new double[3];
                if (!k.HasAir || v <= 0) return t;
                double qPa = Flight.DynamicPressureKPa(k.Density, v) * 1000;
                float mach = (float)(v / k.SpeedOfSound);
                foreach (var s in surfaces)
                {
                    if (!(s is ModuleControlSurface cs) || !cs.isEnabled || cs.part.ShieldedFromAirstream) continue;
                    float range = Mathf.Abs(cs.ctrlSurfaceRange * cs.authorityLimiter * 0.01f);
                    if (range <= 0) continue;
                    var b = bases[s];
                    var lv = LiftVector(s);
                    var deflected = Quaternion.AngleAxis(range, b.rotation * Vector3.right) * lv;
                    var dF = (Lift(s, deflected, qPa, mach) - Lift(s, lv, qPa, mach)) * cs.ctrlSurfaceArea;
                    var at = cs.part.partTransform.TransformPoint(cs.part.CoLOffset);
                    var torque = Vector3.Cross(at - com, dF);
                    bool[] use = { !cs.ignorePitch, !cs.ignoreYaw, !cs.ignoreRoll };
                    for (int a = 0; a < 3; a++) if (use[a]) t[a] += Math.Abs(Vector3.Dot(torque, axes[a]));
                }
                return t;
            }

            /// <summary>In flight, put the drag cubes back to the vessel's real airflow (FlightIntegrator recomputes them
            /// each physics step anyway).</summary>
            public void Restore()
            {
                if (!craft.InFlight) return;
                foreach (var p in cubeParts)
                    if (p != null && p.vessel != null)
                        p.DragCubes.SetDrag(p.dragVectorDirLocal, (float)p.vessel.mach);
            }
        }
    }
}
