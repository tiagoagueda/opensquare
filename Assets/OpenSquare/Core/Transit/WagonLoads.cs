using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>How the wagons of a call are worked one way: seconds before the first, seconds each takes and how many at once.</summary>
    public readonly struct FreightWork
    {
        public readonly double LeadSeconds, SecondsPerWagon;
        public readonly int Positions;

        public FreightWork(double leadSeconds, double secondsPerWagon, int positions)
        {
            LeadSeconds = Math.Max(0, leadSeconds);
            SecondsPerWagon = Math.Max(0, secondsPerWagon);
            Positions = Math.Max(1, positions);
        }

        /// <summary>
        /// Wagons worked over <paramref name="seconds"/> in all (#1363, a drawn terminal's tonnes an hour) while the load goes
        /// between <paramref name="lowKg"/> and <paramref name="highKg"/>, so that the last is done as the time is up.
        /// </summary>
        public static FreightWork Over(double leadSeconds, double seconds, int positions, long lowKg, long highKg, long wagonKg)
        {
            positions = Math.Max(1, positions);
            long wagons = wagonKg <= 0 || highKg <= lowKg ? 0 : (highKg + wagonKg - 1) / wagonKg - Math.Max(0, lowKg) / wagonKg;
            long rounds = Math.Max(1, (wagons + positions - 1) / positions);
            return new FreightWork(leadSeconds, seconds / rounds, positions);
        }
    }

    /// <summary>
    /// A freight train's call at a stop, as its wagons were worked there (#939):
    /// when it pulled in, what it carried then, what came off and went on, and how
    /// the yard worked its wagons (<see cref="RailFreight.HandlingSeconds(long, int, long, int)"/>).
    /// Kept by the run for the view to draw the loads going off and on
    /// (<see cref="WagonLoads.AtCall"/>); not saved, so a loaded game shows the
    /// wagons as they are until the next call. Default: no call known.
    /// </summary>
    public readonly struct FreightCall
    {
        /// <summary>Movement-clock tick the train pulled in.</summary>
        public readonly ulong ArrivedTick;

        /// <summary>Kilograms aboard when it pulled in, unloaded there and loaded there.</summary>
        public readonly long BeforeKg, OffKg, OnKg;

        /// <summary>What each wagon carries when full, kilograms.</summary>
        public readonly long WagonKg;

        /// <summary>The seconds the unloading took (shunting included).</summary>
        public readonly int OffSeconds;

        /// <summary>How the wagons are unloaded, from when it pulled in, and loaded, from when they are empty.</summary>
        public readonly FreightWork Unloading, Loading;

        /// <summary>A call at an old yard or a station: the shunting before each way, and wagons that take as long to load as to unload.</summary>
        public FreightCall(ulong arrivedTick, long beforeKg, long offKg, long onKg, long wagonKg, int secondsPerWagon, int positions, int offSeconds)
            : this(arrivedTick, beforeKg, offKg, onKg, wagonKg, offSeconds, new FreightWork(RailFreight.ShuntMinutes * 60, secondsPerWagon, positions), new FreightWork(RailFreight.ShuntMinutes * 60, secondsPerWagon, positions))
        {
        }

        public FreightCall(ulong arrivedTick, long beforeKg, long offKg, long onKg, long wagonKg, int offSeconds, in FreightWork unloading, in FreightWork loading)
        {
            ArrivedTick = arrivedTick;
            BeforeKg = Math.Max(0, beforeKg);
            OffKg = Math.Max(0, offKg);
            OnKg = Math.Max(0, onKg);
            WagonKg = wagonKg;
            OffSeconds = Math.Max(0, offSeconds);
            Unloading = unloading;
            Loading = loading;
        }

        /// <summary>Whether a call is known (its wagons have a payload).</summary>
        public bool IsSet => WagonKg > 0;

        /// <summary>Kilograms aboard once the goods for the stop are off, and once the goods there are on.</summary>
        public long AfterOffKg => Math.Max(0, BeforeKg - OffKg);
        public long AfterKg => AfterOffKg + OnKg;
    }

    /// <summary>
    /// How loaded each wagon of a freight train is, 0 empty to 1 full (#939), for
    /// drawing its load (<c>load-*</c> nodes, <see cref="Assets.ModelMotion.LoadShown"/>).
    /// The goods aboard (<see cref="RailFreightBook.AboardKg"/>: the simulation knows
    /// what each train carries) fill the wagons one after another from the first,
    /// the one behind the locomotive as the train leaves its yard. At a call the
    /// wagons are worked as the yard works them: after the shunting, unloaded from
    /// the last loaded one forwards, then loaded from the first empty one back,
    /// as many at once as the yard has positions for the cargo, each over the
    /// seconds a wagon takes, so the load leaves and grows wagon by wagon. Pure,
    /// from simulation state only, so every player sees the same.
    /// </summary>
    public static class WagonLoads
    {
        /// <summary>How full wagon <paramref name="wagon"/> (0 the first) is with <paramref name="aboardKg"/> aboard, filled in order.</summary>
        public static float Filled(long aboardKg, long wagonKg, int wagon)
        {
            if (wagonKg <= 0 || wagon < 0 || aboardKg <= 0) return 0f;
            long inIt = aboardKg - wagon * wagonKg;
            if (inIt <= 0) return 0f;
            return inIt >= wagonKg ? 1f : inIt / (float)wagonKg;
        }

        /// <summary>
        /// Which wagon (0 the first, as <see cref="Filled"/> counts them) is the car
        /// <paramref name="car"/> places behind the locomotive (1 the first wagon) of a
        /// train of <paramref name="cars"/> with its locomotive in front. Going out from
        /// the yard the first wagon is behind the locomotive; on the way back to it (and
        /// standing there as it came in) the locomotive has run round, so it is the last.
        /// -1 for the locomotive itself.
        /// </summary>
        public static int WagonOf(int car, int cars, bool homeward)
        {
            if (car <= 0 || car >= cars) return -1;
            return homeward ? cars - 1 - car : car - 1;
        }

        /// <summary>
        /// How full wagon <paramref name="wagon"/> is <paramref name="seconds"/> after the
        /// train pulled in for <paramref name="call"/>: as it came in during the shunting,
        /// then emptying while the goods for the stop come off, then filling while the
        /// goods there go on; as it leaves once all are worked.
        /// </summary>
        public static float AtCall(in FreightCall call, int wagon, double seconds)
        {
            if (!call.IsSet) return 0f;
            if (call.OnKg > 0)
            {
                double loadStart = call.OffSeconds + call.Loading.LeadSeconds;
                if (call.OffKg <= 0 || seconds >= loadStart) return Worked(call, call.AfterOffKg, call.AfterKg, loadStart, wagon, seconds, false);
            }

            return call.OffKg > 0 ? Worked(call, call.BeforeKg, call.AfterOffKg, call.Unloading.LeadSeconds, wagon, seconds, true) : Filled(call.BeforeKg, call.WagonKg, wagon);
        }

        /// <summary>Seconds a wagon's doors or hatches take to open before it is worked, and to shut after it (#944).</summary>
        public const double DoorEaseSeconds = 3.0;

        /// <summary>
        /// How far open the doors and hatches of wagon <paramref name="wagon"/> are <paramref name="seconds"/> after the train
        /// pulled in for <paramref name="call"/> (#944), 0 shut to 1 open: a wagon whose load changes opens
        /// <see cref="DoorEaseSeconds"/> before the yard works it, stays open while it is worked (each over
        /// <see cref="FreightWork.SecondsPerWagon"/>, in the order <see cref="AtCall"/> works them) and shuts after. A wagon
        /// that is not worked, or a train with no call known, is shut. Covered wagons' sliding doors and walls, tank lids
        /// and covered hoppers' roof hatches follow it (<c>door+z</c>, <c>door-z</c>, <c>hinge-x</c>).
        /// </summary>
        public static float Working(in FreightCall call, int wagon, double seconds)
        {
            if (!call.IsSet || wagon < 0) return 0f;
            float open = 0f;
            if (call.OffKg > 0) open = Math.Max(open, Window(call, call.BeforeKg, call.AfterOffKg, call.Unloading.LeadSeconds, wagon, seconds, true));
            if (call.OnKg > 0) open = Math.Max(open, Window(call, call.AfterOffKg, call.AfterKg, call.OffSeconds + call.Loading.LeadSeconds, wagon, seconds, false));
            return open;
        }

        /// <summary>How open a wagon is while its load goes from <paramref name="fromKg"/> to <paramref name="toKg"/> from <paramref name="start"/> seconds (the same order and times as <see cref="Worked"/>).</summary>
        static float Window(in FreightCall call, long fromKg, long toKg, double start, int wagon, double seconds, bool unloading)
        {
            long w = call.WagonKg;
            if (w <= 0 || Filled(fromKg, w, wagon) == Filled(toKg, w, wagon)) return 0f;
            long lo = Math.Min(fromKg, toKg), hi = Math.Max(fromKg, toKg);
            long first = lo / w, last = (hi + w - 1) / w - 1;
            long turn = unloading ? last - wagon : wagon - first;
            FreightWork work = unloading ? call.Unloading : call.Loading;
            double begins = start + turn / work.Positions * work.SecondsPerWagon;
            double ends = begins + work.SecondsPerWagon;
            double opening = (seconds - (begins - DoorEaseSeconds)) / DoorEaseSeconds;
            double shutting = (ends + DoorEaseSeconds - seconds) / DoorEaseSeconds;
            return (float)Math.Max(0.0, Math.Min(1.0, Math.Min(opening, shutting)));
        }

        /// <summary>
        /// A wagon while the load goes from <paramref name="fromKg"/> to <paramref name="toKg"/>
        /// from <paramref name="start"/> seconds: the wagons whose load changes are worked in
        /// turn (the last first when <paramref name="unloading"/>), <see cref="FreightWork.Positions"/>
        /// at once, each over <see cref="FreightWork.SecondsPerWagon"/>, its load changing evenly.
        /// </summary>
        static float Worked(in FreightCall call, long fromKg, long toKg, double start, int wagon, double seconds, bool unloading)
        {
            long w = call.WagonKg;
            float from = Filled(fromKg, w, wagon), to = Filled(toKg, w, wagon);
            if (from == to) return to;
            long lo = Math.Min(fromKg, toKg), hi = Math.Max(fromKg, toKg);
            long first = lo / w, last = (hi + w - 1) / w - 1;
            long turn = unloading ? last - wagon : wagon - first;
            FreightWork work = unloading ? call.Unloading : call.Loading;
            double begins = start + turn / work.Positions * work.SecondsPerWagon;
            double done = work.SecondsPerWagon <= 0 ? (seconds >= begins ? 1.0 : 0.0) : (seconds - begins) / work.SecondsPerWagon;
            float p = (float)Math.Max(0.0, Math.Min(1.0, done));
            return from + (to - from) * p;
        }
    }
}
