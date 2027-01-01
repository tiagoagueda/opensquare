using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Freight trains with wagons of several classes (#1364): the train made of them, its loads wagon by wagon, and how it is saved.</summary>
    public class MixedTrainTests
    {
        const string Diesel = "core.vehicles-germany/de-freight-diesel";
        const string Hopper = "core.vehicles-germany/de-hopper-wagon";
        const string Tank = "core.vehicles-germany/de-tank-wagon";
        const string Logs = "core.vehicles-germany/de-log-wagon";

        ModPackage m_Package;
        AssetCatalog m_Catalog;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            m_Package = ModPackage.Open(Path.Combine(FreightFixtures.Packages, "core.vehicles-germany"));
            var errors = new List<string>();
            m_Catalog = AssetCatalog.Build(new List<ModPackage> { m_Package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [TearDown]
        public void TearDown()
        {
            FreightTrains.Clear();
            RailRules.Current = null;
            m_Package.Dispose();
        }

        TransitVehicleType Mixed(params (StockClass, string, int)[] groups) =>
            FreightTrains.MakeMixed(m_Catalog.Find(Diesel), groups.Select(g => (g.Item1, m_Catalog.Find(g.Item2), g.Item3)).ToList());

        TransitVehicleType Usual() => Mixed((StockClass.Bulk, Hopper, 3), (StockClass.Oil, Tank, 2), (StockClass.Timber, Logs, 1));

        // ---- the train -----------------------------------------------------------------

        [Test]
        public void ItIsTheSumOfItsWagons()
        {
            TransitVehicleType t = Usual();
            AssetDefinition loco = m_Catalog.Find(Diesel).Definition, hopper = m_Catalog.Find(Hopper).Definition, tank = m_Catalog.Find(Tank).Definition, logs = m_Catalog.Find(Logs).Definition;
            long Kg(AssetDefinition w) => (long)Math.Round(w.CargoTonnes * 1000);
            Assert.That((t.Cars, t.EndCars, t.AssetId, t.MiddleAssetId), Is.EqualTo((7, 1, Diesel, Hopper)));
            Assert.That(t.CargoKg, Is.EqualTo(3 * Kg(hopper) + 2 * Kg(tank) + Kg(logs)));
            Assert.That(t.LengthMetres, Is.EqualTo((float)(loco.DepthMetres + 3 * hopper.DepthMetres + 2 * tank.DepthMetres + logs.DepthMetres)).Within(0.001f));
            Assert.That(t.Spec.EmptyMassTonnes, Is.EqualTo(loco.Spec.EmptyMassTonnes + 3 * hopper.Spec.EmptyMassTonnes + 2 * tank.Spec.EmptyMassTonnes + logs.Spec.EmptyMassTonnes).Within(1e-6));
            Assert.That(t.Spec.PrimaryPerKm, Is.EqualTo(loco.Spec.PrimaryPerKm), "one locomotive");
            Assert.That(t.WagonGroups, Is.EqualTo(new[]
            {
                new WagonGroup(StockClass.Bulk, Hopper, 3, Kg(hopper)), new WagonGroup(StockClass.Oil, Tank, 2, Kg(tank)), new WagonGroup(StockClass.Timber, Logs, 1, Kg(logs)),
            }));
        }

        [Test]
        public void ItIsMadeOnceAndFoundByItsId()
        {
            TransitVehicleType t = Usual();
            Assert.That(t.Id, Does.StartWith(FreightTrains.MixedPrefix));
            Assert.That(Usual(), Is.SameAs(t));
            Assert.That(TransitVehicleCatalog.Type(t.Id), Is.SameAs(t));
            Assert.That(Mixed((StockClass.Oil, Tank, 2), (StockClass.Bulk, Hopper, 3), (StockClass.Timber, Logs, 1)).Id, Is.Not.EqualTo(t.Id), "another order is another train");
            FreightTrains.Clear();
            Assert.That(FreightTrains.Find(t.Id), Is.Null);
            Assert.That(Usual().Id, Is.EqualTo(t.Id), "the same on every machine and every run");
            GC.KeepAlive(t);
        }

        [Test]
        public void ManyMixedTrainsAreMadeAndThoseInUseAreStillKnown()
        {
            TransitVehicleType kept = Usual();
            for (int a = 1; a <= 30; a++)
            {
                for (int b = 1; b <= 30; b++) Mixed((StockClass.Bulk, Hopper, a), (StockClass.Oil, Tank, b));
            }

            Assert.That(FreightTrains.Find(kept.Id), Is.SameAs(kept));
            GC.KeepAlive(kept);
        }

        [Test]
        public void WithOneClassItIsTheUsualTrain()
        {
            CatalogAsset loco = m_Catalog.Find(Diesel), tank = m_Catalog.Find(Tank);
            Assert.That(Mixed((StockClass.Oil, Tank, 7)), Is.SameAs(FreightTrains.Make(loco, tank, 7)));
            Assert.That(Mixed((StockClass.Oil, Tank, 3), (StockClass.Oil, Tank, 4), (StockClass.Bulk, Hopper, 0)), Is.SameAs(FreightTrains.Make(loco, tank, 7)), "a class named twice is one group");
            Assert.That(FreightTrains.Make(loco, tank, 7).WagonGroups, Is.Null);
            Assert.That(RailFreight.Train.WagonGroups, Is.Null);
            Assert.That(Mixed(), Is.Null);
            Assert.That(FreightTrains.MakeMixed(null, new[] { (StockClass.Oil, tank, 1) }), Is.Null);
        }

        [Test]
        public void EachClassIsWorkedItsOwnWay()
        {
            CatalogAsset loco = m_Catalog.Find(Diesel);
            foreach (WagonGroup g in Usual().WagonGroups)
            {
                TransitVehicleType alone = FreightTrains.Make(loco, m_Catalog.Find(g.Wagon), 5);
                Assert.That(FreightTrains.SecondsPerWagon(m_Catalog, g, 60), Is.EqualTo(FreightTrains.SecondsPerWagon(alone, 60)), g.ToString());
            }
        }

        // ---- its loads --------------------------------------------------------------------

        static readonly WagonGroup[] Two = { new WagonGroup(StockClass.Bulk, "a", 3, 50_000), new WagonGroup(StockClass.Oil, "b", 2, 60_000) };

        [Test]
        public void EachClassFillsItsOwnWagons()
        {
            float[] full = Enumerable.Range(-1, 7).Select(w => WagonGroups.Filled(Two, s => s == StockClass.Bulk ? 75_000 : 60_000, w)).ToArray();
            Assert.That(full, Is.EqualTo(new[] { 0f, 1f, 0.5f, 0f, 1f, 0f, 0f }), "the locomotive, three hoppers, two tanks and none beyond");
            Assert.That((WagonGroups.Of(Two, 4, out int place), place), Is.EqualTo((1, 1)));
            Assert.That(WagonGroups.Of(null, 0, out _), Is.EqualTo(-1));
        }

        [Test]
        public void ItIsUnloadedFromTheBackAndLoadedFromTheFront()
        {
            // Off: all the oil (2 wagons of 100 s) and then all the bulk (3 of 10 s); on: one wagon of bulk, one of oil.
            FreightCall[] calls = WagonGroups.Call(Two, 77, new[] { (150_000L, 150_000L, 50_000L), (120_000L, 120_000L, 60_000L) }, new[] { (10, 1), (100, 1) }, 300, out int seconds);
            Assert.That(seconds, Is.EqualTo(300 + 200 + 30 + 300 + 10 + 100));
            Assert.That(calls.Select(c => c.ArrivedTick), Is.All.EqualTo(77UL));
            float[] At(double s) => Enumerable.Range(0, 5).Select(w => WagonGroups.AtCall(Two, calls, w, s)).ToArray();
            Assert.That(At(0), Is.EqualTo(new[] { 1f, 1f, 1f, 1f, 1f }));
            Assert.That(At(350), Is.EqualTo(new[] { 1f, 1f, 1f, 1f, 0.5f }), "the last tank first");
            Assert.That(At(505), Is.EqualTo(new[] { 1f, 1f, 0.5f, 0f, 0f }), "then the last hopper");
            Assert.That(At(600), Is.All.EqualTo(0f), "the shunting between");
            Assert.That(At(835), Is.EqualTo(new[] { 0.5f, 0f, 0f, 0f, 0f }));
            Assert.That(At(890), Is.EqualTo(new[] { 1f, 0f, 0f, 0.5f, 0f }));
            Assert.That(At(seconds), Is.EqualTo(new[] { 1f, 0f, 0f, 1f, 0f }));
            Assert.That(WagonGroups.Working(Two, calls, 4, 350), Is.EqualTo(1f), "open while it is worked");
            Assert.That(WagonGroups.Working(Two, calls, 0, 350), Is.EqualTo(0f));
        }

        [TestCase(150_000, 100_000, 40_000, 2)]
        [TestCase(0, 0, 130_000, 1)]
        [TestCase(90_000, 90_000, 0, 1)]
        [TestCase(90_000, 0, 0, 3)]
        public void WithOneGroupTheCallIsThatOfAnyTrain(long before, long off, long on, int positions)
        {
            const int each = 600, shunt = RailFreight.ShuntMinutes * 60;
            var one = new[] { new WagonGroup(StockClass.Bulk, "a", 5, 50_000) };
            FreightCall[] calls = WagonGroups.Call(one, 9, new[] { (before, off, on) }, new[] { (each, positions) }, shunt, out int seconds);
            long left = before - off, offWagons = off <= 0 ? 0 : (before + 49_999) / 50_000 - left / 50_000;
            int offSeconds = off <= 0 ? 0 : shunt + each * (int)((offWagons + positions - 1) / positions);
            var usual = new FreightCall(9, before, off, on, 50_000, each, positions, offSeconds);
            for (int wagon = 0; wagon < 5; wagon++)
            {
                for (int s = 0; s <= seconds + 100; s += 50)
                {
                    Assert.That(WagonGroups.AtCall(one, calls, wagon, s), Is.EqualTo(WagonLoads.AtCall(usual, wagon, s)), $"wagon {wagon} after {s} s");
                    Assert.That(WagonGroups.Working(one, calls, wagon, s), Is.EqualTo(WagonLoads.Working(usual, wagon, s)), $"wagon {wagon} after {s} s");
                }
            }
        }

        // ---- saved -------------------------------------------------------------------------

        static byte[] Bytes(params FreightRunRecord[] trains)
        {
            var stream = new MemoryStream();
            FreightRunRecord.Write(new BinaryWriter(stream), trains);
            return stream.ToArray();
        }

        static List<FreightRunRecord> Read(byte[] bytes) => FreightRunRecord.Read(new BinaryReader(new MemoryStream(bytes)));

        [Test]
        public void ASavedMixedTrainIsMadeUpAgain()
        {
            TransitVehicleType t = Usual();
            string id = t.Id;
            byte[] bytes = Bytes(FreightRunRecord.Of(0, 0, TerminalServiceKind.Goods, null, StockClass.None, 0), FreightRunRecord.Of(0, 1, TerminalServiceKind.Goods, t, StockClass.Bulk, 5, 12));
            FreightTrains.Clear();
            List<FreightRunRecord> back = Read(bytes);
            Assert.That((back[0].Groups, back[0].RealTrains), Is.EqualTo(((WagonGroup[])null, 1)));
            Assert.That((back[1].RealTrains, back[1].Wagons, back[1].Stock, back[1].HeldUntil), Is.EqualTo((12, 6, StockClass.Bulk, 5UL)));
            TransitVehicleType again = back[1].OwnTrain(m_Catalog);
            Assert.That((again.Id, again.CargoKg, again.LengthMetres), Is.EqualTo((id, t.CargoKg, t.LengthMetres)));
            Assert.That(again.WagonGroups, Is.EqualTo(t.WagonGroups));

            FreightRunRecord ghost = back[1];
            ghost.Groups = new[] { ghost.Groups[0], new WagonGroup(StockClass.Oil, "someone.trains/ghost", 2), ghost.Groups[2] };
            Assert.That(ghost.OwnTrain(m_Catalog), Is.Null, "one of its wagons is no longer loaded: the service's own train");
        }

        [Test]
        public void AVersionEightSaveReadsWithTrainsOfOneClass()
        {
            // As version 8 wrote it: the first list and nothing after it.
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(1);
            w.Write(3);
            w.Write(1);
            w.Write((byte)TerminalServiceKind.Goods);
            w.Write(Diesel);
            w.Write(Tank);
            w.Write(7);
            w.Write((byte)StockClass.Oil);
            w.Write(900UL);
            FreightRunRecord t = Read(stream.ToArray()).Single();
            Assert.That(t, Is.EqualTo(FreightRunRecord.Of(3, 1, TerminalServiceKind.Goods, FreightTrains.Make(m_Catalog.Find(Diesel), m_Catalog.Find(Tank), 7), StockClass.Oil, 900)));
            Assert.That((t.Groups, t.RealTrains), Is.EqualTo(((WagonGroup[])null, 1)));
            Assert.That(Bytes(t).Take((int)stream.Length), Is.EqualTo(stream.ToArray()), "version 9 begins alike");
        }

        [Test]
        public void DamagedMixedTrainsAreRefused()
        {
            FreightRunRecord good = FreightRunRecord.Of(0, 1, TerminalServiceKind.Goods, Usual(), StockClass.Bulk, 0);
            WagonGroup bulk = good.Groups[0], oil = good.Groups[1], logs = good.Groups[2];
            void Refused(int realTrains, params WagonGroup[] groups)
            {
                FreightRunRecord bad = good;
                bad.Groups = groups;
                bad.RealTrains = realTrains;
                Assert.Throws<InvalidDataException>(() => Read(Bytes(bad)));
            }

            Assert.DoesNotThrow(() => Read(Bytes(good)));
            Refused(1, bulk, oil);
            Refused(1, new WagonGroup(StockClass.Bulk, Hopper, 6));
            Refused(1, bulk, new WagonGroup(StockClass.Bulk, Tank, 2), logs);
            Refused(1, bulk, new WagonGroup((StockClass)200, Tank, 2), logs);
            Refused(1, bulk, new WagonGroup(StockClass.Oil, Tank, 0), new WagonGroup(StockClass.Timber, Logs, 3));
            Refused(FreightRunRecord.MaxRealTrains + 1, bulk, oil, logs);
        }
    }
}
