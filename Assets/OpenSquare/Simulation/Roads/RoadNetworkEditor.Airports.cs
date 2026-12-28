using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Roads and tracks at airports (issue #1703, docs/ROADS.md "Airports"): on the ground none runs over an
    /// airport's runways with their strips, its taxiways and its buildings (<see cref="TakenGround.StopsRoads"/>), while its
    /// aprons, stands, apron roads, yards and the empty ground inside its outline may be crossed (issue #1728). In a tunnel a road passes under all of it; on a structure the height limits
    /// judge it (<see cref="CheckHeightLimits"/>), and the bridge designer keeps its deck over the buildings' roofs and its
    /// piers off them (<see cref="AddAirports"/>). What stands already is never asked again, and a city import builds its
    /// roads as mapped (<see cref="ImportsAsMapped"/>).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        // TRANSLATORS: Why a road or railway cannot be built: it would run over a part of an airport.
        internal static readonly string AirportInTheWay = Translations.Mark("An airport's runway, taxiway or building is in the way.");

        // A hand's breadth: what was drawn right along a building's wall is beside it.
        const float AirportGrace = 0.1f;

        // Set while a road goes back where it stood a moment ago (AsItStood).
        static bool s_AsItStood;

        /// <summary>Runs <paramref name="build"/>, which puts back a road just taken up to be moved: an airport it ran through before does not stop it.</summary>
        internal static T AsItStood<T>(System.Func<T> build)
        {
            bool was = s_AsItStood;
            s_AsItStood = true;
            try
            {
                return build();
            }
            finally
            {
                s_AsItStood = was;
            }
        }

        /// <summary>What airports keep roads off within some bounds (min x, min z, max x, max z).</summary>
        static List<TakenGround> AirportGround(EntityManager em, float4 box)
        {
            var near = new List<TakenGround>();
            foreach (Airport a in AirportEditor.Book(em).All)
            {
                foreach (TakenGround g in a.Taken)
                {
                    if (g.StopsRoads && g.MaxX >= box.x && g.MinX <= box.z && g.MaxZ >= box.y && g.MinZ <= box.w) near.Add(g);
                }
            }

            return near;
        }

        /// <summary>Whether a road's cross-section from <paramref name="from"/> to <paramref name="to"/> metres right of its middle touches any of the ground, asked every 3 m or closer.</summary>
        static bool Touches(List<TakenGround> ground, float2 middle, float2 direction, float from, float to)
        {
            var right = new float2(direction.y, -direction.x);
            int steps = math.max(1, (int)math.ceil((to - from) / 3f));
            for (int i = 0; i <= steps; i++)
            {
                float2 q = middle + right * math.lerp(from, to, i / (float)steps);
                foreach (TakenGround g in ground)
                {
                    if (g.Reaches(q.x, q.y, 0.05f)) return true;
                }
            }

            return false;
        }

        /// <summary>Marks a plan refused where it runs on the ground over what an airport keeps roads off.</summary>
        static void CheckAirports(EntityManager em, TerrainMap map, RoadPlan plan, float halfWidth)
        {
            if (ImportsAsMapped || s_AsItStood || plan.Profile.Count < 2 || (map == null && plan.Mode.Tunnels())) return;
            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (float3 p in plan.Profile) box = new float4(math.min(box.xy, p.xz), math.max(box.zw, p.xz));
            List<TakenGround> ground = AirportGround(em, box + new float4(-halfWidth, -halfWidth, halfWidth, halfWidth));
            if (ground.Count == 0) return;
            bool OnGround(int k) => !(k < plan.InTunnel.Count && plan.InTunnel[k]) && !(k < plan.OnStructure.Count && plan.OnStructure[k]);
            float half = math.max(0f, halfWidth - AirportGrace);
            for (int k = 1; k < plan.Profile.Count; k++)
            {
                float2 a = plan.Profile[k - 1].xz, b = plan.Profile[k].xz;
                float length = math.distance(a, b);
                if (length < 1e-3f || plan.PieceStarts.Contains(k)) continue;
                bool atA = OnGround(k - 1), atB = OnGround(k);
                if (!atA && !atB) continue;
                float2 direction = (b - a) / length;
                int steps = math.max(1, (int)math.ceil(length / 2f));
                for (int i = 0; i <= steps; i++)
                {
                    // Between a point on the ground and one off it, the nearer one says which.
                    float t = i / (float)steps;
                    if (!(t < 0.5f ? atA : atB) || !Touches(ground, math.lerp(a, b, t), direction, -half, half)) continue;
                    plan.Issue = RoadPlan.Problem.Platform;
                    plan.PlatformReason = AirportInTheWay;
                    return;
                }
            }
        }

        /// <summary>
        /// Why a road or track of a known curve may not lie there: on the ground over what an airport keeps roads off. One built as a
        /// bridge or tunnel (<paramref name="separate"/>) may where it keeps <see cref="Core.Freight.HazardZones.PassClearance"/>
        /// from the ground. Only from <paramref name="inner"/> metres off its middle out: what a wider road adds.
        /// </summary>
        internal static string AirportRefusal(EntityManager em, in Bezier3 curve, float halfWidth, bool separate, float inner = 0f)
        {
            List<TakenGround> ground = AirportGround(em, curve.BoundsXZ() + new float4(-halfWidth, -halfWidth, halfWidth, halfWidth));
            if (ground.Count == 0) return null;
            float half = math.max(0f, halfWidth - AirportGrace);
            int samples = math.max(2, (int)math.ceil(curve.Length() / 2f));
            for (int k = 0; k <= samples; k++)
            {
                float t = k / (float)samples;
                float3 p = curve.Position(t);
                if (separate && MapSession.HasMap && math.abs(p.y - MapSession.GroundHeight(p.x, p.z)) >= Core.Freight.HazardZones.PassClearance) continue;
                float2 direction = math.normalizesafe(curve.Position(math.min(1f, t + 0.01f)).xz - curve.Position(math.max(0f, t - 0.01f)).xz, new float2(0f, 1f));
                if (inner <= 0f ? Touches(ground, p.xz, direction, -half, half)
                        : Touches(ground, p.xz, direction, -half, -inner) || Touches(ground, p.xz, direction, inner, half)) return AirportInTheWay;
            }

            return null;
        }

        /// <summary>Why a road or track may not become another section: a wider one would run on to what an airport keeps roads off. It may where it is on a bridge or in a tunnel.</summary>
        internal static string AirportWideningRefusal(EntityManager em, Entity segment, CrossSection to)
        {
            if (to == null || AirportEditor.Book(em).Count == 0 || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return null;
            float now = SegmentCrossSection.HalfWidth(em, segment);
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            if (to.HalfWidth <= now + 0.01f) return null;
            // One drawn as a bridge or tunnel still lies on the ground where it is neither.
            return AirportRefusal(em, s.Curve, to.HalfWidth, Freight.FreightZones.IsSeparate(em, segment, s), now);
        }

        /// <summary>Why a roundabout may not be built: its ring with its island, or a road carried on to it, would lie over what an airport keeps roads off.</summary>
        static string AirportRingRefusal(EntityManager em, RoundaboutPlan plan)
        {
            if (plan?.Ring == null || AirportEditor.Book(em).Count == 0) return null;
            float reach = plan.Spec.CentreRadius + plan.Ring.HalfWidth - AirportGrace;
            float2 c = plan.Centre.xz;
            List<TakenGround> ground = AirportGround(em, new float4(c - reach, c + reach));
            int steps = math.clamp((int)math.ceil(2f * math.PI * reach / 3f), 16, 512);
            for (int i = 0; ground.Count > 0 && i < steps; i++)
            {
                math.sincos(2f * math.PI * i / steps, out float sin, out float cos);
                if (Touches(ground, c, new float2(-sin, cos), 0f, reach)) return AirportInTheWay;
            }

            foreach ((Bezier3 curve, float halfWidth) in plan.Extensions)
            {
                if (AirportRefusal(em, curve, halfWidth, false) is string reason) return reason;
            }

            return null;
        }

        /// <summary>The airports' buildings under a bridge: their roofs keep the deck's clearance and no pier stands on them, as with the city's.</summary>
        static void AddAirports(EntityManager em, BridgePath path, bool[] inTunnel, float4 bounds, float reach, List<BridgeObstacle> obstacles)
        {
            if (ImportsAsMapped || s_AsItStood) return;
            foreach (TakenGround g in AirportGround(em, bounds + new float4(-reach, -reach, reach, reach)))
            {
                if (g.Use != GroundUse.Building || g.HeightM <= 0f) continue;
                float2 At(int i) => new float2(g.Points[i].x, g.Points[i].z);
                float2 centre = (At(0) + At(2)) * 0.5f, deep = At(2) - At(1);
                var footprint = new Rect2(centre, math.normalizesafe(deep, new float2(0f, 1f)), new float2(math.distance(At(0), At(1)), math.length(deep)) * 0.5f);
                AddUnder(path, inTunnel, bounds, reach, footprint, (MapSession.HasMap ? MapSession.GroundHeight(centre.x, centre.y) : 0f) + g.HeightM, obstacles);
            }
        }
    }
}
