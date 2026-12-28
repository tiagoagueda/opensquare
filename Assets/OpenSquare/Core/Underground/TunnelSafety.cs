using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>One end of a tunnel (#1679): the ground there, how its first stretch is dug, and what the player asks for.</summary>
    public struct TunnelEnd
    {
        /// <summary>It goes on underground into another tunnel: no entrance is built.</summary>
        public bool Joined;

        /// <summary>Slope of the ground over the mouth, rising inwards (rise over run), and what it is.</summary>
        public float GroundSlope;
        public DigClass Ground;

        /// <summary>The first stretch is dug from the surface as a box.</summary>
        public bool Box;
        public bool InStreet;

        /// <summary>The line goes straight into the hillside, without a cutting (#1763).</summary>
        public bool Straight;

        /// <summary>The player's entrance and hood; Auto and 0 for the game's.</summary>
        public TunnelPortalKind Asked;
        public float AskedHood;
    }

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

        /// <summary>The limits its grade is held to (#1763), the rules' for its use when left out, and the longest stretch over the normal one, metres (0 when not known: all of it).</summary>
        public GradeLimits Limits;
        public float SteeperLength;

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

        /// <summary>The two ends, when known (#1679); else both get the entrance picked without looking at the ground.</summary>
        public bool HasEnds;
        public TunnelEnd Start, End;

        /// <summary>Extra equipment asked for, and metres hanging in open water.</summary>
        public TunnelFittings Fittings;
        public float Afloat;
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

        /// <summary>Metres of service bore between or beside the others (#1679); cross-passages lead to it.</summary>
        public float ServiceBore;

        public int EmergencyStations;
        public int LayBys;
        public int Portals;

        /// <summary>
        /// The entrance built at each end and its hood's length for fast trains (#1679): the player's, or the one the
        /// game picks for the ground there. Auto and 0 where the end goes on into another tunnel.
        /// </summary>
        public TunnelPortalKind PortalStart, PortalEnd;
        public float HoodStart, HoodEnd;

        /// <summary>The entrance at the start, or at the end where only that one opens, and the longer hood: for a single line of text.</summary>
        public TunnelPortalKind Portal;
        public float HoodLength;

        /// <summary>What was asked for and can be fitted.</summary>
        public TunnelFittings Fittings;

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
        /// <summary>Upkeep of a metre of service bore, as a share of a metre of running bore: an estimate by its size.</summary>
        public const float ServiceBoreUpkeep = TunnelUpkeep.ServiceBoreShare;

        // TRANSLATORS: Why a tunnel cannot be built
        public static readonly string TooSteepRoad = Translations.Mark("Too steep for a road tunnel.");
        // TRANSLATORS: Why a tunnel cannot be built: one of trams, buses, or people on foot and bicycles
        public static readonly string TooSteep = Translations.Mark("Too steep inside the tunnel.");
        // TRANSLATORS: Why a tunnel cannot be built: a short ramp may be this steep, but this one is too long
        public static readonly string TooLongRamp = Translations.Mark("Too steep for so long a ramp in the tunnel: only a short one may be this steep.");

        /// <summary>Whether a tunnel's problem is its slope.</summary>
        public static bool IsGrade(string problem) => problem != null && (problem == TooSteepRoad || problem == TooSteep || problem == TooLongRamp);

        /// <summary>
        /// Why a tunnel cannot be built on along a road or track that stands (#1763), by its slope, or null: <paramref name="route"/>
        /// is the line through the whole tunnel as it will be, new from its point <paramref name="first"/> on. A steep stretch counts as
        /// long as it is with what the tunnel has of it already; one the new part has no share in stays as it is.
        /// </summary>
        public static string BuiltOnProblem(in GradeLimits limits, IReadOnlyList<System.Numerics.Vector3> route, int first, bool road)
        {
            if (!limits.Known || route.Count < 2) return null;
            var inside = new bool[route.Count];
            for (int i = 0; i < inside.Length; i++) inside[i] = true;
            if (TunnelGrades.OnlyShortRampsSteeper(limits, route, inside, first, route.Count - 1)) return null;
            var added = new List<System.Numerics.Vector3>();
            for (int i = Math.Max(0, first); i < route.Count; i++) added.Add(route[i]);
            return TunnelDesigner.SteepestGrade(added) <= limits.Short + TunnelGrades.Slack ? TooLongRamp : road ? TooSteepRoad : TooSteep;
        }

        public static TunnelEquipment Equip(in TunnelBrief t, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            var e = new TunnelEquipment { Portals = t.HasEnds ? (t.Start.Joined ? 0 : 1) + (t.End.Joined ? 0 : 1) : 2 };
            float length = Math.Max(0f, t.Length);
            int bores = Math.Max(1, t.Section.Bores);
            bool decks = t.Section.Decks > 1;
            bool service = t.Section.HasService || t.Section.ServiceCell > 0f;
            float boreLength = length * bores * (decks ? 2 : 1);   // each deck has its own lamps, fans and signs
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
            }

            // Slopes (#1763): a railway's are checked with its line, unless the rules give its tunnels a limit of their own.
            if (e.Problem == null && (!t.Rail || inside.MaxGrade > 0f))
            {
                GradeLimits limits = t.Limits.Known ? t.Limits : TunnelGrades.For(use, 0f, rules);
                if (limits.Known && !TunnelGrades.Allows(limits, t.Grade, t.SteeperLength > 0f ? t.SteeperLength : length))
                {
                    e.Problem = t.Grade <= limits.Short + TunnelGrades.Slack ? TooLongRamp : road ? TooSteepRoad : TooSteep;
                }
            }

            // Extra equipment (#1679).
            bool railway = !TunnelUses.IsRoad(use) && use != TunnelUse.FootCycle && use != TunnelUse.Canal;
            if ((t.Fittings & TunnelFittings.ReliefDucts) != 0)
            {
                if (inside.PushesAir && bores > 1 && t.Section.Shape != TunnelShape.Box) e.Fittings |= TunnelFittings.ReliefDucts;
                // TRANSLATORS: Why a tunnel cannot be built. Relief ducts let the air pushed by trains across from one bore to the other
                else e.Problem ??= Translations.Mark("Relief ducts join the twin bores of a fast railway.");
            }

            // Room, not equipment (#1763): the bores are already sized for it. Kept with the tunnel, so its bores stay as dug.
            if ((t.Fittings & TunnelFittings.WideShuttles) != 0 && (use == TunnelUse.MainLine || use == TunnelUse.HighSpeed)) e.Fittings |= TunnelFittings.WideShuttles;

            if ((t.Fittings & TunnelFittings.Cooling) != 0)
            {
                if (railway) e.Fittings |= TunnelFittings.Cooling;
                // TRANSLATORS: Why a tunnel cannot be built
                else e.Problem ??= Translations.Mark("Cooling pipes are for railway tunnels.");
            }

            // Lighting.
            e.Lit = true;
            e.LitInside = length >= rules.LightingFrom || use == TunnelUse.FootCycle;   // nobody walks into the dark (#1679)
            if (TunnelUses.IsRoad(use))
            {
                // The bright zone at each mouth, by the road's speed and the lanes going in (#1679).
                int lanes = Math.Max(1, t.Section.PerBore) * bores * (decks ? 2 : 1);
                e.LoadKw += e.Portals * rules.ThresholdZoneKwFor(t.SpeedKmh, lanes);
            }
            if (e.LitInside)
            {
                e.LoadKw += boreLength * rules.LightingKwPerMetre;
            }

            // Ventilation. Trains push their own air; long rail tunnels still get shafts for smoke.
            float duty = rules.VentilationDutyBp / 10_000f;
            if (inside.JetFans && length >= rules.MechanicalVentilationFrom)
            {
                e.JetFanPairs = (decks ? 2 : bores) * Math.Max(1, (int)Math.Floor(length / rules.JetFanSpacing));
                e.LoadKw += e.JetFanPairs * rules.JetFanPairKw * duty;
            }

            if (length > rules.VentilationShaftFrom)
            {
                // Shafts go where the ground is dry; a stretch under water is ventilated from its ends.
                int wanted = (int)Math.Ceiling(length / rules.VentilationShaftSpacing) - 1;
                int possible = Math.Max(0, (int)Math.Floor(dry / rules.VentilationShaftSpacing));
                e.VentilationShafts = Math.Min(wanted, possible);
                if (t.UnderWater > rules.VentilationShaftFrom && !service)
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
                if (decks)
                {
                    // The way out is the other deck, up or down stairs priced with the decks (#1679).
                    e.EscapeGallery = 0f;
                }
                else if (bores >= 2 || service)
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
            float pillar = t.Section.Bores >= 2 ? Math.Max(1f, t.Section.BoreSpacing - t.Section.OuterWidth - t.Section.ServiceOuter)
                : t.Section.HasService ? Math.Max(1f, t.Section.ServiceOffset - (t.Section.OuterWidth + t.Section.ServiceOuter) * 0.5f) : 0f;
            e.ServiceBore = t.Section.HasService ? length : 0f;
            // What a ruleset asks for a road's metre, against the game's own, holds for every use.
            var plain = TunnelUses.Defaults()[(int)TunnelUse.Road];
            double fitOut = road ? rules.FitOutPerMetreCents : inside.FitOutPerMetreCents * ((double)rules.FitOutPerMetreCents / plain.FitOutPerMetreCents);
            double equipment = boreLength * fitOut
                + e.JetFanPairs * (double)rules.JetFanPairCents
                + e.VentilationShafts * (rules.ShaftHeadCents + e.ShaftDepth * (double)rules.ShaftPerMetreDeepCents);
            if ((e.Fittings & TunnelFittings.Cooling) != 0) equipment += length * (double)rules.CoolingPerMetreCents;
            e.EquipmentCents = (long)Math.Round(equipment);

            // The entrances, each for its own end.
            double portals = 0.0;
            for (int side = 0; side < 2; side++)
            {
                TunnelEnd end = !t.HasEnds ? new TunnelEnd { Box = t.Section.Shape == TunnelShape.Box } : side == 0 ? t.Start : t.End;
                if (end.Joined) continue;
                var site = new PortalSite
                {
                    Use = use, Length = length, SpeedKmh = t.SpeedKmh, FreeArea = t.Section.FreeArea,
                    GroundSlope = end.GroundSlope, Ground = end.Ground, Box = end.Box, InStreet = end.InStreet, Straight = end.Straight,
                };
                if (!TunnelPortals.Choose(site, end.Asked, end.AskedHood, out TunnelPortalKind kind, out float hood))
                {
                    // TRANSLATORS: Why a tunnel cannot be built: the player picked an entrance made for other traffic
                    e.Problem ??= Translations.Mark("That entrance does not suit what runs in this tunnel.");
                }

                portals += TunnelPortals.CostCents(kind, t.Section.TotalWidth, hood, rules.PortalCents, rules.HoodPerMetreCents) * inside.PortalShare;
                if (side == 0)
                {
                    e.PortalStart = kind;
                    e.HoodStart = hood;
                }
                else
                {
                    e.PortalEnd = kind;
                    e.HoodEnd = hood;
                }
            }

            e.Portal = e.PortalStart != TunnelPortalKind.Auto ? e.PortalStart : e.PortalEnd;
            e.HoodLength = Math.Max(e.HoodStart, e.HoodEnd);
            e.PortalsCents = (long)Math.Round(portals);
            double cost = equipment
                + e.CrossPassages * pillar * (double)rules.CrossPassagePerMetreCents
                + e.ExitShafts * (rules.ExitShaftCents + Math.Max(1f, t.MeanDepth) * (double)rules.ExitShaftPerMetreDeepCents)
                + e.EscapeGallery * (double)rules.EscapeGalleryPerMetreCents
                + e.LayBys * (double)rules.LayByCents
                + (e.ServiceBore > 0f ? rules.ServiceBoreSetupCents + e.ServiceBore * (double)rules.ServiceBorePerMetreCents : 0.0)
                + (decks ? length * (double)rules.DoubleDeckPerMetreCents : 0.0)
                + ((e.Fittings & TunnelFittings.ReliefDucts) != 0 ? length * (double)rules.ReliefDuctPerMetreCents : 0.0)
                + e.PortalsCents;
            e.CostCents = (long)Math.Round(cost);
            // As new and before its traffic, which the running adds (#1679).
            long perMetre = road ? rules.UpkeepPerMetreYearCents
                : (long)Math.Round(inside.UpkeepPerMetreYearCents * ((double)rules.UpkeepPerMetreYearCents / plain.UpkeepPerMetreYearCents));
            e.UpkeepPerYearCents = TunnelUpkeep.PerYearCents(new TunnelUpkeepBrief
            {
                Use = use, BoreLength = boreLength + e.ServiceBore * ServiceBoreUpkeep, UnderWaterShare = length > 0f ? t.UnderWater / length : 0f,
                EquipmentCents = e.EquipmentCents, PortalsCents = e.PortalsCents,
            }, perMetre, inside.RenewalYears);
            e.UpkeepPerYearCents += (long)Math.Round(t.Afloat * (double)rules.FloatingUpkeepPerMetreYearCents);
            e.SpeedLimitKmh = t.Rail ? 0 : decks ? rules.DoubleDeckSpeedLimitKmh : t.TwoWayBore ? rules.TwoWaySpeedLimitKmh : rules.OneWaySpeedLimitKmh;
            return e;
        }
    }
}
