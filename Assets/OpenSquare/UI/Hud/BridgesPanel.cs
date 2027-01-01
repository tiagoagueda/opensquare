using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The city's bridges by condition (#1765), from the City group of the toolbar: the worst first, each with its limit,
    /// its condition as a bar, and a click to its card. It reads the world every few seconds while open, and only then.
    /// </summary>
    public static class BridgesPanel
    {
        public const string ToolId = "city.bridges";

        /// <summary>How often an open list is read again, milliseconds.</summary>
        const int RefreshMs = 3000;

        /// <summary>The most bridges listed.</summary>
        const int Listed = 40;

        static PanelFrame s_Frame;

        /// <summary>Puts the list on the toolbar of the city that has just opened.</summary>
        public static void Register()
        {
            s_Frame?.Dispose();
            // TRANSLATORS: The title of the list of the city's bridges, and its button. Short text: keep the translation short too
            var frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.RoadElevated, "Bridges");
            frame.SetHelp();
            s_Frame = frame;
            frame.Root.schedule.Execute(() =>
            {
                if (frame.IsOpen) Fill(frame);
            }).Every(RefreshMs);
            HudRegistry.Register(new HudPanel { Id = ToolId, Root = frame.Root });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: The title of the list of the city's bridges, and its button. Short text: keep the translation short too
                Id = ToolId, Group = "City", Order = 98, Name = "Bridges", Icon = IconKind.RoadElevated,
                IsActive = () => frame.IsOpen,
                Toggle = () =>
                {
                    if (frame.IsOpen)
                    {
                        frame.Close();
                        return;
                    }

                    frame.Open();
                    Fill(frame);
                },
            });
        }

        static void Fill(PanelFrame frame)
        {
            VisualElement body = frame.Body;
            body.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            List<(BridgeOperations.Bridge bridge, BridgeCell state)> all = BridgeUpkeepConsole.ByCondition(em);
            if (all.Count == 0)
            {
                body.Add(Ui.Text("The city has no bridges.", "os-note"));
                return;
            }

            for (int i = 0; i < all.Count && i < Listed; i++) body.Add(Row(em, all[i].bridge, all[i].state));
            // TRANSLATORS: Console output after a list of bridges. {0} is the number of bridges not listed
            if (all.Count > Listed) body.Add(Ui.Raw(Translations.T("and {0} more", all.Count - Listed), "os-note"));
        }

        static VisualElement Row(EntityManager em, BridgeOperations.Bridge bridge, in BridgeCell state)
        {
            float condition = BridgeUpkeep.Condition(state);
            int rating = BridgeUpkeep.Rating(condition);
            BridgeLimit limit = state.Limit;
            var row = Ui.Box("os-row");
            row.Add(new Icon(limit == BridgeLimit.Closed ? IconKind.Ban : limit != BridgeLimit.None ? IconKind.Warning
                : bridge.UnderWorks ? IconKind.Construction : IconKind.RoadElevated).Classes("os-lead"));
            Button name = NetworkPieceCard.Link(BridgeUpkeepConsole.NameOf(em, bridge), Translations.T("Open the bridge's card"), RoadInspector.Instance, new InspectTarget(bridge.First));
            name.AddToClassList("os-grow");
            row.Add(name);
            var bar = Ui.Box("os-trace-bar");
            bar.style.height = 6;
            bar.style.width = UnityEngine.Mathf.Max(3f, 60f * condition);
            bar.style.backgroundColor = UiColours.Tone(rating <= BridgeUpkeep.Current.SeriousRating ? UiTone.Bad : condition < BridgeUpkeep.Current.RepairBelow ? UiTone.Warn : UiTone.Good);
            row.Add(bar);
            // TRANSLATORS: A tooltip in the list of bridges. {0} is a type of bridge; {1} is a length; {2} is a percentage; {3} is a word for the condition
            row.tooltip = Translations.T("{0}, {1} long. Condition {2} ({3}).", BuildProblemText.BridgeFormName(bridge.Type, bridge.Form), DisplayUnits.Length(bridge.Length),
                DisplayUnits.Permille((int)UnityEngine.Mathf.Round(condition * 1000f)), RoadInspector.RatingName(rating));
            if (limit != BridgeLimit.None) row.tooltip += " " + RoadInspector.LimitName(limit, BridgeUpkeep.Current) + ".";
            return row;
        }
    }
}
