using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Where motorcycles park and what they pay (issue #935): the Unity-free parts.</summary>
    public class MotorcycleParkingTests
    {
        [TearDown]
        public void Reset() => MotorcycleRules.Clear();

        static ParkingPlace Kerb(ParkingSupply s, long key, int bays, float angle = 0f, BayUse use = BayUse.General)
        {
            ParkingPlace p = s.Add(ParkingPlaceKind.Kerb, key, 0, 0, bays);
            p.BayAngle = angle;
            p.Use = use;
            p.DriveLane = 0;
            return p;
        }

        [Test]
        public void AKerbMarksMotorcycleBaysAMetreWideAndLeavesTheRestToCars()
        {
            KerbParking kerb = default(KerbParking).With(BayUse.Motorcycle, 10);
            int[] split = kerb.Split(100f);
            Assert.That(split[(int)BayUse.Motorcycle], Is.EqualTo(10));
            Assert.That(split[(int)BayUse.General], Is.EqualTo(16), "90 m left for cars at 5.5 m a bay");
            Assert.That(kerb, Is.Not.EqualTo(default(KerbParking)));
        }

        [Test]
        public void SeveralMotorcyclesShareACarsBayAndKeepCarsOutOfIt()
        {
            var s = new ParkingSupply();
            ParkingPlace kerb = Kerb(s, -10, 2);
            Assert.That(kerb.FreeFor(true), Is.EqualTo(8), "four to a bay along the kerb");
            Assert.That(Kerb(s, -11, 2, 90f).FreeFor(true), Is.EqualTo(6), "three to a bay across it");

            Assert.That(s.Reserve(kerb, motorcycle: true), Is.True);
            Assert.That(kerb.Free, Is.EqualTo(1), "one motorcycle takes a whole bay from cars");
            Assert.That(kerb.FreeFor(true), Is.EqualTo(7));
            Assert.That(s.Park(kerb, reserved: true, motorcycle: true), Is.True);
            for (int i = 0; i < 3; i++) Assert.That(s.Park(kerb, reserved: false, motorcycle: true), Is.True);
            Assert.That(kerb.MotorcycleBays, Is.EqualTo(1));
            Assert.That(s.Park(kerb, reserved: false), Is.True, "a car in the other bay");
            Assert.That(kerb.Free, Is.EqualTo(0));
            Assert.That(s.Park(kerb, reserved: false, motorcycle: true), Is.False, "no room for a fifth");
            Assert.That(s.Leave(kerb, motorcycle: true), Is.True);
            Assert.That(kerb.MotorcyclesParked, Is.EqualTo(3));
            Assert.That(kerb.Parked, Is.EqualTo(1));
        }

        [Test]
        public void CarsNeverTakeAMotorcyclesBay()
        {
            var s = new ParkingSupply();
            ParkingPlace own = Kerb(s, -10, 4, 0f, BayUse.Motorcycle);
            Assert.That(s.NearestFree(0, 0, 100), Is.Null);
            Assert.That(s.NearestFree(0, 0, 100, motorcycle: true), Is.SameAs(own));
            Assert.That(own.FreeFor(true), Is.EqualTo(4), "one to a bay of their own");
            Assert.That(own.Takes(false), Is.False);
        }

        [Test]
        public void TheDistrictsRuleSaysWhereTheyPark()
        {
            var s = new ParkingSupply();
            ParkingPlace kerb = Kerb(s, -10, 5), pavement = Kerb(s, -11, 5, 0f, BayUse.Motorcycle), own = Kerb(s, -12, 5, 0f, BayUse.Motorcycle);
            pavement.Pavement = true;
            ParkingPlace carPark = s.Add(ParkingPlaceKind.CarPark, 5, 0, 0, 100);
            carPark.MotorcycleAside = ParkingSupply.AsideFor(100, 200);
            void Under(MotorcycleParking rule) => s.ApplyZones((x, z) => 1, _ => ParkingZoneRules.Default.WithMotorcycles(rule, false));

            Under(MotorcycleParking.BaysOnly);
            Assert.That(kerb.FreeFor(true), Is.EqualTo(0));
            Assert.That(pavement.FreeFor(true), Is.EqualTo(0));
            Assert.That(own.FreeFor(true), Is.EqualTo(5));
            Assert.That(carPark.FreeFor(true), Is.EqualTo(carPark.MotorcycleAside * 3), "the bays a car park sets aside for them");
            Assert.That(carPark.Free, Is.EqualTo(100 - carPark.MotorcycleAside));

            Under(MotorcycleParking.CarBays);
            Assert.That(kerb.FreeFor(true), Is.EqualTo(20));
            Assert.That(pavement.FreeFor(true), Is.EqualTo(0));
            Under(MotorcycleParking.Pavements);
            Assert.That(pavement.FreeFor(true), Is.EqualTo(5));

            // No district rule: the region's.
            MotorcycleRules.SetTreatment(null, new CountryRule<MotorcycleParking>(MotorcycleParking.Pavements), null, null);
            Under(MotorcycleParking.Region);
            Assert.That(pavement.MotorcycleRule, Is.EqualTo(MotorcycleParking.Pavements));
        }

        [Test]
        public void MotorcyclesPayAShareOfTheBaysChargeUnlessTheDistrictMakesThemFree()
        {
            var s = new ParkingSupply();
            ParkingPlace kerb = Kerb(s, -10, 5), own = Kerb(s, -12, 5, 0f, BayUse.Motorcycle), pavement = Kerb(s, -13, 5, 0f, BayUse.Motorcycle);
            pavement.Pavement = true;
            kerb.FeePerHourCents = own.FeePerHourCents = 200;
            var rules = ParkingZoneRules.Default;
            s.ApplyZones((x, z) => 1, _ => rules);
            Assert.That(kerb.ChargeFor(false, 2, motorcycle: false), Is.EqualTo(400));
            Assert.That(kerb.ChargeFor(false, 2, motorcycle: true), Is.EqualTo(100), "a quarter of a car's");
            Assert.That(own.ChargeFor(false, 2, motorcycle: true), Is.EqualTo(100));
            Assert.That(pavement.ChargeFor(false, 2, motorcycle: true), Is.EqualTo(0));

            rules = new ParkingZoneRules(400, 0, ParkingPermits.None);
            s.ApplyZones((x, z) => 1, _ => rules);
            Assert.That(own.ChargeFor(false, 1, motorcycle: true), Is.EqualTo(100), "the district's own charge counts for their bays too");
            rules = rules.WithMotorcycles(MotorcycleParking.Region, free: true);
            s.ApplyZones((x, z) => 1, _ => rules);
            Assert.That(kerb.ChargeFor(false, 2, motorcycle: true), Is.EqualTo(0));
            Assert.That(kerb.ChargeFor(false, 1, motorcycle: false), Is.EqualTo(400), "cars still pay");
        }

        [Test]
        public void ParkedMotorcyclesMoveToTheNextSupply()
        {
            var old = new ParkingSupply();
            ParkingPlace before = Kerb(old, -10, 2);
            for (int i = 0; i < 5; i++) old.Park(before, reserved: false, motorcycle: true);
            var now = new ParkingSupply();
            ParkingPlace after = Kerb(now, -10, 1);
            Assert.That(now.CarryFrom(old), Is.EqualTo(1), "the fifth has no room in the one bay left");
            Assert.That(after.MotorcyclesParked, Is.EqualTo(4));
            Assert.That(now.Rereserve(-10, motorcycle: true), Is.False);
        }

        [Test]
        public void KeysOfPavementPlacesAreKnown()
        {
            Assert.That(ParkingSupply.IsPavementKey(ParkingSupply.KerbKey(123456789L, ParkingSupply.PavementChunk + 3)), Is.True);
            Assert.That(ParkingSupply.IsPavementKey(ParkingSupply.KerbKey(-987654321L, ParkingSupply.PavementChunk)), Is.True);
            Assert.That(ParkingSupply.IsPavementKey(ParkingSupply.KerbKey(123456789L, 7)), Is.False);
            Assert.That(ParkingSupply.IsPavementKey(ParkingSupply.KerbKey(123456789L, 0xF00 + (int)BayUse.Motorcycle)), Is.False);
        }

        [Test]
        public void ADistrictsMotorcycleRulesAreSavedAndOlderSavesHaveNone()
        {
            var zones = new ParkingZoneSet();
            ParkingZoneRules rules = new ParkingZoneRules(200, 90, ParkingPermits.ResidentsExempt, 2_400, MotorcycleParking.BaysOnly, motorcyclesFree: true);
            zones.Set(4, rules);
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, leaveOpen: true)) zones.Write(w);
            bytes.Position = 0;
            var back = new ParkingZoneSet();
            using (var r = new BinaryReader(bytes)) back.Read(r);
            Assert.That(back.Of(4), Is.EqualTo(rules));

            // Version 1: one district's fee, limit, permits and permit price, then the statistics.
            var old = new MemoryStream();
            using (var w = new BinaryWriter(old, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(1);
                w.Write((byte)4);
                w.Write(200L);
                w.Write(90);
                w.Write((byte)ParkingPermits.ResidentsExempt);
                w.Write(2_400L);
                new ParkingRuleStats { SkippedPermits = 3 }.Write(w);
            }

            old.Position = 0;
            using (var r = new BinaryReader(old)) back.Read(r, version: 1);
            Assert.That(back.Of(4), Is.EqualTo(new ParkingZoneRules(200, 90, ParkingPermits.ResidentsExempt, 2_400)));
            Assert.That(back.Stats.SkippedPermits, Is.EqualTo(3));
        }

        [Test]
        public void PoliciesInForceKeepTheMotorcycleRules()
        {
            ParkingZoneRules own = ParkingZoneRules.Default.WithMotorcycles(MotorcycleParking.Pavements, true);
            Assert.That(own.Any, Is.True);
            ParkingZoneRules charged = own.WithPolicies(150, 60, 2);
            Assert.That(charged.Motorcycles, Is.EqualTo(MotorcycleParking.Pavements));
            Assert.That(charged.MotorcyclesFree, Is.True);
            Assert.That(ParkingZoneRules.Default.WithMotorcycles((MotorcycleParking)9, false).Check(), Is.Not.Null);
        }
    }
}
