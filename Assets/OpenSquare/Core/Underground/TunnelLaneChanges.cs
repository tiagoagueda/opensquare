using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The rules a standing tunnel is measured by. A tunnel's bores, equipment and upkeep are worked out from its road
    /// or track, not kept, so one from an older save stays as it was built only while the rules of then are asked.
    /// Part of the save format (<c>core.tunnel-bores</c>): append only. The numbers are not in order of age.
    /// </summary>
    public enum TunnelDugRule : byte
    {
        /// <summary>Today's rules: every tunnel built since they are the game's.</summary>
        Today = 0,

        /// <summary>From before a bore was dug for every strip it carries (#1744), and so from before <see cref="BeforeLoadingGauge"/> too: the oldest.</summary>
        BeforeStrips = 1,

        /// <summary>
        /// From before #1763, dug for every strip. A railway's bores are not sized for its loading gauge nor for more
        /// than two tracks, a hard shoulder saves a road its lay-bys, a road without cars counts as one of two ways, and
        /// two decks climb as steeply as any road tunnel may.
        /// </summary>
        BeforeLoadingGauge = 2,
    }

    /// <summary>
    /// The bores of a tunnel as they were dug, kept where the road or track in them now needs less (#1758): a change
    /// of lanes that makes it narrower leaves the bores as they are, and nothing is paid back. Unset (no bores) on
    /// every other tunnel, whose bores are the ones its lanes need. Saved in <c>core.tunnel-bores</c>.
    /// </summary>
    public struct TunnelDugBore
    {
        /// <summary>
        /// The rules the tunnel was dug by, where it comes from a city saved before today's: it stays as it was dug.
        /// What its lanes need is told by the rules of then (<see cref="TunnelStrips.Before"/>: the traffic
        /// lanes alone, with its sidewalks where it has room for them), so its bores, equipment, upkeep and room below
        /// ground are what they were, and nothing is billed. Until a change of its lanes that needs more than it has is
        /// built as tunnel works: from then on it is as any tunnel (<see cref="TunnelLaneChanges.ChangePinned"/>).
        /// </summary>
        public TunnelDugRule Rule;

        /// <summary>Whether it stays as it was dug by rules older than today's (<see cref="Rule"/>).</summary>
        public readonly bool Pinned => Rule != TunnelDugRule.Today;

        /// <summary>Bores side by side as dug; 0 when nothing is kept.</summary>
        public byte Bores;

        /// <summary>One bore as dug: see the fields of the same names of <see cref="TunnelSection"/>.</summary>
        public float InnerWidth, InnerHeight, Lining, OuterWidth, OuterHeight, CentreAbove, BoreSpacing, FreeArea, ArchRise;

        /// <summary>Whether bores are kept that are more than the lanes need (by the rule of then for a <see cref="Pinned"/> tunnel).</summary>
        public readonly bool Kept => Bores > 0;

        /// <summary>The bores of a section, to be kept.</summary>
        public static TunnelDugBore Of(in TunnelSection s) => new TunnelDugBore
        {
            Bores = (byte)Math.Max(1, Math.Min(255, s.Bores)),
            InnerWidth = s.InnerWidth, InnerHeight = s.InnerHeight, Lining = s.Lining, OuterWidth = s.OuterWidth, OuterHeight = s.OuterHeight,
            CentreAbove = s.CentreAbove, BoreSpacing = s.BoreSpacing, FreeArea = s.FreeArea, ArchRise = s.ArchRise,
        };

        /// <summary>
        /// The section its lanes need, in the bores as dug: their number and size are the dug ones, and everything else
        /// (the shape, a second deck) stays as given. Fewer lanes in more bores than they need are spread over them.
        /// The same section when nothing is kept.
        /// </summary>
        public readonly TunnelSection Over(TunnelSection needed)
        {
            if (!Kept) return needed;
            int lanes = Math.Max(1, needed.PerBore) * Math.Max(1, needed.Bores);
            if (needed.Bores != Bores) needed.PerBore = Math.Max(1, (lanes + Bores - 1) / Bores);
            needed.Bores = Bores;
            needed.InnerWidth = InnerWidth;
            needed.InnerHeight = InnerHeight;
            needed.Lining = Lining;
            needed.OuterWidth = OuterWidth;
            needed.OuterHeight = OuterHeight;
            needed.CentreAbove = CentreAbove;
            needed.BoreSpacing = BoreSpacing;
            needed.FreeArea = FreeArea;
            needed.ArchRise = ArchRise;
            return needed;
        }

        /// <summary>Whether the figures can be a bore's: finite, with an inside and a lining. A save's are checked with it.</summary>
        public readonly bool Sound()
        {
            if (Bores < 1 || Bores > 2) return false;
            foreach (float f in new[] { InnerWidth, InnerHeight, Lining, OuterWidth, OuterHeight, CentreAbove, BoreSpacing, FreeArea, ArchRise })
            {
                if (float.IsNaN(f) || float.IsInfinity(f)) return false;
            }

            return InnerWidth > 0f && InnerHeight > 0f && Lining >= 0f && OuterWidth >= InnerWidth && OuterHeight >= InnerHeight && BoreSpacing >= 0f && FreeArea >= 0f && ArchRise >= 0f
                && InnerWidth < 200f && InnerHeight < 200f && OuterWidth < 250f && OuterHeight < 250f && BoreSpacing < 500f;
        }
    }

    /// <summary>What a change of lanes does to a standing tunnel's bores (<see cref="TunnelLaneChanges.Change"/>).</summary>
    public struct TunnelBoreChange
    {
        /// <summary>What the tunnel holds before the change: its bores, and for a tunnel dug by the rule of before the lanes it carries today.</summary>
        public TunnelSection Held;

        /// <summary>The bores after the change: the ones that stand unless they must grow.</summary>
        public TunnelSection After;

        /// <summary>The bores must grow: tunnel works.</summary>
        public bool Grows;

        /// <summary>What to keep of the bores afterwards (<see cref="TunnelDugBore"/>).</summary>
        public TunnelDugBore Keep;
    }

    /// <summary>What a change of the lanes or tracks in a standing tunnel is (#1758).</summary>
    public enum TunnelLaneChangeKind : byte
    {
        /// <summary>The bores are the ones the new lanes need, and the rules ask for nothing more: as on any road.</summary>
        Same,

        /// <summary>The new lanes need less than the bores that are dug: as on any road, and the bores stay as dug.</summary>
        Fits,

        /// <summary>Tunnel works: wider, higher or more bores, or the equipment the rules ask for what runs in it now.</summary>
        Works,
    }

    /// <summary>
    /// Changing the lanes or tracks of a road or railway in a tunnel that stands (#1758, docs/TUNNELS.md "Changing a
    /// tunnel that stands"): whether the bores that are dug hold the new lanes, the bores after the change, what
    /// widening them costs and how long it takes, and which changes of use no works can make. Lanes that fit are an
    /// ordinary rebuild of the road; lanes that need more are tunnel works, priced as the widening for sidewalks is
    /// (<see cref="TunnelSidewalkRules"/>), with the tunnel closed meanwhile; narrower lanes leave the bores as dug
    /// (<see cref="TunnelDugBore"/>). Unity-free.
    /// </summary>
    public static class TunnelLaneChanges
    {
        /// <summary>Bores this much apart in size are the same: figures are rounded to the centimetre.</summary>
        public const float Slack = 0.005f;

        /// <summary>Whether two sets of bores are the same number and size.</summary>
        public static bool Same(in TunnelSection a, in TunnelSection b) =>
            Math.Max(1, a.Bores) == Math.Max(1, b.Bores) && Math.Abs(a.InnerWidth - b.InnerWidth) <= Slack && Math.Abs(a.InnerHeight - b.InnerHeight) <= Slack
            && Math.Abs(a.OuterWidth - b.OuterWidth) <= Slack && Math.Abs(a.OuterHeight - b.OuterHeight) <= Slack
            && (Math.Max(1, a.Bores) < 2 || Math.Abs(a.BoreSpacing - b.BoreSpacing) <= Slack);

        /// <summary>Whether the bores that are dug hold what is needed: as many bores at least, each as wide and as high inside.</summary>
        public static bool Holds(in TunnelSection dug, in TunnelSection needed) =>
            Math.Max(1, needed.Bores) <= Math.Max(1, dug.Bores) && needed.InnerWidth <= dug.InnerWidth + Slack && needed.InnerHeight <= dug.InnerHeight + Slack;

        /// <summary>
        /// The bores of a tunnel whose lanes need <paramref name="needed"/> where <paramref name="dug"/> are kept: the dug
        /// ones while they hold the lanes, else bores as wide as the wider of the two, as high as the higher and as many
        /// as the more. So a tunnel never has less than it was dug with, nor less than its lanes need.
        /// </summary>
        public static TunnelSection Cover(in TunnelDugBore dug, in TunnelSection needed)
        {
            if (!dug.Kept) return needed;
            TunnelSection asDug = dug.Over(needed);
            if (Holds(asDug, needed)) return asDug;
            if (Holds(needed, asDug)) return needed;

            // Neither holds the other: more lanes under a lower roof, or a wider bore where two are dug.
            TunnelSection s = needed.InnerWidth >= asDug.InnerWidth ? needed : asDug;
            float higher = Math.Max(asDug.InnerHeight, needed.InnerHeight) - s.InnerHeight;
            if (higher > 0f)
            {
                // The floor stays where it is: the roof goes up.
                s.InnerHeight += higher;
                s.OuterHeight += higher;
                s.CentreAbove += higher * 0.5f;
                s.FreeArea += higher * s.InnerWidth;
            }

            int bores = Math.Max(Math.Max(1, asDug.Bores), Math.Max(1, needed.Bores));
            if (bores > 1)
            {
                // As far apart as the ground between them was left, or has to be.
                float between = Math.Max(asDug.Bores > 1 ? asDug.BoreSpacing - asDug.OuterWidth : float.NegativeInfinity,
                    needed.Bores > 1 ? needed.BoreSpacing - needed.OuterWidth : float.NegativeInfinity);
                s.BoreSpacing = s.OuterWidth + between;
                if (s.Bores != bores)
                {
                    int lanes = Math.Max(1, s.PerBore) * Math.Max(1, s.Bores);
                    s.PerBore = Math.Max(1, (lanes + bores - 1) / bores);
                    s.Bores = bores;
                }
            }

            return s;
        }

        /// <summary>The same for bores that stand as a section.</summary>
        public static TunnelSection Cover(in TunnelSection dug, in TunnelSection needed) => Cover(TunnelDugBore.Of(dug), needed);

        /// <summary>
        /// What to keep of the bores after a change: nothing when they are the ones the lanes need, else the bores
        /// themselves, which are more.
        /// </summary>
        public static TunnelDugBore Kept(in TunnelSection after, in TunnelSection needed) => Same(after, needed) ? default : TunnelDugBore.Of(after);

        /// <summary>
        /// What new lanes that need <paramref name="needed"/> do to bores that stand as <paramref name="dug"/>: they
        /// grow where they must, and stay as dug otherwise.
        /// </summary>
        public static TunnelBoreChange Change(in TunnelSection dug, in TunnelSection needed)
        {
            TunnelSection after = Cover(dug, needed);
            return new TunnelBoreChange { Held = dug, After = after, Grows = !Same(after, dug), Keep = Kept(after, needed) };
        }

        /// <summary>
        /// The same for a tunnel that stays as it was dug before every strip counted (<see cref="TunnelDugBore.Pinned"/>,
        /// #1744). Its bores (<paramref name="dug"/>) are those of the rule of then, and they carry strips nobody paid a
        /// wider bore for; those stay where they are for nothing. So it holds the lanes it has
        /// (<paramref name="neededBefore"/>: what they need by today's rule), and a change that needs no more than
        /// that, nor more than its bores by the rule of then (<paramref name="asBefore"/>: what the new lanes need by
        /// it), is an ordinary rebuild that leaves the bores and the tunnel as they are. A change that needs more
        /// is tunnel works, from the bores as they stand to the ones the new lanes need by today's rule
        /// (<paramref name="needed"/>): after them it is as any other tunnel. It is that also once its bores hold
        /// its lanes by today's rule. <paramref name="rule"/>: the rule of then it keeps while it stays so.
        /// </summary>
        public static TunnelBoreChange ChangePinned(in TunnelSection dug, in TunnelSection neededBefore, in TunnelSection needed, in TunnelSection asBefore,
            TunnelDugRule rule = TunnelDugRule.BeforeStrips)
        {
            var change = new TunnelBoreChange { Held = Cover(dug, neededBefore) };
            change.Grows = !Same(Cover(change.Held, needed), change.Held) || !Same(Cover(dug, asBefore), dug);
            if (change.Grows)
            {
                change.After = Cover(dug, needed);
                change.Keep = Kept(change.After, needed);
                return change;
            }

            change.After = dug;
            if (Holds(dug, needed))
            {
                change.Keep = Kept(dug, needed);
                return change;
            }

            change.Keep = Same(dug, asBefore) ? default : TunnelDugBore.Of(dug);
            change.Keep.Rule = rule;
            return change;
        }

        /// <summary>
        /// A tunnel from before whose bores hold its new lanes by today's rule, and in which no works were done
        /// (<see cref="ChangePinned"/>): it would be as any other, but where today's rules ask lay-bys of its road or
        /// count its ways otherwise (<see cref="TunnelStrips.AsksOtherwise"/>) it keeps the rules of then, or it would
        /// have works nobody paid for. <paramref name="byThen"/>: what the lanes need by those
        /// (<see cref="TunnelDugRule.BeforeLoadingGauge"/>). Where the bores do not hold that, today's rules it is.
        /// </summary>
        public static TunnelDugBore Stays(in TunnelBoreChange change, in TunnelSection byThen)
        {
            if (change.Grows || change.Keep.Pinned || !Same(Cover(change.After, byThen), change.After)) return change.Keep;
            TunnelDugBore keep = Kept(change.After, byThen);
            keep.Rule = TunnelDugRule.BeforeLoadingGauge;
            return keep;
        }

        /// <summary>
        /// What a change is: works when the bores must grow or the rules ask for equipment that costs more
        /// (<paramref name="moreEquipmentCents"/>); else an ordinary rebuild, with the bores left as dug when the
        /// lanes need less than the tunnel holds.
        /// </summary>
        public static TunnelLaneChangeKind Kind(in TunnelBoreChange change, in TunnelSection needed, long moreEquipmentCents) =>
            change.Grows || moreEquipmentCents > 0 ? TunnelLaneChangeKind.Works
            : Same(change.Held, needed) ? TunnelLaneChangeKind.Same : TunnelLaneChangeKind.Fits;

        /// <summary>
        /// What a change is: works when the bores must grow (<paramref name="after"/> against <paramref name="dug"/>) or
        /// the rules ask for equipment that costs more (<paramref name="moreEquipmentCents"/>); else an ordinary
        /// rebuild, with the bores left as dug when the lanes need less.
        /// </summary>
        public static TunnelLaneChangeKind Kind(in TunnelSection dug, in TunnelSection needed, in TunnelSection after, long moreEquipmentCents) =>
            !Same(after, dug) || moreEquipmentCents > 0 ? TunnelLaneChangeKind.Works
            : Same(dug, needed) ? TunnelLaneChangeKind.Same : TunnelLaneChangeKind.Fits;

        /// <summary>
        /// Why what runs in a standing tunnel cannot become something else by a change of lanes, in English for the UI
        /// to translate, or null: an underpass for people on foot and bicycles lies right under the street, too shallow
        /// for vehicles, and a vacuum tube is a sealed pipe. Every other change is works by the rules of the new use.
        /// <paramref name="holds"/>: the bores that stand were dug for more than the path in them and hold the new
        /// lanes (<see cref="Holds"/> of <see cref="TunnelDugBore"/>). That is a road's tunnel that was made a street
        /// for people, not an underpass: it takes vehicles again.
        /// </summary>
        public static string UseProblem(TunnelUse from, TunnelUse to, bool holds = false)
        {
            if (from == to) return null;
            if (from == TunnelUse.FootCycle && !holds)
            {
                // TRANSLATORS: Why lanes for vehicles cannot be put on a path that runs in an underpass: the underpass was dug for people only. Shown in the lane editor and on the card by the cursor
                return Translations.Mark("An underpass for people on foot and bicycles lies too shallow for vehicles. Build a tunnel for them.");
            }

            if (from == TunnelUse.VacuumTube || to == TunnelUse.VacuumTube)
            {
                // TRANSLATORS: Why a vacuum tube's track cannot become another kind of railway in its tunnel, nor another railway a vacuum tube. Shown in the lane editor and on the card by the cursor
                return Translations.Mark("A vacuum tube runs in a sealed pipe of its own. Build another tunnel for that.");
            }

            return null;
        }

        /// <summary>
        /// Why the lanes of a tunnel with two decks cannot change its bore, in English for the UI to translate: the
        /// carriageways lie one over the other in a bore made for them.
        /// </summary>
        // TRANSLATORS: Why the lanes of a road cannot be changed in its tunnel. Two decks: one carriageway over the other in one bore. Shown in the lane editor and on the card by the cursor
        public static readonly string TwoDecks = Translations.Mark("A tunnel with two decks is built for its lanes. It cannot be rebuilt for others.");

        /// <summary>Why a tunnel cannot be made wider where it meets others below ground, in English for the UI to translate.</summary>
        // TRANSLATORS: Why the lanes of a road or track cannot be changed in its tunnel: more lanes need a wider tunnel, and here it joins other tunnels in a chamber below ground. Shown in the lane editor and on the card by the cursor
        public static readonly string AtJunction = Translations.Mark("The tunnel meets another below ground here. It cannot be made wider there.");

        /// <summary>Why a tunnel that shares its box with the line beside it cannot be made wider, in English for the UI to translate.</summary>
        // TRANSLATORS: Why the lanes of a road or track cannot be changed in its tunnel: more lanes need a wider tunnel, and this one is a box shared with another road or railway beside it. Shown in the lane editor and on the card by the cursor
        public static readonly string SharedBox = Translations.Mark("This tunnel shares its box with the line beside it. It cannot be made wider.");

        /// <summary>Why a tunnel with a hall for platforms cannot be made wider, in English for the UI to translate.</summary>
        // TRANSLATORS: Why the lanes of a road or track cannot be changed in its tunnel: more lanes need a wider tunnel, and a hall for a stop or for rescue platforms is dug at it. Shown in the lane editor and on the card by the cursor
        public static readonly string AtHall = Translations.Mark("A hall for platforms is dug at this tunnel. It cannot be made wider there.");

        /// <summary>Why the entrance of a tunnel does not suit what the new lanes carry, in English for the UI to translate.</summary>
        // TRANSLATORS: Why the lanes of a road or track cannot be changed in its tunnel: the tunnel's entrance was built for other traffic (for trams, say, or for fast trains). Shown in the lane editor and on the card by the cursor
        public static readonly string Entrance = Translations.Mark("The tunnel's entrance does not suit that traffic. Give it another entrance first.");

        /// <summary>Why a utility line cannot be laid or taken out with the road tools in a standing tunnel, in English for the UI to translate.</summary>
        // TRANSLATORS: Why a pipe or cable cannot be laid under a road with the utility tool: the road runs in a tunnel, where laying a line closes the tunnel for works. The tunnel's card has the buttons for it
        public static readonly string LinesOnCard = Translations.Mark("In a tunnel, lay lines from the tunnel's card: the works close it.");

        /// <summary>
        /// What widening a stretch of tunnel from the bores that are dug to those after the change costs, cents: the
        /// ground between the two at the method's own price (<see cref="TunnelSidewalkRules.WidenCents"/>), and with
        /// <paramref name="setUp"/> the method set up again (<see cref="TunnelSidewalkRules.WidenSetupCents"/>), which
        /// works already under way in the tunnel save. 0 when nothing grows.
        /// </summary>
        public static long WidenCents(DigMethod method, DigClass ground, in TunnelSection dug, in TunnelSection after, float length, bool setUp, DigRates rates = null)
        {
            if (Same(after, dug)) return 0;
            long cents = TunnelSidewalkRules.WidenCents(method, ground, dug, after, length, rates);
            return cents > 0 && setUp ? cents + TunnelSidewalkRules.WidenSetupCents(method, rates) : cents;
        }

        /// <summary>
        /// Days the works take, for which the tunnel is closed: the widening at the method's pace in that ground
        /// (<see cref="TunnelSidewalkRules.WidenDays"/>), and new equipment as long as a renewal of it
        /// (<see cref="TunnelRenewal.Days"/>), whichever is longer; a quarter longer with half of it open.
        /// </summary>
        public static int Days(TunnelRules rules, DigMethod method, DigClass ground, bool widens, bool equips, float length, bool halfOpen, bool setUp, DigRates rates = null)
        {
            int days = widens ? TunnelSidewalkRules.WidenDays(method, ground, length, halfOpen, rates, setUp) : 0;
            return equips ? Math.Max(days, TunnelRenewal.Days(rules ?? TunnelRules.Current, length, halfOpen)) : days;
        }
    }
}
