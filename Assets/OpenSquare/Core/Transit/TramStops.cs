using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Tram stops on islands in the street, and how a tram turns at the end of
    /// its line (#193). An island stop stands on a raised platform in the
    /// carriageway beside the track: on the median between the two tracks when
    /// the street has one (a central platform both tracks serve), otherwise
    /// beside the track on the side the player points at, between the track and
    /// the traffic lane. At a terminus a double-ended tram changes ends at a
    /// crossover and goes back on the other track; a single-ended one (or a
    /// double-ended one for which it is quicker) drives on to the turning loop
    /// at the end of the track.
    /// </summary>
    public static class TramStops
    {
        /// <summary>Width of a side island's platform, metres: the stop stands at its middle.</summary>
        public const float IslandWidthMetres = 2.5f;

        /// <summary>Narrowest median between the tracks that takes a central platform, metres.</summary>
        public const float MinCentralIslandMetres = 2f;

        /// <summary>The driver walking to the other cab before the tram goes back, seconds: what a crossover costs over the loop.</summary>
        public const float ChangeEndsSeconds = 60f;

        /// <summary>
        /// Where an island stop goes across a street, for a cursor
        /// <paramref name="cursorOffset"/> metres from the centre line (positive
        /// to the right, as <c>CrossSection.LaneOffset</c>): the island's middle
        /// (<paramref name="offset"/>) and which way the stop faces its track
        /// (<paramref name="facing"/>, +1 to the right, -1 to the left).
        /// False when the street has no tram track, or the cursor is not over the
        /// track or a platform's width beside it (the stop then goes on the pavement).
        /// </summary>
        public static bool Island(IReadOnlyList<LaneType> types, IReadOnlyList<float> widths, float cursorOffset, out float offset, out float facing)
        {
            offset = 0f;
            facing = -1f;
            int n = Math.Min(types.Count, widths.Count);
            float total = 0f;
            for (int i = 0; i < n; i++) total += widths[i];

            // Edges of every strip, and the outermost tracks.
            var left = new float[n];
            float x = -total * 0.5f;
            int first = -1, last = -1;
            for (int i = 0; i < n; i++)
            {
                left[i] = x;
                x += widths[i];
                if (types[i] == LaneType.LightRail)
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }

            if (first < 0)
            {
                return false;
            }

            float trackLeft = left[first], trackRight = left[last] + widths[last];
            if (cursorOffset < trackLeft - IslandWidthMetres || cursorOffset > trackRight + IslandWidthMetres)
            {
                return false;
            }

            // A median between the tracks: a central platform that serves both.
            for (int i = first + 1; i < last; i++)
            {
                if (IsRaised(types[i]) && widths[i] >= MinCentralIslandMetres)
                {
                    offset = left[i] + widths[i] * 0.5f;
                    facing = cursorOffset >= offset ? -1f : 1f;
                    return true;
                }
            }

            // Otherwise beside the outer track on the cursor's side.
            if (cursorOffset >= (trackLeft + trackRight) * 0.5f)
            {
                offset = trackRight + IslandWidthMetres * 0.5f;
                facing = -1f;
            }
            else
            {
                offset = trackLeft - IslandWidthMetres * 0.5f;
                facing = 1f;
            }

            return true;
        }

        /// <summary>Whether a stop <paramref name="stopOffset"/> metres from the centre line of a street <paramref name="halfWidth"/> metres wide stands in the street (on an island), not on its pavement.</summary>
        public static bool InTheStreet(float stopOffset, float halfWidth) => Math.Abs(stopOffset) < halfWidth;

        /// <summary>
        /// Whether a double-ended tram at a terminus changes ends at the
        /// crossover rather than going on to the loop: when only going back
        /// reaches the next stop, or going back (with the driver changing ends)
        /// is quicker. Seconds below 0: that way does not reach it.
        /// </summary>
        public static bool ChangesEnds(float forwardSeconds, float backSeconds) =>
            backSeconds >= 0f && (forwardSeconds < 0f || backSeconds + ChangeEndsSeconds < forwardSeconds);

        static bool IsRaised(LaneType type) => type == LaneType.Median || type == LaneType.Planting || type == LaneType.Buffer;

        // ------------------------------------------------------------ stop forms (#1262)

        /// <summary>Length of a platform in the street (island, cape or central), metres: as long as their models.</summary>
        public const float PlatformMetres = 30f;

        /// <summary>The longest platform in the street, metres: two 40 m trams coupled.</summary>
        public const float LongestPlatformMetres = 80f;

        /// <summary>Platforms come in lengths this far apart, metres, so a tram a little longer does not rebuild the street.</summary>
        const float PlatformStep = 5f;

        /// <summary>
        /// How long a platform in the street is built (#1322): as long as the longest tram that calls
        /// (<paramref name="tramMetres"/>, 0 for none yet), every door at the platform, and never shorter than
        /// <see cref="PlatformMetres"/> nor longer than <see cref="LongestPlatformMetres"/>. Shorter where the street is:
        /// <paramref name="room"/> metres from the stop to the nearer of its ends (its junctions' edges) leave the
        /// tapers clear (<see cref="PlatformEndRoom"/>); the last doors of a longer tram stay shut there.
        /// </summary>
        public static float PlatformLength(float tramMetres, float room)
        {
            double wanted = Math.Ceiling(tramMetres / PlatformStep - 1e-3) * PlatformStep;
            double fits = Math.Floor((room - PlatformEndRoom) * 2f / PlatformStep) * PlatformStep;
            return (float)Math.Max(PlatformMetres, Math.Min(LongestPlatformMetres, Math.Min(wanted, fits)));
        }

        /// <summary>
        /// How much of its length the 30 m model of an island or a central platform is drawn at: all of it from
        /// <see cref="PlatformMetres"/> on (raised paving lengthens it), a share for one drawn shorter (#1401), so it ends
        /// where its boarding does.
        /// </summary>
        public static float ModelShare(float length) => Math.Min(1f, Math.Max(1f, length) / PlatformMetres);

        /// <summary>The least left between a lengthened platform and its street's end, metres: the shortest taper and a margin.</summary>
        public const float PlatformEndRoom = 15f;

        /// <summary>Width of a central platform between two tracks, metres: the tracks spread round it where the median is narrower.</summary>
        public const float CentralPlatformMetres = 3f;

        /// <summary>
        /// The form of a stop at <paramref name="offset"/> metres from the
        /// centre line of a street of these strips (positive to the right), and
        /// its layout across the street (#1262). The same function picks the form
        /// for the stop tool's cursor and reads it back from a stop already
        /// placed: every form's own place reads back as that form.
        /// <list type="bullet">
        /// <item>On the pavement or verge: a <see cref="TramStopForm.Kerbside"/> stop
        /// when traffic lanes lie between the kerb and the track (traffic there waits
        /// behind a tram while its doors are open), else <see cref="TramStopForm.Pavement"/>.</item>
        /// <item>Between two tracks with nothing that drives between them: a
        /// <see cref="TramStopForm.CentralPlatform"/>, on the median when it is wide
        /// enough, else with the tracks spread round it (taking the buffers, then
        /// narrowing the lanes beside them).</item>
        /// <item>Beside the outer track, on the traffic lanes: a
        /// <see cref="TramStopForm.SideIsland"/> within an island's width of the
        /// track, narrowing the lane beside it; a <see cref="TramStopForm.Cape"/>
        /// beyond that, or wherever an island would leave less than a lane: the
        /// pavement brought out to the track, taking the lanes between.</item>
        /// </list>
        /// A street without tram track: <see cref="TramStopForm.Pavement"/>, and false.
        /// </summary>
        public static bool Layout(IReadOnlyList<LaneType> types, IReadOnlyList<float> widths, float offset, out TramStopLayout layout) =>
            Layout(types, widths, null, null, offset, out layout);

        /// <summary>
        /// As <see cref="Layout(IReadOnlyList{LaneType}, IReadOnlyList{float}, float, out TramStopLayout)"/> on a road's
        /// cross-section, with what its tracks can carry (#1286). Past a cape the traffic drives over the track, so there is
        /// a cape only where the track carries it (<see cref="CarriesTraffic"/>: rails flush in paving, running the way of
        /// the lanes beside it); elsewhere (grass, ballast, single track, trams keeping to the other side than the traffic)
        /// an island where it fits, else a kerbside stop, for which nobody leaves the lanes.
        /// </summary>
        public static bool Layout(CrossSection section, Setup.TrafficSide road, Setup.TrafficSide tram, float offset, out TramStopLayout layout)
        {
            int n = section.Lanes.Count;
            var types = new LaneType[n];
            var widths = new float[n];
            var ways = new LaneDirection[n];
            for (int i = 0; i < n; i++)
            {
                LaneSpec lane = section.Lanes[i];
                types[i] = lane.Type;
                widths[i] = lane.Width;
                ways[i] = lane.Direction;
            }

            return Layout(types, widths, ways, (track, lanes) => CarriesTraffic(section, road, tram, track, lanes), offset, out layout);
        }

        /// <summary>
        /// Whether the traffic of the strips <paramref name="lanes"/> may drive over the track of strip
        /// <paramref name="track"/> past a cape: its rails lie flush in paving (not grass, ballast, gravel or earth),
        /// and it runs one way, theirs. Bicycles do not need it: they ride over the cape.
        /// </summary>
        public static bool CarriesTraffic(CrossSection section, Setup.TrafficSide road, Setup.TrafficSide tram, int track, IReadOnlyList<int> lanes)
        {
            LaneSpec rails = section.Lanes[track];
            bool paved = rails.Surface == Surface.Asphalt || rails.Surface == Surface.Concrete || rails.Surface == Surface.Setts ||
                         rails.Surface == Surface.Pavers || rails.Surface == Surface.Calcada;
            LaneDirection way = rails.Direction;
            if (tram != road && way != LaneDirection.Both)
            {
                way = way == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward; // as LaneNetworkBuilder runs them
            }

            foreach (int lane in lanes)
            {
                LaneSpec spec = section.Lanes[lane];
                if (!TakesCars(spec.Type)) continue;
                if (!paved || way == LaneDirection.Both || spec.Direction != way) return false;
            }

            return true;
        }

        /// <summary>A lane cars and buses drive in.</summary>
        public static bool TakesCars(LaneType type) => type == LaneType.Driving || type == LaneType.Bus;

        static bool Layout(IReadOnlyList<LaneType> types, IReadOnlyList<float> widths, IReadOnlyList<LaneDirection> ways,
            Func<int, IReadOnlyList<int>, bool> carries, float offset, out TramStopLayout layout)
        {
            layout = new TramStopLayout { Form = TramStopForm.Pavement, Offset = offset, Facing = -1f };
            int n = Math.Min(types.Count, widths.Count);
            float total = 0f;
            for (int i = 0; i < n; i++) total += widths[i];
            var left = new float[n + 1];
            float x = -total * 0.5f;
            int first = -1, last = -1, roadFirst = -1, roadLast = -1;
            for (int i = 0; i < n; i++)
            {
                left[i] = x;
                x += widths[i];
                if (types[i] == LaneType.LightRail)
                {
                    if (first < 0) first = i;
                    last = i;
                }

                if (IsCarriageway(types[i]))
                {
                    if (roadFirst < 0) roadFirst = i;
                    roadLast = i;
                }
            }

            left[n] = x;
            if (first < 0)
            {
                return false;
            }

            float kerbLeft = left[roadFirst], kerbRight = left[roadLast + 1];
            layout.Track = offset >= 0f ? last : first;

            // On the pavement: the stop at the kerb, traffic between it and the track waiting while the doors are open.
            if (offset >= kerbRight || offset <= kerbLeft)
            {
                AtKerb(offset >= kerbRight, layout);
                return true;
            }

            void AtKerb(bool right, TramStopLayout at)
            {
                at.Track = right ? last : first;
                at.Facing = right ? -1f : 1f;
                at.Near = at.Far = right ? kerbRight : kerbLeft;
                if (right) AddTraffic(types, last + 1, roadLast, at.Held);
                else AddTraffic(types, roadFirst, first - 1, at.Held);
                at.Form = at.Held.Count > 0 ? TramStopForm.Kerbside : TramStopForm.Pavement;
            }

            // Between two tracks with nothing that drives between them: a central platform.
            for (int i = first; i < last; i++)
            {
                if (types[i] != LaneType.LightRail) continue;
                int j = i + 1;
                while (j <= last && types[j] != LaneType.LightRail) j++;
                float ci = left[i] + widths[i] * 0.5f, cj = left[j] + widths[j] * 0.5f;
                if (offset < ci || offset > cj || Traffic(types, i + 1, j - 1))
                {
                    i = j - 1;
                    continue;
                }

                float gap = left[j] - left[i + 1];
                float shift = Math.Max(0f, (CentralPlatformMetres - gap) * 0.5f);
                var narrowed = new List<(int strip, float width)>();
                if (shift > 0f && (!Narrow(types, widths, ways, i - 1, -1, shift, narrowed) || !Narrow(types, widths, ways, j + 1, 1, shift, narrowed)))
                {
                    break; // no room for the tracks to spread without closing the street: an island or a cape beside them instead
                }

                layout.Form = TramStopForm.CentralPlatform;
                layout.Offset = (left[i + 1] + left[j]) * 0.5f;
                layout.Facing = offset >= layout.Offset ? 1f : -1f;
                layout.Track = offset >= layout.Offset ? j : i;
                float platform = Math.Max(gap, CentralPlatformMetres);
                layout.Near = layout.Offset - platform * 0.5f;
                layout.Far = layout.Offset + platform * 0.5f;
                layout.TrackShift = shift;
                layout.Narrowed.AddRange(narrowed);
                return true;
            }

            // Beside the outer track on the cursor's side: an island, or a cape where an island would take the lane.
            float mid = (left[first] + left[last + 1]) * 0.5f;
            bool side = offset >= mid;
            int track = side ? last : first;
            float edge = side ? left[last + 1] : left[first];
            float kerb = side ? kerbRight : kerbLeft;
            float s = side ? 1f : -1f;
            float room = (kerb - edge) * s;
            layout.Track = track;
            layout.Facing = -s;
            bool traffic = side ? Traffic(types, last + 1, roadLast) : Traffic(types, roadFirst, first - 1);
            var island = new List<(int strip, float width)>();
            var crossed = new List<int>();
            if (side) AddTraffic(types, last + 1, roadLast, crossed);
            else AddTraffic(types, roadFirst, first - 1, crossed);
            bool cape = carries == null || carries(track, crossed); // #1286: past a cape the traffic drives over the track
            bool fits = traffic && room >= IslandWidthMetres + LaneType.Driving.MinWidth() &&
                        Narrow(types, widths, ways, side ? last + 1 : first - 1, side ? 1 : -1, IslandWidthMetres, island);
            if (!fits && traffic && !cape)
            {
                AtKerb(side, layout);
                layout.Offset = kerb;
                return true;
            }

            if (!fits || ((offset - edge) * s >= IslandWidthMetres && cape))
            {
                layout.Form = TramStopForm.Cape;
                layout.Offset = (edge + kerb) * 0.5f;
                layout.Near = edge;
                layout.Far = kerb;
                if (side) AddTraffic(types, last + 1, roadLast, layout.Held);
                else AddTraffic(types, roadFirst, first - 1, layout.Held);
                if (!traffic)
                {
                    // Nothing that drives between the track and the kerb: the pavement itself is the platform.
                    layout.Form = TramStopForm.Pavement;
                    layout.Offset = kerb;
                    layout.Near = layout.Far = kerb;
                }

                return true;
            }

            layout.Form = TramStopForm.SideIsland;
            layout.Offset = edge + s * IslandWidthMetres * 0.5f;
            layout.Near = edge;
            layout.Far = edge + s * IslandWidthMetres;
            layout.Narrowed.AddRange(island);
            return true;
        }

        /// <summary>Whether buses call at a stop of this form: on the pavement, beside the kerb lane. Not on an island or a cape, which stand where buses do not drive.</summary>
        public static bool BusesCall(TramStopForm form) => form == TramStopForm.Pavement || form == TramStopForm.Kerbside;

        /// <summary>Whether traffic waits at a stop of this form while a tram's doors are open: in the lanes people cross to reach a kerbside stop, or that a cape takes.</summary>
        public static bool TrafficWaits(TramStopForm form) => form == TramStopForm.Kerbside || form == TramStopForm.Cape;

        /// <summary>Whether the strip is part of the carriageway: a lane something drives or parks on, or track.</summary>
        static bool IsCarriageway(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking || type == LaneType.Parking ||
            type == LaneType.SharedLeftTurn || type == LaneType.LightRail || type == LaneType.Construction;

        /// <summary>A lane road traffic drives in (not track, parking or a raised strip).</summary>
        static bool IsTraffic(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking || type == LaneType.SharedLeftTurn;

        static bool Traffic(IReadOnlyList<LaneType> types, int from, int to)
        {
            for (int i = Math.Max(0, from); i <= to && i < types.Count; i++)
            {
                if (IsTraffic(types[i])) return true;
            }

            return false;
        }

        static void AddTraffic(IReadOnlyList<LaneType> types, int from, int to, List<int> into)
        {
            for (int i = Math.Max(0, from); i <= to && i < types.Count; i++)
            {
                if (IsTraffic(types[i])) into.Add(i);
            }
        }

        /// <summary>Of <paramref name="lanes"/> from place <paramref name="from"/> on, the first that takes cars the way of <paramref name="taken"/>; -1 for none.</summary>
        static int MergesInto(IReadOnlyList<LaneType> types, IReadOnlyList<LaneDirection> ways, List<int> lanes, int from, int taken)
        {
            for (int i = from; i < lanes.Count; i++)
            {
                if (TakesCars(types[lanes[i]]) && ways[lanes[i]] == ways[taken]) return lanes[i];
            }

            return -1;
        }

        /// <summary>
        /// Makes <paramref name="metres"/> of room beside a track, from the strip
        /// <paramref name="from"/> outwards (<paramref name="step"/> +1 to the right,
        /// -1 to the left), as a street is rebuilt round a platform: the buffers and
        /// raised strips beside the track first, then the traffic lanes on that side
        /// narrowed (the nearest first, none below its narrowest), and where that is
        /// not enough the nearest lane taken (width 0) and the rest from the next.
        /// Adds each strip it takes room from, with the width it keeps; false (and
        /// nothing added) when that would leave that side no traffic lane, or (with the
        /// lanes' <paramref name="ways"/>) the cars of a lane taken none to merge into.
        /// </summary>
        static bool Narrow(IReadOnlyList<LaneType> types, IReadOnlyList<float> widths, IReadOnlyList<LaneDirection> ways, int from, int step, float metres, List<(int strip, float width)> into)
        {
            var taken = new List<(int strip, float width)>();
            var lanes = new List<int>();
            int i = from;
            for (; i >= 0 && i < types.Count && (IsRaised(types[i]) || types[i] == LaneType.Parking) && !IsTraffic(types[i]); i += step)
            {
                if (metres <= 1e-4f) break;
                float take = Math.Min(metres, widths[i]);
                taken.Add((i, widths[i] - take));
                metres -= take;
            }

            for (; i >= 0 && i < types.Count && types[i] != LaneType.Sidewalk && types[i] != LaneType.LightRail; i += step)
            {
                if (IsTraffic(types[i])) lanes.Add(i);
            }

            if (metres > 1e-4f)
            {
                float slack = 0f;
                foreach (int k in lanes) slack += Math.Max(0f, widths[k] - types[k].MinWidth());
                if (lanes.Count > 0 && slack >= metres - 1e-4f)
                {
                    // Narrowed, the nearest first, each down to no less than its narrowest.
                    foreach (int k in lanes)
                    {
                        float take = Math.Min(metres, Math.Max(0f, widths[k] - types[k].MinWidth()));
                        if (take <= 0f) continue;
                        taken.Add((k, widths[k] - take));
                        metres -= take;
                        if (metres <= 1e-4f) break;
                    }
                }
                else
                {
                    // Not enough: the nearest lanes taken whole, as long as one is left.
                    int whole = 0;
                    while (metres > 1e-4f && whole < lanes.Count - 1)
                    {
                        int k = lanes[whole++];
                        taken.Add((k, 0f));
                        metres -= widths[k];
                    }

                    if (metres > 1e-4f)
                    {
                        int k = lanes.Count > whole ? lanes[whole] : -1;
                        if (k < 0 || widths[k] - metres < types[k].MinWidth() - 1e-4f) return false;
                        taken.Add((k, widths[k] - metres));
                    }

                    for (int w = 0; w < whole && ways != null; w++)
                    {
                        if (TakesCars(types[lanes[w]]) && MergesInto(types, ways, lanes, whole, lanes[w]) < 0) return false;
                    }
                }
            }

            into.AddRange(taken);
            return true;
        }
    }

    /// <summary>
    /// The forms of a stop on a street with tram track (#1262). Derived from
    /// where the stop stands across its street (<see cref="TramStops.Layout"/>),
    /// so nothing more is saved.
    /// </summary>
    public enum TramStopForm : byte
    {
        /// <summary>On the pavement with nothing that drives between it and the track (or a street without track): a plain stop.</summary>
        Pavement,
        /// <summary>On the pavement with traffic lanes between it and the track: people cross them to the tram, and that traffic waits while its doors are open.</summary>
        Kerbside,
        /// <summary>A boarding cape: the pavement raised and brought out to the track, taking the lanes between; traffic there waits behind a tram at the stop.</summary>
        Cape,
        /// <summary>An island beside the outer track, part of the street's layout: it narrows the lane beside it.</summary>
        SideIsland,
        /// <summary>A central platform between the two tracks: on the median, or with the tracks spread round it.</summary>
        CentralPlatform,
    }

    /// <summary>A stop's form and layout across its street, in metres from the centre line, positive to the right (<see cref="TramStops.Layout"/>).</summary>
    public sealed class TramStopLayout
    {
        public TramStopForm Form;

        /// <summary>Where the stop stands across the street: the middle of its island, cape or platform (its kerb for one on the pavement).</summary>
        public float Offset;

        /// <summary>Which way it faces its track: +1 to the right, -1 to the left.</summary>
        public float Facing;

        /// <summary>Its platform's edges across the street: the track side first (both the kerb for one on the pavement).</summary>
        public float Near, Far;

        /// <summary>The strip of the track it serves (on a central platform, the one on the side of the cursor).</summary>
        public int Track = -1;

        /// <summary>Strips of the traffic lanes that wait while a tram's doors are open (kerbside stops and capes).</summary>
        public readonly List<int> Held = new List<int>();

        /// <summary>Strips the island or the spread tracks take room from, and the width each keeps.</summary>
        public readonly List<(int strip, float width)> Narrowed = new List<(int, float)>();

        /// <summary>A central platform without a median wide enough: how far each track moves out round it, metres.</summary>
        public float TrackShift;
    }
}
