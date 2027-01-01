using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>Which rule a part's judgement is about (#1390). Append only: the tool shows a picture per check.</summary>
    public enum PartCheck : byte
    {
        /// <summary>A part the player cannot place, or not on this kind of platform.</summary>
        Kind,
        /// <summary>Runs off the platform's stretch or its width.</summary>
        Platform,
        /// <summary>Too close to the platform edge (A10: the clear width beside an obstacle).</summary>
        ClearWidth,
        /// <summary>Something stands there already.</summary>
        Overlap,
        /// <summary>The platform's level does not allow it (a ramp at the end of a raised or sunk platform).</summary>
        Level,
        /// <summary>A people's level crossing over this track (B8).</summary>
        FootCrossing,
        /// <summary>The crossing's warning time (B8).</summary>
        Warning,
        /// <summary>A vacuum tube line at a platform without an airlock (A17).</summary>
        Airlock,
        /// <summary>Screen doors and the line's doors (P1, P2).</summary>
        ScreenDoors,
        /// <summary>A line's fares and the station's gates or validators (B4).</summary>
        Fares,
        /// <summary>The way from a platform to the street (the station opens only when every underground platform has one).</summary>
        Route,
        /// <summary>Two separate ways out of an underground platform (B3).</summary>
        Escape,
        /// <summary>The box under the street: the track too shallow or too deep for it.</summary>
        Depth,
    }

    /// <summary>One check's judgement of a part.</summary>
    public readonly struct PartJudgement
    {
        public readonly PartCheck Check;
        public readonly Judgement Judgement;

        public PartJudgement(PartCheck check, Judgement judgement)
        {
            Check = check;
            Judgement = judgement;
        }

        public override string ToString() => $"{Check}: {Judgement}";
    }

    /// <summary>
    /// What a part check knows of the platform a part goes on (#1390): its kind, stretch (metres along its segment),
    /// width, height, the speed trains pass it at (A8), whether freight passes, whether it has screen doors, and its level.
    /// </summary>
    public struct PartPlatform
    {
        public PlatformKind Kind;
        public float From, To;
        public float Width;
        public int HeightMm;
        public float SpeedKmh;
        public bool MixedTraffic;
        public bool ScreenDoors;
        public StationLevel Level;
        /// <summary>A landmark or imported platform (X1): its limits warn but never refuse.</summary>
        public bool Exempt;
        /// <summary>
        /// An island (#1397): <see cref="Width"/> is the whole island, edge to edge, and a part keeps clear of both edges
        /// (<see cref="PartSpot.FromEdge"/> from the face it stands on).
        /// </summary>
        public bool Island;

        public float Length => To - From;
    }

    /// <summary>
    /// A part on a platform (#1390): its kind, its stretch along the platform (metres along the platform's segment, as the
    /// platform's own ends), how far its near side stands from the platform edge and how wide it is across, and its rise.
    /// </summary>
    public struct PartSpot
    {
        public StationPartKind Kind;
        public float From, To;
        public float FromEdge;
        public float Width;
        public float Rise;

        public float Length => To - From;

        public override string ToString() => $"{Kind} {From:0.#}–{To:0.#} m, {FromEdge:0.##} m from the edge, {Width:0.##} m wide";
    }

    /// <summary>A part judged where it would go, and what it would cost (#1390): the one answer the tool's preview and the command share.</summary>
    public sealed class PartPlan
    {
        public PartSpot Spot;
        public long Cents;

        /// <summary>A people's crossing: the warning its lights and sound give before a train, s (B8: the least it may give).</summary>
        public float WarningSeconds;

        /// <summary>Exempt (a landmark's platform): its limits warn but never refuse.</summary>
        public bool Exempt;

        /// <summary>Every check that warned or refused.</summary>
        public readonly List<PartJudgement> Judgements = new List<PartJudgement>();

        public Judgement Worst
        {
            get
            {
                Judgement worst = Judgement.Ok;
                foreach (PartJudgement j in Judgements) worst = Judgement.Worst(worst, j.Judgement);
                return worst;
            }
        }

        /// <summary>The first refusal, or null (an exempt platform's limits do not refuse; what cannot stand at all does).</summary>
        public PartJudgement? Refusal
        {
            get
            {
                foreach (PartJudgement j in Judgements)
                {
                    if (j.Judgement.IsRefused && (!Exempt || !Waivable(j.Check))) return j;
                }

                return null;
            }
        }

        public bool Allowed => Refusal == null;

        /// <summary>The refusal's reason, else the worst warning's (English, translate to show); empty when Ok.</summary>
        public string Reason => Refusal?.Judgement.Reason ?? Worst.Reason;

        /// <summary>The limits of a landmark's platform that only warn; a part never stands off its platform or on another.</summary>
        public static bool Waivable(PartCheck check) => check == PartCheck.ClearWidth || check == PartCheck.Warning;

        public void Add(PartCheck check, Judgement judgement)
        {
            if (!judgement.IsOk) Judgements.Add(new PartJudgement(check, judgement));
        }

        public void Refuse(PartCheck check, string reason, float value = 0f, float bound = 0f) =>
            Judgements.Add(new PartJudgement(check, new Judgement(LimitVerdict.Refuse, reason, value, bound)));
    }

    /// <summary>
    /// The rules of station parts (#1390, #1362 decisions and gap review 36344), Unity-free: what each kind is, its size
    /// from its rise, and every check as R1 <see cref="Judgement"/>s. The parts mode's preview and the
    /// <c>PlacePartCommand</c> both judge with these, so the preview never promises what the build refuses.
    /// <list type="bullet">
    /// <item>A stair, escalator, lift, ramp, column or bench that leaves less than the clear width beside it to the
    /// edge is refused, never widened for the player (A10; EU 1.2 m and 0.8 m from the danger zone, UK 2 m and 2 m).</item>
    /// <item>A stair or escalator is as long as its rise needs, with 2.5 m free at each end; to a footbridge the rise
    /// comes from the tallest clearance it crosses (catenary included, B7), to an underpass from its headroom.</item>
    /// <item>A platform's end gets a ramp only where it is reached at track level; otherwise a barrier closes it.</item>
    /// <item>A people's level crossing has lights and an audible warning, is refused on kinds that forbid it, on
    /// third-rail track and above 160 km/h (B8), and warns at least 20 s, never less than the walk across + 2 s.</item>
    /// <item>A vacuum tube line calls only at platforms with an airlock (A17); screen doors take the first line's door
    /// layout and refuse lines whose doors do not line up (P1, P2); a line's fares need gates or validators (B4).</item>
    /// </list>
    /// </summary>
    public static class StationPartChecks
    {
        /// <summary>The width of a ramp, a mini-high section's depth and an airlock's, and screen doors' depth from the edge, m.</summary>
        public const float RampWidth = 2f, AirlockLength = 6f, AirlockDepth = 3f, ScreenDoorDepth = 0.3f;

        /// <summary>A staff point's footprint when the cost table gives none, m.</summary>
        public const float StaffPointSize = 2f;

        /// <summary>Canopy columns stand in a line this far in from the platform's back when the player gives no line, m.</summary>
        public const float CanopyColumnsFromBack = 1f;

        /// <summary>Screen doors open this much wider than the first line's doors, mm (estimate): a line whose doors are wider does not line up.</summary>
        public const int ScreenDoorOpeningMarginMm = 300;

        // ---- what each kind is ----------------------------------------------------------------------------

        /// <summary>
        /// Whether the player places it with the parts mode: every placed kind but the box and the cavern, which come with
        /// a platform on tunnel track (the box) or in phase 3 (I2: the cavern). Pre-modelled units come with presets.
        /// </summary>
        public static bool IsPlaceable(StationPartKind kind) =>
            StationPartKinds.IsKnown(kind) && !StationPartKinds.IsUnit(kind) && kind != StationPartKind.StationBox && kind != StationPartKind.Cavern;

        /// <summary>The kinds the player places, in catalog order (access, ways across, halls, furniture, edge, fares, plant).</summary>
        public static readonly StationPartKind[] Placeable =
        {
            StationPartKind.Stairs, StationPartKind.Escalator, StationPartKind.Lift, StationPartKind.Ramp,
            StationPartKind.Footbridge, StationPartKind.Underpass, StationPartKind.FootCrossing,
            StationPartKind.Concourse, StationPartKind.ConcourseOverTracks, StationPartKind.Building,
            StationPartKind.StreetEntrance, StationPartKind.StreetEntranceStairs,
            StationPartKind.Canopy, StationPartKind.Bench,
            StationPartKind.EndBarrier, StationPartKind.EndRamp, StationPartKind.MiniHigh, StationPartKind.Airlock,
            StationPartKind.ScreenDoorsHalf, StationPartKind.ScreenDoorsFull,
            StationPartKind.TicketGate, StationPartKind.Validator, StationPartKind.TicketMachine, StationPartKind.StaffPoint,
            StationPartKind.ControlRoom, StationPartKind.VacuumPlant,
        };

        /// <summary>A part that stands on a platform (and is judged with <see cref="CheckOnPlatform"/>).</summary>
        public static bool StandsOnPlatform(StationPartKind kind) => kind switch
        {
            StationPartKind.Stairs or StationPartKind.Escalator or StationPartKind.Lift or StationPartKind.Ramp => true,
            StationPartKind.Canopy or StationPartKind.Bench or StationPartKind.MiniHigh or StationPartKind.Airlock => true,
            StationPartKind.ScreenDoorsHalf or StationPartKind.ScreenDoorsFull => true,
            StationPartKind.TicketGate or StationPartKind.Validator or StationPartKind.TicketMachine or StationPartKind.StaffPoint => true,
            StationPartKind.EndBarrier or StationPartKind.EndRamp => true,
            _ => false,
        };

        /// <summary>A part that closes a platform's end: a barrier, or a ramp down to the ground.</summary>
        public static bool AtPlatformEnd(StationPartKind kind) => kind == StationPartKind.EndBarrier || kind == StationPartKind.EndRamp;

        /// <summary>A part standing on the platform edge itself, not in the walkway behind it.</summary>
        public static bool OnEdge(StationPartKind kind) =>
            kind == StationPartKind.MiniHigh || kind == StationPartKind.Airlock || kind == StationPartKind.ScreenDoorsHalf || kind == StationPartKind.ScreenDoorsFull;

        public static bool IsScreenDoors(StationPartKind kind) => kind == StationPartKind.ScreenDoorsHalf || kind == StationPartKind.ScreenDoorsFull;

        /// <summary>A way up or down from a platform: stairs, an escalator, a lift or a ramp.</summary>
        public static bool IsVertical(StationPartKind kind) =>
            kind == StationPartKind.Stairs || kind == StationPartKind.Escalator || kind == StationPartKind.Lift || kind == StationPartKind.Ramp;

        /// <summary>A way between platforms over, under or across the tracks (B7, B8).</summary>
        public static bool IsCrossing(StationPartKind kind) =>
            kind == StationPartKind.Footbridge || kind == StationPartKind.Underpass || kind == StationPartKind.FootCrossing;

        /// <summary>A hall people walk through, which many ways may share: a concourse, the main building, a preset's hall.</summary>
        public static bool IsHall(StationPartKind kind) =>
            kind == StationPartKind.Concourse || kind == StationPartKind.ConcourseOverTracks || kind == StationPartKind.Building || kind == StationPartKind.UnitConcourseHall;

        /// <summary>A part that opens onto the street: the main building, a street entrance, a stair head from the pavement.</summary>
        public static bool ReachesStreet(StationPartKind kind) =>
            kind == StationPartKind.Building || kind == StationPartKind.StreetEntrance || kind == StationPartKind.StreetEntranceStairs || kind == StationPartKind.UnitEntrance;

        /// <summary>As <see cref="ReachesStreet(StationPartKind)"/>, for a part at <paramref name="level"/>: a preset's hall (#1513) or station building (its facade, #1605) standing at the street's level (0) has its doors on the street too, as in the walk graph.</summary>
        public static bool ReachesStreet(StationPartKind kind, int level) =>
            ReachesStreet(kind) || ((kind == StationPartKind.UnitConcourseHall || kind == StationPartKind.UnitFacade) && level == 0);

        /// <summary>
        /// Whether people walk straight from a part of <paramref name="kind"/> onto a platform it links, at
        /// <paramref name="platform"/>'s level: a station building (a preset's facade) only onto one on the ground, for it
        /// has no stairs of its own to a platform in a tunnel or up on a viaduct (#1605). Any other part does.
        /// </summary>
        public static bool OpensOnto(StationPartKind kind, StationLevel platform) => kind != StationPartKind.UnitFacade || platform == StationLevel.Surface;

        /// <summary>A part a wheelchair passes: not stairs, an escalator or a stair head (B2: lifts and ramps are the step-free routes).</summary>
        public static bool IsStepFree(StationPartKind kind) =>
            kind != StationPartKind.Stairs && kind != StationPartKind.Escalator && kind != StationPartKind.StreetEntranceStairs;

        /// <summary>A part people may escape by in a fire (B3): every way but a lift.</summary>
        public static bool IsEscapeWay(StationPartKind kind) => kind != StationPartKind.Lift;

        // ---- sizes -------------------------------------------------------------------------------------------

        /// <summary>
        /// A part's footprint, m: along (its yaw; along the platform for a part on one) and across. Stairs and escalators
        /// from their rise with the free length at each end (2.5 m), a ramp at the access gradient with landings, a lift
        /// its car and a free length at each end, the rest from the cost table, else a default. Parts laid along a stretch
        /// (canopies, screen doors) take their length from the stretch: 0 here.
        /// </summary>
        public static (float length, float width) Footprint(StationPartKind kind, float rise, PlatformRules rules = null, StationPartCosts costs = null)
        {
            rules ??= PlatformRules.Current;
            costs ??= StationPartCosts.Current;
            PartCost cost = StationPartKinds.CostKey(kind) is string key && costs.Has(key) ? costs.Part(key) : null;
            float w = cost != null && cost.Width > 0f ? cost.Width : 0f;
            float l = cost != null && cost.Length > 0f ? cost.Length : 0f;
            switch (kind)
            {
                case StationPartKind.Stairs: return (rules.Stairs.Length(rise), w > 0f ? w : 1.9f);
                case StationPartKind.Escalator: return (rules.Stairs.EscalatorLength(rise), w > 0f ? w : 1.6f);
                case StationPartKind.Lift: return ((l > 0f ? l : 2.8f) + 2f * rules.Stairs.EndClear, w > 0f ? w : 1.8f);
                case StationPartKind.Ramp: return (rules.Ramp.Length(rise) + 2f * rules.Ramp.LandingLength, w > 0f ? w : RampWidth);
                case StationPartKind.Airlock: return (AirlockLength, AirlockDepth);
                case StationPartKind.StaffPoint: return (l > 0f ? l : StaffPointSize, w > 0f ? w : StaffPointSize);
                case StationPartKind.TicketGate: return (l > 0f ? l : 2f, w > 0f ? w : 0.9f);
                case StationPartKind.Canopy:
                case StationPartKind.ScreenDoorsHalf:
                case StationPartKind.ScreenDoorsFull:
                    return (0f, kind == StationPartKind.Canopy ? 0f : ScreenDoorDepth);
                default: return (l, w);
            }
        }

        /// <summary>Rise from a platform <paramref name="platformHeightMm"/> above the rails to a footbridge over track needing <paramref name="clearance"/> m (the tallest crossed, catenary included, B7).</summary>
        public static float FootbridgeRise(float clearance, int platformHeightMm, PlatformRules rules = null) =>
            (rules ?? PlatformRules.Current).Stairs.FootbridgeRise(clearance, platformHeightMm / 1000f);

        /// <summary>Drop from a platform to an underpass under its track.</summary>
        public static float UnderpassDrop(int platformHeightMm, PlatformRules rules = null) =>
            (rules ?? PlatformRules.Current).Stairs.UnderpassDrop(platformHeightMm / 1000f);

        /// <summary>The ramp at a platform's end down to the ground: its length at the end gradient (UK 1:8), m.</summary>
        public static float EndRampLength(int platformHeightMm, PlatformRules rules = null) =>
            platformHeightMm <= 0 ? 0f : platformHeightMm / 1000f / Math.Max(0.001f, (rules ?? PlatformRules.Current).Ramp.EndMaxGrade);

        /// <summary>The obstacle a part is on a platform (A10), from its cost table; a part on the edge is none (it is the edge).</summary>
        public static ObstacleClass ObstacleOf(StationPartKind kind, StationPartCosts costs = null) =>
            OnEdge(kind) || AtPlatformEnd(kind) ? ObstacleClass.None : StationPartKinds.Obstacle(kind, costs);

        // ---- checks on a platform ----------------------------------------------------------------------------

        /// <summary>
        /// Judges a part on a platform: it must be one the player places on platforms, lie within the platform's stretch
        /// and width, keep the clear width to the edge beside it (refused, not widened), not stand on another, and keep to
        /// its kind's own rules (airlocks on tube platforms only, room behind a mini-high section or an airlock, a canopy's
        /// columns as small obstacles at <see cref="PartSpot.FromEdge"/>, an end ramp only at track level). A stair's or
        /// escalator's length is the caller's: from <see cref="Footprint"/>. <paramref name="trackLevelAccess"/> says the
        /// platform's end is reached at track level (a crossing over the tracks, or a path at ground level).
        /// </summary>
        public static PartPlan CheckOnPlatform(in PartPlatform platform, PartSpot spot, IReadOnlyList<PartSpot> others = null,
            bool trackLevelAccess = false, PlatformRules rules = null, StationPartCosts costs = null)
        {
            rules ??= PlatformRules.Current;
            costs ??= StationPartCosts.Current;
            if (spot.To < spot.From) (spot.From, spot.To) = (spot.To, spot.From);
            var plan = new PartPlan { Spot = spot, Exempt = platform.Exempt };
            if (!StandsOnPlatform(spot.Kind))
            {
                plan.Refuse(PartCheck.Kind, NotOnPlatform);
                return plan;
            }

            if (spot.Kind == StationPartKind.Airlock && platform.Kind != PlatformKind.VacuumTube)
            {
                plan.Refuse(PartCheck.Kind, AirlocksOnTubesOnly);
            }

            // Along: within the platform's own stretch.
            if (spot.From < platform.From - 0.01f || spot.To > platform.To + 0.01f || spot.Length <= 0.01f && !AtPlatformEnd(spot.Kind))
            {
                plan.Refuse(PartCheck.Platform, PlatformChecks.OffPlatform, spot.To, platform.To);
            }

            float clearLarge = rules.ClearWidth(platform.Kind, ObstacleClass.Large, platform.SpeedKmh, platform.MixedTraffic, platform.ScreenDoors);
            switch (spot.Kind)
            {
                case StationPartKind.EndRamp:
                    if (platform.Level != StationLevel.Surface || !trackLevelAccess) plan.Refuse(PartCheck.Level, EndNotAtTrackLevel);
                    break;
                case StationPartKind.EndBarrier:
                    break;
                case StationPartKind.MiniHigh:
                case StationPartKind.Airlock:
                    // On the edge: people must still pass behind it with the clear width beside a large obstacle.
                    plan.Add(PartCheck.ClearWidth, Limit.AtLeast(clearLarge, clearLarge).Judge(platform.Width - spot.Width, string.Empty, NoRoomBehind));
                    break;
                case StationPartKind.ScreenDoorsHalf:
                case StationPartKind.ScreenDoorsFull:
                    if (platform.Kind == PlatformKind.Bus || platform.Kind == PlatformKind.ArticulatedBus || platform.Kind == PlatformKind.Coach)
                    {
                        plan.Refuse(PartCheck.Kind, NoScreenDoorsHere);
                    }

                    break;
                case StationPartKind.Canopy:
                    // The columns: small obstacles on a line FromEdge from the edge.
                    plan.Add(PartCheck.ClearWidth, PlatformChecks.Fits(platform.Kind, ObstacleClass.Small, platform.Width, spot.FromEdge, 0.3f,
                        platform.SpeedKmh, platform.MixedTraffic, platform.ScreenDoors, rules));
                    break;
                default:
                    ObstacleClass obstacle = ObstacleOf(spot.Kind, costs);
                    Judgement fits = PlatformChecks.Fits(platform.Kind, obstacle, platform.Width, spot.FromEdge, spot.Width,
                        platform.SpeedKmh, platform.MixedTraffic, platform.ScreenDoors, rules);
                    if (platform.Island)
                    {
                        // #1397: trains run past the far edge of an island too.
                        float fromFar = platform.Width - spot.FromEdge - spot.Width;
                        fits = Judgement.Worst(fits, PlatformChecks.Fits(platform.Kind, obstacle, platform.Width, fromFar, spot.Width,
                            platform.SpeedKmh, platform.MixedTraffic, platform.ScreenDoors, rules));
                    }

                    // Off the platform's width is never waived; the clear width only on a landmark's platform.
                    if (fits.IsRefused && fits.Reason == PlatformChecks.OffPlatform) plan.Add(PartCheck.Platform, fits);
                    else plan.Add(PartCheck.ClearWidth, fits);
                    if (spot.FromEdge < -0.01f) plan.Refuse(PartCheck.Platform, PlatformChecks.OffPlatform, spot.FromEdge, 0f);
                    break;
            }

            // Not on another part (a canopy stands over things; screen doors and things behind them do not meet).
            if (others != null && spot.Kind != StationPartKind.Canopy)
            {
                foreach (PartSpot o in others)
                {
                    if (o.Kind == StationPartKind.Canopy) continue;
                    if (Overlaps(spot, o))
                    {
                        plan.Refuse(PartCheck.Overlap, SomethingThere);
                        break;
                    }
                }
            }

            return plan;
        }

        /// <summary>Whether two parts on one platform take the same ground (their stretches and their bands across meet; parts at the same end meet).</summary>
        public static bool Overlaps(in PartSpot a, in PartSpot b)
        {
            if (AtPlatformEnd(a.Kind) || AtPlatformEnd(b.Kind))
            {
                return AtPlatformEnd(a.Kind) && AtPlatformEnd(b.Kind) && Math.Abs(a.From - b.From) < 1f;
            }

            bool along = a.From < b.To - 0.01f && b.From < a.To - 0.01f;
            bool across = a.FromEdge < b.FromEdge + b.Width - 0.01f && b.FromEdge < a.FromEdge + a.Width - 0.01f;
            return along && across;
        }

        /// <summary>
        /// A part standing on one face of an island as the other face sees it (#1546), so the parts of both faces are
        /// checked against each other: <paramref name="from"/> and <paramref name="to"/> are its ends along the other
        /// face's track (in either order: the two tracks may run opposite ways), and its distance from the edge is measured
        /// across the whole island, <paramref name="islandWidth"/> from edge to edge.
        /// </summary>
        public static PartSpot FromOtherFace(PartSpot spot, float from, float to, float islandWidth)
        {
            spot.From = Math.Min(from, to);
            spot.To = Math.Max(from, to);
            spot.FromEdge = islandWidth - spot.FromEdge - spot.Width;
            return spot;
        }

        /// <summary>The part a platform's end gets: a ramp where it is reached at track level on the ground, else a barrier (#1362, decided).</summary>
        public static StationPartKind EndKind(StationLevel level, bool trackLevelAccess) =>
            level == StationLevel.Surface && trackLevelAccess ? StationPartKind.EndRamp : StationPartKind.EndBarrier;

        // ---- people's level crossings (B8) ------------------------------------------------------------------

        /// <summary>
        /// Whether people may cross this track on the level at a station: refused where the kind forbids it, on third-rail
        /// track (B8) and above the region's speed (160 km/h). Every crossing has lights and an audible warning worked by
        /// the signalling (the part includes them: without them it is refused, decided); trams and light rail on their own
        /// track too.
        /// </summary>
        public static Judgement JudgeFootCrossing(PlatformKind kind, float speedKmh, bool thirdRail, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            if (thirdRail) return new Judgement(LimitVerdict.Refuse, NoCrossingOverThirdRail, speedKmh, 0f);
            return rules.JudgeFootCrossing(kind, speedKmh);
        }

        /// <summary>The warning a crossing <paramref name="lengthMetres"/> long gives (B8): at least 20 s, never less than the walk across + 2 s (step-free: at 0.8 m/s).</summary>
        public static float WarningSeconds(float lengthMetres, bool stepFree = false, bool gates = false, PlatformRules rules = null) =>
            (rules ?? PlatformRules.Current).FootCrossing.WarningLimit(lengthMetres, stepFree, gates).Preferred;

        /// <summary>Whether <paramref name="givenSeconds"/> of warning is enough for a crossing <paramref name="lengthMetres"/> long.</summary>
        public static Judgement JudgeWarning(float givenSeconds, float lengthMetres, bool stepFree = false, bool gates = false, PlatformRules rules = null) =>
            (rules ?? PlatformRules.Current).FootCrossing.WarningLimit(lengthMetres, stepFree, gates).Judge(givenSeconds, ShortWarning, TooShortWarning);

        // ---- lines at the platform (for the lines lane) -----------------------------------------------------

        /// <summary>Whether a line of <paramref name="kind"/> may call at a platform with <paramref name="airlocks"/> airlocks (A17: a vacuum tube line needs one).</summary>
        public static Judgement JudgeAirlocks(PlatformKind kind, int airlocks) =>
            kind == PlatformKind.VacuumTube && airlocks <= 0 ? new Judgement(LimitVerdict.Refuse, TubeNeedsAirlock, airlocks, 1f) : Judgement.Ok;

        /// <summary>
        /// Whether a line whose riders pay by <paramref name="mode"/> may call at a station with this equipment (B4): gates
        /// for a closed system, validators for an open one. Unset fares need neither.
        /// </summary>
        public static Judgement JudgeFares(StationFare mode, bool hasGates, bool hasValidators) => mode switch
        {
            StationFare.Gates when !hasGates => new Judgement(LimitVerdict.Refuse, NeedsGates, 0f, 1f),
            StationFare.Validators when !hasValidators => new Judgement(LimitVerdict.Refuse, NeedsValidators, 0f, 1f),
            _ => Judgement.Ok,
        };

        /// <summary>Whether a train's doors line up with screen doors laid out for <paramref name="doors"/> (P2): refused when not; Ok while no line has set them.</summary>
        public static Judgement JudgeScreenDoors(in DoorLayout doors, in DoorLayout train) =>
            !doors.IsSet || doors.Matches(train) ? Judgement.Ok : new Judgement(LimitVerdict.Refuse, DoorsDoNotLineUp, train.DoorsPerCar, doors.DoorsPerCar);

        // ---- reasons (English, marked for translation) -----------------------------------------------------

        public static readonly string NotOnPlatform = Translations.Mark("This part does not stand on a platform.");
        public static readonly string NotPlaceable = Translations.Mark("This part cannot be placed by hand.");
        public static readonly string AirlocksOnTubesOnly = Translations.Mark("Only vacuum tube platforms have airlocks.");
        public static readonly string NoRoomBehind = Translations.Mark("People need room to pass behind it: widen the platform first.");
        public static readonly string NoScreenDoorsHere = Translations.Mark("Bus and coach stops have no screen doors.");
        public static readonly string SomethingThere = Translations.Mark("Something stands there already.");
        public static readonly string EndNotAtTrackLevel = Translations.Mark("Nobody reaches this end at track level: close it with a barrier.");
        public static readonly string NoCrossingOverThirdRail = Translations.Mark("People may not cross third-rail track on the level.");
        public static readonly string ShortWarning = Translations.Mark("A short warning for people crossing.");
        public static readonly string TooShortWarning = Translations.Mark("Too short a warning for people to cross before a train.");
        public static readonly string TubeNeedsAirlock = Translations.Mark("A vacuum tube line calls only at platforms with an airlock.");
        public static readonly string NeedsGates = Translations.Mark("The line's riders pass ticket gates: the station has none.");
        public static readonly string NeedsValidators = Translations.Mark("The line's riders use validators: the station has none.");
        public static readonly string DoorsDoNotLineUp = Translations.Mark("The trains' doors do not line up with the screen doors.");
        public static readonly string NeedsPlatform = Translations.Mark("Place it on a platform.");
        public static readonly string NeedsTwoPlatforms = Translations.Mark("It must reach a platform on each side of the tracks.");
        public static readonly string NotUnderground = Translations.Mark("Only underground stations have street entrances down to them.");
    }

    /// <summary>
    /// Where a train's doors are along it, and how a station's screen doors are laid out (P1, P2; #1390 and #1392 share
    /// it): the platform's first line (the lowest-numbered calling there, Tiago 22 Dec 2026) sets the layout from its
    /// trains' cars and doors; a later line whose trains' doors do not line up is refused. Doors line up when the cars
    /// are as long (within <see cref="CarTolerance"/>), have as many doors a side, and the doors are no wider than the
    /// openings. <see cref="None"/> for a vehicle without cars of its own (road vehicles) or a layout not set yet.
    /// </summary>
    public readonly struct DoorLayout : IEquatable<DoorLayout>
    {
        /// <summary>Cars this much longer or shorter still line up, m (estimate).</summary>
        public const float CarTolerance = 0.5f;

        public readonly float CarMetres;
        public readonly int DoorsPerCar;
        public readonly int DoorWidthMm;

        public DoorLayout(float carMetres, int doorsPerCar, int doorWidthMm)
        {
            CarMetres = Math.Max(0f, carMetres);
            DoorsPerCar = Math.Max(0, doorsPerCar);
            DoorWidthMm = Math.Max(0, doorWidthMm);
        }

        /// <summary>No line has set it yet.</summary>
        public static readonly DoorLayout None = default;

        public bool IsSet => CarMetres > 0f && DoorsPerCar > 0;

        /// <summary>Not set: no cars of its own, or no line yet.</summary>
        public bool IsNone => !IsSet;

        /// <summary>One car's length in tenths of a metre, rounded.</summary>
        public int CarDecimetres => (int)Math.Round(CarMetres * 10f);

        /// <summary>
        /// The layout of a train type (#1392): its car length (to the tenth of a metre, so two cars of one model are the
        /// same), its doorways a car a side (its doors over its cars) and its door width.
        /// </summary>
        public static DoorLayout Of(TransitVehicleType type)
        {
            if (type == null || type.Cars < 1 || type.LengthMetres <= 0f) return None;
            int doors = (int)Math.Round(Math.Max(1, type.Doors) / (float)type.Cars);
            return new DoorLayout((float)Math.Round(type.CarMetres * 10f) / 10f, Math.Max(1, doors), type.Spec?.DoorWidthMm ?? 0);
        }

        /// <summary>The openings' width, mm: the first line's doors and a margin.</summary>
        public int OpeningMm => DoorWidthMm + StationPartChecks.ScreenDoorOpeningMarginMm;

        /// <summary>Whether a train of <paramref name="train"/>'s cars and doors stops with every door at an opening.</summary>
        public bool Matches(in DoorLayout train) =>
            !IsSet || (train.IsSet && train.DoorsPerCar == DoorsPerCar && Math.Abs(train.CarMetres - CarMetres) <= CarTolerance && train.DoorWidthMm <= OpeningMm);

        public bool Equals(DoorLayout other) => CarMetres.Equals(other.CarMetres) && DoorsPerCar == other.DoorsPerCar && DoorWidthMm == other.DoorWidthMm;
        public override bool Equals(object obj) => obj is DoorLayout o && Equals(o);
        public override int GetHashCode() => CarMetres.GetHashCode() ^ (DoorsPerCar * 397) ^ (DoorWidthMm * 31);
        public override string ToString() => IsSet ? $"{CarMetres:0.#} m cars, {DoorsPerCar} doors of {DoorWidthMm} mm" : "not set";
    }
}
