using System;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// The shape window for a procedural tank: a top view (looking down the axis: x right, z up) with the picked end's
    /// handles (radius, or width, depth and corner; the top's offset), and a side view (x right, height up) with the
    /// ends' widths, the height and the curve points. Orange boxes are dragged on a grid; the column on the right holds
    /// the exact values. Every edit is checked (TankShape.Problem) and applied live; a finished one is one undo step.
    /// </summary>
    internal sealed class TankEditor
    {
        public static TankEditor Instance;
        public static void Open(ModuleLaserTank m) { if (Instance != null) Instance.Show(m); }

        const float Width = 620, ViewW = 340, TopH = 200, SideH = 280, PanelW = 236, LabelW = 80, FieldW = 62, TitleH = 30;
        static readonly Color Paper = new Color(0.19f, 0.37f, 0.62f, 1), GridLine = new Color(1f, 1f, 1f, 0.12f),
            Axis = new Color(1f, 1f, 1f, 0.4f), Ink = new Color(0.97f, 0.98f, 1f, 1), Dim = new Color(0.9f, 0.95f, 1f, 0.45f),
            Handle = new Color(0.98f, 0.66f, 0.22f, 1), HandleDim = new Color(0.98f, 0.66f, 0.22f, 0.6f);

        public bool Visible;
        public Rect Rect;
        ModuleLaserTank target;
        TankShape work;
        int end;            // the end the top view edits: 0 bottom, 1 top
        string problem;
        readonly NumberFields fields = new NumberFields();
        readonly Canvas topCanvas = new Canvas(), sideCanvas = new Canvas();

        double scale = 60, panX, panZ, panY;
        enum Drag { None, EndWidth, EndDepth, EndCorner, Offset, BottomWidth, TopWidth, TopCentre, Point, Pan }
        Drag drag;
        int dragPoint;
        Vector2 dragMouse;
        double dragPanX, dragPanZ, dragPanY;
        bool dragInSide;

        public bool TextFocused => fields.TextFocused;
        public bool Edits(Part p) => Visible && target != null && target.part == p;
        public bool Dragging => drag != Drag.None;
        public bool Contains(Vector2 guiPoint) => Visible && Rect.Contains(guiPoint / MainWindow.Scale);

        public TankEditor()
        {
            Rect = new Rect(Screen.width / MainWindow.Scale - Width - 520, 90, Width, 100);
        }

        void Show(ModuleLaserTank m)
        {
            target = m;
            work = m.Shape.Clone();
            end = 0; problem = null;
            fields.RefreshAll("te");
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

        public void Dispose() { topCanvas.Dispose(); sideCanvas.Dispose(); }

        bool TargetAlive()
        {
            if (target == null || target.part == null || target.Shape == null) return false;
            var e = EditorLogic.fetch;
            // attached or not (held, or a loose part): only a deleted part (destroyed) closes the window
            return e != null && target.part.gameObject != null && target.part.gameObject.activeInHierarchy;
        }

        public void Tick()
        {
            if (!Visible) return;
            if (!TargetAlive()) { Close(); return; }
            if (drag != Drag.None && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2)) EndDrag();
        }

        TankEnd End => end == 0 ? work.Bottom : work.Top;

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
            Rect = GUILayout.Window(0x1A5E7ED3, Rect, Window, GUIContent.none, Style.Skin.window, GUILayout.Width(Width));
            GUI.matrix = matrix;
            GUI.skin = null;
        }

        void Window(int id)
        {
            GUI.skin = Style.Skin;
            if (!TargetAlive()) { Close(); return; }
            if (drag == Drag.None) work = target.Shape.Clone();
            string title = target.part.partInfo != null ? target.part.partInfo.title : "Procedural tank";
            GUI.Label(new Rect(12, 6, Width - 60, TitleH - 8), title, Style.Title);
            if (GUI.Button(new Rect(Width - 30, 7, 22, 20), "x", Style.Close)) { Close(); return; }

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(ViewW));
            GUILayout.Label($"Top, looking down: the {(end == 0 ? "bottom" : "top")} end (grid {Units.Num(GridStep())} m)", Style.Small);
            var top = GUILayoutUtility.GetRect(ViewW, TopH, GUILayout.Width(ViewW), GUILayout.Height(TopH));
            TopView(top);
            GUILayout.Label("Side", Style.Small);
            var side = GUILayoutUtility.GetRect(ViewW, SideH, GUILayout.Width(ViewW), GUILayout.Height(SideH));
            SideView(side);
            GUILayout.Label("Top view: drag the picked end's boxes (size, corner; the top's centre moves it sideways). Side view: drag the ends' widths, the top (height and offset) and the curve points; click an end to pick it. Right-drag pans, the wheel zooms.",
                Style.Hint, GUILayout.Width(ViewW));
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
            double w = 0;
            for (int i = 0; i <= 20; i++) w = Math.Max(w, work.HalfWidthAt(work.Height * i / 20));
            double d = Math.Max(work.Bottom.HalfDepth, work.Top.HalfDepth) * Math.Max(1, w / Math.Max(work.Bottom.HalfWidth, work.Top.HalfWidth));
            double spanX = 2 * w + Math.Abs(work.OffsetX), spanZ = 2 * d + Math.Abs(work.OffsetZ);
            scale = Math.Min(Math.Min((ViewW - 40) / spanX, (TopH - 30) / spanZ), (SideH - 40) / work.Height);
            scale = Math.Max(2, Math.Min(2000, scale));
            panX = work.OffsetX / 2; panZ = work.OffsetZ / 2; panY = 0;
        }

        double GridStep() => Math.Max(0.001, Settings.Current.ShapeGridSize);
        static double Grid(double v) => Settings.Current.ShapeGrid ? Snap.Round(v, Settings.Current.ShapeGridSize) : v;

        Vector2 TopP(Rect r, double x, double z) => new Vector2(r.width / 2 + (float)((x - panX) * scale), r.height / 2 - (float)((z - panZ) * scale));
        void FromTop(Rect r, Vector2 p, out double x, out double z) { x = panX + (p.x - r.width / 2) / scale; z = panZ - (p.y - r.height / 2) / scale; }
        // side view: height h above the bottom; the middle of the tank at the middle of the view
        Vector2 SideP(Rect r, double x, double h) => new Vector2(r.width / 2 + (float)((x - panX) * scale), r.height / 2 - (float)((h - work.Height / 2 - panY) * scale));
        void FromSide(Rect r, Vector2 p, out double x, out double h) { x = panX + (p.x - r.width / 2) / scale; h = work.Height / 2 + panY - (p.y - r.height / 2) / scale; }

        void EndCentre(int e, out double x, out double z) { x = e == 0 ? 0 : work.OffsetX; z = e == 0 ? 0 : work.OffsetZ; }

        /// <summary>The picked end's handles in the top view: width (or radius), depth, corner, and the top's centre.</summary>
        void TopHandles(Rect r, out Vector2 w, out Vector2 d, out Vector2 c, out Vector2 centre)
        {
            var e = End;
            EndCentre(end, out double x, out double z);
            centre = TopP(r, x, z);
            w = TopP(r, x + e.HalfWidth, z);
            d = TopP(r, x, z + e.HalfDepth);
            double k = 1 - Math.Sqrt(0.5);
            c = TopP(r, x + e.HalfWidth - e.Corner * k, z + e.HalfDepth - e.Corner * k);
        }

        void StartDrag(Drag d, Vector2 m, bool side)
        {
            drag = d; dragMouse = m; dragInSide = side;
            dragPanX = panX; dragPanZ = panZ; dragPanY = panY;
        }

        void TopView(Rect r)
        {
            var ev = Event.current;
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition - r.position;
            bool inside = local.Contains(m);
            TopHandles(local, out var hw, out var hd, out var hc, out var hcen);
            bool rect = End.Type == TankSection.Rectangle;

            if (ev.type == EventType.MouseDown && inside)
            {
                if (ev.button == 0)
                {
                    if ((hw - m).magnitude < 9) StartDrag(Drag.EndWidth, m, false);
                    else if (rect && (hd - m).magnitude < 9) StartDrag(Drag.EndDepth, m, false);
                    else if (rect && (hc - m).magnitude < 9) StartDrag(Drag.EndCorner, m, false);
                    else if (end == 1 && (hcen - m).magnitude < 9) StartDrag(Drag.Offset, m, false);
                    else
                    {
                        // a click on the other end's outline picks it
                        int other = 1 - end;
                        if (NearLoop(local, other, m)) { end = other; fields.RefreshAll("te_e"); }
                    }
                }
                else StartDrag(Drag.Pan, m, false);
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && drag != Drag.None && !dragInSide)
            {
                if (drag == Drag.Pan) { panX = dragPanX - (m.x - dragMouse.x) / scale; panZ = dragPanZ + (m.y - dragMouse.y) / scale; }
                else
                {
                    FromTop(local, m, out double x, out double z);
                    EndCentre(end, out double ex, out double ez);
                    var c = work.Clone();
                    var e = end == 0 ? c.Bottom : c.Top;
                    switch (drag)
                    {
                        case Drag.EndWidth:
                            double hwid = Math.Max(TankShape.Min, Grid(x - ex));
                            if (e.Type == TankSection.Round) e.Radius = hwid; else e.Width = 2 * hwid;
                            break;
                        case Drag.EndDepth: e.Depth = 2 * Math.Max(TankShape.Min, Grid(z - ez)); break;
                        case Drag.EndCorner:
                            double k = 1 - Math.Sqrt(0.5);
                            e.Corner = Grid(((e.Width / 2 - (x - ex)) + (e.Depth / 2 - (z - ez))) / 2 / k);
                            e.Corner = Math.Max(TankShape.Min, Math.Min(Math.Min(e.Width, e.Depth) / 2, e.Corner));
                            break;
                        case Drag.Offset: c.OffsetX = Grid(x); c.OffsetZ = Grid(z); break;
                    }
                    Try(c, false);
                }
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && drag != Drag.None && !dragInSide) { EndDrag(); ev.Use(); }
            else if (ev.type == EventType.ScrollWheel && inside) { Zoom(ev.delta.y); ev.Use(); }

            if (ev.type != EventType.Repaint) return;
            var cv = topCanvas;
            cv.Begin(local.width, local.height, MainWindow.Scale, Paper);
            double step = GridStep();
            while (step * scale < 10) step *= 2;
            FromTop(local, new Vector2(0, local.height), out double x0, out double z0);
            FromTop(local, new Vector2(local.width, 0), out double x1, out double z1);
            for (double x = Math.Floor(x0 / step) * step; x <= x1; x += step) cv.VLine(TopP(local, x, 0).x, Math.Abs(x) < step / 2 ? Axis : GridLine);
            for (double z = Math.Floor(z0 / step) * step; z <= z1; z += step) cv.HLine(TopP(local, 0, z).y, Math.Abs(z) < step / 2 ? Axis : GridLine);
            // the widest section (curved tanks), then the other end, then the picked end on top
            if (work.Points.Count > 0) DrawLoop(cv, local, WidestT(), Dim, 1);
            DrawLoop(cv, local, 1 - end, NearLoop(local, 1 - end, m) && drag == Drag.None ? Color.white : Dim, 1.5f);
            DrawLoop(cv, local, end, Ink, 2);
            cv.Box(hw, 9, Handle, drag == Drag.EndWidth);
            if (rect) { cv.Box(hd, 9, Handle, drag == Drag.EndDepth); cv.Box(hc, 8, Handle, drag == Drag.EndCorner); }
            if (end == 1) cv.Box(hcen, 9, Handle, drag == Drag.Offset);
            else { var o = TopP(local, work.OffsetX, work.OffsetZ); cv.Line(o + new Vector2(-4, -4), o + new Vector2(4, 4), Dim, 1); cv.Line(o + new Vector2(-4, 4), o + new Vector2(4, -4), Dim, 1); }
            cv.Show(r);
        }

        double WidestT()
        {
            double best = 0, bw = 0;
            for (int i = 0; i <= 40; i++) { double w = work.HalfWidthAt(work.Height * i / 40); if (w > bw) { bw = w; best = i / 40.0; } }
            return best;
        }

        void DrawLoop(Canvas cv, Rect local, double t, Color c, float width)
        {
            var s = work.SectionAt(t);
            work.Centre(t, out double cx, out _, out double cz);
            for (int j = 0; j < TankShape.Ring; j++)
            {
                int k = (j + 1) % TankShape.Ring;
                cv.Line(TopP(local, s[j, 0] + cx, s[j, 1] + cz), TopP(local, s[k, 0] + cx, s[k, 1] + cz), c, width);
            }
        }

        bool NearLoop(Rect local, double t, Vector2 m)
        {
            var s = work.SectionAt(t);
            work.Centre(t, out double cx, out _, out double cz);
            for (int j = 0; j < TankShape.Ring; j++)
            {
                int k = (j + 1) % TankShape.Ring;
                if (SegmentDistance(m, TopP(local, s[j, 0] + cx, s[j, 1] + cz), TopP(local, s[k, 0] + cx, s[k, 1] + cz)) < 5) return true;
            }
            return false;
        }

        void SideView(Rect r)
        {
            var ev = Event.current;
            var local = new Rect(0, 0, r.width, r.height);
            Vector2 m = ev.mousePosition - r.position;
            bool inside = local.Contains(m);
            var bw = SideP(local, work.Bottom.HalfWidth, 0);
            var tw = SideP(local, work.OffsetX + work.Top.HalfWidth, work.Height);
            var tc = SideP(local, work.OffsetX, work.Height);

            if (ev.type == EventType.MouseDown && inside)
            {
                if (ev.button == 0)
                {
                    int pt = -1;
                    for (int i = 0; i < work.Points.Count; i++)
                        if ((PointBox(local, i) - m).magnitude < 9) pt = i;
                    if (pt >= 0) { dragPoint = pt; StartDrag(Drag.Point, m, true); }
                    else if ((tw - m).magnitude < 9) { end = 1; StartDrag(Drag.TopWidth, m, true); }
                    else if ((bw - m).magnitude < 9) { end = 0; StartDrag(Drag.BottomWidth, m, true); }
                    else if ((tc - m).magnitude < 9) { end = 1; StartDrag(Drag.TopCentre, m, true); }
                    else if (Math.Abs(m.y - tc.y) < 5) end = 1;
                    else if (Math.Abs(m.y - bw.y) < 5) end = 0;
                    fields.RefreshAll("te_e");
                }
                else StartDrag(Drag.Pan, m, true);
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && drag != Drag.None && dragInSide)
            {
                if (drag == Drag.Pan) { panX = dragPanX - (m.x - dragMouse.x) / scale; panY = dragPanY + (m.y - dragMouse.y) / scale; }
                else
                {
                    // the height is read with the drag's starting frame (the view is centred on the tank's middle)
                    FromSide(local, m, out double x, out double h);
                    var c = work.Clone();
                    switch (drag)
                    {
                        case Drag.BottomWidth: c.Bottom.SetHalfWidth(Math.Max(TankShape.Min, Grid(x))); break;
                        case Drag.TopWidth: c.Top.SetHalfWidth(Math.Max(TankShape.Min, Grid(x - c.OffsetX))); break;
                        case Drag.TopCentre:
                            c.OffsetX = Grid(x);
                            double newH = Math.Max(TankShape.Min, Grid(h));
                            // keep the bottom where it is on screen: the view centres on the middle, so pan with it
                            panY += (work.Height - newH) / 2;
                            c.Height = newH;
                            break;
                        case Drag.Point:
                            c.Points[dragPoint][0] = Grid(h);
                            c.Centre(Math.Max(0, Math.Min(1, c.Points[dragPoint][0] / c.Height)), out double ax, out _, out _);
                            c.Points[dragPoint][1] = Math.Max(TankShape.Min, Grid(x - ax));
                            break;
                    }
                    if (!Try(c, false) && drag == Drag.TopCentre) panY -= (work.Height - c.Height) / 2;
                }
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && drag != Drag.None && dragInSide) { EndDrag(); ev.Use(); }
            else if (ev.type == EventType.ScrollWheel && inside) { Zoom(ev.delta.y); ev.Use(); }

            if (ev.type != EventType.Repaint) return;
            var cv = sideCanvas;
            cv.Begin(local.width, local.height, MainWindow.Scale, Paper);
            double step = GridStep();
            while (step * scale < 10) step *= 2;
            FromSide(local, new Vector2(0, local.height), out double x0, out double h0);
            FromSide(local, new Vector2(local.width, 0), out double x1, out double h1);
            for (double x = Math.Floor(x0 / step) * step; x <= x1; x += step) cv.VLine(SideP(local, x, 0).x, Math.Abs(x) < step / 2 ? Axis : GridLine);
            for (double h = Math.Floor(h0 / step) * step; h <= h1; h += step) cv.HLine(SideP(local, 0, h).y, Math.Abs(h) < step / 2 ? Axis : GridLine);

            // axis, outline, ends
            cv.Line(SideP(local, 0, 0), tc, Dim, 1);
            const int n = 48;
            for (int i = 0; i < n; i++)
            {
                double ta = (double)i / n, tb = (double)(i + 1) / n;
                work.Centre(ta, out double ca, out _, out _); work.Centre(tb, out double cb, out _, out _);
                double wa = work.HalfWidthAt(ta * work.Height), wb = work.HalfWidthAt(tb * work.Height);
                cv.Line(SideP(local, ca + wa, ta * work.Height), SideP(local, cb + wb, tb * work.Height), Ink, 2);
                cv.Line(SideP(local, ca - wa, ta * work.Height), SideP(local, cb - wb, tb * work.Height), Ink, 2);
            }
            cv.Line(SideP(local, -work.Bottom.HalfWidth, 0), bw, end == 0 ? Handle : Ink, end == 0 ? 3 : 2);
            cv.Line(SideP(local, work.OffsetX - work.Top.HalfWidth, work.Height), tw, end == 1 ? Handle : Ink, end == 1 ? 3 : 2);
            cv.Box(bw, 9, Handle, drag == Drag.BottomWidth);
            cv.Box(tw, 9, Handle, drag == Drag.TopWidth);
            cv.Box(tc, 9, Handle, drag == Drag.TopCentre);
            for (int i = 0; i < work.Points.Count; i++) cv.Box(PointBox(local, i), 9, Handle, drag == Drag.Point && dragPoint == i);
            cv.Show(r);
        }

        Vector2 PointBox(Rect local, int i)
        {
            var p = work.Points[i];
            work.Centre(Math.Max(0, Math.Min(1, p[0] / work.Height)), out double ax, out _, out _);
            return SideP(local, ax + p[1], p[0]);
        }

        void Zoom(float delta)
        {
            scale = Math.Max(2, Math.Min(2000, scale * (delta > 0 ? 1 / 1.15 : 1.15)));
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        // ---------------- Values column ----------------

        void Panel()
        {
            var s = Settings.Current;
            GUILayout.Label("Grid", Style.Section);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(s.ShapeGrid ? "Snap on" : "Snap off", s.ShapeGrid ? Style.On : GUI.skin.button, GUILayout.Width(80))) { s.ShapeGrid = !s.ShapeGrid; s.Save(); }
            fields.Number("te_grid", s.ShapeGridSize, v => { s.ShapeGridSize = Math.Max(0.001, Math.Min(10, v)); s.Save(); }, "m", FieldW);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Fit")) Fit();
            GUILayout.EndHorizontal();

            GUILayout.Label("Size", Style.Section);
            Value("Height", "te_h", work.Height, v => { var c = work.Clone(); c.Height = v; return c; }, "m");

            GUILayout.Label("Ends", Style.Section);
            GUILayout.BeginHorizontal();
            for (int e = 0; e < 2; e++)
                if (GUILayout.Button(e == 0 ? "Bottom" : "Top", end == e ? Style.On : GUI.skin.button, GUILayout.Width(PanelW / 2 - 6)) && end != e)
                { end = e; fields.RefreshAll("te_e"); }
            GUILayout.EndHorizontal();
            int en = end;
            TankEnd Pick(TankShape c) => en == 0 ? c.Bottom : c.Top;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Section", GUILayout.Width(LabelW));
            if (GUILayout.Button("<", GUILayout.Width(24))) SwitchSection();
            GUILayout.Label(End.Type == TankSection.Round ? "Round" : "Rectangle", Style.Center, GUILayout.Width(80));
            if (GUILayout.Button(">", GUILayout.Width(24))) SwitchSection();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (End.Type == TankSection.Round)
                Value("Radius", "te_er", End.Radius, v => { var c = work.Clone(); Pick(c).Radius = v; return c; }, "m");
            else
            {
                Value("Width (x)", "te_ew", End.Width, v => { var c = work.Clone(); Pick(c).Width = v; return c; }, "m");
                Value("Depth (z)", "te_ed", End.Depth, v => { var c = work.Clone(); Pick(c).Depth = v; return c; }, "m");
                Value("Corner radius", "te_ec", End.Corner, v => { var c = work.Clone(); Pick(c).Corner = v; return c; }, "m");
            }

            GUILayout.Label("Top offset", Style.Section);
            Value("Sideways (x)", "te_ox", work.OffsetX, v => { var c = work.Clone(); c.OffsetX = v; return c; }, "m");
            Value("Forward (z)", "te_oz", work.OffsetZ, v => { var c = work.Clone(); c.OffsetZ = v; return c; }, "m");

            GUILayout.Label("Curve points", Style.Section);
            int remove = -1;
            for (int i = 0; i < work.Points.Count; i++)
            {
                int k = i;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Point {i + 1}", Style.Small, GUILayout.Width(LabelW));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Remove", GUILayout.Width(70))) remove = k;
                GUILayout.EndHorizontal();
                Value("  Height", "te_p" + k + "h", work.Points[k][0], v => { var c = work.Clone(); c.Points[k][0] = v; return c; }, "m");
                Value("  Half-width", "te_p" + k + "w", work.Points[k][1], v => { var c = work.Clone(); c.Points[k][1] = v; return c; }, "m");
            }
            if (remove >= 0) { var c = work.Clone(); c.Points.RemoveAt(remove); Try(c, true); fields.RefreshAll("te_p"); }
            else if (work.Points.Count < 2 && GUILayout.Button("Add a point")) AddPoint();
            GUILayout.Label("The side curves through the points (half-width: from the axis, in the side view).", Style.Hint, GUILayout.Width(PanelW));

            GUILayout.Label(target.TextureSwitch ? "Textures" : "Colour", Style.Section);
            if (target.TextureSwitch)
                GUILayout.Label("Textures Unlimited: choose the tank's texture in the part's menu (and its colours in its recolour window).", Style.Hint, GUILayout.Width(PanelW));
            else
            {
                ColourRow("Side", target.SideColor, c => target.SetColors(c, target.EndColor));
                ColourRow("Ends", target.EndColor, c => target.SetColors(target.SideColor, c));
            }

            GUILayout.Label("Part", Style.Section);
            string stats = $"Volume {Units.Num(work.Volume())} m³, mass {Units.Mass(target.part.mass + target.part.GetResourceMass())}";
            if (target.FuelUnits > 0) stats += $", {Units.Num(target.FuelUnits)} units of fuel";
            GUILayout.Label(stats, Style.Hint, GUILayout.Width(PanelW));
            if (problem != null) GUILayout.Label(problem, Style.Problem, GUILayout.Width(PanelW));
        }

        void SwitchSection()
        {
            var c = work.Clone();
            var e = end == 0 ? c.Bottom : c.Top;
            if (e.Type == TankSection.Round)
            {
                e.Type = TankSection.Rectangle;
                e.Width = e.Depth = 2 * e.Radius;
                e.Corner = Math.Max(TankShape.Min, Math.Round(e.Radius * 0.2, 2));
            }
            else
            {
                e.Type = TankSection.Round;
                e.Radius = Math.Max(e.Width, e.Depth) / 2;
            }
            Try(c, true);
            fields.RefreshAll("te_e");
        }

        /// <summary>A new point in the middle of the widest gap, on the current curve (the shape doesn't change).</summary>
        void AddPoint()
        {
            var hs = new System.Collections.Generic.List<double> { 0 };
            foreach (var p in work.Points) hs.Add(p[0]);
            hs.Add(work.Height);
            int gap = 0;
            for (int i = 1; i < hs.Count - 1; i++) if (hs[i + 1] - hs[i] > hs[gap + 1] - hs[gap]) gap = i;
            double h = (hs[gap] + hs[gap + 1]) / 2;
            var c = work.Clone();
            c.Points.Insert(gap, new[] { h, work.HalfWidthAt(h) });
            Try(c, true);
            fields.RefreshAll("te_p");
        }

        void Value(string label, string id, double value, Func<double, TankShape> change, string unit)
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
            GUILayout.Label(label, GUILayout.Width(LabelW - 20));
            var sw = GUILayoutUtility.GetRect(18, 18, GUILayout.Width(18), GUILayout.Height(18));
            if (Event.current.type == EventType.Repaint) { var old = GUI.color; GUI.color = c; GUI.DrawTexture(sw, Texture2D.whiteTexture); GUI.color = old; }
            GUILayout.BeginVertical();
            float nh = GUILayout.HorizontalSlider(h, 0, 1), ns = GUILayout.HorizontalSlider(sat, 0, 1), nv = GUILayout.HorizontalSlider(v, 0, 1);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (Mathf.Abs(nh - h) > 1e-4f || Mathf.Abs(ns - sat) > 1e-4f || Mathf.Abs(nv - v) > 1e-4f) set(Color.HSVToRGB(nh, ns, nv));
        }

        bool Try(TankShape c, bool final)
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
                fields.RefreshAll("te_");
            }
        }
    }
}
