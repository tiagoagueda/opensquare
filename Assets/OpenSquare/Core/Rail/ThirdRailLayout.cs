using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Rail
{
    /// <summary>How the shoe of a train touches the conductor rail (#1150).</summary>
    public enum ThirdRailContact : byte
    {
        /// <summary>The shoe slides along the top of the rail; a cover board over the rail's outer side keeps people off it.</summary>
        Top,

        /// <summary>The shoe presses on the rail's side, facing the track; the cover board sits on top.</summary>
        Side,

        /// <summary>The shoe runs under a rail that is hooded all round.</summary>
        Bottom,
    }

    /// <summary>Where a conductor rail lies across a double track (#1177): a region's rules choose it for a kind of railway.</summary>
    public enum ThirdRailPlacement : byte
    {
        /// <summary>On the side away from the other track (the default, as most systems lay it).</summary>
        Outer,

        /// <summary>Between the two tracks, as on some systems.</summary>
        Inner,

        /// <summary>Always on the left of the segment's direction, wherever the other track lies.</summary>
        Left,

        /// <summary>Always on the right of the segment's direction.</summary>
        Right,

        /// <summary>On the side opposite the platform edge where a station's platform is known, as many metros do; elsewhere outer.</summary>
        AwayFromPlatform,
    }

    /// <summary>One length of conductor rail along a segment, metres from the segment's start (#1150).</summary>
    public readonly struct ThirdRailPiece
    {
        public readonly float From, To;

        /// <summary>Whether the end at <see cref="From"/> / <see cref="To"/> faces a gap, and so is bent down into a ramp.</summary>
        public readonly bool RampAtFrom, RampAtTo;

        public ThirdRailPiece(float from, float to, bool rampAtFrom, bool rampAtTo)
        {
            From = from;
            To = to;
            RampAtFrom = rampAtFrom;
            RampAtTo = rampAtTo;
        }

        public float Length => To - From;
    }

    /// <summary>
    /// Where a conductor rail lies and where it stops (#1150): beside one
    /// running rail on insulators, on the side away from the next track, with
    /// gaps at the junctions that a shoe would foul, each gap bounded by end
    /// ramps that lift the shoe on and off. Unity-free, so the layout is tested
    /// without the game; <c>ThirdRailPresenter</c> draws it.
    /// </summary>
    public static class ThirdRailLayout
    {
        /// <summary>Half the gauge's worth of rail head and the rail's own clearance, then the gap to the conductor rail, metres.</summary>
        public const float RailHeadHalfWidth = 0.035f, ConductorClearance = 0.4f;

        /// <summary>Conductor rail section: width, height, metres.</summary>
        public const float ConductorWidth = 0.1f, ConductorHeight = 0.1f;

        /// <summary>The conductor rail's top above the running rails' top (top contact), metres.</summary>
        public const float TopAboveRunningRail = 0.076f;

        /// <summary>Insulators: spacing along the rail and their size (height, half width), metres.</summary>
        public const float InsulatorSpacing = 3f, InsulatorHeight = 0.12f, InsulatorHalfWidth = 0.07f;

        /// <summary>Cover board: how far it reaches past the rail's outer edge, how thick it is, how high above the rail's top, metres.</summary>
        public const float CoverOverhang = 0.12f, CoverThickness = 0.035f, CoverAbove = 0.05f;

        /// <summary>An end ramp: how far the rail end is bent down, and over what length, metres.</summary>
        public const float RampDrop = 0.075f, RampLength = 1.8f;

        /// <summary>Gap kept clear of conductor rail on each side of a junction node where its switch is not known, metres (about a 1:9 switch).</summary>
        public const float JunctionHalfGap = 12f;

        /// <summary>
        /// Share of a switch's length (toe to the end of the frog) kept clear on each side of the node (#1150),
        /// so a 1:9 switch of 27 m gets the 12 m it always had, and a long high-speed one more.
        /// </summary>
        public const float SwitchGapShare = 0.45f;

        /// <summary>The least gap on each side of a node with a switch, metres: room for the end ramps either side of the blades.</summary>
        public const float LeastHalfGap = 6f;

        /// <summary>
        /// Distance between a train's first and last shoe on the shortest train
        /// that runs third-rail track, metres: a two-car unit, so a gap longer
        /// than this could leave it without power. Real metro units are longer,
        /// which leaves room.
        /// </summary>
        public const float ShortestShoeSpread = 30f;

        /// <summary>Distance of the conductor rail's centre from the track centre, metres, for a track of this gauge.</summary>
        public static float RailOffset(int gaugeMm, ThirdRailContact contact = ThirdRailContact.Top)
        {
            float half = (gaugeMm > 0 ? gaugeMm : 1435) / 2000f;
            float reach = ConductorClearance + (contact == ThirdRailContact.Side ? 0.1f : 0f);
            return half + RailHeadHalfWidth + reach;
        }

        /// <summary>
        /// Which side of a track the conductor rail lies: -1 left, +1 right,
        /// looking from the segment's start. On the side away from the other
        /// tracks (an outer track has it on the outside); a single track or one
        /// in the middle takes <paramref name="fallback"/>, which the caller
        /// picks the same way for every segment of a line so it does not change
        /// sides at each node.
        /// </summary>
        public static int Side(float trackOffset, int fallback)
        {
            if (trackOffset < -0.5f) return -1;
            if (trackOffset > 0.5f) return 1;
            return fallback < 0 ? -1 : 1;
        }

        /// <summary>
        /// The side a conductor rail lies by a placement rule (#1177): -1 left, +1 right, looking from the
        /// segment's start. <see cref="ThirdRailPlacement.Outer"/> is <see cref="Side(float, int)"/>;
        /// <see cref="ThirdRailPlacement.Inner"/> the side towards the other track (a track in the middle
        /// or alone takes <paramref name="fallback"/>); left and right are fixed;
        /// <see cref="ThirdRailPlacement.AwayFromPlatform"/> is opposite <paramref name="platformSide"/>
        /// (-1, +1 the platform's side of the track, 0 none known: then outer).
        /// </summary>
        public static int Side(float trackOffset, int fallback, ThirdRailPlacement placement, int platformSide = 0)
        {
            switch (placement)
            {
                case ThirdRailPlacement.Inner:
                    return trackOffset < -0.5f ? 1 : trackOffset > 0.5f ? -1 : (fallback < 0 ? -1 : 1);
                case ThirdRailPlacement.Left:
                    return -1;
                case ThirdRailPlacement.Right:
                    return 1;
                case ThirdRailPlacement.AwayFromPlatform:
                    return platformSide < 0 ? 1 : platformSide > 0 ? -1 : Side(trackOffset, fallback);
                default:
                    return Side(trackOffset, fallback);
            }
        }

        /// <summary>The least gap kept between two inner conductor rails of neighbouring tracks, metres, edge to edge: room for the shoes and their cover boards.</summary>
        public const float InnerRailsApart = 0.9f;

        /// <summary>
        /// Whether the conductor rails of two neighbouring tracks <paramref name="spacing"/> apart (centre to
        /// centre, metres) fit between them when both lie on the inner side (#1177): each rail keeps its
        /// <see cref="ConductorClearance"/> from the next track's running rail, and the two keep
        /// <see cref="InnerRailsApart"/> from each other.
        /// </summary>
        public static bool InnerFits(float spacing, int gaugeMm, ThirdRailContact contact = ThirdRailContact.Top)
        {
            float own = RailOffset(gaugeMm, contact);
            float headEdge = (gaugeMm > 0 ? gaugeMm : 1435) / 2000f + RailHeadHalfWidth;
            bool fromOtherTrack = spacing - own - headEdge >= ConductorClearance + ConductorWidth * 0.5f;
            bool fromEachOther = spacing - 2f * own - ConductorWidth >= InnerRailsApart;
            return fromOtherTrack && fromEachOther;
        }

        /// <summary>Why the inner side cannot be chosen for tracks <paramref name="spacing"/> apart (English, marked for translation), or null when it fits.</summary>
        public static string InnerRefusal(float spacing, int gaugeMm, ThirdRailContact contact = ThirdRailContact.Top) =>
            // TRANSLATORS: the reason shown when the player picks the conductor rail's inner side (between a double track's two tracks) and the tracks are too close.
            InnerFits(spacing, gaugeMm, contact) ? null : Translations.Mark("The tracks are too close together for the conductor rail to lie between them.");

        /// <summary>
        /// The lengths of conductor rail along a segment: its two ends take a gap
        /// where <paramref name="gapAtStart"/> / <paramref name="gapAtEnd"/> is
        /// above zero (metres, from the node), and a ramp. Nothing where the
        /// gaps leave no rail.
        /// </summary>
        public static List<ThirdRailPiece> Pieces(float length, float gapAtStart, float gapAtEnd)
        {
            var pieces = new List<ThirdRailPiece>();
            float from = Math.Max(0f, gapAtStart), to = length - Math.Max(0f, gapAtEnd);
            // A ramp needs room: a stub shorter than two ramps would be nothing but ramp.
            if (to - from < 2f * RampLength) return pieces;
            pieces.Add(new ThirdRailPiece(from, to, gapAtStart > 0f, gapAtEnd > 0f));
            return pieces;
        }

        /// <summary>
        /// How far the rail's top is bent down at a distance along the segment,
        /// metres: <see cref="RampDrop"/> at a ramped end, falling to nothing
        /// <see cref="RampLength"/> in; zero along the rest of the piece.
        /// </summary>
        public static float Drop(in ThirdRailPiece piece, float at)
        {
            float drop = 0f;
            if (piece.RampAtFrom) drop = Math.Max(drop, RampDrop * Clamp01(1f - (at - piece.From) / RampLength));
            if (piece.RampAtTo) drop = Math.Max(drop, RampDrop * Clamp01(1f - (piece.To - at) / RampLength));
            return drop;
        }

        /// <summary>Where the insulators stand along a piece, metres from the segment's start: a few centimetres in from each end, then evenly.</summary>
        public static List<float> Insulators(in ThirdRailPiece piece)
        {
            var at = new List<float>();
            float length = piece.Length;
            if (length < 0.5f) return at;
            int spans = Math.Max(1, (int)Math.Ceiling(length / InsulatorSpacing));
            for (int i = 0; i <= spans; i++)
            {
                float d = piece.From + length * i / spans;
                // The end insulators sit back from the ramps, not under them.
                if (i == 0) d += 0.3f;
                if (i == spans) d -= 0.3f;
                at.Add(d);
            }

            return at;
        }

        /// <summary>
        /// The gap at a junction node, metres each side of it, or 0 where the
        /// third rail runs straight on (two segments of one line) or ends (a
        /// buffer). <paramref name="segmentsAtNode"/> counts every segment that
        /// meets there; <paramref name="runsOn"/> is whether the other segment
        /// of a two-way node carries the same third rail.
        /// </summary>
        public static float HalfGapAt(int segmentsAtNode, bool runsOn)
        {
            if (segmentsAtNode <= 1) return 0f;
            if (segmentsAtNode == 2 && runsOn) return 0f;
            return JunctionHalfGap;
        }

        /// <summary>
        /// As <see cref="HalfGapAt(int, bool)"/>, sized by the switch at the node
        /// (#1150): <paramref name="switchLength"/> metres from toe to frog end
        /// (<c>SwitchSize.Length</c> of the node's largest switch), or 0 where it has
        /// none known, which keeps the fixed <see cref="JunctionHalfGap"/>.
        /// </summary>
        public static float HalfGapAt(int segmentsAtNode, bool runsOn, float switchLength)
        {
            float fixedGap = HalfGapAt(segmentsAtNode, runsOn);
            if (fixedGap <= 0f || switchLength <= 0f) return fixedGap;
            return Math.Max(LeastHalfGap, switchLength * SwitchGapShare);
        }

        /// <summary>
        /// The gap each side of a footpath crossing the track (#1150), metres from where the track meets the
        /// crossing: room for the end ramp to drop the rail before the path, so nobody steps near a live rail.
        /// </summary>
        public const float FootCrossingHalfGap = 1.5f;

        /// <summary>
        /// The gap at a node, metres each side of it (#1150), told by what meets there:
        /// <paramref name="railSegments"/> railway segments and <paramref name="otherSegments"/> others.
        /// Where the line runs straight on (two railway segments, <paramref name="runsOn"/>) and every other
        /// segment is a footpath crossing it (<paramref name="othersAreFootways"/>), the short gap of a foot
        /// crossing; anything else as <see cref="HalfGapAt(int, bool, float)"/> has it, by every segment
        /// there, and the switch's length where it has one.
        /// </summary>
        public static float HalfGapAt(int railSegments, int otherSegments, bool runsOn, bool othersAreFootways, float switchLength)
        {
            if (otherSegments > 0 && othersAreFootways && railSegments == 2 && runsOn)
            {
                return FootCrossingHalfGap;
            }

            return HalfGapAt(railSegments + otherSegments, runsOn, switchLength);
        }

        /// <summary>The jumper cable's section (half width, height) and how far it lies above the ballast, metres.</summary>
        public const float JumperHalfWidth = 0.03f, JumperHeight = 0.05f, JumperAboveBallast = 0.04f;

        /// <summary>Fence: post spacing, height, how far in from the section's edge it stands, how far it stops short of a junction node, metres.</summary>
        public const float FenceSpacing = 3f, FenceHeight = 1.3f, FenceInset = 0.3f, FenceNodeClear = 3f;

        /// <summary>
        /// Where a jumper cable lies along a segment, metres from its start (#1150): from each ramped end of
        /// the rail across the gap to the node, so the current passes the switch beneath the track.
        /// Nothing where the rail has no piece here, or no gap at that end.
        /// </summary>
        public static List<(float from, float to)> JumperSpans(float length, float gapAtStart, float gapAtEnd)
        {
            var spans = new List<(float, float)>();
            if (Pieces(length, gapAtStart, gapAtEnd).Count == 0) return spans;
            if (gapAtStart > 0f) spans.Add((0f, gapAtStart));
            if (gapAtEnd > 0f) spans.Add((length - gapAtEnd, length));
            return spans;
        }

        /// <summary>
        /// The run of a segment that is fenced, metres from its start (#1150): all of it, but short of a junction
        /// node (where the track fans out and the crews cross), or null where nothing is left.
        /// </summary>
        public static (float from, float to)? FenceSpan(float length, float gapAtStart, float gapAtEnd)
        {
            float from = gapAtStart > 0f ? FenceNodeClear : 0f, to = length - (gapAtEnd > 0f ? FenceNodeClear : 0f);
            if (to - from < FenceSpacing) return null;
            return (from, to);
        }

        /// <summary>Where the fence posts stand along a span, metres from the segment's start: an end post, then evenly.</summary>
        public static List<float> FencePosts((float from, float to) span)
        {
            var posts = new List<float>();
            int spans = Math.Max(1, (int)Math.Ceiling((span.to - span.from) / FenceSpacing));
            for (int i = 0; i <= spans; i++) posts.Add(span.from + (span.to - span.from) * i / spans);
            return posts;
        }

        /// <summary>Distance of the fence from the track's centre line, metres, for a section of this half width: just inside its edge.</summary>
        public static float FenceOffset(float sectionHalfWidth) => Math.Max(0f, sectionHalfWidth - FenceInset);

        /// <summary>
        /// The length of the gap a junction leaves in the conductor rail for the line's own switch (#1150): both
        /// halves together, for the switch a line of this kind and speed (m/s) gets (<see cref="RailSwitches.ForLine"/>).
        /// </summary>
        public static float JunctionGap(RailKind kind, float lineSpeed, RailRules rules = null)
        {
            SwitchSize? size = RailSwitches.Of(RailSwitches.ForLine(kind, lineSpeed, false, rules));
            return 2f * HalfGapAt(3, true, size?.Length ?? 0f);
        }

        /// <summary>Whether a gap of this length (both halves together) could leave the shortest train without power.</summary>
        public static bool GapTooLong(float gapMetres) => gapMetres > ShortestShoeSpread;

        /// <summary>
        /// The fourth rail (#1150), the return rail of a four-rail system such as the London Underground's:
        /// it lies on insulators midway between the running rails, its top this far above theirs, metres.
        /// </summary>
        public const float ReturnRailTopAboveRunningRail = 0.038f;

        /// <summary>Distance of the fourth rail's centre from the track centre, metres: none, it lies midway between the running rails.</summary>
        public const float ReturnRailOffset = 0f;

        /// <summary>
        /// Where a fourth rail lies along a segment (#1150): the same lengths as the conductor rail's, with the
        /// same gaps and ramps at junctions, since a shoe on it would foul the crossing's frog just the same.
        /// </summary>
        public static List<ThirdRailPiece> ReturnRailPieces(float length, float gapAtStart, float gapAtEnd) => Pieces(length, gapAtStart, gapAtEnd);

        /// <summary>
        /// Track for rubber-tyred trains (#1189), as on the Paris metro: a rolling track (piste) for the
        /// tyres outside each running rail, its centre this far from the track's centre, metres (the
        /// pistes about 1.98 m apart), and this wide; its top level with the rails', so the steel
        /// safety wheels clear the rails until a tyre fails or the train crosses points.
        /// </summary>
        public const float PisteOffset = 0.99f, PisteWidth = 0.38f, PisteDepth = 0.12f;

        /// <summary>
        /// Its guide bars (#1189): one outside each piste on insulators, about 2.5 m apart, their middle
        /// this far above the rails, metres. The train's horizontal guide wheels run against them and
        /// its shoes draw the current from them, so they stand in for a conductor rail.
        /// </summary>
        public const float GuideBarOffset = 1.25f, GuideBarCentreAboveRunningRail = 0.25f, GuideBarWidth = 0.08f, GuideBarHeight = 0.16f;

        /// <summary>The inner edge of a piste, from the track's centre, metres: it must lie beyond the running rail's head.</summary>
        public static float PisteInnerEdge => PisteOffset - PisteWidth * 0.5f;

        /// <summary>Where the pistes and guide bars lie along a segment (#1189): broken at junctions as a conductor rail is, the train crossing the points on its steel wheels.</summary>
        public static List<ThirdRailPiece> RubberTyredPieces(float length, float gapAtStart, float gapAtEnd) => Pieces(length, gapAtStart, gapAtEnd);

        /// <summary>The conductor rail's centre height above the track's rail level (<see cref="TopAboveRunningRail"/> is its top), metres.</summary>
        public static float RailCentreHeight => TopAboveRunningRail - ConductorHeight * 0.5f;

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        // ---------------------------------------------------------------- #1177: the contact, and sides per stretch

        /// <summary>The contact's word, in a ruleset's <c>third_rail_contact</c> and the rail tool's words.</summary>
        public static string ContactWord(ThirdRailContact contact) => contact switch
        {
            ThirdRailContact.Side => "side",
            ThirdRailContact.Bottom => "bottom",
            _ => "top",
        };

        /// <summary>A contact from its word (<see cref="ContactWord"/>), any case.</summary>
        public static bool TryParseContact(string word, out ThirdRailContact contact)
        {
            foreach (ThirdRailContact c in new[] { ThirdRailContact.Top, ThirdRailContact.Side, ThirdRailContact.Bottom })
            {
                if (string.Equals(ContactWord(c), word?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    contact = c;
                    return true;
                }
            }

            contact = ThirdRailContact.Top;
            return false;
        }

        /// <summary>The side's word, as a ruleset's <c>third_rail_side</c> has it.</summary>
        public static string SideWord(ThirdRailPlacement side) => side switch
        {
            ThirdRailPlacement.Inner => "inner",
            ThirdRailPlacement.Left => "left",
            ThirdRailPlacement.Right => "right",
            ThirdRailPlacement.AwayFromPlatform => "away-from-platform",
            _ => "outer",
        };

        /// <summary>A side from its word (<see cref="SideWord"/>), any case.</summary>
        public static bool TryParseSide(string word, out ThirdRailPlacement side)
        {
            foreach (ThirdRailPlacement p in (ThirdRailPlacement[])Enum.GetValues(typeof(ThirdRailPlacement)))
            {
                if (string.Equals(SideWord(p), word?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    side = p;
                    return true;
                }
            }

            side = ThirdRailPlacement.Outer;
            return false;
        }

        /// <summary>The bottom-contact rail's top above the running rails' top, metres: it hangs higher, the shoe pressing up under it.</summary>
        public const float BottomContactTopAboveRunningRail = 0.2f;

        /// <summary>The conductor rail's top above the running rails' top for a contact, metres (#1177).</summary>
        public static float TopAbove(ThirdRailContact contact) => contact == ThirdRailContact.Bottom ? BottomContactTopAboveRunningRail : TopAboveRunningRail;

        /// <summary>
        /// The cover over a conductor rail (#1177), relative to the rail: its middle <see cref="CoverShape.Outward"/> metres from the rail's
        /// middle away from the track, <see cref="CoverShape.Width"/> wide, its underside <see cref="CoverShape.Above"/> over the rail's top,
        /// <see cref="CoverShape.Thickness"/> thick; <see cref="CoverShape.Skirt"/> metres of hood hanging down its outer edge (bottom contact).
        /// </summary>
        public readonly struct CoverShape
        {
            public readonly float Outward, Width, Above, Thickness, Skirt;

            public CoverShape(float outward, float width, float above, float thickness, float skirt)
            {
                Outward = outward;
                Width = width;
                Above = above;
                Thickness = thickness;
                Skirt = skirt;
            }
        }

        /// <summary>
        /// The cover a contact needs (#1177): top contact a board held over the rail and reaching past its outer side, the shoe
        /// sliding on the rail's top beneath it; side contact a board lying on the rail's top, the shoe pressing on its track
        /// side; bottom contact a hood over the top and down the outer side, the shoe running under the rail.
        /// </summary>
        public static CoverShape CoverFor(ThirdRailContact contact)
        {
            float half = ConductorWidth * 0.5f;
            switch (contact)
            {
                case ThirdRailContact.Side:
                    return new CoverShape(0.02f, ConductorWidth + 0.08f, 0.005f, CoverThickness, 0f);
                case ThirdRailContact.Bottom:
                    return new CoverShape(0.01f, ConductorWidth + 0.06f, 0.01f, CoverThickness, ConductorHeight + 0.02f);
                default:
                    return new CoverShape((half + CoverOverhang) * 0.5f, half + CoverOverhang, CoverAbove, CoverThickness, 0f);
            }
        }

        /// <summary>
        /// How far ahead of a platform's end the rail has already moved to the side away from it (#1177), metres: a train
        /// standing at the platform with its last car past the end still has its shoes on the rail.
        /// </summary>
        public const float PlatformApproach = 10f;

        /// <summary>Half the gap where the rail changes sides along a stretch (#1177), metres: a ramp down, a short clear stretch, a ramp up.</summary>
        public const float SideChangeHalfGap = RampLength + 0.6f;

        /// <summary>A length of conductor rail and the side of its track it lies, -1 left and +1 right (#1177).</summary>
        public readonly struct SidedPiece
        {
            public readonly ThirdRailPiece Piece;
            public readonly int Side;

            public SidedPiece(ThirdRailPiece piece, int side)
            {
                Piece = piece;
                Side = side;
            }
        }

        /// <summary>
        /// The conductor rail along one track of a segment by the away-from-platform rule (#1177): on <paramref name="usualSide"/>
        /// (the outer side, say), but along each platform beside the track (from, to: metres along the segment; side: -1 left,
        /// +1 right of the track) and <see cref="PlatformApproach"/> beyond its ends on the side away from it. Where the side
        /// changes the rail stops in a gap of 2 × <see cref="SideChangeHalfGap"/>, ramped at both ends as at a junction;
        /// <paramref name="pieces"/> are the rail's lengths before that (<see cref="Pieces"/>). A platform on both sides
        /// of the track leaves the rail where it was.
        /// </summary>
        public static List<SidedPiece> AwayFromPlatforms(List<ThirdRailPiece> pieces, int usualSide, IReadOnlyList<(float from, float to, int side)> platforms)
        {
            var result = new List<SidedPiece>();
            // Where along the segment the rail wants to be on the other side: the platforms' spans with their approaches, merged.
            var spans = new List<(float from, float to, int side)>();
            if (platforms != null)
            {
                foreach ((float from, float to, int side) in platforms)
                {
                    if (side == 0) continue;
                    spans.Add((Math.Min(from, to) - PlatformApproach, Math.Max(from, to) + PlatformApproach, -Math.Sign(side)));
                }
            }

            spans.Sort((a, b) => a.from.CompareTo(b.from));
            var merged = new List<(float from, float to, int side)>();
            foreach ((float from, float to, int side) span in spans)
            {
                if (merged.Count > 0 && span.from <= merged[merged.Count - 1].to)
                {
                    (float f, float t, int s) last = merged[merged.Count - 1];
                    // Platforms on both sides: the rail stays where it usually is there.
                    merged[merged.Count - 1] = (last.f, Math.Max(last.t, span.to), last.s == span.side ? last.s : usualSide);
                }
                else
                {
                    merged.Add(span);
                }
            }

            foreach (ThirdRailPiece piece in pieces)
            {
                // The places along the piece where the side changes, and the side after each.
                var cuts = new List<(float at, int after)>();
                int side = SideAt(merged, usualSide, piece.From);
                foreach ((float from, float to, int s) in merged)
                {
                    if (s == usualSide) continue;
                    if (from > piece.From && from < piece.To) cuts.Add((from, s));
                    if (to > piece.From && to < piece.To) cuts.Add((to, SideAt(merged, usualSide, to + 1e-3f)));
                }

                cuts.Sort((a, b) => a.at.CompareTo(b.at));
                float start = piece.From;
                bool rampStart = piece.RampAtFrom;
                foreach ((float at, int after) in cuts)
                {
                    if (after == side) continue;
                    AddSided(result, start, at - SideChangeHalfGap, rampStart, true, side);
                    start = at + SideChangeHalfGap;
                    rampStart = true;
                    side = after;
                }

                AddSided(result, start, piece.To, rampStart, piece.RampAtTo, side);
            }

            return result;
        }

        static int SideAt(List<(float from, float to, int side)> spans, int usualSide, float at)
        {
            foreach ((float from, float to, int side) in spans)
            {
                if (at >= from && at <= to) return side;
            }

            return usualSide;
        }

        static void AddSided(List<SidedPiece> result, float from, float to, bool rampFrom, bool rampTo, int side)
        {
            // As Pieces: a stub too short for its ramps is left out.
            if (to - from < 2f * RampLength) return;
            result.Add(new SidedPiece(new ThirdRailPiece(from, to, rampFrom, rampTo), side));
        }

        /// <summary>The least distance between two neighbouring tracks, metres, given their offsets across the section; a large one for a single track.</summary>
        public static float LeastSpacing(IReadOnlyList<float> trackOffsets)
        {
            float least = float.MaxValue;
            for (int i = 0; i < trackOffsets.Count; i++)
            {
                for (int j = i + 1; j < trackOffsets.Count; j++)
                {
                    least = Math.Min(least, Math.Abs(trackOffsets[i] - trackOffsets[j]));
                }
            }

            return least;
        }
    }
}
