using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>How a station is carried: on the ground, on a viaduct (the deck is widened for it) or in a tunnel (a box dug and fitted out).</summary>
    public enum StationLevel : byte
    {
        Surface,
        Elevated,
        Underground,
    }

    /// <summary>The signalling objects of a stretch of station track, counted (#1378, #1395): what is priced and what is drawn.</summary>
    public struct SignalCounts
    {
        public int MainSignals;
        public int DistantSignals;
        public int ShuntingSignals;
        /// <summary>Turnouts with a point machine (a <c>point_end</c> each).</summary>
        public int PointEnds;
        public int TrapPoints;
        /// <summary>Turnouts on wired track (an <c>ohle_over_turnout</c> each).</summary>
        public int OhleTurnouts;
        /// <summary>Interlockings (one per station area).</summary>
        public int Interlockings;

        public int Signals => MainSignals + DistantSignals + ShuntingSignals;

        /// <summary>One axle-counter or track-circuit section per signal and per point end.</summary>
        public int Sections => Signals + PointEnds;

        public static SignalCounts operator +(SignalCounts a, SignalCounts b) => new SignalCounts
        {
            MainSignals = a.MainSignals + b.MainSignals,
            DistantSignals = a.DistantSignals + b.DistantSignals,
            ShuntingSignals = a.ShuntingSignals + b.ShuntingSignals,
            PointEnds = a.PointEnds + b.PointEnds,
            TrapPoints = a.TrapPoints + b.TrapPoints,
            OhleTurnouts = a.OhleTurnouts + b.OhleTurnouts,
            Interlockings = a.Interlockings + b.Interlockings,
        };
    }

    /// <summary>One railway lane of a station's track, as the signal rules see it (the facts <c>RailSignalPresenter</c> reads from the traffic network).</summary>
    public struct SignalLane
    {
        public float Length;
        /// <summary>The lane's kind, <see cref="RailKind"/> + 1 (0 unknown), as <c>Lane.RailKind</c>.</summary>
        public byte RailKind;
        /// <summary>A railway turn leads into the lane's start.</summary>
        public bool RailTurnIn;
        /// <summary>The entrance is after a junction (more than one lane joins, or it is one way out of points).</summary>
        public bool AfterJunction;
        /// <summary>Metres of track since the last signal behind the lane's start.</summary>
        public float SinceLastSignal;
        /// <summary>Railway turns leaving the lane's end.</summary>
        public int RailTurnsOut;
        /// <summary>A turn leaving the end conflicts with a railway turn from another lane (a merge or a crossing).</summary>
        public bool TurnConflictsAtEnd;
        /// <summary>The line speed on the lane, m/s.</summary>
        public float LineMetresPerSecond;
        /// <summary>Metres from the lane's home signal back to the nearest main signal on the approach (infinity: none).</summary>
        public float MetresToMainSignal;
        /// <summary>The track is wired: a turnout on it carries overhead equipment.</summary>
        public bool Wired;
    }

    /// <summary>
    /// Prices for stations and their track as pure functions (#1395; #1385, #1378): a platform by length, width, height and
    /// level, each station part with the height factors and the regional ones, turnouts at 2.5 times their track plus a point
    /// end (X5), station systems per metre without signalling (X6), signalling by what the layout counts to (the same rules
    /// the signals are drawn by), the design and live-line markups (S6) and upkeep. Everything in cents, the ruleset's prices
    /// at the 2024 EU level made regional by <see cref="PriceFactors"/> (X7, X8). Creates no entities and draws nothing.
    /// </summary>
    public static class StationPricing
    {
        // ---- Station parts ----

        /// <summary>
        /// A part's price, cents. Stairs, escalators and lifts take their rise in <paramref name="measure"/>, a footbridge or
        /// concourse its area, a station box its volume. A platform's edge and deck go by <paramref name="heightMm"/> (0 or less: no factor).
        /// </summary>
        public static long PartCents(string key, in PartMeasure measure, int heightMm = 0, PriceFactors factors = null, StationPartCosts costs = null)
        {
            costs ??= StationPartCosts.Current;
            long cents = costs.Part(key).PriceCents(measure, factors);
            return key == StationPartKeys.Platform && heightMm > 0 ? cents * costs.HeightFactorBp(heightMm) / 10_000 : cents;
        }

        /// <summary>A part's upkeep for a year, cents, for a part built for <paramref name="priceCents"/> (staff on top, X11).</summary>
        public static long PartUpkeepCentsPerYear(string key, long priceCents, PriceFactors factors = null, StationPartCosts costs = null) =>
            (costs ?? StationPartCosts.Current).Part(key).UpkeepCentsPerYear(priceCents, factors);

        /// <summary>
        /// A platform of <paramref name="kind"/>'s price, cents: edge and deck for its length and width by its height, and by
        /// <paramref name="level"/> the viaduct widening under it (per m²) or the cut-and-cover box it brings
        /// (<see cref="StationBox.For"/>: the kind's <c>box_depth</c> and <c>box_extra_width</c>, #1390) and its systems
        /// (X6: per metre, no signalling).
        /// </summary>
        public static long PlatformCents(PlatformKind kind, float length, float width, int heightMm, StationLevel level = StationLevel.Surface,
            PriceFactors factors = null, StationPartCosts costs = null, PlatformRules rules = null)
        {
            costs ??= StationPartCosts.Current;
            return costs.PlatformCents(length, width, heightMm, factors) + StructureCents(kind, level, length, width, factors, costs, rules);
        }

        /// <summary>
        /// What carrying a platform of <paramref name="kind"/> at <paramref name="level"/> costs besides its parts, cents: 0
        /// on the ground; the viaduct widening; underground its box (<see cref="StationBox"/>) and the systems.
        /// </summary>
        public static long StructureCents(PlatformKind kind, StationLevel level, float length, float width, PriceFactors factors = null,
            StationPartCosts costs = null, PlatformRules rules = null)
        {
            if (level != StationLevel.Underground) return StructureCents(level, length, width, 0f, factors, costs);
            costs ??= StationPartCosts.Current;
            return StationBox.For(kind, length, width, rules).DigCents(factors, costs) + StationSystemsCents(length, factors, costs);
        }

        /// <summary>
        /// A platform's price with a box of a given depth, cents: edge and deck for its length and width by its height, and by
        /// <paramref name="level"/> the viaduct widening under it (per m²) or a box of the platform's own length and width,
        /// <paramref name="boxDepth"/> deep (0: the main line's <c>box_depth</c>), and its systems. A platform drawn on
        /// tunnel track is priced by its kind's box instead (the overload with a <see cref="PlatformKind"/>).
        /// </summary>
        public static long PlatformCents(float length, float width, int heightMm, StationLevel level = StationLevel.Surface,
            float boxDepth = 0f, PriceFactors factors = null, StationPartCosts costs = null)
        {
            costs ??= StationPartCosts.Current;
            return costs.PlatformCents(length, width, heightMm, factors) + StructureCents(level, length, width, boxDepth, factors, costs);
        }

        /// <summary>What carrying a station of this size at <paramref name="level"/> costs besides its parts, cents: 0 on the ground (box depth 0: the main line's <c>box_depth</c>).</summary>
        public static long StructureCents(StationLevel level, float length, float width, float boxDepth = 0f,
            PriceFactors factors = null, StationPartCosts costs = null)
        {
            costs ??= StationPartCosts.Current;
            if (boxDepth <= 0f) boxDepth = PlatformRules.Current.Kind(PlatformKind.Heavy).BoxDepth;
            switch (level)
            {
                case StationLevel.Elevated:
                    return costs.Part(StationPartKeys.ViaductWidening).PriceCents(new PartMeasure(area: length * width), factors);
                case StationLevel.Underground:
                    return costs.Part(StationPartKeys.StationBox).PriceCents(new PartMeasure(volume: length * width * boxDepth), factors)
                        + StationSystemsCents(length, factors, costs);
                default:
                    return 0;
            }
        }

        /// <summary>An underground station's systems (ventilation, fire safety, information) per metre of its length, cents; no signalling (X6).</summary>
        public static long StationSystemsCents(float length, PriceFactors factors = null, StationPartCosts costs = null) =>
            (costs ?? StationPartCosts.Current).Part(StationPartKeys.StationSystems).PriceCents(new PartMeasure(length: length), factors);

        /// <summary>Track moved apart to make room for an island, cents: the kind's track and wire price a metre for <paramref name="length"/> metres at the rule's share (<see cref="StationPartCosts.SpreadTrackRelayBp"/>).</summary>
        public static long SpreadTrackCents(float length, RailKind kind, int tracks = 1, RailRules rules = null, StationPartCosts costs = null)
        {
            rules ??= RailRules.Current;
            RailKindRules k = rules.Kind(kind);
            long perMetre = k.CostPerTrackMetreCents + k.OverheadPerTrackMetreCents;
            return (long)Math.Round(perMetre * (double)length * Math.Max(1, tracks) * (costs ?? StationPartCosts.Current).SpreadTrackRelayBp / 10_000.0);
        }

        // ---- Turnouts ----

        /// <summary>A turnout's track hardware, cents: its length of track at <see cref="SignallingCosts.TurnoutTrackFactorBp"/> (2.5×, X5). Not regional: track prices are the ruleset's own.</summary>
        public static long TurnoutTrackCents(byte size, RailKind kind, RailRules rules = null) => RailSwitches.PriceCents(size, kind, rules);

        /// <summary>
        /// A whole turnout, cents: the track hardware, its point end with the markups (S6) and, on wired track, the overhead
        /// equipment over it. 0 for size 0 (no switch).
        /// </summary>
        public static long TurnoutCents(byte size, RailKind kind, bool wired = false, bool liveLine = false, PriceFactors factors = null,
            RailRules rules = null, SignallingCosts costs = null)
        {
            long track = TurnoutTrackCents(size, kind, rules);
            if (track <= 0) return 0;
            costs ??= SignallingCosts.Current;
            long cents = track + costs.ItemCents(SignallingKeys.PointEnd, PartMeasure.One, liveLine, factors);
            if (wired) cents += costs.ItemCents(SignallingKeys.OhleOverTurnout, PartMeasure.One, liveLine, factors);
            return cents;
        }

        /// <summary>A turnout's upkeep for a year, cents: 3 % of its track hardware (S5) and its point end's and overhead's own upkeep.</summary>
        public static long TurnoutUpkeepCentsPerYear(byte size, RailKind kind, bool wired = false, PriceFactors factors = null,
            RailRules rules = null, SignallingCosts costs = null)
        {
            long track = TurnoutTrackCents(size, kind, rules);
            if (track <= 0) return 0;
            costs ??= SignallingCosts.Current;
            long cents = track * costs.TurnoutUpkeepBp / 10_000 + ItemUpkeep(costs, SignallingKeys.PointEnd, 1, factors);
            if (wired) cents += ItemUpkeep(costs, SignallingKeys.OhleOverTurnout, 1, factors);
            return cents;
        }

        // ---- Signalling ----

        /// <summary>
        /// Counts the signalling objects of station track with the rules the signals are drawn by (<see cref="TrackEnds"/>,
        /// <see cref="HomeSignals"/>): an entrance signal after a junction or a block's length of track, a home signal at a
        /// lane end that splits or merges (with a distant one when the main signal behind is too near), a shunting signal at a
        /// siding's exit. <paramref name="turnouts"/> point ends are counted too (X5: one per turnout), as is one interlocking when
        /// anything is signalled. Metro track runs on moving blocks: no signals on a plain run.
        /// </summary>
        public static SignalCounts Count(IReadOnlyList<SignalLane> lanes, int turnouts = 0, int trapPoints = 0)
        {
            var c = new SignalCounts { PointEnds = Math.Max(0, turnouts), TrapPoints = Math.Max(0, trapPoints) };
            foreach (SignalLane lane in lanes)
            {
                if (TrackEnds.SignalDue(lane.RailTurnIn, lane.AfterJunction, lane.SinceLastSignal, TrackEnds.PlainRunBlock(lane.RailKind)))
                {
                    c.MainSignals++;
                }

                if (HomeSignals.NeedsHome(lane.RailTurnsOut, lane.TurnConflictsAtEnd, lane.Length))
                {
                    c.MainSignals++;
                    bool movingBlock = lane.RailKind != 0 && !MovingBlock.PlainRunSignals((RailKind)(lane.RailKind - 1));
                    if (HomeSignals.NeedsDistant(movingBlock, lane.LineMetresPerSecond, lane.MetresToMainSignal)) c.DistantSignals++;
                }

                if (TrackEnds.ShuntingSignalAtExit(lane.RailTurnIn, lane.RailTurnsOut > 0, lane.Length)) c.ShuntingSignals++;
                if (lane.Wired && lane.RailTurnsOut >= 2) c.OhleTurnouts++;
            }

            c.Interlockings = c.Signals + c.PointEnds > 0 ? 1 : 0;
            return c;
        }

        /// <summary>
        /// What the counted signalling costs, cents: every object at its price with the design markup (S6) and, where the work
        /// is on a line with timetabled service, the live-line one, made regional by the civil factor (X7). A relay interlocking
        /// (<paramref name="relay"/>: an era before about 1985) costs more. Turnout track hardware is not in it: see <see cref="TurnoutTrackCents"/>.
        /// </summary>
        public static long SignallingCents(in SignalCounts n, bool liveLine, bool relay = false, PriceFactors factors = null, SignallingCosts costs = null)
        {
            costs ??= SignallingCosts.Current;
            long total = 0;
            foreach ((string key, int qty) in Items(n))
            {
                if (qty <= 0) continue;
                long cents = costs.ItemCents(key, PartMeasure.One, liveLine, factors) * qty;
                if (relay && key == SignallingKeys.Interlocking) cents = cents * costs.RelayInterlockingBp / 10_000;
                total += cents;
            }

            return total;
        }

        /// <summary>The upkeep of the counted signalling for a year, cents (no markups: they are one-off).</summary>
        public static long SignallingUpkeepCentsPerYear(in SignalCounts n, bool relay = false, PriceFactors factors = null, SignallingCosts costs = null)
        {
            costs ??= SignallingCosts.Current;
            long total = 0;
            foreach ((string key, int qty) in Items(n))
            {
                if (qty <= 0) continue;
                long cents = ItemUpkeep(costs, key, qty, factors);
                if (relay && key == SignallingKeys.Interlocking) cents = cents * costs.RelayInterlockingBp / 10_000;
                total += cents;
            }

            return total;
        }

        /// <summary>
        /// Train protection over station track, cents: ETCS level 1 or 2 (<paramref name="level"/>) per metre of track and the
        /// RBC interface per interlocking, or CBTC on metro track per metre (S4: new metro track's moving block is folded into
        /// its track price, so a caller passes it only for existing metro track that gets it).
        /// </summary>
        public static long TrainProtectionCents(int level, float trackMetres, int interlockings, bool liveLine, PriceFactors factors = null, SignallingCosts costs = null)
        {
            costs ??= SignallingCosts.Current;
            var m = new PartMeasure(length: trackMetres);
            long cents = costs.ItemCents(level >= 2 ? SignallingKeys.EtcsLevel2 : SignallingKeys.EtcsLevel1, m, liveLine, factors);
            if (level >= 1 && interlockings > 0) cents += costs.ItemCents(SignallingKeys.EtcsInterlocking, PartMeasure.One, liveLine, factors) * interlockings;
            return level <= 0 ? 0 : cents;
        }

        /// <summary>CBTC over <paramref name="trackMetres"/> of existing metro track, cents (S4).</summary>
        public static long CbtcCents(float trackMetres, bool liveLine, PriceFactors factors = null, SignallingCosts costs = null) =>
            (costs ?? SignallingCosts.Current).ItemCents(SignallingKeys.Cbtc, new PartMeasure(length: trackMetres), liveLine, factors);

        /// <summary>The markups of S6 on a price, cents: design always, the live-line share besides where the work is on a line with timetabled service.</summary>
        public static long WithMarkups(long cents, bool liveLine, SignallingCosts costs = null)
        {
            costs ??= SignallingCosts.Current;
            return cents + cents * (costs.DesignMarkupBp + (liveLine ? costs.LiveLineMarkupBp : 0)) / 10_000;
        }

        /// <summary>
        /// Whether an item is part of a station's throat (X4): turnouts, signals, point ends, sections, trap points and the
        /// interlocking. A station preset never includes them; they are drawn and paid separately.
        /// </summary>
        public static bool IsThroatItem(string key) =>
            key == SignallingKeys.Interlocking || key == SignallingKeys.MainSignal || key == SignallingKeys.DistantSignal
            || key == SignallingKeys.ShuntingSignal || key == SignallingKeys.PointEnd || key == SignallingKeys.Section
            || key == SignallingKeys.TrapPoint || key == SignallingKeys.OhleOverTurnout || key == SignallingKeys.EtcsInterlocking;

        static IEnumerable<(string key, int qty)> Items(SignalCounts n)
        {
            yield return (SignallingKeys.Interlocking, n.Interlockings);
            yield return (SignallingKeys.MainSignal, n.MainSignals);
            yield return (SignallingKeys.DistantSignal, n.DistantSignals);
            yield return (SignallingKeys.ShuntingSignal, n.ShuntingSignals);
            yield return (SignallingKeys.PointEnd, n.PointEnds);
            yield return (SignallingKeys.Section, n.Sections);
            yield return (SignallingKeys.TrapPoint, n.TrapPoints);
            yield return (SignallingKeys.OhleOverTurnout, n.OhleTurnouts);
        }

        static long ItemUpkeep(SignallingCosts costs, string key, int qty, PriceFactors factors)
        {
            PartCost part = costs.Part(key);
            long price = part.PriceCents(PartMeasure.One, factors, CostFamily.Signalling);
            return part.UpkeepCentsPerYear(price, factors, CostFamily.Signalling) * qty;
        }
    }
}
