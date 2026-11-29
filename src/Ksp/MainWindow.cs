using System;
using System.Collections.Generic;
using System.Linq;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// The LaserEdit window (IMGUI): Information, Global settings and Part settings tabs. Number fields apply on Enter or
    /// when they lose focus; a field with text that isn't a number turns red and changes nothing.
    /// </summary>
    internal sealed class MainWindow
    {
        const float Width = 470, LabelW = 130, FieldW = 70, TitleH = 30;
        const float HintW = Width - 32;            // full-width wrapped text (explicit widths keep IMGUI from overlapping rows)
        const float RowHintW = Width - LabelW - 40; // a hint under a row's controls
        static readonly string[] TabNames = { "Information", "Global", "Part" };
        static readonly string Version = typeof(MainWindow).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "?";

        public bool Visible;
        public Rect Rect;
        public Part Target;                  // the part the Part tab edits
        public HotkeyAction? Capturing;      // a hotkey waiting for its new key
        public bool TextFocused;             // one of our text fields has the keyboard
        bool tanksDirty;
        Vector2 scroll;
        float contentH;                      // the current tab's height, measured last repaint

        /// <summary>KSP's UI scale (Settings > Graphics > UI Scale); the whole window is drawn scaled by it.</summary>
        public static float Scale => Mathf.Clamp(GameSettings.UI_SCALE, 0.5f, 3f);

        /// <summary>Whether a point in GUI coordinates (y down, unscaled screen pixels) is over the window.</summary>
        public bool Contains(Vector2 guiPoint) => Visible && Rect.Contains(guiPoint / Scale);

        readonly Dictionary<string, string> buffers = new Dictionary<string, string>();
        readonly HashSet<string> bad = new HashSet<string>();
        readonly Dictionary<string, Action<double>> commits = new Dictionary<string, Action<double>>();
        string lastFocus = "";

        public MainWindow()
        {
            var s = Settings.Current;
            Rect = new Rect(s.WindowPos.x >= 0 ? s.WindowPos.x : Screen.width / Scale - Width - 60, s.WindowPos.y >= 0 ? s.WindowPos.y : 90, Width, 100);
        }

        public void Draw()
        {
            if (!Visible) return;
            GUI.skin = Style.Skin;
            float sc = Scale;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(sc, sc, 1));
            // Keep the window on screen (resolution or UI scale changes, a saved position from a bigger screen).
            float sw = Screen.width / sc, sh = Screen.height / sc;
            Rect.x = Mathf.Clamp(Rect.x, 0, Mathf.Max(0, sw - Width));
            Rect.y = Mathf.Clamp(Rect.y, 0, Mathf.Max(0, sh - 60));
            // GUILayout.Window fits the content but never shrinks a rect that's too tall, so the height is reset, only
            // in the Layout pass: on other events (clicks, scrolling) the window is drawn with the rect it's given, and
            // a zero height there made it flicker (0.1.2).
            if (Event.current.type == EventType.Layout) Rect.height = 0;
            Rect = GUILayout.Window(0x1A5E7ED1, Rect, DrawWindow, GUIContent.none, Style.Skin.window, GUILayout.Width(Width));
            GUI.matrix = matrix;
            GUI.skin = null;
        }

        void DrawWindow(int id)
        {
            GUI.skin = Style.Skin; // window functions run after OnGUI has put the skin back
            var s = Settings.Current;
            // The title is drawn here, not by the window style (which would put it inside the padding, over the tabs).
            GUI.Label(new Rect(12, 6, Width - 60, TitleH - 8), "LaserEdit " + Version, Style.Title);
            if (GUI.Button(new Rect(Width - 30, 7, 22, 20), "x", Style.Close)) { Visible = false; Blur(); }

            GUILayout.BeginHorizontal();
            for (int i = 0; i < TabNames.Length; i++)
                if (GUILayout.Button(TabNames[i], s.Tab == i ? Style.TabOn : Style.Tab, GUILayout.ExpandWidth(false)))
                {
                    if (s.Tab != i) { Blur(); s.Tab = i; s.Save(); scroll = Vector2.zero; contentH = 0; }
                }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Rule();

            // The scroll view gets an explicit height: the tab's measured height, up to what fits on screen.
            float maxH = Mathf.Clamp(Screen.height / Scale - Rect.y - 110, 150, 640);
            float h = Mathf.Min(contentH > 0 ? contentH : 300, maxH);
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUILayout.Height(h));
            GUILayout.BeginVertical(GUILayout.Width(Width - 40));
            switch (s.Tab)
            {
                case 0: InformationTab(); break;
                case 1: GlobalTab(s); break;
                default: PartTab(s); break;
            }
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) contentH = GUILayoutUtility.GetLastRect().height + 6;
            GUILayout.EndScrollView();
            TrackFocus();
            if (Event.current.type == EventType.Repaint && !string.IsNullOrEmpty(GUI.tooltip)) Tooltip(GUI.tooltip);
            GUI.DragWindow(new Rect(0, 0, Width - 34, TitleH));
        }

        // ---------------- Information ----------------

        void InformationTab()
        {
            GUILayout.Label("Craft information", Style.Section);
            GUILayout.Label("Delta-v and ISP per stage (in and out of the atmosphere), wet and dry mass, TWR, drag and its " +
                "speed graph, maximum speed in level flight and straight up, angular acceleration (reaction wheels, RCS, " +
                "control surfaces), and the centres of mass, lift and thrust, for any planet and altitude, arrive in " +
                "LaserEdit 0.2.0.", Style.Hint, GUILayout.Width(HintW));
        }

        // ---------------- Global ----------------

        void GlobalTab(Settings s)
        {
            GUILayout.Label("Snap", Style.Section);
            Row("Snap", "The stock snap toggle (C): rotation and move snap", () =>
            {
                bool on = GameSettings.VAB_USE_ANGLE_SNAP;
                if (GUILayout.Button(on ? "On" : "Off", on ? Style.On : GUI.skin.button, GUILayout.Width(60)) && EditorLogic.fetch != null)
                    EditorLogic.fetch.snapButton();
            });
            Row("Rotation snap", "Rotate tool, radial placement; Shift: fine", () =>
            {
                if (GUILayout.Button("<", GUILayout.Width(22))) { s.RotateSnap = Snap.NextAngle(s.RotateSnap, true); s.Save(); Refresh("rs"); }
                Number("rs", s.RotateSnap, v => { s.RotateSnap = Mathf.Clamp((float)v, 0.01f, 180); s.Save(); }, "°");
                if (GUILayout.Button(">", GUILayout.Width(22))) { s.RotateSnap = Snap.NextAngle(s.RotateSnap, false); s.Save(); Refresh("rs"); }
                GUILayout.Label("fine", Style.Small, GUILayout.ExpandWidth(false));
                Number("rsf", s.RotateSnapFine, v => { s.RotateSnapFine = Mathf.Clamp((float)v, 0.01f, 180); s.Save(); }, "°", 52);
            });
            Row("Move snap", s.GridMode ? "Part origins snap to a grid through the hangar's origin" : "Steps from where the part was when you grabbed it", () =>
            {
                if (GUILayout.Button("Relative", !s.GridMode ? Style.On : GUI.skin.button)) { s.GridMode = false; s.Save(); }
                if (GUILayout.Button("Grid", s.GridMode ? Style.On : GUI.skin.button)) { s.GridMode = true; s.Save(); }
            });
            if (s.GridMode)
                Row("Grid size", "", () => Number("gs", s.GridSize, v => { s.GridSize = Mathf.Clamp((float)v, 0.0001f, 100); s.Save(); }, "m"));
            else
                Row("Move step", "Shift: fine step", () =>
                {
                    Number("ms", s.MoveSnap, v => { s.MoveSnap = Mathf.Clamp((float)v, 0.0001f, 100); s.Save(); }, "m");
                    GUILayout.Label("fine", Style.Small, GUILayout.ExpandWidth(false));
                    Number("msf", s.MoveSnapFine, v => { s.MoveSnapFine = Mathf.Clamp((float)v, 0.0001f, 100); s.Save(); }, "m", 52);
                });
            if (!s.GridMode)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(LabelW + 4);
                foreach (var d in Snap.DistancePresets)
                    if (GUILayout.Button(Snap.Format(d), Math.Abs(d - s.MoveSnap) < 1e-9 ? Style.On : GUI.skin.button)) { s.MoveSnap = d; s.Save(); Refresh("ms"); }
                GUILayout.EndHorizontal();
            }
            Row("Unlimited move", "Move parts clear of the part they're attached to", () =>
            {
                bool v = GUILayout.Toggle(s.UnlimitedOffset, "");
                if (v != s.UnlimitedOffset) { s.UnlimitedOffset = v; s.Save(); }
            });
            if (!EditorAccess.CanHookMove)
                GUILayout.Label("The move tool hooks aren't available in this KSP version (see KSP.log): stock snapping applies.", Style.Hint, GUILayout.Width(HintW));

            CraftSection();
            TanksSection();
            HotkeysSection(s);
        }

        void CraftSection()
        {
            var ship = EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
            GUILayout.Label("Joints (all parts)", Style.Section);
            if (!GameSettings.ADVANCED_TWEAKABLES)
                GUILayout.Label("Rigid attachment and autostruts are advanced tweakables: turn those on in KSP's settings to see them on parts.", Style.Hint, GUILayout.Width(HintW));
            Row("Rigid attachment", "", () =>
            {
                if (GUILayout.Button("All on")) CraftTools.SetRigid(ship, true);
                if (GUILayout.Button("All off")) CraftTools.SetRigid(ship, false);
            });
            Row("Autostrut", "Parts with a forced mode are left alone", () =>
            {
                if (GUILayout.Button("Off")) CraftTools.SetAutoStrut(ship, Part.AutoStrutMode.Off);
                if (GUILayout.Button("Heaviest")) CraftTools.SetAutoStrut(ship, Part.AutoStrutMode.Heaviest);
                if (GUILayout.Button("Grandparent")) CraftTools.SetAutoStrut(ship, Part.AutoStrutMode.Grandparent);
                if (GUILayout.Button("Root")) CraftTools.SetAutoStrut(ship, Part.AutoStrutMode.Root);
            });
        }

        void TanksSection()
        {
            var ship = EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
            GUILayout.Label("Tanks", Style.Section);
            var totals = CraftTools.Resources(ship);
            if (totals.Count == 0) { GUILayout.Label("No resources on this craft.", Style.Hint, GUILayout.Width(HintW)); return; }
            GUILayout.Label("Every tank holding a resource is set to the same fill.", Style.Hint, GUILayout.Width(HintW));
            foreach (var t in totals)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent(t.Title, t.Tanks + (t.Tanks == 1 ? " tank" : " tanks")), GUILayout.Width(LabelW - 30));
                GUILayout.Label(Snap.Format(t.Amount, 1) + " / " + Snap.Format(t.Max, 1), Style.Small, GUILayout.Width(110));
                double pct = TankFill.Percent(t.Amount, t.Max);
                float slid = GUILayout.HorizontalSlider((float)pct, 0, 100, GUILayout.ExpandWidth(true));
                if (Mathf.Abs(slid - (float)pct) > 0.05f)
                {
                    CraftTools.SetFill(ship, t.Name, Mathf.Round(slid));
                    tanksDirty = true;
                    Refresh("tank:" + t.Name);
                }
                Number("tank:" + t.Name, Math.Round(pct, 1), v => { CraftTools.SetFill(ship, t.Name, v); tanksDirty = true; }, "%", 52);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            GUILayout.Space(LabelW - 26);
            if (GUILayout.Button("Empty all")) { foreach (var t in totals) CraftTools.SetFill(ship, t.Name, 0); tanksDirty = true; RefreshAll("tank:"); }
            if (GUILayout.Button("Fill all")) { foreach (var t in totals) CraftTools.SetFill(ship, t.Name, 100); tanksDirty = true; RefreshAll("tank:"); }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        /// <summary>Called every frame: after the tank sliders are let go, tell the editor (undo step, other mods).</summary>
        public void FlushTanks()
        {
            if (!tanksDirty || Input.GetMouseButton(0)) return;
            tanksDirty = false;
            var e = EditorLogic.fetch;
            if (e == null || e.ship == null) return;
            e.SetBackup();
            GameEvents.onEditorShipModified.Fire(e.ship);
        }

        void HotkeysSection(Settings s)
        {
            GUILayout.Label("Hotkeys", Style.Section);
            GUILayout.Label("Click a key, then press the new one (with Shift/Ctrl/Alt if wanted). Esc cancels, Backspace clears. " +
                "Point at a name for what it does.", Style.Hint, GUILayout.Width(HintW));
            foreach (HotkeyAction a in Enum.GetValues(typeof(HotkeyAction)))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent(Settings.KeyLabels[a], Settings.KeyHints[a]), GUILayout.Width(LabelW + 40));
                bool waiting = Capturing == a;
                if (GUILayout.Button(waiting ? "Press a key..." : s.Keys[a].ToString(), waiting ? Style.On : GUI.skin.button, GUILayout.Width(130)))
                    Capturing = waiting ? (HotkeyAction?)null : a;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Default keys")) { s.ResetKeys(); s.Save(); Capturing = null; }
            GUILayout.EndHorizontal();
        }

        /// <summary>Takes the key press for a hotkey being rebound (from OnGUI, before the window draws).</summary>
        public void CaptureKey(Event ev)
        {
            if (Capturing == null || ev.type != EventType.KeyDown || ev.keyCode == KeyCode.None) return;
            var k = ev.keyCode;
            if (k == KeyCode.LeftShift || k == KeyCode.RightShift || k == KeyCode.LeftControl || k == KeyCode.RightControl ||
                k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr || k == KeyCode.LeftCommand || k == KeyCode.RightCommand)
                return;
            var s = Settings.Current;
            if (k == KeyCode.Escape) { }
            else if (k == KeyCode.Backspace || k == KeyCode.Delete) s.Keys[Capturing.Value] = Hotkey.None;
            else s.Keys[Capturing.Value] = new Hotkey(k.ToString(), ev.shift, ev.control, ev.alt);
            s.Save();
            Log.Info($"Hotkey {Capturing.Value} = {s.Keys[Capturing.Value]}");
            Capturing = null;
            ev.Use();
        }

        // ---------------- Part ----------------

        void PartTab(Settings s)
        {
            var e = EditorLogic.fetch;
            if (Target != null && (e == null || e.ship == null || !e.ship.Contains(Target))) Target = null;
            if (Target == null)
            {
                GUILayout.Label("Part settings", Style.Section);
                GUILayout.Label("Right-click a part (or pick it up with the move or rotate tool) to edit it here.", Style.Hint, GUILayout.Width(HintW));
                return;
            }
            var part = Target;
            bool root = part == EditorLogic.RootPart;
            GUILayout.Label(part.partInfo != null ? part.partInfo.title : part.name, Style.Section);
            if (part.symmetryCounterparts.Count > 0)
                GUILayout.Label($"In symmetry with {part.symmetryCounterparts.Count} other part{(part.symmetryCounterparts.Count == 1 ? "" : "s")}: they follow.", Style.Hint, GUILayout.Width(HintW));

            Row("Relative to", root ? "The root part is placed in the hangar's axes" : s.CraftFrame ? "The root part's origin and axes" : "The parent part's origin and axes", () =>
            {
                if (GUILayout.Button("Parent part", !s.CraftFrame ? Style.On : GUI.skin.button)) { s.CraftFrame = false; s.Save(); RefreshAll("p"); }
                if (GUILayout.Button("Craft", s.CraftFrame ? Style.On : GUI.skin.button)) { s.CraftFrame = true; s.Save(); RefreshAll("p"); }
            });
            bool craft = s.CraftFrame;
            bool fine = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float step = (float)(fine ? s.MoveSnapFine : s.MoveSnap), turn = (float)(fine ? s.RotateSnapFine : s.RotateSnap);

            GUILayout.Label("Position (m)", Style.Header);
            var pos = PartMover.Position(part, craft);
            string[] axes = { "X", "Y", "Z" };
            for (int i = 0; i < 3; i++)
            {
                int axis = i;
                Row(axes[i], "", () =>
                {
                    if (GUILayout.Button("-", GUILayout.Width(24))) PartMover.Nudge(part, axis, -step, craft);
                    Number("pp" + axis, pos[axis], v => { var p = PartMover.Position(part, craft); p[axis] = (float)v; PartMover.SetPosition(part, p, craft); });
                    if (GUILayout.Button("+", GUILayout.Width(24))) PartMover.Nudge(part, axis, step, craft);
                    GUILayout.Label("± " + Snap.Format(step) + " m", Style.Small);
                });
            }

            GUILayout.Label("Rotation (°)", Style.Header);
            var rot = PartMover.Euler(part, craft);
            for (int i = 0; i < 3; i++)
            {
                int axis = i;
                Row(axes[i], "", () =>
                {
                    if (GUILayout.Button("-", GUILayout.Width(24))) PartMover.Turn(part, axis, -turn, craft);
                    Number("pr" + axis, rot[axis], v => { var r = PartMover.Euler(part, craft); r[axis] = (float)v; PartMover.SetEuler(part, r, craft); });
                    if (GUILayout.Button("+", GUILayout.Width(24))) PartMover.Turn(part, axis, turn, craft);
                    GUILayout.Label("± " + Snap.Format(turn) + "°", Style.Small);
                });
            }
            GUILayout.Label("Angles are Unity's (Z, then X, then Y). Buttons step by the snap values; Shift for fine steps.", Style.Hint, GUILayout.Width(HintW));

            GUILayout.Label("Move/rotate tool location", Style.Header);
            var cur = PartMover.AnchorOf(part);
            for (int row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < 4; c++)
                {
                    var a = ToolAnchors.All[row * 4 + c];
                    if (GUILayout.Button(a.ToString(), a == cur ? Style.On : GUI.skin.button, GUILayout.Width((Width - 60) / 4)))
                        PartMover.SetAnchor(part, a);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Auto is stock (move tool at the part's origin, rotate tool where it's attached). The others are on the " +
                "part's box in its own axes: Top/Bottom along its length, Left/Right, Front/Back. Kept until you leave the editor.", Style.Hint, GUILayout.Width(HintW));
        }

        // ---------------- Helpers ----------------

        /// <summary>The hint of the control under the mouse, drawn last inside the window (so it's on top).</summary>
        void Tooltip(string text)
        {
            var m = Event.current.mousePosition;
            var c = new GUIContent(text);
            float w = Mathf.Min(Style.Hint.CalcSize(c).x + 12, 260), h = Style.Hint.CalcHeight(c, w - 12) + 8;
            var r = new Rect(Mathf.Clamp(m.x + 12, 2, Width - w - 2), m.y + 18, w, h);
            if (r.yMax > Rect.height - 2) r.y = m.y - h - 4;
            GUI.Box(r, GUIContent.none);
            GUI.Label(new Rect(r.x + 6, r.y + 4, w - 12, h - 8), text, Style.Hint);
        }

        static void Rule()
        {
            var r = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) { var c = GUI.color; GUI.color = Style.Line; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = c; }
        }

        static void Row(string label, string hint, Action controls)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelW));
            controls();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(hint))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(LabelW + 4);
                GUILayout.Label(hint, Style.Hint, GUILayout.Width(RowHintW));
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>A number field: shows the live value unless it has the keyboard; applies on Enter or blur.</summary>
        void Number(string id, double value, Action<double> commit, string unit = null, float width = FieldW)
        {
            commits[id] = commit;
            bool focused = GUI.GetNameOfFocusedControl() == id;
            if (!focused || !buffers.ContainsKey(id)) { buffers[id] = Snap.Format(value); bad.Remove(id); }
            var ev = Event.current;
            if (focused && ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter))
            {
                Commit(id);
                ev.Use();
            }
            GUI.SetNextControlName(id);
            buffers[id] = GUILayout.TextField(buffers[id], bad.Contains(id) ? Style.FieldBad : GUI.skin.textField, GUILayout.Width(width));
            if (unit != null) GUILayout.Label(unit, Style.Small, GUILayout.ExpandWidth(false));
        }

        void Commit(string id)
        {
            if (!buffers.TryGetValue(id, out var text) || !commits.TryGetValue(id, out var commit)) return;
            if (Snap.TryParse(text, out double v))
            {
                bad.Remove(id);
                try { commit(v); }
                catch (Exception ex) { Log.Error("Applying " + id + " failed: " + ex); }
                buffers.Remove(id); // show the applied value next frame
            }
            else bad.Add(id);
        }

        /// <summary>Applies a field when it loses the keyboard (click elsewhere, Tab).</summary>
        void TrackFocus()
        {
            if (Event.current.type != EventType.Repaint) return;
            string now = GUI.GetNameOfFocusedControl() ?? "";
            if (now != lastFocus && lastFocus.Length > 0 && buffers.ContainsKey(lastFocus)) Commit(lastFocus);
            lastFocus = now;
            TextFocused = now.Length > 0 && GUIUtility.keyboardControl != 0;
        }

        void Refresh(string id) { buffers.Remove(id); bad.Remove(id); }
        void RefreshAll(string prefix) { foreach (var k in buffers.Keys.Where(k => k.StartsWith(prefix)).ToList()) Refresh(k); }

        public void Blur()
        {
            GUI.FocusControl(null);
            GUIUtility.keyboardControl = 0;
            TextFocused = false;
        }
    }
}
