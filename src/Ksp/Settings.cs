using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>The actions that have hotkeys (rebindable in the Global tab).</summary>
    internal enum HotkeyAction { CycleSnapAngle, CycleSnapAngleBack, ToggleGrid, CenterVertical, CenterHorizontal, CenterHorizontalOther, Straighten, ToggleSurfaceAttach, ToggleWindow }

    /// <summary>The player's settings: GameData/LaserEdit/PluginData/settings.cfg (node LASEREDIT).</summary>
    internal sealed class Settings
    {
        public double RotateSnap = 15, RotateSnapFine = 5;
        public double MoveSnap = 0.1, MoveSnapFine = 0.01;
        public double GridSize = 0.25;
        public bool GridMode;
        public bool UnlimitedOffset;
        public bool CraftFrame;          // Part tab: values relative to the craft (root part) instead of the parent part
        public int Tab = 1;
        // Information tab
        public string InfoBody = "";      // empty: the home planet (or, in flight, where the vessel is)
        public double InfoAltitude = 0, InfoSpeed = 100;
        // Blueprint editor
        public bool ShapeGrid = true;
        public double ShapeGridSize = 0.25;
        public bool InfoWheels = true, InfoRcs = false, InfoSurfaces = true, DragGraph, ControlGraph;
        public Vector2 WindowPos = new Vector2(-1, -1);
        public readonly Dictionary<HotkeyAction, Hotkey> Keys = Defaults();

        public static readonly Dictionary<HotkeyAction, string> KeyLabels = new Dictionary<HotkeyAction, string>
        {
            { HotkeyAction.CycleSnapAngle, "Next snap angle" },
            { HotkeyAction.CycleSnapAngleBack, "Previous snap angle" },
            { HotkeyAction.ToggleGrid, "Grid mode on/off" },
            { HotkeyAction.CenterVertical, "Centre on parent: along" },
            { HotkeyAction.CenterHorizontal, "Centre on parent: across" },
            { HotkeyAction.CenterHorizontalOther, "Centre on parent: other side" },
            { HotkeyAction.Straighten, "Straighten rotation" },
            { HotkeyAction.ToggleSurfaceAttach, "Surface attachment on/off" },
            { HotkeyAction.ToggleWindow, "Open/close LaserEdit" },
        };

        public static readonly Dictionary<HotkeyAction, string> KeyHints = new Dictionary<HotkeyAction, string>
        {
            { HotkeyAction.CycleSnapAngle, "Rotation snap: 1, 2.5, 5, 10, 15, 22.5, 30, 45, 90°" },
            { HotkeyAction.CycleSnapAngleBack, "" },
            { HotkeyAction.ToggleGrid, "Move tool snaps positions to the grid" },
            { HotkeyAction.CenterVertical, "Part under the mouse, along its parent's length" },
            { HotkeyAction.CenterHorizontal, "Part under the mouse, across its parent (Z)" },
            { HotkeyAction.CenterHorizontalOther, "Part under the mouse, across its parent (X)" },
            { HotkeyAction.Straighten, "Part under the mouse: angles to the snap angle" },
            { HotkeyAction.ToggleSurfaceAttach, "The part being placed: can it stick to surfaces" },
            { HotkeyAction.ToggleWindow, "" },
        };

        static Dictionary<HotkeyAction, Hotkey> Defaults() => new Dictionary<HotkeyAction, Hotkey>
        {
            { HotkeyAction.CycleSnapAngle, new Hotkey("B") },
            { HotkeyAction.CycleSnapAngleBack, new Hotkey("B", shift: true) },
            { HotkeyAction.ToggleGrid, new Hotkey("G") },
            { HotkeyAction.CenterVertical, new Hotkey("V") },
            { HotkeyAction.CenterHorizontal, new Hotkey("H") },
            { HotkeyAction.CenterHorizontalOther, new Hotkey("H", shift: true) },
            { HotkeyAction.Straighten, new Hotkey("T", shift: true) },
            { HotkeyAction.ToggleSurfaceAttach, new Hotkey("T") },
            { HotkeyAction.ToggleWindow, Hotkey.None },
        };

        public void ResetKeys()
        {
            foreach (var kv in Defaults()) Keys[kv.Key] = kv.Value;
        }

        static Settings current;
        public static Settings Current => current ?? (current = Load());

        static string FilePath => Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "LaserEdit", "PluginData", "settings.cfg");

        static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) { Log.Info("No settings file yet: using defaults."); return s; }
                var root = ConfigNode.Load(FilePath);
                var n = root?.GetNode("LASEREDIT");
                if (n == null) return s;
                s.RotateSnap = Num(n, "rotateSnap", s.RotateSnap, 0.01, 180);
                s.RotateSnapFine = Num(n, "rotateSnapFine", s.RotateSnapFine, 0.01, 180);
                s.MoveSnap = Num(n, "moveSnap", s.MoveSnap, 0.0001, 100);
                s.MoveSnapFine = Num(n, "moveSnapFine", s.MoveSnapFine, 0.0001, 100);
                s.GridSize = Num(n, "gridSize", s.GridSize, 0.0001, 100);
                s.GridMode = Bool(n, "gridMode", s.GridMode);
                s.UnlimitedOffset = Bool(n, "unlimitedOffset", s.UnlimitedOffset);
                s.CraftFrame = Bool(n, "craftFrame", s.CraftFrame);
                s.Tab = (int)Num(n, "tab", s.Tab, 0, 2);
                if (n.HasValue("infoBody")) s.InfoBody = n.GetValue("infoBody");
                s.InfoAltitude = Num(n, "infoAltitude", s.InfoAltitude, 0, 1e9);
                s.InfoSpeed = Num(n, "infoSpeed", s.InfoSpeed, 0, 10000);
                s.InfoWheels = Bool(n, "infoWheels", s.InfoWheels);
                s.ShapeGrid = Bool(n, "shapeGrid", s.ShapeGrid);
                s.ShapeGridSize = Num(n, "shapeGridSize", s.ShapeGridSize, 0.001, 10);
                s.InfoRcs = Bool(n, "infoRcs", s.InfoRcs);
                s.InfoSurfaces = Bool(n, "infoSurfaces", s.InfoSurfaces);
                s.DragGraph = Bool(n, "dragGraph", s.DragGraph);
                s.ControlGraph = Bool(n, "controlGraph", s.ControlGraph);
                s.WindowPos = new Vector2((float)Num(n, "windowX", -1, -1, 100000), (float)Num(n, "windowY", -1, -1, 100000));
                var keys = n.GetNode("HOTKEYS");
                if (keys != null)
                    foreach (HotkeyAction a in Enum.GetValues(typeof(HotkeyAction)))
                        if (keys.HasValue(a.ToString())) s.Keys[a] = Hotkey.Parse(keys.GetValue(a.ToString()));
                // 0.6.4 gave T to surface attachment: settings saved before it keep Straighten on T, so move it to Shift+T
                if (keys != null && !keys.HasValue(nameof(HotkeyAction.ToggleSurfaceAttach)) && s.Keys[HotkeyAction.Straighten].ToString() == new Hotkey("T").ToString())
                    s.Keys[HotkeyAction.Straighten] = new Hotkey("T", shift: true);
                Log.Info($"Settings loaded: rotate snap {s.RotateSnap}° (fine {s.RotateSnapFine}°), move snap {s.MoveSnap} m (fine {s.MoveSnapFine} m), grid {(s.GridMode ? "on" : "off")} {s.GridSize} m, unlimited offset {s.UnlimitedOffset}.");
            }
            catch (Exception e) { Log.Warn("Couldn't read settings (" + e.Message + "): using defaults."); }
            return s;
        }

        public void Save()
        {
            try
            {
                var n = new ConfigNode("LASEREDIT");
                n.AddValue("rotateSnap", F(RotateSnap));
                n.AddValue("rotateSnapFine", F(RotateSnapFine));
                n.AddValue("moveSnap", F(MoveSnap));
                n.AddValue("moveSnapFine", F(MoveSnapFine));
                n.AddValue("gridSize", F(GridSize));
                n.AddValue("gridMode", GridMode);
                n.AddValue("unlimitedOffset", UnlimitedOffset);
                n.AddValue("craftFrame", CraftFrame);
                n.AddValue("tab", Tab);
                n.AddValue("infoBody", InfoBody ?? "");
                n.AddValue("infoAltitude", F(InfoAltitude));
                n.AddValue("infoSpeed", F(InfoSpeed));
                n.AddValue("infoWheels", InfoWheels);
                n.AddValue("shapeGrid", ShapeGrid);
                n.AddValue("shapeGridSize", F(ShapeGridSize));
                n.AddValue("infoRcs", InfoRcs);
                n.AddValue("infoSurfaces", InfoSurfaces);
                n.AddValue("dragGraph", DragGraph);
                n.AddValue("controlGraph", ControlGraph);
                n.AddValue("windowX", F(WindowPos.x));
                n.AddValue("windowY", F(WindowPos.y));
                var keys = n.AddNode("HOTKEYS");
                foreach (var kv in Keys) keys.AddValue(kv.Key.ToString(), kv.Value.ToString());
                var root = new ConfigNode();
                root.AddNode(n);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                root.Save(FilePath);
            }
            catch (Exception e) { Log.Warn("Couldn't save settings: " + e.Message); }
        }

        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static double Num(ConfigNode n, string key, double fallback, double min, double max)
        {
            if (!n.HasValue(key) || !Snap.TryParse(n.GetValue(key), out double v)) return fallback;
            return v < min ? min : v > max ? max : v;
        }

        static bool Bool(ConfigNode n, string key, bool fallback)
            => n.HasValue(key) && bool.TryParse(n.GetValue(key), out bool b) ? b : fallback;
    }
}
