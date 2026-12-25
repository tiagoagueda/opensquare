using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The player's ground (layer 1 and the detail layer) over an area as it was at one moment, to put back when what
    /// was built there since is taken back within the same command (issue #1595: a preset refused after its own track
    /// was laid). Kept in memory only.
    /// </summary>
    public sealed class GroundKept
    {
        readonly TerrainMap m_Map;
        readonly uint m_Revision;
        readonly float4 m_Area;
        readonly Dictionary<int2, float[]> m_Coarse = new Dictionary<int2, float[]>();
        readonly Dictionary<int2, DetailTile> m_Detail = new Dictionary<int2, DetailTile>();
        readonly int2 m_CoarseLo, m_CoarseHi, m_DetailLo, m_DetailHi;

        /// <summary>Keeps the ground of <paramref name="map"/> over an area (min.xy, max.xy, world X/Z), whole tiles of it.</summary>
        public GroundKept(TerrainMap map, float2 min, float2 max)
        {
            m_Map = map;
            m_Revision = map.DeltaRevision;
            m_Area = new float4(min, max);
            MapDefinition d = map.Definition;
            m_CoarseLo = (int2)math.floor((min - d.Min) / (d.CellSize * HeightTile.Size));
            m_CoarseHi = (int2)math.floor((max - d.Min) / (d.CellSize * HeightTile.Size));
            var corner = new float2(map.Detail.MinX, map.Detail.MinZ);
            m_DetailLo = (int2)math.floor((min - corner) / TerrainDetail.TileSize);
            m_DetailHi = (int2)math.floor((max - corner) / TerrainDetail.TileSize);
            foreach (KeyValuePair<int2, float[]> tile in map.DeltaTiles)
            {
                if (In(tile.Key, m_CoarseLo, m_CoarseHi)) m_Coarse[tile.Key] = (float[])tile.Value.Clone();
            }

            foreach (DetailTile tile in map.Detail.Tiles)
            {
                var key = new int2(tile.X, tile.Z);
                if (In(key, m_DetailLo, m_DetailHi)) m_Detail[key] = new DetailTile(tile.X, tile.Z, Copy(tile.Root));
            }
        }

        static bool In(int2 key, int2 lo, int2 hi) => math.all(key >= lo) && math.all(key <= hi);

        static DetailTile.Node Copy(DetailTile.Node node)
        {
            DetailBlock leaf = node.Leaf == null ? null : new DetailBlock(node.Leaf.X, node.Leaf.Z, node.Leaf.Size, node.Leaf.Spacing, (float[])node.Leaf.Residuals.Clone());
            var copy = new DetailTile.Node(node.X, node.Z, node.Size, leaf);
            if (node.Children == null) return copy;
            copy.Children = new DetailTile.Node[node.Children.Length];
            for (int i = 0; i < copy.Children.Length; i++) copy.Children[i] = Copy(node.Children[i]);
            return copy;
        }

        /// <summary>Puts the ground back as it was kept; false when nothing has changed since. Once only: the tiles kept go into the map.</summary>
        public bool PutBack()
        {
            if (m_Map.DeltaRevision == m_Revision) return false;
            var now = new List<int2>();
            foreach (KeyValuePair<int2, float[]> tile in m_Map.DeltaTiles)
            {
                if (In(tile.Key, m_CoarseLo, m_CoarseHi) && !m_Coarse.ContainsKey(tile.Key)) now.Add(tile.Key);
            }

            foreach (int2 key in now) m_Map.SetDeltaTile(key, new float[HeightTile.Size * HeightTile.Size]); // dropped as it is committed
            foreach (KeyValuePair<int2, float[]> tile in m_Coarse) m_Map.SetDeltaTile(tile.Key, tile.Value);

            now.Clear();
            foreach (DetailTile tile in m_Map.Detail.Tiles)
            {
                var key = new int2(tile.X, tile.Z);
                if (In(key, m_DetailLo, m_DetailHi) && !m_Detail.ContainsKey(key)) now.Add(key);
            }

            foreach (int2 key in now) m_Map.Detail.PutTile(new DetailTile(key.x, key.y)); // flat: dropped as it is committed
            foreach (DetailTile tile in m_Detail.Values) m_Map.Detail.PutTile(tile);
            m_Map.CommitDeltas(m_Area);
            return true;
        }
    }
}
