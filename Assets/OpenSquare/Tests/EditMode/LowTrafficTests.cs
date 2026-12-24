using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Low-traffic neighbourhoods drawn on the map (issue #735): where filters go beside those
    /// standing (<see cref="LowTrafficPlan"/>), what they do (<see cref="LowTrafficEffect"/>) and
    /// the schemes kept and saved (<see cref="LowTrafficSchemes"/>).
    /// </summary>
    public class LowTrafficTests
    {
        static LowTrafficPlan.Street Street(ulong key, int a, int b, bool inner = true, float length = 100f, sbyte oneWay = 0) =>
            new LowTrafficPlan.Street { Key = key, Start = a, End = b, Inner = inner, Filterable = oneWay == 0, Length = length, OneWay = oneWay };

        /// <summary>A rat run 0-1-2 of two inner streets between main roads, which also join round the outside in 400 m.</summary>
        static List<LowTrafficPlan.Street> RatRun() => new List<LowTrafficPlan.Street>
        {
            Street(1, 0, 1), Street(2, 1, 2),
            Street(10, 0, 5, inner: false, length: 200f), Street(11, 5, 2, inner: false, length: 200f),
        };

        [Test]
        public void ARatRunIsCutOnceAndItsStreetsAreStillReached()
        {
            List<LowTrafficPlan.Street> streets = RatRun();
            List<PolicyFilter> filters = LowTrafficPlan.Filters(streets);
            Assert.That(filters.Count, Is.EqualTo(1));

            LowTrafficEffect effect = LowTrafficEffect.Of(streets, filters);
            Assert.That(effect.Streets, Is.EqualTo(2));
            Assert.That(effect.Metres, Is.EqualTo(200f));
            Assert.That(effect.Entries, Is.EqualTo(2));
            Assert.That(effect.ThroughBefore, Is.EqualTo(1));
            Assert.That(effect.ThroughAfter, Is.EqualTo(0));
            Assert.That(effect.OneWayLeft, Is.EqualTo(0));
            Assert.That(effect.CutOff, Is.EqualTo(0));
        }

        [Test]
        public void TheDetourIsWhatResidentsDriveFurther()
        {
            List<LowTrafficPlan.Street> streets = RatRun();
            // Street 2 closed where it meets 1: from 0 it was 150 m to its middle, now 400 m round and 50 m in.
            // Street 1 from 2 was 150 m, now 400 m round to 0 and 50 m in; the other two ways are as they were.
            LowTrafficEffect effect = LowTrafficEffect.Of(streets, new[] { new PolicyFilter(2, true) });
            Assert.That(effect.LongestDetour, Is.EqualTo(300f).Within(0.01f));
            Assert.That(effect.MeanDetour, Is.EqualTo(150f).Within(0.01f));
        }

        [Test]
        public void WithNoFiltersNothingChanges()
        {
            LowTrafficEffect effect = LowTrafficEffect.Of(RatRun(), new PolicyFilter[0]);
            Assert.That(effect.ThroughAfter, Is.EqualTo(effect.ThroughBefore));
            Assert.That(effect.MeanDetour, Is.EqualTo(0f));
            Assert.That(effect.LongestDetour, Is.EqualTo(0f));
        }

        [Test]
        public void AFilterStandingAlreadyCountsAndShutsNothingOff()
        {
            // The rat run is cut already at street 1: another filter on it or on street 2 would leave junction 1 with no way in.
            List<LowTrafficPlan.Street> streets = RatRun();
            LowTrafficPlan.Street cut = streets[0];
            cut.Filtered = true;
            streets[0] = cut;
            Assert.That(LowTrafficPlan.Filters(streets), Is.Empty);

            LowTrafficEffect effect = LowTrafficEffect.Of(streets, new PolicyFilter[0], new[] { new PolicyFilter(1, false) });
            Assert.That(effect.ThroughBefore, Is.EqualTo(0));
            Assert.That(effect.CutOff, Is.EqualTo(0));
        }

        [Test]
        public void AStreetFilteredAtBothEndsIsCutOff()
        {
            LowTrafficEffect effect = LowTrafficEffect.Of(RatRun(), new[] { new PolicyFilter(1, true), new PolicyFilter(1, false) });
            Assert.That(effect.CutOff, Is.EqualTo(1));
        }

        [Test]
        public void AOneWayThroughStreetIsLeftOpenAndSaidSo()
        {
            var streets = new List<LowTrafficPlan.Street>
            {
                Street(1, 0, 2, oneWay: 1),
                Street(10, 0, 5, inner: false), Street(11, 5, 2, inner: false),
            };
            List<PolicyFilter> filters = LowTrafficPlan.Filters(streets);
            Assert.That(filters, Is.Empty);
            LowTrafficEffect effect = LowTrafficEffect.Of(streets, filters);
            Assert.That(effect.ThroughAfter, Is.EqualTo(1));
            Assert.That(effect.OneWayLeft, Is.EqualTo(1));
        }

        [Test]
        public void TheOrderOfTheStreetsDoesNotMatter()
        {
            List<LowTrafficPlan.Street> streets = RatRun(), back = RatRun();
            back.Reverse();
            List<PolicyFilter> filters = LowTrafficPlan.Filters(streets);
            Assert.That(LowTrafficPlan.Filters(back), Is.EqualTo(filters));
            LowTrafficEffect a = LowTrafficEffect.Of(streets, filters), b = LowTrafficEffect.Of(back, filters);
            Assert.That(b.MeanDetour, Is.EqualTo(a.MeanDetour));
            Assert.That(b.LongestDetour, Is.EqualTo(a.LongestDetour));
        }

        [Test]
        public void AWholeTownDrawnRoundIsStillMeasuredQuickly()
        {
            // A grid of 40 by 40 junctions, its outer ring main roads: some 150 ways in.
            const int n = 40;
            var streets = new List<LowTrafficPlan.Street>();
            ulong key = 1;
            for (int x = 0; x < n; x++)
            {
                for (int z = 0; z < n; z++)
                {
                    if (x + 1 < n) streets.Add(Street(key++, x * n + z, (x + 1) * n + z, inner: z > 0 && z < n - 1));
                    if (z + 1 < n) streets.Add(Street(key++, x * n + z, x * n + z + 1, inner: x > 0 && x < n - 1));
                }
            }

            List<PolicyFilter> filters = LowTrafficPlan.Filters(streets);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            LowTrafficEffect effect = LowTrafficEffect.Of(streets, filters);
            Assert.That(effect.Entries, Is.GreaterThan(LowTrafficEffect.MostMeasured));
            Assert.That(effect.ThroughBefore, Is.GreaterThan(0));
            Assert.That(effect.ThroughAfter, Is.EqualTo(0));
            Assert.That(effect.LongestDetour, Is.GreaterThan(0f));
            Assert.That(clock.ElapsedMilliseconds, Is.LessThan(20_000));

            // Roads that meet none of the inner streets change nothing.
            streets.Add(Street(0, 90_000, 90_001, inner: false));
            Assert.That(LowTrafficPlan.Filters(streets), Is.EqualTo(filters));
        }

        [Test]
        public void TheFlowIsVehiclesPastAPointInAnHour()
        {
            var sum = new StreetFlow.Sum();
            // One car at a time on 100 m at 10 m/s: one every ten seconds, 360 an hour.
            sum.Add(100f, 10f, 1f, 0f);
            Assert.That(sum.Mean.Light, Is.EqualTo(360f).Within(0.01f));
            // As long a street with nobody on it halves the mean.
            sum.Add(100f, 10f, 0f, 0.5f);
            Assert.That(sum.Mean.Light, Is.EqualTo(180f).Within(0.01f));
            Assert.That(sum.Mean.Heavy, Is.EqualTo(90f).Within(0.01f));
            Assert.That(new StreetFlow.Sum().Mean.Total, Is.EqualTo(0f));
        }

        static LowTrafficScheme Square(float x, float z, float size)
        {
            var s = new LowTrafficScheme { Day = 12, Before = new StreetFlow { Light = 200f, Heavy = 15f } };
            s.Points.AddRange(new[] { (x, z), (x + size, z), (x + size, z + size), (x, z + size) });
            s.Filters.Add(new LowTrafficFilter { Road = 7, AtStart = true, Node = 70, BusGate = true });
            return s;
        }

        [Test]
        public void ASchemeIsFoundByAPointInsideIt()
        {
            var schemes = new LowTrafficSchemes();
            schemes.Add(Square(0, 0, 100));
            schemes.Add(Square(500, 0, 100));
            Assert.That(schemes.At(50, 50).Id, Is.EqualTo(1));
            Assert.That(schemes.At(550, 50).Id, Is.EqualTo(2));
            Assert.That(schemes.At(300, 50), Is.Null);
            Assert.That(schemes.At(550, 50).Middle, Is.EqualTo((550f, 50f)));
        }

        [Test]
        public void SchemesSaveAndReadBackAndNumbersAreNotUsedAgain()
        {
            var schemes = new LowTrafficSchemes();
            schemes.Add(Square(0, 0, 100));
            schemes.Add(Square(500, 0, 100));
            Assert.That(schemes.Remove(2), Is.True);
            Assert.That(schemes.Remove(2), Is.False);

            var stream = new MemoryStream();
            schemes.Write(new BinaryWriter(stream));
            byte[] bytes = stream.ToArray();
            var read = new LowTrafficSchemes();
            uint revision = read.Revision;
            read.Read(new BinaryReader(new MemoryStream(bytes)));
            Assert.That(read.Revision, Is.Not.EqualTo(revision));
            LowTrafficScheme s = read.All.Single();
            Assert.That(s.Points, Is.EqualTo(schemes.All[0].Points));
            Assert.That(s.Filters, Is.EqualTo(schemes.All[0].Filters));
            Assert.That(s.Day, Is.EqualTo(12));
            Assert.That(s.Before.Total, Is.EqualTo(215f));

            read.Add(Square(900, 0, 100));
            Assert.That(read.All[1].Id, Is.EqualTo(3), "number 2 was taken once");
        }

        [Test]
        public void ADamagedSaveIsRefused()
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(1);
            w.Write(int.MaxValue);
            Assert.Throws<InvalidDataException>(() => new LowTrafficSchemes().Read(new BinaryReader(new MemoryStream(stream.ToArray()))));
        }
    }
}
