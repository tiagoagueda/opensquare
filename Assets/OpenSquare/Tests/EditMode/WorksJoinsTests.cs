using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Which stretches of a standing wall or canal other works may not touch (issue #1808, <see cref="WorksJoins"/>).</summary>
    public class WorksJoinsTests
    {
        static readonly float[] Xs = { 0f, 100f }, Zs = { 0f, 0f };

        static List<(float[] xs, float[] zs)> Apart(float x0, float z0, float x1, float z1, float reach = 10f) =>
            WorksJoins.Apart(Xs, Zs, 0.5f, new[] { x0, x1 }, new[] { z0, z1 }, reach);

        [Test]
        public void OneThatOnlyCrossesOrRunsBesideTouchesAllOfIt()
        {
            foreach ((float x0, float z0, float x1, float z1) in new[] { (50f, -50f, 50f, 50f), (-20f, 8f, 120f, 8f) })
            {
                (float[] xs, float[] zs) = Apart(x0, z0, x1, z1).Single();
                Assert.That(xs, Is.EqualTo(Xs));
                Assert.That(zs, Is.EqualTo(Zs));
            }

            Assert.That(WorksJoins.Apart(Xs, Zs, 0.5f, null, null, 10f), Has.Count.EqualTo(1));
        }

        [Test]
        public void AnEndThatMeetsItSharesTheGroundThereAndNoFurther()
        {
            List<(float[] xs, float[] zs)> apart = Apart(50f, 60f, 50f, 1f);
            Assert.That(apart, Has.Count.EqualTo(2));
            Assert.That(apart[0].xs.First(), Is.EqualTo(0f));
            Assert.That(apart[0].xs.Last(), Is.InRange(37f, 40f));
            Assert.That(apart[1].xs.First(), Is.InRange(60f, 63f));
            Assert.That(apart[1].xs.Last(), Is.EqualTo(100f));

            Assert.That(Apart(100f, 2f, 160f, 2f).Single().xs.Last(), Is.InRange(87f, 90f), "end to end");
            Assert.That(Apart(50f, 60f, 50f, 6f), Has.Count.EqualTo(1), "too far off to join");
        }

        [Test]
        public void ANewOneOverItsEndJoinsItToo()
        {
            Assert.That(Apart(100f, -50f, 100f, 50f).Single().xs.Last(), Is.InRange(87f, 90f));
        }
    }
}
