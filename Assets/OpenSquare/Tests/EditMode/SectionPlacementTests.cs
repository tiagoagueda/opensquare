using System;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Articulated vehicles bend and tilt section by section (#1330, #1331).</summary>
    public class SectionPlacementTests
    {
        /// <summary>The joints may gape this much at most, metres.</summary>
        const float JointGap = 0.05f;

        static readonly VehicleSections FiveSections = new VehicleSections(new[] { 10.0, 3.0, -3.0, -10.0 },
            new[] { new[] { 12.8 }, new double[0], new[] { 0.0 }, new double[0], new[] { -12.8 } });

        static readonly VehicleSections Jacobs = new VehicleSections(new[] { 0.0 }, new[] { new[] { 11.0, 0.0 }, new[] { 0.0, -11.0 } });
        static readonly VehicleSections OnePiece = new VehicleSections(new double[0], new[] { new[] { 3.0, -3.0 } });
        static readonly VehicleSections Bus = new VehicleSections(new[] { -1.0 }, new[] { new[] { 6.3, 0.4 }, new[] { -6.8 } });
        static readonly VehicleSections LongBus = new VehicleSections(new[] { 3.5, -5.0 }, new[] { new[] { 9.5, 5.0 }, new[] { -3.5 }, new[] { -10.0 } });
        static readonly VehicleSections Lorry = new VehicleSections(new[] { 4.2 }, new[] { new[] { 6.9, 3.2 }, new[] { -3.0, -4.3, -5.6 } });

        static object[] Every() => new object[]
        {
            new object[] { FiveSections, false, 16f }, new object[] { Jacobs, false, 14f }, new object[] { OnePiece, false, 5f },
            new object[] { Bus, true, 9f }, new object[] { LongBus, true, 12f }, new object[] { Lorry, true, 8.2f },
        };

        /// <summary>A way by its distance: straight north (+z) up to 0, round to the right on an 18 m radius by 90 degrees, then straight east.</summary>
        static float3 Corner(float s)
        {
            const float r = 18f;
            float quarter = r * math.PI / 2f;
            if (s <= 0f) return new float3(0f, 0f, s);
            if (s >= quarter) return new float3(r + s - quarter, 0f, r);
            return new float3(r - r * math.cos(s / r), 0f, r * math.sin(s / r));
        }

        /// <summary>A crest: a rounded top between 10 % up and 10 % down, over <paramref name="sign"/> 1; a dip for -1.</summary>
        static float3 Hill(float s, float sign)
        {
            const float half = 15f, grade = 0.1f;
            float y = math.abs(s) > half ? -grade * (math.abs(s) - half / 2f) : -grade * s * s / (2f * half);
            return new float3(0f, sign * y, s);
        }

        static SectionPose[] Place(VehicleSections v, bool road, float front, Func<float, float3> way, float at, float from = -1000f)
        {
            var path = new VehiclePath();
            float need = SectionPlacement.PathLength(v, road, front * 2f);
            for (float back = 0f; back <= need; back += VehiclePath.Spacing) path.Add(way(math.max(from, at - back)));
            var poses = new SectionPose[v.Count];
            SectionPlacement.Place(v, road, path, front, poses);
            return poses;
        }

        static void JointsMeet(VehicleSections v, SectionPose[] p, string where)
        {
            for (int j = 0; j < v.Joints.Length; j++)
            {
                float gap = math.distance(p[j].PointAt((float)v.Joints[j]), p[j + 1].PointAt((float)v.Joints[j]));
                Assert.That(gap, Is.LessThan(JointGap), $"joint {j + 1} {where}");
            }

            foreach (SectionPose pose in p) Assert.That(math.length(pose.Forward), Is.EqualTo(1f).Within(1e-3f), where);
        }

        static float OffTheWay(float3 p, Func<float, float3> way, float near)
        {
            float best = float.MaxValue;
            for (float s = near - 30f; s <= near + 30f; s += 0.02f) best = math.min(best, math.distance(p, way(s)));
            return best;
        }

        [TestCaseSource(nameof(Every))]
        public void JointsStayClosedRoundACornerOverACrestAndInADip(VehicleSections v, bool road, float front)
        {
            for (float at = -5f; at < 75f; at += 0.5f)
            {
                JointsMeet(v, Place(v, road, front, Corner, at), $"in the corner at {at}");
                JointsMeet(v, Place(v, road, front, s => Hill(s, 1f), at - 20f), $"on the crest at {at}");
                JointsMeet(v, Place(v, road, front, s => Hill(s, -1f), at - 20f), $"in the dip at {at}");
            }
        }

        [TestCaseSource(nameof(Every))]
        public void StraightOnItIsTheRigidModel(VehicleSections v, bool road, float front)
        {
            foreach (SectionPose p in Place(v, road, front, s => new float3(0f, 5f, s), 100f))
            {
                Assert.That(math.distance(p.Origin, new float3(0f, 5f, 100f - front)), Is.LessThan(0.002f));
                Assert.That(p.Yaw, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(p.Pitch, Is.EqualTo(0f).Within(1e-4f));
            }
        }

        [TestCaseSource(nameof(Every))]
        public void OnASteadySlopeEverySectionHasTheSlope(VehicleSections v, bool road, float front)
        {
            foreach (float grade in new[] { 0.09f, -0.09f })
            {
                foreach (SectionPose p in Place(v, road, front, s => new float3(0f, grade * s, s), 100f))
                {
                    Assert.That(p.Pitch, Is.EqualTo(math.atan(grade)).Within(1e-3f));
                    Assert.That(p.Origin.y - grade * p.Origin.z, Is.EqualTo(0f).Within(0.01f));
                }
            }
        }

        [TestCaseSource(nameof(Every))]
        public void ItMovesWithoutJumps(VehicleSections v, bool road, float front)
        {
            SectionPose[] last = null;
            for (float at = -10f; at < 80f; at += 0.1f)
            {
                SectionPose[] now = Place(v, road, front, Corner, at);
                for (int s = 0; last != null && s < now.Length; s++)
                {
                    foreach (float z in new[] { front, -front })
                    {
                        Assert.That(math.distance(now[s].PointAt(z), last[s].PointAt(z)), Is.LessThan(0.35f), $"section {s + 1} at {at}");
                    }
                }

                last = now;
            }
        }

        [Test]
        public void EveryBogieOfATramIsOnTheTrack()
        {
            foreach ((VehicleSections v, float front) in new[] { (FiveSections, 16f), (Jacobs, 14f), (OnePiece, 5f) })
            {
                for (float at = 0f; at < 70f; at += 3f)
                {
                    foreach (Func<float, float3> way in new Func<float, float3>[] { Corner, s => Hill(s - 25f, 1f), s => Hill(s - 25f, -1f) })
                    {
                        SectionPose[] p = Place(v, false, front, way, at);
                        for (int s = 0; s < v.Count; s++)
                        {
                            foreach (double z in v.Carried[s])
                            {
                                // The way is taken in steps of a metre: a chord of the 18 m curve lies 7 mm inside it.
                                Assert.That(OffTheWay(p[s].PointAt((float)z), way, at - front + (float)z), Is.LessThan(0.03f), $"section {s + 1}, bogie {z} at {at}");
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void AHungSectionRunsFromJointToJointAndTheTramBends()
        {
            SectionPose[] p = Place(FiveSections, false, 16f, Corner, 14.1f + 16f);   // its middle bogie half-way round
            Assert.That(p[2].Yaw, Is.EqualTo(math.PI / 4f).Within(0.02f));
            Assert.That(p[1].Yaw, Is.GreaterThan(p[2].Yaw));
            Assert.That(p[3].Yaw, Is.LessThan(p[2].Yaw));
            Assert.That(p[0].Yaw - p[4].Yaw, Is.GreaterThan(math.radians(70f)));
        }

        [Test]
        public void TheCrestBendsItUpAndDown()
        {
            SectionPose[] p = Place(FiveSections, false, 16f, s => Hill(s, 1f), 16f);
            Assert.That(p[0].Pitch, Is.LessThan(-0.05f));
            Assert.That(p[2].Pitch, Is.EqualTo(0f).Within(0.01f));
            Assert.That(p[4].Pitch, Is.GreaterThan(0.05f));
        }

        [Test]
        public void RoadVehiclesTrailInsideTheCorner()
        {
            // Half-way round, the front axle is on the lane and the last axle well inside it, the more so the longer the vehicle.
            float3 centre = new float3(18f, 0f, 0f);
            foreach ((VehicleSections v, float front) in new[] { (Bus, 9f), (LongBus, 12f), (Lorry, 8.2f) })
            {
                SectionPose[] p = Place(v, true, front, Corner, 28f);
                Assert.That(math.distance(p[0].PointAt((float)v.Carried[0][0]), centre), Is.EqualTo(18f).Within(0.03f));
                int last = v.Count - 1;
                float radius = math.distance(p[last].PointAt((float)v.Carried[last][0]), centre);
                Assert.That(radius, Is.LessThan(17.6f).And.GreaterThan(13f));
            }
        }

        [Test]
        public void ATrailersWheelsRunTowardsTheHinge()
        {
            // On a steady circle a body drawn by its front settles a fixed distance inside: the square root of radius and lever squared.
            float3 Circle(float s) => new float3(20f - 20f * math.cos(s / 20f), 0f, 20f * math.sin(s / 20f));
            SectionPose[] p = Place(Bus, true, 9f, Circle, 500f);
            float3 centre = new float3(20f, 0f, 0f);
            float first = math.sqrt(20f * 20f - 5.9f * 5.9f);
            Assert.That(math.distance(p[0].PointAt(0.4f), centre), Is.EqualTo(first).Within(0.1f));
            float hinge2 = first * first + 1.4f * 1.4f;
            Assert.That(math.distance(p[1].PointAt(-6.8f), centre), Is.EqualTo(math.sqrt(hinge2 - 5.8f * 5.8f)).Within(0.15f));
        }

        [Test]
        public void AVehicleThatHasJustSetOffHasAStraightTail()
        {
            SectionPose[] p = Place(FiveSections, false, 16f, Corner, 20.4f, from: 10f);
            JointsMeet(FiveSections, p, "just set off");
            Assert.That(p[4].Yaw, Is.EqualTo(10.5f / 18f).Within(0.03f));
            Assert.That(p[4].Yaw, Is.EqualTo(p[3].Yaw).Within(0.02f));
        }

        [Test]
        public void ACarCoupledTheOtherWayRoundStandsOnTheSameTrack()
        {
            var path = new VehiclePath();
            for (int back = 0; back <= 36; back++) path.Add(Corner(45f - back));
            path.Reverse(32f);
            Assert.That(math.distance(path.At(0f), Corner(13f)), Is.LessThan(0.01f));
            Assert.That(math.distance(path.At(32f), Corner(45f)), Is.LessThan(0.01f));
            var p = new SectionPose[5];
            SectionPlacement.Place(FiveSections, false, path, 16f, p);
            JointsMeet(FiveSections, p, "turned round");
            Assert.That(math.distance(p[0].PointAt(12.8f), Corner(13f + 3.2f)), Is.LessThan(0.03f));
            Assert.That(math.cos(p[0].Yaw), Is.LessThan(-0.5f), "its front looks back down the line");
        }

        static VehiclePath Way(Func<float, float3> way, float at, float from, int points)
        {
            var path = new VehiclePath();
            for (int back = 0; back <= points; back++) path.Add(way(math.max(from, at - back)));
            return path;
        }

        [Test]
        public void AStandingTramKeepsItsTailInTheBendItPulledInThrough()
        {
            // Just out of the corner; its stop's lane begins at 27 m, so on its own the way behind it begins there.
            VehiclePath driven = Way(Corner, 35.6f, -1000f, 40);
            VehiclePath standing = Way(Corner, 36f, 27f, 40);
            Assert.That(standing.Ended, Is.True);
            standing.Continue(driven, new float3(1f, 0f, 0f), 34f);
            Assert.That(standing.Continued, Is.True);
            for (float back = 0f; back < 34f; back += 1.7f) Assert.That(math.distance(standing.At(back), Corner(36f - back)), Is.LessThan(0.05f), $"{back} m back");

            // A way that does not meet it is left alone.
            VehiclePath elsewhere = Way(s => Corner(s) + new float3(5f, 0f, 5f), 36f, 27f, 40);
            int points = elsewhere.Count;
            elsewhere.Continue(driven, new float3(1f, 0f, 0f), 34f);
            Assert.That(elsewhere.Count, Is.EqualTo(points));
        }

        [Test]
        public void ATramThatTurnsBackHasTheWayItCameAheadOfItsTail()
        {
            // It pulled in to 40 m with 32 m behind it, then leaves the other way from its old tail: what is behind it now was ahead.
            VehiclePath driven = Way(Corner, 40f, -1000f, 34);
            var back = new VehiclePath();
            back.Add(Corner(8f));
            back.Add(Corner(8f));
            back.Continue(driven, math.normalize(Corner(7.5f) - Corner(8.5f)), 32f);
            Assert.That(back.Continued, Is.True);
            for (float d = 0f; d < 31f; d += 1.7f) Assert.That(math.distance(back.At(d), Corner(8f + d)), Is.LessThan(0.05f), $"{d} m back");
        }

        [Test]
        public void AJumpToTheLaneItLeftIsNoKink()
        {
            // 10 m after changing lanes the way behind jumps 3.5 m aside to the turn it came by.
            VehiclePath path = Way(s => new float3(s < 40f ? -3.5f : 0f, 0f, s), 50f, -1000f, 45);
            for (float back = 0f; back < 44f; back += 1f) Assert.That(path.At(back).x, Is.EqualTo(0f).Within(1e-3f));
            path.Move(new float2(2f, 0f));
            Assert.That(path.At(5f).x, Is.EqualTo(2f).Within(1e-3f));
        }

        [Test]
        public void AWayOfOnePointRunsStraightBack()
        {
            var path = new VehiclePath();
            path.Add(new float3(3f, 1f, 2f));
            path.Add(new float3(3f, 1f, 2f));
            path.Close(new float3(1f, 0f, 0f));
            Assert.That(math.distance(path.At(10f), new float3(-7f, 1f, 2f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void BellowsFanOut()
        {
            SectionPose[] p = Place(Bus, true, 9f, Corner, 25f);
            Assert.That(SectionPlacement.Between(p[0], p[1], -1f, 0f).Yaw, Is.EqualTo(p[0].Yaw).Within(1e-3f));
            Assert.That(SectionPlacement.Between(p[0], p[1], -1f, 1f).Yaw, Is.EqualTo(p[1].Yaw).Within(1e-3f));
            Assert.That(SectionPlacement.Between(p[0], p[1], -1f, 0.5f).Yaw, Is.EqualTo((p[0].Yaw + p[1].Yaw) / 2f).Within(0.01f));
            Assert.That(SectionPlacement.RingShare(-0.8f, -0.8f, -1.2f), Is.EqualTo(0f));
            Assert.That(SectionPlacement.RingShare(-1.2f, -0.8f, -1.2f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(SectionPlacement.RingShare(-1f, -1f, -1f), Is.EqualTo(0.5f));
        }

        [Test]
        public void ARigidVehicleTiltsWithTheRoadUnderItsWheels()
        {
            SectionPlacement.Tilt(10.3f, 1.5f, 10f, -1.5f, out float height, out float pitch);
            Assert.That(height, Is.EqualTo(10.15f).Within(1e-4f));
            Assert.That(pitch, Is.EqualTo(math.atan(0.1f)).Within(1e-4f));
            SectionPlacement.Tilt(10f, 0f, 10f, 0f, out height, out pitch);
            Assert.That(height, Is.EqualTo(10f));
            Assert.That(pitch, Is.EqualTo(0f));
        }
    }
}
