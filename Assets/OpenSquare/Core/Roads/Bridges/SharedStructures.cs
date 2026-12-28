using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// Where a deck added to a bridge or tunnel runs, against the structure's
    /// own deck (issue #34). Part of the save format: append only.
    /// </summary>
    public enum StructureLevel : byte
    {
        /// <summary>Side by side on one wider deck (or in a second cell of the tunnel), a barrier between.</summary>
        Beside = 0,

        /// <summary>A lower deck slung under the structure's own (a railway under the road, as on Lisbon's 25 de Abril bridge).</summary>
        Below = 1,

        /// <summary>An upper deck carried over the structure's own.</summary>
        Above = 2,
    }

    /// <summary>What one deck of a shared structure carries, for the limits the structure keeps to.</summary>
    public struct DeckUse
    {
        /// <summary>Trains run on it (the railway network).</summary>
        public bool Rail;

        /// <summary>Width of its cross-section, metres.</summary>
        public float Width;

        /// <summary>Clear height its traffic needs over the deck, metres (wires included).</summary>
        public float Clearance;

        /// <summary>Steepest grade its traffic may climb, as a fraction.</summary>
        public float MaxGrade;

        /// <summary>Tightest curve its traffic may take, metres (0: no limit enforced).</summary>
        public float LeastRadius;

        public DeckUse(bool rail, float width, float clearance, float maxGrade, float leastRadius = 0f)
        {
            Rail = rail;
            Width = width;
            Clearance = clearance;
            MaxGrade = maxGrade;
            LeastRadius = leastRadius;
        }
    }

    /// <summary>Why a deck cannot be added to a structure. Part of what commands report: append only.</summary>
    public enum ShareProblem : byte
    {
        None,

        /// <summary>The segment is on no bridge or in no tunnel stretch.</summary>
        NotAStructure,

        /// <summary>The structure climbs more steeply than the new deck's traffic may (a railway keeps to its kind's grade).</summary>
        TooSteep,

        /// <summary>The structure curves more tightly than the new deck's traffic may.</summary>
        TooTight,

        /// <summary>The structure's type cannot carry a deck there (cables or arch ribs in the way, or a tunnel asked for a second level).</summary>
        CannotCarryDeck,

        /// <summary>A lower deck would come too near the ground or the water anywhere along the bridge.</summary>
        NoRoomBelow,

        /// <summary>The new deck would pass too low over something under it (a road, a roof, boats).</summary>
        TooLow,

        /// <summary>The structure already carries a deck there.</summary>
        Taken,

        /// <summary>The new deck's cross-section is not valid.</summary>
        BadSection,

        /// <summary>A road's deck would come too near dangerous goods of a goods terminal (#1363).</summary>
        NearDanger,

        /// <summary>The bridge is being taken down, or replaced by another (#1765).</summary>
        UnderWorks,

        /// <summary>The bridge's arches, trusses or girders stand at the edge a deck would be built onto (#1765).</summary>
        EdgeTaken,

        /// <summary>The first pier of the bridge beyond stands where the lower road of a double-deck truss goes on (#1765).</summary>
        PierBeyond,
    }

    /// <summary>
    /// Bridges and tunnels that carry more than one kind of transport (issue
    /// #34): a second deck added to an existing structure, beside its own
    /// (road and railway on one wider deck, or in two cells of one tunnel), or
    /// on a second level under or over it (a double-deck bridge). Each deck
    /// is a segment of its own network, joining roads or railways at its own
    /// ends; the structure keeps to the strictest limits of what it carries.
    /// Pure arithmetic: the road editor applies it.
    /// </summary>
    public static class SharedStructures
    {
        /// <summary>Width of the barrier (a concrete wall with a fence) between two decks side by side, metres.</summary>
        public const float Barrier = 1.0f;

        /// <summary>
        /// A deck beside the structure's own widens it: the deck is priced in
        /// full, but only this share of the pier price (taller piers, by the
        /// metre high) comes again, since the piers and foundations are widened
        /// rather than built a second time.
        /// </summary>
        public const double BesideHeightShare = 0.5;

        /// <summary>
        /// A deck on a second level costs its deck area at the span's price
        /// times this (the bracing between the decks and the stiffer structure);
        /// it needs no piers of its own.
        /// </summary>
        public const double SecondDeckFactor = 1.25;

        /// <summary>
        /// A second cell in a tunnel pays this share of digging its own bore
        /// (one wider dig, one set of portals); the fit-out and safety works
        /// are the tunnel's own and are not paid again.
        /// </summary>
        public const double SharedBoreShare = 0.75;

        /// <summary>Shortest deck worth adding, metres.</summary>
        public const float MinLength = 8f;

        /// <summary>Distance between the centre lines of two decks side by side, metres: half of each and the barrier between.</summary>
        public static float SideOffset(float hostWidth, float guestWidth) => hostWidth * 0.5f + Barrier + guestWidth * 0.5f;

        /// <summary>
        /// Height between the two running surfaces of a double deck, metres:
        /// the lower deck's clear height and the upper deck's depth.
        /// </summary>
        public static float DeckGap(float lowerClearance, float upperDeckDepth) => Math.Max(0f, lowerClearance) + Math.Max(0f, upperDeckDepth);

        /// <summary>How deep the floor under the upper road of a double-deck truss is, from the road down, metres (#1765).</summary>
        public const float UpperFloor = 1.4f;

        /// <summary>
        /// How far under its own road the lower road of a double-deck truss lies (<see cref="BridgeForm.DoubleDeckTruss"/>,
        /// #1765): on the beams between the lower chords of the shallowest span. 0 where the spans are of other designs too,
        /// and where that leaves less than <paramref name="clearance"/> under the upper floor.
        /// </summary>
        public static float LowerRoad(IReadOnlyList<BridgeSpan> spans, BridgeRules rules, float clearance, float deckDepth)
        {
            float depth = float.PositiveInfinity;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].Type != BridgeType.Girder || spans[i].Form != BridgeForm.DoubleDeckTruss) return 0f;
                depth = Math.Min(depth, rules.DepthAt(spans[i].Type, spans[i].Length, spans[i].Form));
            }

            return spans.Count > 0 && depth - deckDepth >= DeckGap(clearance, Math.Max(deckDepth, UpperFloor)) ? depth - deckDepth : 0f;
        }

        /// <summary>
        /// How far the new deck's running surface stands above (positive) or
        /// below (negative) the structure's own: 0 beside it.
        /// </summary>
        public static float Rise(DeckUse host, DeckUse guest, StructureLevel level, float deckDepth) => level switch
        {
            StructureLevel.Below => -DeckGap(guest.Clearance, deckDepth),
            StructureLevel.Above => DeckGap(host.Clearance, deckDepth),
            _ => 0f,
        };

        /// <summary>The steepest grade the structure may have: the stricter of its decks' (a road-and-rail bridge keeps to the railway's).</summary>
        public static float GradeLimit(DeckUse a, DeckUse b) => Math.Min(a.MaxGrade, b.MaxGrade);

        /// <summary>The tightest curve the structure may have: the stricter of its decks'.</summary>
        public static float LeastRadius(DeckUse a, DeckUse b) => Math.Max(a.LeastRadius, b.LeastRadius);

        /// <summary>Whether the structure's line suits both decks: its steepest grade and its tightest curve.</summary>
        public static ShareProblem CheckLine(DeckUse host, DeckUse guest, float grade, float radius)
        {
            if (grade > GradeLimit(host, guest) + 0.0005f)
            {
                return ShareProblem.TooSteep;
            }

            return radius + 1e-3f < LeastRadius(host, guest) ? ShareProblem.TooTight : ShareProblem.None;
        }

        /// <summary>
        /// Whether a span can carry a deck at this level: beside, any span (the
        /// deck is widened) whose edge is free (<see cref="BridgeFormSpec.HoldsEdge"/>); under it, any but an arch under the deck, whose
        /// ribs and columns fill the space, and a span that opens (its deck, machinery
        /// and counterweight move, #1765); over it, only spans with nothing
        /// above their deck (no cables, stays or tied arch).
        /// </summary>
        public static bool CanCarry(BridgeType type, bool archAbove, StructureLevel level) => level switch
        {
            StructureLevel.Below => (type != BridgeType.Arch || archAbove) && !type.IsMovable(),
            StructureLevel.Above => type == BridgeType.Viaduct || type == BridgeType.Girder || (type == BridgeType.Arch && !archAbove),
            _ => true,
        };

        /// <summary>
        /// As <see cref="CanCarry(BridgeType, bool, StructureLevel)"/> for a design (#1765). A design with two decks takes the
        /// second one inside it (<see cref="StructureLevel.Below"/>), where its trusses over that span are as deep as the two
        /// need, and none above. Nothing goes over trusses or girders that stand beside the
        /// deck; nothing goes under a deck on trusses or trestle girders, which fill the space, nor on a ribbon or
        /// pontoons, which hold none either way. Beside, the whole must keep to the design's greatest width.
        /// </summary>
        /// <param name="span">Length of the span, metres.</param>
        /// <param name="needs">From the upper deck's road to the underside of the lower one, metres.</param>
        /// <param name="width">Width of all the decks side by side with the new one, metres; 0 where that is not known.</param>
        public static bool CanCarry(BridgeFormSpec form, bool archAbove, StructureLevel level, float span, float needs, float width = 0f)
        {
            if (level == StructureLevel.Beside) return form.MostWidth <= 0f || width <= form.MostWidth + 1e-3f;
            if (form.TwoDecks) return level == StructureLevel.Below && needs <= form.DepthAt(span) + 1e-3f;
            switch (form.Form)
            {
                case BridgeForm.StressRibbon:
                case BridgeForm.Floating:
                case BridgeForm.FloatingDraw:
                    return false;
                case BridgeForm.DeckTruss:
                case BridgeForm.SteelTrestle:
                    if (level == StructureLevel.Below) return false;
                    break;
            }

            if (level == StructureLevel.Above && form.HeightAt(span) > 0f) return false;
            return CanCarry(form.Family, archAbove, level);
        }

        /// <summary>Price of the new deck along one span of the structure, euros.</summary>
        public static double SpanCost(BridgeRules rules, BridgeType type, float span, float guestWidth, float meanHeight, StructureLevel level,
            BridgeForm form = BridgeForm.Standard, BridgeLoads loads = BridgeLoads.None)
        {
            rules ??= BridgeRules.Current;
            if (span <= 0f || guestWidth <= 0f)
            {
                return 0.0;
            }

            if (level == StructureLevel.Beside)
            {
                float width = guestWidth + Barrier;
                return rules.SpanCost(type, span, width, 0f, form, loads) + span * (double)width * rules.PierCost(meanHeight) * BesideHeightShare;
            }

            return rules.SpanCost(type, span, guestWidth, 0f, form, loads) * SecondDeckFactor;
        }

        /// <summary>Price of a second cell in a tunnel, euros, from what its own bore would cost dug alone and the fit-out within that.</summary>
        public static double TunnelCost(double ownCost, double ownEquipmentCost) => Math.Max(0.0, ownCost - ownEquipmentCost) * SharedBoreShare;

        /// <summary>
        /// A line added to a tunnel built as a box shares one wall and the trench with it (#1679): it pays this share
        /// of digging its own box. An estimate: one of a two-lane cell's two outer walls is about a tenth of its price.
        /// </summary>
        public const double SharedBoxShare = 0.9;

        /// <summary>
        /// Price of a line in a shared box (#1679), euros: what its own box would cost dug alone, without the fit-out and
        /// safety works within that and without a casting basin of its own (<paramref name="setupCost"/>).
        /// </summary>
        public static double SharedBoxCost(double ownCost, double ownEquipmentCost, double setupCost) =>
            Math.Max(0.0, ownCost - ownEquipmentCost - setupCost) * SharedBoxShare;

        /// <summary>
        /// Where a lower deck fits under a bridge (metres along it, between
        /// <paramref name="from"/> and <paramref name="to"/>): the longest
        /// stretch where the lowered deck, <paramref name="gap"/> under the
        /// bridge's, still stands <paramref name="least"/> or more above the
        /// ground (or the water). False when no stretch of
        /// <see cref="MinLength"/> fits.
        /// </summary>
        public static bool LowerDeckReach(IReadOnlyList<BridgeStation> stations, float from, float to, float gap, float least,
            out float start, out float end)
        {
            start = end = 0f;
            float bestLength = 0f;
            float runStart = float.NaN, runEnd = float.NaN;
            for (int k = 0; k <= stations.Count; k++)
            {
                bool inside = k < stations.Count && stations[k].Along >= from - 1e-3f && stations[k].Along <= to + 1e-3f;
                bool fits = false;
                if (inside)
                {
                    BridgeStation s = stations[k];
                    float under = s.Wet ? Math.Max(s.Ground, s.Water) : s.Ground;
                    fits = s.Deck - gap - under >= least - 1e-3f;
                }

                if (fits)
                {
                    if (float.IsNaN(runStart)) runStart = stations[k].Along;
                    runEnd = stations[k].Along;
                    continue;
                }

                if (!float.IsNaN(runStart) && runEnd - runStart > bestLength)
                {
                    bestLength = runEnd - runStart;
                    start = runStart;
                    end = runEnd;
                }

                runStart = runEnd = float.NaN;
            }

            return bestLength >= MinLength;
        }
    }
}
