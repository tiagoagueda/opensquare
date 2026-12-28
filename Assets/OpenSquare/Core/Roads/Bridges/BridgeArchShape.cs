using System;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// The line of an arch along its span (#1765): how far under the road and over it an arch of each design reaches, one
    /// rule for its drawing, for what may pass under it and for height limits. Places along the span are
    /// <c>v</c>: -1 at one end, 0 at the crown, 1 at the other end. A family's first design is a parabola without
    /// thickness, as before there were others. Plain arithmetic: the same on every machine.
    /// </summary>
    public static class BridgeArchShape
    {
        /// <summary>
        /// The span over the thickness of the pier between two vaults where they spring: brick 10.8 (Larpool: 1.68 m for
        /// 18.14 m), stone 7.6 (Ribblehead: 1.8 m for 13.7 m). docs/RULESETS.md.
        /// </summary>
        const float BrickPier = 10.8f, StonePier = 7.6f;

        /// <summary>A pier stands on either side of its middle by no more than this at its foot, metres: inside <see cref="BridgeRules.PierMargin"/> of what it stands beside.</summary>
        public const float PierFootMost = 1.9f;

        /// <summary>How much wider a masonry pier gets to each side for each metre down: Larpool, 1.12 m in 23.6 m on two sides.</summary>
        public const float PierBatter = 0.024f;

        /// <summary>How far masonry stands out beside the deck it carries, metres.</summary>
        public const float MasonryOut = 0.1f;

        /// <summary>Whether a design is a vault of stone or brick: solid over its arch, in a row on masonry piers.</summary>
        public static bool IsVault(BridgeForm form) => form == BridgeForm.StoneArch || form == BridgeForm.BrickArch;

        /// <summary>Half the thickness of the pier between two vaults where they spring, metres; 0 for any other arch.</summary>
        public static float VaultPierHalf(BridgeForm form, float span) =>
            IsVault(form) ? Math.Max(0.4f, Math.Min(PierFootMost - 0.3f, 0.5f * span / (form == BridgeForm.BrickArch ? BrickPier : StonePier))) : 0f;

        /// <summary>
        /// How deep a vault's ring of stones or bricks is, metres: brick 0.84 m for 18.1 m of span; stone 0.57 m at 10 m
        /// and 0.90 m at 20 m (docs/RULESETS.md).
        /// </summary>
        public static float RingDepth(BridgeForm form, float span) => form == BridgeForm.BrickArch ? span / 21.6f : 0.24f + 0.033f * span;

        /// <summary>
        /// How far a vault's underside lies under its crown at <paramref name="v"/>: a piece of a circle between its
        /// piers, or, where it rises more than half its width, half an ellipse; its whole rise from where it springs.
        /// </summary>
        public static float VaultDrop(BridgeForm form, float span, float rise, float v)
        {
            double half = 0.5 * span - VaultPierHalf(form, span), x = Math.Abs(v) * 0.5 * span;
            if (rise <= 0f || half <= 0.0 || x >= half) return rise;
            if (rise >= half) return (float)(rise * (1.0 - Math.Sqrt(1.0 - x * x / (half * half))));
            double radius = (half * half + (double)rise * rise) / (2.0 * rise);
            return (float)(radius - Math.Sqrt(radius * radius - x * x));
        }

        /// <summary>
        /// From the road down to the underside of the arch at <paramref name="v"/>, metres; 0 or less where it is over
        /// the road. For an arch that rises through the deck, with its springings as deep as they may be.
        /// </summary>
        public static float Under(BridgeFormSpec arch, float span, bool above, float v)
        {
            float rise = arch.RiseAt(span);
            if (above) return arch.BelowShare > 0f ? arch.RibAt(span) + rise * v * v - Crown(arch, span) : 0f;
            return arch.DepthAt(span) + arch.RibAt(span) + (IsVault(arch.Form) ? VaultDrop(arch.Form, span, rise, v) : rise * v * v);
        }

        /// <summary>From the road up to the top of an arch over it at <paramref name="v"/>, metres.</summary>
        public static float Over(BridgeFormSpec arch, float span, bool above, float v) =>
            above ? Crown(arch, span) * (1f - v * v) + arch.RibAt(span) * v * v : 0f;

        /// <summary>How deep an arch's rib is at <paramref name="v"/> along it (-1 to 1), square to its line: concrete, trusses and arches through the deck get deeper towards their springings.</summary>
        public static float RibDepthAt(BridgeFormSpec spec, float span, float v)
        {
            float rib = spec.RibAt(span), w = Math.Abs(v);
            switch (spec.Form)
            {
                case BridgeForm.ConcreteDeckArch: return rib * (1f + 0.8f * w * w); // 1/72 of the span at the crown, 1/40 at the springings (Bixby Creek)
                case BridgeForm.SteelDeckArch when spec.TrussRibsAt(span): return rib * (1f + 0.5f * w * w);
                case BridgeForm.HalfThroughArch: // 3 m over the deck, up to 4.5 m under it (Dongping)
                    float crossing = (float)Math.Sqrt(1f - spec.BelowShare);
                    return rib * (1f + 0.5f * Math.Max(0f, Math.Min(1f, (w - crossing) / Math.Max(0.05f, 1f - crossing))));
                default: return rib;
            }
        }

        /// <summary>How tall a rib is upright at <paramref name="v"/>, where its line falls by <paramref name="fall"/> metres from the crown to each end.</summary>
        public static float RibHeightAt(BridgeFormSpec spec, float span, float fall, float v)
        {
            float slope = 4f * fall * v / Math.Max(1f, span);
            return RibDepthAt(spec, span, v) * (float)Math.Sqrt(1f + slope * slope);
        }

        /// <summary>The height of an arch's crown over the road, for one that rises over it.</summary>
        public static float Crown(BridgeFormSpec arch, float span) => arch.RiseAt(span) * (1f - arch.BelowShare);

        /// <summary>Whether an arch pushes outwards against foundations of its own at the ends of its span; a tied one is held together by its deck.</summary>
        public static bool Springs(BridgeForm form, bool above) => !above || form == BridgeForm.HalfThroughArch;
    }
}
