using System.Collections.Generic;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Reads the roads under the cursor for a drag that follows them (issues
    /// #696, #704; <see cref="RoadChain"/>): utility lines on the verge, rows
    /// of props and service buildings along the kerb. Reads only.
    /// </summary>
    public static class RoadFollow
    {
        /// <summary>How far off a road's centre line it is looked for, metres: half the widest road and the reach.</summary>
        const float Search = 36f;

        /// <summary>The cursor's way is walked in steps this long, so a fast drag misses no stretch, metres.</summary>
        const float Step = 4f;

        const int MaxSteps = 100;

        const string Key = "os.tool.followRoads";

        /// <summary>Whether a utility line clicked beside a road follows it (#696): on until switched off; kept between games.</summary>
        public static bool Lines
        {
            get => PlayerPrefs.GetInt(Key, 1) != 0;
            set => PlayerPrefs.SetInt(Key, value ? 1 : 0);
        }

        /// <summary>The road nearest a point, as following it sees it; null when none is near.</summary>
        public static RoadStretch? At(EntityManager em, float2 p)
        {
            Entity segment = RoadNetworkEditor.FindSegment(em, new float3(p.x, 0f, p.y), Search, out _, TrackNetwork.Road);
            if (segment == Entity.Null) return null;
            Bezier3 c = em.GetComponentData<RoadSegment>(segment).Curve;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            int n = section.Lanes.Count;
            if (n == 0) return null;
            var curve = new PlanarCubic(new PlanarPoint(c.A.x, c.A.z), new PlanarPoint(c.B.x, c.B.z),
                new PlanarPoint(c.C.x, c.C.z), new PlanarPoint(c.D.x, c.D.z));
            ulong id = ((ulong)(uint)segment.Index << 32) | (uint)segment.Version;
            return new RoadStretch(id, curve, section.HalfWidth,
                section.Lanes[0].Type == LaneType.Sidewalk, section.Lanes[n - 1].Type == LaneType.Sidewalk);
        }

        /// <summary>Starts a chain at a click on or beside a road; false when none is near enough.</summary>
        public static bool Start(RoadChain chain, EntityManager em, float2 at)
        {
            chain.Clear();
            return At(em, at) is RoadStretch road && chain.Start(road, new PlanarPoint(at.x, at.y));
        }

        /// <summary>Takes the chain on to the cursor.</summary>
        public static void Move(RoadChain chain, EntityManager em, float2 cursor)
        {
            if (!chain.Active) return;
            var from = new float2((float)chain.Cursor.X, (float)chain.Cursor.Z);
            int steps = math.clamp((int)math.ceil(math.distance(from, cursor) / Step), 1, MaxSteps);
            for (int i = 1; i <= steps; i++)
            {
                float2 p = math.lerp(from, cursor, i / (float)steps);
                chain.Move(new PlanarPoint(p.x, p.y), At(em, p));
            }
        }

        /// <summary>A point of the plan as a ground point (height 0: roads and lines find their own).</summary>
        public static float3 Flat(PlanarPoint p) => new float3((float)p.X, 0f, (float)p.Z);

        /// <summary>The joints of a followed line: see <see cref="RoadVerge.Spans"/>.</summary>
        public static List<PlanarPoint> Joints(List<PlanarCubic> path) => RoadVerge.Spans(path);
    }
}
