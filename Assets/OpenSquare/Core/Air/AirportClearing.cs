using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ground of an airport no wild tree, bush or rock stands on (issue #1703; docs/AVIATION.md "Drawn as a site"):
    /// the runways with their strips, the taxiways as wide as their planes need free, the aprons, stands, roads and
    /// buildings, and the places of the works. The same from the day it is ordered, so nothing grows back when it
    /// opens. The stands of trees are felled there, as under roads and buildings (issue #1823).
    /// </summary>
    public static class AirportClearing
    {
        /// <summary>Kept clear round buildings and pavement, metres.</summary>
        public const float MarginM = 3f;

        /// <summary>Half the ground of a building site's crane, cabins and materials round its piece, metres.</summary>
        public const float SiteHalfM = 20f;

        /// <summary>Clears the ground of every part of an airport, those being built too.</summary>
        public static void Add(Airport airport, GroundClearing into) => Add(airport?.WholeLayout, into);

        /// <summary>The same for a layout not built yet.</summary>
        public static void Add(AirportLayout layout, GroundClearing into)
        {
            if (layout == null) return;
            foreach (LaidRunway r in layout.Runways) Runway(layout, r, into);
            foreach ((IReadOnlyList<(float x, float z)> points, CodeLetter letter, float _, float paved, AirportPart _) in TaxiwayPaving.Lines(layout))
            {
                Along(into, points, Math.Max(paved * 0.5f + MarginM, AerodromeCode.TaxiwayToObject(letter)));
            }

            if (layout.Network != null)
            {
                foreach (List<(float x, float z)> fillet in layout.Network.Fillets) Corner(into, fillet);
            }

            // The site cabins beside the runway (AirportView.AddEarthworks).
            AirportRunway rw = layout.Runway;
            rw.ToWorld(6.5f, layout.Side * (rw.WidthM + 30f), out float cx, out float cz);
            into.AddRect(cx, cz, 15f, 8f, rw.DirX, rw.DirZ);

            foreach (AirportPiece p in layout.Pieces)
            {
                if (p.Kind == AirportPieceKind.Apron) Rect(into, p.X, p.Z, p.YawDeg, 50f * p.ScaleX, 50f * p.ScaleZ);
                else if (layout.Plan == null)
                {
                    (float w, float d) = OldSize(layout.Type, p.Kind);
                    if (w > 0f) Rect(into, p.X, p.Z, p.YawDeg, w, d);
                }

                if (AirportWorks.IsSiteOf(AirportSiteStage.Building, p.Kind)) Rect(into, p.X, p.Z, p.YawDeg, SiteHalfM * 2f, SiteHalfM * 2f);
            }

            if (layout.Plan == null) return;
            foreach (AirportPart p in layout.Plan.Parts) Part(p, into);
        }

        /// <summary>A runway with its strip, and at least the ground its earthworks bare.</summary>
        static void Runway(AirportLayout layout, in LaidRunway r, GroundClearing into)
        {
            AirportRunway g = r.Geometry;
            int code = AerodromeCode.NumberOfLength(g.LengthM);
            float half = r.Part != null ? AerodromeCode.StripHalfWidth(code, r.BestApproach) : layout.Type.StripHalfWidthM;
            float end = r.Part != null ? AerodromeCode.StripEnd(code, r.BestApproach) : AirportLayout.EndClearM;
            into.AddRect(g.CentreX, g.CentreZ, g.LengthM * 0.5f + end, Math.Max(half, g.WidthM), g.DirX, g.DirZ);
        }

        static void Part(AirportPart p, GroundClearing into)
        {
            if (p.Points.Count == 0) return;
            switch (p.Kind)
            {
                // Cleared with the runways and the taxiway lines above.
                case AirportPartKind.Runway:
                case AirportPartKind.Taxiway:
                // Under the ground, or nothing at all.
                case AirportPartKind.HydrantLine:
                case AirportPartKind.FuelPipeline:
                case AirportPartKind.RnavProcedure:
                    return;
                // As drawn, beside its tiles: those lie only where the middle of a whole one is inside.
                case AirportPartKind.Apron:
                    Polygon(into, p.Points);
                    return;
                case AirportPartKind.ServiceRoad:
                    Along(into, p.Points, AirportPartCatalog.ServiceRoadWidth(p) * 0.5f + MarginM);
                    return;
                case AirportPartKind.Pier:
                    Along(into, p.Points, AirportTerminals.PierWidth(p) * 0.5f + MarginM);
                    return;
                case AirportPartKind.Connector:
                    if (!p.Has(AirportPart.Tunnel)) Along(into, p.Points, 4f + MarginM);
                    return;
                case AirportPartKind.Kerb:
                    Along(into, p.Points, 3f + MarginM);
                    return;
                case AirportPartKind.Stand:
                {
                    (float w, float d) = AirportPartCatalog.StandSize(p);
                    Rect(into, p.At.x, p.At.z, p.HeadingDeg, w, d);
                    return;
                }

                case AirportPartKind.ApproachLights:
                {
                    GreenCover.SinCosDegrees(p.HeadingDeg, out float sin, out float cos);
                    float length = AtcParts.LightsLengthM(p.Value);
                    into.AddSegment(p.At.x, p.At.z, p.At.x - sin * length, p.At.z - cos * length, 15f);
                    return;
                }

                default:
                {
                    (float w, float d) = AirportPartCatalog.Size(p);
                    foreach ((float x, float z) in p.Points) Rect(into, x, z, p.HeadingDeg, w, d);
                    return;
                }
            }
        }

        /// <summary>An old airport's models, metres across their front and deep (0: skipped, on ground cleared already).</summary>
        static (float w, float d) OldSize(AirportType type, AirportPieceKind kind) => kind switch
        {
            AirportPieceKind.Stand => (AirportLayout.StandWidthM, AirportLayout.StandDepthM),
            AirportPieceKind.Terminal => (type.TerminalWidthM, type.TerminalDepthM),
            AirportPieceKind.JetBridge => (12f, 30f),
            AirportPieceKind.ControlTower => (22f, 14f),
            AirportPieceKind.FireStation => (48f, 34f),
            AirportPieceKind.Hangar => (153f, 62f),
            _ => (0f, 0f),
        };

        static void Rect(GroundClearing into, float x, float z, float yawDeg, float width, float depth)
        {
            GreenCover.SinCosDegrees(yawDeg, out float sin, out float cos); // the stands save what it clears: the same on every machine
            into.AddRect(x, z, depth * 0.5f + MarginM, width * 0.5f + MarginM, sin, cos);
        }

        static void Along(GroundClearing into, IReadOnlyList<(float x, float z)> line, float half)
        {
            for (int i = 0; i + 1 < line.Count; i++) into.AddSegment(line[i].x, line[i].z, line[i + 1].x, line[i + 1].z, half);
        }

        /// <summary>A polygon: strips across it, and one along each edge as wide as what they can miss there.</summary>
        static void Polygon(GroundClearing into, IReadOnlyList<(float x, float z)> points)
        {
            const float step = MarginM * 2f;
            int n = points.Count;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                (float x, float z) a = points[i], b = points[(i + 1) % n];
                into.AddSegment(a.x, a.z, b.x, b.z, MarginM);
                low = Math.Min(low, a.z);
                high = Math.Max(high, a.z);
            }

            var at = new List<float>();
            for (float z = low + step * 0.5f; z < high; z += step)
            {
                at.Clear();
                for (int i = 0; i < n; i++)
                {
                    (float x, float z) a = points[i], b = points[(i + 1) % n];
                    if (a.z > z != b.z > z) at.Add(a.x + (b.x - a.x) * (z - a.z) / (b.z - a.z));
                }

                at.Sort();
                for (int i = 0; i + 1 < at.Count; i += 2) into.AddRect((at[i] + at[i + 1]) * 0.5f, z, (at[i + 1] - at[i]) * 0.5f, step * 0.5f, 1f, 0f);
            }
        }

        /// <summary>The paved corner inside a turn: the rectangle round the triangle of its two ends and its corner.</summary>
        static void Corner(GroundClearing into, List<(float x, float z)> curve)
        {
            (float x, float z) a = curve[0], b = curve[curve.Count - 1], m = curve[curve.Count / 2];
            float bx = (a.x + b.x) * 0.5f, bz = (a.z + b.z) * 0.5f;
            // The curve's middle lies half way from the corner to the line between its ends.
            float dx = (m.x - bx) * 2f, dz = (m.z - bz) * 2f, half = (float)Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z)) * 0.5f;
            into.AddRect(bx + dx * 0.5f, bz + dz * 0.5f, (float)Math.Sqrt(dx * dx + dz * dz) * 0.5f, half, dx, dz);
        }
    }
}
