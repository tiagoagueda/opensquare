using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>What a terminal's gate, lorry park and ramps make of its rolling road (<see cref="RollingRoads.Figures"/>).</summary>
    public struct RollingRoadFigures
    {
        /// <summary>For the car-shuttle line's end here (<see cref="CarShuttles.SetEnds"/>).</summary>
        public int Booths, LaneMetres, LoadingLanes;

        /// <summary>Lorries a train carries, one a wagon.</summary>
        public int Lorries;
        public float TrainMetres;
        public int Cuts;

        /// <summary>Seconds a train stands there: wedges and checks, or the drive off and on when that takes longer, and its cuts.</summary>
        public int StandSeconds;

        /// <summary>Seconds its lorries need to drive off and on again before boarding closes, all its ramps at work.</summary>
        public int BoardingSeconds;

        /// <summary>What it still needs to open, English, translated when shown; null when nothing.</summary>
        public string Missing;
    }

    /// <summary>An open rolling road as a lorry's choice sees it.</summary>
    public struct RollingRoadSite
    {
        public int Line;
        public MapPoint Gate, RailwayEnd;

        /// <summary>Its ramp and lorry park take dangerous goods.</summary>
        public bool DangerousGoods;
    }

    /// <summary>
    /// Whole lorries with their drivers on a train between a terminal and the world beyond the map (#1363, 2.18). It
    /// carries road traffic, not rail goods, with the car shuttles' code (<see cref="CarShuttles"/>): this is only the
    /// terminal's figures and the lorry's choice.
    /// </summary>
    public static class RollingRoads
    {
        /// <summary>A road's length over the straight line between its ends.</summary>
        const double Detour = 1.3;

        /// <summary>
        /// A terminal's end of the line: a booth a gate lane, queueing lanes from the lorry park's bays, a loading lane a
        /// ramp; and its train. A lorry's length and moves are the car shuttles' own.
        /// </summary>
        public static RollingRoadFigures Figures(TerminalModel terminal, FreightPlaceRules places, FreightTrackRules tracks, ShuttleRules shuttles, float locoMetres, float wagonMetres)
        {
            places ??= FreightPlaceRules.Current;
            tracks ??= FreightTrackRules.Current;
            shuttles ??= ShuttleRules.Default;
            int bays = 0, ramps = 0;
            foreach (TerminalStore s in terminal.Stores)
            {
                if (s.Kind == FreightStorageKind.LorryPark) bays += Math.Max(0, s.Bays);
            }

            foreach (TerminalPlace p in terminal.Places)
            {
                if (p.Kind == LoadingPlaceKind.RollingRoadRamp) ramps++;
            }

            TerminalFigures train = terminal.RollingRoadFigures(tracks, locoMetres, wagonMetres);
            var f = new RollingRoadFigures
            {
                Booths = Math.Max(0, terminal.GateLanes),
                LaneMetres = places.RollingRoad.LaneBufferMetres + bays * shuttles.LorryMetres,
                LoadingLanes = ramps,
                Lorries = train.Wagons,
                TrainMetres = train.TrainMetres,
                Cuts = train.Cuts,
                Missing = terminal.GateLanes <= 0 ? NoGate : train.Missing,
            };
            long moves = (long)f.Lorries * (shuttles.DriveOffSeconds + shuttles.DriveOnSeconds) / Math.Max(1, ramps);
            f.BoardingSeconds = (int)Math.Min(86_400, moves + Math.Max(0, shuttles.BoardingClosesSeconds));
            long stand = Math.Max(places.RollingRoad.StandSeconds, moves) + (long)f.Cuts * tracks.RespotSeconds;
            f.StandSeconds = (int)(stand * 1_000 / terminal.StaffingMilli);
            return f;
        }

        /// <summary>
        /// The tick a train's stand is over with the staff there now (#2126): staff that come while it stands make it shorter,
        /// as if they had been there from its start, and staff that go never make it longer. Nor does it leave at once, half
        /// empty, when a faster pace or other hours make what it has stood look enough: its lorries still get off and on.
        /// </summary>
        /// <param name="ends">When it was to be over as reckoned before.</param>
        /// <param name="arrived">When the train came.</param>
        /// <param name="closedSeconds">How long the terminal was still closed then: no one worked the train meanwhile.</param>
        /// <param name="standSeconds">Its stand with the staff there now (<see cref="Figures"/>).</param>
        /// <param name="least">It stands until then whoever is there: the points, the locomotive's run round.</param>
        /// <param name="closedNow">The terminal is closed: nobody works or boards, so nothing changes.</param>
        /// <param name="boardingSeconds">What its lorries need from now (<see cref="RollingRoadFigures.BoardingSeconds"/>).</param>
        public static ulong StandEnds(ulong ends, ulong arrived, int closedSeconds, int standSeconds, ulong least, bool closedNow, int boardingSeconds, ulong now, int ticksPerSecond)
        {
            if (ends <= now || closedNow) return ends;
            ulong tps = (ulong)Math.Max(1, ticksPerSecond);
            ulong stands = ((ulong)Math.Max(0, closedSeconds) + (ulong)Math.Max(0, standSeconds)) * tps;
            return Math.Min(ends, Math.Max(Math.Max(arrived + stands, least), now + (ulong)Math.Max(0, boardingSeconds) * tps));
        }

        /// <summary>Whether a lorry with a good may ride at a site at all: dangerous goods where its ramp and lorry park take them, any division of class 1 never.</summary>
        public static bool MayRide(GoodDef good, in RollingRoadSite site) =>
            good != null && (!good.IsDangerous || (site.DangerousGoods && (good.UnClasses & UnClassSet.Class1) == 0));

        /// <summary>
        /// The train a lorry takes instead of the road, or not Ok (the road is cheaper, or no train takes it). A lorry on its
        /// way out drives to the terminal and leaves with the train; one coming in is booked beyond the map and drives on
        /// from the terminal. Both ways count their time, their kilometres and, by train, the fare; the road also counts
        /// the stretch beyond the map that the train covers (<see cref="RollingRoadRule.BeyondKm"/>). Time is the lorry's own
        /// (#2126): at the wheel the driver and the vehicle, in the queue and aboard the vehicle alone. Only terminals on the
        /// way; the first by line among equals.
        /// </summary>
        /// <param name="gateway">Where the road the goods were priced for leaves the map.</param>
        /// <param name="dangerous">The good's UN class: explosives never ride, others only where the site takes them.</param>
        /// <param name="drive">Seconds by road between two points, below 0 where there is no way.</param>
        /// <param name="join">A lorry booked before whose place it may share on a line, from an end, its own drive there so many seconds (#1694): asked before a place of its own. Not Ok when there is none.</param>
        /// <param name="reasons">Filled with why each site's train is not taken, by line (English); null for the one that is.</param>
        public static ShuttleQuote Best(CarShuttles shuttles, IReadOnlyList<RollingRoadSite> sites, MapPoint firm, MapPoint gateway, FreightDirection direction, UnClass dangerous,
            Func<MapPoint, MapPoint, int> drive, RollingRoadRule rule, ulong now, int ticksPerSecond,
            Func<ShuttleLine, int, float, ShuttleQuote> join = null, IDictionary<int, string> reasons = null)
        {
            var none = new ShuttleQuote { From = -1, GeneralisedSeconds = float.PositiveInfinity, Reason = NoneBetter };
            if (reasons != null && sites != null)
            {
                foreach (RollingRoadSite s in sites) reasons[s.Line] = NoneBetter;
            }

            if (shuttles == null || sites == null || drive == null || UnClassSet.Has(UnClassSet.Class1, dangerous)) return none;
            rule ??= FreightPlaceRules.Current.RollingRoad;
            bool export = direction == FreightDirection.Export;
            double perSecond = Math.Max(1, rule.LorryCentsPerHour) / 3600.0, waitingPerSecond = Math.Max(0, rule.LorryWaitingCentsPerHour) / 3600.0;
            double direct = Metres(firm, gateway);
            int tps = Math.Max(1, ticksPerSecond);
            int DriveSeconds(MapPoint at) => export ? drive(firm, at) : drive(at, firm);
            double KmCents(double straightMetres) => rule.LorryCentsPerKm * Detour * straightMetres / 1000.0;

            int road = DriveSeconds(gateway);
            double roadCents = road < 0
                ? double.PositiveInfinity
                : perSecond * (road + rule.BeyondKm * 3600.0 / Math.Max(1f, rule.BeyondKmh)) + KmCents(direct) + rule.LorryCentsPerKm * (double)rule.BeyondKm;

            ShuttleQuote best = none;
            double bestCents = roadCents;
            var byLine = new List<RollingRoadSite>(sites);
            byLine.Sort((a, b) => a.Line.CompareTo(b.Line));
            foreach (RollingRoadSite s in byLine)
            {
                if (dangerous != UnClass.None && !s.DangerousGoods) continue;
                double toTerminal = Metres(firm, s.Gate);
                if (toTerminal + Metres(s.RailwayEnd, gateway) > 2.0 * direct + 3_000.0) continue;
                ShuttleLine line = shuttles.Find(s.Line);
                if (line == null || line.Beyond < 0) continue;
                int there = DriveSeconds(s.Gate);
                if (there < 0) continue;
                int from = export ? 1 - line.Beyond : line.Beyond;
                ulong arrives = export ? now + (ulong)there * (ulong)tps : now;
                ShuttleQuote q = join?.Invoke(line, from, export ? there : 0f) ?? default;
                if (!q.Ok) q = shuttles.Quote(line, from, ShuttleVehicle.Lorry, 1, arrives, tps);
                if (!q.Ok)
                {
                    if (!best.Ok) best.Reason = q.Reason;
                    if (reasons != null) reasons[s.Line] = q.Reason;
                    continue;
                }

                q.DriveThereSeconds = export ? there : 0f;
                q.FareCents = FareCents(rule);
                double cents = waitingPerSecond * q.Seconds + perSecond * there + KmCents(toTerminal) + q.FareCents;
                q.Seconds += there;
                q.GeneralisedSeconds = (float)(cents / perSecond);
                if (cents >= bestCents) continue;
                best = q;
                bestCents = cents;
            }

            if (best.Ok && reasons != null) reasons[best.Line] = null;
            return best;
        }

        /// <summary>
        /// #1581: the fare as the choice weighs it, the one place that reads it. It is one real lorry's, as are the time and
        /// the kilometres it is weighed against, so it is not multiplied by the clock's time scale: that is for money booked
        /// to a line, whose trains each stand for several, and nothing is booked here (the railway keeps the fare).
        /// </summary>
        static long FareCents(RollingRoadRule rule) => Math.Max(0, rule.FareCents);

        static double Metres(MapPoint a, MapPoint b)
        {
            double dx = (double)a.X - b.X, dz = (double)a.Z - b.Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        // TRANSLATORS: what a railway terminal for lorries still needs before it opens: a gate where lorries check in.
        static readonly string NoGate = Translations.Mark("It needs a gate for the lorries");
        // TRANSLATORS: why a lorry does not take the train that carries lorries: the terminal is outside its opening hours.
        public static readonly string ClosedNow = Translations.Mark("The terminal was closed");
        // TRANSLATORS: why a lorry does not take the train that carries lorries.
        public static readonly string TooDangerous = Translations.Mark("Its goods are dangerous, and the trains here do not take them");
        // TRANSLATORS: why a lorry does not take the train that carries lorries: driving is better.
        public static readonly string NoneBetter = Translations.Mark("The road is better for this lorry");
    }
}
