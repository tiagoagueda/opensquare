using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// One size of railway switch (turnout), #1147. The straight road runs at
    /// line speed; the diverging road follows a curve of <see cref="Radius"/>
    /// and is taken no faster than <see cref="DivergingKmh"/>. A longer switch
    /// keeps more speed and costs more room.
    /// </summary>
    public readonly struct SwitchSize
    {
        /// <summary>The usual name, the frog's angle as 1 in <see cref="Ratio"/> ("1:9"); tram switches by their radius.</summary>
        public readonly string Name;

        /// <summary>The frog's angle as 1 in this many.</summary>
        public readonly float Ratio;

        /// <summary>Radius of the diverging road, metres.</summary>
        public readonly float Radius;

        /// <summary>From the blade tips (the toe) to the end of the frog, metres.</summary>
        public readonly float Length;

        /// <summary>Design speed of the diverging road, km/h.</summary>
        public readonly float DivergingKmh;

        /// <summary>Tram switches: laid in the street, for trams only.</summary>
        public readonly bool Tram;

        public SwitchSize(string name, float ratio, float radius, float length, float divergingKmh, bool tram = false)
        {
            Name = name;
            Ratio = ratio;
            Radius = radius;
            Length = length;
            DivergingKmh = divergingKmh;
            Tram = tram;
        }
    }

    /// <summary>
    /// Where the parts of a switch lie, metres along its diverging road from
    /// the toe (#1147): a sketch, as data, for a presenter to draw the blades,
    /// the frog and the check rails, and for signals to stand clear of.
    /// </summary>
    public struct SwitchLayout
    {
        /// <summary>The blade tips, where the switch begins (0).</summary>
        public float Toe;

        /// <summary>Heel of the blades: where the two roads are far enough apart for the blades to end.</summary>
        public float BladeHeel;

        /// <summary>The frog's nose: where the inner rails of the two roads cross.</summary>
        public float FrogNose;

        /// <summary>The check rails opposite the frog, on the outer rail of each road, from and to.</summary>
        public float CheckRailFrom, CheckRailTo;

        /// <summary>The end of the switch: past it the two roads are separate track.</summary>
        public float End;
    }

    /// <summary>
    /// Railway switches by size (#1147): a table of the usual sizes, the size a
    /// line gets for its speed, the speed of its diverging road and where its
    /// parts lie. Lengths and radii are typical of European practice (UIC 60
    /// rail): 1:9 (190 m, 40 km/h) on branch lines and in yards up to 1:65
    /// (10 km, 220 km/h) on high-speed junctions; tram switches of 25 and 50 m.
    /// The table is the same for every region; a ruleset may later bring its own.
    /// </summary>
    public static class RailSwitches
    {
        /// <summary>Every size, shortest first. Index + 1 is the size kept in a turn (0 for no switch).</summary>
        public static readonly SwitchSize[] Sizes =
        {
            new SwitchSize("R25", 4f, 25f, 12f, 15f, tram: true),
            new SwitchSize("R50", 6f, 50f, 17f, 20f, tram: true),
            new SwitchSize("1:7", 7f, 150f, 22f, 30f),
            new SwitchSize("1:9", 9f, 190f, 27f, 40f),
            new SwitchSize("1:12", 12f, 500f, 43f, 60f),
            new SwitchSize("1:18.5", 18.5f, 1200f, 65f, 100f),
            new SwitchSize("1:26.5", 26.5f, 2500f, 95f, 130f),
            new SwitchSize("1:42", 42f, 6000f, 155f, 160f),
            new SwitchSize("1:65", 65f, 10000f, 220f, 220f),
        };

        /// <summary>A line gets the shortest switch whose diverging road keeps at least this share of its speed.</summary>
        public const float DivergingShare = 0.5f;

        /// <summary>The size kept in a turn (index + 1), or null for none.</summary>
        public static SwitchSize? Of(byte size) => size > 0 && size <= Sizes.Length ? Sizes[size - 1] : (SwitchSize?)null;

        /// <summary>The smallest and the largest tram switch, or railway switch, as index + 1.</summary>
        public static void SwitchRange(bool tram, out byte smallest, out byte largest)
        {
            smallest = largest = 0;
            for (int i = 0; i < Sizes.Length; i++)
            {
                if (Sizes[i].Tram != tram) continue;
                if (smallest == 0) smallest = (byte)(i + 1);
                largest = (byte)(i + 1);
            }
        }

        /// <summary>
        /// The switch a line of this kind gets for its speed (m/s), as index + 1:
        /// the shortest whose diverging road keeps <see cref="DivergingShare"/>
        /// of the line's speed, among those no tighter than the kind's least
        /// radius (high-speed lines get long switches); the longest when none
        /// does. Trams in the street (<paramref name="tram"/>) get tram switches.
        /// </summary>
        public static byte ForLine(RailKind kind, float lineSpeed, bool tram = false, RailRules rules = null)
        {
            if (tram)
            {
                return 2; // R50: trams turn street corners on 25 m curves after it
            }

            rules ??= RailRules.Current;
            float least = rules.Kind(kind).AbsoluteMinRadius;
            float wanted = lineSpeed * 3.6f * DivergingShare;
            int longest = -1;
            for (int i = 0; i < Sizes.Length; i++)
            {
                if (Sizes[i].Tram || Sizes[i].Radius + 0.5f < least && i < Sizes.Length - 1)
                {
                    continue;
                }

                longest = i;
                if (Sizes[i].DivergingKmh >= wanted - 0.01f)
                {
                    return (byte)(i + 1);
                }
            }

            return (byte)(longest + 1);
        }

        /// <summary>
        /// The diverging road's speed through a switch (m/s): its design speed,
        /// and no faster than its radius allows with no cant (a switch is laid
        /// level, so only the cant deficiency counts).
        /// </summary>
        public static float DivergingSpeed(byte size, RailKind kind, RailRules rules = null)
        {
            SwitchSize? s = Of(size);
            if (s == null)
            {
                return float.PositiveInfinity;
            }

            rules ??= RailRules.Current;
            return Math.Min(s.Value.DivergingKmh / 3.6f, rules.LevelCurveSpeed(kind, s.Value.Radius));
        }

        /// <summary>
        /// A switch's track hardware costs this many metres of its line's plain track for each metre
        /// of its length: blades, frog, check rails and long timbers (#1395, X5: 2.5, from the ruleset's
        /// <c>signalling_costs.turnout_track_factor</c>). The point machine, heater and detection are a
        /// <c>point_end</c> priced beside it (<c>StationPricing.TurnoutCents</c>). A 1:9 on a commuter
        /// line comes to about 170 000 and its point end 250 000 more.
        /// </summary>
        public static float PriceTrackMetresPerMetre => Transit.SignallingCosts.Current.TurnoutTrackFactorBp / 10_000f;

        /// <summary>What one switch of this size costs on a line of this kind, cents (0 for none).</summary>
        public static long PriceCents(byte size, RailKind kind, RailRules rules = null)
        {
            SwitchSize? s = Of(size);
            if (s == null)
            {
                return 0;
            }

            rules ??= RailRules.Current;
            return (long)Math.Round(s.Value.Length * PriceTrackMetresPerMetre * rules.Kind(kind).CostPerTrackMetreCents);
        }

        /// <summary>
        /// The switch laid where a line of this kind branches with <paramref name="room"/>
        /// metres of track before the next junction (#1147): the line's own size
        /// (<paramref name="wanted"/>) if it fits, else the longest shorter one that
        /// does and whose curve the kind may take; 0 when none fits (the track tool
        /// refuses the branch). <paramref name="smallest"/> is the shortest such
        /// switch, to say how much room is missing.
        /// </summary>
        public static byte Fitting(byte wanted, float room, RailKind kind, out byte smallest, RailRules rules = null)
        {
            rules ??= RailRules.Current;
            float least = rules.Kind(kind).AbsoluteMinRadius;
            smallest = 0;
            byte best = 0;
            for (int i = 0; i < Sizes.Length && i < wanted; i++)
            {
                if (Sizes[i].Tram || Sizes[i].Radius + 0.5f < least && i + 1 < wanted)
                {
                    continue;
                }

                if (smallest == 0) smallest = (byte)(i + 1);
                if (Sizes[i].Length <= room + 0.01f) best = (byte)(i + 1);
            }

            return best;
        }

        /// <summary>
        /// The track tool's next switch choice after <paramref name="current"/> for a line of this
        /// kind (#1147): 0 (the game's, to suit the line's speed), then each size the kind may take
        /// (none tighter than its least radius, no tram switch), shortest first, then 0 again.
        /// </summary>
        public static byte NextChoice(byte current, RailKind kind, RailRules rules = null)
        {
            rules ??= RailRules.Current;
            float least = rules.Kind(kind).AbsoluteMinRadius;
            for (int i = current; i < Sizes.Length; i++)
            {
                if (!Sizes[i].Tram && (Sizes[i].Radius + 0.5f >= least || i == Sizes.Length - 1)) return (byte)(i + 1);
            }

            return 0;
        }

        /// <summary>
        /// The length along the line of a crossover's diagonal between two tracks
        /// <paramref name="spacing"/> metres apart, through two switches of diverging
        /// radius <paramref name="radius"/> (#1116): the S the lane network lays from
        /// one track to the other (a cubic whose sideways step is 3t² − 2t³) is no
        /// tighter than the radius when it is √(6 · spacing · radius) long. A 1:9
        /// between tracks 4.5 m apart takes about 72 m, a 1:12 about 116 m. 0 for
        /// no step or no radius.
        /// </summary>
        public static float CrossoverLength(float spacing, float radius) =>
            spacing > 0f && radius > 0f ? (float)Math.Sqrt(6.0 * spacing * radius) : 0f;

        /// <summary>How far apart the roads are where the blades end, metres (blade, heel block and flangeway).</summary>
        public const float BladeHeelSpread = 0.3f;

        /// <summary>
        /// Where the parts of a switch lie along its diverging road, from the toe
        /// (<see cref="SwitchLayout"/>), for track of this gauge (mm): the roads
        /// spread as x² / 2R, so the blades end where they are
        /// <see cref="BladeHeelSpread"/> apart and the frog's nose stands where
        /// they are a gauge apart.
        /// </summary>
        public static SwitchLayout Layout(byte size, int gaugeMm)
        {
            SwitchSize? found = Of(size);
            if (found == null)
            {
                return default;
            }

            SwitchSize s = found.Value;
            float gauge = (gaugeMm > 0 ? gaugeMm : RailRules.StandardGaugeMm) / 1000f;
            float frog = Math.Min((float)Math.Sqrt(2.0 * s.Radius * gauge), s.Length * 0.9f);
            float heel = Math.Min((float)Math.Sqrt(2.0 * s.Radius * BladeHeelSpread), frog * 0.6f);
            float check = Math.Max(2f, frog * 0.12f);
            return new SwitchLayout
            {
                Toe = 0f,
                BladeHeel = heel,
                FrogNose = frog,
                CheckRailFrom = Math.Max(heel, frog - check),
                CheckRailTo = Math.Min(s.Length, frog + check),
                End = s.Length,
            };
        }
    }
}
