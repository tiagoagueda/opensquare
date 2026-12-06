namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Every kind of public transport the game knows, road and otherwise. The
    /// transit model (lines, stops, timetables, vehicles, operators, fares,
    /// passengers) is the same for all of them; only the guideway a vehicle
    /// runs on and a few defaults differ. Since issue #434 each is a transit
    /// system of package data (<see cref="TransitSystem"/>,
    /// <c>core.transport/transport/systems.toml</c>): these members are the
    /// numbers of the built-in systems, kept so code can name them; a
    /// package's new system has a number from
    /// <see cref="TransitSystems.FirstPackageCode"/> that no member names.
    /// Append only: commands carry the number (saves do not; a line keeps
    /// its vehicle type's id).
    /// </summary>
    public enum TransitMode : byte
    {
        Bus,
        Trolleybus,
        Coach,
        Tram,
        LightRail,
        Metro,
        CommuterRail,
        HeavyRail,
        HighSpeedRail,
        Ferry,
        CableCar,
        /// <summary>Two counterbalanced cars hauled up a slope on one cable (Core/Transit/Funiculars.cs).</summary>
        Funicular,
        /// <summary>Freight trains carrying the economy's goods on main-line track (issue #207, Core/Transit/RailFreight.cs); no passengers.</summary>
        Freight,
        /// <summary>Trains on a beam held up on piers (issue #199, Core/Transit/Monorails.cs).</summary>
        Monorail,
        /// <summary>Rack (cog) railway trains (issue #427): rack track on the steep stretches (<see cref="Rail.RailKind.Rack"/>), adhesion track between.</summary>
        RackRailway,
        /// <summary>Maglev trains on their own guideway (issue #420, <see cref="Rail.RailKind.Maglev"/>).</summary>
        Maglev,
        /// <summary>Pods in a vacuum tube (issue #420, hyperloop-style, <see cref="Rail.RailKind.VacuumTube"/>).</summary>
        VacuumTube,
    }

    /// <summary>What a mode's vehicles run on.</summary>
    public enum Guideway : byte
    {
        Road,
        Rail,
        Water,
        Cable,
        /// <summary>A monorail's beam on piers.</summary>
        Beam,
    }

    /// <summary>
    /// Defaults per mode that are not part of a vehicle type, read from the
    /// mode's transit system (<see cref="TransitSystems"/>, package data since
    /// issue #434).
    /// </summary>
    public static class TransitModes
    {
        public static Guideway GuidewayOf(TransitMode mode) => TransitSystems.Of(mode).Guideway;

        /// <summary>
        /// How far people walk to a stop of this mode, metres (straight line).
        /// People walk further to faster, rarer modes, as surveys find: about
        /// 400 m to a bus stop, 800 m to a metro or railway station.
        /// </summary>
        public static float WalkReachMetres(TransitMode mode) => TransitSystems.Of(mode).WalkReachMetres;

        /// <summary>
        /// The least time a vehicle rests at the end of the line before it sets
        /// off again (driver's break, timetable recovery), seconds.
        /// </summary>
        public static int MinLayoverSeconds(TransitMode mode) => TransitSystems.Of(mode).MinLayoverSeconds;

        /// <summary>Layover as a share of the running time, basis points: buses lose time in traffic, so get more recovery.</summary>
        public static int LayoverShareBp(TransitMode mode) => TransitSystems.Of(mode).LayoverShareBp;

        /// <summary>The ruleset's <c>networks</c> part for the mode (network <c>transit</c> for road and water, <c>rail</c> for rails).</summary>
        public static (string network, string part) RulesetPart(TransitMode mode)
        {
            TransitSystem s = TransitSystems.Of(mode);
            return (s.RulesetNetwork, s.RulesetPart);
        }

        /// <summary>The mode's system id ("metro", "light_rail"), the word data and mods name it by.</summary>
        public static string IdOf(TransitMode mode) => TransitSystems.Of(mode).Id;
    }
}
