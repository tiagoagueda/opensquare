using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>Where anchored points lie on the map, and how high: the roads and ground as they are now.</summary>
    public interface ISurfaceFrame
    {
        /// <summary>Whether the anchor's segment or node is still there (the ground always is).</summary>
        bool Has(SurfaceAnchor anchor);

        /// <summary>A point in the anchor's terms, on the map (x, z).</summary>
        float2 ToWorld(SurfaceAnchor anchor, float2 point);

        /// <summary>A place on the map in the anchor's terms.</summary>
        float2 FromWorld(SurfaceAnchor anchor, float2 world);

        /// <summary>The road under a place: the node whose junction it is in, else the segment whose width it is within; the ground when none.</summary>
        SurfaceAnchor RoadAt(float2 world);

        /// <summary>Which way the anchor's own north points there, degrees clockwise from the map's: a road's direction at that place, 0 for the ground and junctions.</summary>
        float HeadingAt(SurfaceAnchor anchor, float2 world);

        /// <summary>Height of the bare surface there: the ground's, or the road's.</summary>
        float HeightAt(SurfaceAnchor anchor, float2 world);
    }

    /// <summary>
    /// The frame over a set of road centre lines and junctions, looked up by persistent id. The
    /// game fills one from its roads (<c>SurfaceRoads</c>); tests by hand.
    /// </summary>
    public sealed class SurfaceFrame : ISurfaceFrame
    {
        sealed class Road
        {
            public ulong Id;
            public Bezier3 Curve;
            public float HalfWidth;
            public bool OnGround;
            public float Lift;
            public float2? Low;
            public float4 Bounds;
            public float[] Metres; // along the curve, at even steps of t
        }

        sealed class Junction
        {
            public ulong Id;
            public float3 Position;
            public float Radius;
            public bool OnGround;
            public float Lift;
        }

        const int Steps = 48;

        readonly Dictionary<ulong, Road> m_Roads = new Dictionary<ulong, Road>();
        readonly Dictionary<ulong, Junction> m_Junctions = new Dictionary<ulong, Junction>();
        readonly Func<float, float, float> m_Ground;

        /// <param name="ground">Height of the ground at (x, z); null for a flat map at 0.</param>
        public SurfaceFrame(Func<float, float, float> ground = null) => m_Ground = ground ?? ((x, z) => 0f);

        /// <summary>How far a road's paving lies above its line, and above the ground it follows, metres (the road mesh's asphalt).</summary>
        public const float RoadLift = 0.25f;

        /// <summary>How far pavements, verges and medians stand above the carriageway, metres.</summary>
        public const float KerbRise = 0.15f;

        /// <param name="onGround">The road is drawn on the ground (whatever heights its curve has), not on a deck.</param>
        /// <param name="lift">How much higher this road is drawn than a side street, metres (<see cref="RoadSurfaceOrder.Bias"/>).</param>
        /// <param name="low">The edges of its carriageway, metres to the right of its line: outside them it stands a kerb higher
        /// (0 and 0: a footway, all of it). Null when none of it is raised.</param>
        public void AddSegment(ulong id, in Bezier3 curve, float halfWidth, bool onGround = true, float lift = 0f, float2? low = null)
        {
            var road = new Road { Id = id, Curve = curve, HalfWidth = halfWidth, OnGround = onGround, Lift = lift, Low = low, Metres = new float[Steps + 1] };
            float2 last = curve.A.xz;
            for (int i = 1; i <= Steps; i++)
            {
                float2 p = curve.Position(i / (float)Steps).xz;
                road.Metres[i] = road.Metres[i - 1] + math.distance(last, p);
                last = p;
            }

            float4 b = curve.BoundsXZ();
            road.Bounds = new float4(b.x - halfWidth, b.y - halfWidth, b.z + halfWidth, b.w + halfWidth);
            m_Roads[id] = road;
        }

        public void AddNode(ulong id, float3 position, float radius, bool onGround = true, float lift = 0f) =>
            m_Junctions[id] = new Junction { Id = id, Position = position, Radius = radius, OnGround = onGround, Lift = lift };

        public bool Has(SurfaceAnchor anchor) => anchor.Kind switch
        {
            SurfaceAnchorKind.Segment => m_Roads.ContainsKey(anchor.Target),
            SurfaceAnchorKind.Node => m_Junctions.ContainsKey(anchor.Target),
            _ => true,
        };

        public float2 ToWorld(SurfaceAnchor anchor, float2 point)
        {
            if (anchor.Kind == SurfaceAnchorKind.Segment && m_Roads.TryGetValue(anchor.Target, out Road road))
            {
                float t = ParameterAt(road, point.x);
                // Past an end it goes straight on, so what reaches over a junction keeps its shape.
                float over = point.x < 0f ? point.x : math.max(0f, point.x - road.Metres[Steps]);
                return road.Curve.Position(t).xz + road.Curve.Right(t).xz * point.y + road.Curve.Direction(t).xz * over;
            }

            if (anchor.Kind == SurfaceAnchorKind.Node && m_Junctions.TryGetValue(anchor.Target, out Junction node))
            {
                return node.Position.xz + point;
            }

            return point;
        }

        public float2 FromWorld(SurfaceAnchor anchor, float2 world)
        {
            if (anchor.Kind == SurfaceAnchorKind.Segment && m_Roads.TryGetValue(anchor.Target, out Road road))
            {
                float t = road.Curve.ClosestT(new float3(world.x, 0f, world.y));
                float2 off = world - road.Curve.Position(t).xz;
                float over = t <= 0f || t >= 1f ? math.dot(off, road.Curve.Direction(t).xz) : 0f;
                return new float2(MetresAt(road, t) + over, math.dot(off, road.Curve.Right(t).xz));
            }

            if (anchor.Kind == SurfaceAnchorKind.Node && m_Junctions.TryGetValue(anchor.Target, out Junction node))
            {
                return world - node.Position.xz;
            }

            return world;
        }

        public SurfaceAnchor RoadAt(float2 world)
        {
            Junction bestNode = null;
            float best = float.MaxValue;
            foreach (Junction j in m_Junctions.Values)
            {
                float d = math.distance(j.Position.xz, world);
                if (d <= j.Radius && (d < best || d == best && j.Id < bestNode.Id))
                {
                    best = d;
                    bestNode = j;
                }
            }

            if (bestNode != null) return SurfaceAnchor.Node(bestNode.Id);
            Road bestRoad = null;
            best = float.MaxValue;
            foreach (Road r in m_Roads.Values)
            {
                if (world.x < r.Bounds.x || world.y < r.Bounds.y || world.x > r.Bounds.z || world.y > r.Bounds.w) continue;
                float d = r.Curve.DistanceXZ(new float3(world.x, 0f, world.y));
                if (d <= r.HalfWidth + 0.01f && (d < best || d == best && r.Id < bestRoad.Id))
                {
                    best = d;
                    bestRoad = r;
                }
            }

            return bestRoad == null ? SurfaceAnchor.Ground : SurfaceAnchor.Segment(bestRoad.Id);
        }

        public float HeadingAt(SurfaceAnchor anchor, float2 world)
        {
            if (anchor.Kind != SurfaceAnchorKind.Segment || !m_Roads.TryGetValue(anchor.Target, out Road road)) return 0f;
            float3 along = road.Curve.Direction(road.Curve.ClosestT(new float3(world.x, 0f, world.y)));
            return math.degrees(math.atan2(along.x, along.z));
        }

        public float HeightAt(SurfaceAnchor anchor, float2 world)
        {
            if (anchor.Kind == SurfaceAnchorKind.Segment && m_Roads.TryGetValue(anchor.Target, out Road road))
            {
                float lift = RoadLift + road.Lift;
                if (road.OnGround && !road.Low.HasValue) return lift + m_Ground(world.x, world.y);
                float t = road.Curve.ClosestT(new float3(world.x, 0f, world.y), 16);
                float3 on = road.Curve.Position(t);
                if (road.Low.HasValue)
                {
                    float across = math.dot(world - on.xz, road.Curve.Right(t).xz);
                    if (across < road.Low.Value.x || across > road.Low.Value.y || road.Low.Value.x >= road.Low.Value.y) lift += KerbRise;
                }

                return lift + (road.OnGround ? m_Ground(world.x, world.y) : on.y);
            }

            if (anchor.Kind == SurfaceAnchorKind.Node && m_Junctions.TryGetValue(anchor.Target, out Junction node))
            {
                return RoadLift + node.Lift + (node.OnGround ? m_Ground(world.x, world.y) : node.Position.y);
            }

            return m_Ground(world.x, world.y);
        }

        static float ParameterAt(Road road, float metres)
        {
            if (metres <= 0f) return 0f;
            for (int i = 1; i <= Steps; i++)
            {
                if (metres > road.Metres[i]) continue;
                float step = road.Metres[i] - road.Metres[i - 1];
                return (i - 1 + (step > 1e-6f ? (metres - road.Metres[i - 1]) / step : 0f)) / Steps;
            }

            return 1f;
        }

        static float MetresAt(Road road, float t)
        {
            float at = math.clamp(t, 0f, 1f) * Steps;
            int i = math.min(Steps - 1, (int)at);
            return math.lerp(road.Metres[i], road.Metres[i + 1], at - i);
        }
    }

    /// <summary>
    /// Keeps items on the road they were painted on when it is split, joined or removed: each
    /// finds its place again from where it lay on the map (<see cref="SurfaceItem.World"/>), and
    /// falls to the ground when no road is under it any more.
    /// </summary>
    public static class SurfaceAnchoring
    {
        /// <summary>How far the anchored points may have moved on the map before the item looks for its road again, metres.</summary>
        public const float Drift = 0.5f;

        /// <summary>The points on the map of an item whose <see cref="SurfaceItem.Points"/> are set.</summary>
        public static float2[] WorldOf(ISurfaceFrame frame, SurfaceAnchor anchor, float2[] points)
        {
            if (anchor.Kind == SurfaceAnchorKind.Ground || points == null) return points;
            var world = new float2[points.Length];
            for (int i = 0; i < points.Length; i++) world[i] = frame.ToWorld(anchor, points[i]);
            return world;
        }

        /// <summary>Works out where the item lies on the map from its anchor and points: call it on every item before it goes into the layer.</summary>
        public static SurfaceItem Place(ISurfaceFrame frame, SurfaceItem item)
        {
            item.World = WorldOf(frame, item.Anchor, item.Points);
            float2 middle = default;
            foreach (float2 p in item.World) middle += p;
            item.WorldYaw = item.Yaw + (item.World.Length == 0 ? 0f : frame.HeadingAt(item.Anchor, middle / item.World.Length));
            return item;
        }

        /// <summary>The most items one line is laid as, and the shortest stretch of it on a road or beside one that is laid by itself, metres.</summary>
        public const int MaxStretches = 64;
        public const float ShortestStretch = 1f;

        /// <summary>
        /// What a player drew on the map, as the items that go into the layer. A stamp lies on the
        /// road or junction under it, else on the ground; an area lies on a road when all its corners
        /// do (a wider one is laid on the ground, under the roads); a plaza is always on the ground.
        /// A line is cut where it leaves one road for the next, so each stretch lies on, and stays
        /// with, its own road. Null when it would be cut into more than <see cref="MaxStretches"/>.
        /// </summary>
        /// <param name="drawn">The item with its points on the map, whatever its anchor says.</param>
        public static List<SurfaceItem> Laid(ISurfaceFrame frame, SurfaceItem drawn)
        {
            var laid = new List<SurfaceItem>();
            if (drawn.Kind == SurfaceKind.Strip)
            {
                List<(SurfaceAnchor anchor, List<float2> line)> runs = Runs(frame, drawn.Points);
                if (runs.Count > MaxStretches) return null;
                foreach ((SurfaceAnchor anchor, List<float2> line) in runs) laid.Add(On(frame, drawn, anchor, line.ToArray()));
                return laid;
            }

            SurfaceAnchor on = SurfaceAnchor.Ground;
            if (drawn.Kind != SurfaceKind.Plaza)
            {
                float2 middle = default;
                bool roads = true;
                foreach (float2 p in drawn.Points)
                {
                    middle += p / drawn.Points.Length;
                    roads = roads && frame.RoadAt(p).Kind != SurfaceAnchorKind.Ground;
                }

                if (roads) on = frame.RoadAt(middle);
            }

            laid.Add(On(frame, drawn, on, drawn.Points));
            return laid;
        }

        static SurfaceItem On(ISurfaceFrame frame, SurfaceItem drawn, SurfaceAnchor anchor, float2[] world)
        {
            SurfaceItem item = drawn.Copy();
            item.Anchor = anchor;
            item.Points = new float2[world.Length];
            float2 middle = default;
            for (int i = 0; i < world.Length; i++)
            {
                item.Points[i] = frame.FromWorld(anchor, world[i]);
                middle += world[i] / world.Length;
            }

            item.Yaw = drawn.Yaw - frame.HeadingAt(anchor, middle);
            return Place(frame, item);
        }

        /// <summary>A line on the map cut where what lies under it changes; stretches shorter than <see cref="ShortestStretch"/> stay with the one before.</summary>
        static List<(SurfaceAnchor anchor, List<float2> line)> Runs(ISurfaceFrame frame, IReadOnlyList<float2> line)
        {
            var runs = new List<(SurfaceAnchor anchor, List<float2> line)>();
            SurfaceAnchor on = frame.RoadAt(line[0]);
            var run = new List<float2> { line[0] };
            for (int i = 1; i < line.Count; i++)
            {
                float2 a = line[i - 1], b = line[i];
                int steps = math.clamp((int)math.ceil(math.distance(a, b) / 0.5f), 1, 4096);
                for (int s = 1; s <= steps; s++)
                {
                    float2 p = a + (b - a) * (s / (float)steps);
                    SurfaceAnchor here = frame.RoadAt(p);
                    if (!here.Equals(on))
                    {
                        if (math.distance(run[run.Count - 1], p) > 1e-3f) run.Add(p);
                        if (SurfaceGeometry.Length(run) >= ShortestStretch)
                        {
                            Close(runs, on, run);
                            run = new List<float2> { p };
                        }

                        // Too short to lie by itself: it goes on as part of the next stretch.
                        on = here;
                    }
                }

                if (math.distance(run[run.Count - 1], b) > 1e-3f) run.Add(b);
            }

            if (run.Count >= 2) Close(runs, on, run);
            return runs;
        }

        static void Close(List<(SurfaceAnchor anchor, List<float2> line)> runs, SurfaceAnchor on, List<float2> run)
        {
            float length = SurfaceGeometry.Length(run);
            if (runs.Count > 0 && (length < ShortestStretch || runs[runs.Count - 1].anchor.Equals(on)))
            {
                List<float2> before = runs[runs.Count - 1].line;
                for (int i = 1; i < run.Count; i++) before.Add(run[i]);
                return;
            }

            runs.Add((on, run));
        }

        /// <summary>
        /// The item anchored to what is under it now, or null when it need not change: its road is
        /// there and still puts it where it lay.
        /// </summary>
        public static SurfaceItem Reanchored(ISurfaceFrame frame, SurfaceItem item)
        {
            if (item.Anchor.Kind == SurfaceAnchorKind.Ground || item.World == null || item.World.Length == 0) return null;
            if (frame.Has(item.Anchor))
            {
                bool moved = false;
                for (int i = 0; i < item.Points.Length && !moved; i++)
                {
                    moved = math.distance(frame.ToWorld(item.Anchor, item.Points[i]), item.World[i]) > Drift;
                }

                if (!moved) return null;
            }

            // The road under its middle: a split puts each item on the half that holds most of it.
            float2 middle = default;
            foreach (float2 p in item.World) middle += p;
            middle /= item.World.Length;
            SurfaceAnchor now = frame.RoadAt(middle);
            if (now.Kind == SurfaceAnchorKind.Ground)
            {
                foreach (float2 p in item.World)
                {
                    now = frame.RoadAt(p);
                    if (now.Kind != SurfaceAnchorKind.Ground) break;
                }
            }

            SurfaceItem moving = item.Copy();
            moving.Anchor = now;
            moving.Yaw = item.WorldYaw - frame.HeadingAt(now, middle);
            moving.Points = new float2[item.World.Length];
            for (int i = 0; i < moving.Points.Length; i++) moving.Points[i] = frame.FromWorld(now, item.World[i]);
            Place(frame, moving);
            return moving;
        }

        /// <summary>Anchors every item of the layer again after a road edit; returns how many moved to another anchor.</summary>
        public static int Reanchor(SurfaceLayer layer, ISurfaceFrame frame)
        {
            var moved = new List<SurfaceItem>();
            foreach (SurfaceItem item in layer.Items)
            {
                SurfaceItem now = Reanchored(frame, item);
                if (now != null) moved.Add(now);
            }

            foreach (SurfaceItem item in moved) layer.Replace(item.Id, item);
            return moved.Count;
        }
    }
}
