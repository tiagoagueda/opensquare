using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The open cuttings that lead a line which is not a road into its tunnels (#1679): the ground dug down to the
    /// line's floor up to each entrance, as a road's approach is. The ground over the tunnels, and under the parts that
    /// stand over it, stays as it is.
    /// </summary>
    public static class LineCuttings
    {
        /// <summary>A road this much above or below the line leaves room to pass, metres.</summary>
        const float RoadRoom = 6f;

        /// <summary>
        /// What the cuttings cost, cents, dug when <paramref name="apply"/>: along every part of the line that lies below the
        /// ground outside its <paramref name="tunnels"/>, though it is nowhere deep enough for one (#1763). Null
        /// <paramref name="tunnels"/>: a line that does not go into the ground, for which nothing is dug.
        /// </summary>
        /// <param name="route">The running surface, points a few metres apart.</param>
        /// <param name="under">Metres dug out under the running surface.</param>
        /// <param name="walls">Between retaining walls instead of slopes, at the walls' price; they are kept under <paramref name="owner"/>'s persistent id.</param>
        public static long Dig(IReadOnlyList<Vector3> route, LineTunnelPlan tunnels, float under, float halfWidth, bool editor, bool apply,
            bool walls = false, ulong owner = 0, long nowMs = 0)
        {
            if (!MapSession.HasMap || tunnels == null || route.Count < 2) return 0;
            TerrainMap map = MapSession.Current;
            var profile = new float3[route.Count];
            var leave = new bool[route.Count];
            List<HillOverMouth> hills = null;
            float[] along = LineTunnelPlanner.Along(route);
            bool any = false;
            foreach (LineTunnelPiece p in tunnels.Pieces)
            {
                if (p.ApproachStart == MouthApproach.Straight) (hills ??= new List<HillOverMouth>()).Add(LineTunnels.HillOver(route, along, p.From, 1));
                if (p.ApproachEnd == MouthApproach.Straight) (hills ??= new List<HillOverMouth>()).Add(LineTunnels.HillOver(route, along, p.To, -1));
            }

            for (int i = 0; i < profile.Length; i++)
            {
                profile[i] = new float3(route[i].X, route[i].Y - under, route[i].Z);
                leave[i] = tunnels.Holds(along[i]) || profile[i].y >= map.HeightAt(profile[i].xz);
                any |= !leave[i];
            }

            if (!any) return 0;
            TerraformContext context = editor ? TerraformContext.ScenarioEditor : TerraformContext.Game;
            // The walls first: they are planned from the ground as it is before it is dug.
            long walled = walls ? RoadGrading.RoadWalls(map, profile, null, leave, halfWidth, context, nowMs, apply, owner) : 0;
            TerraformResult dug = RoadGrading.GradeOutsideTunnels(map, profile, null, leave, halfWidth, context, apply, walls, hills: hills?.ToArray());
            return walled + (long)math.round(dug.Cost * 100.0);
        }

        /// <summary>What opening the ground over a stretch of the line costs, cents, dug when <paramref name="apply"/>: the way down to a mouth changed (#1763).</summary>
        internal static long Open(IReadOnlyList<Vector3> stretch, float under, float halfWidth, bool apply)
        {
            var profile = new float3[stretch.Count];
            for (int i = 0; i < profile.Length; i++) profile[i] = new float3(stretch[i].X, stretch[i].Y - under, stretch[i].Z);
            return (long)math.round(RoadGrading.GradeOutsideTunnels(MapSession.Current, profile, null, null, halfWidth, TerraformContext.Game, apply).Cost * 100.0);
        }

        /// <summary>Digs the cuttings of a line just built.</summary>
        public static void Dig(EntityManager em, Entity line, IReadOnlyList<Vector3> route, LineTunnelPlan tunnels, float under, float halfWidth, bool editor)
        {
            if (tunnels == null) return;
            Dig(route, tunnels, under, halfWidth, editor, apply: true, tunnels.Wish.Walls, PersistentIds.Of(em, line), LineTunnels.NowMs(em));
        }

        /// <summary>A line with tunnels is taken up: the walls of its cuttings go with it. Call before its entity goes.</summary>
        public static void RemoveWalls(EntityManager em, Entity line) =>
            OpenSquare.Simulation.Utilities.WaterworksSession.Current?.RemoveRoadWalls(PersistentIds.Of(em, line), forget: true);

        /// <summary>
        /// Why the approaches to a line's tunnels cannot go there (English, marked for translation), or null: a road or
        /// railway at about the line's height, or over a tunnel's first metres that stand out of the hillside, where it runs lower than <paramref name="clear"/> over the ground, or water (not for a canal, <paramref name="wet"/>).
        /// </summary>
        public static string Refusal(EntityManager em, IReadOnlyList<Vector3> route, LineTunnelPlan tunnels, float clear, float halfWidth, bool wet = false)
        {
            if (!MapSession.HasMap || tunnels == null || route.Count < 2) return null;
            TerrainMap map = MapSession.Current;
            float[] along = LineTunnelPlanner.Along(route);
            for (int i = 0; i < route.Count; i++)
            {
                var at = new float3(route[i].X, route[i].Y, route[i].Z);
                if (tunnels.Buried(along[i]) || at.y - map.HeightAt(at.xz) >= clear) continue;
                float water = map.WaterSurfaceAt(at.xz);
                if (!wet && !float.IsNaN(water) && water > map.HeightAt(at.xz) && at.y < water + 1f)
                {
                    // TRANSLATORS: Why a monorail, a funicular or a canal cannot go into a tunnel here: its way down would be under water.
                    return Translations.Mark("The way down into the tunnel would be in the water.");
                }

                Entity road = RoadNetworkEditor.FindSegment(em, at, halfWidth + 4f, out float t);
                if (road != Entity.Null && math.abs(em.GetComponentData<RoadSegment>(road).Curve.Position(t).y - at.y) < RoadRoom)
                {
                    // TRANSLATORS: Why a monorail, a funicular or a canal cannot go into a tunnel here: its way down would cut a road or railway.
                    return Translations.Mark("A road or railway is in the way where it goes into the ground.");
                }
            }

            return null;
        }
    }
}
