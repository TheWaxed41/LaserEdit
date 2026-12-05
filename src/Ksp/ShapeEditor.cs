using System;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// The shape window for a procedural part (the "blueprint"): a top view (span to the right, nose up) where corners
    /// and sides are picked and dragged on a grid, and a side view (along the span: nose to the left, thickness
    /// exaggerated) where thickness is dragged; both drawn into textures (Canvas). The column on the right holds the
    /// picked corner's or side's exact values. Every edit is checked (WingShape.Problem) and applied live to the part and its symmetry
    /// counterparts; a finished edit is one undo step.
    /// </summary>
    internal sealed class ShapeEditor
    {
        public static ShapeEditor Instance;
        public static void Open(ModuleLaserWing m) { if (Instance != null) Instance.Show(m); }

        const float Width = 620, ViewW = 340, TopH = 260, SideH = 130, PanelW = 236, LabelW = 70, FieldW = 62, TitleH = 30;
        static readonly Color Paper = new Color(0.19f, 0.37f, 0.62f, 1), GridLine = new Color(1f, 1f, 1f, 0.12f),
            Axis = new Color(1f, 1f, 1f, 0.4f), Ink = new Color(0.97f, 0.98f, 1f, 1), Dim = new Color(0.9f, 0.95f, 1f, 0.5f),
            Handle = new Color(0.98f, 0.66f, 0.22f, 1), HandleDim = new Color(0.98f, 0.66f, 0.22f, 0.6f),
            Thin = new Color(0.15f, 0.3f, 0.52f, 1), Thick = new Color(0.6f, 0.78f, 0.98f, 1);

        public bool Visible;
        public Rect Rect;
        ModuleLaserWing target;
        WingShape work;
        enum Pick { None, Corner, Side, Curve }
        Pick pick;
        int index;          // the picked corner or side
        string problem;
        readonly NumberFields fields = new NumberFields();
        readonly Canvas topCanvas = new Canvas(), sideCanvas = new Canvas();

        // top view: centre (metres) and pixels per metre; the side view shares the chord scale
        double cx, cy, scale = 40;
        enum Drag { None, Corner, Side, Thickness, SideThickness, Pivot, PivotAngle, CurvePoint, Pan }
        Drag drag;
        Vector2 dragMouse;
        double dragCx, dragCy, dragX, dragY, dragZ;
        int dragSign, dragCorner;
        float dragZs;
        WingShape dragStart;

        public bool TextFocused => fields.TextFocused;
        public bool Edits(Part p) => Visible && target != null && target.part == p;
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
            pick = Pick.None; index = 0; problem = null;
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

        public void Dispose()
        {
            topCanvas.Dispose();
            sideCanvas.Dispose();
        }

        bool TargetAlive()
        {
            if (target == null || target.part == null || target.Shape == null) return false;
            var e = EditorLogic.fetch;
            // attached or not (held, or a loose part): only a deleted part (destroyed) closes the window
            return e != null && target.part.gameObject != null && target.part.gameObject.activeInHierarchy;
        }

        /// <summary>From Update: a drag whose mouse button was let go outside the window still ends.</summary>
        public void Tick()
        {
            if (!Visible) return;
            if (!TargetAlive()) { Close(); return; }
            if (drag != Drag.None && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2)) EndDrag();
        }

        void Select(Pick p, int i)
        {
            if (p == pick && i == index) return;
            pick = p; index = i;
            fields.RefreshAll("se_");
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
            GUI.Label(new Rect(12, 6, Width - 60, TitleH - 8), title, Style.Title);
            if (GUI.Button(new Rect(Width - 30, 7, 22, 20), "x", Style.Close)) { Close(); return; }

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(ViewW));
            GUILayout.Label("Top", Style.Small);
            var top = GUILayoutUtility.GetRect(ViewW, TopH, GUILayout.Width(ViewW), GUILayout.Height(TopH));
            TopView(top);
            GUILayout.Label(ShadingLegend(), Style.Small);
            GUILayout.Label(SideCaption(), Style.Small);
            var sideR = GUILayoutUtility.GetRect(ViewW, SideH, GUILayout.Width(ViewW), GUILayout.Height(SideH));
            SideView(sideR);
            GUILayout.Label("Top: click a corner or a side to pick it, drag to move it" + (target.Kind == WingKind.ControlSurface ? "; drag the pivot line's box" : "") +
                ". Below: the picked side, or the root or tip through the picked corner; drag a box (one corner) or the outline (both) up and down for thickness. Right-drag pans, the wheel zooms.", Style.Hint, GUILayout.Width(ViewW));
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

        // ---- The view below the top view: what it shows follows the pick ----
        // Root or tip section (looking along the span, chord across, nose to the left) when the root or tip side, a
        // corner on it, or nothing is picked; the leading or trailing side (thickness along the span, span across as
        // in the top view) when one of those is picked.

        /// <summary>The side the lower view shows: 3 root, 1 tip (sections; on curved parts 1 is the curve, seen along
        /// its length) or 0 leading, 2 trailing (along the side).</summary>
        int ViewSide => pick == Pick.Side ? index : pick == Pick.Curve ? 1 : pick == Pick.Corner ? (index == 0 || index == 3 ? 3 : 1) : 3;
        bool CurveView => work.Curved && ViewSide == 1;
        bool SectionView => ViewSide == 3 || (ViewSide == 1 && !work.Curved);

        /// <summary>The thickness handles of the lower view: corner numbers, -2 the curve's middle.</summary>
        int[] ViewHandles()
        {
            if (CurveView) return new[] { 1, -2, 2 };
            int k = ViewSide;
            return new[] { k, (k + 1) % WingShape.N };
        }

        static double GetT(WingShape s, int id) => id == -2 ? s.CT : s.T[id];
        static void SetT(WingShape s, int id, double t)
        {
            if (id == -2) s.CT = t;
            else if (s.Curved && id == 2) s.T[3] = t; // corner 2 follows corner 3
            else s.T[id] = t;
        }

        /// <summary>Thickness scale (pixels per metre): at least the top view's, more so the thickness fills about 60%.</summary>
        float SideZScale(float h)
        {
            double maxT = 0;
            foreach (int id in ViewHandles()) maxT = Math.Max(maxT, GetT(work, id));
            return (float)Math.Max(scale, Math.Min(0.6 * h / Math.Max(maxT, 0.01), scale * 50));
        }

        /// <summary>A point of the lower view: h the chord position y (sections), the span position x (straight sides)
        /// or the distance along the curve from its middle (curve); z up.</summary>
        Vector2 Side(Rect r, double h, double z, float zs)
        {
            float x = SectionView ? r.width / 2 - (float)((h - cy) * scale) : CurveView ? r.width / 2 + (float)(h * scale) : r.width / 2 + (float)((h - cx) * scale);
            return new Vector2(x, r.height / 2 - (float)(z * zs));
        }

        /// <summary>Where a handle sits across the lower view.</summary>
        double Across(int id)
        {
            if (CurveView)
            {
                double len = CurveArc(1);
                return id == 1 ? -len / 2 : id == 2 ? len / 2 : CurveArc(0.5) - len / 2;
            }
            return SectionView ? work.Y[id] : work.X[id];
        }

        /// <summary>Length along the curve from corner 1 to parameter v.</summary>
        double CurveArc(double v, int steps = 48)
        {
            double len = 0;
            work.CurvePoint(0, out double px, out double py, out _);
            int n = Math.Max(1, (int)Math.Round(steps * v));
            for (int i = 1; i <= n; i++)
            {
                work.CurvePoint(v * i / n, out double x, out double y, out _);
                len += Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                px = x; py = y;
            }
            return len;
        }

        string SideCaption()
        {
            float zx = SideZScale(SideH) / (float)scale;
            string what;
            switch (ViewSide)
            {
                case 0: what = "Leading side, along the span"; break;
                case 2: what = "Trailing side, along the span"; break;
                case 1: what = work.Curved ? "Curved side, along its length" : "Tip section, nose to the left"; break;
                default: what = "Root section, nose to the left"; break;
            }
            string grid = $"grid {Units.Num(ThicknessStep(SideZScale(SideH)))} m";
            return what + (zx > 1.05f ? $" (thickness x{zx:0.#}, {grid})" : $" ({grid})");
        }

        /// <summary>A round thickness step at least 10 px apart.</summary>
        static double ThicknessStep(float zs)
        {
            foreach (double st in new[] { 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5 })
                if (st * zs >= 10) return st;
            return 10;
        }

        double shadeMax;

        string ShadingLegend()
        {
            return $"Shading: thickness, 0 (dark) to {Units.Num(shadeMax)} m (light)";
        }

        static double Grid(double v) => Settings.Current.ShapeGrid ? Snap.Round(v, Settings.Current.ShapeGridSize) : v;

        void TopView(Rect r)
        {
            var ev = Event.current;
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition - r.position;
            bool inside = local.Contains(m);

            // ---- input ----
            if (ev.type == EventType.MouseDown && inside)
            {
                if (ev.button == 0)
                {
                    int hit = HitCorner(local, m), hitSide;
                    if (hit >= 0) { Select(Pick.Corner, hit); drag = Drag.Corner; }
                    else if (work.Curved && (Top(local, work.CX, work.CY) - m).magnitude < 9) { Select(Pick.Curve, 0); drag = Drag.CurvePoint; }
                    else if (target.Kind == WingKind.ControlSurface && !work.Curved && (PivotHandle(local) - m).magnitude < 9) drag = Drag.Pivot;
                    else if (target.Kind == WingKind.ControlSurface && !work.Curved && (PivotAngleHandle(local) - m).magnitude < 9) { drag = Drag.PivotAngle; dragStart = work.Clone(); }
                    else if ((hitSide = HitSide(local, m)) >= 0)
                    {
                        Select(Pick.Side, hitSide);
                        drag = Drag.Side;
                        dragStart = work.Clone();
                        FromTop(local, m, out dragX, out dragY);
                    }
                    else Select(Pick.None, 0);
                }
                else { drag = Drag.Pan; dragMouse = m; dragCx = cx; dragCy = cy; }
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && (drag == Drag.Corner || drag == Drag.Side || drag == Drag.Pivot || drag == Drag.PivotAngle || drag == Drag.CurvePoint || drag == Drag.Pan))
            {
                if (drag == Drag.Pan) { cx = dragCx - (m.x - dragMouse.x) / scale; cy = dragCy + (m.y - dragMouse.y) / scale; }
                else
                {
                    FromTop(local, m, out double x, out double y);
                    var c = work.Clone();
                    if (drag == Drag.Corner) { c.X[index] = Grid(x); c.Y[index] = Grid(y); }
                    else if (drag == Drag.Pivot) c.PivotY = Grid(y - PivotHandleX() * Math.Tan(c.PivotAngle * Math.PI / 180));
                    else if (drag == Drag.PivotAngle)
                    {
                        // turn the line about its middle (over the part's span), in whole degrees with the grid on
                        PivotSpan(out double x0, out double x1);
                        double xm = (x0 + x1) / 2, ym = dragStart.PivotYAt(xm);
                        if (Math.Abs(x - xm) > 1e-6)
                        {
                            double a = Math.Atan((y - ym) / (x - xm)) * 180 / Math.PI;
                            if (Settings.Current.ShapeGrid) a = Math.Round(a);
                            c.PivotAngle = Math.Max(-WingShape.MaxPivotAngle, Math.Min(WingShape.MaxPivotAngle, a));
                            c.PivotY = ym - xm * Math.Tan(c.PivotAngle * Math.PI / 180);
                        }
                    }
                    else if (drag == Drag.CurvePoint) { c.CX = Grid(x); c.CY = Grid(y); }
                    else
                    {
                        // the side keeps its angle: both its corners move by the same amount, its first corner on the grid
                        int a = index, b = (index + 1) % WingShape.N;
                        double dx = Grid(dragStart.X[a] + x - dragX) - dragStart.X[a], dy = Grid(dragStart.Y[a] + y - dragY) - dragStart.Y[a];
                        c = dragStart.Clone();
                        c.X[a] += dx; c.Y[a] += dy; c.X[b] += dx; c.Y[b] += dy;
                        // the curve moves whole: its far end is corner 3, and its middle point
                        if (c.Curved && index == 1) { c.X[3] += dx; c.Y[3] += dy; c.CX += dx; c.CY += dy; }
                    }
                    Try(c, false);
                }
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && (drag == Drag.Corner || drag == Drag.Side || drag == Drag.Pivot || drag == Drag.PivotAngle || drag == Drag.CurvePoint || drag == Drag.Pan)) { EndDrag(); ev.Use(); }
            else if (ev.type == EventType.ScrollWheel && inside)
            {
                FromTop(local, m, out double wx, out double wy);
                scale = Math.Max(2, Math.Min(2000, scale * (ev.delta.y > 0 ? 1 / 1.15 : 1.15)));
                cx = wx - (m.x - local.width / 2) / scale; cy = wy + (m.y - local.height / 2) / scale;
                ev.Use();
            }

            // ---- drawing ----
            if (ev.type != EventType.Repaint) return;
            var cv = topCanvas;
            cv.Begin(local.width, local.height, MainWindow.Scale, Paper);
            Shade(cv, local);
            DrawGrid(cv, local);
            var o = Top(local, 0, 0);
            cv.Line(o + new Vector2(-6, 0), o + new Vector2(6, 0), Axis, 1); cv.Line(o + new Vector2(0, -6), o + new Vector2(0, 6), Axis, 1);
            int hoverCorner = drag == Drag.None && inside ? HitCorner(local, m) : -1;
            int hoverSide = drag == Drag.None && inside && hoverCorner < 0 ? HitSide(local, m) : -1;
            // edge bands: the inner line of each edge
            for (int k = 0; k < WingShape.N; k++)
            {
                if (work.Edge[k] == EdgeProfile.None || work.SideLength(k) < WingShape.MinSide) continue;
                foreach (var seg in InnerLine(k)) cv.Line(Top(local, seg[0], seg[1]), Top(local, seg[2], seg[3]), Dim, 1);
            }
            if (target.Kind == WingKind.ControlSurface && work.Curved)
            {
                // the hinge: the chosen straight side, under the outline
                int ha = work.Hinge == 3 ? 3 : 0, hb = work.Hinge == 3 ? 0 : 1;
                cv.Line(Top(local, work.X[ha], work.Y[ha]), Top(local, work.X[hb], work.Y[hb]), HandleDim, 7);
            }
            for (int k = 0; k < WingShape.N; k++)
            {
                bool picked = pick == Pick.Side && index == k;
                var pl = work.SidePolyline(k);
                for (int i = 1; i < pl.Count; i++)
                    cv.Line(Top(local, pl[i - 1][0], pl[i - 1][1]), Top(local, pl[i][0], pl[i][1]), picked ? Handle : k == hoverSide ? Color.white : Ink, picked || k == hoverSide ? 3 : 2);
            }
            if (target.Kind == WingKind.ControlSurface && !work.Curved)
            {
                PivotSpan(out double x0, out double x1);
                cv.Line(Top(local, x0 - 0.1, work.PivotYAt(x0 - 0.1)), Top(local, x1 + 0.1, work.PivotYAt(x1 + 0.1)), HandleDim, 1.5f);
                cv.Box(PivotHandle(local), 9, Handle, drag == Drag.Pivot);
                // the turning box: a hollow square
                var ah = PivotAngleHandle(local);
                cv.Box(ah, 11, Handle, drag == Drag.PivotAngle);
                cv.Box(ah, 5, Paper, false);
            }
            for (int i = 0; i < WingShape.N; i++)
            {
                if (work.Curved && i == 2) continue; // on corner 3
                bool sideOn = pick == Pick.Side && (SideHas(index, i) || (work.Curved && index == 1 && i == 3));
                cv.Box(Top(local, work.X[i], work.Y[i]), 10, sideOn || pick == Pick.None || (pick == Pick.Corner && index == i) ? Handle : HandleDim,
                    pick == Pick.Corner && index == i, i == hoverCorner);
            }
            if (work.Curved)
            {
                bool on = pick == Pick.None || pick == Pick.Curve || (pick == Pick.Side && index == 1);
                bool hov = drag == Drag.None && inside && hoverCorner < 0 && (Top(local, work.CX, work.CY) - m).magnitude < 9;
                cv.Box(Top(local, work.CX, work.CY), 9, on ? Handle : HandleDim, pick == Pick.Curve, hov);
            }
            cv.Show(r);
        }

        static bool SideHas(int side, int corner) => corner == side || corner == (side + 1) % WingShape.N;

        void SideView(Rect r)
        {
            var ev = Event.current;
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition - r.position;
            float zs = SideZScale(r.height);
            int vk = ViewSide;
            var handles = ViewHandles();

            if (ev.type == EventType.MouseDown && ev.button == 0 && local.Contains(m))
            {
                int best = int.MinValue, bestSign = 1; float bestD = 9;
                foreach (int i in handles)
                    foreach (var sgn in new[] { 1, -1 })
                    {
                        float d = (Side(local, Across(i), sgn * GetT(work, i) / 2, zs) - m).magnitude;
                        if (d < bestD) { bestD = d; best = i; bestSign = sgn; }
                    }
                bool outline = best == int.MinValue && HitOutline(local, m, zs, out bestSign);
                // A box moves its corner, the outline all of the view's; the pick (and so the view) stays as it is.
                if (best != int.MinValue) { drag = Drag.Thickness; dragCorner = best; }
                else if (outline) drag = Drag.SideThickness;
                if (drag == Drag.Thickness || drag == Drag.SideThickness)
                {
                    dragStart = work.Clone();
                    dragSign = bestSign;
                    dragZ = (local.height / 2 - m.y) / zs;
                    dragZs = zs;
                    ev.Use();
                }
            }
            else if (ev.type == EventType.MouseDrag && (drag == Drag.Thickness || drag == Drag.SideThickness))
            {
                // dragging the top away from the middle (or the bottom) makes it thicker, by twice the movement;
                // the scale is the one the drag started with, so the view doesn't rescale under the mouse
                double dz = dragSign * ((local.height / 2 - m.y) / dragZs - dragZ) * 2;
                var c = dragStart.Clone();
                foreach (int i in drag == Drag.Thickness ? new[] { dragCorner } : handles)
                    SetT(c, i, Math.Max(WingShape.MinThickness, Math.Min(WingShape.MaxThickness, Snap.Round(GetT(dragStart, i) + dz, 0.01))));
                Try(c, false);
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && (drag == Drag.Thickness || drag == Drag.SideThickness)) { EndDrag(); ev.Use(); }

            if (ev.type != EventType.Repaint) return;
            if (drag == Drag.Thickness || drag == Drag.SideThickness) zs = dragZs;
            var cv = sideCanvas;
            cv.Begin(local.width, local.height, MainWindow.Scale, Paper);
            // grid: thickness steps across, the top view's grid along
            double tz = ThicknessStep(zs);
            for (double z = 0; z * zs <= local.height / 2; z += tz)
            {
                cv.HLine(local.height / 2 - (float)(z * zs), z == 0 ? Axis : GridLine);
                if (z > 0) cv.HLine(local.height / 2 + (float)(z * zs), GridLine);
            }
            double step = Math.Max(0.001, Settings.Current.ShapeGridSize);
            while (step * scale < 10) step *= 2;
            double c0 = SectionView ? cy : CurveView ? 0 : cx, half = local.width / 2 / scale;
            for (double h = Math.Floor((c0 - half) / step) * step; h <= c0 + half; h += step)
                cv.VLine(Side(local, h, 0, zs).x, Math.Abs(h) < step / 2 ? Axis : GridLine);

            bool sideTouched = drag == Drag.SideThickness || (drag == Drag.None && local.Contains(m) && HitOutline(local, m, zs, out _));
            Color ink = pick == Pick.Side ? Handle : sideTouched ? Color.white : Ink;
            if (SectionView) DrawSection(cv, local, zs, vk == 3 ? 0 : 1, ink);
            else DrawAlongSide(cv, local, zs, ink);
            if (target.Kind == WingKind.ControlSurface && SectionView && !work.Curved)
            {
                double sx = vk == 3 ? (work.X[3] + work.X[0]) / 2 : (work.X[1] + work.X[2]) / 2;
                var p = Side(local, work.PivotYAt(sx), 0, zs);
                cv.Line(p + new Vector2(-5, -5), p + new Vector2(5, 5), Handle, 1.5f); cv.Line(p + new Vector2(-5, 5), p + new Vector2(5, -5), Handle, 1.5f);
            }
            foreach (int i in handles)
            {
                bool sel = (pick == Pick.Corner && index == i) || (pick == Pick.Curve && i == -2);
                bool on = !(pick == Pick.Corner || pick == Pick.Curve) || sel;
                cv.Box(Side(local, Across(i), GetT(work, i) / 2, zs), 8, on ? Handle : HandleDim, sel);
                cv.Box(Side(local, Across(i), -GetT(work, i) / 2, zs), 8, on ? Handle : HandleDim, sel);
            }
            cv.Show(r);
        }

        /// <summary>The outline of the lower view under the mouse, and which face (+1 top, -1 bottom).</summary>
        bool HitOutline(Rect local, Vector2 m, float zs, out int sign)
        {
            sign = 1;
            float bestD = 6;
            bool hit = false;
            foreach (var seg in Outline(local, zs))
            {
                float d = SegmentDistance(m, seg.Key, seg.Value);
                if (d < bestD) { bestD = d; hit = true; sign = (seg.Key.y + seg.Value.y) / 2 <= local.height / 2 ? 1 : -1; }
            }
            return hit;
        }

        /// <summary>The lower view's outline as line segments (top and bottom faces).</summary>
        System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Vector2, Vector2>> Outline(Rect local, float zs)
        {
            var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Vector2, Vector2>>();
            int vk = ViewSide, vj = (vk + 1) % WingShape.N;
            if (CurveView)
            {
                const int n = 32;
                double len = CurveArc(1), along = -len / 2;
                work.CurvePoint(0, out double px, out double py, out double pt);
                for (int i = 1; i <= n; i++)
                {
                    work.CurvePoint((double)i / n, out double x, out double y, out double t);
                    double next = along + Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    foreach (int sgn in new[] { 1, -1 })
                        list.Add(new System.Collections.Generic.KeyValuePair<Vector2, Vector2>(Side(local, along, sgn * pt / 2, zs), Side(local, next, sgn * t / 2, zs)));
                    along = next; px = x; py = y; pt = t;
                }
            }
            else if (SectionView)
            {
                var sec = WingMesh.Section(work, vk == 3 ? 0 : 1, 40);
                bool flipZ = target.mirrored;
                for (int i = 1; i < sec.Count; i++)
                {
                    var a = sec[i - 1]; var b = sec[i];
                    double at = flipZ ? -a[2] : a[1], ab = flipZ ? -a[1] : a[2], bt = flipZ ? -b[2] : b[1], bb = flipZ ? -b[1] : b[2];
                    list.Add(new System.Collections.Generic.KeyValuePair<Vector2, Vector2>(Side(local, a[0], at, zs), Side(local, b[0], bt, zs)));
                    list.Add(new System.Collections.Generic.KeyValuePair<Vector2, Vector2>(Side(local, a[0], ab, zs), Side(local, b[0], bb, zs)));
                }
            }
            else
            {
                foreach (int sgn in new[] { 1, -1 })
                    list.Add(new System.Collections.Generic.KeyValuePair<Vector2, Vector2>(
                        Side(local, work.X[vk], sgn * work.T[vk] / 2, zs), Side(local, work.X[vj], sgn * work.T[vj] / 2, zs)));
            }
            return list;
        }

        void DrawSection(Canvas cv, Rect local, float zs, double u, Color c)
        {
            var sec = WingMesh.Section(work, u, 40);
            foreach (var seg in Outline(local, zs)) cv.Line(seg.Key, seg.Value, c, 1.5f);
            bool flipZ = target.mirrored;
            var f = sec[0]; var l = sec[sec.Count - 1];
            cv.Line(Side(local, f[0], flipZ ? -f[2] : f[1], zs), Side(local, f[0], flipZ ? -f[1] : f[2], zs), c, 1.5f);
            cv.Line(Side(local, l[0], flipZ ? -l[2] : l[1], zs), Side(local, l[0], flipZ ? -l[1] : l[2], zs), c, 1.5f);
        }

        /// <summary>A side seen square on (straight: along the span; the curve: along its length): its thickness from one
        /// end to the other.</summary>
        void DrawAlongSide(Canvas cv, Rect local, float zs, Color c)
        {
            foreach (var seg in Outline(local, zs)) cv.Line(seg.Key, seg.Value, c, 1.5f);
            var h = ViewHandles();
            foreach (int i in new[] { h[0], h[h.Length - 1] })
                cv.Line(Side(local, Across(i), GetT(work, i) / 2, zs), Side(local, Across(i), -GetT(work, i) / 2, zs), c, 1.5f);
        }

        /// <summary>The top view shaded by thickness (the real one: edges thin towards the outline).</summary>
        void Shade(Canvas cv, Rect local)
        {
            const int n = 24;
            var pts = new Vector2[n + 1, n + 1];
            var th = new double[n + 1, n + 1];
            double max = 0;
            for (int a = 0; a <= n; a++)
                for (int b = 0; b <= n; b++)
                {
                    double u = (double)a / n, v = (double)b / n;
                    work.Point(u, v, out double x, out double y);
                    work.Surface(x, y, work.Thickness(u, v), out double top, out double bottom);
                    pts[a, b] = Top(local, x, y);
                    th[a, b] = Math.Max(0, top - bottom);
                    max = Math.Max(max, th[a, b]);
                }
            shadeMax = max;
            if (max <= 0) return;
            Color Ramp(double t) => Color.Lerp(Thin, Thick, (float)(t / max));
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    cv.Triangle(pts[a, b], pts[a + 1, b], pts[a + 1, b + 1], Ramp(th[a, b]), Ramp(th[a + 1, b]), Ramp(th[a + 1, b + 1]));
                    cv.Triangle(pts[a, b], pts[a + 1, b + 1], pts[a, b + 1], Ramp(th[a, b]), Ramp(th[a + 1, b + 1]), Ramp(th[a, b + 1]));
                }
        }

        int HitCorner(Rect local, Vector2 m)
        {
            int best = -1; float bestD = 9;
            for (int i = 0; i < WingShape.N; i++)
            {
                if (work.Curved && i == 2) continue;
                float d = (Top(local, work.X[i], work.Y[i]) - m).magnitude - (pick == Pick.Corner && i == index ? 2 : 0);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        int HitSide(Rect local, Vector2 m)
        {
            int best = -1; float bestD = 7;
            for (int k = 0; k < WingShape.N; k++)
            {
                if (work.SideLength(k) < WingShape.MinSide) continue;
                var pl = work.SidePolyline(k);
                for (int i = 1; i < pl.Count; i++)
                {
                    float d = SegmentDistance(m, Top(local, pl[i - 1][0], pl[i - 1][1]), Top(local, pl[i][0], pl[i][1]));
                    if (d < bestD) { bestD = d; best = k; }
                }
            }
            return best;
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        void PivotSpan(out double x0, out double x1)
        {
            x0 = double.MaxValue; x1 = double.MinValue;
            for (int i = 0; i < WingShape.N; i++) { x0 = Math.Min(x0, work.X[i]); x1 = Math.Max(x1, work.X[i]); }
        }

        double PivotHandleX()
        {
            PivotSpan(out double x0, out double x1);
            return x1 + 0.1 + 12 / scale;
        }

        /// <summary>The box that moves the pivot line (past the tip end).</summary>
        Vector2 PivotHandle(Rect local) { double x = PivotHandleX(); return Top(local, x, work.PivotYAt(x)); }

        /// <summary>The box that turns it (past the root end).</summary>
        Vector2 PivotAngleHandle(Rect local)
        {
            PivotSpan(out double x0, out double x1);
            double x = x0 - 0.1 - 12 / scale;
            return Top(local, x, work.PivotYAt(x));
        }

        /// <summary>Side k moved inward by its edge width, as segments (x0, y0, x1, y1).</summary>
        System.Collections.Generic.List<double[]> InnerLine(int k)
        {
            var list = new System.Collections.Generic.List<double[]>();
            double sign = work.SignedArea() >= 0 ? 1 : -1, w = work.EdgeWidth[k];
            var pl = work.SidePolyline(k);
            for (int i = 1; i < pl.Count; i++)
            {
                double dx = pl[i][0] - pl[i - 1][0], dy = pl[i][1] - pl[i - 1][1], len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-9) continue;
                // inside is to the left of travel when the outline runs counter-clockwise
                double nx = -dy / len * sign * w, ny = dx / len * sign * w;
                list.Add(new[] { pl[i - 1][0] + nx, pl[i - 1][1] + ny, pl[i][0] + nx, pl[i][1] + ny });
            }
            return list;
        }

        void DrawGrid(Canvas cv, Rect local)
        {
            double step = Math.Max(0.001, Settings.Current.ShapeGridSize);
            while (step * scale < 10) step *= 2;
            FromTop(local, new Vector2(0, local.height), out double x0, out double y0);
            FromTop(local, new Vector2(local.width, 0), out double x1, out double y1);
            for (double x = Math.Floor(x0 / step) * step; x <= x1; x += step)
                cv.VLine(Top(local, x, 0).x, Math.Abs(x) < step / 2 ? Axis : GridLine);
            for (double y = Math.Floor(y0 / step) * step; y <= y1; y += step)
                cv.HLine(Top(local, 0, y).y, Math.Abs(y) < step / 2 ? Axis : GridLine);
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

            if (pick == Pick.Corner)
            {
                int i = index;
                GUILayout.Label("Corner: " + work.CornerName(i).ToLowerInvariant(), Style.Section);
                Value("Span (x)", "se_cx", work.X[i], v => { var c = work.Clone(); c.X[i] = v; return c; }, "m");
                Value("Chord (y)", "se_cy", work.Y[i], v => { var c = work.Clone(); c.Y[i] = v; return c; }, "m");
                Value("Thickness", "se_ct", work.T[i], v => { var c = work.Clone(); c.T[i] = v; return c; }, "m");
            }
            else if (pick == Pick.Curve)
            {
                GUILayout.Label("Curve: middle point", Style.Section);
                Value("Span (x)", "se_mx", work.CX, v => { var c = work.Clone(); c.CX = v; return c; }, "m");
                Value("Chord (y)", "se_my", work.CY, v => { var c = work.Clone(); c.CY = v; return c; }, "m");
                Value("Thickness", "se_mt", work.CT, v => { var c = work.Clone(); c.CT = v; return c; }, "m");
                GUILayout.Label("The curved side passes through this point; drag it either side of the straight line to bend the side out or in.", Style.Hint, GUILayout.Width(PanelW));
            }
            else if (pick == Pick.Side)
            {
                int k = index;
                GUILayout.Label("Edges: " + work.SideName(k).ToLowerInvariant() + " side", Style.Section);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Profile", GUILayout.Width(LabelW));
                if (GUILayout.Button("<", GUILayout.Width(24))) StepEdge(k, -1);
                GUILayout.Label(work.Edge[k].ToString(), Style.Center, GUILayout.Width(90));
                if (GUILayout.Button(">", GUILayout.Width(24))) StepEdge(k, 1);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                // the side's thickness: both its corners (and a curved side's middle) set to one value
                var ids = work.Curved && k == 1 ? new[] { 1, -2, 2 } : new[] { k, (k + 1) % WingShape.N };
                double mean = 0;
                foreach (int id in ids) mean += GetT(work, id) / ids.Length;
                Value("Thickness", "se_st", mean, v => { var c = work.Clone(); foreach (int id in ids) SetT(c, id, v); return c; }, "m");
                if (work.Edge[k] != EdgeProfile.None)
                    Value("Width", "se_ew", work.EdgeWidth[k], v => { var c = work.Clone(); c.EdgeWidth[k] = Math.Max(0, v); return c; }, "m");
                GUILayout.Label(EdgeHint(work.Edge[k]), Style.Hint, GUILayout.Width(PanelW));
            }
            else
            {
                GUILayout.Label("Selection", Style.Section);
                GUILayout.Label(work.Curved ? "Click a corner, a side or the curve's middle box in the top view to change it." : "Click a corner or a side in the top view to change it.", Style.Hint, GUILayout.Width(PanelW));
            }

            if (target.Kind == WingKind.ControlSurface && work.Curved)
            {
                GUILayout.Label("Hinge", Style.Section);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Turns about", GUILayout.Width(LabelW));
                bool step = GUILayout.Button("<", GUILayout.Width(24));
                GUILayout.Label(work.Hinge == 3 ? "Root side" : "Leading side", Style.Center, GUILayout.Width(90));
                step |= GUILayout.Button(">", GUILayout.Width(24));
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (step) { var c = work.Clone(); c.Hinge = c.Hinge == 3 ? 0 : 3; Try(c, true); }
                GUILayout.Label("The whole surface turns about this straight side (shaded in the top view).", Style.Hint, GUILayout.Width(PanelW));
            }
            else if (target.Kind == WingKind.ControlSurface)
            {
                GUILayout.Label("Pivot", Style.Section);
                Value("Chord (y)", "se_pv", work.PivotY, v => { var c = work.Clone(); c.PivotY = v; return c; }, "m");
                Value("Angle", "se_pa", work.PivotAngle, v => { var c = work.Clone(); c.PivotAngle = v; return c; }, "°");
                GUILayout.Label("The surface turns about this line. Chord: where it crosses the root's line (x = 0); angle: from the span, positive towards the nose. Drag the solid box to move it, the hollow one to turn it.", Style.Hint, GUILayout.Width(PanelW));
            }

            GUILayout.Label(target.TextureSwitch ? "Textures" : "Colour", Style.Section);
            if (target.TextureSwitch)
                GUILayout.Label("Textures Unlimited: choose the surface's and the edges' textures in the part's menu (and their colours in its recolour window).", Style.Hint, GUILayout.Width(PanelW));
            else
            {
                ColourRow("Surface", target.SurfaceColor, c => target.SetColors(c, target.EdgeColor, false));
                ColourRow("Edges", target.EdgeColor, c => target.SetColors(target.SurfaceColor, c, false));
            }

            GUILayout.Label("Part", Style.Section);
            string stats = $"Area {Units.Num(work.Area())} m², mass {Units.Mass(target.part.mass + target.part.GetResourceMass())}";
            if (target.Kind != WingKind.Panel) stats += $", lift rating {Units.Num(work.LiftCoefficient())}";
            if (target.FuelUnits > 0) stats += $", {Units.Num(target.FuelUnits)} units of fuel";
            GUILayout.Label(stats, Style.Hint, GUILayout.Width(PanelW));
            if (problem != null) GUILayout.Label(problem, Style.Problem, GUILayout.Width(PanelW));
        }

        void StepEdge(int k, int dir)
        {
            var values = (EdgeProfile[])Enum.GetValues(typeof(EdgeProfile));
            int i = Array.IndexOf(values, work.Edge[k]);
            var p = values[((i + dir) % values.Length + values.Length) % values.Length];
            var c = work.Clone(); c.Edge[k] = p;
            if (p != EdgeProfile.None && !(c.EdgeWidth[k] > 0)) c.EdgeWidth[k] = Math.Round(Math.Max(0.05, Math.Max(c.T[k], c.T[(k + 1) % WingShape.N]) * 1.5), 2);
            Try(c, true);
            fields.RefreshAll("se_ew");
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
            c.Normalize();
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

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
