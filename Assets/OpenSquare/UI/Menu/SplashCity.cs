using OpenSquare.Core.Setup;
using OpenSquare.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The splash screen's picture: sky, hills, a road with a bus, buildings rising under a crane, trees and lit
    /// windows. At <see cref="SplashPlan.Seconds"/> it is the finished city, which is also the start menu's
    /// background (<see cref="Backdrop"/>, issue #866): one drawing, so the splash ends with no cut.
    /// </summary>
    sealed class SplashCity : VisualElement
    {
        // Each plot's width and full height as shares of the stage, left to right, and its walls.
        static readonly (float Width, float Height, Color Wall)[] s_Plots =
        {
            (0.075f, 0.30f, new Color(0.86f, 0.55f, 0.40f)),
            (0.090f, 0.52f, new Color(0.42f, 0.62f, 0.70f)),
            (0.070f, 0.24f, new Color(0.93f, 0.78f, 0.52f)),
            (0.085f, 0.66f, new Color(0.36f, 0.47f, 0.62f)),
            (0.095f, 0.82f, new Color(0.30f, 0.55f, 0.56f)),
            (0.070f, 0.40f, new Color(0.78f, 0.45f, 0.45f)),
            (0.088f, 0.60f, new Color(0.55f, 0.52f, 0.66f)),
            (0.072f, 0.28f, new Color(0.90f, 0.66f, 0.42f)),
            (0.080f, 0.46f, new Color(0.45f, 0.64f, 0.52f)),
        };

        static readonly Color s_Lit = new Color(1f, 0.86f, 0.45f), s_Dark = new Color(0.12f, 0.19f, 0.27f, 0.75f);

        float m_Time, m_Drive, m_Clock;

        public SplashCity()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>
        /// Draws the scene at <paramref name="time"/> (<see cref="SplashPlan.Seconds"/> is the finished city).
        /// <paramref name="drive"/> is the slow drift of the finished city (the bus, the hills; see
        /// <see cref="SplashPlan.Drive"/>); <paramref name="clock"/> moves the crane (0 holds it still).
        /// </summary>
        public void Show(float time, float drive, float clock)
        {
            m_Time = time;
            m_Drive = drive;
            m_Clock = clock;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            Painter2D p = context.painter2D;

            // Dusk: the longer it runs, the darker, so the windows show.
            float dusk = SplashPlan.Lights(m_Time);
            Quad(p, r.x, r.y, r.width, r.height, Color.Lerp(new Color(0.55f, 0.76f, 0.86f), new Color(0.10f, 0.15f, 0.24f), dusk));
            float street = r.y + r.height * 0.74f;
            Disc(p, new Vector2(r.x + r.width * 0.82f, r.y + r.height * (0.22f + 0.2f * dusk)), r.height * 0.05f,
                Color.Lerp(new Color(1f, 0.86f, 0.45f), new Color(0.98f, 0.62f, 0.35f), dusk));
            // The hills drift slowly sideways in the finished city; at drive 0 they stand where they always did.
            float shift = Mathf.Sin(m_Drive * 0.1f) * r.width * 0.015f;
            Hill(p, r, street, r.x + r.width * 0.2f + shift, r.width * 0.34f, r.height * 0.14f, new Color(0.27f, 0.43f, 0.40f));
            Hill(p, r, street, r.x + r.width * 0.74f - shift * 0.6f, r.width * 0.42f, r.height * 0.18f, new Color(0.22f, 0.37f, 0.36f));
            Quad(p, r.x, street, r.width, r.yMax - street, new Color(0.14f, 0.24f, 0.22f));

            DrawBuildings(p, r, street);
            DrawRoad(p, r, street);
        }

        void DrawBuildings(Painter2D p, Rect r, float street)
        {
            float stage = Mathf.Min(r.width * 0.86f, r.height * 1.5f);
            float tallest = r.height * 0.42f;
            float total = 0f;
            foreach (var plot in s_Plots) total += plot.Width;
            float gap = stage * (1f - total) / (s_Plots.Length - 1);
            float x = r.center.x - stage * 0.5f;
            int craneAt = SplashPlan.CranePlot(m_Time);
            float craneX = 0f, craneTop = 0f, craneWidth = 0f;
            float lights = SplashPlan.Lights(m_Time);

            for (int i = 0; i < s_Plots.Length; i++)
            {
                float width = stage * s_Plots[i].Width;
                float full = tallest * s_Plots[i].Height;
                float risen = SplashPlan.Building(i, m_Time);
                float height = full * risen;
                if (height > 1f)
                {
                    Quad(p, x, street - height, width, height, s_Plots[i].Wall);
                    DrawWindows(p, x, street, width, height, i, lights);
                    if (risen < 0.999f)
                    {
                        // Scaffolding on the floor being built.
                        Line(p, new Vector2(x - 3f, street - height - 6f), new Vector2(x + width + 3f, street - height - 6f), new Color(0.93f, 0.73f, 0.3f), 2f);
                        for (float post = x; post <= x + width + 0.5f; post += width / 3f)
                        {
                            Line(p, new Vector2(post, street - height), new Vector2(post, street - height - 10f), new Color(0.93f, 0.73f, 0.3f), 2f);
                        }
                    }
                    else
                    {
                        Quad(p, x - 2f, street - height - 4f, width + 4f, 4f, new Color(0.10f, 0.16f, 0.2f));
                    }
                }

                if (i == craneAt)
                {
                    craneX = x + width * 0.5f;
                    craneTop = street - full - r.height * 0.09f;
                    craneWidth = width;
                }

                // A tree pops up in the gap once the house beside it is up.
                if (i < s_Plots.Length - 1 && risen > 0.6f)
                {
                    float grown = Mathf.Clamp01((risen - 0.6f) / 0.4f);
                    var at = new Vector2(x + width + gap * 0.5f, street - 24f * grown);
                    Line(p, new Vector2(at.x, street), at, new Color(0.62f, 0.44f, 0.30f), 3f);
                    Disc(p, at + new Vector2(0f, -6f * grown), Mathf.Min(gap * 0.7f, 11f) * grown, new Color(0.36f, 0.66f, 0.38f));
                }

                x += width + gap;
            }

            if (craneAt >= 0)
            {
                var yellow = new Color(0.96f, 0.72f, 0.22f);
                float mast = craneX - craneWidth * 0.75f;
                float swing = Mathf.Sin(m_Clock * 3f) * craneWidth * 0.18f;
                Line(p, new Vector2(mast, street), new Vector2(mast, craneTop), yellow, 4f);
                Line(p, new Vector2(mast - craneWidth * 0.45f, craneTop), new Vector2(craneX + craneWidth * 0.6f, craneTop), yellow, 4f);
                Quad(p, mast - craneWidth * 0.5f, craneTop - 3f, craneWidth * 0.2f, 11f, new Color(0.25f, 0.3f, 0.35f));
                var hook = new Vector2(craneX + swing, craneTop + r.height * 0.045f);
                Line(p, new Vector2(craneX + swing, craneTop), hook, new Color(0.85f, 0.88f, 0.9f), 1.5f);
                Quad(p, hook.x - 11f, hook.y, 22f, 7f, new Color(0.86f, 0.4f, 0.3f));
            }
        }

        static void DrawWindows(Painter2D p, float left, float street, float width, float height, int plot, float lights)
        {
            const float size = 6f, step = 13f;
            int columns = Mathf.Max(1, (int)((width - 8f) / step));
            float start = left + (width - (columns * step - (step - size))) * 0.5f;
            int floor = 0;
            for (float y = street - step; y > street - height + 3f; y -= step, floor++)
            {
                for (int c = 0; c < columns; c++)
                {
                    // Which windows light, and when: fixed by the place, some staying dark.
                    int mix = (plot * 31 + floor * 17 + c * 7) % 23;
                    bool lit = mix < 17 && mix / 17f < lights;
                    Quad(p, start + c * step, y, size, size, lit ? s_Lit : s_Dark);
                }
            }
        }

        void DrawRoad(Painter2D p, Rect r, float street)
        {
            float laid = r.width * SplashPlan.Road(m_Time);
            if (laid <= 0f) return;
            float top = street + 6f, deep = Mathf.Max(18f, r.height * 0.035f);
            Quad(p, r.x, top, laid, deep, new Color(0.22f, 0.24f, 0.28f));
            for (float x = r.x + 12f; x + 18f < r.x + laid; x += 38f)
            {
                Quad(p, x, top + deep * 0.5f - 1.5f, 18f, 3f, new Color(0.93f, 0.9f, 0.75f));
            }

            if (SplashPlan.Road(m_Time) < 0.999f)
            {
                // The paver at the road's end.
                Quad(p, r.x + laid - 8f, top - 8f, 22f, deep + 6f, new Color(0.96f, 0.72f, 0.22f));
                return;
            }

            // The first bus.
            float at = r.x + r.width * SplashPlan.BusAt(m_Drive);
            Quad(p, at, top - 8f, 46f, 20f, new Color(0.87f, 0.33f, 0.27f));
            for (int w = 0; w < 4; w++) Quad(p, at + 5f + w * 10f, top - 4f, 7f, 7f, new Color(0.82f, 0.93f, 0.97f));
            Disc(p, new Vector2(at + 11f, top + 13f), 4.5f, new Color(0.07f, 0.08f, 0.1f));
            Disc(p, new Vector2(at + 35f, top + 13f), 4.5f, new Color(0.07f, 0.08f, 0.1f));
        }

        static void Quad(Painter2D p, float x, float y, float width, float height, Color colour)
        {
            p.fillColor = colour;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + width, y));
            p.LineTo(new Vector2(x + width, y + height));
            p.LineTo(new Vector2(x, y + height));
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

        static void Hill(Painter2D p, Rect r, float baseline, float centre, float half, float height, Color colour)
        {
            p.fillColor = colour;
            p.BeginPath();
            p.MoveTo(new Vector2(centre - half, baseline));
            p.BezierCurveTo(new Vector2(centre - half * 0.4f, baseline - height * 1.3f), new Vector2(centre + half * 0.4f, baseline - height * 1.3f),
                new Vector2(centre + half, baseline));
            p.ClosePath();
            p.Fill();
        }

        static void Line(Painter2D p, Vector2 from, Vector2 to, Color colour, float width)
        {
            p.strokeColor = colour;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(from);
            p.LineTo(to);
            p.Stroke();
        }
    }

    /// <summary>
    /// The finished city's drift clock (issue #866), shared by the splash and the start menu's background. The
    /// splash hands over the drift it ended on, and the background carries on from there, so the bus and the
    /// hills do not jump when the cover goes. With no splash it starts at the finished city's own drift when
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
