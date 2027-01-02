using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// Tunnels of lines that are not roads or tracks (#1679): monorails and funiculars through a hill, by an option of
    /// their tools, and canal tunnels with a tool of their own. The commands and checks are those of the console.
    /// </summary>
    public static partial class PathToolsHud
    {
        /// <summary>A monorail's dive under the lowest ground between two stations; a funicular's stations below the ground.</summary>
        static readonly float[] s_LineDepths = { 0f, 5f, 10f, 15f, 20f, 30f, 45f, MonorailTunnels.DeepestDive };

        /// <summary>What the last check of a monorail, funicular or canal tunnel found below ground in its way (#2006), for the tool to mark; null for nothing.</summary>
        static List<InTheWay> s_LineBlocking;

        static bool s_LineTunnel, s_StationBelow;
        static float s_LineDepthM;
        static int s_TunnelBoat = CanalTunnels.FirstClass;
        static bool s_TunnelTwoWay, s_TunnelTowpath;

        /// <summary>What is picked for the tunnels of the next monorail, funicular or canal (#1763).</summary>
        static LineTunnelWish s_LineWish;

        /// <summary>How steep a monorail's ways down may be picked, in hundredths of the steepest it climbs; 0 for that.</summary>
        static readonly byte[] s_Ramps = { 0, 75, 50, 25 };

        /// <summary>Which ends the row of entrances sets: 0 both, 1 where drawing starts, 2 where it ends.</summary>
        static int s_LineEnd;

        static PathTool s_LineTool;

        /// <summary>The choices the line in hand can have (<see cref="LineTunnelOffers.Fitting"/>): only a monorail has twin or service bores, a flat arch is blasted, and a canal carries no lines.</summary>
        static LineTunnelWish WishFor(TunnelUse use) => LineTunnelOffers.Fitting(use, s_LineWish, layout => LineBores(use, layout));

        /// <summary>The same for the tool in hand; all of them while it digs no tunnel.</summary>
        static LineTunnelWish WishInHand(PathTool tool) => LineUse(tool) is TunnelUse use ? WishFor(use) : s_LineWish;

        /// <summary>The bores of the line in hand, or null while there is none.</summary>
        static TunnelDesigner.SectionFor LineBores(TunnelUse use, TunnelLayout layout)
        {
            if (use == TunnelUse.Canal) return CanalTunnels.Bore(s_TunnelBoat, s_TunnelTwoWay, s_TunnelTowpath);
            if (s_LineTool?.Spec == null) return null;
            if (use == TunnelUse.Funicular) return Funiculars.Type(LineType(s_LineTool)) is FunicularType funicular ? FunicularTunnels.Bore(funicular) : null;
            return MonorailCatalog.Type(LineType(s_LineTool)) is MonorailType monorail ? MonorailTunnels.Bore(monorail, layout) : null;
        }

        /// <summary>What a click on the map keeps (<see cref="PathToolSpec.Value"/>): how deep the line runs to it, and how deep a station there lies; NaN above ground.</summary>
        static float2 LineValue() => new float2(s_LineTunnel ? s_LineDepthM : float.NaN, s_LineTunnel && s_StationBelow ? s_LineDepthM : float.NaN);

        static float2 ValueAt(int point) =>
            s_LineTool != null && point < s_LineTool.Values.Count ? s_LineTool.Values[point] : LineValue();

        /// <summary>
        /// For each pair of a monorail's stations how deep it dives, as chosen when the second of them was clicked; null for a
        /// line above ground.
        /// </summary>
        static IReadOnlyList<float> MonorailDepths(IReadOnlyList<float3> points, IReadOnlyList<bool> stops) => Of(points, stops, i => ValueAt(i).x, fromSecond: true);

        /// <summary>
        /// How deep each of a monorail's stations lies; null for all of them above ground. The turning loops of a suspended
        /// line's ends stand in the open, so its first and last do.
        /// </summary>
        static IReadOnlyList<float> MonorailStationDepths(MonorailType type, IReadOnlyList<float3> points, IReadOnlyList<bool> stops)
        {
            int first = -1, last = -1;
            for (int i = 0; i < points.Count; i++)
            {
                if (stops != null && i < stops.Count && !stops[i]) continue;
                if (first < 0) first = i;
                last = i;
            }

            return Of(points, stops, i => type.Suspended && (i == first || i == last) ? float.NaN : ValueAt(i).y, fromSecond: false);
        }

        static IReadOnlyList<float> Of(IReadOnlyList<float3> points, IReadOnlyList<bool> stops, System.Func<int, float> depth, bool fromSecond)
        {
            var depths = new List<float>();
            bool any = false, skip = fromSecond;
            for (int i = 0; i < points.Count; i++)
            {
                if (stops != null && i < stops.Count && !stops[i]) continue;
                if (skip)
                {
                    skip = false;
                    continue;
                }

                depths.Add(depth(i));
                any |= !float.IsNaN(depths[depths.Count - 1]);
            }

            return any ? depths : null;
        }

        /// <summary>
        /// How deep a funicular lies at its stations and bends, as chosen when each was clicked: one even grade past a bend
        /// that keeps to the depth on both sides of it. Nothing for a street funicular, which follows its street.
        /// </summary>
        static FunicularDig FunicularDepth(FunicularType type, int points)
        {
            bool any = false;
            var depths = new float[points];
            for (int i = 0; i < points; i++)
            {
                float d = ValueAt(i).x;
                any |= !float.IsNaN(d);
                depths[i] = float.IsNaN(d) ? 0f : d;
            }

            if (!any || type == null || type.Street) return default;
            var bends = new float[math.max(0, points - 2)];
            bool grades = false;
            for (int i = 1; i + 1 < points; i++)
            {
                bool even = depths[i] == depths[i - 1] && depths[i] == depths[i + 1];
                bends[i - 1] = even ? float.NaN : depths[i];
                grades |= !even;
            }

            return new FunicularDig { Tunnel = true, BottomDepth = depths[0], TopDepth = depths[points - 1], BendDepths = grades ? bends : null };
        }

        /// <summary>What a line's tunnels add to the sentence with its price, or nothing.</summary>
        static string TunnelQuote(LineTunnelPlan plan, long cents) => plan == null || plan.Length <= 0f ? string.Empty
            // TRANSLATORS: Added to the price of a monorail or funicular that runs through a hill. {0} is the length in tunnel; {1} the deepest it runs below the ground; {2} an amount of money, part of the price before; {3} a number of days
            : " " + Translations.T("{0} of it in tunnel, up to {1} deep, for {2}; {3} days to dig.", DisplayUnits.Length(plan.Length), DisplayUnits.Length(plan.Deepest), Money(cents), plan.Days);

        /// <summary>What the line tool in hand would dig, or null for a tool that digs none: a street funicular follows its street.</summary>
        static TunnelUse? LineUse(PathTool tool)
        {
            if (tool.Spec == null) return null;
            if (tool.Is(CanalTunnelTool)) return TunnelUse.Canal;
            if (Funiculars.Type(LineType(tool)) is FunicularType funicular) return funicular.Street ? (TunnelUse?)null : TunnelUse.Funicular;
            return MonorailCatalog.Type(LineType(tool)) != null ? TunnelUse.Monorail : (TunnelUse?)null;
        }

        static void LineTunnelOptions(string group, PathTool tool)
        {
            s_LineTool = tool;
            bool Shown() => LineUse(tool) is TunnelUse use && use != TunnelUse.Canal;
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.tunnel", Group = group, Row = "line-tunnel", Order = 401, LucideIcon = "train-front-tunnel",
                // TRANSLATORS: A choice of the monorail and funicular tools, shown on mouse-over; it can be changed between two clicks on the map
                Name = "From here on the line runs through hills in tunnels (lit) or follows the ground",
                IsSelected = () => s_LineTunnel, Select = () => Change(tool, () => s_LineTunnel = !s_LineTunnel), Shown = Shown,
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.depth", Group = group, Row = "line-tunnel", Order = 402, Icon = IconKind.Lower,
                // TRANSLATORS: A choice of the monorail and funicular tools, shown on mouse-over; the player changes it between two clicks on the map to have another depth on the next stretch
                Name = "How deep it runs up to the next click: a monorail under the lowest ground on the way, a funicular at that station or bend. Click for the next",
                Value = () => DisplayUnits.Length(s_LineDepthM), Select = () => Change(tool, () => s_LineDepthM = NextOf(s_LineDepths, s_LineDepthM)), Shown = () => s_LineTunnel && Shown(),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.stations", Group = group, Row = "line-tunnel", Order = 403, Icon = IconKind.Underground,
                // TRANSLATORS: A choice of the monorail tool, shown on mouse-over; it can be changed between two clicks on the map
                Name = "The next stations of the monorail lie below ground (lit) or stand above it",
                IsSelected = () => s_StationBelow, Select = () => Change(tool, () => s_StationBelow = !s_StationBelow),
                Shown = () => s_LineTunnel && LineUse(tool) == TunnelUse.Monorail,
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.ramp", Group = group, Row = "line-tunnel", Order = 403, LucideIcon = "chevron-down",
                // TRANSLATORS: A choice of the monorail tool, shown on mouse-over; beside it stands the grade, such as "6%"
                Name = "How steep the monorail runs down into the ground and up again, at most. Click for the next",
                Value = () => MonorailCatalog.Type(LineType(tool)) is MonorailType type ? DisplayUnits.Permille((int)math.round(type.MaxGradient * s_LineWish.RampShare * 1000f)) : string.Empty,
                Select = () => Change(tool, () => s_LineWish.Ramp = s_Ramps[(System.Array.IndexOf(s_Ramps, s_LineWish.Ramp) + 1) % s_Ramps.Length]),
                Shown = () => s_LineTunnel && LineUse(tool) == TunnelUse.Monorail,
            });
            TunnelChoices("transport.line.", group, 404, tool, () => s_LineTunnel && Shown(), canal: false);
        }

        static void Change(PathTool tool, System.Action choice)
        {
            choice();
            tool.Recheck();
        }

        /// <summary>
        /// The rows for how the tunnels of a monorail, a funicular or a canal are dug, their bores and entrances, what they carry
        /// and walls along their cuttings (#1763), as the roads menu has them; only the choices the line in hand can have.
        /// </summary>
        static void TunnelChoices(string prefix, string group, int order, PathTool tool, System.Func<bool> shown, bool canal)
        {
            void Option(string id, string row, int at, [Localised] string name, string lucide, System.Func<bool> selected, System.Action select, System.Func<bool> fits = null,
                System.Func<string> value = null, System.Func<string> refusal = null) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + id, Group = group, Row = prefix + row, Refusal = refusal, Order = order + at, Name = name, LucideIcon = lucide, Value = value,
                    IsSelected = selected, Select = () => Change(tool, select), Shown = () => shown() && (fits == null || fits()),
                });
            bool Monorail() => LineUse(tool) == TunnelUse.Monorail;

            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over: how they are dug
            Option("dig.auto", "dig", 1, "Dug by the method the ground suggests", "gem", () => s_LineWish.Dig == 0, () => s_LineWish.Dig = 0);
            foreach (DigMethod each in LineTunnelWish.Methods)
            {
                DigMethod method = each;
                Option("dig." + method.ToString().ToLowerInvariant(), "dig", 1, DigPlanner.Name(method), MethodIcon(method),
                    () => s_LineWish.Method == method, () => s_LineWish.Dig = LineTunnelWish.DigOf(method), refusal: () => Hud.DigRefusal(method));
            }

            // A form the method picked cannot dig is grey, saying why; one picked before the method waits for one that can.
            void Form(string id, [Localised] string name, string lucide, TunnelLayout layout, TunnelForm form, System.Func<bool> fits, string count = null) =>
                Option("bores." + id, "bores", 2, name, lucide, () => WishInHand(tool).Layout == layout && WishInHand(tool).Form == form,
                    () => (s_LineWish.Layout, s_LineWish.Form) = (layout, form), fits, count == null ? (System.Func<string>)null : () => count,
                    () => LineUse(tool) is TunnelUse use ? Hud.Kept(prefix + "bores." + id + tool.Spec.Id, () => LineTunnelOffers.FormRefusal(use, form, s_LineWish.Method, LineBores(use, layout))) : null);
            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over: how many bores, and of what shape
            Form("auto", "Bores as the tunnel rules suggest", "sparkles", TunnelLayout.Auto, TunnelForm.Auto, null);
            Form("arch", "Tunnel form: one wide flat arch, blasted in rock", "unfold-horizontal", TunnelLayout.SingleBore, TunnelForm.FlatArch, null);
            if (!canal)
            {
                // TRANSLATORS: A choice for the tunnels of a monorail, shown on mouse-over
                Form("one", "One bore for both ways", "circle", TunnelLayout.SingleBore, TunnelForm.Plain, Monorail, "1");
                // TRANSLATORS: A choice for the tunnels of a monorail, shown on mouse-over
                Form("twin", "Twin bores, one for each way", "circle", TunnelLayout.TwinBore, TunnelForm.Plain, Monorail, "2");
                Form("service", "Tunnel form: a service bore beside the others, for rescue and maintenance", "circle-dot", TunnelLayout.TwinBore, TunnelForm.ServiceBore, Monorail);
            }

            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over
            Option("end", "entrance", 3, "Which entrances the choices beside set: both, the first or the last. Click for the next", "arrow-left-right", null, () => s_LineEnd = (s_LineEnd + 1) % 3, null,
                // TRANSLATORS: Beside the choice of tunnel entrances: they are set at both ends. Short text: keep the translation short too
                () => s_LineEnd == 0 ? Translations.T("both") : s_LineEnd.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (TunnelPortalKind each in LineTunnelWish.Entrances(canal ? TunnelUse.Canal : TunnelUse.Monorail))
            {
                TunnelPortalKind kind = each;
                Option("entrance." + kind.ToString().ToLowerInvariant(), "entrance", 4, TunnelPortals.Name(kind), Hud.EntranceIcon(kind),
                    () => (s_LineEnd == 2 || s_LineWish.PortalStart == kind) && (s_LineEnd == 1 || s_LineWish.PortalEnd == kind),
                    () =>
                    {
                        if (s_LineEnd != 2) s_LineWish.PortalStart = kind;
                        if (s_LineEnd != 1) s_LineWish.PortalEnd = kind;
                    },
                    () => LineUse(tool) is TunnelUse use && TunnelPortals.Allows(use, kind));
            }

            void Mouth(string id, [Localised] string name, MouthApproach approach) =>
                Option("mouth." + id, "mouth", 5, name, Hud.ApproachIcon(approach),
                    () => (s_LineEnd == 2 || s_LineWish.ApproachStart == approach) && (s_LineEnd == 1 || s_LineWish.ApproachEnd == approach),
                    () =>
                    {
                        if (s_LineEnd != 2) s_LineWish.ApproachStart = approach;
                        if (s_LineEnd != 1) s_LineWish.ApproachEnd = approach;
                    });
            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over: the game picks a cutting or an entrance straight in the slope
            Mouth("auto", "Way to the tunnel entrance: as the ground suggests", MouthApproach.Auto);
            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over. A cutting is a trench dug into the ground for the line
            Mouth("cutting", "Way to the tunnel entrance: down a cutting", MouthApproach.Cutting);
            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over: on the level into the slope of a hill or a cliff
            Mouth("straight", "Way to the tunnel entrance: straight into the hillside, without a cutting", MouthApproach.Straight);

            // TRANSLATORS: A choice for the tunnels of a monorail, a funicular or a canal, shown on mouse-over: the open way down to an entrance has walls at its sides, which take less land and cost more
            Option("walls", "entrance", 5, "The cuttings to the entrances stand between retaining walls (lit) or slope", "brick-wall", () => s_LineWish.Walls, () => s_LineWish.Walls = !s_LineWish.Walls);
            if (canal) return;
            for (int i = 0; i < BoreLines.All.Length; i++)
            {
                BoreLine line = BoreLines.All[i];
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "carry." + BoreLines.Key(line).Replace('_', '-'), Group = group, Row = prefix + "lines", Order = order + 6 + i, Name = Hud.TunnelLineName(line),
                    LucideIcon = BoreLines.Icon(line), IsSelected = () => s_LineWish.Lines.Has(line),
                    Select = () => Change(tool, () => s_LineWish.Lines = s_LineWish.Lines.Chosen(line, !s_LineWish.Lines.Has(line))),
                    Price = () => HudPrice.PerKm(LineTunnelLines.LayCents(BoreLineSet.None.With(line), 1000.0)),
                    Refusal = () =>
                    {
                        World world = World.DefaultGameObjectInjectionWorld;
                        if (world == null || !world.IsCreated) return null;
                        if (LineTunnels.LineRefusal(world.EntityManager, line, Editor, false) is string kept) return kept;
                        // One without a place in these bores is grey too, by the planner's own rule (#1763).
                        return LineUse(tool) is TunnelUse use ? Hud.Kept(prefix + "carry." + line + tool.Spec.Id, () =>
                        {
                            LineTunnelWish wish = WishFor(use);
                            return LineTunnelOffers.LineRefusal(use, wish, line, LineBores(use, wish.Layout));
                        }) : null;
                    },
                    Shown = () => shown() && BoreLines.Offered(line),
                });
            }
        }

        static string MethodIcon(DigMethod method) => method switch
        {
            DigMethod.CutAndCover => "shovel",
            DigMethod.TunnelBoring => "cog",
            DigMethod.DrillAndBlast => "pickaxe",
            _ => "waves",
        };

        /// <summary>Clicks along a tunnel that widen it for a stop or for rescue platforms (#1679).</summary>
        static void TunnelPlatformTools(string group, PathToolAdder add)
        {
            add(TunnelPlatforms("transport.tunnel.stop", TunnelHallKind.StopLanes, Translations.Mark("Click over a road, bus or tram tunnel to widen it for a stop.")), group, 46,
                "Stop in a tunnel, in the lane", IconKind.Underground);
            add(TunnelPlatforms("transport.tunnel.bays", TunnelHallKind.StopBays, Translations.Mark("Click over a road or bus tunnel to widen it for a stop with bays, clear of the traffic.")), group, 46,
                "Bus stop in a tunnel, with bays", IconKind.Underground);
            add(TunnelPlatforms("transport.tunnel.rescue", TunnelHallKind.Rescue, Translations.Mark("Click over a very long railway tunnel to build rescue platforms, where a burning train stops and people leave.")), group, 46,
                "Rescue platforms in a long railway tunnel", IconKind.Warning);
        }

        delegate void PathToolAdder(PathToolSpec spec, string group, int order, [Localised] string name, IconKind icon, string feature = null);

        static PathToolSpec TunnelPlatforms(string id, TunnelHallKind kind, [Localised] string instructions) => PickSpec(id, instructions,
            (em, p) =>
            {
                TunnelHallEditor.Site site = BuildTunnelPlatformsCommand.PlanAt(em, p, kind, 0f, null, OpenSquare.Core.GameSession.TerraformContext);
                if (!site.Valid) return (site.Problem == null ? null : Translations.T(site.Problem), null);
                // Rescue platforms in a company's railway tunnel are its team's to order (#1414).
                if (kind == TunnelHallKind.Rescue && TunnelOwner.Of(em, site.Segment).Refusal(OpenSquare.Core.Politics.GovernanceSession.LocalPlayer) is { } whose) return (whose, null);
                // TRANSLATORS: By the cursor over a tunnel that can be widened for platforms. {0} is their length; {1} and {3} are amounts of money, {3} a year; {2} is a number of days
                return (Translations.T("Platforms {0} long: {1}, {2} days of works, {3} a year to keep.", DisplayUnits.Length(site.Plan.Shape.Length), Money(site.TotalCents),
                    site.Plan.Days, Money(site.Plan.UpkeepPerYearCents)), new BuildTunnelPlatformsCommand(p, kind));
            },
            c => c is BuildTunnelPlatformsCommand b && (b.Built || b.Reason != null)
                ? b.Reason != null ? Translations.T(b.Reason) : Translations.T("The platforms are being built.") + Cost(b.CostCents)
                : null);

        const string TransportPrefix = "transport.";

        /// <summary>The content id of the line the tool in hand builds.</summary>
        static string LineType(PathTool tool) =>
            tool.Spec.Id.StartsWith(TransportPrefix, System.StringComparison.Ordinal) ? tool.Spec.Id.Substring(TransportPrefix.Length) : string.Empty;

        // ---------- Canal tunnels ----------

        const string CanalTunnelTool = "waterworks.canal.tunnel";

        static void CanalTunnelOptions(string group, PathTool tool)
        {
            bool Shown() => tool.Is(CanalTunnelTool);
            TunnelChoices("waterworks.tunnel.", group, 313, tool, Shown, canal: true);
            void Option(string id, int order, [Localised] string name, IconKind icon, System.Func<string> value, System.Func<bool> selected, System.Action select) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = group, Row = "canal-tunnel", Order = order, Name = name, Icon = icon, Value = value, IsSelected = selected, Select = () => Change(tool, select), Shown = Shown,
                });
            Option("waterworks.tunnel.boat", 310, "The widest boats the canal tunnel takes: click for the next", IconKind.Ferry,
                () => DisplayUnits.Height(TunnelLineProfiles.CanalBoats[s_TunnelBoat].Beam), null,
                () => s_TunnelBoat = CanalTunnels.IsClass(s_TunnelBoat + 1) ? s_TunnelBoat + 1 : CanalTunnels.FirstClass);
            Option("waterworks.tunnel.twoway", 311, "Boats pass each other in the canal tunnel (lit) or take turns", IconKind.SwitchView, null,
                () => s_TunnelTwoWay, () => s_TunnelTwoWay = !s_TunnelTwoWay);
            Option("waterworks.tunnel.towpath", 312, "A path beside the water in the canal tunnel", IconKind.Residents, null,
                () => s_TunnelTowpath, () => s_TunnelTowpath = !s_TunnelTowpath);
        }

        static PathToolSpec CanalTunnel() => new PathToolSpec
        {
            Id = CanalTunnelTool,
            MaxPoints = CanalTunnels.MaxPoints,
            HalfWidth = 6f,
            Instructions = Translations.Mark("Click the water on one side of a hill, then the water on the other side at the same height, with points between to bend it; Enter digs the canal tunnel."),
            Blocking = () => s_LineBlocking,
            Check = (em, points, _) =>
            {
                string reason = CanalTunnelLines.Check(em, Line(points), s_TunnelBoat, s_TunnelTwoWay, s_TunnelTowpath, out LineTunnelPlan plan, out float _, out long cents, WishFor(TunnelUse.Canal));
                s_LineBlocking = plan?.Blocking;
                if (reason != null) return (reason, null);
                // TRANSLATORS: The price of a tunnel for boats, by the cursor. {0} is its length; {1} the deepest it runs below the ground; {2} an amount of money; {3} a number of days
                return (null, Translations.T("{0} of canal tunnel, up to {1} deep, {2}; {3} days to dig.", DisplayUnits.Length(plan.Length), DisplayUnits.Length(plan.Deepest), Money(cents), plan.Days));
            },
            Make = (points, _) => new DigCanalTunnelCommand(Line(points), s_TunnelBoat, s_TunnelTwoWay, s_TunnelTowpath, Editor, WishFor(TunnelUse.Canal)),
            Result = c => c is DigCanalTunnelCommand dig && (dig.Built > 0 || dig.Reason != null)
                // TRANSLATORS: A message after a tunnel for boats is ordered. {0} is its number
                ? dig.Reason != null ? Translations.T(dig.Reason) : Translations.T("Canal tunnel {0} is being dug.", dig.Built) + Cost(dig.CostCents)
                : null,
        };

        static PathToolSpec RemoveCanalTunnel() => PickSpec("waterworks.remove.canal-tunnel", Translations.Mark("Click over a canal tunnel to fill it in."),
            (em, p) =>
            {
                int number = 0;
                float best = 25f;
                foreach ((Entity e, CanalTunnel t) in CanalTunnelLines.All(em))
                {
                    List<System.Numerics.Vector2> line = CanalTunnelLines.Line(em, e);
                    var xs = new float[line.Count];
                    var zs = new float[line.Count];
                    for (int i = 0; i < line.Count; i++) (xs[i], zs[i]) = (line[i].X, line[i].Y);
                    float d = DistanceTo(xs, zs, p.xz);
                    if (d >= best) continue;
                    best = d;
                    number = t.Number;
                }

                // TRANSLATORS: A heading by the cursor. {0} is the canal tunnel's number
                return number == 0 ? (null, null) : (Translations.T("Fill in canal tunnel {0}.", number), new RemoveCanalTunnelCommand(number));
            },
            // TRANSLATORS: A message after a canal tunnel is filled in. Short text: keep the translation short too
            c => c is RemoveCanalTunnelCommand r && r.Done ? Translations.T("Filled in.") : null);
    }
}
