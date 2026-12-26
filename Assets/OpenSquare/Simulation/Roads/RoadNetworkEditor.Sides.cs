using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The sides of the road and track, per segment (issue #1729, <see cref="SegmentSides"/>). A cross-section in hand, that a
    /// tool or a command builds with, is laid out for the map's sides; one read from a segment, or given to a segment that
    /// stands (<see cref="SetCrossSection(EntityManager, Entity, CrossSection, TerraformContext, out TerraformResult)"/>), for
    /// that segment's. <see cref="InHand"/> and <see cref="ForSegment"/> go from one to the other.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        // ---- standing roads --------------------------------------------------------------------------------------

        /// <summary>
        /// Has traffic keep to a side on standing roads and tracks: the brush of god mode and the scenario editor. A street's
        /// trams go with its road; a railway changes its own kind. The default is the side of the area the segment lies in, and
        /// reverse the other one (<see cref="SidesAsked"/>); a landmark's deck keeps its own. The segments stay the same
        /// entities. Returns how many changed.
        /// </summary>
        public static int SetSides(EntityManager em, IReadOnlyList<Entity> segments, DrivingSide side)
        {
            TrafficSides map = SegmentSides.OfMap;
            return PutSides(em, segments, e => SideRuns.For(SegmentCrossSection.Read(em, e), map, SidesAsked(em, e, side)));
        }

        /// <summary>
        /// What a side painted on a standing segment comes to: the default is what the road would be built with now where its
        /// middle lies, its area's side or else the map's (<see cref="TerritoryLayer.SidesAt"/>), and reverse the other one.
        /// </summary>
        public static TrafficSides SidesAsked(EntityManager em, Entity segment, DrivingSide side) =>
            DrivingSides.All(side).Over(TerritoryLayer.SidesAt(MapSession.Current, em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f).xz));

        /// <summary>As <see cref="SetSides(EntityManager, IReadOnlyList{Entity}, DrivingSide)"/>, to exactly these sides: for undo, where a street's trams may have kept to another side than its road.</summary>
        public static int SetSides(EntityManager em, IReadOnlyList<Entity> segments, TrafficSides sides) => PutSides(em, segments, _ => sides);

        /// <summary>
        /// CALL POINT of lane traffic (#1729). The segments of roundabout rings among those whose sides change: a ring is
        /// turned round, not mirrored, for its traffic would go the wrong way about its island. Adds the segments changed to
        /// <paramref name="changed"/>. Until it has a body, rings stay as they are.
        /// </summary>
        static partial void TurnRings(EntityManager em, List<(Entity Segment, TrafficSides Sides)> rings, ref int changed);

        /// <summary>
        /// CALL POINT of lane rail (#1729). What stops the roads whose sides are about to change have, in
        /// <paramref name="stops"/>, for <see cref="MoveStops"/> after they changed. Until it has a body, the drawn stops are
        /// refitted as after any rebuild.
        /// </summary>
        static partial void TakeStops(EntityManager em, List<Entity> segments, ref object stops);

        /// <summary>CALL POINT of lane rail (#1729): takes the stops of <see cref="TakeStops"/> over to their traffic's new side.</summary>
        static partial void MoveStops(EntityManager em, object stops);

        static int PutSides(EntityManager em, IReadOnlyList<Entity> segments, Func<Entity, TrafficSides> sidesOf)
        {
            if (segments == null) return 0;
            var asked = new List<(Entity Segment, TrafficSides Sides)>();
            var seen = new HashSet<Entity>();
            foreach (Entity e in segments)
            {
                if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e) || em.HasComponent<LandmarkDeck>(e) || !seen.Add(e)) continue;
                TrafficSides sides = sidesOf(e);
                if (!SegmentSides.Of(em, e).Equals(sides)) asked.Add((e, sides));
            }

            if (asked.Count == 0) return 0;
            asked.Sort((a, b) => CompareOrder(em, a.Segment, b.Segment));   // the same on every machine
            object stops = null;
            TakeStops(em, asked.ConvertAll(a => a.Segment), ref stops);
            var touched = new HashSet<Entity>();
            var rings = new List<(Entity Segment, TrafficSides Sides)>();
            int changed = 0;
            foreach ((Entity segment, TrafficSides sides) in asked)
            {
                TrafficSides was = SegmentSides.Of(em, segment);
                CrossSection old = SegmentCrossSection.Read(em, segment);
                if (RoundaboutDesign.IsRing(old))
                {
                    rings.Add((segment, sides));
                    continue;
                }

                CrossSection section = SegmentSides.Relaid(old, was, sides);
                SegmentSides.Set(em, segment, sides);
                if (!ReferenceEquals(section, old)) SegmentCrossSection.Write(em, segment, section);
                if (SegmentSides.LaidFor(old, was) != SegmentSides.LaidFor(old, sides)) MirrorStrips(em, segment, old.Lanes.Count);
                if (stops == null) Transport.TransportEditor.RefitStreetStops(em, segment, old, section);
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                touched.Add(data.Start);
                touched.Add(data.End);
                changed++;
            }

            if (touched.Count > 0) Commit(em, touched);
            if (rings.Count > 0) TurnRings(em, rings, ref changed);
            if (stops != null) MoveStops(em, stops);
            return changed;
        }

        /// <summary>What names a segment's strips by their number, once they are mirrored: its lane controls and the lane rules at its two ends.</summary>
        static void MirrorStrips(EntityManager em, Entity segment, int strips)
        {
            if (em.HasBuffer<LaneControlEntry>(segment))
            {
                DynamicBuffer<LaneControlEntry> controls = em.GetBuffer<LaneControlEntry>(segment);
                for (int i = 0; i < controls.Length; i++)
                {
                    LaneControlEntry c = controls[i];
                    if (c.Strip >= strips) continue;   // the whole road
                    c.Strip = (byte)(strips - 1 - c.Strip);
                    controls[i] = c;
                }
            }

            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            foreach (Entity node in new[] { data.Start, data.End })
            {
                if (!em.HasBuffer<JunctionLaneRule>(node)) continue;
                DynamicBuffer<JunctionLaneRule> rules = em.GetBuffer<JunctionLaneRule>(node);
                for (int i = 0; i < rules.Length; i++)
                {
                    JunctionLaneRule r = rules[i];
                    if (r.FromSegment == segment && r.FromLane < strips) r.FromLane = (byte)(strips - 1 - r.FromLane);
                    if (r.ToSegment == segment && r.ToLane < strips) r.ToLane = (byte)(strips - 1 - r.ToLane);
                    rules[i] = r;
                }
            }
        }

        // ---- cross-sections in hand and on segments --------------------------------------------------------------

        /// <summary>A cross-section in hand, laid out for the map, as <paramref name="segment"/> takes it.</summary>
        public static CrossSection ForSegment(EntityManager em, Entity segment, CrossSection inHand) =>
            SegmentSides.Relaid(inHand, SegmentSides.OfMap, SegmentSides.Of(em, segment));

        /// <summary>The cross-section of <paramref name="segment"/> (or <paramref name="section"/>, laid out as its is) as a tool holds it: laid out for the map.</summary>
        public static CrossSection InHand(EntityManager em, Entity segment, CrossSection section = null) =>
            SegmentSides.Relaid(section ?? SegmentCrossSection.Read(em, segment), SegmentSides.Of(em, segment), SegmentSides.OfMap);

        // ---- building --------------------------------------------------------------------------------------------

        // The sides the cross-section to build with is laid out for already, and the road keeps; null for the map's,
        // when each piece is relaid for the area it runs in.
        static TrafficSides? s_SidesGiven;

        // Built with one side from end to end, whatever areas it runs over.
        static bool s_OneSide;

        /// <summary>
        /// Runs <paramref name="build"/>, which builds with cross-sections laid out for <paramref name="sides"/>: a road or track
        /// taken up and laid again keeps the sides it had, not those of the area.
        /// </summary>
        public static T WithSides<T>(TrafficSides sides, Func<T> build)
        {
            TrafficSides? was = s_SidesGiven;
            s_SidesGiven = sides;
            try
            {
                return build();
            }
            finally
            {
                s_SidesGiven = was;
            }
        }

        /// <summary>Runs <paramref name="build"/>, whose roads or tracks are not cut where they pass into another area: each takes the sides of most of its length.</summary>
        public static T OnOneSide<T>(Func<T> build)
        {
            bool was = s_OneSide;
            s_OneSide = true;
            try
            {
                return build();
            }
            finally
            {
                s_OneSide = was;
            }
        }

        /// <summary>Whether what is built now may get other sides than the map's; no map without area flags asks the ground.</summary>
        static bool SidesMatter => s_SidesGiven is TrafficSides given ? !given.Equals(SegmentSides.OfMap) : MapSession.HasMap && MapSession.Current.Territory.AnySides;

        /// <summary>
        /// The stretches a road or track drawn along <paramref name="line"/> would be built in, by their sides, with where each
        /// begins and ends; null where all of it has the map's. For the tools that show it before it is built.
        /// </summary>
        public static List<SideRuns.Run> SidesAlong(in Bezier3 line, CrossSection section)
        {
            if (!SidesMatter) return null;
            TrafficSides map = SegmentSides.OfMap;
            if (s_SidesGiven is TrafficSides given) return new List<SideRuns.Run> { new SideRuns.Run(0f, 1f, SideRuns.For(section, map, given)) };
            TerrainMap ground = MapSession.Current;
            List<SideRuns.Run> runs = SideRuns.Along(line, p => SideRuns.For(section, map, TerritoryLayer.SidesAt(ground, p)));
            // People on foot keep to no side: a path is not cut.
            if (runs.Count > 1 && (s_OneSide || RailSections.IsFootway(section)))
            {
                runs = new List<SideRuns.Run> { new SideRuns.Run(0f, 1f, SideRuns.Most(runs, line)) };
            }

            return runs.Count == 1 && runs[0].Sides.Equals(map) ? null : runs;
        }

        /// <summary>A cross-section in hand as it is built at a place, for one-piece builds and for what is shown there; the sides it gets in <paramref name="sides"/>.</summary>
        public static CrossSection SectionAt(CrossSection section, float2 xz, out TrafficSides sides)
        {
            TrafficSides map = SegmentSides.OfMap;
            sides = map;
            if (section == null || !SidesMatter) return section;
            sides = SideRuns.For(section, map, s_SidesGiven ?? TerritoryLayer.SidesAt(MapSession.Current, xz));
            return s_SidesGiven.HasValue ? section : SegmentSides.Relaid(section, map, sides);
        }

        /// <summary>
        /// Lays out the pieces of a road just built along <paramref name="line"/> for the sides of the areas they run in, and
        /// cuts them where those change; the stretches of the line each piece is, in <paramref name="laid"/>. The pieces
        /// share everything the road has, as at any split. Returns how many more there are.
        /// </summary>
        static int LayBySides(EntityManager em, in Bezier3 line, CrossSection section, List<(Entity Segment, float From, float To)> laid,
            List<Entity> created, HashSet<Entity> touched)
        {
            if (laid == null || laid.Count == 0 || !(SidesAlong(line, section) is List<SideRuns.Run> runs)) return 0;
            int more = 0;
            foreach ((Entity segment, float from, float to) in laid)
            {
                List<SideRuns.Run> own = SideRuns.Within(runs, line, from, to);
                if (own.Count == 0) continue;
                var cuts = new List<float>();
                for (int i = 1; i < own.Count; i++) cuts.Add((own[i].From - from) / (to - from));
                List<Entity> pieces = CutAt(em, segment, cuts, touched);
                for (int i = 0; i < pieces.Count; i++) LayFor(em, pieces[i], own[i].Sides);
                more += pieces.Count - 1;
                int at = created?.IndexOf(segment) ?? -1;
                if (at < 0 || pieces.Count == 1) continue;
                created.RemoveAt(at);
                created.InsertRange(at, pieces);
            }

            return more;
        }

        /// <summary>Gives a segment just made its sides, its cross-section still laid out for the map's unless the sides were given. The caller commits.</summary>
        static void LayFor(EntityManager em, Entity segment, TrafficSides sides)
        {
            if (!s_SidesGiven.HasValue)
            {
                CrossSection section = SegmentCrossSection.Read(em, segment), relaid = SegmentSides.Relaid(section, SegmentSides.OfMap, sides);
                if (!ReferenceEquals(relaid, section)) SegmentCrossSection.Write(em, segment, relaid);
            }

            SegmentSides.Set(em, segment, sides);
        }

        /// <summary>Cuts a segment at each of <paramref name="cuts"/> (curve parameters, rising); its pieces in order along it, itself alone for no cut.</summary>
        static List<Entity> CutAt(EntityManager em, Entity segment, List<float> cuts, HashSet<Entity> touched)
        {
            // From its start on, each time what is left of it.
            var pieces = new List<Entity>();
            Entity rest = segment;
            float done = 0f;
            foreach (float cut in cuts)
            {
                Entity node = SplitSegment(em, rest, (cut - done) / (1f - done), touched);
                foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                {
                    if (em.GetComponentData<RoadSegment>(arm.Segment).End == node) pieces.Add(arm.Segment);
                    else rest = arm.Segment;
                }

                done = cut;
            }

            pieces.Add(rest);
            return pieces;
        }
    }
}
