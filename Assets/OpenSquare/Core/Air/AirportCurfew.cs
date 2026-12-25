using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>The curfew choices of the policy <c>airport_curfew</c> (issue #1422, decision AX7).</summary>
    public enum CurfewScheme : byte
    {
        /// <summary>No curfew: movements round the clock.</summary>
        None = 0,

        /// <summary>A night ban (Sydney: 23:00 to 06:00).</summary>
        NightBan = 1,

        /// <summary>A night ban with a quota in the shoulder hours either side (Frankfurt: 23:00 to 05:00).</summary>
        ShoulderQuota = 2,

        /// <summary>A long night ban (22:00 to 07:00).</summary>
        LongBan = 3,
    }

    /// <summary>What kind of movement asks (so night waves can be treated apart, issue #1421).</summary>
    public enum MovementClass : byte
    {
        /// <summary>A scheduled passenger or freight flight.</summary>
        Scheduled = 0,

        /// <summary>An integrator's night wave (23:00 to 04:00): let through a curfew only where the ruleset exempts them (<see cref="NoiseRules.NightWavesExempt"/>).</summary>
        NightWave = 1,
    }

    /// <summary>
    /// A city's curfew and movement cap on its airports (issue #1422, decision AX7:
    /// city ordinances): which hours are banned, which are shoulder hours with a
    /// quota, and the most movements an hour. A plain value, the same on every
    /// machine; the policies in force set it (<c>PolicyEffects.AirportCurfewOf</c>)
    /// and <see cref="CurfewGate"/> holds the flights to it. Its hours and quotas
    /// come from the ruleset's <see cref="NoiseRules"/>.
    /// </summary>
    public sealed class AirportCurfew
    {
        /// <summary>No curfew and no cap.</summary>
        public static readonly AirportCurfew None = new AirportCurfew(CurfewScheme.None, 0, NoiseRules.Default);

        public readonly CurfewScheme Scheme;

        /// <summary>The most movements an hour, or 0 for none.</summary>
        public readonly int CapPerHour;

        readonly NoiseRules m_Rules;

        public AirportCurfew(CurfewScheme scheme, int capPerHour, NoiseRules rules)
        {
            Scheme = scheme;
            CapPerHour = Math.Max(0, capPerHour);
            m_Rules = rules ?? NoiseRules.Default;
        }

        /// <summary>Whether a curfew or a cap is in force.</summary>
        public bool IsAny => Scheme != CurfewScheme.None || CapPerHour > 0;

        /// <summary>No movements at all in this hour of the day (0 to 23).</summary>
        public bool IsBanned(int hour)
        {
            switch (Scheme)
            {
                case CurfewScheme.NightBan: return NoiseRules.InHours(hour, m_Rules.BanFromH, m_Rules.BanToH);
                case CurfewScheme.ShoulderQuota: return NoiseRules.InHours(hour, m_Rules.ShoulderBanFromH, m_Rules.ShoulderBanToH);
                case CurfewScheme.LongBan: return NoiseRules.InHours(hour, m_Rules.LongBanFromH, m_Rules.LongBanToH);
                default: return false;
            }
        }

        /// <summary>Whether this hour is a shoulder hour, with a quota: the hours either side of a <see cref="CurfewScheme.ShoulderQuota"/> ban.</summary>
        public bool IsShoulder(int hour)
        {
            if (Scheme != CurfewScheme.ShoulderQuota || IsBanned(hour) || m_Rules.ShoulderHours <= 0) return false;
            return NoiseRules.InHours(hour, Wrap(m_Rules.ShoulderBanFromH - m_Rules.ShoulderHours), m_Rules.ShoulderBanFromH) ||
                   NoiseRules.InHours(hour, m_Rules.ShoulderBanToH, Wrap(m_Rules.ShoulderBanToH + m_Rules.ShoulderHours));
        }

        /// <summary>The share of the usual movements this hour keeps (0 banned, a quota's share in a shoulder hour, 1).</summary>
        public double ShareAt(int hour)
        {
            if (IsBanned(hour)) return 0;
            return IsShoulder(hour) ? m_Rules.ShoulderShareBp / 10_000.0 : 1;
        }

        /// <summary>
        /// The movements this hour allows when the airport would fly <paramref name="usualPerHour"/>:
        /// the usual number less the curfew's cut, and no more than the cap.
        /// </summary>
        public double AllowedPerHour(int hour, double usualPerHour)
        {
            double allowed = usualPerHour * ShareAt(hour);
            if (CapPerHour > 0) allowed = Math.Min(allowed, CapPerHour);
            return allowed;
        }

        /// <summary>
        /// Whether a movement of this class may happen in this hour at all: the hook
        /// for integrators' night waves (#1421), which a curfew stops unless the ruleset exempts them.
        /// </summary>
        public bool Allows(int hour, MovementClass kind) =>
            (kind == MovementClass.NightWave && m_Rules.NightWavesExempt) || !IsBanned(hour);

        /// <summary>Whether the curfew does not hold for a class of movement (the cap still does): a night wave where the ruleset exempts them.</summary>
        public bool Exempts(MovementClass kind) => kind == MovementClass.NightWave && m_Rules.NightWavesExempt;

        /// <summary>The movements a day keeps of the usual ones when it runs at <paramref name="usualPerHour"/> all day, 0 to 1.</summary>
        public double DayShare(double usualPerHour)
        {
            if (!(usualPerHour > 0)) return 1;
            double sum = 0;
            for (int h = 0; h < 24; h++) sum += AllowedPerHour(h, usualPerHour);
            return sum / (24 * usualPerHour);
        }

        static int Wrap(int hour) => ((hour % 24) + 24) % 24;
    }

    /// <summary>
    /// What the flights ask of a curfew (issue #1422): an airport is closed to new
    /// movements while its hour is banned or its quota or cap is used up. The
    /// flights (<see cref="AirTraffic.Gate"/>) ask <see cref="Closed"/> where
    /// they ask whether the airport is shut, and tell it of each take-off and
    /// landing with <see cref="Moved"/>.
    /// </summary>
    public interface IMovementGate
    {
        /// <summary>Whether the airport takes no new arrivals of a class and holds its departures now.</summary>
        bool Closed(long airfieldId, MovementClass kind = MovementClass.Scheduled);

        /// <summary>A take-off or landing happened at the airport.</summary>
        void Moved(long airfieldId, MovementClass kind = MovementClass.Scheduled);
    }

    /// <summary>
    /// The <see cref="IMovementGate"/> of a curfew: told the calendar's hour
    /// (<see cref="SetTime"/>), it counts each airport's movements in the hour
    /// and closes it when the hour is banned or the movements reach what
    /// <see cref="AirportCurfew.AllowedPerHour"/> lets through. The counts are saved
    /// with the flights (issue #1436), so a game loaded or joined part way through
    /// an hour closes the airport when the others do.
    /// </summary>
    public sealed class CurfewGate : IMovementGate
    {
        readonly Dictionary<long, int> m_Counts = new Dictionary<long, int>();
        long m_AbsoluteHour = long.MinValue;
        int m_Hour;

        /// <summary>The curfew held to; null for none.</summary>
        public AirportCurfew Curfew = AirportCurfew.None;

        /// <summary>What an airport would fly an hour without the curfew (its movements an hour), by id; null for 12.</summary>
        public Func<long, double> UsualPerHour;

        /// <summary>The calendar's hour of the day (0 to 23) and the hour's number since the start of the calendar (for the count to start again each hour).</summary>
        public void SetTime(int hourOfDay, long absoluteHour)
        {
            if (absoluteHour != m_AbsoluteHour) m_Counts.Clear();
            m_AbsoluteHour = absoluteHour;
            m_Hour = hourOfDay;
        }

        public bool Closed(long airfieldId, MovementClass kind = MovementClass.Scheduled)
        {
            if (Curfew == null || !Curfew.IsAny) return false;
            if (!Curfew.Allows(m_Hour, kind)) return true;
            if (kind == MovementClass.NightWave)
            {
                // A wave comes on top of the usual movements: the cap holds it, the curfew's quota only when it is not exempt.
                if (Curfew.CapPerHour > 0 && CountOf(airfieldId) >= Curfew.CapPerHour) return true;
                if (Curfew.Exempts(kind)) return false;
            }

            double usual = UsualPerHour != null ? UsualPerHour(airfieldId) : 12;
            double allowed = Curfew.AllowedPerHour(m_Hour, usual);
            if (allowed >= usual) return false; // the airport flies fewer than the curfew allows anyway
            m_Counts.TryGetValue(airfieldId, out int done);
            // At least one where the hour allows any (issue #1436: a quiet hour's quota may be under one; the arrivals are thinned to it on average).
            return !(allowed > 0) || done + 1e-9 >= Math.Max(1, Math.Floor(allowed + 1e-9));
        }

        /// <summary>Counts a movement; those of every class use up the hour.</summary>
        public void Moved(long airfieldId, MovementClass kind = MovementClass.Scheduled)
        {
            m_Counts.TryGetValue(airfieldId, out int done);
            m_Counts[airfieldId] = done + 1;
        }

        /// <summary>Forgets the hour's counts (a new game, or a save without them).</summary>
        public void Clear()
        {
            m_Counts.Clear();
            m_AbsoluteHour = long.MinValue;
        }

        /// <summary>Writes the hour's number and each airport's count in it, by id.</summary>
        public void Write(BinaryWriter w)
        {
            var ids = new List<long>(m_Counts.Keys);
            ids.Sort();
            w.Write(m_AbsoluteHour);
            w.Write(ids.Count);
            foreach (long id in ids)
            {
                w.Write(id);
                w.Write(m_Counts[id]);
            }
        }

        /// <summary>Puts back what <see cref="Write"/> wrote.</summary>
        public void Read(BinaryReader r)
        {
            Clear();
            m_AbsoluteHour = r.ReadInt64();
            int airports = r.ReadInt32();
            for (int i = 0; i < airports; i++)
            {
                long id = r.ReadInt64();
                m_Counts[id] = r.ReadInt32();
            }
        }

        /// <summary>The movements counted for an airport in the hour so far.</summary>
        public int CountOf(long airfieldId) => m_Counts.TryGetValue(airfieldId, out int n) ? n : 0;
    }
}
