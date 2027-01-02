using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The new-game screen: where (a real place drawn on a map, a generated
    /// map, or a map already on disk) on the left, how (mode, pace, cheats,
    /// traffic sides, disasters, rules) on the right, and Start.
    /// </summary>
    public sealed partial class NewGamePage
    {
        public enum Source
        {
            RealPlace,
            Generated,
            Existing,
        }

        readonly UserSettings m_Settings = UserSettings.Current;
        readonly GameSetup m_Setup;
        readonly Func<VisualElement> m_ModalHost;
        readonly bool m_Editor;

        /// <summary>The tab the screen opens on (issue #641): a generated map starts at once, a real place downloads for minutes the first time.</summary>
        public const Source DefaultSource = Source.Generated;

        /// <summary>Each side of the generated map offered at first, in metres: small, so it opens quickly.</summary>
        public const float DefaultGeneratedSide = 8_000f;

        Source m_Source = DefaultSource;
        TabView m_SourceTabs;
        Label m_Error;
        Button m_Start;

        // Real place.
        PlacePicker m_Picker;
        TextField m_PlaceName;
        Label m_PlaceSummary;
        bool m_IncludeWater = true, m_IncludeLandUse = true;
        float m_RealCellSize = Core.Terrain.Import.GridSpacing.Default;

        // The map's name (issue #1222): the place's name, numbered when a map of another place has it, until the player types one.
        string m_PlaceBaseName;
        bool m_NameTyped;
        Core.Terrain.Import.MapReuseCheck m_NameCheck;
        Label m_NameNote;
        Button m_NameOffer;
        IVisualElementScheduledItem m_NameUpdate;

        // The country of the place searched for, and its box (south, north, west, east): known while the area stays in it (issue #1795).
        string m_FoundCountry;
        double[] m_FoundBounds;

        // Generated.
        float m_GenWidth = DefaultGeneratedSide, m_GenLength = DefaultGeneratedSide;
        string m_GenClimate = Core.Sky.ClimateCatalog.DefaultTypeId;
        string m_GenHazards = Core.Disasters.PlaceHazards.UsualId;
        Image m_Preview;
        IVisualElementScheduledItem m_PreviewUpdate;
        Texture2D m_PreviewTexture;

        // The ground of a generated map (issue #892): water level, layout, hills and mountains; the seed is the setup's.
        ProceduralSettings m_GenGround = ProceduralSettings.PageDefault(0);

        // What the screen reads from the installed packages, kept between visits until the package folders change (issue #813).
        static readonly PackageListingCache s_Listings = new PackageListingCache();
        string m_PackagesStamp;

        // Existing.
        MapListing m_SelectedMap;

        float m_CellSize;

        public VisualElement Root { get; }

        /// <param name="modalHost">Where to put the progress dialog (the whole screen).</param>
        /// <param name="scenarioId">A scenario to start with selected ("package/id"), or null for sandbox.</param>
        /// <param name="editor">
        /// The start menu's Scenario editor: the same choices, but the city opens
        /// in the scenario editor (a new scenario on the map, or an installed
        /// scenario's rules, date and money without its locks and objectives).
        /// </param>
        /// <param name="tutorialId">A tutorial to start with chosen ("package/id"), or null for none.</param>
        public NewGamePage(Func<VisualElement> modalHost, Source startSource = DefaultSource, string scenarioId = null, bool editor = false, string tutorialId = null)
        {
            m_TutorialId = editor ? null : tutorialId;
            m_ModalHost = modalHost;
            m_Editor = editor;
            m_Setup = (m_Settings.LastSetup ?? GameSetup.ForNewGame()).Clone();
            m_GenGround = Core.Terrain.MapLayoutSpec.Clean(m_Settings.LastGround); // the layout of the last generated map (#892)
            m_SandboxPace = m_Setup.Pace;
            m_SandboxSpeed = m_Setup.ConstructionSpeed;
            m_Setup.Mode = string.IsNullOrEmpty(scenarioId) ? GameMode.Sandbox : GameMode.Scenario;
            m_Setup.ScenarioId = scenarioId ?? string.Empty;
            m_Setup.Cheats = Cheats.None; // off by default on every visit, whatever the last game had (issue #616)
            m_Setup.CityName = string.Empty; // each game has its own (#626): see ShownCityName
            ResetGoals(); // no modifiers and no end (#654, #658)
            m_PackagesStamp = PackagesStamp();
            // The size and climate of the last generated map (issue #1822).
            m_GenWidth = MapCode.CleanSide(m_Settings.LastGeneratedWidth, DefaultGeneratedSide);
            m_GenLength = MapCode.CleanSide(m_Settings.LastGeneratedLength, DefaultGeneratedSide);
            if (Core.Sky.ClimateCatalog.Type(m_Settings.LastGeneratedClimate) != null) m_GenClimate = m_Settings.LastGeneratedClimate;
            if (Core.Disasters.PlaceHazards.Type(m_Settings.LastGeneratedHazards) != null) m_GenHazards = m_Settings.LastGeneratedHazards;
            m_CellSize = MapCreation.CellSizes.Contains(m_Settings.LastCellSize) ? m_Settings.LastCellSize : 8f;
            if (Core.Terrain.Import.GridSpacing.IsRealPlaceChoice(m_Settings.LastCellSize)) m_RealCellSize = m_Settings.LastCellSize;
            m_Source = startSource;

            Root = Ui.Box("os-col", "os-grow");
            // TRANSLATORS: "Scenario editor": A label in the new game page (element os-h2). Short text: keep the translation short too | "New game": A label in the new game page (element os-h2). Short text: keep the translation short too
            Root.Add(Ui.Text(editor ? "Scenario editor" : "New game", "os-h2"));
            if (editor)
            {
                Root.Add(Ui.Text("Pick a map to make a new scenario on, or choose Scenario to start from an installed one's rules, date and money. The city opens in the editor, where terraforming and building are free. Saving writes a save game; the pause menu's Export scenario writes a package with the map and the city.", "os-note"));
            }

            var columns = Ui.Box("os-columns");
            Root.Add(columns);

            // Left: the map.
            // The map's source, as a TabView; ShowSource below builds the open tab's page.
            var left = new ScrollView(ScrollViewMode.Vertical);
            left.AddToClassList("os-column-main");
            left.AddToClassList("os-col");
            left.RegisterCallback<GeometryChangedEvent>(e => left.EnableInClassList("os-narrow-fields", e.newRect.width < 420f));
            columns.Add(left);

            // Right: the rules of the game.
            var right = new ScrollView(ScrollViewMode.Vertical);
            right.AddToClassList("os-column-side");
            right.AddToClassList("os-narrow-fields");
            BuildRules(right);
            columns.Add(right);

            m_Error = Ui.Raw(string.Empty, "os-error", "os-grow");
            // TRANSLATORS: A button label in the new game page (element os-primary). Short text: keep the translation short too
            m_Start = Ui.Button(editor ? "Open in the editor" : "Start", StartGame, "os-primary", "os-big");
            m_Start.name = "newgame.start"; // for scripted runs (-osuiscript)
            // A name that holds a map of another place (issue #1222): why Start is greyed, and the free name to use.
            m_NameNote = Ui.Raw(string.Empty, "os-error");
            m_NameNote.name = "newgame.name-taken";
            m_NameOffer = Ui.Plain(new Button(UseFreeName)); // its text is set with the name, so not re-translated by Ui.Retranslate
            m_NameOffer.name = "newgame.use-free-name";
            m_NameNote.SetShown(false);
            m_NameOffer.SetShown(false);
            // A generated map that makes a poor start (issue #1822).
            m_MapNote = Ui.Raw(string.Empty, "os-error");
            m_MapNote.name = "newgame.map-note";
            m_MapNote.SetShown(false);
            Root.Add(Ui.Box("os-footer").With(m_Error, m_NameNote, m_NameOffer, m_MapNote, m_Start));

            m_SourceTabs = Ui.TabView(new List<(Source, string)>
                {
                    (Source.RealPlace, "A real place"),
                    (Source.Generated, "A generated map"),
                    (Source.Existing, "An existing map"),
                },
                m_Source,
                (source, body) =>
                {
                    m_Source = source;
                    m_Error.text = string.Empty;
                    ShowNameCheck(); // only the real place's tab can meet a map of another place
                    m_ShowModifiers?.Invoke(); // the island is for a generated map (#654)
                    switch (source)
                    {
                        case Source.RealPlace:
                            BuildRealPlace(body);
                            break;
                        case Source.Generated:
                            BuildGenerated(body);
                            break;
                        default:
                            BuildExisting(body);
                            break;
                    }

                    m_ShowRules?.Invoke(); // the rules of the map's country (#1795)
                });
            left.Add(m_SourceTabs);
        }

        /// <summary>Opens the tab of a map source (a real place, a generated map, an existing map).</summary>
        public void ShowSource(Source source) => Ui.OpenTab(m_SourceTabs, source);

        // ---------- A real place ----------

        void BuildRealPlace(VisualElement body)
        {
            var searchField = new TextField();
            searchField.AddToClassList("os-grow");
            searchField.textEdition.placeholder = Translations.T("Search for a town, a region, an address…");
            var results = Ui.Box("os-search-results", "os-col");
            var searchRow = Ui.Box("os-row");
            void Search()
            {
                results.Clear();
                // TRANSLATORS: A label in the new game page (element os-note). Short text: keep the translation short too
                results.Add(Ui.Text("Searching…", "os-note"));
                PlaceSearch.Search(searchField.value, (found, error) =>
                {
                    results.Clear();
                    if (error != null)
                    {
                        results.Add(Ui.Raw(Translations.T(error), "os-error"));
                        return;
                    }

                    if (found.Count == 0)
                    {
                        // TRANSLATORS: A label in the new game page (element os-note). Short text: keep the translation short too
                        results.Add(Ui.Text("Nothing found.", "os-note"));
                    }

                    foreach (PlaceSearch.Result r in found)
                    {
                        PlaceSearch.Result place = r;
                        Button b = Ui.Button(string.Empty, () =>
                        {
                            results.Clear();
                            float width = m_Picker.AreaWidth, length = m_Picker.AreaLength;
                            if (place.Bounds != null)
                            {
                                // Fit the area to the place, within the sizes the game supports.
                                FitToBounds(place.Bounds, out width, out length);
                            }

                            m_Picker.SetArea(place.Latitude, place.Longitude, width, length, true);
                            // The place's name, numbered if another place has it (issue #1222): the search names it, so it replaces a typed one.
                            m_PlaceBaseName = place.Name.Split(',')[0].Trim();
                            m_NameTyped = false;
                            m_FoundCountry = place.Country;
                            m_FoundBounds = place.Bounds;
                            UpdatePlaceName();
                        }, "os-search-result");
                        b.text = place.Name; // the search server's words, plain as Ui.Button makes it (#1051)
                        results.Add(b);
                    }
                });
            }

            searchField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    Search();
                }
            }, TrickleDown.TrickleDown);
            searchRow.Add(searchField);
            // TRANSLATORS: A button label in the new game page, beside the search icon. Short text: keep the translation short too
            searchRow.Add(Ui.IconButton(IconKind.Search, "Search", Search));
            body.Add(searchRow);
            body.Add(results);

            m_Picker = new PlacePicker();
            m_Picker.AddToClassList("os-mt-s");
            body.Add(m_Picker);

            var options = Ui.Box("os-row");
            options.AddToClassList("os-mt-m");
            options.AddToClassList("os-wrap-items");
            m_PlaceName = new TextField { value = string.IsNullOrEmpty(m_PlaceName?.value) ? "Lisboa" : m_PlaceName.value };
            m_PlaceBaseName ??= m_PlaceName.value;
            // Typing a name keeps it, whatever box is drawn next (issue #1222); the screen's own suggestions set it without notice.
            m_PlaceName.RegisterValueChangedCallback(_ =>
            {
                m_NameTyped = true;
                QueueNameCheck();
            });
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            body.Add(Ui.Field("Name", m_PlaceName));
            float unit = DisplayUnits.DistanceEntryMetres(); // km or miles, as chosen (#776)
            var width = new FloatField { value = (float)Math.Round(m_Settings.LastWidth / unit, 2) };
            var length = new FloatField { value = (float)Math.Round(m_Settings.LastLength / unit, 2) };
            width.AddToClassList("os-input-narrow");
            length.AddToClassList("os-input-narrow");
            // TRANSLATORS: A text in the new game page (element os-dim). {0} is the distance symbol
            options.Add(Ui.Raw(Translations.T("Width ({0})", DisplayUnits.DistanceSymbol()), "os-dim"));
            options.Add(width);
            options.Add(Ui.Box("os-gap"));
            // TRANSLATORS: A text in the new game page (element os-dim). {0} is the distance symbol
            options.Add(Ui.Raw(Translations.T("Length ({0})", DisplayUnits.DistanceSymbol()), "os-dim"));
            options.Add(length);
            body.Add(options);

            var dataRow = Ui.Box("os-row");
            dataRow.AddToClassList("os-wrap-items");
            var water = Ui.Checkbox("Rivers, lakes and the sea from OpenStreetMap", value: m_IncludeWater);
            water.RegisterValueChangedCallback(e => { m_IncludeWater = e.newValue; QueueNameCheck(); });
            var landUse = Ui.Checkbox("Land-use plan seeded from OpenStreetMap", value: m_IncludeLandUse);
            landUse.RegisterValueChangedCallback(e => { m_IncludeLandUse = e.newValue; QueueNameCheck(); });
            // Import the existing city (issue #151): off by default, remembered with the rest of the setup.
            var city = Ui.Checkbox("Import the existing city: streets, buildings and people", value: m_Setup.ImportExistingCity);
            city.RegisterValueChangedCallback(e => m_Setup.ImportExistingCity = e.newValue);
            city.tooltip = Translations.T("Starts with the place's streets and buildings from OpenStreetMap and its census population in their homes, mainly for scenarios. Off, a real place brings land and water only. A big city takes a while to import once the game opens; a panel shows how far it has got.");
            dataRow.Add(water);
            dataRow.Add(landUse);
            dataRow.Add(city);
            body.Add(dataRow);

            m_PlaceSummary = Ui.Raw(string.Empty, "os-note");
            body.Add(RealGridChooser(() => Summarise()));
            // TRANSLATORS: A text in the new game page (element os-note). {0} is a height; {1} is a height
            body.Add(Ui.Raw(Translations.T("Grid spacing: a finer grid gives finer terraforming, road grading, zoning and shores, but the map takes four times the disk space and build time for each halving. Elevation data has a sample about every {0}, so {1} adds smoothness, not real detail.",
                DisplayUnits.Height(30), DisplayUnits.Height(4)), "os-note"));
            body.Add(m_PlaceSummary);

            void Summarise()
            {
                m_Settings.LastLatitude = m_Picker.AreaLatitude;
                m_Settings.LastLongitude = m_Picker.AreaLongitude;
                m_Settings.LastWidth = m_Picker.AreaWidth;
                m_Settings.LastLength = m_Picker.AreaLength;
                width.SetValueWithoutNotify((float)Math.Round(m_Picker.AreaWidth / unit, 1));
                length.SetValueWithoutNotify((float)Math.Round(m_Picker.AreaLength / unit, 1));
                // TRANSLATORS: A label in the new game page. {0} is the describe; {1} is the to string; {2} is the to string
                m_PlaceSummary.text = Translations.T("{0}, centred on {1}, {2}. Elevation from Copernicus GLO-30.",
                    m_Picker.Describe(),
                    m_Picker.AreaLatitude.ToString("0.0000", CultureInfo.InvariantCulture),
                    m_Picker.AreaLongitude.ToString("0.0000", CultureInfo.InvariantCulture));
                float cell = Core.Terrain.Import.GridSpacing.ForRealPlace(m_RealCellSize, m_Picker.AreaWidth, m_Picker.AreaLength);
                if (cell != m_RealCellSize)
                {
                    // TRANSLATORS: A text in the new game page. {0} is a height; {1} is a height
                    m_PlaceSummary.text += " " + Translations.T("Too large for a {0} grid; it will be built at {1}.", DisplayUnits.Height(m_RealCellSize), DisplayUnits.Height(cell));
                }

                // TRANSLATORS: A text in the new game page. {0} is a height; {1} is a value; {2} is the estimated megabytes
                m_PlaceSummary.text += " " + Translations.T("A {0} grid: {1} million height samples, about {2} MB on disk.", DisplayUnits.Height(cell),
                    (Core.Terrain.Import.GridSpacing.Samples(m_Picker.AreaWidth, m_Picker.AreaLength, cell) / 1e6).ToString("0.#", CultureInfo.InvariantCulture),
                    Core.Terrain.Import.GridSpacing.EstimatedMegabytes(m_Picker.AreaWidth, m_Picker.AreaLength, cell).ToString("0", CultureInfo.InvariantCulture));
                QueueNameCheck(); // a new box or grid may be another place than the name's map (issue #1222)
            }

            m_Picker.AreaChanged += Summarise;
            width.RegisterValueChangedCallback(e => m_Picker.SetArea(m_Picker.AreaLatitude, m_Picker.AreaLongitude, e.newValue * unit, m_Picker.AreaLength, false));
            length.RegisterValueChangedCallback(e => m_Picker.SetArea(m_Picker.AreaLatitude, m_Picker.AreaLongitude, m_Picker.AreaWidth, e.newValue * unit, false));

            // Lay out first, then centre on the last place used.
            m_Picker.RegisterCallbackOnce<GeometryChangedEvent>(_ =>
                m_Picker.SetArea(m_Settings.LastLatitude, m_Settings.LastLongitude, m_Settings.LastWidth, m_Settings.LastLength, true));
            Summarise();
        }

        /// <summary>The real place the screen would build now: the picker's box, the grid it would be built at, the layers ticked.</summary>
        Core.Terrain.Import.RealPlaceRequest CurrentRealPlace() => Core.Terrain.Import.RealPlaceRequest.FromMenu(
            m_Picker.AreaLatitude, m_Picker.AreaLongitude, m_Picker.AreaWidth, m_Picker.AreaLength,
            Core.Terrain.Import.GridSpacing.ForRealPlace(m_RealCellSize, m_Picker.AreaWidth, m_Picker.AreaLength),
            m_IncludeWater, m_IncludeLandUse);

        // A picker drag changes the box every frame: the maps folder is read once it settles.
        void QueueNameCheck()
        {
            if (m_PlaceName == null) return;
            m_NameUpdate?.Pause();
            m_NameUpdate = m_PlaceName.schedule.Execute(UpdatePlaceName).StartingIn(250);
        }

        /// <summary>
        /// Issue #1222: suggests the place's name for the box (with a number
        /// when a map of another place has it) unless the player typed one,
        /// then checks the name in the field against the map built under it.
        /// </summary>
        void UpdatePlaceName()
        {
            if (m_Picker == null || m_PlaceName == null) return;
            try
            {
                Core.Terrain.Import.RealPlaceRequest request = CurrentRealPlace();
                if (!m_NameTyped && !string.IsNullOrWhiteSpace(m_PlaceBaseName))
                {
                    m_PlaceName.SetValueWithoutNotify(MapCreation.SuggestRealPlaceName(m_PlaceBaseName, request));
                }

                m_NameCheck = MapCreation.CheckRealPlace(m_PlaceName.value, request);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"OpenSquare: could not look at the maps folder ({e.Message})");
                m_NameCheck = null;
            }

            ShowNameCheck();
            m_ShowRules?.Invoke(); // a map already built under the name knows its country (#1795)
        }

        // True when Start would meet a map of another place under the name: the real place's tab, and no scenario bringing its own map.
        bool NameTaken => m_Source == Source.RealPlace && m_NameCheck?.Verdict == Core.Terrain.Import.MapReuseVerdict.OtherPlace &&
                          !(m_Setup.Mode == GameMode.Scenario && SelectedScenario?.HasMap == true);

        // Start greyed with the reason beside it and on mouse-over, and the free name offered (docs/UI.md: every refusal says why).
        void ShowNameCheck()
        {
            if (m_Start == null || m_NameNote == null) return;
            bool taken = NameTaken;
            string reason = taken ? NameTakenReason(m_NameCheck) : null;
            m_NameNote.text = reason ?? string.Empty;
            m_NameNote.SetShown(taken);
            // TRANSLATORS: a button on the new-game page when a map of the chosen name already exists: {0} is a free name for the new map (e.g. "Lisboa 2").
            m_NameOffer.text = taken ? Translations.T("Call it {0}", m_NameCheck.FreeName) : string.Empty;
            // TRANSLATORS: mouse-over of the "Call it {0}" button when a map of the chosen name exists: {0} is the free name the new map gets instead.
            m_NameOffer.tooltip = taken ? Translations.T("Builds this place as a new map called {0}.", m_NameCheck.FreeName) : null;
            m_NameOffer.SetShown(taken);
            m_Start.SetEnabled(!taken);
            m_Start.tooltip = reason;
            ShowMapNote();
        }

        static string NameTakenReason(Core.Terrain.Import.MapReuseCheck check) =>
            check.Difference == Core.Terrain.Import.PlaceDifference.NotARealPlace
                // TRANSLATORS: why a new map cannot be started under this name: {0} is a saved map's name, and that map is not a real place (made by hand).
                ? Translations.T("{0} is already a map, not of this place.", check.Name)
                // TRANSLATORS: why a new map cannot be started under this name: {0} is a saved map's name, of a different real place.
                : Translations.T("{0} is already a map of another place.", check.Name);

        void UseFreeName()
        {
            if (m_NameCheck == null) return;
            m_PlaceName.SetValueWithoutNotify(m_NameCheck.FreeName);
            m_NameTyped = true; // the player chose it: kept, as a typed name is
            UpdatePlaceName();
        }

        static void FitToBounds(double[] bounds, out float width, out float length)
        {
            // Nominatim gives south, north, west, east.
            double centreLat = (bounds[0] + bounds[1]) * 0.5;
            Unity.Mathematics.double2 perDegree = WebMercator.MetresPerDegree(centreLat);
            width = (float)Math.Abs(bounds[3] - bounds[2]) * (float)perDegree.y;
            length = (float)Math.Abs(bounds[1] - bounds[0]) * (float)perDegree.x;
            width = Mathf.Clamp(width * 1.1f, 2_000f, 40_000f);
            length = Mathf.Clamp(length * 1.1f, 2_000f, 40_000f);
        }

        /// <summary>The grid spacing for a real place: only what the elevation data supports (see GridSpacing).</summary>
        VisualElement RealGridChooser(Action changed)
        {
            var options = Core.Terrain.Import.GridSpacing.RealPlaceChoices.Select(s => (s, DisplayUnits.Height(s))).ToList();
            VisualElement chooser = Ui.Segmented(options, () => m_RealCellSize, v =>
            {
                m_RealCellSize = v;
                m_Settings.LastCellSize = v;
                changed?.Invoke();
            });
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            var row = Ui.Field("Grid spacing", chooser);
            // TRANSLATORS: A tooltip in the new game page. {0} is a height; {1} is a height; {2} is a height
            row.tooltip = Translations.T("Distance between height samples. {0} suits most maps; {1} is finer but limited to smaller maps; {2} is lighter for very large ones.",
                DisplayUnits.Height(8), DisplayUnits.Height(4), DisplayUnits.Height(16));
            return row;
        }

        VisualElement CellSizeChooser(Action changed)
        {
            var options = MapCreation.CellSizes.Select(s => (s, DisplayUnits.Height(s))).ToList();
            VisualElement chooser = Ui.Segmented(options, () => m_CellSize, v =>
            {
                m_CellSize = v;
                m_Settings.LastCellSize = v;
                changed();
            });
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            var row = Ui.Field("Terrain grid", chooser);
            // TRANSLATORS: A tooltip in the new game page. {0} is a height
            row.tooltip = Translations.T("Distance between height samples. {0} suits most maps; smaller is more detailed and uses more memory.", DisplayUnits.Height(8));
            return row;
        }

        // ---------- A generated map ----------

        void BuildGenerated(VisualElement body)
        {
            m_GeneratedBody = body;
            body.Add(Ui.Text("An invented landscape of hills, valleys, rivers and coast, made from a seed. The same seed always makes the same map.", "os-note"));
            body.Add(Ui.Text("It opens at once, with a main road to the outside world. For a real place, open its tab; the first time, its data takes a few minutes to download.", "os-note"));
            float unit = DisplayUnits.DistanceEntryMetres(); // km or miles, as chosen (#776)
            var width = new FloatField { value = (float)Math.Round(m_GenWidth / unit, 2) };
            var length = new FloatField { value = (float)Math.Round(m_GenLength / unit, 2) };
            var seed = new IntegerField { value = (int)m_Setup.Seed, name = "newgame.seed" }; // named for scripted runs, which must not depend on the seed this machine last used
            m_Preview = new Image { scaleMode = ScaleMode.ScaleToFit };
            m_Preview.AddToClassList("os-preview");

            void QueuePreview()
            {
                HoldDice();
                m_PreviewUpdate?.Pause();
                m_PreviewUpdate = body.schedule.Execute(UpdatePreview).StartingIn(250);
            }

            width.RegisterValueChangedCallback(e => { m_GenWidth = Mathf.Clamp(e.newValue * unit, 1_000f, MapDefinition.MaxSide); QueuePreview(); });
            length.RegisterValueChangedCallback(e => { m_GenLength = Mathf.Clamp(e.newValue * unit, 1_000f, MapDefinition.MaxSide); QueuePreview(); });
            seed.RegisterValueChangedCallback(e => { StopDice(); m_Setup.Seed = (uint)e.newValue; ShowCityName(); QueuePreview(); });
            BuildCityName(body);

            // As Ui.Field, with the unit in the label.
            VisualElement Size(string label, VisualElement field)
            {
                field.AddToClassList("os-grow");
                return Ui.Box("os-row", "os-field").With(Ui.Raw(label, "os-dim", "os-field-label"), field);
            }

            // TRANSLATORS: A text in the new game page. {0} is the distance symbol
            body.Add(Size(Translations.T("Width ({0})", DisplayUnits.DistanceSymbol()), width));
            // TRANSLATORS: A text in the new game page. {0} is the distance symbol
            body.Add(Size(Translations.T("Length ({0})", DisplayUnits.DistanceSymbol()), length));
            // TRANSLATORS: "Seed": A label in the new game page, beside the dice icon. Short text: keep the translation short too
            body.Add(Ui.Field("Seed", SeedRow(seed)));
            // A climate type, named for anyone anywhere (issue #595), with one line on its character under it;
            // the map keeps it (map.json, and climate.json when saved to a folder).
            List<string> types = Core.Sky.ClimateCatalog.Types.Select(t => t.Id).ToList();
            string TypeName(string id) => Core.Sky.ClimateCatalog.Type(id) is { } t ? Translations.T(t.Name) : id;
            string TypeNote(string id) => Core.Sky.ClimateCatalog.Type(id) is { } t ? Translations.T(t.Description) : string.Empty;
            var climate = Ui.PlainChoices(new DropdownField(types, Math.Max(0, types.IndexOf(m_GenClimate)), TypeName, TypeName) { name = "newgame.climate" });
            Label climateNote = Ui.Raw(TypeNote(m_GenClimate), "os-note");
            climate.RegisterValueChangedCallback(e =>
            {
                m_GenClimate = e.newValue;
                climateNote.text = TypeNote(e.newValue);
                QueuePreview(); // the climate shapes the land (#961)
            });
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            body.Add(Ui.Field("Climate", climate));
            body.Add(climateNote);
            // Its natural hazards (issue #1819), kept in map.json: a real place has its own.
            List<string> hazardIds = Core.Disasters.PlaceHazards.Types.Select(t => t.Id).ToList();
            string HazardName(string id) => Core.Disasters.PlaceHazards.Type(id) is { } t ? Translations.T(t.Name) : id;
            var hazards = Ui.PlainChoices(new DropdownField(hazardIds, Math.Max(0, hazardIds.IndexOf(m_GenHazards)), HazardName, HazardName) { name = "newgame.hazards" });
            hazards.RegisterValueChangedCallback(e =>
            {
                m_GenHazards = e.newValue;
                m_ShowHazards?.Invoke();
            });
            // TRANSLATORS: The natural hazards (earthquakes, tornadoes, storm surges) of a generated map, on the new-game page. Short text: keep the translation short too
            body.Add(Ui.Field("Natural hazards", hazards));
            BuildGround(body, m_Preview, QueuePreview); // the preview, with what each side becomes around it
            body.Add(CellSizeChooser(QueuePreview));
            Image preview = m_Preview;
            preview.image = m_PreviewTexture; // the last one, until the new one is ready
            preview.schedule.Execute(() => TakePreview(preview)).Every(50);
            preview.tooltip = Translations.T("Click to enlarge");
            preview.RegisterCallback<ClickEvent>(_ => EnlargePreview());
            preview.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                // Leaving the tab or the page: the next visit computes it again.
                if (preview == m_Preview) ForgetPreview();
            });
            UpdatePreview();
        }

        // ---------- A generated map's ground (issue #892) ----------

        /// <summary>The generated map's ground as chosen, with the seed in the field.</summary>
        public ProceduralSettings GeneratedGround
        {
            get
            {
                ProceduralSettings ground = m_GenGround;
                ground.Seed = m_Setup.Seed;
                ground.Shape = m_GenShape; // today's: worn by water, with rivers and lakes (#958, #959), laid out by side too
                if (IslandChosen) GoalModifiers.ApplyIsland(ref ground); // sea on every side (#654)
                return ground;
            }
        }

        /// <summary>Back to land and sea wherever the seed puts them.</summary>
        public void ChooseAnyGround()
        {
            m_GenGround.Layout = MapLayout.Any;
            GroundChanged();
        }

        /// <summary>Chooses what one side of the generated map becomes, as its picture beside the preview does.</summary>
        public void ChooseSide(MapSides side, SideKind kind)
        {
            m_GenGround.Layout = MapLayout.Sides;
            m_GenGround.SetSide(side, kind);
            GroundChanged();
        }

        /// <summary>Chooses what the middle of the generated map is.</summary>
        public void ChooseMiddle(MiddleKind middle)
        {
            m_GenGround.Layout = MapLayout.Sides;
            m_GenGround.Middle = middle;
            GroundChanged();
        }

        void GroundChanged()
        {
            m_ShowGround?.Invoke();
            m_GroundChanged?.Invoke();
        }

        Action m_ShowGround, m_GroundChanged;

        static readonly (MapSides side, string name)[] SideNames =
        {
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (MapSides.North, Translations.Mark("North")),
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (MapSides.East, Translations.Mark("East")),
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (MapSides.South, Translations.Mark("South")),
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (MapSides.West, Translations.Mark("West")),
        };

        static readonly (SideKind kind, string name)[] SideKinds =
        {
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (SideKind.Land, Translations.Mark("Land")),
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (SideKind.Sea, Translations.Mark("Sea")),
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (SideKind.River, Translations.Mark("River")),
            // TRANSLATORS: A name or label in the new game page. Short text: keep the translation short too
            (SideKind.Mountains, Translations.Mark("Mountains")),
        };

        // The settings a side kind's picture is drawn with: that kind on that side, land elsewhere.
        static ProceduralSettings SidePicture(MapSides side, SideKind kind)
        {
            ProceduralSettings picture = ProceduralSettings.Default(4);
            picture.Layout = MapLayout.Sides;
            picture.SeaShare = 0.35f;
            picture.SetSide(side, kind);
            return picture;
        }

        // A picture's texture, freed: Destroy in play, DestroyImmediate in edit mode (tests).
        static void DropPicture(Texture2D texture)
        {
            if (texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        /// <summary>
        /// The map's ground: the preview with, on each of its four sides, small
        /// pictures of what that side can become (land, sea, a river, mountains;
        /// names on mouse-over); under it, "as the seed makes it" and a lake in
        /// the middle; then the water level, hill and mountain sliders. Every
        /// change redraws the preview.
        /// </summary>
        void BuildGround(VisualElement body, Image preview, Action changed)
        {
            var textures = new List<Texture2D>();
            var sideButtons = new List<(MapSides side, SideKind kind, Button button)>();
            var seaPictures = new List<(MapSides side, Image image)>(); // drawn again in the coast chosen (#960)
            CoastKind picturedCoast = CoastKind.Beach;

            Button PictureButton(ProceduralSettings picture, int size, string name, string tooltip, Action clicked, string cls)
            {
                Texture2D texture = MapCreation.PreviewTexture(MapCreation.LayoutPicture(picture, size));
                textures.Add(texture);
                var button = new Button(clicked) { name = name, tooltip = tooltip };
                button.AddToClassList(cls);
                button.Add(new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore });
                return button;
            }

            VisualElement Picker(MapSides side, string sideName, bool column)
            {
                VisualElement picker = Ui.Box(column ? "os-col" : "os-row", "os-side-picker");
                foreach ((SideKind kind, string kindName) in SideKinds)
                {
                    MapSides s = side;
                    SideKind k = kind;
                    Button button = PictureButton(SidePicture(side, kind), 28,
                        "newgame.side." + side.ToString().ToLowerInvariant() + "." + kind.ToString().ToLowerInvariant(),
                        // TRANSLATORS: A button label in the new game page (element os-side-choice). {0} is the t; {1} is the t
                        Translations.T("{0}: {1}", Translations.T(sideName), Translations.T(kindName)),
                        () => ChooseSide(s, k), "os-side-choice");
                    sideButtons.Add((side, kind, button));
                    if (kind == SideKind.Sea) seaPictures.Add((side, button.Q<Image>()));
                    picker.Add(button);
                }

                return picker;
            }

            string NameOf(MapSides side)
            {
                foreach ((MapSides s, string name) in SideNames) if (s == side) return name;
                return string.Empty;
            }

            var frame = Ui.Box("os-col", "os-side-frame");
            frame.name = "newgame.ground";
            frame.Add(Ui.Box("os-row", "os-side-row").With(Picker(MapSides.North, NameOf(MapSides.North), false)));
            preview.AddToClassList("os-grow");
            frame.Add(Ui.Box("os-row", "os-side-middle").With(
                Picker(MapSides.West, NameOf(MapSides.West), true), preview, Picker(MapSides.East, NameOf(MapSides.East), true)));
            frame.Add(Ui.Box("os-row", "os-side-row").With(Picker(MapSides.South, NameOf(MapSides.South), false)));

            ProceduralSettings anyPicture = ProceduralSettings.Default(4);
            Button any = PictureButton(anyPicture, 40, "newgame.layout.any",
                Translations.T("As the seed makes it: land and sea wherever it puts them."), ChooseAnyGround, "os-layout-choice");
            ProceduralSettings lakePicture = ProceduralSettings.Default(4);
            lakePicture.Layout = MapLayout.Sides;
            lakePicture.SeaShare = 0.5f;
            lakePicture.Middle = MiddleKind.Lake;
            Button lake = PictureButton(lakePicture, 40, "newgame.middle.lake", Translations.T("A lake in the middle"),
                () => ChooseMiddle(m_GenGround.Layout == MapLayout.Sides && m_GenGround.Middle == MiddleKind.Lake ? MiddleKind.Land : MiddleKind.Lake),
                "os-layout-choice");
            frame.Add(Ui.Box("os-row", "os-side-row").With(any, lake));
            frame.Add(MapFacts());

            void Show()
            {
                bool sides = m_GenGround.Layout == MapLayout.Sides;
                if (m_GenGround.Coast != picturedCoast)
                {
                    // The sea sides' pictures show the coast chosen (#960): cliffs, a rocky shore or inlets.
                    picturedCoast = m_GenGround.Coast;
                    foreach ((MapSides side, Image image) in seaPictures)
                    {
                        if (image == null) continue;
                        ProceduralSettings picture = SidePicture(side, SideKind.Sea);
                        picture.Coast = picturedCoast;
                        Texture2D texture = MapCreation.PreviewTexture(MapCreation.LayoutPicture(picture, 28));
                        if (image.image is Texture2D old)
                        {
                            textures.Remove(old);
                            DropPicture(old);
                        }

                        textures.Add(texture);
                        image.image = texture;
                    }
                }

                any.SetSelected(!sides);
                lake.SetSelected(sides && m_GenGround.Middle == MiddleKind.Lake);
                foreach ((MapSides side, SideKind kind, Button button) in sideButtons)
                {
                    button.SetSelected(sides && m_GenGround.Side(side) == kind);
                }
            }

            frame.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                foreach (Texture2D texture in textures)
                {
                    DropPicture(texture);
                }

                textures.Clear();
            });

            body.Add(frame);
            m_ShowGround = Show;
            m_GroundChanged = changed;
            Show();

            // The sliders: the water level as a share, hills and mountains as heights.
            VisualElement SliderRow(string name, float min, float max, Func<float> get, Action<float> set, Func<float, string> format)
            {
                var slider = new Slider(min, max) { name = name, value = get(), fill = true };
                slider.AddToClassList("os-grow");
                Label value = Ui.Raw(format(get()), "os-dim");
                value.AddToClassList("os-slider-value");
                value.AddToClassList("os-slider-value-wide"); // "10.0 km", "1,500 ft" (#960)
                slider.RegisterValueChangedCallback(e =>
                {
                    set(e.newValue);
                    value.text = format(e.newValue);
                    changed();
                });
                return Ui.Box("os-row").With(slider, value);
            }

            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            body.Add(Ui.Field("Water level", SliderRow("newgame.water", 0f, 1f, () => m_GenGround.SeaShare,
                v => m_GenGround.SeaShare = v, v => Mathf.RoundToInt(v * 100f) + " %")));
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            body.Add(Ui.Field("Hills", SliderRow("newgame.hills", 0f, ProceduralSettings.MaxHillHeight, () => m_GenGround.HillHeight,
                v => m_GenGround.HillHeight = v, v => DisplayUnits.Height(Mathf.Round(v)))));
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            body.Add(Ui.Field("Mountains", SliderRow("newgame.mountains", 0f, ProceduralSettings.MaxMountainHeight,
                () => m_GenGround.MountainHeight, v => m_GenGround.MountainHeight = v, v => DisplayUnits.Height(Mathf.Round(v / 10f) * 10f))));

            // The shape of the land (issue #960): how broad the hills are, how high the land stands, the coast, the rivers' width.
            // TRANSLATORS: label of a slider on the new-game page: how broad the hills and valleys of a generated map are (1.5 to 10 km).
            body.Add(Ui.Field("Terrain scale", SliderRow("newgame.scale", ProceduralSettings.MinFeatureSize, ProceduralSettings.MaxFeatureSize,
                () => m_GenGround.FeatureSize, v => m_GenGround.FeatureSize = v, v => DisplayUnits.Length(Mathf.Round(v / 100f) * 100f))));
            // TRANSLATORS: label of a slider on the new-game page: how high a generated map's land stands above the sea, inland.
            VisualElement baseRow = Ui.Field("Base elevation", SliderRow("newgame.base", 0f, ProceduralSettings.MaxBaseElevation,
                () => m_GenGround.BaseElevation, v => m_GenGround.BaseElevation = v, v => DisplayUnits.Height(Mathf.Round(v / 10f) * 10f)));
            body.Add(baseRow);
            VisualElement coast = Ui.Segmented(new List<(CoastKind, string)>
            {
                // TRANSLATORS: a choice of coast on the new-game page: a low, gentle sandy shore.
                (CoastKind.Beach, "Beach"),
                // TRANSLATORS: a choice of coast on the new-game page: steep rock faces rising from the sea.
                (CoastKind.Cliffs, "Cliffs"),
                // TRANSLATORS: a choice of coast on the new-game page, an adjective: a shore of rocks and boulders.
                (CoastKind.Rocky, "Rocky"),
                // TRANSLATORS: a choice of coast on the new-game page: long, narrow bays reaching into the land.
                (CoastKind.Inlets, "Inlets"),
            }, () => m_GenGround.Coast, v =>
            {
                m_GenGround.Coast = v;
                GroundChanged(); // the sea sides' pictures too
            });
            coast.name = "newgame.coast";
            // TRANSLATORS: label of a row of choices on the new-game page: what the generated map's shores are like (beach, cliffs...).
            body.Add(Ui.Field("Coast", coast));
            VisualElement rivers = Ui.Segmented(new List<(RiverSize, string)>
            {
                // TRANSLATORS: a choice of river width on the new-game page: the width follows the water level slider.
                (RiverSize.WithWater, "With the water"),
                // TRANSLATORS: a choice of river width on the new-game page, an adjective for rivers.
                (RiverSize.Narrow, "Narrow"),
                // TRANSLATORS: a choice of river width on the new-game page, an adjective for rivers: neither narrow nor wide.
                (RiverSize.Medium, "Medium"),
                // TRANSLATORS: a choice of river width on the new-game page, an adjective for rivers.
                (RiverSize.Wide, "Wide"),
            }, () => m_GenGround.Rivers, v =>
            {
                m_GenGround.Rivers = v;
                changed();
            });
            rivers.name = "newgame.rivers";
            // TRANSLATORS: label of a row of choices on the new-game page: how wide the generated map's rivers are.
            body.Add(Ui.Field("River width", rivers));
            // How wooded the map starts (issue #956): woods, heath, wetland and rock from the ground and the climate.
            VisualElement woods = Ui.Segmented(new List<(WoodsAmount, string)>
            {
                // TRANSLATORS: a choice on the new-game page for how wooded the generated map is: no woods or heath at all, bare ground.
                (WoodsAmount.Bare, "Bare"),
                // TRANSLATORS: a choice on the new-game page for how wooded the generated map is: some woods, heath and wetland.
                (WoodsAmount.Some, "Some"),
                // TRANSLATORS: a choice on the new-game page for how wooded the generated map is: much of the land is woods.
                (WoodsAmount.Much, "Much"),
            }, () => m_GenGround.Woods, v =>
            {
                m_GenGround.Woods = v;
                changed();
            });
            woods.name = "newgame.woods";
            // TRANSLATORS: label of a row of choices on the new-game page: how much of the generated map starts as woods, heath and other natural land.
            body.Add(Ui.Field("Woods", woods));
            // How much of the natural land is a nature reserve (issue #956): protected, as on real maps.
            VisualElement reserves = Ui.Segmented(new List<(ReserveAmount, string)>
            {
                // TRANSLATORS: a choice on the new-game page for how many nature reserves the generated map has: none at all.
                (ReserveAmount.None, "None"),
                // TRANSLATORS: a choice on the new-game page for how many nature reserves the generated map has: a few, out of town.
                (ReserveAmount.AFew, "A few"),
                // TRANSLATORS: a choice on the new-game page for how many nature reserves the generated map has: many.
                (ReserveAmount.Many, "Many"),
            }, () => m_GenGround.Reserves, v =>
            {
                m_GenGround.Reserves = v;
                changed();
            });
            reserves.name = "newgame.reserves";
            // TRANSLATORS: label of a row of choices on the new-game page: how much of the generated map's natural land is protected as nature reserves, where nothing may be built.
            body.Add(Ui.Field("Nature reserves", reserves));
            // The shapes of the climate and the rock (issue #961): dunes, glacial valleys, volcanoes; off for a plain map.
            VisualElement landforms = Ui.Segmented(new List<(LandformsChoice, string)>
            {
                // TRANSLATORS: a choice on the new-game page: the generated map has no landforms of its climate and rock, plain hills and valleys only.
                (LandformsChoice.Off, "Off"),
                // TRANSLATORS: a choice on the new-game page: the generated map gets the landforms of its climate and rock.
                (LandformsChoice.On, "On"),
            }, () => m_GenGround.Landforms, v =>
            {
                m_GenGround.Landforms = v;
                changed();
            });
            landforms.name = "newgame.landforms";
            landforms.tooltip = Translations.T("The climate and the rock shape the land: dunes and dry river beds, glacial valleys, sinkholes, volcanoes, winding rivers.");
            // TRANSLATORS: label of a row of choices on the new-game page: whether the climate and the rock shape the generated map (dunes, glacial valleys, volcanoes...).
            body.Add(Ui.Field("Landforms", landforms));
            Show();
        }

        // ---------- The city's name (issue #626) ----------

        /// <summary>Each ruleset's country, filled as the rulesets are listed (<see cref="FindRulesets"/>).</summary>
        static readonly Dictionary<string, string> s_RulesetCountries = new Dictionary<string, string>();

        /// <summary>The earthquake rules of each ruleset that has any, with its country, filled beside <see cref="s_RulesetCountries"/>.</summary>
        static readonly Dictionary<string, Core.Disasters.EarthquakeRules> s_RulesetQuakes = new Dictionary<string, Core.Disasters.EarthquakeRules>();

        TextField m_CityNameField;
        string m_TypedCityName;
        int m_NameRoll;

        void BuildCityName(VisualElement body)
        {
            var field = new TextField { maxLength = Core.Naming.CityNameCatalog.MaxChars };
            field.AddToClassList("os-grow");
            m_CityNameField = field;
            field.RegisterValueChangedCallback(e => m_TypedCityName = e.newValue);
            // TRANSLATORS: "City name": A button label in the new game page, beside the dice icon. Short text: keep the translation short too | "Another name": A button label in the new game page, beside the dice icon. Short text: keep the translation short too
            body.Add(Ui.Field("City name", Ui.Box("os-row").With(field, Ui.IconButton(IconKind.Dice, "Another name", () =>
            {
                m_TypedCityName = null;
                m_NameRoll++;
                ShowCityName();
            }))));
            ShowCityName();
        }

        /// <summary>Puts the name in the field again after the seed or the rules change; the player's own stays.</summary>
        void ShowCityName() => m_CityNameField?.SetValueWithoutNotify(ShownCityName());

        /// <summary>The player's own name, else one made from the seed in the style of the ruleset's country.</summary>
        string ShownCityName()
        {
            string typed = Core.Naming.CityNameCatalog.Clean(m_TypedCityName);
            if (typed.Length > 0) return typed;
            string ruleset = m_Setup.Mode == GameMode.Scenario && SelectedScenario != null ? SelectedScenario.RulesetId : ShownRuleset(out _, out _);
            s_RulesetCountries.TryGetValue(ruleset ?? string.Empty, out string country);
            string[] enabled = m_Setup.EnabledMods ?? new string[0];
            Core.Naming.CityNameCatalog names = s_Listings.Get("city names:" + string.Join("\n", enabled), m_PackagesStamp, () => LoadCityNames(enabled));
            return names.Generate(country, m_Setup.Seed, m_NameRoll);
        }

        /// <summary>The name styles of the packages a game started now would load.</summary>
        static Core.Naming.CityNameCatalog LoadCityNames(string[] enabledMods) =>
            FromPackages(enabledMods, packages => Core.Naming.CityNameCatalog.Load(packages, new List<string>()));

        /// <summary>The landforms (#961) of the packages a game started now would load, for the preview and the map made before the game starts.</summary>
        static LandformCatalog MenuLandforms(string[] enabledMods)
        {
            string[] enabled = enabledMods ?? new string[0];
            return s_Listings.Get("landforms:" + string.Join("\n", enabled), PackagesStamp(),
                () => FromPackages(enabled, packages => LandformCatalog.Load(packages, new List<string>())));
        }

        /// <summary>Reads something from the packages a game started now would load: the game's own first, then those switched on, the newest of each.</summary>
        static T FromPackages<T>(string[] enabledMods, Func<IEnumerable<ModPackage>, T> read)
        {
            var enabled = new HashSet<string>(enabledMods);
            List<ModPackage> installed = GameContent.FindInstalled(new List<string>());
            try
            {
                return read(
                    installed.Where(p => p.Manifest.IsCore || enabled.Contains(p.Id)).GroupBy(p => p.Id)
                        .Select(g => g.OrderByDescending(p => p.Version).First())
                        .OrderBy(p => p.Manifest.IsCore ? 0 : 1).ThenBy(p => p.Id, StringComparer.Ordinal));
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }
        }

        // ---------- An existing map ----------

        void BuildExisting(VisualElement body)
        {
            List<MapListing> maps = MapCreation.ListExisting();
            maps.AddRange(PackagedMaps()); // maps that came as packages (issue #574), after the player's own
            // The note has the column to itself (it used to share a row with the folder button and
            // push it out over the game options); the folder button sits under the list.
            body.Add(Ui.Text("Maps you made or downloaded before. The ground is kept as it was made; the grid is the map's own.", "os-note"));
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("os-map-list");
            body.Add(list);
            body.Add(Ui.Box("os-row", "os-map-list-actions").With(Ui.Button("Open the maps folder", () =>
            {
                Directory.CreateDirectory(MapStorage.DefaultMapsFolder);
                Application.OpenURL("file:///" + MapStorage.DefaultMapsFolder.Replace('\\', '/'));
            })));
            if (maps.Count == 0)
            {
                list.Add(Ui.Box("os-empty").With(Ui.Text("No maps yet. Build a real place or generate one; real places are kept here after their first download.")));
                return;
            }

            var items = new List<(VisualElement, MapListing)>();
            foreach (MapListing map in maps)
            {
                MapListing m = map;
                var item = Ui.Box("os-list-item");
                item.Add(new Icon(m.Definition.IsGeographic ? IconKind.Globe : IconKind.Mountain).Classes("os-lead-lg"));
                var text = Ui.Box("os-col", "os-grow");
                // TRANSLATORS: A text in the new game page (element os-list-item-title). {0} is a name; {1} is the package
                text.Add(Ui.Raw(m.Package == null ? m.Name : Translations.T("{0} (from {1})", m.Name, m.Package), "os-list-item-title"));
                string where = m.Definition.IsGeographic
                    ? $"{m.Definition.CentreLatitude.ToString("0.000", CultureInfo.InvariantCulture)}, {m.Definition.CentreLongitude.ToString("0.000", CultureInfo.InvariantCulture)}"
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    : Translations.T("generated");
                // TRANSLATORS: A text in the new game page (element os-note). {0} is a height
                text.Add(Ui.Raw($"{DisplayUnits.Length(m.Definition.Width)} × {DisplayUnits.Length(m.Definition.Length)} · {Translations.T("grid {0}", DisplayUnits.Height(m.Definition.CellSize))} · {where} · {m.Modified:yyyy-MM-dd}", "os-note"));
                item.Add(text);
                item.RegisterCallback<ClickEvent>(_ =>
                {
                    PickMap(m);
                    foreach ((VisualElement e, MapListing l) in items) e.SetSelected(l == m);
                });
                items.Add((item, m));
                list.Add(item);
            }

            m_SelectedMap = maps[0];
            items[0].Item1.SetSelected(true);
        }

        /// <summary>Picks an existing map, as a click on it does; its country's rules show in the list (#1795).</summary>
        public void PickMap(MapListing map)
        {
            m_SelectedMap = map;
            m_ShowRules?.Invoke();
        }

        // ---------- Cheats ----------

        // Puts the cheat switches back to the setup's after a mode card changed them.
        Action m_ShowCheats;

        /// <summary>
        /// The cheats (issue #616): off, with the list closed, until chosen;
        /// each is explained. Switching the section off drops them all.
        /// </summary>
        void BuildCheats(VisualElement side)
        {
            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("CHEATS", "os-h3"));
            var list = new VisualElement { name = "cheat-list" };
            list.AddToClassList("os-col");
            var toggles = new List<Toggle>();
            bool on = m_Setup.Cheats != Cheats.None;
            // TRANSLATORS: A message to the player in the new game page. Short text: keep the translation short too
            VisualElement onOff = Ui.Segmented(new List<(bool, string)> { (false, "Off"), (true, "On") },
                () => on, v =>
                {
                    on = v;
                    list.SetShown(v);
                    if (v) return;
                    m_Setup.Cheats = Cheats.None;
                    toggles.ForEach(t => t.SetValueWithoutNotify(false));
                });
            onOff.name = "cheats.onoff"; // for scripted runs (-osuiscript): #0 off, #1 on
            side.Add(onOff);
            side.Add(list);
            foreach (Cheats cheat in (Cheats[])Enum.GetValues(typeof(Cheats)))
            {
                if (cheat == Cheats.None) continue;
                Cheats c = cheat;
                var toggle = Ui.CheckboxRaw(GameFlow.CheatName(c), value: m_Setup.Has(c));
                toggle.name = "cheat." + c; // for scripted runs (-osuiscript)
                toggle.RegisterValueChangedCallback(e => m_Setup.Cheats = e.newValue ? m_Setup.Cheats | c : m_Setup.Cheats & ~c);
                toggles.Add(toggle);
                list.Add(toggle);
                list.Add(Ui.Raw(GameFlow.CheatExplanation(c), "os-note"));
            }

            list.SetShown(on);
            // The mode cards set cheats too (Creative).
            m_ShowCheats = () =>
            {
                on = m_Setup.Cheats != Cheats.None;
                (onOff.userData as Action)?.Invoke();
                list.SetShown(on);
                int i = 0;
                foreach (Cheats cheat in (Cheats[])Enum.GetValues(typeof(Cheats)))
                {
                    if (cheat != Cheats.None) toggles[i++].SetValueWithoutNotify(m_Setup.Has(cheat));
                }
            };
            side.Add(Ui.Text("Chosen now, fixed for the game. Cheats turn off some achievements.", "os-note"));
        }

        // ---------- The rules ----------

        void BuildRules(VisualElement side)
        {
            if (!m_Editor)
            {
                BuildTutorialChoice(side);
            }

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("GAME", "os-h3"));
            m_Scenarios = s_Listings.Get("scenarios", m_PackagesStamp, () => ScenarioCatalog.List());
            var scenarioPanel = Ui.Box("os-col");
            BuildModeCards(side);
            side.Add(scenarioPanel);
            BuildScenarioList(scenarioPanel);
            if (!m_Editor) BuildChallengeCode(side); // another player's, to paste (#658)

            // The preset stays in sight; the editor's author builds free, so has none.
            if (!m_Editor)
            {
                BuildDifficultyChoice(side);
            }

            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            // Everything else folds away (issue #644).
            var advanced = new Foldout { text = Translations.T("Advanced settings"), value = false, name = "advanced" };
            side.Add(advanced);
            side = advanced;

            if (!m_Editor)
            {
                // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
                side.Add(Ui.Text("DIFFICULTY SLIDERS", "os-h3"));
                // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                VisualElement money = AddPercentSlider(side, "Start money", "difficulty-money",
                    Difficulty.MinStartMoney, Difficulty.MaxStartMoney, Difficulty.StartMoneyStep,
                    () => m_Setup.StartMoneyPercent, v => m_Setup.StartMoneyPercent = v);
                m_StartMoneyRow = money;
                // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                AddPercentSlider(side, "Demand", "difficulty-demand", Difficulty.MinDemand, Difficulty.MaxDemand, Difficulty.DemandStep,
                    () => m_Setup.DemandPercent, v => m_Setup.DemandPercent = v);
                // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                AddPercentSlider(side, "Upkeep", "difficulty-upkeep", Difficulty.MinUpkeep, Difficulty.MaxUpkeep, Difficulty.UpkeepStep,
                    () => m_Setup.UpkeepPercent, v => m_Setup.UpkeepPercent = v);
                side.Add(Ui.Text("100 % is what the rules say. Start money: the sum the city begins with (a scenario that sets one keeps it). Demand: how many want to move in and how much space firms look for. Upkeep: the municipality's monthly running costs. Fixed for the game.", "os-note"));
            }

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("TIME", "os-h3"));
            VisualElement pace = Ui.Segmented(new List<(CalendarPace, string)>
                {
                    (CalendarPace.DayPerHour, "1 day per hour"),
                    (CalendarPace.WeekPerHour, "1 week per hour"),
                    (CalendarPace.MonthPerHour, "1 month per hour"),
                    (CalendarPace.QuarterPerHour, "1 quarter per hour"),
                },
                () => m_Setup.Pace, v => { m_Setup.Pace = m_SandboxPace = v; m_ShowPace?.Invoke(); });
            // Named for scripted runs (#619): newgame.pace.day, .week, .month and .quarter.
            string[] paceNames = { "day", "week", "month", "quarter" };
            int paceIndex = 0;
            foreach (VisualElement b in pace.Children())
            {
                if (paceIndex < paceNames.Length) b.name = "newgame.pace." + paceNames[paceIndex++];
            }

            side.Add(pace);
            // What the chosen pace means in play terms (#634, #713), shown again when the pace or a scenario changes it.
            Label paceMeaning = Ui.Raw(string.Empty, "os-note");
            side.Add(paceMeaning);
            m_ShowPace = () => paceMeaning.text = GameFlow.PaceMeaning(m_Setup.Pace, m_Setup.ConstructionSpeed);
            m_ShowPace();
            side.Add(Ui.Text("You can change it during the game: F6, or the clock button on the top bar.", "os-note"));

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("CONSTRUCTION SPEED", "os-h3"));
            VisualElement construction = Ui.Segmented(new List<(ConstructionSpeed, string)>
                {
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    (ConstructionSpeed.Realistic, "Realistic"),
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    (ConstructionSpeed.Brisk, "Brisk"),
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    (ConstructionSpeed.Fast, "Fast"),
                },
                () => m_Setup.ConstructionSpeed, v => { m_Setup.ConstructionSpeed = m_SandboxSpeed = v; m_ShowPace?.Invoke(); m_ShowDifficulty?.Invoke(); });
            side.Add(construction);
            side.Add(Ui.Text("How long building permits and works take. Realistic: a house takes months. Brisk: a fifth of that. Fast: a house takes a few days. You can change it during the game from the pause menu.", "os-note"));

            BuildCheats(side);

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("TRAFFIC SIDE", "os-h3"));
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            AddSide(side, "Roads", () => m_Setup.TrafficSides.Road, v => m_Setup.TrafficSides.Road = v);
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            AddSide(side, "Heavy rail", () => m_Setup.TrafficSides.HeavyRail, v => m_Setup.TrafficSides.HeavyRail = v);
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            AddSide(side, "Light rail", () => m_Setup.TrafficSides.LightRail, v => m_Setup.TrafficSides.LightRail = v);
            AddSide(side, "Tram", () => m_Setup.TrafficSides.Tram, v => m_Setup.TrafficSides.Tram = v);
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            AddSide(side, "Metro", () => m_Setup.TrafficSides.Metro, v => m_Setup.TrafficSides.Metro = v);

            BuildRegions(side);

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("DISASTERS", "os-h3"));
            // What the chosen place has to fear (issue #1819).
            Label here = Ui.Raw(string.Empty, "os-note");
            here.name = "newgame.hazards-here";
            m_ShowHazards = () =>
            {
                here.text = m_Setup.Mode == GameMode.Scenario ? string.Empty : HazardsHere();
                here.SetShown(here.text.Length > 0);
            };
            side.Add(here);
            var frequency = new Slider(0.1f, 5f) { value = m_Setup.DisasterFrequency, fill = true };
            var frequencyLabel = Ui.Raw(string.Empty, "os-dim");
            frequencyLabel.AddToClassList("os-slider-value");
            void ShowFrequency() => frequencyLabel.text = $"×{m_Setup.DisasterFrequency:0.0}";
            frequency.RegisterValueChangedCallback(e => { m_Setup.DisasterFrequency = (float)Math.Round(e.newValue, 1); ShowFrequency(); m_ShowDifficulty?.Invoke(); });
            // TRANSLATORS: A text in the new game page (element os-row). Short text: keep the translation short too
            var frequencyRow = Ui.Field("How often", Ui.Box("os-row").With(frequency, frequencyLabel));
            frequency.AddToClassList("os-grow");
            ShowFrequency();
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            VisualElement disasters = Ui.Segmented(new List<(DisasterSetting, string)> { (DisasterSetting.Off, "Off"), (DisasterSetting.On, "On") },
                () => m_Setup.Disasters, v => { m_Setup.Disasters = v; frequencyRow.SetShown(v == DisasterSetting.On); m_ShowDifficulty?.Invoke(); });
            side.Add(disasters);
            m_RefreshDifficultyControls += () =>
            {
                (disasters.userData as Action)?.Invoke();
                frequency.SetValueWithoutNotify(m_Setup.DisasterFrequency);
                ShowFrequency();
                frequencyRow.SetShown(m_Setup.Disasters == DisasterSetting.On);
            };
            frequencyRow.SetShown(m_Setup.Disasters == DisasterSetting.On);
            side.Add(frequencyRow);
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            // Which kinds happen, and how often (#765); kept folded.
            var kinds = new Foldout { text = Translations.T("Which kinds"), value = false, name = "disaster-kinds" };
            kinds.Add(CityOptionsHud.KindRows(() => m_Setup.DisasterKinds,
                (id, percent) => m_Setup.DisasterKinds = Core.Disasters.DisasterChoices.With(m_Setup.DisasterKinds, id, percent), out _));
            side.Add(kinds);
            side.Add(Ui.Text("1 is a realistic rate for the place; disasters that cannot happen there (a tsunami far from the sea) never do. God mode disasters can set any off by hand.", "os-note"));

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("CLIMATE CHANGE", "os-h3"));
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            side.Add(Ui.Segmented(new List<(bool, string)> { (false, "Off"), (true, "On") },
                () => m_Setup.ClimateChange, v => m_Setup.ClimateChange = v));
            side.Add(Ui.Text("When on, the climate warms over the decades: hotter, drier summers and heavier storms.", "os-note"));
            BuildChallengeChoice(side);
            if (!m_Editor) BuildModifiers(side); // and the year the score is taken (#654, #658)

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("RULES", "os-h3"));
            List<(string id, string name)> rulesets = s_Listings.Get("rulesets", m_PackagesStamp, FindRulesets);
            if (!rulesets.Any(r => r.id == m_Setup.RulesetId))
            {
                m_Setup.RulesetId = string.Empty;
            }

            // TRANSLATORS: A text in the new game page. {0} is the default ruleset id
            var rules = new List<(string, string)> { (Rules.DefaultRulesetId, Translations.T("Default ({0})", Rules.DefaultRulesetId)) };
            rules.AddRange(rulesets.Where(r => r.id != Rules.DefaultRulesetId).Select(r => (r.id, r.name)));
            var dropdown = Ui.PlainChoices(new DropdownField(rules.Select(r => r.Item2).ToList(), Math.Max(0, rules.FindIndex(r => r.Item1 == m_Setup.RulesetId)))
            {
                name = "ruleset",
            }); // names from packages (#1051)
            dropdown.RegisterValueChangedCallback(_ =>
            {
                if (dropdown.index >= 0 && dropdown.index < rules.Count) ChooseRuleset(rules[dropdown.index].Item1);
            });
            List<string> names = dropdown.choices;
            // TRANSLATORS: The entry picked in the list of rulesets on the new-game page while the map's country is not known yet. Short text: keep the translation short too
            string byCountry = Translations.T("The country's own rules, if any");
            side.Add(dropdown);
            var imposed = Ui.Raw(string.Empty, "os-note");
            imposed.name = "ruleset-reason";
            side.Add(imposed);
            // The ruleset in the list and why it is there: the scenario's, the player's, or that of the map's country (#1795).
            m_ShowRules = () =>
            {
                bool scenario = m_Setup.Mode == GameMode.Scenario;
                ScenarioInfo chosen = SelectedScenario;
                string why = string.Empty;
                // TRANSLATORS: A label in the new game page. {0} is the ruleset id
                if (scenario) why = chosen != null ? Translations.T("Set by the scenario: {0}", chosen.RulesetId) : string.Empty;
                else
                {
                    string shown = ShownRuleset(out why, out bool open);
                    // An entry of its own while the country is not known, so that picking any ruleset, the last game's too, is a choice.
                    dropdown.choices = open ? names.Append(byCountry).ToList() : names;
                    dropdown.SetValueWithoutNotify(open ? byCountry : rules[Math.Max(0, rules.FindIndex(r => r.Item1 == shown))].Item2);
                }

                imposed.text = why;
                imposed.SetShown(why.Length > 0);
                ShowCityName(); // in the style of the ruleset's country
                m_ShowHazards?.Invoke(); // and the place's natural hazards
            };
            side.Add(Ui.Text("Country and local rules (election terms, taxes, land-use classes) are Lua rulesets from packages.", "os-note"));

            int community = (m_Setup.EnabledMods ?? new string[0]).Length;
            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("CONTENT", "os-h3"));
            side.Add(Ui.Raw(community == 0
                ? Translations.T("Only the game's own packages. Switch community packages on in Content.")
                // TRANSLATORS: A text in the new game page (element os-note). {0} is the community
                : Translations.T("{0} community packages switched on (see Content).", community), "os-note"));
            // What will load, grouped by category as on the Content page's tabs.
            var contentRow = Ui.Box("os-row", "os-wrap-items");
            string[] enabledMods = m_Setup.EnabledMods;
            foreach ((ModCategory category, int count) in s_Listings.Get("content:" + string.Join("\n", enabledMods ?? new string[0]),
                m_PackagesStamp, () => ContentByCategory(enabledMods)))
            {
                contentRow.Add(Ui.Raw($"{Translations.T(ModCategories.EnglishName(category))} {count}", "os-badge"));
            }

            side.Add(contentRow);

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("START DATE", "os-h3"));
            long sandboxStart = m_Setup.StartCalendarMs;
            var year = new IntegerField { value = GameCalendar.ToDate(m_Setup.StartCalendarMs).Year, name = "newgame.year" }; // named for scripted runs (#619)
            year.RegisterValueChangedCallback(e =>
            {
                if (m_Setup.Mode == GameMode.Sandbox)
                {
                    m_Setup.StartCalendarMs = sandboxStart = GameCalendar.ToMilliseconds(Mathf.Clamp(e.newValue, 1900, 2200), 1, 1, GameCalendar.NewGameStartHour);
                }
            });
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            side.Add(Ui.Field("Year", year));

            // A scenario sets its own ruleset, start date and money.
            m_ModeChanged = () =>
            {
                bool scenario = m_Setup.Mode == GameMode.Scenario;
                ScenarioInfo chosen = SelectedScenario;
                scenarioPanel.SetShown(scenario);
                dropdown.SetEnabled(!scenario);
                year.SetEnabled(!scenario);
                if (scenario && chosen != null)
                {
                    m_Setup.StartCalendarMs = chosen.StartCalendarMs ?? GameCalendar.DefaultStartMs;
                    m_Setup.StartMoneyCents = chosen.StartMoneyCents ?? -1;
                }
                else
                {
                    m_Setup.StartCalendarMs = sandboxStart;
                    m_Setup.StartMoneyCents = -1;
                }

                year.SetValueWithoutNotify(GameCalendar.ToDate(m_Setup.StartCalendarMs).Year);
                // A scenario may set its pace and construction speed too (#653); otherwise the player's choice stands.
                CalendarPace? setPace = scenario ? chosen?.Pace : null;
                ConstructionSpeed? setSpeed = scenario ? chosen?.ConstructionSpeed : null;
                m_Setup.Pace = setPace ?? m_SandboxPace;
                m_Setup.ConstructionSpeed = setSpeed ?? m_SandboxSpeed;
                pace.SetEnabled(setPace == null);
                construction.SetEnabled(setSpeed == null);
                (pace.userData as Action)?.Invoke();
                m_ShowPace?.Invoke();
                (construction.userData as Action)?.Invoke();
                m_StartMoneyRow?.SetEnabled(!(scenario && chosen?.StartMoneyCents != null));
                m_ShowDifficulty?.Invoke();
                m_RefreshScenarioList?.Invoke();
                m_ShowRules(); // and the city's name in the style of its country
                m_ShowModifiers?.Invoke(); // a scenario's own map is no generated one (#654)
                ShowNameCheck(); // a scenario with its own map does not use the name's map (issue #1222)
            };
            m_ModeChanged();
        }

        // Says the natural hazards of the chosen map again, where disasters are switched on (issue #1819).
        Action m_ShowHazards;

        /// <summary>The natural hazards of the map as chosen now, in words; empty when there is none to speak of.</summary>
        string HazardsHere()
        {
            switch (m_Source)
            {
                case Source.RealPlace:
                    return m_Picker == null ? string.Empty
                        : DescribeHazards(m_Picker.AreaLatitude, m_Picker.AreaLongitude);
                case Source.Generated:
                    return Core.Disasters.PlaceHazards.DescribeType(m_GenHazards, GeneratedWithoutSea());
                default:
                    return m_SelectedMap != null && m_SelectedMap.Definition.IsGeographic
                        ? DescribeHazards(m_SelectedMap.Definition.CentreLatitude, m_SelectedMap.Definition.CentreLongitude)
                        : string.Empty;
            }
        }

        /// <summary>A real place's hazards in words, by the rules a game started now would have; while its country is not known, those of the place alone.</summary>
        string DescribeHazards(double latitude, double longitude)
        {
            string country = MapCountry();
            Core.Disasters.EarthquakeRules rules = null;
            if (country != null) s_RulesetQuakes.TryGetValue(ShownRuleset(out _, out _), out rules);
            return Core.Disasters.PlaceHazards.Of(latitude, longitude, country)?.Describe(rules) ?? string.Empty;
        }

        /// <summary>Whether the generated map as chosen has no sea: no side of it is sea, or where the seed decides, the preview shows no water at all.</summary>
        bool GeneratedWithoutSea()
        {
            ProceduralSettings ground = GeneratedGround;
            return ground.Layout == MapLayout.Sides ? MapLayouts.SidesOf(ground, SideKind.Sea) == MapSides.None
                : m_Shown != null && m_Shown.Survey.DryShare >= 1.0;
        }

        // ---------- The rules of the map's country (#1795) ----------

        // Whether the player picked a ruleset on this visit; until then the map's country does, else the last game's stands.
        bool m_RulesetChosen;
        Action m_ShowRules;

        /// <summary>The player picks a ruleset ("package/ruleset"): it stands whatever map is picked next.</summary>
        public void ChooseRuleset(string rulesetId)
        {
            m_Setup.RulesetId = rulesetId;
            m_RulesetChosen = true;
            m_ShowRules?.Invoke();
        }

        /// <summary>The country a map folder was made with, or null. Settable for tests.</summary>
        public static Func<string, string> CountryOfMap = ReadCountry;

        static string ReadCountry(string folder)
        {
            try
            {
                return MapStorage.ReadTerritory(folder)?.Country;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                return null; // unreadable: the game reads it again when it opens the map
            }
        }

        /// <summary>The ISO 3166 code of the country the map picked now is in; empty for an invented map, null for a real place not known yet.</summary>
        string MapCountry()
        {
            string country = string.Empty;
            switch (m_Source)
            {
                case Source.Existing when m_SelectedMap != null && m_SelectedMap.Definition.IsGeographic:
                    country = CountryOfMap(m_SelectedMap.Folder);
                    break;
                case Source.RealPlace when m_Picker != null:
                    country = CountryOfMap(MapCreation.RealPlaceFolder(m_PlaceName?.value ?? string.Empty, CurrentRealPlace()));
                    if (m_NameCheck?.Verdict == Core.Terrain.Import.MapReuseVerdict.OtherPlace) country = null;
                    if (string.IsNullOrEmpty(country) && m_FoundCountry != null && m_FoundBounds != null &&
                        m_Picker.AreaLatitude >= m_FoundBounds[0] && m_Picker.AreaLatitude <= m_FoundBounds[1] &&
                        m_Picker.AreaLongitude >= m_FoundBounds[2] && m_Picker.AreaLongitude <= m_FoundBounds[3])
                    {
                        country = m_FoundCountry;
                    }

                    if (string.IsNullOrEmpty(country)) country = null;
                    break;
            }

            return country;
        }

        /// <summary>The rules of a country among those a game started now would load.</summary>
        Core.Regions.PlaceRuleset RulesOf(string country)
        {
            string[] enabled = m_Setup.EnabledMods ?? new string[0];
            Core.Regions.RegionKitCatalog kits = s_Listings.Get("region kits:" + string.Join("\n", enabled), m_PackagesStamp,
                () => FromPackages(enabled, packages => Core.Regions.RegionKitCatalog.Load(packages, null)));
            bool Loads(string ruleset)
            {
                string package = ruleset.Split('/')[0];
                return package.StartsWith(ModManifest.CorePrefix, StringComparison.Ordinal) || enabled.Contains(package);
            }

            return Core.Regions.PlaceRuleset.For(country, kits, s_Listings.Get("rulesets", m_PackagesStamp, FindRulesets)
                .Where(r => Loads(r.id)).Select(r => (r.id, s_RulesetCountries.TryGetValue(r.id, out string of) ? of : string.Empty)));
        }

        /// <summary>The ruleset a sandbox game started now would play by, and why when the player did not pick it; <paramref name="open"/> while the map's country, not known yet, may still bring others.</summary>
        string ShownRuleset(out string why, out bool open)
        {
            why = string.Empty;
            open = false;
            string last = string.IsNullOrEmpty(m_Setup.RulesetId) ? Rules.DefaultRulesetId : m_Setup.RulesetId;
            if (m_RulesetChosen) return last;
            string country = MapCountry();
            if (country == null)
            {
                open = true;
                // TRANSLATORS: Under the list of rulesets on the new-game page, for a real place whose map is not made yet.
                why = Translations.T("If the place's country has rules of its own, the game starts with them.");
                return last;
            }

            Core.Regions.PlaceRuleset place = RulesOf(country);
            if (place.Missing != null)
            {
                // TRANSLATORS: Under the list of rulesets on the new-game page. {0} is the id of a ruleset ("package/ruleset")
                why = Translations.T("The country's own rules ({0}) are not installed or are switched off.", place.Missing);
                return place.RulesetId ?? Rules.DefaultRulesetId;
            }

            if (place.RulesetId == null) return last;
            // TRANSLATORS: Under the list of rulesets on the new-game page. {0} is a country's two-letter code
            why = Translations.T("The rules of the map's country ({0}).", country);
            return place.RulesetId;
        }

        // ---------- World regions (#962) ----------

        // Which world region each country and place is in, read once from the core packages for the menu.
        static Core.Regions.RegionPlaces s_MenuPlaces;

        static Core.Regions.RegionPlaces MenuPlaces()
        {
            if (Core.Regions.RegionPlaces.Current.BoxCount > 0) return Core.Regions.RegionPlaces.Current;
            if (s_MenuPlaces != null) return s_MenuPlaces;
            var errors = new List<string>();
            try
            {
                List<ModPackage> installed = GameContent.FindInstalled(errors);
                s_MenuPlaces = Core.Regions.RegionPlaces.Load(installed.Where(p => p.Manifest.IsCore), errors);
            }
            catch (Exception e)
            {
                Debug.LogWarning("World regions for the new-game page: " + e.Message);
                s_MenuPlaces = new Core.Regions.RegionPlaces();
            }

            return s_MenuPlaces;
        }

        /// <summary>
        /// The world regions whose buildings and vehicles the game uses (#962): a tile each, picture first,
        /// the name on mouse-over. A real place's own regions are marked and always on; a sandbox game
        /// may add others, or every region; outside sandbox mode the place decides.
        /// </summary>
        void BuildRegions(VisualElement side)
        {
            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("WORLD REGIONS", "os-h3"));
            var tiles = Ui.Box("os-row");
            tiles.name = "newgame.regions"; tiles.style.flexWrap = Wrap.Wrap;
            side.Add(tiles);
            // TRANSLATORS: A checkbox in the new game page. Short text: keep the translation short too
            Toggle every = Ui.Checkbox("Every region", m_Setup.AllRegions);
            every.name = "newgame.regions.all";
            side.Add(every);
            Label note = Ui.Raw(string.Empty, "os-note");
            side.Add(note);

            var buttons = new List<(string id, Button button)>();
            foreach (string id in Core.Regions.WorldRegions.Ids)
            {
                string region = id;
                var button = new Button(() => ToggleRegion(region)) { name = "newgame.region." + region, tooltip = RegionConsole.Name(region) };
                button.AddToClassList("os-region-choice");
                var picture = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                button.Add(picture);
                var label = Ui.Raw(RegionConsole.Name(region), "os-dim");
                label.pickingMode = PickingMode.Ignore;
                button.Add(label);
                ShowRegionPicture(region, picture, label);
                buttons.Add((region, button));
                tiles.Add(button);
            }

            every.RegisterValueChangedCallback(e => { m_Setup.AllRegions = e.newValue; Refresh(); });

            void Refresh()
            {
                bool sandbox = m_Setup.Mode == GameMode.Sandbox;
                IReadOnlyList<string> place = PlaceRegions();
                foreach ((string id, Button button) in buttons)
                {
                    bool own = place.Contains(id);
                    bool picked = sandbox && (m_Setup.AllRegions || (m_Setup.ChosenRegions ?? Array.Empty<string>()).Contains(id));
                    button.EnableInClassList("os-selected", own || picked || (place.Count == 0 && !sandbox));
                    button.EnableInClassList("os-region-own", own);
                    button.SetEnabled(sandbox && !own && !m_Setup.AllRegions);
                }

                every.SetEnabled(sandbox);
                every.SetValueWithoutNotify(sandbox && m_Setup.AllRegions);
                note.text = !sandbox
                    ? Translations.T("The map's place decides which regions' buildings and vehicles grow; a sandbox game may add others.")
                    : place.Count > 0
                        // TRANSLATORS: A note in the new game page. {0} is a list of world regions
                        ? Translations.T("This place is in {0}. Pick other regions to add theirs.", string.Join(", ", place.Select(RegionConsole.Name)))
                        : Translations.T("A map with no country uses every region, unless its ruleset names some. Pick regions to add them on a real place.");
            }

            m_RefreshRegions = Refresh;
            Refresh();
            // The place moves with the picker and the tab; the mark follows.
            tiles.schedule.Execute(Refresh).Every(750);
        }

        Action m_RefreshRegions;

        void ToggleRegion(string region)
        {
            if (m_Setup.Mode != GameMode.Sandbox || m_Setup.AllRegions) return;
            var picks = new List<string>(m_Setup.ChosenRegions ?? Array.Empty<string>());
            if (!picks.Remove(region)) picks.Add(region);
            m_Setup.ChosenRegions = Core.Regions.WorldRegions.Ids.Where(picks.Contains).ToArray();
            m_RefreshRegions?.Invoke();
        }

        /// <summary>The regions of the real place the picker shows (none for a generated or an existing map).</summary>
        IReadOnlyList<string> PlaceRegions()
        {
            if (m_Source == Source.RealPlace && m_Picker != null)
            {
                return MenuPlaces().RegionsAt(m_Picker.AreaLatitude, m_Picker.AreaLongitude);
            }

            if (m_Source == Source.Existing && m_SelectedMap != null && m_SelectedMap.Definition.IsGeographic)
            {
                return MenuPlaces().RegionsAt(m_SelectedMap.Definition.CentreLatitude, m_SelectedMap.Definition.CentreLongitude);
            }

            return Array.Empty<string>();
        }

        /// <summary>The region kit's picture when its asset is loaded (after a game), else the name stays in sight.</summary>
        static void ShowRegionPicture(string region, Image picture, Label label)
        {
            string asset = Core.Regions.RegionKitCatalog.Current.PictureFor(region);
            picture.SetShown(false);
            if (string.IsNullOrEmpty(asset) || Core.Assets.AssetCatalog.Current.Find(asset) == null) return;
            void Put(Texture2D texture)
            {
                if (texture == null || texture == Presentation.Thumbnails.ThumbnailService.Placeholder) return;
                picture.image = texture;
                picture.SetShown(true);
                label.SetShown(false);
            }

            Action<Texture2D> ready = Put;
            Texture2D now = Presentation.Thumbnails.ThumbnailService.Request(asset, ready);
            if (now != null && now != Presentation.Thumbnails.ThumbnailService.Placeholder)
            {
                Presentation.Thumbnails.ThumbnailService.Cancel(asset, ready);
                Put(now);
                return;
            }

            picture.RegisterCallback<DetachFromPanelEvent>(_ => Presentation.Thumbnails.ThumbnailService.Cancel(asset, ready));
        }

        // ---------- State challenges (issue #651) ----------

        /// <summary>The "State challenges" row of the advanced settings: on by default; a scenario has them only if it asks.</summary>
        void BuildChallengeChoice(VisualElement side)
        {
            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("STATE CHALLENGES", "os-h3"));
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            VisualElement choice = Ui.Segmented(new List<(bool, string)> { (false, "Off"), (true, "On") },
                () => m_Setup.Challenges, v => m_Setup.Challenges = v);
            choice.name = "newgame.challenges"; // for scripted runs (#619)
            side.Add(choice);
            side.Add(Ui.Text("The state offers goals with a reward, a few times a year, on the goal card. A scenario has them only if it asks for them.", "os-note"));
        }

        // ---------- The mode cards (issue #644) ----------

        readonly List<(NewGameCard, VisualElement)> m_Cards = new List<(NewGameCard, VisualElement)>();

        /// <summary>The mode card chosen.</summary>
        public NewGameCard Card { get; private set; }

        void BuildModeCards(VisualElement side)
        {
            Card = m_Setup.Mode == GameMode.Scenario ? NewGameCard.Scenario : NewGameCard.Sandbox;
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            // The editor makes a new scenario (Sandbox) or edits an installed one.
            if (!m_Editor) AddModeCard(side, NewGameCard.Creative, "Creative", "Build freely: unlimited money and resources, instant construction and every asset at any date.");
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            AddModeCard(side, NewGameCard.Sandbox, "Sandbox", "Everything open and no objectives, on a budget.");
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            if (!m_Editor) AddModeCard(side, NewGameCard.Career, "Career", "Services and transport that open as the city grows.");
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            AddModeCard(side, NewGameCard.Scenario, "Scenario", "A starting point with objectives, from a package.");
            ShowCards();
        }

        void AddModeCard(VisualElement side, NewGameCard card, [Localised] string englishTitle, [Localised] string englishLine)
        {
            var box = Ui.Box("os-list-item", "os-col", "os-mode-card");
            box.AddToClassList("os-stretch");
            box.name = "mode-" + card.ToString().ToLowerInvariant();
            box.Add(Ui.Text(englishTitle, "os-list-item-title"));
            box.Add(Ui.Text(englishLine, "os-note"));
            box.SetEnabled(NewGameCards.IsAvailable(card));
            box.RegisterCallback<ClickEvent>(_ => ChooseCard(card));
            m_Cards.Add((card, box));
            side.Add(box);
        }

        /// <summary>Chooses a mode card, as a click on it does.</summary>
        public void ChooseCard(NewGameCard card)
        {
            NewGameCard chosen = NewGameCards.Choose(m_Setup, Card, card);
            if (chosen == Card) return;
            Card = chosen;
            if (chosen == NewGameCard.Scenario && SelectedScenario == null && m_Scenarios.Count > 0)
            {
                m_Setup.ScenarioId = m_Scenarios[0].FullId;
            }

            ShowCards();
            m_ShowCheats?.Invoke();
            m_ModeChanged?.Invoke();
        }

        void ShowCards()
        {
            foreach ((NewGameCard card, VisualElement box) in m_Cards) box.SetSelected(card == Card);
        }

        // ---------- The difficulty (issue #645) ----------

        // Writes the preset and its figures under the preset buttons.
        Action m_ShowDifficulty;

        // Puts the sliders and switches back to the setup's values after a preset.
        Action m_RefreshDifficultyControls;

        VisualElement m_StartMoneyRow;

        void BuildDifficultyChoice(VisualElement side)
        {
            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("DIFFICULTY", "os-h3"));
            VisualElement presets = Ui.Segmented(new List<(DifficultyPreset, string)>
                {
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    (DifficultyPreset.Relaxed, "Relaxed"),
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    (DifficultyPreset.Standard, "Standard"),
                    // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                    (DifficultyPreset.Hard, "Hard"),
                },
                () => Difficulty.Of(m_Setup), ChooseDifficulty);
            presets.name = "difficulty";
            // Each preset by name, for scripted runs (#619): difficulty.relaxed, difficulty.standard, difficulty.hard.
            string[] ids = { "relaxed", "standard", "hard" };
            for (int i = 0; i < presets.childCount && i < ids.Length; i++) presets[i].name = "difficulty." + ids[i];
            side.Add(presets);
            Label meaning = Ui.Raw(string.Empty, "os-note");
            meaning.name = "difficulty-meaning";
            side.Add(meaning);
            m_ShowDifficulty = () =>
            {
                (presets.userData as Action)?.Invoke();
                meaning.text = DifficultyMeaning(m_Setup);
            };
            m_ShowDifficulty();
        }

        /// <summary>Sets a preset's values, as its button does.</summary>
        public void ChooseDifficulty(DifficultyPreset preset)
        {
            Difficulty.Apply(m_Setup, preset);
            m_SandboxSpeed = m_Setup.ConstructionSpeed;
            m_RefreshDifficultyControls?.Invoke();
            m_ModeChanged?.Invoke(); // a scenario's own construction speed still wins
        }

        /// <summary>The difficulty's figures in words.</summary>
        static string DifficultyMeaning(GameSetup setup)
        {
            string disasters = setup.Disasters == DisasterSetting.On
                // TRANSLATORS: A text in the new game page. {0} is the to string
                ? Translations.T("disasters ×{0}", setup.DisasterFrequency.ToString("0.0", CultureInfo.InvariantCulture))
                // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
                : Translations.T("no disasters");
            // TRANSLATORS: A text in the new game page. {0} is the start money percent; {1} is the demand percent; {2} is the upkeep percent; {3} is the construction speed name; {4} is the disasters
            string figures = Translations.T("Start money {0} %, demand {1} %, upkeep {2} %, construction: {3}, {4}.",
                setup.StartMoneyPercent, setup.DemandPercent, setup.UpkeepPercent,
                GameFlow.ConstructionSpeedName(setup.ConstructionSpeed), disasters);
            return Difficulty.Of(setup) == DifficultyPreset.Custom ? Translations.T("Your own settings.") + " " + figures : figures;
        }

        /// <summary>A labelled percentage slider that moves in steps; it follows the presets. Returns its row.</summary>
        VisualElement AddPercentSlider(VisualElement parent, [Localised] string english, string name, int min, int max, int step,
            Func<int> get, Action<int> set)
        {
            var slider = new SliderInt(min, max) { name = name, fill = true };
            slider.AddToClassList("os-grow");
            var value = Ui.Raw(string.Empty, "os-dim");
            value.AddToClassList("os-slider-value");
            void Show()
            {
                slider.SetValueWithoutNotify(get());
                value.text = get() + " %";
            }

            slider.RegisterValueChangedCallback(e =>
            {
                set(Difficulty.Snap(e.newValue, min, max, step));
                Show();
                m_ShowDifficulty?.Invoke();
            });
            Show();
            m_RefreshDifficultyControls += Show;
            VisualElement row = Ui.Field(english, Ui.Box("os-row").With(slider, value));
            parent.Add(row);
            return row;
        }

        // ---------- The quick start (issue #636) ----------

        /// <summary>The tutorial the quick start plays; the first installed one when it is not there.</summary>
        public const string QuickStartTutorial = "core.tutorials/first-town";

        /// <summary>
        /// One click to a first city: a small generated map with its road to
        /// the outside, a planned starter area and the tutorial on
        /// (<see cref="GameSetup.QuickStart"/>). The player's remembered
        /// new-game choices are not changed. Returns false with reasons.
        /// </summary>
        public static bool QuickStart(List<string> errors)
        {
            TerrainMap map = null;
            try
            {
                GameSetup setup = GameSetup.QuickStart(UserSettings.Current.LastSetup);
                string stamp = PackagesStamp();
                // Listing the rulesets also finds each one's country, for the city's name.
                List<(string id, string name)> rulesets = s_Listings.Get("rulesets", stamp, FindRulesets);
                if (!rulesets.Any(r => r.id == setup.RulesetId)) setup.RulesetId = string.Empty;
                s_RulesetCountries.TryGetValue(string.IsNullOrEmpty(setup.RulesetId) ? Rules.DefaultRulesetId : setup.RulesetId, out string country);
                setup.CityName = s_Listings.Get("city names:" + string.Join("\n", setup.EnabledMods), stamp, () => LoadCityNames(setup.EnabledMods))
                    .Generate(country, setup.Seed, 0);

                map = MapCreation.Generate(DefaultGeneratedSide, DefaultGeneratedSide, 8f, setup.Seed, Core.Sky.ClimateCatalog.DefaultTypeId,
                    MenuLandforms(setup.EnabledMods));
                Core.Tutorials.TutorialCatalog tutorials = s_Listings.Get("tutorials", stamp, () => TutorialsPage.Installed(null));
                TutorialSession.Next = tutorials.Find(QuickStartTutorial) ?? tutorials.All.FirstOrDefault();
                // TRANSLATORS: A text in the new game page. {0} is the seed
                if (GameFlow.StartGame(setup, map, Translations.T("Generated map {0}", setup.Seed), errors)) return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                errors.Add(e.Message);
                map?.Dispose();
            }

            TutorialSession.Next = null;
            return false;
        }

        List<ScenarioInfo> m_Scenarios = new List<ScenarioInfo>();

        // Writes what the chosen pace means under the pace buttons.
        Action m_ShowPace;

        // The player's own pace and construction speed, kept while a scenario sets others.
        CalendarPace m_SandboxPace;
        ConstructionSpeed m_SandboxSpeed;
        Core.Tutorials.TutorialCatalog m_Tutorials = Core.Tutorials.TutorialCatalog.Empty;
        string m_TutorialId;

        /// <summary>The tutorial to play in the new city: none, or one of the installed packages' (docs/TUTORIALS.md).</summary>
        void BuildTutorialChoice(VisualElement side)
        {
            m_Tutorials = s_Listings.Get("tutorials", m_PackagesStamp, () => TutorialsPage.Installed(null));
            if (m_Tutorials.Count == 0)
            {
                m_TutorialId = null;
                return;
            }

            // TRANSLATORS: A label in the new game page (element os-h3). Short text: keep the translation short too
            side.Add(Ui.Text("TUTORIAL", "os-h3"));
            // TRANSLATORS: A text in the new game page. Short text: keep the translation short too
            var choices = new List<(string id, string name)> { (null, Translations.T("None")) };
            choices.AddRange(m_Tutorials.All.Select(t => (t.FullId, Translations.TP(t.PackageId, t.Name))));
            int chosen = Math.Max(0, choices.FindIndex(c => c.id == m_TutorialId));
            m_TutorialId = choices[chosen].id;
            var dropdown = Ui.PlainChoices(new DropdownField(choices.Select(c => c.name).ToList(), chosen) { name = "tutorial" }); // names from packages (#1051)
            dropdown.RegisterValueChangedCallback(_ => m_TutorialId = choices[dropdown.index].id);
            side.Add(dropdown);
            side.Add(Ui.Text("A guide that walks you through your first steps in the new city. The Tutorials page in the main menu shows how far you got.", "os-note"));
        }
        Action m_ModeChanged;
        Action m_RefreshScenarioList;

        ScenarioInfo SelectedScenario => m_Scenarios.FirstOrDefault(s => s.FullId == m_Setup.ScenarioId);

        /// <summary>
        /// The installed scenarios as picture tiles (#652): each scenario's own
        /// picture, else its map's layout; the name, region, length and goals on
        /// mouse-over. Under the tiles, the chosen one's description, facts and
        /// objectives.
        /// </summary>
        void BuildScenarioList(VisualElement panel)
        {
            if (m_Scenarios.Count == 0)
            {
                panel.Add(Ui.Text("No scenarios are installed yet. Scenarios come from packages, with a starting point and objectives.", "os-note"));
                return;
            }

            var tiles = Ui.Box("os-scenario-tiles");
            panel.Add(tiles);
            var details = new List<(ScenarioInfo, VisualElement, VisualElement)>();
            foreach (ScenarioInfo info in m_Scenarios)
            {
                ScenarioInfo s = info;
                var tile = Ui.Box("os-scenario-tile");
                tile.name = "scenario-" + s.FullId.Replace('/', '-');
                tile.tooltip = ScenarioTooltip(s);
                var picture = Ui.Box("os-scenario-picture");
                picture.pickingMode = PickingMode.Ignore;
                Texture2D texture = ScenarioPicture(s);
                if (texture != null) picture.style.backgroundImage = new StyleBackground(texture);
                else picture.Add(new Icon(s.HasCity ? IconKind.Building : IconKind.Mountain).Classes("os-icon"));
                tile.Add(picture);
                tile.RegisterCallback<ClickEvent>(_ =>
                {
                    m_Setup.ScenarioId = s.FullId;
                    m_ModeChanged?.Invoke();
                });
                tiles.Add(tile);

                VisualElement card = ScenarioDetails(s);
                panel.Add(card);
                details.Add((s, tile, card));
            }

            m_RefreshScenarioList = () =>
            {
                foreach ((ScenarioInfo s, VisualElement tile, VisualElement card) in details)
                {
                    bool selected = s.FullId == m_Setup.ScenarioId;
                    tile.SetSelected(selected);
                    card.SetShown(selected);
                }
            };
        }

        /// <summary>A scenario's tile on mouse-over: its name, region and length, then its goals (the optional ones marked).</summary>
        static string ScenarioTooltip(ScenarioInfo s)
        {
            var lines = new List<string> { Translations.TP(s.PackageId, s.Name) };
            var facts = new List<string>();
            if (!string.IsNullOrEmpty(s.Region)) facts.Add(Translations.TP(s.PackageId, s.Region));
            if (s.Hours is double hours)
            {
                facts.Add(hours < 1
                    // TRANSLATORS: A text in the new game page. {0} is the card speed
                    ? Translations.T("about half an hour at {0}×", Core.Rules.ScenarioLength.CardSpeed)
                    // TRANSLATORS: A text in the new game page. {0} is the count; {1} is a value
                    : Translations.N((int)hours, "about {0} hour at {1}×", "about {0} hours at {1}×", (int)hours, Core.Rules.ScenarioLength.CardSpeed));
            }

            if (facts.Count > 0) lines.Add(string.Join(" · ", facts));
            foreach ((string text, bool optional) in s.Objectives)
            {
                string goal = Translations.TP(s.PackageId, text);
                // TRANSLATORS: "◦ {0} (optional)": A text in the new game page. {0} is the goal | "• {0}": A text in the new game page. {0} is the goal
                lines.Add(optional ? Translations.T("◦ {0} (optional)", goal) : Translations.T("• {0}", goal));
            }

            return string.Join("\n", lines);
        }

        /// <summary>The chosen scenario's card under the tiles: name, description, start, rules and objectives.</summary>
        static VisualElement ScenarioDetails(ScenarioInfo s)
        {
            var card = Ui.Box("os-list-item", "os-col");
            card.AddToClassList("os-stretch");
            card.Add(Ui.Raw(Translations.TP(s.PackageId, s.Name), "os-list-item-title")); // its own translations first (#821)
            if (!string.IsNullOrEmpty(s.Description))
            {
                card.Add(Ui.Raw(Translations.TP(s.PackageId, s.Description), "os-note"));
            }

            var facts = Ui.Box("os-row");
            facts.AddToClassList("os-wrap-items");
            if (s.StartCalendarMs.HasValue)
            {
                facts.Add(Fact(IconKind.Calendar, GameDates.Day(s.StartCalendarMs.Value)));
            }

            if (s.StartMoneyCents.HasValue)
            {
                facts.Add(Fact(IconKind.Money, DisplayUnits.Money(s.StartMoneyCents.Value / 100.0)));
            }

            facts.Add(Fact(IconKind.Politics, s.RulesetId));
            if (s.Pace.HasValue)
            {
                facts.Add(Fact(IconKind.Pace, GameFlow.PaceName(s.Pace.Value)));
            }

            if (s.ConstructionSpeed.HasValue)
            {
                // TRANSLATORS: A text in the new game page, beside the building icon. {0} is the construction speed name
                facts.Add(Fact(IconKind.Building, Translations.T("Construction: {0}", GameFlow.ConstructionSpeedName(s.ConstructionSpeed.Value))));
            }

            if (s.HasMap)
            {
                facts.Add(Fact(s.HasCity ? IconKind.Building : IconKind.Mountain,
                    // TRANSLATORS: A text in the new game page, beside the building icon. Short text: keep the translation short too
                    s.HasCity ? Translations.T("Own map and city") : Translations.T("Own map")));
            }

            card.Add(facts);
            foreach ((string text, bool optional) in s.Objectives)
            {
                var row = Ui.Box("os-row");
                row.Add(new Icon(optional ? IconKind.Info : IconKind.Notable).Classes("os-icon-sm", "os-lead"));
                Label label = Ui.Raw(Translations.TP(s.PackageId, text), "os-note");
                label.AddToClassList("os-shrink");
                row.Add(label);
                card.Add(row);
            }

            return card;
        }

        /// <summary>Pictures of the scenarios, by full id and what they were made from; kept while the game runs, as few as the scenarios.</summary>
        static readonly Dictionary<string, Texture2D> s_ScenarioPictures = new Dictionary<string, Texture2D>();

        /// <summary>
        /// A scenario's picture: its own PNG, else a picture of its map's
        /// layout (a generated map's sides, water and mountains), else null.
        /// </summary>
        static Texture2D ScenarioPicture(ScenarioInfo s)
        {
            string key = s.FullId + "|" + (s.Picture?.Length ?? 0) + "|" + (s.MapDescription?.Length ?? 0);
            if (s_ScenarioPictures.TryGetValue(key, out Texture2D cached) && cached != null) return cached;
            Texture2D texture = null;
            if (s.Picture != null)
            {
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Scenario " + s.FullId, wrapMode = TextureWrapMode.Clamp };
                if (!texture.LoadImage(s.Picture, true))
                {
                    DropPicture(texture);
                    texture = null;
                }
            }

            if (texture == null && MapLayoutOf(s.MapDescription) is ProceduralSettings settings)
            {
                texture = MapCreation.PreviewTexture(MapCreation.LayoutPicture(settings, 64));
            }

            if (texture != null) s_ScenarioPictures[key] = texture;
            return texture;
        }

        [Serializable]
        sealed class MapJsonLayout
        {
            public string Source;
            public ProceduralSettings Procedural;
        }

        /// <summary>A generated map's settings from its <c>map.json</c> text, or null for any other map or bad text.</summary>
        static ProceduralSettings? MapLayoutOf(string mapJson)
        {
            if (string.IsNullOrEmpty(mapJson)) return null;
            try
            {
                MapJsonLayout map = JsonUtility.FromJson<MapJsonLayout>(mapJson);
                return map != null && map.Source == "procedural" ? map.Procedural : (ProceduralSettings?)null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        static VisualElement Fact(IconKind icon, string text)
        {
            var fact = Ui.Box("os-row");
            fact.AddToClassList("os-fact");
            fact.Add(new Icon(icon).Classes("os-icon-sm", "os-lead-sm"));
            fact.Add(Ui.Raw(text, "os-small", "os-dim"));
            return fact;
        }

        static void AddSide(VisualElement parent, [Localised] string english, Func<TrafficSide> get, Action<TrafficSide> set)
        {
            // TRANSLATORS: "Left": A text in the new game page. Short text: keep the translation short too | "Right": A text in the new game page. Short text: keep the translation short too
            parent.Add(Ui.Field(english, Ui.ToggleGroup(new List<(TrafficSide, string)> { (TrafficSide.Left, "Left"), (TrafficSide.Right, "Right") }, get, set)));
        }

        /// <summary>
        /// Packages a game started now would load (the game's own and the
        /// switched-on community ones, newest version each), counted per
        /// category in tab order.
        /// </summary>
        static List<(ModCategory Category, int Count)> ContentByCategory(string[] enabledMods)
        {
            var enabled = new HashSet<string>(enabledMods ?? new string[0]);
            List<ModPackage> installed = GameContent.FindInstalled(new List<string>());
            try
            {
                return ModCategories.Count(
                    installed.Where(p => p.Manifest.IsCore || enabled.Contains(p.Id)).GroupBy(p => p.Id)
                        .Select(g => g.OrderByDescending(p => p.Version).First()),
                    ModCategories.Of);
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }
        }

        static string PackagesStamp() => PackageListingCache.FolderStamp(ModPaths.BasePackagesFolder, ModPaths.UserModsFolder);

        /// <summary>The packages' maps, read again when the package folders changed or an unpacked map is gone.</summary>
        List<MapListing> PackagedMaps()
        {
            m_PackagesStamp = PackagesStamp();
            List<MapListing> maps = s_Listings.Get("maps", m_PackagesStamp, MapCreation.ListPackaged);
            if (maps.Any(m => !Directory.Exists(m.Folder)))
            {
                s_Listings.Clear();
                maps = s_Listings.Get("maps", m_PackagesStamp, MapCreation.ListPackaged);
            }

            return maps;
        }

        static List<(string id, string name)> FindRulesets()
        {
            var found = new List<(string, string)>();
            var errors = new List<string>();
            List<ModPackage> installed = GameContent.FindInstalled(errors);
            try
            {
                SimClock clock = SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);
                foreach (Ruleset r in Ruleset.LoadAll(installed, clock, errors))
                {
                    found.Add((r.FullId, $"{r.Name} ({r.FullId})"));
                    s_RulesetCountries[r.FullId] = r.Country;
                    s_RulesetQuakes.Remove(r.FullId);
                    if (r.Earthquakes?.Clone() is { } quakes)
                    {
                        quakes.Country = r.Country ?? string.Empty; // as Rules sets it when the game starts
                        s_RulesetQuakes[r.FullId] = quakes;
                    }

                    r.Dispose();
                }
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }

            return found;
        }

        // ---------- Start ----------

        /// <summary>Presses Start, for scripted checks (the -osuistart switch).</summary>
        public void PressStart() => StartGame();

        void StartGame()
        {
            m_Error.text = string.Empty;
            m_Settings.LastSetup = m_Setup.Clone();
            m_Settings.LastSetup.Pace = m_SandboxPace; // a scenario's own are not the player's choice
            m_Settings.LastSetup.ConstructionSpeed = m_SandboxSpeed;
            m_Settings.LastGround = m_GenGround;
            if (m_Source == Source.Generated)
            {
                m_Settings.LastGeneratedWidth = m_GenWidth;
                m_Settings.LastGeneratedLength = m_GenLength;
                m_Settings.LastGeneratedClimate = m_GenClimate;
                m_Settings.LastGeneratedHazards = m_GenHazards;
                m_Settings.LastCellSize = m_CellSize;
            }

            m_Settings.Save();
            GameSetup setup = m_Setup.Clone();
            if (setup.Mode == GameMode.Scenario && SelectedScenario == null)
            {
                m_Error.text = Translations.T("Pick a scenario first.");
                return;
            }

            if (setup.Mode == GameMode.Sandbox)
            {
                setup.ScenarioId = string.Empty;
            }
            else if (m_Editor)
            {
                // The editor opens a scenario without starting it, so its ruleset comes from here.
                setup.RulesetId = SelectedScenario.RulesetId;
            }

            // The editor's author works at the rules' own figures, whatever the last game's difficulty (#645).
            if (m_Editor) setup.StartMoneyPercent = setup.DemandPercent = setup.UpkeepPercent = Difficulty.Usual;

            setup.EnabledMods = m_Settings.LastSetup.EnabledMods ?? new string[0];
            // The import option is shown on the real-place tab only.
            if (m_Source != Source.RealPlace) setup.ImportExistingCity = false;
            // A generated map's city has the name in the field (#626); a real or existing map's goes by the map's.
            setup.CityName = m_Source == Source.Generated ? ShownCityName() : string.Empty;

            if (setup.Mode == GameMode.Scenario && SelectedScenario.HasMap)
            {
                // The scenario brings its map (and maybe its city): GameFlow opens it, the tabs' choice is not used.
                setup.ImportExistingCity = false;
                Launch(setup, null, null);
                return;
            }

            try
            {
                switch (m_Source)
                {
                    case Source.RealPlace:
                        StartRealPlace(setup);
                        break;
                    case Source.Generated:
                    {
                        ProceduralSettings ground = GeneratedGround;
                        ground.Seed = setup.Seed;
                        TerrainMap map = MapCreation.Generate(m_GenWidth, m_GenLength, m_CellSize, ground, m_GenClimate, MenuLandforms(setup.EnabledMods), m_GenHazards);
                        // TRANSLATORS: A text in the new game page. {0} is the seed
                        Launch(setup, map, Translations.T("Generated map {0}", setup.Seed));
                        break;
                    }

                    default:
                    {
                        if (m_SelectedMap == null)
                        {
                            m_Error.text = Translations.T("Pick a map first.");
                            return;
                        }

                        TerrainMap map = MapStorage.Load(m_SelectedMap.Folder, out string name);
                        Launch(setup, map, name, m_SelectedMap.Folder);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                // TRANSLATORS: A label in the new game page. {0} is the message
                m_Error.text = Translations.T("Could not start: {0}", e.Message);
            }
        }

        void Launch(GameSetup setup, TerrainMap map, string name, string folder = null)
        {
            var errors = new List<string>();
            // Nobody picked rules: those of the map's country, where it has any, before the last game's (#1795).
            if (setup.Mode == GameMode.Sandbox && !m_RulesetChosen && map?.Territory != null)
            {
                Core.Regions.PlaceRuleset place = RulesOf(map.Territory.Country);
                if (place.RulesetId != null || place.Missing != null) setup.RulesetId = string.Empty;
            }

            // The city's tutorial panel takes it when the city opens (never in the editor).
            Core.Tutorials.Tutorial tutorial = m_Editor ? null : m_Tutorials.Find(m_TutorialId);
            TutorialSession.Next = tutorial;
            if (!GameFlow.StartGame(setup, map, name, errors, folder, m_Editor))
            {
                TutorialSession.Next = null;
                // TRANSLATORS: A label in the new game page. {0} is a list of names, joined with commas
                m_Error.text = Translations.T("Could not start: {0}", string.Join(" ", errors));
            }
        }

        void StartRealPlace(GameSetup setup)
        {
            // Never the map of another place under the same name (issue #1222): checked now, as the folder may have changed.
            Core.Terrain.Import.RealPlaceRequest request = CurrentRealPlace();
            m_NameCheck = MapCreation.CheckRealPlace(m_PlaceName.value, request);
            ShowNameCheck();
            if (m_NameCheck.Verdict == Core.Terrain.Import.MapReuseVerdict.OtherPlace)
            {
                return; // the reason and the free name are beside Start
            }

            var job = new MapCreation.RealPlaceJob(m_PlaceName.value, request.Latitude, request.Longitude,
                request.Width, request.Length, request.CellSize, m_IncludeWater, m_IncludeLandUse);
            if (job.Done && job.Error == null)
            {
                Launch(setup, job.Open(out string name), name, job.OutputFolder);
                return;
            }

            VisualElement host = m_ModalHost();
            var backdrop = Ui.Box("os-modal-backdrop");
            var modal = Ui.Box("os-panel", "os-modal");
            // TRANSLATORS: A text in the new game page (element os-h2). {0} is a name (of the job)
            modal.Add(Ui.Raw(Translations.T("Building {0}", job.Name), "os-h2"));
            modal.Add(Ui.Text("The first time a place is used, its elevation and water are downloaded and imported. This can take a few minutes for a large area; after that the map opens at once.", "os-note"));
            var progress = new ProgressBar { lowValue = 0f, highValue = 1f };
            progress.AddToClassList("os-build-progress");
            // TRANSLATORS: A text in the new game page (element os-dim). Short text: keep the translation short too
            var message = Ui.Raw(Translations.T("Starting…"), "os-dim", "os-small");
            message.AddToClassList("os-wrap");
            // TRANSLATORS: A button label in the new game page. Short text: keep the translation short too
            var cancel = Ui.Button("Cancel", () => job.Cancel());
            modal.Add(progress);
            modal.Add(message);
            modal.Add(LoadingTipsHud.WhileBuilding(setup)); // tips about the choices while waiting (#646)
            modal.Add(Ui.Box("os-footer").With(cancel));
            backdrop.Add(modal);
            host.Add(backdrop);

            IVisualElementScheduledItem poll = null;
            bool shownWait = false;
            poll = backdrop.schedule.Execute(() =>
            {
                job.Pump(m => message.text = Translations.T(m));
                // Busy OpenStreetMap servers (issue #1082): the wait counts down here; Cancel still stops it.
                int wait = job.WaitSeconds;
                if (wait > 0)
                {
                    // TRANSLATORS: A label in the new game page. {0} is the count
                    message.text = Translations.N(wait, "OpenStreetMap is busy, trying again in {0} second", "OpenStreetMap is busy, trying again in {0} seconds");
                }
                else if (shownWait)
                {
                    // TRANSLATORS: A label in the new game page. Short text: keep the translation short too
                    message.text = string.IsNullOrEmpty(job.LastMessage) ? Translations.T("Starting…") : Translations.T(job.LastMessage);
                }

                shownWait = wait > 0;
                progress.value = job.Progress;
                progress.title = $"{job.Progress * 100f:0}%";
                if (!job.Done)
                {
                    return;
                }

                poll.Pause();
                backdrop.RemoveFromHierarchy();
                if (job.Cancelled)
                {
                    m_Error.text = Translations.T("Cancelled. What was already downloaded is kept for next time.");
                }
                else if (job.Error is Core.Terrain.Import.OsmRefusedException refused)
                {
                    // Banned (issue #1099): say so plainly, with the server's own words.
                    Debug.LogWarning(job.Error.Message);
                    // TRANSLATORS: A label in the new game page. {0} is the reason
                    m_Error.text = Translations.T("OpenStreetMap servers refuse downloads from this computer: {0}", refused.Reason);
                }
                else if (job.Error is Core.Terrain.Import.GeofabrikUnavailableException noExtract)
                {
                    // The region's OpenStreetMap file could not be downloaded (issue #1099).
                    Debug.LogWarning(job.Error.Message);
                    // TRANSLATORS: A label in the new game page. {0} is the detail
                    m_Error.text = Translations.T("Could not download this place's OpenStreetMap data ({0}). Check the internet connection and try again: what was downloaded is kept.", noExtract.Detail);
                }
                else if (job.Error is Core.Terrain.Import.OverpassUnavailableException)
                {
                    // Every server refused (issue #1082): the squares downloaded so far are cached, the next try carries on.
                    Debug.LogWarning(job.Error.Message);
                    m_Error.text = Translations.T("OpenStreetMap is too busy just now. What was downloaded is kept: try again in a few minutes to carry on.");
                }
                else if (job.Error != null)
                {
                    Debug.LogException(job.Error);
                    // TRANSLATORS: A label in the new game page. {0} is the message
                    m_Error.text = Translations.T("Could not build the map: {0}", job.Error.Message);
                }
                else
                {
                    Launch(setup, job.Open(out string name), name, job.OutputFolder);
                }
            }).Every(100);
        }
    }
}
