using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What drawing the street lamps of a 78 km motorway map costs a frame (issue #1124), before
    /// and after they were sorted into map chunks (<see cref="InstanceChunks"/>,
    /// <c>ChunkedInstances</c>): how many lamps go to the graphics card, and the main thread's
    /// bookkeeping. A model of the presenter, Unity-free: before, every lamp of the map was
    /// handed over in every frame, its batch bounds worked out again each time; after, chunk
    /// and region bounds are tested against the camera's view, columns only within
    /// <see cref="DetailDistance"/>. The graphics card's own time is only seen in the game.
    /// </summary>
    [Category(Benchmark.Category)]
    public class LampDrawBenchmarks
    {
        /// <summary>Half the map's side, metres; the motorways run every <see cref="Between"/> metres each way, a lamp every 16 m of each.</summary>
        const float Half = 39000f, Between = 3900f, LampStep = 16f;

        /// <summary>A lamp column's bounding sphere, as InstanceBounds makes it, metres.</summary>
        const float Radius = 8.5f;

        /// <summary>As StreetLampPresenter.DetailDistance and ChunkedInstances.RegionFrom.</summary>
        const float DetailDistance = 2000f, RegionFrom = 2000f;

        /// <summary>The column model's parts, each drawn as its own instanced mesh (by day: no glow, no pools).</summary>
        const int Parts = 3;

        const int Batch = 1023;

        static (List<float> x, List<float> z) Lamps()
        {
            var x = new List<float>();
            var z = new List<float>();
            for (float line = -Half + Between * 0.5f; line < Half; line += Between)
            {
                for (float along = -Half; along < Half; along += LampStep)
                {
                    // Both ways: east-west and north-south, a lamp each side staggered.
                    x.Add(along);
                    z.Add(line + 6f);
                    x.Add(line - 6f);
                    z.Add(along + LampStep * 0.5f);
                }
            }

            return (x, z);
        }

        struct Box
        {
            public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

            public static Box Around(float x, float z) => new Box
            {
                MinX = x - Radius, MinY = -Radius, MinZ = z - Radius, MaxX = x + Radius, MaxY = Radius, MaxZ = z + Radius,
            };

            public void Add(in Box b)
            {
                MinX = Math.Min(MinX, b.MinX);
                MinY = Math.Min(MinY, b.MinY);
                MinZ = Math.Min(MinZ, b.MinZ);
                MaxX = Math.Max(MaxX, b.MaxX);
                MaxY = Math.Max(MaxY, b.MaxY);
                MaxZ = Math.Max(MaxZ, b.MaxZ);
            }
        }

        /// <summary>A camera's frustum as six inward planes (a, b, c, d: inside where ax + by + cz + d >= 0) and its position.</summary>
        sealed class View
        {
            public readonly double[][] Planes = new double[6][];
            public readonly double X, Y, Z;

            public View(double x, double y, double z, double fx, double fy, double fz, double fovY, double aspect, double near, double far)
            {
                X = x;
                Y = y;
                Z = z;
                Normalise(ref fx, ref fy, ref fz);
                // Right and up: from the world's up, or north when looking straight down.
                double ux = 0, uy = 1, uz = 0;
                if (Math.Abs(fy) > 0.99)
                {
                    uy = 0;
                    uz = 1;
                }

                double rx = uy * fz - uz * fy, ry = uz * fx - ux * fz, rz = ux * fy - uy * fx;
                Normalise(ref rx, ref ry, ref rz);
                double vx = fy * rz - fz * ry, vy = fz * rx - fx * rz, vz = fx * ry - fy * rx;
                double tv = Math.Tan(fovY * 0.5), th = tv * aspect;
                Planes[0] = Plane(fx, fy, fz, x + fx * near, y + fy * near, z + fz * near);
                Planes[1] = Plane(-fx, -fy, -fz, x + fx * far, y + fy * far, z + fz * far);
                Planes[2] = Plane(fx * th + rx, fy * th + ry, fz * th + rz, x, y, z);
                Planes[3] = Plane(fx * th - rx, fy * th - ry, fz * th - rz, x, y, z);
                Planes[4] = Plane(fx * tv + vx, fy * tv + vy, fz * tv + vz, x, y, z);
                Planes[5] = Plane(fx * tv - vx, fy * tv - vy, fz * tv - vz, x, y, z);
            }

            static void Normalise(ref double x, ref double y, ref double z)
            {
                double l = Math.Sqrt(x * x + y * y + z * z);
                x /= l;
                y /= l;
                z /= l;
            }

            static double[] Plane(double nx, double ny, double nz, double px, double py, double pz)
            {
                Normalise(ref nx, ref ny, ref nz);
                return new[] { nx, ny, nz, -(nx * px + ny * py + nz * pz) };
            }

            /// <summary>As ViewCulling.InView: the box, widened by the shadow it may cast, meets the frustum.</summary>
            public bool InView(Box b)
            {
                float reach = Math.Min((b.MaxY - b.MinY) * 3f, 600f);
                b.MinX -= reach;
                b.MaxX += reach;
                b.MinZ -= reach;
                b.MaxZ += reach;
                foreach (double[] p in Planes)
                {
                    double px = p[0] >= 0 ? b.MaxX : b.MinX, py = p[1] >= 0 ? b.MaxY : b.MinY, pz = p[2] >= 0 ? b.MaxZ : b.MinZ;
                    if (p[0] * px + p[1] * py + p[2] * pz + p[3] < 0) return false;
                }

                return true;
            }

            public double Distance(in Box b)
            {
                double dx = Math.Max(0, Math.Max(b.MinX - X, X - b.MaxX));
                double dy = Math.Max(0, Math.Max(b.MinY - Y, Y - b.MaxY));
                double dz = Math.Max(0, Math.Max(b.MinZ - Z, Z - b.MaxZ));
                return Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
        }

        /// <summary>The lamps drawn in a frame, as ChunkedInstances.Draw picks them.</summary>
        static int Drawn(InstanceChunks chunks, Box[] chunkBoxes, Box[] regionBoxes, View view, float maxDistance, ref int batches)
        {
            int drawn = 0;
            for (int r = 0; r < chunks.Regions.Count; r++)
            {
                InstanceChunks.Region region = chunks.Regions[r];
                if (!view.InView(regionBoxes[r])) continue;
                double distance = view.Distance(regionBoxes[r]);
                if (distance > maxDistance) continue;
                if (distance > RegionFrom)
                {
                    drawn += region.Count;
                    batches += (region.Count + Batch - 1) / Batch;
                    continue;
                }

                for (int c = region.FirstChunk; c < region.FirstChunk + region.ChunkCount; c++)
                {
                    if (!view.InView(chunkBoxes[c]) || view.Distance(chunkBoxes[c]) > maxDistance) continue;
                    drawn += chunks.Chunks[c].Count;
                    batches += (chunks.Chunks[c].Count + Batch - 1) / Batch;
                }
            }

            return drawn;
        }

        /// <summary>What the presenter did every frame before: the bounds of every batch of every part worked out again, and every lamp copied out.</summary>
        static float BeforeFrame(List<float> x, List<float> z, float[] copy)
        {
            float sum = 0f;
            for (int part = 0; part < Parts; part++)
            {
                for (int start = 0; start < x.Count; start += Batch)
                {
                    int end = Math.Min(x.Count, start + Batch);
                    var box = Box.Around(x[start], z[start]);
                    for (int i = start; i < end; i++)
                    {
                        // InstanceBounds: the largest of the three column lengths, then the sphere's box.
                        float scale = Math.Max((float)Math.Sqrt(1f), Math.Max((float)Math.Sqrt(1f + part), (float)Math.Sqrt(1f)));
                        var b = Box.Around(x[i], z[i]);
                        b.MaxY *= scale;
                        box.Add(b);
                        copy[i % copy.Length] = x[i] + z[i];
                    }

                    sum += box.MaxX - box.MinX;
                }
            }

            return sum;
        }

        [Test]
        public void LampsOfA78KmMotorwayMapDrawnEachFrame()
        {
            (List<float> x, List<float> z) = Lamps();
            int n = x.Count;
            var chunks = new InstanceChunks();
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            chunks.Group(x, z, n);
            double groupMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            var chunkBoxes = new Box[chunks.Chunks.Count];
            for (int c = 0; c < chunks.Chunks.Count; c++)
            {
                InstanceChunks.Chunk chunk = chunks.Chunks[c];
                chunkBoxes[c] = Box.Around(x[chunks.Order[chunk.Start]], z[chunks.Order[chunk.Start]]);
                for (int k = chunk.Start; k < chunk.Start + chunk.Count; k++) chunkBoxes[c].Add(Box.Around(x[chunks.Order[k]], z[chunks.Order[k]]));
            }

            var regionBoxes = new Box[chunks.Regions.Count];
            for (int r = 0; r < chunks.Regions.Count; r++)
            {
                InstanceChunks.Region region = chunks.Regions[r];
                regionBoxes[r] = chunkBoxes[region.FirstChunk];
                for (int c = region.FirstChunk; c < region.FirstChunk + region.ChunkCount; c++) regionBoxes[r].Add(chunkBoxes[c]);
            }

            TestContext.Out.WriteLine(FormattableString.Invariant($"[lamps] {n} lamps in {chunks.Chunks.Count} chunks and {chunks.Regions.Count} regions, grouped in {groupMs:0.0} ms"));

            // A city view as the audit's close pictures take them: 300 m up, looking 30 degrees down, 12 km far plane;
            // and the whole map from straight above, as its overview pictures do.
            double down = 30.0 * Math.PI / 180.0;
            var views = new[]
            {
                ("street view", new View(1950, 300, -2000, 0, -Math.Sin(down), Math.Cos(down), 60 * Math.PI / 180, 16.0 / 9.0, 1.2, 12000)),
                ("whole map from above", new View(0, 70000, 0, 0, -1, 0, 60 * Math.PI / 180, 16.0 / 9.0, 50, 420000)),
            };

            var copy = new float[Batch];
            Benchmark.Result before = Benchmark.Measure("Lamps a frame, before #1124 (every lamp, bounds each frame)", 16.7, 2, 9, () => BeforeFrame(x, z, copy));
            foreach ((string name, View view) in views)
            {
                int columnBatches = 0, glowBatches = 0;
                int columns = Drawn(chunks, chunkBoxes, regionBoxes, view, DetailDistance, ref columnBatches);
                int glow = Drawn(chunks, chunkBoxes, regionBoxes, view, float.PositiveInfinity, ref glowBatches);
                Benchmark.Result after = Benchmark.Measure($"Lamps a frame, after #1124, {name}", 16.7, 2, 9, () =>
                {
                    int b = 0;
                    for (int part = 0; part < Parts; part++) Drawn(chunks, chunkBoxes, regionBoxes, view, DetailDistance, ref b);
                });
                TestContext.Out.WriteLine(
                    FormattableString.Invariant($"[lamps] {name}: before {n} columns x {Parts} parts in {Parts * ((n + Batch - 1) / Batch)} batches, every frame and shadow cascade; ") +
                    FormattableString.Invariant($"after {columns} columns ({100.0 * columns / n:0.0} %) in {columnBatches} batches a part, and at night {glow} glows in {glowBatches} batches; ") +
                    FormattableString.Invariant($"main thread {before.MedianMs:0.00} ms before, {after.MedianMs:0.000} ms after"));
                if (name == "street view")
                {
                    Assert.Less(columns, n / 20, "a street view draws the columns near it, not the map's");
                    Assert.Greater(columns, 0, "and does draw those");
                }
            }
        }
    }
}
