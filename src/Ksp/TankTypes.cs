using System;
using System.Collections.Generic;
using LaserEdit.Core;

namespace LaserEdit
{
    /// <summary>
    /// The fuels a procedural tank can hold: LASEREDIT_TANK_TYPE nodes from any config (LaserEdit's own are in
    /// TankTypes.cfg; other mods or players can add theirs with a ModuleManager patch). A type whose resources the
    /// game doesn't define (its mod isn't installed) is left out. "None" is always first.
    /// </summary>
    internal static class TankTypes
    {
        static List<TankMix> all;
        static HashSet<string> resources;

        public static List<TankMix> All { get { if (all == null) Load(); return all; } }

        /// <summary>Every resource some tank type uses (the ones the procedural parts manage).</summary>
        public static HashSet<string> Resources { get { if (all == null) Load(); return resources; } }

        public static TankMix Get(string name)
        {
            foreach (var t in All) if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        static void Load()
        {
            all = new List<TankMix> { TankMix.None() };
            resources = new HashSet<string>();
            var lib = PartResourceLibrary.Instance;
            var nodes = GameDatabase.Instance != null ? GameDatabase.Instance.GetConfigNodes("LASEREDIT_TANK_TYPE") : new ConfigNode[0];
            foreach (var n in nodes)
            {
                var t = new TankMix { Name = n.GetValue("name") ?? "" };
                t.Title = n.GetValue("title") ?? t.Name;
                t.UnitsPerM3 = Num(n, "unitsPerM3");
                t.TankMassPerUnit = Num(n, "tankMassPerUnit");
                t.TankCostPerUnit = Num(n, "tankCostPerUnit");
                bool ok = t.Name.Length > 0 && t.UnitsPerM3 > 0 && Get(t.Name) == null;
                foreach (var r in n.GetNodes("RESOURCE"))
                {
                    string rn = r.GetValue("name");
                    double ratio = Num(r, "ratio");
                    if (string.IsNullOrEmpty(rn) || !(ratio > 0)) { ok = false; continue; }
                    if (lib == null || lib.GetDefinition(rn) == null) { ok = false; break; }
                    t.Ratios.Add(new KeyValuePair<string, double>(rn, ratio));
                }
                if (!ok || t.Empty) { Log.Info($"Tank type \"{t.Name}\" left out (a resource isn't installed, or the node is incomplete)."); continue; }
                all.Add(t);
                foreach (var r in t.Ratios) resources.Add(r.Key);
            }
            Log.Info($"{all.Count - 1} tank types: {string.Join(", ", all.ConvertAll(t => t.Title))}.");
        }

        static double Num(ConfigNode n, string key)
            => n.HasValue(key) && Snap.TryParse(n.GetValue(key), out double v) ? v : 0;
    }
}
