using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the line tool takes under the cursor (#1764): <see cref="TransportEditor.PickLineStop"/>, which the tool's own pointer
    /// asks, and the look-up it shares with the wizard, the lines panel, the console, the commands and the state's lines.
    /// </summary>
    public class LineStopPickTests
    {
        const sbyte Left = -1, Right = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("line stop pick");
            TransportRules.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            TransportRules.Current = null;
        }

        /// <summary>A main line of two tracks along the x axis, with a train depot beside its west end. Gives the depot's place.</summary>
        float3 Railway()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(1000, 0, 0)), RoadPresets.Get(id).Clone(), TerraformContext.ScenarioEditor, out _),
                Is.GreaterThan(0), "the track was laid");
            return Place("rail.depot", new float3(-250, 0, -40));
        }

        float3 Place(string type, float3 near)
        {
            Assert.That(TransportEditor.BesideNearestRoad(Em, TransportCatalog.Type(type), near, 80f, out float3 at, out float yaw), Is.True);
            var place = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: true);
            place.Apply(Em, 0);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            return Em.GetComponentData<TransportFacility>(place.Placed).Position;
        }

        /// <summary>A platform on the left (+z) of the track, or the right, between two places along it, measured from its west end.</summary>
        Entity Platform(float from, float to, sbyte side = Left)
        {
            var draw = new DrawPlatformCommand(new float3(-400f + (from + to) * 0.5f, 0f, 0f), from, to, side, 8f);
            draw.Apply(Em, 0);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            return draw.Platform;
        }

        Entity StationOf(Entity platform) => Em.GetComponentData<Platform>(platform).Station;

        float3 Deck(Entity platform)
        {
            float3 at = PlatformBuilds.DeckMiddle(Em, platform);
            return new float3(at.x, 0f, at.z); // as the cursor's ground point
        }

        [Test]
        public void AClickOnEachOfTwoDrawnPlatformsMakesALineThatCallsAtBoth()
        {
            float3 depot = Railway();
            Entity west = Platform(500f, 750f), east = Platform(1050f, 1300f);
            var stops = new List<float3>();
            foreach (Entity platform in new[] { west, east })
            {
                LineStopPick pick = TransportEditor.PickLineStop(Em, depot, null, stops.Count, Deck(platform));
                Assert.That(pick.Reason, Is.Null, $"click {stops.Count + 1}");
                Assert.That(pick.Valid, Is.True, $"click {stops.Count + 1}");
                Assert.That(pick.Stop, Is.EqualTo(StationOf(platform)));
                Assert.That(pick.Platform, Is.EqualTo(platform));
                stops.Add(pick.At);
            }

            // The points the tool sends, with the command's own radius.
            Entity line = TransportEditor.AddLine(Em, depot, stops, 1, 4f, true, out string reason);
            Assert.That(line, Is.Not.EqualTo(Entity.Null), reason);
            Assert.That(Em.GetBuffer<BusLineStop>(line).AsNativeArray().Select(s => s.Stop), Is.EqualTo(new[] { StationOf(west), StationOf(east) }));
            Assert.That(TransportEditor.ServedStops(Em).Count, Is.EqualTo(2), "a suggested line counts who they serve");

            // The lines panel moves and adds stops by their places, a metre round them; the place is on the track beside the platform.
            int number = Em.GetComponentData<BusLine>(line).Number;
            float3 w = LinePlatforms.PositionOf(Em, StationOf(west)), e = LinePlatforms.PositionOf(Em, StationOf(east));
            Assert.That(TransportEditor.SetLineStops(Em, number, new[] { e, w }, 1f), Is.Null);
            Assert.That(Em.GetBuffer<BusLineStop>(line)[0].Stop, Is.EqualTo(StationOf(east)));
            Assert.That(TransportEditor.NearestLineStop(Em, Deck(west) + new float3(0f, 0f, 60f), 300f, TransitMode.HeavyRail, out float3 nearest), Is.True);
            Assert.That(math.distance(nearest, w), Is.LessThan(0.01f));
        }

        /// <summary>Each track of the line runs one way; neither the side a platform is drawn on nor the order of the clicks decides whether a line opens.</summary>
        [Test]
        public void ALineOpensWhicheverSideThePlatformsAreOnAndWhicheverIsClickedFirst([Values(Left, Right)] sbyte westSide, [Values(Left, Right)] sbyte eastSide, [Values] bool eastFirst)
        {
            float3 depot = Railway();
            Entity west = Platform(500f, 750f, westSide), east = Platform(1050f, 1300f, eastSide);
            Entity[] clicked = eastFirst ? new[] { east, west } : new[] { west, east };
            var stops = new List<float3>();
            foreach (Entity platform in clicked)
            {
                LineStopPick pick = TransportEditor.PickLineStop(Em, depot, null, stops.Count, Deck(platform));
                Assert.That(pick.Valid, Is.True, $"click {stops.Count + 1}: {pick.Reason}");
                stops.Add(pick.At);
            }

            Entity line = TransportEditor.AddLine(Em, depot, stops, 1, 4f, true, out string reason);
            Assert.That(line, Is.Not.EqualTo(Entity.Null), $"lit green at both clicks, then refused: {reason}");
            Assert.That(Em.GetBuffer<LineCall>(line).AsNativeArray().Select(c => c.Platform), Is.EqualTo(clicked), "it calls at the platforms clicked");
        }

        [Test]
        public void WithAPlatformOnEachTrackTheLineCallsAtTheOneOfItsWay()
        {
            float3 depot = Railway();
            Entity west = Platform(60f, 310f), left = Platform(560f, 810f), right = Platform(560f, 810f, Right), east = Platform(1060f, 1310f);
            Assert.That(StationOf(left), Is.EqualTo(StationOf(right)), "one station, a platform beside each track");
            Entity line = TransportEditor.AddLine(Em, depot, new[] { west, left, east }.Select(Deck).ToList(), 1, 4f, true, out string reason, thereAndBack: true);
            Assert.That(line, Is.Not.EqualTo(Entity.Null), reason);
            LineCall middle = Em.GetBuffer<LineCall>(line)[1];
            // Trains keep right: the eastbound track is the right one.
            Assert.That(middle.Platform, Is.EqualTo(right), "going east");
            Assert.That(middle.PlatformBack, Is.EqualTo(left), "coming back");
            Assert.That(LinePlatforms.PinRefusal(Em, line, 1, left), Is.EqualTo(LineCalls.OffRoute), "a pin on the wrong track of the two");
            Assert.That(LinePlatforms.PinRefusal(Em, line, 1, right), Is.Null);
            Assert.That(LinePlatforms.PinRefusal(Em, line, 0, west), Is.Null, "the only one there");
        }

        [Test]
        public void ADrawnStationTheLineCannotCallAtSaysWhyBeforeTheClick()
        {
            float3 depot = Railway();
            Entity stub = Platform(500f, 520f);
            LineStopPick pick = TransportEditor.PickLineStop(Em, depot, TransitMode.HeavyRail, 0, Deck(stub));
            Assert.That(pick.Stop, Is.EqualTo(StationOf(stub)), "lit, but in red");
            Assert.That(pick.Valid, Is.False);
            StringAssert.Contains("Stop 1", pick.Reason);

            Entity whole = Platform(1050f, 1300f);
            pick = TransportEditor.PickLineStop(Em, depot, TransitMode.Bus, 0, Deck(whole));
            Assert.That(pick.Valid, Is.False);
            Assert.That(pick.Reason, Is.EqualTo("Every point of a line must be a bus stop."));

            pick = TransportEditor.PickLineStop(Em, depot, null, 0, Deck(whole) + new float3(0f, 0f, 60f));
            Assert.That(pick.Stop, Is.EqualTo(Entity.Null));
            Assert.That(pick.Reason, Is.EqualTo("Click a stop or station."));
        }

        [Test]
        public void TheAnswerAboutAStationIsKeptUntilForgotten()
        {
            float3 depot = Railway();
            Entity whole = Platform(1050f, 1300f);
            var last = new LineStopCheck();
            Assert.That(TransportEditor.PickLineStop(Em, depot, TransitMode.Bus, 0, Deck(whole), null, last).Valid, Is.False);
            Assert.That(TransportEditor.PickLineStop(Em, depot, TransitMode.HeavyRail, 0, Deck(whole), null, last).Valid, Is.True, "another kind is asked anew");
            last.Forget();
            Assert.That(TransportEditor.PickLineStop(Em, depot, TransitMode.HeavyRail, 0, Deck(whole), null, last).Valid, Is.True);
        }

        [Test]
        public void AnOldStationIsPickedAsBeforeAndTheNearerOfTheTwoIsTaken()
        {
            float3 depot = Railway();
            float3 old = Place("rail.station", new float3(0f, 0f, 30f));
            Entity facility = TransportEditor.FindFacility(Em, old, 1f);
            LineStopPick pick = TransportEditor.PickLineStop(Em, depot, null, 0, old);
            Assert.That(pick.Stop, Is.EqualTo(facility));
            Assert.That(pick.Platform, Is.EqualTo(Entity.Null));
            Assert.That(pick.At, Is.EqualTo(old));
            Assert.That(pick.Valid, Is.True);

            Entity drawn = Platform(1050f, 1300f);
            Assert.That(TransportEditor.PickLineStop(Em, depot, null, 0, Deck(drawn)).Stop, Is.EqualTo(StationOf(drawn)));
            Assert.That(TransportEditor.PickLineStop(Em, depot, null, 0, old).Stop, Is.EqualTo(facility));
            Assert.That(TransportEditor.AtRailStation(Em, Deck(drawn), 4f), Is.True, "a combined depot runs trains from there, not trams");

            List<(Entity place, float3 at)> numbered = TransportEditor.NumberedPlaces(Em);
            Assert.That(numbered.Select(p => p.place), Is.EqualTo(new[] { TransportEditor.FindFacility(Em, depot, 1f), facility, StationOf(drawn) }), "the console's numbers: drawn stations after the rest");
        }

        [Test]
        public void ADrawnStationIsTheStatesWhereItsTrackIs()
        {
            Railway();
            Entity drawn = Platform(1050f, 1300f);
            Assert.That(TransportEditor.IsStateStation(Em, StationOf(drawn)), Is.EqualTo(RailRules.Current.OwnerOf(RailKind.Heavy) == TransportOwner.State));
            Assert.That(TransportEditor.IsStateStation(Em, Entity.Null), Is.False);
        }
    }
}
