using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The <c>bus through</c> console command: railway lines with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>).</summary>
    static partial class TransportConsoleCommands
    {
        /// <summary>
        /// bus through &lt;x&gt; &lt;z&gt; &lt;x&gt; &lt;z&gt; [stop #...] [kind &lt;kind&gt;|freight] [trains &lt;n&gt;] [km &lt;near&gt; &lt;far&gt;]
        /// [train &lt;locomotive&gt; &lt;wagons&gt;|&lt;type&gt;], the options in any order (<see cref="ThroughLineOrder"/>): opens a line from the railway end at the map edge nearest one point to the one nearest the other.
        /// </summary>
        static string NewThroughLine(string[] args)
        {
            string usage = Translations.T("Use: bus through <x> <z> <x> <z> [stop #...] [kind <commuter|intercity|high_speed|freight>] [trains <n>] [km <near> <far>] [train <type> | train <locomotive> <wagons>], stops numbered as in bus list.");
            if (args.Length < 5) return usage;
            var at = new float[4];
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out at[i])) return usage;
            }

            ThroughLineOrder order = ThroughLineOrder.Read(args, 5);
            if (order == null) return usage;
            TransitMode kind = TransitMode.HeavyRail;
            if (order.IsFreight) kind = TransitMode.Freight;
            else if (order.Kind != null && !LineKinds.TryParse(order.Kind, out kind))
            {
                return Translations.T("'{0}' is not a kind of line: bus, trolleybus, coach, tram, metro, commuter, intercity or high_speed.", order.Kind);
            }

            List<(Entity place, float3 at)> all = TransportEditor.NumberedPlaces(Em);
            var stops = new List<float3>();
            foreach (string stop in order.Stops)
            {
                if (!int.TryParse(stop.TrimStart('#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 1 || n > all.Count)
                {
                    return Translations.T("'{0}' is not a number from bus list.", stop);
                }

                stops.Add(all[n - 1].at);
            }

            bool goods = order.IsFreight;
            int trains = order.Trains;
            CommandQueue.Enqueue(new AddThroughLineCommand(new float3(at[0], 0f, at[1]), new float3(at[2], 0f, at[3]), stops, kind, trains, order.NearKm, order.FarKm,
                goods ? null : order.Train, goods ? order.Train : null, order.Wagons, 1f));
            // TRANSLATORS: Console output, when a railway line that crosses the map is opened. {0} is how many trains it runs
            return Translations.N(trains, "Opening a line through the map with {0} train.", "Opening a line through the map with {0} trains.", trains);
        }
    }
}
