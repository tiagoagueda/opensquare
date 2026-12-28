using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Freight
{
    /// <summary>A piece of a <see cref="StandTrack"/>: its segment, and whether it runs the way the track does.</summary>
    public struct StandPiece
    {
        public long Segment;
        public bool Along;

        /// <summary>The middle of the places on it, on the track's centre line.</summary>
        public bool HasSpot;
        public float SpotX, SpotZ;

        /// <summary>The foot of the lorry ramp on it, likewise.</summary>
        public bool HasFoot;
        public float FootX, FootZ;
    }

    /// <summary>
    /// Why no train waits on a track of a terminal for one it is worked on (#1760), as the trains themselves find it on the
    /// railway (<c>BusService.WaitBars</c>). Never saved.
    /// </summary>
    public enum WaitBar : byte
    {
        /// <summary>Nobody has looked: trains are worked there, or none runs to the terminal yet. It counts as no bar.</summary>
        Unknown,
        /// <summary>The way there and on is open.</summary>
        None,
        /// <summary>From there no train goes on to a track it is worked on without turning back, or none gets there.</summary>
        LeadsNowhere,
        /// <summary>A train there would stand in the way out of those that are worked.</summary>
        ShutsIn,
    }

    /// <summary>
    /// A whole track a terminal's trains stand on (#1760): the pieces that run on from one another, in order. One train at a
    /// time stands on it, however long it is.
    /// </summary>
    public sealed class StandTrack
    {
        /// <summary>The lowest id of its pieces, which stays while the piece does.</summary>
        public long Id;
        public FreightTrackRole Role;
        public readonly List<StandPiece> Pieces = new List<StandPiece>();

        /// <summary>Metres a train can use: without the ground before a buffer stop, and without the lorry ramp in line with it.</summary>
        public float Metres;

        /// <summary>Goods trains are worked there; the rolling road's are.</summary>
        public bool Place, Ramp;

        /// <summary>Metres a lorry ramp takes at one end of it; 0 without one.</summary>
        public float RampMetres;

        /// <summary>The classes of goods its places work.</summary>
        public uint Classes;

        /// <summary>It is part of a running line (<see cref="TerminalTrack.OnLine"/>).</summary>
        public bool OnLine;

        /// <summary>Whether a train is worked there: the rolling road's or a goods train.</summary>
        public bool Works(bool rolling) => rolling ? Ramp : Place;

        /// <summary>Whether a train may only wait there for another track: nothing is worked on it, for either service.</summary>
        public bool Waits => !Place && !Ramp;

        /// <summary>Why no goods train waits there, and why no rolling road's.</summary>
        public WaitBar Bar, LorryBar;

        /// <summary>Whether the trains of a service never wait there.</summary>
        public bool Barred(bool rolling) => (rolling ? LorryBar : Bar) > WaitBar.None;
    }

    /// <summary>
    /// Where a terminal's trains stand (#1760): each on tracks of its own. A train is worked on the shortest loading track that
    /// holds all of it; one longer than every loading track is divided over the fewest, the longest first
    /// (<see cref="TerminalFigures.Cuts"/>). While those are taken it waits on an arrival track, then a holding track, a
    /// loading track without a place or a departure track, and only a whole one. Without any of them it stays beyond the map.
    /// Whole tracks in a fixed order, so every machine and every load answers alike.
    /// <para>
    /// Which tracks are taken is asked of the caller, so what stands there need not be a train: the wagons of a sorting yard
    /// (#1364) take a track the same way. A place is one drawn train's. Where a drawn train stands for several of the trade's
    /// (#1694), <see cref="Count"/> still counts drawn trains and what each carries is multiplied by who loads it: nothing here
    /// changes with it.
    /// </para>
    /// </summary>
    public static class TerminalStands
    {
        /// <summary>A train this much longer than a track still counts as on it: rounding, not metres.</summary>
        const float Slack = 0.01f;

        /// <summary>The tracks a terminal's trains stand on, by id. A parcel terminal has none: its trains stand at their platform.</summary>
        public static List<StandTrack> Tracks(TerminalModel terminal, FreightTrackRules rules)
        {
            var tracks = new List<StandTrack>();
            if (terminal == null || terminal.Parcels) return tracks;
            rules ??= FreightTrackRules.Current;
            var of = new Dictionary<long, List<TerminalTrack>>();
            var lone = new List<List<TerminalTrack>>();
            foreach (TerminalTrack t in terminal.Tracks)
            {
                if (!terminal.Stands(t.Role)) continue;
                List<TerminalTrack> pieces;
                if (t.Track == 0) lone.Add(pieces = new List<TerminalTrack>());
                else if (!of.TryGetValue(t.Track, out pieces)) lone.Add(of[t.Track] = pieces = new List<TerminalTrack>());
                pieces.Add(t);
            }

            foreach (List<TerminalTrack> pieces in lone) tracks.Add(Join(terminal, pieces, rules));
            tracks.Sort((a, b) => a.Id != b.Id ? a.Id.CompareTo(b.Id) : a.Metres.CompareTo(b.Metres));
            return tracks;
        }

        /// <summary>
        /// The tracks the trains to and from a sorting yard (#1364) stand on there: the arrival and departure tracks, where the
        /// wagons change trains, and the holding tracks to wait on. Sorting tracks are full of wagons, and loading tracks are
        /// for the trains of the terminal's own places.
        /// </summary>
        public static List<StandTrack> YardTracks(TerminalModel yard, FreightTrackRules rules)
        {
            List<StandTrack> tracks = Tracks(yard, rules);
            tracks.RemoveAll(t => t.Role != FreightTrackRole.Arrival && t.Role != FreightTrackRole.Departure && t.Role != FreightTrackRole.Holding);
            foreach (StandTrack t in tracks) t.Place = t.Role != FreightTrackRole.Holding;
            return tracks;
        }

        /// <summary>The sorting tracks of a yard (#1364), where its wagons stand by where they go: no train stops on them.</summary>
        public static List<StandTrack> BowlTracks(TerminalModel yard, FreightTrackRules rules)
        {
            var tracks = new List<StandTrack>();
            if (yard == null) return tracks;
            var of = new SortedDictionary<long, List<TerminalTrack>>();
            foreach (TerminalTrack t in yard.Tracks)
            {
                if (t.Role != FreightTrackRole.Bowl) continue;
                long track = t.Track != 0 ? t.Track : t.Segment;
                if (!of.TryGetValue(track, out List<TerminalTrack> pieces)) of[track] = pieces = new List<TerminalTrack>();
                pieces.Add(t);
            }

            foreach (List<TerminalTrack> pieces in of.Values) tracks.Add(Join(yard, pieces, rules ?? FreightTrackRules.Current));
            return tracks;
        }

        /// <summary>
        /// How long trains may be so that <paramref name="trains"/> of them stand there at once, metres: the shortest of so many of
        /// the longest tracks, leaving out those less than half as long as the longest, and never longer than the longest
        /// they are worked on. 0 where none is worked.
        /// </summary>
        public static float MetresFor(IReadOnlyList<StandTrack> tracks, int trains)
        {
            float worked = 0f;
            var metres = new List<float>();
            foreach (StandTrack t in tracks)
            {
                if (t.Works(false)) worked = Math.Max(worked, t.Metres);
                if (t.Works(false) || (t.Waits && !t.Barred(false))) metres.Add(t.Metres); // as Count counts them
            }

            if (!(worked > 0f)) return 0f;
            metres.Sort((a, b) => b.CompareTo(a));
            float least = worked;
            for (int i = 0; i < metres.Count && i < trains && metres[i] >= metres[0] * 0.5f; i++) least = Math.Min(least, metres[i]);
            return least;
        }

        static StandTrack Join(TerminalModel terminal, List<TerminalTrack> pieces, FreightTrackRules rules)
        {
            var track = new StandTrack { Id = long.MaxValue, Role = pieces[0].Role };
            float metres = 0f;
            foreach ((TerminalTrack t, bool along) in InOrder(pieces))
            {
                track.Id = Math.Min(track.Id, t.Segment);
                track.Pieces.Add(new StandPiece { Segment = t.Segment, Along = along, HasSpot = t.HasSpot, SpotX = t.SpotX, SpotZ = t.SpotZ, HasFoot = t.RampMetres > 0f, FootX = t.FootX, FootZ = t.FootZ });
                track.Place |= terminal.WorkedAt(t, false);
                track.Classes |= t.Classes;
                track.OnLine |= t.OnLine;
                metres += t.Length;
                track.Ramp |= terminal.WorkedAt(t, true);
                track.RampMetres = Math.Max(track.RampMetres, t.RampMetres);
                if (t.Bar > track.Bar) track.Bar = t.Bar;
                if (t.LorryBar > track.LorryBar) track.LorryBar = t.LorryBar;
            }

            track.Metres = Math.Max(0f, metres - Math.Max(rules.BufferClearance, track.RampMetres));
            return track;
        }

        // A track's pieces from one end to the other, and whether each runs that way. From the end whose piece has the lower id; a loop from its lowest.
        static List<(TerminalTrack piece, bool along)> InOrder(List<TerminalTrack> pieces)
        {
            pieces.Sort((a, b) => a.Segment.CompareTo(b.Segment));
            var order = new List<(TerminalTrack, bool)>();
            var left = new List<TerminalTrack>(pieces);
            int Arms(long node)
            {
                int n = 0;
                foreach (TerminalTrack t in pieces) n += (t.Start == node ? 1 : 0) + (t.End == node ? 1 : 0);
                return n;
            }

            int first = pieces.FindIndex(t => Arms(t.Start) == 1 || Arms(t.End) == 1);
            if (first < 0) first = 0;
            long at = Arms(pieces[first].Start) == 1 || Arms(pieces[first].End) != 1 ? pieces[first].Start : pieces[first].End;
            while (left.Count > 0)
            {
                int next = left.FindIndex(t => t.Start == at || t.End == at);
                if (next < 0) next = 0; // nodes not known: as they come
                TerminalTrack t = left[next];
                bool along = t.Start == at || t.End != at;
                left.RemoveAt(next);
                order.Add((t, along));
                at = along ? t.End : t.Start;
            }

            return order;
        }

        /// <summary>
        /// The tracks a train is worked on, the first the one it runs in on; null when none is free now. A train that fits on
        /// one of the terminal's tracks waits for such a track and is not divided over shorter ones.
        /// </summary>
        /// <param name="free">Whether the track by that place in <paramref name="tracks"/> is free for it.</param>
        /// <param name="stock">What it carries: of the free tracks that hold it, those with a place for that come first.</param>
        public static List<int> Work(IReadOnlyList<StandTrack> tracks, float train, bool rolling, StockClass stock, Func<int, bool> free)
        {
            bool fits = false;
            int best = -1;
            uint wanted = StockClasses.IsValid(stock) ? 1u << (int)stock : 0u;
            for (int i = 0; i < tracks.Count; i++)
            {
                StandTrack t = tracks[i];
                if (!t.Works(rolling) || t.Metres + Slack < train) continue;
                fits = true;
                if (!free(i)) continue;
                if (best >= 0)
                {
                    bool suits = !rolling && (t.Classes & wanted) != 0, before = !rolling && (tracks[best].Classes & wanted) != 0;
                    if (suits != before ? before : t.Metres >= tracks[best].Metres) continue;
                }

                best = i;
            }

            return best >= 0 ? new List<int> { best } : fits ? null : Divided(tracks, train, rolling, free, -1);
        }

        /// <summary>
        /// The tracks of a train longer than any: as many as its length needs, the longest first (<paramref name="first"/>
        /// before them, where it stands already); one longer than all together stands over them all. Null while too few are free.
        /// </summary>
        public static List<int> Divided(IReadOnlyList<StandTrack> tracks, float train, bool rolling, Func<int, bool> free, int first)
        {
            var longest = new List<int>();
            float all = 0f;
            for (int i = 0; i < tracks.Count; i++)
            {
                if (!tracks[i].Works(rolling)) continue;
                longest.Add(i);
                all += tracks[i].Metres;
            }

            longest.Sort((a, b) => a == first ? (b == first ? 0 : -1) : b == first ? 1
                : tracks[a].Metres != tracks[b].Metres ? tracks[b].Metres.CompareTo(tracks[a].Metres) : a.CompareTo(b));
            float needed = Math.Min(train, all), stood = 0f;
            var taken = new List<int>();
            foreach (int i in longest)
            {
                if (taken.Count > 0 && stood + Slack >= needed) break;
                if (!free(i)) continue;
                taken.Add(i);
                stood += tracks[i].Metres;
            }

            return taken.Count > 0 && stood + Slack >= needed ? taken : null;
        }

        /// <summary>The track a train waits on for one of those it is worked on; -1 when none that holds it whole is free.</summary>
        public static int Wait(IReadOnlyList<StandTrack> tracks, float train, Func<int, bool> free)
        {
            int best = -1;
            for (int i = 0; i < tracks.Count; i++)
            {
                StandTrack t = tracks[i];
                if (!t.Waits || t.Metres + Slack < train || !free(i)) continue;
                if (best < 0 || (Turn(t.Role), t.Metres).CompareTo((Turn(tracks[best].Role), tracks[best].Metres)) < 0) best = i;
            }

            return best;
        }

        // Arrival tracks are for waiting, departure tracks the last to give up.
        static int Turn(FreightTrackRole role) =>
            role == FreightTrackRole.Arrival ? 0 : role == FreightTrackRole.Holding ? 1 : role == FreightTrackRole.Departure ? 3 : 2;

        // TRANSLATORS: warning on a railway goods terminal's card and while the player marks a track as an arrival track: a train that waited there could not drive on to where trains are loaded.
        static readonly string LeadsNowhere = Translations.Mark("No train waits on this track: it does not lead on to a loading track");
        // TRANSLATORS: warning on a railway goods terminal's card and while the player marks a track as an arrival track: a train that waited there would stand in the way of the others.
        static readonly string ShutsIn = Translations.Mark("No train waits on this track: it would block the way out of the loading tracks");

        /// <summary>What a bar says, English, translated when shown; null for none.</summary>
        public static string Reason(WaitBar bar) => bar == WaitBar.LeadsNowhere ? LeadsNowhere : bar == WaitBar.ShutsIn ? ShutsIn : null;

        /// <summary>
        /// Drawn trains of a length that stand there at once, worked or waiting (never on a track that is <see cref="StandTrack.Barred"/>);
        /// 0 where none is worked, or all the tracks together are too short for one.
        /// </summary>
        public static int Count(IReadOnlyList<StandTrack> tracks, float train, bool rolling)
        {
            float worked = 0f;
            for (int i = 0; tracks != null && i < tracks.Count; i++) worked += tracks[i].Works(rolling) ? tracks[i].Metres : 0f;
            if (!(train > 0f) || worked + Slack < train) return 0;
            var taken = new HashSet<int>();
            bool Free(int i) => !taken.Contains(i);
            int trains = 0;
            for (List<int> on = Work(tracks, train, rolling, StockClass.None, Free); on != null; on = Work(tracks, train, rolling, StockClass.None, Free))
            {
                taken.UnionWith(on);
                trains++;
            }

            bool Open(int i) => Free(i) && !tracks[i].Barred(rolling);
            for (int on = trains > 0 ? Wait(tracks, train, Open) : -1; on >= 0; on = Wait(tracks, train, Open))
            {
                taken.Add(on);
                trains++;
            }

            return trains;
        }
    }

    /// <summary>
    /// How the cars of a divided train stand on its tracks (#1760): whole cars on each, as many as it holds, the rest on the
    /// last. Figures only; where that is on the map is for the traffic to say.
    /// </summary>
    public static class TrainRakes
    {
        /// <summary>
        /// Metres behind the train's front at which each rake begins, then the train's length. The locomotive and the wagons
        /// each stay whole; a track no wagon fits on has an empty rake. One track, or none: the whole train.
        /// </summary>
        /// <param name="room">Metres each of its tracks holds, in the order of its rakes.</param>
        public static List<float> Cuts(float train, float loco, float wagon, IReadOnlyList<float> room)
        {
            var cuts = new List<float> { 0f };
            float from = 0f;
            for (int i = 0; room != null && i < room.Count - 1; i++)
            {
                float first = i == 0 ? loco : 0f;
                float to = from + first + (wagon > 0f ? (float)Math.Floor(Math.Max(0f, room[i] - first) / wagon + 1e-3f) * wagon : 0f);
                if (to >= train - Rest) break;
                cuts.Add(from = to);
            }

            cuts.Add(train);
            return cuts;
        }

        /// <summary>A last rake shorter than this is no wagon.</summary>
        const float Rest = 0.5f;
    }
}
