using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Surfaces;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The paving and paint tools (issues #701 and #702; docs/SURFACES.md), a tab of the landscape
    /// dock: plazas, painted areas, strips, ground stamps and an eraser, each a <see cref="PathToolSpec"/>
    /// on the one <see cref="PathTool"/>, and the freehand path (<see cref="FreePathTool"/>). Rows of
    /// pictures under them pick the paving, the stamp, its size and turn, the strip's width and the
    /// path drawn; each row shows with the tools it is for.
    /// </summary>
    public static class SurfacesHud
    {
        public const string Group = "Surfaces";

        const string PlazaId = "surface.plaza", AreaId = "surface.area", StripId = "surface.strip", StampId = "surface.stamp", EraseId = "surface.erase",
            PathId = "road.freepath";

        static readonly float[] s_Widths = { 0.2f, 0.5f, 1f, 1.5f, 2f, 3f, 4f, 6f, 8f, 12f, 16f, SurfaceRules.MaxStripWidth };
        static readonly float[] s_Scales = { SurfaceRules.MinScale, 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, SurfaceRules.MaxScale };

        static string s_Paving = SurfaceMaterials.Pavers, s_Paint = SurfaceMaterials.Gravel, s_Stamp = SurfaceStamps.Manhole;
        static float s_Width = 2f, s_Scale = 1f, s_Turn;

        /// <summary>What the eraser is over.</summary>
        static SurfaceItem s_Over;

        static bool Editor => Core.GameSession.IsScenarioEditor;

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static float2[] Flat(IReadOnlyList<float3> points) => points.Select(p => p.xz).ToArray();

        /// <summary>The marks on a closed shape's corners, metres; a click within one and a half of the first closes it (<see cref="PathTool"/>).</summary>
        const float CornerRadius = 0.6f;

        static float2[] Corners(IReadOnlyList<float3> points) => SurfaceGeometry.Corners(Flat(points), CornerRadius * 1.5f).ToArray();

        /// <summary>The next step up or down from a value on a scale of sizes.</summary>
        static float Step(float[] steps, float now, int by)
        {
            int at = 0;
            for (int i = 1; i < steps.Length; i++)
            {
                if (math.abs(steps[i] - now) < math.abs(steps[at] - now)) at = i;
            }

            return steps[math.clamp(at + by, 0, steps.Length - 1)];
        }

        public static void Register(PathTool tool, FreePathTool path)
        {
            if (tool == null) return;
            // TRANSLATORS: The group of the paving and paint tools (#701, #702). Short text: keep the translation short too
            HudRegistry.Register(new HudMenu { Group = Group, Name = "Plazas, paths and paint", Icon = IconKind.Paint });

            void Add(PathToolSpec spec, int order, [Localised] string name, IconKind icon, string lucide) => HudRegistry.Register(new HudTool
            {
                Id = spec.Id, Group = Group, Order = order, Name = name, Icon = icon, LucideIcon = lucide,
                IsActive = () => tool.Is(spec.Id),
                Toggle = () =>
                {
                    if (tool.Is(spec.Id)) tool.Leave();
                    else tool.Select(spec);
                },
                Hint = () => tool.Hint(),
            });

            PathToolSpec strip = Strip();
            Add(Polygon(PlazaId, SurfaceKind.Plaza), 28, "Plaza: a paved square people walk across", IconKind.DrawArea, "landmark");
            if (path != null)
            {
                HudRegistry.Register(new HudTool
                {
                    Id = PathId, Group = Group, Order = 28, Name = "Path drawn freehand", Icon = IconKind.CurvedRoad, LucideIcon = "footprints",
                    IsActive = () => path != null && path.Active,
                    Toggle = () => path.SetActive(!path.Active),
                    Hint = () => path.Hint(),
                    Price = () => Hud.RoadPrice(FreePathTool.Section),
                });
            }

            Add(Polygon(AreaId, SurfaceKind.Area), 28, "Paint an area of ground", IconKind.Paint, "square-dashed");
            Add(strip, 28, "Paint a strip along a line", IconKind.Paint, "spline");
            Add(Stamp(), 28, "Ground stamps: covers, cracks, stains, leaves", IconKind.Paint, "circle-dot");
            Add(Erase(), 28, "Remove a plaza, painted ground or a stamp", IconKind.Remove, "eraser");

            int order = 200;
            foreach (SurfaceMaterial m in SurfaceMaterials.All)
            {
                if (!m.Offered) continue; // road paints are the marking tool's
                string key = m.Key;
                if (m.PavesPlazas) Pick("surface.plaza.paving." + key, "paving", order, m.Name, m.Icon, () => tool.Is(PlazaId), () => s_Paving == key, () => s_Paving = key);
                Pick("surface.paint." + key, "paint", order + 100, m.Name, m.Icon, () => tool.Is(AreaId) || tool.Is(StripId), () => s_Paint == key, () => s_Paint = key);
                order++;
            }

            order = 400;
            foreach (SurfaceStamp s in SurfaceStamps.All)
            {
                if (!s.Offered) continue;
                string key = s.Key;
                Pick("surface.stamp." + key, "stamps", order++, s.Name, s.Icon, () => tool.Is(StampId), () => s_Stamp == key, () => s_Stamp = key, () => HudPrice.Each(SurfaceStamps.Of(key)?.CostCents ?? 0));
            }

            void SetWidth(int by)
            {
                s_Width = Step(s_Widths, s_Width, by);
                strip.HalfWidth = s_Width * 0.5f;
            }

            Func<bool> striping = () => tool.Is(StripId), stamping = () => tool.Is(StampId);
            // TRANSLATORS: Button that makes the painted strip narrower; the brackets hold its key, [
            SizeButton("surface.strip.narrower", "width", 500, "Narrower strip ([)", "minus", striping, () => SetWidth(-1));
            SizeButton("surface.strip.width", "width", 501, "Width of the strip", "ruler", striping, null, () => DisplayUnits.StripWidth(s_Width));
            // TRANSLATORS: Button that makes the painted strip wider; the brackets hold its key, ]
            SizeButton("surface.strip.wider", "width", 502, "Wider strip (])", "plus", striping, () => SetWidth(1));
            // TRANSLATORS: Button that makes the ground stamp (a manhole cover, a crack, leaves) smaller; the brackets hold its key, [
            SizeButton("surface.stamp.smaller", "stamp-size", 510, "Smaller stamp ([)", "minus", stamping, () => s_Scale = Step(s_Scales, s_Scale, -1));
            SizeButton("surface.stamp.size", "stamp-size", 511, "Size of the stamp", "ruler", stamping, null, () => DisplayUnits.Number(s_Scale * 100.0) + "%");
            // TRANSLATORS: Button that makes the ground stamp larger; the brackets hold its key, ]
            SizeButton("surface.stamp.larger", "stamp-size", 512, "Larger stamp (])", "plus", stamping, () => s_Scale = Step(s_Scales, s_Scale, 1));
            SizeButton("surface.stamp.turn", "stamp-size", 513, "Turn 15° (R; Shift+R turns 1°)", "rotate-ccw", stamping, () => Turn(15f), () => DisplayUnits.Angle(s_Turn));

            RegisterPaths(path);
            if (path == null) return;
            HudRegistry.Register(new HudMenuOption
            {
                Id = "road.freepath.over", Group = Group, Row = "freepath-bridge", Order = 700, LucideIcon = "arrow-up-from-line",
                Name = "The path passes over every road and railway it crosses (lit), or only over water and what it cannot cross on the level",
                Shown = () => path.Active, IsSelected = () => FreePathTool.Over, Select = () => FreePathTool.Over = !FreePathTool.Over,
            });
            var menu = new Hud.BridgeMenu();
            PathToolsHud.BridgeOptions(Group, "road.freepath.", "freepath-bridge", 701, () => path.Active,
                () => menu.Fresh(BridgeTraffic.Of(FreePathTool.Section), FreePathTool.Section.HalfWidth * 2f, path.Gap, path.GapStraight), () => FreePathTool.Bridges, ask => FreePathTool.Bridges = ask);
        }

        /// <summary>The row of paths the freehand tool draws, one of each preset of the footway class; again when a player saves one of their own.</summary>
        public static void RegisterPaths(FreePathTool path)
        {
            if (path == null) return;
            int order = 600;
            foreach (string id in RoadPresets.Ids)
            {
                CrossSection preset = RoadPresets.Get(id);
                if (!BuildFreePathCommand.Takes(preset)) continue;
                string presetId = id;
                Pick("road.freepath.preset." + presetId, "freepath", order++, preset.Name ?? presetId, Hud.RoadPresetIcon(preset), () => path.Active,
                    () => FreePathTool.PresetId == presetId, () => path.Pick(presetId), () => Hud.RoadPrice(preset));
            }
        }

        static void Pick(string id, string row, int order, [Localised] string name, string icon, Func<bool> shown, Func<bool> selected, Action select, Func<HudPrice> price = null) =>
            HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = Group, Row = row, Order = order, Name = name, LucideIcon = icon, Shown = shown, IsSelected = selected, Select = select, Price = price,
            });

        static void SizeButton(string id, string row, int order, [Localised] string name, string icon, Func<bool> shown, Action select, Func<string> value = null) =>
            HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = Group, Row = row, Order = order, Name = name, LucideIcon = icon, Shown = shown, Select = select, Value = value,
            });

        static void Turn(float degrees) => s_Turn = (s_Turn + degrees) % 360f;

        static PaintSurfaceCommand Command(SurfaceKind kind, float2[] points) => kind switch
        {
            SurfaceKind.Plaza => new PaintSurfaceCommand(kind, s_Paving, points),
            SurfaceKind.Strip => new PaintSurfaceCommand(kind, s_Paint, points, s_Width),
            SurfaceKind.Stamp => new PaintSurfaceCommand(kind, s_Stamp, points, 0f, s_Turn, s_Scale),
            _ => new PaintSurfaceCommand(kind, s_Paint, points),
        };

        /// <summary>Why it cannot be laid, or its size and price.</summary>
        static (string reason, string quote) Check(EntityManager em, SurfaceKind kind, float2[] points)
        {
            string reason = Command(kind, points).Refusal(em, out long cents);
            if (reason != null) return (reason, null);
            string price = Editor || cents <= 0 ? null : Money(cents);
            string size = kind switch
            {
                SurfaceKind.Stamp => null,
                SurfaceKind.Strip => DisplayUnits.Length(SurfaceGeometry.Length(points)),
                _ => DisplayUnits.SurveyArea(SurfaceGeometry.Area(points)),
            };
            return (null, size == null ? price : price == null ? size : size + "\n" + price);
        }

        static string Result(ISimCommand command) => command is PaintSurfaceCommand paint && paint.Reason != null ? Translations.T(paint.Reason)
            : command is PaintSurfaceCommand laid && laid.Laid?.Length > 0 ? string.Empty : null;

        static PathToolSpec Polygon(string id, SurfaceKind kind) => new PathToolSpec
        {
            Id = id, MinPoints = 3, MaxPoints = SurfaceKinds.Of(kind).MaxPoints, Precise = true, Closes = true, HalfWidth = 0.15f, PointRadius = CornerRadius, OverlayHalfWidth = 0.15f,
            // TRANSLATORS: Hint of the plaza and painted area tools (#701, #702)
            Instructions = Translations.Mark("Click the corners; Enter or a click on the first corner builds it."),
            Check = (em, points, _) => Check(em, kind, Corners(points)),
            Make = (points, _) => Command(kind, Corners(points)),
            Result = Result,
            Overlay = (em, points) => points.Count < 3 ? null : new[] { (points[points.Count - 1].xz, points[0].xz) }, // the side that closes it
        };

        static PathToolSpec Strip() => new PathToolSpec
        {
            Id = StripId, MinPoints = 2, MaxPoints = SurfaceKinds.Of(SurfaceKind.Strip).MaxPoints, Precise = true, HalfWidth = s_Width * 0.5f, PointRadius = 0.3f,
            // TRANSLATORS: Hint of the painted strip tool (#702). [ and ] are keys
            Instructions = Translations.Mark("Click along the line; Enter builds it. [ and ] change the width."),
            Check = (em, points, _) => Check(em, SurfaceKind.Strip, Flat(points)),
            Make = (points, _) => Command(SurfaceKind.Strip, Flat(points)),
            Result = Result,
            ResizeRing = by => HudRegistry.Options.FirstOrDefault(o => o.Id == (by < 0 ? "surface.strip.narrower" : "surface.strip.wider"))?.Select(),
        };

        static PathToolSpec Stamp() => new PathToolSpec
        {
            Id = StampId, MinPoints = 1, MaxPoints = 1, Precise = true, HalfWidth = 0.05f, PointRadius = 0.15f, OverlayHalfWidth = 0.05f,
            // TRANSLATORS: Hint of the ground stamp tool (#702). R, [ and ] are keys
            Instructions = Translations.Mark("Click where it goes. R turns it, [ and ] change its size."),
            Check = (em, points, _) => Check(em, SurfaceKind.Stamp, Flat(points)),
            Make = (points, _) => Command(SurfaceKind.Stamp, Flat(points)),
            Result = Result,
            ResizeRing = by => s_Scale = Step(s_Scales, s_Scale, by),
            Turn = Turn,
            Overlay = (em, points) => points.Count == 0 ? null : Outline(StampCorners(points[0].xz)),
        };

        static PathToolSpec Erase() => new PathToolSpec
        {
            Id = EraseId, Precise = true, HalfWidth = 0.1f, PointRadius = 0.2f, OverlayHalfWidth = 0.15f,
            // TRANSLATORS: Hint of the tool that removes plazas, painted ground and stamps (#702)
            Instructions = Translations.Mark("Click a plaza, painted ground or a stamp to remove it."),
            Pick = (em, p) =>
            {
                s_Over = SurfaceLayerState.Find(em)?.Pick(p.xz);
                if (s_Over == null) return (null, null);
                // TRANSLATORS: Shown by the cursor of the eraser: {0} is what is under it, such as "Plaza" or "Manhole cover"
                return (Translations.T("Remove: {0}", Translations.T(NameOf(s_Over))), new RemoveSurfaceCommand(s_Over.Id));
            },
            Result = c => c is RemoveSurfaceCommand r && r.Removed ? string.Empty : null,
            Overlay = (em, points) => s_Over == null ? null
                : Core.Roads.Paint.RoadPaint.Is(s_Over.Kind) ? RoadPaintHud.OutlineOf(s_Over) // #1406
                : s_Over.Kind == SurfaceKind.Strip ? Line(s_Over.World)
                : s_Over.Kind == SurfaceKind.Stamp ? Outline(Corners(s_Over.World[0], SurfaceKinds.StampSize(s_Over), s_Over.WorldYaw))
                : Outline(s_Over.World),
        };

        /// <summary>What an item is made of, marked for translation.</summary>
        static string NameOf(SurfaceItem item) => Core.Roads.Paint.RoadPaint.Is(item.Kind) ? Core.Roads.Paint.RoadPaint.NameOf(item)
            // TRANSLATORS: A paved square people walk across, as a kind of thing on the map
            : item.Kind == SurfaceKind.Plaza ? Translations.Mark("Plaza")
            : item.Kind == SurfaceKind.Stamp ? SurfaceStamps.Of(item.Material)?.Name ?? item.Material
            : SurfaceMaterials.Of(item.Material)?.Name ?? item.Material;

        static float2[] StampCorners(float2 at) => Corners(at, (SurfaceStamps.Of(s_Stamp)?.Size ?? new float2(1f, 1f)) * s_Scale, s_Turn);

        static float2[] Corners(float2 at, float2 size, float yaw)
        {
            float turn = math.radians(yaw);
            float2 up = new float2(math.sin(turn), math.cos(turn)) * (size.y * 0.5f), right = new float2(math.cos(turn), -math.sin(turn)) * (size.x * 0.5f);
            return new[] { at - right - up, at + right - up, at + right + up, at - right + up };
        }

        static List<(float2 a, float2 b)> Line(float2[] points)
        {
            var sides = new List<(float2 a, float2 b)>();
            for (int i = 1; i < points.Length; i++) sides.Add((points[i - 1], points[i]));
            return sides;
        }

        static List<(float2 a, float2 b)> Outline(float2[] ring)
        {
            List<(float2 a, float2 b)> sides = Line(ring);
            sides.Add((ring[ring.Length - 1], ring[0]));
            return sides;
        }
    }
}
