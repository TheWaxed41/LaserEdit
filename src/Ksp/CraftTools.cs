using System.Collections.Generic;
using System.Linq;
using LaserEdit.Core;

namespace LaserEdit
{
    /// <summary>Whole-craft settings in the Global tab: rigid attachment, autostruts, tank fill.</summary>
    internal static class CraftTools
    {
        public sealed class ResourceTotal
        {
            public string Name, Title;
            public double Amount, Max;
            public int Tanks;
        }

        static IEnumerable<Part> Parts(ShipConstruct ship) => ship?.parts?.Where(p => p != null) ?? Enumerable.Empty<Part>();

        public static void SetRigid(ShipConstruct ship, bool on)
        {
            int n = 0;
            foreach (var p in Parts(ship))
            {
                if (p.rigidAttachment == on) continue;
                p.rigidAttachment = on;
                p.ApplyRigidAttachment();
                n++;
            }
            Done(ship, $"Rigid attachment {(on ? "on" : "off")} for {n} part(s).");
        }

        /// <summary>Sets every part's autostrut mode. Parts whose mode is forced by their config (ForceRoot,
        /// ForceHeaviest, ForceGrandparent) or that can't autostrut (physicsless, tech not researched) are skipped.</summary>
        public static void SetAutoStrut(ShipConstruct ship, Part.AutoStrutMode mode)
        {
            int n = 0, skipped = 0;
            foreach (var p in Parts(ship))
            {
                var m = p.autoStrutMode;
                if (m == Part.AutoStrutMode.ForceRoot || m == Part.AutoStrutMode.ForceHeaviest || m == Part.AutoStrutMode.ForceGrandparent) { skipped++; continue; }
                if (mode != Part.AutoStrutMode.Off && !p.AllowAutoStruts()) { skipped++; continue; }
                if (m == mode) continue;
                p.autoStrutMode = mode;
                p.UpdateAutoStrut();
                n++;
            }
            Done(ship, $"Autostrut {mode} for {n} part(s), {skipped} skipped.");
        }

        public static List<ResourceTotal> Resources(ShipConstruct ship)
        {
            var map = new Dictionary<string, ResourceTotal>();
            foreach (var p in Parts(ship))
            {
                if (p.Resources == null) continue;
                for (int i = 0; i < p.Resources.Count; i++)
                {
                    var r = p.Resources[i];
                    if (r == null || !(r.maxAmount > 0)) continue;
                    var def = PartResourceLibrary.Instance?.GetDefinition(r.resourceName);
                    if (def != null && !def.isVisible) continue;
                    if (!map.TryGetValue(r.resourceName, out var t))
                        map[r.resourceName] = t = new ResourceTotal { Name = r.resourceName, Title = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : r.resourceName };
                    t.Amount += r.amount; t.Max += r.maxAmount; t.Tanks++;
                }
            }
            return map.Values.OrderBy(t => t.Title).ToList();
        }

        /// <summary>Sets every tank holding the resource to the same fill (percent of its own capacity).</summary>
        public static void SetFill(ShipConstruct ship, string resource, double percent)
        {
            foreach (var p in Parts(ship))
            {
                if (p.Resources == null) continue;
                var r = p.Resources.Get(resource);
                if (r == null) continue;
                r.amount = TankFill.Amount(r.maxAmount, percent);
            }
        }

        static void Done(ShipConstruct ship, string what)
        {
            Log.Info(what);
            var e = EditorLogic.fetch;
            if (e == null || ship == null) return;
            e.SetBackup();
            GameEvents.onEditorShipModified.Fire(ship);
        }
    }
}
