using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The New game page's look at an invented map before it is made (issue #1822): its picture with woods, heath,
    /// wetland, rock, nature reserves and rivers, what it offers a town (<see cref="MapSurvey"/>) and, looked for
    /// afterwards, the road out. It samples the generator directly, with no tiles and no Unity objects, so all of it
    /// runs on worker threads. See docs/MAPS.md "The picture of a new map".
    /// </summary>
    public sealed class MapPreview
    {
        /// <summary>The longer side of the New game page's picture, pixels: enough to be looked at enlarged.</summary>
        public const int PageSide = 512;

        // Points across the longer side when a rolled seed is looked at: roughly, then on its real ground.
        const int QuickSide = 48, WholeSide = 96;

        // The dice look for the road up to this side, metres: past it the search takes seconds a seed, and a map with room
        // for a town by its middle hardly ever lacks one.
        const float RoadSide = 30_000f;

        // Rivers and the road are at least this wide on the picture, pixels.
        const double LeastRiver = 1.5, LeastRoad = 2.0;

        MapDefinition m_Definition;
        ProceduralHeightSource m_Source;

        public MapCreation.PreviewImage Image { get; private set; }

        public MapSurvey Survey { get; private set; }

        /// <summary>The picture and the survey of a map with these choices, on the terrain grid it will have: the grid rounds its sides and the rivers' banks, and costs the picture nothing. <paramref name="climateName"/> as for <see cref="MapCreation.Generate(float, float, float, ProceduralSettings, string, LandformCatalog)"/>.</summary>
        public static MapPreview Make(float width, float length, float cellSize, ProceduralSettings settings, string climateName, LandformSet landforms, int maxSide, CancellationToken cancel)
        {
            var preview = new MapPreview { m_Definition = MapDefinition.Create(width, length, cellSize), m_Source = new ProceduralHeightSource(settings, landforms) };
            preview.Draw(climateName, maxSide, cancel);
            return preview;
        }

        void Draw(string climateName, int maxSide, CancellationToken cancel)
        {
            MapDefinition d = m_Definition;
            (int w, int h) = Pixels(d, maxSide);
            float[] heights = Ground(m_Source, d, w, h, cancel, out float[] aboveSea);
            Survey = MapSurvey.Of(aboveSea, w, h, d.Width, d.Length);

            var cover = new GeneratedLandUseSource(d, m_Source, climateName);
            CoverClimate climate = cover.CoverClimate; // works the cover's ground out, before the rows share it
            cancel.ThrowIfCancellationRequested();
            float snow = GroundLook.PerennialSnow(climate);
            bool reserves = GeneratedLandUseSource.HasReserves(m_Source.Settings);
            LandformField field = m_Source.LandformsFor(d);
            (float[] rivers, float[] wadis) = RiverCover(w, h);
            var pixels = new Color32[w * h];
            float metresPerPixel = d.Width / w;
            GroundLook.Tone dry = GroundLook.Stone(GeologyUnit.Unknown);

            void Rows(int block)
            {
                cancel.ThrowIfCancellationRequested();
                int j1 = Math.Min(h, block * 2 + 2);
                for (int bi = 0; bi < w; bi += 2)
                {
                    // The cover is patches of tens of metres and more: worked out once for each four pixels.
                    float2 middle = At(d, w, h, Math.Min(bi + 0.5f, w - 1), Math.Min(block * 2 + 0.5f, h - 1));
                    bool looked = false, reserve = false;
                    GroundLook.Tone tone = default;
                    float bare = 0f;
                    for (int j = block * 2; j < j1; j++)
                    {
                        for (int i = bi; i < Math.Min(w, bi + 2); i++)
                        {
                            int c = j * w + i;
                            float height = heights[c];
                            // Beside a lake above the sea, whose pixels lie lower than its shore, the light is the land's own.
                            float Beside(int n) => aboveSea[c] >= 0f && aboveSea[n] < 0f ? height : heights[n];
                            float dx = Beside(j * w + Math.Min(i + 1, w - 1)) - Beside(j * w + Math.Max(i - 1, 0));
                            float dz = Beside(Math.Min(j + 1, h - 1) * w + i) - Beside(Math.Max(j - 1, 0) * w + i);
                            float shade = Mathf.Clamp01(0.75f + (-dx + dz) / (4f * metresPerPixel));
                            Color32 colour = MapCreation.ReliefColour(height - d.SeaLevel, shade);
                            if (aboveSea[c] >= 0f)
                            {
                                if (!looked)
                                {
                                    looked = true;
                                    LandCoverKind kind = cover.CoverAt(middle.x, middle.y);
                                    tone = MapPictureTones.Of(kind);
                                    bare = kind == LandCoverKind.Open || kind == LandCoverKind.Heath ? GroundLook.Bareness(climate, aboveSea[c]) : 0f;
                                    reserve = reserves && cover.ReserveAt(middle.x, middle.y);
                                }

                                float light = 0.45f + 0.55f * shade;
                                Lay(ref colour, dry, 0.75f * bare, light);
                                Lay(ref colour, tone, 1f, light);
                                if (aboveSea[c] > snow) Lay(ref colour, MapPictureTones.Snow, 1f, light);
                                if (field != null)
                                {
                                    // Dunes, salt and young lava in their own colours (#961).
                                    float2 at = At(d, w, h, i, j);
                                    Lay(ref colour, field.IsPan(at.x, at.y, height) ? GroundLook.Salt
                                        : field.DunesAt(at.x, at.y) > 0.35f ? GroundLook.Sand
                                        : field.LavaAt(at.x, at.y) > 0.5f ? GroundLook.Lava : default, 1f, light);
                                }

                                if (reserve && MapPictureTones.Hatched(i, j)) Lay(ref colour, MapPictureTones.Reserve, 1f, 1f);
                                if (wadis != null) Lay(ref colour, MapPictureTones.DryRiver, wadis[c], light);
                                if (rivers != null) Lay(ref colour, MapPictureTones.River, rivers[c], 1f);
                            }

                            pixels[c] = colour;
                        }
                    }
                }
            }

            For((h + 1) / 2, Rows, cancel);
            Image = new MapCreation.PreviewImage { Width = w, Height = h, Pixels = pixels };
        }

        // The rivers with water and the dry ones, as shares of each pixel; null for none.
        (float[] rivers, float[] wadis) RiverCover(int w, int h)
        {
            var wet = new PictureLines(w, h, m_Definition.Width, m_Definition.Length);
            var dry = new PictureLines(w, h, m_Definition.Width, m_Definition.Length);
            foreach (WaterLine line in m_Source.RiverLines(m_Definition))
            {
                PictureLines on = line.IsDry ? dry : wet;
                for (int i = 1; i < line.Points.Length; i++)
                {
                    on.Add(line.Points[i - 1].x, line.Points[i - 1].y, line.Points[i].x, line.Points[i].y, line.Width, LeastRiver);
                }
            }

            return (wet.Cover, dry.Cover);
        }

        /// <summary>
        /// The road the map would start with (<see cref="MapCreation.QueueOutsideRoad"/>), or null when none leads out.
        /// It takes longer than the picture, so it is looked for after it.
        /// </summary>
        public OutsideRoadPlan FindRoad(CancellationToken cancel) => FindRoad(m_Source, m_Definition, cancel);

        /// <summary>The picture with <paramref name="road"/> on it, and a ring at its town end.</summary>
        public MapCreation.PreviewImage WithRoad(OutsideRoadPlan road)
        {
            int w = Image.Width, h = Image.Height;
            var pixels = (Color32[])Image.Pixels.Clone();
            double perPixel = m_Definition.Width / w;
            void Line(IReadOnlyList<(double X, double Z)> points, double least, GroundLook.Tone tone)
            {
                var line = new PictureLines(w, h, m_Definition.Width, m_Definition.Length);
                line.Add(points, 0.0, least);
                if (line.Cover == null) return;
                for (int c = 0; c < pixels.Length; c++) Lay(ref pixels[c], tone, line.Cover[c], 1f);
            }

            var ring = new List<(double X, double Z)>();
            for (int k = 0; k <= 24; k++)
            {
                double turn = k * Math.PI / 12.0, radius = 6.0 * perPixel;
                ring.Add((road.Points[0].X + radius * Math.Cos(turn), road.Points[0].Z + radius * Math.Sin(turn)));
            }

            Line(road.Points, LeastRoad + 2.0, MapPictureTones.RoadEdge);
            Line(ring, LeastRoad + 2.0, MapPictureTones.RoadEdge);
            Line(road.Points, LeastRoad, MapPictureTones.Road);
            Line(ring, LeastRoad, MapPictureTones.Road);
            return new MapCreation.PreviewImage { Width = w, Height = h, Pixels = pixels };
        }

        /// <summary>
        /// Rolls for a seed whose map has room for a town and a road out (<see cref="MapSurvey.Roll"/>), the other
        /// choices as they are; <paramref name="landforms"/> are the climate's.
        /// </summary>
        public static uint RollSeed(uint first, float width, float length, float cellSize, ProceduralSettings settings, LandformSet landforms, CancellationToken cancel)
        {
            MapDefinition d = MapDefinition.Create(width, length, cellSize);
            ProceduralHeightSource Source(uint seed)
            {
                cancel.ThrowIfCancellationRequested();
                ProceduralSettings s = settings;
                s.Seed = seed;
                return new ProceduralHeightSource(s, landforms);
            }

            return MapSurvey.Roll(first, 20, seed =>
            {
                ProceduralHeightSource source = Source(seed);
                (int w, int h) = Pixels(d, QuickSide);
                var above = new float[w * h];
                for (int c = 0; c < above.Length; c++) above[c] = source.RoughHeightAt(d, At(d, w, h, c % w, c / w)) - d.SeaLevel;
                return MapSurvey.Of(above, w, h, d.Width, d.Length);
            }, seed =>
            {
                ProceduralHeightSource source = Source(seed);
                (int w, int h) = Pixels(d, WholeSide);
                Ground(source, d, w, h, cancel, out float[] above);
                MapSurvey survey = MapSurvey.Of(above, w, h, d.Width, d.Length);
                if (survey.Problems == MapProblem.None && Math.Max(d.Width, d.Length) <= RoadSide) survey.SetRoad(FindRoad(source, d, cancel) != null);
                return survey;
            });
        }

        static OutsideRoadPlan FindRoad(ProceduralHeightSource source, MapDefinition d, CancellationToken cancel)
        {
            Func<double, double, double> ground = MapCreation.GroundForRoad(source, d);
            return OutsideRoadPlan.Find(d.Width, d.Length, (x, z) =>
            {
                cancel.ThrowIfCancellationRequested();
                return ground(x, z);
            });
        }

        static (int w, int h) Pixels(in MapDefinition d, int maxSide)
        {
            float aspect = d.Width / d.Length;
            return aspect >= 1f ? (maxSide, Mathf.Max(8, Mathf.RoundToInt(maxSide / aspect))) : (Mathf.Max(8, Mathf.RoundToInt(maxSide * aspect)), maxSide);
        }

        static float2 At(in MapDefinition d, int w, int h, float i, float j) =>
            d.Min + new float2((i + 0.5f) / w * d.Width, (j + 0.5f) / h * d.Length);

        // The ground of each pixel as drawn (a river or lake a little under the sea, so it takes the sea's colour), and as
        // the survey reads it: above the sea, -1 under any water.
        static float[] Ground(ProceduralHeightSource source, MapDefinition d, int w, int h, CancellationToken cancel, out float[] aboveSea)
        {
            source.RiverLines(d); // worked out once, before the rows share it
            var heights = new float[w * h];
            var above = new float[w * h];
            For(h, j =>
            {
                cancel.ThrowIfCancellationRequested();
                for (int i = 0; i < w; i++)
                {
                    int c = j * w + i;
                    heights[c] = source.GroundAt(d, At(d, w, h, i, j), out float surface);
                    above[c] = heights[c] - d.SeaLevel;
                    if (float.IsNaN(surface)) continue;
                    above[c] = -1f;
                    if (surface > d.SeaLevel) heights[c] = d.SeaLevel - 2f;
                }
            }, cancel);
            aboveSea = above;
            return heights;
        }

        // Rows on every core; a row that gives up ends the work as cancelled, not as failed.
        static void For(int rows, Action<int> row, CancellationToken cancel)
        {
            try
            {
                Parallel.For(0, rows, row);
            }
            catch (AggregateException) when (cancel.IsCancellationRequested)
            {
                cancel.ThrowIfCancellationRequested();
            }
        }

        // Lays a tone over a pixel: its own strength and share, lit as the ground is.
        static void Lay(ref Color32 below, in GroundLook.Tone tone, float share, float light)
        {
            float t = tone.A / 255f * share;
            if (t <= 0f) return;
            byte Mix(byte from, byte to) => (byte)(from + (to * light - from) * t + 0.5f);
            below.r = Mix(below.r, tone.R);
            below.g = Mix(below.g, tone.G);
            below.b = Mix(below.b, tone.B);
        }
    }
}
