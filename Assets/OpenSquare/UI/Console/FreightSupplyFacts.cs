using System.Text;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.UI
{
    /// <summary>The slow supply lines (#1694) as text, for <c>transit freight</c> (docs/COMMANDS.md).</summary>
    static class FreightSupplyFacts
    {
        /// <summary>How the goods by rail keep up with the calendar (#1694): its pace, what the lorries stand for, and the days on the way by each service.</summary>
        public static string Lines(TrafficFreightCarrier carrier)
        {
            var text = new StringBuilder();
            // TRANSLATORS: Console output of transit freight. {0} is how many times as fast as the trains and lorries the calendar runs; {1} is how many real vans and lorries those drawn on the road stand for.
            text.Append(Translations.T("Calendar {0} times as fast as the traffic · those on the road stand for {1} vans and lorries", carrier.Pace, carrier.LorriesStoodFor));
            foreach (FreightRoute r in carrier.Rail.Routes)
            {
                // TRANSLATORS: Console output of transit freight, a line for each freight train service. {0} is its number; {1} is how many trains it has; {2} is how many calendar days goods need from the order to the yard.
                text.Append('\n').Append(Translations.N(r.Trains, "Service {0}: {1} train · days from the order to the yard: {2}", "Service {0}: {1} trains · days from the order to the yard: {2}", r.Line, r.Trains, DeliveryTimes.RailDays(r, r.Yard, carrier.Pace)));
            }

            return text.ToString();
        }
    }
}
