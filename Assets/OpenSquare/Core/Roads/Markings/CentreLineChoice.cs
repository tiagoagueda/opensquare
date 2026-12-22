using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>
    /// The centre line a player chose for a road or a stretch of it in the lane editor (issue #1139):
    /// the line between its two directions of traffic. <see cref="Auto"/>, the default, follows the
    /// region's rules by the road's class, speed and lanes. Part of the save format: append only.
    /// </summary>
    public enum CentreLineChoice : byte
    {
        /// <summary>As the region's rules give it.</summary>
        Auto,

        /// <summary>No centre line.</summary>
        None,

        /// <summary>A broken line: both directions may overtake across it.</summary>
        Dashed,

        /// <summary>A continuous line: nobody crosses it.</summary>
        Solid,

        /// <summary>Two continuous lines.</summary>
        DoubleSolid,

        /// <summary>A broken line beside a continuous one: traffic going the way the road was drawn may overtake, the other way not.</summary>
        OvertakeForward,

        /// <summary>A broken line beside a continuous one: traffic going against the way the road was drawn may overtake, the other way not.</summary>
        OvertakeBackward,
    }

    /// <summary>What the lane editor offers for the centre line, and how each choice turns round with the road. Pure.</summary>
    public static class CentreLineChoices
    {
        /// <summary>The choices, in the order the lane editor shows them.</summary>
        public static readonly CentreLineChoice[] All =
        {
            CentreLineChoice.Auto, CentreLineChoice.Dashed, CentreLineChoice.Solid, CentreLineChoice.DoubleSolid,
            CentreLineChoice.OvertakeForward, CentreLineChoice.OvertakeBackward, CentreLineChoice.None,
        };

        /// <summary>A value read from a save or sent by a peer, or <see cref="CentreLineChoice.Auto"/> for one this game does not know.</summary>
        public static CentreLineChoice Known(byte value) => value <= (byte)CentreLineChoice.OvertakeBackward ? (CentreLineChoice)value : CentreLineChoice.Auto;

        /// <summary>The same line seen from the road's other end: the side that may overtake changes with the directions.</summary>
        public static CentreLineChoice Reversed(CentreLineChoice choice) => choice switch
        {
            CentreLineChoice.OvertakeForward => CentreLineChoice.OvertakeBackward,
            CentreLineChoice.OvertakeBackward => CentreLineChoice.OvertakeForward,
            _ => choice,
        };

        /// <summary>Pictogram of a choice in the lane editor.</summary>
        public static string Icon(CentreLineChoice choice) => choice switch
        {
            CentreLineChoice.None => "circle-off",
            CentreLineChoice.Dashed => "ellipsis-vertical",
            CentreLineChoice.Solid => "rectangle-vertical",
            CentreLineChoice.DoubleSolid => "pause",
            CentreLineChoice.OvertakeForward => "os-lane-forward",
            CentreLineChoice.OvertakeBackward => "os-lane-backward",
            _ => "sparkles",
        };

        /// <summary>English name of a choice, shown on mouse-over (translated by the UI).</summary>
        public static string Name(CentreLineChoice choice) => choice switch
        {
            CentreLineChoice.None => Translations.Mark("Centre line: none"),
            CentreLineChoice.Dashed => Translations.Mark("Centre line: broken, both ways may overtake"),
            CentreLineChoice.Solid => Translations.Mark("Centre line: continuous, no overtaking"),
            CentreLineChoice.DoubleSolid => Translations.Mark("Centre line: double continuous"),
            CentreLineChoice.OvertakeForward => Translations.Mark("Centre line: overtaking only the way the road was drawn"),
            CentreLineChoice.OvertakeBackward => Translations.Mark("Centre line: overtaking only against the way the road was drawn"),
            _ => Translations.Mark("Centre line: as the region's rules give it"),
        };
    }
}
