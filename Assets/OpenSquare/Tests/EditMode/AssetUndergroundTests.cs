using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a placed asset keeps below ground (issue #1684, <see cref="AssetUnderground"/>): which assets take room,
    /// the box under an outline wherever it is placed and turned, and that new works are refused in it.
    /// </summary>
    public class AssetUndergroundTests
    {
        /// <summary>Catacombs 40 m by 60 m and 20 m deep, their outline 10 m off the model's middle (file x from -10 to 30).</summary>
        static AssetDefinition Catacombs(string type = "landmark", string more = "") => AssetDefinition.Parse(@"id = ""catacombs""
name = ""Catacombs""
type = """ + type + @"""
model = ""model.glb""
width_m = 40.0
depth_m = 60.0
height_m = 4.0

[underground]
basement_levels = 2
depth_m = 20.0
footprint = [[-10.0, -30.0], [30.0, -30.0], [30.0, 30.0], [-10.0, 30.0]]
" + more);

        const string Deck = @"
[deck-road]
network = ""road""
preset = ""core.trunk-road""
line = [[0.0, 8.0, -30.0], [0.0, 8.0, 30.0]]
";

        static UndergroundVolume Placed(AssetDefinition d, double yaw = 0, System.Func<double, double, double> ground = null)
        {
            Assert.That(AssetUnderground.Volume(d, 7, 100, 200, yaw, PlacementFrame.Identity, 1.0, ground ?? ((x, z) => 10.0), out UndergroundVolume v), Is.True);
            return v;
        }

        [Test]
        public void LandmarksAndBuildingsTakeRoomPropsStationsAndBridgesDoNot()
        {
            Assert.That(AssetUnderground.TakesRoom(Catacombs()), Is.True);
            Assert.That(AssetUnderground.TakesRoom(Catacombs("service")), Is.True);
            Assert.That(AssetUnderground.TakesRoom(Catacombs("prop")), Is.False, "a tree's roots stop no tunnel");
            Assert.That(AssetUnderground.TakesRoom(Catacombs("transport")), Is.False, "a station building stands over its own station below ground");
            Assert.That(AssetUnderground.TakesRoom(null), Is.False);

            AssetDefinition bridge = Catacombs(more: Deck);
            Assert.That(bridge.Decks, Is.Not.Empty);
            Assert.That(AssetUnderground.TakesRoom(bridge), Is.False, "a bridge's outline is its deck, not its piers");

            AssetDefinition shallow = Catacombs();
            shallow.UndergroundDepthMetres = 0;
            Assert.That(AssetUnderground.TakesRoom(shallow), Is.False);
            Assert.That(AssetUnderground.Volume(shallow, 1, 0, 0, 0, PlacementFrame.Identity, 1.0, null, out _), Is.False);
        }

        [Test]
        public void TheOutlineIsMirroredAsTheModelIs()
        {
            Assert.That(AssetUnderground.Rectangle(Catacombs(), out double cx, out double cz, out double hw, out double hd), Is.True);
            Assert.That(cx, Is.EqualTo(-10.0).Within(1e-9), "the file's x from -10 to 30 is the game's from -30 to 10");
            Assert.That(cz, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(hw, Is.EqualTo(20.0).Within(1e-9));
            Assert.That(hd, Is.EqualTo(30.0).Within(1e-9));
        }

        [Test]
        public void TheBoxLiesUnderTheOutlineFromTheGroundToItsDepth()
        {
            UndergroundVolume v = Placed(Catacombs());
            Assert.That(v.Kind, Is.EqualTo(UndergroundKind.Foundation));
            Assert.That(v.Owner.Id, Is.EqualTo(7));
            Assert.That(AssetUnderground.IsLandmark(v.Owner), Is.True);
            Assert.That(AssetUnderground.IsPlaced(v.Owner), Is.True);
            Assert.That(v.Top, Is.EqualTo(10f).Within(1e-3));
            Assert.That(v.Bottom, Is.EqualTo(-10f).Within(1e-3));
            Assert.That(v.HalfWidth, Is.EqualTo(20f).Within(1e-3));
            Assert.That(v.Length, Is.EqualTo(60f).Within(1e-3));
            Assert.That(v.A.X, Is.EqualTo(90f).Within(1e-3), "10 m to the model's left of where it is placed");
            Assert.That(v.A.Z, Is.EqualTo(170f).Within(1e-3));
            Assert.That(v.B.Z, Is.EqualTo(230f).Within(1e-3));

            UndergroundVolume building = Placed(Catacombs("service"));
            Assert.That(AssetUnderground.IsLandmark(building.Owner), Is.False);
            Assert.That(AssetUnderground.IsPlaced(building.Owner), Is.True);
            Assert.That(AssetUnderground.IsPlaced(new UndergroundOwner(UndergroundKind.Foundation, 7)), Is.False, "a grown building's basement");

            // A public service building's room is the same box under its own name (#1688).
            var hospital = new UndergroundOwner(UndergroundKind.Foundation, 12, AssetUnderground.ServiceDetail);
            UndergroundVolume service = building.OwnedBy(hospital);
            Assert.That(service.Owner, Is.EqualTo(hospital));
            Assert.That((service.A, service.B, service.HalfWidth, service.HalfHeight), Is.EqualTo((building.A, building.B, building.HalfWidth, building.HalfHeight)));
            Assert.That(AssetUnderground.IsService(hospital) && AssetUnderground.IsNamed(hospital), Is.True);
            Assert.That(AssetUnderground.IsPlaced(hospital) || AssetUnderground.IsLandmark(hospital) || AssetUnderground.IsBridge(hospital), Is.False);
            Assert.That(AssetUnderground.IsService(building.Owner), Is.False);
        }

        [Test]
        public void ItTurnsWithTheAsset()
        {
            UndergroundVolume v = Placed(Catacombs(), yaw: 90);
            Assert.That(v.A.Z, Is.EqualTo(210f).Within(1e-3), "its left is now north of where it is placed");
            Assert.That(v.B.Z, Is.EqualTo(210f).Within(1e-3));
            Assert.That(v.A.X, Is.EqualTo(70f).Within(1e-3));
            Assert.That(v.B.X, Is.EqualTo(130f).Within(1e-3));
            Assert.That(v.HalfWidth, Is.EqualTo(20f).Within(1e-3));
        }

        [Test]
        public void OnASlopeNothingOfItIsLeftOut()
        {
            // The ground rises 1 m in 10 towards +x: from 7 m at the box's west side to 11 m at its east side.
            UndergroundVolume v = Placed(Catacombs(), ground: (x, z) => x * 0.1);
            Assert.That(v.Top, Is.EqualTo(11f).Within(1e-3));
            Assert.That(v.Bottom, Is.EqualTo(7f - 20f).Within(1e-3));
        }

        [Test]
        public void ATunnelThroughItIsRefusedAndOneBelowItPasses()
        {
            var existing = new List<UndergroundVolume> { Placed(Catacombs()) };
            var tunnel = new UndergroundOwner(UndergroundKind.Tunnel, -1);

            UndergroundVolume[] through = { new UndergroundVolume(tunnel, new Vector3(0f, 0f, 200f), new Vector3(200f, 0f, 200f), 5f, 3.5f) };
            ClashVerdict verdict = ClashCheck.Judge(through, existing, UndergroundKind.Tunnel);
            Assert.That(verdict.Blocked, Is.True);
            Assert.That(AssetUnderground.IsLandmark(verdict.BlockedBy), Is.True);

            UndergroundVolume[] below = { new UndergroundVolume(tunnel, new Vector3(0f, -20f, 200f), new Vector3(200f, -20f, 200f), 5f, 3.5f) };
            Assert.That(ClashCheck.Judge(below, existing, UndergroundKind.Tunnel).Blocked, Is.False, "its roof 6.5 m under the catacombs' floor");

            UndergroundVolume[] beside = { new UndergroundVolume(tunnel, new Vector3(0f, 0f, 260f), new Vector3(200f, 0f, 260f), 5f, 3.5f) };
            Assert.That(ClashCheck.Judge(beside, existing, UndergroundKind.Tunnel).Blocked, Is.False);

            // A station box, a car park, a gallery and a buried line are refused there too, as under a basement.
            foreach (UndergroundKind works in new[] { UndergroundKind.Station, UndergroundKind.CarPark, UndergroundKind.Gallery, UndergroundKind.UtilityLine })
            {
                UndergroundVolume[] box = { UndergroundVolume.Box(new UndergroundOwner(works, -1), 100f, 200f, new Vector2(1f, 0f), 30f, 10f, 9f, 5f) };
                Assert.That(ClashCheck.Judge(box, existing, works).Blocked, Is.True, works.ToString());
            }
        }
    }
}
