using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>Why the game picked the design of a span (#1765), for the bridge menu's mouse-over. Not saved.</summary>
    public enum BridgeWhy : byte
    {
        /// <summary>The player chose it, or it is not known.</summary>
        Asked,

        /// <summary>The cheapest of those that fit.</summary>
        Cheapest,

        /// <summary>No other fits.</summary>
        OnlyOne,

        /// <summary>What was usually built for such a span in that year, whatever else costs less.</summary>
        Usual,

        /// <summary>A cheaper one would come too low over what is under it.</summary>
        Headroom,

        /// <summary>It opens: no bridge that stands still clears the ships at this height.</summary>
        Ships,
    }

    /// <summary>
    /// When the game takes a design by itself (<see cref="BridgeFormSpec.Auto"/>). It narrows only the game's own pick: the
    /// player may have the design wherever it can be built. All zero: wherever it fits and is the cheapest.
    /// </summary>
    public struct BridgePick
    {
        /// <summary>The first and last year it is picked in; 0 for no limit. The last one leaves it out of a map without a year too.</summary>
        public int From, Until;

        /// <summary>The shortest and longest span it is picked for, metres; 0 for no limit.</summary>
        public float LeastSpan, MostSpan;

        /// <summary>It is picked only where the road carries nothing but these; <see cref="BridgeLoads.None"/> for all it may carry.</summary>
        public BridgeLoads For;

        /// <summary>It goes before the designs that are only cheaper.</summary>
        public bool First;

        /// <summary>Whether the game may take it for a span, for this traffic, in this year (0: a map without one, taken as today).</summary>
        public readonly bool Holds(float span, BridgeLoads loads, int year)
        {
            if (year > 0 && year < From || Until > 0 && (year <= 0 || year > Until)) return false;
            if (LeastSpan > 0f && span < LeastSpan - 1e-3f || MostSpan > 0f && span > MostSpan + 1e-3f) return false;
            return For == BridgeLoads.None || loads != BridgeLoads.None && (loads & ~For) == 0;
        }
    }

    public sealed partial class BridgeFormSpec
    {
        /// <summary>When the game takes it by itself.</summary>
        public BridgePick Pick;

        /// <summary>It has two decks, one inside the structure under the other: a second road or track goes in there (<see cref="SharedStructures"/>).</summary>
        public bool TwoDecks => Form == BridgeForm.DoubleDeckTruss;

        /// <summary>
        /// Which of the game's designs it takes by itself, and when. Not here, so only when the player asks: the rare ones
        /// (covered, panel, trestles, brick, stress ribbon, floating, half-through arch, self-anchored, several pylons, two decks, and the
        /// spans that slide, fold, curl, tilt or float aside), whose reason is in nothing the game knows of a crossing, and
        /// those that carry no road or track (canal and green bridges). Where the years and spans are from is in
        /// docs/RULESETS.md, "When the game picks a design".
        /// </summary>
        static bool PickOf(string key, out BridgePick pick)
        {
            pick = default;
            switch (key)
            {
                // Beams: prestressed ones do not come before 1938; a slab is the cheapest up to 40 ft; timber is for paths.
                case "viaduct":
                case "integral_beam":
                    pick.From = 1938;
                    return true;
                case "concrete_slab":
                    pick = new BridgePick { First = true, From = 1910, MostSpan = 12.2f, For = Light };
                    return true;
                case "timber_beam":
                case "glulam_truss":
                case "glulam_arch":
                    pick.For = BridgeLoads.Foot;
                    return true;
                case "girder":
                case "rigid_frame":
                case "plate_girder":
                case "half_through_girder":
                case "box_girder":
                case "cantilever_box":
                case "segmental_box":
                    return true;

                case "deck_truss":
                    pick.LeastSpan = 91f;
                    return true;
                case "pony_truss":
                case "through_truss":
                    return true;
                case "cantilever_truss":
                    pick.Until = 1979;
                    return true;

                case "stone_arch":
                    pick = new BridgePick { First = true, Until = 1900 };
                    return true;
                case "arch":
                case "concrete_deck_arch":
                case "steel_deck_arch":
                case "tied_arch":
                case "network_arch":
                    return true;

                case "cable_stayed":
                case "one_pylon":
                    pick.From = 1956;
                    return true;
                case "suspension":
                case "extradosed":
                    return true;
                case "suspension_footbridge":
                    pick.For = BridgeLoads.Foot;
                    return true;

                // Only where ships need it (BridgeDesigner.Opening), and not under high-speed trains.
                case "bascule":
                case "swing":
                case "vertical_lift":
                case "single_bascule":
                case "rolling_bascule":
                    pick.For = Slow;
                    return true;
                default:
                    return false;
            }
        }
    }

    public static partial class BridgeChoice
    {
        /// <summary>
        /// The design the game picks for a span: of those that fit (<see cref="Fit"/>) and that it takes by itself there
        /// (<see cref="BridgePick"/>), one that clears what is under it before one that does not, then one that goes
        /// first, then the cheapest by the price of the span; the first in the rules where two are the same. An arch counts
        /// only where <paramref name="archFits"/> finds room for it under the deck. Where nothing fits, the one with the
        /// longest span, which the caller then refuses. Spans that open are never among them.
        /// </summary>
        /// <param name="total">Length of the whole bridge, for designs with a greatest one.</param>
        /// <param name="clears">Whether the deck of a design clears what is under it; null: not asked.</param>
        /// <param name="row">The span is one of a row between piers of the bridge's own: only designs made for that count.</param>
        public static BridgeFormSpec Best(BridgeRules rules, float span, float width, float meanHeight, in BridgeWish wish, bool straight, float total,
            Func<BridgeFormSpec, bool> archFits, Func<BridgeFormSpec, bool> clears, out BridgeWhy why, bool row = false)
        {
            BridgeFormSpec best = null, longest = null, tooLow = null;
            double price = 0.0, lowPrice = 0.0;
            int fitting = 0;
            foreach (BridgeFormSpec form in rules.Forms)
            {
                if (!form.Auto || !form.Drawn || form.Family.IsMovable() || (wish.AsBefore && form.Form != BridgeForm.Standard) || row && form.Fill != BridgeFill.EverySpan) continue;
                if (longest == null || form.MaxSpan > longest.MaxSpan) longest = form;
                if (Fit(form, span, wish.Loads, wish.Year, straight, width) != BridgeFit.Fits || form.MostLength > 0f && total > form.MostLength + 1e-3f) continue;
                if (!wish.AsBefore && !form.Pick.Holds(span, wish.Loads, wish.Year)) continue;
                double cost = rules.SpanCost(form.Family, span, width, meanHeight, form.Form, wish.Loads);
                bool beaten = best != null && !Before(form, cost, best, price);
                if (beaten && fitting > 1) continue;
                if (form.Family == BridgeType.Arch && form.Place != BridgeArchPlace.Over && !archFits(form)) continue;
                fitting++;
                if (beaten) continue;
                if (!wish.AsBefore && clears != null && !clears(form))
                {
                    if (tooLow == null || Before(form, cost, tooLow, lowPrice)) (tooLow, lowPrice) = (form, cost);
                    continue;
                }

                best = form;
                price = cost;
            }

            why = best == null ? BridgeWhy.Asked
                : tooLow != null && Before(tooLow, lowPrice, best, price) ? BridgeWhy.Headroom
                : best.Pick.First ? BridgeWhy.Usual
                : fitting == 1 ? BridgeWhy.OnlyOne
                : BridgeWhy.Cheapest;
            return best ?? tooLow ?? longest ?? rules.FormOf(BridgeType.Suspension);
        }

        static bool Before(BridgeFormSpec a, double costA, BridgeFormSpec b, double costB) => a.Pick.First != b.Pick.First ? a.Pick.First : costA < costB;

        /// <summary>
        /// A design that goes first for a whole row of spans of its own length between two banks or gaps
        /// (<see cref="BridgePick.First"/>), so that a stone viaduct has the piers of one; null where none does, and the
        /// piers stand as a plain viaduct's.
        /// </summary>
        /// <param name="fits">Whether a row of so many spans of it finds room and clears what is under it.</param>
        public static BridgeFormSpec Row(BridgeRules rules, float length, float width, float height, in BridgeWish wish, bool straight, float total,
            Func<BridgeFormSpec, int, bool> fits)
        {
            if (wish.AsBefore) return null;
            foreach (BridgeFormSpec form in rules.Forms)
            {
                if (!form.Auto || !form.Drawn || !form.Pick.First || form.Fill != BridgeFill.EverySpan) continue;
                int count = SpansOf(length, form.Spacing(rules, height));
                if (Fit(form, length / count, wish.Loads, wish.Year, straight, width) != BridgeFit.Fits || form.MostLength > 0f && total > form.MostLength + 1e-3f) continue;
                if (form.Pick.Holds(length / count, wish.Loads, wish.Year) && fits(form, count)) return form;
            }

            return null;
        }

        /// <summary>How many equal spans a stretch is cut into with piers at most this far apart.</summary>
        public static int SpansOf(float length, float spacing) => Math.Max(1, (int)Math.Ceiling(length / spacing - 1e-3f));

        /// <summary>Whether the game may let a span of this design open by itself for ships.</summary>
        public static bool MayOpen(BridgeFormSpec form, in BridgeWish wish) =>
            form.Auto && form.Drawn && form.Family.IsMovable() && form.Pick.Holds(form.MainSpan, wish.Loads, wish.Year) && Fit(form, 0f, wish.Loads, wish.Year) == BridgeFit.Fits;
    }
}
