using System;

namespace OpenSquare.Core.Disasters
{
    // Ground that moves (issues #838, #839; docs/design/DISASTERS.md, "Ground that moves").
    //
    // A disaster that reshapes the ground (a meteor's crater and ejecta, a
    // landslide, lava setting) changes the map's layer 1 by so many metres at
    // each map sample (Terraformer.Deposit). Whatever stands there is then told
    // how far its ground moved: a little, and it is re-seated on the new
    // ground; too far, or unevenly, and it is wrecked as well. Pure, so every
    // machine decides the same way.

    /// <summary>
    /// How far the ground moved, metres, at the map samples of an area: what
    /// one deposit added to layer 1 (<c>Terraformer.Deposit</c>). Between
    /// samples it is interpolated as the terrain is (bilinear), so
    /// <see cref="At"/> is how far the ground under a point rose (positive) or sank.
    /// </summary>
    public sealed class GroundChange
    {
        readonly float[] m_Change;

        /// <summary>World position of sample (0, 0) of the grid, and metres between samples.</summary>
        public readonly float OriginX, OriginZ, Cell;

        /// <summary>Samples across and along.</summary>
        public readonly int Width, Height;

        /// <summary>The biggest change of any sample, metres (its size).</summary>
        public float MaxAbs { get; private set; }

        public GroundChange(float originX, float originZ, float cell, int width, int height)
        {
            OriginX = originX;
            OriginZ = originZ;
            Cell = cell > 0f ? cell : 1f;
            Width = Math.Max(0, width);
            Height = Math.Max(0, height);
            m_Change = new float[Width * Height];
        }

        /// <summary>No sample moved.</summary>
        public bool None => !(MaxAbs > 0f);

        /// <summary>The area it covers: min x, min z, max x, max z.</summary>
        public float MinX => OriginX;
        public float MinZ => OriginZ;
        public float MaxX => OriginX + (Width - 1) * Cell;
        public float MaxZ => OriginZ + (Height - 1) * Cell;

        /// <summary>Sets the change at sample (i, j) of the grid.</summary>
        public void Set(int i, int j, float metres)
        {
            if ((uint)i >= (uint)Width || (uint)j >= (uint)Height || float.IsNaN(metres)) return;
            m_Change[j * Width + i] = metres;
            float a = Math.Abs(metres);
            if (a > MaxAbs) MaxAbs = a;
        }

        /// <summary>The change at sample (i, j), 0 outside the grid.</summary>
        public float Sample(int i, int j) => (uint)i < (uint)Width && (uint)j < (uint)Height ? m_Change[j * Width + i] : 0f;

        /// <summary>How far the ground at (x, z) moved, metres: up positive, down negative; 0 outside the area.</summary>
        public float At(float x, float z)
        {
            if (Width == 0 || Height == 0) return 0f;
            float fx = (x - OriginX) / Cell, fz = (z - OriginZ) / Cell;
            if (!(fx >= -1f) || !(fz >= -1f) || !(fx <= Width) || !(fz <= Height)) return 0f;
            int i = (int)Math.Floor(fx), j = (int)Math.Floor(fz);
            float tx = fx - i, tz = fz - j;
            float a = Sample(i, j) + (Sample(i + 1, j) - Sample(i, j)) * tx;
            float b = Sample(i, j + 1) + (Sample(i + 1, j + 1) - Sample(i, j + 1)) * tx;
            return a + (b - a) * tz;
        }

        /// <summary>Whether (x, z) lies within <paramref name="margin"/> of the area.</summary>
        public bool Covers(float x, float z, float margin = 0f) =>
            Width > 0 && Height > 0 && x >= MinX - margin && x <= MaxX + margin && z >= MinZ - margin && z <= MaxZ + margin;
    }

    /// <summary>What kind of thing stands on ground that moved, for its thresholds (<see cref="GroundMoveRules"/>).</summary>
    public enum GroundThing : byte
    {
        /// <summary>A building, a service building, a facility, a placed asset: anything on a site.</summary>
        Structure,

        /// <summary>A stretch of road or track.</summary>
        Road,

        /// <summary>A pole or pylon, or a junction of a line.</summary>
        Pole,

        /// <summary>A tree.</summary>
        Tree,
    }

    /// <summary>What becomes of a thing whose ground moved.</summary>
    public enum GroundOutcome : byte
    {
        /// <summary>The ground under it hardly moved: left as it is.</summary>
        Stays,

        /// <summary>Re-seated at the new height, whole.</summary>
        Reseated,

        /// <summary>Wrecked (destroyed, to be rebuilt), its ruin on the new ground.</summary>
        Wrecked,

        /// <summary>Gone: a tree uprooted or buried.</summary>
        Removed,
    }

    /// <summary>How far the ground moved under a thing, from samples across it.</summary>
    public struct GroundMove
    {
        /// <summary>The mean change of its samples, metres: how far it is re-seated.</summary>
        public float Mean;

        /// <summary>The biggest change of any of its samples, metres.</summary>
        public float MaxAbs;

        /// <summary>The highest sample's change less the lowest's: how unevenly it moved.</summary>
        public float Uneven;

        /// <summary>The move of a thing sampled at these points.</summary>
        public static GroundMove Of(GroundChange change, ReadOnlySpan<(float x, float z)> points)
        {
            var m = new GroundMove();
            if (change == null || points.Length == 0) return m;
            float sum = 0f, lo = float.MaxValue, hi = float.MinValue;
            foreach ((float x, float z) in points)
            {
                float c = change.At(x, z);
                sum += c;
                lo = Math.Min(lo, c);
                hi = Math.Max(hi, c);
                m.MaxAbs = Math.Max(m.MaxAbs, Math.Abs(c));
            }

            m.Mean = sum / points.Length;
            m.Uneven = hi - lo;
            return m;
        }

        /// <summary>The move of a thing at one point.</summary>
        public static GroundMove At(GroundChange change, float x, float z)
        {
            float c = change?.At(x, z) ?? 0f;
            return new GroundMove { Mean = c, MaxAbs = Math.Abs(c) };
        }
    }

    /// <summary>
    /// The thresholds by kind: below <see cref="StaysBelowM"/> nothing is
    /// done; up to the kind's limit a thing is re-seated; beyond it (or
    /// tilted more than the kind's uneven limit) it is wrecked, or a tree
    /// removed. A road takes less than a house: its grade and its drainage
    /// break before walls do. Rounded game values.
    /// </summary>
    public static class GroundMoveRules
    {
        /// <summary>Less than this anywhere under a thing, and it stays as it is, metres.</summary>
        public const float StaysBelowM = 0.01f;

        /// <summary>A building or other structure: wrecked from 1 m of movement, or 0.5 m more on one side than the other.</summary>
        public const float StructureM = 1.0f, StructureUnevenM = 0.5f;

        /// <summary>A road or track: wrecked from 0.5 m of movement, or 0.3 m more at one end of it than the other.</summary>
        public const float RoadM = 0.5f, RoadUnevenM = 0.3f;

        /// <summary>A pole or pylon: its lines are brought down from 2 m.</summary>
        public const float PoleM = 2.0f;

        /// <summary>A tree: uprooted or buried from 1.5 m.</summary>
        public const float TreeM = 1.5f;

        /// <summary>The most a thing may move before it is wrecked, metres.</summary>
        public static float LimitM(GroundThing thing)
        {
            switch (thing)
            {
                case GroundThing.Road: return RoadM;
                case GroundThing.Pole: return PoleM;
                case GroundThing.Tree: return TreeM;
                default: return StructureM;
            }
        }

        /// <summary>The most one side may move past the other before it is wrecked, metres (no limit for one-point things).</summary>
        public static float UnevenM(GroundThing thing)
        {
            switch (thing)
            {
                case GroundThing.Road: return RoadUnevenM;
                case GroundThing.Structure: return StructureUnevenM;
                default: return float.PositiveInfinity;
            }
        }

        /// <summary>What becomes of a thing of this kind whose ground moved so.</summary>
        public static GroundOutcome Decide(GroundThing thing, in GroundMove move)
        {
            if (!(move.MaxAbs >= StaysBelowM)) return GroundOutcome.Stays;
            bool wrecked = move.MaxAbs > LimitM(thing) || move.Uneven > UnevenM(thing);
            if (!wrecked) return GroundOutcome.Reseated;
            return thing == GroundThing.Tree ? GroundOutcome.Removed : GroundOutcome.Wrecked;
        }
    }

    /// <summary>
    /// What a meteor's crater takes away (#839): everything standing in the
    /// bowl, out to the rim (<see cref="MeteorCrater.RadiusM"/>). Beyond it,
    /// the rim and the ejecta raise the ground, and what stands there is
    /// re-seated or wrecked by how far it rose (<see cref="GroundMoveRules"/>).
    /// </summary>
    public static class CraterClearing
    {
        /// <summary>Whether a thing at this distance from ground zero is dug out with the bowl.</summary>
        public static bool DugOut(in MeteorCrater crater, double distanceM) => !crater.None && distanceM <= crater.RadiusM;
    }
}
