using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// What freight terminals keep free (#1363), asked for every building and road about to be built: their own ground, and
    /// the distance places and stores with dangerous goods, and the fuel farms and racks of airports (#1728), keep from
    /// others (<see cref="HazardZones"/>). Ports have rules of their own. What stands is never asked again, and a city
    /// without terminals and airports pays for one empty query.
    /// </summary>
    public static class FreightZones
    {
        // What an undo puts back is measured along other pieces than when it was drawn, m.
        const float Grace = 0.1f;

        /// <summary>
        /// Why a building may not stand on a footprint: a part of a terminal does, or dangerous goods are too near. Not for the
        /// parts themselves: <see cref="FreightQueries.SiteRefusal"/> looks at each other's.
        /// </summary>
        /// <param name="replaces">The building it takes the place of: it may stand as near as that did.</param>
        /// <param name="own">The airport it is a part of, whose own fuel does not count.</param>
        public static string BuildingRefusal(EntityManager em, in Rect2 footprint, Rect2? replaces = null, Airport own = null)
        {
            if (PartRefusal(em, footprint) is string there) return there;
            foreach (HazardSite s in Dangerous(em, !PuttingBack, own, footprint.Centre))
            {
                if (!HazardZones.Building(footprint, Only(s)).IsRefused) continue;
                if (replaces.HasValue && HazardZones.Distance(footprint, s.Footprint) >= HazardZones.Distance(replaces.Value, s.Footprint) - 0.01f) continue;
                return FreightPlaceRules.TooNearDanger;
            }

            return null;
        }

        /// <summary>The same for what is no building (street furniture, a tree): only the parts themselves are in its way.</summary>
        public static string PartRefusal(EntityManager em, in Rect2 footprint) => FreightQueries.PartOn(em, footprint) ? PartThere : null;

        // TRANSLATORS: why a building cannot be built: a part of a railway goods terminal (a loading place, a store, a lorry gate) stands there.
        internal static readonly string PartThere = Translations.Mark("A part of a goods terminal stands there");

        // ---------------------------------------------------------------- roads

        /// <summary>Why a public road may not run there: too near dangerous goods. On a bridge or in a tunnel it may pass over or under them. Not for tracks, which may.</summary>
        /// <param name="asItStood">It goes back where it was, or comes from a map: airport fuel, which an older city may have nearer, does not count.</param>
        public static string RoadRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, float halfWidth, bool asItStood = false) =>
            HazardZones.Road(curve, startY, endY, mayPassOverOrUnder, halfWidth, Dangerous(em, fuel: !asItStood)).IsRefused ? FreightPlaceRules.TooNearDanger : null;

        /// <summary>
        /// The same for one laid again by an undo (#1646): only what was built since counts, and never a converted yard, which
        /// keeps no distance to what stood by it, nor airport fuel, which an older city may have nearer (#1728).
        /// </summary>
        internal static string RoadAgainRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, float halfWidth, FreightStood stood)
        {
            if (!FreightQueries.Any(em)) return null;
            foreach (FreightQueries.HazardPart p in FreightQueries.FreightHazards(em))
            {
                if (p.Site.Classes == 0 || p.Converted || (stood != null && stood.Of(em, p.Part) == FreightStood.Part.Stood)) continue;
                if (HazardZones.Road(curve, startY, endY, mayPassOverOrUnder, math.max(0f, halfWidth - Grace), Only(p.Site)).IsRefused) return FreightPlaceRules.TooNearDanger;
            }

            return null;
        }

        /// <summary>Set while an undo gives roads the sections they had, or puts buildings back: a converted yard's parts and airport fuel, which may have stood nearer, do not count against them.</summary>
        internal static bool PuttingBack;

        /// <summary>Why a road or track may not become another section: it would be a wider road, too near dangerous goods. One no wider may stay as near as it is.</summary>
        internal static string WideningRefusal(EntityManager em, Entity segment, CrossSection to)
        {
            if (to == null || to.Network != TrackNetwork.Road || !HasDanger(em) || !em.HasComponent<RoadSegment>(segment)) return null;
            CrossSection now = SegmentCrossSection.Read(em, segment);
            if (now.Network == TrackNetwork.Road && to.HalfWidth <= now.HalfWidth + 0.001f) return null;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            bool separate = IsSeparate(em, segment, s);
            float half = math.max(0f, to.HalfWidth - (PuttingBack ? Grace : 0f));
            return HazardZones.Road(s.Curve, s.Curve.A.y, s.Curve.D.y, separate, half, Dangerous(em, !PuttingBack)).IsRefused ? FreightPlaceRules.TooNearDanger : null;
        }

        /// <summary>Whether a road is on a bridge or in a tunnel, so that its height counts.</summary>
        internal static bool IsSeparate(EntityManager em, Entity segment, in RoadSegment s) => s.Vertical.Elevates() || s.Vertical.Tunnels() || em.HasComponent<LandmarkDeck>(segment);

        /// <summary>
        /// Why a roundabout may not be built: its ring, or a road carried on to it, would run over a part of a terminal or too
        /// near dangerous goods. A ring redesigned may stay as near as the old one is.
        /// </summary>
        internal static string RingRefusal(EntityManager em, RoundaboutPlan plan)
        {
            if (plan?.Ring == null || !HasDanger(em)) return null;
            float y = plan.Centre.y, radius = plan.Spec.CentreRadius;
            for (int i = 0; i < 4; i++)
            {
                Bezier3 arc = RoundaboutDesign.Arc(plan.Centre, radius, i * math.PI / 2f, (i + 1) * math.PI / 2f);
                if (FreightGuard.CrossingRefusal(em, arc, y, y, false, plan.Ring) is string crossed) return crossed;
            }

            RoadNetworkEditor.StandingRing old = plan.Replaces;
            float hard = FreightPlaceRules.Current.DangerousZone.Hard;
            foreach (HazardSite s in Dangerous(em))
            {
                float was = old == null ? float.PositiveInfinity : OffRing(s.Footprint, old.Centre.xz, old.Radius) - old.Section.HalfWidth;
                float now = OffRing(s.Footprint, plan.Centre.xz, radius) - plan.Ring.HalfWidth;
                if (now + 0.01f < hard && now < was - 0.05f) return FreightPlaceRules.TooNearDanger;
                if (was < hard) continue;
                foreach ((Bezier3 curve, float halfWidth) in plan.Extensions)
                {
                    if (HazardZones.Road(curve, curve.A.y, curve.D.y, false, halfWidth, Only(s)).IsRefused) return FreightPlaceRules.TooNearDanger;
                }
            }

            return null;
        }

        // Metres from a rectangle to the middle line of a ring.
        static float OffRing(in Rect2 r, float2 centre, float radius)
        {
            int steps = math.clamp((int)math.ceil(2f * math.PI * radius), 16, 512);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < steps; i++)
            {
                math.sincos(2f * math.PI * i / steps, out float sin, out float cos);
                nearest = math.min(nearest, HazardZones.Distance(r, centre + new float2(cos, sin) * radius));
            }

            return nearest;
        }

        // ---------------------------------------------------------------- others with dangerous goods, airports, stations

        /// <summary>Why a port's tank farm or jetty may not stand there: a goods terminal's place or store is too near what it handles. Null for any other asset.</summary>
        public static string PortRefusal(EntityManager em, AssetDefinition definition, float2 position, float yawDegrees) =>
            FreightQueries.Any(em) && FreightQueries.PortSite(definition, position, yawDegrees, EconomySession.Catalog?.Goods, out HazardSite site) ? SiteRefusal(em, site) : null;

        /// <summary>
        /// Why an airport may not be laid out so: a new one over a part of a goods terminal, a new building or fuel farm on
        /// or too near one, or new fuel too near the city's buildings and public roads (#1728). What <paramref name="self"/>
        /// has already is not asked again.
        /// </summary>
        public static string AirportRefusal(EntityManager em, AirportLayout layout, Airport self) =>
            layout == null ? null : TerminalsRefusal(em, layout, self) ?? FuelRefusal(em, layout.Plan, self);

        // Its new or changed parts against the goods terminals, and its buildings against other airports' fuel.
        static string TerminalsRefusal(EntityManager em, AirportLayout layout, Airport self)
        {
            if (!HasDanger(em)) return null;
            // A new airport's whole outline; of one that stands, the ground of its new parts, as with the city's roads and buildings (#1703).
            if (self == null ? PartRefusal(em, AirportEditor.Footprint(layout)) != null : AirportEditor.AddedOverGoods(em, layout, self)) return PartThere;
            if (layout.Plan == null) return null;
            foreach (AirportPart p in layout.Plan.Parts)
            {
                if (Unchanged(p, self)) continue;
                if (FreightQueries.IsFuel(p) && SiteRefusal(em, FreightQueries.FuelSite(p)) is string near) return near;
                if (StandsAsBuilding(p) && BuildingRefusal(em, AirportEditor.FootprintOf(p), null, self) is string refusal) return refusal;
                // A lorry yard or a car park of one level is open ground outside the fence (#1421, #1695): it keeps no distance, but it does not lie over a terminal's part.
                if (!StandsAsBuilding(p) && AirportTerminals.HasLandsideGround(p.Kind) && PartRefusal(em, AirportEditor.FootprintOf(p)) is string over) return over;
            }

            return null;
        }

        static bool Unchanged(AirportPart p, Airport self)
        {
            AirportPart was = self?.Plan?.Find(p.Id);
            return was != null && was.Kind == p.Kind && was.At == p.At && was.HeadingDeg == p.HeadingDeg && AirportPartCatalog.Size(was) == AirportPartCatalog.Size(p);
        }

        // Its new or larger fuel farms and racks against the city's buildings and public roads, not the airport's own. What stood too near the smaller farm already is not asked about.
        static string FuelRefusal(EntityManager em, AirportPlan plan, Airport self)
        {
            if (plan == null) return null;
            foreach (AirportPart p in plan.Parts)
            {
                if (!FreightQueries.IsFuel(p) || Unchanged(p, self)) continue;
                AirportPart was = self?.Plan?.Find(p.Id);
                List<HazardSite> now = was != null && FreightQueries.IsFuel(was) ? new List<HazardSite> { FreightQueries.FuelSite(was) } : null;
                Rect2 ground = AirportEditor.FootprintOf(p);
                Judgement others = FreightSurroundings.Of(em, new List<Rect2> { ground }, now, plan, self).Judge(ground);
                if (others.IsRefused) return others.Reason;
            }

            return null;
        }

        // Only against the terminals': ports and airports are not checked against each other.
        static string SiteRefusal(EntityManager em, in HazardSite site)
        {
            var sites = new List<HazardSite>();
            foreach (FreightQueries.HazardPart p in FreightQueries.FreightHazards(em))
            {
                if (!PuttingBack || !p.Converted) sites.Add(p.Site);
            }

            return HazardZones.Site(site, sites).IsRefused ? FreightPlaceRules.TooNearDanger : null;
        }

        /// <summary>Whether an airport's or a heliport's part stands on the ground as a building: not a stand, a windsock or a railway hall under the ground.</summary>
        internal static bool StandsAsBuilding(AirportPart p) =>
            p.Points.Count == 1 && p.Kind != AirportPartKind.Stand && p.Kind != AirportPartKind.Windsock && p.Kind != AirportPartKind.RailHub
            && (p.Kind == AirportPartKind.FuelRack || AirportReview.HeightOf(p) > 0f);

        /// <summary>Whether a station's part stands at the street as a building.</summary>
        internal static bool StandsAsBuilding(in StationPart p) =>
            p.Level == 0 && (p.Kind == StationPartKind.Building || p.Kind == StationPartKind.StreetEntrance || p.Kind == StationPartKind.StreetEntranceStairs);

        internal static Rect2 GroundOf(in StationPart p) =>
            new Rect2(p.Position.xz, new float2(math.sin(p.Yaw), math.cos(p.Yaw)), new float2(p.Width, p.Length) * 0.5f);

        /// <summary>Why a station's building or street entrance may not stand there; null for its other parts.</summary>
        internal static string StationRefusal(EntityManager em, in StationPart p) => StandsAsBuilding(p) ? BuildingRefusal(em, GroundOf(p)) : null;

        /// <summary>
        /// How a passenger platform stands to dangerous goods (#1728): refused under the limit, warned about under the preferred
        /// distance. On a viaduct or in a tunnel it passes over or under them, as a road does.
        /// </summary>
        /// <param name="platform">The platform reshaped, if any: it may stay as near as it is.</param>
        internal static Judgement PlatformJudgement(EntityManager em, Entity segment, PlatformPlan plan, Entity platform = default)
        {
            Judgement worst = Judgement.Ok;
            if (!HasDanger(em)) return worst;
            List<PlatformZone.Piece> pieces = PlatformZone.Pieces(plan);
            if (pieces.Count == 0) return worst;
            bool separate = PlatformBuilds.LevelOf(em, segment, plan.From, plan.To) != StationLevel.Surface;
            List<PlatformZone.Piece> old = platform == Entity.Null ? null : PlatformZone.Pieces(StationQueries.Plan(em, platform));
            bool oldSeparate = old != null && StationPartPlacer.LevelOf(em, platform) != StationLevel.Surface;
            foreach (HazardSite s in Dangerous(em, at: pieces[pieces.Count / 2].Ground.Centre))
            {
                Judgement j = PlatformZone.Judge(pieces, separate, s);
                if (j.IsOk || (old != null && PlatformZone.Distance(pieces, separate, s) >= PlatformZone.Distance(old, oldSeparate, s) - 0.01f)) continue;
                worst = Judgement.Worst(worst, j);
            }

            return worst;
        }

        /// <summary>Whether a placed model is a building, which keeps its distance; street furniture, trees and vehicles are none.</summary>
        public static bool IsBuilding(AssetDefinition d) => d.Type != BuildingType.Prop && d.Type != BuildingType.Vehicle;

        // ---------------------------------------------------------------- the sites

        static readonly HazardSite[] s_One = new HazardSite[1];

        static HazardSite[] Only(in HazardSite site)
        {
            s_One[0] = site;
            return s_One;
        }

        static readonly List<HazardSite> s_Dangerous = new List<HazardSite>();

        /// <summary>Whether there is anything at all to keep a distance to.</summary>
        internal static bool HasDanger(EntityManager em) => FreightQueries.Any(em) || FreightQueries.AirportFuel(em).Count > 0;

        // The terminals' places and stores with dangerous goods, and the airports' fuel, but not that of the airport a part is
        // of or whose terminal has the station (at) in it. An undo asks about no airport fuel: what stood nearer cannot be told.
        static List<HazardSite> Dangerous(EntityManager em, bool converted = true, Airport own = null, float2? at = null, bool fuel = true)
        {
            s_Dangerous.Clear();
            if (FreightQueries.Any(em))
            {
                foreach (FreightQueries.HazardPart p in FreightQueries.FreightHazards(em))
                {
                    if (p.Site.Classes != 0 && (converted || !p.Converted)) s_Dangerous.Add(p.Site);
                }
            }

            if (!fuel || PuttingBack) return s_Dangerous;
            foreach ((Airport airport, HazardSite site) in FreightQueries.AirportFuel(em))
            {
                if (airport != own && !(at.HasValue && AirportEditor.InTerminal(airport.Plan, at.Value))) s_Dangerous.Add(site);
            }

            return s_Dangerous;
        }
    }
}
