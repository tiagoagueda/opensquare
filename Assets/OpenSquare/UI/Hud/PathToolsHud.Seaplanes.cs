using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The seaplane tools (issue #1437; docs/AVIATION.md "Seaplane bases"): a ready-made
    /// base by its waterlane's two ends, each water part drawn by hand (waterlane, taxi
    /// channel, turning basin, berth, ramp, fuel dock) and the control parts a base may
    /// have, a line between two bases, and picking a part, a base or its night flag.
    /// Pictures first, names and prices on mouse-over; the checks and the money are the
    /// commands' (<see cref="SeaplaneSystem.CheckPart"/>).
    /// </summary>
    public static partial class PathToolsHud
    {
        /// <summary>How near a click must be to a base's parts to pick it, metres.</summary>
        const float SeaBasePickMetres = 150f;

        /// <summary>How near a click must be to a part to pick it, metres.</summary>
        const float SeaPartPickMetres = 10f;

        static readonly float[] s_BerthSpans = { 16f, 20f, 25f, 30f };
        static float s_BerthSpanM = SeaplanePartCatalog.DefaultBerthSpanM;

        /// <summary>The craft a base begun by hand is checked for; empty for the ruleset's sizes alone.</summary>
        static string s_SeaCraft = string.Empty;

        /// <summary>Adds the seaplane tools to <paramref name="group"/>; <paramref name="tool"/> makes a catalogue type's (Register's own maker).</summary>
        static void SeaplaneTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add,
            Func<PathToolSpec, string, int, string, IconKind, string, int, HudTool> tool)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            foreach (AirportPreset p in SeaplanePresets.All) add(SeaPresetTool(p.Id), group, 45, p.Name, IconKind.Water, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: draws the strip of water seaplanes land on. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.lane", AirportPartKind.Waterlane, 23f, Translations.Mark("Click the waterlane's two ends. Away from every base it begins a new one.")),
                group, 45, Translations.Mark("Seaplanes: draw a waterlane"), IconKind.Departures, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: draws the channel seaplanes taxi along on the water. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.channel", AirportPartKind.TaxiChannel, 19f, Translations.Mark("Click along the taxi channel, from the waterlane to the berths; Enter finishes it.")),
                group, 45, Translations.Mark("Seaplanes: draw a taxi channel"), IconKind.CurvedRoad, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: places a round basin where seaplanes turn on the water. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.basin", AirportPartKind.TurningBasin, 30f, Translations.Mark("Click the middle of the turning basin, at the end of a waterlane or a channel.")),
                group, 45, Translations.Mark("Seaplanes: place a turning basin"), IconKind.Roundabout, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: places a floating berth where one seaplane moors. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.berth", AirportPartKind.FloatingBerth, 8f, Translations.Mark("Click the middle of the berth, then the way the plane's nose points. The submenu sets the wingspan it takes.")),
                group, 45, Translations.Mark("Seaplanes: place a floating berth"), IconKind.Arrivals, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: draws the ramp amphibians climb ashore on. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.ramp", AirportPartKind.Ramp, 6f, Translations.Mark("Click the ramp's shore end, then its toe in the water.")),
                group, 45, Translations.Mark("Seaplanes: draw a ramp"), IconKind.Raise, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: places a floating dock where seaplanes take on fuel. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.fuel", AirportPartKind.FuelDock, 8f, Translations.Mark("Click the middle of the fuel dock, then the way its open side faces.")),
                group, 45, Translations.Mark("Seaplanes: place a fuel dock"), IconKind.Gas, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: places a windsock, by which pilots read the wind. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.windsock", AirportPartKind.Windsock, 3f, Translations.Mark("Click where the windsock stands, on the shore of a seaplane base.")),
                group, 45, Translations.Mark("Seaplanes: place a windsock"), IconKind.Wind, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: places a flight information office (AFIS). Short text: keep the translation short too
            add(SeaPartTool("transport.sea.afis", AirportPartKind.AfisUnit, 6f, Translations.Mark("Click where the flight information office stands, then the way its front faces: the base takes more flights an hour.")),
                group, 45, Translations.Mark("Seaplanes: place an information office"), IconKind.Info, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: places a small control tower at a seaplane base. Short text: keep the translation short too
            add(SeaPartTool("transport.sea.tower", AirportPartKind.Tower, 8f, Translations.Mark("Click where the tower stands, then the way its front faces: the base takes the most flights an hour.")),
                group, 45, Translations.Mark("Seaplanes: place a tower"), IconKind.Building, feature);

            foreach (SeaplaneServiceType t in TransportContent.Current.SeaplaneServices.All)
            {
                TransportHud.List(TransportGroups.Of(t), tool(SeaLine(t.Id), group, 45, t.Name, IconKind.Departures, feature, t.FirstYear));
            }

            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: allows or forbids flights after dark at a base. Short text: keep the translation short too
            add(SeaNight(), group, 45, Translations.Mark("Seaplanes: flights by night"), IconKind.Moon, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: takes out one part of a seaplane base. Short text: keep the translation short too
            add(RemoveSeaPart(), group, 45, Translations.Mark("Seaplanes: take out a part"), IconKind.Remove, feature);
            // TRANSLATORS: The name of a seaplane tool, shown on mouse-over: closes a whole seaplane base. Short text: keep the translation short too
            add(RemoveSeaBase(), group, 45, Translations.Mark("Close a seaplane base"), IconKind.Remove, feature);

            WorksOption(group, "seaplanes", 410, "transport.sea.option.side", "A ready-made base's shore on the left of its waterlane (lit) or on its right",
                // TRANSLATORS: "left": the side of a waterlane in the seaplane tools' submenu. Short text: keep the translation short too | "right": the side of a waterlane in the seaplane tools' submenu. Short text: keep the translation short too
                IconKind.Water, () => s_AirportSide < 0 ? Translations.T("left") : Translations.T("right"), () => s_AirportSide = -s_AirportSide, () => s_AirportSide < 0);
            WorksOption(group, "seaplanes", 411, "transport.sea.option.span", "The widest wingspan a floating berth takes: click for the next",
                IconKind.Ruler, () => DisplayUnits.Length(s_BerthSpanM), () => s_BerthSpanM = NextOf(s_BerthSpans, s_BerthSpanM));
            WorksOption(group, "seaplanes", 412, "transport.sea.option.craft", "The seaplane a base begun with a waterlane is checked for: click for the next",
                IconKind.Departures, SeaCraftName, NextSeaCraft);
        }

        // ---------- What the submenu sets ----------

        static List<string> SeaCrafts()
        {
            var crafts = new List<string> { string.Empty };
            foreach (SeaplaneServiceType t in TransportContent.Current.SeaplaneServices.All)
            {
                if (!string.IsNullOrEmpty(t.VehicleAsset) && !crafts.Contains(t.VehicleAsset)) crafts.Add(t.VehicleAsset);
            }

            return crafts;
        }

        static void NextSeaCraft()
        {
            List<string> crafts = SeaCrafts();
            s_SeaCraft = crafts[(crafts.IndexOf(s_SeaCraft) + 1) % crafts.Count];
        }

        static string SeaCraftName()
        {
            string name = string.IsNullOrEmpty(s_SeaCraft) ? null : AssetCatalog.Current?.Find(s_SeaCraft)?.Definition.Name;
            // TRANSLATORS: In the seaplane tools' submenu: the base is checked for no seaplane in particular. Short text: keep the translation short too
            return name != null ? Translations.T(name) : Translations.T("any seaplane");
        }

        static string SeaReason(string reason, in AirportFinding finding) =>
            reason == null ? null : finding.Message != null ? Translations.T(finding.Message, finding.Args) : reason;

        // ---------- Building ----------

        static PathToolSpec SeaPresetTool(string presetId) => new PathToolSpec
        {
            Id = "transport.sea.preset." + presetId,
            MaxPoints = 2,
            HalfWidth = 23f,
            Instructions = Translations.Mark("Click the two ends of the waterlane on the water: its length and heading follow. The submenu says which side the shore is on."),
            Check = (em, points, _) =>
            {
                AirportPreset preset = SeaplanePresets.Find(presetId);
                if (preset == null) return (Translations.Mark("This kind of seaplane base is not in the loaded content."), null);
                (float2 centre, float heading, float length) = Runway(points);
                string reason = SeaplaneSystem.CheckPreset(em, preset, centre, heading, length, s_AirportSide, Editor, out SeaplaneBase b);
                if (reason != null) return (reason, null);
                long wood = SeaplaneSystem.WoodCents(b.Plan.Parts.ToArray()); // #1823
                // TRANSLATORS: What a ready-made seaplane base would be, by the pointer. {0} is the waterlane's length; {1} is how many berths; {2} is an amount of money
                return (null, Translations.T("Waterlane of {0}, {1} berths, {2}.", DisplayUnits.Length(b.LongestLaneM), b.Berths, Money(SeaplanePartCatalog.PlanPriceCents(b) + wood)) + WoodQuote(wood));
            },
            Overlay = (em, points) =>
            {
                AirportPreset preset = SeaplanePresets.Find(presetId);
                if (preset == null || points.Count < 2) return null;
                (float2 centre, float heading, float length) = Runway(points);
                var lane = new AirportRunway(centre.x, centre.y, heading, SeaplanePresets.ClampLane(preset, length), preset.LaneWidthM > 0 ? preset.LaneWidthM : SeaplaneRules.Current.WidthPreferredM, 0f, 0f);
                var segments = new List<(float2, float2)>();
                foreach (AirportPart p in SeaplanePresets.Build(preset, lane, s_AirportSide).Plan.Parts) SeaPartOutline(p, segments);
                return segments;
            },
            OverlayHalfWidth = 1.5f,
            Make = (points, _) =>
            {
                (float2 centre, float heading, float length) = Runway(points);
                return new PlaceSeaplaneBaseCommand(presetId, centre, heading, length, s_AirportSide);
            },
            Result = c => c is PlaceSeaplaneBaseCommand place && (place.Placed != 0 || place.Reason != null)
                ? place.Reason != null ? Translations.T(place.Reason) : Translations.T("The seaplane base is built.") + Cost(place.CostCents)
                : null,
        };

        /// <summary>A part's outline as segments: its line's edges, its round or its square.</summary>
        static void SeaPartOutline(AirportPart p, List<(float2 a, float2 b)> into)
        {
            void Loop(float2 at, float2 along, float2 across)
            {
                float2 a = at - along - across, b = at + along - across, c = at + along + across, d = at - along + across;
                into.Add((a, b));
                into.Add((b, c));
                into.Add((c, d));
                into.Add((d, a));
            }

            if (p.Points.Count == 0) return;
            var first = new float2(p.Points[0].x, p.Points[0].z);
            if (p.Kind == AirportPartKind.TurningBasin)
            {
                float r = math.max(1, p.Value) * 0.5f;
                const int sides = 24;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2f * math.PI / sides, b = (i + 1) * 2f * math.PI / sides;
                    into.Add((first + new float2(math.sin(a), math.cos(a)) * r, first + new float2(math.sin(b), math.cos(b)) * r));
                }

                return;
            }

            if (p.Points.Count > 1)
            {
                SeaplaneRules rules = SeaplaneRules.Current;
                float half = (p.WidthM > 0f ? p.WidthM : p.Kind == AirportPartKind.Waterlane ? rules.WidthPreferredM : p.Kind == AirportPartKind.TaxiChannel ? rules.TaxiChannelPreferredM : 12f) * 0.5f;
                for (int i = 1; i < p.Points.Count; i++)
                {
                    var a = new float2(p.Points[i - 1].x, p.Points[i - 1].z);
                    var b = new float2(p.Points[i].x, p.Points[i].z);
                    float2 d = math.normalizesafe(b - a);
                    Loop((a + b) * 0.5f, d * (math.distance(a, b) * 0.5f), new float2(d.y, -d.x) * half);
                }

                return;
            }

            (float sx, float sz) = SeaPartSize(p);
            float yaw = math.radians(p.HeadingDeg);
            var forward = new float2(math.sin(yaw), math.cos(yaw));
            Loop(first, forward * (sz * 0.5f), new float2(forward.y, -forward.x) * (sx * 0.5f));
        }

        /// <summary>The ground a part of one point takes: across and along its heading, metres.</summary>
        static (float x, float z) SeaPartSize(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.FloatingBerth:
                    float span = p.Value > 0 ? p.Value : SeaplanePartCatalog.DefaultBerthSpanM;
                    return (span, SeaplanePartCatalog.BerthLengthM(span));
                case AirportPartKind.FuelDock: return (30f, 10f);
                default: return AirportPartCatalog.Size(p);
            }
        }

        /// <summary>The part the points draw, with the submenu's sizes.</summary>
        static AirportPart SeaPart(AirportPartKind kind, IReadOnlyList<float3> points)
        {
            var p = new AirportPart { Kind = kind };
            (int _, int most) = SeaplaneParts.Points(kind);
            for (int i = 0; i < points.Count && i < most; i++) p.Points.Add((points[i].x, points[i].z));
            if (most == 1 && points.Count > 1)
            {
                float2 d = points[1].xz - points[0].xz;
                p.HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(d.x, d.y)));
            }

            SeaplaneRules rules = SeaplaneRules.Current;
            switch (kind)
            {
                case AirportPartKind.TurningBasin:
                    p.Value = (int)Math.Ceiling(Math.Max(rules.TurningBasinLimitM, rules.WidthPreferredM * rules.TurningBasinWidthFactor));
                    break;
                case AirportPartKind.FloatingBerth: p.Value = (int)s_BerthSpanM; break;
                case AirportPartKind.Ramp: p.WidthM = 12f; break;
                case AirportPartKind.FuelDock: p.Count = 2; break;
                case AirportPartKind.Windsock: p.Value = 0; break;
                case AirportPartKind.Tower: p.Value = 18; break;
            }

            return p;
        }

        static PathToolSpec SeaPartTool(string id, AirportPartKind kind, float halfWidth, [Localised] string instructions)
        {
            (int least, int most) = SeaplaneParts.Points(kind);
            // A part with a facing takes a second click for it.
            if (kind == AirportPartKind.FloatingBerth || kind == AirportPartKind.FuelDock || kind == AirportPartKind.AfisUnit || kind == AirportPartKind.Tower) least = most = 2;
            return new PathToolSpec
            {
                Id = id,
                MinPoints = least,
                MaxPoints = most,
                HalfWidth = halfWidth,
                Instructions = instructions,
                Check = (em, points, _) =>
                {
                    AirportPart part = SeaPart(kind, points);
                    string reason = SeaplaneSystem.CheckPart(em, part, 0, s_SeaCraft, Editor, out SeaplaneBase owner, out AirportFinding finding);
                    if (reason != null) return (SeaReason(reason, finding), null);
                    long wood = SeaplaneSystem.WoodCents(part); // #1823
                    string price = Money(SeaplanePartCatalog.PriceCents(part) + wood);
                    // TRANSLATORS: By the pointer, before a waterlane is drawn away from every base. {0} is a length; {1} is an amount of money
                    if (owner.Id == 0) return (null, Translations.T("A new seaplane base: waterlane of {0}, {1}.", DisplayUnits.Length(part.Length), price) + WoodQuote(wood));
                    // TRANSLATORS: By the pointer, before a part of a seaplane base is built. {0} is the base's name; {1} is an amount of money
                    return (null, Translations.T("For {0}, {1}.", SeaBaseName(owner), price) + WoodQuote(wood));
                },
                Overlay = (em, points) =>
                {
                    if (points.Count < least) return null;
                    var segments = new List<(float2, float2)>();
                    SeaPartOutline(SeaPart(kind, points), segments);
                    return segments;
                },
                OverlayHalfWidth = 1f,
                Make = (points, _) => new AddSeaplanePartCommand(0, SeaPart(kind, points), s_SeaCraft),
                Result = c => c is AddSeaplanePartCommand add && (add.Added != 0 || add.Reason != null)
                    // TRANSLATORS: "Built." is shown after a part of a seaplane base (waterlane, berth, ramp) is placed, followed by its price.
                    ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Built.") + Cost(add.CostCents)
                    : null,
            };
        }

        /// <summary>A base's name as shown: the player's, or its number.</summary>
        internal static string SeaBaseName(SeaplaneBase b) =>
            // TRANSLATORS: A seaplane base the player gave no name. {0} is its number
            string.IsNullOrEmpty(b.Name) ? Translations.T("Seaplane base {0}", b.Id) : b.Name;

        // ---------- Lines ----------

        /// <summary>The base with a part within reach of a point, or null.</summary>
        static SeaplaneBase SeaBaseAt(EntityManager em, float3 at)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            return system == null ? null : SeaplaneParts.BaseFor(system.Book, new[] { (at.x, at.z) }, SeaBasePickMetres);
        }

        static PathToolSpec SeaLine(string typeId) => new PathToolSpec
        {
            Id = "transport." + typeId,
            MaxPoints = 2,
            HalfWidth = 2f,
            Instructions = Translations.Mark("Click the seaplane base it leaves from, then the base it flies to."),
            Check = (em, points, _) =>
            {
                SeaplaneServiceType type = TransportContent.Current.SeaplaneServices.Find(typeId);
                if (type == null) return (Translations.Mark("This kind of seaplane service is not in the loaded content."), null);
                SeaplaneBase from = points.Count > 0 ? SeaBaseAt(em, points[0]) : null;
                if (from == null) return (Translations.Mark("Click on a seaplane base."), null);
                if (points.Count < 2) return (null, null);
                SeaplaneBase to = SeaBaseAt(em, points[1]);
                if (to == null) return (Translations.Mark("Click on a seaplane base."), null);
                using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
                long today = clocks.TryGetSingleton(out Core.SimClock clock) ? clock.DayNumber : long.MinValue;
                string reason = SeaplaneSystem.LineRefusal(em, from, to, type, today);
                if (reason != null) return (reason, null);
                HeliRoute route = SeaplaneSystem.RouteOf(em.World, new SeaplaneStop(from).Pad, new SeaplaneStop(to).Pad);
                SeaplaneRules rules = SeaplaneRules.Current;
                HelicopterServiceType shuttle = type.ToShuttle(from.NightOps && to.NightOps, rules.DayOpenMinute, rules.DayCloseMinute);
                // TRANSLATORS: What a seaplane line would be, by the pointer. {0} is a distance; {1} is the flights a day each way; {2} is an amount of money
                return (null, Translations.T("{0}, up to {1} flights a day each way, {2} a seat.", DisplayUnits.Kilometres(route.Km * 1000.0, "0.0"),
                    shuttle.DeparturesPerDay, Money(shuttle.FareCents(route.Km))));
            },
            Overlay = (em, points) =>
            {
                SeaplaneBase from = points.Count > 1 ? SeaBaseAt(em, points[0]) : null, to = from == null ? null : SeaBaseAt(em, points[1]);
                if (to == null || to.Id == from.Id) return null;
                HeliRoute route = SeaplaneSystem.RouteOf(em.World, new SeaplaneStop(from).Pad, new SeaplaneStop(to).Pad);
                var segments = new List<(float2, float2)>();
                for (int i = 1; i < route.Points.Count; i++)
                {
                    segments.Add((new float2(route.Points[i - 1].x, route.Points[i - 1].z), new float2(route.Points[i].x, route.Points[i].z)));
                }

                return segments;
            },
            OverlayHalfWidth = 6f,
            Make = (points, _) =>
            {
                EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
                return new AddSeaplaneLineCommand(typeId, SeaBaseAt(em, points[0])?.Id ?? 0, points.Count > 1 ? SeaBaseAt(em, points[1])?.Id ?? 0 : 0);
            },
            Result = c => c is AddSeaplaneLineCommand add && (add.Number > 0 || add.Reason != null)
                // TRANSLATORS: A seaplane line was opened. {0} is its number
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Seaplane line {0} is open.", add.Number)
                : null,
        };

        // ---------- Picking what is built ----------

        static PathToolSpec SeaNight() => PickSpec("transport.sea.night", Translations.Mark("Click a seaplane base to light its waterlanes for flights after dark, or to end them. A line flies by night when both its bases do."),
            (em, p) => SeaBaseAt(em, p) is SeaplaneBase b
                // TRANSLATORS: By the pointer over a seaplane base. {0} is its name
                ? (b.NightOps ? Translations.T("{0}: end the flights by night.", SeaBaseName(b)) : Translations.T("{0}: allow flights by night.", SeaBaseName(b)),
                    new SetSeaplaneBaseCommand(b.Id, b.Name, !b.NightOps, b.DesignAircraft))
                : (null, null),
            // TRANSLATORS: A seaplane base's setting was changed. Short text: keep the translation short too
            c => c is SetSeaplaneBaseCommand set && set.Done ? Translations.T("Changed.") : null);

        static PathToolSpec RemoveSeaPart() => PickSpec("transport.sea.remove", Translations.Mark("Click a part of a seaplane base to take it out. The base goes with its last part."),
            (em, p) => SeaplaneSystem.Of(em.World) is SeaplaneSystem system && SeaplaneParts.PartAt(system.Book, p.x, p.z, SeaPartPickMetres, out SeaplaneBase b, out AirportPart part)
                // TRANSLATORS: By the pointer over a part of a seaplane base. {0} is the part (a waterlane, a berth); {1} is the base's name
                ? (Translations.T("Take out the {0} of {1}.", SeaPartName(part.Kind), SeaBaseName(b)), new RemoveSeaplanePartCommand(b.Id, part.Id))
                : (null, null),
            // TRANSLATORS: A part of a seaplane base was taken out. Short text: keep the translation short too
            c => c is RemoveSeaplanePartCommand r && r.Removed ? Translations.T("Taken out.") : null);

        static PathToolSpec RemoveSeaBase() => PickSpec("transport.sea.close", Translations.Mark("Click a seaplane base to close it, with the lines that fly from it."),
            (em, p) => SeaBaseAt(em, p) is SeaplaneBase b
                // TRANSLATORS: By the pointer over a seaplane base. {0} is its name
                ? (Translations.T("Close {0} and its lines.", SeaBaseName(b)), new RemoveSeaplaneBaseCommand(b.Id))
                : (null, null),
            c => c is RemoveSeaplaneBaseCommand r && r.Removed ? Translations.T("The seaplane base is closed.") : null);

        static string SeaPartName(AirportPartKind kind)
        {
            switch (kind)
            {
                // TRANSLATORS: A part of a seaplane base: the strip of water planes land on. Used inside a sentence.
                case AirportPartKind.Waterlane: return Translations.T("waterlane");
                // TRANSLATORS: A part of a seaplane base: the channel planes taxi along on the water. Used inside a sentence.
                case AirportPartKind.TaxiChannel: return Translations.T("taxi channel");
                // TRANSLATORS: A part of a seaplane base: the round basin where planes turn. Used inside a sentence.
                case AirportPartKind.TurningBasin: return Translations.T("turning basin");
                // TRANSLATORS: A part of a seaplane base: the floating berth where one plane moors. Used inside a sentence.
                case AirportPartKind.FloatingBerth: return Translations.T("floating berth");
                // TRANSLATORS: A part of a seaplane base: the ramp amphibians climb ashore on. Used inside a sentence.
                case AirportPartKind.Ramp: return Translations.T("ramp");
                // TRANSLATORS: A part of a seaplane base: the floating dock with fuel pumps. Used inside a sentence.
                case AirportPartKind.FuelDock: return Translations.T("fuel dock");
                // TRANSLATORS: A part of a seaplane base: any of its buildings on the shore. Used inside a sentence.
                default: return Translations.T("building");
            }
        }
    }
}
