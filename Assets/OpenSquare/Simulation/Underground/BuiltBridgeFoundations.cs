using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The foundations of the bridges and viaducts built with the road and rail tools, for the underground index
    /// (issue #1686): one box under every pier, tower, anchorage and abutment, from the spans kept on the segments
    /// (<see cref="RoadBridgeSpan"/>), sized by <see cref="BridgeFoundations"/>, as deep as the ground under
    /// each asks for (<see cref="MapGeology"/>, #1716). Asked of new works below ground only: a
    /// bridge is not refused over a tunnel that is there, and nothing built is taken away. Who may pierce what placed
    /// assets keep (<see cref="PlacedUnderground"/>) may pierce these. A landmark's deck has the landmark's own
    /// (<see cref="AssetUnderground"/>). Derived from the network; never saved.
    /// </summary>
    public static class BuiltBridgeFoundations
    {
        static readonly List<UndergroundVolume> s_All = new List<UndergroundVolume>();
        static (ulong world, uint roads, TerrainMap map, uint ground, GeologyModel geology, uint soil) s_AllKey;

        // Scratch, for one segment at a time.
        static readonly List<BridgeSpan> s_Spans = new List<BridgeSpan>();
        static readonly List<BridgeFooting> s_Footings = new List<BridgeFooting>();
        static readonly List<BridgeStand> s_Stands = new List<BridgeStand>();

        /// <summary>What a structure carries besides its own deck (#34): how far its decks side by side reach to the left and right of its middle, and whether any has rails or is on another level.</summary>
        struct Carries
        {
            public float Left, Right;
            public bool Rail;
        }

        /// <summary>
        /// The index's source: every built bridge's foundations, by the segment's persistent id and along it. The whole
        /// city's are kept until a road or the ground changes; near a window (<see cref="UndergroundIndex.CollectNear"/>)
        /// only the segments there are looked at.
        /// </summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            if (PlacedUnderground.Unlisted)
            {
                return;
            }

            List<Entity> near = UndergroundIndex.WindowSegments(em);
            if (near != null)
            {
                Add(em, near, into);
                return;
            }

            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            (ulong, uint roads, TerrainMap, uint, GeologyModel, uint) key = (em.World != null ? em.World.SequenceNumber : 0ul, RoadNetworkEditor.GetVersion(em), map, map?.DeltaRevision ?? 0u,
                MapGeology.Current, map != null ? GeologyLayer.Revision(map) : 0u);
            if (key.roads == 0 || !key.Equals(s_AllKey))
            {
                s_AllKey = key;
                s_All.Clear();
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBridgeSpan>());
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                Add(em, UndergroundIndex.InOrder(em, entities), s_All);
            }

            into.AddRange(s_All);
        }

        static void Add(EntityManager em, List<Entity> segments, List<UndergroundVolume> into)
        {
            Dictionary<Entity, Carries> carried = null;
            foreach (Entity e in segments)
            {
                if (!em.HasBuffer<RoadBridgeSpan>(e) || em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true).Length == 0) continue;
                carried ??= Carried(em);
                Add(em, e, carried, into);
            }
        }

        /// <summary>The decks other segments' structures carry, by the segment that carries them (looked up, never walked).</summary>
        static Dictionary<Entity, Carries> Carried(EntityManager em)
        {
            var by = new Dictionary<Entity, Carries>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (!RoadNetworkEditor.IsCarriedDeck(em, e, out SharedStructure share)) continue;
                by.TryGetValue(share.Host, out Carries c);
                if (share.Level == StructureLevel.Beside)
                {
                    float half = SegmentCrossSection.HalfWidth(em, e);
                    c.Left = math.min(c.Left, share.Offset - half);
                    c.Right = math.max(c.Right, share.Offset + half);
                    c.Rail |= HasRails(em, e);
                }
                else
                {
                    c.Rail = true;
                }

                by[share.Host] = c;
            }

            return by;
        }

        /// <summary>Whether trains or trams run on a segment.</summary>
        static bool HasRails(EntityManager em, Entity segment)
        {
            CrossSection section = SegmentCrossSection.Read(em, segment);
            return section.Network != TrackNetwork.Road || RoadSupplements.HasTramLines(section);
        }

        /// <summary>What a support stands on that holds something up at <paramref name="p"/>, over the ground or the bed at height <paramref name="bed"/>.</summary>
        internal static BridgeStand Stand(float3 p, float bed) =>
            new BridgeStand(p.y - bed, MapSession.HasMap && MapSession.Current.IsWater(p.xz), MapGeology.Current?.ColumnAt(p.x, p.z));

        /// <summary>The foundations of one segment's bridges, added in order along it.</summary>
        static void Add(EntityManager em, Entity segment, Dictionary<Entity, Carries> carried, List<UndergroundVolume> into)
        {
            // A deck another structure carries stands on that one's foundations.
            if (RoadNetworkEditor.IsLandmarkDeck(em, segment) || RoadNetworkEditor.IsCarriedDeck(em, segment, out _)) return;

            var path = new BridgePath(RoadGrading.CurveProfile(em.GetComponentData<RoadSegment>(segment).Curve));
            s_Spans.Clear();
            foreach (RoadBridgeSpan s in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true))
            {
                s_Spans.Add(s.Along(path.AlongAt(s.T0), path.AlongAt(s.T1)));
            }

            s_Footings.Clear();
            s_Stands.Clear();
            float half = KeptBridges.DeckHalf(em, segment, SegmentCrossSection.HalfWidth(em, segment));
            BridgeFoundations.Footings(s_Spans, s_Footings, 2f * half);
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            for (int i = 0; i < s_Footings.Count; i++)
            {
                float3 p = path.PositionAt(s_Footings[i].Along);
                float bed = map != null ? MapSession.GroundHeight(p.x, p.z) : 0f;
                s_Stands.Add(Stand(p, bed));

                // The end of a run of spans in the air is a pier, as it is drawn (#164).
                if (ViaductRamps.Aloft(p.y, bed, BridgeRules.Current)) s_Footings[i] = s_Footings[i].InTheAir();
            }

            carried.TryGetValue(segment, out Carries with);
            float left = math.min(-half, with.Left), right = math.max(half, with.Right);
            bool rail = with.Rail || HasRails(em, segment);
            long id = UndergroundIndex.OwnerId(em, segment);
            Func<double, double, double> ground = map != null ? (x, z) => MapSession.GroundHeight((float)x, (float)z) : (Func<double, double, double>)null;
            List<PlacedPier> placed = RoadNetworkEditor.PlacedOf(em, segment, path);
            float length = path.Length;
            for (int i = 0; i < s_Footings.Count; i++)
            {
                BridgeFooting f = s_Footings[i];
                if (map != null && BridgePontoon.Floats(s_Spans, f.Along, 2f * half, map.LowWaterDepthAt(path.PositionAt(f.Along).xz))) continue; // a pontoon floats there (#1765)
                if (f.Support == BridgeSupport.Pier)
                {
                    // Pieces of one bridge that meet in the air share a pier, and one of them has it (#1765).
                    if ((f.Along < 0.01f && !BridgeSupports.OwnsEnd(em, segment, atStart: true)) || (f.Along > length - 0.01f && !BridgeSupports.OwnsEnd(em, segment, atStart: false))) continue;
                    int at = placed.FindIndex(x => math.abs(x.Along - f.Along) < 0.05f);
                    if (at >= 0)
                    {
                        // One foundation under each leg, no wider than the pier that would have stood there.
                        PlacedPier legs = placed[at];
                        BridgeFoundationSize under = BridgeFoundations.Size(s_Footings, s_Stands, i, right - left, rail);
                        float across = math.min(under.Across, math.max(2f * PlacedPier.HalfAcross, under.Along));
                        AddLeg(id, path, f.Along, legs.Left, new BridgeFoundationSize(across, under.Along, under.Depth), ground, into);
                        if (legs.Form == PierForm.Portal) AddLeg(id, path, f.Along, legs.Right, new BridgeFoundationSize(across, under.Along, under.Depth), ground, into);
                        continue;
                    }
                }

                BridgeFoundationSize size = BridgeFoundations.Size(s_Footings, s_Stands, i, right - left, rail);
                if (f.Support == BridgeSupport.Pier && BridgePiers.SpansAt(s_Spans, f.Along, out BridgeSpan span, out BridgeSpan other))
                {
                    // As large as the feet of the pier's form (#1765).
                    size = BridgePiers.Foundation(BridgePiers.Between(span, other, half, s_Stands[i].Height, BridgeRules.Current, out PierBrief brief, BridgePiers.TowerAt(s_Spans, f.Along)), brief, size);
                }

                float3 along = path.DirectionAt(f.Along);
                float3 p = path.PositionAt(f.Along) + Bezier3.RightOf(along) * ((left + right) * 0.5f);
                if (f.Support == BridgeSupport.Anchorage)
                {
                    // Its near end is where the cables come down, and it runs away from the bridge.
                    p += along * (size.Along * (f.Starts ? -0.5f : 0.5f));
                }

                into.Add(BridgeUnderground.Volume(id, p.x, p.z, new Vector2(along.x, along.z), size, ground));
            }
        }

        /// <summary>
        /// The foundations of a bridge that carries a funicular or a monorail (#1765), for one run of its spans along
        /// <paramref name="path"/>. With <paramref name="ownEnds"/> the piers at its two ends are the line's own, and listed with it.
        /// </summary>
        internal static void AddLine(long id, BridgePath path, IReadOnlyList<BridgeSpan> spans, float half, bool ownEnds, List<UndergroundVolume> into)
        {
            var footings = new List<BridgeFooting>();
            var stands = new List<BridgeStand>();
            BridgeFoundations.Footings(spans, footings, 2f * half);
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            Func<double, double, double> ground = map != null ? (x, z) => MapSession.GroundHeight((float)x, (float)z) : (Func<double, double, double>)null;
            for (int i = 0; i < footings.Count; i++)
            {
                float3 p = path.PositionAt(footings[i].Along);
                float bed = map != null ? MapSession.GroundHeight(p.x, p.z) : 0f;
                stands.Add(Stand(p, bed));
                if (ViaductRamps.Aloft(p.y, bed, BridgeRules.Current)) footings[i] = footings[i].InTheAir();
            }

            for (int i = 0; i < footings.Count; i++)
            {
                BridgeFooting f = footings[i];
                bool end = f.Along < spans[0].From + 0.05f || f.Along > spans[spans.Count - 1].To - 0.05f;
                if (ownEnds && end && f.Support != BridgeSupport.Anchorage) continue;
                BridgeFoundationSize size = BridgeFoundations.Size(footings, stands, i, 2f * half, rail: true);
                if (f.Support == BridgeSupport.Pier && BridgePiers.SpansAt(spans, f.Along, out BridgeSpan span, out BridgeSpan other))
                {
                    size = BridgePiers.Foundation(BridgePiers.Between(span, other, half, stands[i].Height, BridgeRules.Current, out PierBrief brief, BridgePiers.TowerAt(spans, f.Along)), brief, size);
                }

                float3 along = path.DirectionAt(f.Along), p = path.PositionAt(f.Along);
                if (f.Support == BridgeSupport.Anchorage) p += along * (size.Along * (f.Starts ? -0.5f : 0.5f));
                into.Add(BridgeUnderground.Volume(id, p.x, p.z, new Vector2(along.x, along.z), size, ground));
            }
        }

        /// <summary>The foundation of one leg of a pier placed for the street below it (#1765), <paramref name="offset"/> metres right of the deck's middle.</summary>
        static void AddLeg(long id, BridgePath path, float along, float offset, in BridgeFoundationSize size, Func<double, double, double> ground, List<UndergroundVolume> into)
        {
            float3 dir = path.DirectionAt(along), p = path.PositionAt(along) + Bezier3.RightOf(dir) * offset;
            into.Add(BridgeUnderground.Volume(id, p.x, p.z, new Vector2(dir.x, dir.z), size, ground));
        }

        /// <summary>
        /// Takes out of <paramref name="underground"/> the bridge foundations that are not in the way of a new road or
        /// railway's tunnels: where it joins a bridge's end, that end's (its portal is built with the abutment), and for a
        /// railway those over a station box, whose own tracks run through it.
        /// </summary>
        public static void LeaveOut(EntityManager em, List<UndergroundVolume> underground, Entity startNode, float3 start, Entity endNode, float3 end, bool railway)
        {
            if (!underground.Exists(v => AssetUnderground.IsBridge(v.Owner))) return;
            LeaveOutAt(em, underground, startNode, start);
            LeaveOutAt(em, underground, endNode, end);
            if (!railway) return;

            List<UndergroundVolume> boxes = underground.FindAll(v => v.Kind == UndergroundKind.Station && v.Owner.Detail == UndergroundStations.BoxDetail);
            if (boxes.Count == 0) return;
            List<UndergroundVolume> foundations = underground.FindAll(v => AssetUnderground.IsBridge(v.Owner));
            var over = new HashSet<int>();
            foreach (Clash c in ClashCheck.Find(boxes, foundations)) over.Add(c.Index);
            int next = 0; // counts the bridge foundations, in the list's order
            underground.RemoveAll(v => AssetUnderground.IsBridge(v.Owner) && over.Contains(next++));
        }

        static void LeaveOutAt(EntityManager em, List<UndergroundVolume> underground, Entity node, float3 at)
        {
            if (node == Entity.Null || !em.HasBuffer<NodeSegment>(node)) return;
            var built = new HashSet<long>();
            var placed = new HashSet<long>();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!em.Exists(s.Segment)) continue;
                if (em.HasComponent<LandmarkDeck>(s.Segment))
                {
                    placed.Add(em.GetComponentData<LandmarkDeck>(s.Segment).AssetId);
                    continue;
                }

                built.Add(UndergroundIndex.OwnerId(em, s.Segment));
                if (RoadNetworkEditor.IsCarriedDeck(em, s.Segment, out SharedStructure share)) built.Add(UndergroundIndex.OwnerId(em, share.Host));
            }

            underground.RemoveAll(v => (BridgeUnderground.IsBuilt(v.Owner) ? built : placed).Contains(v.Owner.Id) && BridgeUnderground.MeetsAt(v, at.x, at.z));
        }
    }
}
