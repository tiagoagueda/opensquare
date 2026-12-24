using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>How a part's model is fitted to the part's size (#1390).</summary>
    public enum PartModelFit : byte
    {
        /// <summary>Stretched along and across to the part's length and width; its height kept.</summary>
        Footprint = 0,
        /// <summary>Stretched along, across and in height by the part's rise (stairs, escalators, ramps), so its slope is the rules'.</summary>
        Rise = 1,
        /// <summary>A lift: its shaft stretched to the rise plus the room over the top landing.</summary>
        Shaft = 2,
        /// <summary>One section repeated along the part (footbridges, underpasses, canopies, screen doors), each stretched a little so a whole number fit.</summary>
        Sections = 3,
    }

    /// <summary>A part's model as it is built: its catalog id, the size it is built for (along, across, rise) and how it is fitted.</summary>
    public readonly struct PartModel
    {
        public readonly string Id;
        /// <summary>The length (along +Z), width (across X) and rise or height the model is built for, m; a section's length for <see cref="PartModelFit.Sections"/>.</summary>
        public readonly float Length, Width, Rise;
        public readonly PartModelFit Fit;

        public PartModel(string id, float length, float width, float rise, PartModelFit fit)
        {
            Id = id;
            Length = length;
            Width = width;
            Rise = rise;
            Fit = fit;
        }

        public bool IsSet => !string.IsNullOrEmpty(Id);
    }

    /// <summary>One model drawn for a part: where in the part's own axes (across +X, up, along +Z), whether turned half round, and its stretch.</summary>
    public struct PartPiece
    {
        public string Id;
        public float Across, Up, Along;
        public bool Turn;
        public float ScaleX, ScaleY, ScaleZ;

        public override string ToString() => $"{Id} at ({Across:0.##}, {Up:0.##}, {Along:0.##}){(Turn ? " turned" : string.Empty)} x({ScaleX:0.###}, {ScaleY:0.###}, {ScaleZ:0.###})";
    }

    /// <summary>What the view knows of a placed part that changes how its model is drawn.</summary>
    public struct PartPose
    {
        public StationPartKind Kind;
        /// <summary>The part's footprint and rise (<c>StationPart.Length</c>, <c>Width</c>, <c>Rise</c>), m.</summary>
        public float Length, Width, Rise;
        /// <summary>A stair, escalator, ramp or lift that goes down from the platform (<see cref="StationPartModels.Descends"/>).</summary>
        public bool Descends;
        /// <summary>On a platform whose track is on the part's -X (<see cref="StationPartModels.EdgeTurn"/>): the model, built with the edge at +X, turns half round.</summary>
        public bool EdgeTurn;
        /// <summary>On an island platform (#1397): it has a track on both sides and no back.</summary>
        public bool Island;
        /// <summary>An end ramp at the platform's start: it runs out towards -Z.</summary>
        public bool AtStart;
        /// <summary>An end ramp's drop: the platform's height above the ground at its end, m.</summary>
        public float PlatformHeight;
        /// <summary>A footbridge's or an over-track concourse's drop from under its deck to the ground at its start (-Z) and end (+Z), m; 0 for none.</summary>
        public float DropAtStart, DropAtEnd;
        /// <summary>The trestles between them under a long deck: where along it and its drop there, m (<see cref="StationPartModels.MiddleSupports"/>); null for none.</summary>
        public IReadOnlyList<(float along, float drop)> Middle;
    }

    /// <summary>
    /// The models of the station parts (#1390), from the generator <c>Tools/assets/transit_station_parts.py</c> in
    /// <c>core.stations</c>: the size each is built for and how the view fits it to a placed part
    /// (<see cref="Pieces"/>). A model's origin is the part's floor in the middle of its footprint, its length along +Z,
    /// on a platform its edge at +X; an end ramp's top is its -Z end, which the view puts at the platform's end (the
    /// part's position). Unity-free; drawn by <c>StationPartsView</c>,
    /// which falls back to a plain box while a model is missing.
    /// </summary>
    public static class StationPartModels
    {
        public const string SupportId = "core.stations/station-part-support";
        public const string CrossingLightId = "core.stations/station-part-crossing-light";
        public const string CanopyColumnId = "core.stations/station-part-canopy-column";
        public const string StairWellId = "core.stations/station-part-street-stair-well";

        /// <summary>A footbridge's or an over-track concourse's deck under its floor, m (the rules' <c>deck_depth</c> by default).</summary>
        public const float DeckDepth = 0.9f;
        /// <summary>A lift's shaft over its top landing, m.</summary>
        public const float LiftTop = 3f;
        /// <summary>The trestle's height and width as built, m.</summary>
        public const float SupportHeight = 6f, SupportWidth = 3f;
        /// <summary>The trestles stand this far in from the ends of the span, m.</summary>
        public const float SupportInset = 0.5f;
        /// <summary>A deck longer than this gets trestles between its ends, no further apart where there is room for them, m (#1525).</summary>
        public const float SupportSpan = 20f;
        /// <summary>A trestle between the ends is moved up to this share of its span off its place to find ground clear of the tracks, in steps this long, m.</summary>
        public const float SupportShift = 0.35f, SupportShiftStep = 0.5f;
        /// <summary>From the back of the canopy column's foot to the column's middle, m.</summary>
        public const float ColumnInFoot = 0.25f;
        /// <summary>A foot crossing's warning lights stand this far out from its side, m.</summary>
        public const float CrossingLightOut = 0.4f;
        /// <summary>No trestle under a deck less than this above the ground, m.</summary>
        public const float MinDrop = 0.5f;

        // The sizes are the generator's DESIGN table; StationPartModelsTests checks them against each model's asset.toml.
        static readonly Dictionary<StationPartKind, PartModel> s_Models = new Dictionary<StationPartKind, PartModel>
        {
            [StationPartKind.Stairs] = new PartModel("core.stations/station-part-stairs", 15.9f, 1.9f, 4.8f, PartModelFit.Rise),
            [StationPartKind.Escalator] = new PartModel("core.stations/station-part-escalator", 20.424f, 1.6f, 4.8f, PartModelFit.Rise),
            [StationPartKind.Lift] = new PartModel("core.stations/station-part-lift", 7.8f, 1.8f, 4.8f, PartModelFit.Shaft),
            [StationPartKind.Ramp] = new PartModel("core.stations/station-part-ramp", 16.5f, 2f, 1f, PartModelFit.Rise),
            [StationPartKind.Footbridge] = new PartModel("core.stations/station-part-footbridge", 4f, 3f, 2.8f, PartModelFit.Sections),
            [StationPartKind.Underpass] = new PartModel("core.stations/station-part-underpass", 5f, 3f, 3f, PartModelFit.Sections),
            [StationPartKind.FootCrossing] = new PartModel("core.stations/station-part-foot-crossing", 10f, 3f, 0.05f, PartModelFit.Footprint),
            [StationPartKind.Concourse] = new PartModel("core.stations/station-part-concourse", 20f, 10f, 4.4f, PartModelFit.Footprint),
            [StationPartKind.ConcourseOverTracks] = new PartModel("core.stations/station-part-concourse-over-tracks", 20f, 12f, 4.4f, PartModelFit.Footprint),
            [StationPartKind.Building] = new PartModel("core.stations/station-part-building", 20f, 12f, 5.2f, PartModelFit.Footprint),
            [StationPartKind.StreetEntrance] = new PartModel("core.stations/station-part-street-entrance", 9f, 4.17f, 3.6f, PartModelFit.Footprint),
            [StationPartKind.StreetEntranceStairs] = new PartModel("core.stations/station-part-street-entrance-stairs", 9f, 4.17f, 2.9f, PartModelFit.Footprint),
            [StationPartKind.Canopy] = new PartModel("core.stations/station-part-canopy", 10f, 6f, 3.95f, PartModelFit.Sections),
            [StationPartKind.Bench] = new PartModel("core.stations/station-part-bench", 2f, 0.6f, 0.85f, PartModelFit.Footprint),
            [StationPartKind.EndBarrier] = new PartModel("core.stations/station-part-end-barrier", 0.3f, 6f, 1.2f, PartModelFit.Footprint),
            [StationPartKind.EndRamp] = new PartModel("core.stations/station-part-end-ramp", 4.4f, 6f, 0.55f, PartModelFit.Rise),
            [StationPartKind.MiniHigh] = new PartModel("core.stations/station-part-mini-high", 10f, 2f, 1.55f, PartModelFit.Footprint),
            [StationPartKind.Airlock] = new PartModel("core.stations/station-part-airlock", 6f, 3f, 3.3f, PartModelFit.Footprint),
            [StationPartKind.ScreenDoorsHalf] = new PartModel("core.stations/station-part-screen-doors-half", 5f, 0.3f, 1.55f, PartModelFit.Sections),
            [StationPartKind.ScreenDoorsFull] = new PartModel("core.stations/station-part-screen-doors-full", 5f, 0.3f, 3f, PartModelFit.Sections),
            [StationPartKind.TicketGate] = new PartModel("core.stations/station-part-ticket-gate", 2f, 0.9f, 1.2f, PartModelFit.Footprint),
            [StationPartKind.Validator] = new PartModel("core.stations/station-part-validator", 0.3f, 0.3f, 1.35f, PartModelFit.Footprint),
            [StationPartKind.TicketMachine] = new PartModel("core.stations/station-part-ticket-machine", 0.6f, 0.8f, 1.85f, PartModelFit.Footprint),
            [StationPartKind.StaffPoint] = new PartModel("core.stations/station-part-staff-point", 2f, 2f, 2.7f, PartModelFit.Footprint),
            [StationPartKind.ControlRoom] = new PartModel("core.stations/station-part-control-room", 2f, 2f, 2.9f, PartModelFit.Footprint),
            [StationPartKind.VacuumPlant] = new PartModel("core.stations/station-part-vacuum-plant", 2f, 2f, 2.8f, PartModelFit.Footprint),
        };

        static readonly PartModel s_Support = new PartModel(SupportId, 1f, SupportWidth, SupportHeight, PartModelFit.Footprint);
        static readonly PartModel s_CanopyColumn = new PartModel(CanopyColumnId, 0.5f, 1.65f, 3.6f, PartModelFit.Footprint);
        static readonly PartModel s_StairWell = new PartModel(StairWellId, 9f, 3.57f, 6f, PartModelFit.Rise);
        static readonly PartModel s_CrossingLight = new PartModel(CrossingLightId, 0.3f, 0.6f, 2.5f, PartModelFit.Footprint);

        /// <summary>The kinds that have a model (all the placed ones; not the station box or the cavern, drawn as volumes).</summary>
        public static IEnumerable<StationPartKind> Kinds => s_Models.Keys;

        /// <summary>A kind's model; unset for one without (the box, the cavern, pre-modelled units).</summary>
        public static PartModel Of(StationPartKind kind) => s_Models.TryGetValue(kind, out PartModel m) ? m : default;

        /// <summary>The helper models the view adds: the trestle, the crossing's warning lights, a canopy section's column and a flight of the stairs from the street.</summary>
        public static PartModel Support => s_Support;
        public static PartModel CrossingLight => s_CrossingLight;
        public static PartModel CanopyColumn => s_CanopyColumn;
        public static PartModel StairWell => s_StairWell;

        /// <summary>Whether a part is a deck long enough for trestles between its ends (<see cref="MiddleSupports"/>).</summary>
        public static bool IsLongDeck(StationPartKind kind, float length) =>
            (kind == StationPartKind.Footbridge || kind == StationPartKind.ConcourseOverTracks) && length - 2f * SupportInset > SupportSpan;

        /// <summary>
        /// Where a deck <paramref name="length"/> m long stands on trestles between its ends (#1525), as metres along it from
        /// its middle, with the drop to the ground there, added to <paramref name="into"/>: evenly, at most
        /// <see cref="SupportSpan"/> apart; one that would stand on a track or road (<paramref name="blocked"/>) moves to the
        /// nearest clear place within <see cref="SupportShift"/> of a span, or is left out where there is none, or where the
        /// deck lies less than <see cref="MinDrop"/> over the ground.
        /// </summary>
        public static void MiddleSupports(float length, Func<float, float> dropAt, Func<float, bool> blocked, List<(float along, float drop)> into)
        {
            float first = -length * 0.5f + SupportInset, between = length - 2f * SupportInset;
            int spans = (int)Math.Ceiling(between / SupportSpan - 1e-4f);
            if (spans < 2) return;
            float span = between / spans;
            int steps = (int)Math.Floor(span * SupportShift / SupportShiftStep);
            for (int i = 1; i < spans; i++)
            {
                float at = first + i * span;
                for (int k = 0; k <= 2 * steps; k++)
                {
                    // The place itself, then a step either way, further each time.
                    float along = at + ((k & 1) == 1 ? 1f : -1f) * ((k + 1) / 2) * SupportShiftStep;
                    float drop = dropAt(along);
                    if (drop < MinDrop || blocked(along)) continue;
                    into.Add((along, drop));
                    break;
                }
            }
        }

        /// <summary>Whether a way up or down is drawn going down from its platform: towards a linked floor below it, else from a raised platform (level above 0).</summary>
        /// <param name="level">The part's level (<c>StationPart.Level</c>: -1 underground, 0 on the ground, 1 raised).</param>
        /// <param name="linkedFloorAbove">The linked part's floor less the part's own, m; NaN when it links none with a floor.</param>
        public static bool Descends(sbyte level, float linkedFloorAbove) =>
            float.IsNaN(linkedFloorAbove) ? level > 0 : linkedFloorAbove < -0.1f;

        /// <summary>Whether a part on a platform turns half round: its track is on its -X when the platform is on the track's right (side +1).</summary>
        public static bool EdgeTurn(sbyte platformSide) => platformSide > 0;

        /// <summary>How many sections of <paramref name="section"/> m fit a part <paramref name="length"/> m long: the nearest whole number, at least one.</summary>
        public static int SectionCount(float length, float section) =>
            section <= 0f || length <= 0f ? 1 : Math.Max(1, (int)Math.Round(length / section, MidpointRounding.AwayFromZero));

        static float Ratio(float actual, float built) => actual > 0f && built > 0f ? actual / built : 1f;

        static PartPiece Piece(string id, float across, float up, float along, bool turn, float sx, float sy, float sz) =>
            new PartPiece { Id = id, Across = across, Up = up, Along = along, Turn = turn, ScaleX = sx, ScaleY = sy, ScaleZ = sz };

        /// <summary>
        /// The models to draw for a placed part, in its own axes, added to <paramref name="into"/>; the first is the part's
        /// own (the view falls back to a box when it is missing). Returns how many were added: none for a kind without a
        /// model.
        /// </summary>
        public static int Pieces(in PartPose pose, List<PartPiece> into)
        {
            PartModel model = Of(pose.Kind);
            if (!model.IsSet) return 0;
            int before = into.Count;
            float sx = Ratio(pose.Width, model.Width), sz = Ratio(pose.Length, model.Length);
            switch (model.Fit)
            {
                case PartModelFit.Rise:
                    if (pose.Kind == StationPartKind.EndRamp)
                    {
                        // The part stands at the platform's end; its ramp runs out from there, its top (the model's -Z) at the end.
                        float half = (pose.Length > 0f ? pose.Length : model.Length) * 0.5f;
                        into.Add(Piece(model.Id, 0f, 0f, pose.AtStart ? -half : half, pose.AtStart, sx, Ratio(pose.PlatformHeight, model.Rise), sz));
                    }
                    else
                    {
                        // Built rising towards +Z; one going down is turned half round and lowered by its rise.
                        float rise = pose.Rise > 0f ? pose.Rise : model.Rise;
                        into.Add(Piece(model.Id, 0f, pose.Descends ? -rise : 0f, 0f, pose.Descends, sx, rise / model.Rise, sz));
                    }

                    break;
                case PartModelFit.Shaft:
                {
                    float rise = pose.Rise > 0f ? pose.Rise : model.Rise;
                    into.Add(Piece(model.Id, 0f, pose.Descends ? -rise : 0f, 0f, false, sx, (rise + LiftTop) / (model.Rise + LiftTop), sz));
                    break;
                }
                case PartModelFit.Sections:
                {
                    float length = pose.Length > 0f ? pose.Length : model.Length;
                    int n = SectionCount(length, model.Length);
                    float each = length / n;
                    if (pose.Kind == StationPartKind.Canopy && pose.Island)
                    {
                        // #1525: an island has no back: two roofs back to back, on columns down the middle (the checks' line there, #1397).
                        float roof = (pose.Width > 0f ? pose.Width : model.Width) * 0.5f;
                        float arm = Math.Min(1f, (roof - 0.1f) / (s_CanopyColumn.Width - ColumnInFoot));
                        float columnAt = (s_CanopyColumn.Width * 0.5f - ColumnInFoot) * arm;
                        foreach (bool turned in new[] { false, true })
                        {
                            float side = turned ? -1f : 1f;
                            for (int i = 0; i < n; i++)
                            {
                                float along = -length * 0.5f + (i + 0.5f) * each;
                                into.Add(Piece(model.Id, side * roof * 0.5f, 0f, along, turned, roof / model.Width, 1f, each / model.Length));
                                into.Add(Piece(CanopyColumnId, side * columnAt, 0f, along, turned, arm, 1f, 1f));
                            }
                        }

                        break;
                    }

                    for (int i = 0; i < n; i++)
                    {
                        into.Add(Piece(model.Id, 0f, 0f, -length * 0.5f + (i + 0.5f) * each, pose.EdgeTurn, sx, 1f, each / model.Length));
                    }

                    if (pose.Kind == StationPartKind.Canopy)
                    {
                        // #1525: a column under each section, on the checks' line from the back however wide the roof is.
                        float width = pose.Width > 0f ? pose.Width : model.Width;
                        float fromBack = Math.Min(StationPartChecks.CanopyColumnsFromBack, width * 0.5f);
                        float strut = s_CanopyColumn.Width - ColumnInFoot, reach = Math.Min(1f, (width - fromBack - 0.1f) / strut);
                        float middle = -width * 0.5f + fromBack + (s_CanopyColumn.Width * 0.5f - ColumnInFoot) * reach;
                        for (int i = 0; i < n; i++)
                        {
                            into.Add(Piece(CanopyColumnId, pose.EdgeTurn ? -middle : middle, 0f, -length * 0.5f + (i + 0.5f) * each, pose.EdgeTurn, reach, 1f, 1f));
                        }
                    }

                    break;
                }
                default:
                    into.Add(Piece(model.Id, 0f, 0f, 0f, pose.EdgeTurn, sx, 1f, sz));
                    break;
            }

            if (pose.Kind == StationPartKind.Footbridge || pose.Kind == StationPartKind.ConcourseOverTracks)
            {
                // The trestles under each end of the deck, down to the ground.
                float length = pose.Length > 0f ? pose.Length : model.Length;
                float along = Math.Max(0f, length * 0.5f - SupportInset);
                float wide = Ratio(pose.Width > 0f ? pose.Width : model.Width, SupportWidth);
                if (pose.DropAtStart >= MinDrop) into.Add(Piece(SupportId, 0f, -DeckDepth - pose.DropAtStart, -along, false, wide, pose.DropAtStart / SupportHeight, 1f));
                if (pose.DropAtEnd >= MinDrop) into.Add(Piece(SupportId, 0f, -DeckDepth - pose.DropAtEnd, along, false, wide, pose.DropAtEnd / SupportHeight, 1f));
                if (pose.Middle != null)
                {
                    foreach ((float at, float drop) in pose.Middle) into.Add(Piece(SupportId, 0f, -DeckDepth - drop, at, false, wide, drop / SupportHeight, 1f));
                }
            }
            else if (pose.Kind == StationPartKind.StreetEntranceStairs)
            {
                // #1525: flights as deep as the way down, no steeper than built: a deeper one has another flight under it, turned back.
                float depth = pose.Rise > 0f ? pose.Rise : s_StairWell.Rise;
                int flights = Math.Max(1, (int)Math.Ceiling(depth / s_StairWell.Rise - 1e-3f));
                float each = depth / flights;
                for (int i = 0; i < flights; i++)
                {
                    into.Add(Piece(StairWellId, 0f, -(i + 1) * each, 0f, pose.EdgeTurn ^ ((i & 1) == 1), sx, each / s_StairWell.Rise, sz));
                }
            }
            else if (pose.Kind == StationPartKind.FootCrossing)
            {
                // The warning lights at each end, on the right of people about to cross, facing them (B8).
                float length = pose.Length > 0f ? pose.Length : model.Length;
                float side = (pose.Width > 0f ? pose.Width : model.Width) * 0.5f + CrossingLightOut;
                into.Add(Piece(CrossingLightId, side, 0f, -length * 0.5f, true, 1f, 1f, 1f));
                into.Add(Piece(CrossingLightId, -side, 0f, length * 0.5f, false, 1f, 1f, 1f));
            }

            return into.Count - before;
        }
    }
}
