using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// The timing of the game's splash screen (issues #830, #916): square city blocks in the logo's isometric view.
    /// The logo's one square of land rises, grows into a small grid of square blocks with streets between them, and
    /// each block fills in turn (its land, then its streets, then its buildings and trees); the name comes in, and
    /// once the streets are laid a few cars drive along them. Pure sums over the seconds since it began;
    /// <c>UI/Menu/SplashCity.cs</c> draws them. With reduced motion the finished grid is shown at once and for less
    /// time.
    /// </summary>
    public static class SplashPlan
    {
        public const float Seconds = 5f, ReducedSeconds = 2.2f;

        /// <summary>The fade of the splash's title, status line and skip hint over the start menu, at the end or when skipped, seconds. The city does not fade: it stays as the menu's background.</summary>
        public const float FadeSeconds = 0.35f;

        /// <summary>How long each status line stays, seconds.</summary>
        public const float LineSeconds = 1.25f;

        /// <summary>Blocks along each side of the grid.</summary>
        public const int GridSide = 5;

        /// <summary>The blocks, numbered row by row (<c>row * GridSide + column</c>); the middle one is the logo's square.</summary>
        public const int Blocks = GridSide * GridSide;

        /// <summary>The cars driving along the streets of the finished grid.</summary>
        public const int Cars = 5;

        const float SquareFrom = 0.05f, SquareFor = 0.55f;
        const float SpreadFrom = 0.7f, SpreadFor = 0.7f;
        // The blocks start one after another, quicker and quicker: one at a time near the middle, several at once at the
        // edges, so the whole grid is filled in about the same time whatever its size.
        const float FillFrom = 0.95f, FillSpan = 2.25f, FillPace = 0.7f;
        const float LandFor = 0.3f, RoadsAfter = 0.25f, RoadsFor = 0.3f, BuildAfter = 0.5f, BuildFor = 0.6f;
        const float TitleAt = 1.9f, TitleFor = 0.6f;
        const float CarsAt = 3.8f, CarsFor = 0.4f;

        // The order the blocks fill in: the middle (the logo's square) first, then ring by ring outwards, each ring
        // going round clockwise from the far side.
        static readonly int[] s_Order = MakeOrder();

        static readonly string[] s_Lines =
        {
            Translations.Mark("Surveying the land…"),
            Translations.Mark("Pouring foundations…"),
            Translations.Mark("Arguing about roundabouts…"),
            Translations.Mark("Asking the ducks to move upstream…"),
            Translations.Mark("Planting trees nobody asked for…"),
            Translations.Mark("Teaching the traffic lights to count…"),
            Translations.Mark("Untangling the water mains…"),
            Translations.Mark("Waiting for the crane operator's coffee…"),
            Translations.Mark("Naming streets after nobody in particular…"),
            Translations.Mark("Convincing the first residents…"),
            Translations.Mark("Painting the bus stops…"),
            Translations.Mark("Hiding the substation behind a hedge…"),
        };

        public static int LineCount => s_Lines.Length;

        /// <summary>
        /// Whether a launch shows the splash: not in batch mode, and not with
        /// any of the game's developer or automation switches (<c>-os…</c>),
        /// except <c>-ossplashshot</c>, which pictures it.
        /// </summary>
        public static bool ShouldShow(string[] arguments, bool batchMode)
        {
            if (batchMode) return false;
            bool other = false;
            foreach (string a in arguments ?? Array.Empty<string>())
            {
                if (string.Equals(a, ShotSwitch, StringComparison.OrdinalIgnoreCase)) return true;
                other |= a != null && a.StartsWith("-os", StringComparison.OrdinalIgnoreCase);
            }

            return !other;
        }

        /// <summary><c>-ossplashshot file.png</c>: saves a picture of the splash near its end and quits.</summary>
        public const string ShotSwitch = "-ossplashshot";

        public static float Length(bool reducedMotion) => reducedMotion ? ReducedSeconds : Seconds;

        /// <summary>The time the picture is drawn for: with reduced motion, always the finished city.</summary>
        public static float SceneTime(float seconds, bool reducedMotion) => reducedMotion ? Seconds : Math.Max(0f, Math.Min(seconds, Seconds));

        /// <summary>How far the logo's one square has risen into view, 0 to 1.</summary>
        public static float Square(float t) => Ease((t - SquareFrom) / SquareFor);

        /// <summary>How far the ground has grown from the one square to the whole grid, 0 to 1 (the view draws back as it does).</summary>
        public static float Spread(float t) => Ease((t - SpreadFrom) / SpreadFor);

        /// <summary>The place of a block in the order the blocks fill in, 0 for the first.</summary>
        public static int Turn(int block) => Math.Max(0, Array.IndexOf(s_Order, block));

        /// <summary>The block that fills in at a turn.</summary>
        public static int BlockAt(int turn) => s_Order[turn];

        /// <summary>How much of a block's land is laid, 0 to 1: the middle block's is the logo's square, there from the start.</summary>
        public static float Land(int block, float t) => Turn(block) == 0 ? Square(t) : Ease((t - StartOf(block)) / LandFor);

        /// <summary>How much of the streets round a block are paved, 0 to 1, once its land is laid.</summary>
        public static float Roads(int block, float t) => Clamp((t - StartOf(block) - RoadsAfter) / RoadsFor);

        /// <summary>How far a block's buildings and trees have come up, 0 to 1, once its streets are paved. Each item rises in turn: see <see cref="Item"/>.</summary>
        public static float Build(int block, float t) => Clamp((t - StartOf(block) - BuildAfter) / BuildFor);

        /// <summary>
        /// How far one of a block's <paramref name="items"/> buildings and trees has risen, 0 to 1, for the block's
        /// <paramref name="build"/>: one after another, each eased, all up when the block is.
        /// </summary>
        public static float Item(float build, int item, int items)
        {
            if (items <= 1) return Ease(build);
            return Ease((build - 0.5f * item / items) / 0.5f);
        }

        /// <summary>How far the game's name has appeared, 0 to 1.</summary>
        public static float Title(float t) => Ease((t - TitleAt) / TitleFor);

        /// <summary>How far the cars have come into view, 0 to 1: they come once every street is paved.</summary>
        public static float CarsIn(float t) => Ease((t - CarsAt) / CarsFor);

        /// <summary>
        /// The finished city's slow drift, in seconds (issue #866): the cars driving along the streets. It is 0 until
        /// they come, runs with the scene, and is what the start menu's background carries on from, so the splash
        /// ends on the same picture it began the menu with.
        /// </summary>
        public static float Drive(float sceneSeconds) => Math.Max(0f, sceneSeconds - CarsAt);

        /// <summary>The drift of the city at its finished state (<see cref="Seconds"/>), where the splash hands over.</summary>
        public static float FinishedDrive => Drive(Seconds);

        /// <summary>
        /// Where a car is along its street, in blocks from the street's start (0 to <see cref="GridSide"/>), for a
        /// drift in seconds: it drives off one edge of the grid and comes in again at the other.
        /// </summary>
        public static float CarAt(int car, float drive)
        {
            float along = s_CarFrom[car] + Math.Max(0f, drive) * s_CarSpeed[car];
            return along - (float)Math.Floor(along / GridSide) * GridSide;
        }

        /// <summary>
        /// The street a car drives along: <c>true</c> for one running down the columns (at a fixed column line),
        /// <c>false</c> for one running along the rows; <paramref name="line"/> is the street's line between blocks,
        /// 1 to <see cref="GridSide"/> - 1; <paramref name="forward"/> is its way along it.
        /// </summary>
        public static (bool down, int line, bool forward) CarStreet(int car) => s_CarStreets[car];

        // The cars' streets, where they are when they come, and their speeds in blocks a second: slow, a drift.
        static readonly (bool, int, bool)[] s_CarStreets =
        {
            (true, 1, true), (false, 3, false), (true, 3, false), (false, 1, true), (true, 2, true),
        };

        static readonly float[] s_CarFrom = { 0.6f, 1.9f, 3.4f, 4.2f, 2.6f };
        static readonly float[] s_CarSpeed = { 0.2f, 0.16f, 0.14f, 0.18f, 0.12f };

        /// <summary>
        /// The status line (English, marked for translation) at a time:
        /// <paramref name="seed"/> picks where in the list this launch starts, and
        /// no line repeats while the splash lasts.
        /// </summary>
        public static string Line(float seconds, int seed)
        {
            int start = (int)((uint)seed % (uint)s_Lines.Length);
            int step = (int)(Math.Max(0f, seconds) / LineSeconds);
            return s_Lines[(start + step) % s_Lines.Length];
        }

        static float StartOf(int block) => FillFrom + FillSpan * (float)Math.Pow(Turn(block) / (Blocks - 1f), FillPace);

        static int[] MakeOrder()
        {
            int middle = GridSide / 2;
            var blocks = new int[Blocks];
            var keys = new float[Blocks];
            for (int b = 0; b < Blocks; b++)
            {
                int dx = b % GridSide - middle, dy = b / GridSide - middle;
                // The ring, then the angle round it from the far side (dy < 0), clockwise on the screen.
                double angle = Math.Atan2(dx, -dy);
                if (angle < 0) angle += 2 * Math.PI;
                blocks[b] = b;
                keys[b] = Math.Max(Math.Abs(dx), Math.Abs(dy)) * 10f + (float)angle;
            }

            Array.Sort(keys, blocks);
            return blocks;
        }

        static float Clamp(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        // Fast at first, settling in.
        static float Ease(float x)
        {
            float rest = 1f - Clamp(x);
            return 1f - rest * rest * rest;
        }
    }
}
