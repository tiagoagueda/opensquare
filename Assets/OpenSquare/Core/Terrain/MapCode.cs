using System;
using System.Globalization;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// An invented map as a short text to share or keep before it is played (issue #1822): its size, seed, ground,
    /// climate and grid, in the order of <c>-osnewmap</c>, so the same text works after that switch. The generator
    /// (<see cref="ProceduralSettings.Shape"/>) closes it. Rules, difficulty and score belong to a challenge code
    /// (<see cref="Goals.ChallengeCode"/>), not to it. Unity-free; tested in .NET (<c>MapCodeTests</c>).
    /// </summary>
    public sealed class MapCode
    {
        /// <summary>A generated map's sides, metres, as the New game page allows.</summary>
        public const float MinSide = 1_000f, MaxSide = 200_000f;

        /// <summary>The longest text read, characters.</summary>
        public const int MaxLength = 400;

        // Where each part stands: size and seed first, then the layout's twelve parts, the climate, the grid and the generator.
        const int LayoutAt = 3, ClimateAt = LayoutAt + 12, CellAt = ClimateAt + 1, ShapeAt = CellAt + 1, Parts = ShapeAt + 1;

        public float Width = 8_000f, Length = 8_000f, CellSize = 8f;

        /// <summary>The ground, with its seed.</summary>
        public ProceduralSettings Ground = ProceduralSettings.PageDefault(0);

        /// <summary>A climate type's id (<see cref="Sky.ClimateCatalog.Types"/>).</summary>
        public string Climate = Sky.ClimateCatalog.DefaultTypeId;

        public override string ToString()
        {
            var parts = new string[Parts];
            for (int i = 0; i < Parts; i++) parts[i] = string.Empty;
            parts[0] = Number(Width);
            parts[1] = Number(Length);
            parts[2] = Ground.Seed.ToString(CultureInfo.InvariantCulture);
            string[] layout = MapLayoutSpec.Format(Ground).Split(',');
            Array.Copy(layout, 0, parts, LayoutAt, layout.Length);
            MapLayoutSpec.NatureWords(Ground).CopyTo(parts, LayoutAt + 9); // said even where usual: -osnewmap starts without them
            parts[ClimateAt] = Climate ?? string.Empty;
            parts[CellAt] = Number(CellSize);
            parts[ShapeAt] = Ground.Shape.ToString(CultureInfo.InvariantCulture);
            return string.Join(",", parts);
        }

        static string Number(float v) => v.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>
        /// Reads a pasted text; null when it is none, or names a size, climate, grid or generator this game does not
        /// make. Never throws.
        /// </summary>
        public static MapCode Read(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return null;
            string[] parts = text.Trim().Split(',');
            if (parts.Length != Parts) return null;
            var code = new MapCode();
            if (!Side(parts[0], out code.Width) || !Side(parts[1], out code.Length)) return null;
            if (!uint.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint seed)) return null;
            if (!int.TryParse(parts[ShapeAt].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int shape) || shape > ProceduralSettings.CurrentShape) return null;
            ProceduralSettings ground = ProceduralSettings.Default(seed);
            ground.Shape = shape;
            if (!MapLayoutSpec.TryParse(parts, LayoutAt, ref ground, out _)) return null;
            if (!MapLayoutSpec.TryParseClimate(parts, LayoutAt, out string climate, out _)) return null;
            if (!MapLayoutSpec.TryParseCell(parts, LayoutAt, ref code.CellSize, out _)) return null;
            code.Ground = ground;
            code.Climate = climate ?? Sky.ClimateCatalog.DefaultTypeId;
            return code;
        }

        static bool Side(string text, out float side) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out side) && side >= MinSide && side <= MaxSide;

        /// <summary>A side remembered or typed, within what a map may have; <paramref name="otherwise"/> for no number at all.</summary>
        public static float CleanSide(float side, float otherwise) =>
            float.IsNaN(side) || side <= 0f ? otherwise : Math.Max(MinSide, Math.Min(MaxSide, side));
    }
}
