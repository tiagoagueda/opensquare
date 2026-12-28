using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>The works on a mouth of any line (#1763), for the one check of all they touch (<see cref="RoadNetworkEditor.CheckMouthGround"/>).</summary>
    internal sealed class MouthWorks
    {
        /// <summary>The tunnel is built on and the hillside put back; else a cutting is dug.</summary>
        public bool Straight;

        /// <summary>The running surface from the old mouth to the new one, points a few metres apart; metres dug out under it, and half the width of its bed.</summary>
        public List<float3> Stretch;
        public float Under, Half;

        /// <summary>The cutting gets retaining walls instead of slopes.</summary>
        public bool Walls;

        /// <summary>The bores of the tunnel, and whether trains run in it.</summary>
        public TunnelSection Bores;
        public bool Railway;

        /// <summary>The road's own segments on both sides of the mouth, those that meet the stretch at its nodes, or the line's own entity: not in its way.</summary>
        public readonly HashSet<Entity> Own = new HashSet<Entity>(), Meeting = new HashSet<Entity>();
        public Entity Line;
    }

    /// <summary>
    /// What the works on a tunnel's mouth touch (#1763): what is built on the ground they raise or dig away, to its full reach; the roads,
    /// tracks and lines that run over it; and what lies below. Asked by <see cref="PlanMouthChange"/> and <see cref="LineTunnels.PlanMouth"/>,
    /// so both when the works are quoted and when they end.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        // TRANSLATORS: Why the way to a tunnel's entrance cannot be changed: the tunnel would be built on and the hillside put back over it, and the earth would lie on a road, railway or other line beside it
        static readonly string s_WouldBury = Translations.Mark("Another road or track lies too near: the earth put back would bury it.");
        // TRANSLATORS: Why the way to a tunnel's entrance cannot be changed: the slopes of the new cutting would dig away the ground under a road, railway or other line beside it
        static readonly string s_WouldUndermine = Translations.Mark("Another road or track lies too near: the cutting would take the ground from under it.");

        /// <summary>
        /// Why the works on a mouth cannot be for what they touch, in English for the UI to translate, or null; and the price of moving the
        /// pipes and cables in the way of the tunnel built on, as a new tunnel pays it. Those over a new cutting are laid deeper with the ground.
        /// </summary>
        internal static string CheckMouthGround(EntityManager em, TerrainMap map, TunnelMouthChange change, float2 origin, MouthWorks works, out long relocateCents)
        {
            relocateCents = 0;
            if (change.Along < LeastMove || works.Stretch.Count < 2) return null;
            MouthEarth earth = EarthOf(map, change, origin, works);
            if (BuiltOn(em, earth, works)) return Translations.Mark("Buildings are in the way.");
            if (OnAirport(em, earth)) return AirportInTheWay;
            if (HarmToOthers(em, map, earth, works) is string harm) return harm;
            return Below(em, earth, works, out relocateCents);
        }

        /// <summary>The ground the works move: the hillside put back as <see cref="Refill"/> does, or the cutting as the road's or line's grading digs it.</summary>
        static MouthEarth EarthOf(TerrainMap map, TunnelMouthChange change, float2 origin, MouthWorks works)
        {
            Func<float, float, float> now = (x, z) => map.HeightAt(new float2(x, z));
            if (works.Straight)
            {
                Func<float2, float> natural = change.Natural;
                return MouthEarth.Filled(now, (x, z) => natural(new float2(x, z)), FillOf(change, origin, works.Half));
            }

            float3[] bed = works.Stretch.ToArray();
            float2 min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < bed.Length; i++)
            {
                bed[i].y -= works.Under;
                min = math.min(min, bed[i].xz);
                max = math.max(max, bed[i].xz);
            }

            Func<float2, float, float> ground = Terraformer.RoadBedGround(map, bed, works.Half, works.Walls, out float reach);
            return new MouthEarth(now, (x, z, height) => ground(new float2(x, z), height), new Vector4(min.x - reach, min.y - reach, max.x + reach, max.y + reach));
        }

        /// <summary>The strip the hillside is put back in.</summary>
        static MouthFill FillOf(TunnelMouthChange change, float2 origin, float half) =>
            new MouthFill(new Vector2(origin.x, origin.y), new Vector2(change.Way.x, change.Way.y), half, change.CoverFrom, change.Along, change.Reach);

        static float4 Box(MouthEarth earth) => new float4(earth.Bounds.X, earth.Bounds.Y, earth.Bounds.Z, earth.Bounds.W);

        /// <summary>Whether something stands on ground that moves, or over the stretch itself.</summary>
        static bool BuiltOn(EntityManager em, MouthEarth earth, MouthWorks works)
        {
            bool Hit(Rect2 r)
            {
                if (earth.MovesUnder(new Vector2(r.Centre.x, r.Centre.y), new Vector2(r.Forward.x, r.Forward.y), r.HalfSize.x, r.HalfSize.y)) return true;
                float near = math.length(r.HalfSize) + works.Half;
                for (int i = 1; i < works.Stretch.Count; i++)
                {
                    float2 a = works.Stretch[i - 1].xz, b = works.Stretch[i].xz;
                    if (FunicularLines.DistanceToSegment(r.Centre, a, b) > near) continue;
                    int steps = math.max(1, (int)math.ceil(math.distance(a, b) / 2f));
                    for (int k = 0; k <= steps; k++)
                    {
                        if (TransportEditor.DistanceToRect(r, math.lerp(a, b, k / (float)steps)) < works.Half) return true;
                    }
                }

                return false;
            }

            float4 box = Box(earth) + new float4(-works.Half, -works.Half, works.Half, works.Half);
            foreach (Rect2 r in FreightSurroundings.BuildingsIn(em, box))
            {
                if (Hit(r)) return true;
            }

            foreach ((Entity e, CableCarLine line) in RopewayEditor.Lines(em))
            {
                if (RopewayCatalog.Type(line.TypeId) == null) continue;
                foreach (RopewaySupport s in RopewayEditor.Supports(em, e))
                {
                    if (!s.Building && Hit(new Rect2(new float2(s.X, s.Z), new float2(0f, 1f), new float2(RopewayEditor.TowerFootprint, RopewayEditor.TowerFootprint) * 0.5f))) return true;
                }
            }

            return FreightQueries.PartOn(em, box, r => Hit(r));
        }

        /// <summary>Whether the ground moves under an airport's runways, taxiways, aprons or buildings.</summary>
        static bool OnAirport(EntityManager em, MouthEarth earth)
        {
            const float Every = 3f;
            foreach (Airport a in AirportEditor.Book(em).All)
            {
                foreach (TakenGround g in a.Taken)
                {
                    if (!earth.Near(g.MinX, g.MinZ, g.MaxX, g.MaxZ)) continue;
                    float x0 = math.max(g.MinX, earth.Bounds.X), z0 = math.max(g.MinZ, earth.Bounds.Y), x1 = math.min(g.MaxX, earth.Bounds.Z), z1 = math.min(g.MaxZ, earth.Bounds.W);
                    for (float z = z0; z <= z1; z += Every)
                    {
                        for (float x = x0; x <= x1; x += Every)
                        {
                            if (g.Reaches(x, z, 0.05f) && math.abs(earth.Rise(x, z)) > MouthEarth.Least) return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>Why the earth may not move for the roads, tracks and lines over it that are not the works' own, with their platforms, or null.</summary>
        static string HarmToOthers(EntityManager em, TerrainMap map, MouthEarth earth, MouthWorks works)
        {
            string Said(EarthHarm harm) => harm == EarthHarm.Buried ? s_WouldBury : harm == EarthHarm.Undermined ? s_WouldUndermine : null;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    Entity e = entities[i];
                    float4 b = segments[i].Curve.BoundsXZ();
                    // The widest road there is, and a platform beside it.
                    if (!earth.Near(b.x - 60f, b.y - 60f, b.z + 60f, b.w + 60f) || works.Own.Contains(e)) continue;
                    float half = SegmentCrossSection.HalfWidth(em, e);
                    float3[] points = RoadGrading.CurveProfile(segments[i].Curve);
                    bool[] below = em.HasComponent<RoadTunnel>(e) ? UndergroundTunnels.InTunnel(em, e, map, points) : null;
                    for (int k = 1; k < points.Length; k++)
                    {
                        if (below != null && below[k - 1] && below[k]) continue;
                        if (Said(earth.HarmTo(At(points[k - 1]), At(points[k]), half)) is string harm) return harm;
                    }

                    if (UndergroundTunnels.IsStretch(em, e)) continue;
                    foreach (Entity platform in StationQueries.PlatformsOn(em, e))
                    {
                        Platform p = em.GetComponentData<Platform>(platform);
                        PlatformExtent x = StationQueries.Extent(em, platform);
                        float beside = p.Side * (x.EdgeOffset + p.Width * 0.5f);
                        int steps = math.max(1, (int)math.ceil(p.Length / 10f));
                        Bezier3 curve = segments[i].Curve;
                        for (int k = 1; k <= steps; k++)
                        {
                            float3 from = PlatformGeometry.Beside(curve, math.lerp(x.T0, x.T1, (k - 1) / (float)steps), beside), to = PlatformGeometry.Beside(curve, math.lerp(x.T0, x.T1, k / (float)steps), beside);
                            if (Said(earth.HarmTo(At(from), At(to), p.Width * 0.5f)) is string harm) return harm;
                        }
                    }
                }
            }

            foreach ((Entity line, List<Vector3> route, float half) in LineTunnels.Surfaces(em, works.Line))
            {
                float along = 0f;
                for (int k = 1; k < route.Count; k++)
                {
                    float length = math.distance(new float2(route[k - 1].X, route[k - 1].Z), new float2(route[k].X, route[k].Z)), middle = along + length * 0.5f;
                    along += length;
                    if (works.Line != Entity.Null && OnStretch(works.Stretch, (route[k - 1] + route[k]) * 0.5f)) continue;   // monorails that share a beam
                    if (!LineTunnels.Holds(em, line, middle) && Said(earth.HarmTo(route[k - 1], route[k], half)) is string harm) return harm;
                }
            }

            return null;
        }

        static bool OnStretch(List<float3> stretch, Vector3 at)
        {
            for (int k = 1; k < stretch.Count; k++)
            {
                if (FunicularLines.DistanceToSegment(new float2(at.X, at.Z), stretch[k - 1].xz, stretch[k].xz) < 0.5f && math.abs((stretch[k - 1].y + stretch[k].y) * 0.5f - at.Y) < 1f) return true;
            }

            return false;
        }

        /// <summary>
        /// What lies below: the tunnel built on is checked against it as a new one is, with the pipes and cables under the hillside put back;
        /// a cutting may not lay anything bare.
        /// </summary>
        static string Below(EntityManager em, MouthEarth earth, MouthWorks works, out long relocateCents)
        {
            relocateCents = 0;
            float4 box = Box(earth);
            List<UndergroundVolume> there = NearRoad(WithSpatialIndex(em, () => UndergroundIndex.CollectNear(em, box, TunnelSourceReach)), box);
            var own = new HashSet<long>();
            foreach (Entity e in works.Own) own.Add(UndergroundIndex.OwnerId(em, e));
            if (works.Straight)
            {
                foreach (Entity e in works.Meeting) own.Add(UndergroundIndex.OwnerId(em, e));
            }

            var route = new List<Vector3>();
            foreach (float3 p in works.Stretch) route.Add(At(p));
            long line = works.Line != Entity.Null ? UndergroundIndex.OwnerId(em, works.Line) : 0;
            there.RemoveAll(v => (own.Contains(v.Owner.Id) && (v.Kind == UndergroundKind.Tunnel || v.Kind == UndergroundKind.UtilityLine)) || (works.Line != Entity.Null && v.Owner.Id == line)
                || (works.Railway && v.Kind == UndergroundKind.Station && v.Owner.Detail == UndergroundStations.BoxDetail && UndergroundStations.RunsThrough(v, route, works.Half)));
            if (!works.Straight)
            {
                foreach (UndergroundVolume v in there)
                {
                    if (v.Kind != UndergroundKind.UtilityLine && earth.LaysBare(v, RoadEngineering.TunnelMinCover)) return UndergroundTunnels.BlockedText(v.Owner);
                }

                return null;
            }

            var bores = new List<UndergroundVolume>();
            var owner = new UndergroundOwner(UndergroundKind.Tunnel, -1);
            for (int k = 1; k < works.Stretch.Count; k++) UndergroundTunnels.Volumes(owner, works.Stretch[k - 1], works.Stretch[k], works.Bores, bores);
            ClashVerdict verdict = ClashCheck.Judge(bores, earth.Settled(there), UndergroundKind.Tunnel);
            if (verdict.Blocked) return UndergroundTunnels.BlockedText(verdict.BlockedBy);
            relocateCents = verdict.RelocateCents;
            return null;
        }

        static Vector3 At(float3 p) => new Vector3(p.x, p.y, p.z);
    }
}
