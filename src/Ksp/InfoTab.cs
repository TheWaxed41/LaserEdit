using System;
using System.Collections.Generic;
using System.Linq;
using KSP.Localization;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>The Information tab: the craft's numbers at a chosen planet, altitude and speed. Recalculated when the
    /// craft or the conditions change, and every couple of seconds (every second in flight).</summary>
    internal sealed partial class MainWindow
    {
        /// <summary>In flight the window shows only the Information tab, for the active vessel.</summary>
        public bool FlightMode;
        public bool InfoDirty = true;
        int Tab => FlightMode ? 0 : Settings.Current.Tab;

        InfoResult info;
        string infoError, lastLoggedError;
        float nextInfo;
        readonly Graph dragGraph = new Graph(), controlGraph = new Graph();

        static readonly Color DragColor = new Color(0.94f, 0.64f, 0.24f), ThrustColor = new Color(0.36f, 0.64f, 0.98f),
            WeightColor = new Color(0.62f, 0.64f, 0.68f), PitchColor = new Color(0.94f, 0.64f, 0.24f),
            YawColor = new Color(0.36f, 0.64f, 0.98f), RollColor = new Color(0.45f, 0.82f, 0.45f);

        /// <summary>The chosen planet: the saved one, or the home planet (in flight, where the vessel is).</summary>
        CelestialBody Body
        {
            get
            {
                var s = Settings.Current;
                var b = FlightGlobals.Bodies?.FirstOrDefault(x => x.bodyName == s.InfoBody);
                if (b != null) return b;
                if (FlightMode && FlightGlobals.ActiveVessel != null) return FlightGlobals.ActiveVessel.mainBody;
                return FlightGlobals.GetHomeBody();
            }
        }

        /// <summary>Called every frame (Update): recalculates when needed and the tab is showing.</summary>
        public void UpdateInfo()
        {
            if (!Visible || Tab != 0) return;
            if (!InfoDirty && Time.realtimeSinceStartup < nextInfo) return;
            InfoDirty = false;
            nextInfo = Time.realtimeSinceStartup + (FlightMode ? 1f : 2f);
            var craft = FlightMode ? Craft.Flight(FlightGlobals.ActiveVessel) : Craft.Editor();
            if (craft == null) { info = null; infoError = null; return; }
            var s = Settings.Current;
            var body = Body;
            if (body == null) return;
            try
            {
                info = InfoCalc.Run(craft, body, s.InfoAltitude, s.InfoSpeed, s.InfoWheels, s.InfoRcs, s.InfoSurfaces);
                infoError = null;
                if (info.GraphSpeeds != null)
                    dragGraph.Set(info.GraphSpeeds, "m/s", "kN", s.InfoSpeed,
                        new Graph.Series { Name = "Drag", Color = DragColor, Y = info.GraphDrag },
                        new Graph.Series { Name = "Thrust", Color = ThrustColor, Y = info.GraphThrust },
                        new Graph.Series { Name = "Drag + weight", Color = WeightColor, Y = info.GraphWeight });
                if (info.ControlSpeeds != null)
                    controlGraph.Set(info.ControlSpeeds, "m/s", "°/s²", s.InfoSpeed,
                        new Graph.Series { Name = "Pitch", Color = PitchColor, Y = info.ControlAccel[0] },
                        new Graph.Series { Name = "Yaw", Color = YawColor, Y = info.ControlAccel[1] },
                        new Graph.Series { Name = "Roll", Color = RollColor, Y = info.ControlAccel[2] });
            }
            catch (Exception e)
            {
                info = null;
                infoError = e.Message;
                if (e.Message != lastLoggedError) { lastLoggedError = e.Message; Log.Error("Information calculation failed: " + e); }
            }
        }

        public void DisposeInfo() { dragGraph.Dispose(); controlGraph.Dispose(); }

        void InformationTab()
        {
            var s = Settings.Current;
            var body = Body;
            if (body == null) { GUILayout.Label("No planets loaded.", Style.Hint, GUILayout.Width(HintW)); return; }

            // ---- Conditions ----
            GUILayout.Label("Conditions", Style.Section);
            Row("Planet", "", () =>
            {
                if (GUILayout.Button("<", GUILayout.Width(24))) StepBody(-1);
                GUILayout.Label(body.displayName.LocalizeRemoveGender(), Style.Center, GUILayout.Width(110));
                if (GUILayout.Button(">", GUILayout.Width(24))) StepBody(1);
                if (FlightMode && FlightGlobals.ActiveVessel != null && GUILayout.Button("Here"))
                {
                    var v = FlightGlobals.ActiveVessel;
                    s.InfoBody = v.mainBody.bodyName; s.InfoAltitude = Math.Max(0, Math.Round(v.altitude)); s.InfoSpeed = Math.Round(v.srfSpeed);
                    Changed("ia"); Refresh("is");
                }
            });
            double top = body.atmosphere ? body.atmosphereDepth : 50000;
            var air = info != null ? info.Air : Conditions.At(body, s.InfoAltitude);
            string airHint = air.HasAir
                ? $"{Units.Num(air.PressureKPa)} kPa, {Units.Num(air.Density)} kg/m³, g {Units.Num(air.G)} m/s², sound {Units.Num(air.SpeedOfSound)} m/s"
                : $"No air here. g {Units.Num(air.G)} m/s²";
            Row("Altitude", airHint, () =>
            {
                float a = GUILayout.HorizontalSlider((float)Math.Min(s.InfoAltitude, top), 0, (float)top, GUILayout.Width(130));
                if (Math.Abs(a - Math.Min(s.InfoAltitude, top)) > top * 0.002) { s.InfoAltitude = Math.Round(a / 100) * 100; Changed("ia"); }
                Number("ia", s.InfoAltitude, v => { s.InfoAltitude = Math.Max(0, v); Changed(null); }, "m", 80);
            });
            if (body.atmosphere)
                Row("Speed", "For drag and control surfaces (the line on the graphs)", () =>
                {
                    float v = GUILayout.HorizontalSlider((float)Math.Min(s.InfoSpeed, 2000), 0, 2000, GUILayout.Width(130));
                    if (Math.Abs(v - Math.Min(s.InfoSpeed, 2000)) > 2) { s.InfoSpeed = Math.Round(v / 5) * 5; Changed("is"); }
                    Number("is", s.InfoSpeed, x => { s.InfoSpeed = Math.Max(0, x); Changed(null); }, "m/s", 80);
                });

            if (info == null)
            {
                GUILayout.Label(infoError != null ? "Couldn't calculate: " + infoError + " (see KSP.log)." :
                    FlightMode ? "No vessel." : "Build something to see its numbers.", Style.Hint, GUILayout.Width(HintW));
                return;
            }
            var r = info;

            // ---- Stages (KER style: "here / vacuum" in each cell) ----
            GUILayout.Label("Stages", Style.Section);
            if (r.DeltaVNote != null)
            {
                GUILayout.Label(r.DeltaVNote, Style.Hint, GUILayout.Width(HintW));
                Row("Mass, wet / dry", $"{r.PartCount} parts", () => GUILayout.Label(Pair(r.WetMass, r.DryMass) + " t", Style.Value));
            }
            else if (r.Stages.Count == 0) GUILayout.Label("No stages with engines and fuel.", Style.Hint, GUILayout.Width(HintW));
            if (r.DeltaVNote == null)
            {
                var rows = new List<string[]> { new[] { "Stage", "Δv m/s", "ISP s", "TWR", "Mass t", "Burn" } };
                foreach (var st in r.Stages)
                    rows.Add(new[] { st.Number.ToString(), Pair(st.DvAtm, st.DvVac), Pair(st.IspAtm, st.IspVac),
                        Pair(st.TwrAtm, st.TwrVac), Pair(st.StartMass, st.EndMass), Units.Time(st.BurnTime) });
                rows.Add(new[] { "Total", Pair(r.TotalDvAtm, r.TotalDvVac), "", "", Pair(r.WetMass, r.DryMass), "" });
                CenteredTable(rows);
                GUILayout.Label($"Δv, ISP and TWR: here / vacuum. \"Here\" is {body.displayName.LocalizeRemoveGender()} at {Units.Distance(r.Air.Altitude)}" +
                    (r.Air.HasAir ? "" : " (no air: same as vacuum)") + $"; TWR with its gravity ({Units.Num(r.Air.G)} m/s²). " +
                    $"Mass: at the stage's start / end; the total is wet / dry ({r.PartCount} parts).", Style.Hint, GUILayout.Width(HintW));
            }

            // ---- Centres ----
            GUILayout.Label("Centres", Style.Section);
            {
                float[] w = { 110, 80, 80, 80 };
                Cells(w, Style.TableHead, "m from root", "x (right)", "y (nose)", "z (down)");
                CentreRow(w, "Mass", true, r.CoM);
                CentreRow(w, "Lift", r.HasCoL, r.CoL);
                CentreRow(w, "Thrust", r.HasCoT, r.CoT);
                if (r.HasCoL)
                {
                    float d = r.CoM.y - r.CoL.y;
                    Row("Mass to lift", d >= 0 ? "Lift behind mass: stable" : "Lift ahead of mass: unstable", () =>
                        GUILayout.Label($"{Units.Num((r.CoL - r.CoM).magnitude)} m ({Units.Num(Math.Abs(d))} m {(d >= 0 ? "behind" : "ahead")})", Style.Value));
                }
                if (r.HasCoT)
                {
                    var off = r.CoT - r.CoM;
                    float side = new Vector2(off.x, off.z).magnitude;
                    Row("Mass to thrust", "Off the nose axis: the thrust turns the craft", () =>
                        GUILayout.Label($"{Units.Num(off.magnitude)} m ({Units.Num(side)} m off axis)", Style.Value));
                }
            }
            GUILayout.Label("Axes: the " + (FlightMode ? "control part's" : "root part's") + " (y towards the nose). Lift as the stock marker: 1° angle of attack.", Style.Hint, GUILayout.Width(HintW));

            // ---- Aerodynamics ----
            if (r.Air.HasAir)
            {
                GUILayout.Label("Aerodynamics", Style.Section);
                Row("Drag", $"Flying nose first at {Units.Speed(s.InfoSpeed)}", () => GUILayout.Label(Units.Force(r.DragAtSpeed), Style.Value));
                if (!r.HasEngines) GUILayout.Label("No engines: no maximum speed.", Style.Hint, GUILayout.Width(HintW));
                else
                {
                    Row("Max speed, level", "Where thrust = drag", () => GUILayout.Label(SpeedText(r.MaxLevel), Style.Value));
                    Row("Max speed, climbing", "Straight up: thrust = drag + weight", () => GUILayout.Label(SpeedText(r.MaxClimb), Style.Value));
                    GUILayout.Label($"First stage's engines at full thrust limit: {Units.Force(r.ThrustNow)} standing still. Jets assume enough intake air.", Style.Hint, GUILayout.Width(HintW));
                }
                if (Toggle(ref s.DragGraph, "Drag and thrust graph")) dragGraph.Draw(Width - 44);
            }

            // ---- Maximum angular acceleration ----
            GUILayout.Label("Maximum angular acceleration", Style.Section);
            GUILayout.BeginHorizontal();
            ToggleButton(ref s.InfoWheels, "Reaction wheels");
            ToggleButton(ref s.InfoRcs, "RCS");
            ToggleButton(ref s.InfoSurfaces, "Control surfaces");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            {
                float[] w = { 70, 120, 120, 100 };
                Cells(w, Style.TableHead, "°/s²", r.Air.HasAir ? $"here, {Units.Num(s.InfoSpeed)} m/s" : "here", "vacuum", "inertia t·m²");
                string[] names = { "Pitch", "Yaw", "Roll" };
                for (int a = 0; a < 3; a++)
                    Cells(w, Style.Table, names[a], Units.Num(r.AccelAtm[a]), Units.Num(r.AccelVac[a]), Units.Num(r.Inertia[a]));
            }
            GUILayout.Label($"Torque (kN·m, pitch/yaw/roll): wheels {Triple(r.Wheels)}, RCS {Triple(r.RcsVac)}" +
                (r.Air.HasAir ? $", surfaces {Triple(r.Surfaces)}" : "") + ". Control surfaces only work in air.", Style.Hint, GUILayout.Width(HintW));
            if (r.Air.HasAir && Toggle(ref s.ControlGraph, "Graph against speed")) controlGraph.Draw(Width - 44);
        }

        static string Pair(double here, double vac) => Units.Num(here) + " / " + Units.Num(vac);

        static string SpeedText(double v) => double.IsPositiveInfinity(v) ? "over " + Units.Speed(InfoCalc.GraphMaxSpeed) : v <= 0 ? "can't" : Units.Speed(v);
        static string Triple(double[] t) => $"{Units.Num(t[0])}/{Units.Num(t[1])}/{Units.Num(t[2])}";

        void CentreRow(float[] w, string name, bool has, Vector3 p)
        {
            if (has) Cells(w, Style.Table, name, Units.Num(p.x), Units.Num(p.y), Units.Num(p.z));
            else Cells(w, Style.Table, name, "-", "-", "-");
        }

        /// <summary>A table whose columns are as wide as their widest text, values centred under their headings; the
        /// first row and the last are headings (the last is the total).</summary>
        static void CenteredTable(List<string[]> rows)
        {
            int n = rows[0].Length;
            var w = new float[n];
            for (int r = 0; r < rows.Count; r++)
            {
                bool head = r == 0 || r == rows.Count - 1;
                for (int c = 0; c < n; c++)
                {
                    var style = c == 0 ? (head ? Style.TableHeadLeft : Style.TableLeft) : (head ? Style.TableHeadCenter : Style.TableCenter);
                    w[c] = Mathf.Max(w[c], style.CalcSize(new GUIContent(rows[r][c])).x + 12);
                }
            }
            for (int r = 0; r < rows.Count; r++)
            {
                bool head = r == 0 || r == rows.Count - 1;
                GUILayout.BeginHorizontal();
                for (int c = 0; c < n; c++)
                    GUILayout.Label(rows[r][c], c == 0 ? (head ? Style.TableHeadLeft : Style.TableLeft) : (head ? Style.TableHeadCenter : Style.TableCenter), GUILayout.Width(w[c]));
                GUILayout.EndHorizontal();
            }
        }

        static void Cells(float[] widths, GUIStyle style, params string[] text)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < text.Length && i < widths.Length; i++)
                GUILayout.Label(text[i], i == 0 ? (style == Style.TableHead ? Style.TableHeadLeft : Style.TableLeft) : style, GUILayout.Width(widths[i]));
            GUILayout.EndHorizontal();
        }

        bool Toggle(ref bool value, string label)
        {
            GUILayout.BeginHorizontal();
            bool v = GUILayout.Toggle(value, "");
            if (GUILayout.Button(label, Style.Link)) v = !v;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (v != value) { value = v; Settings.Current.Save(); }
            return value;
        }

        void ToggleButton(ref bool value, string label)
        {
            if (GUILayout.Button(label, value ? Style.On : GUI.skin.button)) { value = !value; Settings.Current.Save(); InfoDirty = true; }
        }

        void StepBody(int dir)
        {
            var list = FlightGlobals.Bodies;
            if (list == null || list.Count == 0) return;
            int i = list.IndexOf(Body);
            i = ((i + dir) % list.Count + list.Count) % list.Count;
            var s = Settings.Current;
            s.InfoBody = list[i].bodyName;
            if (list[i].atmosphere && s.InfoAltitude > list[i].atmosphereDepth) s.InfoAltitude = 0;
            Changed("ia");
        }

        void Changed(string field)
        {
            if (field != null) Refresh(field);
            Settings.Current.Save();
            InfoDirty = true;
        }
    }
}
