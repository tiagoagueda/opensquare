using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>What the earth moved by works on a tunnel's mouth does to what is near it (#1763): a road level at 0 along x, into a hillside that rises east from x = 0.</summary>
    public class MouthEarthTests
    {
        const float Cover = 7f, Half = 5f;

        /// <summary>One in one, up to 60 m.</summary>
        static float Hill(float x, float z) => Math.Max(0f, Math.Min(60f, x));

        /// <summary>The hill with cuttings at level 0 up to the depth <see cref="Cover"/>, along the lines z = each of <paramref name="axes"/>, their slopes 1:1.5.</summary>
        static Func<float, float, float> Cut(params float[] axes) => (x, z) =>
        {
            float ground = Hill(x, z);
            foreach (float axis in axes)
            {
                if (x <= Cover) ground = Math.Min(ground, Math.Max(0f, Math.Abs(z - axis) - Half) / 1.5f);
            }

            return ground;
        };

        /// <summary>The mouth goes from x = 7 out to the hill's foot at x = 1.</summary>
        static MouthEarth Fill(Func<float, float, float> now, float reach = Cover - 1f) =>
            MouthEarth.Filled(now, Hill, new MouthFill(new Vector2(Cover, 0f), new Vector2(-1f, 0f), Half, Cover, Cover - 1f, reach));

        /// <summary>The ground dug down to level 0 along the first metres of the tunnel, with slopes.</summary>
        static MouthEarth Dig() => new MouthEarth(Hill, (x, z, ground) => x > Cover ? ground : Math.Min(ground, Math.Max(0f, Math.Abs(z) - Half) / 1.5f), new Vector4(-60f, -60f, 60f, 60f));

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        [Test]
        public void TheEarthPutBackBuriesTheOtherCarriagewaysCutting()
        {
            MouthEarth earth = Fill(Cut(0f, 13f));
            Assert.That(earth.HarmTo(V(1f, 0f, 13f), V(7f, 0f, 13f), 4f), Is.EqualTo(EarthHarm.Buried), "13 m beside it, in a cutting of its own");
            Assert.That(earth.HarmTo(V(1f, 0f, 40f), V(7f, 0f, 40f), 4f), Is.EqualTo(EarthHarm.None), "out of its reach");
            Assert.That(earth.HarmTo(V(4f, 12f, -20f), V(4f, 12f, 20f), 4f), Is.EqualTo(EarthHarm.None), "on a viaduct over it");
            Assert.That(Fill(Hill).HarmTo(V(4f, 4f, -20f), V(4f, 4f, 20f), 4f), Is.EqualTo(EarthHarm.None), "nothing rises where nothing was cut");
        }

        [Test]
        public void TheCuttingTakesTheGroundFromUnderARoadBesideIt()
        {
            MouthEarth earth = Dig();
            Assert.That(earth.HarmTo(V(6f, 6f, 10f), V(6f, 6f, 30f), 4f), Is.EqualTo(EarthHarm.Undermined), "on the hillside, up to its edge");
            Assert.That(earth.HarmTo(V(6f, 6f, 25f), V(6f, 6f, 45f), 4f), Is.EqualTo(EarthHarm.None), "beyond the slope's top");
            Assert.That(earth.HarmTo(V(6f, 16f, -20f), V(6f, 16f, 20f), 4f), Is.EqualTo(EarthHarm.None), "high over it");
            Assert.That(earth.HarmTo(V(-20f, 0f, 0f), V(0f, 0f, 0f), 4f), Is.EqualTo(EarthHarm.None), "the road that goes on into it");
        }

        [Test]
        public void WhatIsBuiltOnGroundThatMovesIsFound([Values(true, false)] bool filled)
        {
            MouthEarth earth = filled ? Fill(Cut(0f)) : Dig();
            Vector2 north = Vector2.UnitY;
            Assert.That(earth.MovesUnder(new Vector2(6f, 11f), north, 4f, 5f), Is.True, "a house on the slope");
            Assert.That(earth.MovesUnder(new Vector2(6f, 30f), north, 4f, 10f), Is.False, "one further off");
            Assert.That(earth.MovesUnder(new Vector2(40f, 0f), north, 4f, 5f), Is.False, "one over the tunnel");
            // Only a corner of a large one, turned.
            Assert.That(earth.MovesUnder(new Vector2(6f, 27f), Vector2.Normalize(new Vector2(1f, 1f)), 14f, 14f), Is.True);
        }

        [Test]
        public void PipesGoUpWithTheGroundPutBackOverThem()
        {
            Func<float, float, float> cut = Cut(0f);
            MouthEarth earth = Fill(cut);
            var main = UndergroundVolume.Line(new UndergroundOwner(UndergroundKind.UtilityLine, 5), V(3f, cut(3f, 0f) - 1.5f, -4f), V(3f, cut(3f, 0f) - 1.5f, 4f), 0.5f);
            var gallery = new UndergroundVolume(new UndergroundOwner(UndergroundKind.Gallery, 6), V(4f, -8f, -20f), V(4f, -8f, 20f), 1.5f, 1.5f);
            List<UndergroundVolume> after = earth.Settled(new[] { main, gallery });
            Assert.That(after[0].A.Y, Is.EqualTo(3f - 1.5f).Within(0.01f), "under the hillside");
            Assert.That(after[1].A.Y, Is.EqualTo(-8f));

            // In the box built there, where it was under the open road before: it is moved, as a new tunnel would have it.
            var box = new[] { new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, -1), V(1f, 2.8f, 0f), V(7f, 2.8f, 0f), 6f, 3.2f) };
            ClashVerdict verdict = ClashCheck.Judge(box, after, UndergroundKind.Tunnel);
            Assert.That(verdict.Blocked, Is.False);
            Assert.That(verdict.RelocateCents, Is.GreaterThan(0));
        }

        [Test]
        public void ACuttingMayNotLayAnythingBare()
        {
            MouthEarth earth = Dig();
            var owner = new UndergroundOwner(UndergroundKind.Tunnel, 9);
            Assert.That(earth.LaysBare(new UndergroundVolume(owner, V(6f, 0f, 9f), V(6f, 0f, 40f), 3f, 2f), 2f), Is.True, "a metro under the slope");
            Assert.That(earth.LaysBare(new UndergroundVolume(owner, V(6f, -20f, -40f), V(6f, -20f, 40f), 3f, 2f), 2f), Is.False, "one deep below");
            Assert.That(earth.LaysBare(new UndergroundVolume(owner, V(40f, 30f, -40f), V(40f, 30f, 40f), 3f, 2f), 2f), Is.False, "one where nothing is dug");
            Assert.That(Fill(Cut(0f)).LaysBare(new UndergroundVolume(owner, V(4f, -4f, -40f), V(4f, -4f, 40f), 3f, 2f), 2f), Is.False, "earth put back lays nothing bare");
        }

        [Test]
        public void TheFillEndsBeforeTheNewMouthOfALineThatBends()
        {
            // 40 m along a bend the new mouth is only 25 m straight out: the way on from there stays open.
            var fill = new MouthFill(Vector2.Zero, Vector2.UnitX, Half, Cover, 40f, 25f);
            Assert.That(fill.Holds(24f, 3f), Is.True);
            Assert.That(fill.Holds(26f, 15f), Is.False);
            Assert.That(fill.Holds(-3f, 0f), Is.True, "and begins behind the old one");
            Assert.That(fill.Holds(-5f, fill.Side + 10f), Is.True, "as far as the cutting's end reached");
            Assert.That(fill.Holds(-MouthFill.End - 1f, 0f), Is.False);
            Assert.That(fill.Holds(10f, fill.Side + 0.1f), Is.False);
            Vector4 b = fill.Bounds();
            Assert.That((b.X, b.Z), Is.EqualTo((-MouthFill.End, 24.5f)));
            Assert.That((b.Y, b.W), Is.EqualTo((-Half - MouthFill.End, Half + MouthFill.End)));
        }
    }
}
