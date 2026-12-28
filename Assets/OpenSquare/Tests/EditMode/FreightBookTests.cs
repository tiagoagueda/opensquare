using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Freight terminals in a save (#1363): every field back as it was, damaged and newer ones refused.</summary>
    public class FreightTerminalRecordTests
    {
        static FreightTerminalState Sample()
        {
            var s = new FreightTerminalState { NextNumber = 8 };
            s.Roles.Add(new FreightTerminalState.Role { Segment = 5, Use = FreightTrackRole.Hump });
            s.Terminals.Add(new FreightTerminalState.Terminal
            {
                Id = 1UL << 40, Number = 7, Name = "Terminal da Bobadela", Facility = 3, GateX = -40, GateZ = 90, Connection = YardConnection.Signalled, LegacyAccess = true, OpenMinute = 300, CloseMinute = 1_260, Days = 31,
                FirmBuilding = 11, Train = "freight.train.0123456789abcdef", Automatic = true, Operator = "org.port-company",
            });
            s.Places.Add(new FreightTerminalState.Place
            {
                Id = 21, Terminal = 1UL << 40, Segment = 5, Kind = LoadingPlaceKind.TankRack, Flags = PlaceFlags.Exempt | PlaceFlags.Legacy, Product = TankProduct.Food, Host = LoadingHost.Track, From = 1.5f, To = 20f, Side = -1,
                Width = 10f, CentreX = 1f, CentreZ = 2f, SizeX = 3f, SizeZ = 4f, Yaw = 5f, Positions = 3, ValueCents = 1L << 40, PaidCents = 9,
            });
            s.Places.Add(new FreightTerminalState.Place
            {
                Id = 22, Terminal = 1UL << 40, Segment = 6, Kind = LoadingPlaceKind.ParcelPlatform, Host = LoadingHost.Platform, From = 10f, To = 50f, Side = 1, Width = 6f,
                Platform = 77, EndAX = -100f, EndAZ = 12f, EndBX = -60f, EndBZ = 12.5f,
            });
            s.Stores.Add(new FreightTerminalState.Store
            {
                Id = 31, Terminal = 1UL << 40, Kind = FreightStorageKind.Silo, Flags = PlaceFlags.Legacy, Product = TankProduct.None, CentreX = 6f, CentreZ = 7f, SizeX = 8f, SizeZ = 9f, Yaw = 10f, Step = 2, CapTonnes = 1_920,
                ValueCents = 44, PaidCents = 45,
            });
            s.Parts.Add(new FreightTerminalState.Part { Id = 41, Terminal = 1UL << 40, Kind = TerminalPartKind.Gate, CentreX = 1f, CentreZ = 2f, Yaw = 3f, Lanes = 2, ValueCents = 5, PaidCents = 6 });
            return s;
        }

        static byte[] Bytes(FreightTerminalState s)
        {
            var stream = new MemoryStream();
            s.Write(new BinaryWriter(stream));
            return stream.ToArray();
        }

        static FreightTerminalState Read(byte[] bytes, int version = FreightTerminalState.Version) => FreightTerminalState.Read(new BinaryReader(new MemoryStream(bytes)), version);

        [Test]
        public void EverythingComesBack()
        {
            FreightTerminalState a = Sample(), b = Read(Bytes(a));
            Assert.That(b.NextNumber, Is.EqualTo(8));
            Assert.That(b.Roles, Is.EqualTo(a.Roles));
            Assert.That(b.Terminals, Is.EqualTo(a.Terminals));
            Assert.That(b.Places, Is.EqualTo(a.Places));
            Assert.That(b.Stores, Is.EqualTo(a.Stores));
            Assert.That(b.Parts, Is.EqualTo(a.Parts));
            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
            Assert.That(Read(Bytes(new FreightTerminalState())).Terminals, Is.Empty);
        }

        // Each list alone: nothing after it hides a wrong idea of how long its entries are.
        [TestCase(5, 0, 0, 0, 0)]
        [TestCase(0, 5, 0, 0, 0)]
        [TestCase(0, 0, 3, 0, 0)]
        [TestCase(0, 0, 40, 0, 0)]
        [TestCase(0, 0, 14, 0, 1)]
        [TestCase(0, 0, 0, 40, 0)]
        [TestCase(0, 0, 0, 0, 40)]
        public void AListComesBackWithoutTheOthers(int roles, int terminals, int places, int stores, int parts)
        {
            var a = new FreightTerminalState { NextNumber = 100 };
            for (int i = 0; i < roles; i++) a.Roles.Add(new FreightTerminalState.Role { Segment = (ulong)i, Use = FreightTrackRole.Loading });
            for (int i = 0; i < terminals; i++) a.Terminals.Add(new FreightTerminalState.Terminal { Id = (ulong)i, Number = i + 1, Name = "", Train = "", Operator = "" });
            for (int i = 0; i < places; i++) a.Places.Add(new FreightTerminalState.Place { Id = (ulong)i, Kind = LoadingPlaceKind.GoodsDockRail });
            for (int i = 0; i < stores; i++) a.Stores.Add(new FreightTerminalState.Store { Id = (ulong)i, Kind = FreightStorageKind.Shed });
            for (int i = 0; i < parts; i++) a.Parts.Add(new FreightTerminalState.Part { Id = (ulong)i, Kind = TerminalPartKind.Gate });
            FreightTerminalState b = Read(Bytes(a));
            Assert.That((b.Roles.Count, b.Terminals.Count, b.Places.Count, b.Stores.Count, b.Parts.Count), Is.EqualTo((roles, terminals, places, stores, parts)));
            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
        }

        [Test]
        public void NewerAndDamagedSavesAreRefused()
        {
            byte[] good = Bytes(Sample());
            Assert.Throws<InvalidDataException>(() => Read(good, FreightTerminalState.Version + 1));
            Assert.Throws<InvalidDataException>(() => Read(good, 0));
            for (int cut = 0; cut < good.Length; cut += 7)
            {
                byte[] shorter = good.Take(cut).ToArray();
                Assert.That(() => Read(shorter), Throws.InstanceOf<IOException>().Or.InstanceOf<InvalidDataException>(), $"cut at {cut}");
            }

            void Refused(Action<FreightTerminalState> damage)
            {
                FreightTerminalState s = Sample();
                damage(s);
                Assert.Throws<InvalidDataException>(() => Read(Bytes(s)));
            }

            Refused(s => s.NextNumber = 7);
            Refused(s => s.NextNumber = 0);
            Refused(s => s.Roles.Add(new FreightTerminalState.Role { Use = (FreightTrackRole)99 }));
            Refused(s => s.Places.Add(default));
            Refused(s => s.Places.Add(new FreightTerminalState.Place { Kind = LoadingPlaceKind.BulkPit, Width = float.NaN }));
            Refused(s => s.Stores.Add(new FreightTerminalState.Store { Kind = (FreightStorageKind)99 }));
            Refused(s => s.Parts.Add(default));
        }
    }

    /// <summary>The flags of the base game's goods (#1363, #1421), and what a wrong one says.</summary>
    public class FreightGoodsFlagsTests
    {
        static GoodDef Good(string id) => FreightFixtures.Good(id);

        [Test]
        public void TheBaseGoodsTravelAsTheyShould()
        {
            Assert.That(Good("milk").FoodGrade && Good("milk").Food, Is.True);
            Assert.That(Good("crude_oil").UnClass, Is.EqualTo(UnClass.C3));
            Assert.That(Good("crude_oil").UnNumber, Is.EqualTo(1_267));
            Assert.That(Good("fuel").UnNumber, Is.EqualTo(1_203));
            Assert.That(Good("natural_gas").UnClass, Is.EqualTo(UnClass.C21));
            Assert.That((Good("chemicals").UnClass, Good("chemicals").UnSubsidiary, Good("chemicals").CargoAircraftOnly), Is.EqualTo((UnClass.C3, UnClass.C61, true)));
            Assert.That(Good("metals").HeavyLift && Good("metals").Containerised, Is.True);
            Assert.That(Good("livestock").Containerised, Is.False);
            Assert.That(Good("livestock").Air.LiveAnimalsBp, Is.EqualTo(100));
            Assert.That(Good("textiles").Air.ExpressBp, Is.EqualTo(1_000));

            foreach (GoodDef g in FreightFixtures.Goods.Goods)
            {
                bool packed = g.Cargo == CargoClass.General || g.Cargo == CargoClass.Refrigerated;
                Assert.That(g.Containerised, Is.EqualTo(packed && g.Id != "livestock"), g.Id);
                Assert.That(g.IsDangerous, Is.EqualTo(g.Adr != Core.Underground.AdrTunnelCode.None), g.Id + ": what tunnels ban is dangerous");
            }
        }

        [TestCase("cargo = 'bulk', containerised = true", "containerised")]
        [TestCase("cargo = 'general', food_grade = true", "food_grade")]
        [TestCase("cargo = 'general', un_class = '12'", "un_class")]
        [TestCase("cargo = 'general', un_number = 5", "un_class")]
        [TestCase("cargo = 'general', air = { fast = 1 }", "fast")]
        [TestCase("cargo = 'general', air = { express = 2 }", "express")]
        public void WrongFlagsAreRefusedWithTheReason(string flags, string says)
        {
            IDictionary<string, object> root = FreightFixtures.LuaText("{ goods = { { id = 'x', name = 'X', sector = 'manufactured', unit = 't', price = 5, mass = 1000, " + flags + " } } }");
            Exception e = Assert.Catch(() => GoodsContentReader.Read(new GoodsCatalog(), root, "test"));
            Assert.That(e.Message, Does.Contain(says));
        }
    }

    /// <summary>The container train and the chosen trains with other numbers of wagons (#1363).</summary>
    public class TerminalTrainsTests
    {
        const string Diesel = "core.vehicles-germany/de-freight-diesel", Hopper = "core.vehicles-germany/de-hopper-wagon";

        [SetUp, TearDown]
        public void Reset()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
        }

        [Test]
        public void TheContainerTrainComesInAnyLength()
        {
            Assert.That(RailFreight.TrainOf(RailFreight.Wagons), Is.SameAs(RailFreight.Train));
            TransitVehicleType t = RailFreight.TrainOf(30);
            Assert.That(t.Id, Is.EqualTo(RailFreight.TypeId + ".30"));
            Assert.That(t.Cars, Is.EqualTo(31));
            Assert.That(t.CargoKg, Is.EqualTo(30 * RailFreight.KgPerWagon));
            Assert.That(t.LengthMetres, Is.EqualTo(RailFreight.LocoMetres + 30 * RailFreight.WagonMetres).Within(1e-3));
            Assert.That(RailFreight.TrainOf(30), Is.SameAs(t));
            Assert.That(RailFreight.TrainOf(0).Cars, Is.EqualTo(2));
            Assert.That(RailFreight.TrainOf(10_000).Cars, Is.EqualTo(RailFreight.MaxWagons + 1));
        }

        [Test]
        public void ALoadedGameFindsItsTrainByName()
        {
            Assert.That(RailFreight.Find(RailFreight.TypeId), Is.SameAs(RailFreight.Train));
            Assert.That(TransitVehicleCatalog.Type(RailFreight.TypeId + ".21").Cars, Is.EqualTo(22));
            foreach (string wrong in new[] { null, "", RailFreight.TypeId + ".", RailFreight.TypeId + ".0", RailFreight.TypeId + ".401", RailFreight.TypeId + ".x", RailFreight.TypeId + ".021", RailFreight.TypeId + ".-3", RailFreight.TypeId + "." + RailFreight.Wagons })
                Assert.That(RailFreight.Find(wrong), Is.Null, wrong ?? "null");
        }

        [Test]
        public void ChosenTrainsHaveAnIdForEachNumberOfWagons()
        {
            Assert.That(FreightTrains.TypeIdOf(Diesel, Hopper, 0), Is.EqualTo(FreightTrains.TypeIdOf(Diesel, Hopper)), "old saves' ids stay");
            Assert.That(FreightTrains.TypeIdOf(Diesel, Hopper, 12), Is.Not.EqualTo(FreightTrains.TypeIdOf(Diesel, Hopper)).And.Not.EqualTo(FreightTrains.TypeIdOf(Diesel, Hopper, 13)));

            using ModPackage package = ModPackage.Open(Path.Combine(FreightFixtures.Packages, "core.vehicles-germany"));
            var errors = new List<string>();
            AssetCatalog catalog = AssetCatalog.Build(new List<ModPackage> { package }, errors);
            Assert.That(errors, Is.Empty);
            CatalogAsset loco = catalog.Find(Diesel), hopper = catalog.Find(Hopper);
            TransitVehicleType usual = FreightTrains.Make(loco, hopper), twelve = FreightTrains.Make(loco, hopper, 12);
            int behind = usual.Cars - 1;
            Assert.That(behind, Is.Not.EqualTo(12));
            Assert.That(twelve.Cars, Is.EqualTo(13));
            Assert.That(twelve.CargoKg * behind, Is.EqualTo(usual.CargoKg * 12));
            Assert.That(twelve.Id, Is.EqualTo(FreightTrains.TypeIdOf(Diesel, Hopper, 12)));
            Assert.That(TransitVehicleCatalog.Type(twelve.Id), Is.SameAs(twelve));
            Assert.That(FreightTrains.Make(loco, hopper, behind), Is.SameAs(usual), "the usual number is the usual train");

            var track = new YardTrack(RailRules.StandardGaugeMm, false, false);
            CatalogAsset bulk = FreightTrains.WagonFor(catalog, track, StockClass.Bulk);
            Assert.That(bulk.Definition.Spec.CargoKind, Is.EqualTo("bulk"));
            Assert.That(FreightTrains.WagonFor(catalog, track, StockClass.Oil).Definition.Spec.CargoKind, Is.EqualTo("liquid"));
            Assert.That(FreightTrains.WagonFor(catalog, track, StockClass.None), Is.Null);
            Assert.That(FreightTrains.WagonFor(catalog, new YardTrack(RailRules.IberianGaugeMm, false, false), StockClass.Bulk), Is.Null, "none on that gauge here");
        }
    }

    /// <summary>The goods book with each good's id and class (#1363): both layouts, loading by class, and explosives kept apart.</summary>
    public class RailFreightBookVersionTests
    {
        const int Line = RailFreight.LineNumberBase + 5;
        const long Yard = 77, Edge = -(1L << 40) - Line;

        static RailFreightBook Book()
        {
            var book = new RailFreightBook();
            book.SetRoutes(new[] { new FreightRoute { Line = Line, YardKey = Yard, Yard = new MapPoint(100, 200), EdgeKey = Edge, Edge = new MapPoint(-4_990, 12), Trains = 2 } });
            return book;
        }

        static Consignment Load(long shipment, long kg, string good, StockClass stock, CargoClass cargo = CargoClass.General) => new Consignment
        {
            Shipment = shipment, MassKg = kg, Cargo = cargo, Good = good, Stock = stock, ToFirm = -1, LinkId = 1 << 20, Yard = new MapPoint(100, 200), Line = Line, BoardKey = Yard, AlightKey = Edge,
        };

        static byte[] Bytes(RailFreightBook book, byte layout)
        {
            var stream = new MemoryStream();
            book.Write(new BinaryWriter(stream), layout);
            return stream.ToArray();
        }

        static RailFreightBook Read(byte[] bytes, byte layout)
        {
            RailFreightBook book = Book();
            book.Read(new BinaryReader(new MemoryStream(bytes)), layout);
            return book;
        }

        [Test]
        public void TheNewLayoutKeepsGoodAndClass()
        {
            RailFreightBook a = Book();
            a.Consign(Load(1, 40_000, "textiles", StockClass.Box));
            a.Consign(Load(2, 30_000, "a mod's good", StockClass.Trailer));
            a.Load(Line, 0, Yard, 1, 50_000);
            RailFreightBook b = Read(Bytes(a, 2), 2);
            Assert.That(Bytes(b, 2), Is.EqualTo(Bytes(a, 2)));
            Assert.That(b.WaitingKg(Line, Yard, StockClass.Trailer), Is.EqualTo(20_000));
            Assert.That(b.WaitingKg(Line, Yard, StockClass.Box), Is.Zero, "aboard");
        }

        [Test]
        public void GoodsBookedWithoutAClassHaveTheirCargos()
        {
            RailFreightBook a = Book();
            a.Consign(Load(1, 40_000, "", StockClass.None, CargoClass.Bulk));
            Assert.That(a.WaitingKg(Line, Yard, StockClass.Bulk), Is.EqualTo(40_000));

            // A save from before they got one: the class is the last byte of the one load, before four empty lists.
            byte[] saved = Bytes(a, 2);
            int at = saved.Length - 4 * sizeof(int) - 1;
            Assert.That(saved[at], Is.EqualTo((byte)StockClass.Bulk));
            saved[at] = (byte)StockClass.None;
            RailFreightBook b = Read(saved, 2);
            Assert.That(b.Load(Line, 0, Yard, 1, 600_000, StockClass.Bulk, 10, 60_000, 4, 15f), Is.EqualTo(40_000), "a grain train takes it");

            a.AddLorry(3, Load(2, 9_000, "", StockClass.None, CargoClass.Timber));
            Assert.That(a.TakeLorry(3, out Consignment logs) && logs.Stock == StockClass.Timber, Is.True);
        }

        [Test]
        public void AnOldBookStillLoads()
        {
            RailFreightBook a = Book();
            a.Consign(Load(1, 40_000, "fuel", StockClass.Oil, CargoClass.Liquid));
            a.Consign(Load(2, 30_000, "textiles", StockClass.Box));
            var old = new MemoryStream();
            a.Write(new BinaryWriter(old));
            Assert.That(old.ToArray(), Is.EqualTo(Bytes(a, 1)), "the plain call writes the old layout");
            RailFreightBook b = Read(Bytes(a, 1), 1);
            Assert.That(Bytes(b, 1), Is.EqualTo(Bytes(a, 1)));
            Assert.That(b.WaitingKg(Line, Yard, StockClass.Oil), Is.EqualTo(40_000));
            Assert.That(b.WaitingKg(Line, Yard, StockClass.General), Is.EqualTo(30_000), "its cargo says it is general goods");
        }

        [Test]
        public void NewerAndDamagedBooksAreRefused()
        {
            RailFreightBook a = Book();
            a.Consign(Load(1, 40_000, "fuel", (StockClass)200));
            Assert.Throws<InvalidDataException>(() => Bytes(a, RailFreightBook.BookLayout + 1));
            Assert.Throws<InvalidDataException>(() => Read(Bytes(a, 1), RailFreightBook.BookLayout + 1));
            Assert.Throws<InvalidDataException>(() => Read(Bytes(a, 2), 2), "no such class");
            Assert.Throws<InvalidDataException>(() => Read(Bytes(a, 3), 3), "no such class");
        }

        [Test]
        public void ATrainMadeUpForAClassTakesOnlyThat()
        {
            RailFreightBook book = Book();
            book.Consign(Load(1, 40_000, "textiles", StockClass.Box));
            book.Consign(Load(2, 90_000, "grain", StockClass.Bulk, CargoClass.Bulk));
            Assert.That(book.Load(Line, 0, Yard, 1, 600_000, StockClass.Bulk, 10, 60_000, 4, 15f), Is.EqualTo(90_000));
            Assert.That(book.Load(Line, 1, Yard, 1, 600_000, StockClass.None, 10, 60_000, 4, 15f), Is.EqualTo(40_000), "none: any");
        }

        [Test]
        public void ExplosivesWaitForATrainWithRoomForTheGap()
        {
            GoodDef bombs = FreightFixtures.Made("bombs", CargoClass.General, UnClass.C11), paint = FreightFixtures.Made("paint", CargoClass.General, UnClass.C3);
            RailFreightBook book = Book();
            book.Goods = id => id == "bombs" ? bombs : id == "paint" ? paint : null;
            book.Consign(Load(1, 60_000, "paint", StockClass.General));
            book.Consign(Load(2, 200_000, "bombs", StockClass.General));
            book.Consign(Load(3, 10_000, "unknown", StockClass.General));
            long loaded = book.Load(Line, 0, Yard, 1, 240_000, StockClass.General, 4, 60_000, 4, 15f);
            Assert.That(loaded, Is.EqualTo(60_000 + 120_000 + 10_000), "a wagon of paint, one between with other goods, two of explosives");
            Assert.That(book.WaitingKg(Line), Is.EqualTo(80_000));

            RailFreightBook plain = Book();
            plain.Consign(Load(1, 60_000, "paint", StockClass.General));
            plain.Consign(Load(2, 200_000, "bombs", StockClass.General));
            Assert.That(plain.Load(Line, 0, Yard, 1, 240_000, StockClass.General, 4, 60_000, 4, 15f), Is.EqualTo(240_000), "goods nobody knows fill by weight");
        }

        [Test]
        public void ATerminalsGoodsGoByItsOwnLine()
        {
            var book = new RailFreightBook();
            var edge = new MapPoint(-4_990, 12);
            book.SetRoutes(new[]
            {
                new FreightRoute { Line = Line, YardKey = Yard, EdgeKey = Edge, Edge = edge, Trains = 2 },
                new FreightRoute { Line = Line + 1, YardKey = 88, EdgeKey = Edge, Edge = edge, Trains = 2 },
            });
            Assert.That(book.TryRoute(edge, 88, out FreightRoute r) && r.Line == Line + 1, Is.True);
            Assert.That(book.TryRoute(edge, out r) && r.Line == Line, Is.True, "the lower line, as before");
            Assert.That(book.TryRoute(edge, 99, out _), Is.False);
        }
    }
}
