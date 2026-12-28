using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What is under a design's deck, for the lines that may hang there (#1765).</summary>
    public enum BridgeDeckSpace : byte
    {
        /// <summary>Beams, trusses, frames or a slab, with open air between and beside them: gas that leaks blows away.</summary>
        Open,

        /// <summary>A closed box girder, a pontoon or a canal's trough: gas that leaks stays in it.</summary>
        Box,

        /// <summary>Masonry vaults with earth or rubble up to the road: lines lie in the fill.</summary>
        Filled,
    }

    public sealed partial class BridgeFormSpec
    {
        BridgeDeckSpace? m_Space;

        /// <summary>What is under its deck, for the lines a bridge carries: its design's own unless a ruleset says otherwise.</summary>
        public BridgeDeckSpace Space
        {
            get => m_Space ?? SpaceOf(Family, Form);
            set => m_Space = value;
        }

        static BridgeDeckSpace SpaceOf(BridgeType family, BridgeForm form) => form switch
        {
            BridgeForm.StoneArch or BridgeForm.BrickArch or BridgeForm.GreenBridge => BridgeDeckSpace.Filled,
            BridgeForm.BoxGirder or BridgeForm.CantileverBox or BridgeForm.SegmentalBox or BridgeForm.CanalBridgeConcrete or BridgeForm.CanalBridgeSteel
                or BridgeForm.Extradosed or BridgeForm.OnePylon or BridgeForm.SeveralPylons or BridgeForm.SelfAnchored
                or BridgeForm.Floating or BridgeForm.FloatingDraw => BridgeDeckSpace.Box,
            BridgeForm.Standard => family == BridgeType.Girder || family == BridgeType.CableStayed || family == BridgeType.Suspension ? BridgeDeckSpace.Box : BridgeDeckSpace.Open,
            _ => BridgeDeckSpace.Open,
        };
    }

    /// <summary>The bridge a set of lines is to hang under: one structure from abutment to abutment.</summary>
    public struct BridgeLineSite
    {
        /// <summary>From one abutment to the other, its longest span, and its deck at its narrowest, metres.</summary>
        public float Length, LongestSpan, Width;

        /// <summary>A span that does not open has a closed box, or fill, under its deck.</summary>
        public bool Closed;

        /// <summary>It carries vacuum tubes on pylons: there is no deck.</summary>
        public bool NoDeck;

        /// <summary>A span of it opens for boats: there the lines go down its piers and lie under the channel.</summary>
        public bool Opens;

        /// <summary>Counts another span of the bridge in, <paramref name="width"/> metres of deck carrying <paramref name="loads"/>.</summary>
        public void Add(in BridgeSpan span, float width, BridgeLoads loads, BridgeRules rules)
        {
            bool first = Length <= 0f;
            BridgeFormSpec form = rules.FormOf(span.Type, span.Form);
            width = 2f * form.HalfOf(width * 0.5f);
            Length += Math.Max(0f, span.Length);
            LongestSpan = Math.Max(LongestSpan, span.Length);
            Width = first ? width : Math.Min(Width, width);
            NoDeck |= (loads & BridgeLoads.Tube) != 0;
            if (span.Type.IsMovable()) Opens = true;
            else Closed |= (loads & BridgeLoads.Maglev) != 0 || form.Space != BridgeDeckSpace.Open;
        }

        /// <summary>One structure of a planned road or track.</summary>
        public static BridgeLineSite Of(IReadOnlyList<BridgeSpan> spans, CrossSection section, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            var site = new BridgeLineSite();
            BridgeLoads loads = BridgeTraffic.Of(section);
            for (int i = 0; i < spans.Count; i++) site.Add(spans[i], section.HalfWidth * 2f, loads, rules);
            return site;
        }
    }

    /// <summary>Why a bridge cannot carry a line. Sent in no command and not saved.</summary>
    public enum BridgeLineProblem : byte
    {
        None,

        /// <summary>Tubes on pylons: there is no deck to hang a line under.</summary>
        NoDeck,

        /// <summary>A gas main under a closed box, or in fill.</summary>
        Gas,

        /// <summary>A cable of the national grid over a small bridge.</summary>
        Transmission,

        /// <summary>The deck is narrower than the lines side by side.</summary>
        Room,
    }

    /// <summary>
    /// The utility lines a bridge carries under its deck (#1765): the same lines as a tunnel's (<see cref="BoreLines"/>),
    /// which also have their prices, works, names and sizes. Here is only what a bridge has of its own: which lines it may
    /// carry and what its works close. Like a tunnel's they are the way's utility modules, so they join their networks at
    /// its ends and are saved with it.
    /// </summary>
    public static class BridgeLines
    {
        /// <summary>Whether a bridge is large enough for a cable of the national grid: by its length or by its longest span.</summary>
        public static bool Large(in BridgeLineSite site, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            return site.Length >= rules.TransmissionLength - 1e-3f || site.LongestSpan >= rules.TransmissionSpan - 1e-3f;
        }

        /// <summary>Why a new bridge cannot carry these lines, the lasting reasons first.</summary>
        public static BridgeLineProblem Problem(BoreLineSet lines, in BridgeLineSite site, BridgeRules rules = null) => Problem(lines, lines, site, rules);

        /// <summary>The same for one more line on a bridge that stands: what it carries already is not judged, only counted.</summary>
        public static BridgeLineProblem ProblemToAdd(BoreLineSet carried, BoreLine line, in BridgeLineSite site, BridgeRules rules = null) =>
            carried.Has(line) ? BridgeLineProblem.None : Problem(carried.With(line), BoreLineSet.None.With(line), site, rules);

        /// <summary>The same for the bridge a standing one is to become (another design, a narrower deck): lines it could not carry before either are left alone.</summary>
        public static BridgeLineProblem ProblemToKeep(BoreLineSet carried, in BridgeLineSite was, in BridgeLineSite becomes, BridgeRules rules = null)
        {
            BridgeLineProblem now = Problem(carried, becomes, rules);
            return now == BridgeLineProblem.None || Problem(carried, was, rules) == now ? BridgeLineProblem.None : now;
        }

        static BridgeLineProblem Problem(BoreLineSet lines, BoreLineSet judged, in BridgeLineSite site, BridgeRules rules)
        {
            rules ??= BridgeRules.Current;
            if (judged == BoreLineSet.None || site.Length <= 0f) return BridgeLineProblem.None;
            if (site.NoDeck) return BridgeLineProblem.NoDeck;
            if (judged.Has(BoreLine.Gas) && site.Closed && !rules.GasUnderClosedDecks) return BridgeLineProblem.Gas;
            if (judged.Has(BoreLine.Transmission) && !Large(site, rules)) return BridgeLineProblem.Transmission;
            return WidthOf(lines) > site.Width + 1e-3f ? BridgeLineProblem.Room : BridgeLineProblem.None;
        }

        /// <summary>The metres across that a set of lines takes side by side, by what each takes in a tunnel (<see cref="BoreLineRules.Width"/>).</summary>
        public static float WidthOf(BoreLineSet lines)
        {
            BoreLineRules rules = TunnelRules.Current.Lines;
            float width = 0f;
            foreach (BoreLine line in BoreLines.In(lines)) width += rules.Width(line);
            return width;
        }

        /// <summary>The reason in the player's words, translated; null for none.</summary>
        public static string Why(BridgeLineProblem problem, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            return problem switch
            {
                BridgeLineProblem.None => null,
                // TRANSLATORS: Why a bridge cannot carry a pipe or cable. In the road tool's hint, on the bridge's card and in the console
                BridgeLineProblem.NoDeck => Translations.T("A vacuum tube stands on pylons: there is no deck to hang lines under."),
                // TRANSLATORS: Why a bridge cannot carry a gas main: leaking gas would collect in a closed box or in the fill of a stone arch. In the road tool's hint, on the bridge's card and in the console
                BridgeLineProblem.Gas => Translations.T("A gas main may only hang under an open deck: beams, a truss or an open arch, where leaking gas blows away."),
                // TRANSLATORS: Why a bridge cannot carry a cable of the national grid. {0} is the least length of the bridge and {1} the least length of its longest span. In the road tool's hint, on the bridge's card and in the console
                BridgeLineProblem.Transmission => Translations.T("A transmission cable is only laid over a large bridge: {0} long, or with a span of {1}.",
                    DisplayUnits.Length(rules.TransmissionLength), DisplayUnits.Length(rules.TransmissionSpan)),
                // TRANSLATORS: Why a bridge cannot carry all the pipes and cables chosen for it. In the road tool's hint, on the bridge's card and in the console
                _ => Translations.T("The bridge is too narrow for all these lines. Leave some out."),
            };
        }

        /// <summary>
        /// Why a design in the player's hand, before a bridge is drawn, can never carry a line: what does not hang on its
        /// length. Null design: the game picks one, so nothing is known.
        /// </summary>
        public static BridgeLineProblem ProblemInHand(BoreLine line, CrossSection section, BridgeFormSpec design, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            var site = new BridgeLineSite { Length = float.MaxValue, LongestSpan = float.MaxValue, Width = section.HalfWidth * 2f };
            BridgeLoads loads = BridgeTraffic.Of(section);
            site.NoDeck = (loads & BridgeLoads.Tube) != 0;
            site.Closed = (loads & BridgeLoads.Maglev) != 0 || (design != null && !design.Family.IsMovable() && design.Space != BridgeDeckSpace.Open);
            return Problem(BoreLineSet.None.With(line), site, rules);
        }

        /// <summary>What to tell the player the works on a line do to the bridge's traffic, in English for the UI to translate, after the price and the days.</summary>
        public static string WorksNote(bool oneLane) => oneLane
            // TRANSLATORS: On a bridge's card and in the console, after the price and the days of hanging a pipe or cable under the bridge or taking it out
            ? Translations.Mark("One lane or track is closed meanwhile.")
            // TRANSLATORS: On a bridge's card and in the console, after the price and the days of hanging a pipe or cable under the bridge or taking it out: it has only one lane
            : Translations.Mark("The bridge is closed meanwhile.");

        // TRANSLATORS: On the card of a bridge with a span that opens for boats, about the pipes and cables it carries
        public static readonly string UnderChannel = Translations.Mark("At the span that opens, lines go down the piers and lie under the channel.");

        // TRANSLATORS: Why a pipe or cable cannot be laid under a road with the utility tool: the road is on a bridge, where laying a line closes a lane for works. The bridge's card has the buttons for it
        public static readonly string OnCard = Translations.Mark("On a bridge, add lines from the bridge's card: the works close a lane.");
    }
}
