using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Tests
{
    /// <summary>The vacuum tube's pylons, pump stations, exits and the track tool's height for it (#1179).</summary>
    public class TubeLinePartsTests
    {
        [Test]
        public void PylonsOnALongStretchStand25To30MetresApart()
        {
            for (float length = 140f; length <= 3000f; length += 37f)
            {
                List<float> pylons = TubeLineParts.Pylons(length);
                for (int i = 1; i < pylons.Count; i++)
                {
                    float gap = pylons[i] - pylons[i - 1];
                    Assert.That(gap, Is.InRange(25f, 30f), $"{length} m");
                }

                Assert.That(pylons[0], Is.EqualTo((pylons[1] - pylons[0]) * 0.5f).Within(1e-3f), "half a step in from the start");
                Assert.That(length - pylons[pylons.Count - 1], Is.EqualTo(pylons[0]).Within(1e-3f), "and from the end");
            }
        }

        [Test]
        public void WhereTwoStretchesMeetTheirPylonsKeepTheirSpacing()
        {
            List<float> a = TubeLineParts.Pylons(310f), b = TubeLineParts.Pylons(190f);
            float across = 310f - a[a.Count - 1] + b[0];
            Assert.That(across, Is.InRange(25f, 30f), "the last of one and the first of the next");
        }

        [Test]
        public void PylonsAlongACurveStand25To30MetresApart()
        {
            // A 600 m stretch of a 1.5 km curve (the tightest the rules allow), sampled every 2 m.
            const float radius = 1500f, length = 600f;
            var path = new List<Vector3>();
            for (float s = 0f; s <= length + 1e-3f; s += 2f)
            {
                double angle = s / radius;
                path.Add(new Vector3((float)(radius * Math.Sin(angle)), 0f, (float)(radius * (1 - Math.Cos(angle)))));
            }

            float along = 0f;
            for (int k = 1; k < path.Count; k++) along += Vector3.Distance(path[k], path[k - 1]);
            List<float> pylons = TubeLineParts.Pylons(along);
            Assert.That(pylons.Count, Is.GreaterThan(15));
            for (int i = 1; i < pylons.Count; i++)
            {
                float chord = Vector3.Distance(At(path, pylons[i]), At(path, pylons[i - 1]));
                Assert.That(chord, Is.InRange(25f, 30f));
            }
        }

        [Test]
        public void OnBridgeSpansPylonsStandWhereTheDesignerLeftRoomForPiers()
        {
            var spans = new List<BridgeSpan>
            {
                new BridgeSpan(0f, 28f, BridgeType.Viaduct),
                new BridgeSpan(28f, 56f, BridgeType.Viaduct),
                new BridgeSpan(56f, 140f, BridgeType.Girder),   // over a wide road: the girder's own piers stand at its ends
                new BridgeSpan(140f, 168f, BridgeType.Viaduct),
            };
            Assert.That(TubeLineParts.SpanPylons(spans), Is.EqualTo(new[] { 0f, 28f, 168f }));
        }

        [Test]
        public void OnTiltedGroundPylonsGrowWhileTheTubeKeepsItsGrade()
        {
            // The tube climbs 1 % from 20 m; the ground falls from 12 m to 2 m over 300 m.
            float previous = float.NegativeInfinity;
            foreach (float d in TubeLineParts.Pylons(300f))
            {
                float formation = 20f + 0.01f * d, ground = 12f - 10f * d / 300f;
                TubePylon pylon = TubeLineParts.Pylon(formation, ground);
                Assert.That(pylon.Stands, Is.True);
                Assert.That(pylon.Top, Is.EqualTo(formation - TubeLineParts.CrossHeadDepth).Within(1e-4f), "the cross-head is under the tube");
                Assert.That(pylon.Bottom, Is.EqualTo(ground - TubeLineParts.Footing).Within(1e-4f), "the foot is on its own ground");
                Assert.That(pylon.Height, Is.GreaterThan(previous), "taller as the ground falls away");
                previous = pylon.Height;
            }
        }

        [Test]
        public void NearTheGroundTheTubeLiesOnAPlinthAndBelowItOnNothing()
        {
            Assert.That(TubeLineParts.BedAt(17f, 10f), Is.EqualTo(TubeBed.Pylon), "7 m up");
            Assert.That(TubeLineParts.BedAt(10.3f, 10f), Is.EqualTo(TubeBed.Plinth), "on the ground");
            Assert.That(TubeLineParts.BedAt(9.8f, 10f), Is.EqualTo(TubeBed.Plinth), "in a shallow cutting");
            Assert.That(TubeLineParts.BedAt(-5f, 10f), Is.EqualTo(TubeBed.Below), "in a tunnel");
            Assert.That(TubeLineParts.Pylon(10.8f, 10f).Stands, Is.False, "no room for a column");
        }

        [Test]
        public void PumpsAndExitsStandAtTheirIntervalsAlongAStraightLine()
        {
            List<TubePart> parts = TubeLineParts.Parts(Line(new Vector3(100f, 0f, 30f), new Vector3(12_100f, 0f, 30f)));
            List<float> pumps = Of(parts, TubePartKind.PumpStation), exits = Of(parts, TubePartKind.EmergencyExit);
            Assert.That(pumps.Count, Is.EqualTo(3), "every 4 km over 12 km");
            Assert.That(exits.Count, Is.EqualTo(12), "every km");
            for (int i = 1; i < pumps.Count; i++) Assert.That(pumps[i] - pumps[i - 1], Is.EqualTo(4000f).Within(0.05f));
            for (int i = 1; i < exits.Count; i++) Assert.That(exits[i] - exits[i - 1], Is.EqualTo(1000f).Within(0.05f));
            foreach (float p in pumps)
            {
                foreach (float e in exits) Assert.That(Math.Abs(p - e), Is.GreaterThanOrEqualTo(499f), "a pump and an exit never side by side");
            }
        }

        [Test]
        public void ADiagonalLineHasThemAtMostFortyPerCentFurtherApart()
        {
            List<TubePart> parts = TubeLineParts.Parts(Line(new Vector3(0f, 0f, 0f), new Vector3(8000f, 0f, 6000f)));
            List<float> exits = Of(parts, TubePartKind.EmergencyExit);
            for (int i = 1; i < exits.Count; i++) Assert.That(exits[i] - exits[i - 1], Is.InRange(1000f, 1415f));
        }

        [Test]
        public void NothingStandsNearAStretchsEndsWhereItsJunctionsAndStationsAre()
        {
            // 500 m from x = 480: the exits' line at x = 500 is 20 m in, too near the junction.
            List<TubePart> parts = TubeLineParts.Parts(Line(new Vector3(480f, 0f, 0f), new Vector3(980f, 0f, 0f)));
            Assert.That(parts, Is.Empty);
            parts = TubeLineParts.Parts(Line(new Vector3(400f, 0f, 0f), new Vector3(900f, 0f, 0f)));
            Assert.That(parts.Count, Is.EqualTo(1));
            Assert.That(parts[0].Along, Is.EqualTo(100f).Within(0.01f));
        }

        [Test]
        public void SplitIntoStretchesTheLineKeepsTheSameParts()
        {
            Vector3 a = new Vector3(37f, 0f, 11f), b = new Vector3(9_037f, 0f, 2_011f);
            List<TubePart> whole = TubeLineParts.Parts(Line(a, b), clearOfEnds: 0f);
            int pieces = 0;
            const int count = 13;   // stretch ends that fall on no part's line
            for (int i = 0; i < count; i++)
            {
                pieces += TubeLineParts.Parts(Line(Vector3.Lerp(a, b, i / (float)count), Vector3.Lerp(a, b, (i + 1) / (float)count)), clearOfEnds: 0f).Count;
            }

            Assert.That(pieces, Is.EqualTo(whole.Count), "none lost or doubled where stretches meet");
        }

        [Test]
        public void TakingUpTheTubeStartsItSevenMetresUpAndLeavingItGivesTheHeightBack()
        {
            var before = (RoadVerticalMode.FollowTerrain, 0f);
            (RoadVerticalMode mode, float elevation) = TubeLineParts.ToolOnPick(false, true, RoadVerticalMode.FollowTerrain, 0f, before);
            Assert.That(mode, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated));
            Assert.That(elevation, Is.EqualTo(7f));
            Assert.That(TubeLineParts.ToolOnPick(false, true, RoadVerticalMode.ConstantSlopeTunnel, -20f, before),
                Is.EqualTo((RoadVerticalMode.ConstantSlopeTunnel, -20f)), "in tunnel mode the first tube drawn is a tunnel, as deep as was set (#1763)");
            Assert.That(TubeLineParts.ToolOnPick(true, true, RoadVerticalMode.ConstantSlopeGraded, 0f, before),
                Is.EqualTo((RoadVerticalMode.ConstantSlopeGraded, 0f)), "the player lowered it: a change of tube keeps that");
            Assert.That(TubeLineParts.ToolOnPick(true, false, RoadVerticalMode.ConstantSlopeElevated, 7f, before), Is.EqualTo(before), "other track: as before");
            Assert.That(TubeLineParts.ToolOnPick(false, false, RoadVerticalMode.ConstantSlopeGraded, 3f, before),
                Is.EqualTo((RoadVerticalMode.ConstantSlopeGraded, 3f)), "no tube: nothing changes");
        }

        static List<Vector3> Line(Vector3 a, Vector3 b)
        {
            var path = new List<Vector3>();
            int steps = Math.Max(2, (int)(Vector3.Distance(a, b) / 3f));
            for (int k = 0; k <= steps; k++) path.Add(Vector3.Lerp(a, b, k / (float)steps));
            return path;
        }

        static List<float> Of(List<TubePart> parts, TubePartKind kind) => parts.FindAll(p => p.Kind == kind).ConvertAll(p => p.Along);

        static Vector3 At(List<Vector3> path, float along)
        {
            for (int k = 1; k < path.Count; k++)
            {
                float run = Vector3.Distance(path[k], path[k - 1]);
                if (along <= run) return Vector3.Lerp(path[k - 1], path[k], along / run);
                along -= run;
            }

            return path[path.Count - 1];
        }
    }
}
