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
    }
}
