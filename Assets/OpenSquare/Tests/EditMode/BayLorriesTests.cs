using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>Timber and livestock lorries seen at a firm's own bay (#1358, #1365): beside the road for as long as the bay is booked, a few at a time, and never saved.</summary>
    public class BayLorriesTests
    {
        const int Rigid = 6_000;
        static readonly MapPoint Camp = new MapPoint(3, 50), Mill = new MapPoint(197, 150);

        TrafficSim m_Sim;
        TrafficFreightCarrier m_Carrier;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            EconomySession.Reset();
            m_Tick = 0;
            m_Sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options()));
            m_Carrier = new TrafficFreightCarrier(() => m_Sim, () => m_Tick);
        }

        [TearDown]
        public void TearDown() => EconomySession.Reset();

        /// <summary>A running economy with a sawmill, firm 0, of so much floor (a dock each 2,000 m²); good 0 is logs, good 1 machine parts, good 2 cattle.</summary>
        static void Town(int floorM2)
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "logs", Name = "Logs", Cargo = CargoClass.Timber, WorldPriceCents = 80_00 });
            catalog.Add(new GoodDef { Id = "parts", Name = "Machine parts", Cargo = CargoClass.General, WorldPriceCents = 100_00 });
            catalog.Add(new GoodDef { Id = "cattle", Name = "Cattle", Cargo = CargoClass.Livestock, WorldPriceCents = 200_00 });
            var mill = new IndustryDef { Id = "mill", Name = "Sawmill" };
            mill.Outputs.Add(new GoodRate(1, 1_000));
            catalog.Add(mill);
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Found(mill, new FirmSite { Id = 1, Position = Mill, LandUse = "industrial", FloorAreaM2 = floorM2 });
        }

        static Shipment ToTheMill(long id, int good, long massKg) => new Shipment
        {
            Id = id, Good = good, FromFirm = -1, ToFirm = 0, LinkId = -1, MassKg = massKg, From = Camp, To = Mill, Mode = TransportMode.Road,
        };

        List<TrafficFreightCarrier.Unloading> Unloading()
        {
            var list = new List<TrafficFreightCarrier.Unloading>();
            m_Carrier.UnloadingLorries(m_Tick, list);
            return list;
        }

        bool Delivered()
        {
            var ids = new List<long>();
            m_Carrier.CollectDelivered(0, ids);
            return ids.Count > 0;
        }

        /// <summary>Runs the traffic until a lorry is seen unloading; false when the goods are in without one.</summary>
        bool RunUntilUnloading()
        {
            while (m_Tick < 3 * 60 * 60 * SimConstants.TicksPerSecond)
            {
                m_Sim.Step(++m_Tick);
                if (Unloading().Count > 0) return true;
                if (Delivered()) return false;
            }

            Assert.Fail("neither seen nor delivered");
            return false;
        }

        [Test]
        public void ATimberLorryStandsAtTheMillWhileItIsUnloaded()
        {
            Town(2_000);
            m_Carrier.Dispatch(ToTheMill(1, 0, Rigid));
            Assert.That(RunUntilUnloading(), Is.True);
            Assert.That(m_Carrier.TrucksOnTheRoad, Is.EqualTo(0), "off the road, so it holds nobody up");
            Assert.That(m_Sim.Agents.Any(a => a.Standing), Is.False);
            Assert.That(m_Carrier.Stats.KerbStands, Is.EqualTo(0));

            TrafficFreightCarrier.Unloading first = Unloading()[0];
            Assert.That(first.Asset, Is.EqualTo(LorryLoads.TimberRigidAsset));
            Assert.That(first.Share, Is.EqualTo(LorryLoads.Share(DeliveryVehicle.RigidLorry, Rigid)));
            Assert.That(first.At, Is.EqualTo(Mill));
            Assert.That(first.Progress, Is.LessThan(0.01f), "from the start of the unloading");

            ulong start = m_Tick;
            float before = -1f;
            while (Unloading().Count > 0)
            {
                TrafficFreightCarrier.Unloading now = Unloading().Single();
                Assert.That(now.Progress, Is.GreaterThan(before));
                Assert.That((now.Lane, now.Along), Is.EqualTo((first.Lane, first.Along)), "it stands still");
                Assert.That(Delivered(), Is.False, "the goods are in when it is empty");
                before = now.Progress;
                m_Sim.Step(++m_Tick);
            }

            float seconds = Deliveries.HandlingSeconds(new DeliveryLoad { Vehicle = DeliveryVehicle.RigidLorry, MassKg = Rigid }, CargoClass.Timber, BayKind.Dock);
            Assert.That((m_Tick - start) / (double)SimConstants.TicksPerSecond, Is.EqualTo(seconds).Within(1.0), "as long as the dock is booked");
            Assert.That(Delivered(), Is.True);
        }

        /// <summary>Cattle for the mill's place, with a package that has a livestock lorry (#1365): it loads and unloads beside the road as the model it drives as.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void ALivestockLorryStandsAtBothEndsWhereItsModelShowsTheWork(bool shows)
        {
            Core.Assets.AssetCatalog before = Core.Assets.AssetCatalog.Current;
            var files = new Dictionary<string, string>
            {
                ["assets/cattle/asset.toml"] = "id = \"cattle\"\ntype = \"vehicle\"\nmodel = \"model.glb\"\nwidth_m = 2.55\ndepth_m = 10.0\nheight_m = 3.9\n[vehicle]\nmode = \"road\"\nrole = \"other\"\ncargo_kind = \"livestock\"\n",
                ["assets/cattle/model.glb"] = "x",
            };
            using Core.Modding.ModPackage p = Core.Modding.ModPackage.FromMemory("id = \"test.cattle\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            try
            {
                Core.Assets.AssetCatalog.Use(Core.Assets.AssetCatalog.Build(new[] { p }, new List<string>()));
                Town(2_000);
                var asked = new List<string>();
                m_Carrier.ShowsWork = id =>
                {
                    asked.Add(id);
                    return shows;
                };
                m_Carrier.Dispatch(ToTheMill(1, 2, Rigid));
                var loading = new List<TrafficFreightCarrier.Loading>();
                m_Carrier.LoadingLorries(m_Tick, loading);
                Assert.That(loading.Select(l => l.Asset), Is.EqualTo(shows ? new[] { "test.cattle/cattle" } : new string[0]));
                Assert.That(RunUntilUnloading(), Is.EqualTo(shows));
                if (shows) Assert.That(Unloading().Single().Asset, Is.EqualTo("test.cattle/cattle"));
                Assert.That(asked.Distinct(), Is.EqualTo(new[] { "test.cattle/cattle" }), "by its model");
            }
            finally
            {
                Core.Assets.AssetCatalog.Use(before);
            }
        }

        [Test]
        public void OtherGoodsAreNotShown()
        {
            Town(2_000);
            m_Carrier.Dispatch(ToTheMill(1, 1, Rigid));
            Assert.That(RunUntilUnloading(), Is.False);
        }

        [TestCase(2_000, 1)]
        [TestCase(4_000, 2)]
        [TestCase(20_000, LorryLoads.BaySlots)]
        public void NoMoreAreShownThanThereAreDocksAndPlaces(int floorM2, int most)
        {
            Town(floorM2);
            const int lorries = 6;
            m_Carrier.Dispatch(ToTheMill(1, 0, lorries * Deliveries.PayloadKg(DeliveryVehicle.ArticulatedLorry)));
            int seen = 0;
            while (!Delivered())
            {
                Assert.That(m_Tick, Is.LessThan((ulong)(12 * 60 * 60 * SimConstants.TicksPerSecond)));
                for (int i = 0; i < SimConstants.TicksPerSecond; i++) m_Sim.Step(++m_Tick);
                List<TrafficFreightCarrier.Unloading> now = Unloading();
                seen = System.Math.Max(seen, now.Count);
                List<float> places = now.Select(l => l.Along).OrderBy(a => a).ToList();
                for (int i = 1; i < places.Count; i++) Assert.That(places[i] - places[i - 1], Is.GreaterThanOrEqualTo(LorryLoads.BaySlotMetres - 0.01f), "none stands in another");

                var loading = new List<TrafficFreightCarrier.Loading>();
                m_Carrier.LoadingLorries(m_Tick, loading);
                Assert.That(loading.Count, Is.LessThanOrEqualTo(LorryLoads.BaySlots));
                Assert.That(loading.Select(l => l.Slot).Distinct().Count(), Is.EqualTo(loading.Count));
            }

            Assert.That(seen, Is.EqualTo(most));
            Assert.That(Unloading(), Is.Empty);
        }

        [Test]
        public void ALorryAtABayIsNotSaved()
        {
            Town(2_000);
            m_Carrier.Dispatch(ToTheMill(1, 0, Rigid));
            Assert.That(RunUntilUnloading(), Is.True);
            byte[] bytes = Bytes(m_Carrier, m_Sim);

            using var r = new BinaryReader(new MemoryStream(bytes));
            TrafficSim back = TrafficSim.ReadState(r, m_Sim.Network);
            m_Sim = back;
            m_Carrier = new TrafficFreightCarrier(() => m_Sim, () => m_Tick);
            m_Carrier.ReadState(r, back);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length));
            Assert.That(Unloading(), Is.Empty);
            Assert.That(Bytes(m_Carrier, back), Is.EqualTo(bytes), "with and without it the same bytes");
            while (!Delivered())
            {
                Assert.That(m_Tick, Is.LessThan((ulong)(3 * 60 * 60 * SimConstants.TicksPerSecond)));
                m_Sim.Step(++m_Tick);
            }
        }

        static byte[] Bytes(TrafficFreightCarrier carrier, TrafficSim sim)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                sim.WriteState(w);
                carrier.WriteState(w, sim);
            }

            return stream.ToArray();
        }

        [Test]
        public void AfterARoadEditItStandsBesideTheNewRoad()
        {
            Town(2_000);
            m_Carrier.Dispatch(ToTheMill(1, 0, Rigid));
            Assert.That(RunUntilUnloading(), Is.True);
            TrafficFreightCarrier.Unloading before = Unloading().Single();

            m_Sim = TrafficSim.Rebuild(m_Sim, GridNetwork.Build(new GridNetwork.Options { Columns = 4 }));
            m_Carrier.FollowTraffic();
            TrafficFreightCarrier.Unloading after = Unloading().Single();
            Assert.That(after.Along, Is.EqualTo(before.Along).Within(0.01f));
            Assert.That(m_Sim.Network.PathOf(after.Lane).PointAt(after.Along).x, Is.EqualTo(200f).Within(5f), "beside the mill's street");

            m_Sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options()));
            m_Carrier.FollowTraffic();
            Assert.That(Unloading(), Is.Empty, "another game's traffic has none");
        }
    }
}
