using System;
using System.Collections.Generic;
using System.Globalization;
using LaserEdit.Core;

namespace LaserEdit
{
    /// <summary>A procedural part's tanks: the resources of its tank type sized to its volume. Each kept tank keeps the
    /// fill it had; a new one starts full; resources of other tank types are taken out. Editor only (in flight the
    /// saved amounts stand).</summary>
    internal static class TankResources
    {
        public static void Apply(Part part, TankMix tank, double volume)
        {
            var want = new Dictionary<string, double>();
            if (tank != null) foreach (var r in tank.Split(volume)) want[r.Key] = r.Value;
            var names = new HashSet<string>(TankTypes.Resources);
            foreach (var r in part.Resources) if (TankTypes.Resources.Contains(r.resourceName)) names.Add(r.resourceName);
            bool changed = false;
            foreach (var name in names)
            {
                var r = part.Resources.Get(name);
                if (!want.TryGetValue(name, out double max) || max <= 0)
                {
                    if (r != null) { part.Resources.Remove(r); changed = true; }
                    continue;
                }
                if (r == null)
                {
                    if (PartResourceLibrary.Instance?.GetDefinition(name) == null) continue;
                    var node = new ConfigNode("RESOURCE");
                    node.AddValue("name", name);
                    node.AddValue("amount", max.ToString(CultureInfo.InvariantCulture));
                    node.AddValue("maxAmount", max.ToString(CultureInfo.InvariantCulture));
                    part.AddResource(node);
                    changed = true;
                }
                else if (Math.Abs(r.maxAmount - max) > 1e-6)
                {
                    double frac = r.maxAmount > 0 ? r.amount / r.maxAmount : 1;
                    r.maxAmount = max;
                    r.amount = max * frac;
                    changed = true;
                }
            }
            if (changed)
            {
                part.ResetSimulationResources();
                GameEvents.onPartResourceListChange.Fire(part);
                MonoUtilities.RefreshPartContextWindow(part);
            }
        }
    }
}
