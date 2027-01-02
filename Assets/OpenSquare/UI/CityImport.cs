using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Imports the existing city at the start of a new game on a real place
    /// (issue #151, <see cref="GameSetup.ImportExistingCity"/>): the streets
    /// (<see cref="ImportStreetsCommand"/>), then the buildings
    /// (<see cref="ImportOsmBuildingsCommand"/>), then the census population
    /// moving into their homes (<see cref="SettleCensusCommand"/>), then the
    /// real public transport lines (<see cref="ImportTransitLinesCommand"/>,
    /// issue #186) from the map's GTFS feeds or OpenStreetMap routes. The real
    /// landmarks are queued before it by <see cref="GameFlow"/>, so they are
    /// applied first and buildings standing on them are left out.
    ///
    /// A big city is tens of thousands of street pieces and hundreds of
    /// thousands of buildings, so nothing is done in one go: the map's files
    /// are read off the main thread, then the work is fed to the simulation in
    /// batches, one when the command queue is empty, so each tick applies at
    /// most one. A batch of streets is sized to take about
    /// <see cref="Core.Roads.ImportBatches.Budget"/> to apply (issue #1100),
    /// and every batch but the last says more are coming, so the lanes, the
    /// map's layers and the presenters wait and are worked out once at the end
    /// (<see cref="Simulation.Roads.RoadImport"/>); buildings grow while frames
    /// stay quick and shrink when they do not. A panel at the top
    /// shows the stage and the progress; while the game is paused it waits.
    /// Each batch is an ordinary command, kept in the command log with its
    /// tick, so a replay applies the same ones. Saving during the import
    /// is held back (the autosave waits, a manual save says what is missing,
    /// #1023): the save records the stage (<see cref="Core.Saving.SaveHeader.ImportStage"/>)
    /// and loading it says so and offers to finish it (CityImport.Resume.cs, #1089).
    /// </summary>
    public sealed partial class CityImport : MonoBehaviour
    {
        /// <summary>Street pieces per batch: first, least and most (issue #1100: sized by <see cref="Core.Roads.ImportBatches"/>).</summary>
        public const int FirstStreetBatch = Core.Roads.ImportBatches.First, MinStreetBatch = Core.Roads.ImportBatches.Least, MaxStreetBatch = Core.Roads.ImportBatches.Most;

        /// <summary>Buildings per batch: first, least and most.</summary>
        public const int FirstBuildingBatch = 2000, MinBuildingBatch = 200, MaxBuildingBatch = 50_000;

        /// <summary>A frame slower than this halves the next batch; one quicker than <see cref="FastFrame"/> grows it by half.</summary>
        public const float SlowFrame = 0.1f, FastFrame = 0.04f;

        /// <summary>How long the panel stays up after the import is done, seconds.</summary>
        const float DoneShownFor = 6f;

        static CityImport s_Running;

        /// <summary>The import going on, or null.</summary>
        public static CityImport Running => s_Running;

        /// <summary>
        /// What the last import did (issue #1098), kept after it ends: its counts, its problems and, while
        /// <see cref="KeepForAudit"/>, every piece it refused and the pieces it was given. Null before any.
        /// </summary>
        public static CityImportRecord Last { get; private set; }

        /// <summary>Whether <see cref="Last"/> keeps each refused piece and the OSM pieces: the network audit sets it.</summary>
        public static bool KeepForAudit
        {
            get => ImportStreetsCommand.KeepRefusals;
            set => ImportStreetsCommand.KeepRefusals = value;
        }

        /// <summary>Whether an import is still working (not yet done): saving now would keep a half-imported city (#1023).</summary>
        public static bool Active => s_Running != null && s_Running.m_Phase != Phase.Done;

        /// <summary>The stage a loaded save was interrupted at (<see cref="Core.Saving.SaveHeader.ImportStage"/>), carried into the saves made from it; 0 when none.</summary>
        public static byte Interrupted { get; set; }

        /// <summary>
        /// What a save made now records: the running import's stage (1 streets, 2 buildings, 3 population,
        /// 4 public transport lines), else the stage the loaded save was interrupted at, else 0.
        /// </summary>
        public static byte SavedStage => Active ? StageOf(s_Running.m_Phase) : Interrupted;

        /// <summary>The landmarks a loaded save's import has still to look at (<see cref="Core.Saving.SaveHeader.ImportLandmarks"/>, #1688), carried as <see cref="Interrupted"/> is.</summary>
        public static int[] InterruptedLandmarks { get; set; } = Array.Empty<int>();

        /// <summary>What a save made now records of them: the running import's, else the loaded save's.</summary>
        public static int[] SavedLandmarks => (Active ? s_Running.LandmarksToSave() : InterruptedLandmarks) ?? Array.Empty<int>();

        /// <summary>Which looks over them the loaded save's import had done (<see cref="Core.Saving.SaveHeader.ImportLooks"/>), carried with them.</summary>
        public static LandmarkLooks InterruptedLooks { get; set; }

        /// <summary>What a save made now records of those.</summary>
        public static LandmarkLooks SavedLooks => Active ? s_Running.m_Looks | (s_Running.LinesToLookAt ? LandmarkLooks.LinesOpened : LandmarkLooks.None) : InterruptedLooks;

        static byte StageOf(Phase phase) => phase switch
        {
            Phase.Reading => 1,
            Phase.Streets => 1,
            Phase.Buildings => 2,
            Phase.Population => 3,
            Phase.Lines => 4,
            _ => 0,
        };

        /// <summary>What is missing from a city saved with the import at this stage (already translated); null for none.</summary>
        public static string MissingText(byte stage) => stage switch
        {
            1 => Translations.T("The import of the existing city stopped while building the streets: most of its streets, buildings and people are missing."),
            2 => Translations.T("The import of the existing city stopped while standing the buildings: some buildings, its people and its public transport lines are missing."),
            3 => Translations.T("The import of the existing city stopped before its people moved in: nobody lives in its buildings, and its public transport lines are missing."),
            4 => Translations.T("The import of the existing city stopped while opening its public transport lines: some lines are missing."),
            _ => null,
        };

        public CityImportProgress Progress { get; } = new CityImportProgress();

        enum Phase
        {
            Reading,
            Streets,
            Buildings,
            Population,
            Lines,
            Done,
        }

        Phase m_Phase = Phase.Reading;
        Task<OsmStreetNetwork> m_ReadStreets;
        Task<List<OsmBuilding>> m_ReadBuildings;
        Task<List<RealLine>> m_ReadLines;
        List<RealLine> m_Lines = new List<RealLine>();

        /// <summary>Real lines per batch: each places stops and depots and finds paths, so a few at a time.</summary>
        public const int LineBatch = 10;
        IReadOnlyList<OsmStreetPiece> m_Pieces = Array.Empty<OsmStreetPiece>();
        List<OsmBuilding> m_Buildings = new List<OsmBuilding>();
        int m_Next;
        int m_StreetBatch = FirstStreetBatch, m_BuildingBatch = FirstBuildingBatch;
        bool m_SawCity;
        float m_DoneAt;
        readonly List<string> m_Problems = new List<string>();

        // The landmarks the new game placed before the import, less those the player was told of: null until the first street
        // is sent. Which looks over them the simulation has applied, whether the one before the first street was asked for,
        // and whether those on a mapped line's way were (#1688).
        int[] m_Landmarks;
        LandmarkLooks m_Looks;
        bool m_LookedAhead, m_LinesLookedOver;

        // The batch the simulation has not applied yet, and its size.
        object m_InFlight;
        int m_InFlightUnits;

        // Totals for the closing notification.
        int m_StreetsBuilt, m_StreetsRefused, m_Segments, m_BuildingsPlaced, m_Households, m_People, m_LinesOpened, m_LinesRefused, m_SystemLinks;

        // The real lines that could not run, and why (#1327).
        readonly List<LeftOutLine> m_LinesLeftOut = new List<LeftOutLine>();

        // The ways changed for the landmarks' decks (#925): left out, cut at a deck, joined to a deck's end; each counted once.
        readonly Core.Assets.DeckImportTally m_Decks = new Core.Assets.DeckImportTally();

        VisualElement m_Root;
        ProgressBar m_Bar;

        /// <summary>
        /// Starts importing the open map's existing city; called by
        /// <see cref="GameFlow.StartGame"/> once the map is open, before the city
        /// scene loads. False (and nothing done) when the map is not a real place
        /// in a folder.
        /// </summary>
        public static bool Begin()
        {
            Stop();
            if (!MapSession.HasMap || !MapSession.Current.Definition.IsGeographic || string.IsNullOrEmpty(MapSession.Folder)) return false;
            Last = new CityImportRecord { StartedAt = Time.realtimeSinceStartup };
            var host = new GameObject("City import");
            DontDestroyOnLoad(host);
            s_Running = host.AddComponent<CityImport>();
            s_Running.StartReading(MapSession.Folder, MapSession.Current.Definition, GameSetup.Current.TrafficSides.Road);
            return true;
        }

        /// <summary>
        /// A map opened from the command line (-osmap, -osrealmap) skips <c>GameFlow.StartGame</c>:
        /// -osimportcity imports its existing city there too (issue #1098), after its landmarks, as a new game does.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookCommandLine()
        {
            Presentation.Terrain.MapBootstrap.CommandLineMapOpened -= BeginFromCommandLine;
            Presentation.Terrain.MapBootstrap.CommandLineMapOpened += BeginFromCommandLine;
        }

        static void BeginFromCommandLine()
        {
            if (!Presentation.Debugging.DevCommandLine.Has("-osimportcity")) return;
            if (Begin()) Debug.Log($"OpenSquare: -osimportcity: importing the existing city of '{MapSession.Name}'");
            else Debug.LogWarning("OpenSquare: -osimportcity: the map is not a real place in a folder, so there is no city to import");
        }

        /// <summary>Stops an import going on (leaving the city, starting another game).</summary>
        public static void Stop()
        {
            if (s_Running != null) Destroy(s_Running.gameObject);
            s_Running = null;
            Interrupted = 0;
            InterruptedLandmarks = Array.Empty<int>();
            InterruptedLooks = LandmarkLooks.None;
        }

        void StartReading(string folder, MapDefinition map, TrafficSide side)
        {
            // Plain files and pure code: off the main thread, so the city opens while they are read.
            m_ReadStreets = Task.Run(() => ImportStreetsCommand.LoadForMap(folder, map, side));
            m_ReadBuildings = Task.Run(() => OsmBuildings.Load(folder));
            m_ReadLines = Task.Run(() => ImportTransitLinesCommand.LoadForMap(folder, map));
        }

        void OnDestroy()
        {
            if (s_Running == this) s_Running = null;
        }

        void Update()
        {
            // The city scene loads the frame after the game starts; leaving it for the menu ends the import.
            if (!GameFlow.InMenu) m_SawCity = true;
            else if (m_SawCity || !MapSession.HasMap)
            {
                Destroy(gameObject);
                return;
            }

            if (m_Phase == Phase.Reading && m_ReadStreets.IsCompleted && m_ReadBuildings.IsCompleted && m_ReadLines.IsCompleted) FinishReading();
            if (!m_SawCity) return; // nothing goes to the simulation before the city is there

            if (m_Root == null) BuildPanel();
            if (GameSpeed.Paused && !GameSpeed.Shared && m_Phase != Phase.Done)
            {
                RefreshPanel(); // its batches wait for time to run, though a player's orders apply while paused (#1720)
                return;
            }

            switch (m_Phase)
            {
                case Phase.Streets:
                    if (Applied()) NextStreets();
                    break;
                case Phase.Buildings:
                    if (Applied()) NextBuildings();
                    break;
                case Phase.Population:
                    if (Applied()) Settle();
                    break;
                case Phase.Lines:
                    if (Applied() && StreetsCarryTraffic()) NextLines();
                    break;
                case Phase.Done:
                    if (Time.unscaledTime - m_DoneAt > DoneShownFor) Destroy(gameObject);
                    break;
            }

            RefreshPanel();
        }

        void FinishReading()
        {
            OsmStreetNetwork streets = Read(m_ReadStreets, out string streetsError);
            m_Buildings = Read(m_ReadBuildings, out string buildingsError) ?? new List<OsmBuilding>();
            m_Pieces = streets?.Pieces ?? (IReadOnlyList<OsmStreetPiece>)Array.Empty<OsmStreetPiece>();
            // TRANSLATORS: A text in the city import. {0} is the streets error
            if (streetsError != null) m_Problems.Add(Translations.T("Could not read the map's streets: {0}", streetsError));
            else if (streets == null && m_ResumeStage <= 1) m_Problems.Add(Translations.T("This map has no streets: it was made before they were downloaded. Build the place again to import them."));
            if (Last != null && streets != null)
            {
                Last.Pieces = m_Pieces.Count;
                Last.Ways = streets.Ways;
                Last.SkippedWays = streets.SkippedWays;
                Last.MergedJunctions = streets.MergedJunctions;
                if (KeepForAudit) Last.OsmPieces = m_Pieces;
            }

            // TRANSLATORS: A text in the city import. {0} is the buildings error
            if (buildingsError != null) m_Problems.Add(Translations.T("Could not read the map's buildings: {0}", buildingsError));
            else if (m_Buildings.Count == 0 && m_ResumeStage <= 2) m_Problems.Add(Translations.T("This map has no buildings: it was made before they were downloaded. Build the place again to import them."));

            ApplyResumePlan(); // finishing an interrupted import (#1089): only what is left (CityImport.Resume.cs)
            Progress.Plan(CityImportProgress.Stage.Streets, m_Pieces.Count, CityImportProgress.StreetPieceWeight);
            Progress.Plan(CityImportProgress.Stage.Buildings, m_Buildings.Count, CityImportProgress.BuildingWeight);
            Progress.Plan(CityImportProgress.Stage.Population, 1, CityImportProgress.PopulationWeight(m_Buildings.Count));
            m_Lines = Read(m_ReadLines, out string linesError) ?? new List<RealLine>();
            // TRANSLATORS: A text in the city import. {0} is the lines error
            if (linesError != null) m_Problems.Add(Translations.T("Could not read the map's public transport lines: {0}", linesError));
            m_ReadStreets = null;
            m_ReadBuildings = null;
            m_ReadLines = null;
            m_Next = 0;
            m_Phase = Phase.Streets;
        }

        static T Read<T>(Task<T> task, out string error) where T : class
        {
            error = null;
            if (task.Exception == null) return task.Result;
            error = task.Exception.GetBaseException().Message;
            Debug.LogWarning($"OpenSquare: the existing city could not be read from the map: {error}");
            return null;
        }

        /// <summary>
        /// True when nothing of ours is waiting for the simulation, and nothing
        /// else either (the landmarks, a player's command): the next batch can go.
        /// Counts the batch just applied and fits the next one's size to how long
        /// the frame that applied it took.
        /// </summary>
        bool Applied()
        {
            if (CommandQueue.PendingCount > 0) return false;
            if (m_InFlight == null) return true;

            float frame = Time.unscaledDeltaTime;
            switch (m_InFlight)
            {
                case ImportStreetsCommand streets:
                    m_StreetsBuilt += streets.Built;
                    m_StreetsRefused += streets.Refused;
                    m_SystemLinks += streets.SystemLinks;
                    m_Segments += streets.Segments;
                    m_Decks.Add(streets.CarriedWays, streets.CutWays, streets.JoinedWays);
                    if (KeepForAudit && Last != null) Last.Refusals.AddRange(streets.Refusals);
                    if (KeepForAudit && Last != null) Last.OverLimit.AddRange(streets.OverLimit);   // #1245
                    if (KeepForAudit && Last != null) Last.Gaps.AddRange(streets.Gaps);             // #1245
                    Progress.Advance(CityImportProgress.Stage.Streets, m_InFlightUnits);
                    // Sized by the time the batch itself took (#1100); the frame's when it was not measured here.
                    // Its budget grows with the rest of the frame (drawing, the simulation), so the import keeps its share of the time.
                    m_StreetBatch = Core.Roads.ImportBatches.Next(m_StreetBatch, streets.ApplySeconds > 0 ? streets.ApplySeconds : frame,
                        Core.Roads.ImportBatches.BudgetFor(frame, streets.ApplySeconds));
                    if (Last != null) Last.StreetSeconds += streets.ApplySeconds;
                    break;
                case ImportOsmBuildingsCommand buildings:
                    m_BuildingsPlaced += buildings.Placed;
                    Progress.Advance(CityImportProgress.Stage.Buildings, m_InFlightUnits);
                    m_BuildingBatch = Fit(m_BuildingBatch, frame, MinBuildingBatch, MaxBuildingBatch);
                    break;
                case ImportTransitLinesCommand lines:
                    m_LinesOpened += lines.Opened;
                    m_LinesRefused += lines.Refused;
                    m_LinesLeftOut.AddRange(lines.LeftOut);   // named in the closing notice (#1327)
                    break;
                case LeaveOutClashingLandmarksCommand look:
                    // What was dug by then is looked at, the lines an interrupted import had opened with it.
                    m_Looks = look.ToCome != null ? m_Looks | LandmarkLooks.BeforeStreets : (m_Looks | LandmarkLooks.AfterStreets) & ~LandmarkLooks.LinesOpened;
                    if (m_Landmarks != null && look.KeptIds.Count > 0) m_Landmarks = Array.FindAll(m_Landmarks, id => !look.KeptIds.Contains(id)); // told once
                    break;
                case SettleCensusCommand census:
                    m_Households += census.HouseholdsSettled;
                    m_People += census.PeopleSettled;
                    Progress.Finish(CityImportProgress.Stage.Population);
                    break;
            }

            m_InFlight = null;
            m_InFlightUnits = 0;
            return true;
        }

        static int Fit(int batch, float frameSeconds, int min, int max)
        {
            if (frameSeconds > SlowFrame) batch /= 2;
            else if (frameSeconds < FastFrame) batch += batch / 2;
            return Mathf.Clamp(batch, min, max);
        }

        void Send(ISimCommand command, int units)
        {
            m_InFlight = command;
            m_InFlightUnits = units;
            CommandQueue.EnqueueFromRules(command); // the existing city: rules, never refused (state roads included)
        }

        /// <summary>The landmarks standing before anything is imported: those a mapped tunnel may prove to be under (#1688).</summary>
        void NoteLandmarks()
        {
            if (m_Landmarks == null) m_Landmarks = LandmarksNow();
        }

        /// <summary>Those noted; while the map's files are still being read, those that stand now, so that a save made then knows them.</summary>
        int[] LandmarksNow()
        {
            if (m_Landmarks != null || m_ResumeStage != 0) return m_Landmarks;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated ? LeaveOutClashingLandmarksCommand.Standing(world.EntityManager) : null;
        }

        /// <summary>
        /// Whether the import has opened lines whose tunnels nothing has looked at yet: finished from a save made now, it opens no
        /// more of them (<see cref="ImportResume"/>), so the save has to say so. The last batch counts once it is applied.
        /// </summary>
        bool LinesToLookAt => m_Phase == Phase.Lines && m_LinesOpened + ((m_InFlight as ImportTransitLinesCommand)?.Opened ?? 0) > 0;

        /// <summary>The landmarks a save made now lists: with lines to look at, only those something is in the way of already, less those the player was just told of.</summary>
        int[] LandmarksToSave()
        {
            int[] ids = LandmarksNow();
            if (!LinesToLookAt || ids == null || ids.Length == 0) return ids;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return ids;
            if (m_InFlight is LeaveOutClashingLandmarksCommand look && look.KeptIds.Count > 0) ids = Array.FindAll(ids, id => !look.KeptIds.Contains(id));
            return LeaveOutClashingLandmarksCommand.Clashing(world.EntityManager, ids);
        }

        /// <summary>
        /// Before the first street, has the landmarks with decks left out that a mapped tunnel is going to run into (#1688),
        /// so that the streets they carry come in as the map's own bridges; false when there is none to ask about.
        /// </summary>
        bool LookAhead()
        {
            if (m_LookedAhead || !ImportResume.LooksBeforeStreets(m_ResumeStage, m_Looks)) return false;
            m_LookedAhead = true;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (m_Landmarks == null || m_Landmarks.Length == 0 || world == null || !world.IsCreated) return false;
            LeaveOutClashingLandmarksCommand look = LeaveOutClashingLandmarksCommand.Ahead(world.EntityManager, m_Landmarks, m_Pieces);
            if (look == null) return false;
            Send(look, 0);
            return true;
        }

        /// <summary>Has the landmarks left out that stand on what the import just built below ground (#1688); false when there is none to ask about.</summary>
        bool LookOverLandmarks()
        {
            if (m_Landmarks == null || m_Landmarks.Length == 0) return false;
            Send(new LeaveOutClashingLandmarksCommand(m_Landmarks), 0);
            return true;
        }

        void NextStreets()
        {
            NoteLandmarks();
            if (LookAhead()) return;
            m_Looks |= LandmarkLooks.BeforeStreets; // applied, or there was none to ask about
            int count = OsmStreetNetwork.NextBatch(m_Pieces, m_Next, m_StreetBatch);
            if (count == 0)
            {
                Progress.Finish(CityImportProgress.Stage.Streets);
                m_Next = 0;
                m_Phase = Phase.Buildings;
                if (ImportResume.LooksAfterStreets(m_ResumeStage, m_Looks, m_StreetsBuilt) && LookOverLandmarks()) return; // before the buildings, which then have its place
                m_Looks |= LandmarkLooks.AfterStreets;
                NextBuildings();
                return;
            }

            var batch = new List<OsmStreetPiece>(count);
            for (int i = 0; i < count; i++) batch.Add(m_Pieces[m_Next + i]);
            m_Next += count;
            // Every batch but the last holds back what follows road edits until the streets are all in (#1100).
            Send(new ImportStreetsCommand(batch, moreToCome: m_Next < m_Pieces.Count), count);
        }

        void NextBuildings()
        {
            int count = Math.Min(m_BuildingBatch, m_Buildings.Count - m_Next);
            if (count <= 0)
            {
                Progress.Finish(CityImportProgress.Stage.Buildings);
                m_Buildings = new List<OsmBuilding>(); // let it go: it can be big
                m_Phase = Phase.Population;
                return;
            }

            List<OsmBuilding> batch = m_Buildings.GetRange(m_Next, count);
            m_Next += count;
            Send(new ImportOsmBuildingsCommand(batch), count);
        }

        void Settle()
        {
            if (Progress.Done(CityImportProgress.Stage.Population) > 0 || SkipsPopulation())
            {
                // Done, or no homes to move into.
                Progress.Finish(CityImportProgress.Stage.Population);
                Finish();
                return;
            }

            CensusProfile census = SettleCensusCommand.ForOpenMap();
            if (census == null)
            {
                Progress.Finish(CityImportProgress.Stage.Population);
                Finish();
                return;
            }

            Send(new SettleCensusCommand(census), 1);
        }

        /// <summary>Longest the lines wait for the traffic to take up the streets just built, seconds.</summary>
        const float MostTrafficWait = 120f;

        float m_TrafficWait;

        /// <summary>
        /// Whether the traffic runs on the streets as they now are, so a line's way can be checked (#1272): the first lines,
        /// sent before it did, opened unchecked from whatever depot was nearest and were suspended later. Given up on
        /// after <see cref="MostTrafficWait"/> of running time.
        /// </summary>
        bool StreetsCarryTraffic()
        {
            if (m_TrafficWait >= MostTrafficWait) return true;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            Simulation.Traffic.TrafficSystem traffic = world != null && world.IsCreated ? world.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>() : null;
            if (traffic == null || traffic.FollowsRoads) return true;
            if (!GameSpeed.Paused) m_TrafficWait += Time.unscaledDeltaTime;
            return false;
        }

        void NextLines()
        {
            int count = Math.Min(LineBatch, m_Lines.Count - m_Next);
            if (count <= 0)
            {
                m_Lines = new List<RealLine>();
                bool looked = m_LinesLookedOver;
                m_LinesLookedOver = true;
                if (!looked && m_LinesOpened > 0 && LookOverLandmarks()) return;
                Finish();
                return;
            }

            List<RealLine> batch = m_Lines.GetRange(m_Next, count);
            m_Next += count;
            Send(new ImportTransitLinesCommand(batch), count);
        }

        void Finish()
        {
            if (m_Phase == Phase.Population && m_Lines.Count > 0)
            {
                // The population is in; the real lines go last, on the streets and tracks now built.
                m_Phase = Phase.Lines;
                m_Next = 0;
                return;
            }

            m_Phase = Phase.Done;
            m_DoneAt = Time.unscaledTime;
            long now = AssetCalendar.Now() ?? GameSetup.Current.StartCalendarMs;
            // TRANSLATORS: A text in the city import. {0} is the streets built; {1} is the segments; {2} is the streets refused; {3} is the buildings placed; {4} is the households; {5} is the people
            string body = Translations.T("{0} streets built ({1} road segments), {2} refused; {3} buildings; {4} households, {5} people.",
                m_StreetsBuilt, m_Segments, m_StreetsRefused, m_BuildingsPlaced, m_Households, m_People);
            if (m_SystemLinks > 0)
            {
                // TRANSLATORS: A text in the city import. {0} is the system links
                // Links between rail systems the track tool would refuse (#433), kept as the map has them.
                body += " " + Translations.T("{0} links between rail systems kept as mapped.", m_SystemLinks);
            }

            if (m_Decks.Any)
            {
                // Where the landmarks stood first, their decks are those streets (#925).
                body += " " + DecksLine();
            }

            if (m_LinesOpened + m_LinesRefused > 0)
            {
                // TRANSLATORS: A text in the city import. {0} is the lines opened; {1} is the lines refused
                body += " " + Translations.T("{0} public transport lines opened, {1} could not run.", m_LinesOpened, m_LinesRefused);
                if (m_LinesLeftOut.Count > 0) body += " " + RealLines.Describe(m_LinesLeftOut);
            }

            if (m_Problems.Count > 0) body += " " + string.Join(" ", m_Problems);
            if (Last != null)
            {
                Last.Done = true;
                Last.FinishedAt = Time.realtimeSinceStartup;
                Last.StreetsBuilt = m_StreetsBuilt;
                Last.StreetsRefused = m_StreetsRefused;
                Last.Segments = m_Segments;
                Last.SystemLinks = m_SystemLinks;
                Last.Buildings = m_BuildingsPlaced;
                Last.LinesOpened = m_LinesOpened;
                Last.LinesRefused = m_LinesRefused;
                Last.LinesLeftOut.AddRange(m_LinesLeftOut);
                Last.DecksDropped = m_Decks.Dropped;
                Last.DecksCut = m_Decks.Cut;
                Last.DecksJoined = m_Decks.Joined;
                Last.Problems.AddRange(m_Problems);
            }

            NotificationFeed.Post(now, NotificationArea.Planning, Importance.Notable, Translations.T("The existing city is imported"), body, source: "import");
            Debug.Log($"OpenSquare: city import done: {m_StreetsBuilt} streets ({m_Segments} segments, {m_StreetsRefused} refused, {m_SystemLinks} rail system links, " +
                      $"{m_Decks.Dropped} ways left out for landmark decks, {m_Decks.Cut} cut at a deck, {m_Decks.Joined} joined to a deck's end), " +
                      $"{m_BuildingsPlaced} buildings, {m_Households} households, {m_People} people");
        }

        /// <summary>The ways the landmarks' decks took the place of, so far (#925).</summary>
        string DecksLine() =>
            // TRANSLATORS: A text in the city import. {0} is the dropped; {1} is the cut; {2} is the joined
            Translations.T("Landmarks' decks: {0} ways left out (the deck is the street), {1} cut where a deck takes over, {2} joined to a deck's end.",
                m_Decks.Dropped, m_Decks.Cut, m_Decks.Joined);

        // ---------- Panel ----------

        // A thin bar under the status bar (#473); what it is doing is its tooltip.
        void BuildPanel()
        {
            m_Root = Ui.CreateDocument(gameObject, sortingOrder: 5);
            Tooltips.Enable(m_Root);
            var panel = Ui.Box("os-import-bar");
            m_Bar = new ProgressBar { lowValue = 0f, highValue = 1f };
            m_Bar.AddToClassList("os-build-progress");
            panel.Add(m_Bar);
            m_Root.Add(panel);
        }

        void RefreshPanel()
        {
            if (m_Root == null) return;
            float fraction = m_Phase == Phase.Done ? 1f : Progress.Fraction;
            m_Bar.value = fraction;
            string line = m_Phase switch
            {
                Phase.Reading => Translations.T("Reading the streets and buildings…"),
                // TRANSLATORS: A text in the city import. {0} is the done; {1} is the total
                Phase.Streets => Translations.T("Building the streets: {0} of {1}",
                    Progress.Done(CityImportProgress.Stage.Streets), Progress.Total(CityImportProgress.Stage.Streets)),
                // TRANSLATORS: A text in the city import. {0} is the done; {1} is the total
                Phase.Buildings => Translations.T("Standing the buildings: {0} of {1}",
                    Progress.Done(CityImportProgress.Stage.Buildings), Progress.Total(CityImportProgress.Stage.Buildings)),
                Phase.Population => Translations.T("Moving the census population into their homes…"),
                // TRANSLATORS: A text in the city import. {0} is the next; {1} is the count
                Phase.Lines => Translations.T("Opening the public transport lines: {0} of {1}", m_Next, m_Lines.Count),
                // TRANSLATORS: A text in the city import. {0} is the streets built; {1} is the buildings placed; {2} is the people
                _ => Translations.T("Done: {0} streets, {1} buildings, {2} people.", m_StreetsBuilt, m_BuildingsPlaced, m_People),
            };
            if (m_Phase == Phase.Streets && m_Decks.Any) line += "\n" + DecksLine();
            if (m_Phase != Phase.Done && GameSpeed.Paused) line += " " + Translations.T("Paused: the import goes on when time runs.");
            m_Bar.tooltip = Translations.T("Importing the existing city") + $" ({fraction * 100f:0}%)\n" + line;
        }
    }

    /// <summary>What a city import did (issue #1098, <see cref="CityImport.Last"/>): developer numbers for the network audit.</summary>
    public sealed class CityImportRecord
    {
        /// <summary>When it began and ended, seconds since the player started (realtimeSinceStartup).</summary>
        public float StartedAt, FinishedAt;

        public bool Done;

        /// <summary>The OSM pieces it was given, the ways read and left out, and the junctions merged.</summary>
        public int Pieces, Ways, SkippedWays, MergedJunctions;

        public int StreetsBuilt, StreetsRefused, Segments, SystemLinks, Buildings, LinesOpened, LinesRefused;

        /// <summary>The real lines that run on the map and could not be opened, and why (#1327).</summary>
        public readonly List<LeftOutLine> LinesLeftOut = new List<LeftOutLine>();

        /// <summary>Seconds the street batches took to apply on this machine (issue #1100).</summary>
        public double StreetSeconds;
        public int DecksDropped, DecksCut, DecksJoined;

        /// <summary>What it could not read ("This map has no buildings...").</summary>
        public readonly List<string> Problems = new List<string>();

        /// <summary>Each piece it refused, while <see cref="CityImport.KeepForAudit"/>.</summary>
        public readonly List<StreetRefusal> Refusals = new List<StreetRefusal>();

        /// <summary>Each piece it built as mapped over its grade or curve limit (#1245), the limit in <see cref="StreetRefusal.First"/>, while <see cref="CityImport.KeepForAudit"/>.</summary>
        public readonly List<StreetRefusal> OverLimit = new List<StreetRefusal>();

        /// <summary>Each node a refused piece left with car arms on one side only (#1245), at the piece's <see cref="StreetRefusal.AX"/> end, while <see cref="CityImport.KeepForAudit"/>.</summary>
        public readonly List<StreetRefusal> Gaps = new List<StreetRefusal>();

        /// <summary>The pieces it was given, while <see cref="CityImport.KeepForAudit"/> (where OSM's ways end and meet); null otherwise.</summary>
        public IReadOnlyList<OsmStreetPiece> OsmPieces;
    }
}
