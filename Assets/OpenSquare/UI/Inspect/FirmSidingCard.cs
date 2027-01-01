using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A firm's own railway siding (#1363) on the cards: on the siding's, whose it is, who pays for it, what handling costs
    /// there and which of the firm's goods it takes; on the building's and the firm's, that there is one. Pictures; the words
    /// on mouse-over.
    /// </summary>
    static class FirmSidingCard
    {
        /// <summary>What the card of a siding says beyond that of a public terminal; nothing for one of those.</summary>
        public static void Fill(EntityManager em, Entity terminal, TerminalModel siding, InspectView view)
        {
            if (siding.Firm == 0) return;
            Entity building = FreightQueries.LotOf(em, terminal);
            bool open = !FreightQueries.FirmIn(em, building, out Firm firm).Gone;
            string industry = firm?.Industry?.Name;
            var tiles = Ui.Box("os-dock-option-row");
            VisualElement whose = FreightTerminalInspector.Shown(null, building == Entity.Null ? IconKind.Demolish : open ? IconKind.Briefcase : IconKind.Vacant,
                FirmSidingFacts.Whose(industry, building != Entity.Null, open), !open);
            if (firm != null)
            {
                int id = firm.Id;
                whose.RegisterCallback<ClickEvent>(_ => FirmInspector.Open(building, id));
            }

            tiles.Add(whose);
            tiles.Add(FreightTerminalInspector.Shown(null, IconKind.Money, FirmSidingFacts.Upkeep(open), !open));
            EconomyWorld economy = EconomySession.Current;
            tiles.Add(FreightTerminalInspector.Shown(null, IconKind.Freight,
                FirmSidingFacts.Handling(FreightPlaceRules.Current.SidingHandlingCents, economy?.Tuning.HandlingCentsPerTonne ?? 0), false));
            if (open)
            {
                List<string> taken = new List<string>(), not = new List<string>();
                FirmLots.GoodsOf(siding, firm.Industry, economy.Catalog.Goods, taken, not);
                tiles.Add(FreightTerminalInspector.Shown(null, IconKind.Box, FirmSidingFacts.Goods(taken, not), taken.Count == 0));
                string dangerous = HazardFacts.Siding(siding, firm.Industry, economy.Catalog.Goods, out bool all);
                string animals = FreightTerminalFacts.TradesLivestock(firm.Industry, economy.Catalog.Goods) ? FreightTerminalFacts.NoLivestock(siding) : null;
                if (animals != null) tiles.Add(FreightTerminalInspector.TurnedAway(FreightTerminalFacts.GlyphOf(StockClass.Livestock), animals));
                if (dangerous != null) tiles.Add(FreightTerminalInspector.Shown(FreightGlyphs.Of(PlaceFlags.DangerousGoods), IconKind.Warning, dangerous, !all));
            }

            view.Add(tiles);
        }

        static Entity s_Known;
        static int s_Version;
        static uint s_Roads;
        static string s_Missing;

        // What a siding still needs, worked out once for each edit of a terminal or a road: the cards are filled again and again.
        static bool TryMissing(EntityManager em, Entity terminal, out string missing)
        {
            uint roads = Simulation.Roads.RoadNetworkEditor.GetVersion(em);
            missing = s_Missing;
            if (s_Known == terminal && s_Version == FreightQueries.Version && s_Roads == roads) return true;
            if (!FreightQueries.TryModel(em, terminal, out TerminalModel siding)) return false;
            s_Known = terminal;
            s_Version = FreightQueries.Version;
            s_Roads = roads;
            s_Missing = missing = siding.Missing;
            return true;
        }

        /// <summary>A row on the card of a building or its firm that opens its siding's; nothing without one.</summary>
        public static void Link(EntityManager em, Entity building, InspectView view)
        {
            Entity terminal = FreightQueries.SidingAt(em, building);
            if (terminal == Entity.Null || !TryMissing(em, terminal, out string missing)) return;
            VisualElement row = view.Row(IconKind.Train, FirmSidingFacts.Has(missing == null), FirmSidingFacts.HasTip(missing), missing == null ? FactTone.Normal : FactTone.Warning);
            row.Add(new Icon(IconKind.Next).Classes("os-lead-sm"));
            row.RegisterCallback<ClickEvent>(_ =>
            {
                InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
                if (panel != null) panel.Show(FreightTerminalInspector.Instance, new InspectTarget(terminal, 0));
            });
        }
    }
}
