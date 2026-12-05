using System;
using System.Collections.Generic;
using KSP.UI.Screens;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// LaserEdit in the VAB and SPH: the toolbar button and window, the hotkeys, the gizmo hooks (GizmoHook), and which
    /// part the Part tab edits (the last one right-clicked or picked up with the move/rotate tool).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class LaserEditEditor : MonoBehaviour
    {
        const string HoverLock = "LaserEdit_window", TypingLock = "LaserEdit_typing";
        static bool loggedHooks;

        MainWindow window;
        ShapeEditor shapes;
        TankEditor tanks;
        ApplicationLauncherButton button;
        Texture2D icon;
        bool hoverLocked, typingLocked;
        readonly ClickBlocker blocker = new ClickBlocker();
        readonly Dictionary<string, KeyCode> keyCodes = new Dictionary<string, KeyCode>(StringComparer.OrdinalIgnoreCase);

        void Awake()
        {
            if (!loggedHooks)
            {
                loggedHooks = true;
                EditorAccess.LogStatus();
                foreach (var a in AssemblyLoader.loadedAssemblies)
                    if (a.name == "EditorExtensionsRedux" || a.name == "PreciseEditor")
                        Log.Warn(a.name + " is installed too: LaserEdit replaces it, and both change the move and rotate tools. Remove one of them.");
            }
            window = new MainWindow();
            shapes = ShapeEditor.Instance = new ShapeEditor();
            tanks = TankEditor.Instance = new TankEditor();
            gameObject.AddComponent<GizmoHook>();
            GameEvents.onPartActionUIShown.Add(OnPartActionShown);
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onEditorPartDeleted.Add(OnPartDeleted);
            GameEvents.onEditorShipModified.Add(OnShipModified);
        }

        void OnShipModified(ShipConstruct s) => window.InfoDirty = true;

        void Start()
        {
            if (ApplicationLauncher.Ready) AddButton();
        }

        void OnDestroy()
        {
            GameEvents.onPartActionUIShown.Remove(OnPartActionShown);
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onEditorPartDeleted.Remove(OnPartDeleted);
            GameEvents.onEditorShipModified.Remove(OnShipModified);
            window.DisposeInfo();
            shapes.Close();
            shapes.Dispose();
            blocker.Destroy();
            if (ShapeEditor.Instance == shapes) ShapeEditor.Instance = null;
            tanks.Close();
            tanks.Dispose();
            if (TankEditor.Instance == tanks) TankEditor.Instance = null;
            if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
            if (icon != null) Destroy(icon);
            Unlock();
            var s = Settings.Current;
            s.WindowPos = new Vector2(window.Rect.x, window.Rect.y);
            s.Save();
            PartMover.ForgetParts();
        }

        void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;
            if (icon == null) icon = Style.Icon();
            button = ApplicationLauncher.Instance.AddModApplication(() => SetVisible(true), () => SetVisible(false), null, null, null, null,
                ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH, icon);
            if (window.Visible) button.SetTrue(false);
        }

        void SetVisible(bool v)
        {
            window.Visible = v;
            if (!v) { window.Capturing = null; Unlock(); }
            if (button != null) { if (v) button.SetTrue(false); else button.SetFalse(false); }
        }

        void OnPartActionShown(UIPartActionWindow w, Part p)
        {
            if (p != null && HighLogic.LoadedSceneIsEditor) window.Target = p;
        }

        void OnPartDeleted(Part p)
        {
            if (window.Target == p) window.Target = null;
            if (shapes.Edits(p)) shapes.Close();
            if (tanks.Edits(p)) tanks.Close();
        }

        void Update()
        {
            var e = EditorLogic.fetch;
            if (e == null) return;
            var selected = EditorAccess.Selected(e);
            if (selected != null && (e.EditorConstructionMode == ConstructionMode.Move || e.EditorConstructionMode == ConstructionMode.Rotate)
                && e.ship != null && e.ship.Contains(selected))
                window.Target = selected;
            window.FlushTanks();
            window.UpdateInfo();
            shapes.Tick();
            tanks.Tick();
            Hotkeys(e);
            Locks();
            blocker.Cover(0, window.Rect, MainWindow.Scale, window.Visible);
            blocker.Cover(1, shapes.Rect, MainWindow.Scale, shapes.Visible);
            blocker.Cover(2, tanks.Rect, MainWindow.Scale, tanks.Visible);
        }

        // ---------------- Hotkeys ----------------

        void Hotkeys(EditorLogic e)
        {
            if (window.Capturing != null || window.TextFocused || shapes.TextFocused || tanks.TextFocused) return;
            // Like the stock snap key: not while a text field (ship name, a robotics window) has the keyboard or the editor is locked.
            if (!InputLockManager.IsUnlocked(ControlTypes.EDITOR_SYM_SNAP_UI)) return;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr);
            var s = Settings.Current;
            foreach (var kv in s.Keys)
            {
                var k = kv.Value;
                if (k.IsNone || !Input.GetKeyDown(Code(k.Key)) || !k.Matches(k.Key, shift, ctrl, alt)) continue;
                Run(kv.Key, s, e);
                break;
            }
        }

        KeyCode Code(string name)
        {
            if (!keyCodes.TryGetValue(name, out var c))
            {
                try { c = (KeyCode)Enum.Parse(typeof(KeyCode), name, true); }
                catch { c = KeyCode.None; Log.Warn("Unknown key name in hotkeys: " + name); }
                keyCodes[name] = c;
            }
            return c;
        }

        void Run(HotkeyAction a, Settings s, EditorLogic e)
        {
            switch (a)
            {
                case HotkeyAction.CycleSnapAngle:
                case HotkeyAction.CycleSnapAngleBack:
                    s.RotateSnap = Snap.NextAngle(s.RotateSnap, a == HotkeyAction.CycleSnapAngleBack);
                    s.Save();
                    Message($"Rotation snap {Snap.Format(s.RotateSnap)}°");
                    break;
                case HotkeyAction.ToggleGrid:
                    s.GridMode = !s.GridMode;
                    s.Save();
                    Message(s.GridMode ? $"Grid mode on ({Snap.Format(s.GridSize)} m)" : $"Grid mode off (relative steps of {Snap.Format(s.MoveSnap)} m)");
                    break;
                case HotkeyAction.CenterVertical:
                case HotkeyAction.CenterHorizontal:
                case HotkeyAction.CenterHorizontalOther:
                {
                    var p = PartMover.UnderMouse();
                    int axis = a == HotkeyAction.CenterVertical ? 1 : a == HotkeyAction.CenterHorizontal ? 2 : 0;
                    if (p != null && PartMover.CenterOnParent(p, axis)) Message("Centred " + p.partInfo.title);
                    else if (p != null) Message("Only surface-attached parts can be centred on their parent");
                    break;
                }
                case HotkeyAction.Straighten:
                {
                    var p = PartMover.UnderMouse();
                    if (p != null && p != EditorLogic.RootPart) { PartMover.Straighten(p, s.RotateSnap); Message($"Straightened {p.partInfo.title} to {Snap.Format(s.RotateSnap)}°"); }
                    break;
                }
                case HotkeyAction.ToggleSurfaceAttach:
                    {
                        // as Editor Extensions: the held part's surface attachment (its attach rule) on or off
                        var held = EditorLogic.SelectedPart;
                        if (held == null) break;
                        held.attachRules.srfAttach = !held.attachRules.srfAttach;
                        Message($"surface attachment {(held.attachRules.srfAttach ? "on" : "off")} for {held.partInfo?.title ?? held.name}");
                        break;
                    }
                case HotkeyAction.ToggleWindow:
                    SetVisible(!window.Visible);
                    break;
            }
        }

        static void Message(string text) => ScreenMessages.PostScreenMessage("LaserEdit: " + text, 2f, ScreenMessageStyle.UPPER_CENTER);

        // ---------------- Input locks ----------------

        /// <summary>While the mouse is over the window the editor ignores clicks; while one of its fields has the
        /// keyboard the editor ignores keys (WASD would rotate a part).</summary>
        void Locks()
        {
            var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool over = window.Contains(mouse) || shapes.Contains(mouse) || shapes.Dragging || tanks.Contains(mouse) || tanks.Dragging;
            if (over != hoverLocked)
            {
                hoverLocked = over;
                if (over) InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK | ControlTypes.EDITOR_ICON_PICK | ControlTypes.EDITOR_PAD_PICK_PLACE, HoverLock);
                else InputLockManager.RemoveControlLock(HoverLock);
            }
            bool typing = (window.Visible && (window.TextFocused || window.Capturing != null)) || (shapes.Visible && shapes.TextFocused) || (tanks.Visible && tanks.TextFocused);
            if (typing != typingLocked)
            {
                typingLocked = typing;
                if (typing) InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT | ControlTypes.EDITOR_GIZMO_TOOLS | ControlTypes.EDITOR_SYM_SNAP_UI
                    | ControlTypes.EDITOR_UNDO_REDO | ControlTypes.EDITOR_MODE_SWITCH | ControlTypes.CAMERACONTROLS, TypingLock);
                else InputLockManager.RemoveControlLock(TypingLock);
            }
        }

        void Unlock()
        {
            InputLockManager.RemoveControlLock(HoverLock);
            InputLockManager.RemoveControlLock(TypingLock);
            hoverLocked = typingLocked = false;
        }

        void OnGUI()
        {
            var ev = Event.current;
            // A click outside both windows takes the keyboard away from their fields (which applies what was typed).
            if (ev.type == EventType.MouseDown && !window.Contains(ev.mousePosition) && !shapes.Contains(ev.mousePosition) && !tanks.Contains(ev.mousePosition) && (window.TextFocused || shapes.TextFocused || tanks.TextFocused))
                window.Blur();
            shapes.Draw();
            tanks.Draw();
            if (!window.Visible) return;
            window.CaptureKey(ev);
            window.Draw();
        }
    }
}
