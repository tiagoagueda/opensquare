using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;

namespace OpenSquare.Core.Pictures
{
    /// <summary>
    /// The dock picture of a ready-made airport, heliport or seaplane base (issue #1703): a small
    /// plan of what the preset itself lays out (<see cref="AirportPresets.Build"/>,
    /// <see cref="HeliportPresets.Build"/>, <see cref="SeaplanePresets.Build"/>), seen from above with
    /// the buildings raised, so a package's preset gets its own too. It looks at the terminal and
    /// its stands with the runway along the bottom, the empty ground between them drawn in where it
    /// would make the rest small; lines are never thinner than a tile can show.
    /// Unity-free, made of pixels as <see cref="LensRaster"/> is.
    /// </summary>
    public static class AirportPresetPicture
    {
        const uint Grass = 0x6C9A50, Asphalt = 0x43474D, Taxiway = 0x686D74, Apron = 0xA9ABA8, White = 0xF4F6F7, Yellow = 0xF2C230;
        const uint Wall = 0x5F7F96, Roof = 0xD5E2EA, OtherWall = 0x8A6A4C, OtherRoof = 0xE0B98A, RedWall = 0x8E2F27, Red = 0xD2483C, Mover = 0xE8862E;
        const uint Water = 0x3F86B4, Lane = 0x6FB2D8, Dock = 0xB08A5C, PadBlue = 0x2F6FA8, Charger = 0x7BE06A, CarPark = 0x565B62;

        /// <summary>Samples a side for each pixel.</summary>
        const int Fine = 3;

        /// <summary>RGBA, row 0 at the bottom (as Unity textures), 8 bits a channel, <paramref name="size"/> squared.</summary>
        public static byte[] Pixels(AirportPreset preset, int size)
        {
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            if (size < 8) throw new ArgumentOutOfRangeException(nameof(size));
            // Heading 90 with the buildings to the left: along the runway is x and away from it is y, not mirrored.
            var d = new Drawing();
            switch (preset.Kind)
            {
                case AirportPresetKind.Heliport:
                    d.Plan = HeliportPresets.Build(preset, 0f, 0f, 90f);
                    d.Heliport();
                    break;
                case AirportPresetKind.SeaplaneBase:
                    d.LaneWidth = preset.LaneWidthM > 0 ? preset.LaneWidthM : SeaplaneRules.Current.WidthPreferredM;
                    d.Plan = SeaplanePresets.Build(preset, new AirportRunway(0f, 0f, 90f, SeaplanePresets.ClampLane(preset, 0f), d.LaneWidth, 0f, 0f), -1).Plan;
                    d.SeaplaneBase();
                    break;
                default:
                    d.Plan = AirportPresets.Build(preset, new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(preset, 0f), 45f, 0f, 0f), -1);
                    d.Airport();
                    break;
            }

            return d.Paint(size);
        }

        /// <summary>The wingspan drawn on a stand of a code letter, metres (just under Annex 14's limits).</summary>
        static float SpanOf(CodeLetter letter) => letter switch
        {
            CodeLetter.A => 14f,
            CodeLetter.B => 23f,
            CodeLetter.C => 35f,
            CodeLetter.D => 50f,
            CodeLetter.E => 64f,
            _ => 79f,
        };

        sealed class Drawing
        {
            public AirportPlan Plan;
            public float LaneWidth;

            readonly List<(uint colour, (float x, float y)[] points)> m_Shapes = new List<(uint, (float, float)[])>();
            uint m_Ground = Grass;

            // What the picture looks at, then the square of ground it shows.
            float m_MinX = float.MaxValue, m_MinY = float.MaxValue, m_MaxX = float.MinValue, m_MaxY = float.MinValue;
            float m_Left, m_Bottom, m_Side = 1f;

            // The empty strip drawn in (Fold): from, to, and the share of it kept.
            float m_FoldFrom, m_FoldTo, m_FoldKept = 1f;

            // ---- what each kind shows

            public void Airport()
            {
                foreach (AirportPart p in Plan.Parts)
                {
                    switch (p.Kind)
                    {
                        case AirportPartKind.Stand:
                            (float w, float deep) = AirportPartCatalog.StandSize(p);
                            See(Box(p, w, deep));
                            break;
                        case AirportPartKind.ProcessorHall:
                        case AirportPartKind.Terminal:
                        case AirportPartKind.Satellite:
                            See(Box(p));
                            break;
                        case AirportPartKind.Pier:
                            See(Line(p));
                            break;
                    }
                }

                AirportPart runway = Plan.First(AirportPartKind.Runway);
                if (runway != null)
                {
                    See((MiddleX, runway.At.z));
                    AirportPart taxiway = Plan.First(AirportPartKind.Taxiway);
                    if (taxiway != null) Fold(runway.At.z, taxiway.At.z);
                }

                Look(1.06f, 0.05f);

                foreach (AirportPart p in Plan.Of(AirportPartKind.Apron)) Add(Apron, Line(p));
                foreach (AirportPart p in Plan.Of(AirportPartKind.Taxiway)) Strip(Taxiway, Line(p), AirportPartCatalog.WidthOf(p), 0.028f);
                foreach (AirportPart p in Plan.Of(AirportPartKind.Runway))
                {
                    Strip(Asphalt, Line(p), AirportPartCatalog.WidthOf(p), 0.075f);
                    Dashes(White, Line(p), 0.014f, 0.055f);
                }

                foreach (AirportPart p in Plan.Of(AirportPartKind.CarPark)) Cars(p);
                foreach (AirportPart p in Plan.Of(AirportPartKind.Connector))
                {
                    if (p.Has(AirportPart.Tunnel)) Dashes(Mover, Line(p), 0.02f, 0.035f);
                    else Strip(Wall, Line(p), 8f, 0.02f);
                }

                Buildings();
                foreach (AirportPart p in Plan.Of(AirportPartKind.Stand))
                {
                    CodeLetter letter = p.Stand == StandKind.Mars && p.Letter < CodeLetter.E ? CodeLetter.E : p.Letter;
                    Plane(At(p), Facing(p), SpanOf(letter), letter <= CodeLetter.B ? 0f : 0.3f);
                }
            }

            public void SeaplaneBase()
            {
                m_Ground = Water;
                float shore = float.MinValue, berths = float.MaxValue;
                foreach (AirportPart p in Plan.Parts)
                {
                    switch (p.Kind)
                    {
                        case AirportPartKind.Waterlane:
                            See((MiddleX, p.At.z - LaneWidth * 0.5f));
                            break;
                        case AirportPartKind.FloatingBerth:
                            float length = SeaplanePartCatalog.BerthLengthM(p.Value);
                            See(Box(p, p.Value + 15f, length));
                            shore = Math.Max(shore, At(p).y + length * 0.5f + 8f);
                            berths = Math.Min(berths, At(p).y - length * 0.5f);
                            break;
                        case AirportPartKind.FuelDock:
                        case AirportPartKind.Ramp:
                            See(Line(p));
                            break;
                        case AirportPartKind.Terminal:
                        case AirportPartKind.Hangar:
                            See(Box(p));
                            break;
                    }
                }

                // Without berths the ramp's head is on the shore.
                foreach (AirportPart p in Plan.Of(AirportPartKind.Ramp)) shore = shore > float.MinValue ? shore : p.At.z - 8f;
                if (berths < float.MaxValue)
                {
                    Fold(LaneWidth * 0.5f, berths);
                    shore = Y(shore);
                }

                Look(1.1f, 0f);
                if (shore > float.MinValue) Add(Grass, (m_Left, shore), (m_Left + m_Side, shore), (m_Left + m_Side, m_Bottom + m_Side), (m_Left, m_Bottom + m_Side));
                foreach (AirportPart p in Plan.Of(AirportPartKind.Waterlane))
                {
                    Strip(Lane, Line(p), LaneWidth, 0.06f);
                    Dashes(White, Line(p), 0.018f, 0.06f);
                }

                foreach (AirportPart p in Plan.Of(AirportPartKind.Ramp)) Strip(Apron, Line(p), 12f, 0.05f);
                foreach (AirportPart p in Plan.Of(AirportPartKind.FloatingBerth))
                {
                    // The dock beside the plane, from the shore out.
                    (float x, float y) at = At(p);
                    float side = at.x + p.Value * 0.5f + 3f;
                    Strip(Dock, new[] { (side, shore), (side, at.y - SeaplanePartCatalog.BerthLengthM(p.Value) * 0.5f) }, 3f, 0.012f);
                }

                foreach (AirportPart p in Plan.Of(AirportPartKind.FuelDock))
                {
                    (float x, float y) at = At(p);
                    if (shore > float.MinValue) Strip(Dock, new[] { (at.x, shore), at }, 6f, 0.03f);
                    Dot(Red, at, Math.Max(5f, m_Side * 0.028f));
                }

                Buildings();
                foreach (AirportPart p in Plan.Of(AirportPartKind.FloatingBerth)) Plane(At(p), Facing(p), p.Value, 0f);
            }

            public void Heliport()
            {
                float height = 0f;
                HeliHost host = HeliHost.Ground;
                bool vertiport = false;
                foreach (AirportPart p in Plan.Parts)
                {
                    if (p.Kind == AirportPartKind.HeliApproach) continue;
                    See(Box(p));
                    if (p.Kind != AirportPartKind.HeliPad) continue;
                    height = Math.Max(height, HeliportDesign.HeightOf(p));
                    host = HeliportDesign.HostOf(p);
                    vertiport |= HeliportDesign.IsVertiport(p);
                }

                float x0 = m_MinX - 4f, x1 = m_MaxX + 4f, y0 = m_MinY - 4f, y1 = m_MaxY + 4f;
                See((x0, y0));
                See((x1, y1));
                bool onRoof = height > 0f;
                if (onRoof)
                {
                    // The building under it: its face below the roof, with its floors (open levels in a car park).
                    float lift = Math.Min(height, 0.75f * Math.Max(x1 - x0, y1 - y0));
                    See((x0, y0 - lift));
                    Look(1.08f, 0f);
                    bool cars = host == HeliHost.CarPark;
                    Add(cars ? CarPark : Wall, (x0, y0 - lift), (x1, y0 - lift), (x1, y0), (x0, y0));
                    int floors = Math.Max(2, Math.Min(5, (int)(height / 6f)));
                    for (int i = 0; i < floors; i++)
                    {
                        float y = y0 - lift + lift * (i + 0.5f) / floors;
                        Strip(cars ? Apron : Roof, new[] { (x0 + 2f, y), (x1 - 2f, y) }, lift / floors * 0.4f, 0f);
                    }
                }
                else
                {
                    Look(1.08f, 0f);
                }

                Add(onRoof ? Roof : Apron, (x0, y0), (x1, y0), (x1, y1), (x0, y1));
                foreach (AirportPart p in Plan.Of(AirportPartKind.HeliPad)) Pad(p);
                foreach (AirportPart p in Plan.Of(AirportPartKind.HeliStand))
                {
                    float d = AirportPartCatalog.Size(p).x;
                    Dot(Taxiway, At(p), d * 0.5f);
                    if (vertiport) AirTaxi(At(p), d * 0.8f);
                    else Helicopter(At(p), Facing(p), d * 0.8f);
                }

                foreach (AirportPart p in Plan.Of(AirportPartKind.HeliCharger)) Dot(Charger, At(p), m_Side * 0.03f);
                foreach (AirportPart p in Plan.Of(AirportPartKind.HeliFireCover)) Raise(Box(p), 5f, RedWall, Red);
            }

            // ---- the pieces

            /// <summary>A car park: rows of cars.</summary>
            void Cars(AirportPart p)
            {
                Add(CarPark, Box(p));
                (float x, float y) at = At(p);
                (float w, float deep) = AirportPartCatalog.Size(p);
                float step = m_Side * 0.035f;
                int row = 0;
                for (float y = -deep * 0.5f + step; y < deep * 0.5f - step * 0.4f; y += step * 1.3f, row++)
                {
                    int i = row;
                    for (float x = -w * 0.5f + step; x < w * 0.5f - step * 0.4f; x += step, i++)
                    {
                        Dot(i % 3 == 0 ? Red : i % 3 == 1 ? White : Lane, (at.x + x, at.y + y), step * 0.28f);
                    }
                }
            }

            /// <summary>The buildings, the farthest first so a near one stands before it.</summary>
            void Buildings()
            {
                var list = new List<AirportPart>();
                foreach (AirportPart p in Plan.Parts)
                {
                    if (p.Kind == AirportPartKind.Pier || (p.Kind != AirportPartKind.CarPark && p.Kind != AirportPartKind.DeIcingPad && p.Kind != AirportPartKind.GseYard && AirportReview.IsBuilding(p))) list.Add(p);
                }

                list.Sort((a, b) => At(b).y != At(a).y ? At(b).y.CompareTo(At(a).y) : a.Id.CompareTo(b.Id));
                foreach (AirportPart p in list)
                {
                    float height = AirportReview.HeightOf(p);
                    switch (p.Kind)
                    {
                        case AirportPartKind.Pier:
                            Raise(Around(Line(p), AirportTerminals.PierWidth(p)), height, Wall, Roof);
                            break;
                        case AirportPartKind.ProcessorHall:
                        case AirportPartKind.Terminal:
                        case AirportPartKind.Satellite:
                        case AirportPartKind.Tower:
                            Raise(Box(p), height, Wall, Roof);
                            break;
                        case AirportPartKind.FireStation:
                            Raise(Box(p), height, RedWall, Red);
                            break;
                        default:
                            Raise(Box(p), height, OtherWall, OtherRoof);
                            break;
                    }
                }
            }

            void Raise((float x, float y)[] box, float height, uint wall, uint roof)
            {
                float lift = Math.Max(height * 0.7f, m_Side * 0.022f);
                var top = new (float x, float y)[box.Length];
                for (int i = 0; i < box.Length; i++) top[i] = (box[i].x, box[i].y + lift);
                for (int i = 0; i < box.Length; i++)
                {
                    int j = (i + 1) % box.Length;
                    Add(wall, box[i], box[j], top[j], top[i]);
                }

                Add(roof, top);
            }

            /// <summary>A plane from above, its nose along <paramref name="f"/>; <paramref name="sweep"/> 0 for a light one's straight wings.</summary>
            void Plane((float x, float y) at, (float x, float y) f, float span, float sweep)
            {
                (float x, float y) P(float along, float side) => (at.x + (f.x * along + f.y * side) * span, at.y + (f.y * along - f.x * side) * span);
                Add(White, P(0.52f, 0f), P(0.44f, 0.07f), P(-0.46f, 0.06f), P(-0.46f, -0.06f), P(0.44f, -0.07f));
                float tip = 0.12f - sweep;
                Add(White, P(0.16f, 0f), P(tip, 0.5f), P(tip - 0.1f, 0.5f), P(-0.12f, 0f), P(tip - 0.1f, -0.5f), P(tip, -0.5f));
                Add(White, P(-0.32f, 0f), P(-0.42f, 0.2f), P(-0.5f, 0.2f), P(-0.46f, 0f), P(-0.5f, -0.2f), P(-0.42f, -0.2f));
            }

            void Helicopter((float x, float y) at, (float x, float y) f, float d)
            {
                (float x, float y) P(float along, float side) => (at.x + (f.x * along + f.y * side) * d, at.y + (f.y * along - f.x * side) * d);
                Strip(White, new[] { P(0f, 0f), P(-0.55f, 0f) }, d * 0.09f, 0f);
                Strip(White, new[] { P(-0.52f, -0.12f), P(-0.52f, 0.12f) }, d * 0.07f, 0f);
                Dot(White, P(0.06f, 0f), d * 0.2f);
                Strip(Yellow, new[] { P(-0.34f, -0.34f), P(0.42f, 0.42f) }, d * 0.06f, 0f);
                Strip(Yellow, new[] { P(-0.34f, 0.34f), P(0.42f, -0.42f) }, d * 0.06f, 0f);
            }

            /// <summary>An electric air taxi: a body between four rotors.</summary>
            void AirTaxi((float x, float y) at, float d)
            {
                foreach ((float a, float b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    (float x, float y) rotor = (at.x + a * d * 0.3f, at.y + b * d * 0.3f);
                    Strip(White, new[] { at, rotor }, d * 0.07f, 0f);
                    Dot(Charger, rotor, d * 0.17f);
                }

                Dot(White, at, d * 0.2f);
            }

            /// <summary>A pad: its take-off area, the touchdown circle and an H, or a V for a vertiport.</summary>
            void Pad(AirportPart p)
            {
                HeliPadSize size = HeliportDesign.Size(p);
                (float x, float y) at = At(p);
                float half = (float)size.Fato * 0.5f, ring = (float)size.Tlof * 0.62f;
                bool vertiport = HeliportDesign.IsVertiport(p);
                uint ground = vertiport ? PadBlue : Asphalt;
                Add(ground, (at.x - half, at.y - half), (at.x + half, at.y - half), (at.x + half, at.y + half), (at.x - half, at.y + half));
                Dot(White, at, ring);
                Dot(ground, at, ring * 0.82f);
                float a = ring * 0.34f, b = ring * 0.46f, w = ring * 0.2f;
                if (vertiport)
                {
                    Strip(White, new[] { (at.x - a, at.y + b), (at.x, at.y - b) }, w, 0f);
                    Strip(White, new[] { (at.x + a, at.y + b), (at.x, at.y - b) }, w, 0f);
                    return;
                }

                Strip(White, new[] { (at.x - a, at.y - b), (at.x - a, at.y + b) }, w, 0f);
                Strip(White, new[] { (at.x + a, at.y - b), (at.x + a, at.y + b) }, w, 0f);
                Strip(White, new[] { (at.x - a, at.y), (at.x + a, at.y) }, w, 0f);
            }

            // ---- geometry

            float MiddleX => m_MinX > m_MaxX ? 0f : (m_MinX + m_MaxX) * 0.5f;

            (float x, float y) At(AirportPart p) => (p.At.x, Y(p.At.z));

            float Y(float y) => y <= m_FoldFrom ? y : y < m_FoldTo ? m_FoldFrom + (y - m_FoldFrom) * m_FoldKept : y - (m_FoldTo - m_FoldFrom) * (1f - m_FoldKept);

            /// <summary>Draws in the empty strip between these two, a quarter of it left at least, as far as the picture is taller than wide.</summary>
            void Fold(float from, float to)
            {
                if (to <= from) return;
                float over = (m_MaxY - m_MinY) - (m_MaxX - m_MinX), strip = to - from;
                float cut = Math.Max(0f, Math.Min(strip * 0.75f, over));
                m_FoldFrom = from;
                m_FoldTo = to;
                m_FoldKept = 1f - cut / strip;
                m_MaxY -= cut;
            }

            static (float x, float y) Facing(AirportPart p)
            {
                double h = p.HeadingDeg * Math.PI / 180.0;
                return ((float)Math.Sin(h), (float)Math.Cos(h));
            }

            (float x, float y)[] Line(AirportPart p)
            {
                var line = new (float x, float y)[p.Points.Count];
                for (int i = 0; i < line.Length; i++) line[i] = (p.Points[i].x, Y(p.Points[i].z));
                return line;
            }

            (float x, float y)[] Box(AirportPart p)
            {
                (float w, float deep) = AirportPartCatalog.Size(p);
                return Box(p, w, deep);
            }

            (float x, float y)[] Box(AirportPart p, float w, float deep)
            {
                (float x, float y) at = At(p), f = Facing(p);
                (float x, float y) C(float a, float b) => (at.x + (f.y * w * a + f.x * deep * b) * 0.5f, at.y + (-f.x * w * a + f.y * deep * b) * 0.5f);
                return new[] { C(-1f, -1f), C(1f, -1f), C(1f, 1f), C(-1f, 1f) };
            }

            /// <summary>The rectangle round a line from its first to its last point.</summary>
            static (float x, float y)[] Around((float x, float y)[] line, float width)
            {
                (float x, float y) a = line[0], b = line[line.Length - 1];
                float dx = b.x - a.x, dy = b.y - a.y, length = Math.Max(0.001f, (float)Math.Sqrt(dx * dx + dy * dy));
                float nx = -dy / length * width * 0.5f, ny = dx / length * width * 0.5f;
                return new[] { (a.x - nx, a.y - ny), (b.x - nx, b.y - ny), (b.x + nx, b.y + ny), (a.x + nx, a.y + ny) };
            }

            void See((float x, float y) p)
            {
                m_MinX = Math.Min(m_MinX, p.x);
                m_MaxX = Math.Max(m_MaxX, p.x);
                m_MinY = Math.Min(m_MinY, p.y);
                m_MaxY = Math.Max(m_MaxY, p.y);
            }

            void See((float x, float y)[] points)
            {
                foreach ((float x, float y) p in points) See(p);
            }

            /// <summary>The square that holds what was seen, with <paramref name="room"/> round it and <paramref name="below"/> of its height more at the bottom, for the runway.</summary>
            void Look(float room, float below)
            {
                float height = (m_MaxY - m_MinY) * (1f + below);
                m_Side = Math.Max(1f, Math.Max(m_MaxX - m_MinX, height) * room);
                m_Left = MiddleX - m_Side * 0.5f;
                m_Bottom = m_MaxY - height * 0.5f - m_Side * 0.5f;
            }

            void Add(uint colour, params (float x, float y)[] points)
            {
                if (points.Length > 2) m_Shapes.Add((colour, points));
            }

            /// <summary>A line <paramref name="width"/> metres wide, at least <paramref name="least"/> of the picture.</summary>
            void Strip(uint colour, (float x, float y)[] line, float width, float least)
            {
                width = Math.Max(width, m_Side * least);
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    Add(colour, Around(new[] { line[i], line[i + 1] }, width));
                    if (i > 0) Dot(colour, line[i], width * 0.5f);
                }
            }

            /// <summary>A dashed line; its width and its dash are shares of the picture.</summary>
            void Dashes(uint colour, (float x, float y)[] line, float width, float dash)
            {
                float step = m_Side * dash;
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    (float x, float y) a = line[i], b = line[i + 1];
                    float dx = b.x - a.x, dy = b.y - a.y, length = (float)Math.Sqrt(dx * dx + dy * dy);
                    for (float t = step * 0.5f; t + step <= length; t += step * 2f)
                    {
                        float u = (t + step) / length, s = t / length;
                        Strip(colour, new[] { (a.x + dx * s, a.y + dy * s), (a.x + dx * u, a.y + dy * u) }, 0f, width);
                    }
                }
            }

            void Dot(uint colour, (float x, float y) at, float radius)
            {
                const int corners = 16;
                var ring = new (float x, float y)[corners];
                for (int i = 0; i < corners; i++)
                {
                    double a = i * 2.0 * Math.PI / corners;
                    ring[i] = (at.x + radius * (float)Math.Cos(a), at.y + radius * (float)Math.Sin(a));
                }

                Add(colour, ring);
            }

            // ---- pixels

            public byte[] Paint(int size)
            {
                int n = size * Fine;
                var fine = new uint[n * n];
                for (int i = 0; i < fine.Length; i++) fine[i] = m_Ground;
                var cuts = new List<float>();
                foreach ((uint colour, (float x, float y)[] points) in m_Shapes) Fill(fine, n, colour, points, cuts);

                // Down to the picture's pixels, on a rounded square.
                var pixels = new byte[size * size * 4];
                float half = size * 0.5f, radius = size * 0.1f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = Math.Max(Math.Abs(x + 0.5f - half) - (half - radius), 0f), dy = Math.Max(Math.Abs(y + 0.5f - half) - (half - radius), 0f);
                        float cover = Math.Max(0f, Math.Min(1f, radius + 0.5f - (float)Math.Sqrt(dx * dx + dy * dy)));
                        if (cover <= 0f) continue;
                        uint r = 0, g = 0, b = 0;
                        for (int j = 0; j < Fine; j++)
                        {
                            for (int i = 0; i < Fine; i++)
                            {
                                uint c = fine[(y * Fine + j) * n + x * Fine + i];
                                r += (c >> 16) & 0xFF;
                                g += (c >> 8) & 0xFF;
                                b += c & 0xFF;
                            }
                        }

                        int at = (y * size + x) * 4;
                        pixels[at] = (byte)(r / (Fine * Fine));
                        pixels[at + 1] = (byte)(g / (Fine * Fine));
                        pixels[at + 2] = (byte)(b / (Fine * Fine));
                        pixels[at + 3] = (byte)Math.Round(255f * cover);
                    }
                }

                return pixels;
            }

            /// <summary>Fills a polygon row by row, at the middle of each sample; what lies outside the picture is cut.</summary>
            void Fill(uint[] fine, int n, uint colour, (float x, float y)[] points, List<float> cuts)
            {
                float scale = n / m_Side, low = float.MaxValue, high = float.MinValue;
                foreach ((float _, float y) in points)
                {
                    low = Math.Min(low, (y - m_Bottom) * scale);
                    high = Math.Max(high, (y - m_Bottom) * scale);
                }

                int first = (int)Math.Max(0.0, Math.Floor(low)), last = (int)Math.Min(n - 1.0, Math.Ceiling(high));
                for (int row = first; row <= last; row++)
                {
                    float at = row + 0.5f;
                    cuts.Clear();
                    for (int i = 0; i < points.Length; i++)
                    {
                        (float x, float y) p = points[i], q = points[(i + 1) % points.Length];
                        float py = (p.y - m_Bottom) * scale, qy = (q.y - m_Bottom) * scale;
                        if ((py <= at) == (qy <= at)) continue;
                        cuts.Add((p.x + (q.x - p.x) * (at - py) / (qy - py) - m_Left) * scale);
                    }

                    cuts.Sort();
                    for (int k = 0; k + 1 < cuts.Count; k += 2)
                    {
                        int from = (int)Math.Max(0.0, Math.Ceiling(cuts[k] - 0.5)), to = (int)Math.Min(n - 1.0, Math.Ceiling(cuts[k + 1] - 0.5) - 1.0);
                        for (int x = from; x <= to; x++) fine[row * n + x] = colour;
                    }
                }
            }
        }
    }
}
