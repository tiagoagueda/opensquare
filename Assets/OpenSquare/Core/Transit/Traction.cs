using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What an electric line vehicle needs from the street: track of its gauge
    /// (trams), overhead wire, or enough battery to bridge the gaps between
    /// wires (trolleybuses), slopes it can climb, and the power its line draws
    /// from the electricity network. Pure rules; the bus service applies them
    /// to the lanes of the traffic network (see docs/TRANSIT.md, "Trams and
    /// trolleybuses").
    /// </summary>
    public static class Traction
    {
        /// <summary>Track gauge when a road does not say, millimetres: standard gauge.</summary>
        public const int StandardGaugeMm = 1435;

        /// <summary>
        /// Battery range a trolleybus gets back per metre it runs under the wire,
        /// in basis points (5 000 = half a metre per metre). In-motion charging
        /// fills the battery while the poles are up, slower than the bus spends
        /// it off the wire; a full charge at the depot.
        /// </summary>
        public const int RechargeBpPerWiredMetre = 5_000;

        /// <summary>Average speed of a line vehicle in service, stops and lights included, km/h: sets the power a line draws.</summary>
        public const int ServiceSpeedKmh = 18;

        /// <summary>The track gauge of a road: its own (0: a central guide rail), or standard gauge when it has none set (<see cref="Rail.TrackGauges.Unset"/>).</summary>
        public static int TrackGauge(int roadGaugeMm) => Rail.TrackGauges.OrStandard(roadGaugeMm);

        /// <summary>
        /// Whether a rail vehicle of <paramref name="vehicleGaugeMm"/> runs on track of <paramref name="trackGaugeMm"/> (none set: standard):
        /// the same gauge, or one of its family in the rules in force (#1151, <see cref="Rail.RailRules.GaugesWork"/>).
        /// </summary>
        public static bool GaugeFits(int vehicleGaugeMm, int trackGaugeMm) =>
            Rail.RailRules.Current.GaugesWork(TrackGauge(vehicleGaugeMm), TrackGauge(trackGaugeMm));

        /// <summary>
        /// Whether a tram runs on a street's tram track of <paramref name="trackGaugeMm"/> (none set: standard), by its running
        /// gear and gauge (#1261, built on #1189's rule): a guided tram on a central rail
        /// (<see cref="TransitVehicleType.CentralRail"/>) only on track with a central rail
        /// (<see cref="Rail.CentralRail"/>), a tram on steel wheels never there, and otherwise
        /// by gauge (<see cref="GaugeFits"/>).
        /// </summary>
        public static bool TramTrackFits(TransitVehicleType type, int trackGaugeMm)
        {
            if (type == null) return false;
            bool guided = type.CentralRail || Rail.CentralRail.Is(type.GaugeMm);
            if (guided != Rail.CentralRail.Is(trackGaugeMm)) return false;
            return guided || GaugeFits(type.GaugeMm, trackGaugeMm);
        }

        /// <summary>Whether a vehicle climbs a slope of <paramref name="gradePermille"/> (rise per thousand, either way).</summary>
        public static bool Climbs(TransitVehicleType type, int gradePermille)
        {
            if (type == null || type.MaxGradientPermille <= 0)
            {
                return true;
            }

            return Math.Abs(gradePermille) <= type.MaxGradientPermille;
        }

        /// <summary>
        /// Whether a tram climbs the tram track of a lane: by its slope, and always where the track came with a mapped
        /// city (<paramref name="mapped"/>, #1272; track a player adds there does not, #1319): real trams run there, and the slope of a mapped street is
        /// the survey's roofs and walls as much as the street.
        /// </summary>
        public static bool ClimbsTrack(TransitVehicleType type, int gradePermille, bool mapped) => mapped || Climbs(type, gradePermille);

        /// <summary>
        /// The power a line's vehicles draw while they run, watts: energy per
        /// kilometre on the wire times the service speed, for each vehicle out.
        /// Zero for vehicles that do not draw from wires or a third rail (a
        /// third rail loads the grid like a wire, #1373).
        /// </summary>
        public static long LineWatts(TransitVehicleType type, int vehiclesOut)
        {
            if (type == null || !type.DrawsFromGrid || vehiclesOut <= 0)
            {
                return 0;
            }

            // Wh per km times km per h is W.
            return type.WireWhPerKm * ServiceSpeedKmh * vehiclesOut;
        }

        /// <summary>
        /// Whether a vehicle stands while its depot has no power feed (#1373): wire vehicles always (a trolleybus with a battery runs
        /// on it), third-rail ones where <paramref name="thirdRailStops"/> (a new game; a game saved before it keeps them running).
        /// </summary>
        public static bool StandsWithoutFeed(TransitVehicleType type, bool thirdRailStops) =>
            type != null && (type.UsesWire || (type.UsesThirdRail && thirdRailStops));

        /// <summary>Share of its top speed a guideway train averages between stations, percent.</summary>
        public const int GuidewayCruisePercent = 60;

        /// <summary>
        /// What a maglev or vacuum-tube line draws from the city's grid while
        /// its trains run (issue #420): the guideway's linear motors, fed by
        /// substations along it, push each train at its cruising speed (60 %
        /// of its top speed between stops), so energy per km times that. A
        /// Transrapid-style train of 30 kWh/km at 430 km/h draws some 8 MW.
        /// Zero for trains whose track does not drive them.
        /// </summary>
        public static long GuidewayWatts(TransitVehicleType type, int vehiclesOut)
        {
            if (type == null || vehiclesOut <= 0 || !(TrainRoutes.KindOf(type.Mode) is Rail.RailKind kind) || !Rail.RailRules.Current.PoweredGuideway(kind))
            {
                return 0;
            }

            long kmh = (long)Math.Round(type.MaxSpeedKmh * GuidewayCruisePercent / 100.0);
            return type.WireWhPerKm * kmh * vehiclesOut;
        }
    }

    /// <summary>
    /// A trolleybus's traction battery, in metres of range: it charges under
    /// the wire and runs down off it. A trolleybus without one (range 0) cannot
    /// leave the wires at all.
    /// </summary>
    public struct TrolleyBattery
    {
        /// <summary>Full range, metres.</summary>
        public int RangeMetres;

        /// <summary>Range left, metres.</summary>
        public int ChargeMetres;

        public static TrolleyBattery Full(TransitVehicleType type)
        {
            int range = type?.BatteryRangeMetres ?? 0;
            return new TrolleyBattery { RangeMetres = range, ChargeMetres = range };
        }

        public bool HasBattery => RangeMetres > 0;

        /// <summary>
        /// Runs a stretch: under the wire it charges (<see cref="Traction.RechargeBpPerWiredMetre"/>),
        /// off it it spends a metre a metre. False when the battery ran out on
        /// the way (the charge is then 0).
        /// </summary>
        public bool Run(int metres, bool wired)
        {
            if (metres <= 0)
            {
                return true;
            }

            if (wired)
            {
                long gain = (long)metres * Traction.RechargeBpPerWiredMetre / 10_000;
                ChargeMetres = (int)Math.Min(RangeMetres, ChargeMetres + gain);
                return true;
            }

            if (metres > ChargeMetres)
            {
                ChargeMetres = 0;
                return false;
            }

            ChargeMetres -= metres;
            return true;
        }

        /// <summary>
        /// Whether a route made of stretches (metres, under wire or not) can be
        /// driven from this charge, without changing it.
        /// </summary>
        public readonly bool CanRun(System.Collections.Generic.IEnumerable<(int metres, bool wired)> stretches)
        {
            TrolleyBattery copy = this;
            foreach ((int metres, bool wired) in stretches)
            {
                if (!copy.Run(metres, wired))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Back at the depot: charged full.</summary>
        public void Recharge() => ChargeMetres = RangeMetres;
    }
}
