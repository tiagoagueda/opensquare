namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// The panels of a prefabricated bridge (<see cref="BridgeForm.PanelBridge"/>, #1765): how many stand side by side and on
    /// top of each other on each side of the road, by the span. From the longest spans of each build under load class 40 in
    /// the Bailey bridge primer (docs/RULESETS.md, panel bridge). A panel's height is <see cref="BridgeFormSpec.HeightLeast"/>.
    /// </summary>
    public static class BridgePanels
    {
        /// <summary>A panel's length, metres (10 feet).</summary>
        public const float Length = 3.05f;

        /// <summary>How far under the road the panels' feet are: under the cross beams that lie on their lower chords, metres.</summary>
        public const float Foot = 0.9f;

        /// <summary>Panels side by side and storeys on each side of the road.</summary>
        public static (int Walls, int Storeys) Of(float span)
        {
            if (span <= 9.2f) return (1, 1);
            if (span <= 24.5f) return (2, 1);
            if (span <= 33.6f) return (3, 1);
            if (span <= 39.7f) return (2, 2);
            return span <= 45.8f ? (3, 2) : (3, 3);
        }
    }
}
