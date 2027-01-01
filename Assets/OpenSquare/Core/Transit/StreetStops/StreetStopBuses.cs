using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Buses calling at a tram island or cape (#1558, C2), as at shared tram and bus stops (Vienna, Zürich, Lisbon,
    /// Melbourne's "super stops"): the stop serves both (<see cref="StreetStopServes.Buses"/> and
    /// <see cref="StreetStopServes.Trams"/>), and buses stand in the tram track lane at the boarding edge.
    /// <list type="bullet">
    /// <item>At a <b>cape</b> the traffic lanes the cape takes already run over the track beside it (#1286,
    /// <see cref="TramStopShape"/>): a bus stops in its own lane there, which is the track's path.</item>
    /// <item>At an <b>island</b> the bus changes from the lane beside the island into the track before the boarding, stops at
    /// the edge, and changes back after it: the track takes buses along the street (<see cref="BusTrack"/>), changes in or out
    /// closed along the boarding itself.</item>
    /// </list>
    /// Unity-free.
    /// </summary>
    public sealed partial class StreetStopPlan
    {
        /// <summary>The lane buses come from to call (#1558): at a cape the lane it takes nearest the track, at an island the lane beyond it they change from into the track; −1 for none.</summary>
        public int BusLane = -1;

        /// <summary>Trams and buses both call (#1558).</summary>
        public bool BusesCall => StreetStopBuses.Both(Serves);

        public static readonly string BusesOnlyAtIslands = Translations.Mark("Buses call only at a tram island or cape");
        public static readonly string TrackBothWays = Translations.Mark("Buses cannot call where the track runs both ways");
        public static readonly string NoBusLaneBeside = Translations.Mark("No lane buses drive in leads onto the track here");
        public static readonly string SolidLineToTrack = Translations.Mark("A solid line keeps buses off the track here");

        /// <summary>
        /// Buses call at the tram stop just placed (#1558): an island or a cape, on track that runs one way, reached from a
        /// lane buses drive in that runs the same way — at a cape one of the lanes it takes, at an island the lane beyond it
        /// with no solid line towards the track. Refused with the reason otherwise.
        /// </summary>
        bool AddBuses(StreetStopSite site)
        {
            CrossSection section = site.Section;
            if (Layout != StreetStopLayout.Cape && Layout != StreetStopLayout.Island)
            {
                Refuse(BusesOnlyAtIslands);
                return false;
            }

            int runs = RunsOf(section, Strip, site.Road, site.Tram);
            if (runs == 0)
            {
                Refuse(TrackBothWays);
                return false;
            }

            bool solid = false;
            BusLane = Layout == StreetStopLayout.Cape ? CapeBusLane(site, runs) : IslandBusLane(site, runs, out solid);
            if (BusLane < 0)
            {
                Refuse(solid ? SolidLineToTrack : NoBusLaneBeside);
                return false;
            }

            Serves = StreetStopServes.Buses | StreetStopServes.Trams;
            return true;
        }

        /// <summary>The lane a cape takes (#1286) nearest the track that buses drive in, running the track's way; −1 for none.</summary>
        int CapeBusLane(StreetStopSite site, int runs)
        {
            int best = -1;
            if (Tram == null) return best;
            foreach (int strip in Tram.Held)
            {
                if (!CarriesBuses(site.Section, strip) || RunsOf(site.Section, strip, site.Road, site.Tram) != runs) continue;
                if (best < 0 || Math.Abs(strip - Strip) < Math.Abs(best - Strip)) best = strip;
            }

            return best;
        }

        /// <summary>
        /// The lane beyond an island buses change from into the track (#1558): the first strip past the track on the
        /// island's side that is not track or a buffer (the narrow kerbed strip a tram avenue keeps its track behind, broken
        /// for the stop), a lane buses drive in running the track's way; −1 for none, with
        /// <paramref name="solid"/> when a solid line on its side towards the track keeps them out (OSM's change:lanes, #566).
        /// </summary>
        int IslandBusLane(StreetStopSite site, int runs, out bool solid)
        {
            solid = false;
            CrossSection section = site.Section;
            for (int i = Strip + Side; i >= 0 && i < section.Lanes.Count; i += Side)
            {
                LaneSpec lane = section.Lanes[i];
                if (lane.Type == LaneType.LightRail) return -1;
                if (lane.Type == LaneType.Buffer) continue;
                if (!CarriesBuses(section, i) || RunsOf(section, i, site.Road, site.Tram) != runs) return -1;
                // The track lies the other way across from the lane; its drivers see it on their right when that is to the right running with the street.
                bool driversRight = (-Side > 0) == (runs > 0);
                LaneChangeBan towards = driversRight ? LaneChangeBan.Right : LaneChangeBan.Left;
                if ((lane.Change & towards) != 0)
                {
                    solid = true;
                    return -1;
                }

                return i;
            }

            return -1;
        }
    }

    /// <summary>
    /// A tram track buses use along an island stop they call at (#1558): the strip of its street's cross-section and the
    /// boarding, as shares (0 to 1) of the street between its junctions, where buses neither change in nor out.
    /// </summary>
    public readonly struct BusTrack
    {
        public readonly int Strip;
        public readonly float From, To;

        public BusTrack(int strip, float from, float to)
        {
            Strip = strip;
            From = from;
            To = to;
        }
    }

    /// <summary>The rules of buses at tram stops (#1558, C2). Unity-free.</summary>
    public static class StreetStopBuses
    {
        /// <summary>Whether trams and buses both call.</summary>
        public static bool Both(StreetStopServes serves) => (serves & (StreetStopServes.Buses | StreetStopServes.Trams)) == (StreetStopServes.Buses | StreetStopServes.Trams);

        /// <summary>
        /// Whether its vehicles stand in one row, as many as its length takes (#1568, #1611, <see cref="Transport.StopBerths.OneRow"/>):
        /// a stop trams and buses share, and a cape of trams alone.
        /// </summary>
        public static bool OneRow(StreetStopLayout layout, StreetStopServes serves) => Both(serves) || layout == StreetStopLayout.Cape && (serves & StreetStopServes.Trams) != 0;

        /// <summary>Whether buses stand in the track lane itself, changing into it (an island); at a cape they keep to the lane it takes, which runs over the track.</summary>
        public static bool OnTheTrack(StreetStopLayout layout, StreetStopServes serves) => Both(serves) && layout == StreetStopLayout.Island;

        /// <summary>
        /// The least of the track left open past the boarding for buses to leave it by, metres: a bus stands at the line at
        /// the track's end with its front that far past the boarding and a little to spare. With less (a junction built on
        /// the new crossing cuts the street back over the island's end) buses do not use the track: they call from the lane
        /// beside the island. A new crossing leaves 6.1 m past step-free ramps, 2.5 m without them.
        /// </summary>
        public const float LeaveMetres = 2f;

        /// <summary>
        /// The track lanes of <paramref name="network"/> buses use (<see cref="LaneNetwork.BusTracks"/>), by lane index:
        /// the stretch along each, in metres from its start, where buses do not change in or out (the boarding; the stretches
        /// of two stops on one track joined into the outermost). Two-way track is left out, and track with less than
        /// <see cref="LeaveMetres"/> open past the boarding: a bus could not leave it again. Null when there are none.
        /// </summary>
        public static Dictionary<int, (float from, float to)> Lanes(LaneNetwork network)
        {
            if (network?.BusTracks == null) return null;
            Dictionary<int, (float, float)> result = null;
            for (int s = 0; s < network.BusTracks.Length && s + 1 < network.SegmentLaneStart.Length; s++)
            {
                BusTrack[] tracks = network.BusTracks[s];
                if (tracks == null || tracks.Length == 0) continue;
                for (int i = network.SegmentLaneStart[s]; i < network.SegmentLaneStart[s + 1]; i++)
                {
                    NetLane lane = network.Lanes[i];
                    if (lane.Type != LaneType.LightRail || lane.Pocket || lane.Direction == LaneDirection.Both || !(lane.Length > 0f)) continue;
                    foreach (BusTrack t in tracks)
                    {
                        if (t.Strip != lane.Index) continue;
                        float a = Math.Max(0f, Math.Min(1f, Math.Min(t.From, t.To))), b = Math.Max(0f, Math.Min(1f, Math.Max(t.From, t.To)));
                        // A lane running against the street's curve starts at its end.
                        if (lane.Direction == LaneDirection.Backward)
                        {
                            float x = a;
                            a = 1f - b;
                            b = 1f - x;
                        }

                        (float from, float to) span = (a * lane.Length, b * lane.Length);
                        result ??= new Dictionary<int, (float, float)>();
                        if (result.TryGetValue(i, out (float from, float to) before)) span = (Math.Min(before.from, span.from), Math.Max(before.to, span.to));
                        result[i] = span;
                    }

                    if (result != null && result.TryGetValue(i, out (float from, float to) closed) && lane.Length - closed.to < LeaveMetres) result.Remove(i);
                }
            }

            return result == null || result.Count == 0 ? null : result;
        }

        /// <summary>With at least this much track open past the boarding, metres, a bus gets clear of the island and changes out before the street's end: an 18 m bus and room to find a gap.</summary>
        public const float RoomToLeaveMetres = 30f;

        /// <summary>The shortest track past the island's crossing buses run on along to change out of it there, metres.</summary>
        public const float LeaveBeyondMetres = 60f;

        /// <summary>
        /// The track lanes past the crossing at the end of an island's street that buses run on along only to leave the track
        /// (#1567), by lane index: where a track of <paramref name="tracks"/> (<see cref="Lanes"/>) has less than
        /// <see cref="RoomToLeaveMetres"/> open past the boarding and ends at a crossing or joint of two streets, not a
        /// junction, the track straight on from it. Not when that runs both ways, is shorter than
        /// <see cref="LeaveBeyondMetres"/>, lies in a tunnel, has a tram stop in its street or already takes buses. Whether a
        /// lane lies beside it to change into is the traffic network's to say. Null when there are none.
        /// </summary>
        public static HashSet<int> Beyond(LaneNetwork network, Dictionary<int, (float from, float to)> tracks)
        {
            if (tracks == null) return null;
            HashSet<int> result = null;
            foreach (KeyValuePair<int, (float from, float to)> t in tracks)
            {
                NetLane track = network.Lanes[t.Key];
                if (track.Length - t.Value.to >= RoomToLeaveMetres) continue;
                if (track.ToJunction < 0 || track.ToJunction >= network.Junctions.Length || network.Junctions[track.ToJunction].ArmCount != 2) continue;
                foreach (int id in network.TurnsFrom(t.Key))
                {
                    NetTurn turn = network.Turns[id];
                    if (turn.Type != TurnType.Straight || turn.Junction != track.ToJunction || tracks.ContainsKey(turn.To)) continue;
                    NetLane next = network.Lanes[turn.To];
                    if (next.Type != LaneType.LightRail || next.Pocket || next.Direction == LaneDirection.Both || next.Tunnel || next.Segment == track.Segment ||
                        next.FromJunction != track.ToJunction || next.Length < LeaveBeyondMetres) continue;
                    if (network.TramStopsIn != null && next.Segment < network.TramStopsIn.Length && network.TramStopsIn[next.Segment]) continue;
                    result ??= new HashSet<int>();
                    result.Add(turn.To);
                }
            }

            return result;
        }
    }
}
