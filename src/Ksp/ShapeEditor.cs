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
            Handle = new Color(0.98f, 0.66f, 0.22f, 1), HandleDim = new Color(0.98f, 0.66f, 0.22f, 0.6f);

        public bool Visible;
        public Rect Rect;
        ModuleLaserWing target;
        WingShape work;
        enum Pick { None, Corner, Side }
        Pick pick;
        int index;          // the picked corner or side
        string problem;
        readonly NumberFields fields = new NumberFields();
        readonly Canvas topCanvas = new Canvas(), sideCanvas = new Canvas();

        // top view: centre (metres) and pixels per metre; the side view shares the chord scale
        double cx, cy, scale = 40;
        enum Drag { None, Corner, Side, Thickness, SideThickness, Pivot, Pan }
        Drag drag;
        Vector2 dragMouse;
        double dragCx, dragCy, dragX, dragY, dragZ;
        int dragSign;
        WingShape dragStart;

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
            return e != null && e.ship != null && e.ship.Contains(target.part);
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
            float zx = SideZScale(SideH) / (float)scale;
            GUILayout.Label(zx > 1.05f ? $"Side, along the span (thickness x{zx:0.#})" : "Side, along the span", Style.Small);
            var sideR = GUILayoutUtility.GetRect(ViewW, SideH, GUILayout.Width(ViewW), GUILayout.Height(SideH));
            SideView(sideR);
            GUILayout.Label("Top: click a corner or a side to pick it, drag to move it" + (target.Kind == WingKind.ControlSurface ? "; drag the pivot line's box" : "") +
                ". Side: drag a box or the root or tip outline up and down for thickness. Right-drag pans, the wheel zooms.", Style.Hint, GUILayout.Width(ViewW));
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
                    else if (target.Kind == WingKind.ControlSurface && (PivotHandle(local) - m).magnitude < 9) drag = Drag.Pivot;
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
            else if (ev.type == EventType.MouseDrag && (drag == Drag.Corner || drag == Drag.Side || drag == Drag.Pivot || drag == Drag.Pan))
            {
                if (drag == Drag.Pan) { cx = dragCx - (m.x - dragMouse.x) / scale; cy = dragCy + (m.y - dragMouse.y) / scale; }
                else
                {
                    FromTop(local, m, out double x, out double y);
                    var c = work.Clone();
                    if (drag == Drag.Corner) { c.X[index] = Grid(x); c.Y[index] = Grid(y); }
                    else if (drag == Drag.Pivot) c.PivotY = Grid(y);
                    else
                    {
                        // the side keeps its angle: both its corners move by the same amount, its first corner on the grid
                        int a = index, b = (index + 1) % WingShape.N;
                        double dx = Grid(dragStart.X[a] + x - dragX) - dragStart.X[a], dy = Grid(dragStart.Y[a] + y - dragY) - dragStart.Y[a];
                        c = dragStart.Clone();
                        c.X[a] += dx; c.Y[a] += dy; c.X[b] += dx; c.Y[b] += dy;
                    }
                    Try(c, false);
                }
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && (drag == Drag.Corner || drag == Drag.Side || drag == Drag.Pivot || drag == Drag.Pan)) { EndDrag(); ev.Use(); }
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
            DrawGrid(cv, local);
            var o = Top(local, 0, 0);
            cv.Line(o + new Vector2(-6, 0), o + new Vector2(6, 0), Axis, 1); cv.Line(o + new Vector2(0, -6), o + new Vector2(0, 6), Axis, 1);
            int hoverCorner = drag == Drag.None && inside ? HitCorner(local, m) : -1;
            int hoverSide = drag == Drag.None && inside && hoverCorner < 0 ? HitSide(local, m) : -1;
            // edge bands: the inner line of each edge
            for (int k = 0; k < WingShape.N; k++)
            {
                if (work.Edge[k] == EdgeProfile.None || work.SideLength(k) < WingShape.MinSide) continue;
                InnerLine(k, out double ax, out double ay, out double bx, out double by);
                cv.Line(Top(local, ax, ay), Top(local, bx, by), Dim, 1);
            }
            for (int k = 0; k < WingShape.N; k++)
            {
                int j = (k + 1) % WingShape.N;
                bool picked = pick == Pick.Side && index == k;
                cv.Line(Top(local, work.X[k], work.Y[k]), Top(local, work.X[j], work.Y[j]), picked ? Handle : k == hoverSide ? Color.white : Ink, picked || k == hoverSide ? 3 : 2);
            }
            if (target.Kind == WingKind.ControlSurface)
            {
                PivotSpan(out double x0, out double x1);
                cv.Line(Top(local, x0 - 0.1, work.PivotY), Top(local, x1 + 0.1, work.PivotY), HandleDim, 1.5f);
                cv.Box(PivotHandle(local), 9, Handle, drag == Drag.Pivot);
            }
            for (int i = 0; i < WingShape.N; i++)
                cv.Box(Top(local, work.X[i], work.Y[i]), 10, pick == Pick.Side && SideHas(index, i) ? Handle : pick == Pick.None || (pick == Pick.Corner && index == i) ? Handle : HandleDim,
                    pick == Pick.Corner && index == i, i == hoverCorner);
            cv.Show(r);
        }

        static bool SideHas(int side, int corner) => corner == side || corner == (side + 1) % WingShape.N;

        void SideView(Rect r)
        {
            var ev = Event.current;
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition - r.position;
            float zs = SideZScale(r.height);

            if (ev.type == EventType.MouseDown && ev.button == 0 && local.Contains(m))
            {
                int best = -1, bestSign = 1; float bestD = 9;
                for (int i = 0; i < WingShape.N; i++)
                    foreach (var sgn in new[] { 1, -1 })
                    {
                        float d = (Side(local, work.Y[i], sgn * work.T[i] / 2, zs) - m).magnitude - (pick == Pick.Corner && i == index ? 2 : 0);
                        if (d < bestD) { bestD = d; best = i; bestSign = sgn; }
                    }
                int outline = best < 0 ? HitOutline(local, m, zs, out bestSign) : -1;
                if (best >= 0 && !(pick == Pick.Side && SideHas(index, best))) { Select(Pick.Corner, best); drag = Drag.Thickness; }
                else if (best >= 0 || outline >= 0)
                {
                    if (outline >= 0) Select(Pick.Side, outline);
                    drag = Drag.SideThickness;
                }
                if (drag == Drag.Thickness || drag == Drag.SideThickness)
                {
                    dragStart = work.Clone();
                    dragSign = bestSign;
                    dragZ = (local.height / 2 - m.y) / zs;
                    ev.Use();
                }
            }
            else if (ev.type == EventType.MouseDrag && (drag == Drag.Thickness || drag == Drag.SideThickness))
            {
                // dragging the top away from the middle (or the bottom) makes it thicker, by twice the movement
                double dz = dragSign * ((local.height / 2 - m.y) / zs - dragZ) * 2;
                var c = dragStart.Clone();
                for (int i = 0; i < WingShape.N; i++)
                {
                    bool moves = drag == Drag.Thickness ? i == index : SideHas(index, i);
                    if (moves) c.T[i] = Math.Max(WingShape.MinThickness, Math.Min(WingShape.MaxThickness, Snap.Round(dragStart.T[i] + dz, 0.01)));
                }
                Try(c, false);
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && (drag == Drag.Thickness || drag == Drag.SideThickness)) { EndDrag(); ev.Use(); }

            if (ev.type != EventType.Repaint) return;
            var cv = sideCanvas;
            cv.Begin(local.width, local.height, MainWindow.Scale, Paper);
            cv.HLine(local.height / 2, Axis);
            bool rootPicked = pick == Pick.Side && index == 3, tipPicked = pick == Pick.Side && index == 1;
            DrawSection(cv, local, zs, 1, tipPicked ? Handle : Dim);   // tip
            DrawSection(cv, local, zs, 0, rootPicked ? Handle : Ink);  // root
            if (target.Kind == WingKind.ControlSurface)
            {
                var p = Side(local, work.PivotY, 0, zs);
                cv.Line(p + new Vector2(-5, -5), p + new Vector2(5, 5), Handle, 1.5f); cv.Line(p + new Vector2(-5, 5), p + new Vector2(5, -5), Handle, 1.5f);
            }
            for (int i = 0; i < WingShape.N; i++)
            {
                bool on = pick == Pick.None || (pick == Pick.Corner && index == i) || (pick == Pick.Side && SideHas(index, i));
                bool sel = pick == Pick.Corner && index == i;
                cv.Box(Side(local, work.Y[i], work.T[i] / 2, zs), 8, on ? Handle : HandleDim, sel);
                cv.Box(Side(local, work.Y[i], -work.T[i] / 2, zs), 8, on ? Handle : HandleDim, sel);
            }
            cv.Show(r);
        }

        /// <summary>The root (side 3) or tip (side 1) outline under the mouse in the side view, and which face (+1 top, -1 bottom).</summary>
        int HitOutline(Rect local, Vector2 m, float zs, out int sign)
        {
            sign = 1;
            int best = -1; float bestD = 6;
            foreach (var (side, u) in new[] { (3, 0.0), (1, 1.0) })
            {
                var sec = WingMesh.Section(work, u, 40);
                for (int i = 1; i < sec.Count; i++)
                    for (int f = 1; f <= 2; f++)
                    {
                        double za = target.mirrored ? -sec[i - 1][3 - f] : sec[i - 1][f], zb = target.mirrored ? -sec[i][3 - f] : sec[i][f];
                        float d = SegmentDistance(m, Side(local, sec[i - 1][0], za, zs), Side(local, sec[i][0], zb, zs));
                        if (d < bestD) { bestD = d; best = side; sign = (za + zb) >= 0 ? 1 : -1; }
                    }
            }
            return best;
        }

        void DrawSection(Canvas cv, Rect local, float zs, double u, Color c)
        {
            var sec = WingMesh.Section(work, u, 40);
            bool flipZ = target.mirrored;
            for (int i = 1; i < sec.Count; i++)
            {
                var a = sec[i - 1]; var b = sec[i];
                double at = flipZ ? -a[2] : a[1], ab = flipZ ? -a[1] : a[2], bt = flipZ ? -b[2] : b[1], bb = flipZ ? -b[1] : b[2];
                cv.Line(Side(local, a[0], at, zs), Side(local, b[0], bt, zs), c, 1.5f);
                cv.Line(Side(local, a[0], ab, zs), Side(local, b[0], bb, zs), c, 1.5f);
            }
            var f = sec[0]; var l = sec[sec.Count - 1];
            cv.Line(Side(local, f[0], f[1], zs), Side(local, f[0], f[2], zs), c, 1.5f);
            cv.Line(Side(local, l[0], l[1], zs), Side(local, l[0], l[2], zs), c, 1.5f);
        }

        int HitCorner(Rect local, Vector2 m)
        {
            int best = -1; float bestD = 9;
            for (int i = 0; i < WingShape.N; i++)
            {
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
                int j = (k + 1) % WingShape.N;
                float d = SegmentDistance(m, Top(local, work.X[k], work.Y[k]), Top(local, work.X[j], work.Y[j]));
                if (d < bestD) { bestD = d; best = k; }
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
                GUILayout.Label("Corner: " + WingShape.CornerNames[i].ToLowerInvariant(), Style.Section);
                Value("Span (x)", "se_cx", work.X[i], v => { var c = work.Clone(); c.X[i] = v; return c; }, "m");
                Value("Chord (y)", "se_cy", work.Y[i], v => { var c = work.Clone(); c.Y[i] = v; return c; }, "m");
                Value("Thickness", "se_ct", work.T[i], v => { var c = work.Clone(); c.T[i] = v; return c; }, "m");
            }
            else if (pick == Pick.Side)
            {
                int k = index;
                GUILayout.Label("Edges: " + WingShape.SideNames[k].ToLowerInvariant() + " side", Style.Section);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Profile", GUILayout.Width(LabelW));
                if (GUILayout.Button("<", GUILayout.Width(24))) StepEdge(k, -1);
                GUILayout.Label(work.Edge[k].ToString(), Style.Center, GUILayout.Width(90));
                if (GUILayout.Button(">", GUILayout.Width(24))) StepEdge(k, 1);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (work.Edge[k] != EdgeProfile.None)
                    Value("Width", "se_ew", work.EdgeWidth[k], v => { var c = work.Clone(); c.EdgeWidth[k] = Math.Max(0, v); return c; }, "m");
                GUILayout.Label(EdgeHint(work.Edge[k]), Style.Hint, GUILayout.Width(PanelW));
            }
            else
            {
                GUILayout.Label("Selection", Style.Section);
                GUILayout.Label("Click a corner or a side in the top view to change it.", Style.Hint, GUILayout.Width(PanelW));
            }

            if (target.Kind == WingKind.ControlSurface)
            {
                GUILayout.Label("Pivot", Style.Section);
                Value("Chord (y)", "se_pv", work.PivotY, v => { var c = work.Clone(); c.PivotY = v; return c; }, "m");
                GUILayout.Label("The surface turns about this line, parallel to the span.", Style.Hint, GUILayout.Width(PanelW));
            }

            GUILayout.Label("Colour", Style.Section);
            ColourRow("Surface", target.SurfaceColor, c => target.SetColors(c, target.EdgeColor, false));
            ColourRow("Edges", target.EdgeColor, c => target.SetColors(target.SurfaceColor, c, false));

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
