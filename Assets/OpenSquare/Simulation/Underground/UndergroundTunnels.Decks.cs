using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>The two-deck road tunnels of the city (#1679): their segments joined end to end, for the lanes and the drawn road.</summary>
    public static partial class UndergroundTunnels
    {
        /// <summary>
        /// The decks of every segment in a two-deck tunnel. Worked out when the lanes are rebuilt and kept with them
        /// (<see cref="LaneNetwork.Decks"/>): read them there, not here.
        /// </summary>
        public static Dictionary<Entity, DeckLayout> DeckLayouts(EntityManager em)
        {
            var layouts = new Dictionary<Entity, DeckLayout>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            var decked = new Dictionary<Entity, TunnelSection>();   // looked up; the order of the walk below does not change what it finds
            foreach (Entity e in entities)
            {
                if (HasTwoDecks(em, e, out TunnelSection bores)) decked.Add(e, bores);
            }

            foreach (Entity e in entities)
            {
                if (!decked.TryGetValue(e, out TunnelSection bores) || Next(em, e, back: true, decked) != Entity.Null) continue;
                Lay(em, e, bores, decked, layouts);
            }

            return layouts;
        }

        /// <summary>Lays out a whole tunnel from its first segment.</summary>
        static void Lay(EntityManager em, Entity first, in TunnelSection bores, Dictionary<Entity, TunnelSection> decked, Dictionary<Entity, DeckLayout> into)
        {
            var chain = new List<Entity>();
            var pieces = new List<(float Length, float Grade)>();
            for (Entity e = first; e != Entity.Null && chain.Count <= decked.Count; e = Next(em, e, back: false, decked))
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float length = math.max(0.01f, s.Curve.Length());
                chain.Add(e);
                pieces.Add((length, (s.Curve.D.y - s.Curve.A.y) / length));
            }

            CrossSection road = SegmentCrossSection.Read(em, first);
            if (!TunnelDecks.TryCarriageways(road, out Carriageways lanes)) return;
            DeckRuns runs = TunnelDecks.Runs(pieces, bores.DeckRise, lanes, TunnelDecks.SpeedKmh(road, TunnelRules.Current.DoubleDeckSpeedLimitKmh), GradesOf(road, RuleOf(em, first)));
            float before = 0f;
            for (int i = 0; i < chain.Count; i++)
            {
                DeckLayout layout = DeckLayout.Of(SegmentCrossSection.Read(em, chain[i]), bores, runs, before, pieces[i].Length);
                if (layout != null) into[chain[i]] = layout;
                before += pieces[i].Length;
            }
        }

        /// <summary>
        /// The segment the decks go on into past one end: the only other road at the node there, a two-deck tunnel
        /// running the same way. None at a mouth, or where a road joins; the carriageways are side by side there.
        /// </summary>
        static Entity Next(EntityManager em, Entity segment, bool back, Dictionary<Entity, TunnelSection> decked)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            Entity node = back ? s.Start : s.End;
            if (!em.HasBuffer<NodeSegment>(node)) return Entity.Null;
            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (arms.Length != 2) return Entity.Null;
            Entity other = arms[0].Segment == segment ? arms[1].Segment : arms[0].Segment;
            if (other == segment || !decked.TryGetValue(other, out TunnelSection there) || math.abs(there.DeckRise - decked[segment].DeckRise) > 0.01f) return Entity.Null;
            RoadSegment o = em.GetComponentData<RoadSegment>(other);
            return (back ? o.End : o.Start) == node ? other : Entity.Null;
        }

        /// <summary>Whether a built segment is a tunnel with one carriageway over the other, with its bores.</summary>
        public static bool HasTwoDecks(EntityManager em, Entity segment, out TunnelSection bores)
        {
            bores = default;
            if (!IsStretch(em, segment)) return false;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            if (how.Form != TunnelForm.DoubleDeck) return false;
            bores = SectionOf(SegmentCrossSection.Read(em, segment), how.Method, how.Layout, 0f, DigClass.Soil, how.Form, rule: how.Dug.Rule);   // as dug (#1744)
            return bores.Decks > 1;
        }

        /// <summary>The tallest vehicle a tunnel lets in, metres; 0 for no limit. <see cref="TunnelDecks.HeightLine"/> says it.</summary>
        public static float HeightLimitOf(EntityManager em, Entity segment) => HasTwoDecks(em, segment, out TunnelSection bores) ? bores.HeightLimit : 0f;

        /// <summary>Why no road may join a segment along its way: its carriageways lie one over the other. Null when it may.</summary>
        public static string DeckSplitRefusal(EntityManager em, Entity segment) =>
            segment != Entity.Null && HasTwoDecks(em, segment, out _) ? TunnelDecks.NoJunction : null;

        /// <summary>Why no road may join at a node: a two-deck tunnel goes on through it. Null when it may, as at the mouths.</summary>
        public static string DeckNodeRefusal(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<NodeSegment>(node)) return null;
            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            int decked = 0;
            for (int i = 0; i < arms.Length; i++)
            {
                if (HasTwoDecks(em, arms[i].Segment, out _)) decked++;
            }

            return decked > 1 ? TunnelDecks.NoJunction : null;
        }

        /// <summary>
        /// The room a two-deck tunnel takes by its mouths, where the carriageways are still side by side (#1679): the
        /// envelopes of the pieces of <paramref name="profile"/> there go into <paramref name="into"/> (null: none are
        /// wanted), over the tunnel's own; <paramref name="rule"/>: the rules a built one was dug by. Returns the metres of tunnel of the usual width that dig as much ground more.
        /// </summary>
        static float WideMouths(UndergroundOwner owner, float3[] profile, int first, int last, CrossSection road, in TunnelSection bores,
            bool opensAtStart, bool opensAtEnd, List<UndergroundVolume> into, TunnelDugRule rule = TunnelDugRule.Today)
        {
            if (bores.Decks < 2 || !opensAtStart && !opensAtEnd || !TunnelDecks.TryCarriageways(road, out Carriageways c)) return 0f;
            var pieces = new List<(float Length, float Grade)>();
            for (int k = first + 1; k <= last; k++)
            {
                float metres = math.distance(profile[k - 1].xz, profile[k].xz);
                if (metres > 0.01f) pieces.Add((metres, (profile[k].y - profile[k - 1].y) / metres));
            }

            TunnelRules rules = TunnelRules.Current;
            DeckRuns runs = TunnelDecks.Runs(pieces, bores.DeckRise, c, TunnelDecks.SpeedKmh(road, rules.DoubleDeckSpeedLimitKmh), GradesOf(road, rule));
            float left = math.min(road.LaneEdges(c.LowerFirst).x, road.LaneEdges(c.UpperFirst).x), right = math.max(road.LaneEdges(c.LowerLast).y, road.LaneEdges(c.UpperLast).y);
            float wide = right - left + 2f * bores.Lining, usual = bores.TotalWidth, middle = (left + right) * 0.5f;
            if (wide <= usual) return 0f;
            float start = opensAtStart ? runs.RiseStart + runs.Move : 0f, end = opensAtEnd ? runs.RiseEnd + runs.Move : 0f, along = 0f;
            for (int k = first + 1; k <= last && into != null; k++)
            {
                float3 a = profile[k - 1], b = profile[k];
                float metres = math.distance(a.xz, b.xz);
                bool near = along < start || along + metres > runs.Length - end;
                along += metres;
                if (!near || metres <= 0.01f) continue;
                float2 way = (b.xz - a.xz) / metres;
                float2 o = new float2(way.y, -way.x) * middle;
                into.Add(new UndergroundVolume(owner, new Vector3(a.x + o.x, a.y + bores.CentreAbove, a.z + o.y), new Vector3(b.x + o.x, b.y + bores.CentreAbove, b.z + o.y),
                    wide * 0.5f, bores.OuterHeight * 0.5f));
            }

            // Moving across, it narrows evenly to the usual width.
            float full = (opensAtStart ? runs.RiseStart + 0.5f * runs.Move : 0f) + (opensAtEnd ? runs.RiseEnd + 0.5f * runs.Move : 0f);
            return math.min(full, runs.Length) * (wide / usual - 1f);
        }

        /// <summary>The lengths and grades of a route, piece by piece.</summary>
        static List<(float Length, float Grade)> Pieces(List<Vector3> route)
        {
            var pieces = new List<(float, float)>();
            for (int i = 1; i < route.Count; i++)
            {
                float length = new Vector2(route[i].X - route[i - 1].X, route[i].Z - route[i - 1].Z).Length();
                if (length > 0.01f) pieces.Add((length, (route[i].Y - route[i - 1].Y) / length));
            }

            return pieces;
        }
    }
}
