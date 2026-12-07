using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>Where a prop or a tree may stand (issue #841): not on a carriageway, a junction, a building or a facility. Unity-free.</summary>
    public class PropSpaceTests
    {
        // A street along x, 7 m of carriageway (3.5 m each way), with pavements beyond it.
        static PropObstacles Street()
        {
            var o = new PropObstacles();
            o.AddStrip(new float[] { -100f, 0f, 100f, 0f }, -3.5f, 3.5f, PropBlock.Road);
            return o;
        }

        static AssetDefinition Tree(double footing = 0) => new AssetDefinition
        {
            Type = BuildingType.Prop, WidthMetres = 10, DepthMetres = 9, HeightMetres = 15,
            UndergroundFootprint = footing > 0
                ? new System.Collections.Generic.List<(double, double)> { (-footing, -footing), (footing, footing) }
                : new System.Collections.Generic.List<(double, double)>(),
        };

        static AssetDefinition Bench() => new AssetDefinition { Type = BuildingType.Prop, WidthMetres = 1.8, DepthMetres = 0.6, HeightMetres = 0.9 };

        [Test]
        public void ATreeStandsOnThePavementButNotOnTheCarriageway()
        {
            PropObstacles street = Street();
            (float across, float along) = PropObstacles.Foot(Tree());
            Assert.That(street.Blocking(10f, 0f, 0f, across, along), Is.EqualTo(PropBlock.Road), "on the middle of the road");
            Assert.That(street.Blocking(10f, 3.2f, 0f, across, along), Is.EqualTo(PropBlock.Road), "its trunk on the edge of the carriageway");
            Assert.That(street.Blocking(10f, 4.5f, 0f, across, along), Is.EqualTo(PropBlock.None), "on the pavement");
            Assert.That(street.Blocking(10f, -4.5f, 0f, across, along), Is.EqualTo(PropBlock.None), "on the pavement across the street");
            Assert.That(street.Blocking(150f, 0f, 0f, across, along), Is.EqualTo(PropBlock.None), "past the end of the road");
        }

        [Test]
        public void ARowAcrossARoadSkipsTheCarriagewayAndKeepsBothSides()
        {
            PropObstacles street = Street();
            (float across, float along) = PropObstacles.Foot(Tree());
            var kept = new System.Collections.Generic.List<float>();
            for (float z = -20f; z <= 20.001f; z += 2f)
            {
                if (street.Blocking(0f, z, 0f, across, along) == PropBlock.None) kept.Add(z);
            }

            Assert.That(kept, Has.No.Member(0f));
            Assert.That(kept, Has.No.Member(2f));
            Assert.That(kept, Has.No.Member(-2f));
            Assert.That(kept, Has.Member(-4f), "the first point past the carriageway");
            Assert.That(kept, Has.Member(4f));
            Assert.That(kept, Has.Member(-20f));
            Assert.That(kept, Has.Member(20f));
            Assert.That(kept.Count, Is.EqualTo(21 - 3), "only the three on the carriageway are left out");
        }

        [Test]
        public void ATrunkIsSmallerThanTheCrown()
        {
            (float across, float along) = PropObstacles.Foot(Tree());
            Assert.That(across, Is.LessThan(1f));
            Assert.That(along, Is.LessThan(1f));
            (float footAcross, _) = PropObstacles.Foot(Tree(footing: 1.5));
            Assert.That(footAcross, Is.EqualTo(0.6f).Within(1e-4f), "a wide footing is capped at a trunk");
            (float benchAcross, float benchAlong) = PropObstacles.Foot(Bench());
            Assert.That(benchAcross, Is.EqualTo(0.9f).Within(1e-4f), "a low prop stands on its whole size");
            Assert.That(benchAlong, Is.EqualTo(0.3f).Within(1e-4f));
        }

        [Test]
        public void ABenchAlongTheKerbFitsAndAcrossItDoesNot()
        {
            PropObstacles street = Street();
            (float across, float along) = PropObstacles.Foot(Bench());
            // Facing north (yaw 0) its long side runs along x, beside the kerb: 3.9 m from the street's middle at its nearest.
            Assert.That(street.Blocking(0f, 4.2f, 0f, across, along), Is.EqualTo(PropBlock.None));
            // Turned a quarter, its long side reaches 0.9 m towards the street: 4.2 - 0.9 = 3.3 m, onto the carriageway.
            Assert.That(street.Blocking(0f, 4.2f, 90f, across, along), Is.EqualTo(PropBlock.Road));
        }

        [Test]
        public void ABendedRoadBlocksAlongItsWholeLength()
        {
            var o = new PropObstacles();
            o.AddStrip(new float[] { 0f, 0f, 20f, 0f, 20f, 20f }, -3f, 3f, PropBlock.Road);
            Assert.That(o.Blocking(10f, 0f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.Road));
            Assert.That(o.Blocking(20f, 10f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.Road));
            Assert.That(o.Blocking(10f, 10f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.None), "inside the bend, clear of both arms");
        }

        [Test]
        public void JunctionsBuildingsAndFacilitiesBlockToo()
        {
            var o = new PropObstacles();
            o.AddPolygon(new float[] { -8f, -8f, 8f, -8f, 8f, 8f, -8f, 8f }, PropBlock.Junction);
            o.AddRect(50f, 0f, 0f, 5f, 5f, PropBlock.Building);
            o.AddRect(0f, 50f, 45f, 3f, 3f, PropBlock.Facility);
            Assert.That(o.Blocking(6f, 6f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.Junction));
            Assert.That(o.Blocking(53f, 3f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.Building));
            Assert.That(o.Blocking(0f, 50f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.Facility));
            Assert.That(o.Blocking(0f, 60f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.None));
            Assert.That(o.Blocking(55.5f, 0f, 0f, 0.3f, 0.3f), Is.EqualTo(PropBlock.None), "beside the building, not touching it");
        }
    }
}
