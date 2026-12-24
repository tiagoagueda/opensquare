namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// How a stop in the street boards a rider who needs step-free access (#1401, #1404), as the journey planner reads it
    /// (<see cref="TransitGraph.Stop.Street"/>): an old street stop (worked out from where its facility stands, C11) or a
    /// drawn one without step-free boarding is not step-free; one the island or kerbside stops (T2, T3) gave step-free
    /// boarding (<see cref="StreetStopFlags.StepFreeBoarding"/>) is judged as a platform of its kind and height
    /// (<see cref="StepFreeBoarding.At"/>: a bus by its ramp onto a kerb at least <see cref="PlatformKindRules.RampMinKerbMm"/>
    /// high, a tram level within the region's step). Nobody staffs a street stop (X9): help comes only from a crew aboard.
    /// </summary>
    public readonly struct StreetBoarding
    {
        /// <summary>It was drawn (#1401); false for an old street stop, which keeps no drawn height (C11).</summary>
        public readonly bool Drawn;

        /// <summary>It has step-free boarding (T2, T3).</summary>
        public readonly bool StepFree;

        public readonly PlatformKind Kind;

        /// <summary>The kerb or platform's height above the road or rails, mm (0: the kind's default).</summary>
        public readonly int HeightMm;

        /// <summary>Buses call at this tram island or cape too (#1558, C2): a bus is judged as a bus at its height (its ramp), a tram as a tram.</summary>
        public readonly bool BusesToo;

        public StreetBoarding(bool drawn, bool stepFree, PlatformKind kind, int heightMm, bool busesToo = false)
        {
            Drawn = drawn;
            StepFree = stepFree;
            Kind = kind;
            HeightMm = heightMm;
            BusesToo = busesToo;
        }

        /// <summary>The kind a vehicle boarding here is judged as: a bus at a tram stop buses call at is a bus (#1558), else the stop's kind.</summary>
        public PlatformKind KindFor(bool bus) => bus && BusesToo ? PlatformKind.Bus : Kind;

        /// <summary>An old street stop (C11): not step-free until redrawn.</summary>
        public static readonly StreetBoarding Old = new StreetBoarding(false, false, PlatformKind.Bus, 0);
    }

    /// <summary>The step-free rule at street stops (#1401, #1404, C11).</summary>
    public static class StreetStopAccess
    {
        /// <summary>How <paramref name="vehicle"/> boards at a street stop of <paramref name="stop"/>'s kind (see <see cref="StreetBoarding"/>).</summary>
        /// <remarks><paramref name="bus"/>: the vehicle is a bus (#1558: at a tram island or cape buses call at, it boards by a bus's rules at the platform's height).</remarks>
        public static BoardingAccess At(in StreetBoarding stop, in BoardingVehicle vehicle, PlatformRules rules = null, bool bus = false)
        {
            if (!stop.Drawn || !stop.StepFree) return BoardingAccess.Steps;
            var platform = new WalkPlatform { Kind = stop.KindFor(bus), HeightMm = stop.HeightMm, MinRadius = float.PositiveInfinity };
            return StepFreeBoarding.At(platform, vehicle, staffed: false, rules);
        }

        /// <summary>The extra seconds a rider who needs step-free access spends boarding there (+∞: not for them).</summary>
        public static float ExtraSeconds(in StreetBoarding stop, in BoardingVehicle vehicle, PlatformRules rules = null, bool bus = false) =>
            StepFreeBoarding.ExtraSeconds(At(stop, vehicle, rules, bus), rules);

        /// <summary>Whether a line of <paramref name="mode"/> boards as a bus (#1558): buses, trolleybuses and coaches.</summary>
        public static bool IsBus(TransitMode mode) => mode == TransitMode.Bus || mode == TransitMode.Trolleybus || mode == TransitMode.Coach;
    }
}
