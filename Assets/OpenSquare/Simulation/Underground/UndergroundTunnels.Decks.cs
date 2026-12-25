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
            DeckRuns runs = TunnelDecks.Runs(pieces, bores.DeckRise, lanes, TunnelDecks.SpeedKmh(road, TunnelRules.Current.DoubleDeckSpeedLimitKmh), TunnelRules.Current.RoadMaxGrade);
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
            bores = SectionOf(SegmentCrossSection.Read(em, segment), how.Method, how.Layout, 0f, DigClass.Soil, how.Form);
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
