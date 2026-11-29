using System;
using System.Collections.Generic;
using System.Linq;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// IMGUI number fields for a window: each shows the live value unless it has the keyboard, and applies what was
    /// typed on Enter or when it loses the keyboard (click elsewhere, Tab). Text that isn't a number turns the field
    /// red and changes nothing. Control names must be unique across windows (prefix them).
    /// </summary>
    internal sealed class NumberFields
    {
        readonly Dictionary<string, string> buffers = new Dictionary<string, string>();
        readonly HashSet<string> bad = new HashSet<string>();
        readonly Dictionary<string, Action<double>> commits = new Dictionary<string, Action<double>>();
        string lastFocus = "";

        /// <summary>One of these fields (or any IMGUI text field) has the keyboard.</summary>
        public bool TextFocused { get; private set; }

        public void Number(string id, double value, Action<double> commit, string unit, float width, int decimals = 4)
        {
            commits[id] = commit;
            bool focused = GUI.GetNameOfFocusedControl() == id;
            if (!focused || !buffers.ContainsKey(id)) { buffers[id] = Snap.Format(value, decimals); bad.Remove(id); }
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

        /// <summary>Call at the end of the window function: applies a field that lost the keyboard.</summary>
        public void TrackFocus()
        {
            if (Event.current.type != EventType.Repaint) return;
            string now = GUI.GetNameOfFocusedControl() ?? "";
            if (now != lastFocus && lastFocus.Length > 0 && buffers.ContainsKey(lastFocus)) Commit(lastFocus);
            lastFocus = now;
            TextFocused = now.Length > 0 && GUIUtility.keyboardControl != 0;
        }

        /// <summary>Marks a field invalid (its value was refused by the commit).</summary>
        public void MarkBad(string id) => bad.Add(id);
        public void Refresh(string id) { buffers.Remove(id); bad.Remove(id); }
        public void RefreshAll(string prefix) { foreach (var k in buffers.Keys.Where(k => k.StartsWith(prefix)).ToList()) Refresh(k); }

        public void Blur()
        {
            GUI.FocusControl(null);
            GUIUtility.keyboardControl = 0;
            TextFocused = false;
        }
    }
}
