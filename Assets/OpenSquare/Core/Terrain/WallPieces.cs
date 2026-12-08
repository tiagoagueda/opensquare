using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>What a piece of a drawn wall, levee or quay is (issue #890); <see cref="WallPieces.ModelOf"/> names its model.</summary>
    public enum WallPieceKind : byte
    {
        /// <summary>A wall's, a retaining wall's or a quay's face: stretched in height from below the ground (or the bed) to just under the crest.</summary>
        Body,

        /// <summary>The coping on a wall's crest, its top at the crest; not stretched.</summary>
        Coping,

        /// <summary>A quay's coping with a bollard on it, where the quay has one (every <see cref="WaterworksDesign.BollardSpacingM"/>).</summary>
        CopingBollard,

        /// <summary>A quay's coping with a fender hanging on its face, halfway between two bollards.</summary>
        CopingFender,

        /// <summary>A levee's crest and its path, its top at the crest; not stretched.</summary>
        LeveeCrest,

        /// <summary>A levee's side, stretched across and in height alike by the levee's height there, so its slope stays 1 in <see cref="WaterworksDesign.LeveeSlope"/>.</summary>
        LeveeSlope,

        /// <summary>A pier at a wall's end and either side of a gate: stretched in height.</summary>
        Pier,

        /// <summary>The cap on a pier, its top at the crest; not stretched.</summary>
        PierCap,

        /// <summary>A closed gate's leaf, a metre of it: stretched from the ground to the crest.</summary>
        GateLeaf,

        /// <summary>A gate's sill at the ground, open or closed.</summary>
        GateSill,
    }

    /// <summary>
    /// One model instance of a wall, levee or quay (issue #890): where its
    /// origin goes on the map, how far it is turned and how far it is
    /// stretched. Each model is authored a metre long along its +Z, a metre
    /// tall where it is stretched in height, with the ground it holds up (a
    /// retaining wall's high side, a quay's land, a levee side's outward run)
    /// on its glTF +X: the game negates X on import, so that side comes out on
    /// the left of the line, and <see cref="Yaw"/> is half a turn more for a
    /// wall that holds its ground on the right.
    /// </summary>
    public struct WallPiece
    {
        public WallPieceKind Kind;

        /// <summary>The model's origin on the map, metres (x east, y up, z north).</summary>
        public float X, Y, Z;

        /// <summary>Turned clockwise from north, radians (as <c>atan2(dx, dz)</c> of the way it runs).</summary>
        public float Yaw;

        /// <summary>The scale across the line, in height and along it (the piece's length, metres).</summary>
        public float ScaleX, ScaleY, ScaleZ;
    }

    /// <summary>
    /// Lays out the modelled pieces of a wall, levee or quay along its line
    /// (issue #890; Tiago's decision of 8 December 2026): about one piece a
    /// metre, each turned along its stretch of line and stretched in height
    /// from the ground (a quay's bed, a retaining wall's low side) to the
    /// crest at that point; the crest is the simulation's
    /// (<see cref="WaterWall.TopAt"/>), this only draws it. Bends are filled
    /// by a fan of pieces turned through the angle; a levee's ends and the
    /// sides of a breach in it are rounded the same way; a wall's ends stand
    /// on piers; a gate is two piers, a sill and, when closed, its leaf; a
    /// breach is left open. Unity-free, tested in .NET (<c>WallPiecesTests</c>);
    /// <c>NetworkLinesView</c> draws the pieces.
    /// </summary>
    public static class WallPieces
    {
        /// <summary>The length of a piece, metres: a stretch of line is cut into as many as are nearest to this.</summary>
        public const float PieceM = 1f;

        /// <summary>A stretched face goes this far below the ground (or the bed) it stands on, metres, so it never floats on a slope.</summary>
        public const float SinkM = 0.3f;

        /// <summary>A face stops this far under the crest, inside its coping, so the two tops are never in one plane, metres.</summary>
        public const float UnderCopingM = 0.1f;

        /// <summary>The lowest a stretched face is drawn, metres.</summary>
        public const float MinHeightM = 0.3f;

        /// <summary>The widest a wall's or quay's coping reaches from the line, for the pieces that fill a bend, metres.</summary>
        public const float CopingReachM = 0.8f;

        /// <summary>Most degrees a fan turns between two pieces, at a bend or a levee's end.</summary>
        public const float FanStepDegrees = 15f;

        /// <summary>A bend sharper than this is filled, degrees.</summary>
        public const float MinBendDegrees = 1f;

        /// <summary>How far to the low side a retaining wall's foot is looked for, metres.</summary>
        public const float LowSideM = 1.5f;

        /// <summary>The model of a piece of a wall of this kind and type: a short id in <c>core.europe-utilities</c> (Tools/assets/europe_utilities.py).</summary>
        public static string ModelOf(WallKind kind, RetainingType type, WallPieceKind piece)
        {
            switch (piece)
            {
                case WallPieceKind.Body:
                    return kind == WallKind.Quay ? "quay-wall"
                        : kind == WallKind.Retaining ? type == RetainingType.Gravity ? "retaining-wall-gravity" : type == RetainingType.SheetPile ? "retaining-wall-sheet-pile" : "retaining-wall"
                        : "flood-wall";
                case WallPieceKind.Coping:
                    return kind == WallKind.Quay ? "quay-coping"
                        : kind == WallKind.Retaining ? type == RetainingType.SheetPile ? "sheet-pile-capping" : "retaining-wall-coping"
                        : "flood-wall-coping";
                case WallPieceKind.CopingBollard: return "quay-coping-bollard";
                case WallPieceKind.CopingFender: return "quay-coping-fender";
                case WallPieceKind.LeveeCrest: return "levee-crest";
                case WallPieceKind.LeveeSlope: return "levee-slope";
                case WallPieceKind.Pier: return "wall-pier";
                case WallPieceKind.PierCap: return "wall-pier-cap";
                case WallPieceKind.GateLeaf: return "flood-gate-leaf";
                default: return "flood-gate-sill";
            }
        }

        /// <summary>The kinds of piece a wall of this kind and type is drawn with.</summary>
        public static IEnumerable<WallPieceKind> KindsOf(WallKind kind, RetainingType type)
        {
            switch (kind)
            {
                case WallKind.Levee:
                    return new[] { WallPieceKind.LeveeCrest, WallPieceKind.LeveeSlope, WallPieceKind.Pier, WallPieceKind.PierCap, WallPieceKind.GateLeaf, WallPieceKind.GateSill };
                case WallKind.Quay:
                    return new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.CopingBollard, WallPieceKind.CopingFender };
                case WallKind.Retaining:
                    return type == RetainingType.SheetPile
                        ? new[] { WallPieceKind.Body, WallPieceKind.Coping }
                        : new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.Pier, WallPieceKind.PierCap };
                default:
                    return new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.Pier, WallPieceKind.PierCap, WallPieceKind.GateLeaf, WallPieceKind.GateSill };
            }
        }

        /// <summary>Whether a wall of this kind and type ends on a pier (flood walls, concrete and masonry retaining walls).</summary>
        public static bool EndsOnPiers(WallKind kind, RetainingType type) =>
            kind == WallKind.FloodWall || (kind == WallKind.Retaining && type != RetainingType.SheetPile);

        /// <summary>
        /// Adds the pieces of <paramref name="w"/> to <paramref name="into"/>,
        /// standing on <paramref name="ground"/> (the height at x, z).
        /// </summary>
        public static void Layout(WaterWall w, Func<float, float, float> ground, List<WallPiece> into)
        {
            if (w?.Xs == null || w.Zs == null || ground == null || into == null) return;
            int n = Math.Min(w.Xs.Length, w.Zs.Length);
            if (n < 2) return;
            var line = new Line(w, n, ground);
            if (line.Total < 0.01f) return;

            // The stretches between the points: about a metre a piece.
            for (int i = 1; i < n; i++)
            {
                float length = line.Cum[i] - line.Cum[i - 1];
                if (length < 0.01f) continue;
                int count = Math.Max(1, (int)Math.Round(length / PieceM));
                float step = length / count;
                for (int k = 0; k < count; k++)
                {
                    float along = line.Cum[i - 1] + (k + 0.5f) * step;
                    if (line.Open(along)) continue;
                    Station s = line.At(along);
                    WallPieceKind coping = WallPieceKind.Coping;
                    if (w.Kind == WallKind.Quay)
                    {
                        if (HasMark(along - step * 0.5f, along + step * 0.5f, 0f, line.Total)) coping = WallPieceKind.CopingBollard;
                        else if (HasMark(along - step * 0.5f, along + step * 0.5f, WaterworksDesign.BollardSpacingM * 0.5f, line.Total)) coping = WallPieceKind.CopingFender;
                    }

                    Cross(line, s, step, 0f, coping, both: true, into);
                }
            }

            // The bends: a fan of pieces turned through the angle, from the one stretch's heading to the next's.
            for (int i = 1; i < n - 1; i++)
            {
                if (line.Open(line.Cum[i])) continue;
                float before = line.Heading(i), after = line.Heading(i + 1);
                if (float.IsNaN(before) || float.IsNaN(after)) continue;
                float turn = Wrap(after - before);
                if (Math.Abs(turn) < MinBendDegrees * Deg) continue;
                int pieces = (int)Math.Ceiling(Math.Abs(turn) / (FanStepDegrees * Deg));
                for (int j = 0; j < pieces; j++)
                {
                    Station s = line.Point(i);
                    s.Yaw = before + (j + 0.5f) * turn / pieces;
                    s.Dx = (float)Math.Sin(s.Yaw);
                    s.Dz = (float)Math.Cos(s.Yaw);
                    Cross(line, s, 0f, Math.Abs(turn) / (2f * pieces), WallPieceKind.Coping, both: true, into);
                }
            }

            // The ends: a levee's rounded off, a wall's on a pier.
            if (w.Kind == WallKind.Levee)
            {
                RoundEnd(line, 0f, backwards: true, into);
                RoundEnd(line, line.Total, backwards: false, into);
                if (w.Breached)
                {
                    RoundEnd(line, w.BreachAlong - w.BreachWidthM * 0.5f, backwards: false, into);
                    RoundEnd(line, w.BreachAlong + w.BreachWidthM * 0.5f, backwards: true, into);
                }
            }
            else if (EndsOnPiers(w.Kind, w.Type))
            {
                Pier(line, 0f, into);
                Pier(line, line.Total, into);
            }

            // The gates: a pier either side, a sill across and, closed, the leaf a metre at a time.
            foreach (WallGate g in w.Gates)
            {
                float from = Math.Max(0f, g.Along - g.WidthM * 0.5f), to = Math.Min(line.Total, g.Along + g.WidthM * 0.5f);
                if (to - from < 0.01f) continue;
                Pier(line, from, into);
                Pier(line, to, into);
                int count = Math.Max(1, (int)Math.Round((to - from) / PieceM));
                float step = (to - from) / count;
                for (int k = 0; k < count; k++)
                {
                    float along = from + (k + 0.5f) * step;
                    if (line.Broken(along)) continue;
                    Station s = line.At(along);
                    float g0 = line.GroundAlong(s, step);
                    into.Add(Piece(WallPieceKind.GateSill, s.X, g0, s.Z, s.Yaw, 1f, 1f, step));
                    if (g.Closed)
                    {
                        float crest = Math.Max(s.Crest, g0 + MinHeightM);
                        into.Add(Piece(WallPieceKind.GateLeaf, s.X, g0, s.Z, s.Yaw, 1f, crest - g0, step));
                    }
                }
            }
        }

        /// <summary>Whether a mark at <paramref name="first"/>, then every <see cref="WaterworksDesign.BollardSpacingM"/>, falls in [a, b) (the line's very end counted in its last piece).</summary>
        static bool HasMark(float a, float b, float first, float total)
        {
            float spacing = WaterworksDesign.BollardSpacingM;
            int j = (int)Math.Ceiling((a - first) / spacing - 1e-4f);
            float mark = first + Math.Max(0, j) * spacing;
            if (mark > total + 1e-3f) return false;
            return mark >= a - 1e-3f && (mark < b - 1e-3f || b >= total - 1e-3f);
        }

        /// <summary>The pieces across the line at a station: a stretched face and its coping, or a levee's crest and sides.</summary>
        /// <param name="length">The piece's length along the line; 0 in a fan, where each piece is as long as it must be to close the fan at its own reach.</param>
        /// <param name="fanHalf">Half the angle between two pieces of a fan, radians (0 out of a fan).</param>
        static void Cross(Line line, Station s, float length, float fanHalf, WallPieceKind coping, bool both, List<WallPiece> into)
        {
            WaterWall w = line.Wall;
            float Len(float reach) => fanHalf > 0f ? 2f * reach * (float)Math.Tan(fanHalf) + 0.02f : length;
            float span = fanHalf > 0f ? 0f : length;
            if (w.Kind == WallKind.Levee)
            {
                float lineGround = line.GroundAlong(s, span);
                float crest = Math.Max(s.Crest, lineGround + MinHeightM);
                float half = WaterworksDesign.LeveeCrestWidthM * 0.5f;
                into.Add(Piece(WallPieceKind.LeveeCrest, s.X, crest, s.Z, s.Yaw, 1f, 1f, Len(half)));
                for (int side = 0; side < (both ? 2 : 1); side++)
                {
                    // Left of the line first (the model's +X, mirrored on import); the right side turned half round.
                    float sign = side == 0 ? 1f : -1f;
                    float lx = -s.Dz * sign, lz = s.Dx * sign;
                    float ex = s.X + lx * half, ez = s.Z + lz * half;
                    float run = half + WaterworksDesign.LeveeSlope * (crest - lineGround);
                    float toe = line.Ground(s.X + lx * run, s.Z + lz * run);
                    float baseY = Math.Min(lineGround, toe);
                    float height = Math.Max(MinHeightM, crest - baseY);
                    float reach = half + WaterworksDesign.LeveeSlope * height;
                    into.Add(Piece(WallPieceKind.LeveeSlope, ex, crest - height, ez, side == 0 ? s.Yaw : s.Yaw + (float)Math.PI, height, height, Len(reach)));
                }

                return;
            }

            float bottom = line.Bottom(s, span);
            float top = Math.Max(s.Crest, bottom + SinkM + MinHeightM);
            float yaw = line.FacingYaw(s.Yaw);
            into.Add(Piece(WallPieceKind.Body, s.X, bottom, s.Z, yaw, 1f, top - UnderCopingM - bottom, Len(CopingReachM)));
            into.Add(Piece(coping, s.X, top, s.Z, yaw, 1f, 1f, Len(CopingReachM)));
        }

        /// <summary>A levee's end rounded off: its crest and side turned through half a circle about the end, away from the levee.</summary>
        static void RoundEnd(Line line, float along, bool backwards, List<WallPiece> into)
        {
            if (along < 0f || along > line.Total || line.Broken(along)) return;
            Station s = line.At(along);
            int pieces = (int)Math.Ceiling(180f / FanStepDegrees);
            float half = (float)Math.PI / (2f * pieces);
            // The end faces back along the line at its start, on along it at its end; its left side sweeps round to its right.
            float start = backwards ? s.Yaw + (float)Math.PI : s.Yaw;
            for (int j = 0; j < pieces; j++)
            {
                // A piece turned to ψ has its left side facing ψ - 90°: sweep that from the end's left (start - 90°) round to its right (start + 90°).
                float outward = start - (float)Math.PI * 0.5f + (j + 0.5f) * (float)Math.PI / pieces;
                Station t = s;
                t.Yaw = outward + (float)Math.PI * 0.5f;
                t.Dx = (float)Math.Sin(t.Yaw);
                t.Dz = (float)Math.Cos(t.Yaw);
                Cross(line, t, 0f, half, WallPieceKind.Coping, both: false, into);
            }
        }

        /// <summary>A pier and its cap at a point of the line (a wall's end, a gate's side).</summary>
        static void Pier(Line line, float along, List<WallPiece> into)
        {
            if (line.Broken(along)) return;
            Station s = line.At(along);
            float g = line.GroundAlong(s, 1f);
            float bottom = g - SinkM;
            float top = Math.Max(s.Crest, g + MinHeightM);
            into.Add(Piece(WallPieceKind.Pier, s.X, bottom, s.Z, s.Yaw, 1f, top - UnderCopingM - bottom, 1f));
            into.Add(Piece(WallPieceKind.PierCap, s.X, top, s.Z, s.Yaw, 1f, 1f, 1f));
        }

        static WallPiece Piece(WallPieceKind kind, float x, float y, float z, float yaw, float sx, float sy, float sz) =>
            new WallPiece { Kind = kind, X = x, Y = y, Z = z, Yaw = Wrap(yaw), ScaleX = sx, ScaleY = Math.Max(0.01f, sy), ScaleZ = Math.Max(0.01f, sz) };

        const float Deg = (float)(Math.PI / 180.0);

        /// <summary>An angle brought into (-π, π].</summary>
        static float Wrap(float a)
        {
            while (a > Math.PI) a -= 2f * (float)Math.PI;
            while (a <= -Math.PI) a += 2f * (float)Math.PI;
            return a;
        }

        /// <summary>A point on the line: where, which way it runs there (unit dx, dz and the yaw), and the crest and foot there.</summary>
        struct Station
        {
            public float X, Z, Dx, Dz, Yaw, Crest, Foot;
        }

        /// <summary>A wall's line, measured: where each point is along it, and what is open (gates, a breach).</summary>
        sealed class Line
        {
            public readonly WaterWall Wall;
            public readonly float[] Cum;
            public readonly float Total;
            readonly int m_N;
            readonly Func<float, float, float> m_Ground;

            public Line(WaterWall w, int n, Func<float, float, float> ground)
            {
                Wall = w;
                m_N = n;
                m_Ground = ground;
                Cum = new float[n];
                double sum = 0;
                for (int i = 1; i < n; i++)
                {
                    double dx = w.Xs[i] - w.Xs[i - 1], dz = w.Zs[i] - w.Zs[i - 1];
                    sum += Math.Sqrt(dx * dx + dz * dz);
                    Cum[i] = (float)sum;
                }

                Total = Cum[n - 1];
            }

            public float Ground(float x, float z) => m_Ground(x, z);

            /// <summary>Within a breach: nothing is drawn there.</summary>
            public bool Broken(float along) =>
                Wall.Breached && Math.Abs(along - Wall.BreachAlong) < Wall.BreachWidthM * 0.5f;

            /// <summary>Within a breach or a gate's opening: no wall is drawn there.</summary>
            public bool Open(float along)
            {
                if (Broken(along)) return true;
                foreach (WallGate g in Wall.Gates)
                {
                    if (Math.Abs(along - g.Along) < g.WidthM * 0.5f) return true;
                }

                return false;
            }

            /// <summary>The yaw of the stretch ending at point <paramref name="i"/> (NaN where it has no length).</summary>
            public float Heading(int i)
            {
                float dx = Wall.Xs[i] - Wall.Xs[i - 1], dz = Wall.Zs[i] - Wall.Zs[i - 1];
                return dx * dx + dz * dz < 1e-8f ? float.NaN : (float)Math.Atan2(dx, dz);
            }

            /// <summary>Point <paramref name="i"/> of the line, heading as the stretch that ends there.</summary>
            public Station Point(int i)
            {
                Station s = At(Cum[i]);
                s.X = Wall.Xs[i];
                s.Z = Wall.Zs[i];
                s.Crest = Wall.TopAt(i);
                s.Foot = Wall.FootAt(i);
                return s;
            }

            /// <summary>The station <paramref name="along"/> metres from the line's first point.</summary>
            public Station At(float along)
            {
                along = Math.Max(0f, Math.Min(Total, along));
                int i = 1;
                while (i < m_N - 1 && (Cum[i] < along || Cum[i] - Cum[i - 1] < 1e-4f)) i++;
                float length = Cum[i] - Cum[i - 1];
                float t = length < 1e-4f ? 0f : (along - Cum[i - 1]) / length;
                t = Math.Max(0f, Math.Min(1f, t));
                float dx = Wall.Xs[i] - Wall.Xs[i - 1], dz = Wall.Zs[i] - Wall.Zs[i - 1];
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                var s = new Station
                {
                    X = Wall.Xs[i - 1] + dx * t,
                    Z = Wall.Zs[i - 1] + dz * t,
                    Dx = d < 1e-6f ? 0f : dx / d,
                    Dz = d < 1e-6f ? 1f : dz / d,
                };
                s.Yaw = (float)Math.Atan2(s.Dx, s.Dz);
                s.Crest = Wall.TopAt(i - 1) + (Wall.TopAt(i) - Wall.TopAt(i - 1)) * t;
                float f0 = Wall.FootAt(i - 1), f1 = Wall.FootAt(i);
                s.Foot = float.IsNaN(f0) ? f1 : float.IsNaN(f1) ? f0 : f0 + (f1 - f0) * t;
                return s;
            }

            /// <summary>The lowest ground under a piece this long centred on the station, on the line.</summary>
            public float GroundAlong(Station s, float length)
            {
                float h = length * 0.5f;
                float g = Ground(s.X, s.Z);
                if (h > 0f)
                {
                    g = Math.Min(g, Ground(s.X - s.Dx * h, s.Z - s.Dz * h));
                    g = Math.Min(g, Ground(s.X + s.Dx * h, s.Z + s.Dz * h));
                }

                return g;
            }

            /// <summary>
            /// Where a stretched face starts: below the lowest ground under it, or
            /// its foot (a quay's bed, a retaining wall's low side) where lower;
            /// a retaining wall with no foot looks for its low side's ground.
            /// </summary>
            public float Bottom(Station s, float length)
            {
                float g = GroundAlong(s, length);
                if (Wall.Kind == WallKind.Retaining || Wall.Kind == WallKind.Quay)
                {
                    // The low side: right of the line when the wall holds its ground on the left.
                    float side = Wall.HighSideLeft ? 1f : -1f;
                    g = Math.Min(g, Ground(s.X + s.Dz * LowSideM * side, s.Z - s.Dx * LowSideM * side));
                }

                if (!float.IsNaN(s.Foot)) g = Math.Min(g, s.Foot);
                return g - SinkM;
            }

            /// <summary>The yaw a one-sided piece is turned to: its ground on the left (the model's +X), half a turn more when the wall holds it on the right.</summary>
            public float FacingYaw(float yaw) =>
                (Wall.Kind == WallKind.Retaining || Wall.Kind == WallKind.Quay) && !Wall.HighSideLeft ? yaw + (float)Math.PI : yaw;
        }
    }
}
