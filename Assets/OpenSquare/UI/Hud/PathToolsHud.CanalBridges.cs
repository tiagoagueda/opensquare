using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>Canal bridges (#1765): a tool of their own beside the canal tunnels', with the same choices and a design. The commands and checks are those of the console.</summary>
    public static partial class PathToolsHud
    {
        const string CanalBridgeTool = "waterworks.canal.bridge";

        static int s_BridgeBoat = CanalBridges.FirstClass;
        static bool s_BridgeTwoWay, s_BridgeTowpath;
        static BridgeForm s_BridgeForm = BridgeForm.Standard;

        static void CanalBridgeOptions(string group, PathTool tool)
        {
            bool Shown() => tool.Is(CanalBridgeTool);
            void Option(string id, int order, [Localised] string name, IconKind icon, System.Func<string> value, System.Func<bool> selected, System.Action select) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = group, Row = "canal-bridge", Order = order, Name = name, Icon = icon, Value = value, IsSelected = selected, Select = select, Shown = Shown,
                });
            Option("waterworks.bridge.boat", 320, "The widest boats the canal bridge takes: click for the next", IconKind.Ferry,
                () => DisplayUnits.Height(TunnelLineProfiles.CanalBoats[s_BridgeBoat].Beam), null,
                () => s_BridgeBoat = CanalBridges.IsClass(s_BridgeBoat + 1) ? s_BridgeBoat + 1 : CanalBridges.FirstClass);
            Option("waterworks.bridge.twoway", 321, "Boats pass each other on the canal bridge (lit) or take turns", IconKind.SwitchView, null,
                () => s_BridgeTwoWay, () => s_BridgeTwoWay = !s_BridgeTwoWay);
            Option("waterworks.bridge.towpath", 322, "A path on both sides of the water on the canal bridge", IconKind.Residents, null,
                () => s_BridgeTowpath, () => s_BridgeTowpath = !s_BridgeTowpath);
            void Design(string id, int order, [Localised] string name, string glyph, BridgeForm form) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = group, Row = "canal-bridge-design", Order = order, Name = name, LucideIcon = glyph, Shown = Shown,
                    IsSelected = () => s_BridgeForm == form, Select = () => s_BridgeForm = form, Refusal = () => DesignRefusal(form),
                });
            Design("waterworks.bridge.auto", 323, "The cheapest design that can cross there", GameIcons.BridgeAuto, BridgeForm.Standard);
            Design("waterworks.bridge.concrete", 324, "Concrete canal bridge", "os-bridge-canal-bridge-concrete", BridgeForm.CanalBridgeConcrete);
            Design("waterworks.bridge.steel", 325, "Steel canal bridge", "os-bridge-canal-bridge-steel", BridgeForm.CanalBridgeSteel);
        }

        /// <summary>Why a design cannot be chosen now: nobody builds it yet. The scenario editor builds in any year.</summary>
        static string DesignRefusal(BridgeForm form)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (form == BridgeForm.Standard || Editor || world == null || !world.IsCreated) return null;
            BridgeFormSpec spec = BridgeRules.Current.FormOf(BridgeType.Girder, form);
            return spec != null && BridgeChoice.Refusal(spec, 0f, BridgeLoads.Canal, UtilityEditor.GameYear(world.EntityManager) ?? 0, true, 0f) is BridgeIssue issue
                ? BuildProblemText.BridgeSentence(issue, false, null) : null;
        }

        static PathToolSpec CanalBridge() => new PathToolSpec
        {
            Id = CanalBridgeTool,
            MaxPoints = 2,
            HalfWidth = 6f,
            Instructions = Translations.Mark("Click the water on one side of a valley, a road or a river, then the water on the other side at the same height: the canal crosses on a straight bridge."),
            Check = (em, points, _) =>
            {
                string reason = CanalBridgeLines.Check(em, Line(points), s_BridgeBoat, s_BridgeTwoWay, s_BridgeTowpath, s_BridgeForm, Editor, out CanalBridgePlan plan);
                if (reason != null) return (reason, null);
                // TRANSLATORS: The price of a bridge that carries a canal, by the cursor. {0} is its design (a concrete canal bridge); {1} its length; {2} its longest span; {3} an amount of money; {4} a number of days
                return (null, Translations.T("{0}: {1} long, its longest span {2}, {3}; {4} days to build.", BuildProblemText.BridgeFormName(BridgeType.Girder, plan.Form),
                    DisplayUnits.Length(plan.Length), DisplayUnits.Length(plan.LongestSpan), Money(plan.CostCents), plan.Days));
            },
            Make = (points, _) => new BuildCanalBridgeCommand(Line(points), s_BridgeBoat, s_BridgeTwoWay, s_BridgeTowpath, s_BridgeForm, Editor),
            Result = c => c is BuildCanalBridgeCommand build && (build.Built > 0 || build.Reason != null)
                // TRANSLATORS: A message after a bridge for a canal is ordered. {0} is its number
                ? build.Reason != null ? Translations.T(build.Reason) : Translations.T("Canal bridge {0} is being built.", build.Built) + Cost(build.CostCents)
                : null,
        };

        static PathToolSpec RemoveCanalBridge() => PickSpec("waterworks.remove.canal-bridge", Translations.Mark("Click a canal bridge to take it down."),
            (em, p) =>
            {
                int number = CanalBridgeInspector.At(em, p.xz, 25f);
                // TRANSLATORS: A heading by the cursor. {0} is the canal bridge's number
                return number == 0 ? (null, null) : (Translations.T("Take down canal bridge {0}.", number), new RemoveCanalBridgeCommand(number));
            },
            // TRANSLATORS: A message after a canal bridge is taken down. Short text: keep the translation short too
            c => c is RemoveCanalBridgeCommand r && r.Done ? Translations.T("Taken down.") : null);
    }
}
