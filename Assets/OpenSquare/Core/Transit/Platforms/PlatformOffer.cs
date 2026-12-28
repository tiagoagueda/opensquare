using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What carries a drawn platform (#1398, A12): the ground; a viaduct's deck widened for it; a cutting's slope cut
    /// back for it; on tunnel track a cut-and-cover box, or a mined cavern where the rails lie too deep for a box. Part of
    /// the save format (block <c>platforms.structure</c>): append only.
    /// </summary>
    public enum PlatformCarrier : byte
    {
        Ground,
        Viaduct,
        Cutting,
        Box,
        Cavern,
    }

    /// <summary>
    /// What the place a platform is drawn at is like, as the game sampled it along the platform (#1398): Unity-free, so
    /// the offer is judged and priced in tests. <c>Simulation.Stations.PlatformSites</c> fills one from the built track and
    /// the ground.
    /// </summary>
    public struct PlatformSite
    {
        /// <summary>In a tunnel where any of it is, on a structure where any of it is, else on the ground (<see cref="PlatformDrawing.LevelOf"/>).</summary>
        public StationLevel Level;

        /// <summary>The least and the most ground over the rails along the platform, m (underground).</summary>
        public float ShallowestRailDepth, DeepestRailDepth;

        /// <summary>A span under it is a bridge whose deck cannot be widened: an arch, a cable-stayed, suspension or movable bridge.</summary>
        public bool FixedDeck;

        /// <summary>The track's deck is another road's or railway's structure (a shared deck, #34).</summary>
        public bool SharedDeck;

        /// <summary>The deck widened for it would run into another deck carried on the same structure (#1539, <see cref="PlatformOffers.MeetsDeck"/>).</summary>
        public bool MeetsDeck;

        /// <summary>The most ground above the rails at the platform's back, m (0: none; on the ground only).</summary>
        public float CutDepth;

        /// <summary>The ground the platform takes from the slope, m³, as the grading would dig it.</summary>
        public float CutVolume;
    }

    /// <summary>What a platform's carrier costs and whether it may be built (#1398), from <see cref="PlatformOffers.For"/>.</summary>
    public sealed class PlatformOffer
    {
        public PlatformCarrier Carrier;

        /// <summary>The carrier's price, cents, besides the platform's own edge and deck: the widened deck, the box or cavern and the station's systems, the ground cut away.</summary>
        public long StructureCents;

        /// <summary>Its upkeep a year, cents (staff apart).</summary>
        public long StructureUpkeepCentsPerYear;

        /// <summary>Deck added to a viaduct, m².</summary>
        public float AreaM2;

        /// <summary>Ground dug, m³: a box's, a cavern's, or what a cutting gives up.</summary>
        public float VolumeM3;

        /// <summary>Why the carrier cannot be built (English, marked for translation), or null.</summary>
        public string Refusal;

        /// <summary>How near dangerous goods it stands (#1728).</summary>
        public Judgement Danger = Judgement.Ok;

        public bool Allowed => Refusal == null;

        /// <summary>What the offer is, for the card by the cursor (English, marked for translation); empty on the ground.</summary>
        public string What => PlatformOffers.WhatOf(Carrier);

        public override string ToString() => $"{Carrier} {StructureCents / 100.0:0} € {(Refusal == null ? string.Empty : "refused: " + Refusal)}";
    }

    /// <summary>
    /// The offers of #1398 (plan step I2, A12): drawing a platform beside track on a viaduct widens the viaduct's deck
    /// under it (<c>viaduct_widening</c> per m²; refused on a bridge whose deck does not widen and on a deck shared with
    /// another road or railway; curves are allowed, the platform's own radius limit decides); on tunnel track it brings
    /// a cut-and-cover box while the rails lie no deeper than <c>platforms.structures.cavern_below</c> (30 m) and a mined
    /// cavern deeper (<c>station_box</c> or <c>cavern</c> per m³ of the same envelope, <see cref="StationBox.For"/>, with
    /// the station's systems), refused where the box's roof would not be covered; beside track in a cutting it cuts the
    /// slope back (<c>cutting</c> per m³ of ground dug), refused past <c>platforms.structures.max_cut</c> of ground above
    /// the rails. The tool's preview and the draw and resize commands call the same function, so the cost on the cursor
    /// is what is charged.
    /// </summary>
    public static class PlatformOffers
    {
        /// <summary>Ground standing at least this far above the rails at the platform's back makes it a cutting, m.</summary>
        public const float CuttingFrom = 0.5f;

        /// <summary>Less ground than this to dig is no cutting, m³.</summary>
        public const float MinCutVolume = 1f;

        /// <summary>Which carrier a platform at <paramref name="site"/> gets.</summary>
        public static PlatformCarrier CarrierOf(in PlatformSite site, PlatformRules rules = null)
        {
            switch (site.Level)
            {
                case StationLevel.Underground:
                    return site.DeepestRailDepth > (rules ?? PlatformRules.Current).Structures.CavernBelow ? PlatformCarrier.Cavern : PlatformCarrier.Box;
                case StationLevel.Elevated:
                    return PlatformCarrier.Viaduct;
                default:
                    return site.CutDepth >= CuttingFrom && site.CutVolume >= MinCutVolume ? PlatformCarrier.Cutting : PlatformCarrier.Ground;
            }
        }

        /// <summary>
        /// The offer for <paramref name="plan"/> at <paramref name="site"/>: its carrier, the carrier's price and upkeep
        /// (made regional by <paramref name="factors"/>) and the reason it cannot be built, if any. A plan with no length
        /// costs nothing.
        /// </summary>
        public static PlatformOffer For(PlatformPlan plan, in PlatformSite site, PriceFactors factors = null, StationPartCosts costs = null, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            costs ??= StationPartCosts.Current;
            var offer = new PlatformOffer { Carrier = CarrierOf(site, rules) };
            if (plan == null || !(plan.Length > 0f) || !(plan.Width > 0f)) return offer;
            float length = plan.Length, width = PlatformDrawing.MeanWidth(plan.Length, plan.Width, plan.EndWidth);
            switch (offer.Carrier)
            {
                case PlatformCarrier.Viaduct:
                    offer.AreaM2 = length * width;
                    offer.StructureCents = Priced(offer, StationPartKeys.ViaductWidening, new PartMeasure(area: offer.AreaM2), factors, costs);
                    if (site.FixedDeck) offer.Refusal = FixedDeck;
                    else if (site.SharedDeck) offer.Refusal = SharedDeck;
                    else if (site.MeetsDeck) offer.Refusal = MeetsSharedDeck;
                    break;
                case PlatformCarrier.Box:
                case PlatformCarrier.Cavern:
                {
                    StationBox box = StationBox.For(plan.Kind, length, width, rules);
                    offer.VolumeM3 = box.VolumeM3;
                    string key = offer.Carrier == PlatformCarrier.Cavern ? StationPartKeys.Cavern : StationPartKeys.StationBox;
                    offer.StructureCents = Priced(offer, key, new PartMeasure(volume: offer.VolumeM3), factors, costs)
                        + Priced(offer, StationPartKeys.StationSystems, new PartMeasure(length: length), factors, costs);
                    // The roof wants ground over it, box or cavern; a box is dug no deeper than the old stations' limit.
                    if (box.DepthProblem(site.ShallowestRailDepth) == StationBox.TooShallow) offer.Refusal = StationBox.TooShallow;
                    else if (offer.Carrier == PlatformCarrier.Box && box.DepthProblem(site.DeepestRailDepth) == StationBox.TooDeep) offer.Refusal = StationBox.TooDeep;
                    break;
                }
                case PlatformCarrier.Cutting:
                    offer.VolumeM3 = site.CutVolume;
                    offer.StructureCents = Priced(offer, StationPartKeys.Cutting, new PartMeasure(volume: offer.VolumeM3), factors, costs);
                    if (site.CutDepth > rules.Structures.MaxCut) offer.Refusal = CuttingTooDeep;
                    break;
            }

            return offer;
        }

        /// <summary>
        /// A platform resized beside a cutting already cut back for it: the ground it dug before (<paramref name="cents"/>,
        /// <paramref name="volumeM3"/>) counts with what is left to dig, so the platform's price stays what all its cutting
        /// cost (a resize charges the new price past what was paid). Where nothing is left to dig it is still a cutting.
        /// Other carriers are left as they are.
        /// </summary>
        public static PlatformOffer WithCutAlready(PlatformOffer offer, long cents, float volumeM3, StationPartCosts costs = null, PriceFactors factors = null)
        {
            if (offer == null || (offer.Carrier != PlatformCarrier.Cutting && offer.Carrier != PlatformCarrier.Ground)) return offer;
            offer.Carrier = PlatformCarrier.Cutting;
            offer.StructureCents += Math.Max(0L, cents);
            offer.VolumeM3 += Math.Max(0f, volumeM3);
            offer.StructureUpkeepCentsPerYear += (costs ?? StationPartCosts.Current).Part(StationPartKeys.Cutting).UpkeepCentsPerYear(Math.Max(0L, cents), factors);
            return offer;
        }

        static long Priced(PlatformOffer offer, string key, in PartMeasure measure, PriceFactors factors, StationPartCosts costs)
        {
            PartCost part = costs.Part(key);
            long cents = part.PriceCents(measure, factors);
            offer.StructureUpkeepCentsPerYear += part.UpkeepCentsPerYear(cents, factors);
            return cents;
        }

        /// <summary>
        /// The whole platform's price with its offer, cents: its edge and deck by length, mean width and height
        /// (<see cref="StationPartCosts.PlatformCents"/>) and the carrier's. On the ground, on a viaduct and in a box it is
        /// what <see cref="PlatformDrawing.PriceCents(PlatformPlan, StationLevel, PriceFactors, StationPartCosts, PlatformRules)"/> gives.
        /// </summary>
        public static long PriceCents(PlatformPlan plan, PlatformOffer offer, PriceFactors factors = null, StationPartCosts costs = null)
        {
            if (plan == null || !(plan.Length > 0f) || !(plan.Width > 0f)) return 0;
            costs ??= StationPartCosts.Current;
            float width = PlatformDrawing.MeanWidth(plan.Length, plan.Width, plan.EndWidth);
            return costs.PlatformCents(plan.Length, width, math.max(0, plan.HeightMm), factors) + (offer?.StructureCents ?? 0);
        }

        /// <summary>The platform's upkeep a year with its offer, cents: the platform's share of its own price and the carrier's.</summary>
        public static long UpkeepCentsPerYear(PlatformPlan plan, PlatformOffer offer, PriceFactors factors = null, StationPartCosts costs = null)
        {
            costs ??= StationPartCosts.Current;
            long own = PriceCents(plan, offer, factors, costs) - (offer?.StructureCents ?? 0);
            return costs.Part(StationPartKeys.Platform).UpkeepCentsPerYear(Math.Max(0L, own), factors) + (offer?.StructureUpkeepCentsPerYear ?? 0);
        }

        /// <summary>Adds the offer's refusal to the plan's judgements over the whole platform (<see cref="PlatformCheck.Structure"/>), so the plan is refused with it, and what it says of dangerous goods.</summary>
        public static void Judge(PlatformPlan plan, PlatformOffer offer)
        {
            if (plan == null || offer == null) return;
            if (!offer.Danger.IsOk) plan.Judgements.Add(new PlatformJudgement(PlatformCheck.Danger, offer.Danger, plan.From, plan.To));
            if (offer.Allowed) return;
            plan.Judgements.Add(new PlatformJudgement(PlatformCheck.Structure, new Judgement(LimitVerdict.Refuse, offer.Refusal, 0f, 0f), plan.From, plan.To));
        }

        /// <summary>Two decks this far apart in height or more are one over the other, m: neither is in the other's way.</summary>
        public const float StackedFrom = 3.5f;

        /// <summary>
        /// Whether a viaduct's deck widened for <paramref name="plan"/> would run into another deck of the structure (#1539):
        /// one <paramref name="halfWidth"/> to each side of <paramref name="deck"/>, its running surface at the line's height.
        /// Looked at across the platform, from its edge to its back, all along it; a deck over or under it
        /// (<see cref="StackedFrom"/>) is not in the way, nor is one that only touches it.
        /// </summary>
        public static bool MeetsDeck(PlatformPlan plan, in Bezier3 deck, float halfWidth)
        {
            if (plan == null) return false;
            float rise = math.max(0, plan.HeightMm) / 1000f;
            int n = math.min(plan.EdgePoints.Count, plan.BackPoints.Count);
            for (int i = 0; i < n; i++)
            {
                float3 edge = plan.EdgePoints[i], back = plan.BackPoints[i];
                int steps = math.max(1, (int)math.ceil(math.distance(edge.xz, back.xz) / 0.5f));
                for (int k = 0; k <= steps; k++)
                {
                    float3 p = math.lerp(edge, back, k / (float)steps);
                    float3 on = deck.Position(deck.ClosestT(p));
                    if (math.distance(on.xz, p.xz) < halfWidth - 0.05f && math.abs(on.y - (p.y - rise)) < StackedFrom) return true;
                }
            }

            return false;
        }

        /// <summary>The level a carrier is priced and reached at.</summary>
        public static StationLevel LevelOf(PlatformCarrier carrier) => carrier switch
        {
            PlatformCarrier.Viaduct => StationLevel.Elevated,
            PlatformCarrier.Box or PlatformCarrier.Cavern => StationLevel.Underground,
            _ => StationLevel.Surface,
        };

        /// <summary>Whether a value read from a save is a carrier this game knows.</summary>
        public static bool IsKnown(PlatformCarrier carrier) => carrier <= PlatformCarrier.Cavern;

        /// <summary>What a carrier is, for the card by the cursor (English, marked for translation); empty for the ground.</summary>
        public static string WhatOf(PlatformCarrier carrier) => carrier switch
        {
            PlatformCarrier.Viaduct => WidensDeck,
            PlatformCarrier.Cutting => CutsSlope,
            PlatformCarrier.Box => BringsBox,
            PlatformCarrier.Cavern => BringsCavern,
            _ => string.Empty,
        };

        /// <summary>What carries an island's two faces, for its card (#1709): each carrier once, none on the ground. A side platform's offer has no <paramref name="far"/>.</summary>
        public static IEnumerable<string> WhatOf(PlatformOffer near, PlatformOffer far)
        {
            string first = near?.What ?? string.Empty, second = far?.What ?? string.Empty;
            if (first.Length > 0) yield return first;
            if (second.Length > 0 && second != first) yield return second;
        }

        // ---- texts (English, marked for translation; shown with Translations.T) -------------------------------

        public static readonly string WidensDeck = Translations.Mark("The viaduct's deck is widened for it.");
        public static readonly string CutsSlope = Translations.Mark("The slope beside it is cut back.");
        public static readonly string BringsBox = Translations.Mark("A cut-and-cover station box is dug round it.");
        public static readonly string BringsCavern = Translations.Mark("The track is too deep for a box: a station cavern is mined round it.");
        public static readonly string FixedDeck = Translations.Mark("This bridge's deck cannot be widened for a platform: only viaducts and girder bridges can.");
        public static readonly string SharedDeck = Translations.Mark("This deck is shared with another road or railway: it cannot be widened for a platform.");
        // TRANSLATORS: shown by the cursor when a platform is drawn on a viaduct that also carries another road or railway on that side.
        public static readonly string MeetsSharedDeck = Translations.Mark("Another road or railway is carried beside this track: the deck cannot be widened into it.");
        public static readonly string CuttingTooDeep = Translations.Mark("The cutting is too deep to make room for a platform here.");
    }
}
