using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The mesh of a motorway's fork piece (#1250, <see cref="RoadMeshBuilder.AddMotorwayForkPiece"/>): the auxiliary
    /// lane and the gore stay beside the main carriageway's edge, the gore is painted, and on a deck the piece has a
    /// deck under it. Read from the builder's vertices, with no Unity mesh.
    /// </summary>
    public class MotorwayForkMeshTests
    {
        const float Lane = 3.5f;

        static MotorwayForkPiece.Arm Road(float degrees, int lanes, bool arriving, bool link = false)
        {
            float r = math.radians(degrees);
            return new MotorwayForkPiece.Arm
            {
                Direction = new V2(math.sin(r), math.cos(r)),
                DrivingLeft = -lanes * Lane * 0.5f,
                DrivingRight = lanes * Lane * 0.5f,
                Length = 400f,
                OneWay = true,
                Arriving = arriving,
                Link = link,
                MotorwayOrTrunk = true,
                DesignKmh = link ? 60f : 120f,
            };
        }

        /// <summary>A 3+1 diverge's piece along a straight main running north from the node, its edge on the east (x 3.5 m at the node, where it is shifted, 5.25 m beyond).</summary>
        static List<RoadMeshBuilder.ForkPieceStation> Stations(out MotorwayForkPiece.Plan plan, float height)
        {
            plan = MotorwayForkPiece.Layout(new List<MotorwayForkPiece.Arm> { Road(180f, 4, true), Road(0f, 3, false), Road(1.5f, 1, false, link: true) });
            var stations = new List<RoadMeshBuilder.ForkPieceStation>();
            for (int k = 0; k <= 50; k++)
            {
                float z = plan.Nose * k / 50f;
                stations.Add(new RoadMeshBuilder.ForkPieceStation
                {
                    Edge = new float3(plan.Near + MotorwayForkPiece.MainShiftAt(plan, z), height, z),
                    Out = new float3(1f, 0f, 0f),
                    Gap = MotorwayForkPiece.Gap(plan, z),
                    Width = MotorwayForkPiece.Width(plan, z),
                });
            }

            return stations;
        }

        [Test]
        public void OnTheGroundTheLaneAndGoreStayBesideTheMain()
        {
            List<RoadMeshBuilder.ForkPieceStation> stations = Stations(out MotorwayForkPiece.Plan plan, 0f);
            Assert.That(plan.Valid, Is.True);
            var builder = new RoadMeshBuilder();
            builder.AddMotorwayForkPiece(stations, deck: false, RoadMeshBuilder.AsphaltSubMesh);
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.AsphaltSubMesh).Count, Is.GreaterThan(0));
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.MarkingSubMesh).Count, Is.GreaterThan(0), "lane lines, gore lines and chevrons");
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count, Is.EqualTo(0), "no kerb, no island, no deck on the ground");
            float outer = 1.5f * Lane + MotorwayForkPiece.NoseWidth + Lane + 0.3f;
            foreach (Vector3 v in builder.Vertices)
            {
                // Never over the main's lanes (but for its edge line), never past the lane at the nose.
                Assert.That(v.x, Is.GreaterThan(Lane - 0.4f).And.LessThan(outer));
                Assert.That(v.z, Is.GreaterThan(-0.5f).And.LessThan(plan.Nose + 0.5f));
            }
        }

        [Test]
        public void TheGoreIsPaintedWithChevrons()
        {
            List<RoadMeshBuilder.ForkPieceStation> stations = Stations(out MotorwayForkPiece.Plan plan, 0f);
            var builder = new RoadMeshBuilder();
            builder.AddMotorwayForkPiece(stations, deck: false, RoadMeshBuilder.AsphaltSubMesh);
            // Paint between the main's edge and the auxiliary lane, past where the gore is a little open: chevrons.
            IReadOnlyList<int> marks = builder.TrianglesOf(RoadMeshBuilder.MarkingSubMesh);
            int inside = 0;
            for (int i = 0; i < marks.Count; i++)
            {
                Vector3 v = builder.Vertices[marks[i]];
                float edge = plan.Near + MotorwayForkPiece.MainShiftAt(plan, v.z);
                float gap = MotorwayForkPiece.Gap(plan, v.z);
                if (gap > 1f && v.x > edge + 0.3f && v.x < edge + gap - 0.3f) inside++;
            }

            Assert.That(inside, Is.GreaterThan(0));
        }

        [Test]
        public void OnADeckThePieceHasADeckUnderIt()
        {
            List<RoadMeshBuilder.ForkPieceStation> stations = Stations(out MotorwayForkPiece.Plan _, 12f);
            var builder = new RoadMeshBuilder();
            builder.AddMotorwayForkPiece(stations, deck: true, RoadMeshBuilder.AsphaltSubMesh);
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count, Is.GreaterThan(0), "the deck's underside and side");
            float low = float.MaxValue, high = float.MinValue;
            foreach (Vector3 v in builder.Vertices)
            {
                low = math.min(low, v.y);
                high = math.max(high, v.y);
            }

            Assert.That(low, Is.EqualTo(12f - RoadEngineering.DeckDepth).Within(0.01f));
            Assert.That(high, Is.LessThan(12.5f), "at the deck's height, not on the ground");
        }
    
        [Test]
        public void AForkGoreWhoseEdgesHaveCrossedIsNotDrawn()
        {
            // A fork's gore out along +z: the right-hand road's inner edge on the right (east), the other's on the left.
            var right = new List<float3>();
            var left = new List<float3>();
            for (int k = 0; k <= 10; k++)
            {
                right.Add(new float3(0.3f * k, 0f, 2f * k));
                left.Add(new float3(-0.3f * k, 0f, 2f * k));
            }

            var open = new RoadMeshBuilder();
            open.AddForkGore(right, left, false, RoadMeshBuilder.AsphaltSubMesh);
            Assert.That(open.TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count, Is.GreaterThan(0), "an island once it is 2 m wide");

            // The same edges swapped: they have crossed, the roads overlap, and nothing is drawn over their lanes.
            var crossed = new RoadMeshBuilder();
            crossed.AddForkGore(left, right, false, RoadMeshBuilder.AsphaltSubMesh);
            Assert.That(crossed.Vertices.Count, Is.EqualTo(0));
        }
    }
}
