using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>What the player is told about an airport's fuel (issue #1440).</summary>
    public enum FuelNoticeKind : byte
    {
        /// <summary>The tanker drivers are on strike: nothing comes by road.</summary>
        Strike,

        /// <summary>The airport's pipeline broke.</summary>
        PipelineBreak,

        /// <summary>The road tankers, or the pipeline, are back.</summary>
        RoadBack,
        PipelineBack,

        /// <summary>The stock went below the days of cover that warn, below those the airlines count on, or to nothing.</summary>
        Low,
        OwnFuel,
        Empty,
    }

    public struct FuelNotice
    {
        public FuelNoticeKind Kind;

        /// <summary><see cref="Airport.Number"/>.</summary>
        public int Airport;

        /// <summary>How many days a disruption lasts (0 for the others).</summary>
        public int Days;
    }

    /// <summary>
    /// The random disruptions of the airports' fuel (issue #1440), by the
    /// region's rules (<see cref="AerodromeRules.FuelStrikesPerYear"/>,
    /// <see cref="AerodromeRules.FuelPipelineBreaksPerYear"/>). Each day's draw
    /// is a function of the world's seed, the day and the airport alone: nothing
    /// is kept between days, so every machine draws the same, and so does a
    /// loaded game.
    /// </summary>
    public static class FuelDisruptions
    {
        const ulong StrikeStream = 0x5354_5249_4B45_1440UL, BreakStream = 0x4252_4541_4B53_1440UL;

        /// <summary>The days a tanker drivers' strike beginning on <paramref name="day"/> lasts, 0 for none: the same for every airport.</summary>
        public static int StrikeDays(uint seed, long day, AerodromeRules rules) =>
            Draw(seed, StrikeStream, day, 0, rules.FuelStrikesPerYear, rules.FuelStrikeDaysMin, rules.FuelStrikeDaysMax);

        /// <summary>The days a break of an airport's pipeline on <paramref name="day"/> lasts, 0 for none.</summary>
        public static int BreakDays(uint seed, long day, int airport, AerodromeRules rules) =>
            Draw(seed, BreakStream, day, airport, rules.FuelPipelineBreaksPerYear, rules.FuelPipelineBreakDaysMin, rules.FuelPipelineBreakDaysMax);

        static int Draw(uint seed, ulong stream, long day, int key, double perYear, int min, int max)
        {
            if (perYear <= 0) return 0;
            ulong h = Mix(Mix(Mix(stream ^ seed) ^ unchecked((ulong)day)) ^ unchecked((uint)key));
            if (Unit(h) >= perYear / 365.0) return 0;
            int span = Math.Max(0, max - min) + 1;
            return min + Math.Min(span - 1, (int)(Unit(Mix(h)) * span));
        }

        /// <summary>SplitMix64's step.</summary>
        static ulong Mix(ulong z)
        {
            unchecked
            {
                z += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        static double Unit(ulong h) => (h >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>
    /// The airports' fuel day by day in a running game (issues #1440 and #1442):
    /// the disruptions, what each pipeline comes out at (<see cref="FuelMap"/>),
    /// the day's step (<see cref="AirportFuel.Step"/>), the road tankers sent
    /// (<see cref="Tankers"/>) and what the player is told
    /// (<see cref="TakeNotices"/>). Plain C#; saved by <see cref="Write"/>.
    /// </summary>
    public sealed class AirportFuelSupply
    {
        public const int SaveVersion = 1;

        /// <summary>The road tankers on their way.</summary>
        public AirportTankers Tankers { get; } = new AirportTankers();

        /// <summary>The worst level told of each airport since it last had plenty, by number.</summary>
        readonly SortedDictionary<int, FuelLevel> m_Told = new SortedDictionary<int, FuelLevel>();

        readonly List<FuelNotice> m_Notices = new List<FuelNotice>();

        /// <summary>
        /// Moves an airport's fuel to <paramref name="day"/>, one day after the
        /// other: the day's draws, its pipelines' sources, its step and its road
        /// tankers, which leave from <paramref name="tick"/> on.
        /// </summary>
        public void StepTo(Airport airport, long day, uint seed, FuelMap map, ulong tick, long msPerTick, AerodromeRules rules = null)
        {
            AirportPlan plan = airport?.Plan;
            if (plan == null || day == long.MinValue) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportFuelState st = plan.Fuel;
            st.RoadDriven = true;
            if (st.Day == long.MinValue || day < st.Day)
            {
                map?.Link(plan, day, r);
                AirportFuel.Step(plan, day, r);
                return;
            }

            for (long d = Math.Max(st.Day + 1, day - 400); d <= day; d++)
            {
                bool open = airport.IsOpenOn(d);   // one still being built: nobody strikes there and no tanker comes
                if (open) DrawDisruptions(airport, d, seed, r);
                map?.Link(plan, d, r);
                long before = st.DeliveredPipelineL;
                AirportFuel.Step(plan, d, r);
                map?.Carry(plan, st.DeliveredPipelineL - before, d, r);
                map?.CarryRail(plan, st.RailTodayL, d, r);
                if (open) Tankers.Send(airport, d, map, tick, msPerTick, r);
            }
        }

        void DrawDisruptions(Airport a, long day, uint seed, AerodromeRules r)
        {
            AirportPlan plan = a.Plan;
            if (Ended(plan.Fuel.RoadDownUntil, day)) Tell(FuelNoticeKind.RoadBack, a, 0);
            if (Ended(plan.Fuel.PipelineDownUntil, day)) Tell(FuelNoticeKind.PipelineBack, a, 0);
            if (HasOpen(plan, AirportPartKind.FuelRack, day) && !AirportFuel.IsDown(plan, FuelReceiptMode.Road, day))
            {
                int days = FuelDisruptions.StrikeDays(seed, day, r);
                if (days > 0) Disrupt(a, FuelReceiptMode.Road, day, days);
            }

            if (HasOpen(plan, AirportPartKind.FuelPipeline, day) && !AirportFuel.IsDown(plan, FuelReceiptMode.Pipeline, day))
            {
                int days = FuelDisruptions.BreakDays(seed, day, a.Number, r);
                if (days > 0) Disrupt(a, FuelReceiptMode.Pipeline, day, days);
            }
        }

        static bool Ended(long until, long day) => until != long.MinValue && until == day - 1;

        /// <summary>Whether the airport has a part of a kind open.</summary>
        public static bool HasOpen(AirportPlan plan, AirportPartKind kind, long day)
        {
            foreach (AirportPart p in plan.Of(kind))
            {
                if (p.IsOpenOn(day)) return true;
            }

            return false;
        }

        /// <summary>
        /// Takes a way of supply of an airport down for <paramref name="days"/> days,
        /// <paramref name="day"/> the first, and tells the player; 0 days ends the
        /// disruption there is. Road tankers already on their way still arrive. A
        /// pipeline brings a day's fuel as the day begins: one broken later that day
        /// misses the <paramref name="days"/> after it, so that a break of one day counts.
        /// </summary>
        public void Disrupt(Airport a, FuelReceiptMode mode, long day, int days)
        {
            bool road = mode == FuelReceiptMode.Road;
            if (days <= 0)
            {
                if (!AirportFuel.IsDown(a.Plan, mode, day)) return;
                AirportFuel.Disrupt(a.Plan, mode, long.MinValue);
                Tell(road ? FuelNoticeKind.RoadBack : FuelNoticeKind.PipelineBack, a, 0);
                return;
            }

            bool came = !road && a.Plan.Fuel.Day != long.MinValue && a.Plan.Fuel.Day >= day;
            AirportFuel.Disrupt(a.Plan, mode, came ? day + days : day + days - 1);
            if (road) Tankers.CancelWaiting(a.Number);
            Tell(road ? FuelNoticeKind.Strike : FuelNoticeKind.PipelineBreak, a, days);
        }

        /// <summary>
        /// Tells of each airport whose stock went to a worse level than was told
        /// since it last had plenty: once a level, until its cover is back half way
        /// between the warning and the preferred days, so a stock that hovers round
        /// a limit does not tell again and again.
        /// </summary>
        public void Watch(AirportBook book, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            foreach (int number in new List<int>(m_Told.Keys))
            {
                if (book.Find(number) == null) m_Told.Remove(number);
            }

            double enough = (r.FuelDaysWarn + Math.Max(r.FuelDaysWarn, r.FuelDaysPreferred)) * 0.5;
            foreach (Airport a in book.Open)
            {
                if (a.Plan == null || !AirportFuel.HasFarm(a.Plan, book.Day)) continue;
                FuelLevel level = AirportFuel.LevelOf(a.Plan, book.Day, r);
                m_Told.TryGetValue(a.Number, out FuelLevel told);
                if (level > told)
                {
                    m_Told[a.Number] = level;
                    Tell(level == FuelLevel.Low ? FuelNoticeKind.Low : level == FuelLevel.OwnFuel ? FuelNoticeKind.OwnFuel : FuelNoticeKind.Empty, a, 0);
                }
                else if (told != FuelLevel.Plenty && level == FuelLevel.Plenty && AirportFuel.CoverDays(a.Plan, book.Day, r) >= enough)
                {
                    m_Told.Remove(a.Number);
                }
            }
        }

        void Tell(FuelNoticeKind kind, Airport a, int days) => m_Notices.Add(new FuelNotice { Kind = kind, Airport = a.Number, Days = days });

        /// <summary>What there is to tell since the last call, in order.</summary>
        public List<FuelNotice> TakeNotices()
        {
            var taken = new List<FuelNotice>(m_Notices);
            m_Notices.Clear();
            return taken;
        }

        public void Clear()
        {
            m_Told.Clear();
            m_Notices.Clear();
            Tankers.Clear();
        }

        /// <summary>The levels told, then the notices not taken yet, then the tankers.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Told.Count);
            foreach (KeyValuePair<int, FuelLevel> kv in m_Told)
            {
                w.Write(kv.Key);
                w.Write((byte)kv.Value);
            }

            w.Write(m_Notices.Count);
            foreach (FuelNotice n in m_Notices)
            {
                w.Write((byte)n.Kind);
                w.Write(n.Airport);
                w.Write(n.Days);
            }

            Tankers.Write(w);
        }

        public void Read(BinaryReader r, int version)
        {
            if (version > SaveVersion) throw new InvalidDataException("Airport fuel supply format " + version + " is newer than this game reads");
            Clear();
            int told = r.ReadInt32();
            for (int i = 0; i < told; i++)
            {
                int number = r.ReadInt32();
                m_Told[number] = (FuelLevel)r.ReadByte();
            }

            int notices = r.ReadInt32();
            for (int i = 0; i < notices; i++) m_Notices.Add(new FuelNotice { Kind = (FuelNoticeKind)r.ReadByte(), Airport = r.ReadInt32(), Days = r.ReadInt32() });
            Tankers.Read(r);
        }
    }
}
