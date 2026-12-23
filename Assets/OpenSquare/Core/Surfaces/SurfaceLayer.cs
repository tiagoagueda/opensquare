using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>
    /// Everything painted and laid on the city's surfaces (docs/SURFACES.md, #702): paint, plazas,
    /// stamps, and the road markings to come. One ordered list, found by place, by road and by
    /// number; it knows which 256 m chunks changed, so only those are drawn again. Simulation
    /// state: changed by commands and saved (<c>surfaces.layer</c>). Unity-free.
    /// </summary>
    public sealed class SurfaceLayer
    {
        /// <summary>The layout <see cref="Write"/> writes (the save section's version).</summary>
        public const int Layout = 1;

        /// <summary>Side of a drawing chunk, metres. An item is drawn whole in the chunk its middle is in.</summary>
        public const float ChunkMetres = 256f;

        /// <summary>The most steps overlapping items are lifted by; more than this at one place may flicker.</summary>
        public const int MaxLevel = 12;

        const float CellMetres = 64f;

        readonly SortedDictionary<uint, SurfaceItem> m_Items = new SortedDictionary<uint, SurfaceItem>();
        readonly Dictionary<int2, List<SurfaceItem>> m_Cells = new Dictionary<int2, List<SurfaceItem>>();
        readonly Dictionary<ulong, List<SurfaceItem>> m_OnSegment = new Dictionary<ulong, List<SurfaceItem>>();
        readonly Dictionary<ulong, List<SurfaceItem>> m_AtNode = new Dictionary<ulong, List<SurfaceItem>>();
        readonly Dictionary<int2, HashSet<uint>> m_Chunks = new Dictionary<int2, HashSet<uint>>();
        readonly Dictionary<int2, uint> m_Changed = new Dictionary<int2, uint>();
        uint m_NextId = 1;

        /// <summary>By number, the oldest first.</summary>
        public IReadOnlyCollection<SurfaceItem> Items => m_Items.Values;

        public int Count => m_Items.Count;
        public bool IsFull => m_Items.Count >= SurfaceRules.MaxItems || m_NextId == uint.MaxValue;

        /// <summary>Goes up at every change.</summary>
        public uint Version { get; private set; } = 1;

        /// <summary>How many items lie on roads and junctions.</summary>
        public int Anchored { get; private set; }

        /// <summary>Goes up when a walkable item (a plaza) comes, goes or changes.</summary>
        public uint WalkableVersion { get; private set; }

        public void Clear()
        {
            Version++;
            foreach (int2 chunk in m_Chunks.Keys) m_Changed[chunk] = Version;
            if (HasWalkable()) WalkableVersion++;
            m_Items.Clear();
            m_Cells.Clear();
            m_OnSegment.Clear();
            m_AtNode.Clear();
            m_Chunks.Clear();
            Anchored = 0;
            m_NextId = 1;
        }

        bool HasWalkable()
        {
            foreach (SurfaceItem item in m_Items.Values)
            {
                if (SurfaceKinds.Has(item, SurfaceEffects.Walkable)) return true;
            }

            return false;
        }

        public SurfaceItem Get(uint id) => m_Items.TryGetValue(id, out SurfaceItem item) ? item : null;

        /// <summary>Lays an item (its <see cref="SurfaceItem.World"/> set: <see cref="SurfaceAnchoring.Place"/>) and gives it its number; 0 when the layer is full.</summary>
        public uint Add(SurfaceItem item)
        {
            if (IsFull) return 0;
            item.Id = m_NextId++;
            Put(item);
            return item.Id;
        }

        /// <summary>Puts another item in the place of one, under the same number. False when there is no such item.</summary>
        public bool Replace(uint id, SurfaceItem item)
        {
            if (!m_Items.TryGetValue(id, out SurfaceItem old)) return false;
            Take(old);
            item.Id = id;
            Put(item);
            return true;
        }

        public bool Remove(uint id)
        {
            if (!m_Items.TryGetValue(id, out SurfaceItem item)) return false;
            Take(item);
            return true;
        }

        void Put(SurfaceItem item)
        {
            item.World ??= item.Points;
            Version++;
            m_Items.Add(item.Id, item);
            foreach (int2 cell in Cells(item.Bounds()))
            {
                if (!m_Cells.TryGetValue(cell, out List<SurfaceItem> there)) m_Cells[cell] = there = new List<SurfaceItem>();
                there.Add(item);
            }

            if (Holder(item) is Dictionary<ulong, List<SurfaceItem>> holder)
            {
                Anchored++;
                if (!holder.TryGetValue(item.Anchor.Target, out List<SurfaceItem> there)) holder[item.Anchor.Target] = there = new List<SurfaceItem>();
                there.Add(item);
            }

            int2 chunk = ChunkOf(item);
            if (!m_Chunks.TryGetValue(chunk, out HashSet<uint> ids)) m_Chunks[chunk] = ids = new HashSet<uint>();
            ids.Add(item.Id);
            m_Changed[chunk] = Version;
            if (SurfaceKinds.Has(item, SurfaceEffects.Walkable)) WalkableVersion++;
            Settle(item);
        }

        void Take(SurfaceItem item)
        {
            Version++;
            m_Items.Remove(item.Id);
            foreach (int2 cell in Cells(item.Bounds()))
            {
                if (m_Cells.TryGetValue(cell, out List<SurfaceItem> there) && there.Remove(item) && there.Count == 0) m_Cells.Remove(cell);
            }

            if (Holder(item) is Dictionary<ulong, List<SurfaceItem>> holder)
            {
                Anchored--;
                if (holder.TryGetValue(item.Anchor.Target, out List<SurfaceItem> there) && there.Remove(item) && there.Count == 0) holder.Remove(item.Anchor.Target);
            }

            int2 chunk = ChunkOf(item);
            if (m_Chunks.TryGetValue(chunk, out HashSet<uint> ids) && ids.Remove(item.Id) && ids.Count == 0) m_Chunks.Remove(chunk);
            m_Changed[chunk] = Version;
            if (SurfaceKinds.Has(item, SurfaceEffects.Walkable)) WalkableVersion++;
        }

        Dictionary<ulong, List<SurfaceItem>> Holder(SurfaceItem item) => item.Anchor.Kind switch
        {
            SurfaceAnchorKind.Segment => m_OnSegment,
            SurfaceAnchorKind.Node => m_AtNode,
            _ => null,
        };

        /// <summary>Lifts an item above what it overlaps, and lifts what lies over it in turn.</summary>
        void Settle(SurfaceItem item)
        {
            item.Level = 0;
            var near = new List<SurfaceItem>();
            Overlapping(item, near);
            foreach (SurfaceItem other in near)
            {
                if (item.Over(other)) item.Level = math.max(item.Level, Above(item, other));
            }

            var lifted = new Queue<SurfaceItem>();
            lifted.Enqueue(item);
            while (lifted.Count > 0)
            {
                SurfaceItem under = lifted.Dequeue();
                Overlapping(under, near);
                foreach (SurfaceItem over in near)
                {
                    if (!over.Over(under)) continue;
                    int level = Above(over, under);
                    if (over.Level >= level) continue;
                    over.Level = level;
                    m_Changed[ChunkOf(over)] = Version;
                    lifted.Enqueue(over);
                }
            }
        }

        /// <summary>The level that puts one item over another; stamps are see-through and share theirs.</summary>
        static int Above(SurfaceItem over, SurfaceItem under) =>
            over.Kind == SurfaceKind.Stamp && under.Kind == SurfaceKind.Stamp ? under.Level : math.min(MaxLevel, under.Level + 1);

        void Overlapping(SurfaceItem item, List<SurfaceItem> into)
        {
            float4 box = item.Bounds();
            InRect(box, into);
            bool onRoad = item.Anchor.Kind != SurfaceAnchorKind.Ground;
            into.RemoveAll(o => ReferenceEquals(o, item) || o.Anchor.Kind != SurfaceAnchorKind.Ground != onRoad || !SurfaceGeometry.Overlap(Outline(o), Outline(item)));
        }

        static IReadOnlyList<float2> Outline(SurfaceItem item)
        {
            if (item.Kind == SurfaceKind.Area || item.Kind == SurfaceKind.Plaza) return item.World;
            if (item.Kind == SurfaceKind.Strip && item.Anchor.Kind == SurfaceAnchorKind.Ground)
            {
                // Its own shape, so strips side by side at an angle are not lifted over one another.
                List<float2> band = SurfaceGeometry.BandOutline(item.World, item.Width);
                if (band.Count > 0) return band;
            }

            float4 b = item.Bounds();
            return new[] { b.xy, new float2(b.z, b.y), b.zw, new float2(b.x, b.w) };
        }

        static IEnumerable<int2> Cells(float4 box)
        {
            int2 lo = CellAt(box.xy, CellMetres), hi = CellAt(box.zw, CellMetres);
            for (int z = lo.y; z <= hi.y; z++)
            {
                for (int x = lo.x; x <= hi.x; x++) yield return new int2(x, z);
            }
        }

        static int2 CellAt(float2 p, float side) => new int2((int)math.floor(p.x / side), (int)math.floor(p.y / side));

        /// <summary>The items whose box touches a box on the map (min x, min z, max x, max z), by number.</summary>
        public void InRect(float4 box, List<SurfaceItem> into)
        {
            into.Clear();
            var seen = new HashSet<uint>();
            foreach (int2 cell in Cells(box))
            {
                if (!m_Cells.TryGetValue(cell, out List<SurfaceItem> there)) continue;
                foreach (SurfaceItem item in there)
                {
                    float4 b = item.Bounds();
                    if (b.x <= box.z && b.z >= box.x && b.y <= box.w && b.w >= box.y && seen.Add(item.Id)) into.Add(item);
                }
            }

            into.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        static readonly SurfaceItem[] s_None = new SurfaceItem[0];

        /// <summary>What is painted on a road segment, and at a junction, by persistent id.</summary>
        public IReadOnlyList<SurfaceItem> OnSegment(ulong segment) => m_OnSegment.TryGetValue(segment, out List<SurfaceItem> there) ? there : s_None;
        public IReadOnlyList<SurfaceItem> AtNode(ulong node) => m_AtNode.TryGetValue(node, out List<SurfaceItem> there) ? there : s_None;

        /// <summary>The items people walk across, by number.</summary>
        public List<SurfaceItem> Walkable()
        {
            var walkable = new List<SurfaceItem>();
            foreach (SurfaceItem item in m_Items.Values)
            {
                if (SurfaceKinds.Has(item, SurfaceEffects.Walkable)) walkable.Add(item);
            }

            return walkable;
        }

        /// <summary>The topmost item under a place, or null.</summary>
        public SurfaceItem Pick(float2 at, float slack = 0.3f)
        {
            SurfaceItem top = null;
            var near = new List<SurfaceItem>();
            InRect(new float4(at.x - slack, at.y - slack, at.x + slack, at.y + slack), near);
            foreach (SurfaceItem item in near)
            {
                if ((top == null || item.Over(top)) && (SurfaceKinds.Of(item.Kind)?.Hit(item, at, slack) ?? false)) top = item;
            }

            return top;
        }

        /// <summary>The chunk an item is drawn in.</summary>
        public static int2 ChunkOf(SurfaceItem item)
        {
            float4 b = item.Bounds();
            return CellAt((b.xy + b.zw) * 0.5f, ChunkMetres);
        }

        /// <summary>The chunks with something in them.</summary>
        public IEnumerable<int2> Chunks => m_Chunks.Keys;

        /// <summary>The items drawn in a chunk, in drawing order: what lies under comes first.</summary>
        public List<SurfaceItem> InChunk(int2 chunk)
        {
            var items = new List<SurfaceItem>();
            if (m_Chunks.TryGetValue(chunk, out HashSet<uint> ids))
            {
                foreach (uint id in ids) items.Add(m_Items[id]);
                items.Sort((a, b) => a.Over(b) ? 1 : b.Over(a) ? -1 : 0);
            }

            return items;
        }

        /// <summary>The chunks changed after <paramref name="version"/> (0 for every one there is), emptied ones too.</summary>
        public void ChangedSince(uint version, List<int2> into)
        {
            into.Clear();
            foreach (KeyValuePair<int2, uint> c in m_Changed)
            {
                if (c.Value > version) into.Add(c.Key);
            }
        }

        public void Write(BinaryWriter w)
        {
            w.Write(m_NextId);
            var keys = new List<string>();
            var numbers = new Dictionary<string, ushort>();
            foreach (SurfaceItem item in m_Items.Values)
            {
                string key = item.Material ?? string.Empty;
                if (numbers.ContainsKey(key)) continue;
                numbers.Add(key, (ushort)keys.Count);
                keys.Add(key);
            }

            w.Write(keys.Count);
            foreach (string key in keys) w.Write(key);
            w.Write(m_Items.Count);
            foreach (SurfaceItem item in m_Items.Values)
            {
                w.Write(item.Id);
                w.Write((byte)item.Kind);
                w.Write(numbers[item.Material ?? string.Empty]);
                w.Write(item.Layer);
                w.Write((byte)item.Anchor.Kind);
                w.Write(item.Anchor.Target);
                w.Write(item.Points.Length);
                Write(w, item.Points);
                if (item.Anchor.Kind != SurfaceAnchorKind.Ground)
                {
                    Write(w, item.World);
                    w.Write(item.WorldYaw);
                }

                w.Write(item.Width);
                w.Write(item.Yaw);
                w.Write(item.Scale);
                w.Write(item.Text ?? string.Empty);
                w.Write(item.Params.x);
                w.Write(item.Params.y);
                w.Write(item.Params.z);
                w.Write(item.Params.w);
                w.Write(item.Flags);
                w.Write(item.BuiltMs);
                w.Write(item.CostCents);
            }
        }

        public void Read(BinaryReader r)
        {
            Clear();
            uint next = r.ReadUInt32();
            if (next == 0) throw new InvalidDataException("The save is damaged (the painted surfaces' next number).");
            var keys = new string[BoundedRead.Count(r, 1, ushort.MaxValue + 1, "the surfaces' materials")];
            for (int i = 0; i < keys.Length; i++) keys[i] = BoundedRead.String(r, 1024);
            int count = BoundedRead.Count(r, 76, SurfaceRules.MaxItems, "the painted surfaces");
            for (int i = 0; i < count; i++)
            {
                var item = new SurfaceItem { Id = r.ReadUInt32(), Kind = (SurfaceKind)r.ReadByte() };
                int key = r.ReadUInt16();
                item.Layer = r.ReadByte();
                var on = (SurfaceAnchorKind)r.ReadByte();
                item.Anchor = new SurfaceAnchor(on, r.ReadUInt64());
                if (item.Id == 0 || item.Id >= next || m_Items.ContainsKey(item.Id) || key >= keys.Length || on > SurfaceAnchorKind.Node)
                {
                    throw new InvalidDataException("The save is damaged (a painted surface's number).");
                }

                item.Material = keys[key];
                int points = BoundedRead.Count(r, 8, SurfaceRules.MaxPoints, "a painted surface");
                if (points == 0) throw new InvalidDataException("The save is damaged (a painted surface without a place).");
                item.Points = Points(r, points);
                item.World = item.Points;
                bool anchored = on != SurfaceAnchorKind.Ground;
                if (anchored)
                {
                    BoundedRead.Check(r, points, 8, SurfaceRules.MaxPoints, "a painted surface");
                    item.World = Points(r, points);
                    item.WorldYaw = Finite(r);
                }

                item.Width = Finite(r);
                item.Yaw = Finite(r);
                if (!anchored) item.WorldYaw = item.Yaw;
                item.Scale = Finite(r);
                item.Text = BoundedRead.String(r, 4096);
                item.Params = new float4(Finite(r), Finite(r), Finite(r), Finite(r));
                item.Flags = r.ReadUInt16();
                item.BuiltMs = r.ReadInt64();
                item.CostCents = r.ReadInt64();
                float4 box = item.Bounds();
                if (box.z - box.x > MaxBox || box.w - box.y > MaxBox || math.abs(box.x) > MaxPlace || math.abs(box.y) > MaxPlace)
                {
                    throw new InvalidDataException("The save is damaged (a painted surface's size).");
                }

                Put(item);
            }

            m_NextId = next;
        }

        // Wider than anything the rules allow, so a road stretched under its paint still loads.
        const float MaxBox = 8_000f, MaxPlace = 10_000_000f;

        static void Write(BinaryWriter w, float2[] points)
        {
            foreach (float2 p in points)
            {
                w.Write(p.x);
                w.Write(p.y);
            }
        }

        static float2[] Points(BinaryReader r, int count)
        {
            var points = new float2[count];
            for (int i = 0; i < count; i++) points[i] = new float2(Finite(r), Finite(r));
            return points;
        }

        static float Finite(BinaryReader r)
        {
            float f = r.ReadSingle();
            if (float.IsNaN(f) || float.IsInfinity(f)) throw new InvalidDataException("The save is damaged (a painted surface's place).");
            return f;
        }
    }
}
