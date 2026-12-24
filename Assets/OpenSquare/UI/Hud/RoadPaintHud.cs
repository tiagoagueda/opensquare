using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Surfaces;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The road marking tools (issue #1406), a tab of the roads dock: hatched islands, box junctions, stretches kept
    /// clear, the colour of a lane, words and pictures, an eraser, and a picker that opens the card where the lines the
    /// rules paint are set. Each is a <see cref="PathToolSpec"/> on the one <see cref="PathTool"/>. What is offered and
    /// in which paint follows the region's marking style.
    /// </summary>
    public static class RoadPaintHud
    {
        public const string Group = "Road markings";

        const string HatchId = "paint.hatching", BoxId = "paint.box", ClearId = "paint.clear", TintId = "paint.lane", TextId = "paint.text", SymbolId = "paint.symbol",
            PickId = "paint.pick", EraseId = "paint.erase";

        static readonly float[] s_Scales = { RoadPaint.MinScale, 0.75f, 1f, 1.25f, 1.5f, RoadPaint.MaxScale };

        static string s_Tint = RoadPaints.Red, s_Symbol = "arrow", s_Word;
        static float s_Scale = 1f, s_Turn;

        static SurfaceItem s_Over;
        static float2[] s_Shape;

        /// <summary>Stands for "a click opens something" where the path tool wants a command; it is never sent.</summary>
        static readonly RemoveSurfaceCommand s_Opens = new RemoveSurfaceCommand(0);

        static RoadPaintSiting.LanePlace s_Lane;
        static Entity s_Node;

        static RoadMarkingStyle Style => RoadMarkingStyles.Active;

        static string Paint(MarkingColour colour) => colour == MarkingColour.Yellow ? RoadPaints.Yellow : RoadPaints.White;

        /// <summary>The word painted: the one chosen, else the region's first.</summary>
        static string Word => s_Word ?? (Style.Words.Length > 0 ? Style.Words[0] : "STOP");

        static float2[] Flat(IReadOnlyList<float3> points) => points.Select(p => p.xz).ToArray();

        /// <summary>The box a junction gets, as the tool and the junction's card paint it; null where it has none.</summary>
        internal static PaintSurfaceCommand BoxCommand(EntityManager em, Entity node)
        {
            float2[] outline = RoadPaintSiting.BoxOutline(em, node);
            return outline == null ? null : new PaintSurfaceCommand(SurfaceKind.BoxJunction, Paint(Style.BoxColour), outline);
        }

        public static void Register(PathTool tool)
        {
            if (tool == null) return;
            // TRANSLATORS: The group of the road marking tools (#1406). Short text: keep the translation short too
            HudRegistry.Register(new HudMenu { Group = Group, Name = "Road markings", Icon = IconKind.Paint });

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

            Add(Picker(), 40, "Lines: click one to change it", IconKind.Paint, "pipette");
            Add(Box(), 41, "Box junction: nobody waits in it", IconKind.Paint, "grid-3x3");
            Add(KeepClear(), 42, "Keep a stretch of lane clear", IconKind.Paint, "square-dashed");
            Add(Hatching(), 43, "Hatched island: vehicles keep off it", IconKind.DrawArea, "traffic-cone");
            Add(Tint(), 44, "Colour of a bus, tram or cycle lane", IconKind.Paint, "paintbrush");
            Add(Text(), 45, "Words on the road", IconKind.Paint, "pen-line");
            Add(Symbol(), 46, "Pictures on the road", IconKind.Paint, "bike");
            Add(Erase(), 47, "Remove a road marking", IconKind.Remove, "eraser");

            int order = 200;
            foreach (string paint in RoadPaints.Lanes)
            {
                string key = paint;
                SurfaceMaterial material = SurfaceMaterials.Of(key);
                PaintOption("paint.lane." + key, "paint-colour", order++, material.Name, key == RoadPaints.None ? "circle-off" : material.Icon, () => tool.Is(TintId), () => s_Tint == key,
                    () => s_Tint = key, null, key == RoadPaints.None ? null : material.Name);
            }

            // The region's words: as many places as the longest list offers, each reading the style in force.
            for (int i = 0; i < 6; i++)
            {
                int at = i;
                string There() => at < Style.Words.Length ? Style.Words[at] : null;
                PaintOption("paint.text.word" + at, "paint-words", 220 + at, "Word to paint", "pen-line", () => tool.Is(TextId) && There() != null, () => Word == There(), () => s_Word = There(), There);
            }

            PaintOption("paint.text.other", "paint-words", 230, "Type another word", "ellipsis-vertical", () => tool.Is(TextId), () => !Style.Words.Contains(Word), TypeWord,
                () => Style.Words.Contains(Word) ? null : Word);

            order = 240;
            foreach (RoadSymbol symbol in RoadSymbols.All)
            {
                string key = symbol.Key;
                PaintOption("paint.symbol." + key, "paint-pictures", order++, symbol.Name, symbol.Icon, () => tool.Is(SymbolId), () => s_Symbol == key, () => s_Symbol = key);
            }

            Func<bool> marking = () => tool.Is(TextId) || tool.Is(SymbolId);
            // TRANSLATORS: A button that makes a word or picture painted on a road smaller (#1406); the key is in brackets. Short text: keep the translation short too
            PaintOption("paint.smaller", "paint-size", 260, "Smaller ([)", "minus", marking, null, () => Resize(-1));
            PaintOption("paint.size", "paint-size", 261, "Size of the marking", "ruler", marking, null, null, () => DisplayUnits.Number(s_Scale * 100.0) + "%");
            // TRANSLATORS: A button that makes a word or picture painted on a road larger (#1406); the key is in brackets. Short text: keep the translation short too
            PaintOption("paint.larger", "paint-size", 262, "Larger (])", "plus", marking, null, () => Resize(1));
            PaintOption("paint.turn", "paint-size", 263, "Turn 15° (R; Shift+R turns 1°)", "rotate-ccw", marking, null, () => Turn(15f), () => DisplayUnits.Angle(s_Turn));
        }

        static void PaintOption(string id, string row, int order, [Localised] string name, string icon, Func<bool> shown, Func<bool> selected, Action select, Func<string> value = null,
            string label = null) =>
            HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = Group, Row = row, Order = order, Name = name, LucideIcon = icon, Shown = shown, IsSelected = selected, Select = select, Value = value,
                Label = label == null ? null : () => Translations.T(label), // the paints share a picture
            });

        static void Resize(int by)
        {
            int at = 0;
            for (int i = 1; i < s_Scales.Length; i++)
            {
                if (math.abs(s_Scales[i] - s_Scale) < math.abs(s_Scales[at] - s_Scale)) at = i;
            }

            s_Scale = s_Scales[math.clamp(at + by, 0, s_Scales.Length - 1)];
        }

        static void Turn(float degrees) => s_Turn = (s_Turn + degrees) % 360f;

        /// <summary>Why a marking cannot be painted, or its price.</summary>
        static (string reason, string quote) Check(EntityManager em, PaintSurfaceCommand command)
        {
            if (command == null) return (Translations.Mark("Road markings go on a road."), null);
            string reason = command.Refusal(em, out long cents);
            return (reason, reason != null || cents <= 0 ? null : DisplayUnits.Money(cents / 100.0));
        }

        /// <summary>What a click does, or why it can do nothing, and the command.</summary>
        static (string what, ISimCommand command) Offer(EntityManager em, string what, PaintSurfaceCommand command)
        {
            (string reason, string quote) = Check(em, command);
            if (reason != null) return (Translations.T(reason), null);
            return (quote == null ? what : what + "\n" + quote, command);
        }

        static string Result(ISimCommand command) => command switch
        {
            PaintSurfaceCommand paint => paint.Reason != null ? Translations.T(paint.Reason) : paint.Laid?.Length > 0 ? string.Empty : null,
            RemoveSurfaceCommand gone => gone.Removed ? string.Empty : null,
            _ => null,
        };

        static IReadOnlyList<(float2 a, float2 b)> Sides(float2[] points, bool closed)
        {
            if (points == null || points.Length < 2) return null;
            var sides = new List<(float2 a, float2 b)>();
            for (int i = 1; i < points.Length; i++) sides.Add((points[i - 1], points[i]));
            if (closed) sides.Add((points[points.Length - 1], points[0]));
            return sides;
        }

        const float CornerRadius = 0.6f;

        static float2[] Corners(IReadOnlyList<float3> points) => SurfaceGeometry.Corners(Flat(points), CornerRadius * 1.5f).ToArray();

        static PathToolSpec Hatching() => new PathToolSpec
        {
            Id = HatchId, MinPoints = 3, MaxPoints = SurfaceRules.MaxPoints, Precise = true, Closes = true, HalfWidth = 0.15f, PointRadius = CornerRadius, OverlayHalfWidth = 0.15f,
            // TRANSLATORS: Hint of the hatched island tool (#1406). Enter is a key
            Instructions = Translations.Mark("Click the corners; Enter or a click on the first corner paints it. Over a junction it closes the turns that cross it."),
            Check = (em, points, _) => Check(em, new PaintSurfaceCommand(SurfaceKind.Hatching, Paint(Style.HatchColour), Corners(points))),
            Make = (points, _) => new PaintSurfaceCommand(SurfaceKind.Hatching, Paint(Style.HatchColour), Corners(points)),
            Result = Result,
            Overlay = (em, points) => points.Count < 3 ? null : new[] { (points[points.Count - 1].xz, points[0].xz) },
        };

        static PathToolSpec Box() => new PathToolSpec
        {
            Id = BoxId, Precise = true, HalfWidth = 0.1f, PointRadius = 0.3f, OverlayHalfWidth = 0.2f,
            // TRANSLATORS: Hint of the box junction tool (#1406)
            Instructions = Translations.Mark("Click a junction to paint its box, and again to remove it."),
            Pick = (em, p) =>
            {
                s_Shape = null;
                Entity node = RoadPaintSiting.JunctionAt(em, p.xz);
                if (node == Entity.Null) return (null, null);
                SurfaceItem there = RoadPaintSiting.BoxAt(em, Core.Saving.PersistentIds.Of(em, node));
                if (there != null)
                {
                    s_Shape = there.World;
                    return (Translations.T("Remove: {0}", Translations.T(RoadPaint.NameOf(there))), new RemoveSurfaceCommand(there.Id));
                }

                PaintSurfaceCommand box = BoxCommand(em, node);
                if (box == null) return (Translations.T("A box goes where three roads or more meet."), null);
                s_Shape = box.Points;
                return Offer(em, Translations.T("Box junction"), box);
            },
            Result = Result,
            Overlay = (em, _) => Sides(s_Shape, true),
        };

        /// <summary>The clicks on the middle of the lane they are on: one item along it, as wide as the lane.</summary>
        static PaintSurfaceCommand Clear(EntityManager em, IReadOnlyList<float3> points)
        {
            float2[] line = Flat(points);
            float width = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                if (!RoadPaintSiting.LaneAt(em, line[i], out RoadPaintSiting.LanePlace lane)) continue;
                line[i] = lane.At;
                if (width == 0f) width = lane.Width;
            }

            return width == 0f ? null : new PaintSurfaceCommand(SurfaceKind.KeepClear, Paint(Style.BoxColour), line, width);
        }

        static PathToolSpec KeepClear() => new PathToolSpec
        {
            Id = ClearId, MinPoints = 2, MaxPoints = 2, Precise = true, HalfWidth = 1.4f, PointRadius = 0.3f,
            // TRANSLATORS: Hint of the tool that keeps a stretch of a lane clear (#1406)
            Instructions = Translations.Mark("Click where the stretch starts on the lane, then where it ends. Vehicles wait before it."),
            Check = (em, points, _) => Check(em, Clear(em, points)),
            Make = (points, _) => World.DefaultGameObjectInjectionWorld is World world && world.IsCreated ? Clear(world.EntityManager, points) : null,
            Result = Result,
        };

        static PathToolSpec Tint() => new PathToolSpec
        {
            Id = TintId, Precise = true, HalfWidth = 0.1f, PointRadius = 0.3f, OverlayHalfWidth = 0.4f,
            // TRANSLATORS: Hint of the lane colour tool (#1406)
            Instructions = Translations.Mark("Click a bus, tram or cycle lane to colour it, and again to undo that. Any other lane opens the lane editor."),
            Pick = (em, p) =>
            {
                s_Shape = null;
                if (!RoadPaintSiting.LaneAt(em, p.xz, out s_Lane)) return (null, null);
                float2[] line = RoadPaintSiting.LineOf(em, s_Lane);
                s_Shape = line;
                if (!RoadPaint.TakesTint(s_Lane.Section.Lanes[s_Lane.Strip].Type)) return (Translations.T("Open this lane in the lane editor"), s_Opens);
                SurfaceItem there = RoadPaintSiting.TintAt(em, s_Lane);
                if (there != null && there.Material == s_Tint) return (Translations.T("Remove: {0}", Translations.T(RoadPaint.NameOf(there))), new RemoveSurfaceCommand(there.Id));
                return Offer(em, Translations.T(SurfaceMaterials.Of(s_Tint).Name), new PaintSurfaceCommand(SurfaceKind.LaneTint, s_Tint, line, s_Lane.Width));
            },
            PickedHere = command =>
            {
                if (command == s_Opens) LaneEditorHud.OpenStrip(s_Lane.Segment, s_Lane.Strip);
                else SentCommands.Send(command);
            },
            Result = Result,
            Overlay = (em, _) => Sides(s_Shape, false),
        };

        /// <summary>A word or picture where the player points: in the middle of the lane there and facing its traffic, turned as asked.</summary>
        static PaintSurfaceCommand Mark(EntityManager em, float2 at, SurfaceKind kind)
        {
            float width = 0f, yaw = s_Turn;
            if (RoadPaintSiting.LaneAt(em, at, out RoadPaintSiting.LanePlace lane))
            {
                at = lane.At;
                width = lane.Width;
                yaw += lane.Yaw;
            }

            return new PaintSurfaceCommand(kind, Paint(Style.LaneColour), new[] { at }, kind == SurfaceKind.RoadText ? Word : s_Symbol, width, yaw, s_Scale);
        }

        static PathToolSpec Marking(string id, SurfaceKind kind, string instructions) => new PathToolSpec
        {
            Id = id, MinPoints = 1, MaxPoints = 1, Precise = true, HalfWidth = 0.05f, PointRadius = 0.15f, OverlayHalfWidth = 0.06f,
            Instructions = instructions,
            Check = (em, points, _) => Check(em, Mark(em, points[0].xz, kind)),
            Make = (points, _) => World.DefaultGameObjectInjectionWorld is World world && world.IsCreated ? Mark(world.EntityManager, points[0].xz, kind) : null,
            Result = Result,
            ResizeRing = Resize,
            Turn = Turn,
            Overlay = (em, points) =>
            {
                if (points.Count == 0) return null;
                PaintSurfaceCommand mark = Mark(em, points[0].xz, kind);
                return Shapes(mark.Points[0], mark.Yaw, kind, mark.Text, mark.Width, mark.Scale);
            },
        };

        static PathToolSpec Text() => Marking(TextId, SurfaceKind.RoadText,
            // TRANSLATORS: Hint of the tool that paints words on the road (#1406). R, [ and ] are keys
            Translations.Mark("Click the lane it goes on. R turns it, [ and ] change its size."));

        static PathToolSpec Symbol() => Marking(SymbolId, SurfaceKind.RoadSymbol, Translations.Mark("Click the lane it goes on. R turns it, [ and ] change its size."));

        /// <summary>The outlines of a word or picture before it is painted.</summary>
        static IReadOnlyList<(float2 a, float2 b)> Shapes(float2 at, float yaw, SurfaceKind kind, string text, float width, float scale)
        {
            var shapes = new List<ShapePoint[]>();
            if (kind == SurfaceKind.RoadText) RoadLettering.Text(text, width > 0f ? width : 3.25f, scale, shapes);
            else RoadSymbols.Shapes(text, scale, shapes);
            float turn = math.radians(yaw);
            float2 forward = new float2(math.sin(turn), math.cos(turn)), right = new float2(forward.y, -forward.x);
            var sides = new List<(float2 a, float2 b)>();
            foreach (ShapePoint[] shape in shapes)
            {
                for (int i = 0; i < shape.Length; i++)
                {
                    ShapePoint a = shape[i], b = shape[(i + 1) % shape.Length];
                    sides.Add((at + right * a.X + forward * a.Y, at + right * b.X + forward * b.Y));
                }
            }

            return sides;
        }

        /// <summary>The lines the rules paint are set on cards: a click opens the junction's, or the road's lanes at the lane clicked.</summary>
        static PathToolSpec Picker() => new PathToolSpec
        {
            Id = PickId, Precise = true, HalfWidth = 0.1f, PointRadius = 0.3f, OverlayHalfWidth = 0.3f,
            // TRANSLATORS: Hint of the tool that opens the settings of a painted line (#1406)
            Instructions = Translations.Mark("Click a line, an arrow or a crossing to open where it is set."),
            Pick = (em, p) =>
            {
                s_Shape = null;
                s_Node = Entity.Null;
                if (RoadPaintSiting.LaneAt(em, p.xz, out s_Lane))
                {
                    // Close to its end a road has its stop line, arrows and crossing: the junction's.
                    bool start = s_Lane.Along - s_Lane.From < JunctionReach, end = s_Lane.To - s_Lane.Along < JunctionReach;
                    if (start || end)
                    {
                        Core.Roads.RoadSegment road = em.GetComponentData<Core.Roads.RoadSegment>(s_Lane.Segment);
                        Entity node = start && (!end || s_Lane.Along - s_Lane.From < s_Lane.To - s_Lane.Along) ? road.Start : road.End;
                        if (Joins(em, node)) s_Node = node;
                    }

                    if (s_Node == Entity.Null)
                    {
                        s_Shape = RoadPaintSiting.LineOf(em, s_Lane);
                        return (Translations.T("Open the lines of this lane"), s_Opens);
                    }
                }
                else
                {
                    s_Node = RoadPaintSiting.JunctionAt(em, p.xz);
                }

                return s_Node == Entity.Null ? (null, null) : (Translations.T("Open the signs and lines of this junction"), s_Opens);
            },
            PickedHere = _ =>
            {
                if (s_Node != Entity.Null) NetworkPieceCard.Open(JunctionInspector.Instance, new InspectTarget(s_Node), JunctionHud.RulesPage);
                else LaneEditorHud.OpenStrip(s_Lane.Segment, s_Lane.Strip);
            },
            Overlay = (em, _) => s_Node != Entity.Null ? Sides(RoadPaintSiting.BoxOutline(em, s_Node), true) : Sides(s_Shape, false),
        };

        /// <summary>How far from a junction a road's markings are the junction's: stop line, crossing, metres.</summary>
        const float JunctionReach = 8f;

        static bool Joins(EntityManager em, Entity node) => em.Exists(node) && em.HasBuffer<Core.Roads.NodeSegment>(node) && em.GetBuffer<Core.Roads.NodeSegment>(node, isReadOnly: true).Length >= 2;

        static PathToolSpec Erase() => new PathToolSpec
        {
            Id = EraseId, Precise = true, HalfWidth = 0.1f, PointRadius = 0.2f, OverlayHalfWidth = 0.15f,
            // TRANSLATORS: Hint of the tool that removes road markings (#1406)
            Instructions = Translations.Mark("Click a marking you painted to remove it."),
            Pick = (em, p) =>
            {
                s_Over = null;
                SurfaceLayer layer = SurfaceLayerState.Find(em);
                if (layer == null) return (null, null);
                var near = new List<SurfaceItem>();
                layer.InRect(new float4(p.x - 1f, p.z - 1f, p.x + 1f, p.z + 1f), near);
                foreach (SurfaceItem item in near)
                {
                    if (RoadPaint.Is(item.Kind) && SurfaceKinds.Of(item.Kind).Hit(item, p.xz, 0.3f) && (s_Over == null || item.Over(s_Over))) s_Over = item;
                }

                return s_Over == null ? (null, null) : (Translations.T("Remove: {0}", Translations.T(RoadPaint.NameOf(s_Over))), new RemoveSurfaceCommand(s_Over.Id));
            },
            Result = Result,
            Overlay = (em, _) => OutlineOf(s_Over),
        };

        /// <summary>The shape of a road marking, for the erasers.</summary>
        internal static IReadOnlyList<(float2 a, float2 b)> OutlineOf(SurfaceItem item) => item == null ? null
            : item.Kind == SurfaceKind.RoadText || item.Kind == SurfaceKind.RoadSymbol ? Shapes(item.World[0], item.WorldYaw, item.Kind, item.Text, item.Width, item.Scale)
            : Sides(item.World, !RoadPaint.AlongLane(item.Kind));

        static VisualElement s_Dialog;

        /// <summary>Asks for a word of the player's own.</summary>
        static void TypeWord()
        {
            if (s_Dialog != null && s_Dialog.panel != null) return;
            VisualElement backdrop = Ui.Box("os-modal-backdrop");
            VisualElement panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            // TRANSLATORS: Heading of the dialog that asks for a word to paint on the road (#1406)
            panel.Add(Ui.Text("Word to paint on the road", "os-h2"));
            var field = new TextField { value = Word, maxLength = RoadLettering.MaxLength };
            panel.Add(field);
            // Only Latin capitals, digits and a few signs can be painted so far.
            Label no = Ui.Text("Only the letters A to Z, digits and - / ! + . can be painted.", "os-note");
            no.style.display = DisplayStyle.None;
            panel.Add(no);

            void Close()
            {
                backdrop.RemoveFromHierarchy();
                s_Dialog = null;
            }

            void Choose()
            {
                if (!RoadLettering.CanPaint(field.value))
                {
                    no.style.display = DisplayStyle.Flex;
                    return;
                }

                s_Word = RoadLettering.Clean(field.value);
                Close();
            }

            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Choose();
                else if (e.keyCode == KeyCode.Escape) Close();
            }, TrickleDown.TrickleDown);
            Button cancel = Ui.Button("Cancel", Close, "os-quiet");
            Button choose = Ui.Button("Choose", Choose, "os-primary");
            cancel.name = "paint.word.cancel"; // for scripted runs (-osuiscript)
            choose.name = "paint.word.choose";
            panel.Add(Ui.Box("os-footer").With(cancel, choose));
            backdrop.Add(panel);
            HudLayout.ModalRoot().Add(backdrop);
            s_Dialog = backdrop;
            field.schedule.Execute(() => field.Focus());
        }
    }
}
