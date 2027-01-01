using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The heliport and vertiport tools (issue #1444; docs/AVIATION.md "Heliports and
    /// vertiports"), in the dock's helicopters section: the ready-made ones, then a pad, an
    /// approach path, a stand, a charger and the fire cover one by one, on a heliport, on an airport
    /// of parts, or a pad on its own, which starts a heliport. A pad clicked on a roof goes on the
    /// roof. While placing, the pad's areas and the surfaces along its approach paths are drawn on the map
    /// and what the checks refuse or warn of is by the cursor; the money and the checks are the
    /// commands' (<see cref="HeliportEditor"/>).
    /// </summary>
    public static partial class PathToolsHud
    {
        /// <summary>The design helicopters offered (their length D, metres): a light single, an air taxi, the usual twin, a medium twin, a heavy one.</summary>
        static readonly float[] s_HeliLengths = { 10f, 12f, 13f, 16f, 20f };
        static readonly int[] s_HeliChargerKw = { 150, 350, 600 };
        static readonly int[] s_HeliCaps = { 0, 4, 6, 8 };
        static float s_HeliLength = 13f;
        static int s_HeliPaths = 2, s_HeliKw = 350, s_HeliCap;
        static bool s_HeliVertiport;

        /// <summary>Adds the heliport tools and their submenu options to <paramref name="group"/> through <paramref name="add"/> (Register's own adder).</summary>
        static void HeliportTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            foreach (AirportPreset p in AirportPresets.Heliports) add(HeliportPresetTool(p.Id), group, 45, p.Name, IconKind.Arrivals, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over: places one landing pad for helicopters or electric air taxis. Short text: keep the translation short too
            add(HeliPadTool(), group, 45, Translations.Mark("Heliport: place a pad"), IconKind.Arrivals, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over: adds a direction helicopters fly in from and out to. Short text: keep the translation short too
            add(HeliPathTool(), group, 45, Translations.Mark("Heliport: add an approach path"), IconKind.Departures, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over: places a parking circle for a helicopter. Short text: keep the translation short too
            add(HeliStandTool(), group, 45, Translations.Mark("Heliport: place a stand"), IconKind.SurfaceParking, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over: places a charger for electric aircraft at a stand. Short text: keep the translation short too
            add(HeliChargerTool(), group, 45, Translations.Mark("Heliport: place a charger"), IconKind.Transformer, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over: places the heliport's fire station. Short text: keep the translation short too
            add(HeliFireTool(), group, 45, Translations.Mark("Heliport: place fire cover"), IconKind.Gas, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over. Short text: keep the translation short too
            add(RemoveHeliPart(), group, 46, Translations.Mark("Heliport: remove a part"), IconKind.Remove, null);
            // TRANSLATORS: The name of a heliport tool, shown on mouse-over: takes down a whole heliport. Short text: keep the translation short too
            add(RemoveHeliport(), group, 46, Translations.Mark("Remove a heliport"), IconKind.Remove, null);

            WorksOption(group, "heliport", 450, "transport.heli.option.length", "The longest helicopter the pads and stands placed take, rotors turning: click for the next",
                IconKind.Ruler, () => DisplayUnits.Height(s_HeliLength), () => s_HeliLength = NextOf(s_HeliLengths, s_HeliLength));
            WorksOption(group, "heliport", 451, "transport.heli.option.paths", "How many approach paths a pad placed has: click for the next",
                IconKind.Departures, () => DisplayUnits.Number(s_HeliPaths, "0"), () => s_HeliPaths = s_HeliPaths >= HeliportDesign.MaxPaths ? 2 : s_HeliPaths + 1);
            WorksOption(group, "heliport", 452, "transport.heli.option.vertiport", "The pads placed are a vertiport's, for electric air taxis that rise straight up (lit), or for helicopters",
                // TRANSLATORS: A kind of landing pad in the heliport tool's submenu: for electric air taxis. Short text: keep the translation short too
                IconKind.Electric, () => s_HeliVertiport ? Translations.T("vertiport")
                    // TRANSLATORS: A kind of landing pad in the heliport tool's submenu: for helicopters. Short text: keep the translation short too
                    : Translations.T("heliport"), () => s_HeliVertiport = !s_HeliVertiport, () => s_HeliVertiport);
            WorksOption(group, "heliport", 453, "transport.heli.option.charger", "The power of the chargers placed: click for the next",
                IconKind.Transformer, () => ChargerPower(s_HeliKw), () => s_HeliKw = s_HeliChargerKw[(Array.IndexOf(s_HeliChargerKw, s_HeliKw) + 1) % s_HeliChargerKw.Length]);
            WorksOption(group, "heliport", 454, "transport.heli.option.cap", "The most take-offs and landings an hour a pad placed allows, to keep it quiet: click for the next",
                // TRANSLATORS: In the heliport tool's submenu: no cap of the player's own on a pad's flights. Short text: keep the translation short too
                IconKind.Later, () => s_HeliCap == 0 ? Translations.T("no cap") : DisplayUnits.Number(s_HeliCap, "0"), () => s_HeliCap = s_HeliCaps[(Array.IndexOf(s_HeliCaps, s_HeliCap) + 1) % s_HeliCaps.Length]);
        }

        // TRANSLATORS: The power of a charger for electric aircraft. {0} is a number of kilowatts
        static string ChargerPower(int kw) => Translations.T("{0} kW", DisplayUnits.Number(kw, "0"));

        static float HeadingOf(IReadOnlyList<float3> points)
        {
            if (points.Count < 2) return 0f;
            float2 d = points[1].xz - points[0].xz;
            return math.lengthsq(d) < 0.01f ? 0f : AirportRunway.NormaliseDegrees(math.degrees(math.atan2(d.x, d.y)));
        }

        // ---------- the parts ----------

        static AirportPart HeliPart(AirportPartKind kind, float2 at, float headingDeg)
        {
            var p = new AirportPart { Kind = kind, HeadingDeg = headingDeg };
            p.Points.Add((at.x, at.y));
            return p;
        }

        /// <summary>The pad of the submenu at a point: on the roof there with its lift and stair, or on the ground.</summary>
        static AirportPart PadPart(EntityManager em, HeliportTarget target, IReadOnlyList<float3> points)
        {
            AirportPart p = HeliPart(AirportPartKind.HeliPad, points[0].xz, HeadingOf(points));
            p.SizeX = s_HeliLength;
            p.Count = s_HeliCap;
            bool roof = HeliportEditor.RoofAt(em, points[0].xz, out float height, out HeliHost host);
            if (roof) p.SizeZ = math.min(HeliportParts.MaxHeightM, height + HeliportEditor.OverRoofM);
            p.Value = HeliportDesign.Flags(s_HeliVertiport, roof, roof, host);
            return p;
        }

        static AirportPart PathPart(EntityManager em, HeliportTarget target, IReadOnlyList<float3> points) => HeliPart(AirportPartKind.HeliApproach, points[0].xz, HeadingOf(points));

        static AirportPart HeliStandPart(EntityManager em, HeliportTarget target, IReadOnlyList<float3> points)
        {
            AirportPart p = HeliPart(AirportPartKind.HeliStand, points[0].xz, HeadingOf(points));
            p.SizeX = s_HeliLength;
            return p;
        }

        /// <summary>A charger goes to the edge of the stand nearest the click, on the side clicked, and is that stand's.</summary>
        static AirportPart ChargerPart(EntityManager em, HeliportTarget target, IReadOnlyList<float3> points)
        {
            float2 at = points[0].xz;
            AirportPart p = HeliPart(AirportPartKind.HeliCharger, at, 0f);
            p.Value = s_HeliKw;
            AirportPart stand = null;
            float least = HeliportReview.ChargerReachM;
            if (target.Plan != null)
            {
                foreach (AirportPart s in target.Plan.Of(AirportPartKind.HeliStand))
                {
                    float gap = (float)HeliportParts.Gap(s, at.x, at.y);
                    if (gap > least || (stand != null && gap >= least)) continue;
                    least = gap;
                    stand = s;
                }
            }

            if (stand == null) return p;
            var middle = new float2(stand.At.x, stand.At.z);
            float2 out_ = math.normalizesafe(at - middle, new float2(1f, 0f));
            float edge = HeliportCatalog.Size(stand).x * 0.5f + 1.5f;
            p.Points[0] = (middle.x + out_.x * edge, middle.y + out_.y * edge);
            p.Count = stand.Id;
            p.HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(-out_.x, -out_.y)));
            return p;
        }

        /// <summary>The fire cover the largest pad needs, facing the nearest one.</summary>
        static AirportPart FirePart(EntityManager em, HeliportTarget target, IReadOnlyList<float3> points)
        {
            float2 at = points[0].xz;
            AirportPart p = HeliPart(AirportPartKind.HeliFireCover, at, 0f);
            if (target.Plan == null) return p;
            foreach (AirportPart pad in target.Plan.Of(AirportPartKind.HeliPad)) p.Value = math.max(p.Value, HeliportDesign.FireCategoryFor(HeliportDesign.DOf(pad)));
            if (HeliportParts.NearestPad(target.Plan, at.x, at.y) is AirportPart near) p.HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(near.At.x - at.x, near.At.z - at.y)));
            return p;
        }

        // ---------- the tools ----------

        static List<(float2 a, float2 b)> HeliLines(AirportPlan plan)
        {
            var segments = new List<(float2, float2)>();
            foreach (((float x, float z) a, (float x, float z) b) in HeliportOutline.Of(plan)) segments.Add((new float2(a.x, a.z), new float2(b.x, b.z)));
            return segments;
        }

        /// <summary>Every heliport's outlines, and those of the airports' heliport parts: what the removing tools pick from.</summary>
        static List<(float2 a, float2 b)> AllHeliLines(EntityManager em)
        {
            var segments = new List<(float2, float2)>();
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            if (system != null) foreach (Heliport h in system.Heliports.All) segments.AddRange(HeliLines(h.Plan));
            foreach (Core.Air.Airport a in AirportEditor.Book(em).All) segments.AddRange(HeliLines(a.Plan));
            return segments;
        }

        /// <summary>The price, and the first warnings after it.</summary>
        static string WithWarnings(string quote, List<AirportFinding> warnings)
        {
            int n = 0;
            string last = null;
            foreach (AirportFinding f in warnings)
            {
                string said = Translations.T(f.Message, f.Args);
                if (said == last) continue;
                last = said;
                quote += " " + said;
                if (++n == 2) break;
            }

            return quote;
        }

        static PathToolSpec HeliportPresetTool(string presetId) => new PathToolSpec
        {
            Id = "transport.heli.port." + presetId,
            MinPoints = 2,
            MaxPoints = 2,
            HalfWidth = 1f,
            OverlayHalfWidth = 0.6f,
            Instructions = Translations.Mark("Click the middle of the first pad, then the side the aircraft come in from. One for a roof goes on the building under the click."),
            Check = (em, points, _) =>
            {
                AirportPreset preset = AirportPresets.Find(presetId);
                if (preset == null) return (Translations.Mark("This kind of airport is not in the loaded content."), null);
                AirportPlan plan = HeliportEditor.PresetPlan(em, preset, points[0].xz, HeadingOf(points), long.MinValue);
                if (HeliportEditor.Check(em, plan, Editor) is string reason) return (reason, null);
                int pads = plan.Count(AirportPartKind.HeliPad), stands = plan.Count(AirportPartKind.HeliStand);
                // TRANSLATORS: the heliport tool's price; {0} the number of landing pads.
                string quote = Translations.N(pads, "{0} pad", "{0} pads", pads);
                // TRANSLATORS: the heliport tool's price, after the pads; {0} the number of parking circles for helicopters.
                if (stands > 0) quote += ", " + Translations.N(stands, "{0} stand", "{0} stands", stands);
                long wood = HeliportEditor.WoodCents(plan.Parts); // #1823
                return (null, WithWarnings(quote + ", " + Money(plan.CostCents + wood) + "." + WoodQuote(wood), HeliportParts.Warnings(null, plan)));
            },
            Overlay = (em, points) => AirportPresets.Find(presetId) is AirportPreset preset && points.Count > 0
                ? HeliLines(HeliportEditor.PresetPlan(em, preset, points[0].xz, HeadingOf(points), long.MinValue)) : null,
            Make = (points, _) => new PlaceHeliportCommand(presetId, points[0].xz, HeadingOf(points)),
            Result = c => c is PlaceHeliportCommand place && (place.Placed != 0 || place.Reason != null)
                ? place.Reason != null ? Translations.T(place.Reason) : Translations.T("Built.") + Cost(place.CostCents)
                : null,
        };

        static PathToolSpec HeliPartTool(string id, [Localised] string instructions, int points, Func<EntityManager, HeliportTarget, IReadOnlyList<float3>, AirportPart> make, Func<AirportPart, string> says = null) => new PathToolSpec
        {
            Id = id,
            MinPoints = points,
            MaxPoints = points,
            HalfWidth = 1f,
            OverlayHalfWidth = 0.6f,
            Instructions = instructions,
            Check = (em, drawn, _) =>
            {
                HeliportTarget target = HeliportEditor.TargetAt(em, drawn[0].xz);
                AirportPart part = make(em, target, drawn);
                string reason = HeliportEditor.TryPart(em, target, part, s_HeliPaths, Editor, out AirportPlan trial, out List<AirportPart> added, out List<(float x, float z, float top, float radius)> obstacles);
                if (reason != null) return (reason, null);
                long cost = 0;
                foreach (AirportPart p in added) cost += p.CostCents;
                long wood = HeliportEditor.WoodCents(added); // #1823
                string quote = Editor || cost + wood == 0 ? string.Empty : Money(cost + wood) + WoodQuote(wood);
                if (says?.Invoke(part) is string said) quote = quote.Length > 0 ? said + " " + quote : said;
                return (null, WithWarnings(quote, HeliportParts.Warnings(target.Plan, trial, obstacles)));
            },
            Overlay = (em, drawn) =>
            {
                if (drawn.Count == 0) return null;
                HeliportTarget target = HeliportEditor.TargetAt(em, drawn[0].xz);
                AirportPlan plan = target.Plan?.Clone() ?? new AirportPlan();
                HeliportParts.Add(plan, make(em, target, drawn), s_HeliPaths);
                return HeliLines(plan);
            },
            Make = (drawn, _) =>
            {
                World world = World.DefaultGameObjectInjectionWorld;
                if (world == null || drawn.Count == 0) return null;
                HeliportTarget target = HeliportEditor.TargetAt(world.EntityManager, drawn[0].xz);
                return new AddHeliportPartCommand(target.Heliport?.Number ?? 0, target.Airport?.Number ?? 0, make(world.EntityManager, target, drawn), s_HeliPaths);
            },
            Result = c => c is AddHeliportPartCommand add && (add.Added != 0 || add.Reason != null)
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Built.") + Cost(add.CostCents)
                : null,
        };

        static PathToolSpec HeliPadTool() => HeliPartTool("transport.heli.part.pad",
            Translations.Mark("Click the middle of the pad, on the ground or on a roof, then the side the aircraft come in from. Away from a heliport it starts a new one."), 2, PadPart,
            p => HeliportDesign.IsElevated(p)
                // TRANSLATORS: the heliport tool's price: a pad on a roof. {0} is a length, how wide the pad is with the clear ground round it; {1} is a height above the street
                ? Translations.T("A roof pad {0} across, {1} up.", DisplayUnits.Height(HeliportDesign.Size(p).Site), DisplayUnits.Height(HeliportDesign.HeightOf(p)))
                // TRANSLATORS: the heliport tool's price: a pad on the ground. {0} is a length, how wide the pad is with the clear ground round it
                : Translations.T("A pad {0} across.", DisplayUnits.Height(HeliportDesign.Size(p).Site)));

        static PathToolSpec HeliPathTool() => HeliPartTool("transport.heli.part.path",
            Translations.Mark("Click a pad, then the side the aircraft come in from: another way in and out, clear of buildings."), 2, PathPart);

        static PathToolSpec HeliStandTool() => HeliPartTool("transport.heli.part.stand",
            Translations.Mark("Click the middle of the stand, near a pad, then the way the parked aircraft's nose points."), 2, HeliStandPart);

        static PathToolSpec HeliChargerTool() => HeliPartTool("transport.heli.part.charger",
            Translations.Mark("Click a stand, on the side the charger goes."), 1, ChargerPart, p => ChargerPower(p.Value) + ".");

        static PathToolSpec HeliFireTool() => HeliPartTool("transport.heli.part.fire",
            Translations.Mark("Click beside a pad, clear of its safety area: the fire cover its largest helicopter needs."), 1, FirePart,
            // TRANSLATORS: the heliport tool's price: the fire cover placed. {0} is a helicopter fire category number, 0 to 3, written after the letter H
            p => Translations.T("Fire cover of category H{0}.", p.Value));

        static string HeliPartName(AirportPart p) => p.Kind switch
        {
            // TRANSLATORS: A part of a heliport, in "Remove {0}." Short text: keep the translation short too
            AirportPartKind.HeliPad => Translations.T("the pad and its approach paths"),
            // TRANSLATORS: A part of a heliport, in "Remove {0}." Short text: keep the translation short too
            AirportPartKind.HeliApproach => Translations.T("the approach path"),
            // TRANSLATORS: A part of a heliport, in "Remove {0}." Short text: keep the translation short too
            AirportPartKind.HeliStand => Translations.T("the stand"),
            // TRANSLATORS: A part of a heliport, in "Remove {0}." Short text: keep the translation short too
            AirportPartKind.HeliCharger => Translations.T("the charger"),
            // TRANSLATORS: A part of a heliport, in "Remove {0}." Short text: keep the translation short too
            _ => Translations.T("the fire cover"),
        };

        static PathToolSpec RemoveHeliPart()
        {
            PathToolSpec spec = PickSpec("transport.heli.part.remove", Translations.Mark("Click a pad, a stand, a charger, the fire cover or, just outside a pad, an approach path to remove it. A heliport goes with its last pad."),
                (em, p) =>
                {
                    AirportPart part = HeliportEditor.PartAt(em, p.xz, out HeliportTarget target);
                    if (part == null) return (null, null);
                    if (HeliportEditor.RemovalRefusal(target, part.Id, out bool whole) is string reason) return (Translations.T(reason), null);
                    // TRANSLATORS: What a click with the heliport tool would do; {0} is a part of it, such as "the stand".
                    return (whole ? Translations.T("Remove this heliport.") : Translations.T("Remove {0}.", HeliPartName(part)),
                        new RemoveHeliportPartCommand(target.Heliport?.Number ?? 0, target.Airport?.Number ?? 0, part.Id));
                },
                c => c is RemoveHeliportPartCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") : null);
            spec.Overlay = (em, _) => AllHeliLines(em);
            spec.OverlayHalfWidth = 0.6f;
            return spec;
        }

        static PathToolSpec RemoveHeliport() => PickSpec("transport.heli.port.remove", Translations.Mark("Click a heliport or vertiport to take it down."),
            (em, p) => HeliShuttleSystem.Of(em.World) is HeliShuttleSystem system && HeliportParts.Nearest(system.Heliports, p.x, p.z, 10f) is Heliport h
                ? (Translations.T("Remove this heliport."), new RemoveHeliportCommand(new float2(h.At.x, h.At.z), 1f))
                : (null, null),
            c => c is RemoveHeliportCommand r && r.Removed ? Translations.T("Removed.") : null);
    }
}
