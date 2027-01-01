using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What a part sent to an airport of parts may hold (issue #1458). A part's
    /// price does not cover all of its numbers, and some of them drive the
    /// layout's loops, so a peer's part is held to what its kind can be:
    /// <see cref="Problem"/> reads the part alone and is the command's own check;
    /// <see cref="ShapeRefusal"/> is asked before the airport is laid out with the
    /// part, and its answer is shown to the player.
    /// </summary>
    public static class AirportPartLimits
    {
        /// <summary>The most tanks a fuel farm has (each is a piece of the layout); the tool builds eight.</summary>
        public const int MaxTanks = 100;

        /// <summary>The most storage of a fuel farm, m³.</summary>
        public const int MaxFarmM3 = 300_000;

        /// <summary>The most busy-hour passengers of one terminal building, and the least floor for each, m² (a default one of 800 has 4.4).</summary>
        public const int MaxTerminalPassengers = 50_000;
        public const double MinTerminalM2PerPassenger = 4.0;

        /// <summary>The most stands a vehicle yard serves (as the rules' own <c>handling.yard_stands</c>), and the least ground for each, m²: half of <see cref="AirportHandling.YardSize"/>'s.</summary>
        public const int MaxYardStands = 200;
        public const double MinYardM2PerStand = 120.0;

        /// <summary>The tallest tower or mast, metres; the best fire category; the most a pipeline brings, m³ an hour.</summary>
        public const int MaxTowerM = 200, MaxFireCategory = 10, MaxPipelineM3PerHour = 5_000;

        /// <summary>A paved width of its own, metres: the price goes by it, so a line is no thinner than a metre.</summary>
        public const float MinWidthM = 1f, MaxWidthM = 500f;

        /// <summary>How far an apron, and a building's footprint, reach each way, metres; the length of a runway, of a fuel pipeline and of any other line.</summary>
        public const float MaxApronM = 6_000f, MaxFootprintM = 3_000f, MaxRunwayM = 10_000f, MaxPipelineM = 100_000f, MaxLineM = 30_000f;

        /// <summary>
        /// The flags a kind has. <see cref="AirportPart.LegacySize"/> is in none: only the conversion of an old airport
        /// sets it. A runway may say its heights are surveyed: they are surveyed again when it is added.
        /// </summary>
        public static byte FlagsOf(AirportPartKind kind)
        {
            switch (kind)
            {
                case AirportPartKind.Runway:
                    return AirportPart.PrecisionA | AirportPart.PrecisionB | AirportPart.InstrumentA | AirportPart.InstrumentB | AirportPart.RunwayHeights;
                case AirportPartKind.Taxiway: return AirportPart.RapidExit;
                case AirportPartKind.Stand: return AirportPart.Hydrant | AirportPart.Freighter;
                case AirportPartKind.FuelFarm: return AirportPart.Bunded;
                case AirportPartKind.ProcessorHall: return AirportPart.International;
                case AirportPartKind.Connector: return AirportPart.PeopleMover | AirportPart.Tunnel;
                case AirportPartKind.SurveillanceRadar: return AtcParts.EndB | AtcParts.Mitigated;
                default: return AtcParts.Is(kind) ? AtcParts.EndB : (byte)0;
            }
        }

        /// <summary>Why a part's flags, width, value or count are not its kind's (English, for the log), or null. Reads the part only, so every machine answers alike.</summary>
        public static string Problem(AirportPart p)
        {
            if ((p.Flags & ~FlagsOf(p.Kind)) != 0) return $"Flags {p.Flags} are not a {p.Kind}'s";
            if (p.WidthM != 0f && !(p.WidthM >= MinWidthM && p.WidthM <= MaxWidthM)) return $"Width {p.WidthM} is not from {MinWidthM} to {MaxWidthM}";
            if (HeliportCatalog.IsHeliKind(p.Kind)) return HeliportParts.Problem(p);   // whichever command brings it (issue #1444)
            string Value(int max) => p.Value >= 0 && p.Value <= max ? null : $"Value {p.Value} of a {p.Kind} is not from 0 to {max}";
            switch (p.Kind)
            {
                case AirportPartKind.Runway: return Value((int)RunwayUse.Departures);
                case AirportPartKind.Tower:
                case AirportPartKind.AfisUnit:
                case AirportPartKind.RemoteTowerMast: return Value(MaxTowerM);
                case AirportPartKind.FireStation: return Value(MaxFireCategory);
                case AirportPartKind.FuelPipeline: return Value(MaxPipelineM3PerHour);
                case AirportPartKind.Terminal:
                {
                    if (Value(MaxTerminalPassengers) is string many) return many;
                    (float x, float z) = AirportPartCatalog.Size(p);
                    double floor = (double)x * z * (p.Value > 800 ? 2 : 1);   // two floors above 800 passengers, as its price has it
                    return p.Value * MinTerminalM2PerPassenger <= floor ? null : $"A terminal of {floor:0} m² does not hold {p.Value} passengers an hour";
                }

                case AirportPartKind.GseYard:
                {
                    if (Value(MaxYardStands) is string many) return many;
                    if (p.Value == 0) return null;   // the rules' number
                    (float x, float z) = AirportPartCatalog.Size(p);
                    return p.Value * MinYardM2PerStand <= (double)x * z ? null : $"A yard of {(double)x * z:0} m² does not serve {p.Value} stands";
                }

                case AirportPartKind.FuelFarm:
                {
                    if (Value(MaxFarmM3) is string much) return much;
                    if (p.Count < 0 || p.Count > MaxTanks) return $"Count {p.Count} of a fuel farm is not from 0 to {MaxTanks}";
                    if (p.Count == 0) return null;   // as many as its storage asks by the rules: ShapeRefusal
                    (float x, float z) = AirportPartCatalog.Size(p);
                    (float wide, float deep) = AirportFuel.FarmSize(p);
                    return x >= wide - 0.01f && z >= deep - 0.01f ? null : $"A fuel farm of {x} by {z} m does not hold {p.Count} tanks";
                }

                default: return AirportCargo.Problem(p);   // the cargo parts' and a freighter stand's (issue #1421); null for the rest
            }
        }

        /// <summary>
        /// Why a part's shape cannot be laid out (untranslated), or null: an apron
        /// whose outline crosses or touches itself (its price goes by its signed area,
        /// which such an outline can bring to nothing), or anything so large that
        /// laying it out would keep every machine busy.
        /// </summary>
        public static string ShapeRefusal(AirportPart p)
        {
            // TRANSLATORS: Refusal of the airport tools: the apron, building, road or other part drawn is far larger than any airport's.
            string tooLarge = Translations.Mark("This part of the airport is too large.");
            if (p.Kind == AirportPartKind.Apron)
            {
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach ((float x, float z) in p.Points)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minZ = Math.Min(minZ, z);
                    maxZ = Math.Max(maxZ, z);
                }

                if (p.Points.Count > 0 && !(maxX - minX <= MaxApronM && maxZ - minZ <= MaxApronM)) return tooLarge;
                // TRANSLATORS: Refusal of a tool that draws an outline (a solar plant's site, an airport's apron): two of its sides cross.
                return CrossesItself(p.Points) ? Translations.Mark("The outline crosses itself.") : null;
            }

            float longest = p.Kind == AirportPartKind.Runway ? MaxRunwayM : p.Kind == AirportPartKind.FuelPipeline ? MaxPipelineM : MaxLineM;
            if (!(p.Length <= longest)) return tooLarge;
            if (p.Kind == AirportPartKind.Runway) return null;   // its SizeX and SizeZ are its ends' heights
            if (p.Kind == AirportPartKind.FuelFarm && AirportFuel.TanksOf(p) > MaxTanks) return tooLarge;
            (float sx, float sz) = AirportPartCatalog.Size(p);
            return sx <= MaxFootprintM && sz <= MaxFootprintM ? null : tooLarge;
        }

        /// <summary>Whether two sides of an outline that are not neighbours cross or touch. A corner given twice in a row (a double click) counts once.</summary>
        public static bool CrossesItself(IReadOnlyList<(float x, float z)> outline)
        {
            var q = new List<(float x, float z)>();
            foreach ((float x, float z) c in outline)
            {
                if (q.Count == 0 || q[q.Count - 1] != c) q.Add(c);
            }

            while (q.Count > 1 && q[0] == q[q.Count - 1]) q.RemoveAt(q.Count - 1);
            int n = q.Count;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;   // neighbours across the start
                    if (Touch(q[i], q[i + 1], q[j], q[(j + 1) % n])) return true;
                }
            }

            return false;
        }

        static bool Touch((float x, float z) a, (float x, float z) b, (float x, float z) c, (float x, float z) d)
        {
            int c1 = Turn(a, b, c), c2 = Turn(a, b, d), c3 = Turn(c, d, a), c4 = Turn(c, d, b);
            if (c1 != c2 && c3 != c4) return true;
            return (c1 == 0 && Within(a, b, c)) || (c2 == 0 && Within(a, b, d)) || (c3 == 0 && Within(c, d, a)) || (c4 == 0 && Within(c, d, b));
        }

        static int Turn((float x, float z) a, (float x, float z) b, (float x, float z) p) =>
            Math.Sign(((double)b.x - a.x) * ((double)p.z - a.z) - ((double)b.z - a.z) * ((double)p.x - a.x));

        static bool Within((float x, float z) a, (float x, float z) b, (float x, float z) p) =>
            p.x >= Math.Min(a.x, b.x) && p.x <= Math.Max(a.x, b.x) && p.z >= Math.Min(a.z, b.z) && p.z <= Math.Max(a.z, b.z);
    }
}
