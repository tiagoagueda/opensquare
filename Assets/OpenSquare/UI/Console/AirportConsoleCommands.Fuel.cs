using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.UI
{
    /// <summary>The fuel supply of the <c>airport</c> console command (issues #1440 and #1442): where it comes from, what is on its way, and disruptions set off by hand.</summary>
    static partial class AirportConsoleCommands
    {
        /// <summary><c>airport fuel disrupt pipeline|road &lt;days&gt;</c>.</summary>
        static string FuelDisruption(Airport a, string[] args)
        {
            string way = args.Length > 2 ? args[2].ToLowerInvariant() : "";
            if (args[1].ToLowerInvariant() != "disrupt" || (way != "pipeline" && way != "road") || args.Length < 4
                || !int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) || days < 0 || days > DisruptAirportFuelCommand.MaxDays)
            {
                return Translations.T("Use: airport fuel, or airport fuel disrupt pipeline|road <days> (0 ends it).");
            }

            FuelReceiptMode mode = way == "road" ? FuelReceiptMode.Road : FuelReceiptMode.Pipeline;
            if (AirportFuelSystem.DisruptRefusal(Em, a.Number, mode) is string refusal) return Translations.T(refusal);
            CommandQueue.Enqueue(new DisruptAirportFuelCommand(a.Number, mode, days));
            return days == 0
                // TRANSLATORS: Console output in the airport console commands. {0} is the airport's number
                ? Translations.T("Ending the disruption of airport {0}'s fuel supply.", a.Number)
                // TRANSLATORS: Console output in the airport console commands. {0} is the airport's number; {1} is a number of days
                : Translations.T("Disrupting airport {0}'s fuel supply for {1} days.", a.Number, days);
        }

        /// <summary>What each pipeline comes out at, the fuel on the roads and the days a supply is down.</summary>
        static void AppendFuelSupply(StringBuilder sb, Airport a)
        {
            foreach (AirportPart p in a.Plan.Of(AirportPartKind.FuelPipeline))
            {
                if (a.Plan.Fuel.Links == null || !a.Plan.Fuel.Links.TryGetValue(p.Id, out FuelLink link)) continue;
                // TRANSLATORS: Console output in the airport console commands. {0} is a fuel pipeline's part number; {1} is what it comes out at (Refinery, Depot, PipeNetwork, MapEdge, DryNetwork, Assumed); {2} the most m³ a day it brings
                sb.Append('\n').Append(Translations.T("Pipeline {0}: {1}, at most {2} m³ a day.", p.Id, link.Kind, link.LitresPerDay / 1000));
            }

            AirportTankers tankers = AirportFuelSystem.Of(Em.World)?.Supply.Tankers;
            if (tankers != null && tankers.OnTheWayL(a.Number) > 0)
            {
                // TRANSLATORS: Console output in the airport console commands. {0} is the m³ of fuel road tankers are bringing now
                sb.Append('\n').Append(Translations.T("{0} m³ on the way by road.", tankers.OnTheWayL(a.Number) / 1000));
            }

            long day = AirportEditor.Book(Em).Day;
            if (AirportFuel.IsDown(a.Plan, FuelReceiptMode.Pipeline, day))
            {
                // TRANSLATORS: Console output in the airport console commands. {0} is a number of days
                sb.Append('\n').Append(Translations.T("The pipeline is broken for {0} days more.", System.Math.Max(1, a.Plan.Fuel.PipelineDownUntil - day)));
            }

            if (AirportFuel.IsDown(a.Plan, FuelReceiptMode.Road, day))
            {
                // TRANSLATORS: Console output in the airport console commands. {0} is a number of days
                sb.Append('\n').Append(Translations.T("The tanker drivers are on strike for {0} days more.", a.Plan.Fuel.RoadDownUntil - day + 1));
            }
        }

        /// <summary>An airport's findings and those of what stands round its fuel farms.</summary>
        static List<AirportFinding> WithFuelSurroundings(Airport a, List<AirportFinding> found)
        {
            found.AddRange(AirportEditor.CheckFuelSurroundings(Em, a.Plan));
            return found;
        }
    }
}
