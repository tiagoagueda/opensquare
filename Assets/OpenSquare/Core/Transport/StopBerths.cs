using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// The bays of a bus stop: how many buses it takes at once, and whether
    /// they stand in the traffic lane at the kerb or off the carriageway, in a
    /// lay-by or an interchange (see docs/TRANSIT.md, "Stops and bays").
    /// A kerbside stop's bays are on one side of the street, so buses going
    /// the other way have their own; a lay-by's or interchange's are shared
    /// by buses coming from either way. A bus that finds every bay taken
    /// waits, doors shut, until one is free, first come first served.
    /// </summary>
    public readonly struct StopBerths
    {
        /// <summary>Buses that can stand at once; 0 for no limit (stops the game knows nothing of, and stations, where trains keep to their blocks).</summary>
        public readonly int Bays;

        /// <summary>Whether the bays are off the carriageway: a bus there leaves the traffic lane free, and waits for a gap to pull out again.</summary>
        public readonly bool OffStreet;

        /// <summary>How people board there (a bus rapid transit station's level platform and ticket gates, #421).</summary>
        public readonly Transit.StopBoarding Boarding;

        public StopBerths(int bays, bool offStreet) : this(bays, offStreet, default)
        {
        }

        public StopBerths(int bays, bool offStreet, Transit.StopBoarding boarding)
        {
            Bays = Math.Max(0, bays);
            OffStreet = offStreet;
            Boarding = boarding;
            ForTrams = false;
            RowLength = 0f;
        }

        /// <summary>
        /// A drawn street stop's berths (#1401, C8): trams take them too, a tram a berth, standing one behind the other
        /// along the stop from its front; further trams queue behind, doors shut. Old stops' bays are for buses only.
        /// </summary>
        public readonly bool ForTrams;

        StopBerths(int bays, bool offStreet, Transit.StopBoarding boarding, bool forTrams, float rowLength = 0f) : this(bays, offStreet, boarding)
        {
            ForTrams = forTrams;
            RowLength = Math.Max(0f, rowLength);
        }

        /// <summary>
        /// The length, metres, of the one row the berths of a tram island or cape make where trams and buses both call (#1568),
        /// and of any cape trams call at (#1611); 0 for any other stop. Whatever lane each came by they stand on one path
        /// there, one behind the other: a vehicle stands behind the last one there, and leaves after those ahead of it. The
        /// length decides how many stand at once (<see cref="HasRoom"/>), not <see cref="Bays"/>, which counts the longest
        /// vehicle the stop was drawn for: two buses fit where one tram does.
        /// </summary>
        public readonly float RowLength;

        /// <summary>Whether its vehicles stand in one row of berths (#1568).</summary>
        public bool OneRow => RowLength > 0f;

        /// <summary>Whether a vehicle <paramref name="length"/> metres long stands within the row with its front <paramref name="back"/> metres behind the row's, up to <paramref name="slack"/> metres over its end (#1611).</summary>
        public bool HasRoom(float back, float length, float slack = 0f) => back + length <= RowLength + slack;

        /// <summary>The berths of a drawn tram island or cape buses call at too (#1568), or of a cape of trams alone: one row along its <paramref name="length"/> metres, <paramref name="berths"/> of the longest vehicle it was drawn for.</summary>
        public static StopBerths Shared(int berths, float length, Transit.StopBoarding boarding = default) => new StopBerths(Math.Max(1, berths), false, boarding, true, Math.Max(1f, length));

        /// <summary>The berths of a drawn street stop (#1401, C8): <paramref name="berths"/> at the kerb or platform (at least one), for buses and trams.</summary>
        public static StopBerths Drawn(int berths, Transit.StopBoarding boarding = default) => new StopBerths(Math.Max(1, berths), false, boarding, true);

        /// <summary>No limit: any number of buses stand at once.</summary>
        public static readonly StopBerths Unlimited = new StopBerths(0, false);

        public bool Limited => Bays > 0;

        /// <summary>
        /// Seconds a bus leaving an off-street bay waits for a gap in the
        /// traffic to pull out again (re-entry delay, TCRP Report 165,
        /// chapter 6: a few seconds in town traffic).
        /// </summary>
        public const float PullOutSeconds = 5f;

        /// <summary>Metres between two buses standing one behind the other in a row of bays, or queuing for one.</summary>
        public const float GapMetres = 2f;

        /// <summary>The bays of a stop of this type: its stop bays (at least one for a stop), or no limit for anything else.</summary>
        public static StopBerths Of(TransportFacilityType type)
        {
            if (type == null || type.Kind != TransportFacilityKind.BusStop)
            {
                return Unlimited;
            }

            return new StopBerths(Math.Max(1, type.StopBays), type.OffStreet, new Transit.StopBoarding(type.LevelBoarding, type.OffBoardFares));
        }

        /// <summary>The lowest-numbered bay not in <paramref name="taken"/>, or -1 when all <paramref name="bays"/> are.</summary>
        public static int FreeBay(int bays, ICollection<int> taken)
        {
            for (int b = 0; b < bays; b++)
            {
                if (!taken.Contains(b))
                {
                    return b;
                }
            }

            return -1;
        }

        /// <summary>
        /// The bay a vehicle coming to this stop takes, or -1 when it waits: the lowest free one. In one row (#1568) it is only
        /// its number in the row, the next after the last standing there, as it cannot pass them: it may be more than
        /// <see cref="Bays"/>, as the room behind that one decides whether it waits (#1611, <see cref="HasRoom"/>).
        /// </summary>
        public int NextBay(ICollection<int> taken)
        {
            if (!OneRow) return FreeBay(Bays, taken);
            int last = -1;
            foreach (int bay in taken) last = Math.Max(last, bay);
            return last + 1;
        }

        /// <summary>
        /// The order buses waiting for a bay are let in: who came first, then by
        /// line number and the bus's place in its line, so it replays the same.
        /// </summary>
        public static int CompareWaiting((ulong since, int line, int run) a, (ulong since, int line, int run) b)
        {
            int c = a.since.CompareTo(b.since);
            if (c != 0) return c;
            c = a.line.CompareTo(b.line);
            return c != 0 ? c : a.run.CompareTo(b.run);
        }

        /// <summary>
        /// Metres back along the kerb from the stop's point where a bus stands:
        /// the first bay at the stop, each further bay one bus and a gap behind,
        /// and a bus waiting for a bay behind them all, in its place in the queue.
        /// </summary>
        public static float StandBack(int bay, int bays, int queued, float busLength)
        {
            float pitch = busLength + GapMetres;
            return bay >= 0 ? bay * pitch : (Math.Max(1, bays) + Math.Max(0, queued)) * pitch;
        }

        /// <summary>
        /// As <see cref="StandBack(int, int, int, float)"/> at this stop: in one row (#1568), where long and short vehicles
        /// stand one behind the other, each berth is its share of the stop, whatever stands in it. (Vehicles draw up close
        /// behind each other there since #1611; this is for those of an older game, and the queue behind.)
        /// </summary>
        public float BackOf(int bay, int queued, float length)
        {
            if (!OneRow) return StandBack(bay, Bays, queued, length);
            float berth = RowLength / Math.Max(1, Bays);
            return bay >= 0 ? Math.Min(bay, Math.Max(1, Bays) - 1) * berth : RowLength + Math.Max(0, queued) * Math.Max(berth, length + GapMetres);
        }
    }
}
