using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>A tunnel to equip: its length, bores and what runs in it.</summary>
    public struct TunnelBrief
    {
        /// <summary>Length between the portals.</summary>
        public float Length;

        /// <summary>Of <see cref="Length"/>, metres under open water, where no shaft or exit can reach the surface.</summary>
        public float UnderWater;

        /// <summary>Mean and greatest depth of the road or rails below the surface over the dry part.</summary>
        public float MeanDepth;
        public float MaxDepth;

        /// <summary>Steepest grade inside.</summary>
        public float Grade;

        public TunnelSection Section;

        /// <summary>Rail rather than road.</summary>
        public bool Rail;

        /// <summary>What runs in it (#1679); a rail tunnel left at <see cref="TunnelUse.Road"/> is a main line's.</summary>
        public TunnelUse Use;

        /// <summary>The line's or road's speed, km/h: fast trains need entrance hoods. 0 when not known.</summary>
        public float SpeedKmh;

        /// <summary><see cref="Use"/>, a main line's for a rail tunnel that names none.</summary>
        public TunnelUse RunsInside => Rail && TunnelUses.IsRoad(Use) ? TunnelUse.MainLine : Use;

        /// <summary>A bore carries traffic both ways (a single bore of a two-way road, or a single-track rail bore worked both ways).</summary>
        public bool TwoWayBore;

        /// <summary>The carriageway has a hard shoulder (no lay-bys needed).</summary>
        public bool HardShoulder;
    }

    /// <summary>The safety equipment, systems, price and running of one tunnel.</summary>
    public struct TunnelEquipment
    {
        public bool Lit;

        /// <summary>Lit inside all day; otherwise only the portals are.</summary>
        public bool LitInside;

        public int JetFanPairs;
        public int VentilationShafts;
        public float ShaftDepth;

        /// <summary>Cross-passages between twin bores.</summary>
        public int CrossPassages;

        /// <summary>Stair shafts from a single bore to the surface.</summary>
        public int ExitShafts;

        /// <summary>Metres of escape gallery alongside a single bore.</summary>
        public float EscapeGallery;

        public int EmergencyStations;
        public int LayBys;
        public int Portals;

        /// <summary>The entrance the game picks, and its hood's length for fast trains (#1679).</summary>
        public TunnelPortalKind Portal;
        public float HoodLength;

        /// <summary>Of the price, the equipment that wears out and is renewed, and the entrances with their hoods, cents.</summary>
        public long EquipmentCents;
        public long PortalsCents;

        /// <summary>Price of the fit-out and the safety works, cents.</summary>
        public long CostCents;

        /// <summary>Mean electric load while open (lighting and the ventilation's duty), kW.</summary>
        public float LoadKw;

        /// <summary>Upkeep a year before energy, cents.</summary>
        public long UpkeepPerYearCents;

        /// <summary>Highest speed inside, km/h (0 for rail: the line's own).</summary>
        public int SpeedLimitKmh;

        /// <summary>Why it cannot be built, in English (translated when shown), or null.</summary>
        public string Problem;
    }

    /// <summary>
    /// Equips a tunnel by the rules: lighting, jet fans and ventilation shafts,
    /// emergency exits (cross-passages between twin bores; stair shafts or an
    /// escape gallery for a single bore), emergency stations, lay-bys and
    /// portals; checks the length and grade limits; prices it and works out its
    /// electric load and upkeep.
    /// </summary>
    public static class TunnelSafety
    {
        public static TunnelEquipment Equip(in TunnelBrief t, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            var e = new TunnelEquipment { Portals = 2 };
            float length = Math.Max(0f, t.Length);
            int bores = Math.Max(1, t.Section.Bores);
            float boreLength = length * bores;
            float dry = Math.Max(0f, length - t.UnderWater);
            TunnelUse use = t.RunsInside;
            TunnelUseRules inside = rules.For(use);
            bool road = use == TunnelUse.Road;

            // Limits.
            if (!t.Rail)
            {
                if (TunnelUses.IsRoad(use) && length > rules.RoadMaxLength)
                {
                    e.Problem = Translations.Mark("Longer than the rules allow for a road tunnel.");
                }
                else if (TunnelUses.IsRoad(use) && t.TwoWayBore && length > rules.SingleBoreTwoWayMaxLength)
                {
                    e.Problem = Translations.Mark("Too long for traffic both ways in one bore; build twin bores.");
                }
                else if (t.Grade > (road ? rules.RoadMaxGrade : inside.MaxGrade > 0f ? inside.MaxGrade : float.PositiveInfinity) + 0.0005f)
                {
                    // TRANSLATORS: Why a tunnel cannot be built; the second is for one of trams, buses, or people on foot and bicycles.
                    e.Problem = road ? Translations.Mark("Too steep for a road tunnel.") : Translations.Mark("Too steep inside the tunnel.");
                }
            }

            // Lighting.
            e.Lit = true;
            e.LitInside = length >= rules.LightingFrom || use == TunnelUse.FootCycle;   // nobody walks into the dark (#1679)
            e.LoadKw += e.Portals * rules.ThresholdZoneKw * (TunnelUses.IsRoad(use) ? 1f : 0f);
            if (e.LitInside)
            {
                e.LoadKw += boreLength * rules.LightingKwPerMetre;
            }

            // Ventilation. Trains push their own air; long rail tunnels still get shafts for smoke.
            float duty = rules.VentilationDutyBp / 10_000f;
            if (inside.JetFans && length >= rules.MechanicalVentilationFrom)
            {
                e.JetFanPairs = bores * Math.Max(1, (int)Math.Floor(length / rules.JetFanSpacing));
                e.LoadKw += e.JetFanPairs * rules.JetFanPairKw * duty;
            }

            if (length > rules.VentilationShaftFrom)
            {
                // Shafts go where the ground is dry; a stretch under water is ventilated from its ends.
                int wanted = (int)Math.Ceiling(length / rules.VentilationShaftSpacing) - 1;
                int possible = Math.Max(0, (int)Math.Floor(dry / rules.VentilationShaftSpacing));
                e.VentilationShafts = Math.Min(wanted, possible);
                if (t.UnderWater > rules.VentilationShaftFrom)
                {
                    // Too long between the shores: like the Channel Tunnel, a service bore alongside carries air and people.
                    e.EscapeGallery = length;
                }

                e.ShaftDepth = Math.Max(t.MeanDepth, 1f);
                e.LoadKw += e.VentilationShafts * rules.ShaftFansKw * duty;
            }

            // Emergency exits.
            // A ruleset sets the road's; the others keep their own (#1679). Stairs beside the track are the way out where it is steep.
            float exitsFrom = road ? rules.EmergencyExitsFrom : inside.ExitsFrom;
            float exitSpacing = road ? rules.EmergencyExitSpacing : inside.ExitSpacing;
            if (length >= exitsFrom && !inside.StairsAlongside)
            {
                int gaps = Math.Max(1, (int)Math.Ceiling(length / exitSpacing));
                int exits = gaps - 1;
                if (bores >= 2)
                {
                    e.CrossPassages = exits;
                }
                else if (t.UnderWater > 0f || t.MaxDepth > rules.ExitShaftMaxDepth)
                {
                    // No stairs from under the water or from deep: a gallery beside (or below) the bore.
                    e.EscapeGallery = length;
                }
                else
                {
                    e.ExitShafts = exits;
                }
            }

            e.EmergencyStations = (int)Math.Floor(boreLength / rules.EmergencyStationSpacing);
            if (road && t.TwoWayBore && !t.HardShoulder && length >= rules.LayByFrom)
            {
                e.LayBys = 2 * (int)Math.Floor(length / rules.LayBySpacing);
            }

            // Price.
            float pillar = t.Section.Bores >= 2 ? Math.Max(1f, t.Section.BoreSpacing - t.Section.OuterWidth) : 0f;
            // What a ruleset asks for a road's metre, against the game's own, holds for every use.
            var plain = TunnelUses.Defaults()[(int)TunnelUse.Road];
            double fitOut = road ? rules.FitOutPerMetreCents : inside.FitOutPerMetreCents * ((double)rules.FitOutPerMetreCents / plain.FitOutPerMetreCents);
            double equipment = boreLength * fitOut
                + e.JetFanPairs * (double)rules.JetFanPairCents
                + e.VentilationShafts * (rules.ShaftHeadCents + e.ShaftDepth * (double)rules.ShaftPerMetreDeepCents);
            var site = new PortalSite { Use = use, Length = length, SpeedKmh = t.SpeedKmh, FreeArea = t.Section.FreeArea, Box = t.Section.Shape == TunnelShape.Box };
            e.HoodLength = PressureWave.HoodLength(use, t.SpeedKmh, t.Section.FreeArea, length);
            e.Portal = TunnelPortals.Suggested(site);
            e.EquipmentCents = (long)Math.Round(equipment);
            e.PortalsCents = e.Portals * TunnelPortals.CostCents(e.Portal, t.Section.TotalWidth, e.HoodLength, rules.PortalCents, rules.HoodPerMetreCents);
            double cost = equipment
                + e.CrossPassages * pillar * (double)rules.CrossPassagePerMetreCents
                + e.ExitShafts * (rules.ExitShaftCents + Math.Max(1f, t.MeanDepth) * (double)rules.ExitShaftPerMetreDeepCents)
                + e.EscapeGallery * (double)rules.EscapeGalleryPerMetreCents
                + e.LayBys * (double)rules.LayByCents
                + e.PortalsCents;
            e.CostCents = (long)Math.Round(cost);
            // As new and before its traffic, which the running adds (#1679).
            long perMetre = road ? rules.UpkeepPerMetreYearCents
                : (long)Math.Round(inside.UpkeepPerMetreYearCents * ((double)rules.UpkeepPerMetreYearCents / plain.UpkeepPerMetreYearCents));
            e.UpkeepPerYearCents = TunnelUpkeep.PerYearCents(new TunnelUpkeepBrief
            {
                Use = use, BoreLength = boreLength, UnderWaterShare = length > 0f ? t.UnderWater / length : 0f,
                EquipmentCents = e.EquipmentCents, PortalsCents = e.PortalsCents,
            }, perMetre, inside.RenewalYears);
            e.SpeedLimitKmh = t.Rail ? 0 : t.TwoWayBore ? rules.TwoWaySpeedLimitKmh : rules.OneWaySpeedLimitKmh;
            return e;
        }
    }
}
