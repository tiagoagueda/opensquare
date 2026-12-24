using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Lane = OpenSquare.Core.Traffic.Lane;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A street too steep for a line's trams (#1339): found on the way they would take, with its slope and the
    /// limit in words, where it is, and a tram that climbs it. Free of Unity.
    /// </summary>
    public class SteepStreetsTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            RailRules.Current = RailRules.Default();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            RailRules.Current = null;
        }

        /// <summary>A tram street from x = 0 on, in pieces of the given lengths and slopes per thousand.</summary>
        static TrafficNetwork Street(int gaugeMm, bool mapped, params (float metres, int permille)[] pieces)
        {
            CrossSection section = RoadPresets.Get(RoadPresets.TramStreet).WithTrackGauge(gaugeMm);
            if (mapped) section = section.WithMappedTracks(true);
            var input = new NetworkInput();
            var at = float3.zero;
            input.Nodes.Add(new NetworkInput.Node { Position = at });
            for (int i = 0; i < pieces.Length; i++)
            {
                float3 next = at + new float3(pieces[i].metres, pieces[i].metres * pieces[i].permille / 1000f, 0f);
                input.Nodes.Add(new NetworkInput.Node { Position = next });
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at, next), Section = section });
                at = next;
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static SteepStretch Between(TrafficNetwork network, TransitVehicleType tram, float2 from, float2 to)
        {
            var locator = new LaneLocator(network);
            bool Track(Lane lane) => lane.Wired && Traction.TramTrackFits(tram, lane.GaugeMm);
            List<(int, float)> Near(float2 p) => locator.Nearby(p, TravelMode.Tram, 25f).Where(n => Track(network.Lanes[n.lane])).Select(n => (n.lane, n.along)).ToList();
            return SteepWays.Find(new Pathfinder(network), network, tram, TravelMode.Tram, 14f, Near(from), Near(to), null, Track);
        }

        [Test]
        public void TheSteepPieceOfTheWayIsNamedWithItsSlopeAndTheTramsLimit()
        {
            TrafficNetwork street = Street(1435, false, (200f, 0), (200f, 90), (200f, 30));
            TransitVehicleType low = TransitVehicleCatalog.Type("tram.lowfloor");
            SteepStretch steep = Between(street, low, new float2(50f, 0f), new float2(550f, 0f));
            Assert.That(steep, Is.Not.Null);
            Assert.That(steep.GradePermille, Is.EqualTo(90).Within(2));
            Assert.That(steep.LimitPermille, Is.EqualTo(80));
            Assert.That(steep.Parts.Count, Is.EqualTo(1), "the flat piece and the gentle one are not marked");
            Assert.That(steep.Parts[0].All(p => p.x > 180f && p.x < 420f), Is.True);
            Assert.That(steep.Middle.x, Is.EqualTo(300f).Within(20f));
            Assert.That(steep.Middle.y, Is.EqualTo(9f).Within(2f), "on the street, not under it");

            Assert.That(Between(street, low, new float2(550f, 0f), new float2(50f, 0f)), Is.Not.Null, "nor do they go down it");
            Assert.That(Between(street, TransitVehicleCatalog.Type("tram.heritage"), new float2(50f, 0f), new float2(550f, 0f)), Is.Null, "a tram that climbs 9 %");
            Assert.That(Between(street, low, new float2(50f, 0f), new float2(150f, 0f)), Is.Null, "a way that keeps off it");
        }

        [Test]
        public void SlopesAreNotNamedWhereSomethingElseCutsTheWay()
        {
            TransitVehicleType low = TransitVehicleCatalog.Type("tram.lowfloor");
            Assert.That(Between(Street(1000, false, (200f, 90)), low, new float2(50f, 0f), new float2(150f, 0f)), Is.Null, "metre-gauge track is no way for it at all");
            Assert.That(Between(Street(1435, true, (200f, 90)), low, new float2(50f, 0f), new float2(150f, 0f)), Is.Null, "track that came with a mapped city is climbed (#1319)");
        }

        [Test]
        public void OnlyThePartOverTheLimitIsMarked()
        {
            // Level, 100 m of 12 %, level, then a gentle 5 %.
            var points = new List<float3>();
            float y = 0f;
            for (int x = 0; x <= 400; x += 10)
            {
                points.Add(new float3(x, y, 0f));
                y += x >= 100 && x < 200 ? 1.2f : x >= 300 ? 0.5f : 0f;
            }

            List<float3> part = SteepStreets.SteepPart(new Polyline(points.ToArray()), 80);
            Assert.That(part[0].x, Is.EqualTo(100f));
            Assert.That(part[part.Count - 1].x, Is.EqualTo(200f));
            Assert.That(SteepStreets.SteepPart(new Polyline(points.ToArray()), 200).Count, Is.EqualTo(points.Count), "nothing over the limit: the whole of it");
        }

        [Test]
        public void TheRefusalNamesTheSlopeTheLimitAndATramThatClimbsIt()
        {
            var steep = new SteepStretch(85, 80, new List<IReadOnlyList<float3>>(), float3.zero);
            TransitVehicleType low = TransitVehicleCatalog.Type("tram.lowfloor");
            string refusal = SteepStreets.Refusal("trams", steep, "stop 1", "stop 2", low, null);
            Assert.That(refusal, Does.StartWith("The way from stop 1 to stop 2 is too steep: it climbs 8.5%, and the line's trams climb 8% at most."));
            Assert.That(refusal, Does.EndWith("This one climbs it: " + TransitVehicleCatalog.Type("tram.heritage").Name + "."));

            Assert.That(SteepStreets.Suspension("trams", steep, "the depot", "stop 1"),
                Is.EqualTo("Suspended: the way from the depot to stop 1 is too steep. It climbs 8.5%, and its trams climb 8% at most."));
        }

        [Test]
        public void ATramOfTheLinesGaugeIsOfferedFirstAndOneOfAnotherWithItsTrack()
        {
            TransitVehicleType low = TransitVehicleCatalog.Type("tram.lowfloor");
            // The built-in trams only: other tests may have loaded packs, whose guided trams climb 13 %.
            static bool BuiltIn(TransitVehicleType t) => t.Id.StartsWith("tram.", System.StringComparison.Ordinal);
            Assert.That(SteepStreets.Climber(low, 85, BuiltIn, out bool other).Id, Is.EqualTo("tram.heritage"));
            Assert.That(other, Is.False);

            Assert.That(SteepStreets.Climber(low, 120, BuiltIn, out other).Id, Is.EqualTo("tram.hill"), "only the hill tram climbs 12 %, and not on standard gauge");
            Assert.That(other, Is.True);
            Assert.That(SteepStreets.Offer(low, 120, BuiltIn), Does.Contain("1,000 mm").Or.Contain("1000 mm"));

            Assert.That(SteepStreets.Climber(low, 140, BuiltIn, out other), Is.Null, "none climbs 14 %");
            Assert.That(other, Is.False);
            Assert.That(SteepStreets.Offer(low, 140, BuiltIn), Is.Null);
            Assert.That(SteepStreets.Climber(low, 85, t => BuiltIn(t) && t.Id != "tram.heritage", out other)?.Id, Is.EqualTo("tram.hill"), "one not on sale is not offered");
            Assert.That(other, Is.True);
        }

        [Test]
        public void ANoticeNamesTheFirstLinesAndCountsTheRest()
        {
            Assert.That(NoticeLines.List(new[] { "4", "12 Harbour" }), Is.EqualTo("4, 12 Harbour"));
            Assert.That(NoticeLines.List(Enumerable.Range(1, 11).Select(i => i.ToString()).ToArray()), Is.EqualTo("1, 2, 3, 4, 5, 6, 7, 8 and 3 more"));
            Assert.That(SteepStreets.NoticeBody(new[] { "4", "12 Harbour" }), Does.Contain("4, 12 Harbour."));
        }
    }
}
