using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>Crime (issue #287): causes, build-up and fading, police, places, determinism, saving and effects.</summary>
    public class CrimeTests
    {
        // A 2000 m square map with 8 m terrain cells (32 m crime cells), centred on the origin.
        static NumberLayerSet Set() => new NumberLayerSet(-1000f, -1000f, 2000f, 2000f, 8f);

        // A crime cell centre: -1000 + 32 x 31.
        const float X = -8f, Z = -8f;

        /// <summary>Twenty poor households of three, each with a job seeker, all at one spot.</summary>
        static List<CrimeHousehold> TroubledBlock(float x = X, float z = Z, uint firstId = 1)
        {
            var list = new List<CrimeHousehold>();
            for (uint k = 0; k < 20; k++)
            {
                list.Add(new CrimeHousehold(firstId + k, x, z, 3, Crime.HouseholdRisk(3, 1, 50_000, Homelessness.State.Housed)));
            }

            return list;
        }

        static float Months(NumberLayer layer, int months, List<CrimeHousehold> homes, List<CrimeSource> places = null, int safety = 0)
        {
            for (int m = 0; m < months; m++)
            {
                Crime.StepMonth(layer, homes, places, safety > 0 ? (x, z) => safety : null);
            }

            return layer.Get(31, 31);
        }

        [Test]
        public void TheLayerIsSavedWithThirtyTwoMetreCells()
        {
            NumberLayerSet set = Set();
            NumberLayer layer = Crime.Layer(set);
            Assert.That(layer.Kind, Is.EqualTo(NumberLayerKind.Saved));
            Assert.That(layer.CellSize, Is.EqualTo(32f));
            Assert.That(layer.Name, Is.EqualTo(LandValue.CrimeLayer), "land value reads it by this name");
            Assert.That(Crime.Layer(set), Is.SameAs(layer));
            Assert.That(Crime.Existing(Set()), Is.Null, "nothing until a system makes it");
            Assert.That(Crime.At(Set(), 0f, 0f), Is.EqualTo(0f));
        }

        [Test]
        public void RiskCountsJobSeekersPovertyAndHomelessness()
        {
            Assert.That(Crime.HouseholdRisk(3, 0, 300_000, Homelessness.State.Housed), Is.EqualTo(0f), "working and comfortable");
            Assert.That(Crime.HouseholdRisk(3, 2, 300_000, Homelessness.State.Housed), Is.EqualTo(2f), "two job seekers");
            Assert.That(Crime.HouseholdRisk(3, 0, 100_000, Homelessness.State.Housed), Is.EqualTo(1.5f), "poor: half each");
            Assert.That(Crime.HouseholdRisk(2, 2, 0, Homelessness.State.RoughSleeping), Is.EqualTo(4f), "rough sleepers count as such");
            Assert.That(Crime.HouseholdRisk(2, 2, 0, Homelessness.State.Sheltered), Is.EqualTo(1.5f), "a shelter helps");
            Assert.That(Crime.HouseholdRisk(0, 0, 0, Homelessness.State.Housed), Is.EqualTo(0f));
        }

        [Test]
        public void CrimeBuildsUpOverMonthsTowardsWhatCausesIt()
        {
            NumberLayer layer = Crime.Layer(Set());
            // Share at risk 2.5 / 3: 60 x 0.833 = 50.
            float target = Crime.Target(60f, 50f, 0f, 0f, 0);
            Assert.That(target, Is.EqualTo(50f).Within(1e-3));
            float first = Months(layer, 1, TroubledBlock());
            Assert.That(first, Is.EqualTo(15f).Within(1e-3), "a third of the way in a month");
            float year = Months(layer, 11, TroubledBlock());
            Assert.That(year, Is.EqualTo(50f * (1f - Mathf07(12))).Within(0.01f));
            Assert.That(layer.Get(31 + 10, 31), Is.EqualTo(0f), "320 m away nobody is affected");
        }

        static float Mathf07(int n)
        {
            float v = 1f;
            for (int i = 0; i < n; i++) v *= 0.7f;
            return v;
        }

        [Test]
        public void AWellOffNeighbourhoodHasLittleCrime()
        {
            NumberLayer layer = Crime.Layer(Set());
            var homes = new List<CrimeHousehold>();
            for (uint k = 0; k < 20; k++) homes.Add(new CrimeHousehold(k + 1, X, Z, 3, Crime.HouseholdRisk(3, k == 0 ? 1 : 0, 400_000, Homelessness.State.Housed)));
            Assert.That(Months(layer, 24, homes), Is.LessThan(2f));
        }

        [Test]
        public void PoliceHoldItDown()
        {
            NumberLayer layer = Crime.Layer(Set());
            float policed = Months(layer, 36, TroubledBlock(), safety: 100);
            Assert.That(policed, Is.EqualTo(50f * (1f - Crime.PoliceShare)).Within(0.05f), "full coverage takes 70 % off");

            // Police arriving where crime has built up bring it down over months.
            NumberLayer other = Crime.Layer(Set());
            Months(other, 36, TroubledBlock());
            float before = other.Get(31, 31);
            float after = Months(other, 6, TroubledBlock(), safety: 50);
            Assert.That(after, Is.LessThan(before * 0.8f));
        }

        [Test]
        public void WeakJusticeRaisesCrimeAndWorkingJusticeChangesNothing()
        {
            Assert.That(Crime.ImpunityFactor(100), Is.EqualTo(1f));
            Assert.That(Crime.ImpunityFactor(0), Is.EqualTo(1f + Crime.ImpunityShare));
            Assert.That(Crime.ImpunityFactor(-5), Is.EqualTo(Crime.ImpunityFactor(0)), "clamped");
            Assert.That(Crime.Target(60f, 50f, 0f, 0f, 0, 60), Is.EqualTo(50f * 1.2f).Within(1e-3));

            NumberLayer working = Crime.Layer(Set());
            NumberLayer failing = Crime.Layer(Set());
            for (int m = 0; m < 36; m++)
            {
                Crime.StepMonth(working, TroubledBlock(), null, null, null, 100);
                Crime.StepMonth(failing, TroubledBlock(), null, null, null, 50);
            }

            Assert.That(working.Get(31, 31), Is.EqualTo(Months(Crime.Layer(Set()), 36, TroubledBlock())), "100 is the same as not asking");
            Assert.That(failing.Get(31, 31), Is.EqualTo(50f * 1.25f).Within(0.05f));
        }

        [Test]
        public void ArrestsLowerCrimeForSomeMonthsAndMissedCallsRaiseItBriefly()
        {
            Assert.That(Crime.Target(60f, 50f, 0f, 0f, 0, 100, 100f), Is.EqualTo(50f * (1f - Crime.ArrestShare)).Within(1e-3));
            Assert.That(Crime.Target(60f, 50f, 0f, 0f, 0, 100, 0f, 100f), Is.EqualTo(50f * (1f + Crime.MissedShare)).Within(1e-3));

            NumberLayerSet set = Set();
            NumberLayer arrests = Crime.ResponseLayer(set, Crime.ArrestsLayer), missed = Crime.ResponseLayer(set, Crime.MissedLayer);
            Crime.Mark(arrests, X, Z, Crime.ArrestPoints, 20);
            Crime.Mark(missed, X, Z, Crime.MissedPoints, 20);
            Assert.That(arrests.Kind, Is.EqualTo(NumberLayerKind.Saved));
            Assert.That(arrests.Sample(X + 2 * Crime.ResponseMetres, Z), Is.Zero, "nearby only");

            NumberLayer plain = Crime.Layer(Set()), helped = Crime.Layer(Set()), worse = Crime.Layer(Set());
            Crime.StepMonth(plain, TroubledBlock(), null);
            Crime.StepMonth(helped, TroubledBlock(), null, arrests: arrests);
            Crime.StepMonth(worse, TroubledBlock(), null, missed: missed);
            Assert.That(helped.Get(31, 31), Is.LessThan(plain.Get(31, 31)));
            Assert.That(worse.Get(31, 31), Is.GreaterThan(plain.Get(31, 31)));

            float a = arrests.Sample(X, Z), m = missed.Sample(X, Z);
            for (int k = 0; k < 3; k++) Crime.FadeResponses(set);
            Assert.That(arrests.Sample(X, Z), Is.GreaterThan(a * 0.4f), "still felt after a season");
            Assert.That(missed.Sample(X, Z), Is.LessThan(m * 0.1f), "forgotten by then");
        }

        [Test]
        public void TheStatesPoliceKeepABasicOrder()
        {
            Assert.That(Crime.Coverage(0, false), Is.Zero);
            Assert.That(Crime.Coverage(0, true), Is.EqualTo(Crime.StatePoliceSafety));
            Assert.That(Crime.Coverage(10, true), Is.EqualTo(Crime.StatePoliceSafety), "a thinly staffed post of the city's takes nothing away");
            Assert.That(Crime.Coverage(70, true), Is.EqualTo(70));
        }

        /// <summary>
        /// Some months of a town of even trouble (index 30 without police): crime, calls, cars, arrests and courts together, with a
        /// small station in each of the first <paramref name="stations"/> corners. The mean index near the first corner and in the
        /// middle, which no station covers, over the last half year, and how much the town's mean still moved in it.
        /// </summary>
        static (float near, float rest, float swing) Town(int residents, int perHectare, int stations, int weight, int months)
        {
            float side = (float)System.Math.Sqrt(residents / (double)perHectare) * 100f, size = side + 400f;
            var set = new NumberLayerSet(0f, 0f, size, size, 8f);
            NumberLayer crime = Crime.Layer(set);
            NumberLayer arrests = Crime.ResponseLayer(set, Crime.ArrestsLayer), missed = Crime.ResponseLayer(set, Crime.MissedLayer);

            var homes = new List<CrimeHousehold>();
            int blocks = System.Math.Max(1, (int)System.Math.Round(side / 64f));
            int people = System.Math.Max(1, residents / (blocks * blocks));
            for (int j = 0; j < blocks; j++)
            {
                for (int i = 0; i < blocks; i++) homes.Add(new CrimeHousehold((uint)homes.Count + 1, 200f + (i + 0.5f) * side / blocks, 200f + (j + 0.5f) * side / blocks, people, people * 0.5f));
            }

            float range = side * 0.3f;
            var registry = new ServiceRegistry();
            registry.Register(new ServiceCategory(PoliceRules.Category, "Police"));
            registry.Register(new ServiceType
            {
                Id = "police.station", CategoryId = PoliceRules.Category, Capacity = residents, RangeMetres = (int)range + 1,
                Effects = { new ServiceEffect(PoliceRules.SafetyEffect, 70) },
                Vehicles = new ServiceVehicles { Count = 2, Kind = "police", LengthMetres = 4.8f, SpeedKmh = 72f, ServiceSeconds = 60 },
            });
            var points = new List<ServicePoint>();
            for (int k = 0; k < stations; k++) points.Add(new ServicePoint { Id = k + 1, TypeKey = registry.Find("police.station").Key, X = CornerX(k), Z = CornerZ(k), StaffingBp = 10_000, Open = true });
            float CornerX(int k) => k % 2 == 0 ? 200f : 200f + side;
            float CornerZ(int k) => k == 0 || k == 3 ? 200f : 200f + side;
            bool Near(int k, float x, float z) => (x - CornerX(k)) * (x - CornerX(k)) + (z - CornerZ(k)) * (z - CornerZ(k)) <= range * range;
            bool InCorners(int corners, float x, float z)
            {
                for (int k = 0; k < corners; k++)
                {
                    if (Near(k, x, z)) return true;
                }

                return false;
            }


            var dispatcher = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 1867, ArrestsMade = arrests, MissedCalls = missed };
            police.Attach(dispatcher);
            dispatcher.SetBuildings(points, registry);
            var courts = new JusticeLedger();
            police.Arrested += a => courts.FileArrests(a.Weight);
            police.RollIncidents(dispatcher, crime, 0, 0, weight, stations > 0);

            ulong hourTicks = (ulong)(3600 / weight / 24) * SimConstants.TicksPerSecond;
            long hour = 0;
            double near = 0, rest = 0, low = double.MaxValue, high = 0;
            int nearCount = 0, restCount = 0;
            for (int month = 0; month < months; month++)
            {
                courts.RunMonth(JusticeCapacity.Of(registry, points, residents), residents);
                Crime.StepMonth(crime, homes, null, (x, z) => InCorners(stations, x, z) ? 70 : 0, null, courts.Deterrence, arrests, missed);
                Crime.FadeResponses(set);
                for (int h = 0; h < 730; h++)
                {
                    hour++;
                    ulong tick = (ulong)hour * hourTicks;
                    police.RollIncidents(dispatcher, crime, hour, tick, weight, stations > 0);
                    for (ulong t = 0; t < hourTicks; t += 20 * SimConstants.TicksPerSecond) dispatcher.Update(tick + t, null);
                }

                if (month < months - 6) continue;
                double town = 0;
                foreach (CrimeHousehold home in homes)
                {
                    float index = crime.Sample(home.X, home.Z);
                    town += index;
                    if (Near(0, home.X, home.Z))
                    {
                        near += index;
                        nearCount++;
                    }
                    else if (!InCorners(4, home.X, home.Z))
                    {
                        rest += index;
                        restCount++;
                    }
                }

                low = System.Math.Min(low, town / homes.Count);
                high = System.Math.Max(high, town / homes.Count);
            }

            return ((float)(near / System.Math.Max(1, nearCount)), (float)(rest / System.Math.Max(1, restCount)), (float)((high - low) / high));
        }

        [TestCase(1_000, 100, 1, 24)]
        [TestCase(1_000, 100, 30, 24)]
        [TestCase(20_000, 100, 7, 24)]
        [TestCase(200_000, 400, 30, 16)]
        public void MorePoliceNeverMeanMoreCrimeAnywhereInTown(int residents, int perHectare, int weight, int months)
        {
            (float near, float rest, float swing) none = Town(residents, perHectare, 0, weight, months);
            (float near, float rest, float swing) some = Town(residents, perHectare, 1, weight, months);
            (float near, float rest, float swing) more = Town(residents, perHectare, 4, weight, months);
            string figures = $"none {none}, some {some}, more {more}";
            TestContext.WriteLine(figures);
            Assert.That(some.near, Is.LessThan(none.near * 0.6f), figures);
            Assert.That(some.rest, Is.LessThan(none.rest), figures);
            // Where no more stations cover, they only come sooner: the draws differ, so half a point is noise.
            Assert.That(more.near, Is.LessThan(some.near + 0.5f), figures);
            Assert.That(more.rest, Is.LessThan(some.rest + 0.5f), figures);
            Assert.That(none.swing, Is.LessThan(0.1f), figures);
            Assert.That(some.swing, Is.LessThan(0.1f), figures);
            Assert.That(more.swing, Is.LessThan(0.1f), figures);
        }

        [Test]
        public void PatrolsAddAQuarterOfTheirPresenceToTheCoverage()
        {
            Assert.That(Crime.Safety(0, 0f), Is.EqualTo(0));
            Assert.That(Crime.Safety(40, 100f), Is.EqualTo(65));
            Assert.That(Crime.Safety(0, 60f), Is.EqualTo(15), "patrols deter even outside a catchment");
            Assert.That(Crime.Safety(90, 100f), Is.EqualTo(100), "at most 100");
        }

        [Test]
        public void PoliceAreAskedOnlyWhereThereIsCrimeToHoldDown()
        {
            NumberLayer layer = Crime.Layer(Set());
            int asked = 0;
            Crime.StepMonth(layer, TroubledBlock(), null, (x, z) =>
            {
                asked++;
                return 0;
            });
            // A 150 m disc on 32 m cells: some dozens, never the whole map (63 x 63 cells).
            Assert.That(asked, Is.GreaterThan(0).And.LessThan(200));
        }

        [Test]
        public void CrimeFadesWhenTheCausesGoAndTheTilesAreFreed()
        {
            NumberLayer layer = Crime.Layer(Set());
            Months(layer, 24, TroubledBlock());
            Assert.That(layer.IsEmpty, Is.False);
            float left = Months(layer, 6, new List<CrimeHousehold>());
            Assert.That(left, Is.LessThan(50f * 0.2f));
            Months(layer, 60, new List<CrimeHousehold>());
            Assert.That(layer.IsEmpty, Is.True, "back to nothing");
        }

        [Test]
        public void AbandonedAndRunDownBuildingsAndNightVenuesDrawCrime()
        {
            Assert.That(Crime.BuildingSource(1, X, Z, 800, false, out _), Is.False, "a sound building does not");
            Assert.That(Crime.BuildingSource(1, X, Z, 150, false, out CrimeSource rundown), Is.True);
            Assert.That(rundown.Points, Is.EqualTo(Crime.DerelictPoints * 0.5f).Within(1e-4));
            Assert.That(Crime.BuildingSource(1, X, Z, 0, true, out CrimeSource abandoned), Is.True);
            Assert.That(abandoned.Cause, Is.EqualTo(CrimeCause.Abandoned));

            NumberLayer layer = Crime.Layer(Set());
            var places = new List<CrimeSource> { abandoned, new CrimeSource(CrimeCause.Nightlife, 7, X, Z, Crime.NightlifeRadius, Crime.NightlifePoints) };
            float here = Months(layer, 36, null, places);
            Assert.That(here, Is.EqualTo(Crime.AbandonedPoints + Crime.NightlifePoints).Within(0.05f));
            Assert.That(layer.Get(31 + 4, 31), Is.EqualTo(0f), "128 m away, past both discs");
        }

        [Test]
        public void DarknessMakesItWorse()
        {
            Assert.That(Crime.Target(60f, 50f, 0f, 1f, 0), Is.EqualTo(50f * (1f + Crime.DarknessShare)).Within(1e-3));
            Assert.That(Crime.Target(60f, 0f, 0f, 1f, 0), Is.EqualTo(0f), "darkness alone makes no crime");
        }

        [Test]
        public void TheOrderOfTheSourcesDoesNotMatter()
        {
            var homes = new List<CrimeHousehold>();
            homes.AddRange(TroubledBlock(X, Z, 1));
            homes.AddRange(TroubledBlock(100f, 40f, 100));
            var places = new List<CrimeSource>
            {
                new CrimeSource(CrimeCause.Abandoned, 3, 60f, 0f, 80f, 25f),
                new CrimeSource(CrimeCause.Nightlife, 9, 20f, 30f, 100f, 8f),
            };

            NumberLayer a = Crime.Layer(Set());
            NumberLayer b = Crime.Layer(Set());
            for (int m = 0; m < 5; m++)
            {
                Crime.StepMonth(a, homes, places);
                var reversedHomes = new List<CrimeHousehold>(homes);
                reversedHomes.Reverse();
                var reversedPlaces = new List<CrimeSource>(places);
                reversedPlaces.Reverse();
                Crime.StepMonth(b, reversedHomes, reversedPlaces);
            }

            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
        }

        [Test]
        public void ASavedGameGoesOnExactlyAsTheRunningOne()
        {
            NumberLayerSet running = Set();
            NumberLayer layer = Crime.Layer(running);
            Months(layer, 7, TroubledBlock());

            var stream = new MemoryStream();
            running.Write(new BinaryWriter(stream));
            stream.Position = 0;
            NumberLayerSet loaded = Set();
            loaded.Read(new BinaryReader(stream));
            NumberLayer back = Crime.Layer(loaded);
            Assert.That(Bytes(back), Is.EqualTo(Bytes(layer)));

            Months(layer, 3, TroubledBlock());
            Months(back, 3, TroubledBlock());
            Assert.That(Bytes(back), Is.EqualTo(Bytes(layer)));
        }

        [Test]
        public void EffectsOnHouseholdsFirmsAndVoters()
        {
            Assert.That(Crime.QualityPenalty(5f), Is.EqualTo(0));
            Assert.That(Crime.QualityPenalty(40f), Is.EqualTo(10));
            Assert.That(Crime.QualityPenalty(100f), Is.EqualTo(25));

            Assert.That(Crime.BusinessPermille(10f, true, false), Is.EqualTo(1000));
            Assert.That(Crime.BusinessPermille(60f, true, false), Is.EqualTo(600), "shops mind most");
            Assert.That(Crime.BusinessPermille(60f, false, true), Is.EqualTo(750));
            Assert.That(Crime.BusinessPermille(60f, false, false), Is.EqualTo(900));

            Assert.That(Crime.VoterBp(25f), Is.EqualTo(2500));
            Assert.That(Crime.MonthlyIncidents(100f, 1200), Is.EqualTo(20.0).Within(1e-9), "200 a year per 1000 at the top");
            Assert.That(Crime.LevelOf(5f), Is.EqualTo(CrimeLevel.Low));
            Assert.That(Crime.LevelOf(55f), Is.EqualTo(CrimeLevel.VeryHigh));
        }

        [Test]
        public void CrimeLowersLandValue()
        {
            LandValueInputs calm = LandValueInputs.Neutral;
            LandValueInputs rough = LandValueInputs.Neutral;
            rough.CrimeIndex = 60f;
            Assert.That(LandValue.Index(rough) / LandValue.Index(calm), Is.EqualTo(1f - LandValue.CrimeLoss).Within(1e-4));
            rough.CrimeIndex = 8f;
            Assert.That(LandValue.Index(rough), Is.EqualTo(LandValue.Index(calm)), "a little crime costs nothing");
        }

        static byte[] Bytes(NumberLayer layer)
        {
            var stream = new MemoryStream();
            layer.Write(new BinaryWriter(stream));
            return stream.ToArray();
        }
    }
}
