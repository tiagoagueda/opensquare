using OpenSquare.Core.Setup;
using OpenSquare.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The splash screen's picture (issue #916): square city blocks in the logo's isometric view and colours
    /// (<see cref="LogoPalette"/>). The logo's one square of land, its soil in section below, grows into a grid of
    /// blocks with streets between them; the square becomes a park in the middle (five blocks joined, with paths, a
    /// pond and round trees), and each other block fills in turn with its land, the streets round it, then its
    /// buildings and trees; then cars drive along the streets. At <see cref="SplashPlan.Seconds"/> it is the finished
    /// grid, which is also the start menu's background (<see cref="Backdrop"/>, issue #866): one drawing, so the
    /// splash ends with no cut. It is drawn from the element's size, so it fits any window.
    /// </summary>
    sealed class SplashCity : VisualElement
    {
        /// <summary>Half a street's width, in blocks: each block's land leaves this much round it.</summary>
        const float Kerb = 0.13f;

        /// <summary>The ground's depth under its top, in blocks, as the logo's.</summary>
        const float Depth = 0.75f;

        /// <summary>How much nearer the view is to the one square at first, before it draws back to the whole grid.</summary>
        const float StartZoom = 3f;

        const float Cos30 = 0.866f;

        /// <summary>
        /// A building (<see cref="Height"/> above 0) or a tree (<see cref="Height"/> 0, its size in
        /// <see cref="X1"/>) on a block's land, in shares of the land's side; <see cref="Colour"/> picks from the
        /// logo's building colours.
        /// </summary>
        readonly struct Piece
        {
            public readonly float X0, Y0, X1, Y1, Height;
            public readonly int Colour;

            public Piece(float x0, float y0, float x1, float y1, float height, int colour)
            {
                X0 = x0;
                Y0 = y0;
                X1 = x1;
                Y1 = y1;
                Height = height;
                Colour = colour;
            }
        }

        static Piece B(float x0, float y0, float x1, float y1, float height, int colour) => new Piece(x0, y0, x1, y1, height, colour);

        static Piece T(float x, float y, float size) => new Piece(x, y, size, 0f, 0f, 0);

        // The blocks' layouts: plain shapes and colours, a block of no one country. The first is the logo's own.
        static readonly Piece[] s_Logo =
        {
            B(0.06f, 0.08f, 0.44f, 0.48f, 0.9f, 0), B(0.68f, 0.08f, 0.94f, 0.30f, 0.42f, 1), B(0.68f, 0.36f, 0.94f, 0.52f, 0.25f, 2),
            B(0.10f, 0.80f, 0.40f, 0.95f, 0.20f, 3), B(0.55f, 0.80f, 0.92f, 0.95f, 0.32f, 4),
            T(0.56f, 0.30f, 0.11f), T(0.22f, 0.64f, 0.12f), T(0.50f, 0.65f, 0.10f), T(0.80f, 0.66f, 0.12f),
        };

        static readonly Piece[] s_Towers =
        {
            B(0.08f, 0.08f, 0.46f, 0.46f, 1.0f, 0), B(0.56f, 0.56f, 0.92f, 0.92f, 0.75f, 1), B(0.60f, 0.10f, 0.90f, 0.36f, 0.22f, 2),
            T(0.25f, 0.75f, 0.14f), T(0.76f, 0.47f, 0.08f),
        };

        static readonly Piece[] s_Courtyard =
        {
            B(0.05f, 0.05f, 0.95f, 0.27f, 0.36f, 0), B(0.05f, 0.35f, 0.29f, 0.65f, 0.30f, 1), B(0.71f, 0.35f, 0.95f, 0.65f, 0.48f, 2),
            T(0.50f, 0.50f, 0.14f), B(0.05f, 0.73f, 0.95f, 0.95f, 0.28f, 3),
        };

        static readonly Piece[] s_Row =
        {
            B(0.06f, 0.06f, 0.94f, 0.40f, 0.50f, 0), T(0.20f, 0.50f, 0.09f), T(0.50f, 0.50f, 0.09f), T(0.80f, 0.50f, 0.09f),
            B(0.06f, 0.60f, 0.42f, 0.94f, 0.30f, 1), B(0.56f, 0.60f, 0.94f, 0.94f, 0.42f, 2),
        };

        static readonly Piece[] s_Houses =
        {
            B(0.08f, 0.08f, 0.40f, 0.40f, 0.25f, 0), B(0.60f, 0.08f, 0.92f, 0.40f, 0.38f, 1), T(0.50f, 0.50f, 0.12f),
            B(0.08f, 0.60f, 0.40f, 0.92f, 0.30f, 2), B(0.60f, 0.60f, 0.92f, 0.92f, 0.55f, 3),
        };

        /// <summary>The block with the logo's own buildings: beside the park, at its far corner, so its tower shows.</summary>
        const int LogoBlock = (SplashPlan.GridSide / 2 - 1) * SplashPlan.GridSide + SplashPlan.GridSide / 2 - 1;

        // Each block's layout and whether it is turned over its diagonal: the logo's beside the park, the tall ones at
        // the back, so they hide nothing, the low ones in front, and a mix between, varied by place.
        static (Piece[] Layout, bool Turned) LayoutOf(int block)
        {
            const int n = SplashPlan.GridSide;
            int i = block % n, j = block / n, depth = i + j, mix = (i * 7 + j * 3) % 4;
            bool turned = (i * 5 + j * 3) % 2 == 1;
            if (block == LogoBlock) return (s_Logo, false);
            if (depth <= n / 2) return (mix % 2 == 0 ? s_Towers : s_Courtyard, turned);
            if (depth > n) return (mix == 2 ? s_Row : s_Houses, turned);
            return (mix == 0 ? s_Courtyard : mix == 1 ? s_Row : mix == 2 ? s_Houses : s_Courtyard, turned);
        }

        // The park in the middle, in blocks from its middle block's near corner (it reaches one block out each way):
        // its round trees as x, y and size, in the four arms and the middle's corners.
        static readonly Vector3[] s_ParkTrees =
        {
            new Vector3(0.1f, 0.1f, 0.17f), new Vector3(0.9f, 0.1f, 0.17f), new Vector3(0.1f, 0.9f, 0.17f), new Vector3(0.9f, 0.9f, 0.17f),
            new Vector3(0.2f, -0.7f, 0.22f), new Vector3(0.24f, -0.3f, 0.18f), new Vector3(0.78f, -0.62f, 0.21f), new Vector3(0.8f, -0.28f, 0.20f),
            new Vector3(-0.72f, 0.22f, 0.22f), new Vector3(-0.35f, 0.18f, 0.18f), new Vector3(-0.62f, 0.8f, 0.21f), new Vector3(-0.28f, 0.78f, 0.24f),
            new Vector3(1.3f, 0.2f, 0.21f), new Vector3(1.7f, 0.25f, 0.24f), new Vector3(1.25f, 0.8f, 0.18f), new Vector3(1.65f, 0.76f, 0.22f),
            new Vector3(0.22f, 1.3f, 0.20f), new Vector3(0.2f, 1.7f, 0.22f), new Vector3(0.78f, 1.28f, 0.22f), new Vector3(0.76f, 1.68f, 0.18f),
        };

        // The tops of the soil layers, in blocks below the ground, as the logo's.
        static readonly float[] s_Bands = { 0f, -0.1f, -0.32f, -0.55f };

        static readonly Rgb[] s_CarColours = { LogoPalette.Red, LogoPalette.Amber, LogoPalette.Marking, LogoPalette.Teal, LogoPalette.Blue };

        /// <summary>Something standing on the ground, drawn back to front: a box (a building or a car) or a tree.</summary>
        struct Standing
        {
            public float X0, Y0, X1, Y1, Height;
            public bool Tree;
            public Rgb Colour;
        }

        readonly Standing[] m_Standing = new Standing[320];
        readonly int[] m_Order = new int[320];
        int m_Count;

        float m_Time, m_Drive;
        Vector2 m_Centre;
        float m_Scale;

        public SplashCity()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>
        /// Draws the scene at <paramref name="time"/> (<see cref="SplashPlan.Seconds"/> is the finished city).
        /// <paramref name="drive"/> is the slow drift of the finished city (the cars; see <see cref="SplashPlan.Drive"/>).
        /// </summary>
        public void Show(float time, float drive)
        {
            m_Time = time;
            m_Drive = drive;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            Painter2D p = context.painter2D;
            Fill(p, UiColours.Of(LogoPalette.Ground), new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax),
                new Vector2(r.xMin, r.yMax));

            // The whole grid fits the picture, under the title and above the status line, whatever its shape; the
            // view starts nearer the one square and draws back as the ground grows.
            const int n = SplashPlan.GridSide;
            float fit = Mathf.Min(r.width * 0.86f / (2f * Cos30 * n), r.height * 0.66f / (n + Depth + 1f));
            float spread = SplashPlan.Spread(m_Time);
            m_Scale = fit * Mathf.Lerp(StartZoom, 1f, spread) * SplashPlan.Square(m_Time);
            if (m_Scale < 0.5f) return;
            m_Centre = new Vector2(r.center.x, r.y + r.height * 0.53f);

            float lo = Mathf.Lerp(n / 2, 0f, spread), hi = Mathf.Lerp(n / 2 + 1, n, spread);
            DrawGround(p, lo, hi);
            for (int block = 0; block < SplashPlan.Blocks; block++) DrawLand(p, block);
            for (int block = 0; block < SplashPlan.Blocks; block++) DrawStreets(p, block);
            DrawMarkings(p);
            DrawParkGround(p);

            m_Count = 0;
            for (int block = 0; block < SplashPlan.Blocks; block++) AddPieces(block);
            AddCars();
            DrawStanding(p);
        }

        /// <summary>A point of the grid on the screen: x to the lower right, y to the lower left, z up, in blocks.</summary>
        Vector2 At(float x, float y, float z)
        {
            float half = SplashPlan.GridSide * 0.5f;
            return new Vector2(m_Centre.x + (x - y) * Cos30 * m_Scale, m_Centre.y + ((x - half) + (y - half)) * 0.5f * m_Scale - z * m_Scale);
        }

        // The ground: its soil in section on the two near faces, with the pipes, ducts and tunnels under each block,
        // as the logo's, and bare earth on top until each block's land is laid.
        void DrawGround(Painter2D p, float lo, float hi)
        {
            for (int band = 0; band < s_Bands.Length; band++)
            {
                float top = s_Bands[band], bottom = band + 1 < s_Bands.Length ? s_Bands[band + 1] : -Depth;
                Rgb soil = LogoPalette.Strata[band];
                Fill(p, UiColours.Of(soil), At(lo, hi, bottom), At(hi, hi, bottom), At(hi, hi, top), At(lo, hi, top));
                Fill(p, UiColours.Of(LogoPalette.Shade(soil, 0.72f)), At(hi, lo, bottom), At(hi, hi, bottom), At(hi, hi, top), At(hi, lo, top));
            }

            for (int i = 0; i < SplashPlan.GridSide; i++)
            {
                Pipe(p, lo, hi, true, i + 0.28f, -0.22f, 0.075f, LogoPalette.Blue, false);
                Pipe(p, lo, hi, true, i + 0.62f, -0.46f, 0.12f, LogoPalette.Ground, true);
                Pipe(p, lo, hi, false, i + 0.38f, -0.22f, 0.06f, LogoPalette.Teal, false);
                Pipe(p, lo, hi, false, i + 0.72f, -0.62f, 0.05f, LogoPalette.Slate, false);
            }

            TopQuad(p, lo, lo, hi, hi, UiColours.Of(LogoPalette.Shade(LogoPalette.Strata[1], 1.12f)));
        }

        // A round pipe cut by a near face (the left one at y = hi, or the right one at x = hi), which shows as a
        // leaning ellipse; only once the face reaches past it. A tunnel has the logo's amber ring.
        void Pipe(Painter2D p, float lo, float hi, bool leftFace, float along, float z, float radius, Rgb colour, bool ring)
        {
            float outer = ring ? radius + 0.025f : radius;
            if (along - outer < lo || along + outer > hi) return;
            if (ring) Ellipse(p, leftFace, hi, along, z, outer, LogoPalette.Amber);
            Ellipse(p, leftFace, hi, along, z, ring ? radius - 0.025f : radius, colour);
        }

        void Ellipse(Painter2D p, bool leftFace, float face, float along, float z, float radius, Rgb colour)
        {
            const int sides = 20;
            p.fillColor = UiColours.Of(colour);
            p.BeginPath();
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                float u = along + Mathf.Cos(a) * radius, w = z + Mathf.Sin(a) * radius;
                Vector2 point = leftFace ? At(u, face, w) : At(face, u, w);
                if (s == 0) p.MoveTo(point);
                else p.LineTo(point);
            }

            p.ClosePath();
            p.Fill();
        }

        // A block's grass, growing out from its middle as its land is laid.
        void DrawLand(Painter2D p, int block)
        {
            float land = SplashPlan.Land(block, m_Time);
            if (land <= 0f) return;
            // Up to the kerb where a street runs, and right to the edge where the park goes on.
            Sides(block, out bool left, out bool top, out bool right, out bool bottom);
            float cx = block % SplashPlan.GridSide + 0.5f, cy = block / SplashPlan.GridSide + 0.5f;
            TopQuad(p, cx - (0.5f - (left ? Kerb : 0f)) * land, cy - (0.5f - (top ? Kerb : 0f)) * land, cx + (0.5f - (right ? Kerb : 0f)) * land,
                cy + (0.5f - (bottom ? Kerb : 0f)) * land, UiColours.Of(LogoPalette.Grass));
        }

        /// <summary>Which sides of a block have a street: all but those joined to the next block of the park.</summary>
        static void Sides(int block, out bool left, out bool top, out bool right, out bool bottom)
        {
            const int n = SplashPlan.GridSide;
            int i = block % n, j = block / n;
            left = i == 0 || !SplashPlan.Joined(block, block - 1);
            right = i == n - 1 || !SplashPlan.Joined(block, block + 1);
            top = j == 0 || !SplashPlan.Joined(block, block - n);
            bottom = j == n - 1 || !SplashPlan.Joined(block, block + n);
        }

        // Half of each street round a block, paved going round it; the neighbour paves the other half.
        void DrawStreets(Painter2D p, int block)
        {
            float paved = SplashPlan.Roads(block, m_Time);
            if (paved <= 0f) return;
            float i = block % SplashPlan.GridSide, j = block / SplashPlan.GridSide;
            Color road = UiColours.Of(LogoPalette.Road);
            Sides(block, out bool left, out bool top, out bool right, out bool bottom);
            float q = Mathf.Clamp01(paved * 4f);
            if (q > 0f && top) TopQuad(p, i, j, i + q, j + Kerb, road);
            q = Mathf.Clamp01(paved * 4f - 1f);
            if (q > 0f && right) TopQuad(p, i + 1f - Kerb, j, i + 1f, j + q, road);
            q = Mathf.Clamp01(paved * 4f - 2f);
            if (q > 0f && bottom) TopQuad(p, i + 1f - q, j + 1f - Kerb, i + 1f, j + 1f, road);
            q = Mathf.Clamp01(paved * 4f - 3f);
            if (q > 0f && left) TopQuad(p, i, j + 1f - q, i + Kerb, j + 1f, road);
        }

        // The centre lines of the streets between blocks, once both sides are paved.
        void DrawMarkings(Painter2D p)
        {
            const int n = SplashPlan.GridSide;
            const float width = 0.011f, length = 0.12f;
            Color mark = UiColours.Of(LogoPalette.Marking);
            for (int line = 1; line < n; line++)
            {
                for (int k = 0; k < n; k++)
                {
                    // Down the street at x = line, beside row k; and along the street at y = line, beside column k. None
                    // runs through the park.
                    float down = SplashPlan.Joined(k * n + line - 1, k * n + line) ? 0f
                        : Mathf.Min(SplashPlan.Roads(k * n + line - 1, m_Time), SplashPlan.Roads(k * n + line, m_Time));
                    float along = SplashPlan.Joined((line - 1) * n + k, line * n + k) ? 0f
                        : Mathf.Min(SplashPlan.Roads((line - 1) * n + k, m_Time), SplashPlan.Roads(line * n + k, m_Time));
                    for (int dash = 0; dash < 3; dash++)
                    {
                        float from = k + 0.22f + dash * 0.22f, shown = (dash + 1) / 3f - 0.001f;
                        if (down >= shown) TopQuad(p, line - width, from, line + width, from + length, mark);
                        if (along >= shown) TopQuad(p, from, line - width, from + length, line + width, mark);
                    }
                }
            }
        }

        // A block's buildings and trees, rising one after another.
        void AddPieces(int block)
        {
            float build = SplashPlan.Build(block, m_Time);
            if (build <= 0f) return;
            if (SplashPlan.IsPark(block))
            {
                if (block == SplashPlan.Middle) AddParkTrees(build);
                return;
            }

            (Piece[] layout, bool turned) = LayoutOf(block);
            float left = block % SplashPlan.GridSide + Kerb, top = block / SplashPlan.GridSide + Kerb, side = 1f - 2f * Kerb;
            // The logo's block keeps the logo's colours; the others take them in another order.
            int colours = LogoPalette.Buildings.Length, shift = ((block - LogoBlock) % colours + colours) % colours;
            for (int k = 0; k < layout.Length; k++)
            {
                float grown = SplashPlan.Item(build, k, layout.Length);
                if (grown <= 0f) continue;
                Piece piece = layout[k];
                float x0 = turned ? piece.Y0 : piece.X0, y0 = turned ? piece.X0 : piece.Y0;
                if (piece.Height <= 0f)
                {
                    float size = 2f * piece.X1 * side * grown;
                    Add(left + x0 * side - size * 0.5f, top + y0 * side - size * 0.5f, size, size, 0f, true, LogoPalette.Grass);
                    continue;
                }

                float x1 = turned ? piece.Y1 : piece.X1, y1 = turned ? piece.X1 : piece.Y1;
                Add(left + x0 * side, top + y0 * side, (x1 - x0) * side, (y1 - y0) * side, piece.Height * side * grown, false,
                    LogoPalette.Buildings[(piece.Colour + shift) % LogoPalette.Buildings.Length]);
            }
        }

        // The park's paths, laid with its streets: a cross from street to street and a ring round the pond, which
        // fills as its trees come up.
        void DrawParkGround(Painter2D p)
        {
            const int n = SplashPlan.GridSide;
            float paths = SplashPlan.Roads(SplashPlan.Middle, m_Time);
            if (paths <= 0f) return;
            float ox = n / 2, oy = n / 2, reach = (1.5f - Kerb) * paths, half = 0.04f;
            Color path = UiColours.Of(LogoPalette.Shade(LogoPalette.Strata[1], 1.4f));
            TopQuad(p, ox + 0.5f - reach, oy + 0.5f - half, ox + 0.5f + reach, oy + 0.5f + half, path);
            TopQuad(p, ox + 0.5f - half, oy + 0.5f - reach, ox + 0.5f + half, oy + 0.5f + reach, path);
            GroundDisc(p, ox + 0.5f, oy + 0.5f, 0.40f * paths, path);
            GroundDisc(p, ox + 0.5f, oy + 0.5f, 0.33f * paths, UiColours.Of(LogoPalette.Grass));
            float pond = SplashPlan.Item(SplashPlan.Build(SplashPlan.Middle, m_Time), 0, s_ParkTrees.Length + 1);
            GroundDisc(p, ox + 0.5f, oy + 0.5f, 0.25f * pond, UiColours.Of(LogoPalette.Blue));
        }

        void AddParkTrees(float build)
        {
            float ox = SplashPlan.GridSide / 2, oy = SplashPlan.GridSide / 2;
            for (int k = 0; k < s_ParkTrees.Length; k++)
            {
                float size = s_ParkTrees[k].z * SplashPlan.Item(build, k + 1, s_ParkTrees.Length + 1);
                if (size > 0f) Add(ox + s_ParkTrees[k].x - size * 0.5f, oy + s_ParkTrees[k].y - size * 0.5f, size, size, 0f, true, LogoPalette.Grass);
            }
        }

        // A circle lying on the ground, which shows as a flat ellipse.
        void GroundDisc(Painter2D p, float x, float y, float radius, Color colour)
        {
            if (radius * m_Scale < 0.5f) return;
            const int sides = 28;
            p.fillColor = colour;
            p.BeginPath();
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                Vector2 point = At(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, 0f);
                if (s == 0) p.MoveTo(point);
                else p.LineTo(point);
            }

            p.ClosePath();
            p.Fill();
        }

        // The cars, each in its lane along a street between blocks, coming in at one edge of the grid and leaving at
        // the other.
        void AddCars()
        {
            float shown = SplashPlan.CarsIn(m_Time);
            if (shown <= 0f) return;
            const float length = 0.2f, width = 0.09f, lane = 0.065f;
            for (int car = 0; car < SplashPlan.Cars; car++)
            {
                (bool down, int line, bool forward) = SplashPlan.CarStreet(car);
                float at = SplashPlan.CarAt(car, m_Drive);
                if (!forward) at = SplashPlan.GridSide - at;
                // Small at the grid's edges, so it neither pops in nor hangs over the side.
                float edge = Mathf.Clamp01(Mathf.Min(at, SplashPlan.GridSide - at) / 0.2f) * shown;
                if (edge <= 0.05f) continue;
                float l = length * edge, w = width * edge, offset = forward ? -lane : lane;
                if (down) Add(line + offset - w * 0.5f, at - l * 0.5f, w, l, 0.08f * edge, false, s_CarColours[car]);
                else Add(at - l * 0.5f, line + offset - w * 0.5f, l, w, 0.08f * edge, false, s_CarColours[car]);
            }
        }

        void Add(float x, float y, float width, float depth, float height, bool tree, Rgb colour)
        {
            if (m_Count >= m_Standing.Length) return;
            m_Standing[m_Count++] = new Standing { X0 = x, Y0 = y, X1 = x + width, Y1 = y + depth, Height = height, Tree = tree, Colour = colour };
        }

        // Back to front: what lies wholly behind another along x or y first, else by the middle of its footprint.
        void DrawStanding(Painter2D p)
        {
            for (int i = 0; i < m_Count; i++)
            {
                int k = i;
                while (k > 0 && Before(i, m_Order[k - 1]))
                {
                    m_Order[k] = m_Order[k - 1];
                    k--;
                }

                m_Order[k] = i;
            }

            for (int i = 0; i < m_Count; i++)
            {
                Standing s = m_Standing[m_Order[i]];
                if (s.Tree) DrawTree(p, s);
                else DrawBox(p, s);
            }
        }

        bool Before(int a, int b)
        {
            Standing x = m_Standing[a], y = m_Standing[b];
            if (x.X1 <= y.X0 || x.Y1 <= y.Y0) return true;
            if (y.X1 <= x.X0 || y.Y1 <= x.Y0) return false;
            return x.X0 + x.X1 + x.Y0 + x.Y1 < y.X0 + y.X1 + y.Y0 + y.Y1;
        }

        // A box as the logo draws one: the left face in its colour, the right one in shade, the top in light.
        void DrawBox(Painter2D p, Standing s)
        {
            if (s.Height * m_Scale < 0.5f) return;
            float h = s.Height;
            Fill(p, UiColours.Of(s.Colour), At(s.X0, s.Y1, 0f), At(s.X1, s.Y1, 0f), At(s.X1, s.Y1, h), At(s.X0, s.Y1, h));
            Fill(p, UiColours.Of(LogoPalette.Shade(s.Colour, 0.7f)), At(s.X1, s.Y0, 0f), At(s.X1, s.Y1, 0f), At(s.X1, s.Y1, h), At(s.X1, s.Y0, h));
            Fill(p, UiColours.Of(LogoPalette.Shade(s.Colour, 1.25f)), At(s.X0, s.Y0, h), At(s.X1, s.Y0, h), At(s.X1, s.Y1, h), At(s.X0, s.Y1, h));
        }

        // A round tree: a short trunk and a ball of leaves, lit from the upper left.
        void DrawTree(Painter2D p, Standing s)
        {
            float radius = (s.X1 - s.X0) * 0.5f;
            if (radius * m_Scale < 0.5f) return;
            float x = (s.X0 + s.X1) * 0.5f, y = (s.Y0 + s.Y1) * 0.5f, trunk = radius * 0.8f;
            Vector2 foot = At(x, y, 0f), crown = At(x, y, trunk + radius);
            p.strokeColor = UiColours.Of(LogoPalette.Strata[2]);
            p.lineWidth = Mathf.Max(1f, radius * m_Scale * 0.3f);
            p.BeginPath();
            p.MoveTo(foot);
            p.LineTo(At(x, y, trunk));
            p.Stroke();
            Disc(p, crown, radius * m_Scale, UiColours.Of(LogoPalette.Shade(LogoPalette.Grass, 0.72f)));
            Disc(p, crown + new Vector2(-0.3f, -0.3f) * (radius * m_Scale), radius * m_Scale * 0.5f, UiColours.Of(LogoPalette.Grass));
        }

        void TopQuad(Painter2D p, float x0, float y0, float x1, float y1, Color colour) =>
            Fill(p, colour, At(x0, y0, 0f), At(x1, y0, 0f), At(x1, y1, 0f), At(x0, y1, 0f));

        static void Fill(Painter2D p, Color colour, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            p.fillColor = colour;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.LineTo(c);
            p.LineTo(d);
            p.ClosePath();
            p.Fill();
        }

        static void Disc(Painter2D p, Vector2 centre, float radius, Color colour)
        {
            if (radius <= 0.2f) return;
            p.fillColor = colour;
            p.BeginPath();
            p.Arc(centre, radius, 0f, 360f);
            p.Fill();
        }
    }

    /// <summary>
    /// The finished city's drift clock (issue #866), shared by the splash and the start menu's background. The
    /// splash hands over the drift it ended on, and the background carries on from there, so the cars do not
    /// jump when the cover goes. With no splash it starts at the finished city's own drift when
    /// first drawn. Reduced motion holds it still.
    /// </summary>
    static class CityDrive
    {
        static float s_Base = SplashPlan.FinishedDrive, s_Since = -1f;

        /// <summary>Raised when the drift is handed over, so a background already on screen draws it at once.</summary>
        public static event System.Action Handed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            s_Base = SplashPlan.FinishedDrive;
            s_Since = -1f;
            Handed = null;
        }

        /// <summary>The splash ends on <paramref name="drive"/> now: the background goes on from it.</summary>
        public static void Hand(float drive)
        {
            s_Base = drive;
            s_Since = Time.realtimeSinceStartup;
            Handed?.Invoke();
        }

        /// <summary>The drift now, in seconds.</summary>
        public static float Now()
        {
            if (MotionComfort.Reduced) return s_Base;
            if (s_Since < 0f) s_Since = Time.realtimeSinceStartup;
            return s_Base + (Time.realtimeSinceStartup - s_Since);
        }
    }
}
