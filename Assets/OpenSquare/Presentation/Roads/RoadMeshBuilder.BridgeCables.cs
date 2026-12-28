using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Bridges hung from cables, on pontoons, or that open, in every design that needs a drawing of its own (#1765).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// The drawing of a bridge on cables or pontoons, or one that opens, that is not its family's first; false for any other design. One case for each
        /// <see cref="BridgeForm"/> whose <see cref="BridgeFormSpec.Drawn"/> is set.
        /// </summary>
        bool AddCableForm(SpanFrame f)
        {
            switch (f.Span.Form)
            {
                default:
                    return false;
            }
        }
    }
}
