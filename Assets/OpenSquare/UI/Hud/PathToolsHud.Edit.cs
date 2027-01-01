using System;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rest of the click tools of issue #569: taking down, closing and
    /// removing what the build tools made, a wall's gates and repairs, a
    /// second deck on a bridge or tunnel, and the submenu rows that set the
    /// sizes (a wall's height, a quay's depth, a canal's width, depth and
    /// banks, which side of its runway an airport's terminal goes), within
    /// the limits the commands check (<see cref="WaterworksDesign"/>).
    /// </summary>
    public static partial class PathToolsHud
    {
        // ---------- Sizes, set in the submenus ----------

        static readonly float[] s_Heights = { 1f, 2f, 3f, 4f, 6f, 8f, WaterworksDesign.MaxLeveeHeightM };
        static readonly float[] s_QuayDepths = { 3f, 5f, 8f, 12f, 16f, WaterworksDesign.MaxBerthDepthM };
        static readonly float[] s_CanalWidths = { 2f, 4f, 8f, 12f, 20f, 40f };
        static readonly float[] s_CanalDepths = { 1f, 1.5f, 2.5f, 3.5f, 5f, 8f };

        static float s_WallHeightM = 2f;
        static float s_QuayDepthM = 5f;
        static bool s_RetainLeft = true;
        static float s_CanalWidthM = 12f;
        static float s_CanalDepthM = 3.5f;
        static bool s_CanalWalled = true;

        /// <summary>1: the terminal on the runway's right (seen along its heading); -1: on its left.</summary>
        static int s_AirportSide = 1;

        /// <summary>A flood wall's or levee's height over the ground, kept within its kind's limit.</summary>
        static float HeightFor(WallKind kind) => kind == WallKind.FloodWall
            ? Math.Min(s_WallHeightM, WaterworksDesign.MaxFloodWallHeightM)
            : Math.Min(s_WallHeightM, WaterworksDesign.MaxLeveeHeightM);

        static float NextOf(float[] steps, float now)
        {
            int i = Array.IndexOf(steps, now);
            return steps[(i + 1) % steps.Length];
        }

        /// <summary>A setting of the click tools, in the options card only while a tool that reads it is in hand: <see cref="WorksOptions"/> lists which do.</summary>
        static void WorksOption(string group, string row, int order, string id, [Localised] string name, IconKind icon, Func<string> value, Action select,
            Func<bool> selected = null) => HudRegistry.Register(new HudMenuOption
        {
            Id = id, Group = group, Row = row, Order = order, Name = name, Icon = icon, Value = value, Select = select, IsSelected = selected, Shown = WhileRead(id),
        });

        /// <summary>The tool every spec is on: what it has in hand decides which settings show.</summary>
        static PathTool s_InHand;

        /// <summary>
        /// Whether a tool that reads the option is in hand (issue #1719); throws for an option <see cref="WorksOptions"/>
        /// does not list. Asked every frame, so worked out again only when the tool changes.
        /// </summary>
        static Func<bool> WhileRead(string option)
        {
            WorksOptions.ToolsOf(option);
            PathToolSpec asked = null;
            bool reads = false;
            return () =>
            {
                PathToolSpec spec = s_InHand != null ? s_InHand.Spec : null;
                if (ReferenceEquals(spec, asked)) return reads;
                asked = spec;
                return reads = spec != null && WorksOptions.Reads(option, spec.Id);
            };
        }

        static void WaterworksOptions(string group)
        {
            WorksOption(group, "sizes", 300, "waterworks.option.height", "Height of flood walls and levees over the ground: click for the next",
                IconKind.Raise, () => DisplayUnits.Height(s_WallHeightM), () => s_WallHeightM = NextOf(s_Heights, s_WallHeightM));
            WorksOption(group, "sizes", 301, "waterworks.option.quay", "Depth of a quay's berth: click for the next",
                IconKind.Lower, () => DisplayUnits.Height(s_QuayDepthM), () => s_QuayDepthM = NextOf(s_QuayDepths, s_QuayDepthM));
            WorksOption(group, "sizes", 302, "waterworks.option.retain", "Retaining walls hold the high ground on the left of their line (lit) or the right",
                // TRANSLATORS: "left": A text in the path tools hud, beside the building icon. Short text: keep the translation short too | "right": A text in the path tools hud, beside the building icon. Short text: keep the translation short too
                IconKind.Building, () => s_RetainLeft ? Translations.T("left") : Translations.T("right"), () => s_RetainLeft = !s_RetainLeft, () => s_RetainLeft);
            WorksOption(group, "sizes", 303, "waterworks.option.width", "Width of a canal: click for the next",
                IconKind.Ruler, () => DisplayUnits.Length(s_CanalWidthM), () => s_CanalWidthM = NextOf(s_CanalWidths, s_CanalWidthM));
            WorksOption(group, "sizes", 304, "waterworks.option.depth", "Depth of a canal: click for the next",
                IconKind.Water, () => DisplayUnits.Height(s_CanalDepthM), () => s_CanalDepthM = NextOf(s_CanalDepths, s_CanalDepthM));
            WorksOption(group, "sizes", 305, "waterworks.option.banks", "Canal banks walled (lit) or of earth",
                // TRANSLATORS: "walled": A text in the path tools hud, beside the building icon. Short text: keep the translation short too | "earth": A text in the path tools hud, beside the building icon. Short text: keep the translation short too
                IconKind.Building, () => s_CanalWalled ? Translations.T("walled") : Translations.T("earth"), () => s_CanalWalled = !s_CanalWalled, () => s_CanalWalled);
        }

        static void AirportOptions(string group)
        {
            WorksOption(group, "airport", 400, "transport.airport.option.side", "An airport's terminal on the left of its runway (lit) or on its right",
                // TRANSLATORS: "left": A text in the path tools hud, beside the departures icon. Short text: keep the translation short too | "right": A text in the path tools hud, beside the departures icon. Short text: keep the translation short too
                IconKind.Departures, () => s_AirportSide < 0 ? Translations.T("left") : Translations.T("right"), () => s_AirportSide = -s_AirportSide, () => s_AirportSide < 0);
        }

        // ---------- Picking what is built ----------

        static PathToolSpec PickSpec(string id, [Localised] string instructions, Func<EntityManager, float3, (string, ISimCommand)> pick, Func<ISimCommand, string> result) => new PathToolSpec
        {
            Id = id, Instructions = instructions, Pick = pick, Result = result, HalfWidth = 4f,
        };

        /// <summary>Metres from a point to a line through the points (xs, zs); infinity with no line.</summary>
        static float DistanceTo(float[] xs, float[] zs, float2 p)
        {
            float best = float.PositiveInfinity;
            if (xs == null || zs == null) return best;
            int n = Math.Min(xs.Length, zs.Length);
            for (int i = 1; i < n; i++)
            {
                float2 a = new float2(xs[i - 1], zs[i - 1]), b = new float2(xs[i], zs[i]);
                float2 ab = b - a;
                float t = math.lengthsq(ab) < 1e-6f ? 0f : math.saturate(math.dot(p - a, ab) / math.lengthsq(ab));
                best = math.min(best, math.distance(p, a + t * ab));
            }

            return best;
        }

        static WaterWall WallNear(float3 p) => WaterworksSession.Current?.WallAt(p.x, p.z, 15f);

        /// <summary>As <see cref="PickSpec"/>, with a ring round what is in the way (issue #1808).</summary>
        static PathToolSpec GroundPickSpec(string id, [Localised] string instructions, Func<EntityManager, float3, (string, ISimCommand)> pick, Func<ISimCommand, string> result)
        {
            PathToolSpec spec = PickSpec(id, instructions, pick, result);
            spec.Overlay = (em, points) => InTheWayOutlines();
            spec.Precise = true; // the rings change with what is pointed at
            return spec;
        }

        static PathToolSpec RemoveWall() => GroundPickSpec("waterworks.remove.wall", Translations.Mark("Click a wall, levee or quay to remove it; the ground it held goes back to a slope."),
            (em, p) =>
            {
                if (!(WallNear(p) is WaterWall w)) return NoWork();
                if (InTheWay(em, "-" + w.Id, w.StateOwned, () => StandingOnGround.WallGone(em, MapSession.Current, WaterworksSession.Current, w)) is string stands) return (Translations.T(stands), null);
                // TRANSLATORS: A text in the path tools hud. {0} is the t; {1} is a value
                return (Translations.T("Remove {0} {1}.", Translations.T(WaterworksSession.KindName(w.Kind)), w.Id) + Cost(s_RelayCents) + RelayNote(), new RemoveWallCommand(w.Id));
            },
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveWallCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") + Cost(r.CostCents) : null);

        static PathToolSpec RemoveCanal() => GroundPickSpec("waterworks.remove.canal", Translations.Mark("Click a canal to fill it in."),
            (em, p) =>
            {
                if (!(WaterworksSession.Current?.CanalAt(p.x, p.z, 15f) is WaterCanal c)) return NoWork();
                if (InTheWay(em, "-" + c.Id, c.StateOwned, () => StandingOnGround.CanalGone(em, MapSession.Current, WaterworksSession.Current, c)) is string stands) return (Translations.T(stands), null);
                // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is a length
                return (Translations.T("Fill in canal {0}, {1} long.", c.Id, DisplayUnits.Length(c.LengthM)) + Cost(s_RelayCents) + RelayNote(), new RemoveCanalCommand(c.Id));
            },
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveCanalCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") + Cost(r.CostCents) : null);

        /// <summary>The canal tool's reshaping click (issue #571): the point of a dug canal's line nearest the click takes the sizes row's width and depth.</summary>
        static PathToolSpec ReshapeCanal() => GroundPickSpec("waterworks.canal.reshape",
            Translations.Mark("Click a canal: the width and depth of the sizes row there, the rest of it as it is; dug wider or deeper, or filled in at the edge."),
            (em, p) =>
            {
                if (!(WaterworksSession.Current?.CanalAt(p.x, p.z, 15f) is WaterCanal c)) return NoWork();
                (float[] widths, float[] depths) = Waterworks.WithPointProfile(c, p.x, p.z, s_CanalWidthM, s_CanalDepthM);
                CanalPlan plan = WaterworksSession.PlanReprofile(c.Id, widths, depths, Editor);
                if (plan == null) return (Translations.T("No map is open."), null);
                if (plan.Reason != null) return (Translations.T(plan.Reason), null);
                string shape = c.Id + "|" + string.Join("|", widths) + "|" + string.Join("|", depths);
                if (InTheWay(em, shape, c.StateOwned, () => StandingOnGround.CanalReshaped(em, MapSession.Current, c, plan)) is string stands) return (Translations.T(stands), null);
                // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is a length; {2} is a height; {3} is an amount of money
                return (Translations.T("Canal {0} {1} wide and {2} deep here, {3}.", c.Id, DisplayUnits.Length(s_CanalWidthM), DisplayUnits.Height(s_CanalDepthM),
                    Money(plan.CostCents + s_RelayCents)) + RelayNote(), new ReprofileCanalCommand(c.Id, widths, depths));
            },
            c => c is ReprofileCanalCommand r && (r.Plan != null || r.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the canal id
                ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Canal {0} is reshaped.", r.CanalId) + Cost(r.CostCents)
                : null);

        static WaterCanal CanalNear(float3 p) => WaterworksSession.Current?.CanalAt(p.x, p.z, 15f);

        static PathToolSpec AddGate()
        {
            PathToolSpec spec = PickSpec("waterworks.gate.add",
                // TRANSLATORS: A name or label in the path tools hud. {0} is a value
                Translations.Mark("Click a flood wall or levee where a gate {0} wide should go: a road or a river through it; or a canal, for stop gates across it."),
                (em, p) =>
                {
                    if (WallNear(p) is WaterWall w && w.Kind != WallKind.Retaining && w.Kind != WallKind.Quay)
                    {
                        // TRANSLATORS: A text in the path tools hud. {0} is the t; {1} is a value
                        return (Translations.T("A gate in {0} {1} here.", Translations.T(WaterworksSession.KindName(w.Kind)), w.Id), new FloodGateCommand(w.Id, p.xz, 10f));
                    }

                    // Canals (#569): stop gates across the channel, priced by its width and depth there.
                    if (CanalNear(p) is WaterCanal c)
                    {
                        if (Waterworks.CanalGateNear(c, p.x, p.z) >= 0) return (Translations.T("A gate already stands there."), null);
                        // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is an amount of money
                        return (Translations.T("Gates across canal {0} here, {1}.", c.Id, Money(c.StateOwned ? 0 : Waterworks.CanalGateCents(c, p.x, p.z))),
                            new CanalGateCommand(c.Id, p.xz));
                    }

                    return (null, null);
                },
                c => c is FloodGateCommand g && (g.GateIndex >= 0 || g.Reason != null)
                    // TRANSLATORS: A text in the path tools hud. {0} is the gate index
                    ? g.Reason != null ? Translations.T(g.Reason) : Translations.T("Gate {0} is built.", g.GateIndex + 1) + Cost(g.CostCents)
                    : c is CanalGateCommand cg && (cg.GateIndex >= 0 || cg.Reason != null)
                    // TRANSLATORS: A text in the path tools hud. {0} is the gate index
                    ? cg.Reason != null ? Translations.T(cg.Reason) : Translations.T("Gate {0} is built.", cg.GateIndex + 1) + Cost(cg.CostCents)
                    : null);
            spec.InstructionValues = () => new object[] { DisplayUnits.Height(10) };
            return spec;
        }

        static PathToolSpec SwitchGates() => PickSpec("waterworks.gate.switch", Translations.Mark("Click a wall or canal with gates: closes them all when any is open, else opens them."),
            (em, p) =>
            {
                if (WallNear(p) is WaterWall w && w.Gates.Count > 0)
                {
                    bool anyOpen = false;
                    foreach (WallGate g in w.Gates) anyOpen |= !g.Closed;
                    return anyOpen
                        // TRANSLATORS: A text in the path tools hud. {0} is a value
                        ? (Translations.T("Close the gates of wall {0}.", w.Id), new FloodGateCommand(w.Id, -1, true))
                        // TRANSLATORS: A text in the path tools hud. {0} is a value
                        : (Translations.T("Open the gates of wall {0}.", w.Id), new FloodGateCommand(w.Id, -1, false));
                }

                if (CanalNear(p) is WaterCanal c && c.Gates.Count > 0)
                {
                    bool anyOpen = false;
                    foreach (CanalGate g in c.Gates) anyOpen |= !g.Closed;
                    return anyOpen
                        // TRANSLATORS: A text in the path tools hud. {0} is a value
                        ? (Translations.T("Close the gates of canal {0}: nothing runs along it and no boat passes.", c.Id), new CanalGateCommand(c.Id, -1, true))
                        // TRANSLATORS: A text in the path tools hud. {0} is a value
                        : (Translations.T("Open the gates of canal {0}.", c.Id), new CanalGateCommand(c.Id, -1, false));
                }

                return (null, null);
            },
            c => c is FloodGateCommand g && g.Reason != null ? Translations.T(g.Reason)
                : c is CanalGateCommand cg && cg.Reason != null ? Translations.T(cg.Reason) : null);

        static PathToolSpec RepairWall() => PickSpec("waterworks.repair", Translations.Mark("Click a breached wall, levee or canal to repair it."),
            (em, p) =>
            {
                if (WallNear(p) is WaterWall w)
                {
                    // TRANSLATORS: A text in the path tools hud. {0} is a value
                    if (!w.Breached) return (Translations.T("Wall {0} is whole.", w.Id), null);
                    // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is an amount of money
                    return (Translations.T("Repair wall {0} for {1}.", w.Id, Money(Waterworks.RepairCents(w))), new RepairWallCommand(w.Id));
                }

                if (CanalNear(p) is WaterCanal c)
                {
                    // TRANSLATORS: A text in the path tools hud. {0} is a value
                    if (!c.Breached) return (Translations.T("Canal {0} is whole.", c.Id), null);
                    // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is an amount of money
                    return (Translations.T("Repair canal {0} for {1}.", c.Id, Money(Waterworks.CanalRepairCents(c))), new RepairCanalCommand(c.Id));
                }

                return (null, null);
            },
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RepairWallCommand r && (r.Reason != null || r.CostCents > 0) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Repaired.") + Cost(r.CostCents)
                // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
                : c is RepairCanalCommand rc && (rc.Reason != null || rc.Repaired) ? rc.Reason != null ? Translations.T(rc.Reason) : Translations.T("Repaired.") + Cost(rc.CostCents)
                : null);

        static PathToolSpec RemovePipeline() => PickSpec("economy.oil.remove", Translations.Mark("Click an oil pipeline to take that stretch out."),
            (em, p) => OilPipelineSession.Current?.At(new MapPoint((int)p.x, (int)p.z)) is PipelineSegment s
                // TRANSLATORS: A text in the path tools hud. {0} is a value; {1} is the label; {2} is a length
                ? (Translations.T("Take out pipeline {0}: {1}, {2}.", s.Id, s.Type.Label, DisplayUnits.Length(s.LengthM)), new RemoveOilPipelineCommand(s.Id))
                : (null, null),
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveOilPipelineCommand r && (r.Removed != 0 || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") : null);

        static PathToolSpec RemoveIrrigation() => PickSpec("water.irrigation.remove", Translations.Mark("Click an irrigation canal to remove its scheme."),
            (em, p) =>
            {
                IrrigationWorks works = IrrigationSession.Current;
                IrrigationScheme best = null;
                float bestM = 15f;
                if (works != null)
                {
                    foreach (IrrigationScheme s in works.Schemes)
                    {
                        float d = DistanceTo(s.Xs, s.Zs, p.xz);
                        if (d <= bestM)
                        {
                            bestM = d;
                            best = s;
                        }
                    }
                }

                // TRANSLATORS: A text in the path tools hud. {0} is the best
                return best != null ? (Translations.T("Remove irrigation scheme {0}.", best.Id), new RemoveIrrigationCommand(best.Id)) : ((string, ISimCommand))(null, null);
            },
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveIrrigationCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") : null);

        static PathToolSpec RemoveMonorail() => PickSpec("transport.monorail.remove", Translations.Mark("Click a monorail's beam or station to take the line down, or a depot's yard or ramp to take the depot down."),
            (em, p) => MonorailDepotEditor.DepotNear(em, p, 10f) is int depot && depot > 0
                // TRANSLATORS: Mouse-over of the monorail removal tool on a depot (#1145). {0} is the depot's number
                ? (Translations.T("Take down monorail depot {0}.", depot), (ISimCommand)new RemoveMonorailDepotCommand(depot))   // #1145
                : MonorailEditor.LineNear(em, p, 25f) is int n && n > 0
                ? MonorailEditor.RemoveRefusal(em, n) is string refused
                    ? (Translations.T(refused), (ISimCommand)null)   // another line starts on its beams (#1145): said before the click
                    // TRANSLATORS: A text in the path tools hud. {0} is a value
                    : (Translations.T("Take down monorail {0}.", n), new RemoveMonorailLineCommand(n))
                : (null, null),
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveMonorailDepotCommand d ? d.Removed ? Translations.T("Removed.") : null
                : c is RemoveMonorailLineCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") : null);

        /// <summary>How near a funicular's track a click must be to take it up, metres.</summary>
        const float FunicularPickMetres = 20f;

        static PathToolSpec RemoveFunicular() => PickSpec("transport.funicular.remove", Translations.Mark("Click a funicular's track or station to take it up."),
            (em, p) => FunicularLines.Find(em, p, FunicularPickMetres) is Entity e && e != Entity.Null
                // TRANSLATORS: A text in the path tools hud. {0} is the funicular
                ? (Translations.T("Take up funicular {0}.", em.GetComponentData<Funicular>(e).Number), new RemoveFunicularCommand(p, FunicularPickMetres))
                : (null, null),
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveFunicularCommand r && r.Removed != null ? Translations.T("Removed.") : null);

        static PathToolSpec RemoveLift() => PickSpec("transport.lift.remove", Translations.Mark("Click a street lift to take it down."),
            (em, p) => StreetLiftEditor.Find(em, p, 20f) != Entity.Null
                ? (Translations.T("Take down this street lift."), new RemoveStreetLiftCommand(p, 20f))
                : (null, null),
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveStreetLiftCommand r && r.Removed != null ? Translations.T("Removed.") : null);

        static PathToolSpec CloseAirport() => PickSpec("transport.airport.remove", Translations.Mark("Click an airport to close it."),
            (em, p) => AirportEditor.Book(em).FindAt(p.x, p.z) != null
                ? (Translations.T("Close this airport."), new RemoveAirportCommand(p.xz))
                : (null, null),
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveAirportCommand r && r.Removed != null ? Translations.T("Closed.") : null);

        // ---------- A second deck ----------

        static PathToolSpec Deck(StructureLevel level, bool left) => PickSpec("road.deck." + level.ToString().ToLowerInvariant() + (left ? ".left" : string.Empty),
            Translations.Mark("Click a bridge or tunnel to add a deck in the road tool's cross-section: the price is its paving and its share of the structure."),
            (em, p) =>
            {
                CrossSection section = RoadTool.Section;
                if (section == null) return (Translations.T("Choose a road or railway in the road tool first."), null);
                Entity segment = RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _);
                if (segment == Entity.Null) return (null, null);
                if (RoadNetworkEditor.IsCarriedDeck(em, segment, out _)) return (Translations.T("A deck carried by another structure does not carry one in turn."), null);
                if (!RoadNetworkEditor.StructureRange(em, segment, out float t0, out float t1, out bool tunnel)) return (Translations.T("There is no bridge or tunnel there to carry it."), null);
                if (tunnel && level != StructureLevel.Beside) return (Translations.T("This structure cannot carry a deck there."), null);
                float metres = (t1 - t0) * em.GetComponentData<RoadSegment>(segment).Length;
                // The deck drawn in the road tool's preview, as the command would add it (worked out again only when the structure or the section changes).
                RoadNetworkEditor.ShareOutcome plan = PlannedDeck(em, segment, section, level, left);
                if (plan.HasLine) RoadTool.ShowDeck(plan.Line, section.HalfWidth, plan.Problem == ShareProblem.None);
                if (plan.Problem != ShareProblem.None && AddStructureDeckCommand.Why(plan.Problem) is string why) return (Translations.T(why), null);
                string where = level switch
                {
                    // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
                    StructureLevel.Below => Translations.T("below"),
                    // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
                    StructureLevel.Above => Translations.T("above"),
                    _ => left ? Translations.T("beside, on the left") : Translations.T("beside, on the right"),
                };
                long price = AddStructureDeckCommand.PriceCents(section, plan);
                if (plan.Length > 0.0) metres = (float)plan.Length;
                int days = Core.Setup.ConstructionSpeeds.NowDays(plan.Days);
                string name = Translations.T(section.Name ?? string.Empty);
                // TRANSLATORS: A second deck on a bridge or in a tunnel, by the cursor. {0} is a kind of road or railway; {1} is where it goes: below, above or beside; {2} is a length; {3} is an amount of money; {4} is a number of days
                return (days > 0 ? Translations.T("{0} {1}, {2}: {3}, {4} days.", name, where, DisplayUnits.Length(metres), Money(price), days)
                        // TRANSLATORS: A second deck on a bridge or in a tunnel, by the cursor. {0} is a kind of road or railway; {1} is where it goes: below, above or beside; {2} is a length; {3} is an amount of money
                        : Translations.T("{0} {1}, {2}: {3}.", name, where, DisplayUnits.Length(metres), Money(price)),
                    new AddStructureDeckCommand(p, section, level, left));
            },
            c => c is AddStructureDeckCommand d && (d.Outcome.Built || d.Reason != null)
                ? d.Reason != null ? Translations.T(d.Reason) : Translations.T("The deck is built.")
                : null);

        // The last deck planned for the preview, kept while the cursor stays on the same structure with the same choice.
        static Entity s_DeckHost;
        static CrossSection s_DeckSection;
        static StructureLevel s_DeckLevel;
        static bool s_DeckLeft;
        static uint s_DeckVersion;
        static RoadNetworkEditor.ShareOutcome s_DeckPlan;

        static RoadNetworkEditor.ShareOutcome PlannedDeck(EntityManager em, Entity host, CrossSection section, StructureLevel level, bool left)
        {
            uint version = RoadNetworkEditor.GetVersion(em);
            if (host != s_DeckHost || !ReferenceEquals(section, s_DeckSection) || level != s_DeckLevel || left != s_DeckLeft || version != s_DeckVersion)
            {
                s_DeckHost = host;
                s_DeckSection = section;
                s_DeckLevel = level;
                s_DeckLeft = left;
                s_DeckVersion = version;
                s_DeckPlan = RoadNetworkEditor.PlanDeck(em, host, section, level, left);
            }

            return s_DeckPlan;
        }
    }
}
