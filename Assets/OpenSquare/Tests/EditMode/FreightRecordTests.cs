using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>What the freight trains (transport.runs 8 and 9) and the lorries (traffic.agents 15) save since #1363, and how the older forms read.</summary>
    public class FreightRecordTests
    {
        static byte[] Bytes(params FreightRunRecord[] trains)
        {
            var stream = new MemoryStream();
            FreightRunRecord.Write(new BinaryWriter(stream), trains);
            return stream.ToArray();
        }

        static List<FreightRunRecord> Read(byte[] bytes) => FreightRunRecord.Read(new BinaryReader(new MemoryStream(bytes)));

        [Test]
        public void TheTrainsComeBack()
        {
            FreightRunRecord plain = FreightRunRecord.Of(0, 0, TerminalServiceKind.Goods, null, StockClass.None, 0);
            FreightRunRecord boxes = FreightRunRecord.Of(0, 1, TerminalServiceKind.Goods, RailFreight.TrainOf(9), StockClass.Box, 1UL << 40);
            FreightRunRecord lorries = FreightRunRecord.Of(4, 0, TerminalServiceKind.RollingRoad, null, StockClass.None, 0);
            List<FreightRunRecord> back = Read(Bytes(plain, boxes, lorries));
            Assert.That(back, Is.EqualTo(new[] { plain, boxes, lorries }));
            Assert.That(back[0].OwnTrain(null), Is.Null, "the service's own");
            Assert.That(back[1].OwnTrain(null), Is.SameAs(RailFreight.TrainOf(9)), "the container train needs no assets");
        }

        [Test]
        public void ASaveFromBeforeHasNone() => Assert.That(Read(new byte[0]), Is.Empty);

        [Test]
        public void DamagedTrainsAreRefused()
        {
            FreightRunRecord t = FreightRunRecord.Of(0, 1, TerminalServiceKind.Goods, RailFreight.TrainOf(9), StockClass.Box, 7);
            byte[] good = Bytes(t);
            for (int cut = 1; cut < good.Length; cut++)
            {
                if (cut == good.Length - 5) continue; // the second list, a number and no groups, left out: a whole save of version 8
                var part = new byte[cut];
                System.Array.Copy(good, part, cut);
                Assert.That(() => Read(part), Throws.InstanceOf<InvalidDataException>().Or.InstanceOf<EndOfStreamException>(), $"{cut} bytes");
            }

            foreach (FreightRunRecord bad in new[] { With(t, wagons: RailFreight.MaxWagons + 1), With(t, wagons: -1), With(t, stock: 200), With(t, service: 9) })
            {
                Assert.Throws<InvalidDataException>(() => Read(Bytes(bad)));
            }
        }

        static FreightRunRecord With(FreightRunRecord t, int wagons = 1, byte stock = 0, byte service = 0)
        {
            t.Wagons = wagons;
            t.Stock = (StockClass)stock;
            t.Service = (TerminalServiceKind)service;
            return t;
        }

        [Test]
        public void ALorryKeepsItsGoodAndAnOlderSavesHasNone()
        {
            var lorry = new FreightLorryRecord
            {
                Agent = 12, Shipment = 1L << 40, Vehicle = DeliveryVehicle.ArticulatedLorry, MassKg = 24_000, Cargo = CargoClass.Liquid, ToFirm = 5, LinkId = -1, To = new MapPoint(-7, 900), Good = "milk", Terminal = 1L << 35, Stock = StockClass.FoodLiquid,
            };
            var stream = new MemoryStream();
            lorry.Write(new BinaryWriter(stream));
            byte[] bytes = stream.ToArray();
            Assert.That(FreightLorryRecord.Read(new BinaryReader(new MemoryStream(bytes)), 15), Is.EqualTo(lorry));

            // Version 14 ends after the place it goes to: what follows is the next record's.
            var old = new MemoryStream(bytes);
            FreightLorryRecord before = FreightLorryRecord.Read(new BinaryReader(old), 14);
            Assert.That(old.Position, Is.EqualTo(bytes.Length - 14), "the good's four letters and their count, the terminal and the class are left");
            lorry.Good = string.Empty;
            lorry.Terminal = 0;
            lorry.Stock = StockClass.None;
            Assert.That(before, Is.EqualTo(lorry));
        }
    }
}
