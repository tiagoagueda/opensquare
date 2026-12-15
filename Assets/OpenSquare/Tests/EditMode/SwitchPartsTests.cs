using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>Where a switch's blades, frog, check rails and point machine are drawn, without Unity (#1147).</summary>
    public class SwitchPartsTests
    {
        /// <summary>A straight road north from the origin and a diverging road leaving it to the east on a curve of <paramref name="radius"/>.</summary>
        static (List<Vector3> straight, List<Vector3> diverging) Roads(float radius, float length)
        {
            var straight = new List<Vector3>();
            var diverging = new List<Vector3>();
            for (float d = 0f; d <= length + 1e-3f; d += 1f)
            {
                straight.Add(new Vector3(0f, 0f, d));
                // Offset x = d² / 2R, as a switch's curve leaves the straight road.
                diverging.Add(new Vector3(d * d / (2f * radius), 0f, d));
            }

            return (straight, diverging);
        }

        [Test]
        public void ASwitchHasItsBladesFrogCheckRailsAndPointMachineWhereItsSizeSays()
        {
            byte size = 4; // 1:9, 190 m
            SwitchLayout layout = RailSwitches.Layout(size, RailRules.StandardGaugeMm);
            (List<Vector3> straight, List<Vector3> diverging) = Roads(RailSwitches.Of(size).Value.Radius, 40f);
            List<SwitchPart> parts = SwitchParts.Of(size, RailRules.StandardGaugeMm, straight, diverging);

            List<SwitchPart> blades = parts.Where(p => p.Kind == SwitchPartKind.Blade).ToList();
            Assert.That(blades, Is.Not.Empty);
            Assert.That(blades.Max(p => p.Centre.Z), Is.LessThan(layout.BladeHeel), "blades end at their heel");
            Assert.That(blades.Any(p => p.Centre.X > 0f) && blades.Any(p => p.Centre.X < 0f), Is.True, "one against each stock rail");

            SwitchPart frog = parts.Single(p => p.Kind == SwitchPartKind.Frog);
            Assert.That(frog.Centre.Z, Is.EqualTo(layout.FrogNose).Within(1f), "the frog at its nose");
            Assert.That(frog.Centre.X, Is.GreaterThan(0f), "on the diverging side, where the inner rails cross");

            List<SwitchPart> checks = parts.Where(p => p.Kind == SwitchPartKind.CheckRail).ToList();
            Assert.That(checks.Any(p => p.Centre.X < 0f), Is.True, "inside the straight road's outer rail");
            Assert.That(checks.All(p => p.Centre.Z > layout.CheckRailFrom - 1f && p.Centre.Z < layout.CheckRailTo + 1f), Is.True, "opposite the frog");

            Assert.That(parts.Count(p => p.Kind == SwitchPartKind.PointMachine), Is.EqualTo(1));
        }

        [Test]
        public void ALongerSwitchPutsItsFrogFurtherOn()
        {
            float previous = 0f;
            foreach (byte size in new byte[] { 4, 5, 6, 7 })
            {
                (List<Vector3> straight, List<Vector3> diverging) = Roads(RailSwitches.Of(size).Value.Radius, RailSwitches.Of(size).Value.Length + 5f);
                SwitchPart frog = SwitchParts.Of(size, RailRules.StandardGaugeMm, straight, diverging).Single(p => p.Kind == SwitchPartKind.Frog);
                Assert.That(frog.Centre.Z, Is.GreaterThan(previous), RailSwitches.Of(size).Value.Name);
                previous = frog.Centre.Z;
            }
        }

        [Test]
        public void NoSwitchOrRoadsThatNeverPartDrawNothing()
        {
            (List<Vector3> straight, _) = Roads(190f, 30f);
            Assert.That(SwitchParts.Of(0, RailRules.StandardGaugeMm, straight, straight), Is.Empty);
            Assert.That(SwitchParts.Of(4, RailRules.StandardGaugeMm, straight, straight), Is.Empty);
        }
    }
}
