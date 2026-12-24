using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>The ground a <see cref="GroundRecord"/> is put back on: the map's own samples and its detail's.</summary>
    public interface IRecordedGround
    {
        /// <summary>What has been added to the map's own ground at sample (i, j), m.</summary>
        float CoarseAt(int i, int j);

        void SetCoarse(int i, int j, float delta);

        /// <summary>The ground at a detail sample, m.</summary>
        float FineAt(int grid, int sx, int sz);

        void SetFine(int grid, int sx, int sz, float height);

        /// <summary>
        /// Whether a detail sample lies on the edge of a coarser block that has no sample there: the ground there is that
        /// block's straight line between its own samples, and writing it would work the block finer.
        /// </summary>
        bool Follows(int grid, int sx, int sz);

        /// <summary>The detail's spacing in the 8 m cell (<see cref="TerrainDetail.CellHalves"/>) whose corner is at (hx, hz) half-metres, half-metres; the coarsest there is where there is no detail.</summary>
        int CellSpacing(int hx, int hz);

        /// <summary>
        /// Works the detail of that cell alone at <paramref name="spacing"/>. The ground does not move: a cell is made coarser
        /// only where its samples lie on straight lines between the coarser ones.
        /// </summary>
        void SetCellSpacing(int hx, int hz, int spacing);

        /// <summary>Every detail sample there is where <paramref name="samples"/> lie, coarse grids first.</summary>
        List<(int grid, int sx, int sz)> FineOver(IReadOnlyList<GroundSample> samples);
    }

    /// <summary>One sample of the ground as it was before a grading and after it (#1536).</summary>
    public struct GroundSample
    {
        /// <summary>0 for one of the map's own samples (heights are then what was added to the map's ground); else the detail grid it is on, half-metres.</summary>
        public int Grid;

        /// <summary>In the middle of a cell: how fine the cell's detail was before the grading, half-metres; else 0.</summary>
        public int Spacing;

        public int X, Z;
        public float Before, After;
    }

    /// <summary>
    /// What a grading changed (#1536), sample by sample, so an undo puts the ground back as it was: noted while
    /// <see cref="TerrainMap.Recording"/> is set, and put back by <see cref="PutBack"/>. Ground somebody has moved since
    /// stays as it is now. Plain data: tested without the game.
    /// </summary>
    public sealed class GroundRecord
    {
        /// <summary>How near a sample must be to where the grading left it to be put back, m.</summary>
        public const float Same = 0.002f;

        /// <summary>A sample nobody wrote has moved when it stands further than this from where it stood, m.</summary>
        const float Moved = 1e-4f;

        public readonly List<GroundSample> Samples;

        public GroundRecord(List<GroundSample> samples = null) => Samples = samples ?? new List<GroundSample>();

        public void NoteCoarse(int i, int j, float before, float after) => Samples.Add(new GroundSample { X = i, Z = j, Before = before, After = after });

        // The ground every half metre before the grading, and how fine each cell was, until NoteCells.
        int m_X0, m_Z0, m_X1, m_Z1;
        float[] m_Heights;
        int[] m_Spacings;

        const int Cell = TerrainDetail.CellHalves;

        /// <summary>Looks at the ground before a grading, between two corners in half-metres from the map's corner (on whole cells, or the map's end); <see cref="NoteCells"/> then notes what moved.</summary>
        public void Look(IRecordedGround ground, int x0, int z0, int x1, int z1)
        {
            (m_X0, m_Z0, m_X1, m_Z1) = (x0, z0, x1, z1);
            int wide = x1 - x0 + 1;
            m_Heights = new float[wide * (z1 - z0 + 1)];
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++) m_Heights[(z - z0) * wide + x - x0] = ground.FineAt(TerrainDetail.HalfMetre, x, z);
            int across = CellsAcross;
            m_Spacings = new int[across * ((z1 - z0 + Cell - 1) / Cell)];
            for (int n = 0; n < m_Spacings.Length; n++) m_Spacings[n] = ground.CellSpacing(x0 + n % across * Cell, z0 + n / across * Cell);
        }

        int CellsAcross => (m_X1 - m_X0 + Cell - 1) / Cell;

        /// <summary>
        /// Notes the detail once the grading is written: every sample of each cell whose ground moved, on the finer of the
        /// grids the cell had before and has now. A cell dug flat is merged into a coarse block, and one beside finer work
        /// gets samples nobody wrote: whole cells hold both, so the ground goes back between the samples too.
        /// </summary>
        public void NoteCells(IRecordedGround ground)
        {
            if (m_Heights == null) return;
            var noted = new HashSet<(int, int)>();
            int wide = m_X1 - m_X0 + 1, across = CellsAcross;
            for (int n = 0; n < m_Spacings.Length; n++)
            {
                int cx = m_X0 + n % across * Cell, cz = m_Z0 + n / across * Cell;
                int ex = Math.Min(cx + Cell, m_X1), ez = Math.Min(cz + Cell, m_Z1);
                int before = m_Spacings[n], now = ground.CellSpacing(cx, cz), spacing = Math.Min(before, now);
                // Finer than any grading asks for: another would dig here by finer samples than before, so it goes back too.
                bool moved = now > before || now < Math.Min(before, TerrainDetail.TwoMetres);
                for (int z = cz; z <= ez && !moved; z += spacing)
                for (int x = cx; x <= ex && !moved; x += spacing)
                {
                    moved = Math.Abs(ground.FineAt(TerrainDetail.HalfMetre, x, z) - m_Heights[(z - m_Z0) * wide + x - m_X0]) > Moved;
                }

                if (!moved) continue;
                for (int z = cz; z <= ez; z += spacing)
                for (int x = cx; x <= ex; x += spacing)
                {
                    if (!noted.Add((x, z))) continue;
                    int grid = TerrainDetail.GridOf(x, z), sx = x / grid, sz = z / grid;
                    Samples.Add(new GroundSample
                    {
                        Grid = grid, Spacing = x == cx + Cell / 2 && z == cz + Cell / 2 ? before : 0, X = sx, Z = sz,
                        Before = m_Heights[(z - m_Z0) * wide + x - m_X0], After = ground.FineAt(grid, sx, sz),
                    });
                }
            }

            m_Heights = null;
            m_Spacings = null;
        }

        /// <summary>
        /// Puts back every sample that still stands as the grading left it. Where the ground was moved since it keeps
        /// the height it has now, and so does a whole cell worked finer than it was noted, so no spikes are left between its
        /// samples; the map's own ground goes back under both.
        /// Returns whether anything was put back.
        /// </summary>
        public bool PutBack(IRecordedGround ground)
        {
            if (Samples.Count == 0) return false;

            // How fine each cell was noted: the finest grid with a sample inside it, not on its edge.
            var cells = new SortedDictionary<(int z, int x), int>();
            foreach (GroundSample s in Samples)
            {
                int x = s.X * s.Grid, z = s.Z * s.Grid;
                if (s.Grid == 0 || x % Cell == 0 || z % Cell == 0) continue;
                var cell = (z / Cell * Cell, x / Cell * Cell);
                if (!cells.TryGetValue(cell, out int spacing) || s.Grid < spacing) cells[cell] = s.Grid;
            }

            var noted = new Dictionary<(int x, int z), GroundSample>();
            foreach (GroundSample s in Samples)
            {
                if (s.Grid != 0) noted[(s.X * s.Grid, s.Z * s.Grid)] = s;
            }

            // Cells that are finer now than they were noted: worked since where a sample between the noted ones has left the
            // ground they stood for. (Another grading's undo leaves cells finer without moving them.)
            var worked = new HashSet<(int z, int x)>();
            foreach (KeyValuePair<(int z, int x), int> cell in cells)
            {
                int spacing = ground.CellSpacing(cell.Key.x, cell.Key.z);
                if (spacing >= cell.Value) continue;
                for (int z = cell.Key.z; z <= cell.Key.z + Cell; z += spacing)
                for (int x = cell.Key.x; x <= cell.Key.x + Cell; x += spacing)
                {
                    if (noted.ContainsKey((x, z)) || !Between(noted, cell.Key.x, cell.Key.z, cell.Value, x, z, out _, out float after)) continue;
                    if (Math.Abs(ground.FineAt(TerrainDetail.HalfMetre, x, z) - after) > Same) worked.Add(cell.Key);
                }
            }

            // The cells as fine as they were noted again, while the ground still stands: writing a sample then never makes new ones.
            foreach (KeyValuePair<(int z, int x), int> cell in cells)
            {
                // As coarse as can be is what no detail at all reads as too: dug exactly level, its tile was dropped and is made again.
                if (ground.CellSpacing(cell.Key.x, cell.Key.z) >= cell.Value) ground.SetCellSpacing(cell.Key.x, cell.Key.z, cell.Value);
            }

            // What every detail sample there is to stand at, read before anything moves.
            var fine = new List<(int grid, int sx, int sz, float height)>();
            bool any = false;
            var touching = new List<(int z, int x)>(4);
            foreach ((int grid, int sx, int sz) in ground.FineOver(Samples))
            {
                int x = grid * sx, z = grid * sz;
                float now = ground.FineAt(grid, sx, sz), height = now;
                touching.Clear();
                for (int cz = (z - 1) / Cell * Cell; cz <= z; cz += Cell)
                for (int cx = (x - 1) / Cell * Cell; cx <= x; cx += Cell)
                {
                    if (cells.ContainsKey((cz, cx))) touching.Add((cz, cx));
                }

                if (!touching.Exists(worked.Contains))
                {
                    bool known = noted.TryGetValue((x, z), out GroundSample s);
                    float before = s.Before, after = s.After;
                    foreach ((int cz, int cx) in touching)
                    {
                        if (!known) known = Between(noted, cx, cz, cells[(cz, cx)], x, z, out before, out after);
                    }

                    if (known && Math.Abs(now - after) <= Same)
                    {
                        height = before;
                        any = true;
                    }
                }

                fine.Add((grid, sx, sz, height));
            }

            // The map's own ground first: a detail sample is kept as what it stands over it.
            foreach (GroundSample s in Samples)
            {
                if (s.Grid != 0 || Math.Abs(ground.CoarseAt(s.X, s.Z) - s.After) > Same) continue;
                ground.SetCoarse(s.X, s.Z, s.Before);
                any = true;
            }

            // Coarse grids first; what lies between a coarser block's samples follows them as they are written.
            fine.Sort((a, b) => a.grid != b.grid ? b.grid.CompareTo(a.grid) : a.sz != b.sz ? a.sz.CompareTo(b.sz) : a.sx.CompareTo(b.sx));
            foreach ((int grid, int sx, int sz, float height) in fine)
            {
                if (ground.Follows(grid, sx, sz)) continue;
                if (Math.Abs(ground.FineAt(grid, sx, sz) - height) > 1e-5f) ground.SetFine(grid, sx, sz, height);
            }

            // And as coarse as they were, so building the same again digs the same.
            foreach (GroundSample s in Samples)
            {
                if (s.Spacing == 0) continue;
                int hx = s.X * s.Grid / Cell * Cell, hz = s.Z * s.Grid / Cell * Cell;
                if (!worked.Contains((hz, hx)) && ground.CellSpacing(hx, hz) < s.Spacing) ground.SetCellSpacing(hx, hz, s.Spacing);
            }

            return any;
        }

        /// <summary>The ground before and after the grading at a point between the noted samples of a cell noted at <paramref name="spacing"/>; false where they are not all noted (the map's edge).</summary>
        static bool Between(Dictionary<(int x, int z), GroundSample> noted, int cellX, int cellZ, int spacing, int x, int z, out float before, out float after)
        {
            before = after = 0f;
            int x0 = Math.Min((x - cellX) / spacing * spacing, Cell - spacing) + cellX, z0 = Math.Min((z - cellZ) / spacing * spacing, Cell - spacing) + cellZ;
            if (!noted.TryGetValue((x0, z0), out GroundSample a) || !noted.TryGetValue((x0 + spacing, z0), out GroundSample b) ||
                !noted.TryGetValue((x0, z0 + spacing), out GroundSample c) || !noted.TryGetValue((x0 + spacing, z0 + spacing), out GroundSample d)) return false;
            float u = (x - x0) / (float)spacing, v = (z - z0) / (float)spacing;
            before = (a.Before * (1f - u) + b.Before * u) * (1f - v) + (c.Before * (1f - u) + d.Before * u) * v;
            after = (a.After * (1f - u) + b.After * u) * (1f - v) + (c.After * (1f - u) + d.After * u) * v;
            return true;
        }
    }
}
