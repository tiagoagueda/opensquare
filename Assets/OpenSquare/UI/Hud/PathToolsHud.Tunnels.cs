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

        static bool s_LineTunnel;
        static float s_LineDepthM;
        /// <summary>A monorail's stations below ground: 0 none, 1 all but the two ends, 2 all.</summary>
        static int s_StationsBelow;
        static int s_TunnelBoat = CanalTunnels.FirstClass;
        static bool s_TunnelTwoWay, s_TunnelTowpath;

        /// <summary>For each pair of a monorail's stations how deep it dives; null for a line above ground.</summary>
        static IReadOnlyList<float> MonorailDepths() => s_LineTunnel ? new[] { s_LineDepthM } : null;

        /// <summary>How deep each of a monorail's stations lies; null for all of them above ground.</summary>
        static IReadOnlyList<float> MonorailStationDepths(IReadOnlyList<bool> stops)
        {
            if (!s_LineTunnel || s_StationsBelow == 0 || stops == null) return null;
            int stations = 0;
            foreach (bool stop in stops) stations += stop ? 1 : 0;
            var depths = new float[stations];
            for (int i = 0; i < stations; i++) depths[i] = s_StationsBelow == 1 && (i == 0 || i == stations - 1) ? float.NaN : s_LineDepthM;
            return depths;
        }

        static FunicularDig FunicularDepth() =>
            s_LineTunnel ? new FunicularDig { Tunnel = true, BottomDepth = s_LineDepthM, TopDepth = s_LineDepthM } : default;

        /// <summary>What a line's tunnels add to the sentence with its price, or nothing.</summary>
        static string TunnelQuote(LineTunnelPlan plan, long cents) => plan == null || plan.Length <= 0f ? string.Empty
            // TRANSLATORS: Added to the price of a monorail or funicular that runs through a hill. {0} is the length in tunnel; {1} the deepest it runs below the ground; {2} an amount of money, part of the price before; {3} a number of days
            : " " + Translations.T("{0} of it in tunnel, up to {1} deep, for {2}; {3} days to dig.", DisplayUnits.Length(plan.Length), DisplayUnits.Length(plan.Deepest), Money(cents), plan.Days);

        static void LineTunnelOptions(string group, PathTool tool)
        {
            bool Shown() => tool.Spec != null && (Funiculars.Type(LineType(tool)) != null || MonorailCatalog.Type(LineType(tool)) != null);
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.tunnel", Group = group, Row = "line-tunnel", Order = 401, LucideIcon = "train-front-tunnel",
                Name = "The line runs through hills in tunnels (lit) or follows the ground",
                IsSelected = () => s_LineTunnel, Select = () => s_LineTunnel = !s_LineTunnel, Shown = Shown,
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.depth", Group = group, Row = "line-tunnel", Order = 402, Icon = IconKind.Lower,
                Name = "How deep it runs: a monorail under the lowest ground between its stations, a funicular's stations below the ground. Click for the next",
                Value = () => DisplayUnits.Length(s_LineDepthM), Select = () => s_LineDepthM = NextOf(s_LineDepths, s_LineDepthM), Shown = () => s_LineTunnel && Shown(),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.line.stations", Group = group, Row = "line-tunnel", Order = 403, Icon = IconKind.Underground,
                Name = "A monorail's stations below ground: none, all but the two at its ends, or all. Click for the next",
                // TRANSLATORS: Beside the choice of which stations of a monorail lie below ground. Short texts: keep the translations short too
                Value = () => s_StationsBelow == 0 ? Translations.T("none") : s_StationsBelow == 1 ? Translations.T("not the ends") : Translations.T("all"),
                IsSelected = () => s_StationsBelow > 0, Select = () => s_StationsBelow = (s_StationsBelow + 1) % 3,
                Shown = () => s_LineTunnel && tool.Spec != null && MonorailCatalog.Type(LineType(tool)) != null,
            });
        }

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
            void Option(string id, int order, [Localised] string name, IconKind icon, System.Func<string> value, System.Func<bool> selected, System.Action select) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = group, Row = "canal-tunnel", Order = order, Name = name, Icon = icon, Value = value, IsSelected = selected, Select = select, Shown = Shown,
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
                string reason = CanalTunnelLines.Check(em, Line(points), s_TunnelBoat, s_TunnelTwoWay, s_TunnelTowpath, out LineTunnelPlan plan, out float _, out long cents);
                s_LineBlocking = plan?.Blocking;
                if (reason != null) return (reason, null);
                // TRANSLATORS: The price of a tunnel for boats, by the cursor. {0} is its length; {1} the deepest it runs below the ground; {2} an amount of money; {3} a number of days
                return (null, Translations.T("{0} of canal tunnel, up to {1} deep, {2}; {3} days to dig.", DisplayUnits.Length(plan.Length), DisplayUnits.Length(plan.Deepest), Money(cents), plan.Days));
            },
            Make = (points, _) => new DigCanalTunnelCommand(Line(points), s_TunnelBoat, s_TunnelTwoWay, s_TunnelTowpath, Editor),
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
