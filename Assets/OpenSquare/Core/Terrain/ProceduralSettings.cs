using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>How an invented map's land and water are laid out (issue #892). Stored in <c>map.json</c> by number: never renumber.</summary>
    public enum MapLayout
    {
        /// <summary>Wherever the noise puts the sea: every map made before layouts, and the default.</summary>
        Any = 0,

        /// <summary>Each side of the map is what the player chose for it (<see cref="SideKind"/>), and the middle too (<see cref="MiddleKind"/>).</summary>
        Sides = 1,
    }

    /// <summary>What one side of a map becomes. Stored by number: never renumber.</summary>
    public enum SideKind
    {
        /// <summary>Land running on beyond the edge.</summary>
        Land = 0,

        /// <summary>The sea along that side: a coast.</summary>
        Sea = 1,

        /// <summary>A river that enters or leaves the map there; it falls to the sea, the lake or out by another river side.</summary>
        River = 2,

        /// <summary>A mountain range along that side.</summary>
        Mountains = 3,
    }

    /// <summary>What the middle of a map is. Stored by number: never renumber.</summary>
    public enum MiddleKind
    {
        Land = 0,

        /// <summary>A lake near the middle, a few metres above the sea (<see cref="MapLayouts.LakeLevel"/>): the river sides run into it, and one river drains it to the lowest side.</summary>
        Lake = 1,
    }

    /// <summary>What the shore of an invented map is like (issue #960). Stored by number: never renumber.</summary>
    public enum CoastKind
    {
        /// <summary>A low, gentle shore: every map made before the choice.</summary>
        Beach = 0,

        /// <summary>A steep rise of 20 to 80 m from a narrow shore below.</summary>
        Cliffs = 1,

        /// <summary>A short, broken rise of a few metres, rough near the water.</summary>
        Rocky = 2,

        /// <summary>Long, deep bays cut into the land.</summary>
        Inlets = 3,
    }

    /// <summary>How wide an invented map's rivers are (issue #960). Stored by number: never renumber.</summary>
    public enum RiverSize
    {
        /// <summary>From the water level, as every map made before the choice.</summary>
        WithWater = 0,
        Narrow = 1,
        Medium = 2,
        Wide = 3,
    }

    /// <summary>Sides of a map; north is +z, east is +x.</summary>
    [Flags]
    public enum MapSides
    {
        None = 0,
        North = 1,
        East = 2,
        South = 4,
        West = 8,
        All = North | East | South | West,
    }

    /// <summary>Knobs for invented maps. Part of the save format of custom maps.</summary>
    [Serializable]
    public struct ProceduralSettings
    {
        public uint Seed;

        /// <summary>Typical width of hills and valleys, in metres.</summary>
        public float FeatureSize;

        /// <summary>Height of ordinary hills above the plains, in metres.</summary>
        public float HillHeight;

        /// <summary>Height mountain ridges reach where there are mountains, in metres.</summary>
        public float MountainHeight;

        /// <summary>
        /// The water level, 0 to 1: roughly the share of the map under the sea
        /// for <see cref="MapLayout.Any"/>; with chosen sides, how far the sea
        /// reaches in, the lake's size, the rivers' width and the ponds on
        /// land with no sea (<see cref="MapLayouts"/>).
        /// </summary>
        public float SeaShare;

        /// <summary>The layout (issue #892); <see cref="MapLayout.Any"/> in maps made before layouts.</summary>
        public MapLayout Layout;

        /// <summary>With <see cref="MapLayout.Sides"/>: what each side becomes.</summary>
        public SideKind North, East, South, West;

        /// <summary>With <see cref="MapLayout.Sides"/>: what the middle is.</summary>
        public MiddleKind Middle;

        /// <summary>
        /// Which generator made the ground (issues #958, #959): 0 for every map made before it, raw noise, rivers
        /// only on maps laid out by side; from 1 (<see cref="CurrentShape"/>), a map laid out by the seed is worn by
        /// water once (<see cref="TerrainDrainage"/>) and gets rivers and lakes where its water drains; from 2, the
        /// water also lays its sediment down where it slows; from 3, a map laid out by side is worn by water too, its
        /// rivers following the drainage, and it may stand at a base elevation, from which the geology's uplands are
        /// reckoned; from 4, water standing in a hollow keeps its bed, wanders over flat ground and stands to its rivers'
        /// valleys, so shores and rivers do not run straight along the drainage's grid (issue #1822). Old maps keep their number, so their ground never changes.
        /// </summary>
        public int Shape;

        /// <summary>How high the land stands above the sea away from any shore, metres (issue #960); 0 before the choice.</summary>
        public float BaseElevation;

        /// <summary>What the shores are like (issue #960); a beach before the choice.</summary>
        public CoastKind Coast;

        /// <summary>How wide the rivers are (issue #960); from the water level before the choice.</summary>
        public RiverSize Rivers;

        /// <summary>
        /// How wooded the map is (issue #956): woods, heath, wetland and rock laid out from the ground and the
        /// climate (<see cref="LandCover"/>) and written into the land-use plan as Natural. Bare before the choice.
        /// </summary>
        public WoodsAmount Woods;

        /// <summary>
        /// How much of the natural land is protected as nature reserves (issue #956): reserves in the land-use plan
        /// and nature in the protected areas, as on real maps (<see cref="LandCover.ReserveAt"/>). None before the choice.
        /// </summary>
        public ReserveAmount Reserves;

        /// <summary>
        /// Whether the ground takes the shapes of the map's climate and rock (issue #961): dunes, mesas, glacial
        /// valleys, volcanoes. The landforms themselves are kept beside the settings (<see cref="LandformSet"/>). Off
        /// in every map made before.
        /// </summary>
        public LandformsChoice Landforms;

        /// <summary>The <see cref="Shape"/> new maps are made with.</summary>
        public const int CurrentShape = 4;

        /// <summary>
        /// The settings of a map made from now on: <see cref="Default"/> with the current <see cref="Shape"/>.
        /// <see cref="Default"/> keeps the old shape, as maps saved before had it.
        /// </summary>
        public static ProceduralSettings Fresh(uint seed)
        {
            ProceduralSettings s = Default(seed);
            s.Shape = CurrentShape;
            s.Woods = WoodsAmount.Some;
            s.Reserves = ReserveAmount.AFew;
            s.Landforms = LandformsChoice.On;
            return s;
        }

        /// <summary>What the New game page offers first: <see cref="Default"/> with some woods and a few reserves (issue #956).</summary>
        public static ProceduralSettings PageDefault(uint seed)
        {
            ProceduralSettings s = Default(seed);
            s.Woods = WoodsAmount.Some;
            s.Reserves = ReserveAmount.AFew;
            s.Landforms = LandformsChoice.On;
            return s;
        }

        public static ProceduralSettings Default(uint seed) => new ProceduralSettings
        {
            Seed = seed,
            FeatureSize = 6000f,
            HillHeight = 90f,
            MountainHeight = 700f,
            SeaShare = 0.25f,
        };

        /// <summary>What one side becomes.</summary>
        public readonly SideKind Side(MapSides side) => side switch
        {
            MapSides.North => North,
            MapSides.East => East,
            MapSides.South => South,
            _ => West,
        };

        /// <summary>Sets what one side becomes.</summary>
        public void SetSide(MapSides side, SideKind kind)
        {
            switch (side)
            {
                case MapSides.North: North = kind; break;
                case MapSides.East: East = kind; break;
                case MapSides.South: South = kind; break;
                default: West = kind; break;
            }
        }

        /// <summary>The slider ranges offered on the New game page, metres.</summary>
        public const float MaxHillHeight = 300f, MaxMountainHeight = 2000f;

        /// <summary>The terrain scale slider's range (<see cref="FeatureSize"/>), metres (issue #960).</summary>
        public const float MinFeatureSize = 1500f, MaxFeatureSize = 10000f;

        /// <summary>The base elevation slider's top (<see cref="BaseElevation"/>), metres (issue #960).</summary>
        public const float MaxBaseElevation = 1500f;
    }
}
