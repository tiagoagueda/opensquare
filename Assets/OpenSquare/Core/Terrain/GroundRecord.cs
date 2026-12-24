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
    /// stays as it is now; where a later record holds it, that one goes back to what this one found (#1645). Plain data:
    /// tested without the game.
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
        /// samples; the map's own ground goes back under both. The cells of the records in <paramref name="later"/> (the gradings
        /// since that can still be undone, oldest first) are left as they stand, edges too, and those
        /// take over what this one found there (#1645, <see cref="HandOn"/>), so the ground comes back whichever is undone first.
        /// A cell beside one that has to stay finer until then is noted by it, or by one of the <paramref name="earlier"/>.
        /// Returns whether anything was put back.
        /// </summary>
        public bool PutBack(IRecordedGround ground, IReadOnlyList<GroundRecord> later = null, IReadOnlyList<GroundRecord> earlier = null)
        {
            if (Samples.Count == 0) return false;
            var mine = new Lookup(Samples);
            SortedDictionary<(int z, int x), int> cells = mine.Cells;
            Dictionary<(int x, int z), GroundSample> noted = mine.Noted;
            var held = new HashSet<(int z, int x)>();
            var heldCoarse = new HashSet<(int i, int j)>();
            List<GroundRecord> since = HandOn(mine, later, held, heldCoarse);

            // Cells that are finer now than they were noted: worked since where a sample between the noted ones has left the
            // ground they stood for. (Another grading's undo leaves cells finer without moving them.)
            var worked = new HashSet<(int z, int x)>();
            var touching = new List<(int z, int x)>(4);
            foreach (KeyValuePair<(int z, int x), int> cell in cells)
            {
                int spacing = ground.CellSpacing(cell.Key.x, cell.Key.z);
                if (spacing >= cell.Value || held.Contains(cell.Key)) continue;
                for (int z = cell.Key.z; z <= cell.Key.z + Cell; z += spacing)
                for (int x = cell.Key.x; x <= cell.Key.x + Cell; x += spacing)
                {
                    if (noted.ContainsKey((x, z)) || !Between(noted, cell.Key.x, cell.Key.z, cell.Value, x, z, out _, out float after)) continue;
                    if (Math.Abs(ground.FineAt(TerrainDetail.HalfMetre, x, z) - after) <= Same) continue;
                    // On the edge it may only follow a later grading's ground: a sample of that one, or a line to it.
                    int grid = TerrainDetail.GridOf(x, z);
                    Touching(x, z, touching);
                    if (!touching.Exists(held.Contains) && !ground.Follows(grid, x / grid, z / grid)) worked.Add(cell.Key);
                }
            }

            // The cells as fine as they were noted again, while the ground still stands: writing a sample then never makes new ones.
            foreach (KeyValuePair<(int z, int x), int> cell in cells)
            {
                // As coarse as can be is what no detail at all reads as too: dug exactly level, its tile was dropped and is made again.
                if (held.Contains(cell.Key)) continue;
                if (ground.CellSpacing(cell.Key.x, cell.Key.z) >= cell.Value) ground.SetCellSpacing(cell.Key.x, cell.Key.z, cell.Value);
                // Beside one that stays: as fine as can be, so no more than its edge is drawn towards that one's ground.
                if (held.Count > 0 && Beside(cell.Key.z, cell.Key.x, held.Contains)) ground.SetCellSpacing(cell.Key.x, cell.Key.z, TerrainDetail.HalfMetre);
            }

            // Nor may the ground of a later grading dug level (no detail left) follow the map's own as that goes back.
            foreach ((int z, int x) in held)
            {
                if (ground.CellSpacing(x, z) == TerrainDetail.CoarsestSpacing) ground.SetCellSpacing(x, z, TerrainDetail.CoarsestSpacing);
            }

            // What every detail sample there is to stand at, read before anything moves.
            var fine = new List<(int grid, int sx, int sz, float height)>();
            bool any = false;
            foreach ((int grid, int sx, int sz) in ground.FineOver(Samples))
            {
                int x = grid * sx, z = grid * sz;
                float now = ground.FineAt(grid, sx, sz), height = now;
                Touching(x, z, touching);
                if (!touching.Exists(worked.Contains) && !touching.Exists(held.Contains) &&
                    mine.Known(x, z, out float before, out float after) && Math.Abs(now - after) <= Same)
                {
                    height = before;
                    any = true;
                }

                fine.Add((grid, sx, sz, height));
            }

            // The map's own ground first: a detail sample is kept as what it stands over it.
            foreach (GroundSample s in Samples)
            {
                if (s.Grid != 0 || heldCoarse.Contains((s.X, s.Z)) || Math.Abs(ground.CoarseAt(s.X, s.Z) - s.After) > Same) continue;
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
            var kept = new List<(int z, int x, int spacing)>();
            foreach (GroundSample s in Samples)
            {
                if (s.Spacing == 0) continue;
                int hx = s.X * s.Grid / Cell * Cell, hz = s.Z * s.Grid / Cell * Cell;
                if (!worked.Contains((hz, hx)) && !held.Contains((hz, hx)) && ground.CellSpacing(hx, hz) < s.Spacing) ground.SetCellSpacing(hx, hz, s.Spacing);
                if (!held.Contains((hz, hx)) && ground.CellSpacing(hx, hz) < s.Spacing) kept.Add((hz, hx, s.Spacing));
            }

            // One that another grading beside it keeps finer is that one's to make coarse again.
            foreach (GroundRecord next in since) next.TakeBeside(ground, kept);
            for (int n = (earlier?.Count ?? 0) - 1; n >= 0; n--) earlier[n].TakeBeside(ground, kept);
            return any;
        }

        /// <summary>
        /// Notes the cells of <paramref name="kept"/> beside this record's own as they stand, with how fine they are to be
        /// once its ground is put back, and takes them from the list.
        /// </summary>
        void TakeBeside(IRecordedGround ground, List<(int z, int x, int spacing)> kept)
        {
            if (kept.Count == 0) return;
            var mine = new Lookup(Samples);
            foreach ((int cz, int cx, int was) in kept.ToArray())
            {
                if (!Beside(cz, cx, mine.Cells.ContainsKey)) continue;
                kept.Remove((cz, cx, was));
                if (mine.Cells.ContainsKey((cz, cx))) continue;   // its own already
                int spacing = ground.CellSpacing(cx, cz);
                for (int z = cz; z <= cz + Cell; z += spacing)
                for (int x = cx; x <= cx + Cell; x += spacing)
                {
                    int grid = TerrainDetail.GridOf(x, z);
                    if (mine.Noted.ContainsKey((x, z))) continue;
                    if (!mine.Known(x, z, out float before, out float after)) before = after = ground.FineAt(grid, x / grid, z / grid);
                    var s = new GroundSample { Grid = grid, Spacing = x == cx + Cell / 2 && z == cz + Cell / 2 ? was : 0, X = x / grid, Z = z / grid, Before = before, After = after };
                    Samples.Add(s);
                    mine.Noted.Add((x, z), s);
                }

                Took = true;
            }
        }

        /// <summary>Whether a cell or one of the eight round it is one of <paramref name="those"/>.</summary>
        static bool Beside(int cz, int cx, Predicate<(int z, int x)> those)
        {
            for (int n = 0; n < 9; n++)
            {
                if (those((cz + (n / 3 - 1) * Cell, cx + (n % 3 - 1) * Cell))) return true;
            }

            return false;
        }

        /// <summary>Whether <see cref="PutBack"/> of an older record changed what this one goes back to (<see cref="HandOn"/>).</summary>
        public bool Took { get; private set; }

        /// <summary>
        /// Has the next grading at each place go back to what this one found there (#1645), where it found the ground as this
        /// one left it; where something else had moved it in between, that stays what it found. Only the next one: a third
        /// goes back to what the second left. Fills <paramref name="held"/> and <paramref name="heldCoarse"/> with the cells
        /// and the map's own samples of those that share ground with this one, and returns them.
        /// </summary>
        static List<GroundRecord> HandOn(Lookup mine, IReadOnlyList<GroundRecord> later, HashSet<(int z, int x)> held, HashSet<(int i, int j)> heldCoarse)
        {
            var since = new List<GroundRecord>();
            if (later == null) return since;
            foreach (GroundRecord record in later)
            {
                if (!mine.Shares(record.Samples)) continue;
                var next = new Lookup(record.Samples);
                record.Take(mine, next, held, heldCoarse);
                held.UnionWith(next.Cells.Keys);
                heldCoarse.UnionWith(next.Coarse.Keys);
                since.Add(record);
            }

            return since;
        }

        /// <summary>Takes over what <paramref name="older"/> found where this record (<paramref name="mine"/>) found what it left, but in the cells <paramref name="held"/> by one between them.</summary>
        void Take(Lookup older, Lookup mine, HashSet<(int z, int x)> held, HashSet<(int i, int j)> heldCoarse)
        {
            var worked = new HashSet<(int z, int x)>();   // finer by something else, before this one
            var touching = new List<(int z, int x)>(4);
            var added = new HashSet<(int x, int z)>();
            foreach (KeyValuePair<(int z, int x), int> cell in mine.Cells)
            {
                (int cz, int cx) = cell.Key;
                if (held.Contains(cell.Key) || !older.Cells.TryGetValue(cell.Key, out int finer)) continue;
                bool all = true;
                // Inside only: a sample on the edge may have followed the cell beside it.
                for (int z = cz + cell.Value; z < cz + Cell; z += cell.Value)
                for (int x = cx + cell.Value; x < cx + Cell; x += cell.Value)
                {
                    if (!mine.Noted.TryGetValue((x, z), out GroundSample s) || !older.Known(x, z, out _, out float left)) continue;
                    if (Math.Abs(s.Before - left) <= Same) continue;
                    all = false;
                    if (!older.Noted.ContainsKey((x, z))) worked.Add(cell.Key);
                }

                // The older one noted the cell finer: so does this one now, or the ground between its samples would be lost.
                if (!all) continue;
                for (int z = cz; z <= cz + Cell; z += finer)
                for (int x = cx; x <= cx + Cell; x += finer)
                {
                    if (mine.Noted.ContainsKey((x, z)) || !Between(mine.Noted, cx, cz, cell.Value, x, z, out float before, out float after) || !added.Add((x, z))) continue;
                    int grid = TerrainDetail.GridOf(x, z);
                    Samples.Add(new GroundSample { Grid = grid, X = x / grid, Z = z / grid, Before = before, After = after });
                    Took = true;
                }
            }

            for (int n = 0; n < Samples.Count; n++)
            {
                GroundSample s = Samples[n];
                if (s.Grid == 0)
                {
                    if (heldCoarse.Contains((s.X, s.Z)) || !older.Coarse.TryGetValue((s.X, s.Z), out GroundSample was) || Math.Abs(s.Before - was.After) > Same) continue;
                    s.Before = was.Before;
                }
                else
                {
                    int x = s.X * s.Grid, z = s.Z * s.Grid;
                    if (!older.Known(x, z, out float before, out float after) || Math.Abs(s.Before - after) > Same) continue;
                    Touching(x, z, touching);
                    if (touching.Exists(held.Contains) || touching.Exists(worked.Contains)) continue;
                    s.Before = before;
                    if (s.Spacing != 0 && older.Noted.TryGetValue((x, z), out GroundSample middle) && middle.Spacing != 0) s.Spacing = middle.Spacing;
                }

                Samples[n] = s;
                Took = true;
            }
        }

        /// <summary>The corners of the cells a detail sample lies in or on the edge of, half-metres.</summary>
        static void Touching(int x, int z, List<(int z, int x)> into)
        {
            into.Clear();
            for (int cz = (z - 1) / Cell * Cell; cz <= z; cz += Cell)
            for (int cx = (x - 1) / Cell * Cell; cx <= x; cx += Cell) into.Add((cz, cx));
        }

        /// <summary>A record's samples by place, as they are when it is made.</summary>
        sealed class Lookup
        {
            /// <summary>How fine each cell was noted: the finest grid with a sample inside it, not on its edge.</summary>
            public readonly SortedDictionary<(int z, int x), int> Cells = new SortedDictionary<(int z, int x), int>();

            /// <summary>The detail samples by half-metres from the map's corner.</summary>
            public readonly Dictionary<(int x, int z), GroundSample> Noted = new Dictionary<(int x, int z), GroundSample>();

            /// <summary>The map's own samples.</summary>
            public readonly Dictionary<(int i, int j), GroundSample> Coarse = new Dictionary<(int i, int j), GroundSample>();

            readonly List<(int z, int x)> m_Touching = new List<(int z, int x)>(4);

            public Lookup(List<GroundSample> samples)
            {
                foreach (GroundSample s in samples)
                {
                    if (s.Grid == 0)
                    {
                        Coarse[(s.X, s.Z)] = s;
                        continue;
                    }

                    int x = s.X * s.Grid, z = s.Z * s.Grid;
                    Noted[(x, z)] = s;
                    if (x % Cell == 0 || z % Cell == 0) continue;
                    var cell = (z / Cell * Cell, x / Cell * Cell);
                    if (!Cells.TryGetValue(cell, out int spacing) || s.Grid < spacing) Cells[cell] = s.Grid;
                }
            }

            /// <summary>Whether any of <paramref name="samples"/> lies where this record has one.</summary>
            public bool Shares(List<GroundSample> samples)
            {
                foreach (GroundSample s in samples)
                {
                    if (s.Grid == 0 ? Coarse.ContainsKey((s.X, s.Z)) : Noted.ContainsKey((s.X * s.Grid, s.Z * s.Grid))) return true;
                }

                return false;
            }

            /// <summary>The ground before and after the grading at a sample of a noted cell, noted itself or between those that are.</summary>
            public bool Known(int x, int z, out float before, out float after)
            {
                bool known = Noted.TryGetValue((x, z), out GroundSample s);
                (before, after) = (s.Before, s.After);
                if (known) return true;
                Touching(x, z, m_Touching);
                foreach ((int cz, int cx) in m_Touching)
                {
                    if (Cells.TryGetValue((cz, cx), out int spacing) && Between(Noted, cx, cz, spacing, x, z, out before, out after)) return true;
                }

                return false;
            }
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
