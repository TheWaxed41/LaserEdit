using System;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// The blueprint editor for a procedural part: a top view (span to the right, nose up) and a side view (along the
    /// span: nose to the left, thickness exaggerated) with orange boxes to drag, on a grid the corners snap to; and a
    /// column of exact values. Every edit is checked (WingShape.Problem) and applied live to the part and its symmetry
    /// counterparts; a finished edit is one undo step.
    /// </summary>
    internal sealed class ShapeEditor
    {
        public static ShapeEditor Instance;
        public static void Open(ModuleLaserWing m) { if (Instance != null) Instance.Show(m); }

        const float Width = 620, ViewW = 340, TopH = 260, SideH = 130, PanelW = 236, LabelW = 70, FieldW = 62, TitleH = 30;
        static readonly Color Paper = new Color(0.07f, 0.15f, 0.29f, 1), GridLine = new Color(0.55f, 0.72f, 1f, 0.13f),
            Axis = new Color(0.65f, 0.8f, 1f, 0.45f), Ink = new Color(0.93f, 0.96f, 1f, 1), Dim = new Color(0.8f, 0.88f, 1f, 0.45f),
            Handle = new Color(0.94f, 0.64f, 0.24f, 1), HandleDim = new Color(0.94f, 0.64f, 0.24f, 0.55f);

        public bool Visible;
        public Rect Rect;
        ModuleLaserWing target;
        WingShape work;
        int corner, side;
        string problem;
        readonly NumberFields fields = new NumberFields();

        // top view: centre (metres) and pixels per metre; the side view shares the chord scale
        double cx, cy, scale = 40;
        enum Drag { None, Corner, Thickness, Pivot, Pan }
        Drag drag;
        Vector2 dragMouse;
        double dragCx, dragCy;

        public bool TextFocused => fields.TextFocused;
        public bool Dragging => drag != Drag.None;
        public bool Contains(Vector2 guiPoint) => Visible && Rect.Contains(guiPoint / MainWindow.Scale);

        public ShapeEditor()
        {
            Rect = new Rect(Screen.width / MainWindow.Scale - Width - 520, 90, Width, 100);
        }

        void Show(ModuleLaserWing m)
        {
            target = m;
            work = m.Shape.Clone();
            corner = 0; side = 0; problem = null;
            fields.RefreshAll("se");
            Fit();
            Visible = true;
        }

        public void Close()
        {
            if (drag != Drag.None) EndDrag();
            Visible = false;
            target = null;
            fields.Blur();
        }

        bool TargetAlive()
        {
            if (target == null || target.part == null || target.Shape == null) return false;
            var e = EditorLogic.fetch;
            return e != null && e.ship != null && e.ship.Contains(target.part);
        }

        /// <summary>From Update: a drag whose mouse button was let go outside the window still ends.</summary>
        public void Tick()
        {
            if (!Visible) return;
            if (!TargetAlive()) { Close(); return; }
            if (drag != Drag.None && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2)) EndDrag();
        }

        // ---------------- Window ----------------

        public void Draw()
        {
            if (!Visible) return;
            GUI.skin = Style.Skin;
            float sc = MainWindow.Scale;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(sc, sc, 1));
            Rect.x = Mathf.Clamp(Rect.x, 0, Mathf.Max(0, Screen.width / sc - Width));
            Rect.y = Mathf.Clamp(Rect.y, 0, Mathf.Max(0, Screen.height / sc - 60));
            if (Event.current.type == EventType.Layout) Rect.height = 0;
            Rect = GUILayout.Window(0x1A5E7ED2, Rect, Window, GUIContent.none, Style.Skin.window, GUILayout.Width(Width));
            GUI.matrix = matrix;
            GUI.skin = null;
        }

        void Window(int id)
        {
            GUI.skin = Style.Skin;
            if (!TargetAlive()) { Close(); return; }
            // Follow the part when not editing (undo, a counterpart edited, a value typed elsewhere).
            if (drag == Drag.None) work = target.Shape.Clone();
            string title = target.part.partInfo != null ? target.part.partInfo.title : "Procedural part";
            GUI.Label(new Rect(12, 6, Width - 60, TitleH - 8), "Blueprint: " + title, Style.Title);
            if (GUI.Button(new Rect(Width - 30, 7, 22, 20), "x", Style.Close)) { Close(); return; }

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(ViewW));
            GUILayout.Label("Top", Style.Small);
            var top = GUILayoutUtility.GetRect(ViewW, TopH, GUILayout.Width(ViewW), GUILayout.Height(TopH));
            TopView(top);
            float zx = SideZScale(SideH) / (float)scale;
            GUILayout.Label(zx > 1.05f ? $"Side, along the span (thickness ×{zx:0.#})" : "Side, along the span", Style.Small);
            var sideR = GUILayoutUtility.GetRect(ViewW, SideH, GUILayout.Width(ViewW), GUILayout.Height(SideH));
            SideView(sideR);
            GUILayout.Label("Drag the orange boxes: corners (top), thickness (side)" + (target.Kind == WingKind.ControlSurface ? ", the pivot line" : "") +
                ". Click a side's middle box to pick it. Right-drag pans, the wheel zooms.", Style.Hint, GUILayout.Width(ViewW));
            GUILayout.EndVertical();
            GUILayout.Space(10);
            GUILayout.BeginVertical(GUILayout.Width(PanelW));
            Panel();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            fields.TrackFocus();
            GUI.DragWindow(new Rect(0, 0, Width - 34, TitleH));
        }

        // ---------------- Views ----------------

        void Fit()
        {
            double minX = 0, maxX = 0, minY = 0, maxY = 0;
            for (int i = 0; i < WingShape.N; i++)
            {
                minX = Math.Min(minX, work.X[i]); maxX = Math.Max(maxX, work.X[i]);
                minY = Math.Min(minY, work.Y[i]); maxY = Math.Max(maxY, work.Y[i]);
            }
            cx = (minX + maxX) / 2; cy = (minY + maxY) / 2;
            double w = Math.Max(0.5, maxX - minX), h = Math.Max(0.5, maxY - minY);
            scale = Math.Min((ViewW - 40) / w, (TopH - 40) / h);
            scale = Math.Max(2, Math.Min(2000, scale));
        }

        Vector2 Top(Rect r, double x, double y) => new Vector2(r.width / 2 + (float)((x - cx) * scale), r.height / 2 - (float)((y - cy) * scale));
        void FromTop(Rect r, Vector2 p, out double x, out double y) { x = cx + (p.x - r.width / 2) / scale; y = cy - (p.y - r.height / 2) / scale; }

        float SideZScale(float h)
        {
            double maxT = 0;
            for (int i = 0; i < WingShape.N; i++) maxT = Math.Max(maxT, work.T[i]);
            // at least the chord scale; more so the thickness fills about 60% of the view
            return (float)Math.Max(scale, Math.Min(0.6 * h / Math.Max(maxT, 0.01), scale * 50));
        }

        Vector2 Side(Rect r, double y, double z, float zs) => new Vector2(r.width / 2 - (float)((y - cy) * scale), r.height / 2 - (float)(z * zs));

        void TopView(Rect r)
        {
            var ev = Event.current;
            GUI.BeginGroup(r);
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition;
            bool inside = local.Contains(m);

            // ---- input ----
            if (ev.type == EventType.MouseDown && inside)
            {
                if (ev.button == 0)
                {
                    int hit = HitCorner(local, m);
                    if (hit >= 0) { corner = hit; drag = Drag.Corner; ev.Use(); }
                    else if (target.Kind == WingKind.ControlSurface && (PivotHandle(local) - m).magnitude < 9) { drag = Drag.Pivot; ev.Use(); }
                    else
                    {
                        for (int k = 0; k < WingShape.N; k++)
                            if ((SideMid(local, k) - m).magnitude < 8) { side = k; fields.RefreshAll("se_e"); ev.Use(); break; }
                    }
                }
                else { drag = Drag.Pan; dragMouse = m; dragCx = cx; dragCy = cy; ev.Use(); }
            }
            else if (ev.type == EventType.MouseDrag && drag != Drag.None && drag != Drag.Thickness)
            {
                if (drag == Drag.Pan) { cx = dragCx - (m.x - dragMouse.x) / scale; cy = dragCy + (m.y - dragMouse.y) / scale; }
                else
                {
                    FromTop(local, m, out double x, out double y);
                    if (Settings.Current.ShapeGrid) { x = Snap.Round(x, Settings.Current.ShapeGridSize); y = Snap.Round(y, Settings.Current.ShapeGridSize); }
                    var c = work.Clone();
                    if (drag == Drag.Corner) { c.X[corner] = x; c.Y[corner] = y; }
                    else c.PivotY = y;
                    Try(c, false);
                }
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && drag != Drag.None && drag != Drag.Thickness) { EndDrag(); ev.Use(); }
            else if (ev.type == EventType.ScrollWheel && inside)
            {
                FromTop(local, m, out double wx, out double wy);
                scale = Math.Max(2, Math.Min(2000, scale * (ev.delta.y > 0 ? 1 / 1.15 : 1.15)));
                cx = wx - (m.x - local.width / 2) / scale; cy = wy + (m.y - local.height / 2) / scale;
                ev.Use();
            }

            // ---- drawing ----
            if (ev.type == EventType.Repaint)
            {
                Fill(local, Paper);
                Grid(local);
                var o = Top(local, 0, 0);
                Line(o + new Vector2(-6, 0), o + new Vector2(6, 0), Axis, 1); Line(o + new Vector2(0, -6), o + new Vector2(0, 6), Axis, 1);
                // edge bands: the inner line of each edge
                for (int k = 0; k < WingShape.N; k++)
                {
                    if (work.Edge[k] == EdgeProfile.None || work.SideLength(k) < WingShape.MinSide) continue;
                    InnerLine(k, out double ax, out double ay, out double bx, out double by);
                    Line(Top(local, ax, ay), Top(local, bx, by), Dim, 1);
                }
                for (int k = 0; k < WingShape.N; k++)
                {
                    int j = (k + 1) % WingShape.N;
                    Line(Top(local, work.X[k], work.Y[k]), Top(local, work.X[j], work.Y[j]), k == side ? Handle : Ink, k == side ? 2.5f : 2);
                }
                if (target.Kind == WingKind.ControlSurface)
                {
                    PivotSpan(out double x0, out double x1);
                    Line(Top(local, x0 - 0.1, work.PivotY), Top(local, x1 + 0.1, work.PivotY), HandleDim, 1.5f);
                    Box(PivotHandle(local), 9, Handle, false);
                }
                for (int k = 0; k < WingShape.N; k++) Box(SideMid(local, k), 6, k == side ? Handle : HandleDim, false);
                for (int i = 0; i < WingShape.N; i++) Box(Top(local, work.X[i], work.Y[i]), 10, Handle, i == corner);
            }
            GUI.EndGroup();
        }

        void SideView(Rect r)
        {
            var ev = Event.current;
            GUI.BeginGroup(r);
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition;
            float zs = SideZScale(r.height);

            if (ev.type == EventType.MouseDown && ev.button == 0 && local.Contains(m))
            {
                int best = -1; float bestD = 9;
                for (int i = 0; i < WingShape.N; i++)
                    foreach (var sgn in new[] { 1, -1 })
                    {
                        float d = (Side(local, work.Y[i], sgn * work.T[i] / 2, zs) - m).magnitude - (i == corner ? 2 : 0);
                        if (d < bestD) { bestD = d; best = i; }
                    }
                if (best >= 0) { corner = best; drag = Drag.Thickness; ev.Use(); }
            }
            else if (ev.type == EventType.MouseDrag && drag == Drag.Thickness)
            {
                double z = Math.Abs((local.height / 2 - m.y) / zs);
                double t = Math.Max(WingShape.MinThickness, Math.Min(WingShape.MaxThickness, Snap.Round(2 * z, 0.01)));
                var c = work.Clone(); c.T[corner] = t;
                Try(c, false);
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && drag == Drag.Thickness) { EndDrag(); ev.Use(); }

            if (ev.type == EventType.Repaint)
            {
                Fill(local, Paper);
                Line(new Vector2(0, local.height / 2), new Vector2(local.width, local.height / 2), Axis, 1);
                DrawSection(local, zs, 1, Dim);   // tip
                DrawSection(local, zs, 0, Ink);   // root
                if (target.Kind == WingKind.ControlSurface)
                {
                    var p = Side(local, work.PivotY, 0, zs);
                    Line(p + new Vector2(-5, -5), p + new Vector2(5, 5), Handle, 1.5f); Line(p + new Vector2(-5, 5), p + new Vector2(5, -5), Handle, 1.5f);
                }
                for (int i = 0; i < WingShape.N; i++)
                {
                    Box(Side(local, work.Y[i], work.T[i] / 2, zs), 8, i == corner ? Handle : HandleDim, i == corner);
                    Box(Side(local, work.Y[i], -work.T[i] / 2, zs), 8, i == corner ? Handle : HandleDim, i == corner);
                }
            }
            GUI.EndGroup();
        }

        void DrawSection(Rect local, float zs, double u, Color c)
        {
            var sec = WingMesh.Section(work, u, 40);
            bool flipZ = target.mirrored;
            for (int i = 1; i < sec.Count; i++)
            {
                var a = sec[i - 1]; var b = sec[i];
                double at = flipZ ? -a[2] : a[1], ab = flipZ ? -a[1] : a[2], bt = flipZ ? -b[2] : b[1], bb = flipZ ? -b[1] : b[2];
                Line(Side(local, a[0], at, zs), Side(local, b[0], bt, zs), c, 1.5f);
                Line(Side(local, a[0], ab, zs), Side(local, b[0], bb, zs), c, 1.5f);
            }
            var f = sec[0]; var l = sec[sec.Count - 1];
            Line(Side(local, f[0], f[1], zs), Side(local, f[0], f[2], zs), c, 1.5f);
            Line(Side(local, l[0], l[1], zs), Side(local, l[0], l[2], zs), c, 1.5f);
        }

        int HitCorner(Rect local, Vector2 m)
        {
            int best = -1; float bestD = 9;
            for (int i = 0; i < WingShape.N; i++)
            {
                float d = (Top(local, work.X[i], work.Y[i]) - m).magnitude - (i == corner ? 2 : 0);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        Vector2 SideMid(Rect local, int k)
        {
            int j = (k + 1) % WingShape.N;
            return Top(local, (work.X[k] + work.X[j]) / 2, (work.Y[k] + work.Y[j]) / 2);
        }

        void PivotSpan(out double x0, out double x1)
        {
            x0 = double.MaxValue; x1 = double.MinValue;
            for (int i = 0; i < WingShape.N; i++) { x0 = Math.Min(x0, work.X[i]); x1 = Math.Max(x1, work.X[i]); }
        }

        Vector2 PivotHandle(Rect local)
        {
            PivotSpan(out double x0, out double x1);
            return Top(local, x1 + 0.1 + 12 / scale, work.PivotY);
        }

        /// <summary>Side k moved inward (towards the outline's centre) by its edge width.</summary>
        void InnerLine(int k, out double ax, out double ay, out double bx, out double by)
        {
            int j = (k + 1) % WingShape.N;
            double mx = 0, my = 0;
            for (int i = 0; i < WingShape.N; i++) { mx += work.X[i] / 4; my += work.Y[i] / 4; }
            double dx = work.X[j] - work.X[k], dy = work.Y[j] - work.Y[k], len = Math.Sqrt(dx * dx + dy * dy);
            double nx = -dy / len, ny = dx / len;
            if (nx * (mx - work.X[k]) + ny * (my - work.Y[k]) < 0) { nx = -nx; ny = -ny; }
            double w = work.EdgeWidth[k];
            ax = work.X[k] + nx * w; ay = work.Y[k] + ny * w; bx = work.X[j] + nx * w; by = work.Y[j] + ny * w;
        }

        void Grid(Rect local)
        {
            double step = Math.Max(0.001, Settings.Current.ShapeGridSize);
            while (step * scale < 10) step *= 2;
            FromTop(local, new Vector2(0, local.height), out double x0, out double y0);
            FromTop(local, new Vector2(local.width, 0), out double x1, out double y1);
            for (double x = Math.Floor(x0 / step) * step; x <= x1; x += step)
            {
                float px = Top(local, x, 0).x;
                Fill(new Rect(px, 0, 1, local.height), Math.Abs(x) < step / 2 ? Axis : GridLine);
            }
            for (double y = Math.Floor(y0 / step) * step; y <= y1; y += step)
            {
                float py = Top(local, 0, y).y;
                Fill(new Rect(0, py, local.width, 1), Math.Abs(y) < step / 2 ? Axis : GridLine);
            }
        }

        // ---------------- Values column ----------------

        void Panel()
        {
            var s = Settings.Current;
            GUILayout.Label("Grid", Style.Section);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(s.ShapeGrid ? "Snap on" : "Snap off", s.ShapeGrid ? Style.On : GUI.skin.button, GUILayout.Width(80))) { s.ShapeGrid = !s.ShapeGrid; s.Save(); }
            fields.Number("se_grid", s.ShapeGridSize, v => { s.ShapeGridSize = Math.Max(0.001, Math.Min(10, v)); s.Save(); }, "m", FieldW);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Fit")) Fit();
            GUILayout.EndHorizontal();

            GUILayout.Label("Corner", Style.Section);
            Choice(WingShape.CornerNames, ref corner, "se_c");
            Value("Span (x)", "se_cx", work.X[corner], v => { var c = work.Clone(); c.X[corner] = v; return c; }, "m");
            Value("Chord (y)", "se_cy", work.Y[corner], v => { var c = work.Clone(); c.Y[corner] = v; return c; }, "m");
            Value("Thickness", "se_ct", work.T[corner], v => { var c = work.Clone(); c.T[corner] = v; return c; }, "m");

            GUILayout.Label("Side and its edge", Style.Section);
            Choice(WingShape.SideNames, ref side, "se_e");
            GUILayout.BeginHorizontal();
            foreach (EdgeProfile p in Enum.GetValues(typeof(EdgeProfile)))
                if (GUILayout.Button(p.ToString(), work.Edge[side] == p ? Style.On : GUI.skin.button))
                {
                    var c = work.Clone(); c.Edge[side] = p;
                    if (p != EdgeProfile.None && !(c.EdgeWidth[side] > 0)) c.EdgeWidth[side] = Math.Round(Math.Max(0.05, c.T[side] * 1.5), 2);
                    Try(c, true);
                }
            GUILayout.EndHorizontal();
            if (work.Edge[side] != EdgeProfile.None)
                Value("Width", "se_ew", work.EdgeWidth[side], v => { var c = work.Clone(); c.EdgeWidth[side] = Math.Max(0, v); return c; }, "m");
            GUILayout.Label(EdgeHint(work.Edge[side]), Style.Hint, GUILayout.Width(PanelW));

            if (target.Kind == WingKind.ControlSurface)
            {
                GUILayout.Label("Pivot", Style.Section);
                Value("Chord (y)", "se_pv", work.PivotY, v => { var c = work.Clone(); c.PivotY = v; return c; }, "m");
                GUILayout.Label("The surface turns about this line, parallel to the span.", Style.Hint, GUILayout.Width(PanelW));
            }
            if (target.Kind == WingKind.Wing)
            {
                GUILayout.Label("Fuel", Style.Section);
                GUILayout.BeginHorizontal();
                string[] f = { "None", "LF", "LF+Ox" };
                for (int i = 0; i < 3; i++)
                    if (GUILayout.Button(f[i], target.fuel == i ? Style.On : GUI.skin.button)) target.SetFuel(i);
                GUILayout.EndHorizontal();
                if (target.fuel > 0) GUILayout.Label($"{Units.Num(target.FuelUnits)} units ({Units.Num(work.Volume())} m³ inside)", Style.Hint, GUILayout.Width(PanelW));
            }

            GUILayout.Label("Colour", Style.Section);
            ColourRow("Surface", target.SurfaceColor, c => target.SetColors(c, target.EdgeColor, false));
            ColourRow("Edges", target.EdgeColor, c => target.SetColors(target.SurfaceColor, c, false));

            GUILayout.Label("Part", Style.Section);
            string stats = $"Area {Units.Num(work.Area())} m², mass {Units.Mass(target.part.mass + target.part.GetResourceMass())}";
            if (target.Kind != WingKind.Panel) stats += $", lift rating {Units.Num(work.LiftCoefficient())}";
            GUILayout.Label(stats, Style.Hint, GUILayout.Width(PanelW));
            if (problem != null) GUILayout.Label(problem, Style.Problem, GUILayout.Width(PanelW));
        }

        static string EdgeHint(EdgeProfile p)
        {
            switch (p)
            {
                case EdgeProfile.Round: return "Rounded nose, for leading edges.";
                case EdgeProfile.Sharp: return "Thins to a point from both faces (biconvex).";
                case EdgeProfile.Wedge: return "Flat bottom, the top slopes down to it.";
                default: return "Cut square. Edges lie inside the outline.";
            }
        }

        void Choice(string[] names, ref int index, string refreshPrefix)
        {
            for (int row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < 2; c++)
                {
                    int i = row * 2 + c;
                    if (GUILayout.Button(names[i], i == index ? Style.On : GUI.skin.button, GUILayout.Width(PanelW / 2 - 6)) && i != index)
                    {
                        index = i;
                        fields.RefreshAll(refreshPrefix);
                    }
                }
                GUILayout.EndHorizontal();
            }
        }

        void Value(string label, string id, double value, Func<double, WingShape> change, string unit)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelW));
            fields.Number(id, value, v => { if (!Try(change(v), true)) fields.MarkBad(id); }, unit, FieldW);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        void ColourRow(string label, Color c, Action<Color> set)
        {
            Color.RGBToHSV(c, out float h, out float sat, out float v);
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelW - 10));
            var sw = GUILayoutUtility.GetRect(18, 18, GUILayout.Width(18), GUILayout.Height(18));
            if (Event.current.type == EventType.Repaint) Fill(sw, c);
            GUILayout.BeginVertical();
            float nh = GUILayout.HorizontalSlider(h, 0, 1), ns = GUILayout.HorizontalSlider(sat, 0, 1), nv = GUILayout.HorizontalSlider(v, 0, 1);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (Mathf.Abs(nh - h) > 1e-4f || Mathf.Abs(ns - sat) > 1e-4f || Mathf.Abs(nv - v) > 1e-4f) set(Color.HSVToRGB(nh, ns, nv));
        }

        /// <summary>Applies a candidate shape if it's allowed (live), or shows why not.</summary>
        bool Try(WingShape c, bool final)
        {
            problem = c.Problem();
            if (problem != null) return false;
            work = c;
            target.SetShape(work, final);
            return true;
        }

        void EndDrag()
        {
            var was = drag;
            drag = Drag.None;
            if (was != Drag.Pan && target != null && work != null)
            {
                target.SetShape(work, true);
                fields.RefreshAll("se_");
            }
        }

        // ---------------- Drawing helpers (IMGUI, inside the current group) ----------------

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Line(Vector2 a, Vector2 b, Color c, float w)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(ang, a);
            Fill(new Rect(a.x, a.y - w / 2, len, w), c);
            GUI.matrix = m;
        }

        static void Box(Vector2 p, float size, Color c, bool selected)
        {
            var r = new Rect(p.x - size / 2, p.y - size / 2, size, size);
            if (selected) Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Color.white);
            Fill(r, c);
        }
    }
}
