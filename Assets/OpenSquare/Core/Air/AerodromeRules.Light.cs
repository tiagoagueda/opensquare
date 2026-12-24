namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Light aircraft (issue #1430; docs/AVIATION.md "Light aircraft"): the
    /// <c>aerodrome_rules.light</c> sub-table of the ruleset, overridden by a
    /// region as the rest is. The defaults hold anywhere: what a small field
    /// flown by sight sees on an ordinary day ([E] unless a source is named).
    /// </summary>
    public sealed partial class AerodromeRules
    {
        /// <summary>The share of an airfield's light stands with an aircraft based there (at least one); the rest are kept for visitors, percent.</summary>
        public double LightBasedPct = 80;

        /// <summary>The share of the based aircraft's flights that are training circuits (the rest are private flights off the map), percent.</summary>
        public double LightTrainingPct = 45;

        /// <summary>Landings of a training flight: all but the last are touch-and-goes.</summary>
        public int LightLandingsPerTraining = 5;

        /// <summary>The most light aircraft in an airfield's circuit, or coming in to join it, at once.</summary>
        public int LightMaxInCircuit = 4;

        /// <summary>
        /// Take-offs and landings of light aircraft an hour at most, together. Pilots flying by sight keep their own
        /// distance, so this is not the control's rate for airliners (10 an hour with a windsock only).
        /// </summary>
        public double LightMovementsPerHour = 40;

        /// <summary>Minutes parked between two flights, minutes away on a private flight, and minutes between two visitors (0: none): the middle of a spread of half to one and a half, on the movement clock.</summary>
        public double LightGroundMin = 40, LightTripMin = 30, LightVisitorMin = 40;

        /// <summary>The height of the circuit above the airfield, metres (1 000 ft, the usual circuit for light aircraft [P: FAA AC 90-66C]).</summary>
        public double LightCircuitHeightM = 305;

        /// <summary>The hours light aircraft take off in, by the calendar's clock; never in the dark.</summary>
        public int LightFromHour = 8, LightToHour = 20;

        /// <summary>The weather they take off in: visibility and cloud base, metres (visual flight rules: 5 km [P: ICAO Annex 2 table 3-1]; the cloud 500 ft above the circuit).</summary>
        public double LightMinVisibilityM = 5_000, LightMinCeilingM = 450;

        /// <summary>What a light aircraft pays to land, and for each touch-and-go of a training flight, cents.</summary>
        public long LightLandingFeeCents = 1_500, LightTouchFeeCents = 500;

        /// <summary>The light aircraft's field names, as the ruleset writes them (<c>light.</c> and the name), in a fixed order.</summary>
        public static readonly string[] LightKeys =
        {
            "light.based_pct", "light.training_pct", "light.landings_per_training", "light.max_in_circuit", "light.movements_per_hour",
            "light.ground_min", "light.trip_min", "light.visitor_min", "light.circuit_height_m", "light.from_hour", "light.to_hour",
            "light.min_visibility_m", "light.min_ceiling_m", "light.landing_fee_cents", "light.touch_fee_cents",
        };

        /// <summary>Sets one of the light aircraft's fields by its name; false for a name that is not one of them.</summary>
        bool ApplyLight(string key, string value)
        {
            switch (key)
            {
                case "light.based_pct": LightBasedPct = Num(key, value, 0, 100); return true;
                case "light.training_pct": LightTrainingPct = Num(key, value, 0, 100); return true;
                case "light.landings_per_training": LightLandingsPerTraining = (int)Num(key, value, 1, 50); return true;
                case "light.max_in_circuit": LightMaxInCircuit = (int)Num(key, value, 1, 12); return true;
                case "light.movements_per_hour": LightMovementsPerHour = Num(key, value, 0, 200); return true;
                case "light.ground_min": LightGroundMin = Num(key, value, 1, 10_000); return true;
                case "light.trip_min": LightTripMin = Num(key, value, 1, 10_000); return true;
                case "light.visitor_min": LightVisitorMin = Num(key, value, 0, 100_000); return true;
                case "light.circuit_height_m": LightCircuitHeightM = Num(key, value, 150, 600); return true;
                case "light.from_hour": LightFromHour = (int)Num(key, value, 0, 24); return true;
                case "light.to_hour": LightToHour = (int)Num(key, value, 0, 24); return true;
                case "light.min_visibility_m": LightMinVisibilityM = Num(key, value, 0, 50_000); return true;
                case "light.min_ceiling_m": LightMinCeilingM = Num(key, value, 0, 10_000); return true;
                case "light.landing_fee_cents": LightLandingFeeCents = (long)Num(key, value, 0, 1_000_000); return true;
                case "light.touch_fee_cents": LightTouchFeeCents = (long)Num(key, value, 0, 1_000_000); return true;
                default: return false;
            }
        }

        /// <summary>Whether light aircraft may take off in an hour of the day (0 to 23) by the rules' hours; over midnight when the end is before the start.</summary>
        public bool LightHour(int hour) =>
            LightFromHour <= LightToHour ? hour >= LightFromHour && hour < LightToHour : hour >= LightFromHour || hour < LightToHour;

        /// <summary>Whether the weather is good enough to fly by sight.</summary>
        public bool LightWeather(in AtcWeather w) => w.VisibilityM >= LightMinVisibilityM && w.CeilingM >= LightMinCeilingM;
    }
}
