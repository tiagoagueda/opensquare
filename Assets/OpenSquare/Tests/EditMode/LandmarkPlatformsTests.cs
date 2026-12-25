using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A landmark moved with the exempt platforms on its rail deck (#1524): they stand beside the same deck where it now
    /// is, the same platforms of the same station with their parts; a player's platform there still refuses the move.
    /// </summary>
    public class LandmarkPlatformsTests
    {
        const string Viaduct = @"id = ""viaduct""
name = ""A viaduct""
type = ""landmark""
model = ""model.glb""
width_m = 30.0
depth_m = 400.0
height_m = 20.0

[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
gauge_mm = 1435
line = [[0.0, 12.0, -200.0], [0.0, 12.0, 200.0]]
";

        World m_World;
        EntityManager Em => m_World.EntityManager;
        AssetCatalog m_OldCatalog;
        ModPackage m_Package;
        int m_Id;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Landmark Platforms Test World");
            m_OldCatalog = AssetCatalog.Current;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f)), "Flat");
            m_Package = ModPackage.FromMemory("id = \"test.viaducts\"\nname = \"t\"\nversion = \"1.0.0\"\n",
                new Dictionary<string, string> { ["assets/viaduct/asset.toml"] = Viaduct, ["assets/viaduct/model.glb"] = "x" });
            var errors = new List<string>();
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Package }, errors);
            Assert.That(errors, Is.Empty);
            CatalogAsset asset = AssetCatalog.Current.FindLoose("viaduct");
            m_Id = PlacedAssets.Place(Em, asset.Key, float2.zero, 0f);
            RoadNetworkEditor.BuildLandmarkDecks(Em, m_Id, asset.Definition, float2.zero, 0f, 5f);
        }

        [TearDown]
        public void TearDown()
        {
            AssetCatalog.Current = m_OldCatalog;
            m_Package?.Dispose();
            MapSession.Close();
            m_World.Dispose();
        }

        Entity Deck()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1), "one straight deck");
            return all[0];
        }

        /// <summary>A platform of 100 m on the deck, with a canopy along it and a lift on it.</summary>
        Entity Platform(bool exempt)
        {
            Entity platform = StationEditor.CreatePlatform(Em, Deck(), 100f, 200f, 1, 4f, PlatformKind.Heavy, new PlatformOptions { Exempt = exempt });
            Entity station = Em.GetComponentData<Platform>(platform).Station;
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Canopy, Station = station, Platform = platform, From = 120f, To = 150f });
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Lift, Station = station, Platform = platform, Position = new float3(6f, 18f, 0f) });
            return platform;
        }

        static float3 MiddleOf(EntityManager em, Entity platform)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            Bezier3 curve = em.GetComponentData<RoadSegment>(p.Segment).Curve;
            return curve.Position(new ArcLength(curve).TAt((p.From + p.To) * 0.5f));
        }

        [Test]
        public void TheLandmarksOwnPlatformsMoveWithIt()
        {
            Entity platform = Platform(exempt: true);
            Platform before = Em.GetComponentData<Platform>(platform);
            float3 middle = MiddleOf(Em, platform);

            var move = new MovePlacedAssetCommand(m_Id, new float2(300f, 100f), 90f);
            move.Apply(Em, 1);
            Assert.That(move.Reason, Is.Null);
            Assert.That(move.Moved, Is.True);

            Assert.That(Em.Exists(platform), Is.True, "the same platform, so its lines stay");
            Platform after = Em.GetComponentData<Platform>(platform);
            Assert.That(after.Segment, Is.EqualTo(Deck()), "beside the deck where it now stands");
            Assert.That(after.Station, Is.EqualTo(before.Station));
            Assert.That(Em.Exists(after.Station), Is.True);
            Assert.That(after.Exempt, Is.True);
            Assert.That(after.Length, Is.EqualTo(100f).Within(0.5f));
            Assert.That(after.Side, Is.EqualTo(before.Side), "the deck runs the same way");

            // Turned 90 degrees clockwise about its place: north goes east, east goes south.
            float3 now = MiddleOf(Em, platform);
            Assert.That(now.x, Is.EqualTo(300f + middle.z).Within(0.5f));
            Assert.That(now.z, Is.EqualTo(100f - middle.x).Within(0.5f));
            foreach (Entity e in StationQueries.PartsOf(Em, after.Station))
            {
                StationPart part = Em.GetComponentData<StationPart>(e);
                if (part.Kind == StationPartKind.Lift)
                {
                    Assert.That(math.distance(part.Position, new float3(300f, 18f, 94f)), Is.LessThan(0.5f), "the lift stands on it as before");
                    continue;
                }

                Assert.That(part.From - after.From, Is.EqualTo(120f - before.From).Within(0.5f), "the canopy as far along it");
                Assert.That(part.To - part.From, Is.EqualTo(30f).Within(0.5f));
            }

            Assert.That(StationQueries.PartsOf(Em, after.Station).Count, Is.EqualTo(2));
        }

        [Test]
        public void MovedOffTheEdgeOfTheMapAPlatformWithNoDeckLeftGoes()
        {
            Entity platform = Platform(exempt: true);
            Assert.That(MiddleOf(Em, platform).z, Is.EqualTo(-50f).Within(1f), "it stands from z = -100 to 0 on the deck");

            // The map ends at z = -1024: half the platform's stretch of deck is cut off there.
            var move = new MovePlacedAssetCommand(m_Id, new float2(0f, -1000f), 0f);
            move.Apply(Em, 1);
            Assert.That(move.Moved, Is.True);
            Assert.That(Em.Exists(platform), Is.False, "it goes with its deck");
            Assert.That(StationQueries.Any(Em), Is.False, "and its station with it");
        }

        [Test]
        public void APlayersPlatformStillRefusesTheMove()
        {
            Entity platform = Platform(exempt: false);
            var move = new MovePlacedAssetCommand(m_Id, new float2(300f, 100f), 90f);
            move.Apply(Em, 1);
            Assert.That(move.Moved, Is.False);
            Assert.That(move.Reason, Is.Not.Null);
            Assert.That(Em.GetComponentData<Platform>(platform).Segment, Is.EqualTo(Deck()));
        }
    }
}
