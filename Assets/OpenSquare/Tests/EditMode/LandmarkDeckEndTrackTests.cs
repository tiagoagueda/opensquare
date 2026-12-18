using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Track carried on from a landmark's rail deck end (issue #1001), the
    /// landmark declaring a pier just ahead of that end on the track's line
    /// (its <c>[clearance]</c>): from an end under the ground the track is a
    /// tunnel, which passes under the pier; from an end in the air it is a
    /// viaduct, which keeps clear of the pier and, running into it, is told so.
    /// </summary>
    public class LandmarkDeckEndTrackTests
    {
        /// <summary>
        /// A rail deck from z = -400 to its end at z = 0 at <paramref name="deckY"/> over the base, and a pier 14 m on, <paramref name="pierTop"/> tall.
        /// The deck is long enough for a heavy railway to curve off it, away from the pier (#1154: a bend needs room along both arms).
        /// </summary>
        static string Viaduct(float deckY, float pierTop) => FormattableString.Invariant($@"id = ""viaduct""
name = ""A viaduct""
type = ""landmark""
model = ""model.glb""
width_m = 30.0
depth_m = 250.0
height_m = 40.0

[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
gauge_mm = 1435
line = [[0.0, {deckY:0.0}, -400.0], [0.0, {deckY:0.0}, 0.0]]

[clearance]
solids = [[0.0, 14.0, 3.0, 3.0, {pierTop:0.0}]]
");

        World m_World;
        EntityManager Em => m_World.EntityManager;
        AssetCatalog m_OldCatalog;
        ModPackage m_Package;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Deck End Track Test World");
            m_OldCatalog = AssetCatalog.Current;
        }

        [TearDown]
        public void TearDown()
        {
            AssetCatalog.Current = m_OldCatalog;
            m_Package?.Dispose();
            m_Package = null;
            MapSession.Close();
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            m_World.Dispose();
        }

        /// <summary>Flat ground at <paramref name="ground"/>; the viaduct placed at the origin, facing north, its decks built; returns its rail deck's free end.</summary>
        LandmarkDeckEnd Place(float ground, float deckY, float pierTop)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(ground)), "Flat");
            var files = new Dictionary<string, string>
            {
                ["assets/viaduct/asset.toml"] = Viaduct(deckY, pierTop),
                ["assets/viaduct/model.glb"] = "x",
            };
            m_Package = ModPackage.FromMemory("id = \"test.viaducts\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            var errors = new List<string>();
            AssetCatalog catalog = AssetCatalog.Build(new[] { m_Package }, errors);
            Assert.That(errors, Is.Empty);
            AssetCatalog.Current = catalog;
            CatalogAsset asset = catalog.FindLoose("viaduct");
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.Definition.Clearance, Is.Not.Null);

            int id = PlacedAssets.Place(Em, asset.Key, float2.zero, 0f);
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, asset.Definition, float2.zero, 0f, ground);
            foreach (LandmarkDeckEnd end in RoadNetworkEditor.LandmarkDeckEnds(Em))
            {
                if (end.Network == TrackNetwork.Rail && math.abs(end.Position.z) < 0.5f) return end;
            }

            Assert.Fail("no rail deck end at z = 0");
            return default;
        }

        RoadPlan Plan(LandmarkDeckEnd from, float3 to, RoadVerticalMode mode, float endElevation) =>
            RoadNetworkEditor.Plan(Em, Bezier3.Line(from.Position, to), RoadNetworkEditor.DeckApproachSection(Em, from), mode,
                TerraformContext.ScenarioEditor, shape: new RoadShape(BridgeStyle.Auto, 0f, endElevation));

        [Test]
        public void TrackFromADeckEndUnderTheGroundIsATunnelThatPassesUnderThePier()
        {
            // The deck ends 14 m under the ground (the hillside of #1001); the pier stands on the ground over the track's line.
            LandmarkDeckEnd end = Place(30f, -14f, 10f);
            Assert.That(end.Position.y, Is.EqualTo(16f).Within(0.01f));
            Assert.That(DeckEnds.Buried(end.Position.y, 30.0), Is.True);
            Assert.That(end.Heading.z, Is.GreaterThan(0.99f), "out of the deck, northwards: towards the pier");

            // A tunnel, its far end 10 m under the ground: in a tunnel from its first metre, on no bridge, under the pier.
            RoadPlan tunnel = Plan(end, new float3(0f, 0f, 400f), RoadVerticalMode.ConstantSlopeTunnel, -10f);
            Assert.That(tunnel.Valid, Is.True, tunnel.Issue + " " + tunnel.BridgeIssue.Over + " " + tunnel.Tunnel.Problem);
            Assert.That(tunnel.InTunnel[0], Is.True, "a tunnel from the deck's end");
            Assert.That(tunnel.OnStructure.Contains(true), Is.False, "no bridge over the pier's footing");
            Assert.That(tunnel.Bridges.TrueForAll(b => b.Structures.Count == 0), Is.True);

            // Drawn following the terrain, it is a tunnel all the same, rising to the ground at its far end. A heavy
            // railway climbs at most 1.25 %, so its 14 m up to the ground need 1,120 m: drawn 1,204 m, north-west to
            // stay on the 2 km map (straight north to z = 900 would be 1.56 %, rightly too steep).
            RoadPlan follow = Plan(end, new float3(-800f, 0f, 900f), RoadVerticalMode.FollowTerrain, 0f);
            Assert.That(follow.TunnelRamp, Is.True);
            Assert.That(follow.Mode, Is.EqualTo(RoadVerticalMode.ConstantSlopeTunnel));
            Assert.That(follow.Valid, Is.True, follow.Issue + " " + follow.BridgeIssue.Over + " " + follow.Tunnel.Problem);

            // Its tunnel ends where the box dug for a double-track electrified main line still has its cover
            // over it, deeper than a road's would (#1096): there is a method to dig it.
            Assert.That(follow.Tunnel.Method, Is.Not.Null);
            CrossSection section = RoadNetworkEditor.DeckApproachSection(Em, end);
            float from = UndergroundTunnels.TunnelFrom(section);
            Assert.That(from, Is.GreaterThan(RoadEngineering.TunnelFrom(section.Class) + 0.5f), "the overhead line needs more height than a road");
            TunnelSection box = UndergroundTunnels.SectionOf(section, DigMethod.CutAndCover, TunnelLayout.Auto, 0f, DigClass.Soil);
            int last = follow.InTunnel.LastIndexOf(true);
            Assert.That(last, Is.GreaterThan(0));
            Assert.That(last, Is.LessThan(follow.InTunnel.Count - 1), "it comes out of its tunnel before the ground");
            float3 portal = follow.Profile[last];
            Assert.That(30f - portal.y, Is.GreaterThanOrEqualTo(from - 1e-3f));
            Assert.That(30f - (portal.y + box.CentreAbove + box.OuterHeight * 0.5f), Is.GreaterThanOrEqualTo(RoadEngineering.TunnelMinCover - 1e-3f));
        }

        [Test]
        public void TrackFromADeckEndInTheAirIsAViaductThatKeepsClearOfThePier()
        {
            // The deck ends 22 m over the ground; the landmark's pier 14 m on rises 30 m, above the deck.
            LandmarkDeckEnd end = Place(0f, 22f, 30f);
            Assert.That(end.Position.y, Is.EqualTo(22f).Within(0.01f));

            // Straight on, the new viaduct runs into the pier: refused, saying what it runs into, not "raise the road".
            RoadPlan into = Plan(end, new float3(0f, 22f, 400f), RoadVerticalMode.ConstantSlopeElevated, 22f);
            Assert.That(into.Issue, Is.EqualTo(RoadPlan.Problem.Bridge));
            Assert.That(into.BridgeIssue.Kind, Is.EqualTo(BridgeIssueKind.LowClearance));
            Assert.That(into.BridgeIssue.Over, Is.EqualTo(ObstacleKind.Support));

            // Turned away from the pier, it is an ordinary viaduct from the deck's end.
            RoadPlan clear = Plan(end, new float3(400f, 22f, 100f), RoadVerticalMode.ConstantSlopeElevated, 22f);
            Assert.That(clear.Valid, Is.True, clear.Issue + " " + clear.BridgeIssue.Over);
            Assert.That(clear.StartHeight, Is.EqualTo(22f).Within(0.01f), "at the deck's height");
            Assert.That(clear.OnStructure[0], Is.True, "on a viaduct from the deck's end");
        }

        [Test]
        public void TrackDrawnFollowingTheTerrainFromADeckEndInTheAirComesDownAsARamp()
        {
            // The deck ends 12 m over the ground (#1001: "follow the terrain" must not jump to the ground in one step).
            // A heavy railway comes down at most 1.25 %, so its 12 m need 960 m: drawn 1,030 m east by north-east, clear of
            // the pier (14 m on, its corner within a double track's half width of a line turned only 38 degrees off the deck).
            LandmarkDeckEnd end = Place(0f, 12f, 30f);
            RoadPlan follow = Plan(end, new float3(1000f, 0f, 240f), RoadVerticalMode.FollowTerrain, 0f);
            Assert.That(follow.Valid, Is.True, follow.Issue + " " + follow.BridgeIssue.Over);
            Assert.That(follow.Ramp, Is.True, "a ramp from the deck's end");
            Assert.That(follow.Mode, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated), "the preview and the price are the viaduct's");
            Assert.That(follow.StartHeight, Is.EqualTo(12f).Within(0.01f), "at the deck's height, not the ground's");
            Assert.That(follow.OnStructure[0], Is.True, "on a viaduct where it leaves the deck");
            Assert.That(follow.Profile[follow.Profile.Count - 1].y, Is.EqualTo(0f).Within(0.5f), "on the ground at its far end");
        }
    }
}
