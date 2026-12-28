using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What lies under the bridges of lines that are not roads or tracks (#1765): funiculars and monorails.</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// What a funicular <paramref name="halfWidth"/> metres wide each side passes over besides water, along its rails
        /// in <paramref name="path"/>: roads and tracks it does not meet on the level, buildings, other lines, landmarks.
        /// <paramref name="inTunnel"/> marks the points of the path in a tunnel (null for none).
        /// </summary>
        internal static List<BridgeObstacle> UnderLine(EntityManager em, BridgePath path, float halfWidth, bool[] inTunnel)
        {
            var obstacles = new List<BridgeObstacle>();
            if (path.Length <= 0f) return obstacles;
            float4 bounds = BoundsOf(path);
            AddRoadsAlong(em, path, halfWidth, inTunnel, NearLine(em, bounds, halfWidth), new List<(int road, float from, float to)>(), obstacles);
            AddOthersUnder(em, path, inTunnel, bounds, halfWidth, obstacles);
            return obstacles;
        }

        /// <summary>
        /// The railways a monorail crosses, where no pier of it may stand. One it runs along is left out: its piers find room
        /// beside the tracks, as in a street.
        /// </summary>
        internal static List<BridgeObstacle> TracksCrossed(EntityManager em, BridgePath path, float halfWidth)
        {
            var obstacles = new List<BridgeObstacle>();
            if (path.Length <= 0f) return obstacles;
            List<RoadNear> near = NearLine(em, BoundsOf(path), halfWidth);
            near.RemoveAll(r => r.Section?.Network != TrackNetwork.Rail || !Crosses(path, halfWidth, r));
            AddRoadsAlong(em, path, halfWidth, null, near, new List<(int road, float from, float to)>(), obstacles);
            return obstacles;
        }

        /// <summary>The roads and tracks under a monorail's beams: its ordinary piers stand among them, those of a bridge under it do not.</summary>
        internal static List<BridgeObstacle> UnderBeams(EntityManager em, BridgePath path, float halfWidth)
        {
            var obstacles = new List<BridgeObstacle>();
            if (path.Length > 0f) AddRoadsAlong(em, path, halfWidth, null, NearLine(em, BoundsOf(path), halfWidth), new List<(int road, float from, float to)>(), obstacles);
            return obstacles;
        }

        static bool Crosses(BridgePath path, float halfWidth, in RoadNear track)
        {
            bool crosses = false;
            int steps = math.max(1, (int)math.ceil(path.Length / UnderStep));
            for (int i = 0; i <= steps; i++)
            {
                float along = path.Length * i / steps;
                if (!Beside(path.PositionAt(along), path.DirectionAt(along), halfWidth, UnderStep * 0.5f, track, out _, out float sine)) continue;
                if (sine < SlantedSine) return false;
                crosses = true;
            }

            return crosses;
        }

        static float4 BoundsOf(BridgePath path)
        {
            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (float3 p in path.Points) box = new float4(math.min(box.x, p.x), math.min(box.y, p.z), math.max(box.z, p.x), math.max(box.w, p.z));
            return box;
        }

        static List<RoadNear> NearLine(EntityManager em, float4 box, float halfWidth)
        {
            var near = new List<RoadNear>();
            foreach ((Entity other, RoadSegment data) in SegmentsNear(em, Padded(box, halfWidth + WidestHalf)))
            {
                CrossSection section = SegmentCrossSection.Read(em, other);
                near.Add(new RoadNear
                {
                    Entity = other, Data = data, Section = section, Half = KeptBridges.DeckHalf(em, other, SegmentCrossSection.HalfWidth(em, other)), Needs = ClearanceUnderNew(em, other, section), Bounds = data.Curve.BoundsXZ(),
                });
            }

            return near;
        }
    }
}
