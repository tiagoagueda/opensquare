using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What the picked part of a terminal takes, and the dangerous goods there (#1363): a tile for its product and goods, the
    /// placards of its UN classes, the distances it keeps, and what it turns away, faint, with the reason. Pictures; words on
    /// mouse-over. Made afresh with each refresh, but for the switch whether it takes them at all, the one thing clicked here.
    /// </summary>
    public sealed partial class FreightTerminalInspector
    {
        const float FaintOpacity = 0.5f;

        // What lies at every terminal, counted once a refresh.
        readonly TerminalStock m_Stock = new TerminalStock();

        static IReadOnlyList<GoodDef> Goods => EconomySession.Catalog?.Goods;

        /// <summary>The placards of the dangerous goods that lie there now.</summary>
        void FillDangerous(InspectView view)
        {
            VisualElement tiles = DangerousLoadCard.Tiles(HazardFacts.LyingAt(m_Model.Key, m_Stock, Goods).FindAll(l => l.good.IsDangerous));
            if (tiles != null) view.Add(tiles);
        }

        /// <summary>A switch for the whole terminal: whether its places and stores take dangerous goods (#1695). Amber where some stand too near something for it; null where no part can have the mark.</summary>
        static VisualElement DangerousRow(EntityManager em, Entity terminal, int number)
        {
            DangerousMarks marks = FreightQueries.MarksOf(em, terminal);
            if (marks.Able == 0) return null;
            // Lit when any part has it; a click then puts it on those left that may have it, else takes it off all.
            bool on = marks.Marked > 0, takes = marks.Marked < marks.Able && (marks.Free > 0 || !on);
            // TRANSLATORS: Tooltip of a switch on a railway goods terminal's card: whether dangerous goods can go through it.
            string text = Translations.T("Takes dangerous goods");
            // TRANSLATORS: On a railway goods terminal's card, under "Takes dangerous goods". {0} is how many of its loading places and stores take them, {1} how many could by their kind.
            if (on && marks.Marked < marks.Able) text += "\n" + Translations.T("{0} of {1} places and stores do", marks.Marked, marks.Able);
            if (marks.Reason != null) text += "\n" + Translations.T(marks.Reason);
            text += "\n" + HazardFacts.Distances();
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            row.Add(FreightYardInspector.Tile(GlyphIcon(FreightGlyphs.Of(PlaceFlags.DangerousGoods), IconKind.Warning, marks.Reason != null), null, text, on,
                () => CommandQueue.Enqueue(new SetDangerousGoodsCommand(number, takes))));
            return row;
        }

        void FillPicked(InspectView view)
        {
            PartOf part = m_Parts.Find(p => p.Id == m_Picked);
            if (part.Id == 0) return;
            IReadOnlyList<GoodDef> goods = Goods;
            foreach (TerminalPlace p in m_Model.Places)
            {
                if (p.Id != part.Id) continue;
                PartTiles(part, p.Product, HazardFacts.Takes(p, goods, m_Model), FreightPlaceRules.Current.ClassesOf(p.Kind, p.Flags, p.Product, goods), HazardFacts.TakenBy(p, goods, m_Model),
                    HazardFacts.Refused(p, goods, m_Model.Parcels), view, HazardFacts.NoStore(p, goods, m_Model));
                return;
            }

            foreach (TerminalStore s in m_Model.Stores)
            {
                if (s.Id != part.Id) continue;
                PartTiles(part, s.Product, HazardFacts.Takes(s, goods, HazardFacts.LyingAt(m_Model.Key, m_Stock, goods), m_Model.Parcels), s.Classes, HazardFacts.TakenBy(s, goods, m_Model.Parcels), HazardFacts.Refused(s, goods, m_Model.Parcels), view);
                return;
            }
        }

        static void PartTiles(in PartOf part, TankProduct product, string takes, uint classes, List<GoodDef> taken, List<(string glyph, string text)> refused, InspectView view, string noStore = null)
        {
            VisualElement row = Ui.Box("os-dock-option-row");
            row.Add(Shown(product != TankProduct.None ? HazardFacts.GlyphOf(product) : part.Glyph, IconKind.Box, takes.Length == 0 ? part.Name : part.Name + "\n" + takes, false));
            // Lorries with any load but explosives board a marked ramp and wait on a marked lorry park, which take no goods themselves.
            foreach (UnClass c in HazardFacts.In(classes)) row.Add(Shown(FreightGlyphs.Of(c), IconKind.Warning, HazardFacts.Placard(c, taken.Count > 0 ? taken : Goods), false));
            if (classes != 0) row.Add(Shown(null, IconKind.Ruler, HazardFacts.Distances(), false));
            if (noStore != null) row.Add(Shown(null, IconKind.Warning, noStore, true));
            foreach ((string glyph, string text) in refused) row.Add(TurnedAway(glyph, text));
            view.Add(row);
        }

        /// <summary>A faint tile with the forbidding sign: what is not taken there, and why on mouse-over.</summary>
        internal static VisualElement TurnedAway(string glyph, string text)
        {
            VisualElement tile = Shown(string.IsNullOrEmpty(glyph) ? null : glyph, IconKind.Ban, text, false);
            if (!string.IsNullOrEmpty(glyph)) tile.Add(new Icon(IconKind.Ban).Classes("os-lead-sm"));
            tile.style.opacity = FaintOpacity;
            return tile;
        }
    }
}
