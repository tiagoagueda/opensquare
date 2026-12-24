using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The trains a drawn terminal sends (#1363, <see cref="TerminalTrains"/>): as long as its loading tracks have room for together, with a wagon for each class.</summary>
    public class TerminalTrainLengthTests
    {
        const string DeDiesel = "core.vehicles-germany/de-freight-diesel";
        const string DeHopper = "core.vehicles-germany/de-hopper-wagon";
        const string DeTank = "core.vehicles-germany/de-tank-wagon";

        static readonly YardTrack Track = new YardTrack(RailRules.StandardGaugeMm, false, false);
        ModPackage m_Germany;
        AssetCatalog m_Catalog;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules.Set(AllKinds());
            m_Germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            var errors = new List<string>();
            m_Catalog = AssetCatalog.Build(new[] { m_Germany }, errors);
            Assert.That(errors, Is.Empty);
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            FreightTrains.Clear();
            m_Germany?.Dispose();
        }

        static TerminalModel With(float[] tracks, params TerminalPlace[] places)
        {
            TerminalModel t = Terminal(1, new MapPoint(0, 0), tracks[0], places);
            for (int i = 1; i < tracks.Length; i++) t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = tracks[i], HasPlace = true });
            return t;
        }

        TerminalTrains Of(TerminalModel t, string choice = "", AssetCatalog catalog = null) => TerminalTrains.Of(catalog ?? m_Catalog, Track, t, choice, FreightTrackRules.Current, null);

        [Test]
        public void AllLoadingTracksCountTogetherAndEachCutIsCounted()
        {
            TerminalModel t = With(new[] { 210f, 110f }, Place(LoadingPlaceKind.ContainerPad));
            TransitVehicleType box = Of(t).Train(StockClass.Box);
            // 200 + 100 m usable, less a locomotive of 19.04 m, in wagons of 19.71 m: 14.
            Assert.That(box.Cars - box.EndCars, Is.EqualTo(14));
            Assert.That(box, Is.SameAs(RailFreight.TrainOf(14)));
            Assert.That(t.CutsOf(null, box.LengthMetres), Is.EqualTo(1));
            Assert.That(t.CutsOf(null, 200f), Is.EqualTo(0));
            Assert.That(t.CutsOf(null, 5_000f), Is.EqualTo(1), "a longer train that came in before stands over them all");
        }

        [Test]
        public void EachClassHasItsOwnWagonsAndLength()
        {
            TerminalModel t = With(new[] { 310f }, Place(LoadingPlaceKind.BulkLoader), Place(LoadingPlaceKind.TankRack, product: TankProduct.Oil));
            TerminalTrains trains = Of(t);
            TransitVehicleType bulk = trains.Train(StockClass.Bulk), oil = trains.Train(StockClass.Oil);
            Assert.That(bulk.MiddleAssetId, Is.EqualTo(DeHopper));
            Assert.That(oil.MiddleAssetId, Is.EqualTo(DeTank));
            Assert.That(bulk.LengthMetres, Is.LessThanOrEqualTo(300.01f));
            Assert.That(oil.LengthMetres, Is.LessThanOrEqualTo(300.01f));
            Assert.That(trains.Usual, Is.EqualTo(StockClass.Bulk), "no place handles containers there");
            Assert.That(trains.Default, Is.SameAs(bulk));
        }

        [Test]
        public void MilkHasNoWagonWithoutAFoodGradeTank()
        {
            TerminalModel t = With(new[] { 310f }, Place(LoadingPlaceKind.TankRack, product: TankProduct.Food));
            t.Wagons = Of(t).Classes;
            Assert.That(t.HasWagon(StockClass.FoodLiquid), Is.False);
            Assert.That(t.HasWagon(StockClass.Oil), Is.True);
            Assert.That(t.Takes(Good("milk"), FreightDirection.Export), Is.False, "never in a fuel tank");
        }

        [Test]
        public void ThePlayersTrainTakesOnlyWhatItsWagonsCarry()
        {
            TerminalModel t = With(new[] { 310f }, Place(LoadingPlaceKind.BulkLoader), Place(LoadingPlaceKind.ContainerPad));
            string choice = FreightTrains.ChoiceText(DeDiesel, DeHopper);
            TerminalTrains trains = Of(t, choice);
            Assert.That(trains.Classes, Is.EqualTo(1u << (int)StockClass.Bulk));
            Assert.That(trains.Default.AssetId, Is.EqualTo(DeDiesel));
            Assert.That(trains.Default.MiddleAssetId, Is.EqualTo(DeHopper));
            Assert.That(trains.Train(StockClass.Box).MiddleAssetId, Is.Not.EqualTo(DeHopper), "boxes that still wait there are fetched in their own wagons");

            Assert.That(Of(t, FreightTrains.ChoiceText("someone.trains/ghost", DeHopper)).Classes, Is.EqualTo(Of(t).Classes), "stock no longer loaded: the game chooses");
        }

        [Test]
        public void AChoiceIsKeptAsBothIds()
        {
            Assert.That(FreightTrains.ChoiceText(string.Empty, DeHopper), Is.Empty);
            Assert.That(FreightTrains.TryChoice(FreightTrains.ChoiceText(DeDiesel, DeHopper), out string loco, out string wagon), Is.True);
            Assert.That((loco, wagon), Is.EqualTo((DeDiesel, DeHopper)));
            foreach (string bad in new[] { null, string.Empty, "x", "|x", "x|", "a|b|c" }) Assert.That(FreightTrains.TryChoice(bad, out _, out _), Is.False, bad);
        }

        [Test]
        public void ClassesWithoutAWagonTravelInTheUsualTrain()
        {
            TerminalTrains trains = Of(With(new[] { 310f }, Place(LoadingPlaceKind.ContainerPad)));
            Assert.That(trains.Train(StockClass.Livestock), Is.SameAs(trains.Default));
            Assert.That(trains.Train(StockClass.None), Is.SameAs(trains.Default));
        }

        [Test]
        public void WithoutAnyStockTheContainerTrainGoes()
        {
            var narrow = new YardTrack(RailRules.MetreGaugeMm, false, false);
            TerminalTrains trains = TerminalTrains.Of(null, narrow, With(new[] { 310f }, Place(LoadingPlaceKind.ContainerPad)), null, null, null);
            Assert.That(trains.Classes, Is.Zero, "nothing carries its goods, so it takes none");
            Assert.That(trains.Default, Is.SameAs(RailFreight.TrainOf(14)));
        }
    }
}
