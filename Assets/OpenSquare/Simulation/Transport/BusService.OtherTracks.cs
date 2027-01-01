using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A line over drawn platforms whose own tracks do not join up (#1764): two platforms on one side of a double track, say,
    /// where trains run one way. Its trains stand at the platforms' own tracks wherever there is a way; at a stop where there
    /// is none they use the station's other tracks too, as trains at an old station do: they come in on one, change ends and
    /// leave on the other. So the side of the track a platform is drawn on does not decide whether a line opens.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>What a stop's other tracks are opened for.</summary>
        [System.Flags]
        enum OtherTracks
        {
            /// <summary>To leave on, for trains that change ends there.</summary>
            Leaving = 1,

            /// <summary>To come in on (and leave).</summary>
            Arriving = 2,
        }

        /// <summary>
        /// Opens the other tracks at as few of a line's drawn platforms as it takes for its vehicles to get round; nothing
        /// changes for a line that gets round without. A terminal's trains keep to its own tracks (#1760).
        /// </summary>
        static void OpenOtherTracks(TrafficSim sim, BusLineInput input, Line line, LaneLocator locator)
        {
            if (sim == null || line.Platforms == null || input.Stands != null) return;
            int gone = LegsRun(sim, input, line, out int from, out int to);
            // Each time round opens a place at least, and a place opens twice at most.
            for (int guard = 2 * line.Round.Count; gone < AllLegs(line) && guard > 0; guard--)
            {
                Point leaves = from >= 0 ? line.Round[from] : default, comes = to >= 0 ? line.Round[to] : default;
                bool Try(OtherTracks at, ref int fromHere, ref int toHere)
                {
                    bool opened = false;
                    if ((at & OtherTracks.Leaving) != 0) opened |= from >= 0 && ReverseHere(line, from) && Open(line, from, OtherTracks.Leaving, locator);
                    if ((at & OtherTracks.Arriving) != 0) opened |= to >= 0 && Open(line, to, OtherTracks.Arriving, locator);
                    int now = opened ? LegsRun(sim, input, line, out fromHere, out toHere) : 0;
                    if (now > gone)
                    {
                        gone = now;
                        return true;
                    }

                    if (from >= 0) line.Round[from] = leaves;
                    if (to >= 0) line.Round[to] = comes;
                    return false;
                }

                int cutFrom = from, cutTo = to;
                if (!Try(OtherTracks.Leaving, ref cutFrom, ref cutTo) && !Try(OtherTracks.Arriving, ref cutFrom, ref cutTo) &&
                    !Try(OtherTracks.Leaving | OtherTracks.Arriving, ref cutFrom, ref cutTo))
                {
                    return; // the track itself is cut there
                }

                from = cutFrom;
                to = cutTo;
            }
        }

        /// <summary>Opens the other tracks at every drawn platform: to find what stops a line that is cut even so.</summary>
        static void OpenAllTracks(BusLineInput input, Line line, LaneLocator locator)
        {
            if (line.Platforms == null || input.Stands != null) return;
            for (int i = 0; i < line.Round.Count; i++) Open(line, i, OtherTracks.Arriving, locator);
        }

        /// <summary>Opens the other tracks of one place of the round; false when it has none, or they are open already.</summary>
        static bool Open(Line line, int index, OtherTracks use, LaneLocator locator)
        {
            Point stop = line.Round[index];
            if (!(line.PlatformAt(index) is PlatformStop at) || stop.Candidates == null || stop.Candidates.Count == 0 || stop.Own > 0) return false;
            if (use == OtherTracks.Leaving && stop.All != null) return false;
            List<(int lane, float along)> others = OtherTracksAt(line, at, stop.Candidates, locator);
            if (others.Count == 0) return false;
            var all = new List<(int lane, float along)>(stop.Candidates);
            all.AddRange(others);
            if (use == OtherTracks.Leaving)
            {
                stop.All = all;
            }
            else
            {
                stop.Own = stop.Candidates.Count;
                stop.Candidates = all;
                stop.All = null;
            }

            line.Round[index] = stop;
            return true;
        }

        /// <summary>The tracks of the same kind side by side with a platform's own (<paramref name="own"/>), nearest first, and where a train's front is on them.</summary>
        static List<(int lane, float along)> OtherTracksAt(Line line, in PlatformStop at, List<(int lane, float along)> own, LaneLocator locator)
        {
            var others = new List<(int lane, float along)>();
            LaneKind kind = locator.Network.Lanes[own[0].lane].Kind;
            foreach ((int lane, float along, float _) in locator.Nearby(at.Track.xz, line.Travel, StopReach))
            {
                Lane l = locator.Network.Lanes[lane];
                if (l.Kind != kind || !CanStopOn(line, l) || own.Exists(o => o.lane == lane)) continue;
                float3 there = l.Path.PointAt(along);
                if (math.abs(there.y - at.Track.y) > StopLaneLevel) continue;
                // Beside it, not the same track further on.
                if (math.abs(math.dot((there - at.Track).xz, math.normalizesafe(l.Path.DirectionAt(along).xz))) > PlatformTrackReach) continue;
                others.Add((lane, LineCalls.FrontAt(along, line.Profile.Length, l.Length)));
                if (others.Count == 4) break;
            }

            return others;
        }
    }
}
