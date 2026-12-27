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
        /// </summary>
        public static string PriceSidewalks(EntityManager em, Tunnel t, bool keep, TunnelRules rules, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            bool any = false;
            float whole = (t.Whole ?? t).Length, changed = 0f;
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
                if (keep)
                {
                    string problem = TunnelSidewalkRules.WidenProblem(how.Method, TunnelForms.Built(how.Form));
                    if (problem != null) return problem;
                }

                changed += em.GetComponentData<RoadSegment>(e).Length;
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
                if (!keep)
                {
                    days = Math.Max(days, RoadWorksRules.Current.RebuildDays(section.Class, changed, left + right, half));
                    continue;
                }

                RoadTunnel narrow = how, wide = how;
                narrow.Sidewalks = TunnelSidewalks.None;
                wide.Sidewalks = TunnelSidewalks.AsRoad;
                DigClass ground = GroundOf(em, e);
                cents += TunnelSidewalkRules.WidenCents(how.Method, ground, Bores(section, narrow, whole), Bores(section, wide, whole), length);
                if (setUp.Add(how.Method)) cents += TunnelSidewalkRules.WidenSetupCents(how.Method);
                days = Math.Max(days, TunnelSidewalkRules.WidenDays(how.Method, ground, changed, half));
            }

            // At the game's construction speed, as all building; none with the instant-construction cheat.
            days = Core.Setup.ConstructionSpeeds.NowDays(days);
            return null;
        }

        /// <summary>
        /// Gives a tunnel its road's sidewalks or takes them out, priced by <see cref="PriceSidewalks"/>; the caller
        /// paid, and commits the road network (<see cref="RoadNetworkEditor.Touch"/>). The tunnel is closed for the
        /// works, half at a time where it can be; the lanes follow at once.
        /// </summary>
        public static void SetSidewalks(EntityManager em, Tunnel t, bool keep, int days)
        {
            foreach (Entity e in t.Segments)
            {
                if (!UndergroundTunnels.HasSidewalks(SegmentCrossSection.Read(em, e))) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                if (TunnelSidewalkRules.Walked(how.Sidewalks) == keep) continue;
                how.Sidewalks = keep ? TunnelSidewalks.AsRoad : TunnelSidewalks.None;
                em.SetComponentData(e, how);
            }

            if (days > 0) CloseForWorks(em, t, days, HalfOpen(em, t));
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
            return TunnelSidewalkRules.UpkeepExtraCents(UndergroundTunnels.LanesOnly(section, how.Method, how.Layout, whole, DigClass.Soil, how.Form), bores, length,
                TunnelUpkeep.PerMetreYearCents(rules, UndergroundTunnels.UseOf(section)));
        }
    }
}
