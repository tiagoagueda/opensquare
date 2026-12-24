using System.Text;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.UI
{
    /// <summary>The <c>flights</c> console command: the planes at and over the airports (see docs/COMMANDS.md and docs/AVIATION.md, "Flights").</summary>
    static class FlightConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "flights",
                Usage = "",
                Help = "Lists the planes at and over each airport: what each is doing, its speed and height, and the take-offs and landings so far.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            AirTraffic traffic = AirTrafficSession.Traffic;
            var sb = new StringBuilder();
            // TRANSLATORS: Console output in the flight console commands. {0} is the count; {1} is the take offs; {2} is the landings
            sb.Append(Translations.T("{0} planes; {1} take-offs and {2} landings so far.", traffic.Aircraft.Count, traffic.TakeOffs, traffic.Landings)).Append('\n');
            // TRANSLATORS: Console output of the flights command: planes that could not land in bad weather and flew elsewhere. {0} is how many flew to another airport of the city; {1} how many left the map
            sb.Append(Translations.T("{0} diverted to another airport here and {1} off the map.", traffic.Diversions - traffic.DivertedAway, traffic.DivertedAway)).Append('\n');
            foreach (Airfield f in AirTrafficSession.Airfields)
            {
                AirTraffic.AirfieldState state = traffic.StateOf(f.Id);
                int runway = f.LongestRunway;
                bool fromA = state == null || runway < 0 || runway >= state.Runways.Count || state.Runways[runway].FromA;
                double heading = 0;
                if (runway >= 0)
                {
                    f.Runways[runway].Direction(fromA, out double ux, out double uz);
                    heading = FlightPlans.BearingOf(ux, uz);
                }

                // TRANSLATORS: Console output in the flight console commands. {0} is a value; {1} is the count; {2} is the movements per hour or default; {3} is the heading
                sb.Append(Translations.T("Airport {0}: {1} stands, {2:0.#} movements an hour, planes taking off and landing heading {3:0}°.",
                    f.Id, f.Stands.Count, f.MovementsPerHourOrDefault, heading)).Append('\n');
                foreach (Aircraft a in traffic.Aircraft)
                {
                    if (a.AirfieldId != f.Id) continue;
                    FlightPose p = a.PoseOn(f);
                    double height = runway >= 0 ? p.Y - f.Runways[runway].Elevation : p.Y;
                    // TRANSLATORS: Console output in the flight console commands. {0} is a value; {1} is the type; {2} is the phase name; {3} is the stand; {4} is the speed; {5} is the height; {6} is a value; {7} is a value
                    sb.Append(' ', 2).Append(Translations.T("Plane {0}, {1}: {2}, stand {3}, {4:0} km/h, {5:0} m up, at {6:0}, {7:0}.",
                        a.Id, a.Type?.FullId ?? a.TypeKey.ToString(), PhaseName(a.Phase), a.Stand, a.Agent.Speed * 3.6, height, p.X, p.Z)).Append('\n');
                }
            }

            return sb.ToString().TrimEnd();
        }

        static string PhaseName(FlightPhase phase)
        {
            switch (phase)
            {
                case FlightPhase.Approach: return Translations.T("on the approach");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.Landing: return Translations.T("landing");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.TaxiIn: return Translations.T("taxiing in");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.AtStand: return Translations.T("parked");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.Pushback: return Translations.T("pushing back");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.TaxiOut: return Translations.T("taxiing out");
                case FlightPhase.Holding: return Translations.T("holding short of the runway");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.LineUp: return Translations.T("lining up");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                case FlightPhase.TakeOffRoll: return Translations.T("taking off");
                // TRANSLATORS: what a plane is doing in the console's list of planes: circling in a holding pattern beyond the edge of the map, waiting its turn to land.
                case FlightPhase.Stack: return Translations.T("holding off the map's edge");
                // TRANSLATORS: what a plane is doing in the console's list of planes: aborting its landing and climbing away to try again (an aviation go-around).
                case FlightPhase.GoAround: return Translations.T("going around");
                // TRANSLATORS: what a plane is doing in the console's list of planes: flying to another airport because the weather here stayed too bad to land.
                case FlightPhase.Diverting: return Translations.T("diverting to another airport");
                // TRANSLATORS: Console output in the flight console commands. Short text: keep the translation short too
                default: return Translations.T("climbing out");
            }
        }
    }
}
