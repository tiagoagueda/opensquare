using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>Why a road segment is closed for works. Saved as a byte: append only.</summary>
    public enum RoadWorksKind : byte
    {
        /// <summary>A new road being built: closed until it is done.</summary>
        Construction,

        /// <summary>A built road being rebuilt to a new cross-section (lanes, pavements, surfaces).</summary>
        Rebuild,

        /// <summary>Resurfacing and repairs of a worn road (#154).</summary>
        Repair,

        /// <summary>A principal inspection of a bridge or viaduct (#153).</summary>
        BridgeInspection,

        /// <summary>Structural repairs of a bridge or viaduct (#153).</summary>
        BridgeRepair,

        /// <summary>A tunnel's maintenance closure: cleaning, equipment tests, inspection (#235).</summary>
        TunnelMaintenance,

        /// <summary>Repairs of a tunnel's lining and equipment after a major fire (#235).</summary>
        TunnelFireRepair,

        /// <summary>Repairing or rebuilding a road a disaster damaged (#360, <c>DisasterDamage</c>).</summary>
        DamageRepair,

        /// <summary>A road blocked until it is cleared: trees a storm threw across it, lava setting on it (#580).</summary>
        DebrisClearance,

        /// <summary>Renewing a tunnel's worn-out equipment (#1679).</summary>
        TunnelRenewal,

        /// <summary>
        /// Widening a tunnel's bores for the lanes or tracks it was given (#1758): the dig method is set up in it
        /// while they run (<see cref="RoadWorksRules.Joined"/>). Fitting it out for them without widening is
        /// <see cref="TunnelRenewal"/>.
        /// </summary>
        TunnelWidening,

        /// <summary>Renewing a bridge's worn deck, joints or machinery (#1765).</summary>
        BridgeRenewal,

        /// <summary>Widening a bridge's deck and piers (#1765).</summary>
        BridgeWidening,

        /// <summary>Taking a bridge down and building another in its place (#1765).</summary>
        BridgeReplacement,

        /// <summary>Taking a bridge down (#1765): its road goes when they end.</summary>
        BridgeDemolition,

        /// <summary>A bridge closed for works by the player (#1765).</summary>
        BridgeClosure,

        /// <summary>Hanging pipes or cables under a bridge, or taking them out (#1765): one lane closed.</summary>
        BridgeLines,
    }

    /// <summary>
    /// What building a stretch of road involves, for its build time
    /// (<see cref="RoadWorksRules.BuildDays"/>): its length and width, its kind,
    /// the earth moved for it and how hard the ground is to dig, and its
    /// viaducts and bridges (by length, or as designed: deck, piers, water). Plain data, so the times can be tested without the game.
    /// </summary>
    public struct RoadBuildQuantities
    {
        public RoadClass Class;

        /// <summary>Length along the centre line, metres (viaduct included).</summary>
        public double Length;

        /// <summary>Width of the whole cross-section, kerb to kerb and the pavements, metres.</summary>
        public double Width;

        /// <summary>Earth dug out and brought in, cubic metres.</summary>
        public double Cut, Fill;

        /// <summary>How hard the ground in the cuttings is to dig, basis points of ordinary ground (10 000; rock is more). 0 reads as ordinary.</summary>
        public int DigCostBp;

        /// <summary>Of <see cref="Length"/>, metres on viaduct.</summary>
        public double StructureLength;

        /// <summary>
        /// The designed bridges (#153): deck, piers, water foundations, spans.
        /// When there is no deck (a viaduct priced by length only) the viaduct
        /// is built at the plain rate by <see cref="StructureLength"/>.
        /// </summary>
        public BridgeQuantities Structures;
    }

    /// <summary>
    /// How long road works take, and which strips they close. A new road is
    /// built in a site set-up (by its kind), its earthworks (cuttings slower in
    /// hard ground), its paving (by area) and its bridges (by deck, piers and
    /// foundations in water, <see cref="StructureDays"/>), one after
    /// the other, and is closed until it is done. Works on a built road (a
    /// rebuild, repairs) may be phased: half the cross-section at a time, so the
    /// road stays partly open (<see cref="ClosedStrips"/>). Pure and
    /// deterministic; the simulation keeps the works on the segments
    /// (<c>Simulation.Roads.RoadWorksSystem</c>).
    /// </summary>
    public sealed class RoadWorksRules
    {
        /// <summary>
        /// Whether works build something, so that what is left of them takes the new time when the construction speed changes
        /// (#714, #1758, #1765): roads, wider tunnels, and on bridges what the player orders beside upkeep. Repairs, inspections and renewals keep their days.
        /// </summary>
        public static bool Builds(RoadWorksKind kind) => kind == RoadWorksKind.Construction || kind == RoadWorksKind.Rebuild || kind == RoadWorksKind.TunnelWidening
            || kind == RoadWorksKind.BridgeWidening || kind == RoadWorksKind.BridgeReplacement || kind == RoadWorksKind.BridgeDemolition || kind == RoadWorksKind.BridgeLines;

        /// <summary>Finished road (sub-base, base, surface, kerbs and drains) a site lays a day, square metres.</summary>
        public double PavedSquareMetresPerDay = 400.0;

        /// <summary>Earth a site moves a day in ordinary ground, cubic metres. Cut in harder ground goes slower by its dig cost.</summary>
        public double EarthCubicMetresPerDay = 2000.0;

        /// <summary>Viaduct built a day (piers, deck, parapets), metres of road, for viaducts known only by their length.</summary>
        public double ViaductMetresPerDay = 2.0;

        /// <summary>Set-up of a viaduct's site (piling rigs, falsework, a casting yard), days, when the road has one.</summary>
        public int ViaductSetupDays = 30;

        /// <summary>
        /// Set-up of a bridge site by the most demanding span type (<see cref="BridgeType"/>), days: casting yards, cranes,
        /// form travellers, pylon or tower cranes. No source gives the set-up of a bascule, swing or lift bridge: they take
        /// that of the girder bridge their span is, and the fitting of their machinery is not timed (#1765).
        /// </summary>
        public int[] StructureSetupDays = { 30, 45, 60, 90, 120, 45, 45, 45 };

        /// <summary>Each pier's piling and footing, days.</summary>
        public double PierDays = 5.0;

        /// <summary>Pier built a day (jump forms), metres of height.</summary>
        public double PierMetresPerDay = 2.0;

        /// <summary>A pier in water also needs a cofferdam and a foundation in the bed, days.</summary>
        public double WaterPierDays = 25.0;

        /// <summary>Each abutment (two per bridge), days.</summary>
        public double AbutmentDays = 6.0;

        /// <summary>Deck of plain viaduct spans laid a day (precast beams, slab, parapets), square metres.</summary>
        public double DeckSquareMetresPerDay = 60.0;

        /// <summary>Deck of long spans (girders, arches, stays, suspended decks) built a day, square metres.</summary>
        public double LongSpanDeckSquareMetresPerDay = 25.0;

        /// <summary>The longest span is built out from its supports (cantilevering, erecting segments) at this many metres a day, on top of its deck.</summary>
        public double MainSpanMetresPerDay = 3.0;

        /// <summary>How much of the shorter of substructure (piers) and deck overlaps the longer, per cent: the deck follows the piers along the bridge.</summary>
        public int StructureOverlapPercent = 50;

        /// <summary>Least works on any road, days.</summary>
        public int MinDays = 2;

        /// <summary>Phased works take this much longer than closing the whole road, per cent (two set-ups, traffic management).</summary>
        public int PhasedExtraPercent = 25;

        /// <summary>What traffic management (signs, cones, barriers, moving them between the halves) adds to the price of a rebuild that keeps a lane open, per cent of it (issue #730).</summary>
        public int TrafficManagementPercent = 10;

        /// <summary>The traffic management of phased works priced at <paramref name="worksCents"/>, cents; none for works that close the road.</summary>
        public long TrafficManagementCents(long worksCents, bool phased) =>
            phased && worksCents > 0 ? (worksCents * Math.Max(0, TrafficManagementPercent) + 50) / 100 : 0;

        /// <summary>The rules in force; the defaults unless a ruleset changes them (<c>road_works</c>). Setting null puts the defaults back.</summary>
        public static RoadWorksRules Current
        {
            get => s_Current;
            set => s_Current = value ?? new RoadWorksRules();
        }

        static RoadWorksRules s_Current = new RoadWorksRules();

        /// <summary>The set-up of a type's site, days; an error for a type the table does not have, never another type's.</summary>
        public int SetupDays(BridgeType type) => (int)type < StructureSetupDays.Length ? StructureSetupDays[(int)type]
            : throw new ArgumentOutOfRangeException(nameof(type), type, "no set-up time for this type of bridge");

        /// <summary>
        /// The part of a rebuild's price of <paramref name="cents"/> for <paramref name="metres"/> of road that is
        /// rebuilt as a road, not as tunnel works (<paramref name="tunnelWorksMetres"/> of them are): what keeping a
        /// lane open is priced on (<see cref="TrafficManagementCents"/>), since tunnel works close their tunnel and no
        /// lane is kept open there (#1758). 0 when all of it is tunnel works.
        /// </summary>
        public static long OpenRoadCents(long cents, double metres, double tunnelWorksMetres)
        {
            cents = Math.Max(0L, cents);
            if (tunnelWorksMetres <= 0.0 || metres <= 0.0) return cents;
            double open = Math.Max(0.0, metres - tunnelWorksMetres);
            return open < 0.005 ? 0 : (long)Math.Round(cents * (open / metres));
        }

        /// <summary>Site set-up before work starts, days, by the road's kind: a footpath in a day or two, a motorway in three weeks.</summary>
        public static int SetupDays(RoadClass roadClass) => roadClass switch
        {
            RoadClass.Footway => 1,
            RoadClass.Local => 4,
            RoadClass.Collector => 6,
            RoadClass.Rural => 6,
            RoadClass.Arterial => 10,
            RoadClass.Trunk => 14,
            RoadClass.Motorway => 21,
            _ => 5,
        };

        /// <summary>Days to build a new road of these quantities, whole days, at least <see cref="MinDays"/>.</summary>
        public int BuildDays(in RoadBuildQuantities q)
        {
            double length = Math.Max(0.0, q.Length);
            double structure = Math.Min(length, Math.Max(0.0, q.StructureLength));
            double width = Math.Max(0.0, q.Width);
            double dig = q.DigCostBp > 0 ? q.DigCostBp / 10_000.0 : 1.0;

            double days = SetupDays(q.Class);
            days += (Math.Max(0.0, q.Cut) * dig + Math.Max(0.0, q.Fill)) / Math.Max(1.0, EarthCubicMetresPerDay);
            days += (length - structure) * width / Math.Max(1.0, PavedSquareMetresPerDay);
            if (q.Structures.DeckArea > 0.0)
            {
                days += StructureDays(q.Structures);
            }
            else if (structure > 0.0)
            {
                days += ViaductSetupDays + structure / Math.Max(0.01, ViaductMetresPerDay);
            }

            return Math.Max(MinDays, (int)Math.Ceiling(days - 1e-9));
        }

        /// <summary>
        /// Days to build designed bridges (#153): the site set up for the most
        /// demanding span type (its design's own time where it has one, #1765); the substructure (abutments, each pier's
        /// foundation and its height, cofferdams for piers in water); the deck
        /// (viaduct spans faster than long spans, and the longest span built
        /// out from its supports). The deck follows the piers, so part of the
        /// shorter of the two overlaps the longer (<see cref="StructureOverlapPercent"/>).
        /// </summary>
        public double StructureDays(in BridgeQuantities b)
        {
            if (b.DeckArea <= 0.0)
            {
                return 0.0;
            }

            double longSpans = Math.Min(b.DeckArea, Math.Max(0.0, b.LongSpanDeckArea));
            double piers = Math.Max(1, b.Count) * 2.0 * AbutmentDays
                + Math.Max(0, b.Piers) * PierDays
                + Math.Max(0.0, b.PierMetres) / Math.Max(0.01, PierMetresPerDay)
                + Math.Max(0, b.PiersInWater) * WaterPierDays;
            double deck = (b.DeckArea - longSpans) / Math.Max(1.0, DeckSquareMetresPerDay)
                + longSpans / Math.Max(1.0, LongSpanDeckSquareMetresPerDay)
                + Math.Max(0.0, b.MainSpan) / Math.Max(0.01, MainSpanMetresPerDay);
            double overlap = Math.Max(0, Math.Min(100, StructureOverlapPercent)) / 100.0;
            return BridgeRules.Current.SetupDaysOf(b.Top, b.TopForm, SetupDays(b.Top)) + Math.Max(piers, deck) + (1.0 - overlap) * Math.Min(piers, deck);
        }

        /// <summary>
        /// Days to make a standing bridge wider (#1765), <paramref name="b"/> being the deck it gains and the piers widened
        /// for it: as long as building that much new bridge, longer when <paramref name="phased"/>.
        /// </summary>
        public int WideningDays(in BridgeQuantities b, bool phased)
        {
            double days = StructureDays(b) * (phased ? 1.0 + PhasedExtraPercent / 100.0 : 1.0);
            return (int)Math.Ceiling(days - 1e-9);
        }

        /// <summary>
        /// Days to rebuild <paramref name="reworkedWidth"/> metres of a road's
        /// cross-section along <paramref name="length"/> metres: half the set-up,
        /// then the paving; longer when <paramref name="phased"/>. 0 when nothing is reworked.
        /// </summary>
        public int RebuildDays(RoadClass roadClass, double length, double reworkedWidth, bool phased)
        {
            if (length <= 0.0 || reworkedWidth <= 0.0)
            {
                return 0;
            }

            double days = SetupDays(roadClass) * 0.5 + length * reworkedWidth / Math.Max(1.0, PavedSquareMetresPerDay);
            if (phased)
            {
                days *= 1.0 + PhasedExtraPercent / 100.0;
            }

            return Math.Max(MinDays, (int)Math.Ceiling(days - 1e-9));
        }

        /// <summary>Phased works do the first half of the cross-section first, then the second: the half being worked on at <paramref name="elapsedDays"/> of <paramref name="days"/>.</summary>
        public static int PhaseAt(int days, double elapsedDays) => days > 0 && elapsedDays * 2.0 >= days ? 1 : 0;

        /// <summary>
        /// Whether night works leave the road open at a calendar moment (#1745). Night works close it only from
        /// minute <paramref name="nightFrom"/> of the day up to minute <paramref name="nightTo"/>, over midnight when
        /// that is earlier; the same minute twice is works that close it all day, which never leave it open. Other
        /// works that joined them close it all day until <paramref name="dayUntilMs"/>. Without
        /// <paramref name="nights"/> (a calendar pace whose day lasts a few minutes only, where the streets have no
        /// night) night works close nothing.
        /// </summary>
        public static bool NightWorksOpen(int nightFrom, int nightTo, long dayUntilMs, long nowMs, bool nights = true)
        {
            if (nightFrom == nightTo || nowMs < dayUntilMs) return false;
            if (!nights) return true;
            long ofDay = nowMs - Calendar.GameCalendar.DayNumber(nowMs) * Calendar.GameCalendar.MsPerDay;
            return !Underground.NightClosing.IsShut(nightFrom, nightTo, (int)(ofDay / Calendar.GameCalendar.MsPerMinute));
        }

        /// <summary>
        /// The strips of a cross-section (left to right) closed in phase
        /// <paramref name="phase"/> (0 or 1) of phased works. A direction with two
        /// or more running lanes keeps half of them open in each phase (its
        /// left-hand ones are worked on first); everything else (a single lane
        /// each way, pavements, parking, cycle lanes, verges) is worked on by
        /// halves of the road, the left half first. So each phase keeps one
        /// pavement and at least one lane open: where the halves of the road would
        /// close every running lane at once (all of them in one half of it, beside
        /// parking or tracks), those lanes are taken by halves of themselves, and an
        /// only lane stays open while the rest is worked on (issue #730). A road of
        /// one lane each way so keeps one direction and the other goes round.
        /// </summary>
        public static bool[] ClosedStrips(IReadOnlyList<LaneType> types, IReadOnlyList<LaneDirection> directions, int phase)
        {
            int n = types?.Count ?? 0;
            var closed = new bool[n];
            var handled = new bool[n];
            bool first = phase == 0;
            foreach (LaneDirection direction in new[] { LaneDirection.Forward, LaneDirection.Backward })
            {
                var lanes = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    if (RunningLane(types[i]) && directions[i] == direction)
                    {
                        lanes.Add(i);
                    }
                }

                if (lanes.Count < 2)
                {
                    continue;
                }

                int firstHalf = (lanes.Count + 1) / 2;
                for (int j = 0; j < lanes.Count; j++)
                {
                    closed[lanes[j]] = (j < firstHalf) == first;
                    handled[lanes[j]] = true;
                }
            }

            int leftHalf = (n + 1) / 2;
            for (int i = 0; i < n; i++)
            {
                if (!handled[i])
                {
                    closed[i] = (i < leftHalf) == first;
                }
            }

            // Never every running lane at once: where one phase would close them all (the other then closes none).
            var running = new List<int>();
            bool open = false, shut = false;
            for (int i = 0; i < n; i++)
            {
                if (!RunningLane(types[i])) continue;
                running.Add(i);
                open |= !closed[i];
                shut |= closed[i];
            }

            if (!open || !shut)
            {
                for (int j = 0; j < running.Count; j++) closed[running[j]] = running.Count > 1 && (j < (running.Count + 1) / 2) == first;
            }

            return closed;
        }

        /// <summary>
        /// Which half of a road stays closed, of the two its works take in turn, while some of its strips are closed too: the
        /// one that holds most of those, the first where neither does. So half of a bridge that may carry no more stays closed
        /// while a line is laid along its edge (#1765), and the other half open.
        /// </summary>
        public static bool[] HalfWith(bool[] first, bool[] second, bool[] closed)
        {
            int inFirst = 0, inSecond = 0;
            for (int i = 0; i < closed.Length && i < first.Length; i++)
            {
                if (!closed[i]) continue;
                if (first[i]) inFirst++;
                if (second[i]) inSecond++;
            }

            return inSecond > inFirst ? second : first;
        }

        /// <summary>
        /// The strips closed by works at a bridge's edge (<see cref="RoadWorksKind.BridgeLines"/>): the outermost lane or
        /// track, on the right first and on the left for the second half of the works. Null where a road has only one lane:
        /// then it is closed as a whole.
        /// </summary>
        public static bool[] OneClosedLane(IReadOnlyList<LaneType> types, int phase)
        {
            int n = types?.Count ?? 0, first = -1, last = -1;
            for (int i = 0; i < n; i++)
            {
                if (!RunningLane(types[i])) continue;
                if (first < 0) first = i;
                last = i;
            }

            if (first == last) return null;
            var closed = new bool[n];
            closed[phase == 0 ? last : first] = true;
            return closed;
        }

        /// <summary>
        /// Whole days a road under works is still closed all day at <paramref name="nowMs"/> (#1745, #1758): the days
        /// works that close it all day have left; for night works (<paramref name="night"/>) only the days of the
        /// works that close it all day before them (up to <paramref name="dayUntilMs"/>), so none when there are
        /// none. Works that close it all day and are ordered meanwhile follow these days, and the nights go on after
        /// them: they are not turned into days.
        /// </summary>
        public static int AllDayDaysLeft(bool night, long endMs, long dayUntilMs, long nowMs)
        {
            long until = night ? Math.Min(dayUntilMs, endMs) : endMs;
            return until <= nowMs ? 0 : (int)((until - nowMs + Calendar.GameCalendar.MsPerDay - 1) / Calendar.GameCalendar.MsPerDay);
        }

        /// <summary>
        /// What works under way are once works of another kind join them: a tunnel being made wider, whatever was
        /// under way in it, since the dig method is then set up there and a further widening meanwhile needs no
        /// set-up of its own (#1758). Every other works keep the kind they started with; and a road still being
        /// built stays one being built, which is told by that kind everywhere.
        /// </summary>
        public static RoadWorksKind Joined(RoadWorksKind under, RoadWorksKind joins) =>
            joins == RoadWorksKind.TunnelWidening && under != RoadWorksKind.Construction ? joins : under;

        /// <summary>A lane traffic drives along (cars, buses, trams), as opposed to cycle lanes, parking or pavements.</summary>
        static bool RunningLane(LaneType type) => type == LaneType.Driving || type == LaneType.Bus || type == LaneType.LightRail || type == LaneType.Rail;
    }
}
