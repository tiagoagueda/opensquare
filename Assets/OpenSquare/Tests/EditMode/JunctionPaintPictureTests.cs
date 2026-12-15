using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A picture test of junction paint that needs no screen (#1118, #1141): the paint and kerb ramps the road
    /// mesh gets at a junction are laid flat onto a grid seen from above, a quarter metre a cell, and each
    /// part is looked for where it belongs: the zebra's bars across the road, the dropped kerbs at its ends,
    /// the stop line behind the crossing, and the stop line behind a level crossing's barrier. A failure
    /// prints the picture.
    /// </summary>
    public class JunctionPaintPictureTests
    {
        const float Cell = 0.25f, MinX = -14f, MaxX = 2f, MinZ = -7f, MaxZ = 7f;

        static Bezier3 Line(float3 a, float3 b) => new Bezier3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b);

        static NetLane Lane(int segment, int index, LaneType type, LaneDirection direction, float z, float width, float fromX, float toX, int fromJunction, int toJunction,
            Surface surface = Surface.Asphalt) => new NetLane
        {
            Segment = segment,
            Index = index,
            Type = type,
            Direction = direction,
            Surface = surface,
            Width = width,
            Length = math.abs(toX - fromX),
            Curve = Line(new float3(fromX, 0f, z), new float3(toX, 0f, z)),
            SpeedLimit = 13.9f,
            Class = RoadClass.Local,
            FromJunction = fromJunction,
            ToJunction = toJunction,
            PocketParent = -1,
        };

        /// <summary>A two-lane street coming from the west and ending at the junction at x = -4, with a pavement each side.</summary>
        static NetLane[] Street() => new[]
        {
            Lane(0, 0, LaneType.Sidewalk, LaneDirection.Both, 5.25f, 2f, -40f, -4f, -1, 0),
            Lane(0, 1, LaneType.Driving, LaneDirection.Backward, 1.75f, 3.5f, -4f, -40f, 0, -1),
            Lane(0, 2, LaneType.Driving, LaneDirection.Forward, -1.75f, 3.5f, -40f, -4f, -1, 0),
            Lane(0, 3, LaneType.Sidewalk, LaneDirection.Both, -5.25f, 2f, -40f, -4f, -1, 0),
        };

        /// <summary>The street at a junction of the given control, with (or without) a zebra across its mouth at x = -5.5.</summary>
        static LaneNetwork Crossing(IntersectionControl control, bool zebra)
        {
            NetLane[] lanes = Street();
            NetTurn[] turns = zebra
                ? new[]
                {
                    new NetTurn
                    {
                        Junction = 0, From = 0, To = 3, Type = TurnType.Crosswalk, Bidirectional = true,
                        Curve = Line(new float3(-5.5f, 0f, 5.25f), new float3(-5.5f, 0f, -5.25f)), Length = 10.5f,
                    },
                }
                : new NetTurn[0];
            return new LaneNetwork
            {
                Lanes = lanes,
                Turns = turns,
                Arms = new[] { new NetArm { Segment = 0, AtStart = false, Direction = new float2(-1f, 0f), Class = RoadClass.Local, Rule = ApproachRule.Major } },
                Junctions = new[] { new NetJunction { ArmStart = 0, ArmCount = 1, TurnStart = 0, TurnCount = turns.Length, Control = control } },
                SegmentLaneStart = new[] { 0, lanes.Length },
            };
        }

        /// <summary>The street across railway track of its own, running north-south east of the junction: a level crossing, the road giving way.</summary>
        static LaneNetwork LevelCrossing()
        {
            var lanes = new System.Collections.Generic.List<NetLane>(Street())
            {
                Lane(1, 0, LaneType.Rail, LaneDirection.Both, 0f, 4.5f, 4f, 40f, 0, -1, Surface.Ballast),
            };
            NetLane track = lanes[4];
            track.Curve = Line(new float3(0f, 0f, 4f), new float3(0f, 0f, 40f));
            lanes[4] = track;
            return new LaneNetwork
            {
                Lanes = lanes.ToArray(),
                Turns = new NetTurn[0],
                Arms = new[]
                {
                    new NetArm { Segment = 0, AtStart = false, Direction = new float2(-1f, 0f), Class = RoadClass.Local, Rule = ApproachRule.Yield },
                    new NetArm { Segment = 1, AtStart = true, Direction = new float2(0f, 1f), Class = RoadClass.Rural, Rule = ApproachRule.Major },
                },
                Junctions = new[] { new NetJunction { ArmStart = 0, ArmCount = 2, Control = IntersectionControl.Priority } },
                SegmentLaneStart = new[] { 0, 4, 5 },
            };
        }

        /// <summary>The submesh's triangles laid flat on the grid: true where a cell's middle lies in one.</summary>
        static bool[,] Picture(LaneNetwork net, int subMesh)
        {
            var builder = new RoadMeshBuilder { MarkingStyle = RoadMarkingStyles.Vienna };
            builder.AddJunctionMarkings(net, 0, deck: false);
            var mesh = new Mesh();
            builder.ToMesh(mesh);
            Vector3[] v = mesh.vertices;
            int[] tris = subMesh < mesh.subMeshCount ? mesh.GetTriangles(subMesh) : new int[0];
            int nx = (int)((MaxX - MinX) / Cell), nz = (int)((MaxZ - MinZ) / Cell);
            var cells = new bool[nx, nz];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector2 a = new Vector2(v[tris[t]].x, v[tris[t]].z), b = new Vector2(v[tris[t + 1]].x, v[tris[t + 1]].z), c = new Vector2(v[tris[t + 2]].x, v[tris[t + 2]].z);
                for (int i = 0; i < nx; i++)
                {
                    for (int j = 0; j < nz; j++)
                    {
                        var p = new Vector2(MinX + (i + 0.5f) * Cell, MinZ + (j + 0.5f) * Cell);
                        if (Inside(p, a, b, c)) cells[i, j] = true;
                    }
                }
            }

            Object.DestroyImmediate(mesh);
            return cells;
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        static float Cross(Vector2 p, Vector2 a, Vector2 b) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        /// <summary>How many painted cells lie in the box (metres).</summary>
        static int Count(bool[,] cells, float x0, float x1, float z0, float z1)
        {
            int n = 0;
            for (int i = 0; i < cells.GetLength(0); i++)
            {
                for (int j = 0; j < cells.GetLength(1); j++)
                {
                    float x = MinX + (i + 0.5f) * Cell, z = MinZ + (j + 0.5f) * Cell;
                    if (cells[i, j] && x >= x0 && x <= x1 && z >= z0 && z <= z1) n++;
                }
            }

            return n;
        }

        /// <summary>Whether the cell holding the point (metres) is painted.</summary>
        static bool Painted(bool[,] cells, float x, float z)
        {
            int i = (int)math.floor((x - MinX) / Cell), j = (int)math.floor((z - MinZ) / Cell);
            return i >= 0 && j >= 0 && i < cells.GetLength(0) && j < cells.GetLength(1) && cells[i, j];
        }

        /// <summary>The picture as text, north up, for a failure's message.</summary>
        static string Show(bool[,] cells)
        {
            var text = new StringBuilder("\n");
            for (int j = cells.GetLength(1) - 1; j >= 0; j--)
            {
                for (int i = 0; i < cells.GetLength(0); i++) text.Append(cells[i, j] ? '#' : '.');
                text.Append('\n');
            }

            return text.ToString();
        }

        [Test]
        public void AZebraHasBarsAcrossTheRoadAndADroppedKerbAtEachEnd()
        {
            LaneNetwork net = Crossing(IntersectionControl.None, zebra: true);
            bool[,] paint = Picture(net, RoadMeshBuilder.MarkingSubMesh);
            string seen = Show(paint);
            // The bars lie across the carriageway, around the crossing's line at x = -5.5, 3.2 m long.
            Assert.That(Count(paint, -7.2f, -3.8f, -3f, 3f), Is.GreaterThan(20), "zebra bars" + seen);
            // Bars and gaps alternate along the walking path: some cells on the line are bare.
            int bare = 0, barred = 0;
            for (float z = -2.875f; z < 3f; z += Cell)
            {
                if (Painted(paint, -5.5f, z)) barred++;
                else bare++;
            }

            Assert.That(barred, Is.GreaterThan(3), "bars on the walking line" + seen);
            Assert.That(bare, Is.GreaterThan(3), "gaps between the bars" + seen);
            Assert.That(Count(paint, -14f, -8f, -7f, 7f), Is.EqualTo(0), "nothing painted up the street" + seen);

            bool[,] kerbs = Picture(net, RoadMeshBuilder.PavementSubMesh);
            string kerbSeen = Show(kerbs);
            Assert.That(Count(kerbs, -6.5f, -4.5f, 3.4f, 4.4f), Is.GreaterThan(0), "a dropped kerb at the north end" + kerbSeen);
            Assert.That(Count(kerbs, -6.5f, -4.5f, -4.4f, -3.4f), Is.GreaterThan(0), "a dropped kerb at the south end" + kerbSeen);
        }

        [Test]
        public void ASignalledApproachStopsBehindItsZebra()
        {
            bool[,] paint = Picture(Crossing(IntersectionControl.Signal, zebra: true), RoadMeshBuilder.MarkingSubMesh);
            string seen = Show(paint);
            // The stop line 3.6 m back from the edge at x = -4, across the lane coming in (z < 0) only.
            Assert.That(Count(paint, -7.9f, -7.3f, -3.4f, -0.2f), Is.GreaterThan(8), "stop line" + seen);
            Assert.That(Count(paint, -7.9f, -7.3f, 0.2f, 3.4f), Is.EqualTo(0), "none across the lane going away" + seen);
        }

        [Test]
        public void ARoadStopsBehindALevelCrossing()
        {
            bool[,] paint = Picture(LevelCrossing(), RoadMeshBuilder.MarkingSubMesh);
            string seen = Show(paint);
            float at = -4f - JunctionMarkingRules.LevelCrossingStopBack;
            // A solid stop line across the lane coming up to the track, behind the barrier 1.5 m back.
            int across = 0, rows = 0;
            for (float z = -3.125f; z < -0.25f; z += Cell)
            {
                rows++;
                if (Painted(paint, at, z)) across++;
            }

            Assert.That(across, Is.EqualTo(rows), "a solid line, not a give-way line's dashes" + seen);
            Assert.That(Count(paint, -5f, -4.2f, -3.4f, -0.2f), Is.EqualTo(0), "no give-way line at the edge" + seen);
        }
    }
}
