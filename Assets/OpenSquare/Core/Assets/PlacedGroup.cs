using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// A copy of a group of hand-placed props, trees and structures held by the
    /// props tool's copy (issue #706), Unity-free so it can be tested: each
    /// one's asset, its place from the group's middle, its heading and its size;
    /// with them the roads and tracks, utility lines and service buildings
    /// within the reach (<see cref="Road"/>, <see cref="Wire"/>, <see cref="Service"/>), and the
    /// utility facilities (<see cref="Facility"/>, issue #688). A saved blueprint (Core/Blueprints)
    /// becomes one of these to be turned, mirrored and put down.
    /// The group turns about its middle and mirrors across its north–south line,
    /// and is put down anywhere. Mirroring flips the layout and the headings; a
    /// model itself is not mirrored (a lamp's arm still reaches the same way from
    /// its post), nor is a road's cross-section (its lanes keep their sides, so
    /// traffic still keeps to its side of the road).
    /// </summary>
    public sealed class PlacedGroup
    {
        /// <summary>Most copies a group holds (PlaceAssetsCommand.MaxCopies).</summary>
        public const int MaxItems = 2000;

        /// <summary>Most road and track segments, utility lines and service buildings a copy holds: one command each when put down.</summary>
        public const int MaxPieces = 200;

        public readonly struct Item
        {
            /// <summary>The asset's full id (<c>core.europe-city/hedge</c>).</summary>
            public readonly string AssetId;

            /// <summary>Its place east (x) and north (z) of the group's middle, metres.</summary>
            public readonly float Dx, Dz;

            /// <summary>Degrees clockwise from north, 0 to 360.</summary>
            public readonly float Yaw;

            /// <summary>Its size against its model's (a painted tree's, issue #698); 1 for the model's own.</summary>
            public readonly float Size;

            public Item(string assetId, float dx, float dz, float yaw, float size = 1f)
            {
                AssetId = assetId;
                Dx = dx;
                Dz = dz;
                Yaw = yaw;
                Size = size;
            }
        }

        /// <summary>
        /// A road or track segment of the copy: its curve's four control points from the
        /// group's middle (x and z) and above the ground under each (y), how it meets the
        /// ground, and its cross-section, which the tool keeps as it found it.
        /// </summary>
        public readonly struct Road
        {
            /// <summary>Twelve numbers: x, height above the ground, z of each control point A, B, C, D.</summary>
            public readonly float[] Points;

            /// <summary>How it meets the ground (<c>RoadVerticalMode</c>), as a number.</summary>
            public readonly int Vertical;

            /// <summary>Its cross-section (<c>CrossSection</c>), held for the tool; never read here.</summary>
            public readonly object Section;

            public Road(float[] points, int vertical, object section)
            {
                Points = points;
                Vertical = vertical;
                Section = section;
            }
        }

        /// <summary>A utility line of the copy: its type, and its two ends from the group's middle (x, z) and above the ground (y).</summary>
        public readonly struct Wire
        {
            public readonly string Type;
            public readonly float Ax, Ay, Az, Bx, By, Bz;

            public Wire(string type, float ax, float ay, float az, float bx, float by, float bz)
            {
                Type = type;
                Ax = ax;
                Ay = ay;
                Az = az;
                Bx = bx;
                By = by;
                Bz = bz;
            }
        }

        /// <summary>A service building of the copy: the asset it shows (or its service), its place from the group's middle and its heading.</summary>
        public readonly struct Service
        {
            public readonly string Id;
            public readonly float Dx, Dz, Yaw;

            public Service(string id, float dx, float dz, float yaw)
            {
                Id = id;
                Dx = dx;
                Dz = dz;
                Yaw = yaw;
            }
        }

        /// <summary>A utility facility of the copy (a substation, a pump; issue #688): its type, its place from the group's middle, its height above the ground and its heading.</summary>
        public readonly struct Facility
        {
            public readonly string Type;
            public readonly float Dx, Dy, Dz, Yaw;

            public Facility(string type, float dx, float dy, float dz, float yaw)
            {
                Type = type;
                Dx = dx;
                Dy = dy;
                Dz = dz;
                Yaw = yaw;
            }
        }

        readonly List<Item> m_Items = new List<Item>();
        readonly List<Facility> m_Facilities = new List<Facility>();
        readonly List<Road> m_Roads = new List<Road>();
        readonly List<Wire> m_Wires = new List<Wire>();
        readonly List<Service> m_Services = new List<Service>();

        public IReadOnlyList<Item> Items => m_Items;

        public IReadOnlyList<Road> Roads => m_Roads;

        public IReadOnlyList<Wire> Wires => m_Wires;

        public IReadOnlyList<Service> Services => m_Services;

        public IReadOnlyList<Facility> Facilities => m_Facilities;

        /// <summary>Props, trees and placed buildings held.</summary>
        public int Count => m_Items.Count;

        /// <summary>Roads, tracks, utility lines, utility facilities and service buildings held.</summary>
        public int PieceCount => m_Roads.Count + m_Wires.Count + m_Services.Count + m_Facilities.Count;

        /// <summary>Whether it holds nothing at all.</summary>
        public bool IsEmpty => Count == 0 && PieceCount == 0;

        /// <summary>How far the group has been turned since it was picked up, degrees clockwise.</summary>
        public float Turned { get; private set; }

        /// <summary>Whether it is mirrored from how it was picked up.</summary>
        public bool Mirrored { get; private set; }

        /// <summary>Where the group's middle stood when it was copied, on the map (issue #688): a blueprint's picture is taken there.</summary>
        public float OriginX { get; private set; }

        /// <inheritdoc cref="OriginX"/>
        public float OriginZ { get; private set; }

        /// <summary>
        /// The group of the assets given, each its full id, map position and heading:
        /// its middle is the middle of their bounds, so it turns about where it looks
        /// centred. At most <see cref="MaxItems"/>, in the order given.
        /// </summary>
        public static PlacedGroup Of(IReadOnlyList<(string assetId, float x, float z, float yaw)> placed)
        {
            var sized = new List<(string assetId, float x, float z, float yaw, float size)>();
            if (placed != null)
            {
                foreach ((string assetId, float x, float z, float yaw) in placed) sized.Add((assetId, x, z, yaw, 1f));
            }

            return Of(sized, null, null, null);
        }

        /// <summary>
        /// The group of the assets given (each its full id, map position, heading and size),
        /// with the road and track segments (twelve numbers each: x, height above the ground,
        /// z of A, B, C, D on the map), utility lines (type, then both ends' x, height, z) and
        /// service buildings (id, x, z, heading) given; any list may be null. Its middle is the
        /// middle of the bounds of every place, every curve's ends and every line's ends.
        /// At most <see cref="MaxItems"/> assets and <see cref="MaxPieces"/> of the rest, in the
        /// order given; a road with other than twelve numbers is left out.
        /// </summary>
        public static PlacedGroup Of(IReadOnlyList<(string assetId, float x, float z, float yaw, float size)> placed,
            IReadOnlyList<(float[] points, int vertical, object section)> roads,
            IReadOnlyList<(string type, float ax, float ay, float az, float bx, float by, float bz)> wires,
            IReadOnlyList<(string id, float x, float z, float yaw)> services) => Of(placed, roads, wires, services, null);

        /// <summary>
        /// As the other <c>Of</c>, with the utility facilities given too (type, x, height above the
        /// ground, z, heading; issue #688), which count among the <see cref="MaxPieces"/>.
        /// </summary>
        public static PlacedGroup Of(IReadOnlyList<(string assetId, float x, float z, float yaw, float size)> placed,
            IReadOnlyList<(float[] points, int vertical, object section)> roads,
            IReadOnlyList<(string type, float ax, float ay, float az, float bx, float by, float bz)> wires,
            IReadOnlyList<(string id, float x, float z, float yaw)> services,
            IReadOnlyList<(string type, float x, float y, float z, float yaw)> facilities)
        {
            var g = new PlacedGroup();
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            void Grow(float x, float z)
            {
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z);
                maxZ = Math.Max(maxZ, z);
            }

            int items = Math.Min(placed?.Count ?? 0, MaxItems);
            for (int i = 0; i < items; i++) Grow(placed[i].x, placed[i].z);
            var roadList = new List<(float[] points, int vertical, object section)>();
            var wireList = new List<(string type, float ax, float ay, float az, float bx, float by, float bz)>();
            var serviceList = new List<(string id, float x, float z, float yaw)>();
            var facilityList = new List<(string type, float x, float y, float z, float yaw)>();
            int pieces = 0;
            if (roads != null)
            {
                foreach (var r in roads)
                {
                    if (pieces >= MaxPieces) break;
                    if (r.points == null || r.points.Length != 12) continue;
                    roadList.Add(r);
                    pieces++;
                    Grow(r.points[0], r.points[2]);
                    Grow(r.points[9], r.points[11]);
                }
            }

            if (wires != null)
            {
                foreach (var w in wires)
                {
                    if (pieces >= MaxPieces) break;
                    if (string.IsNullOrEmpty(w.type)) continue;
                    wireList.Add(w);
                    pieces++;
                    Grow(w.ax, w.az);
                    Grow(w.bx, w.bz);
                }
            }

            if (services != null)
            {
                foreach (var s in services)
                {
                    if (pieces >= MaxPieces) break;
                    if (string.IsNullOrEmpty(s.id)) continue;
                    serviceList.Add(s);
                    pieces++;
                    Grow(s.x, s.z);
                }
            }

            if (facilities != null)
            {
                foreach (var f in facilities)
                {
                    if (pieces >= MaxPieces) break;
                    if (string.IsNullOrEmpty(f.type)) continue;
                    facilityList.Add(f);
                    pieces++;
                    Grow(f.x, f.z);
                }
            }

            if (items == 0 && pieces == 0) return g;
            float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            g.OriginX = cx;
            g.OriginZ = cz;
            for (int i = 0; i < items; i++)
            {
                g.m_Items.Add(new Item(placed[i].assetId, placed[i].x - cx, placed[i].z - cz, Wrap(placed[i].yaw), placed[i].size > 0f ? placed[i].size : 1f));
            }

            foreach ((float[] points, int vertical, object section) in roadList)
            {
                var p = new float[12];
                for (int k = 0; k < 4; k++)
                {
                    p[k * 3] = points[k * 3] - cx;
                    p[k * 3 + 1] = points[k * 3 + 1];
                    p[k * 3 + 2] = points[k * 3 + 2] - cz;
                }

                g.m_Roads.Add(new Road(p, vertical, section));
            }

            foreach (var w in wireList) g.m_Wires.Add(new Wire(w.type, w.ax - cx, w.ay, w.az - cz, w.bx - cx, w.by, w.bz - cz));
            foreach (var s in serviceList) g.m_Services.Add(new Service(s.id, s.x - cx, s.z - cz, Wrap(s.yaw)));
            foreach (var f in facilityList) g.m_Facilities.Add(new Facility(f.type, f.x - cx, f.y, f.z - cz, Wrap(f.yaw)));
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
                m_Items[i] = new Item(it.AssetId, x, z, Wrap(it.Yaw + degrees), it.Size);
            }

            for (int i = 0; i < m_Roads.Count; i++)
            {
                Road r = m_Roads[i];
                var p = new float[12];
                for (int k = 0; k < 4; k++)
                {
                    float x = r.Points[k * 3], z = r.Points[k * 3 + 2];
                    p[k * 3] = x * cos + z * sin;
                    p[k * 3 + 1] = r.Points[k * 3 + 1];
                    p[k * 3 + 2] = -x * sin + z * cos;
                }

                m_Roads[i] = new Road(p, r.Vertical, r.Section);
            }

            for (int i = 0; i < m_Wires.Count; i++)
            {
                Wire w = m_Wires[i];
                m_Wires[i] = new Wire(w.Type, w.Ax * cos + w.Az * sin, w.Ay, -w.Ax * sin + w.Az * cos, w.Bx * cos + w.Bz * sin, w.By, -w.Bx * sin + w.Bz * cos);
            }

            for (int i = 0; i < m_Services.Count; i++)
            {
                Service s = m_Services[i];
                m_Services[i] = new Service(s.Id, s.Dx * cos + s.Dz * sin, -s.Dx * sin + s.Dz * cos, Wrap(s.Yaw + degrees));
            }

            for (int i = 0; i < m_Facilities.Count; i++)
            {
                Facility f = m_Facilities[i];
                m_Facilities[i] = new Facility(f.Type, f.Dx * cos + f.Dz * sin, f.Dy, -f.Dx * sin + f.Dz * cos, Wrap(f.Yaw + degrees));
            }

            Turned = Wrap(Turned + degrees);
        }

        /// <summary>Mirrors the group across its north–south line: east becomes west, and each heading turns the other way from north.</summary>
        public void Mirror()
        {
            for (int i = 0; i < m_Items.Count; i++)
            {
                Item it = m_Items[i];
                m_Items[i] = new Item(it.AssetId, -it.Dx, it.Dz, Wrap(-it.Yaw), it.Size);
            }

            for (int i = 0; i < m_Roads.Count; i++)
            {
                Road r = m_Roads[i];
                var p = (float[])r.Points.Clone();
                for (int k = 0; k < 4; k++) p[k * 3] = -p[k * 3];
                m_Roads[i] = new Road(p, r.Vertical, r.Section);
            }

            for (int i = 0; i < m_Wires.Count; i++)
            {
                Wire w = m_Wires[i];
                m_Wires[i] = new Wire(w.Type, -w.Ax, w.Ay, w.Az, -w.Bx, w.By, w.Bz);
            }

            for (int i = 0; i < m_Services.Count; i++)
            {
                Service s = m_Services[i];
                m_Services[i] = new Service(s.Id, -s.Dx, s.Dz, Wrap(-s.Yaw));
            }

            for (int i = 0; i < m_Facilities.Count; i++)
            {
                Facility f = m_Facilities[i];
                m_Facilities[i] = new Facility(f.Type, -f.Dx, f.Dy, f.Dz, Wrap(-f.Yaw));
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
            foreach (var b in SizedBatches(cx, cz)) batches.Add((b.assetId, b.points, b.yaws));
            return batches;
        }

        /// <summary><see cref="Batches"/> with each copy's size (issue #698): a painted wood copied keeps its trees' sizes.</summary>
        public List<(string assetId, List<(float x, float z)> points, List<float> yaws, List<float> sizes)> SizedBatches(float cx, float cz)
        {
            var batches = new List<(string assetId, List<(float x, float z)> points, List<float> yaws, List<float> sizes)>();
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Item it in m_Items)
            {
                if (string.IsNullOrEmpty(it.AssetId)) continue;
                if (!index.TryGetValue(it.AssetId, out int b))
                {
                    b = batches.Count;
                    index[it.AssetId] = b;
                    batches.Add((it.AssetId, new List<(float x, float z)>(), new List<float>(), new List<float>()));
                }

                batches[b].points.Add((cx + it.Dx, cz + it.Dz));
                batches[b].yaws.Add(it.Yaw);
                batches[b].sizes.Add(it.Size);
            }

            return batches;
        }

        /// <summary>A road's twelve numbers with the group's middle at (<paramref name="cx"/>, <paramref name="cz"/>): x and z on the map, y still above the ground.</summary>
        public static float[] RoadAt(in Road road, float cx, float cz)
        {
            var p = (float[])road.Points.Clone();
            for (int k = 0; k < 4; k++)
            {
                p[k * 3] += cx;
                p[k * 3 + 2] += cz;
            }

            return p;
        }

        static float Wrap(float degrees)
        {
            float d = degrees % 360f;
            if (d < 0f) d += 360f;
            return d >= 360f ? 0f : d;
        }
    }
}
