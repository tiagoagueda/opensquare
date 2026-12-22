using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Whether a building front stands in a place: for the wires fixed to a wall or else to a pole (#1281) and a
    /// tram's swept path (#1291). Free of Unity.
    /// </summary>
    public class BuildingFrontsTests
    {
        [Test]
        public void AFrontIsFoundOnlyWhereAWallStandsInReach()
        {
            // A house 12 m wide and 8 m deep, its front 1 m beyond the street's edge at z = 5, its walls up to 10 m.
            var fronts = new BuildingFronts();
            fronts.Add(new Rect2(new float2(0f, 10f), new float2(0f, -1f), new float2(6f, 4f)), 10f);
            var out_ = new float2(0f, 1f);
            Assert.That(fronts.FrontAt(new float2(0f, 5f), out_, 1f, 3f, 7.3f, out float distance), Is.True, "a rosette");
            Assert.That(distance, Is.EqualTo(1f).Within(1e-3f), "on the wall itself, not at the street's edge");
            Assert.That(fronts.FrontAt(new float2(0f, 6.5f), out_, 1f, 3f, 7.3f, out distance), Is.True);
            Assert.That(distance, Is.EqualTo(-0.5f).Within(1e-3f), "a front standing out over the line");

            Assert.That(fronts.FrontAt(new float2(8f, 5f), out_, 1f, 3f, 7.3f, out _), Is.False, "beside the house: a pole");
            Assert.That(fronts.FrontAt(new float2(0f, 1f), out_, 1f, 3f, 7.3f, out _), Is.False, "too far back");
            Assert.That(fronts.FrontAt(new float2(0f, 5f), out_, 1f, 3f, 10.5f, out _), Is.False, "too low a wall");
            Assert.That(fronts.FrontAt(new float2(0f, 13.5f), out_, 1f, 3f, 7.3f, out _), Is.False, "the back wall seen from inside");
            Assert.That(new BuildingFronts().FrontAt(float2.zero, out_, 1f, 3f, 7.3f, out _), Is.False, "nothing built");
        }

        [Test]
        public void AWireIsFixedToAFrontInReachOrElseToAPole()
        {
            // #1281: a narrow pavement's side, the street's edge at z = 5, its rosette at 7 m.
            var edge = new float2(0f, 5f);
            var away = new float2(0f, 1f);
            BuildingFronts House(float back, float top)
            {
                var fronts = new BuildingFronts();
                fronts.Add(new Rect2(new float2(0f, 5f + back + 4f), -away, new float2(6f, 4f)), top);
                return fronts;
            }

            Assert.That(TramWireAnchors.OnWall(1.2f, true), Is.True, "no room for a pole: a front is asked for");
            Assert.That(TramWireAnchors.FrontInReach(House(0f, 12f), edge, away, 7f, out float at), Is.True, "a rosette on the house at the street's edge");
            Assert.That(at, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(TramWireAnchors.FrontInReach(House(2.5f, 12f), edge, away, 7f, out at), Is.True, "or behind a small front garden");
            Assert.That(at, Is.EqualTo(2.5f).Within(1e-3f));
            Assert.That(TramWireAnchors.FrontInReach(House(4f, 12f), edge, away, 7f, out _), Is.False, "too far back: a pole");
            Assert.That(TramWireAnchors.FrontInReach(House(0f, 6f), edge, away, 7f, out _), Is.False, "a house of two floors is too low: a pole");
            Assert.That(TramWireAnchors.FrontInReach(new BuildingFronts(), edge, away, 7f, out _), Is.False, "no building: a pole");
        }

        [Test]
        public void AFrontFollowsTheBuildingsOutline()
        {
            // An L: its left half stands back 6 m from the street.
            var fronts = new BuildingFronts();
            fronts.Add(FootprintOutline.FromRings(new[] { new[] { 0f, 0f, 8f, 0f, 8f, 12f, -8f, 12f, -8f, 6f, 0f, 6f } }, 1), 10f);
            var away = new float2(0f, 1f);
            Assert.That(fronts.FrontAt(new float2(4f, -1f), away, 1f, 3f, 7f, out float d) && math.abs(d - 1f) < 1e-3f, Is.True);
            Assert.That(fronts.FrontAt(new float2(-4f, -1f), away, 1f, 3f, 7f, out _), Is.False, "the part set back");
            Assert.That(fronts.Meets(new Rect2(new float2(-4f, 3f), away, new float2(1f, 1f))), Is.False, "the open corner of the L");
            Assert.That(fronts.Meets(new Rect2(new float2(4f, 6f), away, new float2(1f, 1f))), Is.True, "within the walls");
        }
    }
}
