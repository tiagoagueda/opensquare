using System.Text;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.UI
{
    /// <summary>The <c>light-aircraft</c> console command: the light aircraft at and over the airfields (docs/COMMANDS.md; docs/AVIATION.md, "Light aircraft").</summary>
    static class LightAircraftConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "light-aircraft",
                Usage = "",
                // TRANSLATORS: Help of the console command "light-aircraft". Light aircraft: small private and training aeroplanes. A "circuit" is the rectangular course flown round an airfield to practise landings.
                Help = "Lists the light aircraft of each airfield: what each is doing, its speed and height, and the take-offs, landings and fuel so far.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            LightTraffic traffic = LightAircraftSession.Traffic;
            var sb = new StringBuilder();
            // TRANSLATORS: Console output. {0} number of light aircraft, {1} take-offs, {2} landings, {3} the fuel they have taken on so far, a volume with its unit.
            sb.Append(Translations.T("{0} light aircraft; {1} take-offs, {2} landings and {3} of fuel so far.",
                traffic.Aircraft.Count, traffic.TakeOffs, traffic.Landings, DisplayUnits.Volume(traffic.Litres / 1000))).Append('\n');
            foreach (Airfield f in AirTrafficSession.Airfields)
            {
                bool any = false;
                foreach (LightAircraft a in traffic.Aircraft)
                {
                    if (a.AirfieldId != f.Id) continue;
                    if (!any)
                    {
                        // TRANSLATORS: Console output, a heading above an airport's light aircraft. {0} the airport's number.
                        sb.Append(Translations.T("Airport {0}:", f.Id)).Append('\n');
                        any = true;
                    }

                    double height = LightTraffic.TryPose(a, out FlightPose p) && a.Runway >= 0 && a.Runway < f.Runways.Count ? p.Y - f.Runways[a.Runway].Elevation : 0;
                    // TRANSLATORS: Console output, whether a light aircraft belongs to the airfield or only visits it. Lower case, fills {2} in "Aircraft {0}, {1}, {2}: ...".
                    string home = a.Based ? Translations.T("based here") : Translations.T("visiting");
                    // TRANSLATORS: Console output, one light aircraft. {0} its number, {1} its type's id, {2} "based here" or "visiting", {3} what it is doing, {4} its stand's number, {5} its speed and {6} its height above the runway, with their units.
                    sb.Append("  ").Append(Translations.T("Aircraft {0}, {1}, {2}: {3}, stand {4}, {5}, {6} up.",
                        a.Id, a.Type?.FullId ?? a.TypeKey.ToString(), home, PhaseName(a), a.StandId, DisplayUnits.Speed(a.Agent.Speed * 3.6), DisplayUnits.Height(height))).Append('\n');
                }
            }

            return sb.ToString().TrimEnd();
        }

        static string PhaseName(LightAircraft a)
        {
            switch (a.Phase)
            {
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.Parked: return Translations.T("parked");
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.Pushback: return Translations.T("pushing back");
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.TaxiOut: return Translations.T("taxiing out");
                // TRANSLATORS: what an aircraft is doing, in a console list: waiting beside the runway until it is free.
                case LightPhase.Holding: return Translations.T("holding short of the runway");
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.LineUp: return Translations.T("lining up");
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.TakeOff: return Translations.T("taking off");
                case LightPhase.Circuit:
                    // TRANSLATORS: what a training aircraft is doing, in a console list: flying the course round the airfield to land again. {0} landings left to practise.
                    return Translations.N(a.LandingsLeft, "in the circuit, {0} landing left", "in the circuit, {0} landings left");
                // TRANSLATORS: what a training aircraft is doing, in a console list: landing and taking off again without stopping (a "touch-and-go").
                case LightPhase.Touch: return Translations.T("touching and going");
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.Landing: return Translations.T("landing");
                case LightPhase.Vacate:
                // TRANSLATORS: what an aircraft is doing, in a console list: turning off the runway after landing.
                case LightPhase.Exit: return Translations.T("leaving the runway");
                // TRANSLATORS: what an aircraft is doing, in a console list. Short text: keep the translation short too.
                case LightPhase.TaxiIn:
                case LightPhase.TaxiBack: return Translations.T("taxiing in");
                // TRANSLATORS: what a light aircraft is doing, in a console list: flying away over the edge of the map on a private flight.
                case LightPhase.Leave: return Translations.T("flying out");
                // TRANSLATORS: what a light aircraft is doing, in a console list: it is beyond the edge of the map on a private flight and will come back.
                case LightPhase.Away: return Translations.T("away");
                // TRANSLATORS: what a light aircraft is doing, in a console list: flying a circle beside the airfield until an airliner has landed.
                case LightPhase.Orbit: return Translations.T("circling while an airliner lands");
                // TRANSLATORS: what a light aircraft is doing, in a console list: flying in from the edge of the map to land.
                default: return Translations.T("coming in");
            }
        }
    }
}
