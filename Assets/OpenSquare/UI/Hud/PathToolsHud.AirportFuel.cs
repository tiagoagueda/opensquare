using System.Text;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>What the airport tool says of a fuel farm or a fuel pipeline before it is built (issue #1442).</summary>
    public static partial class PathToolsHud
    {
        /// <summary>The warnings of a fuel part, a line each after the price; empty for the other parts.</summary>
        static string FuelPartWarnings(EntityManager em, Core.Air.Airport a, AirportPart part)
        {
            if (part.Kind != AirportPartKind.FuelFarm && part.Kind != AirportPartKind.FuelPipeline) return "";
            var sb = new StringBuilder();
            foreach (AirportFinding f in AirportEditor.FuelWarnings(em, a, part)) sb.Append("\n! ").Append(Translations.T(f.Message, f.Args));
            return sb.ToString();
        }
    }
}
