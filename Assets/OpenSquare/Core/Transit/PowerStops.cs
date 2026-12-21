using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Why a rail line stops for want of a power system (wave 5 made trains and track carry one: an
    /// old save's line may now run over a stretch whose wire its trains cannot use). Pure: the
    /// transport system finds the stretch, this names it for the line's card and the notice.
    /// </summary>
    public static class PowerStops
    {
        /// <summary>
        /// The first power system along a route that a train built for <paramref name="trainSystems"/>
        /// cannot use (<see cref="TrainRoutes.SystemFits"/>), or none when it can use all of them.
        /// </summary>
        public static PowerSystem FirstMisfit(IReadOnlyCollection<PowerSystem> trainSystems, IEnumerable<PowerSystem> route)
        {
            if (route == null) return default;
            foreach (PowerSystem s in route)
            {
                if (!TrainRoutes.SystemFits(trainSystems, s)) return s;
            }

            return default;
        }

        /// <summary>"Its trains cannot run on 3kV DC": the card's mouse-over, naming the system.</summary>
        public static string Reason(string vehicles, PowerSystem system) =>
            // TRANSLATORS: A text in the power stops. {0} is the vehicles; {1} is the to string
            Translations.T("Its {0} cannot run on {1}", vehicles, system.ToString());

        /// <summary>The notice's body for a loaded save: the lines, up to a few, each with its number.</summary>
        public static string NoticeBody(IReadOnlyList<int> lines)
        {
            const int Shown = 5;
            var numbers = new List<string>();
            for (int i = 0; i < lines.Count && i < Shown; i++) numbers.Add(lines[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            string list = string.Join(", ", numbers) + (lines.Count > Shown ? "..." : string.Empty);
            // TRANSLATORS: A text in the power stops. {0} is the list
            return Translations.T("Lines that stopped because their trains cannot use a power system on the way: {0}. Open one for the reason.", list);
        }
    }
}
