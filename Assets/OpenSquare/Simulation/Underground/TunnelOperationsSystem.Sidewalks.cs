using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Sidewalks in a finished road tunnel (#1744, docs/TUNNELS.md "Sidewalks"): what taking them out or
    /// putting them in costs, the change itself, and what the wider bores add to the upkeep.
    /// </summary>
    public partial class TunnelOperationsSystem
    {
        /// <summary>Whether people walk through a tunnel now: any of its segments with sidewalks keeps them.</summary>
        public static bool SidewalksKept(EntityManager em, Tunnel t)
        {
            foreach (Entity e in t.Segments)
            {
                if (UndergroundTunnels.HasSidewalks(SegmentCrossSection.Read(em, e)) && TunnelSidewalkRules.Walked(em.GetComponentData<RoadTunnel>(e).Sidewalks)) return true;
            }

            return false;
        }

        /// <summary>Whether a tunnel has the choice: one of its segments is a road with sidewalks.</summary>
        public static bool HasSidewalks(EntityManager em, Tunnel t)
        {
            foreach (Entity e in t.Segments)
            {
                if (UndergroundTunnels.HasSidewalks(SegmentCrossSection.Read(em, e))) return true;
            }

            return false;
        }

        /// <summary>
        /// What giving a whole tunnel its road's sidewalks (<paramref name="keep"/>) or taking them out costs, and the
        /// days it is closed for it, half at a time where it can be. Taking them out rebuilds those strips of the road, at
        /// the road's own price for that; putting them in also widens the bores, at the dig method's price in the ground
        /// there. They cannot be taken out while a gas main or a cable of the grid lies in the trench under them (#1745):
        /// the lines are taken out first. Returns why it cannot be, in English for the UI to translate, or null.
        /// <para>
        /// Bores that must grow for the sidewalks are checked as bores that grow for wider lanes are (#1758,
        /// <see cref="WideningProblem"/>): not into another tunnel, a basement or a station, nor where the tunnel
        /// meets others below ground, shares its box or has a hall; utility lines in the way are moved, at their
        /// price. Bores kept as dug that hold the sidewalks already (<see cref="RoadTunnel.Dug"/>) are not widened:
        /// then only the strips are rebuilt, with no set-up of the dig method and in a rebuild's days.
        /// </para>
        /// </summary>
        public static string PriceSidewalks(EntityManager em, Tunnel t, bool keep, TunnelRules rules, out long cents, out int days)
        {
            string problem = PriceSidewalks(em, t, keep, out cents, out days);
            if (problem != null) (cents, days) = (0, 0);
            return problem;
        }

        /// <summary>
        /// Whether a segment's bores must grow for its road's sidewalks: not when they are that wide already, as bores
        /// kept as dug can be (#1758). The bores without and with them.
        /// </summary>
        static bool SidewalksWiden(CrossSection section, in RoadTunnel how, float whole, out TunnelSection narrow, out TunnelSection wide)
        {
            RoadTunnel without = how, with = how;
            without.Sidewalks = TunnelSidewalks.None;
            with.Sidewalks = TunnelSidewalks.AsRoad;
            narrow = Bores(section, without, whole);
            wide = Bores(section, with, whole);
            return !TunnelLaneChanges.Same(narrow, wide);
        }

        static string PriceSidewalks(EntityManager em, Tunnel t, bool keep, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            bool any = false;
            float whole = (t.Whole ?? t).Length, changed = 0f, widened = 0f;
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (!UndergroundTunnels.HasSidewalks(section)) continue;
                any = true;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                // TRANSLATORS: Why a tunnel's sidewalks cannot be changed: it comes from an old saved city, where a tunnel and the roads leading to it were one piece
                if (!how.Stretch) return Translations.Mark("This old tunnel is one piece with its approaches: build it again for that.");
                if (em.HasComponent<RoadWorks>(e)) return Translations.Mark("Works are under way in the tunnel.");
                if (TunnelSidewalkRules.Walked(how.Sidewalks) == keep) continue;
                float length = em.GetComponentData<RoadSegment>(e).Length;
                if (keep)
                {
                    // Two decks have no room for them. A tube in the water cannot grow: it gets them only where its bores, kept as dug, hold them.
                    TunnelForm form = TunnelForms.Built(how.Form);
                    bool widens = SidewalksWiden(section, how, whole, out _, out _);
                    if ((widens || form == TunnelForm.DoubleDeck) && TunnelSidewalkRules.WidenProblem(how.Method, form) is string problem) return problem;
                    if (widens) widened += length;
                }

                changed += length;
            }

            // TRANSLATORS: Why a tunnel's sidewalks cannot be changed
            if (!any) return Translations.Mark("This road has no sidewalks.");
            // TRANSLATORS: Why a tunnel's sidewalks cannot be changed: it has them, or has none, already
            if (changed <= 0f) return Translations.Mark("The tunnel is like that already.");
            // What lies in the trenches under them would lie beside the traffic (#1745).
            if (!keep && BoreLines.SidewalksNeeded(LinesUnderSidewalk(em, t)) is string lines) return lines;

            bool half = HalfOpen(em, t);
            var setUp = new HashSet<DigMethod>();
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                if (!UndergroundTunnels.HasSidewalks(section) || TunnelSidewalkRules.Walked(how.Sidewalks) == keep) continue;
                float length = em.GetComponentData<RoadSegment>(e).Length;
                CrossSection closed = TunnelSidewalkRules.Closed(section);
                cents += RoadCosts.Upgrade(keep ? closed : section, keep ? section : closed, length).Total;
                TunnelSidewalkRules.Widths(section, out float left, out float right);
                int rebuild = RoadWorksRules.Current.RebuildDays(section.Class, changed, left + right, half);
                if (!keep || !SidewalksWiden(section, how, whole, out TunnelSection narrow, out TunnelSection wide))
                {
                    // The strips alone are rebuilt: the sidewalks go, or come back into bores that hold them as dug (#1758).
                    days = Math.Max(days, rebuild);
                    continue;
                }

                // The wider bores run into nothing below the city, and lines in their way are moved (#1758).
                if (WideningProblem(em, e, section, how, TunnelForms.Built(how.Form), narrow, wide, t.Whole ?? t, out long relocate, out _) is string clash) return clash;
                cents += relocate;
                DigClass ground = GroundOf(em, e);
                long widen = TunnelSidewalkRules.WidenCents(how.Method, ground, narrow, wide, length);
                if (widen <= 0)
                {
                    days = Math.Max(days, rebuild);
                    continue;
                }

                cents += widen;
                if (setUp.Add(how.Method)) cents += TunnelSidewalkRules.WidenSetupCents(how.Method);
                days = Math.Max(days, TunnelSidewalkRules.WidenDays(how.Method, ground, widened, half));
            }

            // At the game's construction speed, as all building; none with the instant-construction cheat.
            days = Core.Setup.ConstructionSpeeds.NowDays(days);
            return null;
        }

        /// <summary>
        /// Gives a tunnel its road's sidewalks or takes them out, priced by <see cref="PriceSidewalks"/>; the caller
        /// paid, and commits the road network (<see cref="RoadNetworkEditor.Touch"/>). The tunnel is closed for the
        /// works, half at a time where it can be; the lanes follow at once. Works that widen its bores are works of
        /// that kind (<see cref="RoadWorksKind.TunnelWidening"/>): the dig method they set up serves lanes widened
        /// meanwhile (#1758).
        /// </summary>
        public static void SetSidewalks(EntityManager em, Tunnel t, bool keep, int days)
        {
            float whole = (t.Whole ?? t).Length;
            bool widens = false;
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (!UndergroundTunnels.HasSidewalks(section)) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                if (TunnelSidewalkRules.Walked(how.Sidewalks) == keep) continue;
                widens |= keep && SidewalksWiden(section, how, whole, out _, out _);
                how.Sidewalks = keep ? TunnelSidewalks.AsRoad : TunnelSidewalks.None;
                em.SetComponentData(e, how);
            }

            if (days > 0) CloseForWorks(em, t, days, HalfOpen(em, t), widens ? RoadWorksKind.TunnelWidening : RoadWorksKind.TunnelMaintenance);
        }

        /// <summary>The ground a segment's tunnel runs in, at its middle and its own depth.</summary>
        static DigClass GroundOf(EntityManager em, Entity segment)
        {
            float3 at = em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f);
            float depth = MapSession.HasMap ? math.max(1f, MapSession.GroundHeight(at.x, at.z) - at.y) : 10f;
            return GroundModel.Current.DigClassAt(at.x, at.z, depth);
        }

        /// <summary>
        /// What a road's bores cost more to keep a year for being wider than its traffic lanes alone need, cents, in
        /// a tunnel <paramref name="whole"/> metres long, <paramref name="length"/> of them this segment's: for the
        /// sidewalks they have room for and every other strip they carry (#1744).
        /// </summary>
        static long SidewalksUpkeep(CrossSection section, in RoadTunnel how, float whole, float length, TunnelRules rules)
        {
            if (!UndergroundTunnels.CarriesStrips(section)) return 0;
            TunnelSection bores = Bores(section, how, whole);
            if (bores.Decks > 1) return 0;
            return TunnelSidewalkRules.UpkeepExtraCents(UndergroundTunnels.LanesOnly(section, how.Method, how.Layout, whole, DigClass.Soil, how.Form, how.Dug.Rule), bores, length,
                TunnelUpkeep.PerMetreYearCents(rules, UndergroundTunnels.UseOf(section)));
        }
    }
}
