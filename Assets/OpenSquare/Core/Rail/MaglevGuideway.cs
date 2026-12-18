using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// The shape of a maglev's guideway (issue #1178), after Transrapid (the
    /// Emsland test track, Shanghai): a slim concrete box beam with a T-shaped
    /// top the vehicle wraps round, the long-stator packs under the edges of
    /// the top and the side guidance rails on them. Where the line is
    /// elevated the beam stands on single piers about every 25 to 31 m, one
    /// shared pier with a crosshead under a double line; on the ground it lies
    /// on a low plinth. It banks into curves, up to 12 degrees. Heights are
    /// metres over the formation, the level the track's lanes are laid at;
    /// across, x is to the right of the track's middle.
    /// </summary>
    public static class MaglevGuideway
    {
        /// <summary>Half the width of the beam's top (2.8 m), and the running surface's height over the formation.</summary>
        public const float TopHalfWidth = 1.4f, RunningHeight = 1.3f;

        /// <summary>How deep the T top's lips hang at the edges, and half the box's width just under them.</summary>
        public const float LipDepth = 0.45f, WebHalfWidth = 0.75f;

        /// <summary>Half the box's width at its underside: it narrows downwards.</summary>
        public const float FootHalfWidth = 0.55f;

        /// <summary>The elevated beam's depth, from the running surface to its underside (Transrapid's are 1.5 to 2 m).</summary>
        public const float BeamDepth = 1.8f;

        /// <summary>The stator packs under the lips: from this far out to the lip's edge, and how deep.</summary>
        public const float StatorInner = 0.85f, StatorOuter = 1.3f, StatorDepth = 0.14f;

        /// <summary>The guidance rails on the lips' outer faces: how far they stand out.</summary>
        public const float GuidanceRailThickness = 0.04f;

        /// <summary>Piers never stand further apart than this, metres; about this far is the usual span.</summary>
        public const float MaxPierSpacing = 31f, UsualPierSpacing = 25f;

        /// <summary>Below this much room under the beam no pier is drawn: it rests on its plinth or the ground, metres.</summary>
        public const float MinPierHeight = 1f;

        /// <summary>How high an elevated line's ends are laid by default, metres over the ground (usually 5 to 20 m).</summary>
        public const float DefaultElevation = 10f;

        /// <summary>The usual range of an elevated beam's height over the ground, metres.</summary>
        public const float UsualLowest = 5f, UsualHighest = 20f;

        /// <summary>The steepest the beam banks into a curve (the rules' 12 degrees).</summary>
        public const float MaxBankRadians = (float)(12.0 * Math.PI / 180.0);

        /// <summary>A pier's column: half its depth along the line and half its width across, metres.</summary>
        public const float ColumnHalfAlong = 0.7f, ColumnHalfAcross = 1.0f;

        /// <summary>A double line's crosshead: how deep it is, how far it reaches past each beam's middle, half its depth along the line.</summary>
        public const float CrossheadDepth = 1.2f, CrossheadReach = 1.2f, CrossheadHalfAlong = 0.9f;

        /// <summary>
        /// The beam's outline across the track, up its left side, over the
        /// top and down its right side (clockwise, seen along the track),
        /// x to the right and y over the formation. Elevated, it is a box down
        /// to <see cref="BeamDepth"/> under the running surface; on the ground,
        /// it stands on the formation.
        /// </summary>
        public static (float X, float Y)[] Outline(bool elevated)
        {
            float bottom = elevated ? RunningHeight - BeamDepth : 0f;
            float lip = RunningHeight - LipDepth;
            return new[]
            {
                (-FootHalfWidth, bottom), (-WebHalfWidth, lip), (-TopHalfWidth, lip), (-TopHalfWidth, RunningHeight),
                (TopHalfWidth, RunningHeight), (TopHalfWidth, lip), (WebHalfWidth, lip), (FootHalfWidth, bottom),
            };
        }

        /// <summary>The height of the elevated beam's underside over the formation (negative: below the lanes' level).</summary>
        public static float UndersideHeight => RunningHeight - BeamDepth;

        /// <summary>Piers along a beam this long: never more than <see cref="MaxPierSpacing"/> apart, none on a very short piece.</summary>
        public static int PierCount(float length) => length < UsualPierSpacing * 0.5f ? 0 : Math.Max(1, (int)Math.Ceiling(length / MaxPierSpacing));

        /// <summary>
        /// Where pier <paramref name="i"/> of <paramref name="count"/> stands,
        /// metres along: evenly, half a span in from each end, so where two
        /// pieces of one line meet their piers stand about a span apart.
        /// </summary>
        public static float PierAlong(int i, int count, float length) => count <= 0 ? 0f : (i + 0.5f) * length / count;

        /// <summary>How tall a pier stands from the ground to the beam's underside, or 0 where there is no room for one.</summary>
        public static float PierHeight(float underside, float ground)
        {
            float h = underside - ground;
            return h >= MinPierHeight ? h : 0f;
        }

        /// <summary>
        /// The curvature of a line on the map from its first and second
        /// derivatives: 1 / radius, positive where it turns to the right
        /// (the right of (x, z) is (z, -x)), 0 where it runs straight.
        /// </summary>
        public static float Curvature(float dx, float dz, float ddx, float ddz)
        {
            double len2 = (double)dx * dx + (double)dz * dz;
            if (len2 < 1e-12)
            {
                return 0f;
            }

            return (float)((ddx * (double)dz - ddz * (double)dx) / (len2 * Math.Sqrt(len2)));
        }

        /// <summary>
        /// How far the beam banks where the line curves so (radians, positive:
        /// its right side lower, into a right-hand curve): as much as a train
        /// at <paramref name="speedMs"/> needs, tan a = v² / (g r), at most
        /// <see cref="MaxBankRadians"/>.
        /// </summary>
        public static float BankRadians(float curvature, float speedMs)
        {
            if (curvature == 0f || speedMs <= 0f)
            {
                return 0f;
            }

            double a = Math.Atan(speedMs * (double)speedMs * Math.Abs(curvature) / 9.81);
            return (float)(Math.Min(a, MaxBankRadians) * Math.Sign(curvature));
        }

        /// <summary>
        /// A point of the outline turned by the bank about the middle of the
        /// running surface: with a positive bank the right side goes down.
        /// </summary>
        public static void Bank(float x, float y, float bank, out float bx, out float by)
        {
            if (bank == 0f)
            {
                bx = x;
                by = y;
                return;
            }

            float c = (float)Math.Cos(bank), s = (float)Math.Sin(bank), h = y - RunningHeight;
            bx = x * c + h * s;
            by = RunningHeight - x * s + h * c;
        }
    }
}
