using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>What a piece of a drawn wall, levee, quay or canal wall is (issue #890).</summary>
    public enum WallPieceKind : byte
    {
        /// <summary>A wall's, a retaining wall's, a quay's or a canal's face: stretched in height from below the ground (or the bed) to just under the crest.</summary>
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

        /// <summary>A closed gate's leaf: stretched from the ground to the crest.</summary>
        GateLeaf,

        /// <summary>A gate's sill at the ground, open or closed.</summary>
        GateSill,

        /// <summary>A canal wall's coping with a ladder down its face (every <see cref="WallPieces.LadderSpacingM"/>).</summary>
        CopingLadder,

        /// <summary>A canal wall's coping with a mooring ring (every <see cref="WallPieces.RingSpacingM"/>).</summary>
        CopingRing,
    }

    /// <summary>
    /// One model instance of a wall, levee, quay or canal wall (issue #890):
    /// its model, where its origin goes on the map, how far it is turned,
    /// stretched and sheared. Each model is authored a metre long along its
    /// +Z (z from -0.5 to 0.5), a metre tall where it is stretched in height,
    /// with the ground it holds up (a retaining wall's high side, a quay's or
    /// canal's land, a levee side's outward run) on its glTF +X: the game
    /// negates X on import, so that side comes out on the left of the line,
    /// and <see cref="Yaw"/> is half a turn more for a wall that holds its
    /// ground on the right. The world matrix is
    /// <c>T(X, Y, Z) · R(Yaw) · Shear · S(ScaleX, ScaleY, ScaleZ)</c>, the shear
    /// adding <see cref="Shear"/> times the scaled x to z: the piece's ends
    /// lie at <c>z = ±ScaleZ / 2 + Shear · x</c>, so they meet the next piece on
    /// the bisector of a bend (a mitre). A taper model
    /// (<see cref="WallPieces.TaperOf"/>) has its far end authored at
    /// <c>z = 0.5 + μ x</c> (μ = ±<see cref="WallPieces.TaperSkew"/>, in the
    /// game's axes), so one piece goes from one end's slant to another's.
    /// </summary>
    public struct WallPiece
    {
        public WallPieceKind Kind;

        /// <summary>The model, a short id in <c>core.europe-utilities</c> (Tools/assets/europe_utilities.py).</summary>
        public string Model;

        /// <summary>The model's origin on the map, metres (x east, y up, z north).</summary>
        public float X, Y, Z;

        /// <summary>Turned clockwise from north, radians (as <c>atan2(dx, dz)</c> of the way it runs).</summary>
        public float Yaw;

        /// <summary>The scale across the line, in height and along it (the piece's length on its origin's line, metres).</summary>
        public float ScaleX, ScaleY, ScaleZ;

        /// <summary>Metres the piece's z moves for each metre of its scaled x: its near end's slant.</summary>
        public float Shear;
    }

    /// <summary>
    /// Lays out the modelled pieces of a wall, levee, quay or walled canal
    /// along its line (issue #890; Tiago's decisions of 8 December 2026):
    /// about one piece a metre, each turned along its stretch of line and
    /// stretched in height from the ground (a quay's or canal's bed, a
    /// retaining wall's low side) to the crest at that point; the crest is
    /// the simulation's (<see cref="WaterWall.TopAt"/>, a canal pound's level),
    /// this only draws it.
    /// <para>Bends are mitred: the pieces either side of a bend are sheared so
    /// their ends meet on its bisector, with no gap or overlap; where a stretch
    /// has a different slant at each end, one taper piece in its middle goes
    /// from the one to the other. A bend it cannot mitre fully (sharper than
    /// <see cref="MaxBendDegrees"/>, or one whose taper would not fit a short
    /// stretch beside it) is hidden instead: the wall stops square either side
    /// and a pier, widened to cover the ends, stands over the joint (the
    /// concrete <c>wall-pier</c>, or <c>wall-pier-masonry</c> for gravity walls,
    /// quays and canal walls; sheet piles borrow the concrete one); a levee's
    /// crest and side are fanned round the outside of the bend,
    /// as at its rounded ends. A run of wall ends square: on a pier
    /// (flood walls, concrete and masonry retaining walls, either side of a
    /// gate), or for a levee rounded off by a fan of its crest and side, its
    /// sides at a breach trimmed back so the gap is the breach's width at the
    /// levee's foot. A gate is two piers, a sill and, when closed, its leaf; a
    /// breach is left open.</para>
    /// Unity-free, tested in .NET (<c>WallPiecesTests</c>); <c>NetworkLinesView</c> draws the pieces.
    /// </summary>
    public static class WallPieces
    {
        /// <summary>The length of a piece, metres: a stretch is cut into as many as are nearest to this.</summary>
        public const float PieceM = 1f;

        /// <summary>A stretched face goes this far below the ground (or the bed) it stands on, metres, so it never floats on a slope.</summary>
        public const float SinkM = 0.3f;

        /// <summary>A face stops this far under the crest, inside its coping, so the two tops are never in one plane, metres.</summary>
        public const float UnderCopingM = 0.1f;

        /// <summary>The lowest a stretched face is drawn, metres.</summary>
        public const float MinHeightM = 0.3f;

        /// <summary>Most degrees a levee's rounded end turns between two pieces.</summary>
        public const float FanStepDegrees = 15f;

        /// <summary>A bend sharper than this is mitred as if it were this sharp, degrees.</summary>
        public const float MaxBendDegrees = 150f;

        /// <summary>How far to the low side a retaining wall's foot is looked for, metres.</summary>
        public const float LowSideM = 1.5f;

        /// <summary>A taper model's far end runs at z = 0.5 + μ x, μ = ± this (game axes, model metres).</summary>
        public const float TaperSkew = 0.25f;

        /// <summary>A canal wall's half thickness: its middle stands this far outside the water's edge, metres.</summary>
        public const float CanalWallHalfM = 0.3f;

        /// <summary>A canal wall's ladders and mooring rings, metres apart (estimates of common practice).</summary>
        public const float LadderSpacingM = 40f, RingSpacingM = 10f;

        /// <summary>No ladder nearer a wall's end than this, metres.</summary>
        public const float LadderEndClearM = 5f;

        /// <summary>The model pier's width, metres (<c>wall-pier</c>): a pier at a bend is scaled up from it to hide the joint.</summary>
        public const float PierM = 0.9f;

        // ------------------------------------------------------------ models

        /// <summary>What is drawn: the kind of wall, and for a retaining wall its type.</summary>
        enum Works : byte { FloodWall, Cantilever, Gravity, SheetPile, Levee, Quay, Canal }

        static Works WorksOf(WallKind kind, RetainingType type) => kind switch
        {
            WallKind.Levee => Works.Levee,
            WallKind.Quay => Works.Quay,
            WallKind.Retaining => type == RetainingType.Gravity ? Works.Gravity : type == RetainingType.SheetPile ? Works.SheetPile : Works.Cantilever,
            _ => Works.FloodWall,
        };

        static string Model(Works w, WallPieceKind piece)
        {
            switch (piece)
            {
                case WallPieceKind.Body:
                    return w switch
                    {
                        Works.Quay => "quay-wall",
                        Works.Canal => "canal-wall",
                        Works.Gravity => "retaining-wall-gravity",
                        Works.SheetPile => "retaining-wall-sheet-pile",
                        Works.Cantilever => "retaining-wall",
                        _ => "flood-wall",
                    };
                case WallPieceKind.Coping:
                    return w switch
                    {
                        Works.Quay => "quay-coping",
                        Works.Canal => "canal-wall-coping",
                        Works.SheetPile => "sheet-pile-capping",
                        Works.Gravity or Works.Cantilever => "retaining-wall-coping",
                        _ => "flood-wall-coping",
                    };
                case WallPieceKind.CopingBollard: return "quay-coping-bollard";
                case WallPieceKind.CopingFender: return "quay-coping-fender";
                case WallPieceKind.CopingLadder: return "canal-wall-coping-ladder";
                case WallPieceKind.CopingRing: return "canal-wall-coping-ring";
                case WallPieceKind.LeveeCrest: return "levee-crest";
                case WallPieceKind.LeveeSlope: return "levee-slope";
                case WallPieceKind.Pier: return Masonry(w) ? "wall-pier-masonry" : "wall-pier";
                case WallPieceKind.PierCap: return Masonry(w) ? "wall-pier-masonry-cap" : "wall-pier-cap";
                case WallPieceKind.GateLeaf: return "flood-gate-leaf";
                default: return "flood-gate-sill";
            }
        }

        /// <summary>Whether the works are masonry (gravity walls, quays, canal walls): their piers are dressed stone to match.</summary>
        static bool Masonry(Works w) => w == Works.Gravity || w == Works.Quay || w == Works.Canal;

        static WallPieceKind[] KindsOf(Works w) => w switch
        {
            Works.Levee => new[] { WallPieceKind.LeveeCrest, WallPieceKind.LeveeSlope, WallPieceKind.Pier, WallPieceKind.PierCap, WallPieceKind.GateLeaf, WallPieceKind.GateSill },
            Works.Quay => new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.CopingBollard, WallPieceKind.CopingFender, WallPieceKind.Pier, WallPieceKind.PierCap },
            Works.Canal => new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.CopingLadder, WallPieceKind.CopingRing, WallPieceKind.Pier, WallPieceKind.PierCap },
            Works.SheetPile => new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.Pier, WallPieceKind.PierCap },
            Works.Cantilever or Works.Gravity => new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.Pier, WallPieceKind.PierCap },
            _ => new[] { WallPieceKind.Body, WallPieceKind.Coping, WallPieceKind.Pier, WallPieceKind.PierCap, WallPieceKind.GateLeaf, WallPieceKind.GateSill },
        };

        /// <summary>Whether pieces of this kind run along the line, and so have taper models.</summary>
        public static bool Tapers(WallPieceKind kind) =>
            kind == WallPieceKind.Body || kind == WallPieceKind.Coping || kind == WallPieceKind.LeveeCrest || kind == WallPieceKind.LeveeSlope
            || kind == WallPieceKind.GateSill || kind == WallPieceKind.GateLeaf;

        /// <summary>The taper model of a piece's model: its far end slanting by +<see cref="TaperSkew"/> (plus) or -<see cref="TaperSkew"/> more than its near end.</summary>
        public static string TaperOf(string model, bool plus) => model + (plus ? "-taper-plus" : "-taper-minus");

        /// <summary>The model of a piece of a wall of this kind and type (not a taper): a short id in <c>core.europe-utilities</c>.</summary>
        public static string ModelOf(WallKind kind, RetainingType type, WallPieceKind piece) => Model(WorksOf(kind, type), piece);

        /// <summary>The model of a piece of a walled canal's bank (not a taper).</summary>
        public static string CanalModelOf(WallPieceKind piece) => Model(Works.Canal, piece);

        /// <summary>Every model a wall of this kind and type may be drawn with, tapers included.</summary>
        public static List<string> ModelsOf(WallKind kind, RetainingType type) => ModelsOf(WorksOf(kind, type));

        /// <summary>Every model a walled canal's banks may be drawn with, tapers included.</summary>
        public static List<string> CanalModels() => ModelsOf(Works.Canal);

        /// <summary>Every model walls, levees, quays and canal walls are drawn with.</summary>
        public static List<string> AllModels()
        {
            var all = new List<string>();
            foreach (Works w in (Works[])Enum.GetValues(typeof(Works)))
            {
                foreach (string id in ModelsOf(w))
                {
                    if (!all.Contains(id)) all.Add(id);
                }
            }

            return all;
        }

        static List<string> ModelsOf(Works w)
        {
            var ids = new List<string>();
            foreach (WallPieceKind k in KindsOf(w))
            {
                string id = Model(w, k);
                ids.Add(id);
                if (Tapers(k))
                {
                    ids.Add(TaperOf(id, true));
                    ids.Add(TaperOf(id, false));
                }
            }

            return ids;
        }

        /// <summary>Whether a wall of this kind and type ends on a pier (flood walls, concrete and masonry retaining walls).</summary>
        public static bool EndsOnPiers(WallKind kind, RetainingType type) => EndsOnPiers(WorksOf(kind, type));

        static bool EndsOnPiers(Works w) => w == Works.FloodWall || w == Works.Cantilever || w == Works.Gravity;

        // ------------------------------------------------------------ layout

        /// <summary>Adds the pieces of <paramref name="w"/> to <paramref name="into"/>, standing on <paramref name="ground"/> (the height at x, z).</summary>
        public static void Layout(WaterWall w, Func<float, float, float> ground, List<WallPiece> into)
        {
            if (w?.Xs == null || w.Zs == null || ground == null || into == null) return;
            int n = Math.Min(w.Xs.Length, w.Zs.Length);
            var tops = new float[n];
            var feet = new float[n];
            for (int i = 0; i < n; i++)
            {
                tops[i] = w.TopAt(i);
                feet[i] = w.FootAt(i);
            }

            var spec = new Spec
            {
                Works = WorksOf(w.Kind, w.Type),
                HighLeft = w.HighSideLeft,
                BreachAlong = w.Breached ? w.BreachAlong : float.NaN,
                BreachWidth = w.BreachWidthM,
            };
            foreach (WallGate g in w.Gates) spec.Gates.Add((g.Along, g.WidthM, g.Closed));
            Lay(spec, w.Xs, w.Zs, tops, feet, n, ground, into);
        }

        /// <summary>
        /// Adds the pieces of a walled canal's banks (issue #890): a wall each
        /// side, its middle <see cref="CanalWallHalfM"/> beyond the water's
        /// edge at each point's width, mitred at the bends; from below the bed
        /// (the pound's level less the depth) to the water plus its freeboard,
        /// or to the bank's ground where that is higher; its land on the
        /// outside. A pound's level holds to its lock, where the wall steps.
        /// </summary>
        public static void LayoutCanal(WaterCanal c, Func<float, float, float> ground, List<WallPiece> into)
        {
            if (c?.Xs == null || c.Zs == null || ground == null || into == null || c.Bank != CanalBank.Walled || c.Pounds.Count == 0) return;
            int n0 = Math.Min(c.Xs.Length, c.Zs.Length);
            if (n0 < 2) return;

            // The line, with a point either side of each lock so the wall steps there.
            var xs = new List<float>();
            var zs = new List<float>();
            var widths = new List<float>();
            var depths = new List<float>();
            var alongs = new List<float>();
            float along = 0f;
            for (int i = 0; i < n0; i++)
            {
                if (i > 0)
                {
                    float dx = c.Xs[i] - c.Xs[i - 1], dz = c.Zs[i] - c.Zs[i - 1];
                    float length = (float)Math.Sqrt(dx * dx + dz * dz);
                    for (int k = 0; k < c.Pounds.Count - 1; k++)
                    {
                        float b = c.Pounds[k].ToAlong;
                        foreach (float at in new[] { b - 0.05f, b + 0.05f })
                        {
                            if (at <= along + 0.01f || at >= along + length - 0.01f) continue;
                            float t = (at - along) / length;
                            xs.Add(c.Xs[i - 1] + dx * t);
                            zs.Add(c.Zs[i - 1] + dz * t);
                            widths.Add(Lerp(At(c.Widths, i - 1), At(c.Widths, i), t));
                            depths.Add(Lerp(At(c.Depths, i - 1), At(c.Depths, i), t));
                            alongs.Add(at);
                        }
                    }

                    along += length;
                }

                xs.Add(c.Xs[i]);
                zs.Add(c.Zs[i]);
                widths.Add(At(c.Widths, i));
                depths.Add(At(c.Depths, i));
                alongs.Add(along);
            }

            int n = xs.Count;
            float total = along;
            for (int side = 0; side < 2; side++)
            {
                // Left bank first (its land on the left), then the right.
                float sign = side == 0 ? -1f : 1f;
                var bx = new float[n];
                var bz = new float[n];
                var tops = new float[n];
                var feet = new float[n];
                for (int i = 0; i < n; i++)
                {
                    // The mitred offset: along the bisector of the two stretches' right-hand normals, so the bank keeps its distance.
                    float rx = 0f, rz = 0f, px = 0f, pz = 0f;
                    bool first = true;
                    for (int j = Math.Max(1, i); j <= Math.Min(n - 1, i + 1); j++)
                    {
                        float dx = xs[j] - xs[j - 1], dz = zs[j] - zs[j - 1];
                        float d = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (d < 1e-4f) continue;
                        if (first)
                        {
                            px = dz / d;
                            pz = -dx / d;
                            first = false;
                        }

                        rx += dz / d;
                        rz += -dx / d;
                    }

                    float rl = (float)Math.Sqrt(rx * rx + rz * rz);
                    if (rl < 1e-4f)
                    {
                        rx = px;
                        rz = pz;
                        rl = 1f;
                    }

                    rx /= rl;
                    rz /= rl;
                    float offset = (Math.Max(0.5f, widths[i] * 0.5f) + CanalWallHalfM) / Math.Max(0.3f, rx * px + rz * pz);
                    bx[i] = xs[i] + rx * offset * sign;
                    bz[i] = zs[i] + rz * offset * sign;
                    float level = c.Pounds[c.PoundAt(alongs[i])].Level;
                    float land = ground(bx[i] + rx * LowSideM * sign, bz[i] + rz * LowSideM * sign);
                    tops[i] = Math.Max(level + WaterworksDesign.FreeboardM, land);
                    feet[i] = level - depths[i];
                }

                var spec = new Spec { Works = Works.Canal, HighLeft = side == 0 };
                if (c.Breached && !float.IsNaN(c.BreachAlong) && total > 0f)
                {
                    // The bank's own length differs a little from the canal's on a bend: the breach at the same share of it.
                    float bankTotal = 0f;
                    for (int i = 1; i < n; i++) bankTotal += Distance(bx[i - 1], bz[i - 1], bx[i], bz[i]);
                    spec.BreachAlong = c.BreachAlong * bankTotal / total;
                    spec.BreachWidth = c.BreachWidthM;
                }

                Lay(spec, bx, bz, tops, feet, n, ground, into);
            }
        }

        /// <summary>A canal's width or depth at a point (3 m where it has none).</summary>
        static float At(float[] values, int k) => values == null || values.Length == 0 ? 3f : values[Math.Max(0, Math.Min(values.Length - 1, k))];

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        static float Distance(float x0, float z0, float x1, float z1) => (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));

        /// <summary>What to draw along a line: the works, which side its ground is on, its gates and its breach.</summary>
        sealed class Spec
        {
            public Works Works;
            public bool HighLeft;
            public readonly List<(float along, float width, bool closed)> Gates = new List<(float, float, bool)>();
            public float BreachAlong = float.NaN, BreachWidth;
        }

        /// <summary>How a run of pieces is placed across the line: which pieces, where their origin is across it, and whether they are turned half round.</summary>
        struct Strand
        {
            public WallPieceKind Kind;

            /// <summary>The origin's place across the line, metres right of it (negative: left).</summary>
            public float X0;

            public bool Rotated;
        }

        enum End : byte { Line, Gate, Breach, Bend }

        /// <summary>Half the width of a wall's widest strand (its face or coping), metres; 0 for a levee.</summary>
        static float HalfWidth(Works w) => w switch
        {
            Works.FloodWall => 0.32f,
            Works.Cantilever => 0.42f,
            Works.Gravity => 0.9f,
            Works.SheetPile => 0.35f,
            Works.Quay => 0.8f,
            Works.Canal => 0.37f,
            _ => 0f,
        };

        /// <summary>How far a wall stops short of a bend it cannot mitre, either side, for the pier there to hide the joint: half the pier's width (0 for a levee).</summary>
        static float BendGap(Works w) => w == Works.Levee ? 0f : Math.Max(PierM * 0.5f, HalfWidth(w));

        static void Lay(Spec spec, IReadOnlyList<float> xsIn, IReadOnlyList<float> zsIn, float[] topsIn, float[] feetIn, int nIn, Func<float, float, float> ground, List<WallPiece> into)
        {
            Line line = Line.Make(spec, xsIn, zsIn, topsIn, feetIn, nIn, ground);
            if (line == null) return;
            line.FindBreaks();
            bool flip = !spec.HighLeft && spec.Works != Works.Levee && spec.Works != Works.FloodWall;
            Strand[] strands = spec.Works == Works.Levee
                ? new[]
                {
                    new Strand { Kind = WallPieceKind.LeveeCrest },
                    new Strand { Kind = WallPieceKind.LeveeSlope, X0 = -WaterworksDesign.LeveeCrestWidthM * 0.5f },
                    new Strand { Kind = WallPieceKind.LeveeSlope, X0 = WaterworksDesign.LeveeCrestWidthM * 0.5f, Rotated = true },
                }
                : new[]
                {
                    new Strand { Kind = WallPieceKind.Body, Rotated = flip },
                    new Strand { Kind = WallPieceKind.Coping, Rotated = flip },
                };

            foreach ((float from, End fromEnd, float to, End toEnd) in Runs(line))
            {
                foreach (Strand s in strands) LayStrand(line, s, from, to, into);
                if (spec.Works == Works.Levee)
                {
                    if (fromEnd != End.Gate && fromEnd != End.Bend) RoundEnd(line, from, backwards: true, into);
                    if (toEnd != End.Gate && toEnd != End.Bend) RoundEnd(line, to, backwards: false, into);
                }
                else if (EndsOnPiers(spec.Works))
                {
                    if (fromEnd == End.Line) Pier(line, from, into);
                    if (toEnd == End.Line) Pier(line, to, into);
                }
            }

            // Bends it cannot mitre: a pier over the joint, or on a levee a fan of its crest and side round the outside of the bend.
            for (int v = 1; v < line.N - 1; v++)
            {
                if (!line.Break[v] || line.Broken(line.Cum[v]) || line.InGate(line.Cum[v])) continue;
                if (spec.Works == Works.Levee) BendFan(line, v, into);
                else BendPier(line, v, into);
            }

            // The gates: a pier either side, a sill across and, closed, the leaf.
            foreach ((float along, float width, bool closed) in spec.Gates)
            {
                float from = Math.Max(0f, along - width * 0.5f), to = Math.Min(line.Total, along + width * 0.5f);
                if (to - from < 0.01f) continue;
                Pier(line, from, into);
                Pier(line, to, into);
                foreach ((float a, float b) in line.Unbroken(from, to))
                {
                    LayStrand(line, new Strand { Kind = WallPieceKind.GateSill }, a, b, into);
                    if (closed) LayStrand(line, new Strand { Kind = WallPieceKind.GateLeaf }, a, b, into);
                }
            }
        }

        /// <summary>
        /// The runs of wall along the line: from its start to its end, less
        /// its gates' openings and its breach; a levee's run is trimmed back
        /// from a breach by its rounded end's reach, so the gap is the
        /// breach's width at its foot. A bend it cannot mitre cuts it too
        /// (by <see cref="BendGap"/> either side), its runs ending square there.
        /// </summary>
        static List<(float, End, float, End)> Runs(Line line)
        {
            var cuts = new List<(float a, float b, End kind)>();
            float gap = BendGap(line.Spec.Works);
            for (int v = 1; v < line.N - 1; v++)
            {
                if (line.Break[v]) cuts.Add((line.Cum[v] - gap, line.Cum[v] + gap, End.Bend));
            }

            foreach ((float along, float width, bool _) in line.Spec.Gates) cuts.Add((along - width * 0.5f, along + width * 0.5f, End.Gate));
            if (!float.IsNaN(line.Spec.BreachAlong))
            {
                float a = line.Spec.BreachAlong - line.Spec.BreachWidth * 0.5f, b = line.Spec.BreachAlong + line.Spec.BreachWidth * 0.5f;
                if (line.Spec.Works == Works.Levee)
                {
                    a -= line.ReachFrom(a, -1f);
                    b += line.ReachFrom(b, 1f);
                }

                cuts.Add((a, b, End.Breach));
            }

            cuts.Sort((p, q) => p.a.CompareTo(q.a));
            var runs = new List<(float, End, float, End)>();
            float start = 0f;
            End startEnd = End.Line;
            foreach ((float a, float b, End kind) in cuts)
            {
                if (a - start > 0.05f) runs.Add((start, startEnd, Math.Min(a, line.Total), a >= line.Total ? End.Line : kind));
                if (b > start)
                {
                    start = b;
                    startEnd = kind;
                }
            }

            if (line.Total - start > 0.05f) runs.Add((Math.Max(0f, start), start <= 0f ? End.Line : startEnd, line.Total, End.Line));
            return runs;
        }

        /// <summary>
        /// One strand of pieces from <paramref name="from"/> to <paramref name="to"/>
        /// metres along the line: square at the ends, mitred at the bends
        /// between, a stretch at a time.
        /// </summary>
        static void LayStrand(Line line, Strand s, float from, float to, List<WallPiece> into)
        {
            for (int i = 1; i < line.N; i++)
            {
                float s0 = Math.Max(from, line.Cum[i - 1]), s1 = Math.Min(to, line.Cum[i]);
                if (s1 - s0 < 0.01f) continue;
                // At a bend inside the run, the slant the bend wants (reduced for this strand where needed); square at the run's ends.
                float k0 = s0 <= line.Cum[i - 1] + 1e-4f && i - 1 >= 1 && from < line.Cum[i - 1] - 1e-3f ? line.Tilt(s, i - 1) : 0f;
                float k1 = s1 >= line.Cum[i] - 1e-4f && i <= line.N - 2 && to > line.Cum[i] + 1e-3f ? -line.Tilt(s, i) : 0f;
                float z0 = s0 - line.Cum[i - 1], z1 = s1 - line.Cum[i - 1];
                float delta = k1 - k0;
                if (Math.Abs(delta) < 1e-4f)
                {
                    Parallelograms(line, s, i, z0, z1, k0, into);
                    continue;
                }

                // One taper in the middle, as long on the line as its model needs for this change of slant on the origin's line.
                float mid = (z0 + z1) * 0.5f;
                Role(line, s, line.AtSeg(i, mid), 1f, out _, out float sx, out _);
                float centre = Math.Max(0.02f, Math.Min(z1 - z0, Math.Abs(delta) * sx / TaperSkew - delta * s.X0));
                float t0 = Math.Max(z0, mid - centre * 0.5f), t1 = Math.Min(z1, mid + centre * 0.5f);
                if (t0 - z0 > 0.01f) Parallelograms(line, s, i, z0, t0, k0, into);
                else t0 = z0;
                if (z1 - t1 > 0.01f) Parallelograms(line, s, i, t1, z1, k1, into);
                else t1 = z1;
                Emit(line, s, i, t0, t1, k0, k1, true, into);
            }
        }

        /// <summary>The pieces of a strand from <paramref name="z0"/> to <paramref name="z1"/> metres along stretch <paramref name="i"/>, all at one slant.</summary>
        static void Parallelograms(Line line, Strand s, int i, float z0, float z1, float k, List<WallPiece> into)
        {
            int count = Math.Max(1, (int)Math.Round((z1 - z0) / PieceM));
            float step = (z1 - z0) / count;
            for (int j = 0; j < count; j++) Emit(line, s, i, z0 + j * step, z0 + (j + 1) * step, k, k, false, into);
        }

        /// <summary>One piece of a strand on stretch <paramref name="i"/>, from <paramref name="zn"/> to <paramref name="zf"/> metres along it on the line, its ends slanting by <paramref name="kn"/> and <paramref name="kf"/>.</summary>
        static void Emit(Line line, Strand s, int i, float zn, float zf, float kn, float kf, bool taper, List<WallPiece> into)
        {
            float zc = (zn + zf) * 0.5f;
            Station st = line.AtSeg(i, zc);
            Role(line, s, st, zf - zn, out float y, out float sx, out float sy);
            // On the origin's own line, x0 right of the line: where the slanted ends cross it.
            float x0 = s.X0;
            float near = zn + kn * x0, far = zf + kf * x0;
            float centre = (near + far) * 0.5f;
            float px = line.Xs[i - 1] + st.Dx * centre + st.Dz * x0, pz = line.Zs[i - 1] + st.Dz * centre - st.Dx * x0;
            // A piece turned half round sees its ends the other way about; a slant is the same number either way.
            float nearLocal = s.Rotated ? kf : kn, farLocal = s.Rotated ? kn : kf;
            WallPieceKind kind = s.Kind;
            if (!taper && s.Kind == WallPieceKind.Coping)
            {
                float a = line.Cum[i - 1] + zn, b = line.Cum[i - 1] + zf;
                if (line.Spec.Works == Works.Quay)
                {
                    if (HasMark(a, b, 0f, WaterworksDesign.BollardSpacingM, line.Total)) kind = WallPieceKind.CopingBollard;
                    else if (HasMark(a, b, WaterworksDesign.BollardSpacingM * 0.5f, WaterworksDesign.BollardSpacingM, line.Total)) kind = WallPieceKind.CopingFender;
                }
                else if (line.Spec.Works == Works.Canal)
                {
                    if (HasMark(a, b, LadderSpacingM * 0.5f, LadderSpacingM, line.Total, out float mark) && mark >= LadderEndClearM - 1e-3f && mark <= line.Total - LadderEndClearM + 1e-3f) kind = WallPieceKind.CopingLadder;
                    else if (HasMark(a, b, RingSpacingM * 0.5f, RingSpacingM, line.Total)) kind = WallPieceKind.CopingRing;
                }
            }

            string model = Model(line.Spec.Works, kind);
            if (taper) model = TaperOf(model, farLocal - nearLocal > 0f);
            into.Add(new WallPiece
            {
                Kind = kind,
                Model = model,
                X = px,
                Y = y,
                Z = pz,
                Yaw = Wrap(st.Yaw + (s.Rotated ? (float)Math.PI : 0f)),
                ScaleX = sx,
                ScaleY = Math.Max(0.01f, sy),
                ScaleZ = Math.Max(0.01f, far - near),
                Shear = nearLocal,
            });
        }

        /// <summary>Where a strand's piece stands at a station, and how it is stretched across and in height.</summary>
        static void Role(Line line, Strand s, Station st, float length, out float y, out float sx, out float sy)
        {
            sx = 1f;
            sy = 1f;
            switch (s.Kind)
            {
                case WallPieceKind.LeveeCrest:
                {
                    y = Math.Max(st.Crest, line.GroundAlong(st, length) + MinHeightM);
                    return;
                }
                case WallPieceKind.LeveeSlope:
                {
                    float lineGround = line.GroundAlong(st, length);
                    float crest = Math.Max(st.Crest, lineGround + MinHeightM);
                    // Out to the left (x0 < 0) or the right: where its toe would be, and the lower ground there.
                    float side = s.X0 < 0f ? -1f : 1f;
                    float run = Math.Abs(s.X0) + WaterworksDesign.LeveeSlope * (crest - lineGround);
                    float toe = line.Ground(st.X + st.Dz * run * side, st.Z - st.Dx * run * side);
                    float height = Math.Max(MinHeightM, crest - Math.Min(lineGround, toe));
                    y = crest - height;
                    sx = height;
                    sy = height;
                    return;
                }
                case WallPieceKind.GateSill:
                case WallPieceKind.GateLeaf:
                {
                    float g = line.GroundAlong(st, length);
                    y = g;
                    if (s.Kind == WallPieceKind.GateLeaf) sy = Math.Max(st.Crest, g + MinHeightM) - g;
                    return;
                }
                default:
                {
                    float bottom = line.Bottom(st, length);
                    float top = Math.Max(st.Crest, bottom + SinkM + MinHeightM);
                    if (s.Kind == WallPieceKind.Body)
                    {
                        y = bottom;
                        sy = top - UnderCopingM - bottom;
                    }
                    else y = top;

                    return;
                }
            }
        }

        /// <summary>Whether a mark at <paramref name="first"/>, then every <paramref name="spacing"/>, falls in [a, b) (the line's very end counted in its last piece).</summary>
        static bool HasMark(float a, float b, float first, float spacing, float total) => HasMark(a, b, first, spacing, total, out _);

        static bool HasMark(float a, float b, float first, float spacing, float total, out float mark)
        {
            int j = (int)Math.Ceiling((a - first) / spacing - 1e-4f);
            mark = first + Math.Max(0, j) * spacing;
            if (mark > total + 1e-3f) return false;
            return mark >= a - 1e-3f && (mark < b - 1e-3f || b >= total - 1e-3f);
        }

        /// <summary>A levee's end rounded off: its crest and side turned through half a circle about the end, away from the levee.</summary>
        static void RoundEnd(Line line, float along, bool backwards, List<WallPiece> into)
        {
            if (along < 0f || along > line.Total) return;
            Station s = line.At(along);
            float start = backwards ? s.Yaw + (float)Math.PI : s.Yaw;
            // Sweep the outward side from the end's left (start - 90°) round to its right.
            Fan(line, s, start - (float)Math.PI * 0.5f, (float)Math.PI, into);
        }

        /// <summary>A levee's bend it cannot mitre: its crest and side turned about the bend through its turn, on the outside, where the two runs' square ends leave a wedge.</summary>
        static void BendFan(Line line, int v, List<WallPiece> into)
        {
            float turn = line.Turn(v);
            float sign = turn < 0f ? -1f : 1f;
            // The outside of a turn to the left (counterclockwise, negative) is the right: from the incoming stretch's outward normal round to the outgoing one's.
            Fan(line, line.PointAt(v), line.Heading(v) - sign * (float)Math.PI * 0.5f, turn, into);
        }

        /// <summary>A levee's crest and side turned about a station, their outward side from <paramref name="from"/> through <paramref name="sweep"/> radians.</summary>
        static void Fan(Line line, Station s, float from, float sweep, List<WallPiece> into)
        {
            int pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) * 180f / Math.PI / FanStepDegrees - 1e-3f));
            float half = Math.Abs(sweep) / (2f * pieces);
            var crest = new Strand { Kind = WallPieceKind.LeveeCrest };
            var side = new Strand { Kind = WallPieceKind.LeveeSlope, X0 = -WaterworksDesign.LeveeCrestWidthM * 0.5f };
            for (int j = 0; j < pieces; j++)
            {
                // A piece turned to ψ has its left side facing ψ - 90°.
                float outward = from + (j + 0.5f) * sweep / pieces;
                Station t = s;
                t.Yaw = outward + (float)Math.PI * 0.5f;
                t.Dx = (float)Math.Sin(t.Yaw);
                t.Dz = (float)Math.Cos(t.Yaw);
                foreach (Strand st in new[] { crest, side })
                {
                    Role(line, st, t, 0f, out float y, out float sx, out float sy);
                    float reach = st.Kind == WallPieceKind.LeveeCrest ? WaterworksDesign.LeveeCrestWidthM * 0.5f : -st.X0 + WaterworksDesign.LeveeSlope * sx;
                    into.Add(new WallPiece
                    {
                        Kind = st.Kind,
                        Model = Model(Works.Levee, st.Kind),
                        X = t.X + t.Dz * st.X0,
                        Y = y,
                        Z = t.Z - t.Dx * st.X0,
                        Yaw = Wrap(t.Yaw),
                        ScaleX = sx,
                        ScaleY = sy,
                        ScaleZ = 2f * reach * (float)Math.Tan(half) + 0.02f,
                    });
                }
            }
        }

        /// <summary>
        /// A pier over a bend the wall cannot mitre, turned to the bisector and
        /// as wide as needs be to cover the two runs' square ends, which stop
        /// <see cref="BendGap"/> short of the bend: every corner of them lies
        /// within its inscribed circle.
        /// </summary>
        static void BendPier(Line line, int v, List<WallPiece> into)
        {
            Station s = line.PointAt(v);
            float e = BendGap(line.Spec.Works), h = HalfWidth(line.Spec.Works);
            float size = Math.Max(1f, 2f * (float)Math.Sqrt(e * e + h * h) / PierM);
            float g = line.GroundAlong(s, 2f * e);
            float bottom = Math.Min(line.Bottom(s, 2f * e), g - SinkM);
            float top = Math.Max(s.Crest, g + MinHeightM);
            float yaw = Wrap(line.Heading(v) + line.Turn(v) * 0.5f);
            into.Add(new WallPiece { Kind = WallPieceKind.Pier, Model = Model(line.Spec.Works, WallPieceKind.Pier), X = s.X, Y = bottom, Z = s.Z, Yaw = yaw, ScaleX = size, ScaleY = top - UnderCopingM - bottom, ScaleZ = size });
            into.Add(new WallPiece { Kind = WallPieceKind.PierCap, Model = Model(line.Spec.Works, WallPieceKind.PierCap), X = s.X, Y = top, Z = s.Z, Yaw = yaw, ScaleX = size, ScaleY = 1f, ScaleZ = size });
        }

        /// <summary>A pier and its cap at a point of the line (a wall's end, a gate's side).</summary>
        static void Pier(Line line, float along, List<WallPiece> into)
        {
            if (line.Broken(along)) return;
            Station s = line.At(along);
            float g = line.GroundAlong(s, 1f);
            float bottom = g - SinkM;
            float top = Math.Max(s.Crest, g + MinHeightM);
            float yaw = Wrap(s.Yaw);
            into.Add(new WallPiece { Kind = WallPieceKind.Pier, Model = Model(line.Spec.Works, WallPieceKind.Pier), X = s.X, Y = bottom, Z = s.Z, Yaw = yaw, ScaleX = 1f, ScaleY = top - UnderCopingM - bottom, ScaleZ = 1f });
            into.Add(new WallPiece { Kind = WallPieceKind.PierCap, Model = Model(line.Spec.Works, WallPieceKind.PierCap), X = s.X, Y = top, Z = s.Z, Yaw = yaw, ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f });
        }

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

        /// <summary>A line measured: its points with repeats left out, where each is along it, its bends, and what is open on it.</summary>
        sealed class Line
        {
            public Spec Spec;
            public int N;
            public float[] Xs, Zs, Tops, Feet, Cum;
            public float Total;

            /// <summary>Half the turn at each point (radians, clockwise positive; 0 at the ends), and the whole turn, unclamped.</summary>
            float[] m_HalfTurn, m_Turn;

            /// <summary>The bends it cannot mitre fully (sharper than <see cref="MaxBendDegrees"/>, or a taper would not fit a stretch): a pier or fan hides them.</summary>
            public bool[] Break;

            Func<float, float, float> m_Ground;

            public static Line Make(Spec spec, IReadOnlyList<float> xs, IReadOnlyList<float> zs, float[] tops, float[] feet, int n, Func<float, float, float> ground)
            {
                var keep = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    if (keep.Count > 0)
                    {
                        int p = keep[keep.Count - 1];
                        if (Distance(xs[p], zs[p], xs[i], zs[i]) < 1e-3f) continue;
                    }

                    keep.Add(i);
                }

                if (keep.Count < 2) return null;
                int count = keep.Count;
                var line = new Line
                {
                    Spec = spec,
                    N = count,
                    Xs = new float[count],
                    Zs = new float[count],
                    Tops = new float[count],
                    Feet = new float[count],
                    Cum = new float[count],
                    m_HalfTurn = new float[count],
                    m_Turn = new float[count],
                    Break = new bool[count],
                    m_Ground = ground,
                };
                double sum = 0;
                for (int k = 0; k < count; k++)
                {
                    line.Xs[k] = xs[keep[k]];
                    line.Zs[k] = zs[keep[k]];
                    line.Tops[k] = tops[keep[k]];
                    line.Feet[k] = feet[keep[k]];
                    if (k > 0)
                    {
                        sum += Distance(line.Xs[k - 1], line.Zs[k - 1], line.Xs[k], line.Zs[k]);
                        line.Cum[k] = (float)sum;
                    }
                }

                line.Total = line.Cum[count - 1];
                if (line.Total < 0.01f) return null;
                float max = MaxBendDegrees * (float)Math.PI / 180f;
                for (int k = 1; k < count - 1; k++)
                {
                    float turn = Wrap(line.Heading(k + 1) - line.Heading(k));
                    line.m_Turn[k] = turn;
                    line.m_HalfTurn[k] = Math.Max(-max, Math.Min(max, turn)) * 0.5f;
                }

                return line;
            }

            public float Ground(float x, float z) => m_Ground(x, z);

            /// <summary>The turn at point <paramref name="v"/>, radians, clockwise positive.</summary>
            public float Turn(int v) => m_Turn[v];

            /// <summary>
            /// Marks the bends it cannot mitre fully: sharper than
            /// <see cref="MaxBendDegrees"/>, or where a strand's taper for the
            /// bend's slant would not fit the shorter stretch beside it.
            /// </summary>
            public void FindBreaks()
            {
                float max = MaxBendDegrees * (float)Math.PI / 180f;
                Strand[] strands = Spec.Works == Works.Levee
                    ? new[]
                    {
                        new Strand { Kind = WallPieceKind.LeveeCrest },
                        new Strand { Kind = WallPieceKind.LeveeSlope, X0 = -WaterworksDesign.LeveeCrestWidthM * 0.5f },
                        new Strand { Kind = WallPieceKind.LeveeSlope, X0 = WaterworksDesign.LeveeCrestWidthM * 0.5f },
                    }
                    : new[] { new Strand { Kind = WallPieceKind.Body } };
                for (int v = 1; v < N - 1; v++)
                {
                    if (Math.Abs(m_Turn[v]) < 1e-4f) continue;
                    bool brk = Math.Abs(m_Turn[v]) > max;
                    float t = Math.Abs((float)Math.Tan(m_HalfTurn[v]));
                    foreach (Strand s in strands)
                    {
                        if (Limit(s, v) < t - 1e-5f) brk = true;
                    }

                    Break[v] = brk;
                }
            }

            /// <summary>Within a gate's opening.</summary>
            public bool InGate(float along)
            {
                foreach ((float at, float width, bool _) in Spec.Gates)
                {
                    if (Math.Abs(along - at) <= width * 0.5f) return true;
                }

                return false;
            }

            /// <summary>The yaw of the stretch ending at point <paramref name="i"/>.</summary>
            public float Heading(int i) => (float)Math.Atan2(Xs[i] - Xs[i - 1], Zs[i] - Zs[i - 1]);

            /// <summary>
            /// The slant a strand's pieces take leaving bend <paramref name="v"/>
            /// (on the stretch after it; the stretch before it ends at minus
            /// this): the tangent of half the turn, reduced where a taper for it
            /// would not fit on the shorter of the two stretches.
            /// </summary>
            public float Tilt(Strand s, int v)
            {
                if (Break[v]) return 0f;
                float t = (float)Math.Tan(m_HalfTurn[v]);
                float limit = Limit(s, v);
                return Math.Max(-limit, Math.Min(limit, t));
            }

            /// <summary>The most slant a strand can take at bend <paramref name="v"/> with its taper fitting the shorter stretch beside it.</summary>
            float Limit(Strand s, int v)
            {
                float sx = 1f;
                if (s.Kind == WallPieceKind.LeveeSlope) Role(this, s, PointAt(v), 0f, out _, out sx, out _);
                float shorter = Math.Min(Cum[v] - Cum[v - 1], Cum[v + 1] - Cum[v]);
                return 0.45f * shorter / (sx / TaperSkew + Math.Abs(s.X0));
            }

            /// <summary>Within a breach: nothing is drawn there.</summary>
            public bool Broken(float along) =>
                !float.IsNaN(Spec.BreachAlong) && Math.Abs(along - Spec.BreachAlong) < Spec.BreachWidth * 0.5f;

            /// <summary>The parts of [a, b] outside the breach.</summary>
            public IEnumerable<(float, float)> Unbroken(float a, float b)
            {
                if (float.IsNaN(Spec.BreachAlong))
                {
                    yield return (a, b);
                    yield break;
                }

                float c = Spec.BreachAlong - Spec.BreachWidth * 0.5f, d = Spec.BreachAlong + Spec.BreachWidth * 0.5f;
                if (Math.Min(b, c) - a > 0.01f) yield return (a, Math.Min(b, c));
                if (b - Math.Max(a, d) > 0.01f) yield return (Math.Max(a, d), b);
            }

            /// <summary>
            /// How far a levee's rounded end reaches from its centre out to its
            /// toe: its centre is that far from <paramref name="edge"/>, in the
            /// direction <paramref name="away"/> (-1: back along the line).
            /// </summary>
            public float ReachFrom(float edge, float away)
            {
                float reach = 0f;
                for (int pass = 0; pass < 2; pass++)
                {
                    Station s = At(edge + away * reach);
                    float g = GroundAlong(s, 0f);
                    float h = Math.Max(s.Crest, g + MinHeightM) - g;
                    reach = WaterworksDesign.LeveeCrestWidthM * 0.5f + WaterworksDesign.LeveeSlope * h;
                }

                return reach;
            }

            /// <summary>Point <paramref name="v"/> of the line, heading as the stretch after it.</summary>
            public Station PointAt(int v)
            {
                Station s = AtSeg(v + 1, 0f);
                s.Crest = Tops[v];
                s.Foot = Feet[v];
                return s;
            }

            /// <summary>The station <paramref name="along"/> metres from the line's first point.</summary>
            public Station At(float along)
            {
                along = Math.Max(0f, Math.Min(Total, along));
                int i = 1;
                while (i < N - 1 && Cum[i] < along) i++;
                return AtSeg(i, along - Cum[i - 1]);
            }

            /// <summary>The station <paramref name="z"/> metres along stretch <paramref name="i"/> (from point i - 1 to point i).</summary>
            public Station AtSeg(int i, float z)
            {
                float length = Cum[i] - Cum[i - 1];
                float t = length < 1e-4f ? 0f : Math.Max(0f, Math.Min(1f, z / length));
                float dx = Xs[i] - Xs[i - 1], dz = Zs[i] - Zs[i - 1];
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                var s = new Station
                {
                    X = Xs[i - 1] + dx * t,
                    Z = Zs[i - 1] + dz * t,
                    Dx = d < 1e-6f ? 0f : dx / d,
                    Dz = d < 1e-6f ? 1f : dz / d,
                };
                s.Yaw = (float)Math.Atan2(s.Dx, s.Dz);
                s.Crest = Tops[i - 1] + (Tops[i] - Tops[i - 1]) * t;
                float f0 = Feet[i - 1], f1 = Feet[i];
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
            /// its foot (a quay's or canal's bed, a retaining wall's low side) where
            /// lower; a one-sided wall looks for its low side's ground too.
            /// </summary>
            public float Bottom(Station s, float length)
            {
                float g = GroundAlong(s, length);
                if (Spec.Works != Works.FloodWall && Spec.Works != Works.Levee)
                {
                    // The low side: right of the line when the wall holds its ground on the left.
                    float side = Spec.HighLeft ? 1f : -1f;
                    g = Math.Min(g, Ground(s.X + s.Dz * LowSideM * side, s.Z - s.Dx * LowSideM * side));
                }

                if (!float.IsNaN(s.Foot)) g = Math.Min(g, s.Foot);
                return g - SinkM;
            }
        }
    }
}
