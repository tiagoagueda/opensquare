using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Replacing in an area on the toolbar (issue #692): the tool, and its
    /// panel with a picture for each thing the rectangle holds, how many of it,
    /// and under them a picture for each thing it may become. The names are on
    /// mouse-over; what the road and prop menus lock or keep for the state is
    /// greyed here too, saying why. The console's <c>replace</c> does the same.
    /// </summary>
    public static class AreaReplaceHud
    {
        const string PanelId = "area-replace";
        const string RoadPrefix = "road.preset.", TrackPrefix = "track.preset.", PackagePrefix = "track.package.", PropPrefix = "props.asset.";

        static PanelFrame s_Frame;

        /// <summary>One thing the picked row may become.</summary>
        sealed class Choice
        {
            public string Id, Name, Icon, ToolId, AssetId, Refused;
        }

        public static void Register(AreaReplaceTool tool)
        {
            // Registered again (a new HUD or language): the old panel leaves the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            s_Frame = null;
            if (tool == null) return;

            HudRegistry.Register(new HudTool
            {
                // Not "road.": what is replaced is checked against the office that may change it.
                Id = "replace.area", Group = "Roads", Order = 0, Name = "Replace in an area", Icon = IconKind.RoadUpgrade, LucideIcon = "repeat",
                IsActive = () => tool != null && tool.Active,
                Toggle = () => tool.SetActive(!tool.Active),
                Hint = () => tool.Hint(),
            });

            var frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.RoadUpgrade, "Replace in an area", pinnable: false);
            s_Frame = frame;

            VisualElement rows = Ui.Box("os-dock-option-row"), choices = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            frame.Body.Add(rows);
            frame.Body.Add(choices);
            Label summary = Ui.Raw(string.Empty, "os-note", "os-wrap");
            frame.Body.Add(summary);
            var buttons = Ui.Box("os-row");
            // TRANSLATORS: A button label: replaces what is lit in the rectangle (#692). Short text: keep the translation short too
            Button replace = Ui.Button("Replace", tool.Confirm, "os-primary");
            buttons.Add(replace);
            // TRANSLATORS: A button label in the area bulldoze hud. Short text: keep the translation short too
            buttons.Add(Ui.Button("Cancel", tool.Clear));
            frame.Body.Add(buttons);

            var tiles = new List<(string id, Button tile)>();
            ReplaceKey? listedFor = null;

            void Show()
            {
                rows.Clear();
                if (tool.Waiting)
                {
                    foreach (AreaReplace.Row row in tool.Found.Rows) rows.Add(RowTile(tool, row));
                }

                // The choices are listed again only for another row, so picking one does not make the pictures anew.
                ReplaceKey? from = tool.Waiting ? tool.From : null;
                if (!Nullable.Equals(from, listedFor))
                {
                    listedFor = from;
                    choices.Clear();
                    tiles.Clear();
                    if (from.HasValue)
                    {
                        foreach (Choice choice in Choices(from.Value, tool.FromSection))
                        {
                            Button tile = ChoiceTile(tool, choice);
                            tiles.Add((choice.Id, tile));
                            choices.Add(tile);
                        }
                    }
                }

                foreach ((string id, Button tile) in tiles) tile.EnableInClassList("os-on", id == tool.To);
                choices.SetShown(tiles.Count > 0);
                summary.text = Summary(tool);
                buttons.SetShown(tool.Waiting);
                replace.SetEnabled(tool.To != null && tool.Chosen.Count > 0);
            }

            bool shown = false;
            void Follow()
            {
                if (tool == null || s_Frame != frame) return;
                if (tool.Active == shown) return;
                shown = tool.Active;
                if (shown)
                {
                    Show();
                    frame.Open();
                }
                else
                {
                    frame.Close();
                }
            }

            // Closed by its button, or by another panel taking the slot: the tool goes with it.
            frame.Closed += () =>
            {
                shown = false;
                if (tool != null) tool.SetActive(false);
            };
            tool.Changed += () =>
            {
                if (s_Frame == frame) Show();
            };
            frame.Root.schedule.Execute(Follow).Every(150);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });
        }

        static Button Tile(string glyph, string toolId, string assetId, string tooltip)
        {
            Button tile = Ui.Plain(new Button());
            tile.AddToClassList("os-tool");
            tile.AddToClassList("os-option");
            tile.AddToClassList("os-dock-tile");
            tile.Add(new Icon(glyph));
            if (toolId != null || assetId != null) DockPictures.OfTool(tile, toolId, assetId);
            tile.tooltip = tooltip;
            return tile;
        }

        static Button RowTile(AreaReplaceTool tool, AreaReplace.Row row)
        {
            ReplaceKey key = row.Key;
            string glyph = "box", toolId = null, assetId = null;
            switch (key.Kind)
            {
                case ReplaceKind.Roads:
                    CrossSection preset = RoadPresets.Get(key.Id);
                    glyph = preset != null ? Hud.RoadPresetIcon(preset) : "route";
                    if (preset != null) toolId = (preset.Network == TrackNetwork.Road ? RoadPrefix : TrackPrefix) + key.Id;
                    break;
                case ReplaceKind.Woodland:
                    glyph = WoodlandIcon(key.Id);
                    break;
                default:
                    glyph = AssetCatalog.Current.Find(key.Id) is CatalogAsset asset ? PropsHud.IconOf(asset.Definition) : "box";
                    assetId = key.Id;
                    break;
            }

            // TRANSLATORS: Mouse-over on a picture in the "Replace in an area" panel. {0} is the name; {1} is how many the rectangle holds
            Button tile = Tile(glyph, toolId, assetId, Translations.T("{0}: {1}", NameOf(key), DisplayUnits.Count(row.Count)));
            tile.name = "replace.area.from." + key.Id + (key.Edited ? ".edited" : string.Empty); // for scripted runs (-osuiscript)
            Label count = Ui.Raw(DisplayUnits.Count(row.Count), "os-badge");
            count.pickingMode = PickingMode.Ignore;
            count.style.position = Position.Absolute;
            count.style.right = 1;
            count.style.bottom = 1;
            tile.Add(count);
            tile.EnableInClassList("os-on", tool.From.HasValue && tool.From.Value.Equals(key));
            tile.clicked += () => tool.PickFrom(key);
            return tile;
        }

        static Button ChoiceTile(AreaReplaceTool tool, Choice choice)
        {
            // TRANSLATORS: A tooltip in the hud. {0} is the title; {1} is the t
            Button tile = Tile(choice.Icon, choice.ToolId, choice.AssetId, choice.Refused != null ? Translations.T("{0} ({1})", choice.Name, choice.Refused) : choice.Name);
            tile.name = "replace.area.to." + choice.Id; // for scripted runs (-osuiscript)
            tile.EnableInClassList("os-locked", choice.Refused != null);
            if (choice.Refused == null) tile.clicked += () => tool.PickTo(choice.Id);
            return tile;
        }

        static string WoodlandIcon(string id) => id == AreaReplace.WoodlandId(Core.Forestry.TreeKind.Conifer) ? "tree-pine" : "trees";

        static string WoodlandName(string id) => id == AreaReplace.WoodlandId(Core.Forestry.TreeKind.Conifer)
            // TRANSLATORS: Natural woods of conifers (pines, spruces, firs), in the "Replace in an area" panel
            ? Translations.T("Conifer woodland")
            // TRANSLATORS: Natural woods of broadleaved trees (oaks, beeches), in the "Replace in an area" panel
            : Translations.T("Broadleaf woodland");

        /// <summary>A row's name, translated.</summary>
        public static string NameOf(ReplaceKey key)
        {
            switch (key.Kind)
            {
                case ReplaceKind.Roads:
                    string name = Translations.T(RoadPresets.Get(key.Id)?.Name ?? key.Id);
                    // TRANSLATORS: A road whose lanes the player changed after building it, in the "Replace in an area" panel. {0} is the road type
                    return key.Edited ? Translations.T("{0}, changed by hand", name) : name;
                case ReplaceKind.Woodland:
                    return WoodlandName(key.Id);
                default:
                    return Translations.T(AssetCatalog.Current.Find(key.Id)?.Definition.Name ?? key.Id);
            }
        }

        /// <summary>
        /// What a row may become, in the order of the road, track and prop menus, whose entries these are: the same names, pictures,
        /// dates, locks and offices. A railway may also become the formation the track tool holds, picked by its rows of tracks,
        /// power and gauge.
        /// </summary>
        static List<Choice> Choices(ReplaceKey from, CrossSection built)
        {
            var list = new List<Choice>();
            if (from.Kind == ReplaceKind.Woodland)
            {
                string other = AreaReplace.WoodlandId(AreaReplace.Other(AreaReplace.WoodlandOf(from.Id)));
                list.Add(new Choice { Id = other, Name = WoodlandName(other), Icon = WoodlandIcon(other) });
                return list;
            }

            bool roads = from.Kind == ReplaceKind.Roads;
            AssetDefinition was = roads ? null : AssetCatalog.Current.Find(from.Id)?.Definition;
            var seen = new HashSet<string>();
            foreach (HudMenuOption option in HudRegistry.Options)
            {
                string id = roads
                    ? After(option.Id, RoadPrefix) ?? After(option.Id, TrackPrefix) ?? After(option.Id, PackagePrefix)
                    : After(option.Id, PropPrefix);
                if (id == null || seen.Contains(id)) continue;
                if (roads ? !AreaReplace.MayBecome(built, from.Edited, RoadPresets.Get(id)) : !AreaReplace.MayBecome(was, AssetCatalog.Current.Find(id)?.Definition)) continue;
                seen.Add(id);
                list.Add(new Choice
                {
                    Id = id, Name = option.Title(), Icon = option.LucideIcon ?? "box", Refused = Refused(option),
                    ToolId = roads ? option.Id : null, AssetId = roads ? null : id,
                });
            }

            CrossSection held = roads ? RoadTool.Section : null;
            if (held?.Id != null && !seen.Contains(held.Id) && RoadPresets.Get(held.Id) is CrossSection preset && AreaReplace.MayBecome(built, from.Edited, preset))
            {
                string needs = RoadCosts.PermissionFor(preset, null);
                list.Insert(0, new Choice
                {
                    Id = held.Id, Name = Translations.T(preset.Name ?? held.Id), Icon = Hud.RoadPresetIcon(preset), ToolId = TrackPrefix + held.Id,
                    Refused = needs == null || Core.Politics.GovernanceSession.LocalMay(needs) ? null : Translations.T("not your office's"),
                });
            }

            return list;
        }

        static string After(string id, string prefix) =>
            id != null && id.StartsWith(prefix, StringComparison.Ordinal) ? id.Substring(prefix.Length) : null;

        /// <summary>Why a menu's entry cannot be picked now, translated, or null.</summary>
        static string Refused(HudMenuOption option)
        {
            if (option.LockedWhy?.Invoke() is string locked) return locked;
            if (option.Refusal?.Invoke() is string refusal) return Translations.T(refusal);
            string needs = option.Permission?.Invoke() ?? Core.Politics.ToolPermissions.For(option.Id);
            // TRANSLATORS: Why something is greyed, in brackets after its name: another office of the city or the state decides it
            return needs == null || Core.Politics.GovernanceSession.LocalMay(needs) ? null : Translations.T("not your office's");
        }

        static string Summary(AreaReplaceTool tool)
        {
            if (!tool.Waiting) return Translations.T("Drag a rectangle on the map.");
            if (tool.Found.Rows.Count == 0) return Translations.T("There is nothing to replace inside.");
            var lines = new List<string>();
            if (tool.WoodlandReason() is string woods) lines.Add(woods);
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the count
            if (tool.Found.ProtectedWoodland > 0) lines.Add(Translations.N(tool.Found.ProtectedWoodland, "{0} stand of woodland on protected land stays.", "{0} stands of woodland on protected land stay.",
                DisplayUnits.Count(tool.Found.ProtectedWoodland)));
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the left out
            if (tool.LeftOut > 0) lines.Add(Translations.T("{0} more are over the limit of one go: drag again for them.", tool.LeftOut));
            // TRANSLATORS: A text in the area replace hud. {0} is the count
            if (tool.NotAllowed > 0) lines.Add(Translations.T("{0} are not your office's to change.", tool.NotAllowed));
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the hidden
            if (tool.Found.Hidden > 0) lines.Add(Translations.T("{0} lie right on something else and stay this time.", tool.Found.Hidden));
            return string.Join("\n", lines);
        }

        // ---- The console ------------------------------------------------------

        public static void RegisterConsole()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "replace", Usage = "<x0> <z0> <x1> <z1> [<from> <to>]",
                Help = "Lists the roads, trees, props and woodland inside a rectangle by type, or replaces one type with another.",
                Run = args =>
                {
                    if (args.Length != 4 && args.Length != 6 || !TryFloat(args[0], out float x0) || !TryFloat(args[1], out float z0) ||
                        !TryFloat(args[2], out float x1) || !TryFloat(args[3], out float z1))
                        return Translations.T("Usage: replace <x0> <z0> <x1> <z1> [<from> <to>]");
                    World world = World.DefaultGameObjectInjectionWorld;
                    if (world == null || !world.IsCreated) return Translations.T("No city is open.");
                    AreaReplaceFinder.Found found = AreaReplaceFinder.Find(world.EntityManager, AreaSelection.Drag(x0, z0, x1, z1));
                    if (args.Length == 4)
                    {
                        if (found.Rows.Count == 0) return Translations.T("There is nothing to replace inside.");
                        var lines = new List<string>();
                        foreach (AreaReplace.Row row in found.Rows) lines.Add($"{row.Count} {row.Key.Id}{(row.Key.Edited ? "*" : string.Empty)}: {NameOf(row.Key)}");
                        return string.Join("\n", lines);
                    }

                    ISimCommand command = Command(found, args[4], args[5], x0, z0, x1, z1);
                    // TRANSLATORS: Console output of the replace command. {0} and {1} are what the player typed
                    if (command == null) return Translations.T("'{0}' cannot become '{1}' there. Type replace with the rectangle alone for what is inside.", args[4], args[5]);
                    CommandQueue.Enqueue(command);
                    // TRANSLATORS: Console output of the replace command: roads, trees, props or woods will be swapped at the next step of the game
                    return Translations.T("Replacement queued.");
                },
            });
        }

        // "core.local-street*" names the streets changed by hand, as the list shows them.
        static ISimCommand Command(AreaReplaceFinder.Found found, string fromText, string to, float x0, float z0, float x1, float z1)
        {
            bool edited = fromText.EndsWith("*", StringComparison.Ordinal);
            string from = edited ? fromText.Substring(0, fromText.Length - 1) : fromText;
            foreach (AreaReplace.Row row in found.Rows)
            {
                ReplaceKey key = row.Key;
                if (key.Id != from || key.Edited != edited) continue;
                List<AreaReplaceFinder.Item> items = found.Of(key);
                AreaSelection.Bound(items);
                switch (key.Kind)
                {
                    case ReplaceKind.Roads:
                        CrossSection section = RoadPresets.Get(to, GameSetup.Current.TrafficSides);
                        if (!AreaReplace.MayBecome(items[0].Section, edited, section)) return null;
                        var points = new float3[items.Count];
                        for (int i = 0; i < points.Length; i++) points[i] = items[i].Point;
                        return new ReplaceRoadsCommand(points, section);
                    case ReplaceKind.Woodland:
                        Core.Forestry.TreeKind kind = AreaReplace.Other(AreaReplace.WoodlandOf(from));
                        return to == AreaReplace.WoodlandId(kind) ? new SwapWoodlandCommand(x0, z0, x1, z1, 0f, kind) : null;
                    default:
                        CatalogAsset asset = AssetCatalog.Current.Find(to);
                        if (!AreaReplace.MayBecome(AssetCatalog.Current.Find(from)?.Definition, asset?.Definition)) return null;
                        var ids = new int[items.Count];
                        for (int i = 0; i < ids.Length; i++) ids[i] = items[i].PlacedId;
                        return new ReplacePlacedAssetsCommand(ids, from, asset.FullId);
                }
            }

            return null;
        }

        static bool TryFloat(string s, out float value) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
