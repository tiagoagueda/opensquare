using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// No text under <see cref="LeastPixels"/> real pixels (#1997). The interface is designed for 1080 lines and drawn at
    /// window height / 1080 times the interface size. Where the smallest text would come out under the floor, the text
    /// size is raised a step, never lowered below the chosen one; where even the largest step is too small, the
    /// interface is drawn bigger than chosen. The settings themselves are not touched.
    /// </summary>
    public static class TextFit
    {
        public const float LeastPixels = 9f;
        public const int DesignLines = 1080;

        /// <summary>The biggest interface size the floor may ask for.</summary>
        public const float MostScale = 2f;

        /// <summary>The smallest text of a text size in design pixels: <c>--os-size-tiny</c> of Common.uss; a test keeps them equal.</summary>
        public static int SmallestSize(TextSize size) => size switch
        {
            TextSize.Large => 15,
            TextSize.Larger => 17,
            _ => 13,
        };

        /// <summary>
        /// The text size and interface size to draw with. <paramref name="windowHeight"/> in real pixels;
        /// 0 or less when it is not known (no window), and then the choice stands.
        /// </summary>
        public static (TextSize text, float scale) For(int windowHeight, float scale, TextSize chosen)
        {
            if (windowHeight <= 0) return (chosen, scale);
            float lines = windowHeight / (float)DesignLines;
            for (TextSize size = chosen; size <= TextSize.Larger; size++)
            {
                if (SmallestSize(size) * lines * scale >= LeastPixels) return (size, scale);
            }

            float needed = LeastPixels / (SmallestSize(TextSize.Larger) * lines);
            return (TextSize.Larger, Math.Max(scale, Math.Min(needed, MostScale)));
        }
    }
}
