using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A drawn street stop's drawing kept as the stop is removed (#1552), so the undo of an area bulldoze puts it back as it
    /// was: its stretch, layout, kerb and boarding as the save writes them (<see cref="StreetStopSaveSection"/>), and what was
    /// set at the crossing that went with it (#1402).
    /// </summary>
    public static class StreetStopDrawings
    {
        /// <summary>How near the road must pass to where it did for the stop to be on it still, m.</summary>
        const float Reach = 0.5f;

        static readonly SaveSection s_Stops = new StreetStopSaveSection(), s_Junctions = new JunctionSaveSection(), s_Paint = new RoadPaintSaveSection();

        /// <summary>The drawing of <paramref name="stop"/>, about to be removed; null for a stop that has none.</summary>
        public static byte[] Write(EntityManager em, Entity stop)
        {
            if (!TransportEditor.IsDrawnStreetStop(em, stop)) return null;
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            Bezier3 curve = em.GetComponentData<RoadSegment>(s.Segment).Curve;
            var arc = new ArcLength(curve);
            CrossSection section = SegmentCrossSection.Read(em, s.Segment);
            Entity node = em.HasComponent<StreetStopIsland>(stop) ? em.GetComponentData<StreetStopIsland>(stop).Node : Entity.Null;
            if (node != Entity.Null && (!em.Exists(node) || !em.HasComponent<RoadNode>(node))) node = Entity.Null;

            using var stream = new MemoryStream();
            using var to = new BinaryWriter(stream);
            to.Write(PersistentIds.Of(em, stop));
            to.Write(PersistentIds.Of(em, s.Segment));
            Put(to, curve.Position(arc.TAt(s.From)));
            Put(to, curve.Position(arc.TAt(s.To)));
            to.Write(section.Lanes.Count);
            to.Write(section.HalfWidth);
            to.Write(em.GetComponentData<TransportFacility>(stop).CostCents);
            NetworkBuilt.Write(to, em, stop);
            Put(to, PieceSave.Write(em, s_Stops, new[] { stop }));
            to.Write(PersistentIds.Of(em, node));
            if (node != Entity.Null)
            {
                Put(to, PieceSave.Write(em, s_Junctions, new[] { node }));
                Put(to, PieceSave.Write(em, s_Paint, new[] { node }));   // how far back its stop lines lie (#1406)
            }

            to.Flush();
            return stream.ToArray();
        }

        /// <summary>
        /// Puts the stop back as it was drawn, of type <paramref name="type"/> where it stood, with its price and the day it was
        /// built. Null when its road is not there any more as it was, or another stop has been drawn in its place: then it
        /// can only come back as an ordinary stop.
        /// </summary>
        public static Entity PutBack(EntityManager em, byte[] data, string type, float3 position, float yaw)
        {
            using var stream = new MemoryStream(data);
            using var from = new BinaryReader(stream);
            ulong id = from.ReadUInt64(), segmentId = from.ReadUInt64();
            float3 a = Get(from), b = Get(from);
            int lanes = from.ReadInt32();
            float halfWidth = from.ReadSingle();
            long cost = from.ReadInt64();

            Dictionary<ulong, Entity> known = PieceSave.Known(em);
            known.TryGetValue(segmentId, out Entity segment);
            if (!Holds(em, segment, a, b, lanes, halfWidth, out float start, out float end))
            {
                segment = RoadNetworkEditor.FindSegment(em, (a + b) * 0.5f, halfWidth, out _);   // split or laid again since
                if (!Holds(em, segment, a, b, lanes, halfWidth, out start, out end)) return Entity.Null;
            }

            known[segmentId] = segment;
            Entity stop = em.CreateEntity(typeof(TransportFacility));
            if (id != 0 && !known.ContainsKey(id)) em.AddComponentData(stop, new PersistentId { Value = id });
            else PersistentIds.Assign(em, stop);
            known[id] = stop;
            em.SetComponentData(stop, new TransportFacility { Type = new FixedString64Bytes(type), Position = position, Yaw = yaw, CostCents = cost });
            NetworkBuilt.Read(from, em, stop);
            PieceSave.Read(em, s_Stops, Bytes(from), known);
            if (!em.HasComponent<StreetStop>(stop) || Clashes(em, stop, segment, start, end))
            {
                em.DestroyEntity(stop);
                return Entity.Null;
            }

            StreetStop s = em.GetComponentData<StreetStop>(stop);
            s.Segment = segment;
            s.From = start;
            s.To = end;
            em.SetComponentData(stop, s);

            // Its crossing, while the node is still the plain one removing the stop left: a junction made there since is the player's.
            if (from.ReadUInt64() is ulong nodeId && nodeId != 0)
            {
                byte[] settings = Bytes(from), paint = Bytes(from);
                if (known.TryGetValue(nodeId, out Entity node) && em.HasComponent<RoadNode>(node) && em.GetBuffer<NodeSegment>(node, true).Length == 2 &&
                    !JunctionEditor.Get(em, node).Override && !HasArms(em, node))
                {
                    PieceSave.Read(em, s_Junctions, settings, known);
                    PieceSave.Read(em, s_Paint, paint, known);
                    RoadNetworkEditor.Touch(em, node);
                }
            }

            TransportEditor.Bump(em);
            return stop;
        }

        static bool HasArms(EntityManager em, Entity node) => em.HasBuffer<JunctionArmSetting>(node) && em.GetBuffer<JunctionArmSetting>(node, true).Length > 0;

        /// <summary>Whether a road still runs from <paramref name="a"/> to <paramref name="b"/> the same way and as wide; where that is along it.</summary>
        static bool Holds(EntityManager em, Entity segment, float3 a, float3 b, int lanes, float halfWidth, out float start, out float end)
        {
            start = end = 0f;
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section.Lanes.Count != lanes || math.abs(section.HalfWidth - halfWidth) > 0.01f) return false;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            float ta = curve.ClosestT(a), tb = curve.ClosestT(b);
            if (math.distance(curve.Position(ta), a) > Reach || math.distance(curve.Position(tb), b) > Reach) return false;
            var arc = new ArcLength(curve);
            start = arc.DistanceAt(ta);
            end = arc.DistanceAt(tb);
            return end - start > 1f;
        }

        /// <summary>Whether a stop drawn on the road since stands in this one's place.</summary>
        static bool Clashes(EntityManager em, Entity stop, Entity segment, float start, float end)
        {
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            foreach (Entity e in TransportEditor.StreetStopsOn(em, segment))
            {
                if (e == stop) continue;
                StreetStop other = em.GetComponentData<StreetStop>(e);
                if (other.From >= end || other.To <= start) continue;
                bool bothKerbs = s.Layout == StreetStopLayout.Kerbside && other.Layout == StreetStopLayout.Kerbside;
                if (bothKerbs ? s.Side == other.Side : math.abs(s.Across - other.Across) < (s.PlatformWidth + other.PlatformWidth) * 0.5f + 0.5f) return true;
            }

            return false;
        }

        static void Put(BinaryWriter to, float3 p)
        {
            to.Write(p.x);
            to.Write(p.y);
            to.Write(p.z);
        }

        static void Put(BinaryWriter to, byte[] data)
        {
            to.Write(data.Length);
            to.Write(data);
        }

        static float3 Get(BinaryReader from) => new float3(from.ReadSingle(), from.ReadSingle(), from.ReadSingle());

        static byte[] Bytes(BinaryReader from) => from.ReadBytes(from.ReadInt32());
    }
}
