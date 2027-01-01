using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.UI
{
    /// <summary>What the card, a train's card and the console say of a rolling road (#1363): lorries with their drivers on trains out of the map. Unity-free.</summary>
    public static class RollingRoadFacts
    {
        // TRANSLATORS: On the card of a railway terminal with a ramp for lorries: its trains would carry the lorries out of the map.
        static readonly string NoTrain = Translations.Mark("No train for lorries runs from here: its track must reach a railway out of the map, and wagons for lorries must run on it");

        /// <summary>Why no lorries board at a terminal with a ramp, English, translated when shown; null when its trains run.</summary>
        public static string Missing(TerminalModel terminal, bool runs) =>
            runs ? null : RollingRoads.Figures(terminal, null, null, null, RailFreight.LocoMetres, RailFreight.WagonMetres).Missing ?? NoTrain;

        /// <summary>For the console's list of terminals.</summary>
        public static string State(TerminalModel terminal, bool runs) => Missing(terminal, runs) is string missing
            ? Translations.T(missing)
            // TRANSLATORS: Console output of freight list, for a goods terminal where lorries drive onto trains that carry them out of the map.
            : Translations.T("lorries ride its trains");

        /// <summary>The lorries that have come, and those that have booked and still drive there.</summary>
        public static string Queue(int here, int coming)
        {
            // TRANSLATORS: A tile on the card of a railway terminal where lorries drive onto trains. {0} is the count
            string text = Translations.N(here, "{0} lorry queueing", "{0} lorries queueing");
            // TRANSLATORS: Under the number of lorries queueing at a railway terminal. {0} is how many more are driving there.
            return coming > 0 ? text + "\n" + Translations.N(coming, "{0} lorry on its way here", "{0} lorries on their way here") : text;
        }

        /// <summary>Under a number of lorries drawn: how many real ones they are drawn for, with their goods (#1694); null when each is for itself.</summary>
        public static string DrawnFor(int drawn, int real, long kg) => real <= drawn ? null
            // TRANSLATORS: Under the number of lorries queueing for a train, or aboard it: at a fast game pace one lorry is drawn for many. {0} is how many real ones they are drawn for; {1} a mass with its unit, of the goods in all of them.
            : Translations.N(real, "Drawn for {0} lorry with {1} of goods", "Drawn for {0} lorries with {1} of goods", DisplayUnits.Mass(kg / 1000.0));

        /// <summary>Its gate and the room to wait, with all its staff.</summary>
        public static string CheckIn(in RollingRoadFigures figures, long queueMetres, int lorryMetres)
        {
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains. {0} is how many lanes its gate has.
            string text = Translations.N(figures.Booths, "Lorries check in at {0} gate lane", "Lorries check in at {0} gate lanes");
            int room = figures.LaneMetres / System.Math.Max(1, lorryMetres);
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains. {0} is how many lorries fit there; {1} and {2} are lengths of queueing lane, with their units: how much is taken, and how much there is.
            return text + "\n" + Translations.N(room, "{1} of {2} of queueing lane taken; room for {0} lorry", "{1} of {2} of queueing lane taken; room for {0} lorries",
                DisplayUnits.Length(queueMetres), DisplayUnits.Length(figures.LaneMetres));
        }

        /// <summary>What one of its trains is and how long it stands.</summary>
        public static string TrainOf(in RollingRoadFigures figures)
        {
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains. {0} is how many lorries a train carries.
            string text = Translations.N(figures.Lorries, "A train carries {0} lorry", "A train carries {0} lorries") + ", " + DisplayUnits.Length(figures.TrainMetres);
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains. {0} is a number of minutes.
            text += "\n" + Translations.N(figures.StandSeconds / 60, "It stands {0} minute while they drive off and on", "It stands {0} minutes while they drive off and on");
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains. {0} is how many ramps it has, over which the lorries drive on and off.
            text += "\n" + Translations.N(figures.LoadingLanes, "{0} ramp at the end of a track", "{0} ramps, each at the end of a track");
            // TRANSLATORS: On a railway goods terminal's card: its train is longer than one loading track, so it is taken apart and stands on several. {0} is how many times it is divided.
            return figures.Cuts > 0 ? text + "\n" + Translations.N(figures.Cuts, "Its train is divided {0} time over the loading tracks, which takes time", "Its train is divided {0} times over the loading tracks, which takes time") : text;
        }

        /// <summary>A running train: how full, and which way its lorries go. <paramref name="end"/>: the terminal's end of the line.</summary>
        public static string Train(ShuttleRun run, int places, int end)
        {
            int aboard = run?.Aboard ?? 0;
            // TRANSLATORS: A train that carries lorries with their drivers. {0} is the lorries aboard, {1} the most it can carry.
            string text = Translations.T("{0} of {1} lorry places taken", DisplayUnits.Count(aboard), DisplayUnits.Count(places));
            if (aboard == 0) return text;
            return text + "\n" + (run.BoundFor == end
                // TRANSLATORS: Under how full a train with lorries is: the lorries aboard come into the city.
                ? Translations.T("on their way in")
                // TRANSLATORS: Under how full a train with lorries is: the lorries aboard go out of the map.
                : Translations.T("on their way out of the map"));
        }

        /// <summary>What it has carried.</summary>
        public static string Totals(ShuttleLine line) =>
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains: how many drove on, drove off, and were left behind when it stopped running (their goods come by road).
            Translations.T("Lorries driven on {0}, driven off {1}, left behind {2}", DisplayUnits.Count(line.Boarded), DisplayUnits.Count(line.DrivenOff), DisplayUnits.Count(line.Stranded));

        /// <summary>Where nobody queues, whether any lorry has come by and why the last went by road (#2126); null when the last one took the train.</summary>
        public static string NobodyQueues(ShuttleLine line) =>
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, when none queues there.
            line.Asked == 0 ? Translations.T("No lorry with goods to or from beyond the map has come by yet")
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, when none queues there. {0} is the reason, a sentence of its own such as "The road is better for this lorry".
            : line.WentByRoad != null ? Translations.T("The last lorry went by road. {0}", Translations.T(line.WentByRoad)) : null;

        /// <summary>How many real lorries weighed the train against the road since the city was opened, and how many took it.</summary>
        public static string Choices(ShuttleLine line) =>
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, and in the console. {0} is how many lorries could have taken the train since this city was opened, {1} how many of them did.
            Translations.N(line.Asked, "{0} lorry could choose the train since the city was opened, {1} took it", "{0} lorries could choose the train since the city was opened, {1} took it", DisplayUnits.Count(line.Taken));

        /// <summary>Its line of the <c>shuttle</c> console command. <paramref name="closed"/>: its terminal is outside its hours.</summary>
        public static string Line(ShuttleLine line, bool closed)
        {
            int on = line.Beyond == 0 ? 1 : 0, aboard = 0;
            foreach (ShuttleRun r in line.Runs) aboard += r.Aboard;
            // TRANSLATORS: one line of the shuttle console command, for trains that carry lorries with their drivers out of the map: {0} the line's number, {1} lorry places a train, {2} lorries queueing at the terminal and {3} beyond the map, {4} aboard its trains, {5} driven on, {6} driven off at the other end, {7} left behind when it stopped, {8} empty or " (not running now)" or " (closed now)"
            return Translations.T("Rolling road {0}: {1} lorries a train; queueing {2} at the terminal and {3} beyond the map; aboard {4}; driven on {5}, off {6}, left behind {7}{8}",
                line.Number, line.Train?.Places ?? 0, line.Ends[on].Vehicles, line.Ends[1 - on].Vehicles, aboard, line.Boarded, line.DrivenOff, line.Stranded,
                // TRANSLATORS: added to a line of the shuttle console command when the trains do not run now; starts with a space.
                !line.Running ? Translations.T(" (not running now)")
                // TRANSLATORS: added to a line of the shuttle console command for trains that carry lorries, outside the terminal's opening hours; starts with a space.
                : closed ? Translations.T(" (closed now)") : string.Empty);
        }
    }
}
