using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>How a strip is drawn in the lane strip: its colour family (a USS class in the UI).</summary>
    public enum LaneLook : byte
    {
        Carriageway,
        Bus,
        Cycle,
        Walk,
        Parking,
        Green,
        Divider,
        Track,
        Works,
    }

    /// <summary>
    /// What the lane editor (issue #159) offers for each strip of a road, and
    /// the pictograms and names it shows: the types a strip can be made, the
    /// directions, surfaces and turn markings that make sense for a type, and
    /// the width steps. Free of Unity, so it is tested in plain .NET; the edits
    /// themselves are <see cref="CrossSectionEdits"/>. Pictograms are Lucide or
    /// game icon names (UI/Common/GameIcons.cs); names are English, marked for
    /// translation and translated when shown.
    /// </summary>
    public static class LaneStripChoices
    {
        /// <summary>Width step of the lane editor's narrower and wider buttons, metres.</summary>
        public const float WidthStep = 0.25f;

        /// <summary>The widest the lane editor makes a strip, as a multiple of its type's usual width.</summary>
        public const float MaxWidthFactor = 3f;

        /// <summary>
        /// The types a strip can be made or added as, in the order the editor shows
        /// them. Roadworks are the simulation's own (closed strips), and railway
        /// track is laid with the railway presets, so neither is offered.
        /// </summary>
        public static readonly LaneType[] Palette =
        {
            LaneType.Driving, LaneType.Bus, LaneType.Biking, LaneType.Parking, LaneType.Sidewalk,
            LaneType.SharedLeftTurn, LaneType.LightRail, LaneType.Median, LaneType.Planting, LaneType.Buffer,
            LaneType.Shoulder,
        };

        /// <summary>
        /// The types a strip of a separate path can be made or added as (#1759): a cycle track, footpath, shared
        /// path or trail (a cross-section of class <see cref="RoadClass.Footway"/>) is for walking and cycling, with
        /// trees and buffers between. A path becomes a street by upgrading it with the road tool, which gives it
        /// the street's class, price, upkeep and priority.
        /// </summary>
        public static readonly LaneType[] PathPalette = { LaneType.Biking, LaneType.Sidewalk, LaneType.Planting, LaneType.Buffer };

        /// <summary>Whether a cross-section is a separate path's: its strips are the path's only (#1759).</summary>
        public static bool IsPath(CrossSection section) => section != null && section.Class == RoadClass.Footway;

        /// <summary>Whether a strip of this type has no place on a separate path: lanes and track for vehicles, parking, turn lanes, medians and shoulders.</summary>
        public static bool NotOnPaths(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Parking || type == LaneType.LightRail || type == LaneType.Rail
            || type == LaneType.SharedLeftTurn || type == LaneType.Median || type == LaneType.Shoulder;

        /// <summary>
        /// The types the editor shows for a strip of this cross-section, in its order: a path's own on a path
        /// (<see cref="PathPalette"/>), with whatever else it has already (a tram track through a pedestrian street
        /// stays what it is), else <see cref="Palette"/>.
        /// </summary>
        public static IReadOnlyList<LaneType> PaletteFor(CrossSection section)
        {
            if (!IsPath(section)) return Palette;
            var types = new List<LaneType>(PathPalette);
            foreach (LaneType type in Palette)
            {
                if (!types.Contains(type) && section.Has(type)) types.Add(type);
            }

            return types;
        }

        /// <summary>Whether the editor offers the type for a new strip of this cross-section: on a path only a path's strips.</summary>
        public static bool OfferedOn(CrossSection section, LaneType type) => IsPath(section) ? System.Array.IndexOf(PathPalette, type) >= 0 : Offered(type);

        /// <summary>
        /// Why a built road cannot be given these strips, in English for the UI to translate, or null: a separate
        /// path (<see cref="IsPath"/>) gets no strip for vehicles, parking, turning, a median or a shoulder that it
        /// did not have (#1759). What it has already it keeps: no more of them.
        /// </summary>
        public static string PathRefusal(CrossSection old, CrossSection becomes)
        {
            if (!IsPath(becomes)) return null;
            foreach (LaneType type in System.Enum.GetValues(typeof(LaneType)))
            {
                if (!NotOnPaths(type)) continue;
                if (Count(becomes, type) > Count(old, type))
                {
                    // TRANSLATORS: Why a strip for cars, buses, trams or parking cannot be added to a footpath or cycle track in the lane editor. The upgrade tool (road tool) turns a path into a street
                    return Translations.Mark("A path is for walking and cycling. To make it a street, upgrade it with the road tool.");
                }
            }

            return null;
        }

        static int Count(CrossSection section, LaneType type)
        {
            int count = 0;
            if (section?.Lanes == null) return 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == type) count++;
            }

            return count;
        }

        /// <summary>Turn markings offered on a lane, left to right as painted.</summary>
        public static readonly TurnMask[] Turns =
        {
            TurnMask.UTurn, TurnMask.Left, TurnMask.SlightLeft, TurnMask.Straight, TurnMask.SlightRight, TurnMask.Right,
        };

        /// <summary>Whether the editor offers the type (strips of other types are shown but not offered).</summary>
        public static bool Offered(LaneType type) => System.Array.IndexOf(Palette, type) >= 0;

        /// <summary>Whether a strip of this type runs one way (and so needs Forward or Backward).</summary>
        public static bool Directed(LaneType type) => type.IsForMovingVehicles() || type == LaneType.Parking;

        /// <summary>The directions a strip of this type may have: one way or the other when directed, else both ways.</summary>
        public static IReadOnlyList<LaneDirection> Directions(LaneType type) =>
            type.MayRunBothWays() ? new[] { LaneDirection.Forward, LaneDirection.Backward, LaneDirection.Both } // single tram track too (#1263)
            : Directed(type) ? new[] { LaneDirection.Forward, LaneDirection.Backward }
            : new[] { LaneDirection.Both };

        /// <summary>Whether turn markings mean anything on the type: lanes road vehicles drive along.</summary>
        public static bool HasTurns(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking;

        /// <summary>Whether the strip can be laid as gauntlet (interlaced) track: tram track that runs both ways (#1280).</summary>
        public static bool HasGauntlet(in LaneSpec lane) => lane.Type == LaneType.LightRail && lane.Direction == LaneDirection.Both;

        /// <summary>Pictogram of gauntlet track: four rails, interlaced (#1280).</summary>
        public const string GauntletIcon = "os-track-gauntlet";

        /// <summary>English name of the gauntlet switch (translated by the UI).</summary>
        public static string GauntletName => Translations.Mark("Gauntlet track: both tracks in the room of one, one tram at a time");

        /// <summary>The surfaces the editor offers for the type, its default among them; never grass or ballast for road vehicles.</summary>
        public static IReadOnlyList<Surface> Surfaces(LaneType type) => type switch
        {
            LaneType.Sidewalk => new[] { Surface.Pavers, Surface.Calcada, Surface.Concrete, Surface.Asphalt, Surface.Setts, Surface.Gravel, Surface.Dirt },
            LaneType.Median or LaneType.Planting => new[] { Surface.Grass, Surface.Concrete, Surface.Pavers, Surface.Gravel },
            LaneType.Buffer => new[] { Surface.Concrete, Surface.Grass, Surface.Asphalt },
            LaneType.LightRail => TramSurfaces,
            LaneType.Rail => new[] { Surface.Ballast, Surface.Concrete },
            LaneType.Shoulder => new[] { Surface.Asphalt, Surface.Gravel, Surface.Concrete },
            LaneType.Biking => new[] { Surface.Asphalt, Surface.Concrete, Surface.Pavers, Surface.Setts, Surface.Gravel, Surface.Dirt },
            _ => new[] { Surface.Asphalt, Surface.Concrete, Surface.Setts, Surface.Pavers, Surface.Gravel, Surface.Dirt },
        };

        /// <summary>
        /// What a tram corridor can be paved with (#1134), in the order the road
        /// tool and the lane editor show them: grass, setts, asphalt, concrete,
        /// block pavers, calçada and ballast. The rails lie flush in the hard
        /// ones, with their heads showing in grass, and on sleepers in ballast.
        /// </summary>
        public static readonly Surface[] TramSurfaces =
        {
            Surface.Grass, Surface.Setts, Surface.Asphalt, Surface.Concrete, Surface.Pavers, Surface.Calcada, Surface.Ballast,
        };

        /// <summary>English name of a tram corridor's surface, for its picture's mouse-over (translated by the UI).</summary>
        public static string TramSurfaceName(Surface surface) => surface switch
        {
            Surface.Grass => Translations.Mark("Tram tracks in grass: cheap and quiet, the rail heads showing"),
            Surface.Setts => Translations.Mark("Tram tracks in setts (cobbles), the rails flush"),
            Surface.Asphalt => Translations.Mark("Tram tracks in asphalt, the rails flush"),
            Surface.Concrete => Translations.Mark("Tram tracks in concrete, the rails flush: hard-wearing"),
            Surface.Pavers => Translations.Mark("Tram tracks in block pavers, the rails flush"),
            Surface.Calcada => Translations.Mark("Tram tracks in Portuguese pavement, the rails flush"),
            Surface.Ballast => Translations.Mark("Tram tracks on ballast, the rails on sleepers"),
            _ => SurfaceName(surface),
        };

        /// <summary>The widest the editor makes a strip of the type, metres.</summary>
        public static float MaxWidth(LaneType type) => type.DefaultWidth() * MaxWidthFactor;

        /// <summary>
        /// One width step narrower or wider, on the step grid, kept between the
        /// type's minimum and <see cref="MaxWidth"/>.
        /// </summary>
        public static float StepWidth(LaneType type, float width, bool wider)
        {
            float steps = width / WidthStep;
            float snapped = (wider ? (float)System.Math.Floor(steps + 1e-3f) + 1f : (float)System.Math.Ceiling(steps - 1e-3f) - 1f) * WidthStep;
            return System.Math.Clamp(snapped, type.MinWidth(), MaxWidth(type));
        }

        /// <summary>The colour family of a strip.</summary>
        public static LaneLook Look(LaneType type) => type switch
        {
            LaneType.Driving or LaneType.SharedLeftTurn => LaneLook.Carriageway,
            LaneType.Bus => LaneLook.Bus,
            LaneType.Biking => LaneLook.Cycle,
            LaneType.Sidewalk or LaneType.Shoulder => LaneLook.Walk,
            LaneType.Parking => LaneLook.Parking,
            LaneType.Median or LaneType.Planting => LaneLook.Green,
            LaneType.Buffer => LaneLook.Divider,
            LaneType.LightRail or LaneType.Rail => LaneLook.Track,
            _ => LaneLook.Works,
        };

        /// <summary>Pictogram of a strip type.</summary>
        public static string Icon(LaneType type) => type switch
        {
            LaneType.Driving => "car",
            LaneType.Parking => "square-parking",
            LaneType.Sidewalk => "footprints",
            LaneType.Shoulder => "square-dashed",
            LaneType.Biking => "bike",
            LaneType.Bus => "bus-front",
            LaneType.SharedLeftTurn => "arrow-left-right",
            LaneType.Construction => "construction",
            LaneType.Buffer => "fence",
            LaneType.Median => "rectangle-vertical",
            LaneType.LightRail => "tram-front",
            LaneType.Planting => "trees",
            LaneType.Rail => "train-front",
            _ => "circle",
        };

        /// <summary>English name of a strip type (translated by the UI).</summary>
        public static string Name(LaneType type) => type switch
        {
            LaneType.Driving => Translations.Mark("General traffic lane"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Parking => Translations.Mark("Parking lane"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Sidewalk => Translations.Mark("Pavement"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Shoulder => Translations.Mark("Shoulder"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Biking => Translations.Mark("Cycle lane"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Bus => Translations.Mark("Bus lane"),
            LaneType.SharedLeftTurn => Translations.Mark("Shared turning lane"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Construction => Translations.Mark("Roadworks"),
            LaneType.Buffer => Translations.Mark("Kerb or buffer"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Median => Translations.Mark("Median"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.LightRail => Translations.Mark("Tram track"),
            LaneType.Planting => Translations.Mark("Trees and verge"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            LaneType.Rail => Translations.Mark("Railway track"),
            _ => type.ToString(),
        };

        /// <summary>Pictogram of a direction: an arrow along the road as the strip is drawn (Start at the bottom).</summary>
        public static string DirectionIcon(LaneDirection direction) => direction switch
        {
            LaneDirection.Forward => "os-lane-forward",
            LaneDirection.Backward => "os-lane-backward",
            _ => "os-lane-both",
        };

        /// <summary>English name of a direction (translated by the UI).</summary>
        public static string DirectionName(LaneDirection direction) => direction switch
        {
            LaneDirection.Forward => Translations.Mark("Runs the way the road was drawn"),
            LaneDirection.Backward => Translations.Mark("Runs against the way the road was drawn"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            _ => Translations.Mark("Both ways"),
        };

        /// <summary>Pictogram of one turn marking.</summary>
        public static string TurnIcon(TurnMask turn) => turn switch
        {
            TurnMask.Straight => "os-turn-straight",
            TurnMask.Left => "os-turn-left",
            TurnMask.Right => "os-turn-right",
            TurnMask.SlightLeft => "os-turn-slight-left",
            TurnMask.SlightRight => "os-turn-slight-right",
            TurnMask.UTurn => "os-turn-u",
            _ => "circle-off",
        };

        /// <summary>English name of one turn marking (translated by the UI).</summary>
        public static string TurnName(TurnMask turn) => turn switch
        {
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            TurnMask.Straight => Translations.Mark("Straight on"),
            TurnMask.Left => Translations.Mark("Turn left"),
            TurnMask.Right => Translations.Mark("Turn right"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            TurnMask.SlightLeft => Translations.Mark("Bear left"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            TurnMask.SlightRight => Translations.Mark("Bear right"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            TurnMask.UTurn => Translations.Mark("U-turn"),
            _ => Translations.Mark("No markings: every movement the junction offers"),
        };

        /// <summary>Pictogram of a surface.</summary>
        public static string SurfaceIcon(Surface surface) => surface switch
        {
            Surface.Asphalt => "rectangle-horizontal",
            Surface.Concrete => "blocks",
            Surface.Setts => "grid-3x3",
            Surface.Calcada => "layout-grid",
            Surface.Gravel => "circle-dashed",
            Surface.Dirt => "mountain",
            Surface.Pavers => "brick-wall",
            Surface.Grass => "sprout",
            Surface.Ballast => "circle-dot",
            _ => "circle",
        };

        /// <summary>English name of a surface (translated by the UI).</summary>
        public static string SurfaceName(Surface surface) => surface switch
        {
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Asphalt => Translations.Mark("Asphalt"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Concrete => Translations.Mark("Concrete"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Setts => Translations.Mark("Setts (cobbles)"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Calcada => Translations.Mark("Portuguese pavement"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Gravel => Translations.Mark("Gravel"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Dirt => Translations.Mark("Dirt"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Pavers => Translations.Mark("Block pavers"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Grass => Translations.Mark("Grass"),
            // TRANSLATORS: A name or label in the lane strip choices. Short text: keep the translation short too
            Surface.Ballast => Translations.Mark("Ballast"),
            _ => surface.ToString(),
        };

        /// <summary>
        /// A surface's name for the lane editor's mouse-over (translated by the UI): on a walking strip
        /// or a cycle lane, gravel and dirt say they are not step-free (no wheelchairs or prams) and
        /// turn to mud in the rain (#1138); otherwise <see cref="SurfaceName"/>.
        /// </summary>
        public static string SurfaceHint(LaneType type, Surface surface)
        {
            if (type != LaneType.Sidewalk && type != LaneType.Biking)
            {
                return SurfaceName(surface);
            }

            return surface switch
            {
                Surface.Dirt => Translations.Mark("Dirt: not step-free for wheelchairs and prams, slower to walk, and mud in the rain"),
                Surface.Gravel => Translations.Mark("Gravel: not step-free for wheelchairs and prams, a little slower to walk, and a little mud in the rain"),
                _ => SurfaceName(surface),
            };
        }
    }
}
