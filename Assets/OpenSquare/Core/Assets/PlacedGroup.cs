using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// A copy of a group of hand-placed props, trees and structures held by the
    /// props tool's copy (issue #706), Unity-free so it can be tested: each
    /// one's asset, its place from the group's middle and its heading. The group
    /// turns about its middle and mirrors across its north–south line, and is put
    /// down anywhere. Mirroring flips the layout and the headings; a model itself
    /// is not mirrored (a lamp's arm still reaches the same way from its post).
    /// </summary>
    public sealed class PlacedGroup
    {
        /// <summary>Most copies a group holds (PlaceAssetsCommand.MaxCopies).</summary>
        public const int MaxItems = 2000;

        public readonly struct Item
        {
            /// <summary>The asset's full id (<c>core.europe-city/hedge</c>).</summary>
            public readonly string AssetId;

            /// <summary>Its place east (x) and north (z) of the group's middle, metres.</summary>
            public readonly float Dx, Dz;

            /// <summary>Degrees clockwise from north, 0 to 360.</summary>
            public readonly float Yaw;

            public Item(string assetId, float dx, float dz, float yaw)
            {
                AssetId = assetId;
                Dx = dx;
                Dz = dz;
                Yaw = yaw;
            }
        }

        readonly List<Item> m_Items = new List<Item>();

        public IReadOnlyList<Item> Items => m_Items;

        public int Count => m_Items.Count;

        /// <summary>How far the group has been turned since it was picked up, degrees clockwise.</summary>
        public float Turned { get; private set; }

        /// <summary>Whether it is mirrored from how it was picked up.</summary>
        public bool Mirrored { get; private set; }

        /// <summary>
        /// The group of the assets given, each its full id, map position and heading:
        /// its middle is the middle of their bounds, so it turns about where it looks
        /// centred. At most <see cref="MaxItems"/>, in the order given.
        /// </summary>
        public static PlacedGroup Of(IReadOnlyList<(string assetId, float x, float z, float yaw)> placed)
        {
            var g = new PlacedGroup();
            if (placed == null || placed.Count == 0) return g;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            int n = Math.Min(placed.Count, MaxItems);
            for (int i = 0; i < n; i++)
            {
                minX = Math.Min(minX, placed[i].x);
                maxX = Math.Max(maxX, placed[i].x);
                minZ = Math.Min(minZ, placed[i].z);
                maxZ = Math.Max(maxZ, placed[i].z);
            }

            float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                g.m_Items.Add(new Item(placed[i].assetId, placed[i].x - cx, placed[i].z - cz, Wrap(placed[i].yaw)));
            }

            return g;
        }

        /// <summary>Turns the group about its middle, <paramref name="degrees"/> clockwise seen from above.</summary>
        public void Turn(float degrees)
        {
            double t = degrees * Math.PI / 180.0;
            float cos = (float)Math.Cos(t), sin = (float)Math.Sin(t);
            for (int i = 0; i < m_Items.Count; i++)
            {
                Item it = m_Items[i];
                float x = it.Dx * cos + it.Dz * sin;
                float z = -it.Dx * sin + it.Dz * cos;
                m_Items[i] = new Item(it.AssetId, x, z, Wrap(it.Yaw + degrees));
            }

            Turned = Wrap(Turned + degrees);
        }

        /// <summary>Mirrors the group across its north–south line: east becomes west, and each heading turns the other way from north.</summary>
        public void Mirror()
        {
            for (int i = 0; i < m_Items.Count; i++)
            {
                Item it = m_Items[i];
                m_Items[i] = new Item(it.AssetId, -it.Dx, it.Dz, Wrap(-it.Yaw));
            }

            Mirrored = !Mirrored;
        }

        /// <summary>Where each item stands with the group's middle at (<paramref name="cx"/>, <paramref name="cz"/>), in the group's order.</summary>
        public List<(string assetId, float x, float z, float yaw)> At(float cx, float cz)
        {
            var list = new List<(string assetId, float x, float z, float yaw)>(m_Items.Count);
            foreach (Item it in m_Items) list.Add((it.AssetId, cx + it.Dx, cz + it.Dz, it.Yaw));
            return list;
        }

        /// <summary>
        /// The copies put down with the middle at (<paramref name="cx"/>, <paramref name="cz"/>),
        /// one batch per asset in the order each first appears, for one place command each.
        /// </summary>
        public List<(string assetId, List<(float x, float z)> points, List<float> yaws)> Batches(float cx, float cz)
        {
            var batches = new List<(string assetId, List<(float x, float z)> points, List<float> yaws)>();
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Item it in m_Items)
            {
                if (string.IsNullOrEmpty(it.AssetId)) continue;
                if (!index.TryGetValue(it.AssetId, out int b))
                {
                    b = batches.Count;
                    index[it.AssetId] = b;
                    batches.Add((it.AssetId, new List<(float x, float z)>(), new List<float>()));
                }

                batches[b].points.Add((cx + it.Dx, cz + it.Dz));
                batches[b].yaws.Add(it.Yaw);
            }

            return batches;
        }

        static float Wrap(float degrees)
        {
            float d = degrees % 360f;
            if (d < 0f) d += 360f;
            return d >= 360f ? 0f : d;
        }
    }
}
