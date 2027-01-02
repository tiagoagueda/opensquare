using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Scripting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Preferences of the person at this machine: language, units, UI size,
    /// which advisors speak, and the new-game choices to start from next time.
    /// Nothing here changes the simulation, so it is not part of a save and can
    /// differ between multiplayer players. Stored as JSON in the persistent
    /// data folder.
    /// </summary>
    [Serializable]
    public sealed class UserSettings
    {
        public const string FileName = "settings.json";

        /// <summary>Language code (BCP 47: "en-GB", "pt-PT"). The game is written in en-GB.</summary>
        public string Language = Translations.English;
        public UnitSystem Units = UnitSystem.Metric;
        public float UiScale = 1f;
        /// <summary>The full-screen checkbox from before #1268: read only to migrate old files (<see cref="ScreenStart.Migrate"/>), written in step with <see cref="WindowMode"/>.</summary>
        public bool Fullscreen = true;

        /// <summary>Accessibility: shows the keyboard key beside each button that has one. Off by default (the tooltips always name it).</summary>
        public bool ShowKeyHints;

        /// <summary>The camera glances at what earned an achievement and comes back (docs/ACHIEVEMENTS.md "Celebration").</summary>
        public bool AchievementCameraGlance = true;

        /// <summary>The next-goal card of a sandbox (docs/UI.md "Next-goal card").</summary>
        public bool SandboxGoalCard = true;

        /// <summary>The year in review opens when a year ends (docs/UI.md "Year in review").</summary>
        public bool YearInReview = true;

        /// <summary>The news ticker above the toolbar (docs/UI.md "News ticker").</summary>
        public bool NewsTicker = true;

        /// <summary>Areas the news ticker does not read out; the timeline still shows them (docs/UI.md "News ticker").</summary>
        public NotificationArea[] TickerMutedAreas = Array.Empty<NotificationArea>();

        /// <summary>Life events and rare surprises are told in the feed (#759, #789, docs/PEOPLE.md "News of the city's people").</summary>
        public bool SurprisesAndLifeEvents = true;

        /// <summary>Opening a saved city shows what happened while it was last played (docs/UI.md "Since you last played").</summary>
        public bool SinceLastPlayed = true;

        /// <summary>Accessibility: lightning glows faintly and rarely, and the camera cuts instead of flying (<see cref="MotionComfort"/>). Off by default.</summary>
        public bool ReducedMotion;

        /// <summary>Accessibility: the colours of the interface and the lenses (issue #487). Old settings files have none: Normal.</summary>
        public ColourPalette Palette = ColourPalette.Normal;

        /// <summary>Accessibility: text bigger than designed, apart from <see cref="UiScale"/> (issue #487).</summary>
        public TextSize TextSize = TextSize.Normal;

        // Camera (<see cref="CameraPreferences"/>): speeds are multiples of the normal one.
        public float CameraPanSpeed = 1f;
        public float CameraTurnSpeed = 1f;
        public float CameraZoomSpeed = 1f;
        public bool EdgeScrolling = true;
        public bool InvertTurn;
        public bool InvertTilt;
        public bool InvertZoom;

        // Graphics. A first launch chooses them from the machine (<see cref="FirstLaunchGraphics"/>, issue #1013); these are a strong machine's.
        /// <summary>Quality level by name (Unity quality settings); empty for the project's default.</summary>
        public string Quality = string.Empty;
        public bool VSync = true;
        /// <summary>Frames per second cap; 0 for none (or the screen's rate with vertical sync).</summary>
        public int FrameRateCap = 0;
        /// <summary>Resolution in full screen; 0 for the screen's own.</summary>
        public int ResolutionWidth;
        public int ResolutionHeight;
        /// <summary>3D rendering resolution relative to the screen (the interface stays sharp).</summary>
        public float RenderScale = 1f;
        /// <summary>How far shadows reach, metres. A city seen from 4 km needs long shadows.</summary>
        public float ShadowDistance = 1500f;
        /// <summary>How near the camera walls, levees, quays and canal walls are drawn as their modelled pieces, metres; farther, as a simpler shape (issue #890).</summary>
        public float WallDetailDistance = Presentation.Utilities.NetworkLinesView.DefaultDetailDistanceM;
        /// <summary>Antialiasing samples: 1 (off), 2, 4 or 8.</summary>
        public int Msaa = 4;
        /// <summary>With a tool in hand at night, a soft pool of light follows the pointer (<see cref="Presentation.Sky.NightWork"/>, issue #596). Off by default.</summary>
        public bool NightSpotlight;
        /// <summary>How much the night is lit while building (<see cref="Presentation.Sky.NightWork.LiftStrength"/>, issue #596): 0 (off) to 0.6, 0.3 by default.</summary>
        public float NightLift = Presentation.Sky.NightWork.DefaultLift;
        // Graphics: upscale (#1268)
        /// <summary>How the city is brought up to the screen below 100 % render scale (<see cref="Core.Setup.UpscaleHdr"/>).</summary>
        public Core.Setup.Upscaler Upscaler = Core.Setup.Upscaler.Automatic;
        /// <summary>FSR 1 sharpening, 0 to 1; URP's default.</summary>
        public float FsrSharpness = Core.Setup.UpscaleHdr.DefaultSharpness;
        /// <summary>HDR output on an HDR screen; off by default (the game starts in SDR).</summary>
        public bool HdrOutput;
        /// <summary>Brightness of white (the interface, paper white) on an HDR screen, nits, 80 to 400.</summary>
        public float HdrPaperWhite = Core.Setup.UpscaleHdr.DefaultPaperWhite;

        // Graphics: window (#1268)
        /// <summary>How the game fills the screen. Files from before it have only <see cref="Fullscreen"/>: on is borderless, off windowed.</summary>
        public WindowMode WindowMode = WindowMode.Borderless;
        /// <summary>The monitor the game opens on, by name (<c>DisplayInfo.name</c>); empty for wherever the window opens.</summary>
        public string MonitorName = string.Empty;
        /// <summary>The monitor's place in Unity's list, for two monitors of one name, or one without a name; -1 for none.</summary>
        public int MonitorIndex = -1;
        /// <summary>Refresh rate in exclusive full screen, as a fraction (Hz = numerator / denominator); 0 for the monitor's own.</summary>
        public int RefreshNumerator;
        public int RefreshDenominator;

        // Graphics: pacing (#1268)
        /// <summary>Frames a second while another window is in front: 0 (no cap), 5, 15 or 30 (<see cref="FramePacing"/>). Old settings files have none: 15, as #1013 had it.</summary>
        public int BackgroundFrameRate = FramePacing.DefaultBackgroundRate;
        /// <summary>A paused city nobody touches draws about 20 frames a second (<see cref="FramePacing"/>). On by default.</summary>
        public bool ReduceIdleFrames = true;

        // Graphics: quality (#1268). Steps of Core.Setup.GraphicsQuality; -1 follows the quality level (a file from before them).
        /// <summary>Texture quality: 0 full, 1 half, 2 quarter (the mipmap limit); -1 follows the quality level.</summary>
        public int TextureQuality = GraphicsQuality.Unset;
        /// <summary>Texture filtering (anisotropic): 0 off, 1 on, 2 forced; -1 follows the quality level.</summary>
        public int TextureFiltering = GraphicsQuality.Unset;
        /// <summary>Shadow quality (the main light's shadow map): 0 low (1024), 1 medium (2048), 2 high (4096), 3 very high (8192); -1 leaves the project's.</summary>
        public int ShadowQuality = GraphicsQuality.Unset;
        /// <summary>Object detail distance (lodBias, meshLodThreshold): 0 near, 1 medium, 2 far, 3 very far; -1 follows the quality level.</summary>
        public int ObjectDetail = GraphicsQuality.Unset;

        // Graphics: perf (#1268)
        /// <summary>The frame-rate overlay: 0 off, 1 frames a second only, 2 detailed (<see cref="PerfOverlay"/>).</summary>
        public int PerfOverlay;

        // Sound.
        public float MasterVolume = 0.8f;
        public float EffectsVolume = 1f;
        public float AmbienceVolume = 1f;
        public float InterfaceVolume = 0.8f;
        public bool MuteInBackground = true;

        /// <summary>Music and city sounds are lowered while a critical alert or a warning siren sounds (#1933).</summary>
        public bool LowerSoundsForWarnings = true;

        /// <summary>The asset editor's sound button (#1935). Its build has its own settings file.</summary>
        public bool AssetEditorSound = true;

        // Music.
        public bool MusicEnabled = true;
        public float MusicVolume = 0.6f;
        public bool MusicShuffle = true;

        /// <summary>What the music controls play: the game's playlist, another app's music through the system, or whichever plays.</summary>
        public MusicSource MusicSource = MusicSource.Game;

        /// <summary>Tracks left out of the playlist (<see cref="MusicTrack.Key"/>).</summary>
        public string[] ExcludedMusic = Array.Empty<string>();

        /// <summary>The tools and options pinned to the favourites bar, by id (<see cref="HudFavourites"/>).</summary>
        public string[] Favourites = Array.Empty<string>();

        /// <summary>The map modes on F1 to F4, by id; an empty place has none (<see cref="LensFavourites"/>, M12 F2).</summary>
        public string[] LensFavourites = new string[UI.LensFavourites.Count];

        /// <summary>The contour lines' interval in metres; 0 follows the camera (M12 F2, #413).</summary>
        public float ContourInterval;

        /// <summary>How strong the contour lines are, 0.1 to 1 (M12 F2, #413).</summary>
        public float ContourOpacity = Core.Terrain.ContourIntervals.DefaultOpacity;

        /// <summary>Whether the contour lines' heights are written on the map (M12 w4, #413).</summary>
        public bool ContourHeights = true;

        /// <summary>Whether the water surface is hidden so the beds show (#1267): a view, kept here and never in the save.</summary>
        public bool HideWater;

        /// <summary>The dock's tools used last, newest first, by id (<see cref="Core.Dock.DockTray"/>): a tab shows a few of them first (#460).</summary>
        public string[] RecentTools = Array.Empty<string>();

        /// <summary>The keys the player changed, as "action id=Chord" lines; the rest keep the key map's defaults (<see cref="Core.Keys.KeyBindings"/>, M12 H2, #486).</summary>
        public string[] KeyOverrides = Array.Empty<string>();

        /// <summary>The angle Shift snaps a line being drawn to, in degrees: 5, 15 or 45 (<see cref="Core.Draw.DrawAids"/>, M12 H2, #598).</summary>
        public int DrawSnapStep = Core.Draw.DrawAids.DefaultStep;

        /// <summary>The length and angle by the cursor while a line is drawn (M12 H2, #598).</summary>
        public bool DrawReadout = true;

        /// <summary>The round length Shift brings a line being drawn to, in metres: 0 (off), 1, 5 or 10 (<see cref="Core.Draw.DrawAids"/>, M12 w4 T, #598).</summary>
        public int DrawLengthStep = Core.Draw.DrawAids.DefaultLengthStep;

        /// <summary>Minutes of play (unpaused) between autosaves; 0 switches autosave off.</summary>
        public int AutosaveMinutes = 10;

        /// <summary>How many autosaves are kept; the oldest is overwritten.</summary>
        public int AutosaveSlots = 3;

        /// <summary>Multiplayer: when this machine goes out of sync, also save its state next to the desync report (docs/MULTIPLAYER.md, "Desync detection").</summary>
        public bool MultiplayerSaveOnDesync;

        // Markers over the city (UI/Markers/CityMarkers.cs).
        /// <summary>Icons over buildings with problems.</summary>
        public bool ShowProblemIcons = true;
        /// <summary>The kinds of problem whose icons are left out (<see cref="BuildingProblem"/> bits).</summary>
        public int HiddenProblems;
        /// <summary>Progress bars over building sites and road works.</summary>
        public bool ShowSiteProgress = true;
        /// <summary>A short card on the building or road under the cursor.</summary>
        public bool ShowHoverCard = true;
        /// <summary>Street names along the streets at close zoom (UI/Hud/StreetLabels.cs, issue #627).</summary>
        public bool ShowStreetNames = true;

        // The journey planner's traveller (#717).
        public bool JourneyCar = true;
        public bool JourneyBike = true;

        /// <summary>The road menu's switch: streets picked there come bare, without their starter water main and power cable (issue #638).</summary>
        public bool BareStreets;

        /// <summary>Lowest importance the notification timeline shows by default.</summary>
        public Importance TimelineMinimum = Importance.Info;

        // The auto-pause rules (issue #709): which new alerts pause the game.
        public bool PauseOnDisasterWarnings = true;
        public bool PauseOnElections = true;
        public bool PauseOnBankruptcyWarnings = true;

        /// <summary>The least important notification "run to the next notification" stops at (issue #710).</summary>
        public Importance RunUntilMinimum = Importance.Warning;

        public PauseChoices PauseChoices => new PauseChoices(PauseOnDisasterWarnings, PauseOnElections, PauseOnBankruptcyWarnings);

        /// <summary>Advisors that are switched off, by area. The advisor system skips them (<see cref="InstallAdvisorMutes"/>).</summary>
        public NotificationArea[] MutedAdvisors = Array.Empty<NotificationArea>();

        /// <summary>
        /// Address of the map tiles shown when picking a real place, with {z},
        /// {x} and {y}. The default is OpenStreetMap's own tile server, which
        /// allows light use with attribution; point it at another server for
        /// heavy use.
        /// </summary>
        public string TileServer = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";

        /// <summary>Place search (Nominatim API). Answers are cached for a few days (<see cref="PlaceSearch"/>).</summary>
        public string SearchServer = "https://nominatim.openstreetmap.org/search";

        /// <summary>Elevation tiles for a real map, with {0} for the tile's name (issue #1010, <see cref="Core.Terrain.Import.MapServices"/>).</summary>
        public string ElevationServer = Core.Terrain.Import.MapServices.DefaultElevation;

        /// <summary>The global sea-floor grid a real map's depths come from, with {west}, {south}, {east}, {north} and optionally {width}, {height} (issue #1266, <see cref="Core.Terrain.Import.SeaFloorServices"/>).</summary>
        public string SeaFloorServer = Core.Terrain.Import.SeaFloorServices.DefaultGlobal;

        /// <summary>The finer sea-floor grid over European seas (EMODnet), the same way (issue #1266).</summary>
        public string EuropeanSeaFloorServer = Core.Terrain.Import.SeaFloorServices.DefaultEuropean;

        /// <summary>The Overpass servers a real map's OpenStreetMap data comes from, tried in turn (issue #1010).</summary>
        public string[] OverpassServers = (string[])Core.Terrain.Import.MapServices.DefaultOverpass.Clone();

        /// <summary>Geofabrik's list of regions, whose extracts a real map's OpenStreetMap data comes from (issue #1099).</summary>
        public string ExtractIndex = Core.Terrain.Import.MapServices.DefaultExtractIndex;

        /// <summary>Real maps ask the Overpass servers instead of using Geofabrik's extracts (issue #1099); off, for a self-hosted Overpass later (#1158).</summary>
        public bool OverpassForRealMaps;

        /// <summary>The project's own Overpass server, for small real maps (#1158); empty by default: no address is built in.</summary>
        public string OwnOverpassServer = string.Empty;

        /// <summary>The largest real map, square kilometres, asked of <see cref="OwnOverpassServer"/>; bigger ones use Geofabrik's extracts.</summary>
        public int OwnOverpassMaxKm2 = Core.Terrain.Import.MapSourceChoice.DefaultMaxAreaKm2;

        /// <summary>The report relay that files "Report an issue" without an account (issue #834, Tools/report-relay).</summary>
        public string ReportServer = "https://report.tiagoagueda.com";

        // The update check and self-upgrade (issue #869, docs/UPDATES.md), and the support heart (issue #863).
        /// <summary>Ask, at most once a day, whether a newer version is out. Only release builds ever ask (docs/PRIVACY.md, "The update check").</summary>
        public bool CheckForUpdates = true;

        /// <summary>Where the latest release is asked for: Forgejo's (or GitHub's) <c>releases/latest</c>, https only.</summary>
        public string UpdateServer = Core.Updates.ReleaseFiles.DefaultServer;

        /// <summary>Where a release's files are downloaded from: <c>&lt;this&gt;/v&lt;version&gt;/&lt;file&gt;</c>, https only.</summary>
        public string UpdateDownloads = Core.Updates.ReleaseFiles.DefaultDownloads;

        /// <summary>When the last check got an answer, in Unix seconds; 0 for never.</summary>
        public long UpdateLastCheckUnix;

        /// <summary>The latest release that answer named, its first lines of notes and its page: the menu shows them without asking again.</summary>
        public string UpdateLatestVersion = string.Empty;
        public string UpdateLatestNotes = string.Empty;
        public string UpdateLatestPage = string.Empty;

        /// <summary>"Skip this version": the notice stays quiet until a newer one is out.</summary>
        public string UpdateSkippedVersion = string.Empty;

        /// <summary>"Later": the notice stays quiet until then, in Unix seconds.</summary>
        public long UpdateRemindAfterUnix;

        /// <summary>Minutes a city has been open, counted on this machine only, for the support heart (<see cref="Core.Licences.SupportHint"/>).</summary>
        public int PlayMinutes;

        /// <summary>The version the support heart was last shown for; it shows once per version.</summary>
        public string SupportHintVersion = string.Empty;

        /// <summary>The most characters of release notes kept in the settings.</summary>
        public const int MaxCachedNotes = 800;

        /// <summary>The choices of the last new game, offered again.</summary>
        public GameSetup LastSetup = GameSetup.ForNewGame();

        /// <summary>The layout of the last generated map (issue #892): the four sides, the middle and the sliders; its seed is not used.</summary>
        public Core.Terrain.ProceduralSettings LastGround = Core.Terrain.ProceduralSettings.PageDefault(0); // some woods, a few reserves (#956)

        /// <summary>The size, metres, climate type and natural hazards of the last generated map (issue #1822); read through <see cref="Core.Terrain.MapCode.CleanSide"/>.</summary>
        public float LastGeneratedWidth = 8_000f;
        public float LastGeneratedLength = 8_000f;
        public string LastGeneratedClimate = Core.Sky.ClimateCatalog.DefaultTypeId;
        public string LastGeneratedHazards = Core.Disasters.PlaceHazards.UsualId;

        /// <summary>Last real place picked: latitude, longitude, width and length in metres.</summary>
        public double LastLatitude = 38.7223;
        public double LastLongitude = -9.1393;
        public float LastWidth = 12_000f;
        public float LastLength = 8_000f;
        public float LastCellSize = 8f;

        static UserSettings s_Current;

        public static UserSettings Current => s_Current ??= Load();

        public static string Path => System.IO.Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>
        /// A scripted or CI launch (<c>-osfreshsettings</c>, <c>-osnewmap</c>, the HUD scripts) starts from default
        /// settings and keeps them to itself: it reads no settings file and writes none, so a seed or layout an earlier run
        /// left cannot change the map, and a player's own file is never touched.
        /// </summary>
        public static bool Fresh { get; } = ScriptedLaunch.UsesDefaultSettings(Environment.GetCommandLineArgs());

        public bool IsAdvisorMuted(NotificationArea area) => Array.IndexOf(MutedAdvisors, area) >= 0;

        public void SetAdvisorMuted(NotificationArea area, bool muted)
        {
            bool now = IsAdvisorMuted(area);
            if (muted == now)
            {
                return;
            }

            var list = new System.Collections.Generic.List<NotificationArea>(MutedAdvisors);
            if (muted) list.Add(area);
            else list.Remove(area);
            MutedAdvisors = list.ToArray();
        }

        public bool IsTickerMuted(NotificationArea area) => Array.IndexOf(TickerMutedAreas, area) >= 0;

        public void SetTickerMuted(NotificationArea area, bool muted)
        {
            if (muted == IsTickerMuted(area)) return;
            var list = new System.Collections.Generic.List<NotificationArea>(TickerMutedAreas);
            if (muted) list.Add(area);
            else list.Remove(area);
            TickerMutedAreas = list.ToArray();
        }

        /// <summary>The advisors (Simulation) ask the current settings which areas are muted.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallAdvisorMutes() =>
            OpenSquare.Simulation.Advisors.AdvisorSystem.IsMuted = area => Current.IsAdvisorMuted(area);

        /// <summary>The citizens' news (issues #759, #789) asks the current settings whether to tell it.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallLifeNews() => OpenSquare.Core.People.LifeNews.Wanted = () => Current.SurprisesAndLifeEvents;

        /// <summary>Settings from before en-GB was the base ("en", "pt") are read as today's codes.</summary>
        public static string NormaliseLanguage(string code)
        {
            string n = LanguageCode.Normalise(code);
            return n.Length == 0 || n == "en" ? Translations.English : n;
        }

        static bool s_DamagedNotice;

        /// <summary>
        /// The first start screen is still to be shown (#1997): there was no settings file, and the game was started
        /// by a player, not by tests or a script. The menu clears it when it shows the screen.
        /// </summary>
        public static bool FirstStartDue { get; set; }

        /// <summary>
        /// The menu's notice, once: the settings file could not be read, so the defaults are in use and the
        /// damaged file is kept as <c>settings.json.bad</c> (#1026). Null when there is nothing to say.
        /// </summary>
        public static string TakeDamagedNotice()
        {
            _ = Current; // the file is read when the settings are first asked for
            if (!s_DamagedNotice) return null;
            s_DamagedNotice = false;
            return Translations.T("Your settings could not be read, so the defaults are in use. The damaged file is kept as settings.json.bad.");
        }

        /// <summary>
        /// Reads the settings file at <paramref name="path"/>. A file that cannot be read is kept beside it as
        /// <c>.bad</c>, so saving over it loses nothing, and the defaults are returned.
        /// </summary>
        public static UserSettings ReadFile(string path)
        {
            try
            {
                var settings = new UserSettings();
                string json = File.ReadAllText(path);
                JsonUtility.FromJsonOverwrite(json, settings);
                // Settings from before the window mode (#1268) have only the full-screen checkbox.
                settings.WindowMode = ScreenStart.Migrate(ScreenStart.HasWindowMode(json), settings.WindowMode, settings.Fullscreen);
                // Settings from before nature reserves (#956) offer a few, as a first game does.
                if (!json.Contains("\"" + nameof(Core.Terrain.ProceduralSettings.Reserves) + "\""))
                {
                    settings.LastGround.Reserves = Core.Terrain.ReserveAmount.AFew;
                }

                // Settings from before landforms (#961) offer them, as a first game does.
                if (!json.Contains("\"" + nameof(Core.Terrain.ProceduralSettings.Landforms) + "\""))
                {
                    settings.LastGround.Landforms = Core.Terrain.LandformsChoice.On;
                }

                // Settings from before the construction speed (#633) offer the new game's default.
                if (settings.LastSetup != null && !json.Contains("\"" + nameof(GameSetup.ConstructionSpeed) + "\""))
                {
                    settings.LastSetup.ConstructionSpeed = GameSetup.NewGameConstructionSpeed;
                }

                return settings;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"OpenSquare: could not read {path}, kept as .bad and using defaults ({e.Message})");
                try
                {
                    File.Copy(path, path + ".bad", true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }

                s_DamagedNotice = true;
                return new UserSettings();
            }
        }

        public static UserSettings Load()
        {
            var settings = new UserSettings();
            bool firstLaunch = !Fresh && !File.Exists(Path);
            if (!Fresh && File.Exists(Path))
            {
                settings = ReadFile(Path);
            }

            settings.Language = NormaliseLanguage(settings.Language);
            settings.LastSetup ??= GameSetup.ForNewGame();
            settings.LastGround = Core.Terrain.MapLayoutSpec.Clean(settings.LastGround);
            if (!ConstructionSpeeds.IsValid(settings.LastSetup.ConstructionSpeed)) settings.LastSetup.ConstructionSpeed = GameSetup.NewGameConstructionSpeed;
            // The difficulty (#645): settings from before it, or edited out of range, are brought within it.
            GameSetup last = settings.LastSetup;
            last.StartMoneyPercent = Difficulty.Clamp(last.StartMoneyPercent, Difficulty.MinStartMoney, Difficulty.MaxStartMoney);
            last.DemandPercent = Difficulty.Clamp(last.DemandPercent, Difficulty.MinDemand, Difficulty.MaxDemand);
            last.UpkeepPercent = Difficulty.Clamp(last.UpkeepPercent, Difficulty.MinUpkeep, Difficulty.MaxUpkeep);
            settings.MutedAdvisors ??= Array.Empty<NotificationArea>();
            settings.TickerMutedAreas ??= Array.Empty<NotificationArea>();
            settings.ExcludedMusic ??= Array.Empty<string>();
            settings.ElevationServer = Core.Terrain.Import.MapServices.CleanElevation(settings.ElevationServer);
            settings.OverpassServers = Core.Terrain.Import.MapServices.CleanOverpass(settings.OverpassServers);
            settings.SeaFloorServer = Core.Terrain.Import.SeaFloorServices.CleanAddress(settings.SeaFloorServer, Core.Terrain.Import.SeaFloorServices.DefaultGlobal);
            settings.EuropeanSeaFloorServer = Core.Terrain.Import.SeaFloorServices.CleanAddress(settings.EuropeanSeaFloorServer, Core.Terrain.Import.SeaFloorServices.DefaultEuropean);
            settings.OwnOverpassServer = Core.Terrain.Import.MapSourceChoice.CleanOwn(settings.OwnOverpassServer);
            settings.OwnOverpassMaxKm2 = Core.Terrain.Import.MapSourceChoice.ClampMaxArea(settings.OwnOverpassMaxKm2);
            settings.Favourites = HudFavourites.Clean(settings.Favourites);
            settings.LensFavourites = UI.LensFavourites.Clean(settings.LensFavourites);
            settings.ContourInterval = Core.Terrain.ContourIntervals.ClampOverride(settings.ContourInterval);
            settings.ContourOpacity = Core.Terrain.ContourIntervals.ClampOpacity(settings.ContourOpacity);
            settings.RecentTools = Core.Dock.DockTray.Clean(settings.RecentTools);
            settings.KeyOverrides = Core.Keys.KeyBindings.Clean(settings.KeyOverrides);
            settings.DrawSnapStep = Core.Draw.DrawAids.ClampStep(settings.DrawSnapStep);
            settings.DrawLengthStep = Core.Draw.DrawAids.ClampLengthStep(settings.DrawLengthStep);
            if (!(settings.WallDetailDistance >= 500f && settings.WallDetailDistance <= 20000f)) settings.WallDetailDistance = Presentation.Utilities.NetworkLinesView.DefaultDetailDistanceM;
            settings.TextureQuality = GraphicsQuality.ClampTexture(settings.TextureQuality);
            settings.TextureFiltering = GraphicsQuality.ClampFiltering(settings.TextureFiltering);
            settings.ShadowQuality = GraphicsQuality.ClampShadow(settings.ShadowQuality);
            settings.ObjectDetail = GraphicsQuality.ClampDetail(settings.ObjectDetail);
            settings.CameraPanSpeed = CameraPreferences.ClampSpeed(settings.CameraPanSpeed);
            settings.CameraTurnSpeed = CameraPreferences.ClampSpeed(settings.CameraTurnSpeed);
            settings.CameraZoomSpeed = CameraPreferences.ClampSpeed(settings.CameraZoomSpeed);
            settings.Palette = ColourPalettes.Clean(settings.Palette);
            settings.TextSize = ColourPalettes.Clean(settings.TextSize);
            if (!Enum.IsDefined(typeof(MusicSource), settings.MusicSource)) settings.MusicSource = MusicSource.Game;
            // #869: the update fields are read back as carefully as an answer from the network: an edited file is a file like any other.
            settings.UpdateServer = Core.Updates.ReleaseFiles.CleanServer(settings.UpdateServer);
            settings.UpdateDownloads = Core.Updates.ReleaseFiles.CleanDownloads(settings.UpdateDownloads);
            settings.UpdateLatestVersion = Core.Updates.ReleaseVersion.Parse(settings.UpdateLatestVersion)?.Text ?? string.Empty;
            settings.UpdateSkippedVersion = Core.Updates.ReleaseVersion.Parse(settings.UpdateSkippedVersion)?.Text ?? string.Empty;
            settings.UpdateLatestNotes = Core.Updates.ReleaseInfo.Plain(settings.UpdateLatestNotes, MaxCachedNotes, singleLine: false);
            settings.UpdateLatestPage = Core.Updates.ReleaseInfo.SameHostHttps(settings.UpdateLatestPage, settings.UpdateServer) ?? string.Empty;
            settings.SupportHintVersion ??= string.Empty;
            settings.WindowMode = ScreenStart.Clean(settings.WindowMode);
            settings.MonitorName ??= string.Empty;
            if (settings.RefreshNumerator <= 0 || settings.RefreshDenominator <= 0) settings.RefreshNumerator = settings.RefreshDenominator = 0;
            if (settings.PlayMinutes < 0) settings.PlayMinutes = 0;
            // -osmods (#983): the packages a scripted launch names, in place of the last setup's, so the menu's
            // new game and the host's lobby offer them too. Fresh, so never written back.
            string[] asked = LaunchPackages();
            if (asked != null) settings.LastSetup.EnabledMods = asked;

            // The first launch (#1013): graphics for this machine, saved so the options page shows them.
            if (firstLaunch && !Application.isBatchMode)
            {
                FirstLaunchGraphics.Choose(settings);
                settings.Save();
                FirstStartDue = !ScriptedLaunch.HasSwitches(Environment.GetCommandLineArgs());
            }
            else if (Fresh && ScriptedLaunch.AsksMachinePreset(Environment.GetCommandLineArgs()))
            {
                // -osmachinepreset (#1013): the machine's graphics in a scripted launch, which still writes no settings file.
                FirstLaunchGraphics.Choose(settings);
            }

            return settings;
        }

        /// <summary>
        /// The community packages <c>-osmods</c> names (#983), or null without it; <c>-osmods last</c>
        /// reads them from the player's settings file, which such a launch otherwise ignores.
        /// </summary>
        public static string[] LaunchPackages() =>
            ScriptedLaunch.RequestedPackages(Environment.GetCommandLineArgs(), ReadLastEnabledMods);

        /// <summary>The packages the settings file's last setup had on, read and never written; none without a file.</summary>
        static string[] ReadLastEnabledMods()
        {
            try
            {
                if (!File.Exists(Path)) return Array.Empty<string>();
                var read = new UserSettings();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(Path), read);
                return read.LastSetup?.EnabledMods ?? Array.Empty<string>();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"OpenSquare: -osmods last could not read {Path} ({e.Message}); core packages only");
                return Array.Empty<string>();
            }
        }

        /// <summary>A game started without the menu (-osmap and the like) loads the packages -osmods names.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallLaunchPackages() => OpenSquare.Scripting.GameContent.LaunchPackages = LaunchPackages;

        /// <summary>The water view switched (key, toolbar, layer or switch): kept for the next session (#1267).</summary>
        static void KeepHideWater()
        {
            UserSettings settings = Current;
            if (settings.HideWater == Presentation.Terrain.WaterView.Hidden) return;
            settings.HideWater = Presentation.Terrain.WaterView.Hidden;
            settings.Save();
        }

        public void Save()
        {
            if (Fresh) return;
            try
            {
                Directory.CreateDirectory(Application.persistentDataPath);
                Fullscreen = WindowMode != WindowMode.Windowed; // for an older version reading this file
                WriteFile(Path, JsonUtility.ToJson(this, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"OpenSquare: could not save settings to {Path} ({e.Message})");
            }
        }

        /// <summary>
        /// Writes the text to a temporary file, flushes it to disk, then swaps it in, so a crash or a power cut
        /// leaves the old file whole (the saves do the same, <see cref="OpenSquare.Core.Saving.SaveFile.WriteFile"/>; #1026).
        /// </summary>
        public static void WriteFile(string path, string text)
        {
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
                stream.Flush(true);
            }

            if (File.Exists(path))
            {
                File.Replace(temp, path, null);
            }
            else
            {
                File.Move(temp, path);
            }
        }

        /// <summary>The game's own translation files.</summary>
        public static string ShippedLanguagesFolder => System.IO.Path.Combine(Application.streamingAssetsPath, "Languages");

        /// <summary>The player's community translation files; they win over every other source.</summary>
        public static string CommunityLanguagesFolder => System.IO.Path.Combine(Application.persistentDataPath, "Languages");

        /// <summary>Folders searched for translation files: shipped first, then the player's own (which win).</summary>
        public static string[] LanguageFolders => new[] { ShippedLanguagesFolder, CommunityLanguagesFolder };

        /// <summary>
        /// Where translations come from, weakest first: the game's own files,
        /// the packages' <c>languages/</c> files (the game's, then the other
        /// installed ones, <see cref="PackageLanguages.Sources"/>), the player's community files.
        /// </summary>
        public static List<TranslationSource> LanguageSources
        {
            get
            {
                var sources = new List<TranslationSource> { TranslationSource.Folder(ShippedLanguagesFolder) };
                sources.AddRange(PackageLanguages.Sources);
                sources.Add(TranslationSource.Folder(CommunityLanguagesFolder));
                return sources;
            }
        }

        /// <summary>Loads the chosen language again from every source (after packages change, or a file was added).</summary>
        public void ReloadLanguage()
        {
            var warnings = new List<string>();
            Translations.Load(Language, LanguageSources, warnings);
            foreach (string w in warnings)
            {
                Debug.LogWarning("OpenSquare: " + w);
            }
        }

        /// <summary>
        /// Puts the language, units and UI size in force; with
        /// <paramref name="window"/>, the window mode, resolution and monitor too (left alone at
        /// start-up, where <see cref="ScreenStart"/> decides, so the player's own -screen-fullscreen switch wins).
        /// </summary>
        public void Apply(bool window = false)
        {
            if (Translations.Language != Language)
            {
                ReloadLanguage();
            }

            DisplayUnits.System = Units;
            Ui.ApplyScale(UiScale);
            Ui.ApplyKeyHints(ShowKeyHints);
            Core.Keys.KeyBindings.Current = Core.Keys.KeyBindings.FromSettings(KeyOverrides);
            Core.Draw.DrawAids.StepDegrees = Core.Draw.DrawAids.ClampStep(DrawSnapStep);
            Core.Draw.DrawAids.ShowReadout = DrawReadout;
            Core.Draw.DrawAids.LengthStepMetres = Core.Draw.DrawAids.ClampLengthStep(DrawLengthStep);
            ColourPalettes.Current = Palette;
            Presentation.Terrain.TerrainContours.Interval = ContourInterval;
            Presentation.Terrain.TerrainContours.Opacity = ContourOpacity;
            Presentation.Terrain.TerrainContours.Labels = ContourHeights;
            Presentation.Terrain.WaterView.SetHidden(HideWater);
            Presentation.Terrain.WaterView.Changed -= KeepHideWater;
            Presentation.Terrain.WaterView.Changed += KeepHideWater;
            Ui.ApplyAppearance(Palette, TextSize);
            if (window && !Application.isEditor)
            {
                WindowScreen.Apply(ScreenStart.FromSettings(ScreenChoice, WindowScreen.Platform, WindowScreen.MonitorNames()));
            }

            GraphicsOptions.Apply(this);
            ApplyCamera();
            Core.Terrain.Import.MapServices.Use(ElevationServer, OverpassServers);
            Core.Terrain.Import.MapServices.UseExtracts(ExtractIndex, OverpassForRealMaps);
            Core.Terrain.Import.MapServices.UseOwnOverpass(OwnOverpassServer, OwnOverpassMaxKm2);
            Core.Terrain.Import.SeaFloorServices.Use(SeaFloorServer, EuropeanSeaFloorServer);

            GameAudio.Master = MasterVolume;
            GameAudio.SetVolume(AudioChannel.Effects, EffectsVolume);
            GameAudio.SetVolume(AudioChannel.Ambience, AmbienceVolume);
            GameAudio.SetVolume(AudioChannel.Interface, InterfaceVolume);
            GameAudio.SetVolume(AudioChannel.Music, MusicVolume);
            GameAudio.MuteInBackground = MuteInBackground;
            GameAudio.LowerForWarnings = LowerSoundsForWarnings;
            MusicPlayer.Enabled = MusicEnabled;
            MusicPlayer.Shuffle = MusicShuffle;
            SystemMedia.Source = MusicSource;
            MusicPlayer.Excluded.Clear();
            MusicPlayer.Excluded.UnionWith(ExcludedMusic ?? Array.Empty<string>());
        }

        /// <summary>The screen settings as <see cref="ScreenStart"/> reads them (#1268).</summary>
        public ScreenStart.Choice ScreenChoice => new ScreenStart.Choice(WindowMode, ResolutionWidth, ResolutionHeight,
            RefreshNumerator, RefreshDenominator, MonitorName, MonitorIndex);

        /// <summary>Puts the camera and reduced-motion choices in force.</summary>
        public void ApplyCamera()
        {
            CameraPreferences.PanSpeed = CameraPanSpeed;
            CameraPreferences.TurnSpeed = CameraTurnSpeed;
            CameraPreferences.ZoomSpeed = CameraZoomSpeed;
            CameraPreferences.EdgeScroll = EdgeScrolling;
            CameraPreferences.InvertTurn = InvertTurn;
            CameraPreferences.InvertTilt = InvertTilt;
            CameraPreferences.InvertZoom = InvertZoom;
            MotionComfort.Reduced = ReducedMotion;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyAtStart()
        {
            // Installed packages bring their own translations (#821): load the language again when they change.
            PackageLanguages.Changed += () => s_Current?.ReloadLanguage();
            UserSettings settings = Current;
            settings.Apply();
            // The window opens in the mode Unity remembers, so put the game's own in force (#1220), unless the
            // launch sets the screen or is batch mode or scripted (#908).
            if (!Application.isEditor)
            {
                WindowScreen.ApplyAtStart(settings);
            }

            StartMusic(SceneUtility.GetScenePathByBuildIndex(0), SceneManager.GetActiveScene().name);
        }

        /// <summary>The asset editor's scene (<c>AssetEditorApp.SceneName</c>).</summary>
        public const string AssetEditorScene = "AssetEditor";

        /// <summary>
        /// Makes the music player, except for the asset editor (#1935): its own build has that scene
        /// first, and in the Unity editor it may be the open one.
        /// </summary>
        public static void StartMusic(string firstScenePath, string openScene)
        {
            if (System.IO.Path.GetFileNameWithoutExtension(firstScenePath) == AssetEditorScene || openScene == AssetEditorScene) return;
            _ = MusicPlayer.Instance;
        }
    }
}
