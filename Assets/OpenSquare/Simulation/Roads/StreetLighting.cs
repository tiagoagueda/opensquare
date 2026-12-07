using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The city's street lighting as the simulation reads it (issue #435):
    /// which roads have their lamps on (<see cref="CrossSection.Lit"/>, saved
    /// per segment), gathered into a <see cref="StreetLightMap"/> that crime
    /// and walking at night read. Kept until the roads change; null while
    /// every road is lit, so a city that never turns a lamp off pays nothing.
    /// Landmark decks are lit by their own model and count as lit.
    /// </summary>
    public static class StreetLighting
    {
        static StreetLightMap s_Map;
        static (ulong world, uint version, int segments, long revisions) s_Key = (ulong.MaxValue, 0, 0, 0);

        /// <summary>Where the streets are lit, or null when every road is.</summary>
        public static StreetLightMap Map(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            long revisions = 0;
            for (int i = 0; i < segments.Length; i++) revisions += segments[i].Revision;
            var key = (em.World != null ? em.World.SequenceNumber : 0ul, RoadNetworkEditor.GetVersion(em), segments.Length, revisions);
            if (key == s_Key) return s_Map;
            s_Key = key;

            var map = new StreetLightMap();
            for (int i = 0; i < segments.Length; i++)
            {
                if (!em.HasComponent<RoadCrossSectionInfo>(entities[i])) continue;
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                if (section.Lanes.Count == 0 || section.Network != TrackNetwork.Road) continue;
                bool lit = section.Lit || RoadNetworkEditor.IsLandmarkDeck(em, entities[i]);
                RoadSegment road = segments[i];
                int pieces = math.max(1, (int)math.ceil(road.Length / StreetLightMap.SampleMetres));
                for (int p = 0; p < pieces; p++)
                {
                    float3 a = road.Curve.Position((float)p / pieces), b = road.Curve.Position((float)(p + 1) / pieces);
                    map.AddStretch(a.x, a.z, b.x, b.z, road.Length / pieces, lit);
                }
            }

            s_Map = map.AnyUnlit ? map : null;
            return s_Map;
        }

        /// <summary>How dark the streets around a place are, 0 to 1, for crime (<c>CrimeSession.Darkness</c>'s stand-in); null when every road is lit.</summary>
        public static System.Func<float, float, float> Darkness(EntityManager em)
        {
            StreetLightMap map = Map(em);
            return map == null ? null : map.Darkness;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Map = null;
            s_Key = (ulong.MaxValue, 0, 0, 0);
        }
    }
}
