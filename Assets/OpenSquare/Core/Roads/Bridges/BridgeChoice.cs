using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>Why a design cannot be had for a span (<see cref="BridgeChoice.Fit"/>).</summary>
    public enum BridgeFit : byte
    {
        Fits,

        /// <summary>The gap is longer than it spans.</summary>
        TooLong,

        /// <summary>It may not carry this traffic.</summary>
        WrongLoad,

        /// <summary>Nobody builds it yet in this year.</summary>
        TooEarly,

        /// <summary>The road bends over the span, and the design is for straight ones.</summary>
        NotStraight,

        /// <summary>The road is wider than it carries.</summary>
        TooWide,

        /// <summary>The road is straight over the span, and the design is for one that bows.</summary>
        NotBent,
    }

    /// <summary>
    /// Which designs fit a span, and the game's own pick among them (#1765): the cheapest that spans the gap, carries the
    /// traffic, is built in that year and has the room it needs under it. Plain arithmetic over the designs in the order
    /// of the rules, so every machine picks the same.
    /// </summary>
    public static class BridgeChoice
    {
        /// <summary>Whether a design can carry a span this long. The first reason why not, the lasting ones first.</summary>
        public static BridgeFit Fit(BridgeFormSpec form, float span, BridgeLoads loads = BridgeLoads.None, int year = 0, bool straight = true, float width = 0f)
        {
            if (!form.MayCarry(loads)) return BridgeFit.WrongLoad;
            if (year > 0 && year < form.FirstYear) return BridgeFit.TooEarly;
            if (form.MostWidth > 0f && width > form.MostWidth + 1e-3f) return BridgeFit.TooWide;
            if (span > form.MaxSpan + 1e-3f) return BridgeFit.TooLong;
            if (form.BentOnly && straight) return BridgeFit.NotBent;
            return form.StraightOnly && !straight ? BridgeFit.NotStraight : BridgeFit.Fits;
        }

        /// <summary>Why a design cannot be had for a gap, as the build command would say it (<see cref="BridgeIssue"/>); null where it can.</summary>
        public static BridgeIssue? Refusal(BridgeFormSpec form, float gap, BridgeLoads loads, int year, bool straight, float width = 0f)
        {
            BridgeFit fit = Fit(form, gap, loads, year, straight, width);
            if (fit == BridgeFit.Fits) return null;
            return new BridgeIssue
            {
                Kind = fit switch
                {
                    BridgeFit.WrongLoad => BridgeIssueKind.WrongLoad,
                    BridgeFit.TooEarly => BridgeIssueKind.TooEarly,
                    BridgeFit.NotStraight => BridgeIssueKind.NotStraight,
                    BridgeFit.TooWide => BridgeIssueKind.TooWide,
                    BridgeFit.NotBent => BridgeIssueKind.NotBent,
                    _ => BridgeIssueKind.StyleCannotSpan,
                },
                Type = form.Family, Form = form.Form, Year = form.FirstYear, Short = Math.Max(0f, fit == BridgeFit.TooWide ? width - form.MostWidth : gap - form.MaxSpan),
            };
        }

        /// <summary>
        /// The design the game picks for a span: the cheapest that fits, by the price of the span; the first in the rules
        /// where two cost the same. An arch counts only where <paramref name="archFits"/> finds room for it under the deck.
        /// Where nothing fits, the one with the longest span, which the caller then refuses.
        /// </summary>
        public static BridgeFormSpec Cheapest(BridgeRules rules, float span, float width, float meanHeight, in BridgeWish wish, bool straight,
            Func<BridgeFormSpec, bool> archFits)
        {
            BridgeFormSpec best = null, longest = null;
            double price = 0.0;
            foreach (BridgeFormSpec form in rules.Forms)
            {
                if (!form.Auto || !form.Drawn || (wish.AsBefore && form.Form != BridgeForm.Standard)) continue;
                if (longest == null || form.MaxSpan > longest.MaxSpan) longest = form;
                if (Fit(form, span, wish.Loads, wish.Year, straight, width) != BridgeFit.Fits) continue;
                double cost = rules.SpanCost(form.Family, span, width, meanHeight, form.Form, wish.Loads);
                if (best != null && cost >= price) continue;
                if (form.Family == BridgeType.Arch && !archFits(form)) continue;
                best = form;
                price = cost;
            }

            return best ?? longest ?? rules.FormOf(BridgeType.Suspension);
        }

        /// <summary>
        /// Lays main spans one after another from the one at <paramref name="main"/> (<see cref="BridgeFill.SeveralMains"/>):
        /// on each side, spans next to each other are joined while they stay within the design's usual span (or the first
        /// main span, where that is longer), and become a main span as long as what is left beyond them is enough for a
        /// side span; the rest is the side span, joined up to its share of a main span. For a design with one main span
        /// (<paramref name="several"/> false) only the side spans are joined. Marks the main spans in <paramref name="mains"/>.
        /// </summary>
        public static void LayMains(List<(float from, float to)> spans, int main, BridgeFormSpec form, bool several, List<bool> mains)
        {
            mains.Clear();
            for (int i = 0; i < spans.Count; i++) mains.Add(i == main);
            float usual = Math.Min(form.MaxSpan, Math.Max(form.MainSpan, spans[main].to - spans[main].from)), side = form.SideShare * usual;
            for (int step = -1; step <= 1; step += 2)
            {
                // By its mark: places shift as spans before the main one are joined.
                int at = step < 0 ? mains.IndexOf(true) : mains.LastIndexOf(true);
                while (several)
                {
                    int next = at + step;
                    if (next < 0 || next >= spans.Count) break;
                    float grown = spans[next].to - spans[next].from, left = Beyond(spans, next, step);
                    int last = next;
                    while (last + step >= 0 && last + step < spans.Count)
                    {
                        float more = spans[last + step].to - spans[last + step].from;
                        if (grown + more > usual + 1e-3f || left - more < side - 1e-3f) break;
                        grown += more;
                        left -= more;
                        last += step;
                    }

                    // Shorter than half its neighbour it would look like a side span, and is one.
                    if (grown < 0.5f * usual || left < side - 1e-3f) break;
                    at = Join(spans, mains, next, last, true);
                }

                if (side <= 0f) continue;
                int first = at + step, end = first;
                if (first < 0 || first >= spans.Count) continue;
                float length = spans[first].to - spans[first].from;
                // In a row the span beside the last main one goes by that one's length, which may be less than the usual.
                float most = several ? form.SideShare * (spans[at].to - spans[at].from) : side;
                while (end + step >= 0 && end + step < spans.Count)
                {
                    float more = spans[end + step].to - spans[end + step].from;
                    if (length + more > most + 1e-3f) break;
                    length += more;
                    end += step;
                }

                Join(spans, mains, first, end, false);
            }
        }

        static float Beyond(List<(float from, float to)> spans, int i, int step) =>
            step > 0 ? spans[spans.Count - 1].to - spans[i].to : spans[i].from - spans[0].from;

        /// <summary>Makes one span of those from one index to another, and returns its index.</summary>
        static int Join(List<(float from, float to)> spans, List<bool> mains, int a, int b, bool isMain)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            spans[lo] = (spans[lo].from, spans[hi].to);
            spans.RemoveRange(lo + 1, hi - lo);
            mains.RemoveRange(lo + 1, hi - lo);
            mains[lo] = isMain;
            return lo;
        }
    }
}
