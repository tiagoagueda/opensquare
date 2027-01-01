using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Underground
{
    /// <summary>Whether a road's tunnel keeps the road's sidewalks (#1744). Part of the save format: append only.</summary>
    public enum TunnelSidewalks : byte
    {
        /// <summary>
        /// No choice was kept: a tunnel from before there was one, or works that have none (a roundabout below
        /// ground). People walk through it, and its bore is as it was dug, without room for them.
        /// </summary>
        Unchosen,

        /// <summary>As the road: its sidewalks go on through the tunnel, in a bore wide enough for them.</summary>
        AsRoad,

        /// <summary>None: the bore is for the vehicles alone, and nobody walks through.</summary>
        None,
    }

    /// <summary>
    /// Sidewalks in road tunnels (#1744): which tunnels can keep them, how wide they are on each side, what
    /// closing them does to the road's lanes, and what widening a built tunnel for them costs. Unity-free.
    /// </summary>
    public static class TunnelSidewalkRules
    {
        /// <summary>Whether people walk through a tunnel built like that.</summary>
        public static bool Walked(TunnelSidewalks built) => built != TunnelSidewalks.None;

        /// <summary>Whether the bore of a tunnel built like that has room for the sidewalks.</summary>
        public static bool Sized(TunnelSidewalks built) => built == TunnelSidewalks.AsRoad;

        /// <summary>
        /// Whether a tunnel of this road has the choice: a road, a bus road or a tram street with sidewalks beside
        /// its traffic. A street for people alone or a footpath's tunnel is all walkway, and a railway has none.
        /// </summary>
        public static bool Applies(CrossSection section, TunnelUse use)
        {
            if (section == null || (use != TunnelUse.Road && use != TunnelUse.BusRoad && use != TunnelUse.Tram)) return false;
            bool walk = false, traffic = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                walk |= lane.Type == LaneType.Sidewalk;
                traffic |= lane.Type == LaneType.Driving || lane.Type == LaneType.Bus || lane.Type == LaneType.LightRail || lane.Type == LaneType.SharedLeftTurn;
            }

            return walk && traffic;
        }

        /// <summary>
        /// How a new tunnel is built: as the road unless the player asks for none. Two decks never have
        /// sidewalks: the carriageways lie one over the other, with no room beside them.
        /// </summary>
        public static TunnelSidewalks Built(bool applies, bool none, bool decks) =>
            applies && (none || decks) ? TunnelSidewalks.None : TunnelSidewalks.AsRoad;

        /// <summary>The sidewalks' width on each side of the road's centre line, metres.</summary>
        public static void Widths(CrossSection section, out float left, out float right)
        {
            left = right = 0f;
            if (section == null) return;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.Sidewalk) continue;
                if (section.LaneOffset(i) < 0f) left += section.Lanes[i].Width;
                else right += section.Lanes[i].Width;
            }
        }

        /// <summary>
        /// The road as its lanes are through a tunnel without sidewalks: every strip keeps its place and width, and
        /// the sidewalks are strips nobody moves on, so people on foot find another way. The same section when it has none.
        /// </summary>
        public static CrossSection Closed(CrossSection section)
        {
            if (section == null || !section.Has(LaneType.Sidewalk)) return section;
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                if (lane.Type != LaneType.Sidewalk) continue;
                lane.Type = LaneType.Buffer;
                lane.Turns = TurnMask.None;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>
        /// How much wider the inside of one bore is with the sidewalks, as a share of a bore's width without: 0 when
        /// no wider. Bore against bore, whatever their number: a tunnel's upkeep counts every bore it has already, so
        /// a second bore kept as dug (#1758) adds nothing here.
        /// </summary>
        public static double WidthShare(in TunnelSection without, in TunnelSection with)
        {
            double before = without.InnerWidth, after = with.InnerWidth;
            return before > 0.0 && after > before ? after / before - 1.0 : 0.0;
        }

        /// <summary>
        /// What the wider bores add to the upkeep a year, cents: a metre of bore costs more to inspect, clean and
        /// light by the share its inside is wider (an estimate: the rules price a metre of bore whatever its width),
        /// for every bore the tunnel has.
        /// </summary>
        public static long UpkeepExtraCents(in TunnelSection without, in TunnelSection with, float length, long perMetreYearCents) =>
            (long)Math.Round(Math.Max(0f, length) * Math.Max(1, with.Bores) * (double)perMetreYearCents * WidthShare(without, with));

        /// <summary>Why a built tunnel cannot be made wider for sidewalks, in English (translated when shown), or null.</summary>
        public static string WidenProblem(DigMethod method, TunnelForm form)
        {
            if (form == TunnelForm.DoubleDeck)
            {
                // TRANSLATORS: Why a tunnel cannot get sidewalks. Two decks: one carriageway over the other in one bore
                return Translations.Mark("A tunnel with two decks has no room for sidewalks.");
            }

            return method == DigMethod.ImmersedTube || method == DigMethod.Floating
                // TRANSLATORS: Why a tunnel cannot get sidewalks. Such a tunnel is a tube sunk into the bed of a river or the sea, or floating in the water
                ? Translations.Mark("A tube in the water cannot be made wider.") : null;
        }

        /// <summary>Square metres dug for a metre of tunnel: the outside of every bore, or of the one box.</summary>
        public static double DugArea(in TunnelSection s)
        {
            if (s.Shape == TunnelShape.Box) return s.TotalWidth * (double)s.OuterHeight;
            double one = s.Shape == TunnelShape.Circular
                ? Math.PI * 0.25 * s.OuterWidth * s.OuterWidth
                // Upright walls under an arch: the box round it less the corners the arch leaves.
                : s.OuterWidth * (double)s.OuterHeight - (1.0 - Math.PI * 0.25) * s.OuterWidth * Math.Min(s.OuterHeight, s.ArchRise + s.Lining);
            return one * Math.Max(1, s.Bores);
        }

        /// <summary>
        /// What widening a stretch of a built tunnel from one set of bores to another costs, cents: the ground
        /// between the two dug at the method's own price in that ground, as when it was built; a box dug from the
        /// surface also its wider slabs. Once for the whole tunnel comes <see cref="WidenSetupCents"/>. 0 when the
        /// method cannot (<see cref="WidenProblem"/>) or nothing grows.
        /// </summary>
        public static long WidenCents(DigMethod method, DigClass ground, in TunnelSection from, in TunnelSection to, float length, DigRates rates = null)
        {
            rates ??= DigRates.Current;
            double more = DugArea(to) - DugArea(from);
            if (more <= 0.0 || length <= 0f) return 0;
            int g = Math.Max(0, Math.Min(2, (int)ground));
            double volume = more * length;
            switch (method)
            {
                case DigMethod.CutAndCover:
                    return (long)Math.Round(volume * rates.CutAndCoverExcavationPerCubicMetreCents[g]
                        + Math.Max(0f, to.TotalWidth - from.TotalWidth) * (double)length * rates.CutAndCoverSlabPerSquareMetreCents);
                case DigMethod.TunnelBoring:
                    return (long)Math.Round(volume * rates.TunnelBoringPerCubicMetreCents[g]);
                case DigMethod.DrillAndBlast:
                    // Soil is not blasted: a tunnel blasted in rock that ends in soil is priced as in soft rock.
                    return (long)Math.Round(volume * rates.DrillAndBlastPerCubicMetreCents[Math.Max(1, g)]);
                default:
                    return 0;
            }
        }

        /// <summary>What setting a method up again for a widening costs, cents: its machines and shafts, as for a new tunnel.</summary>
        public static long WidenSetupCents(DigMethod method, DigRates rates = null)
        {
            rates ??= DigRates.Current;
            return method == DigMethod.TunnelBoring ? rates.TunnelBoringSetupCents : method == DigMethod.DrillAndBlast ? rates.DrillAndBlastSetupCents : 0;
        }

        /// <summary>
        /// Days the widening takes: the method's set-up and its own pace in that ground; a quarter longer one bore at a time.
        /// Without <paramref name="setUp"/> the method stands ready in the tunnel (works of the same kind are under way, #1758).
        /// </summary>
        public static int WidenDays(DigMethod method, DigClass ground, float length, bool oneBoreAtATime, DigRates rates = null, bool setUp = true)
        {
            rates ??= DigRates.Current;
            int g = Math.Max(0, Math.Min(2, (int)ground));
            (int setup, float pace) = method switch
            {
                DigMethod.CutAndCover => (0, rates.CutAndCoverMetresPerDay[g]),
                DigMethod.TunnelBoring => (rates.TunnelBoringSetupDays, rates.TunnelBoringMetresPerDay[g]),
                DigMethod.DrillAndBlast => (rates.DrillAndBlastSetupDays, rates.DrillAndBlastMetresPerDay[Math.Max(1, g)]),
                _ => (0, 0f),
            };
            if (pace <= 0f || length <= 0f) return 0;
            if (!setUp) setup = 0;
            return Math.Max(1, (int)Math.Ceiling((setup + length / pace) * (oneBoreAtATime ? 1.25 : 1.0) - 1e-6));
        }

        /// <summary>The name of a choice, in English (translated when shown).</summary>
        public static string Name(bool kept) => kept
            // TRANSLATORS: A choice for a road tunnel: the road's sidewalks go on through it. Short text: keep the translation short too
            ? Translations.Mark("Sidewalks as the road")
            // TRANSLATORS: A choice for a road tunnel: it has no sidewalks, so nobody walks through. Short text: keep the translation short too
            : Translations.Mark("No sidewalks");
    }
}
