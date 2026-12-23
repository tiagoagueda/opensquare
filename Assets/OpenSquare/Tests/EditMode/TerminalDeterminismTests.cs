using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightCity;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A town that trades through two full terminals (#1363), its trains made up for what waits and kept out at night:
    /// saved and loaded half-way it goes on to the same bytes, no goods are lost, and no terminal is promised more than it
    /// may be.
    /// </summary>
    public class TerminalDeterminismTests
    {
        const int Coal = 1, MsPerTick = 24_000, UnderWay = 900;

        ModPackage m_Germany;
        AssetCatalog m_Catalog;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules.Set(AllKinds());
            m_Germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            m_Catalog = AssetCatalog.Build(new[] { m_Germany }, new List<string>());
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            FreightTrains.Clear();
            m_Germany?.Dispose();
        }

        /// <summary>A train going to and fro between its terminal and the map's edge, as the lines run them.</summary>
        sealed class Shuttle
        {
            public int Line, Index;
            public bool AtEdge, Standing;
            public ulong Next;
            public TransitVehicleType Train;
            public StockClass Stock;
        }

        /// <summary>The town, its two terminals and their trains.</summary>
        sealed class Town
        {
            public readonly FreightCity City;
            readonly FreightRoute[] m_Routes;
            readonly TerminalTrains[] m_Trains;
            public readonly List<Shuttle> Shuttles = new List<Shuttle>();

            public Town(AssetCatalog catalog, BinaryReader saved = null)
            {
                // The nearer has room for a short train and little else; the farther is short of staff.
                TerminalModel near = Bulk(11, 200, 100), far = Bulk(12, 900, 300);
                near.Tracks.Clear();
                near.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 110f, HasPlace = true });
                near.Hours = TerminalBudget.DefaultHours;
                far.Staffing = 0.4f;
                m_Routes = new[] { Route(1, NearEnd, near), Route(2, NearEnd, far) };
                m_Trains = m_Routes.Select(r => TerminalTrains.Of(catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), r.Work, null, null, null)).ToArray();
                City = new FreightCity(new[] { Rail(1, NearEnd) }, m_Routes, true, saved);
                if (saved == null)
                {
                    City.Farm.Stock[0] = 2_000_000;
                    for (int l = 0; l < m_Routes.Length; l++)
                    {
                        for (int i = 0; i < 2; i++) Shuttles.Add(new Shuttle { Line = l, Index = i, Next = (ulong)(i * 700 + l * 50), Train = m_Trains[l].Default });
                    }

                    return;
                }

                for (int n = saved.ReadInt32(); n > 0; n--)
                {
                    var s = new Shuttle { Line = saved.ReadInt32(), Index = saved.ReadInt32(), AtEdge = saved.ReadBoolean(), Standing = saved.ReadBoolean(), Next = saved.ReadUInt64() };
                    string id = saved.ReadString();
                    s.Stock = (StockClass)saved.ReadByte();
                    s.Train = Enumerable.Range(0, StockClasses.Count).Select(k => m_Trains[s.Line].Train((StockClass)k)).First(t => t.Id == id);
                    Shuttles.Add(s);
                }
            }

            public byte[] Save()
            {
                var stream = new MemoryStream();
                var w = new BinaryWriter(stream);
                City.Write(w);
                w.Write(Shuttles.Count);
                foreach (Shuttle s in Shuttles)
                {
                    w.Write(s.Line);
                    w.Write(s.Index);
                    w.Write(s.AtEdge);
                    w.Write(s.Standing);
                    w.Write(s.Next);
                    w.Write(s.Train.Id);
                    w.Write((byte)s.Stock);
                }

                return stream.ToArray();
            }

            public void Run(int hours) => City.Hours(hours, Step);

            void Step(ulong until)
            {
                RailFreightBook book = City.Carrier.Book;
                while (true)
                {
                    Shuttle s = Shuttles.OrderBy(x => x.Next).ThenBy(x => x.Line).ThenBy(x => x.Index).First();
                    if (s.Next > until) return;
                    FreightRoute r = m_Routes[s.Line];
                    long here = s.AtEdge ? r.EdgeKey : r.YardKey, other = s.AtEdge ? r.YardKey : r.EdgeKey;
                    if (!s.Standing)
                    {
                        int closed = TerminalBudget.SecondsUntilOpen(r.Work.Hours, Start + (long)s.Next * MsPerTick, MsPerTick);
                        TerminalVisit v = TerminalVisits.Call(book, m_Trains[s.Line], s.AtEdge ? null : r.Work, r.Line, s.Index, here, other, s.Next, s.Train, s.Stock, closed);
                        (s.Train, s.Stock, s.Standing) = (v.Train, v.Stock, true);
                        s.Next += (ulong)v.Seconds * SimConstants.TicksPerSecond;
                        continue;
                    }

                    TerminalVisits.LoadLate(book, m_Trains[s.Line], r.Line, s.Index, here, other, s.Next, s.Train, ref s.Stock);
                    s.Standing = false;
                    s.AtEdge = !s.AtEdge;
                    s.Next += UnderWay;
                }
            }

            public override string ToString() => string.Join("; ", Shuttles.Select(s => $"{s.Line}.{s.Index} {(s.AtEdge ? "edge" : "yard")} standing {s.Standing} until {s.Next}, {s.Train.Cars} cars, {s.Stock}, {City.Carrier.Book.AboardKg(m_Routes[s.Line].Line, s.Index)} kg"))
                + $"; now {City.Carrier.Now}, waiting {City.Carrier.Book.Waiting.Sum(c => c.MassKg)} kg, sent {City.Carrier.InKg} kg";

            public long AboardKg() => Shuttles.Sum(s => City.Carrier.Book.AboardKg(m_Routes[s.Line].Line, s.Index));

            public bool ShortCoalTrainUnderWay() =>
                Shuttles.Any(s => s.Line == 0 && !s.Standing && s.Stock == StockClass.Bulk && s.Train.Cars < m_Trains[1].Train(StockClass.Bulk).Cars && City.Carrier.Book.AboardKg(1, s.Index) > 0);

            public void CheckRoom()
            {
                foreach (FreightRoute r in m_Routes)
                {
                    var uses = new List<TerminalUse>();
                    City.Carrier.Rooms.Uses(r.Work, City.Carrier.Now, uses);
                    foreach (TerminalUse u in uses) Assert.That(u.Kg + u.OnTheWayKg, Is.LessThanOrEqualTo(2 * u.CapKg), $"terminal {r.YardKey}");
                }
            }
        }

        [Test]
        public void ASavedTownGoesOnAlike()
        {
            var one = new Town(m_Catalog);
            one.Run(36);
            for (int h = 0; h < 2_000 && !one.ShortCoalTrainUnderWay(); h++) one.Run(1);
            Assert.That(one.ShortCoalTrainUnderWay(), Is.True, "saved while a short train with goods is between the edge and the terminal: " + one);
            byte[] half = one.Save();
            var two = new Town(m_Catalog, new BinaryReader(new MemoryStream(half)));
            Assert.That(two.Save(), Is.EqualTo(half));
            for (int day = 0; day < 60; day += 5)
            {
                one.Run(5 * 24);
                two.Run(5 * 24);
                Assert.That(two.Save(), Is.EqualTo(one.Save()), $"day {day}");
            }

            Assert.That(one.City.Carrier.OutKg, Is.GreaterThan(500_000), "the town traded meanwhile");
        }

        [Test]
        public void NoGoodsAreLostAndNoTerminalIsOverfilled()
        {
            var town = new Town(m_Catalog);
            bool coal = false;
            // Two months: a train stands for days of the calendar while it is worked.
            for (int h = 0; h < 24 * 60; h++)
            {
                town.Run(1);
                coal |= town.City.World.GoodsThisMonth[Coal].ConsumedMu > 0;
                town.CheckRoom();
                RailFreightBook book = town.City.Carrier.Book;
                Assert.That(book.Stats.KgCarried + town.AboardKg() + book.Waiting.Sum(c => c.MassKg), Is.EqualTo(town.City.Carrier.InKg));
            }

            Assert.That(coal, Is.True, "the mill had coal: " + town);
            Assert.That(town.City.Carrier.Sent.Select(s => s.Terminal).Distinct().OrderBy(t => t), Is.EqualTo(new long[] { 11, 12 }), "both are used");
            Assert.That(town.City.Carrier.Sent.Sum(s => s.MassKg), Is.EqualTo(town.City.Carrier.InKg));
        }
    }
}
