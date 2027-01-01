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

        /// <summary>A long, busy railway tunnel without cooling (<see cref="TunnelHeat"/>): the warm air wears everything in it.</summary>
        public bool Hot;

        /// <summary>What the way it was built adds a year, cents (a floating tunnel's moorings).</summary>
        public long ExtraPerYearCents;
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

        /// <summary>A metre of service bore costs this share of a running bore's to keep: an estimate by its size.</summary>
        public const float ServiceBoreShare = 0.3f;

        /// <summary>Heat without cooling adds this share (an estimate).</summary>
        public const double HotExtra = 0.25;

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
            double hot = t.Hot ? 1.0 + HotExtra : 1.0;
            double overdue = Math.Max(0.0, t.EquipmentAge - renewalYears);
            double equipment = t.EquipmentCents * EquipmentShare * Math.Min(OverdueMost, 1.0 + OverdueGrowth * overdue);
            return (long)Math.Round((bore + equipment) * hot + t.PortalsCents * PortalShare) + t.ExtraPerYearCents;
        }

        /// <summary>A metre of bore's upkeep a year for a use: a road's from the rules' own key, which scales the others too (as <see cref="TunnelSafety.Equip"/> prices it).</summary>
        public static long PerMetreYearCents(TunnelRules rules, TunnelUse use)
        {
            if (use == TunnelUse.Road) return rules.UpkeepPerMetreYearCents;
            long plain = TunnelUses.Defaults()[(int)TunnelUse.Road].UpkeepPerMetreYearCents;
            return (long)Math.Round(rules.For(use).UpkeepPerMetreYearCents * ((double)rules.UpkeepPerMetreYearCents / plain));
        }

        /// <summary>The equipment's renewal, cents: the share of its price the use's rules say.</summary>
        public static long RenewalCents(long equipmentCents, TunnelUseRules rules) => equipmentCents / 10_000 * rules.RenewalShareBp;

        /// <summary>Whether the equipment is past its life.</summary>
        public static bool RenewalDue(double equipmentAge, TunnelUseRules rules) => rules.RenewalYears > 0 && equipmentAge >= rules.RenewalYears;
    }
}
