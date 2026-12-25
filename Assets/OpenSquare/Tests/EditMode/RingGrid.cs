using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Roundabouts in rows, joined by short streets, for tests (issue #1625). Every ring has four arms; those that lead to no other ring are 90 m long.</summary>
    static class RingGrid
    {
        /// <param name="gap">Metres between the middles of two neighbouring rings' carriageways: the lanes between single-lane ones are 12 m shorter.</param>
        /// <param name="arm">The settings of every street at every ring.</param>
        public static NetworkInput Build(int columns, int rows, float gap, ArmSettings arm = default, string preset = RoadPresets.LocalStreet, RoundaboutSize size = RoundaboutSize.SingleLane)
        {
            var input = new NetworkInput();
            CrossSection street = RoadPresets.Get(preset), ring = RoundaboutDesign.RingSection(size, TrafficSide.Right, RoadClass.Local);
            float radius = RoundaboutDesign.Spec(size).CentreRadius, pitch = 2f * radius + gap;
            float3[] ways = { new float3(1, 0, 0), new float3(0, 0, 1), new float3(-1, 0, 0), new float3(0, 0, -1) };

            int Node(float3 at)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = at, Junction = new JunctionInput() });
                return input.Nodes.Count - 1;
            }

            void Road(int from, int to, Bezier3 curve, CrossSection section)
            {
                if (section == street) input.Nodes[from].Junction.Arms[input.Segments.Count] = input.Nodes[to].Junction.Arms[input.Segments.Count] = arm;
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)input.Segments.Count + 1, Start = from, End = to, Curve = curve, Section = section });
            }

            void Street(int from, int to) => Road(from, to, Bezier3.Line(input.Nodes[from].Position, input.Nodes[to].Position), street);

            // Each ring's four nodes, east, north, west, south, and the ring through them.
            var nodes = new int[columns, rows, 4];
            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < columns; x++)
                {
                    var centre = new float3(x * pitch, 0, z * pitch);
                    for (int i = 0; i < 4; i++) nodes[x, z, i] = Node(centre + ways[i] * radius);
                    for (int i = 0; i < 4; i++)
                    {
                        Road(nodes[x, z, i], nodes[x, z, (i + 1) % 4], RoundaboutDesign.Arc(centre, radius, i * math.PI * 0.5f, (i + 1) * math.PI * 0.5f), ring);
                    }
                }
            }

            for (int z = 0; z < rows; z++)
            {
                for (int x = 0; x < columns; x++)
                {
                    var centre = new float3(x * pitch, 0, z * pitch);
                    for (int i = 0; i < 4; i++)
                    {
                        int toX = x + (int)ways[i].x, toZ = z + (int)ways[i].z;
                        if (toX < 0 || toZ < 0 || toX >= columns || toZ >= rows) Street(Node(centre + ways[i] * (radius + 90f)), nodes[x, z, i]);
                        else if (i < 2) Street(nodes[x, z, i], nodes[toX, toZ, i + 2]);
                    }
                }
            }

            input.ShapeJunctions();
            return input;
        }
    }
}
