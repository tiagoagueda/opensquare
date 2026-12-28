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
        readonly TerrainMap m_Map; // null for a picture of a map not made yet
        readonly MapDefinition m_Definition;
        readonly string m_ClimateName;
        readonly ProceduralHeightSource m_Source;
        GeologyGenerator m_Geology;
        readonly object m_Lock = new object();
        volatile LandCoverGround m_Ground;
        CoverClimate m_Climate;
        LandformField m_Landforms; // null for none (issue #961)

        public GeneratedLandUseSource(TerrainMap map, ProceduralHeightSource source)
        {
            m_Map = map;
            m_Definition = map.Definition;
            m_Source = source;
        }

        /// <summary>
        /// The cover of a map not made yet, for its picture on the New game page (issue #1822): it needs no tiles, so it
        /// may be read on any thread. The rock is the map's (<see cref="TerrainMap.GeologyGenerator"/>), reckoned from the
        /// cover's own coarse ground.
        /// </summary>
        public GeneratedLandUseSource(in MapDefinition definition, ProceduralHeightSource source, string climateName)
        {
            m_Definition = definition;
            m_ClimateName = climateName;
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
                MapDefinition d = m_Definition;
                ProceduralHeightSource source = m_Source;
                float sea = d.SeaLevel;
                ground = new LandCoverGround(d.Min.x, d.Min.y, d.Width, d.Length, (x, z) =>
                {
                    float h = source.GroundAt(d, new float2(x, z), out float surface);
                    return (h - sea, !float.IsNaN(surface) || h < sea);
                });
                bool geographic = d.IsGeographic;
                Climate climate = ClimateCatalog.ForMap(m_Map?.Climate, m_Map != null ? m_Map.ClimateName : m_ClimateName,
                    geographic ? d.CentreLatitude : ClimateCatalog.DefaultLatitude, geographic ? d.CentreLongitude : ClimateCatalog.DefaultLongitude);
                m_Climate = CoverClimate.From(climate);
                m_Landforms = source.LandformsFor(d);
                if (m_Map == null)
                {
                    LandCoverGround coarse = ground;
                    m_Geology = new GeologyGenerator(GeologyLayer.SeedFor(source.Settings), sea, (x, z) => coarse.HeightAt(x, z) + sea)
                    {
                        // As TerrainMap.GeologyGenerator has them: the uplands reckoned from the base elevation, and the landforms' rock.
                        Base = source.Settings.Shape >= 3 ? Math.Max(0f, source.Settings.BaseElevation) : 0f,
                        Landforms = m_Landforms == null ? null : (Func<float, float, float, GeologyUnit, GeologyUnit>)m_Landforms.UnitAt,
                    };
                }

                m_Ground = ground;
                return ground;
            }
        }

        /// <summary>The map's climate as the cover reads it.</summary>
        public CoverClimate CoverClimate
        {
            get
            {
                Ground();
                return m_Climate;
            }
        }

        /// <summary>The cover at a point of the map.</summary>
        public LandCoverKind CoverAt(float x, float z) => CoverAt(x, z, out _);

        LandCoverKind CoverAt(float x, float z, out byte bareCell)
        {
            bareCell = 0;
            LandCoverGround g = Ground();
            ProceduralSettings s = m_Source.Settings;
            float height = g.HeightAt(x, z), grade = g.GradeAt(x, z);
            GeologyUnit unit = (m_Geology ?? m_Map.GeologyGenerator).UnitAt(x, z);
            float fertility = SoilFertility.ParentMaterial(unit) * SoilFertility.SlopeFactor(grade)
                              * SoilFertility.ClimateFactor(m_Climate.MeanTemperature - 0.0065f * (height - m_Climate.StationHeight), m_Climate.Precipitation);
            float water = g.WaterDistanceAt(x, z);
            LandCoverKind kind = LandCover.At(x, z, s.Seed, s.Woods, m_Climate, height, grade, water, fertility, unit, g.WaterAt(x, z));
            // Dunes, pans, young lava and swamps (issue #961) lie over what the climate alone would grow.
            return m_Landforms == null ? kind : m_Landforms.CoverAt(x, z, height + m_Definition.SeaLevel, grade, water, kind, out bareCell);
        }

        /// <summary>
        /// The whole cover in cells of <see cref="LandCover.LayerName"/>, as an import writes a real map's, for a map
        /// whose ground is written out and has no generator any more (<see cref="MapStorage.WriteEdited"/>, issue #1821).
        /// </summary>
        public ICategorySource WholeCover() => new CoverSource(this);

        byte CoverCellAt(float x, float z)
        {
            LandCoverKind kind = CoverAt(x, z, out byte bareCell);
            return bareCell != 0 ? bareCell : (byte)((byte)kind + 1);
        }

        /// <summary>
        /// The dunes, salt pans and fresh lava of the map as cover cells for the simulation's trees (issue #1651,
        /// <see cref="LandformField.BareCell"/>); null on a map with none, or made before they were bare to it.
        /// </summary>
        public ICategorySource BareGround()
        {
            LandformField field = m_Source.LandformsFor(m_Definition);
            return field != null && field.Set.TreelessGround && field.HasBareGround ? new BareGroundSource(this) : null;
        }

        byte BareCellAt(float x, float z)
        {
            LandCoverGround g = Ground();
            return g.WaterAt(x, z) ? (byte)0 : m_Landforms.BareCell(x, z, g.HeightAt(x, z) + m_Definition.SeaLevel);
        }

        /// <summary>True where the land at a point is natural and lies in a nature reserve.</summary>
        public bool ReserveAt(float x, float z) => PlanAt(x, z) == (byte)LandUse.Protected;

        byte PlanAt(float x, float z) => PlanAt(x, z, out _);

        byte PlanAt(float x, float z, out byte bareCell)
        {
            byte plan = LandCover.PlanClass(CoverAt(x, z, out bareCell));
            if (plan != (byte)LandUse.Natural) return plan;
            ProceduralSettings s = m_Source.Settings;
            if (s.Reserves == ReserveAmount.None) return plan;
            MapDefinition d = m_Definition;
            return LandCover.ReserveAt(x, z, s.Seed, s.Reserves, d.Min.x, d.Min.y, d.Width, d.Length) ? (byte)LandUse.Protected : plan;
        }

        // The bare cells of the plan's tiles, found while the plan was worked out, until the trees read them: working
        // them out again takes about as long as half the plan. A tile with none is the shared empty one.
        const int MaxBareTiles = 256;
        static readonly byte[] s_NoneBare = new byte[CategoryLayer.Size * CategoryLayer.Size];
        readonly System.Collections.Generic.Dictionary<TileKey, byte[]> m_BareTiles = new System.Collections.Generic.Dictionary<TileKey, byte[]>();

        public void FillTile(CategoryLayer layer, TileKey key, byte[] cells)
        {
            // The trees read the finest cells only.
            if (key.Level != 0 || m_Source.Landforms == null || !m_Source.Landforms.TreelessGround)
            {
                Fill(layer, key, cells, PlanAt);
                return;
            }

            byte[] bare = null;
            int at = 0; // Fill goes through the cells in their order
            Fill(layer, key, cells, (x, z) =>
            {
                byte plan = PlanAt(x, z, out byte cell);
                if (cell != 0) (bare ??= new byte[cells.Length])[at] = cell;
                at++;
                return plan;
            });
            lock (m_BareTiles)
            {
                if (m_BareTiles.Count >= MaxBareTiles) m_BareTiles.Clear();
                m_BareTiles[key] = bare ?? s_NoneBare;
            }
        }

        void FillBareGround(CategoryLayer layer, TileKey key, byte[] cells)
        {
            byte[] found;
            lock (m_BareTiles)
            {
                if (m_BareTiles.TryGetValue(key, out found)) m_BareTiles.Remove(key);
            }

            if (found != null) Array.Copy(found, cells, cells.Length);
            else Fill(layer, key, cells, BareCellAt);
        }

        static void Fill(CategoryLayer layer, TileKey key, byte[] cells, Func<float, float, byte> cellAt)
        {
            int size = CategoryLayer.Size;
            int i0 = key.X * size, j0 = key.Z * size;
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    float2 p = layer.CellPosition(key.Level, math.min(i0 + i, layer.CellsX(key.Level) - 1), math.min(j0 + j, layer.CellsZ(key.Level) - 1));
                    cells[j * size + i] = cellAt(p.x, p.y);
                }
            }
        }

        public void Dispose() { }

        sealed class ReserveSource : ICategorySource
        {
            readonly GeneratedLandUseSource m_Owner;
            public ReserveSource(GeneratedLandUseSource owner) => m_Owner = owner;
            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells) => Fill(layer, key, cells, (x, z) => m_Owner.ReserveAt(x, z) ? (byte)ProtectedKind.Nature : (byte)0);
            public void Dispose() { }
        }

        sealed class CoverSource : ICategorySource
        {
            readonly GeneratedLandUseSource m_Owner;
            public CoverSource(GeneratedLandUseSource owner) => m_Owner = owner;
            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells) => Fill(layer, key, cells, m_Owner.CoverCellAt);
            public void Dispose() { }
        }

        sealed class BareGroundSource : ICategorySource
        {
            readonly GeneratedLandUseSource m_Owner;
            public BareGroundSource(GeneratedLandUseSource owner) => m_Owner = owner;
            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells) => m_Owner.FillBareGround(layer, key, cells);
            public void Dispose() { }
        }
    }
}
