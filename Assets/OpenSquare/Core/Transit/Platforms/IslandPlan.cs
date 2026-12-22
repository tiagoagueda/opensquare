using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>What stands near track to be moved apart (#1397, A11): the spread is refused when its new line comes too close.</summary>
    public enum SpreadObstacleKind : byte
    {
        /// <summary>Other track (its centre line).</summary>
        Track,
        /// <summary>A road or a path (its centre line).</summary>
        Road,
        /// <summary>A platform (its outline).</summary>
        Platform,
        /// <summary>A building or another structure on the ground (its outline).</summary>
        Structure,
    }

    /// <summary>
    /// Something the moved track must keep clear of (#1397): a centre line (<see cref="Area"/> false) the new track's centre
    /// keeps <see cref="Clear"/> metres from, or a closed outline (<see cref="Area"/> true) it keeps out of by
    /// <see cref="Clear"/>. The Unity side works out <see cref="Clear"/>: for other track, the half spans of both
    /// formations' tracks and the kind's track spacing; for a road, both half widths.
    /// </summary>
    public struct SpreadObstacle
    {
        public SpreadObstacleKind Kind;
        public List<float2> Points;
        public bool Area;
        public float Clear;
    }

    /// <summary>
    /// Track moved sideways to make room for an island platform (#1397, A11): over the island's stretch the track runs
    /// <see cref="Shift"/> metres to the side (+ right of the segment's direction), joined to where it was by reverse
    /// curves before and after, each <see cref="CurveLength"/> long and no tighter than <see cref="Radius"/> (the track's
    /// least radius at its line speed, so trains need not slow). The curves are cubic S-bends, <c>d (3u² − 2u³)</c> across
    /// on straight track: their tightest radius is <c>L² / 6d</c>, so <c>L = √(6 R d)</c>
    /// (<see cref="CurveLengthFor"/>). The old track from <see cref="MoveFrom"/> to <see cref="MoveTo"/> is relaid as
    /// <see cref="Pieces"/> (out, along, back), priced by <see cref="StationPricing.SpreadTrackCents"/>. Refused, with the
    /// reason, when the curves do not fit on the segment before its ends and junctions (A7's switch length), when the
    /// curves would be too tight, and (from the Unity side) for structures, platforms and other track or roads in the way.
    /// </summary>
    public sealed class TrackSpread
    {
        /// <summary>The moved stretch keeps this far from the segment's ends, m (a cut nearer than a segment's shortest is no cut, <c>RoadSpec.MinSegmentLength</c>).</summary>
        public const float EndRoom = 8f;

        /// <summary>A shift smaller than this is no spread, m.</summary>
        public const float LeastShift = 0.05f;

        /// <summary>The curves may be this much tighter than the radius before they are lengthened (sampling), a share.</summary>
        const float RadiusSlack = 0.97f;

        /// <summary>How many times the curves are lengthened by a quarter before a spread on curved track is refused.</summary>
        const int Lengthenings = 6;

        /// <summary>The island's stretch along the track, m from the segment's start.</summary>
        public float From, To;

        /// <summary>How far the track moves over the island, m (+ to the right of the segment's direction).</summary>
        public float Shift;

        /// <summary>The least radius of the reverse curves, m.</summary>
        public float Radius;

        /// <summary>Each reverse curve's length along the track, m.</summary>
        public float CurveLength;

        /// <summary>The old track relaid, m from the segment's start: <see cref="From"/> − <see cref="CurveLength"/> to <see cref="To"/> + <see cref="CurveLength"/>.</summary>
        public float MoveFrom, MoveTo;

        /// <summary>The new track: the curve out, the stretch along the island, the curve back.</summary>
        public readonly List<Bezier3> Pieces = new List<Bezier3>(3);

        /// <summary>The new track's centre line, sampled every metre or two (for the preview and the obstacle checks).</summary>
        public readonly List<float3> Line = new List<float3>();

        /// <summary>Length of the new track, m.</summary>
        public float NewLength;

        /// <summary>What relaying it costs, cents.</summary>
        public long Cents;

        /// <summary>Why it cannot be done (English, marked for translation), or null.</summary>
        public string Refusal { get; private set; }

        public bool Fits => Refusal == null;

        /// <summary>Refuses it for <paramref name="reason"/>; the first reason stays.</summary>
        public void Refuse(string reason)
        {
            if (Refusal == null && !string.IsNullOrEmpty(reason)) Refusal = reason;
        }

        /// <summary>The length of a reverse curve moving track <paramref name="shift"/> metres sideways, no tighter than <paramref name="radius"/>: √(6 R |d|).</summary>
        public static float CurveLengthFor(float shift, float radius) =>
            !(radius > 0f) || float.IsInfinity(radius) ? 0f : math.sqrt(6f * radius * math.abs(shift));

        /// <summary>The least radius of the curves for track of this section: its kind's least at its line speed (a tram's at its own).</summary>
        public static float RadiusFor(CrossSection section, RailRules rules = null)
        {
            rules ??= RailRules.Current;
            if (section == null) return 0f;
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null) return rules.MinCurveRadius(rail.Kind, section.SpeedLimit, rail.GaugeMm);
            return rules.MinCurveRadius(RailKind.LightRail, section.SpeedLimit, section.TrackGaugeMm);
        }

        /// <summary>How many tracks the section has (railway and tram lanes): each is relaid.</summary>
        public static int TracksOf(CrossSection section)
        {
            if (section == null) return 0;
            int n = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail || lane.Type == LaneType.LightRail) n++;
            }

            return n;
        }

        /// <summary>
        /// The spread of <paramref name="track"/> over <paramref name="from"/>–<paramref name="to"/> metres along it by
        /// <paramref name="shift"/> metres (+ right), its curves no tighter than <paramref name="radius"/> (0: the track's
        /// own, <see cref="RadiusFor"/>). Its pieces are laid even when it is refused, for the preview.
        /// </summary>
        public static TrackSpread Plan(PlatformTrack track, float from, float to, float shift, float radius = 0f, RailRules rails = null, StationPartCosts costs = null,
            float curveLength = 0f)
        {
            var spread = new TrackSpread { From = math.min(from, to), To = math.max(from, to), Shift = shift };
            if (track?.Section == null)
            {
                spread.Refuse(PlatformPlan.NoTrack);
                return spread;
            }

            spread.Radius = radius > 0f ? radius : RadiusFor(track.Section, rails);
            float length = track.Length;
            float lo = (track.StartJunction ? track.StartClear : 0f) + EndRoom;
            float hi = length - (track.EndJunction ? track.EndClear : 0f) - EndRoom;
            // At least curveLength: the two tracks of a split leave the double track at the same place (#1397).
            float curve = math.max(CurveLengthFor(shift, spread.Radius), curveLength);
            bool room = true;
            for (int k = 0; ; k++)
            {
                spread.Lay(track, curve);
                room = spread.MoveFrom >= lo - 1e-3f && spread.MoveTo <= hi + 1e-3f;
                if (!room || spread.CurvesWideEnough() || k >= Lengthenings) break;
                curve *= 1.25f;   // on curved track the bends add up: lengthen them
            }

            if (!room) spread.Refuse(NoRoom);
            else if (!spread.CurvesWideEnough()) spread.Refuse(CurvesTooTight);

            RailCrossSection rail = RailSections.RailOf(track.Section);
            RailKind kind = rail?.Kind ?? RailKind.LightRail;
            spread.Cents = StationPricing.SpreadTrackCents(spread.NewLength, kind, math.max(1, TracksOf(track.Section)), rails, costs);
            return spread;
        }

        /// <summary>Lays the pieces for curves <paramref name="curve"/> metres long (clamped to the segment for the preview).</summary>
        void Lay(PlatformTrack track, float curve)
        {
            CurveLength = curve;
            MoveFrom = From - curve;
            MoveTo = To + curve;
            Pieces.Clear();
            Line.Clear();
            NewLength = 0f;
            float length = track.Length;
            ArcLength arc = track.Arc;
            Bezier3 c = track.Curve;
            float a = math.clamp(MoveFrom, 0f, length), b = math.clamp(MoveTo, 0f, length);
            float ta = arc.TAt(a), tf = arc.TAt(From), tt = arc.TAt(To), tb = arc.TAt(b);

            float3 start = c.Position(ta), end = c.Position(tb);
            float3 inFrom = c.Position(tf) + c.Right(tf) * Shift, inTo = c.Position(tt) + c.Right(tt) * Shift;
            float outLength = math.max(0.1f, From - a), backLength = math.max(0.1f, b - To);
            Pieces.Add(new Bezier3(start, start + c.Direction(ta) * (outLength / 3f), inFrom - c.Direction(tf) * (outLength / 3f), inFrom));
            Pieces.Add(c.Sub(tf, tt).Offset(Shift));
            Pieces.Add(new Bezier3(inTo, inTo + c.Direction(tt) * (backLength / 3f), end - c.Direction(tb) * (backLength / 3f), end));

            foreach (Bezier3 piece in Pieces)
            {
                float l = piece.Length();
                NewLength += l;
                int n = math.clamp((int)math.ceil(l / 2f), 2, 200);
                for (int i = Line.Count == 0 ? 0 : 1; i <= n; i++) Line.Add(piece.Position(i / (float)n));
            }
        }

        /// <summary>Whether the curves out and back are no tighter than <see cref="Radius"/>.</summary>
        bool CurvesWideEnough()
        {
            if (Pieces.Count < 3 || !(Radius > 0f)) return true;
            float least = Radius * RadiusSlack;
            return RailSections.MinRadius(Pieces[0], 32) >= least && RailSections.MinRadius(Pieces[2], 32) >= least;
        }

        /// <summary>
        /// Refuses the spread when its new line comes within an obstacle's clear distance (#1397, A11: other track,
        /// structures). Only where the track has moved (the first and last metres are where it was).
        /// </summary>
        public void CheckObstacles(IReadOnlyList<SpreadObstacle> obstacles)
        {
            if (obstacles == null || Line.Count < 2) return;
            foreach (SpreadObstacle o in obstacles)
            {
                if (o.Points == null || o.Points.Count == 0) continue;
                if (Clashes(o))
                {
                    Refuse(o.Kind switch
                    {
                        SpreadObstacleKind.Track => TrackInTheWay,
                        SpreadObstacleKind.Road => RoadInTheWay,
                        SpreadObstacleKind.Platform => PlatformInTheWay,
                        _ => StructureInTheWay,
                    });
                    return;
                }
            }
        }

        bool Clashes(in SpreadObstacle o)
        {
            float clear = math.max(0f, o.Clear) - 0.05f;
            int n = o.Points.Count;
            for (int i = 0; i < Line.Count; i++)
            {
                float2 p = Line[i].xz;
                if (o.Area && n >= 3 && PlatformGeometry.Inside(o.Points, p)) return true;
                int segments = o.Area ? n : n - 1;
                if (segments <= 0)
                {
                    if (math.distance(p, o.Points[0]) < clear) return true;
                    continue;
                }

                for (int k = 0; k < segments; k++)
                {
                    if (PlatformGeometry.PointSegment(p, o.Points[k], o.Points[(k + 1) % n]) < clear) return true;
                }
            }

            return false;
        }

        // ---- reasons (English, marked for translation; shown with Translations.T) ---------------------------

        public static readonly string NoRoom = Translations.Mark("No room to move the tracks apart: the curves would run past a junction or the end of the track.");
        public static readonly string CurvesTooTight = Translations.Mark("The curves to move the tracks apart would be too tight here.");
        public static readonly string TrackInTheWay = Translations.Mark("Other track is in the way of moving the tracks apart.");
        public static readonly string RoadInTheWay = Translations.Mark("A road is in the way of moving the tracks apart.");
        public static readonly string PlatformInTheWay = Translations.Mark("A platform is in the way of moving the tracks apart.");
        public static readonly string StructureInTheWay = Translations.Mark("A building is in the way of moving the tracks apart.");
        public static readonly string OnStructure = Translations.Mark("Track on a bridge, a viaduct or in a tunnel is not moved apart.");
        public static readonly string PlatformOnTrack = Translations.Mark("A platform stands beside the track that would move: remove it first.");
    }

    /// <summary>
    /// An island platform drawn, or to be drawn, between two tracks (#1397, plan I1): two boarding faces, each a platform
    /// (<see cref="PlatformPlan"/>) beside its own track facing the other, each judged by the existing checks with the
    /// kind's island widths (<see cref="PlatformOptions.Island"/>; each face is half the island). The near face is the
    /// stretch drawn along the near track; the far face is the same stretch seen from the far track. The gap between the
    /// two edges is measured along the stretch: the tracks must run parallel there. When the tracks are closer than the
    /// island wanted, they are moved apart (A11) — both by half, else the one that can by all of it — with reverse
    /// curves (<see cref="TrackSpread"/>) whose cost is added; refused with the reason when the curves do not fit. The
    /// tool's preview and the command call the same <see cref="Check"/>.
    /// </summary>
    public sealed class IslandPlan
    {
        /// <summary>The gap between the two edges may vary this much along the island, m: the tracks run parallel there.</summary>
        public const float ParallelTolerance = 0.5f;

        /// <summary>Points the gap is measured at along the island.</summary>
        const int GapSamples = 9;

        /// <summary>The two faces as they will stand: on the near track, and on the far track facing it.</summary>
        public PlatformPlan Near, Far;

        /// <summary>The far face's stretch along the far track, m, and its side (+1 right, −1 left of the far segment's direction).</summary>
        public float FarFrom, FarTo;
        public int FarSide;

        /// <summary>The gap between the two platform edges before any spread, least and most along the island, m.</summary>
        public float GapMin, GapMax;

        /// <summary>The island width asked for, and the width it is built at (edge to edge), m.</summary>
        public float Wanted, Width;

        /// <summary>The tracks moved apart, or null where a track stays.</summary>
        public TrackSpread NearSpread, FarSpread;

        /// <summary>Why the island cannot be built besides its faces' own checks (English, marked), or null.</summary>
        public string IslandRefusal { get; private set; }

        /// <summary>Each face's width: half the island.</summary>
        public float FaceWidth => Width * 0.5f;

        /// <summary>The island stands between the two tracks of one double-track segment, split for it (<see cref="CheckSplit"/>).</summary>
        public bool Split;

        /// <summary>Whether a track is moved apart.</summary>
        public bool Spreads => NearSpread != null || FarSpread != null;

        /// <summary>What moving the tracks apart costs, cents.</summary>
        public long SpreadCents => (NearSpread?.Cents ?? 0) + (FarSpread?.Cents ?? 0);

        /// <summary>The first reason it cannot be built: the island's own, else a face's refusal; null when it can.</summary>
        public string Refusal
        {
            get
            {
                if (IslandRefusal != null) return IslandRefusal;
                if (Near?.Refusal is PlatformJudgement n) return n.Judgement.Reason;
                if (Far?.Refusal is PlatformJudgement f) return f.Judgement.Reason;
                return Near == null ? PlatformPlan.NoTrack : null;
            }
        }

        public bool Allowed => Refusal == null;

        /// <summary>The refusal, else the worst warning of either face; empty when nothing is wrong.</summary>
        public string Reason
        {
            get
            {
                if (Refusal is string r) return r;
                Judgement worst = Judgement.Worst(Near?.Worst ?? Judgement.Ok, Far?.Worst ?? Judgement.Ok);
                return worst.Reason ?? string.Empty;
            }
        }

        void Refuse(string reason)
        {
            if (IslandRefusal == null && !string.IsNullOrEmpty(reason)) IslandRefusal = reason;
        }

        /// <summary>
        /// The far face's stretch and side for an island drawn along <paramref name="near"/> from <paramref name="from"/> to
        /// <paramref name="to"/> on <paramref name="side"/>: the near edge's ends seen square across on the far track.
        /// </summary>
        public static (float from, float to, int side) FarFace(PlatformTrack near, float from, float to, int side, PlatformTrack far)
        {
            float edge = PlatformGeometry.EdgeOffset(near.Section, side);
            if (float.IsNaN(edge)) edge = PlatformGeometry.TrackToEdge;
            int s = side < 0 ? -1 : 1;
            ArcLength arc = near.Arc, farArc = far.Arc;
            float3 a = PlatformGeometry.Beside(near.Curve, arc.TAt(from), s * edge), b = PlatformGeometry.Beside(near.Curve, arc.TAt(to), s * edge);
            float fa = farArc.DistanceAt(far.Curve.ClosestT(a, 64)), fb = farArc.DistanceAt(far.Curve.ClosestT(b, 64));
            float3 middle = near.Curve.Position(arc.TAt((from + to) * 0.5f));
            int farSide = PlatformGeometry.SideOf(far.Curve, middle);
            return (math.min(fa, fb), math.max(fa, fb), farSide);
        }

        /// <summary>
        /// The gap between the two faces' edges along the island, least and most, m (negative where the far edge lies on
        /// the near track's side of the near edge: the tracks are too close for any island, or cross).
        /// </summary>
        public static float2 Gap(PlatformTrack near, float from, float to, int side, PlatformTrack far, int farSide)
        {
            float edge = PlatformGeometry.EdgeOffset(near.Section, side), farEdge = PlatformGeometry.EdgeOffset(far.Section, farSide);
            if (float.IsNaN(edge) || float.IsNaN(farEdge)) return new float2(float.NaN, float.NaN);
            int s = side < 0 ? -1 : 1, fs = farSide < 0 ? -1 : 1;
            ArcLength arc = near.Arc;
            float least = float.PositiveInfinity, most = float.NegativeInfinity;
            for (int i = 0; i < GapSamples; i++)
            {
                float t = arc.TAt(math.lerp(from, to, i / (float)(GapSamples - 1)));
                float3 e = PlatformGeometry.Beside(near.Curve, t, s * edge);
                float tf = far.Curve.ClosestT(e, 64);
                float3 fe = PlatformGeometry.Beside(far.Curve, tf, fs * farEdge);
                float3 across = near.Curve.Right(t) * s;
                float3 d = fe - e;
                d.y = 0f;
                float gap = math.dot(d, across);
                least = math.min(least, gap);
                most = math.max(most, gap);
            }

            return new float2(least, most);
        }

        /// <summary>
        /// Judges an island <paramref name="wanted"/> metres wide (edge to edge) drawn along <paramref name="near"/> from
        /// <paramref name="from"/> to <paramref name="to"/> on <paramref name="side"/>, towards <paramref name="far"/>.
        /// <paramref name="site"/> (the Unity side; null in tests) checks what the Core cannot see of a spread: structures
        /// under the moved track, platforms beside it, other track, roads and buildings in the way (it calls
        /// <see cref="TrackSpread.Refuse"/> or <see cref="TrackSpread.CheckObstacles"/>); its second argument says
        /// whether the spread is the near track's.
        /// </summary>
        public static IslandPlan Check(PlatformTrack near, float from, float to, int side, PlatformTrack far, float wanted,
            in PlatformOptions options = default, PlatformRules rules = null, Action<TrackSpread, bool> site = null,
            RailRules rails = null, StationPartCosts costs = null)
        {
            rules ??= PlatformRules.Current;
            var plan = new IslandPlan { Wanted = wanted };
            from = math.max(0f, math.min(from, to));
            to = math.max(from, to);
            if (near?.Section == null)
            {
                plan.Refuse(PlatformPlan.NoTrack);
                return plan;
            }

            if (far?.Section == null || ReferenceEquals(near, far) || near.Curve.Equals(far.Curve))
            {
                plan.Refuse(NoSecondTrack);
                return plan;
            }

            // Faces of two kinds on one island wait for mixed faces (#1366, A13).
            if (near.Kind != far.Kind) plan.Refuse(MixedKinds);

            (plan.FarFrom, plan.FarTo, plan.FarSide) = FarFace(near, from, to, side, far);
            float2 gap = Gap(near, from, to, side, far, plan.FarSide);
            plan.GapMin = gap.x;
            plan.GapMax = gap.y;
            if (float.IsNaN(gap.x))
            {
                plan.Refuse(PlatformPlan.NoTrack);
                return plan;
            }

            if (gap.y - gap.x > ParallelTolerance) plan.Refuse(NotParallel);
            if (plan.FarTo - plan.FarFrom < PlatformPlan.MinLength * 0.5f) plan.Refuse(NotAlongside);

            // Moved apart where the gap is narrower than the island wanted (A11): both by half, else the one that can by all of it.
            float extra = wanted - gap.x;
            int s = side < 0 ? -1 : 1, fs = plan.FarSide < 0 ? -1 : 1;
            if (extra > TrackSpread.LeastShift && plan.IslandRefusal == null)
            {
                TrackSpread Spread(PlatformTrack track, float a, float b, float shift, bool isNear)
                {
                    TrackSpread sp = TrackSpread.Plan(track, a, b, shift, 0f, rails, costs);
                    if (sp.Fits) site?.Invoke(sp, isNear);
                    return sp;
                }

                // A track moves away from the island: against its face's side.
                TrackSpread nearHalf = Spread(near, from, to, -s * extra * 0.5f, true);
                TrackSpread farHalf = Spread(far, plan.FarFrom, plan.FarTo, -fs * extra * 0.5f, false);
                if (nearHalf.Fits && farHalf.Fits)
                {
                    plan.NearSpread = nearHalf;
                    plan.FarSpread = farHalf;
                }
                else
                {
                    TrackSpread nearAll = Spread(near, from, to, -s * extra, true);
                    TrackSpread farAll = nearAll.Fits ? null : Spread(far, plan.FarFrom, plan.FarTo, -fs * extra, false);
                    if (nearAll.Fits) plan.NearSpread = nearAll;
                    else if (farAll != null && farAll.Fits) plan.FarSpread = farAll;
                    else
                    {
                        // Shown as asked (both by half), with the first reason.
                        plan.NearSpread = nearHalf;
                        plan.FarSpread = farHalf;
                        plan.Refuse(nearHalf.Refusal ?? farHalf.Refusal ?? nearAll.Refusal);
                    }
                }

                plan.Width = wanted;
            }
            else
            {
                plan.Width = math.max(0f, gap.x);
            }

            if (gap.y < 0f && plan.NearSpread == null && plan.FarSpread == null) plan.Refuse(TooClose);

            // Each face judged as it stands, half the island wide, with the island's widths (A9).
            PlatformOptions face = options;
            face.Island = true;
            float half = math.max(0.01f, plan.FaceWidth);
            plan.Near = PlatformPlan.Check(near, from, to, side, half, face, rules);
            plan.Far = PlatformPlan.Check(far, plan.FarFrom, plan.FarTo, plan.FarSide, half, face, rules);
            return plan;
        }

        /// <summary>The width an island of a kind starts at: the kind's preferred island width at the track's speed, else its limit.</summary>
        /// <summary>
        /// Judges an island <paramref name="wanted"/> metres wide between the two tracks of one double-track segment
        /// <paramref name="track"/> (#1397), from <paramref name="from"/> to <paramref name="to"/> metres along it. The stretch
        /// is split into two single-track segments of the same kind, gauge, power and speed (<see cref="TrackSplit"/>): each
        /// leaves the double track's centre line with a reverse curve to its own place, moved out by half what the island
        /// lacks (else one by all of it), runs along the island and comes back; both curves are as long as the longer, so
        /// the tracks part and meet at the same two points, which become the ends of the double track left. The near face
        /// (<see cref="Near"/>, <see cref="NearSpread"/>) is the right-hand track's, its island on its left (side −1); the far
        /// face the left-hand track's (side +1), both along the segment's direction. Refused with the reason as a spread
        /// is; <paramref name="site"/> as in <see cref="Check"/> (its second argument true for the right-hand track).
        /// </summary>
        public static IslandPlan CheckSplit(PlatformTrack track, float from, float to, float wanted, in PlatformOptions options = default,
            PlatformRules rules = null, Action<TrackSpread, bool> site = null, RailRules rails = null, StationPartCosts costs = null)
        {
            rules ??= PlatformRules.Current;
            rails ??= RailRules.Current;
            var plan = new IslandPlan { Wanted = wanted, Split = true, FarSide = 1 };
            from = math.max(0f, math.min(from, to));
            to = math.max(from, to);
            plan.FarFrom = from;
            plan.FarTo = to;
            if (track?.Section == null)
            {
                plan.Refuse(PlatformPlan.NoTrack);
                return plan;
            }

            float2? offsets = TrackSplit.TrackOffsets(track.Section);
            CrossSection single = offsets == null ? null : TrackSplit.SectionWith(track.Section, 1, rails);
            if (offsets == null || single == null)
            {
                plan.Refuse(offsets == null ? TrackSplit.NotDouble : TrackSplit.CannotSplit);
                return plan;
            }

            float own = TrackSplit.TrackOffset(single);
            float left = offsets.Value.x - own, right = offsets.Value.y - own;   // the new segments' centre lines, + right
            float rightEdge = PlatformGeometry.EdgeOffset(single, -1), leftEdge = PlatformGeometry.EdgeOffset(single, 1);
            if (float.IsNaN(rightEdge) || float.IsNaN(leftEdge))
            {
                plan.Refuse(TrackSplit.CannotSplit);
                return plan;
            }

            float gap = (right - left) - rightEdge - leftEdge;
            plan.GapMin = plan.GapMax = gap;
            float extra = math.max(0f, wanted - gap);
            plan.Width = math.max(wanted, gap);

            // The double track's line, with the single track's section: what each new track leaves and comes back to.
            var baseTrack = new PlatformTrack
            {
                Curve = track.Curve, Section = single,
                StartJunction = track.StartJunction, EndJunction = track.EndJunction, StartClear = track.StartClear, EndClear = track.EndClear,
                StartDeadEnd = track.StartDeadEnd, EndDeadEnd = track.EndDeadEnd,
            };

            (TrackSpread r, TrackSpread l) Pair(float rightShift, float leftShift)
            {
                TrackSpread r0 = TrackSpread.Plan(baseTrack, from, to, rightShift, 0f, rails, costs);
                TrackSpread l0 = TrackSpread.Plan(baseTrack, from, to, leftShift, 0f, rails, costs);
                float curve = math.max(r0.CurveLength, l0.CurveLength);
                TrackSpread r1 = TrackSpread.Plan(baseTrack, from, to, rightShift, 0f, rails, costs, curve);
                TrackSpread l1 = TrackSpread.Plan(baseTrack, from, to, leftShift, 0f, rails, costs, curve);
                if (math.abs(r1.CurveLength - l1.CurveLength) > 0.01f)
                {
                    // One was lengthened for its bends: both again at the longer.
                    curve = math.max(r1.CurveLength, l1.CurveLength);
                    r1 = TrackSpread.Plan(baseTrack, from, to, rightShift, 0f, rails, costs, curve);
                    l1 = TrackSpread.Plan(baseTrack, from, to, leftShift, 0f, rails, costs, curve);
                }

                if (r1.Fits) site?.Invoke(r1, true);
                if (l1.Fits) site?.Invoke(l1, false);
                return (r1, l1);
            }

            (TrackSpread nearHalf, TrackSpread farHalf) = Pair(right + extra * 0.5f, left - extra * 0.5f);
            if (nearHalf.Fits && farHalf.Fits)
            {
                plan.NearSpread = nearHalf;
                plan.FarSpread = farHalf;
            }
            else
            {
                (TrackSpread rAll, TrackSpread lStay) = Pair(right + extra, left);
                (TrackSpread rStay, TrackSpread lAll) = rAll.Fits && lStay.Fits ? ((TrackSpread)null, (TrackSpread)null) : Pair(right, left - extra);
                if (rAll.Fits && lStay.Fits)
                {
                    plan.NearSpread = rAll;
                    plan.FarSpread = lStay;
                }
                else if (rStay != null && rStay.Fits && lAll.Fits)
                {
                    plan.NearSpread = rStay;
                    plan.FarSpread = lAll;
                }
                else
                {
                    plan.NearSpread = nearHalf;
                    plan.FarSpread = farHalf;
                    plan.Refuse(nearHalf.Refusal ?? farHalf.Refusal ?? TrackSplit.CannotSplit);
                }
            }

            // Each face judged beside its new track, half the island wide, with the island's widths (A9).
            PlatformOptions face = options;
            face.Island = true;
            float half = math.max(0.01f, plan.FaceWidth);
            plan.Near = PlatformPlan.Check(Along(baseTrack, plan.NearSpread.Shift), from, to, -1, half, face, rules);
            plan.Far = PlatformPlan.Check(Along(baseTrack, plan.FarSpread.Shift), from, to, 1, half, face, rules);
            return plan;
        }

        /// <summary>A split's new track along the island: the double track's line moved <paramref name="shift"/> to the right.</summary>
        static PlatformTrack Along(PlatformTrack baseTrack, float shift) => new PlatformTrack
        {
            Curve = baseTrack.Curve.Offset(shift), Section = baseTrack.Section,
            StartClear = baseTrack.StartClear, EndClear = baseTrack.EndClear,
        };

        public static float StartWidth(PlatformKind kind, float speedKmh, bool mixedTraffic = false, PlatformRules rules = null)
        {
            Limit limit = (rules ?? PlatformRules.Current).WidthLimit(kind, island: true, speedKmh, mixedTraffic);
            float width = Finite(limit.Preferred) ? limit.Preferred : Finite(limit.Hard) ? limit.Hard : 6f;
            return PlatformDrawing.SnapWidth(math.max(width, Finite(limit.Hard) ? limit.Hard : PlatformDrawing.MinWidth));
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        // ---- reasons (English, marked for translation; shown with Translations.T) ---------------------------

        public static readonly string NoSecondTrack = Translations.Mark("An island needs track on both sides: draw it between two tracks.");
        public static readonly string NotParallel = Translations.Mark("The two tracks do not run side by side along the island.");
        public static readonly string NotAlongside = Translations.Mark("The other track does not run beside this stretch.");
        public static readonly string TooClose = Translations.Mark("The tracks are too close for an island.");
        public static readonly string MixedKinds = Translations.Mark("The two tracks are of different kinds: an island serves one kind for now.");
    }
}
