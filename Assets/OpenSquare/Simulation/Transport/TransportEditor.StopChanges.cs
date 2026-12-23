using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// What happens to a drawn street stop after it is drawn (#1401, #1402): its street's cross-section changing under it,
    /// the crossing it leaves behind when it goes, and which lines may call there.
    /// </summary>
    public static partial class TransportEditor
    {
        // TRANSLATORS: Why a tram line cannot call at a stop: it was drawn along a bus lane or kerb lane, for buses.
        public static readonly string OnlyBusesCall = Translations.Mark("Only buses call at this stop: it was drawn for buses.");

        // TRANSLATORS: Why an old stop cannot be drawn again as a bus stop: a tram line calls there.
        public static readonly string TramsCallHere = Translations.Mark("Trams call at this stop: draw it for trams, or take it off their lines first.");

        // TRANSLATORS: A warning while drawing an old stop again for trams: bus lines call there too.
        public static readonly string BusesCallHereToo = Translations.Mark("Bus lines call at this stop, and it is drawn for trams only");

        // ---- who calls -----------------------------------------------------------------------------------------

        /// <summary>Whether tram lines may call at a stop as it was drawn: any stop but one drawn for buses alone.</summary>
        public static bool TramsMayCall(EntityManager em, Entity stop) =>
            !IsDrawnStreetStop(em, stop) || (em.GetComponentData<StreetStop>(stop).Serves & StreetStopServes.Trams) != 0;

        /// <summary>
        /// The lines that call at <paramref name="stop"/>, by number: those it is a stop of, out or by their own way back,
        /// and those there and back that find it across the street from one of theirs (#1321, as <see cref="AddWayBack"/>
        /// does when the lines are built). Worked out from the stops and streets alone, never from the running service, so a
        /// command gets the same answer on every machine. None for Null.
        /// </summary>
        public static List<(Entity entity, BusLine line)> LinesCallingAt(EntityManager em, Entity stop)
        {
            StreetStops street = null;
            return CallingAt(em, stop, ref street);
        }

        /// <summary>As <see cref="LinesCallingAt"/>. <paramref name="street"/> asks every stop and road: made when null, and only for a line with a stop that may face this one.</summary>
        static List<(Entity entity, BusLine line)> CallingAt(EntityManager em, Entity stop, ref StreetStops street)
        {
            var calling = new List<(Entity, BusLine)>();
            if (stop == Entity.Null) return calling;
            foreach ((Entity e, BusLine line) in Lines(em))
            {
                if (IsStopOf(em, e, stop) || FindsAcross(em, e, line, stop, ref street)) calling.Add((e, line));
            }

            return calling;
        }

        /// <summary>
        /// The answers of <see cref="LinesCallingAt"/> kept while no stop, line or road changes, with the streets the stops
        /// face: for the street stop tool, which plans several times a frame. For previews only: a command asks afresh.
        /// </summary>
        public sealed class StopCallers
        {
            (ulong world, uint stops, int loaded, uint roads, float reach) m_For; // a loaded game brings its own version, maybe the same: its stops are new entities
            StreetStops m_Street;
            readonly Dictionary<Entity, List<(Entity entity, BusLine line)>> m_Calling = new Dictionary<Entity, List<(Entity entity, BusLine line)>>();

            /// <summary>The lines that call at <paramref name="stop"/>; none for Null. The list is kept: only to be read.</summary>
            public List<(Entity entity, BusLine line)> At(EntityManager em, Entity stop)
            {
                if (stop == Entity.Null) return new List<(Entity entity, BusLine line)>();
                var now = (em.World.SequenceNumber, Version(em), em.GetComponentOrderVersion<TransportFacility>(), RoadNetworkEditor.GetVersion(em), TransitRules.Current.WayBackStopMetres);
                if (!now.Equals(m_For))
                {
                    Clear();
                    m_For = now;
                }

                if (!m_Calling.TryGetValue(stop, out List<(Entity entity, BusLine line)> calling))
                {
                    calling = CallingAt(em, stop, ref m_Street);
                    m_Calling[stop] = calling;
                }

                return calling;
            }

            /// <summary>Lets go of what is kept.</summary>
            public void Clear()
            {
                m_Street = null;
                m_Calling.Clear();
            }
        }

        /// <summary>Whether a line was given <paramref name="stop"/>, out or for its own way back.</summary>
        static bool IsStopOf(EntityManager em, Entity line, Entity stop)
        {
            if (em.HasBuffer<BusLineStop>(line))
            {
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) if (s.Stop == stop) return true;
            }

            if (em.HasBuffer<BusLineReturnStop>(line))
            {
                foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(line, true)) if (s.Stop == stop) return true;
            }

            return false;
        }

        /// <summary>Whether a line there and back, without its own stops for the way back, finds <paramref name="stop"/> across the street from one of its stops.</summary>
        static bool FindsAcross(EntityManager em, Entity lineEntity, in BusLine line, Entity stop, ref StreetStops street)
        {
            if ((LineShape)line.Shape != LineShape.TwoWay || !ChoosesSides(line) || em.HasBuffer<BusLineReturnStop>(lineEntity) || !em.HasBuffer<BusLineStop>(lineEntity)) return false;
            var stops = new List<Entity>();
            bool near = false;
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(lineEntity, true))
            {
                if (!em.Exists(s.Stop)) continue;
                if (!em.HasComponent<TransportFacility>(s.Stop))
                {
                    if (em.HasComponent<Stations.Station>(s.Stop)) return false; // a line calling at a drawn station keeps to its platforms
                    continue;
                }

                stops.Add(s.Stop);
                near = near || StreetStops.MayFace(em, s.Stop, stop);
            }

            if (!near) return false;
            street ??= new StreetStops(em, StopKeys(em));
            return System.Array.IndexOf(street.Across(stops, TransitSystems.Of(line.Mode).StreetTrack), stop) >= 0;
        }

        /// <summary>Whether tram lines (<paramref name="trams"/>), or any others, are among the lines calling at a stop (<see cref="LinesCallingAt"/>).</summary>
        static bool LinesCallAt(List<(Entity entity, BusLine line)> calling, bool trams) =>
            calling.Exists(c => TransitSystems.Of(c.line.Mode).StreetTrack == trams);

        // ---- the street's cross-section ------------------------------------------------------------------------

        /// <summary>
        /// Why a street cannot be rebuilt as <paramref name="section"/> because of a stop drawn along it, or null: one would
        /// lose its place (<see cref="StreetStopPlan.Refit"/>), or two that are clear of each other now would meet
        /// (<see cref="StreetStopPlan.RefitTogether"/>). As <see cref="Stations.PlatformGuard"/> guards drawn platforms, so the
        /// change can always be undone exactly.
        /// </summary>
        public static string StopSectionRefusal(EntityManager em, Entity segment, CrossSection section)
        {
            if (section == null || segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return null;
            List<Entity> stops = StreetStopsOn(em, segment);
            if (stops.Count == 0) return null;
            CrossSection was = SegmentCrossSection.Read(em, segment);
            TrafficSides sides = GameSetup.Current.TrafficSides;
            var before = new List<StreetStopPlace>(stops.Count);
            var after = new List<StreetStopPlace>(stops.Count);
            foreach (Entity e in stops)
            {
                StreetStopFit fit = FitOf(em, e);
                if (StreetStopPlan.Refit(was, section, sides.Road, sides.Tram, ref fit) is string reason) return reason;
                StreetStopPlace place = StreetStopPlaceOf(em, e);
                before.Add(place);
                after.Add(place.Refitted(fit));
            }

            return StreetStopPlan.RefitTogether(was, section, before, after);
        }

        /// <summary>As <see cref="StopSectionRefusal(EntityManager, Entity, CrossSection)"/> over several segments (a placed asset's deck): the first refusal.</summary>
        public static string StopSectionRefusal(EntityManager em, IReadOnlyList<Entity> segments, CrossSection section)
        {
            if (segments == null) return null;
            foreach (Entity s in segments)
            {
                if (StopSectionRefusal(em, s, section) is string reason) return reason;
            }

            return null;
        }

        /// <summary>
        /// The drawn stops of a segment just rebuilt from <paramref name="was"/> to <paramref name="becomes"/>, once
        /// <see cref="StopSectionRefusal(EntityManager, Entity, CrossSection)"/> allowed it: their lane, the parking lane they
        /// took and their place across follow, and the stop itself moves with its kerb, island or median.
        /// </summary>
        internal static void RefitStreetStops(EntityManager em, Entity segment, CrossSection was, CrossSection becomes)
        {
            List<Entity> stops = StreetStopsOn(em, segment);
            if (stops.Count == 0) return;
            TrafficSides sides = GameSetup.Current.TrafficSides;
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            foreach (Entity e in stops)
            {
                StreetStopFit fit = FitOf(em, e);
                if (StreetStopPlan.Refit(was, becomes, sides.Road, sides.Tram, ref fit) != null) continue;
                StreetStop s = em.GetComponentData<StreetStop>(e);
                // A pole at the kerb stands off the street's edge, beyond any planting (StreetStopPose).
                float shift = s.Layout == StreetStopLayout.Kerbside ? s.Side * (becomes.HalfWidth - was.HalfWidth) : fit.Across - s.Across;
                s.Strip = (short)fit.Strip;
                s.Across = fit.Across;
                s.PlatformWidth = fit.PlatformWidth;
                em.SetComponentData(e, s);
                if (em.HasComponent<KerbsideStop>(e))
                {
                    KerbsideStop kerb = em.GetComponentData<KerbsideStop>(e);
                    kerb.ParkingStrip = (short)fit.ParkingStrip;
                    kerb.RaisedRoadWidth = fit.RaisedRoadWidth;
                    em.SetComponentData(e, kerb);
                }

                if (math.abs(shift) < 1e-4f) continue;
                TransportFacility f = em.GetComponentData<TransportFacility>(e);
                float t = road.Curve.ClosestT(f.Position);
                float2 dir = math.normalizesafe(road.Curve.Direction(t).xz, new float2(1f, 0f));
                float3 on = SurfaceOf(em, segment, road.Vertical, road.Curve.Position(t));
                f.Position = StopPoint(on, f.Position.xz + new float2(dir.y, -dir.x) * shift);
                em.SetComponentData(e, f);
            }

            Bump(em);
        }

        static StreetStopFit FitOf(EntityManager em, Entity stop)
        {
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            KerbsideStop kerb = em.HasComponent<KerbsideStop>(stop) ? em.GetComponentData<KerbsideStop>(stop) : new KerbsideStop { ParkingStrip = -1 };
            return new StreetStopFit
            {
                Layout = s.Layout,
                Serves = s.Serves,
                Side = s.Side,
                StepFree = s.StepFree,
                HoldSignal = kerb.HoldSignal,
                Strip = s.Strip,
                ParkingStrip = kerb.ParkingStrip,
                Across = s.Across,
                PlatformWidth = s.PlatformWidth,
                RaisedRoadWidth = kerb.RaisedRoadWidth,
            };
        }

        // ---- the crossing left behind --------------------------------------------------------------------------

        /// <summary>
        /// A stop with a crossing of its own goes, or loses its drawing (#1402): the crossing's node goes back to the game's,
        /// but only while it is still in-line (a road joined there since makes it a junction, whose settings are the
        /// player's), and only when no other island stop is reached by it: that one keeps the crossing as its own, so it goes
        /// with the last of them. <paramref name="leaving"/> is the stop's road when that is being removed (its node has lost
        /// that arm already).
        /// </summary>
        static void ReleaseCrossing(EntityManager em, Entity stop, in StreetStopIsland island, Entity leaving)
        {
            Entity node = island.Node;
            if (!island.NewCrossing || node == Entity.Null || !em.Exists(node) || !em.HasComponent<RoadNode>(node) || !em.HasBuffer<NodeSegment>(node)) return;
            int streets = em.GetBuffer<NodeSegment>(node, true).Length;
            if (streets == 0) return; // it goes with its last street
            if (leaving != Entity.Null && em.Exists(leaving) && em.HasComponent<RoadSegment>(leaving) && !JunctionArmsMeet(em, node, leaving))
            {
                RoadSegment road = em.GetComponentData<RoadSegment>(leaving);
                if (road.Start == node || road.End == node) streets++;
            }

            if (streets > 2) return;
            Entity next = OtherStopAtCrossing(em, stop, node);
            if (next != Entity.Null)
            {
                StreetStopIsland keeps = em.GetComponentData<StreetStopIsland>(next);
                if (keeps.NewCrossing) return;
                keeps.Crossing = island.Crossing;
                keeps.Node = node;
                em.SetComponentData(next, keeps);
                return;
            }

            JunctionEditor.Reset(em, node);
        }

        /// <summary>Another drawn island stop reached by the crossing at <paramref name="node"/>, the first in persistent-id order, or Null.</summary>
        static Entity OtherStopAtCrossing(EntityManager em, Entity stop, Entity node)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StreetStop>(), ComponentType.ReadOnly<StreetStopIsland>());
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            Entity first = Entity.Null;
            foreach (Entity e in stops)
            {
                if (e == stop || !IsDrawnStreetStop(em, e)) continue;
                StreetStopIsland island = em.GetComponentData<StreetStopIsland>(e);
                Entity at = island.Node;
                if (island.Crossing == IslandCrossingKind.Junction)
                {
                    RoadSegment road = em.GetComponentData<RoadSegment>(em.GetComponentData<StreetStop>(e).Segment);
                    at = island.End < 0 ? road.Start : road.End;
                }
                else if (!island.NewCrossing)
                {
                    continue;
                }

                if (at == node && (first == Entity.Null || PersistentIds.Of(em, e).CompareTo(PersistentIds.Of(em, first)) < 0)) first = e;
            }

            return first;
        }
    }
}
