using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// How far a two-deck tunnel needs, from each mouth, to put one carriageway over the other (#1679). Outside
    /// the two run side by side at one height. Going in, the upper one first climbs beside the lower one until a
    /// vehicle fits under it (<see cref="RiseStart"/>), then both move across onto the tunnel's axis
    /// (<see cref="Move"/>); at the other mouth the same backwards.
    /// </summary>
    public struct DeckRuns
    {
        /// <summary>Metres the upper carriageway takes to climb at the start, and to come down at the end.</summary>
        public float RiseStart, RiseEnd;

        /// <summary>Metres both take to move across, at each mouth.</summary>
        public float Move;

        /// <summary>The whole tunnel, metres.</summary>
        public float Length;

        public readonly float Needed => RiseStart + RiseEnd + 2f * Move;
        public readonly bool Fits => Needed <= Length + 0.01f;
    }

    /// <summary>
    /// Where the carriageways of one segment of a two-deck tunnel run (#1679): the forward one on the lower deck, the
    /// backward one on the upper. The lane network places its lanes with it (<see cref="NetLane.Path"/>), so
    /// traffic, picking and the drawn road agree. A tunnel may be several segments end to end (it bends under a
    /// river); the decks go on from one to the next, and only its mouths have ramps.
    /// </summary>
    public sealed class DeckLayout
    {
        /// <summary>The upper road surface above the lower one, the upper deck's thickness, and the tallest vehicle let in.</summary>
        public readonly float Rise, Slab, HeightLimit;

        /// <summary>The ramps, over the whole tunnel.</summary>
        public readonly DeckRuns Runs;

        /// <summary>Metres of the tunnel before this segment, and the segment's own length.</summary>
        public readonly float Before, Length;

        /// <summary>Middle of the carriageway each way, sideways from the road's centre line where they run side by side.</summary>
        public readonly float LowerCentre, UpperCentre;

        /// <summary>First and last strip of the cross-section on each deck.</summary>
        readonly int m_LowerFirst, m_LowerLast, m_UpperFirst, m_UpperLast;

        /// <summary>Strips of the cross-section it was made for.</summary>
        public readonly int StripCount;

        /// <summary>The carriageways are side by side at the segment's start or end: a mouth of the tunnel.</summary>
        public bool OpensAtStart => Before <= 0.01f;
        public bool OpensAtEnd => Before + Length >= Runs.Length - 0.01f;

        DeckLayout(in TunnelSection bores, in DeckRuns runs, float before, float length, in Carriageways c, int strips)
        {
            Rise = bores.DeckRise;
            Slab = bores.DeckSlab;
            HeightLimit = bores.HeightLimit;
            // A tunnel too short for its ramps (its road was cut or widened after it was built) has them shortened.
            float scale = runs.Fits ? 1f : runs.Length / math.max(1e-3f, runs.Needed);
            Runs = new DeckRuns { RiseStart = runs.RiseStart * scale, RiseEnd = runs.RiseEnd * scale, Move = runs.Move * scale, Length = runs.Length };
            Before = before;
            Length = length;
            LowerCentre = c.LowerCentre;
            UpperCentre = c.UpperCentre;
            m_LowerFirst = c.LowerFirst;
            m_LowerLast = c.LowerLast;
            m_UpperFirst = c.UpperFirst;
            m_UpperLast = c.UpperLast;
            StripCount = strips;
        }

        /// <summary>The decks of a segment <paramref name="length"/> metres long, <paramref name="before"/> metres into the tunnel; null when its road cannot have two.</summary>
        public static DeckLayout Of(CrossSection road, in TunnelSection bores, in DeckRuns runs, float before, float length) =>
            bores.Decks > 1 && TunnelDecks.TryCarriageways(road, out Carriageways c) ? new DeckLayout(bores, runs, before, length, c, road.Lanes.Count) : null;

        /// <summary>Whether a strip is on the upper deck. Strips beside a carriageway go with the nearer one.</summary>
        public bool OnUpper(int strip)
        {
            int toLower = strip < m_LowerFirst ? m_LowerFirst - strip : math.max(0, strip - m_LowerLast);
            int toUpper = strip < m_UpperFirst ? m_UpperFirst - strip : math.max(0, strip - m_UpperLast);
            return toUpper < toLower;
        }

        /// <summary>How far a deck is from where its carriageway runs outside, at a distance along the segment: sideways (right positive) and up.</summary>
        public void ShiftAt(bool upper, float along, out float sideways, out float up) => ShiftAt(upper, along, out sideways, out up, out _, out _);

        void ShiftAt(bool upper, float along, out float sideways, out float up, out float sidewaysSlope, out float upSlope)
        {
            float s = Before + along;
            Blend(s, Runs.RiseStart, Runs.Move, out float a, out float da);
            Blend(Runs.Length - s, Runs.RiseEnd, Runs.Move, out float b, out float db);
            float centre = upper ? UpperCentre : LowerCentre;
            bool first = a <= b;
            sideways = -centre * (first ? a : b);
            sidewaysSlope = -centre * (first ? da : -db);
            up = upSlope = 0f;
            if (!upper) return;
            Blend(s, 0f, Runs.RiseStart, out a, out da);
            Blend(Runs.Length - s, 0f, Runs.RiseEnd, out b, out db);
            first = a <= b;
            up = Rise * (first ? a : b);
            upSlope = Rise * (first ? da : -db);
        }

        /// <summary>0 up to <paramref name="from"/>, then an even curve to 1 over <paramref name="run"/>, with its slope.</summary>
        static void Blend(float s, float from, float run, out float value, out float slope)
        {
            float u = run > 1e-3f ? math.saturate((s - from) / run) : s >= from ? 1f : 0f;
            value = u * u * (3f - 2f * u);
            slope = run > 1e-3f ? 6f * u * (1f - u) / run : 0f;
        }

        /// <summary>
        /// The line <paramref name="offset"/> metres right of a road's centre line, moved onto its deck, from the
        /// segment's start to its end between curve parameters <paramref name="t0"/> and <paramref name="t1"/>:
        /// a piece for each ramp and one between them, joined smoothly.
        /// </summary>
        public Bezier3[] Lines(in Bezier3 road, float t0, float t1, float offset, bool upper)
        {
            var arc = new ArcLength(road, math.max(1f, road.Length() / ArcLength.MaxSteps));
            float scale = Length > 1e-3f ? arc.Length / Length : 1f;   // the layout's metres against this curve's
            float from = arc.DistanceAt(t0), to = arc.DistanceAt(t1);
            var stops = new List<float> { from };
            foreach (float at in new[] { Runs.RiseStart, Runs.RiseStart + Runs.Move, Runs.Length - Runs.RiseEnd - Runs.Move, Runs.Length - Runs.RiseEnd })
            {
                float s = (at - Before) * scale;
                if (s > stops[stops.Count - 1] + 0.5f && s < to - 0.5f) stops.Add(s);
            }

            stops.Add(math.max(to, from));
            var pieces = new Bezier3[stops.Count - 1];
            for (int i = 0; i < pieces.Length; i++)
            {
                float a = stops[i], b = stops[i + 1], third = (b - a) / 3f / scale;
                float ta = i == 0 ? t0 : arc.TAt(a), tb = i == pieces.Length - 1 ? t1 : arc.TAt(b);
                Bezier3 on = road.Sub(ta, tb);
                Bezier3 line = on.Offset(offset);
                float3 right0 = on.Right(0f), right1 = on.Right(1f);
                ShiftAt(upper, a / scale, out float side0, out float up0, out float dSide0, out float dUp0);
                ShiftAt(upper, b / scale, out float side1, out float up1, out float dSide1, out float dUp1);
                line.A += right0 * side0 + new float3(0f, up0, 0f);
                line.B += right0 * (side0 + dSide0 * third) + new float3(0f, up0 + dUp0 * third, 0f);
                line.C += right1 * (side1 - dSide1 * third) + new float3(0f, up1 - dUp1 * third, 0f);
                line.D += right1 * side1 + new float3(0f, up1, 0f);
                pieces[i] = line;
            }

            return pieces;
        }

        /// <summary>The one curve nearest to such pieces, exact at both ends: for what only needs a lane's ends.</summary>
        public static Bezier3 Whole(Bezier3[] pieces, in Bezier3 plain) => plain.WithEnds(pieces[0].A, pieces[pieces.Length - 1].D);

        /// <summary>The pieces the other way round.</summary>
        public static Bezier3[] Reversed(Bezier3[] pieces)
        {
            var back = new Bezier3[pieces.Length];
            for (int i = 0; i < back.Length; i++) back[i] = pieces[pieces.Length - 1 - i].Reversed();
            return back;
        }

        /// <summary>One deck's strips as a road of its own, and how far its middle is right of the whole road's.</summary>
        public CrossSection Deck(CrossSection road, bool upper, out float offset)
        {
            int first = upper ? m_UpperFirst : m_LowerFirst, last = upper ? m_UpperLast : m_LowerLast;
            offset = (road.LaneEdges(first).x + road.LaneEdges(last).y) * 0.5f;
            CrossSection deck = road.Clone();
            deck.Lanes.RemoveRange(last + 1, deck.Lanes.Count - last - 1);
            deck.Lanes.RemoveRange(0, first);
            return deck;
        }

        /// <summary>Changes when anything it draws does.</summary>
        public int Stamp
        {
            get
            {
                uint h = (uint)StripCount;
                foreach (float v in new[] { Rise, Slab, LowerCentre, UpperCentre, Runs.RiseStart, Runs.RiseEnd, Runs.Move, Runs.Length, Before, Length })
                {
                    h = unchecked(h * 31 + math.asuint(v));
                }

                return unchecked((int)h);
            }
        }
    }

    /// <summary>The strips of a divided road that go on each deck, and the middle of each carriageway.</summary>
    public struct Carriageways
    {
        public int LowerFirst, LowerLast, UpperFirst, UpperLast;
        public float LowerCentre, UpperCentre;
    }

    /// <summary>The rules of two-deck tunnels (#1679): which strips go where, how long the ramps are, and who fits.</summary>
    public static class TunnelDecks
    {
        /// <summary>The tightest crest or dip on a ramp, metres: an estimate for the 70 km/h these tunnels allow.</summary>
        public const float LeastCrest = 1_500f;

        /// <summary>The gentlest climb a ramp is worked out with, where the tunnel's own slope leaves no more room.</summary>
        const float LeastRoom = 0.002f;

        /// <summary>
        /// The two carriageways of a road, or false when it has not one clear of the other: all lanes one way
        /// beside all lanes the other way.
        /// </summary>
        public static bool TryCarriageways(CrossSection road, out Carriageways c)
        {
            c = new Carriageways { LowerFirst = -1, LowerLast = -1, UpperFirst = -1, UpperLast = -1 };
            if (road == null) return false;
            for (int i = 0; i < road.Lanes.Count; i++)
            {
                LaneSpec lane = road.Lanes[i];
                bool runs = lane.Type == LaneType.Driving || lane.Type == LaneType.Bus || lane.Type == LaneType.Construction;
                if (!runs || lane.Direction == LaneDirection.Both) continue;
                if (lane.Direction == LaneDirection.Backward)
                {
                    if (c.UpperFirst < 0) c.UpperFirst = i;
                    c.UpperLast = i;
                }
                else
                {
                    if (c.LowerFirst < 0) c.LowerFirst = i;
                    c.LowerLast = i;
                }
            }

            if (c.LowerFirst < 0 || c.UpperFirst < 0 || (c.LowerFirst < c.UpperLast && c.UpperFirst < c.LowerLast)) return false;
            c.LowerCentre = (road.LaneEdges(c.LowerFirst).x + road.LaneEdges(c.LowerLast).y) * 0.5f;
            c.UpperCentre = (road.LaneEdges(c.UpperFirst).x + road.LaneEdges(c.UpperLast).y) * 0.5f;
            return true;
        }

        /// <summary>
        /// The ramps of a tunnel. <paramref name="pieces"/> are its lengths and grades from start to end (uphill
        /// positive): the climb onto the upper deck comes on top of the tunnel's own, within
        /// <paramref name="maxGrade"/>. A tunnel that goes down from its mouths, as most do, has the most room.
        /// </summary>
        public static DeckRuns Runs(IReadOnlyList<(float Length, float Grade)> pieces, float rise, in Carriageways c, float speedKmh, float maxGrade)
        {
            float length = 0f;
            foreach ((float l, float _) in pieces) length += l;
            float across = math.max(math.abs(c.LowerCentre), math.abs(c.UpperCentre));
            return new DeckRuns
            {
                Length = length,
                RiseStart = RiseRun(pieces, rise, maxGrade, fromEnd: false),
                RiseEnd = RiseRun(pieces, rise, maxGrade, fromEnd: true),
                // The length road design gives a lane that moves sideways: speed (km/h) times the root of a third of the metres moved.
                Move = math.max(1f, speedKmh * math.sqrt(across / 3f)),
            };
        }

        /// <summary>
        /// The same within the limits of the road's tunnels (#1763): at the slope it may have at any length or, where that is too
        /// long for the tunnel, at the steeper one of a short ramp.
        /// </summary>
        public static DeckRuns Runs(IReadOnlyList<(float Length, float Grade)> pieces, float rise, in Carriageways c, float speedKmh, in GradeLimits limits)
        {
            DeckRuns runs = Runs(pieces, rise, c, speedKmh, limits.Normal);
            if (runs.Fits || !limits.HasShort) return runs;
            DeckRuns steep = Runs(pieces, rise, c, speedKmh, limits.Short);
            return steep.Fits && math.max(steep.RiseStart, steep.RiseEnd) <= limits.ShortLength ? steep : runs;
        }

        static float RiseRun(IReadOnlyList<(float Length, float Grade)> pieces, float rise, float maxGrade, bool fromEnd)
        {
            float run = math.sqrt(6f * rise * LeastCrest);   // an even curve bends most at its ends: 6 rise / run²
            for (int pass = 0; pass < 4; pass++)
            {
                // The steepest climb, seen from this mouth, that the ramp lies on.
                float climb = float.NegativeInfinity, done = 0f;
                for (int i = 0; i < pieces.Count && done < run; i++)
                {
                    (float length, float grade) = pieces[fromEnd ? pieces.Count - 1 - i : i];
                    if (length > 0f) climb = math.max(climb, fromEnd ? -grade : grade);
                    done += length;
                }

                float room = math.clamp(maxGrade - climb, LeastRoom, maxGrade);
                float next = math.max(run, 1.5f * rise / room);   // and is steepest in its middle: 1.5 rise / run
                if (next <= run) break;
                run = next;
            }

            return run;
        }

        /// <summary>Why a road's tunnel cannot have two decks along this route, in English (translated when shown), or null.</summary>
        public static string Problem(CrossSection road, in TunnelSection bores, IReadOnlyList<(float Length, float Grade)> pieces, in GradeLimits limits, float limitKmh)
        {
            if (bores.Decks < 2) return null;
            if (CarriagewaysProblem(road) is string low) return low;
            TryCarriageways(road, out Carriageways c);
            // TRANSLATORS: Why a tunnel cannot be built. At each end of a tunnel with two decks, the carriageway above has to come down beside the one below
            return Runs(pieces, bores.DeckRise, c, SpeedKmh(road, limitKmh), limits).Fits ? null : Translations.Mark("Too short or too steep for two decks: the upper carriageway has no room to come down beside the lower one.");
        }

        /// <summary>Why a road can never have two decks, whatever its route (#1763), in English (translated when shown), or null.</summary>
        public static string CarriagewaysProblem(CrossSection road)
        {
            foreach (LaneSpec lane in road.Lanes)
            {
                if (lane.Type == LaneType.Bus || lane.Type == LaneType.LightRail || road.Overhead != OverheadWires.None)
                {
                    // TRANSLATORS: Why a tunnel cannot be built. Two decks: one carriageway over the other, each with little height
                    return Translations.Mark("Two decks are too low for buses and trams.");
                }
            }

            // TRANSLATORS: Why a tunnel cannot be built. A divided road keeps its two directions apart
            return TryCarriageways(road, out _) ? null : Translations.Mark("Only a divided road can have one carriageway over the other.");
        }

        /// <summary>The speed its ramps are made for: the road's, or the tunnel's limit where that is lower.</summary>
        public static float SpeedKmh(CrossSection road, float limitKmh) => limitKmh > 0f ? math.min(road.SpeedLimit * 3.6f, limitKmh) : road.SpeedLimit * 3.6f;

        /// <summary>Heights the heavy classes are taken to have, metres: the 4 m most of Europe allows a lorry, and a low-floor city bus.</summary>
        public const float LorryHeight = 4f, BusHeight = 3f;

        /// <summary>
        /// The vehicles a height limit (metres, 0 for none) leaves of those a lane is for. Lorries and buses are
        /// closed out as a lorry ban does it (<see cref="Traffic.LorryBans.AllowedOn"/>); vans drive as cars and
        /// fit under the 2.8 m of the tunnels built like this.
        /// </summary>
        public static VehicleMask AllowedUnder(VehicleMask allowed, float limit)
        {
            if (limit <= 0f) return allowed;
            if (limit < LorryHeight) allowed &= ~VehicleMask.Lorry;
            if (limit < BusHeight) allowed &= ~VehicleMask.Bus;
            return allowed;
        }

        /// <summary>What the card of a tunnel says of its height limit, translated, or null when every vehicle fits.</summary>
        public static string HeightLine(float limit)
        {
            if (limit <= 0f) return null;
            string height = Setup.DisplayUnits.Height(limit);
            return limit < BusHeight
                // TRANSLATORS: On a road tunnel with little height. {0} is a height, "2.8 m"
                ? Translations.T("Vehicles up to {0} high: no lorries or buses.", height)
                // TRANSLATORS: On a road tunnel with little height. {0} is a height, "3.5 m"
                : limit < LorryHeight ? Translations.T("Vehicles up to {0} high: no lorries.", height) : null;
        }

        /// <summary>Why nothing may join a two-deck tunnel between its mouths, in English (translated when shown).</summary>
        // TRANSLATORS: Why a road cannot be built. Two decks: one carriageway over the other, in the same tunnel
        public static readonly string NoJunction = Translations.Mark("No junction inside a tunnel with two decks.");
    }
}
