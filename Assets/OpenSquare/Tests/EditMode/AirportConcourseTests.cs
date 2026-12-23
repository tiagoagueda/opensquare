using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>The presets with piers and satellites (issue #1450): their stands, gates, taxiways and roads, and what a preset file may not ask for.</summary>
    public class AirportConcourseTests
    {
        static Airport Build(AirportPreset p, int side = 1, float heading = 90f)
        {
            var rw = new AirportRunway(0f, 0f, heading, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = side, Plan = AirportPresets.Build(p, rw, side) };
        }

        static AirportPreset Find(string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            return p;
        }

        /// <summary>A preset of the pier kind to change.</summary>
        static AirportPreset Custom(int piers, int satellites, int contact, int mars, int remote) => new AirportPreset
        {
            Id = "custom", Name = "Custom", TypeId = "airport.international", MinRunwayM = 3_000, DefaultRunwayM = 3_600, MaxRunwayM = 4_200,
            Letter = CodeLetter.E, Approach = ApproachKind.Precision, ContactStands = contact, MarsStands = mars, RemoteStands = remote,
            TerminalPassengersPerHour = 2_000, TowerM = 44, FireCategory = 9, Piers = piers, Satellites = satellites,
        };

        [TestCase("pier-airport", 1, 90f)]
        [TestCase("pier-airport", -1, 37f)]
        [TestCase("satellite-hub", 1, 90f)]
        [TestCase("satellite-hub", -1, 200f)]
        public void EveryContactStandHasItsGateATaxiwayARoadAndAYard(string id, int side, float heading)
        {
            AirportPreset p = Find(id);
            Airport a = Build(p, side, heading);
            AirportLayout layout = a.Layout;
            AerodromeRules r = AerodromeRules.Current;
            List<AirportFinding> found = AirportReview.Check(layout);
            foreach (AirportFinding f in found) TestContext.WriteLine(f);
            Assert.IsFalse(AirportReview.Refuses(found, out string why), why);
            foreach (string bad in new[] { "boards by bus", "not joined", "apron road", "vehicle yard", "taxiway or apron", "people mover", "bus gate", "wide reclaim" })
            {
                Assert.IsFalse(found.Exists(f => f.Message.Contains(bad)), id + ": " + bad);
            }

            foreach (AirportFinding f in found)
            {
                // The tower and the antennas may; the piers, the satellites and the hall may not.
                if (f.Message.Contains("transitional")) Assert.IsFalse(AirportTerminals.IsTerminalKind(a.Plan.Find(f.PartId).Kind), id + ": " + f);
            }

            Assert.AreEqual(p.ContactStands + p.MarsStands, a.Plan.Count(AirportPartKind.GateLounge));
            Assert.AreEqual(p.ContactStands + p.MarsStands, AirportTerminals.Walks(a.Plan).Count(w => a.Plan.Find(w.GateId).Kind == AirportPartKind.GateLounge), "each gate is walked to");
            var gates = new HashSet<int>();
            foreach (AirportPart s in a.Plan.Stands())
            {
                (float w, float d) = AirportPartCatalog.StandSize(s);
                double h = s.HeadingDeg * Math.PI / 180;
                (float x, float z) tail = (s.At.x - (float)Math.Sin(h) * d * 0.5f, s.At.z - (float)Math.Cos(h) * d * 0.5f);
                float nearest = float.MaxValue;
                foreach (AirportPart t in a.Plan.Of(AirportPartKind.Taxiway))
                {
                    for (int i = 0; i + 1 < t.Points.Count; i++) nearest = Math.Min(nearest, TaxiNetwork.Distance(tail, t.Points[i], t.Points[i + 1], out float _));
                }

                CodeLetter letter = s.Stand == StandKind.Mars ? CodeLetter.E : s.Letter;
                Assert.That(nearest, Is.GreaterThanOrEqualTo(AerodromeCode.TaxiwayToObject(letter) - 0.1f), s.Stand + " " + s.Id + ": its tail clear of the taxiway");
                Assert.That(nearest, Is.LessThan(AirportReview.StandReachM));
                Assert.IsTrue(layout.Ground.Reached(s.Id));
                Assert.NotNull(layout.Ground.YardOf(s.Id));
                if (s.Stand != StandKind.Contact && s.Stand != StandKind.Mars) continue;
                AirportPart gate = AirportTerminals.GateOf(a.Plan, s, long.MinValue, r);
                Assert.NotNull(gate, "stand " + s.Id);
                Assert.IsTrue(gates.Add(gate.Id), "a gate of its own");
            }

            Assert.That(a.Capacity.PassengersPerHour, Is.GreaterThan(0));
        }

        [Test]
        public void ThePiersReachOutOfTheHallAndShareTheTaxiwayBetweenThem()
        {
            Airport a = Build(Find("pier-airport"));
            List<AirportPart> piers = a.Plan.Of(AirportPartKind.Pier).ToList();
            Assert.AreEqual(2, piers.Count);
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            foreach (AirportPart pier in piers) Assert.IsTrue(AirportTerminals.Inside(hall, pier.Points[0]), "from inside the hall");
            // The parallel one, two links, two rapid exits and three lanes.
            Assert.AreEqual(8, a.Plan.Count(AirportPartKind.Taxiway));
            Assert.AreEqual(0, a.Plan.Count(AirportPartKind.Satellite));
            Assert.That(a.Capacity.Chain.FarthestWalkM, Is.LessThan(AerodromeRules.Current.WalkLimitM), "no farther than the walk that needs a people mover");
            Assert.AreEqual(a.Plan.Count(AirportPartKind.Pier), a.WholeLayout.Pieces.Where(x => x.Kind == AirportPieceKind.Pier).Select(x => x.PartId).Distinct().Count());
        }

        [Test]
        public void TheSatellitesAreReachedByPeopleMoversUnderTheApron()
        {
            Airport a = Build(Find("satellite-hub"));
            Assert.AreEqual(2, a.Plan.Count(AirportPartKind.Satellite));
            List<AirportPart> links = a.Plan.Of(AirportPartKind.Connector).ToList();
            Assert.AreEqual(2, links.Count);
            Assert.IsTrue(links.All(l => l.Has(AirportPart.PeopleMover) && l.Has(AirportPart.Tunnel)));
            Assert.IsFalse(a.WholeLayout.Pieces.Any(x => x.Kind == AirportPieceKind.Connector), "under the ground");
            foreach (AirportTerminals.GateWalk w in AirportTerminals.Walks(a.Plan))
            {
                if (a.Plan.Find(w.GateId).Kind == AirportPartKind.GateLounge) Assert.IsTrue(w.PeopleMover);
            }

            // Every stretch of taxiway is joined: from the last row's taxiway to the runway's ends.
            AirportPart far = a.Plan.Stands().OrderByDescending(s => Math.Abs(s.At.z)).First();
            Assert.That(a.Layout.Network.DriveLength(far.At, (0f, 0f)), Is.LessThan(5_000));
        }

        [TestCase(1, 0, 4, 0, 0)]
        [TestCase(3, 0, 18, 2, 3)]
        [TestCase(0, 1, 4, 1, 0)]
        [TestCase(0, 3, 30, 0, 5)]
        public void OtherCountsLayOutToo(int piers, int satellites, int contact, int mars, int remote)
        {
            AirportPreset p = Custom(piers, satellites, contact, mars, remote);
            var problems = new List<string>();
            AirportPresets.Check(p, problems);
            Assert.That(problems, Is.Empty);
            Airport a = Build(p);
            List<AirportFinding> found = AirportReview.Check(a.Layout);
            Assert.IsFalse(AirportReview.Refuses(found, out string why), why);
            Assert.AreEqual(p.Stands, a.Layout.Stands.Count);
            Assert.IsFalse(found.Exists(f => f.Message.Contains("not joined") || f.Message.Contains("boards by bus") || f.Message.Contains("apron road")));
            Assert.AreEqual(satellites, a.Plan.Of(AirportPartKind.Connector).Count(c => !c.Has(AirportPart.PeopleMover)), "walkways without 'people_mover'");
        }

        [Test]
        public void APresetFileMayNotAskForWhatCannotBeLaidOut()
        {
            void Refused(AirportPreset p, string words)
            {
                var problems = new List<string>();
                AirportPresets.Check(p, problems);
                Assert.IsTrue(problems.Exists(x => x.Contains(words)), words + ": " + string.Join("; ", problems));
            }

            Refused(Custom(2, 2, 16, 0, 0), "not both");
            Refused(Custom(2, 0, 3, 0, 0), "each side");
            Refused(Custom(9, 0, 40, 0, 0), "'piers' is 0 to 8");
            AirportPreset wide = Custom(8, 0, 0, 16, 0);
            wide.MinRunwayM = 1_800;
            Refused(wide, "along the runway");
            AirportPreset walkOut = Custom(2, 0, 8, 0, 0);
            walkOut.WalkOutStands = 2;
            Refused(walkOut, "walk-out");
            AirportPreset noTerminal = Custom(0, 2, 8, 0, 0);
            noTerminal.TerminalPassengersPerHour = 0;
            Refused(noTerminal, "need a terminal");
            AirportPreset mover = Custom(2, 0, 8, 0, 0);
            mover.PeopleMover = true;
            Refused(mover, "needs satellites");
        }

        [Test]
        public void TheCarParkStandsClearOfTheVehicleYards()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                Airport a = Build(p);
                AirportPart park = a.Plan.First(AirportPartKind.CarPark);
                List<(float along, float right)> ground = AirportReview.Outline(a.Runway, park);
                foreach (AirportPart y in a.Plan.Of(AirportPartKind.GseYard))
                {
                    List<(float along, float right)> yard = AirportReview.Outline(a.Runway, y);
                    bool apart = ground.Min(q => q.along) >= yard.Max(q => q.along) || ground.Max(q => q.along) <= yard.Min(q => q.along)
                        || Math.Abs(ground[0].right) - 100f > yard.Max(q => Math.Abs(q.right));
                    Assert.IsTrue(apart, p.Id);
                }
            }
        }
    }
}
