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

        /// <summary>Water: it was drawn on the ground, and carried on a bridge it could cross.</summary>
        public bool BridgeCrosses;

        /// <summary>
        /// In tunnel mode (#1763): the steepest slope inside, and on a ramp no longer than a length (0: none steeper);
        /// fractions, metres.
        /// </summary>
        public float InsideGrade, ShortGrade, ShortLength;

        /// <summary>What ramps to pass under the roads and railways in the way need before the first and after the last, metres (0: no matter), and whether steeper ones could be chosen.</summary>
        public float DipBefore, DipAfter;
        public bool DipGentle;

        /// <summary>Its ramps were asked to be gentle and it is too low over something: steeper ones could climb over it (#1765).</summary>
        public bool RiseGentle;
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
        /// changes the bridge type and <paramref name="slopeKey"/> the one that changes how it meets the ground, named in
        /// the tool's hint; null where no key applies (a command's reason).
        /// </summary>
        public static string Sentence(in BuildProblemFacts f, string bridgeKey = null, string slopeKey = null)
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
                    if (!f.BridgeCrosses) return Translations.T("Cannot run through water here.");
                    return slopeKey != null
                        // TRANSLATORS: why a road, path or railway drawn on the ground is refused, and the way out: another way of meeting the ground. {0} is a key
                        ? Translations.T("Cannot run through water here. Elevated, it crosses on a bridge ({0} to change).", slopeKey)
                        // TRANSLATORS: why a road, path or railway drawn on the ground is refused, and the way out: another way of meeting the ground
                        : Translations.T("Cannot run through water here. Elevated, it crosses on a bridge.");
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
                    {
                    string why = BridgeSentence(f.Bridge, track, bridgeKey);
                    return f.RiseGentle && f.Bridge.Kind == BridgeIssueKind.LowClearance && f.Bridge.Over != ObstacleKind.Support
                        // TRANSLATORS: A text in the road tool, after the reason a bridge is refused: it is too low over something, and the player chose gentle ramps
                        ? why + " " + Translations.T("Steeper ramps would climb higher.") : why;
                }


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
                    BridgeFormName(issue.Type, issue.Form).ToLowerInvariant(), DisplayUnits.Length(issue.Short), bridgeKey)
                // TRANSLATORS: why a railway or road is refused; {0} is a bridge type in lower case (arch, suspension), {1} a length.
                : Translations.T("A {0} bridge cannot span this gap: {1} too long.",
                    BridgeFormName(issue.Type, issue.Form).ToLowerInvariant(), DisplayUnits.Length(issue.Short)),
            // TRANSLATORS: why a bridge is refused where it ends in the air; {0} is what is below it (the shipping channel, a road, a building).
            BridgeIssueKind.EndOnObstacle => Translations.T("The pier at its end would stand on {0}: end it before or after.", ObstacleName(issue.Over)),
            // TRANSLATORS: why a viaduct along a street or railway is refused
            BridgeIssueKind.NoRoomForPiers => Translations.T("No room for piers along the street or track below: move it to one side, raise it, or give the street a wide median."),
            BridgeIssueKind.WrongLoad => track
                // TRANSLATORS: why a railway or tram track is refused; {0} is a bridge design in lower case (bascule, suspension).
                ? Translations.T("A {0} bridge cannot carry this track.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant())
                // TRANSLATORS: why a road is refused; {0} is a bridge design in lower case (bascule, suspension).
                : Translations.T("A {0} bridge cannot carry this road.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant()),
            // TRANSLATORS: why a road or railway is refused; {0} is a bridge design in lower case (bascule, suspension), {1} a year.
            BridgeIssueKind.TooEarly => Translations.T("Nobody builds a {0} bridge before {1}.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant(),
                issue.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            // TRANSLATORS: why a road or railway is refused: the design carries only straight ones; {0} is a bridge design in lower case (bascule, suspension).
            BridgeIssueKind.NotStraight => Translations.T("A {0} bridge must be straight, and this one bends.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant()),
            // TRANSLATORS: why a path is refused: the design turns about the line between its ends, so the path must curve out to one side of that line; {0} is a bridge design in lower case (tilt).
            BridgeIssueKind.NotBent => Translations.T("A {0} bridge needs a curved road: bend it further to one side.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant()),
            BridgeIssueKind.TooWide => track
                // TRANSLATORS: why a railway or tram track is refused; {0} is a bridge design in lower case (pony truss), {1} a length.
                ? Translations.T("A {0} bridge is too narrow for this track: {1} too wide.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant(), DisplayUnits.Length(issue.Short))
                // TRANSLATORS: why a road is refused; {0} is a bridge design in lower case (pony truss), {1} a length.
                : Translations.T("A {0} bridge is too narrow for this road: {1} too wide.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant(), DisplayUnits.Length(issue.Short)),
            // TRANSLATORS: why a road or railway is refused: the whole bridge, from end to end, is longer than the design allows; {0} is a bridge design in lower case (jointless beam), {1} a length.
            BridgeIssueKind.TooLongInAll => Translations.T("A {0} bridge cannot be this long from end to end: {1} too long.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant(), DisplayUnits.Length(issue.Short)),
            // TRANSLATORS: why a road or railway is refused: the arch would stand under the deck and there is no room for it; {0} is a bridge design in lower case (stone arch).
            BridgeIssueKind.NoRoomUnder => Translations.T("There is no room under the deck for a {0} bridge: go higher.", BridgeFormName(issue.Type, issue.Form).ToLowerInvariant()),
            BridgeIssueKind.Lines => BridgeLines.Why(issue.Lines),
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
            // TRANSLATORS: what a bridge would be too low over, inside a sentence such as "Too low over {0}: raise the road 2 m."
            ObstacleKind.Line => Translations.T("a monorail, funicular, cable car or canal bridge"),
            // TRANSLATORS: A text in the build problem text. Short text: keep the translation short too
            _ => Translations.T("a structure"),
        };

        /// <summary>What the game picked for the longest span of the road being drawn, and why in a few words (<see cref="BridgeWhy"/>).</summary>
        public static string BridgePickText(BridgeType type, BridgeForm form, BridgeWhy why)
        {
            string name = BridgeFormName(type, form);
            return why switch
            {
                // TRANSLATORS: the bridge the game picks by itself, on mouse-over; {0} is a bridge design (Through truss, Viaduct)
                BridgeWhy.OnlyOne => Translations.T("Picked by the game: {0}, the only one that fits", name),
                // TRANSLATORS: the bridge the game picks by itself, on mouse-over; {0} is a bridge design (Stone arch, Concrete slab)
                BridgeWhy.Usual => Translations.T("Picked by the game: {0}, the usual one for such a span in these years", name),
                // TRANSLATORS: the bridge the game picks by itself, on mouse-over; a cheaper one would hang too low over what is under it; {0} is a bridge design (Through truss)
                BridgeWhy.Headroom => Translations.T("Picked by the game: {0}, with enough room under it", name),
                // TRANSLATORS: the bridge the game picks by itself, on mouse-over; it opens because ships do not fit under it; {0} is a bridge design (Bascule, Swing)
                BridgeWhy.Ships => Translations.T("Picked by the game: {0}, it opens for ships", name),
                // TRANSLATORS: the bridge the game picks by itself, on mouse-over; {0} is a bridge design (Viaduct, Through truss)
                _ => Translations.T("Picked by the game: {0}, the cheapest that fits", name),
            };
        }

        /// <summary>The name of a bridge design, translated: its type's for the type's first design.</summary>
        public static string BridgeFormName(BridgeType type, BridgeForm form) => form switch
        {
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a flat slab of concrete without beams
            BridgeForm.ConcreteSlab => Translations.T("Concrete slab"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: the slab and its legs are one piece
            BridgeForm.RigidFrame => Translations.T("Concrete frame"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a beam bridge joined to its abutments, without expansion joints
            BridgeForm.IntegralBeam => Translations.T("Jointless beam"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: steel plate girders under the road
            BridgeForm.PlateGirder => Translations.T("Steel girder"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a railway between two steel girders
            BridgeForm.HalfThroughGirder => Translations.T("Half-through girder"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a hollow concrete box of one depth
            BridgeForm.BoxGirder => Translations.T("Box girder"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a concrete box deeper over its piers, built out from them
            BridgeForm.CantileverBox => Translations.T("Haunched box girder"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a concrete box put together from precast pieces
            BridgeForm.SegmentalBox => Translations.T("Segmental box girder"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: the road runs on top of steel trusses
            BridgeForm.DeckTruss => Translations.T("Deck truss"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: the road runs between two low trusses, open above
            BridgeForm.PonyTruss => Translations.T("Pony truss"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: the road runs through two trusses joined overhead
            BridgeForm.ThroughTruss => Translations.T("Through truss"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: trusses with one deck on top and one inside
            BridgeForm.DoubleDeckTruss => Translations.T("Double-deck truss"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: great trusses deepest over the piers, like the Forth Bridge
            BridgeForm.CantileverTruss => Translations.T("Cantilever truss"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: short girders on braced steel towers
            BridgeForm.SteelTrestle => Translations.T("Steel trestle"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: short timber spans on rows of posts
            BridgeForm.TimberTrestle => Translations.T("Timber trestle"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a Bailey bridge, of steel panels pinned together
            BridgeForm.PanelBridge => Translations.T("Panel"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: beams of timber
            BridgeForm.TimberBeam => Translations.T("Timber beam"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a timber bridge under a roof
            BridgeForm.CoveredBridge => Translations.T("Covered"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: trusses of glued laminated timber
            BridgeForm.GlulamTruss => Translations.T("Glued timber truss"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: arches of glued laminated timber
            BridgeForm.GlulamArch => Translations.T("Glued timber arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: stone vaults, one or a row
            BridgeForm.StoneArch => Translations.T("Stone arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a row of brick vaults on tall piers
            BridgeForm.BrickArch => Translations.T("Brick arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a slender concrete arch under the road
            BridgeForm.ConcreteDeckArch => Translations.T("Concrete arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: steel ribs under the road
            BridgeForm.SteelDeckArch => Translations.T("Steel arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: an arch that rises through the deck
            BridgeForm.HalfThroughArch => Translations.T("Half-through arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: an arch over the deck, with upright hangers
            BridgeForm.TiedArch => Translations.T("Tied arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a tied arch whose hangers cross each other
            BridgeForm.NetworkArch => Translations.T("Network arch"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a concrete trough that carries a canal
            BridgeForm.CanalBridgeConcrete => Translations.T("Concrete canal"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a steel trough that carries a canal
            BridgeForm.CanalBridgeSteel => Translations.T("Steel canal"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: soil and plants over a road, for animals to cross
            BridgeForm.GreenBridge => Translations.T("Green"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: low towers with flat stays
            BridgeForm.Extradosed => Translations.T("Extradosed"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: stays from a single pylon
            BridgeForm.OnePylon => Translations.T("One-pylon cable-stayed"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a row of pylons with stays
            BridgeForm.SeveralPylons => Translations.T("Multi-pylon cable-stayed"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a suspension bridge whose cables end on its own deck
            BridgeForm.SelfAnchored => Translations.T("Self-anchored suspension"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a light footbridge hung from cables
            BridgeForm.SuspensionFootbridge => Translations.T("Light suspension"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a thin concrete band hung between its ends
            BridgeForm.StressRibbon => Translations.T("Stress ribbon"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a road on pontoons
            BridgeForm.Floating => Translations.T("Floating"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a road on pontoons, part of which draws back for boats
            BridgeForm.FloatingDraw => Translations.T("Floating draw"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: one leaf that tips up
            BridgeForm.SingleBascule => Translations.T("Single-leaf bascule"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a leaf that rolls back on its rounded heel
            BridgeForm.RollingBascule => Translations.T("Rolling bascule"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: two arms that turn away from each other
            BridgeForm.DoubleSwing => Translations.T("Double swing"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a deck that slides back
            BridgeForm.Retractable => Translations.T("Retractable"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a deck that folds up
            BridgeForm.Folding => Translations.T("Folding"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a footbridge that rolls up into a ring
            BridgeForm.Curling => Translations.T("Curling"),
            // TRANSLATORS: a bridge design; the word "bridge" follows in some texts: a curved footbridge that turns about its banks
            BridgeForm.Tilt => Translations.T("Tilt"),
            _ => BridgeTypeName(type),
        };

        /// <summary>A family of the bridge menu, translated.</summary>
        public static string BridgeGroupName(BridgeGroup group) => group switch
        {
            // TRANSLATORS: a family of the bridge menu, shown on mouse-over: bridges of steel or timber trusses
            BridgeGroup.Truss => Translations.T("Truss bridges"),
            BridgeGroup.Arch => Translations.T("Arch bridges"),
            BridgeGroup.CableStayed => Translations.T("Cable-stayed bridges"),
            BridgeGroup.Suspension => Translations.T("Suspension bridges"),
            // TRANSLATORS: a family of the bridge menu, shown on mouse-over: bascule, swing and vertical lift bridges
            BridgeGroup.Movable => Translations.T("Bridges that open for boats"),
            // TRANSLATORS: a family of the bridge menu, shown on mouse-over: bridges whose beams carry the road from pier to pier
            _ => Translations.T("Beam bridges: viaducts and girders"),
        };

        /// <summary>The form of a bridge's piers, translated.</summary>
        public static string BridgePierName(BridgePierForm form) => form switch
        {
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: one solid wall across the road
            BridgePierForm.Wall => Translations.T("Piers: walls"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: two columns with a beam on top
            BridgePierForm.TwinColumn => Translations.T("Piers: two columns"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: one column whose head reaches out on both sides like a hammer
            BridgePierForm.Hammerhead => Translations.T("Piers: one column with a hammerhead"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: two legs leaning apart from one foot
            BridgePierForm.V => Translations.T("Piers: V-shaped"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: one column that parts into two arms
            BridgePierForm.Y => Translations.T("Piers: Y-shaped"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: two columns wide apart with a beam across, so a street passes between them
            BridgePierForm.Portal => Translations.T("Piers: portals"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: tall and slim, wider at the foot
            BridgePierForm.Tapered => Translations.T("Piers: tall and tapered"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: towers of steel members with braces, as under old railway viaducts
            BridgePierForm.SteelTower => Translations.T("Piers: braced steel towers"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: a row of timber posts with braces, as under a trestle
            BridgePierForm.TimberBent => Translations.T("Piers: timber posts"),
            // TRANSLATORS: a form of a bridge's piers, shown on mouse-over: the game takes the form that goes with the bridge
            _ => Translations.T("Piers: as the design has them"),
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
