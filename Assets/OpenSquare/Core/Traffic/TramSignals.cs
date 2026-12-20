using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// How tram signal heads look, by region (#1259; the ruleset's <c>tram_signals</c>, docs/RULESETS.md).
    /// Append only: rulesets and saved games name them by <see cref="TramSignalRules.NameOf"/>.
    /// </summary>
    public enum TramSignalStyle : byte
    {
        /// <summary>
        /// White bars on a black disc, most of Europe (Germany's BOStrab F0–F5, France's R17, the Netherlands,
        /// Belgium, the United Kingdom...): a horizontal bar stops, a vertical bar goes straight on, a bar
        /// leaning left or right goes that way, a dot warns of a stop to come, and a lamp under them shows
        /// that the tram's call was heard.
        /// </summary>
        Bars,

        /// <summary>
        /// The United States' and Canada's light rail signals (MUTCD 2009, Figure 8C-3): lunar white bars
        /// as in Europe, and the vertical bar flashing to warn of a stop to come (its note 2).
        /// </summary>
        BarsNorthAmerica,

        /// <summary>
        /// Japan: yellow arrows under the car signal (Road Traffic Act enforcement order, art. 2): a tram may
        /// go the way a yellow arrow points; with no arrow lit it obeys the car signal.
        /// </summary>
        Arrows,

        /// <summary>
        /// Russia and its neighbours (Russian traffic rules 6.8): four lunar white lights set as a "T". A tram
        /// may go only while the bottom light and one top light are lit: left, middle or right for its way;
        /// the three top lights alone stop it.
        /// </summary>
        FourLights,

        /// <summary>No tram heads: trams obey the car signal heads, as before #1259.</summary>
        CarHeads,

        /// <summary>
        /// Australia's and New Zealand's T lights (#1297; Australian Road Rules 274 to 278, AS 1742.14): an
        /// illuminated letter T, red to stop, yellow to stop if it can be done safely, white to go, straight
        /// on or turning as the track lies, whatever the car signal shows. Some light rail lines of the
        /// United States use a T too, which a ruleset can choose.
        /// </summary>
        TLights,
    }

    /// <summary>The ways a tram signal can send a tram, as flags (several turns may go at once).</summary>
    [Flags]
    public enum TramDirections : byte
    {
        None = 0,
        Straight = 1,
        Left = 2,
        Right = 4,
    }

    /// <summary>
    /// The lamps of a tram signal head (#1259), one bit each, named as the nodes of the models
    /// (Tools/assets/tram_signals.py), so the drawing lights the same lamps the rules choose.
    /// </summary>
    [Flags]
    public enum TramLamps : uint
    {
        None = 0,

        // White bars (Bars, BarsNorthAmerica).
        BarHorizontal = 1 << 0,
        BarVertical = 1 << 1,
        BarLeft = 1 << 2,
        BarRight = 1 << 3,
        Dot = 1 << 4,

        /// <summary>The call lamp under a European head: the tram's call was heard (BOStrab's "A").</summary>
        Call = 1 << 5,

        // Yellow arrows (Arrows).
        ArrowLeft = 1 << 6,
        ArrowStraight = 1 << 7,
        ArrowRight = 1 << 8,

        // Four lights as a T (FourLights).
        TopLeft = 1 << 9,
        TopMiddle = 1 << 10,
        TopRight = 1 << 11,
        Bottom = 1 << 12,

        /// <summary>Not a lamp: the lit lamps flash (North America's warning of a stop to come).</summary>
        Flashing = 1 << 15,

        // An illuminated letter T each (TLights).
        TeeRed = 1 << 16,
        TeeYellow = 1 << 17,
        TeeWhite = 1 << 18,
    }

    /// <summary>The colour a tram lamp lights in.</summary>
    public enum TramLampColour : byte
    {
        White,
        Yellow,
        Red,
    }

    /// <summary>
    /// Tram signals (#1259; docs/design/TRAFFIC.md "Tram signals"): what a tram head shows, the
    /// tram stage of a signal plan (a stage only trams call, run on demand) and the detection up
    /// the track that calls it. Pure, so it is tested in .NET.
    /// </summary>
    public static class TramSignals
    {
        /// <summary>
        /// A tram is detected this far up the track before the stop line, metres: actuated signals see it
        /// from here (cars only from <c>TrafficSim.DetectorMetres</c>), so the tram stage is ready when it
        /// arrives. Tram detection loops or radio beacons stand about 100–200 m before a junction.
        /// </summary>
        public const float DetectorMetres = 120f;

        /// <summary>
        /// The lamps a head of <paramref name="style"/> lights for its track when the stage showing is in
        /// <paramref name="phase"/> and lets the ways in <paramref name="allowed"/> go (none: the track has
        /// red). <paramref name="called"/>: a tram has called and waits for its stage (the call lamp).
        /// </summary>
        public static TramLamps LampsOf(TramSignalStyle style, SignalPhase phase, TramDirections allowed, bool called = false)
        {
            bool go = allowed != TramDirections.None && phase == SignalPhase.Green;
            bool prepare = allowed != TramDirections.None && phase == SignalPhase.Amber;
            switch (style)
            {
                case TramSignalStyle.Bars:
                {
                    TramLamps lamps = go ? Bars(allowed) : prepare ? TramLamps.Dot : TramLamps.BarHorizontal;
                    return called && !go ? lamps | TramLamps.Call : lamps;
                }

                case TramSignalStyle.BarsNorthAmerica:
                    return go ? Bars(allowed) : prepare ? TramLamps.BarVertical | TramLamps.Flashing : TramLamps.BarHorizontal;

                case TramSignalStyle.Arrows:
                    if (!go) return TramLamps.None; // the car head's red or amber stands
                    return ((allowed & TramDirections.Left) != 0 ? TramLamps.ArrowLeft : 0) |
                           ((allowed & TramDirections.Straight) != 0 ? TramLamps.ArrowStraight : 0) |
                           ((allowed & TramDirections.Right) != 0 ? TramLamps.ArrowRight : 0);

                case TramSignalStyle.FourLights:
                    if (!go) return TramLamps.TopLeft | TramLamps.TopMiddle | TramLamps.TopRight; // no warning aspect: stop
                    return TramLamps.Bottom |
                           ((allowed & TramDirections.Left) != 0 ? TramLamps.TopLeft : 0) |
                           ((allowed & TramDirections.Straight) != 0 ? TramLamps.TopMiddle : 0) |
                           ((allowed & TramDirections.Right) != 0 ? TramLamps.TopRight : 0);

                case TramSignalStyle.TLights: // one T for every way; no call lamp
                    return go ? TramLamps.TeeWhite : prepare ? TramLamps.TeeYellow : TramLamps.TeeRed;

                default:
                    return TramLamps.None;
            }
        }

        static TramLamps Bars(TramDirections allowed) =>
            ((allowed & TramDirections.Straight) != 0 ? TramLamps.BarVertical : 0) |
            ((allowed & TramDirections.Left) != 0 ? TramLamps.BarLeft : 0) |
            ((allowed & TramDirections.Right) != 0 ? TramLamps.BarRight : 0);

        // ---------------------------------------------------------------- the heads' layout

        /// <summary>
        /// A head's plate, metres (width, height), in the driver's view; the models (Tools/assets/tram_signals.py)
        /// are built to these numbers, and the lit lamps drawn over them with <see cref="ShapeOf"/>.
        /// </summary>
        public static (float width, float height) PlateOf(TramSignalStyle style) => style switch
        {
            TramSignalStyle.Arrows => (0.96f, 0.34f),
            TramSignalStyle.FourLights => (0.62f, 0.52f),
            TramSignalStyle.CarHeads => (0f, 0f),
            _ => (0.38f, 0.98f),
        };

        /// <summary>The plate of a points indicator, metres (width, height): one lamp, its bars as a European head's.</summary>
        public static readonly (float width, float height) PointsPlate = (0.34f, 0.34f);

        /// <summary>
        /// How far a model's lens faces stand in front of its origin, metres: the lit lamps are drawn just proud
        /// of them. Tools/assets/tram_signals.py builds each head centred on its depth and checks its
        /// <c>LENS_FACE</c> against this.
        /// </summary>
        public const float LensFace = 0.065f;

        /// <summary>
        /// The round lens a lamp lights, in the driver's view, metres from the plate's centre (+x to the driver's
        /// right, +y up) and its diameter: a bars head's bars all lie in its stop lens or its go lens, the dot and
        /// the call lamp in lenses of their own; on a points indicator (<paramref name="points"/>) its one lens.
        /// The models' lenses are built to these numbers.
        /// </summary>
        public static (float x, float y, float diameter) LensOf(TramSignalStyle style, TramLamps lamp, bool points = false)
        {
            if (points)
            {
                return (0f, 0f, 0.26f);
            }

            switch (lamp)
            {
                case TramLamps.BarHorizontal: return (0f, 0.33f, 0.26f);
                case TramLamps.BarVertical:
                case TramLamps.BarLeft:
                case TramLamps.BarRight: return (0f, 0.07f, 0.26f);
                case TramLamps.Dot: return (0f, -0.19f, 0.16f);
                case TramLamps.Call: return (0f, -0.38f, 0.1f);
                case TramLamps.ArrowLeft: return (-0.3f, 0f, 0.24f);
                case TramLamps.ArrowStraight: return (0f, 0f, 0.24f);
                case TramLamps.ArrowRight: return (0.3f, 0f, 0.24f);
                case TramLamps.TopLeft: return (-0.19f, 0.11f, 0.15f);
                case TramLamps.TopMiddle: return (0f, 0.11f, 0.15f);
                case TramLamps.TopRight: return (0.19f, 0.11f, 0.15f);
                case TramLamps.Bottom: return (0f, -0.13f, 0.15f);
                case TramLamps.TeeRed: return (0f, 0.3f, 0.26f);
                case TramLamps.TeeYellow: return (0f, 0f, 0.26f);
                case TramLamps.TeeWhite: return (0f, -0.3f, 0.26f);
                default: return default;
            }
        }

        /// <summary>
        /// A lit lamp's shape, centred in its lens (<see cref="LensOf"/>) and within its outline: a bar
        /// <see cref="TramLampShape.Length"/> long at <see cref="TramLampShape.Angle"/> degrees anticlockwise
        /// from the horizontal, or a round lamp (length = width) that fills most of its lens. On a points
        /// indicator (<paramref name="points"/>) the bars sit in its one lens.
        /// </summary>
        public static TramLampShape ShapeOf(TramSignalStyle style, TramLamps lamp, bool points = false)
        {
            (float x, float y, float d) = LensOf(style, lamp, points);
            switch (lamp)
            {
                // A bars head has a lens for stop on top and one for the ways to go under it (an LED lamp shows
                // the bar the way allows), the dot under that and the small call lamp at the bottom.
                case TramLamps.BarHorizontal: return new TramLampShape(x, y, 0.22f, 0.05f, 0f);
                case TramLamps.BarVertical: return new TramLampShape(x, y, 0.22f, 0.05f, 90f);
                case TramLamps.BarLeft: return new TramLampShape(x, y, 0.22f, 0.05f, 135f);   // its top leans left
                case TramLamps.BarRight: return new TramLampShape(x, y, 0.22f, 0.05f, 45f);   // its top leans right
                case TramLamps.ArrowLeft: return new TramLampShape(x, y, 0.18f, 0.055f, 180f);
                case TramLamps.ArrowStraight: return new TramLampShape(x, y, 0.18f, 0.055f, 90f);
                case TramLamps.ArrowRight: return new TramLampShape(x, y, 0.18f, 0.055f, 0f);
                case TramLamps.TeeRed:
                case TramLamps.TeeYellow:
                case TramLamps.TeeWhite: return new TramLampShape(x, y, 0.18f, 0.045f, 90f);   // the T's upright; its bar: CrossbarOf
                case TramLamps.Dot:
                case TramLamps.Call:
                case TramLamps.TopLeft:
                case TramLamps.TopMiddle:
                case TramLamps.TopRight:
                case TramLamps.Bottom: return new TramLampShape(x, y, d * 0.85f, d * 0.85f, 0f);   // the lens lit
                default: return default;
            }
        }

        /// <summary>The bar across the top of a lit T (#1297), drawn with the upright <see cref="ShapeOf"/> gives; false for every other lamp.</summary>
        public static bool CrossbarOf(TramSignalStyle style, TramLamps lamp, out TramLampShape bar)
        {
            bar = default;
            if (lamp != TramLamps.TeeRed && lamp != TramLamps.TeeYellow && lamp != TramLamps.TeeWhite) return false;
            TramLampShape upright = ShapeOf(style, lamp);
            bar = new TramLampShape(upright.X, upright.Y + (upright.Length - upright.Width) * 0.5f, 0.17f, upright.Width, 0f);
            return true;
        }

        /// <summary>Every lamp a style's head has (for the models), each once.</summary>
        public static TramLamps LampsOfHead(TramSignalStyle style) => style switch
        {
            TramSignalStyle.Bars => TramLamps.BarHorizontal | TramLamps.BarVertical | TramLamps.BarLeft | TramLamps.BarRight | TramLamps.Dot | TramLamps.Call,
            TramSignalStyle.BarsNorthAmerica => TramLamps.BarHorizontal | TramLamps.BarVertical | TramLamps.BarLeft | TramLamps.BarRight,
            TramSignalStyle.Arrows => TramLamps.ArrowLeft | TramLamps.ArrowStraight | TramLamps.ArrowRight,
            TramSignalStyle.FourLights => TramLamps.TopLeft | TramLamps.TopMiddle | TramLamps.TopRight | TramLamps.Bottom,
            TramSignalStyle.TLights => TramLamps.TeeRed | TramLamps.TeeYellow | TramLamps.TeeWhite,
            _ => TramLamps.None,
        };

        /// <summary>The model of a style's head in the asset catalog (core.europe-city), or null for none.</summary>
        public static string ModelOf(TramSignalStyle style)
        {
            // Spelled out so the asset-use check finds each model by name.
            switch (style)
            {
                case TramSignalStyle.Bars: return "tram-signal-bars";
                case TramSignalStyle.BarsNorthAmerica: return "tram-signal-bars-north-america";
                case TramSignalStyle.Arrows: return "tram-signal-arrows";
                case TramSignalStyle.FourLights: return "tram-signal-four-lights";
                case TramSignalStyle.TLights: return "tram-signal-t-lights";
                default: return null;
            }
        }

        /// <summary>The model of a points indicator in the asset catalog.</summary>
        public const string PointsModel = "tram-points-indicator";

        /// <summary>Whether a style draws tram heads of its own (all but <see cref="TramSignalStyle.CarHeads"/>).</summary>
        public static bool HasTramHeads(TramSignalStyle style) => style != TramSignalStyle.CarHeads;

        /// <summary>Whether a style's tram head stands alone (a tram obeys it only), or beside the car head as Japan's arrows do.</summary>
        public static bool ReplacesCarHead(TramSignalStyle style) => style != TramSignalStyle.CarHeads && style != TramSignalStyle.Arrows;

        /// <summary>A lamp's colour: Japan's arrows are yellow, a T its own colour, every other tram lamp lunar white.</summary>
        public static TramLampColour ColourOf(TramLamps lamp)
        {
            switch (lamp)
            {
                case TramLamps.ArrowLeft:
                case TramLamps.ArrowStraight:
                case TramLamps.ArrowRight:
                case TramLamps.TeeYellow: return TramLampColour.Yellow;
                case TramLamps.TeeRed: return TramLampColour.Red;
                default: return TramLampColour.White;
            }
        }

        /// <summary>The bits of <see cref="TramLamps"/> that are lamps, for going through them one by one (bit 15 is <see cref="TramLamps.Flashing"/>, not a lamp).</summary>
        public const int LampBits = 19;

        // ---------------------------------------------------------------- the tram stage

        /// <summary>
        /// Whether the first tram not yet let through on a track has called the junction at its end (#1294): it
        /// goes on over it (<paramref name="goesOn"/>; a tram whose trip ends at a stop before it does not call)
        /// and is on the detectors, <paramref name="metresToLine"/> before the stop line. The call lamp lights
        /// for it until its stage shows (<see cref="LampsOf"/>).
        /// </summary>
        public static bool IsCalled(bool goesOn, float metresToLine) => goesOn && metresToLine <= DetectorMetres;

        /// <summary>
        /// Whether a tram should call for an on-call tram stage now, where the junction gives it no
        /// priority (#430 off): only when the stage showing ends (amber or all-red), so the tram stage
        /// comes in its turn between two stages and no green is cut short; and only when the tram is
        /// near (<paramref name="ticksToLine"/> within <paramref name="leadTicks"/> of the clearance).
        /// With priority the rules of <see cref="TransitPriority.ShouldCall"/> apply instead.
        /// </summary>
        public static bool ShouldCallInTurn(SignalPhase planPhase, int planTicksLeft, int ticksToLine, int allRed, int leadTicks)
        {
            ticksToLine = Math.Max(0, ticksToLine);
            return planPhase switch
            {
                SignalPhase.Green => false,
                SignalPhase.Amber => ticksToLine <= planTicksLeft + allRed + leadTicks,
                _ => ticksToLine <= planTicksLeft + leadTicks,
            };
        }

        /// <summary>
        /// The stages of a default signal plan with tram movements of their own (#1259), as masks of the
        /// junction's movements (at most 64): first the stages of every other movement (cars, buses, bikes,
        /// crossings), filled greedily as before (A/B Street's greedy assignment); then each stage takes
        /// whatever else fits, trams included, so a tram goes with the traffic beside it where nothing
        /// crosses it. Tram movements that fit no stage get tram stages of their own, which also take what
        /// fits; these are <c>onCall</c>: they run only when a tram calls (detected up the track), so the
        /// junction keeps its cycle when no tram comes. Where the junction has no other stage at all, the
        /// tram stages are its cycle and not on call.
        /// </summary>
        /// <param name="count">Movements (at most 64).</param>
        /// <param name="conflicts">Each movement's conflict mask.</param>
        /// <param name="tram">Each movement: a tram's (out of tram track).</param>
        public static List<(ulong mask, bool onCall)> PlanStages(int count, IReadOnlyList<ulong> conflicts, IReadOnlyList<bool> tram)
        {
            count = Math.Min(count, 64);
            var result = new List<(ulong mask, bool onCall)>();
            var others = new List<int>();
            var trams = new List<int>();
            for (int m = 0; m < count; m++)
            {
                (tram[m] ? trams : others).Add(m);
            }

            var masks = Greedy(others, conflicts);
            Expand(masks, count, conflicts);
            ulong covered = 0;
            foreach (ulong mask in masks)
            {
                covered |= mask;
            }

            var left = new List<int>();
            foreach (int m in trams)
            {
                if ((covered & (1ul << m)) == 0) left.Add(m);
            }

            var tramMasks = Greedy(left, conflicts);
            Expand(tramMasks, count, conflicts);
            bool onCall = masks.Count > 0;
            foreach (ulong mask in masks) result.Add((mask, false));
            foreach (ulong mask in tramMasks) result.Add((mask, onCall));
            return result;
        }

        static List<ulong> Greedy(List<int> movements, IReadOnlyList<ulong> conflicts)
        {
            var remaining = new List<int>(movements);
            var masks = new List<ulong>();
            ulong current = 0;
            while (remaining.Count > 0)
            {
                int add = remaining.FindIndex(m => (conflicts[m] & current) == 0);
                if (add >= 0)
                {
                    current |= 1ul << remaining[add];
                    remaining.RemoveAt(add);
                    continue;
                }

                if (current == 0)
                {
                    break; // a movement conflicting with itself cannot happen; guard anyway
                }

                masks.Add(current);
                current = 0;
            }

            if (current != 0) masks.Add(current);
            return masks;
        }

        static void Expand(List<ulong> masks, int count, IReadOnlyList<ulong> conflicts)
        {
            for (int s = 0; s < masks.Count; s++)
            {
                ulong mask = masks[s];
                for (int m = 0; m < count; m++)
                {
                    if ((mask & (1ul << m)) == 0 && (conflicts[m] & mask) == 0)
                    {
                        mask |= 1ul << m;
                    }
                }

                masks[s] = mask;
            }
        }

        /// <summary>
        /// Whether a stage (its protected and give-way masks) is a tram stage: it lets at least one tram
        /// movement go and no other vehicle movement (crossings for people on foot may go with it).
        /// </summary>
        public static bool IsTramStage(ulong protectedMask, ulong yieldMask, int count, IReadOnlyList<bool> tram, IReadOnlyList<bool> crossing)
        {
            ulong all = protectedMask | yieldMask;
            bool any = false;
            for (int m = 0; m < Math.Min(count, 64); m++)
            {
                if ((all & (1ul << m)) == 0 || crossing[m]) continue;
                if (!tram[m]) return false;
                any = true;
            }

            return any;
        }
    }

    /// <summary>Where a lamp lies on a tram signal head and its shape (<see cref="TramSignals.ShapeOf"/>).</summary>
    public readonly struct TramLampShape
    {
        /// <summary>Its centre from the plate's, metres: +x to the driver's right, +y up.</summary>
        public readonly float X, Y;

        /// <summary>A bar's length and width, metres; a round lamp's diameter in both.</summary>
        public readonly float Length, Width;

        /// <summary>Degrees anticlockwise from the horizontal, in the driver's view.</summary>
        public readonly float Angle;

        public TramLampShape(float x, float y, float length, float width, float angle)
        {
            X = x;
            Y = y;
            Length = length;
            Width = width;
            Angle = angle;
        }

        /// <summary>A round lamp, not a bar.</summary>
        public bool Round => Length == Width;
    }

    /// <summary>
    /// Which tram signal style a game uses (#1259): the ruleset's <c>tram_signals</c>, a style or a
    /// table of regions by country, taken for the ruleset's country, else the map's. Scripting sets
    /// it when a ruleset is activated (<see cref="Set"/>); with no ruleset, or one that names no style,
    /// the built-in regions (<see cref="BuiltIn"/>) decide.
    /// </summary>
    public static class TramSignalRules
    {
        static TramSignalStyle? s_Default;
        static Dictionary<string, TramSignalStyle> s_ByCountry;
        static string s_RulesetCountry = string.Empty;

        /// <summary>
        /// Sets the rules: <paramref name="defaultStyle"/> for countries no region names (null: the built-in
        /// regions), <paramref name="byCountry"/> by ISO code, for a ruleset of <paramref name="rulesetCountry"/>.
        /// </summary>
        public static void Set(TramSignalStyle? defaultStyle, IReadOnlyDictionary<string, TramSignalStyle> byCountry, string rulesetCountry)
        {
            s_Default = defaultStyle;
            s_RulesetCountry = (rulesetCountry ?? string.Empty).Trim().ToUpperInvariant();
            s_ByCountry = null;
            if (byCountry != null && byCountry.Count > 0)
            {
                s_ByCountry = new Dictionary<string, TramSignalStyle>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, TramSignalStyle> kv in byCountry) s_ByCountry[kv.Key.Trim().ToUpperInvariant()] = kv.Value;
            }
        }

        /// <summary>Back to no ruleset: the built-in regions.</summary>
        public static void Reset() => Set(null, null, null);

        /// <summary>The style for a game on a map of <paramref name="mapCountry"/> (ISO code, empty when unknown).</summary>
        public static TramSignalStyle StyleFor(string mapCountry)
        {
            string country = s_RulesetCountry.Length > 0 ? s_RulesetCountry : (mapCountry ?? string.Empty).Trim().ToUpperInvariant();
            if (s_ByCountry != null && country.Length > 0 && s_ByCountry.TryGetValue(country, out TramSignalStyle style)) return style;
            return s_Default ?? BuiltIn(country);
        }

        /// <summary>Countries whose tram signals are four lights as a "T" (Russia's traffic rules, kept by its neighbours).</summary>
        static readonly HashSet<string> s_FourLights = new HashSet<string>(StringComparer.Ordinal)
        {
            "RU", "BY", "UA", "MD", "KZ", "UZ", "KG", "TJ", "TM", "GE", "AM", "AZ", "LV", "LT", "EE",
        };

        /// <summary>The style with no ruleset choice: Japan's arrows, North America's bars, Australia's and New Zealand's T lights, the T of four lights from Russia to Central Asia, else Europe's bars.</summary>
        public static TramSignalStyle BuiltIn(string country)
        {
            country = (country ?? string.Empty).Trim().ToUpperInvariant();
            if (country == "JP") return TramSignalStyle.Arrows;
            if (country == "US" || country == "CA") return TramSignalStyle.BarsNorthAmerica;
            if (country == "AU" || country == "NZ") return TramSignalStyle.TLights;
            return s_FourLights.Contains(country) ? TramSignalStyle.FourLights : TramSignalStyle.Bars;
        }

        static readonly (string name, TramSignalStyle style)[] s_Names =
        {
            ("bars", TramSignalStyle.Bars),
            ("bars_north_america", TramSignalStyle.BarsNorthAmerica),
            ("arrows", TramSignalStyle.Arrows),
            ("four_lights", TramSignalStyle.FourLights),
            ("car_heads", TramSignalStyle.CarHeads),
            ("t_lights", TramSignalStyle.TLights),
        };

        /// <summary>A style's name in rulesets.</summary>
        public static string NameOf(TramSignalStyle style)
        {
            foreach ((string name, TramSignalStyle s) in s_Names)
            {
                if (s == style) return name;
            }

            return "bars";
        }

        /// <summary>The style a ruleset names (case and spaces ignored).</summary>
        public static bool TryParse(string text, out TramSignalStyle style)
        {
            string key = (text ?? string.Empty).Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
            foreach ((string name, TramSignalStyle s) in s_Names)
            {
                if (name == key)
                {
                    style = s;
                    return true;
                }
            }

            style = TramSignalStyle.Bars;
            return false;
        }

        /// <summary>Every style's name, for error messages and docs.</summary>
        public static IEnumerable<string> Names()
        {
            foreach ((string name, _) in s_Names) yield return name;
        }
    }
}
