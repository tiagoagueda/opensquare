using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What the picked part of a terminal takes, and the dangerous goods there (#1363): a tile for its product and goods, the
    /// placards of its UN classes, the distances it keeps, and what it turns away, faint, with the reason. Pictures; words on
    /// mouse-over. Nothing here is clicked, so it is made afresh with each refresh.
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
