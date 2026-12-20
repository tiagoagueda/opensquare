using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the generated models draw of track and decks themselves (Tools/assets): rails on
    /// sleepers, as the game lays track (#988), and the Ponte Vasco da Gama's road surface closed
    /// at each piece's ends, so a join that opens a little shows no line across the deck (#979).
    /// </summary>
    public class GeneratedTrackModelTests
    {
        static string PackageFolder(string id)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", id);
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail($"{id} not found");
            return null;
        }

        /// <summary>Every triangle of a .glb's meshes, by material name, in the model's axes (no node transforms: these models have none).</summary>
        static List<(string Material, double[] A, double[] B, double[] C)> Triangles(string pack, string asset)
        {
            using ModPackage package = ModPackage.Open(PackageFolder(pack));
            byte[] glb = package.ReadBytes($"{AssetDefinition.Folder}/{asset}/model.glb");
            Assert.That(BitConverter.ToUInt32(glb, 0), Is.EqualTo(0x46546C67u), $"{asset}: a .glb (not a Git LFS pointer)");
            int jsonLength = BitConverter.ToInt32(glb, 12);
            object json = JsonLite.Parse(System.Text.Encoding.UTF8.GetString(glb, 20, jsonLength));
            int binStart = 20 + jsonLength + 8;
            List<object> accessors = JsonLite.Arr(json, "accessors"), views = JsonLite.Arr(json, "bufferViews");
            List<object> materials = JsonLite.Arr(json, "materials");

            int Offset(int accessor)
            {
                object a = accessors[accessor];
                object v = views[JsonLite.Int(a, "bufferView")];
                return binStart + Math.Max(0, JsonLite.Int(v, "byteOffset", 0)) + Math.Max(0, JsonLite.Int(a, "byteOffset", 0));
            }

            var result = new List<(string, double[], double[], double[])>();
            foreach (object mesh in JsonLite.Arr(json, "meshes"))
            {
                foreach (object primitive in JsonLite.Arr(mesh, "primitives"))
                {
                    string material = JsonLite.Str(materials[JsonLite.Int(primitive, "material")], "name");
                    int positions = Offset(JsonLite.Int(JsonLite.Obj(primitive, "attributes"), "POSITION"));
                    int indexAccessor = JsonLite.Int(primitive, "indices");
                    int indices = Offset(indexAccessor), count = JsonLite.Int(accessors[indexAccessor], "count");
                    bool wide = JsonLite.Int(accessors[indexAccessor], "componentType") == 5125;

                    double[] Vertex(int k)
                    {
                        int i = wide ? (int)BitConverter.ToUInt32(glb, indices + 4 * k) : BitConverter.ToUInt16(glb, indices + 2 * k);
                        int at = positions + 12 * i;
                        return new double[] { BitConverter.ToSingle(glb, at), BitConverter.ToSingle(glb, at + 4), BitConverter.ToSingle(glb, at + 8) };
                    }

                    for (int k = 0; k + 2 < count; k += 3)
                    {
                        result.Add((material, Vertex(k), Vertex(k + 1), Vertex(k + 2)));
                    }
                }
            }

            return result;
        }

        /// <summary>The unit normal's height component of a triangle.</summary>
        static double Up(double[] a, double[] b, double[] c)
        {
            double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            return length > 1e-12 ? ny / length : 0.0;
        }

        [TestCase("core.landmarks-uk", "forth-bridge")]
        [TestCase("core.landmarks-portugal", "ponte-de-sao-joao")]
        [TestCase("core.landmarks-portugal", "ponte-25-de-abril")]
        [TestCase("core.landmarks-au", "sydney-harbour-bridge")]
        [TestCase("core.landmarks-north-europe", "oresund-bridge")]
        [TestCase("core.landmarks-south-asia", "padma-bridge")]
        [TestCase("core.landmarks-east-asia", "nanjing-yangtze-river-bridge")]
        [TestCase("core.landmarks-in", "chenab-bridge")]
        [TestCase("core.landmarks-south-east-asia", "long-bien-bridge")]
        [TestCase("core.landmarks-sub-saharan-africa", "victoria-falls-bridge")]
        [TestCase("core.europe-transit", "metro-depot")]
        public void RailsTheModelDrawsLieOnSleepers(string pack, string asset)
        {
            // A sleeper is a flat strip facing up, 2 to 2.6 m across the track and 0.26 m along it (Tools/assets/track_sleepers.py).
            int sleepers = 0;
            foreach ((string material, double[] a, double[] b, double[] c) in Triangles(pack, asset))
            {
                if (material != "concrete_light" || Up(a, b, c) < 0.99)
                {
                    continue;
                }

                double w = Math.Max(a[0], Math.Max(b[0], c[0])) - Math.Min(a[0], Math.Min(b[0], c[0]));
                double d = Math.Max(a[2], Math.Max(b[2], c[2])) - Math.Min(a[2], Math.Min(b[2], c[2]));
                if (Math.Min(w, d) < 0.3 && Math.Max(w, d) > 1.9 && Math.Max(w, d) < 2.7)
                {
                    sleepers++;
                }
            }

            // Two triangles a sleeper; even the shortest deck here (Victoria Falls, 202 m) has over 300.
            Assert.That(sleepers / 2, Is.GreaterThan(250), asset);
        }

        [TestCase("viaduto-norte")]
        [TestCase("viaduto-expo")]
        [TestCase("ponte-principal")]
        [TestCase("viaduto-central-1")]
        [TestCase("viaduto-central-2")]
        [TestCase("viaduto-central-3")]
        [TestCase("viaduto-sul-1")]
        [TestCase("viaduto-sul-2")]
        public void EachPiecesRoadIsClosedAtItsEnds(string piece)
        {
            // The road surface is a sheet over the slab; a wall of asphalt down to the slab at each end of each
            // carriageway (two triangles each) closes the hollow under it, which a join left open showed as a line (#979).
            int walls = 0;
            foreach ((string material, double[] a, double[] b, double[] c) in Triangles("core.landmarks-portugal", "ponte-vasco-da-gama-" + piece))
            {
                if (material == "asphalt" && Math.Abs(Up(a, b, c)) < 0.05)
                {
                    walls++;
                }
            }

            Assert.That(walls, Is.EqualTo(8), piece);
        }

        [TestCase("viaduto-expo")]
        [TestCase("ponte-principal")]
        [TestCase("viaduto-central-1")]
        [TestCase("viaduto-central-2")]
        [TestCase("viaduto-central-3")]
        [TestCase("viaduto-sul-1")]
        [TestCase("viaduto-sul-2")]
        public void EachPiecesSleeveRoadIsLevelWithItsRoad(string piece)
        {
            // Each piece but the first reaches 1.5 m back under the one before it (the sleeve). Its road was a centimetre
            // below the running surface: on the Tejo map the Central 2/3 join opens by a centimetre or two, and the step
            // down to the sleeve and back up showed as a faint line across both carriageways (#979). Where the sleeve
            // meets the piece's own road, at the deck line's start, every asphalt surface is at one height.
            var errors = new List<string>();
            AssetDefinition asset;
            using (ModPackage package = ModPackage.Open(PackageFolder("core.landmarks-portugal")))
            {
                asset = AssetDefinition.ReadAll(package, errors).Find(a => a.Id == "ponte-vasco-da-gama-" + piece);
            }

            Assert.That(asset, Is.Not.Null, piece);
            List<(double X, double Y, double Z)> line = asset.Decks[0].Line;
            (double X, double Y, double Z) start = line[0], next = line[1];
            double dx = next.X - start.X, dz = next.Z - start.Z, length = Math.Sqrt(dx * dx + dz * dz);
            dx /= length;
            dz /= length;

            double lowest = double.MaxValue, highest = double.MinValue;
            int behind = 0, ahead = 0;
            foreach ((string material, double[] a, double[] b, double[] c) in Triangles("core.landmarks-portugal", "ponte-vasco-da-gama-" + piece))
            {
                if (material != "asphalt" || Up(a, b, c) < 0.9)
                {
                    continue;
                }

                foreach (double[] p in new[] { a, b, c })
                {
                    double along = (p[0] - start.X) * dx + (p[2] - start.Z) * dz;
                    double across = -(p[0] - start.X) * dz + (p[2] - start.Z) * dx;
                    if (Math.Abs(along) > 0.05 || Math.Abs(across) > 16.0)
                    {
                        continue;
                    }

                    lowest = Math.Min(lowest, p[1]);
                    highest = Math.Max(highest, p[1]);
                }

                // Which side of the start the triangle lies on: the sleeve's behind it, the piece's own road ahead.
                double middle = ((a[0] + b[0] + c[0]) / 3 - start.X) * dx + ((a[2] + b[2] + c[2]) / 3 - start.Z) * dz;
                if (middle < 0 && middle > -2.0) behind++;
                else if (middle > 0 && middle < 30.0) ahead++;
            }

            Assert.That(behind, Is.GreaterThan(0), $"{piece}: a sleeve's road behind the deck's start");
            Assert.That(ahead, Is.GreaterThan(0), $"{piece}: its own road from the deck's start");
            Assert.That(highest - lowest, Is.LessThan(0.002), $"{piece}: the sleeve's road and the piece's meet at one height");
        }

        [Test]
        public void TheBufferStopBringsNoTrackOfItsOwn()
        {
            // The game's track runs under it with its own ballast, sleepers and rails (#1176): no plate, no sleepers here.
            var triangles = Triangles("core.europe-railways", "buffer-stop");
            Assert.That(triangles, Is.Not.Empty);
            double lowest = double.MaxValue, back = 0.0, front = 0.0;
            foreach ((string material, double[] a, double[] b, double[] c) in triangles)
            {
                Assert.That(material, Is.Not.EqualTo("gravel").And.Not.EqualTo("concrete").And.Not.EqualTo("concrete_light"), "no ballast bed or sleepers");
                foreach (double[] p in new[] { a, b, c })
                {
                    lowest = Math.Min(lowest, p[1]);
                    back = Math.Max(back, p[0]);
                    front = Math.Min(front, p[0]);
                }
            }

            Assert.That(lowest, Is.GreaterThan(0.2), "it stands on the track, its shoes clamped to the rails, not on the ground");
            Assert.That(back - front, Is.LessThanOrEqualTo(OpenSquare.Core.Rail.TrackEnds.Clearance), "the whole stop, frame and all, fits on the track between its buffers and the end of the track");
        }

        [TestCase(1000)]
        [TestCase(600)]
        [TestCase(1435)]
        [TestCase(1668)]
        public void TheBufferStopsFrameStandsOnItsRailsOnEveryGauge(int gaugeMm)
        {
            // What stands on the rails (the frame's bottom members and the friction shoes): below the members' top, 0.2 m over the rail heads.
            double across = OpenSquare.Core.Rail.TrackEnds.EndPieceAcross(gaugeMm);
            double leftMin = double.MaxValue, leftMax = double.MinValue, rightMin = double.MaxValue, rightMax = double.MinValue;
            foreach ((string material, double[] a, double[] b, double[] c) in Triangles("core.europe-railways", "buffer-stop"))
            {
                if (material != "steel" && material != "paint_black") continue;
                if (Math.Max(a[1], Math.Max(b[1], c[1])) > 0.62) continue;
                foreach (double[] p in new[] { a, b, c })
                {
                    double z = p[2] * across;
                    if (z < 0) { leftMin = Math.Min(leftMin, z); leftMax = Math.Max(leftMax, z); }
                    else { rightMin = Math.Min(rightMin, z); rightMax = Math.Max(rightMax, z); }
                }
            }

            // The game lays each rail head 0.1 m wide on the gauge's line either side of the centre (RoadMeshBuilder).
            double rail = gaugeMm / 2000.0;
            Assert.That((leftMin + leftMax) / 2, Is.EqualTo(-rail).Within(0.05), $"{gaugeMm} mm: the left side stands on the left rail");
            Assert.That((rightMin + rightMax) / 2, Is.EqualTo(rail).Within(0.05), $"{gaugeMm} mm: the right side stands on the right rail");
            Assert.That(rightMax - leftMin, Is.LessThan(rail * 2 + 0.5), $"{gaugeMm} mm: nothing on the rails reaches far beyond them");
        }
    }
}
