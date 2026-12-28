using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Thumbnails;
using OpenSquare.Presentation.Tools;
using OpenSquare.Scripting;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The blueprints row of the props menu (issue #688, docs/ASSETS.md "Copy and blueprints"): a tile per
    /// blueprint of the loaded packages, the player's own first, each with its picture and its name on
    /// mouse-over, and the buttons that save the copy held as a blueprint in the player's own content
    /// (<c>player.&lt;player&gt;.my-content</c>, <see cref="PlayerContent"/>), copy it as text to share
    /// it, hold a blueprint pasted as text, and delete one of the player's own. Picking a tile holds the
    /// blueprint in the copy tool, to turn, mirror and put down as any copy. The <c>blueprint</c> console
    /// command does the same from the console.
    /// </summary>
    public static class BlueprintMenu
    {
        /// <summary>The row of tiles, one a blueprint (a tile row of the tray, <see cref="Core.Dock.DockTray.IsTileRow"/>), and the row of buttons in the card.</summary>
        const string Row = "blueprints", ActionRow = "blueprint-actions";
        const string Prefix = "props.blueprint.";
        const int PictureWidth = 640, PictureHeight = 360;

        static IGitLocal s_Git;
        static bool s_GitAsked;

        /// <summary>The game's git client for local work, asked once; null when it cannot start.</summary>
        static IGitLocal Git
        {
            get
            {
                if (!s_GitAsked)
                {
                    s_GitAsked = true;
                    s_Git = GitLocal.Of(new DefaultGitRunner(new LibGit2Runner(), new ProcessGitRunner()));
                }

                return s_Git;
            }
        }

        /// <summary>Puts the row in the props menu; <see cref="PropsHud"/> calls it each time it lists the menu.</summary>
        public static void Register(PropTool tool, string group, int order)
        {
            HudRegistry.Register(new HudMenuOption
            {
                Id = Prefix + "save", Group = group, Row = ActionRow, Order = order, Name = "Save the copy as a blueprint",
                LucideIcon = "save",
                Refusal = () => tool.Held == null ? Translations.Mark("Copy something first: click or drag with the copy tool.") : null,
                Select = () => AskToSave(tool),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = Prefix + "copy-text", Group = group, Row = ActionRow, Order = order + 1, Name = "Copy the copy held as text, to share it",
                LucideIcon = "file-up",
                Refusal = () => tool.Held == null ? Translations.Mark("Copy something first: click or drag with the copy tool.") : null,
                Select = () => CopyText(tool),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = Prefix + "paste-text", Group = group, Row = ActionRow, Order = order + 2, Name = "Hold a blueprint pasted as text",
                LucideIcon = "scroll-text",
                Select = () => PasteText(tool),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = Prefix + "delete", Group = group, Row = ActionRow, Order = order + 3, Name = "Delete the blueprint held from your content",
                LucideIcon = "trash-2",
                Refusal = () => tool.HeldBlueprint == null || !tool.HeldBlueprint.Own || string.IsNullOrEmpty(tool.HeldBlueprint.Path)
                    ? Translations.Mark("Hold one of your own blueprints first.") : null,
                Select = () => Delete(tool, tool.HeldBlueprint),
            });

            int at = order + 10;
            foreach (BlueprintEntry entry in BlueprintCatalog.Current.Entries)
            {
                // A real landmark has its one tile among the landmarks (PropsHud, #1665): it is not put down by hand, so the copy tool holds nothing of it.
                if (AssetCalendar.Landmarks().Holds(entry)) continue;
                BlueprintEntry e = entry;
                if (!e.Blueprint.Offered) continue;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = BlueprintThumbnails.IdOf(e), Group = group, Row = Row, Order = at++,
                    // The blueprint's own name, as its author wrote it: shown on mouse-over.
                    Name = e.Blueprint.Name, LucideIcon = "copy",
                    Package = e.PackageId,
                    IsSelected = () => tool.HeldBlueprint == e,
                    Select = () => Hold(tool, e),
                });
            }
        }

        static void Hold(PropTool tool, BlueprintEntry entry)
        {
            // TRANSLATORS: A message when no piece of a blueprint can be built in this game (#688). {0} is the blueprint's name
            if (!tool.HoldBlueprint(entry)) Toasts.Show(Translations.T("Nothing of {0} can be built in this game.", entry.Blueprint.Name));
        }

        /// <summary>Asks for the blueprint's name, and the first time for the name of the player's content, then saves.</summary>
        static void AskToSave(PropTool tool)
        {
            PlacedGroup held = tool.Held;
            if (held == null) return;
            BlueprintEntry from = tool.HeldBlueprint;
            float2? copiedFrom = tool.CopiedFrom;
            NameDialog.Open(name =>
            {
                // TRANSLATORS: The name a new blueprint gets when the player gives none (#688). Short text: keep the translation short too
                if (string.IsNullOrWhiteSpace(name)) name = Translations.T("Blueprint");
                if (PlayerContent.IsNamed(ModPaths.UserModsFolder)) Save(held, from, name.Trim(), null, copiedFrom);
                else ContentNameDialog.Open(player => Save(held, from, name.Trim(), player, copiedFrom));
            });
        }

        /// <summary>
        /// Saves a copy as a blueprint of the player's content and commits it, with its picture: the place it was
        /// copied from (<paramref name="copiedFrom"/> for drawn stations, #1523), or the picture of the blueprint it came from.
        /// It joins the row at once. Returns what was saved, or null.
        /// </summary>
        static BlueprintEntry Save(PlacedGroup held, BlueprintEntry from, string name, string playerName, float2? copiedFrom = null)
        {
            Blueprint blueprint = FileOf(held, from, name);
            byte[] picture = copiedFrom is float2 at ? Picture(at, blueprint, turned: true)
                : from != null ? from.Picture : Picture(new float2(held.OriginX, held.OriginZ), blueprint);
            var problems = new List<string>();
            var content = new PlayerContent(ModPaths.UserModsFolder, Git, playerName);
            SavedBlueprint saved = content.SaveBlueprint(blueprint, picture, problems);
            if (saved == null)
            {
                Debug.LogWarning("Blueprint not saved: " + string.Join("; ", problems));
                // TRANSLATORS: A message when a blueprint cannot be saved (#688). {0} is the reason
                Toasts.Show(Translations.T("This blueprint cannot be saved: {0}", problems.Count > 0 ? problems[0] : string.Empty));
                return null;
            }

            if (saved.Created) SwitchOn(content.Id);
            Blueprint read = Blueprint.Parse(saved.Text, new List<string>()) ?? blueprint;
            BlueprintEntry entry = BlueprintCatalog.Entry(content.Id, saved.Path, read, string.IsNullOrEmpty(blueprint.Picture) ? null : picture);
            BlueprintCatalog.Current.Add(entry);
            string where = Translations.T(PlayerContent.EnglishName);
            if (saved.GitProblem != null)
            {
                Debug.LogWarning("Blueprint saved to " + content.Id + " but not committed: " + saved.GitProblem);
                Toasts.Show(Translations.T("Saved to {0}, not committed: {1}", where, saved.GitProblem), detail: saved.Path);
            }
            else
            {
                Toasts.Show(Translations.T("Saved to {0}: {1}", where, name), detail: saved.Path);
            }

            return entry;
        }

        /// <summary>What is held as a blueprint named <paramref name="name"/>: a station (#1523) with its platforms and parts, as it was copied or picked; a plain copy as it is turned and mirrored now.</summary>
        static Blueprint FileOf(PlacedGroup held, BlueprintEntry from, string name)
        {
            Blueprint station = PresetPlacement.IsPreset(from?.Blueprint) ? StationCopy.Renamed(from.Blueprint, name) : null;
            if (station == null) return BlueprintSections.ToBlueprint(held, name, VersionOf);
            foreach (string package in station.PackagesUsed()) station.Packages[package] = string.Empty;
            foreach (string package in new List<string>(station.Packages.Keys)) station.Packages[package] = VersionOf(package);
            station.Created = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            return station;
        }

        /// <summary>The picture of where a copy was taken from, looking down at it; null without a camera. One <paramref name="turned"/> from the map's north shows a square that holds it either way.</summary>
        static byte[] Picture(float2 at, Blueprint blueprint, bool turned = false)
        {
            float longer = math.max(blueprint.Width, blueprint.Depth);
            return Screenshots.AreaPicture(at.x, MapSession.GroundHeight(at.x, at.y), at.y, turned ? longer : blueprint.Width, turned ? longer : blueprint.Depth,
                PictureWidth, PictureHeight, Blueprint.MaxPictureBytes);
        }

        /// <summary>The version of a loaded package, for the blueprint's list of what it needs; empty when it is not loaded.</summary>
        static string VersionOf(string packageId)
        {
            ModResolution loaded = GameContent.Loaded;
            if (loaded == null) return string.Empty;
            foreach (ModPackage p in loaded.LoadOrder)
            {
                if (p.Id == packageId) return p.Version.ToString();
            }

            return string.Empty;
        }

        static void CopyText(PropTool tool)
        {
            if (tool.Held == null) return;
            string name = tool.HeldBlueprint?.Blueprint?.Name;
            // TRANSLATORS: The name a new blueprint gets when the player gives none (#688). Short text: keep the translation short too
            Blueprint blueprint = FileOf(tool.Held, tool.HeldBlueprint, string.IsNullOrEmpty(name) ? Translations.T("Blueprint") : name);
            GUIUtility.systemCopyBuffer = blueprint.ToJson();
            Toasts.Show(Translations.T("Blueprint copied as text: paste it to share it."));
        }

        static void PasteText(PropTool tool)
        {
            string text = GUIUtility.systemCopyBuffer ?? string.Empty;
            var problems = new List<string>();
            Blueprint blueprint = text.Length > Blueprint.MaxChars ? null : Blueprint.Parse(text, problems);
            if (blueprint == null)
            {
                // TRANSLATORS: A message when pasting a blueprint fails (#688). {0} is the reason
                Toasts.Show(Translations.T("The clipboard holds no blueprint: {0}", problems.Count > 0 ? problems[0] : Translations.T("it is empty or too long")));
                return;
            }

            // TRANSLATORS: A message when no piece of a blueprint can be built in this game (#688). {0} is the blueprint's name
            if (!tool.HoldBlueprint(blueprint, problems)) Toasts.Show(Translations.T("Nothing of {0} can be built in this game.", blueprint.Name));
        }

        static bool Delete(PropTool tool, BlueprintEntry entry, List<string> problems = null)
        {
            if (entry == null || !entry.Own) return false;
            problems ??= new List<string>();
            var content = new PlayerContent(ModPaths.UserModsFolder, Git);
            if (content.Id != entry.PackageId || !content.DeleteBlueprint(entry.Path, problems))
            {
                if (problems.Count == 0) problems.Add(entry.PackageId + ": not your content");
                // TRANSLATORS: A message when a blueprint cannot be deleted (#688). {0} is the reason
                Toasts.Show(Translations.T("This blueprint cannot be deleted: {0}", problems[0]));
                return false;
            }

            BlueprintCatalog.Current.Remove(entry.Key);
            if (tool != null && tool.HeldBlueprint == entry) tool.SetMode(PropTool.Mode.Copy);
            // TRANSLATORS: A message after a blueprint is deleted (#688). {0} is the blueprint's name
            Toasts.Show(Translations.T("Deleted: {0}", entry.Blueprint.Name));
            return true;
        }

        /// <summary>A package just made is switched on for the games to come, as the Content page would.</summary>
        static void SwitchOn(string packageId)
        {
            UserSettings settings = UserSettings.Current;
            string[] on = settings.LastSetup.EnabledMods ?? Array.Empty<string>();
            if (Array.IndexOf(on, packageId) >= 0) return;
            var next = new List<string>(on) { packageId };
            settings.LastSetup.EnabledMods = next.ToArray();
            settings.Save();
        }

        /// <summary>The <c>blueprint</c> console command (docs/COMMANDS.md).</summary>
        public static void RegisterConsole()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "blueprint", Usage = "[list|save <name> <x> <z> <radius>|paste <key> <x> <z> [turn] [mirror]|delete <key>|placed|place <key>|remove <number>]",
                Help = "Lists the blueprints of the loaded packages; saves what is within a radius of a map point as a blueprint of your content; puts a blueprint down with its middle at a map point, turned and mirrored; deletes one of yours; lists the landmarks that stand as one blueprint; puts a landmark blueprint down at its real place, on a map made from it; removes a placed one, whole, by its number.",
                Run = args =>
                {
                    string sub = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
                    World world = World.DefaultGameObjectInjectionWorld;
                    switch (sub)
                    {
                        case "list":
                            if (BlueprintCatalog.Current.Entries.Count == 0) return Translations.T("No blueprints in the loaded packages.");
                            return string.Join("\n", BlueprintCatalog.Current.Entries.Select(e =>
                                $"{e.Key}: {e.Blueprint.Name}, {e.Blueprint.Props.Count + e.Blueprint.PieceCount}"));
                        case "save":
                        {
                            if (args.Length < 5 || !TryFloat(args[2], out float x) || !TryFloat(args[3], out float z) || !TryFloat(args[4], out float radius))
                                return Translations.T("Usage: blueprint save <name> <x> <z> <radius>");
                            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
                            CopyPieces.Copied copied = CopyPieces.WithStationsNear(world.EntityManager, new float2(x, z), math.clamp(radius, 0.5f, RemovePlacedAssetsCommand.MaxRadius));
                            string leftOut = string.Concat(copied.LeftOut.Distinct().Select(r => "\n" + Translations.T(r)));
                            if (copied.IsEmpty) return Translations.T("Nothing there can be copied.") + leftOut;
                            bool station = copied.Station != null; // #1523
                            BlueprintEntry saved = Save(copied.Group, station ? new BlueprintEntry { Blueprint = copied.Station } : null, args[1], null, station ? copied.Middle : (float2?)null);
                            // TRANSLATORS: "Saved as {0}.": A reply of the blueprint console command (#688). {0} is the name the blueprint was saved under | "Not saved.": A reply of the blueprint console command when saving failed. Short text: keep the translation short too
                            return saved != null ? Translations.T("Saved as {0}.", saved.Key) + leftOut : Translations.T("Not saved.");
                        }
                        case "paste":
                        {
                            if (args.Length < 4 || !TryFloat(args[2], out float x) || !TryFloat(args[3], out float z))
                                return Translations.T("Usage: blueprint paste <key> <x> <z> [turn] [mirror]");
                            BlueprintEntry entry = BlueprintCatalog.Current.Find(args[1]);
                            // TRANSLATORS: A reply of the blueprint console command (#688). {0} is the name the player typed; "blueprint list" is a command, not translated
                            if (entry == null) return Translations.T("Unknown blueprint '{0}'. Type blueprint list for the list.", args[1]);
                            var problems = new List<string>();
                            if (PresetPlacement.IsPreset(entry.Blueprint))
                            {
                                // A station goes onto the track there (#1381, #1523), as a click with it held does.
                                if (world == null || !world.IsCreated) return Translations.T("No city is open.");
                                float turned = args.Length > 4 && TryFloat(args[4], out float by) ? by : 0f;
                                CommandQueue.Enqueue(PresetPlacement.Command(world.EntityManager, entry, new float2(x, z), turned, args.Length > 5 && args[5].ToLowerInvariant() == "mirror", problems));
                                string queuedStation = Translations.T("Putting {0} down queued.", entry.Blueprint.Name);
                                return problems.Count == 0 ? queuedStation : queuedStation + "\n" + string.Join("\n", problems);
                            }

                            PlacedGroup group = BlueprintSections.ToGroup(entry.Blueprint, problems);
                            // TRANSLATORS: A reply of the blueprint console command when no piece can be built in this game (#688). {0} is the blueprint's name
                            if (group.IsEmpty) return Translations.T("Nothing of {0} can be built in this game.", entry.Blueprint.Name);
                            if (args.Length > 4 && TryFloat(args[4], out float turn)) group.Turn(turn);
                            if (args.Length > 5 && args[5].ToLowerInvariant() == "mirror") group.Mirror();
                            CommandQueue.Enqueue(CopyPieces.Paste(group, new float2(x, z)));
                            // TRANSLATORS: A reply of the blueprint console command (#688). {0} is the blueprint's name
                            string queued = Translations.T("Putting {0} down queued.", entry.Blueprint.Name);
                            return problems.Count == 0 ? queued : queued + "\n" + string.Join("\n", problems);
                        }
                        case "delete":
                        {
                            if (args.Length < 2) return Translations.T("Usage: blueprint delete <key>");
                            BlueprintEntry entry = BlueprintCatalog.Current.Find(args[1]);
                            // TRANSLATORS: A reply of the blueprint console command (#688). {0} is a blueprint's name the player typed
                            if (entry == null || !entry.Own) return Translations.T("'{0}' is not one of your blueprints.", args[1]);
                            var problems = new List<string>();
                            // TRANSLATORS: A reply of the blueprint console command (#688). {0} is the deleted blueprint's name
                            return Delete(UnityEngine.Object.FindAnyObjectByType<PropTool>(), entry, problems) ? Translations.T("Deleted: {0}", entry.Blueprint.Name) : string.Join("\n", problems);
                        }
                        case "placed":
                        {
                            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
                            List<Simulation.Assets.PlacedBlueprints.Record> placed = Simulation.Assets.PlacedBlueprints.All(world.EntityManager);
                            // TRANSLATORS: A reply of the blueprint console command when no landmark stands as one blueprint (#1623)
                            if (placed.Count == 0) return Translations.T("No blueprint is placed in this city.");
                            return string.Join("\n", placed.Select(r => $"{r.Id}: {r.Key} {r.Version}, {r.Name}, {r.Units.Count}"));
                        }
                        case "place":
                        {
                            if (args.Length < 2) return Translations.T("Usage: blueprint place <key>");
                            BlueprintEntry entry = BlueprintCatalog.Current.Find(args[1]);
                            if (entry == null) return Translations.T("Unknown blueprint '{0}'. Type blueprint list for the list.", args[1]);
                            // TRANSLATORS: A reply of the blueprint console command (#1623). {0} is the blueprint's name
                            if (!entry.Blueprint.StandsOnRealMaps) return Translations.T("{0} has no real place: put it down with blueprint paste.", entry.Blueprint.Name);
                            if (!PlaceBlueprintCommand.ByHandAllowed) return Translations.T(PlaceBlueprintCommand.NotByHand); // #1688: the command refuses it too
                            CommandQueue.Enqueue(new PlaceBlueprintCommand(entry.Key));
                            return Translations.T("Putting {0} down queued.", entry.Blueprint.Name);
                        }
                        case "remove":
                        {
                            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || number < 1)
                                return Translations.T("Usage: blueprint remove <number>");
                            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
                            Simulation.Assets.PlacedBlueprints.Record record = Simulation.Assets.PlacedBlueprints.Find(world.EntityManager, number);
                            // TRANSLATORS: A reply of the blueprint console command (#1623). "blueprint placed" is a command, not translated
                            if (record == null) return Translations.T("No placed blueprint has that number. Type blueprint placed for the list.");
                            CommandQueue.Enqueue(new RemoveBlueprintCommand(number));
                            // TRANSLATORS: A reply of the blueprint console command (#1623). {0} is the landmark's name
                            return Translations.T("Removing {0} queued.", record.Name);
                        }
                        default:
                            return Translations.T("Usage: blueprint [list|save <name> <x> <z> <radius>|paste <key> <x> <z> [turn] [mirror]|delete <key>|placed|place <key>|remove <number>]");
                    }
                },
            });
        }

        static bool TryFloat(string s, out float value) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        /// <summary>The dialog that asks what to call a blueprint; OK hands the name on, Cancel, Esc or the backdrop cancels the save.</summary>
        static class NameDialog
        {
            static VisualElement s_Open;

            public static void Open(Action<string> onName)
            {
                if (s_Open != null && s_Open.panel != null) return;
                VisualElement backdrop = Ui.Box("os-modal-backdrop");
                var panel = Ui.Box("os-panel", "os-modal", "os-col");
                panel.AddToClassList("os-modal-narrow");
                panel.Add(Ui.Text("Name for the blueprint", "os-h2"));
                var field = new TextField { value = string.Empty, maxLength = Blueprint.MaxText };
                field.name = "blueprint.name.field"; // for scripted runs (-osuiscript)
                panel.Add(field);

                void Close()
                {
                    EscLadder.Leave(backdrop);
                    backdrop.RemoveFromHierarchy();
                    s_Open = null;
                }

                void Ok()
                {
                    string name = field.value;
                    Close();
                    onName?.Invoke(name);
                }

                field.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Ok();
                    else if (e.keyCode == KeyCode.Escape) Close();
                }, TrickleDown.TrickleDown);
                Button cancel = Ui.Button("Cancel", Close, "os-quiet");
                cancel.name = "blueprint.name.cancel";
                Button ok = Ui.Button("OK", Ok, "os-primary");
                ok.name = "blueprint.name.ok";
                panel.Add(Ui.Box("os-footer").With(cancel, ok));
                backdrop.Add(panel);
                HudLayout.ModalRoot().Add(backdrop);
                s_Open = backdrop;
                EscLadder.Join(backdrop, EscRung.Modal, () =>
                {
                    Close();
                    return true;
                });
                field.schedule.Execute(() => field.Focus());
            }
        }
    }
}
