using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A funicular in the ground (#1679): its heights from the depths the player asks for, the depth from which it is
    /// a tunnel, and where its bore is wider (the passing loop half way, a station below ground). A line right through a
    /// hill opens at both ends; one with its top station inside the hill at the lower end only.
    /// </summary>
    public static class FunicularTunnels
    {
        /// <summary>A station this deep has no building standing over its berth, only its entrance, metres.</summary>
        public const float BuriedFrom = 5f;

        /// <summary>Platforms of a station below ground, both sides together, and how far its cavern reaches past the car (estimates).</summary>
        const float Platforms = 4f, StationHeadroom = 0.6f, StationReach = 1.4f;

        /// <summary>Most a station may lie below the ground, metres (an estimate: as deep as lifts and stairs stay practical).</summary>
        public const float DeepestStation = 60f;

        static TunnelDesigner.SectionFor Sections(FunicularType type, bool passing) =>
            (shape, ground) => TunnelLineProfiles.Funicular(Funiculars.CarWidth(type), TunnelLineProfiles.FunicularCarHeight, shape, passing, Funiculars.LoopSpacing(type));

        /// <summary>One track's bore.</summary>
        public static TunnelDesigner.SectionFor Bore(FunicularType type) => Sections(type, false);

        /// <summary>A station's cavern: the car between two platforms.</summary>
        public static TunnelDesigner.SectionFor Station(FunicularType type) =>
            (shape, ground) => TunnelLineProfiles.Funicular(Funiculars.CarWidth(type) + Platforms, TunnelLineProfiles.FunicularCarHeight + StationHeadroom, shape);

        /// <summary>Metres the rails must lie below the ground to be in a tunnel.</summary>
        public static float TunnelFrom(FunicularType type) => TunnelDesigner.TunnelFrom(RoadEngineering.TunnelMinCover, Sections(type, true));

        /// <summary>
        /// Gives a track its heights: the stations at their depths, each bend at its own depth when it has one, and even
        /// grades between them. <paramref name="groundAt"/> is the ground at a distance along the track.
        /// </summary>
        public static void SetGrades(FunicularTrack track, in FunicularDig dig, Func<float, float> groundAt)
        {
            var points = new List<(float s, float y)> { (0f, groundAt(0f) - Depth(dig.BottomDepth)) };
            for (int i = 1; i + 1 < track.PointS.Count; i++)
            {
                if (dig.BendDepths == null || i - 1 >= dig.BendDepths.Length || float.IsNaN(dig.BendDepths[i - 1])) continue;
                points.Add((track.PointS[i], groundAt(track.PointS[i]) - dig.BendDepths[i - 1]));
            }

            points.Add((track.HorizontalM, groundAt(track.HorizontalM) - Depth(dig.TopDepth)));
            track.SetGrades(points);
        }

        static float Depth(float asked) => float.IsNaN(asked) ? 0f : Math.Max(0f, Math.Min(DeepestStation, asked));

        /// <summary>Where the bore is wider, metres along the ground plane: a station below ground at either end, the passing loop half way along the track.</summary>
        public static List<LineTunnelPlanner.Wide> Wides(FunicularType type, FunicularTrack track, float bottomDepth, float topDepth, float tunnelFrom)
        {
            var wides = new List<LineTunnelPlanner.Wide>();
            float length = track.GradeAlong[track.GradeAlong.Count - 1];
            float reach = Math.Min(type.CarLengthM * StationReach, length * 0.25f);
            if (bottomDepth >= tunnelFrom) wides.Add(new LineTunnelPlanner.Wide { From = 0f, To = track.HorizontalAt(reach), Sections = Station(type) });
            float half = Math.Min(Funiculars.LoopLength(type) * 0.5f, length * 0.2f);
            wides.Add(new LineTunnelPlanner.Wide
            {
                From = track.HorizontalAt(length * 0.5f - half), To = track.HorizontalAt(length * 0.5f + half), Sections = Sections(type, true),
            });
            if (topDepth >= tunnelFrom) wides.Add(new LineTunnelPlanner.Wide { From = track.HorizontalAt(length - reach), To = track.HorizontalM, Sections = Station(type) });
            return wides;
        }

        /// <summary>The stations that do not lie in a tunnel, metres along the ground plane: the line stays in the open there (#1763).</summary>
        public static List<(float from, float to)> InTheOpen(FunicularType type, FunicularTrack track, float bottomDepth, float topDepth, float tunnelFrom)
        {
            var open = new List<(float from, float to)>();
            float length = track.GradeAlong[track.GradeAlong.Count - 1];
            float reach = Math.Min(type.CarLengthM * StationReach, length * 0.25f);
            if (bottomDepth < tunnelFrom) open.Add((0f, track.HorizontalAt(reach)));
            if (topDepth < tunnelFrom) open.Add((track.HorizontalAt(length - reach), track.HorizontalM));
            return open;
        }

        /// <summary>The way down to a station below ground: stairs and a lift, each a shaft of its own (the rules' exit shaft), cents.</summary>
        public static long AccessCents(float depth, TunnelRules rules) =>
            depth < BuriedFrom ? 0 : 2 * (rules.ExitShaftCents + (long)Math.Round(depth * (double)rules.ExitShaftPerMetreDeepCents));
    }
}
