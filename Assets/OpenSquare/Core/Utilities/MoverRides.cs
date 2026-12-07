using System.Collections.Generic;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// The people riding monorails, cable cars, funiculars and ferries now
    /// (issue #578), for the telecom solve to load the phone cells with. Their
    /// vehicles are not traffic agents (a journey that uses one reports back at
    /// once with its planned time), so each such journey is booked here when it
    /// starts: how many people, between which two stations, for how many ticks.
    /// While it lasts the people stand between the stations by how far along
    /// the ride they are. Read by <c>TelecomTravellers</c> in the order they
    /// were booked, so the sums are the same on every machine. Not saved: a
    /// loaded game starts with nobody aboard, which the next rides fill within
    /// minutes (the cells are solved again from what is built).
    /// </summary>
    public sealed class MoverRides
    {
        /// <summary>Most rides kept at once; more are not booked (a ride lasts minutes).</summary>
        public const int MaxRides = 50_000;

        struct Ride
        {
            public ulong Start, End;
            public float X0, Z0, X1, Z1;
            public long People;
        }

        readonly List<Ride> m_Rides = new List<Ride>();

        /// <summary>Rides booked and not yet pruned.</summary>
        public int Count => m_Rides.Count;

        public void Clear() => m_Rides.Clear();

        /// <summary>
        /// Books <paramref name="people"/> riding from the first station to the
        /// second from tick <paramref name="startTick"/> for
        /// <paramref name="durationTicks"/> (at least one).
        /// </summary>
        public void Add(ulong startTick, ulong durationTicks, float x0, float z0, float x1, float z1, long people)
        {
            if (people <= 0 || m_Rides.Count >= MaxRides) return;
            m_Rides.Add(new Ride
            {
                Start = startTick,
                End = startTick + (durationTicks < 1 ? 1 : durationTicks),
                X0 = x0, Z0 = z0, X1 = x1, Z1 = z1,
                People = people,
            });
        }

        /// <summary>
        /// Adds the people aboard at <paramref name="tick"/> to <paramref name="into"/>, each
        /// ride where it has got to, in the order booked, and forgets the rides that have ended
        /// (and any booked for a later tick, from a game that was loaded from an earlier one).
        /// </summary>
        public void Gather(ulong tick, List<TelecomTraveller> into)
        {
            int kept = 0;
            for (int i = 0; i < m_Rides.Count; i++)
            {
                Ride r = m_Rides[i];
                if (r.End <= tick || r.Start > tick) continue;
                m_Rides[kept++] = r;
                float f = (tick - r.Start) / (float)(r.End - r.Start);
                into?.Add(new TelecomTraveller { X = r.X0 + (r.X1 - r.X0) * f, Z = r.Z0 + (r.Z1 - r.Z0) * f, People = r.People });
            }

            m_Rides.RemoveRange(kept, m_Rides.Count - kept);
        }
    }
}
