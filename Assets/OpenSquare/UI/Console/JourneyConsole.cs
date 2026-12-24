using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The console's <c>transit journey</c> (issue #717): the journey planner's rows as text.</summary>
    static class JourneyConsole
    {
        /// <param name="args">As typed after <c>transit</c>: <c>journey</c> first.</param>
        internal static string Journey(World world, string[] args)
        {
            string usage = Translations.T("Use: transit journey <x> <z> <x> <z> [no-car] [no-bike], in metres on the map.");
            var at = new float[4];
            if (args.Length < 5) return usage;
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out at[i]) || float.IsNaN(at[i]) || float.IsInfinity(at[i])) return usage;
            }

            bool car = true, bike = true;
            for (int i = 5; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "no-car": car = false; break;
                    case "no-bike": bike = false; break;
                    default: return usage;
                }
            }

            QuotedTrip quote = world == null || !world.IsCreated || !MapSession.HasMap ? null
                : world.GetExistingSystemManaged<TransitDemandSystem>()?.QuoteTrip(Ground(at[0], at[1]), Ground(at[2], at[3]), Traveller.Commuter(car, bike));
            if (quote == null) return Translations.T("No city is running.");

            var sb = new StringBuilder();
            foreach (JourneyRow row in quote.Rows)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(row.Available
                    // TRANSLATORS: Console output, a line per way of making a trip. {0} is the way (On foot, Own car), {1} the minutes door to door, {2} what it costs, {3} the share of residents who would choose it
                    ? Translations.T("{0}: {1} min, {2}, {3} of residents", JourneyModes.Name(row.Mode), DisplayUnits.Number(JourneyModes.Minutes(row.Seconds)),
                        MunicipalBudget.Money(row.Cents), DisplayUnits.Permille((int)math.round(row.Share * 1000f)))
                    : JourneyModes.Name(row.Mode) + ": " + JourneyModes.Why(row.Refusal));
                if (row.Mode == TripMode.PublicTransport && row.Available) Lines(sb, world, quote.Transit);
            }

            return sb.ToString();
        }

        static void Lines(StringBuilder sb, World world, RouteResult route)
        {
            Dictionary<int, LineLook> looks = TransitLineLooks.All(world.EntityManager);
            foreach (JourneyLeg leg in JourneyLegs.Of(route))
            {
                if (leg.Kind != JourneyLegKind.Ride) continue;
                // TRANSLATORS: Console output under a public transport trip, a line per ride. {0} is the line's number and name, {1} the minutes aboard
                sb.Append("\n   ").Append(Translations.T("line {0}, {1} min", looks.TryGetValue(leg.Line, out LineLook look) ? look.Label : leg.Line.ToString(Translations.Culture),
                    DisplayUnits.Number(JourneyModes.Minutes(leg.Seconds))));
            }
        }

        static float3 Ground(float x, float z) => new float3(x, MapSession.GroundHeight(x, z), z);
    }
}
