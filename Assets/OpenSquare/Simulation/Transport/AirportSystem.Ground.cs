using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The ground under what is added to an airport that stands already (issue #1703). A new airport needs its whole
    /// outline free (<see cref="AirportEditor.CheckSite"/>). One that stands is asked only about the ground its new parts
    /// use (<see cref="TakenGround"/>): its outline is a rectangle that grows with every part, over the road at its own
    /// forecourt too, and roads may cross the empty ground inside it.
    /// </summary>
    public static partial class AirportEditor
    {
        /// <summary>Whether a plot lies on an airport's grounds, wholly or in part (issue #1728, <see cref="Airport.GroundsMeet"/>): nothing new grows there.</summary>
        public static bool GroundsHold(EntityManager em, in Rect2 plot)
        {
            IReadOnlyList<Airport> airports = Book(em).All;
            if (airports.Count == 0) return false;
            var area = new AirportArea(plot.Centre.x, plot.Centre.y, plot.Forward.x, plot.Forward.y, plot.HalfSize.x, plot.HalfSize.y);
            foreach (Airport a in airports)
            {
                if (a.GroundsMeet(area)) return true;
            }

            return false;
        }

        /// <summary>Whether a part of a layout is not in <paramref name="self"/> yet (all of a new airport's are).</summary>
        static bool IsNew(Airport self, int partId) => self?.Plan == null || self.Plan.Find(partId) == null;

        /// <summary>The ground the parts <paramref name="self"/> has not got yet would use.</summary>
        static List<TakenGround> AddedGround(AirportLayout layout, Airport self)
        {
            var added = new List<TakenGround>();
            foreach (AirportPart p in layout.Plan.Parts)
            {
                if (!IsNew(self, p.Id)) continue;
                added.AddRange(TakenGround.Of(layout, p.Id));
                // What planes may roll over is no obstacle to them, but it does not stand in a street or a house either.
                if (TakenGround.RolledOver(p) is TakenGround loose) added.Add(loose);
            }

            return added;
        }

        /// <summary>Why the parts an airport would get may not stand on their ground (untranslated), or null: the map's edge, water, protected land, a surface road, a building, a utility or a facility there.</summary>
        static string AddedGroundRefusal(EntityManager em, AirportLayout layout, bool editor, Airport self)
        {
            List<TakenGround> added = AddedGround(layout, self);
            if (added.Count == 0) return null;
            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                foreach (TakenGround g in added)
                {
                    foreach (float2 p in Samples(g))
                    {
                        if (!map.Definition.Contains(p)) return Translations.Mark("Outside the map.");
                        if (map.IsWater(p)) return Translations.Mark("An airport cannot stand in the water.");
                        if (ProtectedAreas.BuildingRefusal(map, p, ProtectedBuilding.Transport, editor) is string refusal) return refusal;
                    }
                }
            }

            if (RoadOver(em, added)) return Translations.Mark("A road or railway runs through it.");
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in buildings)
                {
                    if (Over(added, b.Plot)) return Translations.Mark("Buildings are in the way.");
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> works = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                foreach (UtilityFacility f in works)
                {
                    float size = UtilityCatalog.Facility(f.Type.ToString())?.Size ?? 0f;
                    var r = new Rect2(f.Position.xz, new float2(math.sin(f.Yaw), math.cos(f.Yaw)), new float2(size, size) * 0.5f);
                    if (size > 0f && Over(added, r)) return Translations.Mark("Something else stands here.");
                }
            }

            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || (type.Kind == TransportFacilityKind.RailStation && InTerminal(layout.Plan, f.Position.xz))) continue;   // the terminal's own (#1416)
                if (Over(added, f.Footprint(type))) return Translations.Mark("Something else stands here.");
            }

            return null;
        }

        /// <summary>Whether the parts <paramref name="self"/> would get lie over a part of a goods terminal (#1363).</summary>
        internal static bool AddedOverGoods(EntityManager em, AirportLayout layout, Airport self)
        {
            if (layout.Plan == null) return false;
            List<TakenGround> added = AddedGround(layout, self);
            if (added.Count == 0) return false;
            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (TakenGround g in added) box = new float4(math.min(box.xy, new float2(g.MinX, g.MinZ)), math.max(box.zw, new float2(g.MaxX, g.MaxZ)));
            return Freight.FreightQueries.PartOn(em, box, r => Over(added, r));
        }

        /// <summary>Points over a piece of ground: its own, and a grid inside its bounds, closer on a small one.</summary>
        static IEnumerable<float2> Samples(TakenGround g)
        {
            foreach ((float x, float z) in g.Points) yield return new float2(x, z);
            float step = math.clamp(math.max(g.MaxX - g.MinX, g.MaxZ - g.MinZ) / 40f, 10f, 50f);
            for (float z = g.MinZ + step * 0.5f; z < g.MaxZ; z += step)
            {
                for (float x = g.MinX + step * 0.5f; x < g.MaxX; x += step)
                {
                    if (g.DistanceTo(x, z) <= 0f) yield return new float2(x, z);
                }
            }
        }

        /// <summary>Whether a footprint lies over any of the ground; only touching it is beside it.</summary>
        static bool Over(List<TakenGround> ground, Rect2 r)
        {
            const float inset = 0.1f;
            float4 box = r.Bounds();
            r.HalfSize = math.max(r.HalfSize - inset, 0.1f);
            foreach (TakenGround g in ground)
            {
                if (g.MaxX < box.x || g.MinX > box.z || g.MaxZ < box.y || g.MinZ > box.w) continue;
                foreach ((float x, float z) in g.Points)
                {
                    if (r.Contains(new float2(x, z))) return true;
                }

                int across = math.max(1, (int)math.ceil(r.HalfSize.x * 2f / 3f)), along = math.max(1, (int)math.ceil(r.HalfSize.y * 2f / 3f));
                for (int j = 0; j <= along; j++)
                {
                    for (int i = 0; i <= across; i++)
                    {
                        float2 q = r.Point(r.HalfSize * new float2(2f * i / across - 1f, 2f * j / along - 1f));
                        if (g.Reaches(q.x, q.y, 0.01f)) return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Whether a surface road or railway (not one in a tunnel) runs over any of the ground, as <see cref="OverlapsSurfaceRoad"/> asks of a footprint.</summary>
        static bool RoadOver(EntityManager em, List<TakenGround> ground)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (em.HasComponent<RoadTunnel>(e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float half = SegmentCrossSection.HalfWidth(em, e);
                float4 b = s.Curve.BoundsXZ();
                foreach (TakenGround g in ground)
                {
                    if (g.MaxX < b.x - half || g.MinX > b.z + half || g.MaxZ < b.y - half || g.MinZ > b.w + half) continue;
                    int samples = math.max(2, (int)math.ceil(s.Length / 2f));
                    for (int i = 0; i <= samples; i++)
                    {
                        float2 p = s.Curve.Position(i / (float)samples).xz;
                        if (g.Reaches(p.x, p.y, half)) return true;
                    }
                }
            }

            return false;
        }
    }
}
