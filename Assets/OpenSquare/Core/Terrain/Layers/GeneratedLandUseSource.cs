using System;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Sky;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain.Layers
{
    /// <summary>
    /// The land-use plan an invented map starts with (issue #956): Natural where its land cover
    /// (<see cref="LandCover"/>) is woods, heath, wetland, rock, sand or salt, unplanned elsewhere. Worked out from the seed,
    /// the ground, the geology and the map's climate whenever a tile is first read, so only the changes made since are
    /// saved, as with the geology. Forest stands, tree cover and wildfire then read it as they read a real map's.
    /// Natural land where <see cref="LandCover.ReserveAt"/> lays a reserve is planned Protected instead, and
    /// <see cref="Reserves"/> marks it a nature reserve in the protected-areas layer, as a real map's are (#956).
    /// </summary>
    public sealed class GeneratedLandUseSource : ICategorySource
    {
        readonly TerrainMap m_Map;
        readonly ProceduralHeightSource m_Source;
        readonly object m_Lock = new object();
        volatile LandCoverGround m_Ground;
        CoverClimate m_Climate;
        LandformField m_Landforms; // null for none (issue #961)

        public GeneratedLandUseSource(TerrainMap map, ProceduralHeightSource source)
        {
            m_Map = map;
            m_Source = source;
        }

        /// <summary>True when a map with these settings starts with its land cover in the plan.</summary>
        public static bool Applies(in ProceduralSettings s) => s.Woods != WoodsAmount.Bare;

        /// <summary>True when a map with these settings starts with nature reserves (#956); maps made before have none.</summary>
        public static bool HasReserves(in ProceduralSettings s) => Applies(s) && s.Reserves != ReserveAmount.None;

        ReserveSource m_Reserves;

        /// <summary>The protected-areas layer's start on this map: <see cref="ProtectedKind.Nature"/> on its reserves.</summary>
        public ICategorySource Reserves => m_Reserves ??= new ReserveSource(this);

        LandCoverGround Ground()
        {
            LandCoverGround ground = m_Ground;
            if (ground != null) return ground;
            lock (m_Lock)
            {
                if (m_Ground != null) return m_Ground;
                MapDefinition d = m_Map.Definition;
                ProceduralHeightSource source = m_Source;
                float sea = d.SeaLevel;
                ground = new LandCoverGround(d.Min.x, d.Min.y, d.Width, d.Length, (x, z) =>
                {
                    float h = source.GroundAt(d, new float2(x, z), out float surface);
                    return (h - sea, !float.IsNaN(surface) || h < sea);
                });
                bool geographic = d.IsGeographic;
                Climate climate = ClimateCatalog.ForMap(m_Map.Climate, m_Map.ClimateName,
                    geographic ? d.CentreLatitude : ClimateCatalog.DefaultLatitude, geographic ? d.CentreLongitude : ClimateCatalog.DefaultLongitude);
                m_Climate = CoverClimate.From(climate);
                m_Landforms = source.LandformsFor(d);
                m_Ground = ground;
                return ground;
            }
        }

        /// <summary>The cover at a point of the map.</summary>
        public LandCoverKind CoverAt(float x, float z)
        {
            LandCoverGround g = Ground();
            ProceduralSettings s = m_Source.Settings;
            float height = g.HeightAt(x, z), grade = g.GradeAt(x, z);
            GeologyUnit unit = m_Map.GeologyGenerator.UnitAt(x, z);
            float fertility = SoilFertility.ParentMaterial(unit) * SoilFertility.SlopeFactor(grade)
                              * SoilFertility.ClimateFactor(m_Climate.MeanTemperature - 0.0065f * (height - m_Climate.StationHeight), m_Climate.Precipitation);
            float water = g.WaterDistanceAt(x, z);
            LandCoverKind kind = LandCover.At(x, z, s.Seed, s.Woods, m_Climate, height, grade, water, fertility, unit, g.WaterAt(x, z));
            // Dunes, pans, young lava and swamps (issue #961) lie over what the climate alone would grow.
            return m_Landforms == null ? kind : m_Landforms.CoverAt(x, z, height + m_Map.Definition.SeaLevel, grade, water, kind);
        }

        /// <summary>True where the land at a point is natural and lies in a nature reserve.</summary>
        public bool ReserveAt(float x, float z) => PlanAt(x, z) == (byte)LandUse.Protected;

        byte PlanAt(float x, float z)
        {
            byte plan = LandCover.PlanClass(CoverAt(x, z));
            if (plan != (byte)LandUse.Natural) return plan;
            ProceduralSettings s = m_Source.Settings;
            if (s.Reserves == ReserveAmount.None) return plan;
            MapDefinition d = m_Map.Definition;
            return LandCover.ReserveAt(x, z, s.Seed, s.Reserves, d.Min.x, d.Min.y, d.Width, d.Length) ? (byte)LandUse.Protected : plan;
        }

        public void FillTile(CategoryLayer layer, TileKey key, byte[] cells) => Fill(layer, key, cells, false);

        void Fill(CategoryLayer layer, TileKey key, byte[] cells, bool reserves)
        {
            int size = CategoryLayer.Size;
            int i0 = key.X * size, j0 = key.Z * size;
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    float2 p = layer.CellPosition(key.Level, math.min(i0 + i, layer.CellsX(key.Level) - 1), math.min(j0 + j, layer.CellsZ(key.Level) - 1));
                    byte plan = PlanAt(p.x, p.y);
                    cells[j * size + i] = !reserves ? plan : plan == (byte)LandUse.Protected ? (byte)ProtectedKind.Nature : (byte)0;
                }
            }
        }

        public void Dispose() { }

        sealed class ReserveSource : ICategorySource
        {
            readonly GeneratedLandUseSource m_Owner;
            public ReserveSource(GeneratedLandUseSource owner) => m_Owner = owner;
            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells) => m_Owner.Fill(layer, key, cells, true);
            public void Dispose() { }
        }
    }
}
