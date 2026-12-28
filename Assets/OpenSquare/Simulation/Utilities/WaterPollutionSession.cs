using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Sewage in the rivers, lakes and sea of the game in progress (issue #114):
    /// the <see cref="SurfaceWaterPollution"/> model over the open map's saved
    /// <c>water-pollution</c> number layer (saved by <c>core.number-layers</c>,
    /// so there is no save section of its own). The utility system steps it
    /// after each drainage solve and reads it for intakes and the shore.
    /// </summary>
    public static class WaterPollutionSession
    {
        static SurfaceWaterPollution s_Model;
        static TerrainMap s_Map;
        static RiverFlow s_Flow;
        static uint s_WaterRevision;

        /// <summary>The model over the open map; null without a map.</summary>
        public static SurfaceWaterPollution Current
        {
            get
            {
                TerrainMap map = MapSession.Current;
                if (map == null) return null;

                // Asked for each time: a lookup, and a load or a changed cell size hands back another layer object.
                NumberLayer layer = SurfaceWaterPollution.LayerOf(map.NumberLayers);
                // So do the rivers, whose flows the dirt mixes into.
                RiverFlow flow = RiverFlowSession.Current;
                if (s_Model == null || s_Map != map || s_Flow != flow || s_Model.Layer != layer)
                {
                    s_Map = map;
                    s_Flow = flow;
                    var lakes = map.WaterSource as ILakeSource;
                    s_Model = new SurfaceWaterPollution(layer, (x, z) => map.WaterSurfaceAt(new float2(x, z)),
                        flow == null ? null : new RiverCourse(flow), (x, z) => StillAt(map, lakes, x, z));
                    s_WaterRevision = map.WaterRevision;
                }
                else if (s_WaterRevision != map.WaterRevision)
                {
                    // Play-time water rose or fell (issue #392): read where the water is again.
                    s_WaterRevision = map.WaterRevision;
                    s_Model.ForgetWater();
                }

                return s_Model;
            }
        }

        /// <summary>Whether a lake or a dam's reservoir stands over a point, so a river's line there carries nothing on (issue #1814).</summary>
        static bool StillAt(TerrainMap map, ILakeSource lakes, float x, float z)
        {
            if (lakes != null ? lakes.LakeAt(map.Definition, new float2(x, z)) >= 0 : map.InLakeOutline(x, z)) return true;
            int body = map.PlayWaterBodyAt(x, z).body;
            return body != 0 && map.PlayWater.Get(body).Kind == WaterBodyKind.Reservoir;
        }

        /// <summary>Raw sewage in the water by an intake at a point, parts per million (0 without a map or water).</summary>
        public static float AtIntake(float3 position, float size)
        {
            SurfaceWaterPollution model = Current;
            return model == null ? 0f : model.ConcentrationNear(position.x, position.z, SurfaceWaterPollution.ReachM + size * 0.5f);
        }

        /// <summary>Moves the water on by <paramref name="seconds"/> with these spills.</summary>
        public static void Step(long seconds, IReadOnlyList<WaterSpill> spills) => Current?.Step(seconds, spills);

        /// <summary>Dirty water spoils the shore: adds it to the sanitation sources as the overflow nuisance.</summary>
        public static void AddShores(SanitationSources sources)
        {
            SurfaceWaterPollution model = Current;
            if (model == null) return;
            foreach ((float x, float z, float ppm) in model.CellsAbove(SurfaceWaterPollution.BathingLimitPpm))
            {
                sources.AddOverflow(x, z, SurfaceWaterPollution.ShoreNuisancePermille(ppm), SurfaceWaterPollution.ShoreReachM);
            }
        }

        /// <summary>Forget the model (a new game, tests); the layer itself belongs to the map.</summary>
        public static void Reset()
        {
            s_Model = null;
            s_Map = null;
            s_Flow = null;
            s_WaterRevision = 0;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();
    }
}
