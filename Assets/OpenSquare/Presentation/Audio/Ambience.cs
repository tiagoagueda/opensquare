using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// The looping background sounds, mixed by what the camera sees. Each has
    /// the sound id <c>ambience.&lt;name in lower case&gt;</c> and may have a
    /// <c>ambience.&lt;name&gt;.detail</c> sound played now and then on top (a
    /// gull, a bird, a horn). The numbers are not saved anywhere; new layers go
    /// at the end.
    /// </summary>
    public enum AmbienceLayer
    {
        Wind,
        /// <summary>Surf on open coasts.</summary>
        Sea,
        /// <summary>Running water: rivers and streams.</summary>
        Water,
        /// <summary>Birds and leaves, by day.</summary>
        Birds,
        /// <summary>Crickets and frogs, at night.</summary>
        Insects,
        /// <summary>People in the streets.</summary>
        Crowd,
        Traffic,
        Industry,
        /// <summary>Rain and sleet; its detail sound is thunder, heard in storms.</summary>
        Rain,
        /// <summary>Water lapping in harbours, sheltered bays, lagoons and lakes.</summary>
        CalmWater,
    }

    /// <summary>What the city is doing at a place, for the ambience. Filled in by the systems that know.</summary>
    public interface ICityActivity
    {
        /// <summary>People outdoors near a place, 0 (nobody) to 1 (a busy shopping street).</summary>
        float People(float2 xz, in AmbienceContext context);

        /// <summary>Vehicles moving near a place, 0 to 1 (a jammed avenue).</summary>
        float Vehicles(float2 xz, in AmbienceContext context);
    }

    /// <summary>Adds what can be heard at a place to <c>levels</c> (indexed by <see cref="AmbienceLayer"/>, each 0 to 1).</summary>
    public interface IAmbienceSource
    {
        void Listen(float2 xz, in AmbienceContext context, float[] levels);
    }

    /// <summary>Things every ambience source may need while listening.</summary>
    public readonly struct AmbienceContext
    {
        public readonly TerrainMap Map;

        /// <summary>Hour of the day the sky shows, 0 to 24.</summary>
        public readonly float Hour;

        /// <summary>Rain or sleet falling, mm per hour (0 when dry, or with no weather).</summary>
        public readonly float RainRate;

        /// <summary>Wind 10 m above the ground, m/s, or NaN when there is no weather (then a mild breeze is assumed).</summary>
        public readonly float WindSpeed;

        /// <summary>1 in full daylight, 0 at night: the sky's own (<c>SkyNow.Daylight</c>), or by the hour when it was not given.</summary>
        public readonly float Daylight;

        /// <summary>Whether the camera is inside a tunnel, where nothing of the open air is heard.</summary>
        public readonly bool InTunnel;

        public AmbienceContext(TerrainMap map, float hour, float rainRate = 0f, float windSpeed = float.NaN, float daylight = float.NaN, bool inTunnel = false)
        {
            Map = map;
            Hour = hour;
            RainRate = rainRate;
            WindSpeed = windSpeed;
            // Without a sky: an hour of dawn and dusk.
            Daylight = math.saturate(float.IsNaN(daylight) ? math.min(hour - 5.5f, 20.5f - hour) : daylight);
            InTunnel = inTunnel;
        }

        /// <summary>0 when dry, 1 in a downpour (8 mm an hour or more).</summary>
        public float Raininess => math.saturate(math.sqrt(math.max(0f, RainRate) / 8f));
    }

    /// <summary>
    /// Where systems plug into the ambience. The built-in sources read the map
    /// (water, height), the land-use plan, the road network and the works near
    /// the camera (<see cref="IndustryAmbience"/>); the crowds and
    /// the traffic come from <see cref="Activity"/>, by default the people and
    /// vehicles really out (<see cref="Agents"/>).
    /// </summary>
    public static class AmbienceSources
    {
        static readonly List<IAmbienceSource> s_Extra = new List<IAmbienceSource>();

        /// <summary>The traffic's people and vehicles around the camera, counted by the ambience player.</summary>
        public static AgentActivity Agents { get; } = new AgentActivity();

        /// <summary>People and vehicles at a place: <see cref="Agents"/> unless something replaces it.</summary>
        public static ICityActivity Activity { get; set; } = Agents;

        /// <summary>Road density near places, kept up to date by the ambience player from the road network.</summary>
        public static RoadDensityGrid Roads { get; } = new RoadDensityGrid();

        /// <summary>Extra sources (a stadium, an airport) heard on top of the built-in ones.</summary>
        public static IReadOnlyList<IAmbienceSource> Extra => s_Extra;

        public static void Register(IAmbienceSource source)
        {
            if (!s_Extra.Contains(source)) s_Extra.Add(source);
        }

        public static void Unregister(IAmbienceSource source) => s_Extra.Remove(source);

        /// <summary>The built-in sources followed by the registered ones.</summary>
        public static IEnumerable<IAmbienceSource> All()
        {
            yield return TerrainAmbience.Instance;
            yield return LandUseAmbience.Instance;
            yield return ActivityAmbience.Instance;
            yield return IndustryAmbience.Instance;
            foreach (IAmbienceSource s in s_Extra) yield return s;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Extra.Clear();
            Activity = Agents;
            Agents.Grid.Clear();
            Roads.Clear();
            TerrainAmbience.Instance.BeginPass(null, 0.0);
            IndustryAmbience.Instance.Clear();
        }
    }

    /// <summary>
    /// Surf, running water and calm water from the map's water (#1932). Which
    /// it is, <see cref="OpenCoast"/> judges once for each place.
    /// </summary>
    public sealed class TerrainAmbience : IAmbienceSource
    {
        public static readonly TerrainAmbience Instance = new TerrainAmbience();

        /// <summary>Play-time water (a reservoir, a flood) moves all the time: the coasts are judged again this often at most, seconds.</summary>
        const double WaterInterval = 30.0;

        /// <summary>The map's water, read from ground as coarse as the steps asked for, so a far look needs few tiles.</summary>
        sealed class Probe : IWaterProbe
        {
            public TerrainMap Map;

            public WaterHere At(float x, float z, float step)
            {
                MapDefinition d = Map.Definition;
                var xz = new float2(x, z);
                if (!d.Contains(xz)) return WaterHere.Outside;
                int level = math.clamp((int)math.floor(math.log2(step / d.CellSize) + 0.01f), 0, Map.LevelCount - 1);
                int2 s = (int2)math.round((xz - d.Min) / Map.Spacing(level));
                float surface = Map.WaterSample(level, s.x, s.y);
                if (float.IsNaN(surface) || surface <= Map.Sample(level, s.x, s.y) + 0.05f) return WaterHere.Dry;
                return d.IsTidal(surface) ? WaterHere.Sea : WaterHere.Inland;
            }

            public bool KnownStill(float x, float z) => Map.PlayWaterBodyAt(x, z).body != 0 || Map.InLakeOutline(x, z);
        }

        readonly Probe m_Probe = new Probe();
        readonly OpenCoast m_Coast = new OpenCoast();
        readonly List<ChangedArea> m_Changed = new List<ChangedArea>();
        uint m_Ground, m_Water;
        double m_NextWater;

        /// <summary>Before each round of listening: notes a new map and changed water, and allows a few more places to be judged. <paramref name="now"/> is real time, seconds.</summary>
        public void BeginPass(TerrainMap map, double now)
        {
            if (!ReferenceEquals(map, m_Probe.Map))
            {
                m_Probe.Map = map;
                m_Coast.Clear();
                m_Ground = map?.DeltaRevision ?? 0u;
                m_Water = map?.WaterRevision ?? 0u;
                m_NextWater = now + WaterInterval;
            }

            if (map == null) return;
            if (m_Ground != map.DeltaRevision)
            {
                m_Changed.Clear();
                if (!map.Changes.Since(m_Ground, map.DeltaRevision, m_Changed) || MeetsWater(map)) m_Coast.WaterChanged();
                m_Ground = map.DeltaRevision;
            }

            if (m_Water != map.WaterRevision && now >= m_NextWater)
            {
                m_Water = map.WaterRevision;
                m_NextWater = now + WaterInterval;
                m_Coast.WaterChanged();
            }

            m_Coast.BeginPass();
        }

        /// <summary>Whether ground was changed where the map has water: a landfill, a mole, a dredged basin. Streets on dry land are not.</summary>
        bool MeetsWater(TerrainMap map)
        {
            foreach (ChangedArea a in m_Changed)
            {
                for (int i = 0; i <= 4; i++)
                {
                    for (int j = 0; j <= 4; j++)
                    {
                        if (!float.IsNaN(map.WaterSurfaceAt(new float2(math.lerp(a.MinX, a.MaxX, i / 4f), math.lerp(a.MinZ, a.MaxZ, j / 4f))))) return true;
                    }
                }
            }

            return false;
        }

        /// <summary>How much surf there is at a place, 0 to 1.</summary>
        public float Surf(float2 xz, TerrainMap map) =>
            TryWater(xz, map, out float surface) && map.Definition.IsTidal(surface) ? Coast(map).Openness(m_Probe, xz.x, xz.y) : 0f;

        static bool TryWater(float2 xz, TerrainMap map, out float surface)
        {
            surface = float.NaN;
            if (map == null || !map.Definition.Contains(xz)) return false;
            surface = map.WaterSurfaceAt(xz);
            return !float.IsNaN(surface) && surface > map.HeightAt(xz) + 0.05f;
        }

        /// <summary>The coasts of this map, also for a caller that began no pass.</summary>
        OpenCoast Coast(TerrainMap map)
        {
            if (!ReferenceEquals(map, m_Probe.Map)) BeginPass(map, 0.0);
            return m_Coast;
        }

        public void Listen(float2 xz, in AmbienceContext context, float[] levels)
        {
            TerrainMap map = context.Map;
            if (!TryWater(xz, map, out float surface)) return;
            bool sea = map.Definition.IsTidal(surface);
            float calm = sea ? 1f - Coast(map).Openness(m_Probe, xz.x, xz.y) : Coast(map).Stillness(m_Probe, xz.x, xz.y);
            levels[(int)AmbienceLayer.CalmWater] += calm;
            levels[sea ? (int)AmbienceLayer.Sea : (int)AmbienceLayer.Water] += 1f - calm;
        }
    }

    /// <summary>Nature from the land-use plan. Industry is not heard from it: land painted for a works has none yet (#1932).</summary>
    public sealed class LandUseAmbience : IAmbienceSource
    {
        public static readonly LandUseAmbience Instance = new LandUseAmbience();

        public void Listen(float2 xz, in AmbienceContext context, float[] levels)
        {
            TerrainMap map = context.Map;
            if (map == null || !map.Definition.Contains(xz) ||
                levels[(int)AmbienceLayer.Sea] + levels[(int)AmbienceLayer.Water] + levels[(int)AmbienceLayer.CalmWater] > 0f)
            {
                return;
            }

            var use = (LandUse)map.LandUsePlan.At(xz);
            float nature = use switch
            {
                LandUse.Natural => 1f,
                LandUse.Protected => 1f,
                LandUse.Park => 0.7f,
                LandUse.Agricultural => 0.6f,
                LandUse.Unplanned => 0.8f,
                LandUse.Residential => 0.25f,
                _ => 0.05f,
            };

            // Roads scare the birds away.
            nature *= 1f - 0.7f * AmbienceSources.Roads.Density(xz);
            float day = context.Daylight;
            nature *= 1f - 0.8f * context.Raininess;
            levels[(int)AmbienceLayer.Birds] += AmbienceRules.Birds(nature, day);
            levels[(int)AmbienceLayer.Insects] += AmbienceRules.Insects(nature, day);
        }
    }

    /// <summary>Crowds and traffic from <see cref="AmbienceSources.Activity"/>.</summary>
    public sealed class ActivityAmbience : IAmbienceSource
    {
        public static readonly ActivityAmbience Instance = new ActivityAmbience();

        public void Listen(float2 xz, in AmbienceContext context, float[] levels)
        {
            ICityActivity activity = AmbienceSources.Activity;
            if (activity == null || context.Map == null || !context.Map.Definition.Contains(xz))
            {
                return;
            }

            // People stay indoors in the rain.
            levels[(int)AmbienceLayer.Crowd] += math.saturate(activity.People(xz, context)) * (1f - 0.6f * context.Raininess);
            levels[(int)AmbienceLayer.Traffic] += math.saturate(activity.Vehicles(xz, context));
        }
    }

    /// <summary>
    /// The people on foot and the vehicles really out (#791), as counted into
    /// its <see cref="Grid"/>: empty streets are silent, a jam is loud.
    /// </summary>
    public sealed class AgentActivity : ICityActivity
    {
        public ActivityGrid Grid { get; } = new ActivityGrid();

        public float People(float2 xz, in AmbienceContext context) => Grid.People(xz.x, xz.y);

        public float Vehicles(float2 xz, in AmbienceContext context) => Grid.Vehicles(xz.x, xz.y);
    }

    /// <summary>
    /// Metres of road per square cell of the map, from the road network,
    /// spread to the neighbouring cells so a road is heard a little way off.
    /// </summary>
    public sealed class RoadDensityGrid
    {
        public const float CellSize = 48f;

        /// <summary>Road length in a cell (and around it) that counts as fully busy.</summary>
        public const float FullLength = 2.2f * CellSize;

        readonly Dictionary<long, float> m_Length = new Dictionary<long, float>();

        /// <summary>Road network version the grid was built from.</summary>
        public uint Version { get; private set; } = uint.MaxValue;

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public void Clear()
        {
            m_Length.Clear();
            Version = uint.MaxValue;
        }

        /// <summary>Rebuilds from road centre lines given as point lists.</summary>
        public void Rebuild(IEnumerable<IReadOnlyList<float3>> polylines, uint version)
        {
            m_Length.Clear();
            Version = version;
            foreach (IReadOnlyList<float3> line in polylines)
            {
                for (int i = 1; i < line.Count; i++)
                {
                    float2 a = line[i - 1].xz, b = line[i].xz;
                    float length = math.distance(a, b);
                    float2 mid = (a + b) * 0.5f;
                    int cx = (int)math.floor(mid.x / CellSize), cz = (int)math.floor(mid.y / CellSize);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            float share = dx == 0 && dz == 0 ? 1f : 0.35f;
                            long key = Key(cx + dx, cz + dz);
                            m_Length.TryGetValue(key, out float l);
                            m_Length[key] = l + length * share;
                        }
                    }
                }
            }
        }

        /// <summary>0 (no road near) to 1 (a dense street grid).</summary>
        public float Density(float2 xz)
        {
            if (m_Length.Count == 0)
            {
                return 0f;
            }

            m_Length.TryGetValue(Key((int)math.floor(xz.x / CellSize), (int)math.floor(xz.y / CellSize)), out float length);
            return math.saturate(length / FullLength);
        }
    }

    /// <summary>
    /// Listens around the camera: samples a grid of places on the ground,
    /// weighted towards its middle, asks every source what
    /// is heard there, and turns the sums into a volume and a stereo position
    /// per layer, depending on how high the camera is.
    /// </summary>
    public sealed class AmbienceListener
    {
        public const int Layers = 10;

        /// <summary>Places sampled along each side of the listening square.</summary>
        public int GridSize = 9;

        public readonly float[] Volume = new float[Layers];

        /// <summary>Stereo position per layer, -1 (left) to 1 (right).</summary>
        public readonly float[] Pan = new float[Layers];

        readonly float[] m_Point = new float[Layers];
        readonly float[] m_Sum = new float[Layers];
        readonly float[] m_PanSum = new float[Layers];

        /// <summary>
        /// Listens at <paramref name="focus"/> (a place on the ground: where the
        /// camera looks, or near it when it is low) with the camera <paramref name="height"/> metres
        /// above it and turned <paramref name="yawDegrees"/> (0 looks north,
        /// along +z). Fills <see cref="Volume"/> and <see cref="Pan"/>.
        /// </summary>
        public void Listen(IEnumerable<IAmbienceSource> sources, in AmbienceContext context, float3 focus, float yawDegrees, float height)
        {
            Array.Clear(m_Sum, 0, Layers);
            Array.Clear(m_PanSum, 0, Layers);
            if (context.Map == null)
            {
                Array.Clear(Volume, 0, Layers);
                Array.Clear(Pan, 0, Layers);
                return;
            }

            // In a tunnel the open air is shut out; its vehicles are heard by VehicleSoundPlayer.
            if (context.InTunnel)
            {
                Array.Clear(Volume, 0, Layers);
                return;
            }

            var list = sources as IReadOnlyList<IAmbienceSource> ?? new List<IAmbienceSource>(sources);
            float radius = ListeningRadius(height);
            float yaw = math.radians(yawDegrees);
            float2 right = new float2(math.cos(yaw), -math.sin(yaw));
            float2 forward = new float2(math.sin(yaw), math.cos(yaw));
            float totalWeight = 0f;
            int n = math.max(2, GridSize);
            for (int a = 0; a < n; a++)
            {
                for (int b = 0; b < n; b++)
                {
                    // From the middle outwards: sources that judge a few places a pass take those first (#1932).
                    int i = AmbienceRules.MiddleFirst(a, n), j = AmbienceRules.MiddleFirst(b, n);
                    float2 local = new float2(i, j) / (n - 1) * 2f - 1f; // -1..1 across, back to front
                    float weight = math.exp(-2f * math.lengthsq(local));
                    float2 xz = focus.xz + (right * local.x + forward * local.y) * radius;
                    Array.Clear(m_Point, 0, Layers);
                    for (int s = 0; s < list.Count; s++)
                    {
                        list[s].Listen(xz, context, m_Point);
                    }

                    for (int l = 0; l < Layers; l++)
                    {
                        float v = math.saturate(m_Point[l]) * weight;
                        m_Sum[l] += v;
                        m_PanSum[l] += v * local.x;
                    }

                    totalWeight += weight;
                }
            }

            float near = NearFactor(height);
            float altitude = math.max(0f, focus.y - context.Map.Definition.SeaLevel);
            for (int l = 0; l < Layers; l++)
            {
                float share = totalWeight > 0f ? m_Sum[l] / totalWeight : 0f;
                Pan[l] = m_Sum[l] > 1e-4f ? math.clamp(m_PanSum[l] / m_Sum[l] * 1.4f, -0.8f, 0.8f) : 0f;
                Volume[l] = Shape((AmbienceLayer)l, share, near);
            }

            if (Hears(list, TerrainAmbience.Instance)) HearSurfFurtherOff(context.Map, focus.xz, right, height);
            Volume[(int)AmbienceLayer.Sea] *= AmbienceRules.SurfInWind(context.WindSpeed);

            // Wind: always a breath of it, more high up, on hills and over open sea.
            float wind = 0.12f + 0.6f * (1f - near) + 0.25f * math.saturate(altitude / 800f)
                + 0.15f * math.saturate(m_Sum[(int)AmbienceLayer.Sea] / math.max(totalWeight, 1e-4f));
            if (!float.IsNaN(context.WindSpeed))
            {
                // A light breeze (4 m/s) is the level assumed without weather; calm is quieter; a gale (20 m/s) is loud everywhere.
                wind = wind * (0.4f + 0.15f * math.min(context.WindSpeed, 6f)) + 0.6f * math.smoothstep(6f, 20f, context.WindSpeed);
            }

            Volume[(int)AmbienceLayer.Wind] = math.saturate(wind);
            Pan[(int)AmbienceLayer.Wind] = 0f;

            // Rain falls everywhere in view: louder close to the ground, where the drops are heard on roofs and leaves.
            Volume[(int)AmbienceLayer.Rain] = math.saturate(context.Raininess * (0.45f + 0.55f * near));
            Pan[(int)AmbienceLayer.Rain] = 0f;
        }

        static bool Hears(IReadOnlyList<IAmbienceSource> sources, IAmbienceSource source)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                if (ReferenceEquals(sources[i], source)) return true;
            }

            return false;
        }

        /// <summary>Low down the listening square is small, but surf carries: the loudest from the rings around it counts.</summary>
        void HearSurfFurtherOff(TerrainMap map, float2 at, float2 right, float height)
        {
            float low = 1f - math.smoothstep(AmbienceRules.SurfLow, AmbienceRules.SurfHigh, height);
            if (low <= 0f) return;
            float loudest = 0f, sum = 0f, side = 0f;
            foreach (float ring in AmbienceRules.SurfRings)
            {
                float from = AmbienceRules.SurfFrom(ring);
                for (int d = 0; d < AmbienceRules.SurfDirections; d++)
                {
                    math.sincos(d * 2f * math.PI / AmbienceRules.SurfDirections, out float s, out float c);
                    var way = new float2(s, c);
                    float v = TerrainAmbience.Instance.Surf(at + way * ring, map) * from;
                    loudest = math.max(loudest, v);
                    sum += v;
                    side += v * math.dot(way, right);
                }
            }

            loudest *= low;
            if (loudest <= Volume[(int)AmbienceLayer.Sea]) return;
            Volume[(int)AmbienceLayer.Sea] = loudest;
            Pan[(int)AmbienceLayer.Sea] = math.clamp(side / sum, -0.8f, 0.8f);
        }

        /// <summary>How far around the focus the ambience listens, in metres.</summary>
        public static float ListeningRadius(float height) => math.clamp(height * 0.6f, 40f, 2500f);

        /// <summary>1 close to the ground, falling towards 0.2 as the camera rises to 2.5 km.</summary>
        public static float NearFactor(float height) => 1f - 0.8f * math.smoothstep(60f, 2500f, height);

        /// <summary>A layer's volume from the share of places where it is heard.</summary>
        static float Shape(AmbienceLayer layer, float share, float near)
        {
            // A little of a sound is already clearly heard: square root, then a layer's own scale.
            float v = math.sqrt(math.saturate(share));
            switch (layer)
            {
                case AmbienceLayer.Sea:
                    return math.saturate(v * (0.55f + 0.45f * near));
                case AmbienceLayer.Water:
                case AmbienceLayer.CalmWater:
                    return math.saturate(v * 0.8f * near);
                case AmbienceLayer.Birds:
                case AmbienceLayer.Insects:
                    return math.saturate(v * 0.8f * near * near);
                case AmbienceLayer.Crowd:
                    return math.saturate(v * near * near);
                case AmbienceLayer.Traffic:
                case AmbienceLayer.Industry:
                    // A far city is still a hum.
                    return math.saturate(v * (0.3f + 0.7f * near));
                default:
                    return v;
            }
        }
    }
}
