using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A located asset placed through the real map's projection at its place (issue #951, <see cref="PlacementFrame"/>):
    /// the frame is the projection's local linear map after the placed turn, so a model's points land where the map
    /// puts the real place under them; the identity leaves everything as it was.
    /// </summary>
    public class PlacementFrameTests
    {
        static AssetLocation At(double latitude, double longitude, double heading) =>
            new AssetLocation { Latitude = latitude, Longitude = longitude, HeadingDegrees = heading };

        [Test]
        public void TheIdentityPlacesADeckAsBefore()
        {
            var deck = new StructureDeck();
            deck.Line.Add((3.5, 10.0, -400.0));
            deck.Line.Add((-2.0, 12.0, 0.0));
            deck.Line.Add((1.0, 10.0, 380.0));
            List<(double X, double Y, double Z)> rigid = deck.Place(120.5, -40.25, 133.65, 2.0);
            List<(double X, double Y, double Z)> framed = deck.Place(120.5, -40.25, 133.65, 2.0, PlacementFrame.Identity);
            Assert.That(framed, Is.EqualTo(rigid));
            Assert.That(default(PlacementFrame).IsIdentity, Is.True);
        }

        [Test]
        public void OnTheCentresMeridianTheFrameOnlyTakesUpTheSnappedTurn()
        {
            AssetLocation l = At(38.76, -9.05, 133.657);
            float yaw = PlacementSnap.Yaw((float)l.MapHeading(38.70, -9.05));
            PlacementFrame f = l.MapFrame(38.70, -9.05, yaw);
            // A turn of under 0.005 degrees, nothing more.
            Assert.That(Math.Abs(f.Dxz), Is.LessThan(1e-4));
            Assert.That(Math.Abs(f.Dzx), Is.LessThan(1e-4));
            Assert.That(Math.Abs(f.Dxx), Is.LessThan(1e-8));
            Assert.That(Math.Abs(f.Dzz), Is.LessThan(1e-8));
            Assert.That(At(38.76, -9.05, 0).MapFrame(double.NaN, double.NaN, 0).IsIdentity, Is.True, "a map that is not geographic");
        }

        // Places on and around the Ponte Vasco da Gama, and maps centred near and far from them.
        [TestCase(38.7816, -9.0722, 118.33, 38.7000, -9.1550)]
        [TestCase(38.7559, -9.0345, 133.68, 38.7600, -9.0500)]
        [TestCase(60.17, 24.94, 45.0, 60.10, 24.70)]
        [TestCase(-33.85, 151.21, 300.0, -33.80, 151.40)]
        public void TheFrameIsTheProjectionsOwnLocalMap(double latitude, double longitude, double heading, double centreLatitude, double centreLongitude)
        {
            AssetLocation l = At(latitude, longitude, heading);
            float yaw = PlacementSnap.Yaw((float)l.MapHeading(centreLatitude, centreLongitude));
            PlacementFrame f = l.MapFrame(centreLatitude, centreLongitude, yaw);
            Assert.That(f.IsPlausible, Is.True, f.ToString());
            (double x0, double z0) = l.ToMap(centreLatitude, centreLongitude);

            // A metre to the model's right and to its front on the ground, through the projection itself.
            double h = heading * Math.PI / 180.0;
            foreach ((double gx, double gz) in new[] { (1.0, 0.0), (0.0, 1.0) })
            {
                double east = gx * Math.Cos(h) + gz * Math.Sin(h), north = -gx * Math.Sin(h) + gz * Math.Cos(h);
                const double Step = 1e-3; // a millimetre, so the projection's curvature is far below what is checked
                var moved = At(latitude + north * Step / AssetLocation.MetresPerDegree,
                    longitude + east * Step / (AssetLocation.MetresPerDegree * Math.Cos(latitude * Math.PI / 180.0)), heading);
                (double x1, double z1) = moved.ToMap(centreLatitude, centreLongitude);
                (double wx, double _, double wz) = f.ToWorld(x0, z0, yaw, 0, gx * Step, 0, gz * Step);
                Assert.That((wx - x1) / Step, Is.EqualTo(0).Within(2e-6), $"x of ({gx}, {gz})");
                Assert.That((wz - z1) / Step, Is.EqualTo(0).Within(2e-6), $"z of ({gx}, {gz})");
            }
        }

        [Test]
        public void AFrameBeyondWhatAMapGivesIsNotPlausible()
        {
            Assert.That(new PlacementFrame(0.001f, -0.002f, 0.0005f, 0f).IsPlausible, Is.True);
            Assert.That(new PlacementFrame(0.5f, 0f, 0f, 0f).IsPlausible, Is.False, "a model half as large again");
            Assert.That(new PlacementFrame(0f, float.NaN, 0f, 0f).IsPlausible, Is.False);
            Assert.That(new PlacementFrame(0f, 0f, float.PositiveInfinity, 0f).IsPlausible, Is.False);
            // Even at the edge of a map 4 km across near the poles, a real map stays well within it.
            AssetLocation l = At(78.2, 15.6, 90);
            Assert.That(l.MapFrame(78.2, 15.6 + 2_000 / (AssetLocation.MetresPerDegree * Math.Cos(78.2 * Math.PI / 180.0)), 90).IsPlausible, Is.True);
        }

        [Test]
        public void TheClearanceMovesWithTheFrame()
        {
            ClearanceSpec c = AssetDefinition.Parse("id = \"x\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = 30\ndepth_m = 1000\nheight_m = 40\n\n" +
                                                    "[clearance]\nsolids = [[0.0, 400.0, 5.0, 5.0, 40.0]]\n").Clearance;
            Assume.That(c, Is.Not.Null);
            var rigid = new List<ClearanceSolid>();
            var framed = new List<ClearanceSolid>();
            c.Place(0f, 0f, 0f, 0f, rigid, null);
            c.Place(0f, 0f, 0f, 0f, new PlacementFrame(0f, 0.001f, 0f, 0f), framed, null);
            Assert.That(framed[0].X - rigid[0].X, Is.EqualTo(0.4f).Within(1e-3f), "400 m along the front, a thousandth to the right");
            Assert.That(framed[0].Z, Is.EqualTo(rigid[0].Z).Within(1e-3f));
        }

        // The footprint through the frame (issue #951): the identity is the rigid rectangle, a frame turns and scales it a little.
        [Test]
        public void TheFootprintThroughTheIdentityIsTheRigidRectangle()
        {
            var (fx, fz, hw, hd) = PlacementFrame.Identity.Footprint(30.0, 40.0, 200.0);
            Assert.That(fx, Is.EqualTo(Math.Sin(30.0 * Math.PI / 180.0)).Within(1e-9));
            Assert.That(fz, Is.EqualTo(Math.Cos(30.0 * Math.PI / 180.0)).Within(1e-9));
            Assert.That(hw, Is.EqualTo(20.0).Within(1e-9));
            Assert.That(hd, Is.EqualTo(100.0).Within(1e-9));
        }

        [Test]
        public void TheFootprintThroughAFrameFollowsTheStretchAndTheLean()
        {
            // A stretch of 0.03 % along the model's front and a lean of 0.001 of the front to the right.
            var f = new PlacementFrame(0f, 0.001f, 0f, 0.0003f);
            var (fx, fz, hw, hd) = f.Footprint(0.0, 40.0, 2000.0);
            Assert.That(hd, Is.EqualTo(1000.0 * 1.0003).Within(1e-3));
            Assert.That(hw, Is.EqualTo(20.0).Within(1e-3));
            Assert.That(fx, Is.EqualTo(0.001).Within(1e-5), "the front leans to the right of north");
            Assert.That(Math.Sqrt(fx * fx + fz * fz), Is.EqualTo(1.0).Within(1e-9));
        }
    }
}
