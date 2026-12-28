using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Builds and removes cable car lines (issue #196): the player picks the
    /// stations, <see cref="RopewayLayout"/> puts the towers where the ground
    /// needs them, and the line is kept as built. Every change bumps
    /// <see cref="RopewayNetwork.Version"/>.
    /// </summary>
    public static class RopewayEditor
    {
        /// <summary>The feature a scenario locks cable cars with.</summary>
        public const string Feature = Features.TransportPrefix + "cable_car";

        /// <summary>A tower's footprint, metres a side.</summary>
        public const float TowerFootprint = 4f;

        public static Entity GetOrCreateNetwork(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(RopewayNetwork));
            if (query.TryGetSingletonEntity<RopewayNetwork>(out Entity e))
            {
                return e;
            }

            e = em.CreateEntity(typeof(RopewayNetwork));
            em.SetComponentData(e, new RopewayNetwork { NextNumber = 1 });
            em.SetName(e, "RopewayNetwork");
            return e;
        }

        public static RopewayNetwork GetNetwork(EntityManager em) => em.GetComponentData<RopewayNetwork>(GetOrCreateNetwork(em));

        /// <summary>The version of the cable cars; 0 before any exist.</summary>
        public static uint Version(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(RopewayNetwork));
            return query.TryGetSingleton(out RopewayNetwork n) ? n.Version : 0u;
        }

        /// <summary>Tells the views a line changed (renamed).</summary>
        public static void Touch(EntityManager em) => Bump(em);

        static void Bump(EntityManager em)
        {
            Entity e = GetOrCreateNetwork(em);
            RopewayNetwork n = em.GetComponentData<RopewayNetwork>(e);
            n.Version++;
            em.SetComponentData(e, n);
        }

        /// <summary>Every cable car line, by number.</summary>
        public static List<(Entity entity, CableCarLine line)> Lines(EntityManager em)
        {
            var list = new List<(Entity, CableCarLine)>();
            using (var query = em.CreateEntityQuery(typeof(CableCarLine)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    list.Add((e, em.GetComponentData<CableCarLine>(e)));
                }
            }

            list.Sort((a, b) => a.Item2.Number.CompareTo(b.Item2.Number));
            return list;
        }

        /// <summary>A line's stations and towers, in order.</summary>
        public static List<RopewaySupport> Supports(EntityManager em, Entity line)
        {
            var list = new List<RopewaySupport>();
            if (!em.HasBuffer<CableCarSupport>(line))
            {
                return list;
            }

            foreach (CableCarSupport s in em.GetBuffer<CableCarSupport>(line, true))
            {
                list.Add(new RopewaySupport(s.Position.x, s.Position.y, s.Position.z, s.Station, s.Angle, s.Turning));
            }

            return list;
        }

        /// <summary>The ground under the rope: the terrain, or the water over it (0 without a map).</summary>
        public static float Ground(float x, float z)
        {
            if (!MapSession.HasMap)
            {
                return 0f;
            }

            float ground = MapSession.GroundHeight(x, z);
            float water = MapSession.Current.WaterSurfaceAt(new float2(x, z));
            return float.IsNaN(water) ? ground : math.max(ground, water);
        }

        /// <summary>Lays out a line through stations on the ground as it is now.</summary>
        public static RopewayLayout Plan(RopewayType type, IReadOnlyList<float3> stations) => Plan(type, stations, null);

        /// <summary>
        /// Lays out a line through points on the ground as it is now (issue
        /// #1144): <paramref name="isStation"/> says which are stations and
        /// which bends (a turning tower or an angle station without
        /// passengers); null when every point is a station.
        /// </summary>
        public static RopewayLayout Plan(RopewayType type, IReadOnlyList<float3> points, IReadOnlyList<bool> isStation)
        {
            var waypoints = new List<RopewayWaypoint>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                waypoints.Add(new RopewayWaypoint(points[i].x, points[i].z, isStation == null || i >= isStation.Count || isStation[i]));
            }

            return RopewayLayout.Plan(type, waypoints, Ground);
        }

        /// <summary>The footprint of support <paramref name="i"/> of a layout, a station of either kind: its long side along the line, from the support before to the one after.</summary>
        public static Rect2 BuildingFootprint(RopewayType type, IReadOnlyList<RopewaySupport> supports, int i)
        {
            RopewaySupport before = supports[math.max(0, i - 1)], after = supports[math.min(supports.Count - 1, i + 1)];
            float2 d = new float2(after.X - before.X, after.Z - before.Z);
            float2 forward = math.lengthsq(d) > 1e-6f ? math.normalize(d) : new float2(0f, 1f);
            return new Rect2(new float2(supports[i].X, supports[i].Z), forward, new float2(type.StationWidth, type.StationLength) * 0.5f);
        }

        /// <summary>A station's footprint: its long side along the line (from the station before to the one after).</summary>
        public static Rect2 StationFootprint(RopewayType type, IReadOnlyList<float3> stations, int i)
        {
            float2 from = stations[math.max(0, i - 1)].xz, to = stations[math.min(stations.Count - 1, i + 1)].xz;
            float2 d = to - from;
            float2 forward = math.lengthsq(d) > 1e-6f ? math.normalize(d) : new float2(0f, 1f);
            return new Rect2(stations[i].xz, forward, new float2(type.StationWidth, type.StationLength) * 0.5f);
        }

        /// <summary>
        /// Why a line cannot be built through these stations (English, marked
        /// for translation), or null; <paramref name="layout"/> is how it would be laid out.
        /// </summary>
        public static string Check(EntityManager em, RopewayType type, IReadOnlyList<float3> stations, bool editor, out RopewayLayout layout) =>
            Check(em, type, stations, null, editor, out layout);

        /// <summary>
        /// Why a line cannot be built through these points, stations and bends
        /// (<paramref name="isStation"/>; null: every point a station; issue
        /// #1144), or null; <paramref name="layout"/> is how it would be laid out.
        /// </summary>
        public static string Check(EntityManager em, RopewayType type, IReadOnlyList<float3> points, IReadOnlyList<bool> isStation, bool editor, out RopewayLayout layout)
        {
            layout = null;
            if (type == null)
            {
                return Translations.Mark("Unknown cable car type.");
            }

            if (FeatureGate.Refusal(em, Feature, editor) is string locked)
            {
                return locked;
            }

            layout = Plan(type, points, isStation);
            if (!layout.Ok)
            {
                return layout.Problem;
            }

            var taken = new List<Rect2>();
            foreach ((Entity e, CableCarLine other) in Lines(em))
            {
                RopewayType otherType = RopewayCatalog.Type(other.TypeId);
                if (otherType == null)
                {
                    continue;
                }

                List<RopewaySupport> built = Supports(em, e);
                for (int i = 0; i < built.Count; i++)
                {
                    if (built[i].Building) taken.Add(BuildingFootprint(otherType, built, i));
                }
            }

            // Every station, with passengers or without (an angle station, #1144).
            List<RopewaySupport> planned = layout.Supports;
            for (int i = 0; i < planned.Count; i++)
            {
                if (!planned[i].Building)
                {
                    continue;
                }

                var at = new float2(planned[i].X, planned[i].Z);
                Rect2 footprint = BuildingFootprint(type, planned, i);
                if (MapSession.HasMap)
                {
                    string refusal = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(MapSession.Current, at, Core.Terrain.Layers.ProtectedBuilding.Transport, editor);
                    if (refusal != null)
                    {
                        return refusal;
                    }

                    if (MapSession.Current.IsWater(at))
                    {
                        return Translations.Mark("A station cannot stand in water.");
                    }
                }

                if (TransportEditor.OverlapsRoad(em, footprint) || TransportEditor.OverlapsBuilding(em, footprint) || TransportEditor.OverlapsUtility(em, footprint))
                {
                    return Translations.Mark("Something is in the way of a station.");
                }

                if (Freight.FreightZones.BuildingRefusal(em, footprint) is string goods) return goods; // #1363
                foreach (Rect2 t in taken)
                {
                    if (Rect2.Overlap(footprint, t))
                    {
                        return Translations.Mark("Something is in the way of a station.");
                    }
                }
            }

            foreach (RopewaySupport s in layout.Supports)
            {
                if (s.Building)
                {
                    continue;
                }

                var footprint = new Rect2(new float2(s.X, s.Z), new float2(0f, 1f), new float2(TowerFootprint, TowerFootprint) * 0.5f);
                if (TransportEditor.OverlapsRoad(em, footprint) || TransportEditor.OverlapsBuilding(em, footprint))
                {
                    return Translations.Mark("A tower would stand on a road or a building.");
                }

                if (Freight.FreightZones.BuildingRefusal(em, footprint) is string goods) return goods; // #1363

                if (MapSession.HasMap && MapSession.Current.IsWater(new float2(s.X, s.Z)))
                {
                    return Translations.Mark("A tower would stand in water: move the stations so the rope spans it.");
                }
            }

            if (Roads.OtherLines.RoadRefusal(em, Roads.OtherLines.Of(type, layout.Supports)) is string road) return road; // #1765
            return HeightRefusal(em, type, points, layout);
        }

        /// <summary>A tower's head above the rope where the type has no tower model, metres.</summary>
        public const float TowerHeadAboveRope = 2f;

        /// <summary>A station's roof above the rope where the type has no station model, metres (the bullwheel's housing).</summary>
        public const float StationRoofAboveRope = 4f;

        /// <summary>
        /// Why a line laid out so may not be built under the height limits
        /// (issue #573), with the wording the service tool gives a building, or
        /// null: each station as a building on its footprint (its model's
        /// height, or the rope's plus a roof), each tower to its head (its
        /// model's height over its foot, the rope <see cref="RopewayType.TowerHeight"/>
        /// up that model), and the rope from support to support, the cabins
        /// hanging below it. A ski lift is a cable car of another kind, checked the same.
        /// </summary>
        public static string HeightRefusal(EntityManager em, RopewayType type, IReadOnlyList<float3> stations, RopewayLayout layout)
        {
            if (!MapSession.HasMap || MapSession.Current.HeightLimits.IsEmpty || type == null || layout == null) return null;
            float stationHeight = OpenSquare.Simulation.Roads.OverheadStructures.ModelHeight(type.StationAsset, type.StationRopeHeight + StationRoofAboveRope);
            // Each station of either kind (#1144) where the layout puts it.
            for (int i = 0; i < layout.Supports.Count; i++)
            {
                if (layout.Supports[i].Building && OpenSquare.Simulation.Roads.OverheadStructures.FootprintHeightLimitRefusal(BuildingFootprint(type, layout.Supports, i), stationHeight) is string station)
                {
                    return station;
                }
            }

            float head = math.max(0f, OpenSquare.Simulation.Roads.OverheadStructures.ModelHeight(type.TowerAsset, type.TowerHeight + TowerHeadAboveRope) - type.TowerHeight);
            var rope = new List<(float x, float z, float top)>(layout.Supports.Count);
            foreach (RopewaySupport s in layout.Supports)
            {
                rope.Add((s.X, s.Z, s.Y));
                if (s.Building)
                {
                    continue;
                }

                // The tower's foot is wherever the rope's height less the tower's is; its head stands above the rope.
                var footprint = new Rect2(new float2(s.X, s.Z), new float2(0f, 1f), new float2(TowerFootprint, TowerFootprint) * 0.5f);
                float foot = s.Y - type.TowerHeight;
                if (OpenSquare.Simulation.Roads.OverheadStructures.HeightLimitRefusal(MapSession.Current, footprint, foot, type.TowerHeight + head) is string tower)
                {
                    return tower;
                }
            }

            return OpenSquare.Simulation.Roads.OverheadStructures.LineHeightRefusal(rope, type.RopeGauge * 0.5f + 1.5f);
        }

        /// <summary>
        /// Builds a cable car line through stations (in order); returns it, or
        /// Entity.Null with the reason. <paramref name="costCents"/> is what it
        /// cost (0 in the scenario editor).
        /// </summary>
        public static Entity AddLine(EntityManager em, string typeId, IReadOnlyList<float3> stations, bool editor, out string reason, out long costCents) =>
            AddLine(em, typeId, stations, null, editor, out reason, out costCents);

        /// <summary>Builds a cable car line through stations and bends (<paramref name="isStation"/>; null: every point a station; issue #1144).</summary>
        public static Entity AddLine(EntityManager em, string typeId, IReadOnlyList<float3> points, IReadOnlyList<bool> isStation, bool editor, out string reason, out long costCents)
        {
            costCents = 0;
            RopewayType type = RopewayCatalog.Type(typeId);
            reason = Check(em, type, points, isStation, editor, out RopewayLayout layout);
            if (reason != null)
            {
                return Entity.Null;
            }

            Entity networkEntity = GetOrCreateNetwork(em);
            RopewayNetwork network = em.GetComponentData<RopewayNetwork>(networkEntity);
            int number = math.max(1, network.NextNumber);
            network.NextNumber = number + 1;
            em.SetComponentData(networkEntity, network);

            costCents = editor ? 0 : layout.BuildCents(type);
            Entity e = em.CreateEntity(typeof(CableCarLine));
            PersistentIds.Assign(em, e);
            em.SetComponentData(e, new CableCarLine { Number = number, Type = new FixedString32Bytes(type.Id), CostCents = costCents });
            DynamicBuffer<CableCarSupport> supports = em.AddBuffer<CableCarSupport>(e);
            foreach (RopewaySupport s in layout.Supports)
            {
                supports.Add(new CableCarSupport { Position = new float3(s.X, s.Y, s.Z), Station = s.Station, Angle = s.Angle, Turning = s.Turning });
            }

            MoverFares.SetDefault(em, e, TransitMode.CableCar); // #1554
            Bump(em);
            return e;
        }

        public static Entity FindLine(EntityManager em, int number)
        {
            foreach ((Entity e, CableCarLine line) in Lines(em))
            {
                if (line.Number == number)
                {
                    return e;
                }
            }

            return Entity.Null;
        }

        /// <summary>The line with a station or tower within <paramref name="radius"/> of a point (the nearest), or 0.</summary>
        public static int LineNear(EntityManager em, float3 p, float radius)
        {
            int best = 0;
            float bestDistance = radius;
            foreach ((Entity e, CableCarLine line) in Lines(em))
            {
                foreach (RopewaySupport s in Supports(em, e))
                {
                    float d = math.distance(p.xz, new float2(s.X, s.Z));
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = line.Number;
                    }
                }
            }

            return best;
        }

        /// <summary>Takes a line down. Returns whether there was one.</summary>
        public static bool RemoveLine(EntityManager em, int number)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return false;
            }

            em.DestroyEntity(e);
            Bump(em);
            return true;
        }

        /// <summary>Sets a line's colour (0xRRGGBB; 0 for its number's).</summary>
        public static bool SetColour(EntityManager em, int number, int colour)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return false;
            }

            CableCarLine line = em.GetComponentData<CableCarLine>(e);
            line.Colour = colour & 0xFFFFFF;
            em.SetComponentData(e, line);
            Bump(em);
            return true;
        }

        /// <summary>What the city pays a month to run every cable car, cents.</summary>
        public static long MonthlyUpkeepCents(EntityManager em)
        {
            long total = 0;
            foreach ((Entity e, CableCarLine line) in Lines(em))
            {
                RopewayType type = RopewayCatalog.Type(line.TypeId);
                if (type == null)
                {
                    continue;
                }

                total += RopewayLayout.Of(Supports(em, e)).UpkeepYearCents(type) / 12;
                if (LineFares.Get(em, e).OnBoard) total += MoverFares.YearlyCents(em, e, TransitMode.CableCar, new RopewayRun(type, Supports(em, e)).Cabins) / 12; // a validator in each cabin (#1554)
            }

            return total;
        }
    }
}
