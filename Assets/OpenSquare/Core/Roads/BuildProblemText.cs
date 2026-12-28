using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Roads
{
    /// <summary>What the player calls the way being drawn, from its cross-section (#1181).</summary>
    public enum WayNoun : byte
    {
        /// <summary>A rural road, a trunk road, a motorway.</summary>
        Road,

        /// <summary>A town street: local, collector or arterial (an avenue), trams in it or not.</summary>
        Street,

        /// <summary>A footpath, a pedestrian street or a cycle track.</summary>
        Path,

        /// <summary>Railway track: main line, commuter, high-speed, light rail and the rest.</summary>
        Railway,

        /// <summary>Tram track of its own, outside a street.</summary>
        TramTrack,

        /// <summary>Metro track.</summary>
        Metro,
    }

    /// <summary>
    /// Why a road or track cannot be built. The same values, in the same order,
    /// as <c>RoadPlan.Problem</c> (a test checks it), kept here so the wording
    /// can be Unity-free.
    /// </summary>
    public enum BuildProblem : byte
    {
        None,
        TooShort,
        BadCrossSection,
        OutsideMap,
        Water,
        TooSteep,
        CrossingHeight,
        Bridge,
        Pier,
        Tunnel,
        LevelCrossing,
        GradeSeparatedLevelCrossing,
        TooTightCurve,
        HeightLimit,
        SystemsApart,
        StationPlatform,
        TrackBend,
        Duplicate,
        SwitchRoom,
        Platform,
    }

    /// <summary>A refused plan's problem and the numbers its sentence needs (metres, fractions, degrees).</summary>
    public struct BuildProblemFacts
    {
        public BuildProblem Problem;
        public WayNoun Noun;

        /// <summary>TooSteep: the grade and the limit (fractions), and the least length that would do (0: length is not the trouble).</summary>
        public float Grade, MaxGrade, LeastLength;

        /// <summary>CrossingHeight: metres short of clearance under a bridge (0 when not under one).</summary>
        public float ClearanceShort;

        /// <summary>TooTightCurve: the tightest radius drawn and the least allowed.</summary>
        public float Radius, LeastRadius;

        /// <summary>HeightLimit: by how much, and whose limit.</summary>
        public float HeightLimitShort;
        public HeightLimitSource HeightLimitSource;

        /// <summary>SystemsApart: the kind drawn and the kind it would join.</summary>
        public RailKind ApartDrawn, ApartOther;

        /// <summary>TrackBend: the turn in degrees, the length the curve needs on each arm and the most the shorter gives.</summary>
        public float BendTurn, BendNeed, BendHave;

        /// <summary>SwitchRoom: the length the shortest switch needs and the room there is.</summary>
        public float SwitchNeed, SwitchHave;

        /// <summary>Platform: why (#1388), an English text marked for translation; null for the general sentence.</summary>
        public string PlatformReason;

        /// <summary>Bridge: what is wrong with it.</summary>
        public BridgeIssue Bridge;

        /// <summary>Tunnel: the tunnel's problem in English (marked for translation), and how much deeper would clear it (NaN or 0: no hint).</summary>
        public string TunnelProblem;
        public float TunnelDeeper;

        /// <summary>
        /// In tunnel mode (#1763): the steepest slope inside, and on a ramp no longer than a length (0: none steeper);
        /// fractions, metres.
        /// </summary>
        public float InsideGrade, ShortGrade, ShortLength;

        /// <summary>What ramps to pass under the roads and railways in the way need before the first and after the last, metres (0: no matter), and whether steeper ones could be chosen.</summary>
        public float DipBefore, DipAfter;
        public bool DipGentle;
    }

    /// <summary>
    /// The one wording of why a road, street or track cannot be built (#1181):
    /// the road tool's preview, a refused build command's reason and a parallel
    /// strand's all come from here, so the player reads the same sentence
    /// wherever it shows, with the way's own noun and never an internal name.
    /// Translated when called (main thread only, as <see cref="Translations"/>).
    /// </summary>
    public static class BuildProblemText
    {
        /// <summary>
        /// The noun for a cross-section: <paramref name="railway"/> when it has railway track
        /// (<paramref name="railKind"/> its preset's kind, if it has one), <paramref name="tram"/>
        /// when its only moving lanes are tram tracks, else a road of <paramref name="roadClass"/>.
        /// </summary>
        public static WayNoun NounOf(bool railway, bool tram, RoadClass roadClass, RailKind? railKind)
        {
            if (railway) return railKind == RailKind.Metro ? WayNoun.Metro : WayNoun.Railway;
            if (tram) return WayNoun.TramTrack;
            switch (roadClass)
            {
                case RoadClass.Local:
                case RoadClass.Collector:
                case RoadClass.Arterial:
                    return WayNoun.Street;
                case RoadClass.Footway:
                    return WayNoun.Path;
                default:
                    return WayNoun.Road;
            }
        }

        /// <summary>True for track (a railway, tram track or metro), whose sentences say "track", not "road".</summary>
        public static bool IsTrack(WayNoun noun) => noun == WayNoun.Railway || noun == WayNoun.TramTrack || noun == WayNoun.Metro;

        /// <summary>The plain refusal, when there is no more to say.</summary>
        public static string CannotBuild(WayNoun noun) => noun switch
        {
            WayNoun.Street => Translations.T("The street cannot be built there."),
            WayNoun.Path => Translations.T("The path cannot be built there."),
            WayNoun.Railway => Translations.T("The railway cannot be built there."),
            WayNoun.TramTrack => Translations.T("The tram track cannot be built there."),
            WayNoun.Metro => Translations.T("The metro cannot be built there."),
            _ => Translations.T("The road cannot be built there."),
        };

        /// <summary>The general sentence for <see cref="BuildProblem.Platform"/> (#1388), when the plan gives no reason of its own.</summary>
        public static readonly string PlatformInTheWay = Translations.Mark("A platform stands in the way: remove the platform first.");

        /// <summary>
        /// The sentence for <paramref name="f"/>. <paramref name="bridgeKey"/> is the key that
        /// changes the bridge type, named in the tool's hint; null where no key applies (a command's reason).
        /// </summary>
        public static string Sentence(in BuildProblemFacts f, string bridgeKey = null)
        {
            bool track = IsTrack(f.Noun);
            switch (f.Problem)
            {
                case BuildProblem.TooSteep:
                {
                    string grade = DisplayUnits.Permille((int)Math.Round(f.Grade * 1000f));
                    string limit = DisplayUnits.Permille((int)Math.Round(f.MaxGrade * 1000f));
                    string line = track
                        // TRANSLATORS: why a railway, tram track or metro is refused; {0} and {1} are gradients in per cent.
                        ? Translations.T("Too steep: {0}, the limit for this track is {1}.", grade, limit)
                        // TRANSLATORS: A text in the build problem text. {0} is the grade; {1} is the limit
                        : Translations.T("Too steep: {0}, the limit for this road is {1}.", grade, limit);
                    if (f.ShortGrade > f.MaxGrade + 0.0005f) line += " " + InsideLimits(0f, f.ShortGrade, f.ShortLength);
                    // TRANSLATORS: A text in the build problem text. {0} is a length
                    return f.LeastLength > 0f ? line + " " + Translations.T("It needs to be at least {0} long.", DisplayUnits.Length(f.LeastLength)) : line;
                }

                case BuildProblem.Water:
                    return Translations.T("Cannot run through water here.");
                case BuildProblem.CrossingHeight:
                    if (f.ClearanceShort > 0f)
                    {
                        string by = DisplayUnits.Height(f.ClearanceShort);
                        return track
                            // TRANSLATORS: why a railway, tram track or metro is refused; {0} is a height.
                            ? Translations.T("Passes too close under a bridge: {0} short of clearance. Lower the track, or raise it to join.", by)
                            // TRANSLATORS: A text in the build problem text. {0} is a value
                            : Translations.T("Passes too close under a bridge: {0} short of clearance. Lower the road, or raise it to join.", by);
                    }

                    return track
                        ? Translations.T("Crosses another line at a height where it can neither join nor clear it.")
                        : Translations.T("Crosses a road at a height where it can neither join nor clear it.");
                case BuildProblem.LevelCrossing:
                    return Translations.T("High-speed lines, metros and third-rail lines cannot cross a street on the level: take one over or under the other.") + DipNeeds(f);
                case BuildProblem.GradeSeparatedLevelCrossing:
                    return Translations.T("Motorways and expressways cannot cross a railway or tram track on the level: take one over or under it.") + DipNeeds(f);
                case BuildProblem.SystemsApart:
                    // TRANSLATORS: A text in the build problem text. {0} is the t; {1} is the t
                    return Translations.T("{0} track cannot join {1} track: no train runs on both. Keep the two systems apart, or take one over or under the other.",
                        Translations.T(RailPresets.NameParts(f.ApartDrawn, 1, Electrification.None).kind),
                        Translations.T(RailPresets.NameParts(f.ApartOther, 1, Electrification.None).kind));
                case BuildProblem.TrackBend:
                    // TRANSLATORS: A text in the build problem text. {0} is the angle; {1} is a length; {2} is a length
                    return Translations.T("No room for this bend: a {0} turn needs {1} of straight track on each side to curve, and the shorter side gives {2}. Join further along, or lengthen the track.",
                        DisplayUnits.Angle(f.BendTurn), DisplayUnits.Length(f.BendNeed), DisplayUnits.Length(f.BendHave));
                case BuildProblem.SwitchRoom:
                    // TRANSLATORS: A text in the build problem text. {0} is a length; {1} is a length
                    return Translations.T("No room for a switch: the shortest needs {0} of track before the next junction, and there is {1}. Branch off further along.",
                        DisplayUnits.Length(f.SwitchNeed), DisplayUnits.Length(f.SwitchHave));
                case BuildProblem.TooTightCurve:
                {
                    string radius = DisplayUnits.Length(f.Radius), least = DisplayUnits.Length(f.LeastRadius);
                    return f.Noun switch
                    {
                        // TRANSLATORS: A text in the build problem text. {0} is the radius; {1} is the least
                        WayNoun.Railway => Translations.T("Too tight a curve for this railway: {0} radius, the least is {1}.", radius, least),
                        // TRANSLATORS: why a metro is refused; {0} and {1} are curve radii (lengths).
                        WayNoun.Metro => Translations.T("Too tight a curve for this metro: {0} radius, the least is {1}.", radius, least),
                        // TRANSLATORS: why a tram track is refused; {0} and {1} are curve radii (lengths).
                        WayNoun.TramTrack => Translations.T("Too tight a curve for this tram track: {0} radius, the least for its design speed is {1}.", radius, least),
                        // TRANSLATORS: A text in the build problem text. {0} is the radius; {1} is the least
                        _ => Translations.T("Too tight a curve for this road: {0} radius, the least for its design speed is {1}.", radius, least),
                    };
                }

                case BuildProblem.Bridge:
                    return BridgeSentence(f.Bridge, track, bridgeKey);
                case BuildProblem.Pier:
                    return Translations.T("A bridge's pier stands in the way.");
                case BuildProblem.StationPlatform:
                    return Translations.T(Transport.StationRules.PlatformCrossedMessage);
                case BuildProblem.Platform:
                    return Translations.T(f.PlatformReason ?? PlatformInTheWay);
                case BuildProblem.HeightLimit:
                {
                    string by = DisplayUnits.Height(f.HeightLimitShort);
                    bool view = f.HeightLimitSource == HeightLimitSource.ProtectedView;
                    if (track)
                    {
                        return view
                            // TRANSLATORS: why a railway, tram track or metro is refused; {0} is a height.
                            ? Translations.T("The raised track would block a protected view: {0} too tall.", by)
                            // TRANSLATORS: why a railway, tram track or metro is refused; {0} is a height.
                            : Translations.T("The raised track would rise above the height limit: {0} too tall.", by);
                    }

                    return view
                        // TRANSLATORS: A text in the build problem text. {0} is a value
                        ? Translations.T("The raised road would block a protected view: {0} too tall.", by)
                        // TRANSLATORS: A text in the build problem text. {0} is a value
                        : Translations.T("The raised road would rise above the height limit: {0} too tall.", by);
                }

                case BuildProblem.OutsideMap:
                    return Translations.T("Leaves the map.");
                case BuildProblem.BadCrossSection:
                    return track ? Translations.T("The track's cross-section is not valid.") : Translations.T("The road's cross-section is not valid.");
                case BuildProblem.Tunnel:
                {
                    string why = string.IsNullOrEmpty(f.TunnelProblem) ? Translations.T("A tunnel cannot be dug here.") : Translations.T(f.TunnelProblem);
                    if (Underground.TunnelSafety.IsGrade(f.TunnelProblem) && f.InsideGrade > 0f) why += " " + InsideLimits(f.InsideGrade, f.ShortGrade, f.ShortLength);
                    // TRANSLATORS: A text in the build problem text. {0} is a length
                    return float.IsNaN(f.TunnelDeeper) || f.TunnelDeeper <= 0f ? why : why + " " + Translations.T("It would clear it {0} deeper.", DisplayUnits.Length(f.TunnelDeeper));
                }

                case BuildProblem.Duplicate:
                    return track ? Translations.T("This track is built here already.") : Translations.T("This road is built here already.");
                case BuildProblem.TooShort:
                    // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
                    return Translations.T("Too short.");
                default:
                    return CannotBuild(f.Noun);
            }
        }

        /// <summary>
        /// How steep a tunnel may be inside (0: not said) and its short ramps (#1763), as fractions, and how long a short
        /// ramp is, metres.
        /// </summary>
        public static string InsideLimits(float inside, float shortRamp, float shortLength)
        {
            string normal = DisplayUnits.Permille((int)Math.Round(inside * 1000f)), steep = DisplayUnits.Permille((int)Math.Round(shortRamp * 1000f));
            bool ramps = shortRamp > inside + 0.0005f && shortLength > 0f;
            // TRANSLATORS: how steep a ramp down to a tunnel may be; {0} is a percentage, {1} a length
            if (inside <= 0f) return ramps ? Translations.T("A ramp to a tunnel may be {0}, no longer than {1}.", steep, DisplayUnits.Length(shortLength)) : string.Empty;
            return ramps
                // TRANSLATORS: how steep a tunnel may be; {0} and {1} are percentages, {2} is a length
                ? Translations.T("Inside, the limit is {0}, and {1} on a ramp no longer than {2}.", normal, steep, DisplayUnits.Length(shortLength))
                // TRANSLATORS: how steep a tunnel may be; {0} is a percentage
                : Translations.T("Inside, the limit is {0}.", normal);
        }

        /// <summary>
        /// Why a line in tunnel mode does not pass under what it meets (#1763): the lengths its ramps need before the first
        /// crossing and after the last, metres; <paramref name="gentle"/>: steeper ramps than the slope chosen are allowed.
        /// </summary>
        public static string DipNote(float before, float after, bool gentle)
        {
            // TRANSLATORS: A text in the road tool: a road, path or railway drawn as a tunnel is too short to go down, pass under the streets it crosses and come up again. {0} and {1} are lengths
            string line = Translations.T("No room to pass under what it crosses: the ramps need {0} before the first crossing and {1} after the last.",
                DisplayUnits.Length((float)Math.Ceiling(before)), DisplayUnits.Length((float)Math.Ceiling(after)));
            return gentle ? line + " " + Translations.T("Steeper ramps would be shorter.") : line;
        }

        static string DipNeeds(in BuildProblemFacts f) => f.DipBefore > 0f ? " " + DipNote(f.DipBefore, f.DipAfter, f.DipGentle) : string.Empty;

        /// <summary>Why a bridge cannot be built as drawn.</summary>
        public static string BridgeSentence(BridgeIssue issue, bool track, string bridgeKey) => issue.Kind switch
        {
            // Under a landmark's tower or pier's top: it runs into it, and raising the road is not the answer (#1001).
            BridgeIssueKind.LowClearance when issue.Over == ObstacleKind.Support => Translations.T("Runs into a landmark's pier or tower: keep clear of it."),
            BridgeIssueKind.LowClearance => track
                // TRANSLATORS: why a railway's bridge is refused; {0} is what it crosses (the water, a road), {1} a length.
                ? Translations.T("Too low over {0}: raise the track {1}.", ObstacleName(issue.Over), DisplayUnits.Length(issue.Short))
                // TRANSLATORS: A text in the build problem text. {0} is the obstacle name; {1} is a length
                : Translations.T("Too low over {0}: raise the road {1}.", ObstacleName(issue.Over), DisplayUnits.Length(issue.Short)),
            BridgeIssueKind.StyleCannotSpan => bridgeKey != null
                // TRANSLATORS: A text in the build problem text. {0} is the bridge type name; {1} is a length; {2} is the bridge key
                ? Translations.T("A {0} bridge cannot span this gap: {1} too long ({2} to change).",
                    BridgeTypeName(issue.Type).ToLowerInvariant(), DisplayUnits.Length(issue.Short), bridgeKey)
                // TRANSLATORS: why a railway or road is refused; {0} is a bridge type in lower case (arch, suspension), {1} a length.
                : Translations.T("A {0} bridge cannot span this gap: {1} too long.",
                    BridgeTypeName(issue.Type).ToLowerInvariant(), DisplayUnits.Length(issue.Short)),
            // TRANSLATORS: A text in the build problem text. {0} is a length
            _ => Translations.T("No bridge spans this gap: {0} too long.", DisplayUnits.Length(issue.Short)),
        };

        /// <summary>What a bridge would be too low over, translated.</summary>
        public static string ObstacleName(ObstacleKind kind) => kind switch
        {
            ObstacleKind.Channel => Translations.T("the shipping channel"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            ObstacleKind.Water => Translations.T("the water"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            ObstacleKind.Road => Translations.T("a road"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            ObstacleKind.Rail => Translations.T("a railway"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            ObstacleKind.Building => Translations.T("a building"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            _ => Translations.T("a structure"),
        };

        /// <summary>A bridge type's name, translated.</summary>
        public static string BridgeTypeName(BridgeType type) => type switch
        {
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.Girder => Translations.T("Girder"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.Arch => Translations.T("Arch"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.CableStayed => Translations.T("Cable-stayed"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.Suspension => Translations.T("Suspension"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.Bascule => Translations.T("Bascule"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.Swing => Translations.T("Swing"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            BridgeType.VerticalLift => Translations.T("Vertical lift"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            _ => Translations.T("Viaduct"),
        };
    }
}
