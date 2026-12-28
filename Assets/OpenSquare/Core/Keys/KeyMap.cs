using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Keys
{
    /// <summary>One thing a key can do: its id, its name, where it is read and the key it has by default.</summary>
    public sealed class KeyAction
    {
        public string Id;

        /// <summary>English; shown translated.</summary>
        [Localised] public string Name;

        /// <summary>One of <see cref="KeyContexts"/>.</summary>
        public string Context;

        public KeyChord Default;

        /// <summary>The key works with or without Shift held, and the tool reads Shift itself (R turns the other way with it).</summary>
        public bool AnyShift;

        /// <summary>
        /// False for a key still read by its own code, so it can be listed, and kept clear of the others, but
        /// not rebound yet (the camera's move, turn and tilt keys, the console, the scripted tools).
        /// </summary>
        public bool Wired = true;
    }

    /// <summary>Ids of the key map's actions: what the game's code asks for, never a key.</summary>
    public static class KeyIds
    {
        // Everywhere
        public const string Pause = "game.pause", Faster = "game.faster", Slower = "game.slower", RunUntil = "game.runUntil",
            CalendarPace = "game.calendarPace", QuickSave = "game.quickSave", QuickLoad = "game.quickLoad",
            Menu = "menu.open", SearchTools = "hud.search", People = "panel.people", Politics = "panel.politics",
            Lines = "panel.lines", Undo = "edit.undo", Lens1 = "lens.1", Lens2 = "lens.2", Lens3 = "lens.3", Lens4 = "lens.4",
            DebugOverlay = "debug.overlay", Screenshot = "camera.screenshot", PhotoMode = "camera.photo",
            Follow = "camera.follow", FollowView = "camera.followView", CitizenCam = "camera.citizen", LevelCamera = "camera.level",
            Underground = "view.underground", SliceDeeper = "view.sliceDeeper", SliceShallower = "view.sliceShallower", HideWater = "view.hideWater",
            ToolProps = "tool.props", ToolZoning = "tool.zoning", ToolLandUse = "tool.landuse", PickCycle = "pick.cycle";

        // Camera keys read by the camera's own input (listed, not yet rebindable)
        public const string PanUp = "camera.panUp", PanDown = "camera.panDown", PanLeft = "camera.panLeft", PanRight = "camera.panRight",
            TurnLeft = "camera.turnLeft", TurnRight = "camera.turnRight", TiltUp = "camera.tiltUp", TiltDown = "camera.tiltDown",
            ZoomOut = "camera.zoomOut", ZoomIn = "camera.zoomIn", Console = "console.open";

        // The dock
        public const string TabNext = "dock.tabNext", TabPrevious = "dock.tabPrevious";
        public const string Category1 = "dock.category.1", Category2 = "dock.category.2", Category3 = "dock.category.3",
            Category4 = "dock.category.4", Category5 = "dock.category.5", Category6 = "dock.category.6", Category7 = "dock.category.7";

        /// <summary>The dock's category keys, in the order of the dock's categories.</summary>
        public static readonly string[] Categories = { Category1, Category2, Category3, Category4, Category5, Category6, Category7 };

        // Any tool in hand
        public const string Rotate = "tool.rotate", StepLess = "tool.stepLess", StepMore = "tool.stepMore", Confirm = "tool.confirm",
            ToolHelp = "tool.help";

        // Road tools
        public const string RoadStraight = "road.straight", RoadCurved = "road.curved", RoadBulldoze = "road.bulldoze",
            RoadRoundabout = "road.roundabout", RoadUpgrade = "road.upgrade", RoadJunction = "road.junction",
            RoadVertical = "road.vertical", RoadBridge = "road.bridge", RoadDig = "road.dig", RoadLayout = "road.layout";

        /// <summary>The track tool's switch size where a railway drawn branches off track (#1147).</summary>
        public const string RoadSwitch = "road.switch";

        /// <summary>The next of the roads lying over each other under the cursor, for the end of a new one (#1765).</summary>
        public const string RoadLevel = "road.level";

        // Terrain tools
        public const string TerrainRaise = "terrain.raise", TerrainLower = "terrain.lower", TerrainFlatten = "terrain.flatten",
            TerrainSmooth = "terrain.smooth", TerrainRestore = "terrain.restore", ScenarioEditor = "terrain.scenarioEditor";

        // Pipes and cables, transport, service buildings, props
        public const string UtilityOverhead = "utility.overhead", UtilityMains = "utility.mains", TransportMitigation = "transport.mitigation",
            FaceRoad = "service.faceRoad", PropGrid = "props.grid", PropMirror = "props.mirror";

        // Dams
        public const string DamMode = "dam.mode", DamGates = "dam.gates", DamCrestRoad = "dam.crestRoad", DamVillage = "dam.village",
            DamType = "dam.type", DamFlood = "dam.flood";

        // Reference pictures (#700)
        public const string ReferenceShow = "reference.show";

        // Parallel strands
        public const string ToolParallel = "tool.parallel", ParallelSave = "parallel.save", ParallelSelect = "parallel.select",
            ParallelMirror = "parallel.mirror", ParallelReverse = "parallel.reverse", ParallelPreset = "parallel.preset",
            ParallelDuplicate = "parallel.duplicate", ParallelRemove = "parallel.remove", ParallelTurnRound = "parallel.turnRound",
            ParallelVertical = "parallel.vertical";

        // Photo mode
        public const string PhotoHidePanel = "photo.hidePanel";
    }

    /// <summary>
    /// The key map (issue #485): every action the keyboard does and the key it has by default, in one table.
    /// The game's code asks for an action by id (<see cref="KeyIds"/>) and <see cref="KeyBindings"/> says
    /// which key that is for this player (issue #486). Unity-free; the tests keep two actions that can listen at
    /// once from sharing a key.
    /// </summary>
    public static class KeyMap
    {
        static readonly List<KeyAction> s_All = Build();
        static readonly Dictionary<string, KeyAction> s_ById = Index(s_All);

        /// <summary>Every action, in the order the Keys tab lists them.</summary>
        public static IReadOnlyList<KeyAction> All => s_All;

        public static KeyAction Find(string id) => id != null && s_ById.TryGetValue(id, out KeyAction action) ? action : null;

        static Dictionary<string, KeyAction> Index(List<KeyAction> all)
        {
            var map = new Dictionary<string, KeyAction>(StringComparer.Ordinal);
            foreach (KeyAction action in all) map[action.Id] = action;
            return map;
        }

        static List<KeyAction> Build()
        {
            var all = new List<KeyAction>();
            void Add(string id, [Localised] string name, string context, string key, bool ctrl = false, bool shift = false, bool alt = false,
                bool anyShift = false, bool wired = true) =>
                all.Add(new KeyAction { Id = id, Name = name, Context = context, Default = new KeyChord(key, ctrl, shift, alt), AnyShift = anyShift, Wired = wired });

            string G = KeyContexts.Global;
            Add(KeyIds.Pause, Translations.Mark("Pause or resume"), G, "Space");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.Faster, Translations.Mark("Faster"), G, "Period");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.Slower, Translations.Mark("Slower"), G, "Comma");
            Add(KeyIds.RunUntil, Translations.Mark("Run until something needs me"), G, "Slash");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.CalendarPace, Translations.Mark("Calendar pace"), G, "F6");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.QuickSave, Translations.Mark("Quick save"), G, "F5");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.QuickLoad, Translations.Mark("Quick load"), G, "F8");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.Menu, Translations.Mark("Menu"), G, "F10");
            Add(KeyIds.SearchTools, Translations.Mark("Search the tools"), G, "F", ctrl: true);
            Add(KeyIds.Undo, Translations.Mark("Undo the last build"), G, "Z", ctrl: true);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.People, Translations.Mark("People"), G, "H");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.Politics, Translations.Mark("Politics"), G, "P");
            Add(KeyIds.Lines, Translations.Mark("Lines and timetables"), G, "B");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ToolProps, Translations.Mark("Props"), G, "T");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ToolZoning, Translations.Mark("Zoning"), G, "Z");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ToolLandUse, Translations.Mark("Land-use plan"), G, "L");
            Add(KeyIds.PickCycle, Translations.Mark("Pick between what is under the cursor"), G, "Backquote", wired: false);
            Add(KeyIds.Lens1, Translations.Mark("First favourite lens"), G, "F1");
            Add(KeyIds.Lens2, Translations.Mark("Second favourite lens"), G, "F2");
            Add(KeyIds.Lens3, Translations.Mark("Third favourite lens"), G, "F3");
            Add(KeyIds.Lens4, Translations.Mark("Fourth favourite lens"), G, "F4");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.DebugOverlay, Translations.Mark("Debug overlay"), G, "F3", ctrl: true);
            Add(KeyIds.Screenshot, Translations.Mark("Screenshot (with Shift, with the interface)"), G, "F12", anyShift: true);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.PhotoMode, Translations.Mark("Photo mode"), G, "F11");
            Add(KeyIds.ReferenceShow, Translations.Mark("Show or hide the reference pictures"), G, "F7", ctrl: true);
            Add(KeyIds.Follow, Translations.Mark("Follow what is under the cursor"), G, "F");
            Add(KeyIds.FollowView, Translations.Mark("Change the follow view"), G, "V");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.CitizenCam, Translations.Mark("Citizen camera"), G, "C");
            Add(KeyIds.LevelCamera, Translations.Mark("Level the camera"), G, "Home");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.Underground, Translations.Mark("Underground view"), G, "U");
            Add(KeyIds.SliceDeeper, Translations.Mark("Underground slice deeper"), G, "K");
            Add(KeyIds.SliceShallower, Translations.Mark("Underground slice shallower"), G, "I");
            Add(KeyIds.HideWater, Translations.Mark("Hide the water, to see the beds"), G, "I", shift: true);
            Add(KeyIds.PanUp, Translations.Mark("Move the camera forward"), G, "W", wired: false);
            Add(KeyIds.PanDown, Translations.Mark("Move the camera back"), G, "S", wired: false);
            Add(KeyIds.PanLeft, Translations.Mark("Move the camera left"), G, "A", wired: false);
            Add(KeyIds.PanRight, Translations.Mark("Move the camera right"), G, "D", wired: false);
            Add(KeyIds.TurnLeft, Translations.Mark("Turn the camera left"), G, "Q", wired: false);
            Add(KeyIds.TurnRight, Translations.Mark("Turn the camera right"), G, "E", wired: false);
            Add(KeyIds.TiltUp, Translations.Mark("Tilt the camera up"), G, "PageUp", wired: false);
            Add(KeyIds.TiltDown, Translations.Mark("Tilt the camera down"), G, "PageDown", wired: false);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ZoomOut, Translations.Mark("Zoom out"), G, "Minus", wired: false);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ZoomIn, Translations.Mark("Zoom in"), G, "Equals", wired: false);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.Console, Translations.Mark("Console"), G, "C", ctrl: true, shift: true, wired: false);

            string D = KeyContexts.Dock;
            Add(KeyIds.TabNext, Translations.Mark("Next tab of the open category"), D, "Tab");
            Add(KeyIds.TabPrevious, Translations.Mark("Previous tab of the open category"), D, "Tab", shift: true);
            for (int i = 0; i < KeyIds.Categories.Length; i++)
            {
                Add(KeyIds.Categories[i], Translations.Mark("Open a category of the dock"), D, "Digit" + (i + 1), shift: true);
            }

            string T = KeyContexts.Tool;
            Add(KeyIds.Rotate, Translations.Mark("Turn (with Shift, the other way)"), T, "R", anyShift: true);
            Add(KeyIds.StepLess, Translations.Mark("Less of the tool's main value (with Shift, a bigger step)"), T, "LeftBracket", anyShift: true);
            Add(KeyIds.StepMore, Translations.Mark("More of the tool's main value (with Shift, a bigger step)"), T, "RightBracket", anyShift: true);
            Add(KeyIds.Confirm, Translations.Mark("Finish and build"), T, "Enter");
            // Held: the card by the cursor says what to do and the keys (#463). F7, as F1 to F4 are the lenses; Shift may be held with it.
            Add(KeyIds.ToolHelp, Translations.Mark("Show tool help (hold)"), T, "F7", anyShift: true);

            string R = KeyContexts.Road;
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.RoadStraight, Translations.Mark("Straight road"), R, "Digit1");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.RoadCurved, Translations.Mark("Curved road"), R, "Digit2");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.RoadBulldoze, Translations.Mark("Bulldoze"), R, "Digit3");
            Add(KeyIds.RoadRoundabout, Translations.Mark("Roundabout"), R, "O");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.RoadUpgrade, Translations.Mark("Upgrade"), R, "U", shift: true);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.RoadJunction, Translations.Mark("Junction"), R, "J");
            Add(KeyIds.RoadVertical, Translations.Mark("Slope, bridge or tunnel mode"), R, "G");
            Add(KeyIds.RoadBridge, Translations.Mark("Kind of bridge"), R, "B", shift: true);
            Add(KeyIds.RoadDig, Translations.Mark("How a tunnel is dug"), R, "M");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.RoadLayout, Translations.Mark("Tunnel layout"), R, "M", shift: true);
            Add(KeyIds.RoadSwitch, Translations.Mark("Size of the switches where a railway branches off"), R, "X");
            // TRANSLATORS: a key of the road tool, used where bridges and roads lie over each other
            Add(KeyIds.RoadLevel, Translations.Mark("Next level to join, where roads lie over each other"), R, "N");

            string E = KeyContexts.Terrain;
            Add(KeyIds.TerrainRaise, Translations.Mark("Raise the ground"), E, "Digit4");
            Add(KeyIds.TerrainLower, Translations.Mark("Lower the ground"), E, "Digit5");
            Add(KeyIds.TerrainFlatten, Translations.Mark("Flatten the ground"), E, "Digit6");
            Add(KeyIds.TerrainSmooth, Translations.Mark("Smooth the ground"), E, "Digit7");
            Add(KeyIds.TerrainRestore, Translations.Mark("Restore the ground"), E, "Digit8");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ScenarioEditor, Translations.Mark("Scenario editor"), E, "F9");

            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.UtilityOverhead, Translations.Mark("Overhead lines"), KeyContexts.Utility, "Digit9");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.UtilityMains, Translations.Mark("Mains"), KeyContexts.Utility, "Digit0");
            Add(KeyIds.TransportMitigation, Translations.Mark("How an underground dig is kept dry"), KeyContexts.Transport, "M");
            Add(KeyIds.FaceRoad, Translations.Mark("Face the road"), KeyContexts.Service, "O");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.PropGrid, Translations.Mark("Grid size"), KeyContexts.Props, "G");
            Add(KeyIds.PropMirror, Translations.Mark("Mirror the copy"), KeyContexts.Props, "M");

            string A = KeyContexts.Dam;
            Add(KeyIds.DamMode, Translations.Mark("How the dam is operated"), A, "M");
            Add(KeyIds.DamGates, Translations.Mark("How the spillway gates are worked"), A, "Y", shift: true);
            Add(KeyIds.DamCrestRoad, Translations.Mark("Road along the crest"), A, "B", shift: true);
            Add(KeyIds.DamVillage, Translations.Mark("Site of a new village"), A, "N");
            Add(KeyIds.DamType, Translations.Mark("Kind of dam"), A, "T", shift: true);
            Add(KeyIds.DamFlood, Translations.Mark("Design flood of the spillway"), A, "P", shift: true);

            string P = KeyContexts.Parallel;
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ToolParallel, Translations.Mark("Parallel strands"), G, "Y");
            Add(KeyIds.ParallelSave, Translations.Mark("Save the strands"), P, "S", ctrl: true);
            Add(KeyIds.ParallelSelect, Translations.Mark("Next strand (with Shift, the one before)"), P, "Tab", anyShift: true);
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ParallelMirror, Translations.Mark("Mirror"), P, "M");
            // TRANSLATORS: A name or label in the key map. Short text: keep the translation short too
            Add(KeyIds.ParallelReverse, Translations.Mark("Reverse"), P, "Backspace");
            Add(KeyIds.ParallelPreset, Translations.Mark("Next preset (with Shift, the one before)"), P, "N", anyShift: true);
            Add(KeyIds.ParallelDuplicate, Translations.Mark("Duplicate the strand"), P, "Insert");
            Add(KeyIds.ParallelRemove, Translations.Mark("Remove the strand"), P, "Delete");
            Add(KeyIds.ParallelTurnRound, Translations.Mark("Turn the path round"), P, "X");
            Add(KeyIds.ParallelVertical, Translations.Mark("Slope, bridge or tunnel mode"), P, "G");

            Add(KeyIds.PhotoHidePanel, Translations.Mark("Hide the photo panel"), KeyContexts.Photo, "H", shift: true);
            return all;
        }

        /// <summary>
        /// Pairs of actions that can listen at once and have the same key, each pair once. With
        /// <paramref name="chordOf"/> null, the defaults.
        /// </summary>
        public static List<(KeyAction, KeyAction)> Clashes(Func<KeyAction, KeyChord> chordOf = null)
        {
            chordOf ??= a => a.Default;
            var clashes = new List<(KeyAction, KeyAction)>();
            for (int i = 0; i < s_All.Count; i++)
            {
                for (int j = i + 1; j < s_All.Count; j++)
                {
                    if (Clash(s_All[i], chordOf(s_All[i]), s_All[j], chordOf(s_All[j]))) clashes.Add((s_All[i], s_All[j]));
                }
            }

            return clashes;
        }

        /// <summary>Whether the two actions, on these chords, can be pressed together by one key press.</summary>
        public static bool Clash(KeyAction a, KeyChord chordA, KeyAction b, KeyChord chordB) =>
            a != b && KeyContexts.Overlap(a.Context, b.Context) && chordA.Collides(chordB, a.AnyShift, b.AnyShift);
    }
}
