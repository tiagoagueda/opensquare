using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Arches of every kind that need a drawing of their own (#1765): vaults of stone and brick, slender ribs, arches through and over the deck, and troughs that carry a canal.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// The drawing of an arch or a canal bridge that is not its family's first; false for any other design. One case for each
        /// <see cref="BridgeForm"/> whose <see cref="BridgeFormSpec.Drawn"/> is set.
        /// </summary>
        bool AddArchForm(SpanFrame f)
        {
            switch (f.Span.Form)
            {
                default:
                    return false;
            }
        }
    }
}
