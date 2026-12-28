using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What a player asks of the bridges of a line that is not a road or track (#1765): the design, null style for the game's own pick, and the piers.</summary>
    public struct BridgeAsk
    {
        public BridgeStyle Style;

        /// <summary>The design within the style's family; not read where the game picks.</summary>
        public BridgeForm Form;

        public BridgePierForm Pier;

        public BridgeAsk(BridgeStyle style, BridgeForm form = BridgeForm.Standard, BridgePierForm pier = BridgePierForm.Auto)
        {
            Style = style;
            Form = form;
            Pier = pier;
        }

        /// <summary>Why a command may not carry these, or null.</summary>
        public readonly string Wrong() =>
            Style > BridgeStyle.VerticalLift ? "BridgeStyle is not a kind of bridge."
            : Style != BridgeStyle.Auto && (Style.Type() is not BridgeType type || BridgeRules.Current.FormOf(type, Form) is not BridgeFormSpec form || form.Form != Form) ? "BridgeForm is not a design."
            : !Enum.IsDefined(typeof(BridgePierForm), Pier) ? "BridgePiers is not a form of piers." : null;

        public readonly bool Chosen => Style != BridgeStyle.Auto;

        public readonly BridgeWish Wish(BridgeLoads loads, int year) => new BridgeWish(Style, Form, Pier, loads, year);
    }

    /// <summary>One bridge of a funicular or a monorail, in metres along the line on the ground plane.</summary>
    public sealed class LineBridgePiece
    {
        public float From, To;

        /// <summary>Not a bridge under the line, but the longer steel beam a monorail runs on there (<see cref="BridgeRules.TrackBeamSpan"/>).</summary>
        public bool TrackBeam;

        /// <summary>Half the width of its deck, or of a monorail's two steel beams together, metres.</summary>
        public float HalfWidth;

        public readonly List<BridgeSpan> Spans = new List<BridgeSpan>();
        public long CostCents;

        public float Length => To - From;
    }

    /// <summary>The bridges of a line as planned, their price, and why they cannot be built.</summary>
    public sealed class LineBridgePlan
    {
        public readonly List<LineBridgePiece> Pieces = new List<LineBridgePiece>();

        /// <summary>The longest stretch no pier may stand in, and whether the line is straight there: what the designs are offered by.</summary>
        public float LongestGap;
        public bool GapStraight = true;

        /// <summary>What is wrong with one of them, or null.</summary>
        public BridgeIssue? Issue;

        /// <summary>Why there can be none here, whatever the spans (English, marked for translation), or null.</summary>
        public string Refusal;

        /// <summary>Why it cannot be built, for the player, or null.</summary>
        public string Problem => Refusal ?? (Issue is BridgeIssue issue ? BuildProblemText.BridgeSentence(issue, true, null) : null);

        public float Length
        {
            get
            {
                float metres = 0f;
                foreach (LineBridgePiece p in Pieces) metres += p.Length;
                return metres;
            }
        }

        public long CostCents
        {
            get
            {
                long cents = 0;
                foreach (LineBridgePiece p in Pieces) cents += p.CostCents;
                return cents;
            }
        }

        /// <summary>The longest span of them all, and of what.</summary>
        public BridgeSpan Main
        {
            get
            {
                BridgeSpan main = default;
                foreach (LineBridgePiece p in Pieces)
                {
                    foreach (BridgeSpan s in p.Spans) if (s.Length > main.Length) main = s;
                }

                return main;
            }
        }

        /// <summary>Whether the line is on one of them at a distance along it.</summary>
        public bool Holds(float along)
        {
            foreach (LineBridgePiece p in Pieces)
            {
                if (along >= p.From - 1e-3f && along <= p.To + 1e-3f) return true;
            }

            return false;
        }

        internal void Take(BridgeDesign design)
        {
            if (design.LongestGap > LongestGap) (LongestGap, GapStraight) = (design.LongestGap, design.GapStraight);
        }

        /// <summary>The issue to tell the player about: a design that cannot be had at all, else the biggest shortfall.</summary>
        internal void Take(IEnumerable<BridgeIssue> issues)
        {
            foreach (BridgeIssue i in issues)
            {
                if (Issue is BridgeIssue now && (Lasting(now.Kind) || (!Lasting(i.Kind) && i.Short <= now.Short))) continue;
                Issue = i;
            }
        }

        static bool Lasting(BridgeIssueKind kind) => kind == BridgeIssueKind.WrongLoad || kind == BridgeIssueKind.TooEarly;
    }

    /// <summary>A stretch of a monorail with no pier in it.</summary>
    public struct LineGap
    {
        public float From, To;

        /// <summary>The lowest its running surface may be there, metres; <see cref="float.MinValue"/> where nothing asks for more than the line's own height.</summary>
        public float Least;

        /// <summary>A bridge stands under its beams there: its piers are the bridge's, as tall as it needs them.</summary>
        public bool Deck;

        /// <summary>One longer steel beam in place of the ordinary one.</summary>
        public bool TrackBeam;

        public readonly float Length => To - From;
    }

    /// <summary>
    /// The bridges of lines that are not roads or tracks (#1765), with the roads' own designer, designs, clearances and
    /// prices. A funicular runs on them at its own grade, wherever it stands high over the ground or crosses something. A
    /// monorail stands on piers all along, and gets one only over what is too wide for its beam: a longer steel beam, or
    /// a bridge that its beams lie on. Plain arithmetic, no Unity types.
    /// </summary>
    public static class LineBridgePlanner
    {
        /// <summary>
        /// The bridges of a line that runs on the ground where it can, <paramref name="width"/> metres wide;
        /// <paramref name="wide"/> where one takes in anything between <paramref name="wideFrom"/> and
        /// <paramref name="wideTo"/> (a passing loop's two tracks). Their price is by the length of the slope.
        /// </summary>
        public static LineBridgePlan OnGrade(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float width, float wide, float wideFrom, float wideTo,
            in BridgeWish wish, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            var plan = new LineBridgePlan();
            BridgeDesign design = BridgeDesigner.Design(stations, obstacles, width, wish, rules);
            foreach (BridgeStructure s in design.Structures)
            {
                if (s.To <= wideFrom || s.From >= wideTo || wide <= width) continue;
                width = wide;
                design = BridgeDesigner.Design(stations, obstacles, width, wish, rules);
                break;
            }

            foreach (BridgeStructure s in design.Structures)
            {
                var piece = new LineBridgePiece { From = s.From, To = s.To, HalfWidth = width * 0.5f, CostCents = (long)Math.Round(s.Cost * Slope(stations, s.From, s.To) * 100.0) };
                piece.Spans.AddRange(s.Spans);
                plan.Pieces.Add(piece);
            }

            plan.Take(design);
            plan.Take(design.Issues);
            return plan;
        }

        /// <summary>How much longer a line is than on the map between two places along it.</summary>
        static double Slope(IReadOnlyList<BridgeStation> stations, float from, float to)
        {
            double flat = 0.0, length = 0.0;
            for (int i = 1; i < stations.Count; i++)
            {
                BridgeStation a = stations[i - 1], b = stations[i];
                if (b.Along <= from + 1e-3f || a.Along >= to - 1e-3f) continue;
                double run = b.Along - a.Along, rise = b.Deck - a.Deck;
                flat += run;
                length += Math.Sqrt(run * run + rise * rise);
            }

            return flat > 0.0 ? length / flat : 1.0;
        }

        // ------------------------------------------------------------------ monorails

        /// <summary>
        /// The stretches of a line where nothing of <paramref name="obstacles"/> lets a pier stand, with the rules' margin,
        /// cut at its stations (<paramref name="stops"/>, metres along it, the first and last its ends), which stand
        /// there anyway. One that starts or ends too near a station for a span between them reaches to it.
        /// </summary>
        public static List<LineGap> Gaps(IReadOnlyList<BridgeObstacle> obstacles, IReadOnlyList<float> stops, BridgeRules rules)
        {
            var gaps = new List<LineGap>();
            if (stops == null || stops.Count < 2) return gaps;
            var zones = new List<(float a, float b)>();
            foreach (BridgeObstacle o in obstacles)
            {
                if (o.NoPiers) zones.Add((o.From - rules.PierMargin, o.To + rules.PierMargin));
            }

            zones.Sort((x, y) => x.a != y.a ? x.a.CompareTo(y.a) : x.b.CompareTo(y.b));
            var merged = new List<(float a, float b)>();
            foreach ((float a, float b) z in zones)
            {
                int last = merged.Count - 1;
                if (last >= 0 && z.a < merged[last].b + rules.MinSpan) merged[last] = (merged[last].a, Math.Max(merged[last].b, z.b));
                else merged.Add(z);
            }

            for (int i = 1; i < stops.Count; i++)
            {
                float s0 = stops[i - 1], s1 = stops[i];
                foreach ((float a, float b) z in merged)
                {
                    float a = Math.Max(s0, z.a), b = Math.Min(s1, z.b);
                    if (b - a < 1f) continue;
                    if (a - s0 < rules.MinSpan) a = s0;
                    if (s1 - b < rules.MinSpan) b = s1;
                    gaps.Add(new LineGap { From = a, To = b, Least = float.MinValue });
                }
            }

            return gaps;
        }

        /// <summary>
        /// What carries a monorail over one gap: its longer steel beam (<see cref="LineGap.TrackBeam"/>), a bridge under
        /// its beams (<see cref="LineGap.Deck"/>), or its own beam, which adds nothing to the plan. The stations' decks are
        /// the running surface. Returns how much higher it must run to clear what is below, and where, or 0.
        /// </summary>
        public static float Over(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, in LineGap gap, float beamDepth, float deckWidth, in BridgeWish wish,
            BridgeRules rules, LineBridgePlan plan, out float at)
        {
            var line = new List<BridgeStation> { At(stations, gap.From, gap.From, beamDepth) };
            foreach (BridgeStation s in stations)
            {
                if (s.Along > gap.From + 0.05f && s.Along < gap.To - 0.05f) line.Add(new BridgeStation(s.Along - gap.From, s.Deck - beamDepth, s.Ground, s.Water, s.X, s.Z, s.Fall));
            }

            line.Add(At(stations, gap.To, gap.From, beamDepth));
            var below = new List<BridgeObstacle>();
            foreach (BridgeObstacle o in obstacles)
            {
                float from = Math.Max(gap.From, o.From), to = Math.Min(gap.To, o.To);
                if (to > from) below.Add(new BridgeObstacle(o.Kind, from - gap.From, to - gap.From, o.Top, o.NoPiers));
            }

            at = (gap.From + gap.To) * 0.5f;
            var piece = new LineBridgePiece { From = gap.From, To = gap.To, TrackBeam = gap.TrackBeam, HalfWidth = deckWidth * 0.5f };
            float worst = 0f;
            if (!gap.Deck)
            {
                float depth = gap.TrackBeam ? rules.TrackBeamDepthAt(gap.Length) : beamDepth;
                foreach (BridgeObstacle o in below)
                {
                    foreach (BridgeStation s in line)
                    {
                        // The nearest station to a narrow obstacle counts for it too.
                        if (s.Along < o.From - 5f || s.Along > o.To + 5f) continue;
                        float low = o.Top - (s.Deck + beamDepth - depth);
                        if (low <= worst) continue;
                        worst = low;
                        at = gap.From + s.Along;
                    }
                }

                if (!gap.TrackBeam) return worst;
                float width = 2f * rules.TrackBeamWidth;
                piece.HalfWidth = width * 0.5f;
                piece.Spans.Add(new BridgeSpan(gap.From, gap.To, BridgeType.Girder));
                piece.CostCents = (long)Math.Round(rules.SpanCost(BridgeType.Girder, gap.Length, width, BridgeDesigner.MeanHeight(line, 0f, gap.Length), BridgeForm.Standard, BridgeLoads.Monorail) * 100.0);
                plan.Pieces.Add(piece);
                return worst;
            }

            BridgeDesign design = BridgeDesigner.Design(line, null, deckWidth, wish, rules, water: below);
            plan.Take(design);
            var issues = new List<BridgeIssue>();
            foreach (BridgeIssue i in design.Issues)
            {
                BridgeIssue issue = i;
                issue.At += gap.From;
                if (issue.Kind != BridgeIssueKind.LowClearance) issues.Add(issue);
                else if (issue.Short > worst) (worst, at) = (issue.Short, issue.At);
            }

            plan.Take(issues);
            foreach (BridgeStructure s in design.Structures)
            {
                piece.CostCents += (long)Math.Round(s.Cost * 100.0);
                foreach (BridgeSpan span in s.Spans)
                {
                    piece.Spans.Add(new BridgeSpan(span.From + gap.From, span.To + gap.From, span.Type, span.Above, span.Form, span.Pier));
                }
            }

            if (piece.Spans.Count > 0) plan.Pieces.Add(piece);
            return worst;
        }

        static BridgeStation At(IReadOnlyList<BridgeStation> stations, float along, float zero, float beamDepth)
        {
            int k = 1;
            while (k < stations.Count - 1 && stations[k].Along < along) k++;
            BridgeStation a = stations[k - 1], b = stations[k];
            float f = b.Along - a.Along > 1e-4f ? Math.Max(0f, Math.Min(1f, (along - a.Along) / (b.Along - a.Along))) : 0f;
            BridgeStation near = f < 0.5f ? a : b;
            return new BridgeStation(along - zero, a.Deck + (b.Deck - a.Deck) * f - beamDepth, a.Ground + (b.Ground - a.Ground) * f, near.Water, a.X + (b.X - a.X) * f, a.Z + (b.Z - a.Z) * f, near.Fall);
        }
    }
}
