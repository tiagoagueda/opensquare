using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Segments taken up and laid again exactly as they were (#1580, the undo of an area bulldoze that took platforms with
    /// their track): written as the save writes them (<see cref="PieceSave"/>), so their curves, cross-sections, bridges,
    /// tunnels, works, signs and persistent ids come back, on the ground they left.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>What a segment laid again must keep above or below another that crosses it, m: less, and something was built in its way.</summary>
        const float LayAgainClearance = 3f;

        /// <summary>How near a node must be to where the old one stood to be the same end, m.</summary>
        const float LayAgainReach = 0.1f;

        /// <summary>The track cannot be laid again: a road or track was built where it lay (#1580).</summary>
        public static readonly string BuiltInTheWay = Translations.Mark("Something was built where the track lay.");

        /// <summary>A piece of road or track taken up: what of it no save section keeps apart (its ends, its name, its walls, its freight role).</summary>
        public struct TakenSegment
        {
            public ulong Id, Start, End;
            public float3 StartAt, EndAt;
            public Bezier3 Curve;
            public string Name;
            public uint Street;
            public bool Walled;
            public Core.Freight.FreightTrackRole Role;

            /// <summary>How it lay, for the guard of the goods terminals built since (#1646): its mode, whether it is a road, the metres it takes to each side and half its width.</summary>
            public RoadVerticalMode Vertical;
            public bool Road;
            public float Takes, HalfWidth;

            /// <summary>The sides traffic kept to on it (#1729).</summary>
            public Core.Setup.TrafficSides Sides;
        }

        static readonly SaveSection[] s_LayAgain =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new TunnelSaveSection(), new RoadWorksSaveSection(), new ModalFilterSaveSection(), new LaneControlSaveSection(),
            new SharedStructureSaveSection(), new PathTunnelHoursSaveSection(), new Transport.InfrastructureOwnersSaveSection(),
        };

        /// <summary>Writes <paramref name="segments"/>, still built, for <see cref="LayAgain"/>.</summary>
        public static void WriteTaken(EntityManager em, IReadOnlyList<Entity> segments, System.IO.BinaryWriter to)
        {
            to.Write(segments.Count);
            foreach (Entity e in segments)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                to.Write(PersistentIds.Of(em, e));
                to.Write(PersistentIds.Of(em, s.Start));
                to.Write(PersistentIds.Of(em, s.End));
                Put(to, Position(em, s.Start));
                Put(to, Position(em, s.End));
                Put(to, s.Curve.A);
                Put(to, s.Curve.B);
                Put(to, s.Curve.C);
                Put(to, s.Curve.D);
                to.Write(StreetNameEditor.Get(em, e) ?? string.Empty);
                to.Write(StreetEditor.StreetOf(em, e));
                to.Write(IsWalled(em, e));
                to.Write((byte)Freight.FreightQueries.RoleOf(em, e));   // #1363; the terminals' own section numbers them too
                CrossSection section = SegmentCrossSection.Read(em, e);
                to.Write((byte)s.Vertical);
                to.Write(section.Network == TrackNetwork.Road);
                to.Write(Freight.FreightQueries.RoomOf(section, section.HalfWidth));
                to.Write(section.HalfWidth);
                to.Write(SegmentSidesSaveSection.Pack(SegmentSides.Of(em, e)));
            }

            Freight.FreightStood.Write(em, segments, to);

            // The decks these carry too: they name their structure's segment again.
            var sharing = new HashSet<Entity>(segments);
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>()))
            using (Unity.Collections.NativeArray<Entity> decks = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (Entity deck in decks)
                {
                    if (sharing.Contains(em.GetComponentData<SharedStructure>(deck).Host)) sharing.Add(deck);
                }
            }

            // The nodes only these meet at go with them, and what the player set there (its switches' size).
            var ends = new HashSet<Entity>(segments);
            foreach (Entity e in segments)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                foreach (Entity node in new[] { s.Start, s.End })
                {
                    if (node != Entity.Null && em.HasBuffer<NodeSegment>(node) && OnlyOf(em, node, segments)) ends.Add(node);
                }
            }

            foreach (SaveSection section in s_LayAgain)
            {
                byte[] data = PieceSave.Write(em, section, section is SharedStructureSaveSection ? sharing : section is JunctionSaveSection ? ends : (IEnumerable<Entity>)segments);
                to.Write(data.Length);
                to.Write(data);
            }
        }

        /// <summary>
        /// Lays again what <see cref="WriteTaken"/> wrote: each segment with its old ids, joining the nodes it met that are
        /// still there (or a node standing where one was). A segment that is still there is left alone. Null when done, else
        /// why nothing was (marked for translation); <paramref name="laid"/> gets each segment written, in order, null for
        /// one that was not laid.
        /// </summary>
        public static string LayAgain(EntityManager em, System.IO.BinaryReader from, List<Entity> laid)
        {
            var taken = new List<TakenSegment>();
            int count = from.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                taken.Add(new TakenSegment
                {
                    Id = from.ReadUInt64(),
                    Start = from.ReadUInt64(),
                    End = from.ReadUInt64(),
                    StartAt = Get(from),
                    EndAt = Get(from),
                    Curve = new Bezier3(Get(from), Get(from), Get(from), Get(from)),
                    Name = from.ReadString(),
                    Street = from.ReadUInt32(),
                    Walled = from.ReadBoolean(),
                    Role = (Core.Freight.FreightTrackRole)from.ReadByte(),
                    Vertical = (RoadVerticalMode)from.ReadByte(),
                    Road = from.ReadBoolean(),
                    Takes = from.ReadSingle(),
                    HalfWidth = from.ReadSingle(),
                    Sides = SegmentSidesSaveSection.Unpack(from.ReadByte()),
                });
            }

            Freight.FreightStood stood = Freight.FreightStood.Read(from);

            var data = new byte[s_LayAgain.Length][];
            for (int k = 0; k < data.Length; k++) data[k] = from.ReadBytes(from.ReadInt32());

            Dictionary<ulong, Entity> known = PieceSave.Known(em);
            var nodes = new Dictionary<ulong, Entity>();   // the ends found; what is missing is made once all of it fits
            foreach (TakenSegment t in taken)
            {
                if (known.ContainsKey(t.Id)) continue;
                Entity a = EndOf(em, known, t.Start, t.StartAt), b = EndOf(em, known, t.End, t.EndAt);
                if (a != Entity.Null) nodes[t.Start] = a;
                if (b != Entity.Null) nodes[t.End] = b;
                if (a != Entity.Null && b != Entity.Null && SegmentBetween(em, a, b) != Entity.Null) return BuiltInTheWay;
                if (LiesOnAnother(em, t.Curve)) return BuiltInTheWay;
                foreach (var crossing in CollectCrossings(em, t.Curve, t.Curve.Length(), a, b))
                {
                    float other = RoadHeight(em, crossing.segment, em.GetComponentData<RoadSegment>(crossing.segment), crossing.tOnSegment);
                    if (math.abs(t.Curve.Position(crossing.tOnRoad).y - other) < LayAgainClearance) return BuiltInTheWay;
                }

                // Nor through a goods terminal built there since, as any track laid (#1646).
                bool separate = t.Vertical.Elevates() || t.Vertical.Tunnels();
                if ((Freight.FreightGuard.CrossingRefusal(em, t.Curve, t.Curve.A.y, t.Curve.D.y, separate, t.Road, t.Takes, t.HalfWidth, stood) ??
                     (t.Road ? Freight.FreightZones.RoadAgainRefusal(em, t.Curve, t.Curve.A.y, t.Curve.D.y, separate, t.HalfWidth, stood) : null) ??
                     AirportRefusal(em, t.Curve, t.HalfWidth, separate)) is string goods) return goods;   // nor over an airport's ground (#1703)
            }

            var touched = new HashSet<Entity>();
            var fresh = new HashSet<ulong>();   // the nodes made again
            var made = new Dictionary<ulong, Entity>();
            foreach (TakenSegment t in taken)
            {
                if (known.ContainsKey(t.Id))
                {
                    laid.Add(Entity.Null);
                    continue;
                }

                foreach ((ulong id, float3 at) in new[] { (t.Start, t.StartAt), (t.End, t.EndAt) })
                {
                    if (!nodes.ContainsKey(id))
                    {
                        nodes[id] = NodeAgain(em, id, at);
                        fresh.Add(id);
                    }

                    known[id] = nodes[id];
                    touched.Add(nodes[id]);
                }

                Entity segment = em.CreateEntity(typeof(PersistentId));
                em.SetComponentData(segment, new PersistentId { Value = t.Id });
                made[t.Id] = segment;
                laid.Add(segment);
            }

            if (made.Count == 0) return null;
            var mine = new Dictionary<ulong, Entity>(nodes);
            foreach (KeyValuePair<ulong, Entity> m in made)
            {
                mine[m.Key] = m.Value;
                known[m.Key] = m.Value;
            }

            // What is written of a segment that still stands, or of a node that does, goes to a stand-in and away with it.
            Entity standIn = em.CreateEntity();
            foreach (TakenSegment t in taken)
            {
                if (!made.ContainsKey(t.Id)) mine[t.Id] = standIn;
            }

            var settled = new Dictionary<ulong, Entity>(mine);
            foreach (TakenSegment t in taken)
            {
                if (!fresh.Contains(t.Start)) settled[t.Start] = standIn;
                if (!fresh.Contains(t.End)) settled[t.End] = standIn;
            }

            for (int k = 0; k < s_LayAgain.Length; k++)
            {
                // Only what was made now is written on; a deck and its structure's segment may still stand.
                long[] tunnelBook = s_LayAgain[k] is TunnelSaveSection ? TunnelBook() : null;
                PieceSave.Read(em, s_LayAgain[k], data[k], s_LayAgain[k] is SharedStructureSaveSection ? known : s_LayAgain[k] is JunctionSaveSection ? settled : mine);
                if (tunnelBook != null) SetTunnelBook(tunnelBook);
            }

            em.DestroyEntity(standIn);
            foreach (TakenSegment t in taken)
            {
                if (!made.TryGetValue(t.Id, out Entity segment)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                em.GetBuffer<NodeSegment>(s.Start).Add(new NodeSegment { Segment = segment });
                em.GetBuffer<NodeSegment>(s.End).Add(new NodeSegment { Segment = segment });
                if (Indexed(em)) IndexSegment(segment, s.Curve);
                StreetNameEditor.Carry(em, t.Name.Length > 0 ? t.Name : null, t.Street, segment);
                if (t.Walled) WallsAgain(em, segment);
                SegmentSides.Set(em, segment, t.Sides);
                if (t.Role == Core.Freight.FreightTrackRole.None) continue;
                Freight.FreightEditor.PutRole(em, segment, t.Role);
                Freight.FreightQueries.Changed();
            }

            Commit(em, touched);
            return null;
        }

        /// <summary>Whether a road or track runs along this line at its level: laid over it, it crosses it nowhere.</summary>
        static bool LiesOnAnother(EntityManager em, in Bezier3 curve)
        {
            float4 box = curve.BoundsXZ();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using Unity.Collections.NativeArray<Entity> all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float4 b = s.Curve.BoundsXZ();
                if (b.x > box.z + 1f || b.z < box.x - 1f || b.y > box.w + 1f || b.w < box.y - 1f) continue;
                for (int k = 1; k <= 3; k++)
                {
                    float3 p = curve.Position(k * 0.25f);
                    float t = s.Curve.ClosestT(p);
                    if (math.distance(s.Curve.Position(t).xz, p.xz) < 1f && math.abs(RoadHeight(em, e, s, t) - p.y) < LayAgainClearance) return true;
                }
            }

            return false;
        }

        /// <summary>Whether nothing but <paramref name="segments"/> meets at <paramref name="node"/>.</summary>
        static bool OnlyOf(EntityManager em, Entity node, IReadOnlyList<Entity> segments)
        {
            foreach (NodeSegment met in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                bool among = false;
                for (int i = 0; i < segments.Count && !among; i++) among = segments[i] == met.Segment;
                if (!among) return false;
            }

            return true;
        }

        /// <summary>The node a segment laid again ends at: the old one, or one standing where it was; null when neither does.</summary>
        static Entity EndOf(EntityManager em, Dictionary<ulong, Entity> known, ulong id, float3 at)
        {
            bool There(Entity n) => n != Entity.Null && em.HasComponent<RoadNode>(n) && math.distance(Position(em, n), at) <= LayAgainReach * 5f
                                    && math.distance(Position(em, n).xz, at.xz) <= LayAgainReach;
            if (known.TryGetValue(id, out Entity old) && There(old)) return old;
            Entity near = FindNode(em, at, LayAgainReach);
            return There(near) ? near : Entity.Null;
        }

        static Entity NodeAgain(EntityManager em, ulong id, float3 at)
        {
            Entity node = em.CreateEntity(typeof(RoadNode), typeof(NodeSegment), typeof(JunctionOutline), typeof(PersistentId));
            em.SetComponentData(node, new RoadNode { Position = at });
            em.SetComponentData(node, new PersistentId { Value = id });
            if (Indexed(em)) IndexNode(node, at);
            return node;
        }

        /// <summary>A walled road's retaining walls (#571) built again beside it, holding the ground that still stands behind them.</summary>
        static void WallsAgain(EntityManager em, Entity segment)
        {
            if (!MapSession.HasMap) return;
            TerrainMap map = MapSession.Current;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            float halfWidth = SegmentCrossSection.HalfWidth(em, segment);
            float3[] profile = RoadGrading.CurveProfile(data.Curve);
            var closed = new bool[profile.Length];
            for (int k = 0; k < profile.Length; k++)
            {
                float ground = map.HeightAt(profile[k].xz);
                if (data.Vertical == RoadVerticalMode.FollowTerrain || math.abs(ground - profile[k].y) <= WallOpenTolerance) profile[k].y = ground;
                else closed[k] = true;
            }

            float held = halfWidth + Waterworks.RoadWallOffsetM + 1f;
            Bezier3 curve = data.Curve;
            BuildRoadWalls(em, segment, map, profile, closed, null, halfWidth, TerraformContext.Game, (x, z) =>
            {
                var p = new float3(x, 0f, z);
                float3 c = curve.Position(curve.ClosestT(p));
                float2 away = p.xz - c.xz;
                float length = math.length(away);
                return length < 1e-3f ? map.HeightAt(p.xz) : map.HeightAt(c.xz + away / length * held);
            });
        }

        // The tunnels' books are the session's, and the section reads them with its tunnels: they stay as they are now.
        static long[] TunnelBook()
        {
            var book = new long[2 + TunnelOperationsSession.Fires.Length];
            book[0] = TunnelOperationsSession.LastDay;
            book[1] = TunnelOperationsSession.RepairsPaidCents;
            for (int i = 2; i < book.Length; i++) book[i] = TunnelOperationsSession.Fires[i - 2];
            return book;
        }

        static void SetTunnelBook(long[] book)
        {
            TunnelOperationsSession.LastDay = book[0];
            TunnelOperationsSession.RepairsPaidCents = book[1];
            for (int i = 2; i < book.Length; i++) TunnelOperationsSession.Fires[i - 2] = (int)book[i];
        }

        static void Put(System.IO.BinaryWriter to, float3 p)
        {
            to.Write(p.x);
            to.Write(p.y);
            to.Write(p.z);
        }

        static float3 Get(System.IO.BinaryReader from) => new float3(from.ReadSingle(), from.ReadSingle(), from.ReadSingle());
    }
}
