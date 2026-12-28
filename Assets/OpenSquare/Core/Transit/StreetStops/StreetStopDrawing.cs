using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a drawn street stop is drawn from (#1550, #1561, #1569): its record as it was built, in metres along and across its street.</summary>
    public struct StreetStopLook
    {
        public StreetStopLayout Layout;
        public StreetStopServes Serves;
        public int Strip;
        public int Side;
        public int Runs;
        public float From, To;

        /// <summary>The platform's middle across the street and its width (a cape, island or median; the waiting room at the kerb).</summary>
        public float Across, PlatformWidth;

        /// <summary>How high the boarding stands over the road, m; 0 for a plain kerb, or a platform with no height of its own (drawn as its model is).</summary>
        public float Height;

        /// <summary>Each ramp beyond an end of the boarding, m; 0 for none.</summary>
        public float RampMetres;

        /// <summary>How wide the raised strip at a kerb is (the region's ramp width), m.</summary>
        public float KerbWidth;

        /// <summary>The road raised from the kerb to the track, m wide; 0 for none.</summary>
        public float RaisedRoadWidth;

        /// <summary>The parking lane built over, −1 for none.</summary>
        public int ParkingStrip;

        /// <summary>A tram stop signal holds the lanes before the track.</summary>
        public bool HoldSignal;

        public readonly float RaisedFrom => From - RampMetres;
        public readonly float RaisedTo => To + RampMetres;
        public readonly bool Trams => (Serves & StreetStopServes.Trams) != 0;

        /// <summary>A cape, island or median with a height of its own: its platform is drawn with the road, at that height, and its model stands on it.</summary>
        public readonly bool RaisedPlatform => Layout != StreetStopLayout.Kerbside && Height > 0f;
    }

    /// <summary>What a raised piece of a stop is laid in.</summary>
    public enum StopPaving : byte
    {
        /// <summary>The platform, the raised pavement and the ramps.</summary>
        Pavement,
        /// <summary>The kerbstones along the vehicles' side.</summary>
        Kerb,
        /// <summary>The road raised between the kerb and the track.</summary>
        Road,
        /// <summary>The tactile strip behind the kerbstones.</summary>
        Tactile,
    }

    /// <summary>
    /// A raised piece of a stop: a block along the street from <see cref="From"/> to <see cref="To"/> and across it from
    /// <see cref="Left"/> to <see cref="Right"/> (metres right of the centre line), its top rising evenly from
    /// <see cref="TopFrom"/> to <see cref="TopTo"/> and its sides going down to <see cref="Bottom"/>: metres over the road.
    /// </summary>
    public readonly struct StopBlock
    {
        public readonly float From, To, Left, Right, TopFrom, TopTo, Bottom;
        public readonly StopPaving Paving;

        public StopBlock(float from, float to, float a, float b, float topFrom, float topTo, float bottom, StopPaving paving)
        {
            From = from;
            To = to;
            Left = Math.Min(a, b);
            Right = Math.Max(a, b);
            TopFrom = topFrom;
            TopTo = topTo;
            Bottom = bottom;
            Paving = paving;
        }

        /// <summary>The top's height at a place along, m over the road.</summary>
        public float TopAt(float along) => To - From < 1e-4f ? TopTo : TopFrom + (TopTo - TopFrom) * Math.Max(0f, Math.Min(1f, (along - From) / (To - From)));
    }

    /// <summary>A painted rectangle of a stop's box: along the street and across it, metres; it moves over with the lane of <see cref="Strip"/>.</summary>
    public readonly struct StopPaint
    {
        public readonly float From, To, Left, Right;
        public readonly int Strip;

        public StopPaint(float from, float to, float a, float b, int strip)
        {
            From = Math.Min(from, to);
            To = Math.Max(from, to);
            Left = Math.Min(a, b);
            Right = Math.Max(a, b);
            Strip = strip;
        }
    }

    /// <summary>A tram stop signal over the lanes it holds one way: its mast on the pavement, and the middle of each held lane its arm reaches.</summary>
    public sealed class StopSignal
    {
        /// <summary>Metres along the street, where the heads hang.</summary>
        public float Along;

        /// <summary>The mast's place across the street, m right of the centre line.</summary>
        public float Mast;

        /// <summary>The way the held traffic runs: +1 with the street, −1 against it. The heads face it.</summary>
        public int Runs;

        /// <summary>The middles of the held lanes, m right of the centre line.</summary>
        public readonly List<float> Heads = new List<float>();
    }

    /// <summary>
    /// The geometry of drawn street stops (#1550 the bus stop box, #1561 the raised kerb, ramps, raised road, build-out,
    /// platforms and stop signal, #1569 the box on a tram track buses call at), in metres along and across the street and
    /// over the road. Unity-free: <c>RoadMeshBuilder.StreetStops.cs</c> lays it along the street's curve.
    /// </summary>
    public static class StreetStopDrawing
    {
        /// <summary>The pavement over the road, m (<c>RoadMeshBuilder.PavementY</c> less <c>AsphaltY</c>).</summary>
        public const float PavementRise = RoadSurfaceLevels.Kerb;

        /// <summary>A ramp's foot stands this far over what it comes down to, m, so the two never flicker.</summary>
        public const float Lip = 0.02f;

        /// <summary>The kerbstones' width, and the tactile strip's place behind the edge, m.</summary>
        public const float KerbStone = 0.25f, TactileFrom = 0.5f, TactileTo = 0.9f, TactileRise = 0.01f;

        /// <summary>The paint's width, the bars', and how far a line lies in from the lane's edge (clear of the lane line on it), m.</summary>
        public const float LineWidth = 0.16f, BarWidth = 0.2f, LineInset = 0.12f;

        /// <summary>The box's dashes and the gaps between them, m.</summary>
        public const float Dash = 1f, Gap = 1f;

        /// <summary>Paint keeps this far from a rail's middle, m.</summary>
        public const float RailClear = 0.12f;

        /// <summary>The word BUS: its length along the lane, its greatest width, and the narrowest it is still painted, m.</summary>
        public const float WordLength = 2.4f, WordWidth = 1.8f, WordLeast = 0.5f;

        /// <summary>How far before the raised stretch the stop signal stands, and its mast in from the kerb, m.</summary>
        public const float SignalBefore = 1f, MastFromKerb = 0.5f;

        /// <summary>The road's surface over the ground a stop's models stand on, m (<c>RoadMeshBuilder.AsphaltY</c>).</summary>
        public const float RoadRise = RoadSurfaceLevels.Carriageway;

        /// <summary>
        /// How far a stop's model is lifted so that its own platform, <paramref name="modelTop"/> m high, lies just under the
        /// one drawn with the road at the stop's height, and what stands on it stands on that; 0 where none is drawn.
        /// </summary>
        public static float ModelLift(in StreetStopLook stop, float modelTop) => stop.RaisedPlatform ? RoadRise + stop.Height - modelTop - 0.004f : 0f;

        // ---- raised pieces ---------------------------------------------------------------------------------------

        /// <summary>The raised pieces of a stop: none for a plain kerb or a platform without a height of its own.</summary>
        public static void Blocks(CrossSection section, in StreetStopLook stop, List<StopBlock> into)
        {
            if (section == null || !(stop.Height > 0f) || !(stop.To > stop.From)) return;
            if (stop.Layout == StreetStopLayout.Kerbside) KerbBlocks(section, stop, into);
            else PlatformBlocks(section, stop, into);
        }

        /// <summary>
        /// At the kerb (#1403): the pavement brought out over the parking lane taken, level with it; the strip along the
        /// kerb raised over the boarding, with a ramp down to the pavement beyond each end; and the road raised from the
        /// kerb to the track, with a ramp for the traffic at each end.
        /// </summary>
        static void KerbBlocks(CrossSection section, in StreetStopLook stop, List<StopBlock> into)
        {
            int s = stop.Side >= 0 ? 1 : -1;
            float outer = OuterKerb(section, s), kerb = outer;
            float from = stop.RaisedFrom, to = stop.RaisedTo;
            if (stop.ParkingStrip >= 0 && stop.ParkingStrip < section.Lanes.Count)
            {
                float2 parking = section.LaneEdges(stop.ParkingStrip);
                kerb = s > 0 ? parking.x : parking.y;
                into.Add(new StopBlock(from, to, kerb, outer, PavementRise, PavementRise, 0f, StopPaving.Pavement));
            }

            float width = Math.Min(stop.KerbWidth, stop.PlatformWidth);
            if (stop.Height > PavementRise + Lip && width > KerbStone)
            {
                Deck(stop, kerb, kerb + s * width, PavementRise + Lip * 0.5f, 0f, into);
            }

            if (stop.RaisedRoadWidth > 0.01f)
            {
                float track = kerb - s * stop.RaisedRoadWidth;
                into.Add(new StopBlock(stop.From, stop.To, track, kerb, stop.Height, stop.Height, 0f, StopPaving.Road));
                Ramps(stop, track, kerb, Lip, 0f, StopPaving.Road, into);
            }
        }

        /// <summary>
        /// In the street: the platform at its height along the whole boarding, with a ramp beyond each end. A cape's ramps
        /// come down to the pavement it is part of, a bus median's to the median, an island's to the road.
        /// </summary>
        static void PlatformBlocks(CrossSection section, in StreetStopLook stop, List<StopBlock> into)
        {
            float half = stop.PlatformWidth * 0.5f;
            if (!(half > KerbStone)) return;
            bool raisedFoot = stop.Layout == StreetStopLayout.Cape || (stop.Layout == StreetStopLayout.Median && !stop.Trams);
            float foot = Math.Min(stop.Height, raisedFoot ? PavementRise + Lip * 0.5f : Lip);
            // The vehicles' side is the one the boarding looks to: the lane or track lies on the other side of the platform from Side.
            int s = stop.Side >= 0 ? 1 : -1;
            Deck(stop, stop.Across - s * half, stop.Across + s * half, foot, 0f, into);
        }

        /// <summary>A raised stretch from its vehicles' edge to its back: kerbstones, the tactile strip (not on an island, whose model has its own), the paving and a ramp beyond each end.</summary>
        static void Deck(in StreetStopLook stop, float edge, float back, float foot, float bottom, List<StopBlock> into)
        {
            int s = back >= edge ? 1 : -1;
            float h = stop.Height;
            bool both = stop.Layout == StreetStopLayout.Median && stop.Trams; // tracks on both sides
            float inner = edge + s * KerbStone, end = both ? back - s * KerbStone : back;
            into.Add(new StopBlock(stop.From, stop.To, edge, inner, h, h, bottom, StopPaving.Kerb));
            if (both) into.Add(new StopBlock(stop.From, stop.To, end, back, h, h, bottom, StopPaving.Kerb));
            into.Add(new StopBlock(stop.From, stop.To, inner, end, h, h, bottom, StopPaving.Pavement));
            bool tactile = stop.Layout == StreetStopLayout.Kerbside || stop.Layout == StreetStopLayout.Cape || !stop.Trams;
            if (tactile && Math.Abs(back - edge) > TactileTo)
            {
                into.Add(new StopBlock(stop.From, stop.To, edge + s * TactileFrom, edge + s * TactileTo, h + TactileRise, h + TactileRise, h, StopPaving.Tactile));
            }

            Ramps(stop, edge, back, foot, bottom, StopPaving.Pavement, into);
        }

        static void Ramps(in StreetStopLook stop, float a, float b, float foot, float bottom, StopPaving paving, List<StopBlock> into)
        {
            if (!(stop.RampMetres > 0f)) return;
            into.Add(new StopBlock(stop.RaisedFrom, stop.From, a, b, foot, stop.Height, bottom, paving));
            into.Add(new StopBlock(stop.To, stop.RaisedTo, a, b, stop.Height, foot, bottom, paving));
        }

        /// <summary>The kerb on a side of the street as it was built: the outer edge of its outermost lane, track, cycle or parking strip.</summary>
        public static float OuterKerb(CrossSection section, int side)
        {
            int n = section.Lanes.Count;
            for (int k = 0; k < n; k++)
            {
                int i = side > 0 ? n - 1 - k : k;
                LaneType t = section.Lanes[i].Type;
                if (t.IsWalkable() || t == LaneType.Planting || t == LaneType.Median || t == LaneType.Buffer) continue;
                float2 e = section.LaneEdges(i);
                return side > 0 ? e.y : e.x;
            }

            return 0f;
        }

        /// <summary>How high the road raised at a kerbside tram stop stands at a place of its street, m; 0 off it. Vehicles there are drawn that much higher.</summary>
        public static float RoadRiseAt(CrossSection section, in StreetStopLook stop, float along, float across)
        {
            if (stop.Layout != StreetStopLayout.Kerbside || !(stop.RaisedRoadWidth > 0.01f) || !(stop.Height > 0f)) return 0f;
            if (along <= stop.RaisedFrom || along >= stop.RaisedTo) return 0f;
            int s = stop.Side >= 0 ? 1 : -1;
            float kerb = OuterKerb(section, s);
            if (stop.ParkingStrip >= 0 && stop.ParkingStrip < section.Lanes.Count)
            {
                float2 parking = section.LaneEdges(stop.ParkingStrip);
                kerb = s > 0 ? parking.x : parking.y;
            }

            float track = kerb - s * stop.RaisedRoadWidth;
            if (across < Math.Min(kerb, track) || across > Math.Max(kerb, track)) return 0f;
            if (along >= stop.From && along <= stop.To) return stop.Height;
            float share = along < stop.From ? (along - stop.RaisedFrom) / stop.RampMetres : (stop.RaisedTo - along) / stop.RampMetres;
            return stop.Height * share;
        }

        // ---- paint -----------------------------------------------------------------------------------------------

        /// <summary>
        /// The stop's box on the road: at a bus stop what its plan prices (<see cref="StreetStopPlan.MarkingsOf"/>: a bar
        /// across the lane at each end and a dashed line along its traffic side); where buses call at a tram island or cape
        /// a box on the track they stand in, dashed along both sides, with the word BUS between the rails (#1569). Broken
        /// at the rails. Nothing on surfaces paint does not hold on (grass, ballast, gravel) nor at a stop for trams alone.
        /// </summary>
        public static void Paint(CrossSection section, in StreetStopLook stop, List<StopPaint> into)
        {
            if (section == null || (stop.Serves & StreetStopServes.Buses) == 0 || stop.Strip < 0 || stop.Strip >= section.Lanes.Count) return;
            if (!(stop.To - stop.From > 2f * BarWidth)) return;
            LaneSpec lane = section.Lanes[stop.Strip];
            if (!RoadLineRules.IsPaintable(lane.Surface)) return;
            float2 edges = section.LaneEdges(stop.Strip);
            if (!stop.Trams)
            {
                foreach (StreetStopMarking m in StreetStopPlan.MarkingsOf(section, stop.Strip, stop.Side, stop.From, stop.To))
                {
                    if (m.IsBar)
                    {
                        float inwards = m.From <= stop.From + 1e-3f ? BarWidth : -BarWidth;
                        into.Add(new StopPaint(m.From, m.From + inwards, m.Across, m.AcrossTo + Math.Sign(m.Across - m.AcrossTo) * LineInset, stop.Strip));
                    }
                    else
                    {
                        Dashes(stop, m.Across, m.Across > (edges.x + edges.y) * 0.5f ? -1 : 1, into);
                    }
                }

                return;
            }

            if (lane.Type != LaneType.LightRail) return;
            float middle = (edges.x + edges.y) * 0.5f;
            List<float> rails = Rails(section, stop.Strip, middle);
            foreach ((float a, float b) in new[] { (stop.From, stop.From + BarWidth), (stop.To - BarWidth, stop.To) })
            {
                float at = edges.x + LineInset;
                foreach (float rail in rails)
                {
                    if (rail - RailClear > at) into.Add(new StopPaint(a, b, at, rail - RailClear, stop.Strip));
                    at = Math.Max(at, rail + RailClear);
                }

                if (edges.y - LineInset > at) into.Add(new StopPaint(a, b, at, edges.y - LineInset, stop.Strip));
            }

            Dashes(stop, edges.x, 1, into);
            Dashes(stop, edges.y, -1, into);
            Word(stop, middle, rails, edges.y - edges.x, into);
        }

        /// <summary>Dashes along the boarding between its bars, just inside a lane's edge (<paramref name="inwards"/>: which way into the lane).</summary>
        static void Dashes(in StreetStopLook stop, float edge, int inwards, List<StopPaint> into)
        {
            var spans = new List<(float from, float to)>();
            float from = stop.From + BarWidth;
            RoadLineRules.Dashes(stop.To - BarWidth - from, Dash, Gap, spans);
            foreach ((float a, float b) in spans)
            {
                into.Add(new StopPaint(from + a, from + b, edge + inwards * LineInset, edge + inwards * (LineInset + LineWidth), stop.Strip));
            }
        }

        /// <summary>The middles of a tram strip's rails across the street, left to right (one for a central guide rail).</summary>
        static List<float> Rails(CrossSection section, int strip, float middle)
        {
            var rails = new List<float>();
            if (Rail.CentralRail.Is(section.TrackGaugeMm))
            {
                rails.Add(middle);
                return rails;
            }

            float gauge = Rail.TrackGauges.OrStandard(section.TrackGaugeMm) / 1000f;
            foreach (float x in Rail.TramForms.RailOffsets(gauge, section.TramForm(strip))) rails.Add(middle + x);
            return rails;
        }

        // The letters as strokes in a square 1 by 1, x to the reader's right and y away from them.
        static readonly (float x0, float y0, float x1, float y1)[][] s_Bus =
        {
            new[] { (0f, 0f, 0.25f, 1f), (0.25f, 0f, 0.9f, 0.16f), (0.25f, 0.42f, 0.9f, 0.58f), (0.25f, 0.84f, 0.9f, 1f), (0.75f, 0.16f, 1f, 0.42f), (0.75f, 0.58f, 1f, 0.84f) },
            new[] { (0f, 0.16f, 0.25f, 1f), (0.75f, 0.16f, 1f, 1f), (0.1f, 0f, 0.9f, 0.16f) },
            new[] { (0f, 0f, 0.9f, 0.16f), (0.75f, 0.16f, 1f, 0.42f), (0.1f, 0.42f, 0.9f, 0.58f), (0f, 0.58f, 0.25f, 0.84f), (0.1f, 0.84f, 1f, 1f) },
        };

        /// <summary>The word BUS in the widest room between the rails (the whole track beside none), in the middle of the boarding, read by the drivers who come up to it.</summary>
        static void Word(in StreetStopLook stop, float middle, List<float> rails, float laneWidth, List<StopPaint> into)
        {
            if (rails.Count < 2) return; // a central guide rail runs through where it would lie
            float at = middle, room = 0f;
            for (int i = 1; i < rails.Count; i++)
            {
                float between = rails[i] - rails[i - 1] - 2f * RailClear;
                if (between <= room) continue;
                room = between;
                at = (rails[i] + rails[i - 1]) * 0.5f;
            }

            float width = Math.Min(WordWidth, Math.Min(room - 0.1f, laneWidth - 1f));
            if (width < WordLeast || stop.To - stop.From < WordLength + 2f) return;
            int d = stop.Runs >= 0 ? 1 : -1;
            float mid = (stop.From + stop.To) * 0.5f, letter = width / 3.5f, step = letter * 1.25f;
            for (int k = 0; k < s_Bus.Length; k++)
            {
                float left = -width * 0.5f + k * step;
                foreach ((float x0, float y0, float x1, float y1) in s_Bus[k])
                {
                    into.Add(new StopPaint(mid + d * (y0 - 0.5f) * WordLength, mid + d * (y1 - 0.5f) * WordLength,
                        at + d * (left + x0 * letter), at + d * (left + x1 * letter), stop.Strip));
                }
            }
        }

        // ---- the stop signal -------------------------------------------------------------------------------------

        /// <summary>
        /// The tram stop signals of a kerbside stop that holds its traffic (#1403, C1): for each way the held lanes run, a
        /// mast on the pavement where that traffic comes up to the raised stretch and a head over the middle of each held
        /// lane. None without the signal.
        /// </summary>
        public static List<StopSignal> Signals(CrossSection section, in StreetStopLook stop, TrafficSide road, TrafficSide tram)
        {
            var result = new List<StopSignal>();
            if (section == null || !stop.HoldSignal || stop.Layout != StreetStopLayout.Kerbside || stop.Strip < 0 || stop.Strip >= section.Lanes.Count) return result;
            int s = stop.Side >= 0 ? 1 : -1;
            foreach (int runs in new[] { 1, -1 })
            {
                StopSignal signal = null;
                for (int i = stop.Strip + s; i >= 0 && i < section.Lanes.Count; i += s)
                {
                    LaneType t = section.Lanes[i].Type;
                    if (t != LaneType.Driving && t != LaneType.Bus && t != LaneType.SharedLeftTurn) continue;
                    int way = StreetStopPlan.RunsOf(section, i, road, tram);
                    if (way != 0 && way != runs) continue;
                    signal ??= new StopSignal
                    {
                        Runs = runs,
                        Along = runs > 0 ? stop.RaisedFrom - SignalBefore : stop.RaisedTo + SignalBefore,
                        Mast = OuterKerb(section, s) + s * MastFromKerb,
                    };
                    signal.Heads.Add(section.LaneOffset(i));
                }

                if (signal != null) result.Add(signal);
            }

            return result;
        }
    }
}
