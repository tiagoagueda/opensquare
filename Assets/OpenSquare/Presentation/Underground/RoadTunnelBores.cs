using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Presentation.Underground
{
    /// <summary>
    /// The bores of road and railway tunnels, and the chambers of their junctions, for the registry they are drawn and
    /// entered from (#1679). Read again by the tunnel presenter when the roads, the ground under them or their power
    /// change; a bore that comes out the same stays the same object, so nothing of it is drawn anew.
    /// </summary>
    public sealed class RoadTunnelBores : ITunnelBores
    {
        /// <summary>Metres between lamps in a road tunnel, and by a track (estimates; real ones are closer together on roads).</summary>
        const float RoadLamps = 12f, RailLamps = 20f, FootLamps = 5f;

        /// <summary>Length of a ring of a bored tunnel's lining, metres (1.5 to 2 is usual).</summary>
        const float Ring = 1.8f;

        /// <summary>Least roof thickness of a junction's chamber taken off its outside, metres (estimate).</summary>
        const float ChamberWall = 0.5f;

        Dictionary<(Entity segment, int run, int bore), TunnelBore> m_Bores = new Dictionary<(Entity segment, int run, int bore), TunnelBore>();
        Dictionary<(Entity segment, int run, int bore), TunnelBore> m_Next = new Dictionary<(Entity segment, int run, int bore), TunnelBore>();
        readonly Dictionary<(Entity segment, bool atEnd), float> m_Reach = new Dictionary<(Entity segment, bool atEnd), float>();
        /// <summary>The middle of the chamber each node is in: several nodes of a roundabout can share one.</summary>
        readonly Dictionary<Entity, Vector2> m_ChamberOf = new Dictionary<Entity, Vector2>();
        readonly HashSet<Vector2> m_Chambers = new HashSet<Vector2>();
        readonly List<Entity> m_Arms = new List<Entity>();
        readonly HashSet<Entity> m_Nodes = new HashSet<Entity>();
        /// <summary>Where the carriageways of two-deck tunnels lie one over the other.</summary>
        Dictionary<Entity, DeckLayout> m_Decks;
        readonly List<RunningWay> m_Ways = new List<RunningWay>();

        public uint BoresVersion { get; private set; }

        public void AddBores(List<TunnelBore> into) => into.AddRange(m_Bores.Values);

        /// <summary>Forgets every bore (another city).</summary>
        public void Clear()
        {
            if (m_Bores.Count == 0) return;
            m_Bores.Clear();
            BoresVersion++;
        }

        public void Read(EntityManager em, NativeArray<Entity> segments, TerrainMap map)
        {
            m_Next.Clear();
            m_Reach.Clear();
            m_Nodes.Clear();
            m_ChamberOf.Clear();
            m_Chambers.Clear();
            if (map != null)
            {
                // Worked out here, once for each reading: the lanes may be rebuilt some frames after the roads change.
                m_Decks = UndergroundTunnels.DeckLayouts(em);
                foreach (Entity e in segments)
                {
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    if (!s.Vertical.Tunnels()) continue;
                    if (m_Nodes.Add(s.Start)) AddChamber(em, s.Start, map);
                    if (m_Nodes.Add(s.End)) AddChamber(em, s.End, map);
                }

                foreach (Entity e in segments)
                {
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    if (s.Vertical.Tunnels()) AddTunnel(em, e, s, map);
                }

                // Stations and stops: each hall is a room the bores in it have gaps for.
                int hall = 0;
                foreach (TunnelBore room in StationRooms.Cut(m_Next.Values, StationHalls.Read(em))) m_Next[(Entity.Null, hall++, 0)] = room;
                Settle();
            }

            bool changed = m_Next.Count != m_Bores.Count;
            foreach (KeyValuePair<(Entity segment, int run, int bore), TunnelBore> p in m_Next) changed |= !m_Bores.TryGetValue(p.Key, out TunnelBore old) || !ReferenceEquals(old, p.Value);
            if (!changed) return;
            (m_Bores, m_Next) = (m_Next, m_Bores);
            BoresVersion++;
        }

        void Keep(Entity owner, int run, int index, TunnelBore bore) => m_Next[(owner, run, index)] = bore;

        /// <summary>Puts the old object back for every bore that came out the same, once nothing more changes in them.</summary>
        void Settle()
        {
            foreach (KeyValuePair<(Entity segment, int run, int bore), TunnelBore> p in m_Bores)
            {
                if (m_Next.TryGetValue(p.Key, out TunnelBore now) && TunnelBore.Same(p.Value, now)) m_Next[p.Key] = p.Value;
            }
        }

        /// <summary>
        /// A junction's chamber as a room: the rectangle round it, a cavern that widens slice by slice, or a roundabout's ring
        /// round its pillar, its island or its columns.
        /// </summary>
        void AddChamber(EntityManager em, Entity node, TerrainMap map)
        {
            JunctionChamber chamber = UndergroundTunnels.ChamberAt(em, node, map, m_Arms);
            if (!chamber.Exists) return;
            m_ChamberOf[node] = chamber.Centre;
            bool lit = false;
            for (int i = 0; i < m_Arms.Count; i++)
            {
                lit |= TunnelPower.IsPowered(m_Arms[i]);
                if (chamber.Reach != null && i < chamber.Reach.Length && chamber.Reach[i] > 0f)
                {
                    m_Reach[(m_Arms[i], em.GetComponentData<RoadSegment>(m_Arms[i]).End == node)] = chamber.Reach[i];
                }
            }

            float road = em.GetComponentData<RoadNode>(node).Position.y, half = chamber.Length * 0.5f - ChamberWall;
            if (chamber.IsRing || chamber.Slices != null)
            {
                if (!m_Chambers.Add(chamber.Centre)) return;
                TunnelBore shaped = chamber.IsRing ? RingRoom(chamber, road) : Flare(em, chamber, road);
                if (shaped == null) return;
                (shaped.Use, shaped.Room, shaped.Lit, shaped.LampSpacing, shaped.Lining, shaped.FloorLevel) = (TunnelUse.Road, true, lit, 6f, ChamberWall, -0.3f);
                Keep(node, -1, 0, shaped);
                return;
            }

            float width = chamber.Width - 2f * ChamberWall, floor = chamber.Floor + ChamberWall - road, height = chamber.Roof - ChamberWall - road - floor;
            if (!m_Chambers.Add(chamber.Centre)) return;
            if (half < 1f || width < 2f || height < 2f) return;
            var centre = new Vector3(chamber.Centre.X, road, chamber.Centre.Y);
            var along = new Vector3(chamber.Forward.X, 0f, chamber.Forward.Y) * half;
            float rise = chamber.Kind == ChamberKind.Cavern ? math.min(TunnelJunctions.MaxCrownRise, chamber.Width * TunnelJunctions.CrownRiseShare) : 0f;
            Keep(node, -1, 0, new TunnelBore
            {
                Path = new[] { centre - along, centre + along }, Use = TunnelUse.Road, Room = true, Lit = lit, LampSpacing = 6f, Lining = ChamberWall,
                Outline = rise > 0f ? BoreOutline.Arched(width, height, floor, rise) : BoreOutline.Box(width, height, floor), FloorLevel = -0.3f,
            });
        }

        /// <summary>A roundabout's cavern or box: once round the middle of its ring.</summary>
        static TunnelBore RingRoom(in JunctionChamber chamber, float road)
        {
            bool open = chamber.Core == ChamberCore.Columns;
            float inner = open ? 0f : chamber.CoreRadius, outer = chamber.OuterRadius - ChamberWall, half = (outer - inner) * 0.5f, middle = inner + half;
            float floor = chamber.Floor + ChamberWall - road, height = chamber.Roof - ChamberWall - road - floor;
            if (half < 1f || height < 2f) return null;
            var path = new Vector3[ChamberOutlines.RingPoints + 1];
            for (int i = 0; i < path.Length; i++)
            {
                double a = 2.0 * System.Math.PI * (i % ChamberOutlines.RingPoints) / ChamberOutlines.RingPoints;
                path[i] = new Vector3(chamber.Centre.X + (float)System.Math.Cos(a) * middle, road, chamber.Centre.Y + (float)System.Math.Sin(a) * middle);
            }

            return new TunnelBore
            {
                Path = path, Closed = true, OpenLeft = open, Columns = open ? RoundaboutCaverns.Columns(chamber).ToArray() : null,
                Outline = chamber.Kind == ChamberKind.Cavern
                    ? BoreOutline.Arched(half * 2f, height, floor, TunnelJunctions.CrownRise(chamber.OuterRadius - chamber.CoreRadius)) : BoreOutline.Box(half * 2f, height, floor),
            };
        }

        /// <summary>A cavern that widens piece by piece along a slip road or a branch, on the level of the lowest road in it.</summary>
        TunnelBore Flare(EntityManager em, in JunctionChamber chamber, float road)
        {
            ChamberSlice[] slices = chamber.Slices;
            var arms = new List<float3[]>();
            foreach (Entity e in m_Arms) arms.Add(RoadGrading.CurveProfile(em.GetComponentData<RoadSegment>(e).Curve));
            var path = new List<Vector3>();
            var shapes = new List<BoreOutline>();
            bool cavern = chamber.Kind == ChamberKind.Cavern;
            for (int i = 0; i <= slices.Length; i++)
            {
                Vector2 at = i < slices.Length ? slices[i].A : slices[i - 1].B;
                if (path.Count > 0 && (new Vector2(path[path.Count - 1].X, path[path.Count - 1].Z) - at).LengthSquared() < 0.25f) continue;
                ChamberSlice a = slices[math.max(0, i - 1)], b = slices[math.min(slices.Length - 1, i)];
                float half = math.max(a.HalfWidth, b.HalfWidth) - ChamberWall, y = float.PositiveInfinity;
                foreach (float3[] arm in arms) y = math.min(y, HeightNear(arm, at, half));
                if (float.IsInfinity(y)) y = road;
                float floor = math.max(chamber.Floor + ChamberWall - y, -0.6f), height = math.min(a.Roof, b.Roof) - ChamberWall - y - floor;
                if (half < 1f || height < 2f) return null;
                path.Add(new Vector3(at.X, y, at.Y));
                shapes.Add(cavern ? BoreOutline.Arched(half * 2f, height, floor, TunnelJunctions.CrownRise(half * 2f)) : BoreOutline.Box(half * 2f, height, floor));
            }

            if (path.Count < 2) return null;
            float wide = 0f, low = 0f, high = 0f;
            foreach (BoreOutline o in shapes) (wide, low, high) = (math.max(wide, o.HalfWidth), math.min(low, o.Floor), math.max(high, o.Roof));
            return new TunnelBore { Path = path.ToArray(), Shapes = shapes.ToArray(), Outline = BoreOutline.Box(wide * 2f, high - low, low) };
        }

        /// <summary>The height of a road where it passes a point, or infinity when it does so further away than <paramref name="within"/>.</summary>
        static float HeightNear(float3[] profile, Vector2 at, float within)
        {
            float best = within * within, height = float.PositiveInfinity;
            var p = new float2(at.X, at.Y);
            for (int k = 1; k < profile.Length; k++)
            {
                float2 a = profile[k - 1].xz, d = profile[k].xz - a;
                float t = math.saturate(math.dot(p - a, d) / math.max(1e-4f, math.lengthsq(d))), off = math.distancesq(a + d * t, p);
                if (off > best) continue;
                best = off;
                height = math.lerp(profile[k - 1].y, profile[k].y, t);
            }

            return height;
        }

        /// <summary>How far out from an entrance its approach is followed, metres.</summary>
        const float ApproachReach = 250f;

        /// <summary>The road from an entrance outwards, for the walls beside it: over plain nodes, until another tunnel or a junction.</summary>
        void Approach(EntityManager em, Entity e, float3[] profile, int mouth, bool atEnd, CrossSection cross, ref TunnelMouth into)
        {
            if (into.Kind != TunnelPortalKind.OpenBox && into.Kind != TunnelPortalKind.StreetRamp) return;
            var path = new List<Vector3>();
            float length = 0f;
            void Add(float3 p)
            {
                var v = new Vector3(p.x, p.y, p.z);
                float step = path.Count > 0 ? Vector3.Distance(path[path.Count - 1], v) : 0f;
                if (path.Count > 0 && step < 0.05f) return;
                length += step;
                path.Add(v);
            }

            Add(profile[mouth]);
            for (int k = mouth + (atEnd ? 1 : -1); k >= 0 && k < profile.Length && length < ApproachReach; k += atEnd ? 1 : -1) Add(profile[k]);
            Entity from = e;
            RoadSegment s = em.GetComponentData<RoadSegment>(e);
            Entity node = atEnd ? s.End : s.Start;
            while (length < ApproachReach && em.HasBuffer<NodeSegment>(node))
            {
                DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                if (arms.Length != 2) break;
                from = arms[0].Segment == from ? arms[1].Segment : arms[0].Segment;
                s = em.GetComponentData<RoadSegment>(from);
                if (s.Vertical.Tunnels()) break;
                bool forward = s.Start == node;
                float3[] on = RoadGrading.CurveProfile(s.Curve);
                for (int k = 0; k < on.Length && length < ApproachReach; k++) Add(on[forward ? k : on.Length - 1 - k]);
                node = forward ? s.End : s.Start;
            }

            if (path.Count < 2) return;
            into.Approach = path.ToArray();
            into.ApproachHalf = cross.TotalWidth * 0.5f;
        }

        void AddTunnel(EntityManager em, Entity e, in RoadSegment s, TerrainMap map)
        {
            CrossSection cross = SegmentCrossSection.Read(em, e);
            RoadTunnel how = em.HasComponent<RoadTunnel>(e)
                ? em.GetComponentData<RoadTunnel>(e)
                : new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.Auto };
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            bool[] tunnel = UndergroundTunnels.InTunnel(em, e, map, profile);
            bool stretch = UndergroundTunnels.IsStretch(em, e);
            Ways(cross, how);
            TunnelRunning running = TunnelRunning.Of(em, e);
            int run = 0;
            foreach ((int first, int last) in UndergroundTunnels.Runs(tunnel))
            {
                if (last <= first) continue;
                float length = 0f;
                for (int k = first + 1; k <= last; k++) length += math.distance(profile[k - 1].xz, profile[k].xz);
                TunnelSection section = UndergroundTunnels.SectionOf(em, e, cross, how, length);
                // A run that stops short of the segment's end comes out of the ground there; a stretch, split from its
                // approaches, has its entrances at its ends. No other tunnelled segment may go on from the node: one laid
                // on later leaves the first one's entrance in its data.
                bool opensStart = first > 0 || (stretch && UndergroundTunnels.PortalAtEnd(em, e, atEnd: false));
                bool opensEnd = last < profile.Length - 1 || (stretch && UndergroundTunnels.PortalAtEnd(em, e, atEnd: true));
                TunnelMouth start = opensStart ? Mouth(profile[first], profile[first + 1], how.PortalStart, how.HoodStart, cross, how, section, length, map) : default;
                TunnelMouth end = opensEnd ? Mouth(profile[last], profile[last - 1], how.PortalEnd, how.HoodEnd, cross, how, section, length, map) : default;
                if (opensStart)
                {
                    Approach(em, e, profile, first, false, cross, ref start);
                    Ground(running.ApproachStart, running.ApproachStartUntilMs, ref start);
                    if (running.StartUntilMs != 0) (start.Building, start.BuildingHood) = (running.StartKind, running.StartHood);
                }

                if (opensEnd)
                {
                    Approach(em, e, profile, last, true, cross, ref end);
                    Ground(running.ApproachEnd, running.ApproachEndUntilMs, ref end);
                    if (running.EndUntilMs != 0) (end.Building, end.BuildingHood) = (running.EndKind, running.EndHood);
                }

                // Between two nodes of one chamber it lies in it all the way.
                bool within = m_ChamberOf.TryGetValue(s.Start, out Vector2 from) && m_ChamberOf.TryGetValue(s.End, out Vector2 to) && from == to;
                AddBores(e, run++, within, cross, how, section, profile, first, last, start, end, length);
            }
        }

        void AddBores(Entity e, int run, bool within, CrossSection cross, in RoadTunnel how, in TunnelSection section, float3[] profile, int first, int last,
            in TunnelMouth start, in TunnelMouth end, float length)
        {
            TunnelUse use = UndergroundTunnels.UseOf(cross);
            bool road = TunnelUses.IsRoad(use), foot = use == TunnelUse.FootCycle;
            float reach;
            var gaps = new List<(float From, float To)>();
            if (within) gaps.Add((0f, length));
            else if (first == 0 && m_Reach.TryGetValue((e, false), out reach)) gaps.Add((0f, math.min(reach, length)));
            if (!within && last == profile.Length - 1 && m_Reach.TryGetValue((e, true), out reach)) gaps.Add((math.max(0f, length - reach), length));
            List<DrawnBore> drawn = TunnelLayouts.Of(section, m_Ways);
            Decked(e, length, out float deckFrom, out float deckTo);
            long id = ((long)e.Index << 8) | (uint)(run & 255) | 1L << 60;
            // The utility lines it carries (#1745): drawn in the service bore where they lie apart, else in the first bore with traffic;
            // those in the trench under a sidewalk are below the paving.
            BoreLineSet carried = BoreLines.Of(cross);
            BoreLineSite carries = UndergroundTunnels.LineSite(cross, how.Sidewalks, section);   // under a sidewalk they are not seen
            int traffic = drawn.FindIndex(each => !each.Service);
            for (int i = 0; i < drawn.Count; i++)
            {
                DrawnBore d = drawn[i];
                TunnelMouth a = start, b = end;
                if (d.Service) a.Hood = b.Hood = 0f;
                var bore = new TunnelBore
                {
                    Path = Beside(profile, first, last, d.Offset), Use = use, Outline = d.Outline, Lining = d.Lining, Start = a, End = b, Tunnel = id,
                    FloorLevel = d.Service ? d.Outline.Floor + 0.6f : road || foot ? -0.15f : -0.3f,
                    WalkwayLeft = d.WalkwayLeft && !foot, WalkwayRight = d.WalkwayRight && !foot, WalkwayWidth = 0.7f, WalkwayHeight = road ? 0.2f : 0.35f,
                    // Dark without power, and where the player turned the road's lamps off.
                    Lit = TunnelPower.IsPowered(e) && !cross.Unlit, LampSpacing = foot ? FootLamps : road ? RoadLamps : RailLamps, RingLength = how.Method == DigMethod.TunnelBoring ? Ring : 0f,
                    DeckUnder = deckTo > 0f ? d.DeckUnder : 0f, DeckTop = deckTo > 0f ? d.DeckTop : 0f, DeckFrom = d.DeckTop > 0f ? deckFrom : 0f, DeckTo = d.DeckTop > 0f ? deckTo : 0f,
                    Gaps = gaps.Count > 0 ? gaps.ToArray() : null, Ramps = d.DeckTop > 0f ? Ramps(e, cross, length, d.Offset) : null,
                    Lines = BoreLines.DrawnIn(carried, carries, d.Service, i == traffic),
                };
                Keep(e, run, i, bore);
            }
        }

        /// <summary>
        /// The stretch of a segment where the upper deck is at its height, across the whole bore; outside it the upper
        /// carriageway climbs beside the lower one. <paramref name="to"/> is 0 where there is none.
        /// </summary>
        void Decked(Entity e, float length, out float from, out float to)
        {
            from = to = 0f;
            if (m_Decks == null || !m_Decks.TryGetValue(e, out DeckLayout layout)) return;
            float scale = length / math.max(0.01f, layout.Length);
            float a = math.max(0f, (layout.Runs.RiseStart - layout.Before) * scale), b = math.min(length, (layout.Runs.Length - layout.Runs.RiseEnd - layout.Before) * scale);
            if (b - a < 1f) return;
            from = a;
            to = b;
        }

        /// <summary>Points a ramp's climb is given at.</summary>
        const int RampPoints = 16;

        /// <summary>The wall between the lower road and the upper one's ramp, metres (estimate), as far as the median has room for it.</summary>
        const float RampWall = 0.4f;

        /// <summary>Where the upper carriageway climbs in this segment, against a bore <paramref name="offset"/> metres beside the road's middle.</summary>
        DeckRamp[] Ramps(Entity e, CrossSection cross, float length, float offset)
        {
            if (m_Decks == null || !m_Decks.TryGetValue(e, out DeckLayout layout) || !TunnelDecks.TryCarriageways(cross, out Carriageways c)) return null;
            int side = c.UpperCentre < c.LowerCentre ? -1 : 1;
            float upper = side < 0 ? cross.LaneEdges(c.UpperLast).y : cross.LaneEdges(c.UpperFirst).x, lower = side < 0 ? cross.LaneEdges(c.LowerFirst).x : cross.LaneEdges(c.LowerLast).y;
            float wall = math.clamp((upper - lower) * side - 0.1f, 0.12f, RampWall), scale = length / math.max(0.01f, layout.Length);
            var ramps = new List<DeckRamp>();
            void Add(float from, float to)
            {
                from = math.max(0f, from);
                to = math.min(layout.Length, to);
                if (to - from < 1f) return;
                var up = new float[RampPoints + 1];
                for (int i = 0; i <= RampPoints; i++) layout.ShiftAt(true, math.lerp(from, to, i / (float)RampPoints), out _, out up[i]);
                ramps.Add(new DeckRamp { From = from * scale, To = math.min(length, to * scale), Up = up, Edge = upper - offset, Side = side, Wall = wall });
            }

            Add(-layout.Before, layout.Runs.RiseStart - layout.Before);
            Add(layout.Runs.Length - layout.Runs.RiseEnd - layout.Before, layout.Runs.Length - layout.Before);
            return ramps.Count > 0 ? ramps.ToArray() : null;
        }

        /// <summary>
        /// What runs in the tunnel, across it: every strip vehicles move on, in a foot tunnel the walkways, and in a
        /// road's tunnel the sidewalks people walk on through it (#1744).
        /// </summary>
        void Ways(CrossSection cross, in RoadTunnel how)
        {
            m_Ways.Clear();
            bool foot = UndergroundTunnels.UseOf(cross) == TunnelUse.FootCycle;
            bool walked = !foot && TunnelSidewalkRules.Walked(how.Sidewalks) && TunnelForms.Built(how.Form) != TunnelForm.DoubleDeck && UndergroundTunnels.HasSidewalks(cross);
            for (int i = 0; i < cross.Lanes.Count; i++)
            {
                LaneSpec lane = cross.Lanes[i];
                switch (lane.Type)
                {
                    case LaneType.Sidewalk when foot:
                    case LaneType.Driving:
                    case LaneType.Bus:
                    case LaneType.Biking:
                    case LaneType.SharedLeftTurn:
                    case LaneType.LightRail:
                    case LaneType.Rail:
                        int way = lane.Direction == LaneDirection.Forward ? 1 : lane.Direction == LaneDirection.Backward ? -1 : 0;
                        m_Ways.Add(new RunningWay { Offset = cross.LaneOffset(i), Width = lane.Width, Way = way });
                        break;
                }
            }

            // Each sidewalk goes with the lanes nearest to it, so that twin bores each take the one of their side.
            int vehicles = m_Ways.Count;
            for (int i = 0; walked && i < cross.Lanes.Count; i++)
            {
                if (cross.Lanes[i].Type != LaneType.Sidewalk) continue;
                float at = cross.LaneOffset(i), near = float.MaxValue;
                int way = 0;
                for (int k = 0; k < vehicles; k++)
                {
                    float d = math.abs(m_Ways[k].Offset - at);
                    if (d < near) (near, way) = (d, m_Ways[k].Way);
                }

                m_Ways.Add(new RunningWay { Offset = at, Width = cross.Lanes[i].Width, Way = way, Walk = true });
            }
        }

        /// <summary>The profile's points moved to the right, square to the way before and after each, so parallel bores stay parallel round a bend.</summary>
        static Vector3[] Beside(float3[] profile, int first, int last, float offset)
        {
            var path = new Vector3[last - first + 1];
            for (int k = first; k <= last; k++)
            {
                float2 before = k > first ? math.normalizesafe(profile[k].xz - profile[k - 1].xz) : float2.zero;
                float2 after = k < last ? math.normalizesafe(profile[k + 1].xz - profile[k].xz) : float2.zero;
                float2 way = math.normalizesafe(before + after, new float2(0f, 1f));
                path[k - first] = new Vector3(profile[k].x + way.y * offset, profile[k].y, profile[k].z - way.x * offset);
            }

            return path;
        }

        /// <summary>Whether the mouth stands straight in the hillside (#1763), and scaffolding before it while that is being changed.</summary>
        static void Ground(MouthApproach approach, long until, ref TunnelMouth mouth)
        {
            mouth.Straight = approach == MouthApproach.Straight;
            if (until != 0) mouth.Building = mouth.Kind;
        }

        /// <summary>The entrance built there; where none was (an old save), the one the game picks, without a hood.</summary>
        static TunnelMouth Mouth(float3 at, float3 inside, TunnelPortalKind built, float hood, CrossSection cross, in RoadTunnel how, in TunnelSection section, float length, TerrainMap map)
        {
            if (built != TunnelPortalKind.Auto) return TunnelMouth.Opens(built, hood);
            TunnelUse use = UndergroundTunnels.UseOf(cross);
            float2 inward = math.normalizesafe(inside.xz - at.xz);
            float slope = (map.HeightAt(at.xz + inward * 25f) - map.HeightAt(at.xz + inward * 5f)) / 20f;
            return TunnelMouth.Opens(TunnelPortals.Suggested(new PortalSite
            {
                // No speed for a railway: that is what asks for a hood, and none was built.
                Use = use, Length = length, SpeedKmh = TunnelUses.IsRoad(use) ? cross.SpeedLimit * 3.6f : 0f, FreeArea = section.FreeArea, GroundSlope = slope,
                Ground = GroundModel.Current.DigClassAt(at.x + inward.x * 10f, at.z + inward.y * 10f, 5f), Box = how.Method == DigMethod.CutAndCover || how.Method == DigMethod.ImmersedTube,
            }));
        }
    }
}
