using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A placed structure's deck choices in the world (#823): built as chosen,
    /// kept when it is moved, saved and read back (keeping only what the asset
    /// still offers), the track joined to its ends found, and a new
    /// cross-section put on the deck in place.
    /// </summary>
    public class DeckUpgradeWorldTests
    {
        const string Head = @"id = ""bridge""
name = ""A bridge""
type = ""landmark""
model = ""model.glb""
width_m = 30.0
depth_m = 600.0
height_m = 40.0
";

        // Deck 0 a road, deck 1 a railway that may be standard or dual gauge.
        const string Decks = @"
[deck-road]
network = ""road""
preset = ""core.motorway""
line = [[0.0, 30.0, -300.0], [0.0, 30.0, 300.0]]

[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
gauge_mm = 1668
gauges = [""1435"", ""1668+1435""]
line = [[0.0, 22.0, -300.0], [0.0, 22.0, 270.0]]
";

        // Its approach, Iberian gauge, from the bridge's start on to the north.
        const string Approach = @"
[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
gauge_mm = 1668
line = [[0.0, 22.0, -300.0], [0.0, 18.0, -480.0]]
";

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Deck Upgrade Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        RailCrossSection TrackOf(int id) =>
            RailSections.RailOf(SegmentCrossSection.Read(Em, RoadNetworkEditor.LandmarkDeckSegments(Em, id, 1)[0]));

        [Test]
        public void TheDeckIsBuiltAsChosenAndKeepsItWhenMoved()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            int id = PlacedAssets.Place(Em, 1u, new float2(100f, 0f), 0f);
            Assert.That(PlacedDeckChoices.SetDeck(Em, id, 1, new DeckChoice { GaugeMm = 1435 }), Is.True);
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, bridge, new float2(100f, 0f), 0f, 0f);
            Assert.That(TrackOf(id).GaugeMm, Is.EqualTo(1435));

            Assert.That(PlacedAssets.Move(Em, id, new float2(500f, 100f), 90f, out PlacedAsset moved), Is.True);
            RoadNetworkEditor.RemoveLandmarkDecks(Em, new HashSet<int> { id });
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, bridge, moved.Position, moved.Yaw, 0f);
            Assert.That(TrackOf(id).GaugeMm, Is.EqualTo(1435), "moved, it is built as chosen again");
            Assert.That(PlacedDeckChoices.Of(Em, id, 0).IsEmpty, Is.True, "the road keeps its own");
        }

        [Test]
        public void TheChoicesAreSavedAndReadBackKeepingWhatTheAssetStillOffers()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            int id = PlacedAssets.Place(Em, 1u, new float2(100f, 0f), 0f);
            PlacedDeckChoices.SetDeck(Em, id, 1, new DeckChoice { GaugeMm = 1668, SecondGaugeMm = 1435 });
            var bytes = new MemoryStream();
            PlacedDeckChoices.Write(new BinaryWriter(bytes), Em, PlacedDeckChoices.EntityOf(Em, id));

            var warnings = new List<string>();
            Entity same = Em.CreateEntity();
            bytes.Position = 0;
            PlacedDeckChoices.Read(new BinaryReader(bytes), Em, same, bridge, "test/bridge", warnings);
            Assert.That(Em.GetBuffer<PlacedDeckChoice>(same)[0].Text.ToString(), Is.EqualTo("gauge=1668+1435"));
            Assert.That(warnings, Is.Empty);

            // The package changed: the bridge offers no dual gauge any more.
            AssetDefinition changed = AssetDefinition.Parse(Head + Decks.Replace(@", ""1668+1435""", string.Empty));
            Entity other = Em.CreateEntity();
            bytes.Position = 0;
            PlacedDeckChoices.Read(new BinaryReader(bytes), Em, other, changed, "test/bridge", warnings);
            Assert.That(Em.HasBuffer<PlacedDeckChoice>(other), Is.False, "the deck carries its own");
            Assert.That(warnings.Count, Is.EqualTo(1));
            Assert.That(warnings[0], Does.Contain("1668+1435"));
        }

        [Test]
        public void TheTrackJoinedToAnEndIsFoundAndAnUpgradeIsPutInPlace()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            AssetDefinition approach = AssetDefinition.Parse(Head.Replace("\"bridge\"", "\"approach\"") + Approach);
            int id = PlacedAssets.Place(Em, 1u, new float2(100f, 0f), 0f);
            int other = PlacedAssets.Place(Em, 2u, new float2(100f, 0f), 0f);
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, bridge, new float2(100f, 0f), 0f, 0f);
            RoadNetworkEditor.BuildLandmarkDecks(Em, other, approach, new float2(100f, 0f), 0f, 0f);

            List<Entity> track = RoadNetworkEditor.LandmarkDeckSegments(Em, id, 1);
            List<(bool AtStart, int Gauge, int Second, Electrification Electrification, PowerSystem Power)> joined = RoadNetworkEditor.TrackJoinedToDeck(Em, track);
            Assert.That(joined, Has.Member((true, 1668, 0, Electrification.Overhead, RailRules.Current.PowerOf(RailKind.Heavy, Electrification.Overhead))),
                "the approach meets the bridge's start, under the wire at the rules' system");

            // No simulation here: no train on the deck and no line routed over it.
            Assert.That(RoadNetworkEditor.TrainsOnLandmarkDeck(Em, track), Is.Empty);
            Assert.That(RoadNetworkEditor.LinesOverLandmarkDeck(Em, track), Is.Empty);

            RailCrossSection standard = DeckChoices.RailOf(DeckChoices.Applied(bridge.Decks[1], new DeckChoice { GaugeMm = 1435 }), RailRules.Current);
            Assert.That(DeckChoices.JoinRefusal(joined, standard), Is.Not.Null, "standard gauge would not meet it");

            // Dual gauge meets it: put in place, the deck stays where it was, joined.
            Entity startBefore = Em.GetComponentData<RoadSegment>(track[0]).Start;
            CrossSection dual = RoadNetworkEditor.LandmarkDeckSection(bridge, bridge.Decks[1].With(new DeckChoice { GaugeMm = 1668, SecondGaugeMm = 1435 }), default);
            Assert.That(DeckChoices.JoinRefusal(joined, RailSections.RailOf(dual)), Is.Null);
            Assert.That(RoadNetworkEditor.SetLandmarkDeckSection(Em, track, dual, TerraformContext.ScenarioEditor), Is.True);
            Assert.That(TrackOf(id).SecondGaugeMm, Is.EqualTo(1435));
            Assert.That(Em.GetComponentData<RoadSegment>(track[0]).Start, Is.EqualTo(startBefore));
            Assert.That(RoadNetworkEditor.LandmarkDeckSegments(Em, id, 1).Count, Is.EqualTo(track.Count));
        }
    }
}
