using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The kind of land and water an invented map is made around (issue #892).
    /// Every layout is still varied by the seed. Stored in <c>map.json</c> by
    /// number: never renumber.
    /// </summary>
    public enum MapLayout
    {
        /// <summary>Wherever the noise puts the sea: every map made before layouts, and the default.</summary>
        Any = 0,

        /// <summary>Land on every side; the water level makes lakes in the hollows.</summary>
        Inland = 1,

        /// <summary>The sea along the sides chosen in <see cref="ProceduralSettings.Sides"/>.</summary>
        Coast = 2,

        /// <summary>An island in open sea, a short bridge from a headland of the mainland at one edge.</summary>
        Island = 3,

        /// <summary>A tongue of land from one side into the sea.</summary>
        Peninsula = 4,

        /// <summary>The sea comes in from one side into a bay with land around it.</summary>
        Bay = 5,

        /// <summary>A lake in the middle, land all around it.</summary>
        Lake = 6,

        /// <summary>A river across the map, from one side to the other.</summary>
        River = 7,

        /// <summary>A valley between two ridges; the water level gives it a river.</summary>
        Valley = 8,

        /// <summary>Mountains along the sides chosen in <see cref="ProceduralSettings.Sides"/>.</summary>
        Mountains = 9,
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
        /// for <see cref="MapLayout.Any"/>; for a layout, how far its water
        /// reaches (<see cref="MapLayouts"/>).
        /// </summary>
        public float SeaShare;

        /// <summary>The layout (issue #892); <see cref="MapLayout.Any"/> in maps made before layouts.</summary>
        public MapLayout Layout;

        /// <summary>For <see cref="MapLayout.Coast"/> and <see cref="MapLayout.Mountains"/>: which sides; none means south for the coast and north for mountains.</summary>
        public MapSides Sides;

        public static ProceduralSettings Default(uint seed) => new ProceduralSettings
        {
            Seed = seed,
            FeatureSize = 6000f,
            HillHeight = 90f,
            MountainHeight = 700f,
            SeaShare = 0.25f,
        };

        /// <summary>The slider ranges offered on the New game page, metres.</summary>
        public const float MaxHillHeight = 300f, MaxMountainHeight = 2000f;
    }
}
