using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Traffic on a landmark's road deck stays on the road its model draws (#1601): under every driving and bus lane
    /// of every shipped [deck-*] road, the model has a surface facing up at the deck's level. The models are stored
    /// with Git LFS, and the test is skipped where they are only pointers. Unity-free.
    /// </summary>
    public class LandmarkDeckSurfaceTests
    {
        /// <summary>How far above or below the deck's line the drawn road may lie, metres.</summary>
        const double Level = 0.3;

        /// <summary>The widest part of a deck's lanes, all together, that may lie off the drawn road, metres.</summary>
        const double Allowed = 0.15;

        const double Step = 0.1;

        const double Reach = 40;

        /// <summary>
        /// Where a deck is looked at, as a segment and how far along it: at points of its line, where its level is the
        /// model's (between them a straight line cuts under a curved road). A straight deck of two points is looked at
        /// just short of its middle, where Tower Bridge's two leaves meet with a gap.
        /// </summary>
        static IEnumerable<(int Segment, double Along)> Places(int points) =>
            points == 2 ? new[] { (0, 0.45) } : new[] { points / 4, points / 2, 3 * points / 4 }.Select(p => (Math.Max(1, Math.Min(points - 2, p)) - 1, 1.0));

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("the packages folder was not found");
            return null;
        }

        [Test]
        public void EveryDrivingLaneOfALandmarkDeckHasTheModelsRoadUnderIt()
        {
            string packages = PackagesFolder();
            var presets = new List<RoadPresetData>();
            var errors = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(packages, "core.roads", "roads"), "*.toml"))
            {
                RoadPresetFile.Parse(file, File.ReadAllText(file), presets, new List<OpenSquare.Core.Rail.RailCrossSection>(), errors);
            }

            Assert.That(errors, Is.Empty);
            var off = new List<string>();
            int looked = 0, pointers = 0;
            foreach (string folder in Directory.GetDirectories(packages).OrderBy(d => d, StringComparer.Ordinal))
            {
                using ModPackage package = ModPackage.Open(folder);
                foreach (AssetDefinition asset in AssetDefinition.ReadAll(package))
                {
                    var roads = asset.Decks?.Where(d => d.Network == DeckNetwork.Road).ToList();
                    if (roads == null || roads.Count == 0) continue;
                    byte[] model = File.ReadAllBytes(Path.Combine(folder, "assets", asset.Id.Split('/').Last(), asset.Model));
                    if (BitConverter.ToUInt32(model, 0) != 0x46546C67u)
                    {
                        pointers++;
                        continue;
                    }

                    List<double[]> faces = UpwardFaces(model);
                    foreach (StructureDeck deck in roads)
                    {
                        looked++;
                        RoadPresetData preset = presets.Single(p => p.Id == deck.Preset);
                        double worst = Places(deck.Line.Count).Max(at => OffTheRoad(faces, deck, Lanes(preset, deck), at));
                        if (worst > Allowed) off.Add($"{Path.GetFileName(folder)}/{asset.Id}: {deck.Preset} has {worst:0.0} m of lane off the road");
                    }
                }
            }

            Assert.That(off, Is.Empty, string.Join("\n", off));
            if (pointers > 0) Assert.Ignore($"{pointers} models with road decks are Git LFS pointers ({looked} decks looked at): run git lfs pull");
            Assert.That(looked, Is.GreaterThan(100), "road decks looked at");
        }

        /// <summary>
        /// The driving and bus lanes of a deck as offsets to the right of its line, laid out as the game does it
        /// (RoadNetworkEditor.WithDrivingLanes and CrossSection.LaneOffset), for traffic on the right and, mirrored, on the left.
        /// </summary>
        static List<(double From, double To)> Lanes(RoadPresetData preset, StructureDeck deck)
        {
            var lanes = preset.Lanes.Select(l => (l.Type, l.Direction, Width: (double)l.Width)).ToList();
            foreach ((LaneDirection direction, int count) in new[] { (LaneDirection.Forward, deck.LanesForward), (LaneDirection.Backward, deck.LanesBackward) })
            {
                int first = lanes.FindIndex(l => l.Type == LaneType.Driving && l.Direction == direction);
                if (count < 0 || first < 0) continue;
                var template = lanes[first];
                lanes.RemoveAll(l => l.Type == LaneType.Driving && l.Direction == direction);
                lanes.InsertRange(first, Enumerable.Repeat(template, count));
            }

            double width(int i) => lanes[i].Type == LaneType.Driving && deck.LaneWidthM > 0 ? deck.LaneWidthM : lanes[i].Width;
            double left = -Enumerable.Range(0, lanes.Count).Sum(width) / 2;
            var result = new List<(double, double)>();
            for (int i = 0; i < lanes.Count; i++)
            {
                if (lanes[i].Type == LaneType.Driving || lanes[i].Type == LaneType.Bus)
                {
                    result.Add((left, left + width(i)));
                    result.Add((-left - width(i), -left)); // mirrored for traffic on the left
                }

                left += width(i);
            }

            return result;
        }

        /// <summary>
        /// Metres of lane with no road under them, the worse of the two sides of the road traffic may keep to. The line
        /// and the model are both in the file's axes, where the right of a line running along (x, z) is (-z, x): the
        /// game negates x (StructureDeck.Place).
        /// </summary>
        static double OffTheRoad(List<double[]> faces, StructureDeck deck, List<(double From, double To)> lanes, (int Segment, double Along) at)
        {
            (double X, double Y, double Z) a = deck.Line[at.Segment], b = deck.Line[at.Segment + 1];
            double d = Distance(a, b), u = at.Along;
            double x = a.X + (b.X - a.X) * u, y = a.Y + (b.Y - a.Y) * u, z = a.Z + (b.Z - a.Z) * u;
            double rx = -(b.Z - a.Z) / d, rz = (b.X - a.X) / d;
            // Only the faces at the deck's level near the point, for speed; no deck's lanes reach as far as Reach.
            List<double[]> near = faces.Where(f =>
                Math.Min(f[1], Math.Min(f[4], f[7])) <= y + Level && Math.Max(f[1], Math.Max(f[4], f[7])) >= y - Level
                && Math.Min(f[0], Math.Min(f[3], f[6])) <= x + Reach && Math.Max(f[0], Math.Max(f[3], f[6])) >= x - Reach
                && Math.Min(f[2], Math.Min(f[5], f[8])) <= z + Reach && Math.Max(f[2], Math.Max(f[5], f[8])) >= z - Reach).ToList();
            var off = new double[2];
            for (int lane = 0; lane < lanes.Count; lane++)
            {
                (double from, double to) = lanes[lane];
                int parts = (int)Math.Ceiling((to - from) / Step);
                for (int i = 0; i < parts; i++)
                {
                    double o = from + (i + 0.5) * (to - from) / parts;
                    if (!near.Any(f => Under(f, x + rx * o, y, z + rz * o))) off[lane % 2] += (to - from) / parts;
                }
            }

            return Math.Max(off[0], off[1]);
        }

        static double Distance((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));

        static bool Under(double[] f, double x, double y, double z)
        {
            double det = (f[5] - f[8]) * (f[0] - f[6]) + (f[6] - f[3]) * (f[2] - f[8]);
            double l1 = ((f[5] - f[8]) * (x - f[6]) + (f[6] - f[3]) * (z - f[8])) / det;
            double l2 = ((f[8] - f[2]) * (x - f[6]) + (f[0] - f[6]) * (z - f[8])) / det;
            double l3 = 1 - l1 - l2;
            return l1 >= -1e-6 && l2 >= -1e-6 && l3 >= -1e-6 && Math.Abs(l1 * f[1] + l2 * f[4] + l3 * f[7] - y) <= Level;
        }

        /// <summary>The model's triangles that face up, each as its three corners' x, y, z in the file's axes.</summary>
        static List<double[]> UpwardFaces(byte[] bytes)
        {
            int jsonLength = BitConverter.ToInt32(bytes, 12);
            object root = JsonLite.Parse(Encoding.UTF8.GetString(bytes, 20, jsonLength));
            int bin = 20 + jsonLength + 8;
            List<object> nodes = JsonLite.Arr(root, "nodes"), meshes = JsonLite.Arr(root, "meshes"),
                accessors = JsonLite.Arr(root, "accessors"), views = JsonLite.Arr(root, "bufferViews");
            var faces = new List<double[]>();

            int Start(object accessor) => bin + JsonLite.Int(views[JsonLite.Int(accessor, "bufferView")], "byteOffset", 0) + JsonLite.Int(accessor, "byteOffset", 0);

            void Walk(object node, double[] at)
            {
                double[] t = JsonLite.Numbers(node, "translation", 3) ?? new double[3];
                double[] s = JsonLite.Numbers(node, "scale", 3) ?? new[] { 1.0, 1.0, 1.0 };
                var here = new[] { at[0] + at[3] * t[0], at[1] + at[4] * t[1], at[2] + at[5] * t[2], at[3] * s[0], at[4] * s[1], at[5] * s[2] };
                int mesh = JsonLite.Int(node, "mesh");
                foreach (object primitive in mesh < 0 ? new List<object>() : JsonLite.Arr(meshes[mesh], "primitives"))
                {
                    object position = accessors[JsonLite.Int(JsonLite.Obj(primitive, "attributes"), "POSITION")];
                    int first = Start(position), stride = JsonLite.Int(views[JsonLite.Int(position, "bufferView")], "byteStride", 12);
                    object indices = accessors[JsonLite.Int(primitive, "indices")];
                    int from = Start(indices);
                    bool wide = JsonLite.Int(indices, "componentType", 0) == 5125;
                    for (int i = 0, count = JsonLite.Int(indices, "count", 0); i < count; i += 3)
                    {
                        var f = new double[9];
                        for (int corner = 0; corner < 3; corner++)
                        {
                            int v = wide ? BitConverter.ToInt32(bytes, from + 4 * (i + corner)) : BitConverter.ToUInt16(bytes, from + 2 * (i + corner));
                            for (int k = 0; k < 3; k++) f[3 * corner + k] = here[k] + here[3 + k] * BitConverter.ToSingle(bytes, first + v * stride + 4 * k);
                        }

                        if ((f[5] - f[2]) * (f[6] - f[0]) - (f[3] - f[0]) * (f[8] - f[2]) > 1e-9) faces.Add(f);
                    }
                }

                foreach (object child in JsonLite.Arr(node, "children") ?? new List<object>()) Walk(nodes[Convert.ToInt32(child)], here);
            }

            var identity = new[] { 0.0, 0, 0, 1, 1, 1 };
            object scene = JsonLite.Arr(root, "scenes")[0];
            foreach (object node in JsonLite.Arr(scene, "nodes")) Walk(nodes[Convert.ToInt32(node)], identity);
            return faces;
        }
    }
}
