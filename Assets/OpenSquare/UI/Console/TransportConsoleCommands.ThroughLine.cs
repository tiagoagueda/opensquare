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
        /// [train &lt;locomotive&gt; &lt;wagons&gt;|&lt;type&gt;]: opens a line from the railway end at the map edge nearest one point to the one nearest the other.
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

            List<(Entity place, float3 at)> all = TransportEditor.NumberedPlaces(Em);
            var stops = new List<float3>();
            TransitMode kind = TransitMode.HeavyRail;
            int trains = 2, nearKm = 0, farKm = 0;
            string first = null, second = null;
            for (int i = 5; i < args.Length; i++)
            {
                string word = args[i].ToLowerInvariant();
                bool more = i + 1 < args.Length;
                if (word == "kind" && more)
                {
                    string name = args[++i];
                    if (name.ToLowerInvariant() == "freight") kind = TransitMode.Freight;
                    else if (!LineKinds.TryParse(name, out kind))
                    {
                        return Translations.T("'{0}' is not a kind of line: bus, trolleybus, coach, tram, metro, commuter, intercity or high_speed.", name);
                    }
                }
                else if (word == "trains" && more)
                {
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out trains)) return usage;
                }
                else if (word == "km" && i + 2 < args.Length)
                {
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out nearKm) ||
                        !int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out farKm)) return usage;
                }
                else if (word == "train" && more)
                {
                    first = args[++i];
                    if (kind == TransitMode.Freight && i + 1 < args.Length) second = args[++i];
                }
                else if (int.TryParse(word.TrimStart('#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= all.Count)
                {
                    stops.Add(all[n - 1].at);
                }
                else
                {
                    return Translations.T("'{0}' is not a number from bus list.", args[i]);
                }
            }

            bool goods = kind == TransitMode.Freight;
            if (goods && (first == null) != (second == null)) return usage;
            CommandQueue.Enqueue(new AddThroughLineCommand(new float3(at[0], 0f, at[1]), new float3(at[2], 0f, at[3]), stops, kind, trains, nearKm, farKm,
                goods ? null : first, goods ? first : null, goods ? second : null, 1f));
            // TRANSLATORS: Console output, when a railway line that crosses the map is opened. {0} is how many trains it runs
            return Translations.N(trains, "Opening a line through the map with {0} train.", "Opening a line through the map with {0} trains.", trains);
        }
    }
}
