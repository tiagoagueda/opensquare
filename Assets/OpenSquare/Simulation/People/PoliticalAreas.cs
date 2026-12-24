using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// The town's areas for politics (issues #756 and #757): the districts the
    /// players drew on the map, and the named streets, whose longest and
    /// busiest gives an automatic neighbourhood its name.
    /// <c>PoliticsSystem</c> installs it in <see cref="PoliticsSession.Services"/>;
    /// main thread only. Everything it reads is the simulation's and saved, and
    /// lengths are added as whole centimetres, so every machine reads the same.
    /// </summary>
    public sealed class PoliticalAreas : IPoliticalAreas
    {
        public PoliticalAreas(World world)
        {
            World = world;
        }

        /// <summary>The simulation world whose streets give the names.</summary>
        public World World { get; }

        public int DistrictAt(MapPoint at)
        {
            if (!MapSession.HasMap) return 0;
            byte d = DistrictLayer.At(MapSession.Current, new float2(at.X, at.Z));
            return MapSession.Current.Districts.Contains(d) ? (int)d : 0;
        }

        public string DistrictName(int district) =>
            MapSession.HasMap && district > 0 && district <= byte.MaxValue ? MapSession.Current.Districts.Find((byte)district)?.Name : null;

        public void MainStreets(IReadOnlyList<MapPoint> centres, int reachM, string[] names)
        {
            Array.Clear(names, 0, names.Length);
            if (World == null || !World.IsCreated || centres.Count == 0) return;
            EntityManager em = World.EntityManager;
            var lengths = new Dictionary<string, long>[centres.Count];
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadName>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in segments)
            {
                RoadClass kind = em.HasComponent<RoadCrossSectionInfo>(e) ? em.GetComponentData<RoadCrossSectionInfo>(e).Class : RoadClass.Local;
                int weight = kind == RoadClass.Motorway || kind == RoadClass.Trunk ? 0 : kind == RoadClass.Arterial ? 3 : kind == RoadClass.Collector ? 2 : 1;
                if (weight == 0) continue; // a through road names no neighbourhood
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float3 middle = s.Curve.Position(0.5f);
                string name = null;
                for (int i = 0; i < centres.Count; i++)
                {
                    if (math.abs(middle.x - centres[i].X) > reachM || math.abs(middle.z - centres[i].Z) > reachM) continue;
                    name ??= em.GetComponentData<RoadName>(e).Value.ToString();
                    if (name.Length == 0) break;
                    lengths[i] ??= new Dictionary<string, long>(StringComparer.Ordinal);
                    lengths[i].TryGetValue(name, out long length);
                    lengths[i][name] = length + weight * (long)math.round(s.Length * 100f);
                }
            }

            for (int i = 0; i < centres.Count; i++)
            {
                if (lengths[i] == null) continue;
                long best = -1;
                foreach (KeyValuePair<string, long> street in lengths[i])
                {
                    if (street.Value < best || (street.Value == best && string.CompareOrdinal(street.Key, names[i]) > 0)) continue;
                    best = street.Value;
                    names[i] = street.Key;
                }
            }
        }
    }
}
