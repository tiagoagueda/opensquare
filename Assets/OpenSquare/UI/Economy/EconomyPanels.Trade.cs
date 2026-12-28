using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The Economy manager's Goods and trade tab (issue #490): the goods made and used, the trade with outside
    /// (<see cref="BuildTrade"/>), the electricity and water contracts with the neighbours (the console's
    /// <c>trade</c>) and the oil pipelines (the console's <c>pipeline</c>). Contracts are signed and ended, and
    /// pipelines laid and taken out, through the console's commands and tools.
    /// </summary>
    public sealed partial class EconomyPanels
    {
        void BuildGoodsAndTrade(EconomyWorld world)
        {
            BuildGoods(world);
            BuildTrade(world);
            BuildUtilityTrade();
            BuildPipelines();
        }

        /// <summary>Goods: local price, made and used, imports and exports last month.</summary>
        void BuildGoods(EconomyWorld world)
        {
            m_Body.Add(Section(IconKind.Freight, "Goods last month: price, made, used, imported, exported"));
            IReadOnlyList<GoodStats> stats = world.GoodsLastMonth.Any(g => g.ProducedMu + g.ConsumedMu > 0) ? world.GoodsLastMonth : world.GoodsThisMonth;
            foreach (GoodDef g in world.Catalog.Goods)
            {
                GoodStats st = stats[g.Index];
                if (st.ProducedMu + st.ConsumedMu + st.ImportedMu + st.ExportedMu == 0) continue;
                string unit = g.Unit;
                string Q(long mu) => DisplayUnits.Money(mu / 1000.0);
                m_Body.Add(Line(new Icon(g.Icon),
                    // TRANSLATORS: A text in the economy panels (element os-econ-strong). {0} is the t; {1} is the unit
                    Translations.T("{0} ({1})", Translations.T(g.Name), unit),
                    Cell(st.AveragePriceCents > 0 ? Money(st.AveragePriceCents) : "–", "os-econ-strong"),
                    Cell(Q(st.ProducedMu)), Cell(Q(st.ConsumedMu), "os-dim"),
                    Cell("↓" + Q(st.ImportedMu), "os-econ-bad"), Cell("↑" + Q(st.ExportedMu), "os-econ-good")));
            }
        }

        static bool TryClock(out SimClock clock)
        {
            clock = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() != 1) return false;
            clock = q.GetSingleton<SimClock>();
            return true;
        }

        static string NeighbourName(TerrainMap map, byte number)
        {
            string name = TerritoryLayer.NameOf(map, number);
            // TRANSLATORS: A text in the economy panels. {0} is the number
            return string.IsNullOrEmpty(name) ? Translations.T("Neighbouring municipality {0}", number) : name;
        }

        static string Amount(UtilityKind kind, long amount) => kind == UtilityKind.Power ? UtilityHud.Watts(amount) : UtilityHud.LitresPerSecond(amount);

        /// <summary>Electricity is priced a MWh, water a m³ (as the console shows them).</summary>
        static string UnitPrice(UtilityKind kind, long millicents) => kind == UtilityKind.Power
            // TRANSLATORS: A text in the economy panels. {0} is an amount of money
            ? Translations.T("{0} a MWh", MunicipalBudget.Money(millicents))
            // TRANSLATORS: A text in the economy panels. {0} is an amount of money
            // units-ignore: water is traded and priced by the cubic metre in every unit system, as the console shows it
            : Translations.T("{0} a m³", MunicipalBudget.Money((millicents + 500) / 1000));

        static IconKind UtilityIcon(UtilityKind kind) => kind == UtilityKind.Power ? IconKind.PowerLine : IconKind.Water;

        /// <summary>Contracts to buy or sell electricity and water with the neighbours, and what each neighbour offers a year's contract at.</summary>
        void BuildUtilityTrade()
        {
            m_Body.Add(Section(IconKind.Utilities, "Electricity and water bought from and sold to the neighbours"));
            World ecs = World.DefaultGameObjectInjectionWorld;
            if (!MapSession.HasMap || ecs == null || !ecs.IsCreated || !TryClock(out SimClock clock))
            {
                m_Body.Add(Ui.Text("No map is open.", "os-dim"));
                return;
            }

            TerrainMap map = MapSession.Current;
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            UtilityTradeBook book = UtilityTradeSession.Of(map);
            if (book != null)
            {
                foreach (TradeContract c in book.Contracts)
                {
                    int id = c.Id;
                    bool buying = c.Direction == TradeDirection.Import;
                    // TRANSLATORS: A text in the economy panels. {0} is the neighbour name; {1} is the amount; {2} is the unit price
                    string tip = Translations.T("{0}: up to {1} at {2}", NeighbourName(map, c.Neighbour), Amount(c.Kind, c.Capacity), UnitPrice(c.Kind, c.PriceMillicents))
                                 // TRANSLATORS: A text in the economy panels. {0} is the count
                                 + "\n" + Translations.N(c.EndMonth - System.Math.Max(month, c.StartMonth), "{0} month left", "{0} months left");
                    Button end = Small(IconKind.Close, "End this contract early", () => CommandQueue.Enqueue(new EndTradeContractCommand(id)));
                    // TRANSLATORS: Tooltip of the button that ends a contract before its term. {0} is an amount of money
                    end.tooltip = Translations.T("End this contract early, for {0}", Money(UtilityTrade.ExitCents(c, month)));
                    VisualElement row = Line(new Icon(UtilityIcon(c.Kind)), tip,
                        Cell(NeighbourName(map, c.Neighbour)),
                        Cell((buying ? "↓" : "↑") + Amount(c.Kind, c.Capacity), buying ? "os-econ-bad" : "os-econ-good"),
                        Ui.Box("os-grow"),
                        end);
                    row.name = "contract-" + id;
                    m_Body.Add(row);
                }

                if (book.Contracts.Count > 0)
                {
                    UtilityTradeMonth m = UtilityCostSystem.LastTrade;
                    var top = Ui.Box("os-row", "os-wrap");
                    top.Add(Stat(IconKind.Import, Money(m.ImportCents), "Bought from the neighbours, a month at the last check"));
                    top.Add(Stat(IconKind.Export, Money(m.ExportCents), "Sold to the neighbours, a month at the last check"));
                    m_Body.Add(top);
                }
            }

            // What each neighbour reached by the city's own lines offers: buy or sell a year's contract at the most it takes.
            var links = new SortedDictionary<(byte, UtilityKind), long>();
            foreach (Interconnector l in UtilityTradeSystem.Interconnectors(ecs.EntityManager))
            {
                links.TryGetValue((l.Neighbour, l.Kind), out long c);
                links[(l.Neighbour, l.Kind)] = c + l.Capacity;
            }

            NeighbourSet neighbours = NeighbourSession.For(map, map.Territory, clock.WorldSeed);
            bool any = false;
            foreach (KeyValuePair<(byte, UtilityKind), long> pair in links)
            {
                NeighbourMunicipality n = neighbours.Find(pair.Key.Item1);
                if (n == null) continue;
                any = true;
                UtilityKind kind = pair.Key.Item2;
                byte number = n.Number;
                TradeOffer buy = UtilityTrade.Offer(n, kind, TradeDirection.Import, 12, RoadCostRules.Current, book, month);
                TradeOffer sell = UtilityTrade.Offer(n, kind, TradeDirection.Export, 12, RoadCostRules.Current, book, month);
                // TRANSLATORS: A text in the economy panels. {0} is the neighbour name; {1} is the amount; {2} is the unit price; {3} is the amount; {4} is the unit price
                string tip = Translations.T("{0}: sells up to {1} at {2}, buys up to {3} at {4} (a year's contract)", NeighbourName(map, number),
                    Amount(kind, buy.MaxCapacity), UnitPrice(kind, buy.PriceMillicents), Amount(kind, sell.MaxCapacity), UnitPrice(kind, sell.PriceMillicents));
                Button take = Small(IconKind.Import, "Buy from them: a year's contract for the most they sell",
                    () => CommandQueue.Enqueue(new SignTradeContractCommand(number, kind, TradeDirection.Import, buy.MaxCapacity, 12)));
                take.SetEnabled(buy.MaxCapacity > 0);
                Button give = Small(IconKind.Export, "Sell to them: a year's contract for the most they buy",
                    () => CommandQueue.Enqueue(new SignTradeContractCommand(number, kind, TradeDirection.Export, sell.MaxCapacity, 12)));
                give.SetEnabled(sell.MaxCapacity > 0);
                VisualElement row = Line(new Icon(UtilityIcon(kind)), tip,
                    Cell(NeighbourName(map, number)), Cell(Amount(kind, pair.Value), "os-dim"), Ui.Box("os-grow"), take, give);
                row.name = "offer-" + number + "-" + kind;
                m_Body.Add(row);
            }

            if (!any) m_Body.Add(Ui.Text("No electricity or water line of the city reaches a neighbour.", "os-dim"));
        }

        /// <summary>The oil pipelines: a button for each kind to lay one (the oil companies pay), and each pipeline with Go to and Take out.</summary>
        void BuildPipelines()
        {
            m_Body.Add(Section(IconKind.Gas, "Oil pipelines: the oil companies build and pay for them"));
            var lay = Ui.Box("os-row", "os-wrap");
            foreach (PipelineType t in OilPipelines.Types)
            {
                HudTool tool = HudRegistry.Tools.FirstOrDefault(x => x.Id == "economy." + t.Id);
                if (tool == null) continue;
                var b = new Button(() => tool.Toggle());
                b.AddToClassList("os-icon-button");
                b.AddToClassList("os-econ-small");
                b.Add(new Icon(IconKind.Gas));
                // TRANSLATORS: A tooltip in the economy panels. {0} is the label
                b.tooltip = Translations.T("Lay a pipeline: {0}", t.Label);
                b.name = "pipeline.lay." + t.Id;
                lay.Add(b);
            }

            if (lay.childCount > 0) m_Body.Add(lay);
            if (!MapSession.HasMap)
            {
                return;
            }

            OilPipelines pipelines = OilPipelineSession.Current;
            if (pipelines == null || pipelines.Segments.Count == 0)
            {
                m_Body.Add(Ui.Text("No oil pipelines: crude oil and fuel go by road, rail or sea.", "os-dim"));
                return;
            }

            foreach (PipelineNetwork n in pipelines.Networks)
            {
                // TRANSLATORS: A text in the economy panels, beside the gas icon. {0} is the count
                m_Body.Add(Line(new Icon(IconKind.Gas), Translations.N(n.Segments.Count, "{0} pipeline joined", "{0} pipelines joined"),
                    Cell(DisplayUnits.Length(n.LengthM), "os-econ-strong"),
                    // TRANSLATORS: A text in the economy panels, beside the gas icon. {0} is a mass
                    Cell(Translations.T("{0} a day", DisplayUnits.Mass(n.CapacityKgPerDay / 1000.0, "#,0")), "os-econ-right")));
            }

            foreach (PipelineSegment s in pipelines.Segments)
            {
                int id = s.Id;
                var middle = new float3((s.A.X + s.B.X) * 0.5f, 0f, (s.A.Z + s.B.Z) * 0.5f);
                string tip = s.Type.Label;
                if (pipelines.AtEdge(s.A) || pipelines.AtEdge(s.B)) tip += "\n" + Translations.T("It leaves the map.");
                VisualElement row = Line(new Icon(IconKind.Gas), tip,
                    Cell(s.Type.Label), Cell(DisplayUnits.Length(s.LengthM), "os-dim"), Ui.Box("os-grow"),
                    // TRANSLATORS: "Go to": A text in the economy panels, beside the gas icon. Short text: keep the translation short too
                    Small(IconKind.Focus, "Go to", () => UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(middle)),
                    Small(IconKind.Remove, "Take it out", () => CommandQueue.Enqueue(new RemoveOilPipelineCommand(id))));
                row.name = "pipeline-" + id;
                m_Body.Add(row);
            }
        }
    }
}
