using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>
    /// The edge line a player chose for a road or a stretch of it in the lane editor (issue #1406): the lines
    /// between its outer traffic lanes and whatever lies beside them (a kerb, parking, a shoulder, the verge).
    /// <see cref="Auto"/>, the default, follows the region's rules. Part of the save format: append only.
    /// </summary>
    public enum EdgeLineChoice : byte
    {
        /// <summary>As the region's rules give it.</summary>
        Auto,

        /// <summary>No edge lines.</summary>
        None,

        /// <summary>Continuous edge lines, beside a kerb too.</summary>
        Solid,

        /// <summary>Broken edge lines, beside a kerb too.</summary>
        Dashed,
    }

    /// <summary>What the lane editor offers for the edge lines. Pure.</summary>
    public static class EdgeLineChoices
    {
        /// <summary>The choices, in the order the lane editor shows them.</summary>
        public static readonly EdgeLineChoice[] All = { EdgeLineChoice.Auto, EdgeLineChoice.Solid, EdgeLineChoice.Dashed, EdgeLineChoice.None };

        /// <summary>A value read from a save or sent by a peer, or <see cref="EdgeLineChoice.Auto"/> for one this game does not know.</summary>
        public static EdgeLineChoice Known(byte value) => value <= (byte)EdgeLineChoice.Dashed ? (EdgeLineChoice)value : EdgeLineChoice.Auto;

        /// <summary>The line a choice draws where the region's rules would draw <paramref name="rules"/>.</summary>
        public static EdgeLineKind Kind(EdgeLineChoice choice, EdgeLineKind rules) => choice switch
        {
            EdgeLineChoice.None => EdgeLineKind.None,
            EdgeLineChoice.Solid => EdgeLineKind.Solid,
            EdgeLineChoice.Dashed => EdgeLineKind.Dashed,
            _ => rules,
        };

        /// <summary>Pictogram of a choice in the lane editor.</summary>
        public static string Icon(EdgeLineChoice choice) => choice switch
        {
            EdgeLineChoice.None => "circle-off",
            EdgeLineChoice.Solid => "rectangle-vertical",
            EdgeLineChoice.Dashed => "ellipsis-vertical",
            _ => "sparkles",
        };

        /// <summary>English name of a choice, shown on mouse-over (translated by the UI).</summary>
        public static string Name(EdgeLineChoice choice) => choice switch
        {
            EdgeLineChoice.None => Translations.Mark("Edge lines: none"),
            EdgeLineChoice.Solid => Translations.Mark("Edge lines: continuous"),
            EdgeLineChoice.Dashed => Translations.Mark("Edge lines: broken"),
            _ => Translations.Mark("Edge lines: as the region's rules give them"),
        };
    }
}
