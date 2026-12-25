using System;

namespace OpenSquare.Core.Underground
{
    /// <summary>What a tunnel's yearly upkeep and its renewals are worked out from (#1679).</summary>
    public struct TunnelUpkeepBrief
    {
        public TunnelUse Use;

        /// <summary>Metres of bore (length times bores), and the share of them under open water.</summary>
        public float BoreLength;
        public float UnderWaterShare;

        /// <summary>Vehicles or trains a day through each bore.</summary>
        public double PerDay;

        /// <summary>What the equipment cost to buy, fans and shafts included, and what the entrances and hoods did, cents.</summary>
        public long EquipmentCents;
        public long PortalsCents;

        /// <summary>Years since the equipment was new or last renewed.</summary>
        public double EquipmentAge;
    }

    /// <summary>Upkeep by traffic, water, equipment and age, and the renewal of the equipment (#1679). Before energy.</summary>
    public static class TunnelUpkeep
    {
        /// <summary>A bore under water: pumping, salt and leaks add this share.</summary>
        public const double UnderWaterExtra = 0.4;

        /// <summary>Shares of its price that equipment, and entrances with their hoods, cost a year.</summary>
        public const double EquipmentShare = 0.015, PortalShare = 0.01;

        /// <summary>Past its life, upkeep of the equipment grows by this share of itself a year, to at most three times.</summary>
        public const double OverdueGrowth = 0.10, OverdueMost = 3.0;

        /// <summary>Traffic at which a bore costs half as much again to keep, by use; its share never passes 1.</summary>
        static double BusyPerDay(TunnelUse use) => use switch
        {
            TunnelUse.Road => 20_000,
            TunnelUse.BusRoad => 1_500,
            TunnelUse.FootCycle => 10_000,
            TunnelUse.Canal => 50,
            TunnelUse.Tram or TunnelUse.LightRail or TunnelUse.Metro or TunnelUse.Monorail => 400,
            TunnelUse.Funicular or TunnelUse.Rack => 100,
            _ => 150,
        };

        public static long PerYearCents(in TunnelUpkeepBrief t, TunnelUseRules rules) => PerYearCents(t, rules.UpkeepPerMetreYearCents, rules.RenewalYears);

        public static long PerYearCents(in TunnelUpkeepBrief t, long perMetreYearCents, int renewalYears)
        {
            double busy = Math.Min(2.0, Math.Max(0.0, t.PerDay) / BusyPerDay(t.Use));
            double wet = 1.0 + UnderWaterExtra * Math.Max(0f, Math.Min(1f, t.UnderWaterShare));
            double bore = t.BoreLength * (double)perMetreYearCents * (1.0 + 0.5 * busy) * wet;
            double overdue = Math.Max(0.0, t.EquipmentAge - renewalYears);
            double equipment = t.EquipmentCents * EquipmentShare * Math.Min(OverdueMost, 1.0 + OverdueGrowth * overdue);
            return (long)Math.Round(bore + equipment + t.PortalsCents * PortalShare);
        }

        /// <summary>The equipment's renewal, cents: the share of its price the use's rules say.</summary>
        public static long RenewalCents(long equipmentCents, TunnelUseRules rules) => equipmentCents / 10_000 * rules.RenewalShareBp;

        /// <summary>Whether the equipment is past its life.</summary>
        public static bool RenewalDue(double equipmentAge, TunnelUseRules rules) => rules.RenewalYears > 0 && equipmentAge >= rules.RenewalYears;
    }
}
