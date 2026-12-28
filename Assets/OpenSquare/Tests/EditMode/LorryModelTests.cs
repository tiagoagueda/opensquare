using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Traffic;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The models the traffic draws deliveries as, picked from the shipped packages by what is aboard (#1358, <see cref="LorryCargo"/>).</summary>
    public class LorryModelTests
    {
        readonly List<ModPackage> m_Packages = new();
        AssetCatalog m_Before;

        [SetUp]
        public void SetUp()
        {
            EconomySession.Reset();
            foreach (string id in new[] { "core.europe-vehicles", "core.freight-parts", "core.region-europe-extra" })
            {
                m_Packages.Add(ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", id)));
            }

            m_Before = AssetCatalog.Current;
            AssetCatalog.Current = AssetCatalog.Build(m_Packages, new List<string>());
        }

        [TearDown]
        public void TearDown()
        {
            AssetCatalog.Current = m_Before;
            foreach (ModPackage p in m_Packages) p.Dispose();
            m_Packages.Clear();
            EconomySession.Reset();
        }

        static string[] Kinds(AgentProfile profile, StockClass? load = null) =>
            TrafficPresenter.ModelsFor(profile, load).Select(m => m.Definition.Spec.CargoKind).Distinct().ToArray();

        [Test]
        public void OrdinaryGoodsAreNeverDrawnInATankerOrATipper()
        {
            foreach (AgentProfile lorry in new[] { AgentProfile.Truck, TrafficFreightCarrier.Articulated })
            {
                foreach (StockClass? load in new StockClass?[] { null, StockClass.General, StockClass.Chilled })
                {
                    Assert.That(Kinds(lorry, load), Is.Not.Empty);
                    Assert.That(Kinds(lorry, load), Has.All.Matches<string>(LorryCargo.TakesAnyGoods), $"{load} on {lorry.Length} m");
                }
            }
        }

        [Test]
        public void GoodsWithALorryOfTheirOwnGoInIt()
        {
            Assert.That(Kinds(AgentProfile.Truck, StockClass.Bulk), Is.EqualTo(new[] { "bulk" }));
            Assert.That(Kinds(TrafficFreightCarrier.Articulated, StockClass.Vehicles), Is.EqualTo(new[] { "vehicles" }));
            Assert.That(TrafficPresenter.ModelsFor(AgentProfile.Truck, StockClass.FoodLiquid).Select(m => m.Definition.Spec.FoodGrade), Is.Not.Empty.And.All.True);
            Assert.That(TrafficPresenter.ModelsFor(AgentProfile.Truck, StockClass.Oil).Select(m => m.Definition.Spec.FoodGrade), Is.Not.Empty.And.All.False);
            Assert.That(TrafficPresenter.ModelsFor(AgentProfile.Car), Is.Not.Empty, "cars are picked as ever");
            Assert.That(TrafficPresenter.ModelsFor(TrafficFreightCarrier.Van), Is.Not.Empty);
        }

        [Test]
        public void TheCarrierKnowsWhatItsLorriesCarry()
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "gravel", Name = "Gravel", Cargo = CargoClass.Bulk, WorldPriceCents = 10_00 });
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            EconomySession.Start(42, Core.Calendar.GameCalendar.DefaultStartMs, false);
            var sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options()));
            var carrier = new TrafficFreightCarrier(() => sim, () => 0);
            carrier.Dispatch(new Shipment { Id = 1, Good = 0, FromFirm = -1, ToFirm = -1, LinkId = -1, MassKg = 6_000, From = new MapPoint(3, 50), To = new MapPoint(197, 150), Mode = TransportMode.Road });
            Assert.That(carrier.TrucksOnTheRoad, Is.EqualTo(1));
            Assert.That(carrier.StockOf(0), Is.EqualTo(StockClass.Bulk));
            Assert.That(carrier.StockOf(99), Is.Null);
        }
    }
}
