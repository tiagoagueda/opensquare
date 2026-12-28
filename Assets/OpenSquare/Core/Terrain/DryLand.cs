namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Whether ground below sea level is dry land or a bed (issue #1820): a polder, the Dead Sea shore and Death Valley
    /// have grass, bare ground, snow and trees like any land, and only water over it makes ground a bed. The water is
    /// kept per map sample, so a point between samples asks the four round it: beside the sea the ground dips under it
    /// before the next wet sample. Unity-free; tested in .NET (<c>DryLandTests</c>).
    /// </summary>
    public static class DryLand
    {
        /// <summary>Ground this far above the sea, metres, is clear of its shore: plants grow from here.</summary>
        public const float ClearOfShore = 0.3f;

        /// <summary>The highest of the four water surfaces round a point (NaN where dry); NaN when all are dry.</summary>
        public static float Highest(float a, float b, float c, float d) => Higher(Higher(a, b), Higher(c, d));

        /// <summary>Whether ground at this height stays dry beside water at this surface (NaN for none).</summary>
        public static bool IsDry(float ground, float surface) => float.IsNaN(surface) || surface <= ground;

        /// <summary>
        /// Whether wild plants stand on ground at a height above the sea: clear of the shore, or below the sea and dry.
        /// <paramref name="surface"/> is the highest water round it, above the sea too.
        /// </summary>
        public static bool PlantsGrow(float height, float surface) => height >= ClearOfShore || (height < 0f && IsDry(height, surface));

        static float Higher(float a, float b) => float.IsNaN(a) || b > a ? b : a;
    }
}
