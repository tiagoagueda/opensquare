using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Suggested lines from the commuters no line serves (issue #716).</summary>
    public class LineSuggestionsTests
    {
        static LineSuggestions City(params (float2 home, float2 work, int people)[] flows)
        {
            var s = new LineSuggestions();
            foreach ((float2 home, float2 work, int people) in flows)
            {
                for (int i = 0; i < people; i++) s.Add(home + new float2(i % 5, i % 3), work + new float2(i % 4, 0f), i % 2 == 0);
            }

            return s;
        }

        static List<SuggestedCorridor> All(LineSuggestions s, params ServedStop[] stops)
        {
            s.Leave(stops);
            var found = new List<SuggestedCorridor>();
            for (int guard = 0; !s.Done && guard < 1000; guard++)
            {
                SuggestedCorridor c = s.Next();
                if (c != null) found.Add(c);
            }

            return found;
        }

        static ServedStop Stop(int line, float x, float z) => new ServedStop { Line = line, At = new float2(x, z), Reach = 500f };

        static readonly float2 A = new float2(100, 100), B = new float2(4100, 100);

        [Test]
        public void ManyCommutersWithNoLineMakeASuggestion()
        {
            List<SuggestedCorridor> found = All(City((A, B, 60)));
            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0].People, Is.EqualTo(60));
            Assert.That(found[0].Flows.Sum(f => f.WithCar), Is.EqualTo(30));
            Assert.That(math.distance(found[0].From, A), Is.LessThan(10f));
            Assert.That(math.distance(found[0].To, B), Is.LessThan(10f));
        }

        [Test]
        public void FewCommutersAndShortTripsMakeNone()
        {
            Assert.That(All(City((A, B, LineSuggestions.FewestCommuters - 1))), Is.Empty);
            Assert.That(All(City((A, new float2(1300, 100), 500))), Is.Empty, "1.2 km: people walk or cycle");
        }

        [Test]
        public void ATripIsServedOnlyWhenOneLineHasStopsAtBothEnds()
        {
            Assert.That(All(City((A, B, 60)), Stop(1, 200, 100), Stop(1, 4000, 100)), Is.Empty);
            Assert.That(All(City((A, B, 60)), Stop(1, 200, 100), Stop(2, 4000, 100)).Count, Is.EqualTo(1), "two lines with no stop of one at both ends");
            Assert.That(All(City((A, B, 60)), Stop(1, 200, 100), Stop(1, 3000, 100)).Count, Is.EqualTo(1), "too far to walk from the stop");
        }

        [Test]
        public void FlowsTheSameWayBesideItJoinACorridorAndMakeItLonger()
        {
            List<SuggestedCorridor> found = All(City(
                (A, B, 30),
                (new float2(500, 500), new float2(4700, 300), 25),      // beside it, a little longer
                (new float2(3900, -200), new float2(700, 0), 20),       // the other way
                (new float2(2000, 0), new float2(2000, 4000), 30),      // across it
                (new float2(100, 3000), new float2(4100, 3000), 35)));  // the same way, 3 km off
            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0].People, Is.EqualTo(75));
            Assert.That(found[0].To.x, Is.GreaterThan(4600f));
        }

        [Test]
        public void ThereAreFiveAtMostTheLargestFlowsFirst()
        {
            var flows = Enumerable.Range(0, 9).Select(i => (new float2(100, i * 3000), new float2(5100, i * 3000), 50 + i)).ToArray();
            LineSuggestions s = City(flows);
            List<SuggestedCorridor> found = All(s);
            Assert.That(found.Count, Is.EqualTo(LineSuggestions.Most));
            Assert.That(found[0].People, Is.EqualTo(58));

            // One that no line can run along makes room for another.
            s.Leave(null);
            s.Next();
            s.Refuse();
            int more = 0;
            while (!s.Done) if (s.Next() != null) more++;
            Assert.That(more, Is.EqualTo(LineSuggestions.Most));
        }

        [Test]
        public void TheSameCityGivesTheSameSuggestionsInAnyOrder()
        {
            var flows = Enumerable.Range(0, 12).Select(i => (new float2(100 + i * 350, i * 1700), new float2(6100 - i * 200, i * 1700 + 300), 45)).ToArray();
            string Told((float2, float2, int)[] f) => string.Join(";", All(City(f)).Select(c => $"{math.round(c.From.x)},{math.round(c.From.y)},{math.round(c.To.x)},{math.round(c.To.y)},{c.People}"));
            Assert.That(Told(flows.Reverse().ToArray()), Is.EqualTo(Told(flows)));
        }

        [Test]
        public void RidersAreThoseNearAStopAtBothEndsWhoWouldTakeIt()
        {
            var flows = new List<CommuterFlow> { new CommuterFlow { Home = A, Work = B, People = 100, WithCar = 40 } };
            var stops = new List<WizardStop>
            {
                new WizardStop { At = new float3(150, 0, 100), Along = 0f }, new WizardStop { At = new float3(2000, 0, 100), Along = 1850f }, new WizardStop { At = new float3(4050, 0, 100), Along = 3900f },
            };
            double Riders(IReadOnlyList<WizardStop> at, int headway) => LineSuggestions.RidersPerDay(flows, at, 500f, 6.0, headway, new FareRules(), new ModeChoiceParams());
            double often = Riders(stops, 600), seldom = Riders(stops, 3600);
            Assert.That(often, Is.GreaterThan(0).And.LessThan(200), "there and back, some by other ways");
            Assert.That(seldom, Is.LessThan(often), "a longer wait takes fewer");
            Assert.That(Riders(stops.Take(2).ToList(), 600), Is.Zero, "no stop near the work");
        }
    }
}
