using System;
using System.Collections.Generic;

namespace LaserEdit.Core
{
    /// <summary>
    /// A tank type for procedural parts (from LASEREDIT_TANK_TYPE config nodes): its resources and their ratios (in
    /// units), how many units fit in a cubic metre of inside volume, and the tank's mass per unit of capacity.
    /// </summary>
    public sealed class TankMix
    {
        public string Name = "", Title = "";
        public double UnitsPerM3, TankMassPerUnit, TankCostPerUnit;
        public readonly List<KeyValuePair<string, double>> Ratios = new List<KeyValuePair<string, double>>();

        public bool Empty => Ratios.Count == 0;

        /// <summary>The capacity of each resource for an inside volume (m³), whole units, ratios kept.</summary>
        public List<KeyValuePair<string, double>> Split(double volumeM3)
        {
            var list = new List<KeyValuePair<string, double>>();
            double sum = 0;
            foreach (var r in Ratios) sum += Math.Max(0, r.Value);
            if (sum <= 0 || !(volumeM3 > 0) || !(UnitsPerM3 > 0)) return list;
            double total = volumeM3 * UnitsPerM3;
            foreach (var r in Ratios)
                if (r.Value > 0) list.Add(new KeyValuePair<string, double>(r.Key, Math.Floor(total * r.Value / sum)));
            return list;
        }

        /// <summary>The total capacity (units) for an inside volume (m³).</summary>
        public double Units(double volumeM3)
        {
            double u = 0;
            foreach (var r in Split(volumeM3)) u += r.Value;
            return u;
        }

        /// <summary>The "no fuel" type.</summary>
        public static TankMix None() => new TankMix { Name = "None", Title = "None" };
    }
}
