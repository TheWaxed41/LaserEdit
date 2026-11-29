using System;

namespace LaserEdit.Core
{
    /// <summary>
    /// A key binding: a key name (Unity's KeyCode name, e.g. "B", "Alpha1", "F5"; "None" = unbound) plus modifiers.
    /// Stored in the settings as text: "Ctrl+Shift+B", "V", "None".
    /// </summary>
    public struct Hotkey : IEquatable<Hotkey>
    {
        public string Key;
        public bool Shift, Ctrl, Alt;

        public Hotkey(string key, bool shift = false, bool ctrl = false, bool alt = false)
        {
            Key = string.IsNullOrEmpty(key) ? "None" : key; Shift = shift; Ctrl = ctrl; Alt = alt;
        }

        public static Hotkey None => new Hotkey("None");
        public bool IsNone => string.IsNullOrEmpty(Key) || Key == "None";

        public override string ToString()
        {
            if (IsNone) return "None";
            return (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;
        }

        /// <summary>Reads "Ctrl+Alt+Shift+Key" (modifiers in any order, any case, spaces allowed). Empty or bad text
        /// gives None.</summary>
        public static Hotkey Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return None;
            var parts = text.Split('+');
            var h = new Hotkey("None");
            string key = null;
            foreach (var raw in parts)
            {
                string p = raw.Trim();
                if (p.Length == 0) continue;
                switch (p.ToLowerInvariant())
                {
                    case "shift": h.Shift = true; break;
                    case "ctrl": case "control": h.Ctrl = true; break;
                    case "alt": h.Alt = true; break;
                    default:
                        if (key != null) return None; // two keys
                        key = p; break;
                }
            }
            if (key == null || key.Equals("none", StringComparison.OrdinalIgnoreCase)) return None;
            h.Key = key;
            return h;
        }

        /// <summary>Whether the binding fires for this key press with these modifiers held: the modifiers must match
        /// exactly, so Shift+B and B are different bindings.</summary>
        public bool Matches(string key, bool shift, bool ctrl, bool alt)
            => !IsNone && string.Equals(Key, key, StringComparison.OrdinalIgnoreCase) && Shift == shift && Ctrl == ctrl && Alt == alt;

        public bool Equals(Hotkey o) => ToString().Equals(o.ToString(), StringComparison.OrdinalIgnoreCase);
        public override bool Equals(object obj) => obj is Hotkey h && Equals(h);
        public override int GetHashCode() => ToString().ToLowerInvariant().GetHashCode();
    }
}
