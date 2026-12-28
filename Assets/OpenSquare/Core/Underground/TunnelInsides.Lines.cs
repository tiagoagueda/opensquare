using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The utility lines a bore carries, drawn along its walls over head height (#1745): each cable a run on brackets
    /// on the wall with the walkway, each pipe a tube on the other wall, in the colours such lines have. What is
    /// drawn is <see cref="TunnelBore.Lines"/>; a foot tunnel's lines lie in ducts under its paving and a canal
    /// tunnel has none, so nothing is drawn there. The sizes are estimates of what one sees, not the room the rules count.
    /// </summary>
    public static partial class TunnelInsides
    {
        /// <summary>Metres over the walkway, or the floor, where the lowest line hangs: over the heads of people on foot.</summary>
        public const float LinesFrom = 2.3f;

        /// <summary>Metres between two lines one over the other, and between a line and the roof or a deck over it.</summary>
        const float LineGap = 0.12f, LineHeadroom = 0.5f;

        /// <summary>Faces of a pipe's round.</summary>
        const int PipeSides = 8;

        /// <summary>Metres across a line as drawn: a pipe's diameter with its insulation, a cable run's thickness.</summary>
        public static float DrawnSize(BoreLine line) => line switch
        {
            BoreLine.Water => 0.22f,
            BoreLine.Sewer => 0.34f,
            BoreLine.StormDrain => 0.44f,
            BoreLine.Gas => 0.18f,
            BoreLine.Heating => 0.30f,
            BoreLine.LowVoltage => 0.05f,
            BoreLine.MediumVoltage => 0.07f,
            BoreLine.HighVoltage => 0.11f,
            BoreLine.Transmission => 0.14f,
            BoreLine.DirectCurrent or BoreLine.SecondDirectCurrent => 0.30f,   // both cables behind their shield
            _ => 0.04f,
        };

        /// <summary>How many run side by side: district heating's flow and return, the three cables of the grid's link.</summary>
        static int Runs(BoreLine line) => line == BoreLine.Heating ? 2 : line == BoreLine.Transmission ? 3 : 1;

        /// <summary>The colour such a line has in a real tunnel: blue water pipes, yellow gas, red medium voltage, orange fibre ducts.</summary>
        static Vector4 LineColour(BoreLine line) => line switch
        {
            BoreLine.Water => new Vector4(0.20f, 0.42f, 0.70f, 0f),
            BoreLine.Sewer => new Vector4(0.36f, 0.30f, 0.24f, 0f),
            BoreLine.StormDrain => new Vector4(0.40f, 0.46f, 0.44f, 0f),
            BoreLine.Gas => new Vector4(0.86f, 0.72f, 0.16f, 0f),
            BoreLine.Heating => new Vector4(0.74f, 0.74f, 0.72f, 0f),
            BoreLine.LowVoltage => new Vector4(0.10f, 0.10f, 0.11f, 0f),
            BoreLine.MediumVoltage => new Vector4(0.66f, 0.14f, 0.12f, 0f),
            BoreLine.HighVoltage => new Vector4(0.20f, 0.20f, 0.22f, 0f),
            BoreLine.Transmission => new Vector4(0.12f, 0.12f, 0.13f, 0f),
            BoreLine.DirectCurrent or BoreLine.SecondDirectCurrent => new Vector4(0.62f, 0.64f, 0.66f, 0f),
            BoreLine.Fibre => new Vector4(0.90f, 0.48f, 0.12f, 0f),
            BoreLine.Telephone => new Vector4(0.55f, 0.55f, 0.56f, 0f),
            _ => new Vector4(0.22f, 0.22f, 0.24f, 0f),
        };

        /// <summary>The lines of a bore between two cross-sections: cables up one wall, pipes up the other, as many as there is height for.</summary>
        static void Lines(TunnelBore bore, in Ring a, in Ring b, List<InsideVertex> into)
        {
            if (bore.Lines == BoreLineSet.None || bore.Room || bore.Use == TunnelUse.FootCycle || bore.Use == TunnelUse.Canal) return;
            BoreOutline o = a.Outline;
            float floor = Math.Max(bore.FloorLevel, o.Floor);
            float top = (bore.HasDeckAt((a.Along + b.Along) * 0.5f) ? bore.DeckUnder : Math.Min(o.Roof, b.Outline.Roof)) - LineHeadroom;
            // Cables over the walkway, where they are pulled and mended from; pipes on the other wall.
            int cables = bore.WalkwayRight || !bore.WalkwayLeft ? 1 : -1;
            float cableAt = floor + LinesFrom, pipeAt = floor + LinesFrom;
            if (cables > 0 ? bore.WalkwayRight : bore.WalkwayLeft) cableAt = Math.Max(cableAt, bore.WalkwayHeight + LinesFrom);
            if (cables > 0 ? bore.WalkwayLeft : bore.WalkwayRight) pipeAt = Math.Max(pipeAt, bore.WalkwayHeight + LinesFrom);
            foreach (BoreLine line in BoreLines.All)
            {
                if (!bore.Lines.Has(line)) continue;
                float size = DrawnSize(line);
                int runs = Runs(line);
                Vector4 colour = LineColour(line);
                if (BoreLines.IsPipe(line))
                {
                    // Tubes one over the other, each clear of the wall by a bracket's depth.
                    for (int k = 0; k < runs && pipeAt + size <= top; k++, pipeAt += size + LineGap) Pipe(bore, a, b, -cables, pipeAt, size, colour, into);
                }
                else if (cableAt + size <= top)
                {
                    Run(bore, a, b, cables, cableAt, cableAt + size, runs * size + (runs - 1) * 0.06f + 0.08f, colour, into);
                    cableAt += size + LineGap;
                }
            }
        }

        /// <summary>The wall at a height on a side, a little within the lining; 0 where the bore is too narrow there for a line.</summary>
        static float WallAt(in BoreOutline o, float low, float high, float deep)
        {
            float half = Math.Min(o.HalfWidthAt(low), o.HalfWidthAt(high)) - 0.01f;
            return half - deep > 0.5f * o.HalfWidth ? half : 0f;
        }

        /// <summary>A run of cables on brackets: its top, its underside and its front, from the wall <paramref name="deep"/> metres into the bore.</summary>
        static void Run(TunnelBore bore, in Ring a, in Ring b, int side, float low, float high, float deep, Vector4 colour, List<InsideVertex> into)
        {
            float wa = WallAt(a.Outline, low, high, deep), wb = WallAt(b.Outline, low, high, deep);
            if (wa <= 0f || wb <= 0f) return;
            float xa = side * wa, xb = side * wb, ea = xa - side * deep, eb = xb - side * deep;
            Quad(bore, a, b, new Vector2(ea, high), new Vector2(xa, high), new Vector2(eb, high), new Vector2(xb, high), Vector2.UnitY, colour, into);
            Quad(bore, a, b, new Vector2(ea, low), new Vector2(xa, low), new Vector2(eb, low), new Vector2(xb, low), -Vector2.UnitY, colour, into);
            Quad(bore, a, b, new Vector2(ea, low), new Vector2(ea, high), new Vector2(eb, low), new Vector2(eb, high), new Vector2(-side, 0f), colour, into);
        }

        /// <summary>A pipe along a wall, its underside at <paramref name="low"/>: a round of flat faces, seen from outside it.</summary>
        static void Pipe(TunnelBore bore, in Ring a, in Ring b, int side, float low, float size, Vector4 colour, List<InsideVertex> into)
        {
            const float Bracket = 0.06f;
            float radius = size * 0.5f, wa = WallAt(a.Outline, low, low + size, size + Bracket), wb = WallAt(b.Outline, low, low + size, size + Bracket);
            if (wa <= 0f || wb <= 0f) return;
            var ca = new Vector2(side * (wa - Bracket - radius), low + radius);
            var cb = new Vector2(side * (wb - Bracket - radius), low + radius);
            for (int i = 0; i < PipeSides; i++)
            {
                double from = 2.0 * Math.PI * i / PipeSides, to = 2.0 * Math.PI * (i + 1) / PipeSides, mid = (from + to) * 0.5;
                var p = new Vector2((float)Math.Cos(from), (float)Math.Sin(from)) * radius;
                var q = new Vector2((float)Math.Cos(to), (float)Math.Sin(to)) * radius;
                Quad(bore, a, b, ca + p, ca + q, cb + p, cb + q, new Vector2((float)Math.Cos(mid), (float)Math.Sin(mid)), colour, into);
            }
        }
    }
}
