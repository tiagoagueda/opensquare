using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What a platform check needs to know about the track it is drawn beside (#1387), Unity-free: the segment's curve and
    /// cross-section, and its two ends: whether each is a junction (three or more arms: a turnout, a diamond, a junction,
    /// A7) and how far a platform keeps off it there, and whether the track stops there (a buffer stop: a terminus, A7's
    /// parking grade). <c>Simulation.Stations.StationQueries.Track</c> builds one from a built segment.
    /// </summary>
    public sealed class PlatformTrack
    {
        public Bezier3 Curve;
        public CrossSection Section;

        /// <summary>A turnout, diamond or junction at the segment's start or end: a platform keeps <see cref="StartClear"/> / <see cref="EndClear"/> off it.</summary>
        public bool StartJunction, EndJunction;

        /// <summary>Metres from each end a platform must keep clear of when that end is a junction (the switch there).</summary>
        public float StartClear, EndClear;

        /// <summary>The track stops at that end (nothing else joins it).</summary>
        public bool StartDeadEnd, EndDeadEnd;

        ArcLength m_Arc;

        /// <summary>Metres along the curve ↔ t, built once.</summary>
        public ArcLength Arc => m_Arc ??= new ArcLength(Curve);

        public float Length => Arc.Length;

        // ---- a guideway that is not road-network track (#1400) -------------------------------------------------

        /// <summary>
        /// A beam rather than track of the road network (#1400: a monorail station's stretch of beam, <see cref="MonorailPlatforms"/>):
        /// no cross-section; its kind, its edge offset (from <see cref="Curve"/> to either side's platform edge) and its speed are these.
        /// </summary>
        public bool Beam;
        public PlatformKind BeamKind;
        public float BeamEdgeOffset;
        public float BeamSpeedKmh;

        /// <summary>The track's speed limit, km/h (A8: the width is judged at the track's limit).</summary>
        public float SpeedKmh => Beam ? BeamSpeedKmh : Section == null ? 0f : Section.SpeedLimit * 3.6f;

        /// <summary>The platform kind the track gives (A6: a platform takes its track's limits).</summary>
        public PlatformKind Kind => Beam ? BeamKind : KindOf(Section);

        public static PlatformTrack Of(in Bezier3 curve, CrossSection section) => new PlatformTrack { Curve = curve, Section = section };

        /// <summary>
        /// The platform kind of a section's track: a railway's by its kind (light rail, metro, commuter, main line, high
        /// speed, rack, maglev, vacuum tube); tram track of its own is <see cref="PlatformKind.Tram"/>.
        /// </summary>
        public static PlatformKind KindOf(CrossSection section)
        {
            if (section != null && section.Network == TrackNetwork.Tram) return PlatformKind.Tram;
            RailCrossSection rail = RailSections.RailOf(section);
            return rail == null ? PlatformKind.Heavy : PlatformKinds.OfRail(rail.Kind);
        }

        /// <summary>
        /// How far a platform keeps off a junction at the end of track of this section, m: the switch the track tool lays
        /// for its line (#1147: by kind and speed; a tram's R50), from the node along the track.
        /// </summary>
        public static float SwitchClear(CrossSection section)
        {
            if (section == null) return 0f;
            if (section.Network == TrackNetwork.Tram) return RailSwitches.Of(RailSwitches.ForLine(RailKind.LightRail, section.SpeedLimit, tram: true))?.Length ?? 0f;
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail == null) return 0f;
            return RailSwitches.Of(RailSwitches.ForLine(rail.Kind, section.SpeedLimit))?.Length ?? 0f;
        }
    }

    /// <summary>What else a platform check takes into account; all off by default.</summary>
    public struct PlatformOptions
    {
        /// <summary>A landmark or imported platform (X1, E4): its limits warn but never refuse; only where it cannot stand at all.</summary>
        public bool Exempt;
        /// <summary>An old station's platform (A4, X18): legacy heights are allowed.</summary>
        public bool Legacy;
        /// <summary>Screen doors on its edge (B5): the screen-door radius and clear width apply.</summary>
        public bool ScreenDoors;
        /// <summary>The longest car that will call, m (0 when unknown): brings in a kind's short-car radius (Japan).</summary>
        public float LongestCarMetres;
        /// <summary>Freight passes too: the mixed-traffic danger zone.</summary>
        public bool MixedTraffic;
        /// <summary>The platform's height above the rails, mm; 0 for the kind's default (not checked).</summary>
        public int HeightMm;
        /// <summary>The width at the platform's ends, m (the taper); 0 for no taper.</summary>
        public float EndWidth;
        /// <summary>Lines may end here although the track runs on: the parking grade warns (A7).</summary>
        public bool Terminus;
        /// <summary>The platform stands in a street (a kind that follows the street's grade).</summary>
        public bool OnStreet;
        /// <summary>
        /// One face of an island platform (#1397): track on both sides. The width given is the face's half of the island,
        /// from its edge to the island's middle; the island's widths judge twice that (A9, the kind's island table or two
        /// danger zones), and the taper's end width likewise.
        /// </summary>
        public bool Island;
    }

    /// <summary>Which limit a judgement is about. Append only: the tool shows a picture per check.</summary>
    public enum PlatformCheck : byte
    {
        /// <summary>No track on that side, or track in a street (the street stop tool's, C5).</summary>
        Track,
        /// <summary>Runs off the segment, or shorter than <see cref="PlatformPlan.MinLength"/>.</summary>
        Span,
        /// <summary>Over or too near a turnout, diamond or junction (A7).</summary>
        Junction,
        Radius,
        Grade,
        /// <summary>Steeper than trains may stand at where a line ends (A7): a warning while drawing.</summary>
        ParkingGrade,
        Width,
        EndWidth,
        /// <summary>The platform's back would fold inside a bend tighter than its width.</summary>
        Fold,
        Height,
        /// <summary>Too close to the edge for an obstacle of its class (A10).</summary>
        ClearWidth,
        /// <summary>What carries it cannot be built there (#1398, A12): a bridge deck that does not widen, a tunnel too shallow, a cutting too deep.</summary>
        Structure,
        /// <summary>Near dangerous goods (#1728).</summary>
        Danger,
    }

    /// <summary>One check's judgement over a stretch of the platform, metres along its segment (the whole platform for most).</summary>
    public readonly struct PlatformJudgement
    {
        public readonly PlatformCheck Check;
        public readonly Judgement Judgement;
        public readonly float From;
        public readonly float To;

        public PlatformJudgement(PlatformCheck check, Judgement judgement, float from, float to)
        {
            Check = check;
            Judgement = judgement;
            From = from;
            To = to;
        }

        public override string ToString() => $"{Check} {From:0.#}–{To:0.#} m: {Judgement}";
    }

    /// <summary>
    /// A platform drawn, or to be drawn, beside a segment of track (#1387, plan P1): the stretch, its geometry and every
    /// limit judged (R1 <see cref="Judgement"/>s). One entry point, <see cref="Check(PlatformTrack, float, float, int, float, PlatformKind, float, in PlatformOptions, PlatformRules)"/>,
    /// is what the platform tool's preview, its command, the line tool (a line of another kind, A6) and the presets
    /// all call, so the preview never promises what the build refuses. The platform's ends are metres along the
    /// segment from its start (<see cref="ArcLength"/>); its side +1 right, −1 left looking from start to end.
    /// </summary>
    public sealed class PlatformPlan
    {
        /// <summary>The shortest platform, m.</summary>
        public const float MinLength = 10f;

        public float From, To;
        public int Side;
        public float Width, EndWidth;
        public int HeightMm;
        public PlatformKind Kind;
        public float SpeedKmh;
        public bool Exempt;

        /// <summary>The ends' curve parameters on the segment.</summary>
        public float T0, T1;

        /// <summary>Metres from the segment's centre line to the platform edge, towards <see cref="Side"/>.</summary>
        public float EdgeOffset;

        /// <summary>Tightest radius along the platform, m (+∞ straight), and steepest grade (a fraction).</summary>
        public float MinRadius = float.PositiveInfinity, Grade;

        /// <summary>The edge beside the track and the back at the full width, as exact parallels; null where one folds.</summary>
        public List<PlanarCubic> Edge, Back;

        /// <summary>The edge and back sampled every 2 m or so at the platform's top, and the outline on the ground (closed, edge forward then back).</summary>
        public readonly List<float3> EdgePoints = new List<float3>();
        public readonly List<float3> BackPoints = new List<float3>();
        public readonly List<float2> Outline = new List<float2>();

        /// <summary>Every check that warned or refused, by stretch; Ok checks are left out.</summary>
        public readonly List<PlatformJudgement> Judgements = new List<PlatformJudgement>();

        public float Length => To - From;

        /// <summary>The worst judgement of all (Ok when none warned).</summary>
        public Judgement Worst
        {
            get
            {
                Judgement worst = Judgement.Ok;
                foreach (PlatformJudgement j in Judgements) worst = Judgement.Worst(worst, j.Judgement);
                return worst;
            }
        }

        /// <summary>The first refusal that stops it being built (an exempt platform's limits do not), or null.</summary>
        public PlatformJudgement? Refusal
        {
            get
            {
                foreach (PlatformJudgement j in Judgements)
                {
                    if (j.Judgement.IsRefused && (!Exempt || !Waivable(j.Check))) return j;
                }

                return null;
            }
        }

        /// <summary>Whether it may be built: nothing refused (for an exempt platform, nothing but where it cannot stand at all).</summary>
        public bool Allowed => Refusal == null;

        /// <summary>The reason to show for the refusal, or the worst warning, translated by the caller; empty when Ok.</summary>
        public string Reason => Refusal?.Judgement.Reason ?? Worst.Reason;

        /// <summary>The judgements over the stretch round <paramref name="along"/> (the cursor's), worst first is not promised.</summary>
        public IEnumerable<PlatformJudgement> At(float along)
        {
            foreach (PlatformJudgement j in Judgements)
            {
                if (along >= j.From - 1e-3f && along <= j.To + 1e-3f) yield return j;
            }
        }

        /// <summary>Limits an exempt platform (landmark, import) may break; it can never stand off its track or fold.</summary>
        public static bool Waivable(PlatformCheck check) => check != PlatformCheck.Track && check != PlatformCheck.Fold && check != PlatformCheck.Span;

        // ---- the check -------------------------------------------------------------------------------------

        /// <summary>The track's own kind and speed limit.</summary>
        public static PlatformPlan Check(PlatformTrack track, float from, float to, int side, float width, in PlatformOptions options = default, PlatformRules rules = null) =>
            Check(track, from, to, side, width, track.Kind, track.SpeedKmh, options, rules);

        /// <summary>
        /// Judges a platform from <paramref name="from"/> to <paramref name="to"/> metres along <paramref name="track"/>
        /// (either order), on <paramref name="side"/>, <paramref name="width"/> metres wide from its edge, as a platform of
        /// <paramref name="kind"/> beside track used at <paramref name="speedKmh"/> (A8: the track's speed limit), under
        /// <paramref name="rules"/> (the game's when null).
        /// </summary>
        public static PlatformPlan Check(PlatformTrack track, float from, float to, int side, float width, PlatformKind kind, float speedKmh,
            in PlatformOptions options = default, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            var plan = new PlatformPlan
            {
                From = math.min(from, to),
                To = math.max(from, to),
                Side = side < 0 ? -1 : 1,
                Width = width,
                EndWidth = options.EndWidth > 0f ? math.min(options.EndWidth, width) : 0f,
                HeightMm = options.HeightMm,
                Kind = kind,
                SpeedKmh = speedKmh,
                Exempt = options.Exempt,
            };

            // Track of its own beside it (C5: track in a street takes a street stop); a monorail's beam has no section (#1400).
            CrossSection section = track?.Section;
            if (track != null && track.Beam)
            {
                plan.EdgeOffset = track.BeamEdgeOffset;
            }
            else if (section == null || section.Network == TrackNetwork.Road)
            {
                bool street = section != null && HasTrack(section);
                plan.Add(PlatformCheck.Track, new Judgement(LimitVerdict.Refuse, street ? TrackInStreet : NoTrack, 0f, 0f), plan.From, plan.To);
                return plan;
            }
            else
            {
                plan.EdgeOffset = PlatformGeometry.EdgeOffset(section, plan.Side);
            }

            if (float.IsNaN(plan.EdgeOffset))
            {
                plan.Add(PlatformCheck.Track, new Judgement(LimitVerdict.Refuse, NoTrack, 0f, 0f), plan.From, plan.To);
                return plan;
            }

            float length = track.Length;
            if (plan.From < -0.01f || plan.To > length + 0.01f)
            {
                plan.Add(PlatformCheck.Span, new Judgement(LimitVerdict.Refuse, OffTrack, plan.To, length), plan.From, plan.To);
                plan.From = math.clamp(plan.From, 0f, length);
                plan.To = math.clamp(plan.To, 0f, length);
            }

            if (plan.Length < MinLength)
            {
                plan.Add(PlatformCheck.Span, Limit.AtLeast(MinLength, MinLength).Judge(plan.Length, string.Empty, TooShort), plan.From, plan.To);
                if (plan.Length <= 0.01f) return plan;
            }

            ArcLength arc = track.Arc;
            plan.T0 = arc.TAt(plan.From);
            plan.T1 = arc.TAt(plan.To);
            Bezier3 curve = track.Curve;
            PlatformKindRules k = rules.Kind(kind);

            // A7: never over a turnout, a diamond or a junction.
            if (track.StartJunction && plan.From < track.StartClear)
            {
                plan.Add(PlatformCheck.Junction, new Judgement(LimitVerdict.Refuse, OverJunction, plan.From, track.StartClear), plan.From, math.min(plan.To, track.StartClear));
            }

            if (track.EndJunction && plan.To > length - track.EndClear)
            {
                plan.Add(PlatformCheck.Junction, new Judgement(LimitVerdict.Refuse, OverJunction, length - plan.To, track.EndClear), math.max(plan.From, length - track.EndClear), plan.To);
            }

            // The edge and the back as exact parallels: the back folds inside a bend tighter than the platform is wide.
            float s = plan.Side;
            plan.Edge = PlatformGeometry.Parallel(curve, plan.T0, plan.T1, s * plan.EdgeOffset);
            plan.Back = PlatformGeometry.Parallel(curve, plan.T0, plan.T1, s * (plan.EdgeOffset + width));
            if (plan.Edge == null || plan.Back == null)
            {
                plan.Add(PlatformCheck.Fold, new Judgement(LimitVerdict.Refuse, Folds, width, 0f), plan.From, plan.To);
            }

            PlatformGeometry.Lines(curve, arc, plan.From, plan.To, plan.Side, plan.EdgeOffset, width, plan.EndWidth,
                math.max(0, plan.HeightMm) / 1000f, plan.EdgePoints, plan.BackPoints, plan.Outline);

            // Radius and grade, stretch by stretch, so the tool can colour the stretch under the cursor.
            Limit radius = k.RadiusLimit(options.LongestCarMetres, options.ScreenDoors);
            Limit grade = k.GradeLimit(options.OnStreet);
            bool parking = options.Terminus || track.StartDeadEnd || track.EndDeadEnd;
            Limit parked = k.ParkingGradeLimit(drawing: true);
            int pieces = math.max(1, (int)math.ceil(plan.Length / StretchLength));
            for (int i = 0; i < pieces; i++)
            {
                float a = math.lerp(plan.From, plan.To, i / (float)pieces), b = math.lerp(plan.From, plan.To, (i + 1) / (float)pieces);
                float ta = arc.TAt(a), tb = arc.TAt(b);
                float r = tb > ta ? RailSections.MinRadius(curve.Sub(ta, tb), 8) : float.PositiveInfinity;
                float g = GradeBetween(curve, ta, tb);
                plan.MinRadius = math.min(plan.MinRadius, r);
                plan.Grade = math.max(plan.Grade, g);
                plan.AddStretch(PlatformCheck.Radius, radius.Judge(r, TighterThanPreferred, TooTight), a, b);
                plan.AddStretch(PlatformCheck.Grade, grade.Judge(g, SteeperThanPreferred, TooSteep), a, b);
                if (parking) plan.AddStretch(PlatformCheck.ParkingGrade, parked.Judge(g, TooSteepToPark, TooSteepToPark), a, b);
            }

            // The width at the track's speed (A8, A9), the ends' taper, and the height (A5). An island's face is half the
            // island: the island's widths judge the whole (#1397).
            bool island = options.Island;
            float judged = island ? 2f * width : width;
            plan.Add(PlatformCheck.Width, rules.WidthLimit(kind, island, speedKmh, options.MixedTraffic).Judge(judged, NarrowerThanPreferred, TooNarrow), plan.From, plan.To);
            if (plan.EndWidth > 0f && plan.EndWidth < width)
            {
                float least = rules.EndWidth(kind, island, speedKmh, options.MixedTraffic);
                plan.Add(PlatformCheck.EndWidth, Limit.AtLeast(least, least).Judge(island ? 2f * plan.EndWidth : plan.EndWidth, string.Empty, EndsTooNarrow), plan.From, plan.To);
            }

            if (plan.HeightMm > 0 && !k.AllowsHeight(plan.HeightMm, options.Legacy))
            {
                plan.Add(PlatformCheck.Height, new Judgement(LimitVerdict.Refuse, HeightNotUsed, plan.HeightMm, k.HeightsMm.Length > 0 ? k.HeightsMm[0] : 0), plan.From, plan.To);
            }

            return plan;
        }

        /// <summary>The width check alone, at another speed (A8: a line's or a track's limit raised): Ok, warn or refuse.</summary>
        public static Judgement WidthAtSpeed(PlatformKind kind, float width, float speedKmh, bool mixedTraffic = false, PlatformRules rules = null) =>
            WidthAtSpeed(kind, width, speedKmh, mixedTraffic, island: false, rules);

        /// <summary>As above, for one face of an island (#1397): <paramref name="width"/> is the face's half, the island's widths judge twice it.</summary>
        public static Judgement WidthAtSpeed(PlatformKind kind, float width, float speedKmh, bool mixedTraffic, bool island, PlatformRules rules = null) =>
            (rules ?? PlatformRules.Current).WidthLimit(kind, island, speedKmh, mixedTraffic).Judge(island ? 2f * width : width, NarrowerThanPreferred, TooNarrow);

        /// <summary>Platforms are judged for radius and grade in stretches of about this length, m.</summary>
        public const float StretchLength = 5f;

        /// <summary>The steepest grade between neighbouring points every 4 m of the track between two t (as <c>RoadGrading.SteepestGrade</c> on the curve's own profile).</summary>
        public static float GradeBetween(in Bezier3 curve, float t0, float t1)
        {
            if (t1 <= t0) return 0f;
            Bezier3 sub = curve.Sub(t0, t1);
            int n = math.max(2, (int)math.ceil(sub.Length() / 4f)) + 1;
            float steepest = 0f;
            float3 previous = sub.Position(0f);
            for (int i = 1; i < n; i++)
            {
                float3 p = sub.Position(i / (float)(n - 1));
                float run = math.distance(p.xz, previous.xz);
                if (run > 1e-3f) steepest = math.max(steepest, math.abs(p.y - previous.y) / run);
                previous = p;
            }

            return steepest;
        }

        static bool HasTrack(CrossSection section)
        {
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail || lane.Type == LaneType.LightRail) return true;
            }

            return false;
        }

        void Add(PlatformCheck check, Judgement judgement, float from, float to)
        {
            if (!judgement.IsOk) Judgements.Add(new PlatformJudgement(check, judgement, from, to));
        }

        /// <summary>Adds a stretch's judgement, running the previous one on when it says the same.</summary>
        void AddStretch(PlatformCheck check, Judgement judgement, float from, float to)
        {
            if (judgement.IsOk) return;
            for (int i = Judgements.Count - 1; i >= 0; i--)
            {
                PlatformJudgement last = Judgements[i];
                if (last.Check != check) continue;
                if (last.Judgement.Verdict == judgement.Verdict && math.abs(last.To - from) < 1e-3f)
                {
                    Judgement worse = Worse(last.Judgement, judgement, check == PlatformCheck.Radius);
                    Judgements[i] = new PlatformJudgement(check, worse, last.From, to);
                    return;
                }

                break;
            }

            Judgements.Add(new PlatformJudgement(check, judgement, from, to));
        }

        /// <summary>Of two judgements of one verdict, the one further past its bound (the smaller radius, the steeper grade).</summary>
        static Judgement Worse(Judgement a, Judgement b, bool smallerIsWorse) => smallerIsWorse ? (b.Value < a.Value ? b : a) : (b.Value > a.Value ? b : a);

        // ---- reasons (English, marked for translation; shown with Translations.T) -------------------------------

        public static readonly string NoTrack = Translations.Mark("A platform needs track beside it.");
        public static readonly string TrackInStreet = Translations.Mark("Track in a street gets a street stop: use the street stop tool.");
        public static readonly string OffTrack = Translations.Mark("The platform runs off the end of the track.");
        public static readonly string TooShort = Translations.Mark("Too short for a platform.");
        public static readonly string OverJunction = Translations.Mark("Platforms cannot stand over a switch, a crossing or a junction.");
        public static readonly string Folds = Translations.Mark("Too tight a bend for a platform this wide.");
        public static readonly string TighterThanPreferred = Translations.Mark("A tighter curve than platforms should have: trains stand away from the edge.");
        public static readonly string TooTight = Translations.Mark("Too tight a curve for a platform.");
        public static readonly string SteeperThanPreferred = Translations.Mark("Steeper than platforms should be.");
        public static readonly string TooSteep = Translations.Mark("Too steep for a platform.");
        public static readonly string TooSteepToPark = Translations.Mark("Too steep for trains to stand: no line may end here.");
        public static readonly string NarrowerThanPreferred = Translations.Mark("Narrower than platforms should be.");
        public static readonly string TooNarrow = Translations.Mark("Too narrow for trains passing at this speed.");
        public static readonly string EndsTooNarrow = Translations.Mark("The platform's ends are too narrow.");
        public static readonly string HeightNotUsed = Translations.Mark("Platforms of this kind are not built at this height here.");
    }

    /// <summary>Checks of what stands on a platform (#1387): the clear width beside an obstacle (A10) and the width along a taper.</summary>
    public static class PlatformChecks
    {
        /// <summary>
        /// Whether an obstacle of <paramref name="obstacle"/>'s class may stand <paramref name="fromEdge"/> metres from the
        /// platform edge (its near side): refused nearer than the region's clear width (A10, decided 22 Dec 2026: EU 1.2 m
        /// beside large and 0.8 m beside small obstacles measured from the danger zone; UK 2 m and 2 m; elsewhere the
        /// kind's table), beside screen doors the screen-door clear width.
        /// </summary>
        public static Judgement ClearBeside(PlatformKind kind, ObstacleClass obstacle, float fromEdge, float speedKmh,
            bool mixedTraffic = false, bool screenDoors = false, PlatformRules rules = null)
        {
            if (obstacle == ObstacleClass.None) return Judgement.Ok;
            float clear = (rules ?? PlatformRules.Current).ClearWidth(kind, obstacle, speedKmh, mixedTraffic, screenDoors);
            return Limit.AtLeast(clear, clear).Judge(fromEdge, string.Empty, TooCloseToEdge);
        }

        /// <summary>
        /// Whether an obstacle <paramref name="obstacleWidth"/> wide may stand across a platform <paramref name="platformWidth"/>
        /// wide <paramref name="fromEdge"/> metres from its edge: room to its edge side (A10) and the platform wide enough to hold it.
        /// </summary>
        public static Judgement Fits(PlatformKind kind, ObstacleClass obstacle, float platformWidth, float fromEdge, float obstacleWidth,
            float speedKmh, bool mixedTraffic = false, bool screenDoors = false, PlatformRules rules = null)
        {
            Judgement clear = ClearBeside(kind, obstacle, fromEdge, speedKmh, mixedTraffic, screenDoors, rules);
            if (fromEdge + obstacleWidth > platformWidth + 1e-3f)
            {
                return Judgement.Worst(clear, new Judgement(LimitVerdict.Refuse, OffPlatform, fromEdge + obstacleWidth, platformWidth));
            }

            return clear;
        }

        public static readonly string TooCloseToEdge = Translations.Mark("Too close to the platform edge: people need room to pass.");
        public static readonly string OffPlatform = Translations.Mark("Does not fit on the platform.");
    }
}
