using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The shipped Vasco da Gama bridge put down as one blueprint in a game (#1623, the first trial of format 3): a
    /// new game on a map of the Tagus places the whole and none of its eight pieces by itself, every piece stands
    /// where it stood before, the eight decks are one road from bank to bank, and the whole is removed as one.
    /// </summary>
    public class VascoDaGamaBlueprintTests
    {
        const string Pack = "core.landmarks-portugal";
        const string Key = Pack + "/blueprints/ponte-vasco-da-gama";

        // 16 km of the estuary, centred near the middle of the bridge: all of it is on the map.
        const double Lat = 38.7620, Lon = -9.0500;
        const float Side = 16_384f;

        static readonly string[] Units = { "north", "expo", "main", "central-1", "central-2", "central-3", "south-1", "south-2" };

        World m_World;
        ModPackage m_Package;
        EntityManager Em => m_World.EntityManager;

        static string PackageFolder(string id)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", id);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail($"{id} not found; run python Tools/assets/landmarks_portugal.py");
            return null;
        }

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Vasco da Gama Blueprint Test World");
            MapDefinition d = MapDefinition.Create(Side, Side, 16f);
            d.CentreLatitude = Lat;
            d.CentreLongitude = Lon;
            MapSession.Open(new TerrainMap(d, new FlatHeightSource(0f)), "Tagus");

            m_Package = ModPackage.Open(PackageFolder(Pack));
            var errors = new List<string>();
            AssetCatalog.Use(AssetCatalog.Build(new[] { m_Package }, errors));
            BlueprintCatalog.Current = BlueprintCatalog.Load(new[] { m_Package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [TearDown]
        public void TearDown()
        {
            BlueprintCatalog.Current = null;
            AssetCatalog.Use(null);
            m_Package.Dispose();
            MapSession.Close();
            m_World.Dispose();
        }

        static bool IsPiece(CatalogAsset a) => a.Definition.Id.StartsWith("ponte-vasco-da-gama-", StringComparison.Ordinal);

        /// <summary>What a new game on this map queues, in order.</summary>
        static List<ISimCommand> NewGame()
        {
            var queued = new List<ISimCommand>();
            Func<ISimCommand, int, bool> before = CommandQueue.Outgoing;
            CommandQueue.Outgoing = (command, issuer) =>
            {
                queued.Add(command);
                return true;
            };
            try
            {
                Assert.That(PlaceAssetsCommand.EnqueueRealWorld(), Is.EqualTo(queued.Count));
            }
            finally
            {
                CommandQueue.Outgoing = before;
            }

            return queued;
        }

        PlaceBlueprintCommand Place()
        {
            var place = new PlaceBlueprintCommand(Key, TerraformContext.ScenarioEditor); // as a new game places it, by hand only in god mode (#1688)
            place.Apply(Em, 1);
            return place;
        }

        [Test]
        public void ANewGameOnTheTagusPlacesTheBridgeAsOneAndNoPieceByItself()
        {
            List<ISimCommand> queued = NewGame();
            List<PlaceBlueprintCommand> wholes = queued.OfType<PlaceBlueprintCommand>().ToList();
            PlaceBlueprintCommand bridge = wholes.Single(w => w.Key == Key); // Lisbon's other landmarks have a blueprint too (#1656)
            Assert.That(queued.Take(wholes.Count), Is.EqualTo(wholes), "the wholes first, then what stands by itself");
            foreach (PlaceAssetsCommand alone in queued.OfType<PlaceAssetsCommand>())
            {
                Assert.That(IsPiece(AssetCatalog.Current.Find(alone.AssetId)), Is.False, alone.AssetId);
            }

            // Applied in that order, the whole map stands: the bridge once, and the rest of the package's Lisbon.
            ulong tick = 1;
            foreach (ISimCommand command in queued) command.Apply(Em, tick++);
            Assert.That(bridge.Reason, Is.Null);
            Assert.That(bridge.Placed, Is.EqualTo(8));
            Assert.That(wholes.Where(w => w.Placed == 0).Select(w => $"{w.Key}: {w.Reason}"), Is.Empty);
            Assert.That(PlacedAssets.All(Em).Count(a => IsPiece(AssetCatalog.Current.Find(a.AssetKey))), Is.EqualTo(8));
            Assert.That(PlacedBlueprints.All(Em).Count, Is.EqualTo(wholes.Count));
        }

        [Test]
        public void EveryPieceStandsWhereItStoodAndTheWholeIsRemembered()
        {
            PlaceBlueprintCommand place = Place();
            Assert.That(place.Reason, Is.Null);
            Assert.That(place.Placed, Is.EqualTo(8));

            PlacedBlueprints.Record record = PlacedBlueprints.All(Em).Single();
            Assert.That(record.Key, Is.EqualTo(Key));
            Assert.That(record.Version, Is.EqualTo("1.0.0"));
            Assert.That(record.Name, Is.EqualTo("Vasco da Gama Bridge"));
            Assert.That(record.Units.Select(u => u.Unit), Is.EqualTo(Units));

            // Position, heading and map frame, exactly as a new game placed each asset by itself before the blueprint.
            MapDefinition d = MapSession.Current.Definition;
            var alone = AssetCatalog.Current.LocatedOn(d.CentreLatitude, d.CentreLongitude, d.Width, d.Length);
            List<PlacedAsset> placed = PlacedAssets.All(Em);
            Assert.That(placed.Count, Is.EqualTo(8));
            Blueprint blueprint = BlueprintCatalog.Current.Find(Key).Blueprint;
            for (int i = 0; i < Units.Length; i++)
            {
                PlacedAsset a = placed.Single(p => p.Id == record.Units[i].AssetId);
                Assert.That(a.AssetKey, Is.EqualTo(AssetCatalog.KeyOf(blueprint.Units[i].Asset)), Units[i]);
                (CatalogAsset asset, double x, double z, double heading) = alone.Single(l => l.Asset.Key == a.AssetKey);
                Assert.That(a.Position, Is.EqualTo(PlacedAssets.Snap(new float2((float)x, (float)z))), Units[i]);
                Assert.That(a.Yaw, Is.EqualTo(PlacedAssets.SnapYaw((float)heading)), Units[i]);
                PlacementFrame frame = asset.Definition.Location.MapFrame(d.CentreLatitude, d.CentreLongitude, a.Yaw);
                Assert.That(a.Frame, Is.EqualTo(PlacedAssets.FrameOf(frame)), Units[i]);
            }
        }

        [Test]
        public void TheEightDecksAreOneRoadFromBankToBank()
        {
            Place();
            PlacedBlueprints.Record record = PlacedBlueprints.All(Em).Single();
            List<LandmarkDeckEnd> ends = RoadNetworkEditor.LandmarkDeckEnds(Em);
            Assert.That(ends.All(e => record.Holds(e.AssetId)), Is.True);

            // Two free ends, one on each bank, and seven joints where a piece's deck goes on into the next piece's.
            List<LandmarkDeckEnd> free = ends.Where(e => e.Free).ToList();
            Assert.That(free.Count, Is.EqualTo(2), "only the two ends of the whole are open for an approach");
            Assert.That(ends.Count(e => !e.Free), Is.EqualTo(7), "each of the seven joints is one node of both decks");
            Assert.That(free.Select(e => e.AssetId), Is.EquivalentTo(new[] { record.Units[0].AssetId, record.Units[7].AssetId }), "the north viaduct's and the last south viaduct's");
            Assert.That(math.distance(free[0].Position.xz, free[1].Position.xz), Is.GreaterThan(11_000f), "the bridge is more than 11 km from end to end");

            // From one bank every piece's deck is reached, walking the road node by node.
            var reached = new HashSet<int>();
            var seen = new HashSet<Entity> { free[0].Node };
            var open = new Queue<Entity>();
            open.Enqueue(free[0].Node);
            while (open.Count > 0)
            {
                Entity node = open.Dequeue();
                DynamicBuffer<NodeSegment> segments = Em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                var next = new List<Entity>();
                for (int i = 0; i < segments.Length; i++)
                {
                    Entity segment = segments[i].Segment;
                    if (Em.HasComponent<LandmarkDeck>(segment)) reached.Add(Em.GetComponentData<LandmarkDeck>(segment).AssetId);
                    RoadSegment data = Em.GetComponentData<RoadSegment>(segment);
                    next.Add(data.Start == node ? data.End : data.Start);
                }

                foreach (Entity other in next)
                {
                    if (seen.Add(other)) open.Enqueue(other);
                }
            }

            Assert.That(reached, Is.EquivalentTo(record.Units.Select(u => u.AssetId)));
            Assert.That(seen.Contains(free[1].Node), Is.True, "the other bank");
        }

        [Test]
        public void ProposedTheBridgeIsPricedAsItsFileSays()
        {
            // The dock's one entry for the bridge proposes it where it stands, for the 1,540 million euros of its file (#1665).
            Assert.That(PlaceBlueprintCommand.IsOnThisMap(Key), Is.True);
            Assert.That(PlaceBlueprintCommand.PlacesOnMap(Key).Count, Is.EqualTo(8));
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out long price), Is.Null);
            Assert.That(price, Is.EqualTo(1_540_000_000_00L));

            // It is the city's one Vasco da Gama bridge: standing, it is not proposed again.
            Assert.That(Place().Placed, Is.EqualTo(8));
            Assert.That(PlaceBlueprintCommand.WhyNotProposed(Em, Key, out _), Does.Contain("Vasco da Gama"));
        }

        [Test]
        public void TheBridgeGoesAsOneAndNotPieceByPiece()
        {
            int id = Place().BlueprintId;
            PlacedAsset main = PlacedAssets.All(Em).Single(a => a.AssetKey == AssetCatalog.KeyOf(Pack + "/ponte-vasco-da-gama-ponte-principal"));

            var one = new RemovePlacedAssetsCommand(main.Position, 50f);
            one.Apply(Em, 2);
            Assert.That(one.Removed, Is.EqualTo(0));
            Assert.That(one.Reason, Does.Contain("Vasco da Gama"));
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(8));

            var whole = new RemoveBlueprintCommand(id);
            whole.Apply(Em, 3);
            Assert.That(whole.Reason, Is.Null);
            Assert.That(whole.Removed, Is.EqualTo(8));
            Assert.That(PlacedAssets.All(Em), Is.Empty);
            Assert.That(PlacedBlueprints.All(Em), Is.Empty);
            Assert.That(RoadNetworkEditor.LandmarkDeckEnds(Em), Is.Empty, "its road goes with it");
        }
    }
}
