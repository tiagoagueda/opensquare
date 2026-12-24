using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A monorail station's stretch of beam (#1400): the curve its platforms stand beside, from half its length before the
    /// station's point to half after, along the middle line between the two beams (the line's supports), at the running
    /// surface's height. Where the beam turns at the station the stretch is the arc tangent to the beam at both ends
    /// (radius <see cref="MonorailPlatforms.StationRadius"/>); its height runs straight from end to end.
    /// </summary>
    public struct MonorailStretch
    {
        public Bezier3 Curve;
        public float Length;

        /// <summary>The station's point on the beam (the middle line), and how far the beam turns there, radians.</summary>
        public float3 Station;
        public float Turn;
    }

    /// <summary>One platform a monorail station is built with (#1400): its side of the stretch, its ends along it and its width.</summary>
    public struct MonorailPlatformPlan
    {
        public int Side;
        public float From, To;
        public float Width;
    }

    /// <summary>
    /// Monorail stations as platforms (#1400, plan I4): a station of a monorail line is no longer only a point of its beam
    /// but a station with platforms beside a stretch of beam, judged by the <c>platforms</c> rules of the monorail kind.
    /// A16 (decided on #1346): the old 15° turn at a station (<c>MaxStationTurn</c>) went; the platforms' radius limit
    /// decides, the turn spread over the station's length as the arc tangent to the beam at its ends. Unity-free: the
    /// layout (<see cref="MonorailLayout.Plan(MonorailType, IReadOnlyList{MonorailWaypoint}, Func{float, float, float})"/>)
    /// and the simulation's monorail stations (<c>Simulation.Stations.MonorailStations</c>) both use it.
    /// </summary>
    public static class MonorailPlatforms
    {
        /// <summary>From a beam's centre to the platform edge, m (#1346 research: straddle cars about 3 m wide).</summary>
        public const float BeamToEdge = 1.55f;

        /// <summary>From the middle line between the beams to the edge of a side platform, m: half the beams' gauge and <see cref="BeamToEdge"/>.</summary>
        public static float EdgeOffset(MonorailType type) => type == null ? BeamToEdge : type.BeamGaugeM * 0.5f + BeamToEdge;

        /// <summary>
        /// The radius a station of <paramref name="length"/> metres stands on where the beam turns by <paramref name="turn"/>
        /// radians at its point: the arc tangent to the beam at both ends of the station, (L / 2) / tan(θ / 2); +∞ straight.
        /// </summary>
        public static float StationRadius(float length, float turn)
        {
            if (!(turn > 1e-5f) || !(length > 0f)) return float.PositiveInfinity;
            return length * 0.5f / (float)Math.Tan(Math.Min(turn, Math.PI * 0.999) * 0.5);
        }

        /// <summary>The radius check of a monorail station turning by <paramref name="turn"/> (A16: the platforms' limit, warning below the preferred radius).</summary>
        public static Judgement JudgeTurn(MonorailType type, float turn, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            float r = StationRadius(type?.StationLength ?? 0f, turn);
            return rules.Kind(PlatformKind.Monorail).RadiusLimit().Judge(r, PlatformPlan.TighterThanPreferred, StationTooTight);
        }

        /// <summary>
        /// The steepest a beam may climb along a station (the monorail kind's platform grade; the beam's own where that is
        /// gentler), rise over run.
        /// </summary>
        public static float StationGrade(MonorailType type, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            PlatformKindRules k = rules.Kind(PlatformKind.Monorail);
            float beam = type?.MaxGradient ?? 0f;
            if (k.FollowLineGrade) return beam;
            return Math.Max(0f, Math.Min(beam, k.MaxGrade));
        }

        /// <summary>
        /// The stretch of a station at <paramref name="at"/> (x, running surface, z), the beam arriving along
        /// <paramref name="dirIn"/> and leaving along <paramref name="dirOut"/> (map directions, any length), the running
        /// surface <paramref name="yIn"/> high half the station before and <paramref name="yOut"/> half after.
        /// </summary>
        public static MonorailStretch Stretch(float3 at, float2 dirIn, float2 dirOut, float length, float yIn, float yOut)
        {
            float2 a = math.normalizesafe(dirIn, new float2(0f, 1f)), b = math.normalizesafe(dirOut, a);
            float half = length * 0.5f;
            float2 p0 = at.xz - a * half, p3 = at.xz + b * half;
            MonorailStretch stretch = Between(new float3(p0.x, yIn, p0.y), a, new float3(p3.x, yOut, p3.y), b);
            stretch.Station = at;
            return stretch;
        }

        /// <summary>
        /// The stretch from <paramref name="start"/>, the beam running along <paramref name="a"/> there, to
        /// <paramref name="end"/>, running along <paramref name="b"/>: the circular arc tangent to both (a straight line
        /// where they agree), as a cubic, its height straight from end to end.
        /// </summary>
        public static MonorailStretch Between(float3 start, float2 a, float3 end, float2 b)
        {
            a = math.normalizesafe(a, new float2(0f, 1f));
            b = math.normalizesafe(b, a);
            float turn = (float)Math.Acos(math.clamp(math.dot(a, b), -1f, 1f));
            float chord = math.distance(start.xz, end.xz);
            Bezier3 curve;
            if (turn < 1e-4f)
            {
                curve = Bezier3.Line(start, end);
            }
            else
            {
                // The arc of chord c turning by θ: radius c / (2 sin(θ/2)); its cubic's handles 4/3 tan(θ/4) R.
                float r = chord / (2f * (float)Math.Sin(turn * 0.5));
                float h = 4f / 3f * (float)Math.Tan(turn * 0.25) * r;
                float2 p1 = start.xz + a * h, p2 = end.xz - b * h;
                curve = new Bezier3(start, new float3(p1.x, math.lerp(start.y, end.y, 1f / 3f), p1.y),
                    new float3(p2.x, math.lerp(start.y, end.y, 2f / 3f), p2.y), end);
            }

            return new MonorailStretch { Curve = curve, Length = new ArcLength(curve).Length, Station = (start + end) * 0.5f, Turn = turn };
        }

        /// <summary>
        /// The stretch of the station at <paramref name="index"/> of a line's supports as built: from half the station's
        /// length before its point along the beam to half after, the beam's way at both ends (past a line's end, straight on
        /// and level).
        /// </summary>
        public static MonorailStretch Stretch(MonorailType type, IReadOnlyList<MonorailSupport> supports, int index)
        {
            float length = type?.StationLength ?? 0f;
            if (supports == null || index < 0 || index >= supports.Count) return default;
            MonorailSupport s = supports[index];
            var at = new float3(s.X, s.Y, s.Z);
            (float3 start, float2 a) = Along(supports, index, -1, length * 0.5f);
            (float3 end, float2 b) = Along(supports, index, +1, length * 0.5f);
            MonorailStretch stretch = Between(start, a, end, b);
            stretch.Station = at;
            return stretch;
        }

        // The point a distance along the beam from a support, either way, and the beam's way there (forwards along the line);
        // past the line's end straight on and level. A line of one point runs along +z.
        static (float3 point, float2 way) Along(IReadOnlyList<MonorailSupport> s, int i, int way, float distance)
        {
            float left = distance;
            float2 last = float2.zero;
            for (int j = i + way; j >= 0 && j < s.Count; j += way)
            {
                MonorailSupport a = s[j - way], b = s[j];
                var d = new float2(b.X - a.X, b.Z - a.Z);
                float run = math.length(d);
                if (run < 1e-4f) continue;
                last = d / run * way;
                if (run >= left) return (math.lerp(new float3(a.X, a.Y, a.Z), new float3(b.X, b.Y, b.Z), left / run), last);
                left -= run;
            }

            int end = way > 0 ? s.Count - 1 : 0;
            if (math.lengthsq(last) < 1e-8f)
            {
                // The station is the line's end: the beam's way is the one it has on the other side.
                for (int j = i - way; j >= 0 && j < s.Count; j -= way)
                {
                    var d = new float2(s[i].X - s[j].X, s[i].Z - s[j].Z) * way;
                    if (math.lengthsq(d) > 1e-8f)
                    {
                        last = math.normalize(d);
                        break;
                    }
                }

                if (math.lengthsq(last) < 1e-8f) last = new float2(0f, 1f);
            }

            var from = new float3(s[end].X, s[end].Y, s[end].Z);
            return (from + new float3(last.x, 0f, last.y) * (left * way), last);
        }

        /// <summary>The track a monorail platform's check stands beside (<see cref="PlatformPlan.Check(PlatformTrack, float, float, int, float, in PlatformOptions, PlatformRules)"/>): the stretch, as a monorail beam.</summary>
        public static PlatformTrack Track(MonorailType type, in MonorailStretch stretch) => new PlatformTrack
        {
            Curve = stretch.Curve,
            Beam = true,
            BeamKind = PlatformKind.Monorail,
            BeamEdgeOffset = EdgeOffset(type),
            BeamSpeedKmh = type == null ? 0f : type.TopSpeedMs * 3.6f,
            StartDeadEnd = false,
            EndDeadEnd = false,
        };

        /// <summary>
        /// The platforms a new monorail station is built with: one beside each beam, outside it (side platforms, as the
        /// station models draw them), the station's length, as wide as its footprint leaves (never narrower than the
        /// kind's least side width).
        /// </summary>
        public static List<MonorailPlatformPlan> Platforms(MonorailType type, in MonorailStretch stretch, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            PlatformKindRules k = rules.Kind(PlatformKind.Monorail);
            float room = type == null ? 0f : (type.StationWidth - 2f * EdgeOffset(type)) * 0.5f;
            float width = Math.Max(k.SideMinWidth, room);
            var list = new List<MonorailPlatformPlan>(2);
            foreach (int side in new[] { 1, -1 })
            {
                list.Add(new MonorailPlatformPlan { Side = side, From = 0f, To = stretch.Length, Width = width });
            }

            return list;
        }

        /// <summary>The indices of a line's station supports, in order along it.</summary>
        public static List<int> StationIndices(IReadOnlyList<MonorailSupport> supports)
        {
            var list = new List<int>();
            if (supports == null) return list;
            for (int i = 0; i < supports.Count; i++)
            {
                if (supports[i].Station) list.Add(i);
            }

            return list;
        }

        /// <summary>
        /// The stations of a line that are its own (#1145: a line that starts or ends on another's beam shares that line's
        /// station there): their places among its stations (0 the first). The shared ones are the host's.
        /// </summary>
        public static List<int> OwnStations(int stations, bool startsOnAnother, bool endsOnAnother)
        {
            var list = new List<int>();
            for (int i = 0; i < stations; i++)
            {
                if ((i == 0 && startsOnAnother) || (i == stations - 1 && endsOnAnother && stations > 1)) continue;
                list.Add(i);
            }

            return list;
        }

        /// <summary>
        /// What a monorail line asks of a station's platform (#1392's <see cref="LineCalls"/>): monorail platforms, its
        /// train's length; a terminus where it turns back.
        /// </summary>
        public static CallNeeds Needs(MonorailType type, bool terminus) => new CallNeeds
        {
            Kind = PlatformKind.Monorail,
            TrainMetres = type?.TrainLengthM ?? 0f,
            Terminus = terminus,
            Doors = Array.Empty<DoorLayout>(),
        };

        /// <summary>The station's beam turns too sharply for its platforms (A16), in place of the old "straight stretch" refusal.</summary>
        public static readonly string StationTooTight = Translations.Mark("A station needs a gentler curve: its platforms cannot stand on so sharp a turn of the beam.");
    }
}
