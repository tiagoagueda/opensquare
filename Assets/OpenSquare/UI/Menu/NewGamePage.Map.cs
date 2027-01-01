using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The New game page's look at a generated map before it is played (issue #1822): the picture with its road, what the
    /// map offers a town under it, a note beside Start on a poor map, dice that pass over such seeds, the seeds before,
    /// and the map as a code to share.
    /// </summary>
    public sealed partial class NewGamePage
    {
        readonly LatestJob<MapPreview> m_PreviewJob = new LatestJob<MapPreview>();
        readonly LatestJob<OutsideRoadPlan> m_RoadJob = new LatestJob<OutsideRoadPlan>();
        readonly LatestJob<uint> m_DiceJob = new LatestJob<uint>();
        readonly Stack<uint> m_EarlierSeeds = new Stack<uint>();
        MapPreview m_Shown; // whose picture is on the page
        VisualElement m_GeneratedBody, m_MapFacts;
        IntegerField m_SeedField;
        Button m_Dice, m_EarlierSeed;
        bool m_RollAgain; // the choices changed during a roll: it starts again with the next picture
        VisualElement m_EnlargedPanel; // over the page, while the picture is enlarged
        Image m_Enlarged;
        Label m_MapNote;

        // The generator of the map: today's, or that of a pasted code.
        int m_GenShape = ProceduralSettings.CurrentShape;

        /// <summary>The generated map as chosen, to share or keep.</summary>
        public MapCode GeneratedCode => new MapCode { Width = m_GenWidth, Length = m_GenLength, CellSize = m_CellSize, Ground = GeneratedGround, Climate = m_GenClimate, Hazards = m_GenHazards };

        /// <summary>The seed, with the dice, the seeds before, the map's code and the way back to the usual ground.</summary>
        VisualElement SeedRow(IntegerField seed)
        {
            m_SeedField = seed;
            // TRANSLATORS: mouse-over of the dice button on the new-game page: rolls another number for the map, so another map is made.
            m_Dice = Ui.IconButton(IconKind.Dice, "Another seed", RollSeed);
            m_Dice.name = "newgame.seed-roll";
            // TRANSLATORS: mouse-over of a button beside the dice on the new-game page: goes back to the seed the map had before.
            m_EarlierSeed = Ui.IconButton(IconKind.Restore, "The seed before", EarlierSeed);
            m_EarlierSeed.name = "newgame.seed-before";
            m_EarlierSeed.SetEnabled(m_EarlierSeeds.Count > 0);
            // TRANSLATORS: mouse-over of a button on the new-game page: puts a short text on the clipboard that makes the same generated map on another computer.
            Button copy = Ui.IconButton(IconKind.CopyDay, "Copy the code of this map", () => GUIUtility.systemCopyBuffer = GeneratedCode.ToString());
            copy.name = "newgame.map-copy";
            // TRANSLATORS: A button label in the new game page. Short text: keep the translation short too
            Button paste = Ui.Button("Paste", () => PasteMap(GUIUtility.systemCopyBuffer));
            paste.name = "newgame.map-paste";
            // TRANSLATORS: mouse-over of the Paste button beside a generated map's seed: the code is a short text copied from another player's or an earlier map.
            paste.tooltip = Translations.T("Makes the map of a code you copied.");
            // TRANSLATORS: mouse-over of a button on the new-game page: puts a generated map's size, climate, water, hills and other choices back to the usual ones. The seed stays.
            Button usual = Ui.IconButton(IconKind.ResetView, "Back to the usual size, climate and land", UsualMap);
            usual.name = "newgame.map-reset";
            seed.AddToClassList("os-grow");
            return Ui.Box("os-row", "os-seed-row").With(seed, m_Dice, m_EarlierSeed, copy, paste, usual);
        }

        /// <summary>Rolls for another map, passing over those with no room for a town or no road out.</summary>
        public void RollSeed()
        {
            m_RollAgain = false;
            uint first = (uint)UnityEngine.Random.Range(1, int.MaxValue);
            float width = m_GenWidth, length = m_GenLength, cell = m_CellSize;
            ProceduralSettings ground = GeneratedGround;
            LandformSet landforms = LandformSet.ForNewMap(ground, m_GenClimate, MenuLandforms(m_Setup.EnabledMods));
            m_DiceJob.Run(cancel => MapPreview.RollSeed(first, width, length, cell, ground, landforms, cancel));
            m_Dice.SetEnabled(false); // until it has one: a large map takes some seconds
        }

        /// <summary>Whether the dice are still looking for a seed.</summary>
        public bool Rolling => m_DiceJob.Pending;

        // A choice changed: the seed being looked for was checked on the ground as it was, so the roll starts again.
        void HoldDice()
        {
            if (!m_DiceJob.Pending) return;
            m_DiceJob.Cancel();
            m_RollAgain = true;
        }

        void StopDice()
        {
            m_RollAgain = false;
            m_DiceJob.Cancel();
            m_Dice?.SetEnabled(true);
        }

        void EarlierSeed()
        {
            if (m_EarlierSeeds.Count > 0) ShowSeed(m_EarlierSeeds.Pop());
        }

        // Puts a seed in the field; the field's own callback does the rest.
        void ShowSeed(uint seed)
        {
            StopDice();
            m_Setup.Seed = seed; // the field tells of a change only while the page is on the screen
            m_SeedField.value = (int)seed;
            m_EarlierSeed.SetEnabled(m_EarlierSeeds.Count > 0);
        }

        /// <summary>Takes the map of a copied code; a text that is none changes nothing and says so beside Start.</summary>
        public void PasteMap(string text)
        {
            MapCode code = MapCode.Read(text);
            m_Error.text = code == null ? Translations.T("The copied text is not the code of a map.") : string.Empty;
            if (code == null) return;
            if (code.Ground.Seed != m_Setup.Seed) m_EarlierSeeds.Push(m_Setup.Seed);
            m_Setup.Seed = code.Ground.Seed;
            m_GenGround = code.Ground;
            m_GenShape = code.Ground.Shape;
            m_GenWidth = code.Width;
            m_GenLength = code.Length;
            m_GenClimate = code.Climate;
            m_GenHazards = code.Hazards;
            m_CellSize = code.CellSize;
            StopDice(); // the code's seed is the one wanted
            if (IslandChosen && !GoalModifiers.IsIsland(code.Ground))
            {
                // The rule would put the sea round the copied map, and it would be another map.
                ToggleModifier(GoalModifiers.Island);
                // TRANSLATORS: Beside Start on the new-game page, after a map's code was pasted. {0} is the name of a challenge rule, "Island without bridges".
                m_Error.text = Translations.T("{0} is switched off: the copied map is no island.", Translations.T(GoalModifiers.All().Find(m => m.Id == GoalModifiers.Island).Name));
            }

            BuildGeneratedAgain();
        }

        /// <summary>Puts the size, the climate and the ground back to what a first game is offered; the seed stays.</summary>
        public void UsualMap()
        {
            m_GenGround = ProceduralSettings.PageDefault(0);
            m_GenShape = ProceduralSettings.CurrentShape;
            m_GenWidth = m_GenLength = DefaultGeneratedSide;
            m_GenClimate = Core.Sky.ClimateCatalog.DefaultTypeId;
            m_GenHazards = Core.Disasters.PlaceHazards.UsualId;
            m_CellSize = 8f;
            BuildGeneratedAgain();
        }

        void BuildGeneratedAgain()
        {
            if (m_Source != Source.Generated || m_GeneratedBody == null) return;
            bool rolling = m_DiceJob.Pending || m_RollAgain;
            StopDice();
            m_GeneratedBody.Clear();
            BuildGenerated(m_GeneratedBody);
            m_ShowHazards?.Invoke(); // the code's, or the usual ones
            if (rolling) RollSeed();
        }

        // ---------- The picture ----------

        /// <summary>Asks for the preview of the choices as they are, computed off the main thread (issue #815).</summary>
        public void UpdatePreview()
        {
            if (m_RollAgain) RollSeed();
            float width = m_GenWidth, length = m_GenLength, cell = m_CellSize;
            string climate = m_GenClimate;
            ProceduralSettings ground = GeneratedGround;
            LandformSet landforms = LandformSet.ForNewMap(ground, climate, MenuLandforms(m_Setup.EnabledMods));
            m_RoadJob.Cancel();
            m_PreviewJob.Run(cancel => MapPreview.Make(width, length, cell, ground, climate, landforms, MapPreview.PageSide, cancel));
        }

        /// <summary>Shows what the workers have ready: a rolled seed, the picture, the road.</summary>
        public void TakePreview() => TakePreview(m_Preview);

        void TakePreview(Image preview)
        {
            if (preview != m_Preview) return;
            if (m_DiceJob.TryTake(out uint rolled, out Exception error))
            {
                m_Dice.SetEnabled(true);
                if (error != null) Debug.LogException(error);
                else
                {
                    m_EarlierSeeds.Push(m_Setup.Seed);
                    ShowSeed(rolled);
                }
            }

            if (m_PreviewJob.TryTake(out MapPreview made, out error))
            {
                if (error != null) Debug.LogException(error);
                else
                {
                    m_Shown = made;
                    ShowPicture(made.Image);
                    m_ShowHazards?.Invoke(); // whether it has a sea for storm surges
                    m_RoadJob.Run(made.FindRoad);
                    ShowMapFacts();
                }
            }

            if (m_RoadJob.TryTake(out OutsideRoadPlan road, out error))
            {
                if (error != null) Debug.LogException(error);
                else if (m_Shown != null)
                {
                    m_Shown.Survey.SetRoad(road != null);
                    if (road != null) ShowPicture(m_Shown.WithRoad(road));
                    ShowMapFacts();
                }
            }
        }

        void ShowPicture(MapCreation.PreviewImage image)
        {
            DestroyPreview();
            m_PreviewTexture = MapCreation.PreviewTexture(image);
            m_Preview.image = m_PreviewTexture;
            if (m_Enlarged != null) m_Enlarged.image = m_PreviewTexture;
        }

        void DestroyPreview()
        {
            if (m_PreviewTexture == null) return;
            DropPicture(m_PreviewTexture);
            m_PreviewTexture = null;
        }

        // Leaving the tab or the page: the next visit computes it all again.
        void ForgetPreview()
        {
            m_PreviewJob.Cancel();
            m_RoadJob.Cancel();
            StopDice();
            m_Shown = null;
            ClosePicture();
            DestroyPreview();
            ShowMapFacts();
        }

        // ---------- What the map offers ----------

        /// <summary>The row under the picture: how much is dry land, how much of it level, and whether a road leads out. Pictures and figures; the names on mouse-over.</summary>
        VisualElement MapFacts()
        {
            m_MapFacts = Ui.Box("os-row", "os-map-facts");
            m_MapFacts.name = "newgame.map-facts";
            return m_MapFacts;
        }

        void ShowMapFacts()
        {
            ShowMapNote();
            if (m_MapFacts == null) return;
            m_MapFacts.Clear();
            MapSurvey survey = m_Shown?.Survey;
            if (survey == null) return;

            VisualElement Fact(IconKind icon, string value, string tooltip)
            {
                VisualElement fact = Ui.Box("os-row", "os-map-fact").With(new Icon(icon), Ui.Raw(value, "os-dim"));
                fact.tooltip = tooltip;
                return fact;
            }

            string Share(double share) => Mathf.RoundToInt((float)share * 100f) + " %";
            // TRANSLATORS: mouse-over of a percentage under the picture of a generated map: how much of the map is not water.
            m_MapFacts.Add(Fact(IconKind.LandUse, Share(survey.DryShare), Translations.T("Dry land")));
            // TRANSLATORS: mouse-over of a percentage under the picture of a generated map: how much of the map is land that is flat enough to build anything on.
            m_MapFacts.Add(Fact(IconKind.Flatten, Share(survey.LevelShare), Translations.T("Land level enough for every kind of building")));
            if (survey.RoadOut == null) return; // still looked for
            VisualElement road = Ui.Box("os-row", "os-map-fact").With(new Icon(IconKind.Road), new Icon(survey.RoadOut.Value ? IconKind.Check : IconKind.Close));
            road.tooltip = survey.RoadOut.Value ? Translations.T("A main road leads out of the map") : Translations.T("No road can lead out of the map");
            m_MapFacts.Add(road);
        }

        /// <summary>The note beside Start on a map that makes a poor start; Start stays open, as the seed is the player's.</summary>
        void ShowMapNote()
        {
            if (m_MapNote == null) return;
            bool shows = m_Source == Source.Generated && !(m_Setup.Mode == GameMode.Scenario && SelectedScenario?.HasMap == true);
            MapProblem problems = shows && m_Shown != null ? m_Shown.Survey.Problems : MapProblem.None;
            m_MapNote.text = (problems & MapProblem.NearlyAllWater) != 0 ? Translations.T("This map is nearly all water.")
                : (problems & MapProblem.NoRoomForATown) != 0 ? Translations.T("There is little dry land near the middle of this map for a town.")
                : (problems & MapProblem.NoRoadOut) != 0 ? Translations.T("No road can lead out of this map.") : string.Empty;
            m_MapNote.tooltip = problems == MapProblem.None ? null : Translations.T("You can start on it all the same, or roll the dice for another map.");
            m_MapNote.SetShown(problems != MapProblem.None);
        }

        // ---------- The picture enlarged ----------

        /// <summary>Shows the picture over the page, with what its colours mean on mouse-over; a click anywhere or Escape closes it.</summary>
        public void EnlargePreview()
        {
            VisualElement host = m_ModalHost?.Invoke();
            if (host == null || m_PreviewTexture == null || m_Enlarged != null) return;
            var backdrop = Ui.Box("os-modal-backdrop");
            backdrop.name = "newgame.map-enlarged";
            m_Enlarged = new Image { image = m_PreviewTexture, scaleMode = ScaleMode.ScaleToFit };
            m_Enlarged.AddToClassList("os-map-enlarged");
            var legend = Ui.Box("os-row", "os-side-row");
            void Swatch(GroundLook.Tone tone, string tooltip)
            {
                var swatch = Ui.Box("os-map-swatch");
                swatch.style.backgroundColor = (Color)UiColours.Pixel(tone.R << 16 | tone.G << 8 | tone.B);
                swatch.tooltip = tooltip;
                legend.Add(swatch);
            }

            // TRANSLATORS: mouse-over of a colour in the key of a generated map's picture: what is drawn in that colour. So are the seven after it.
            Swatch(MapPictureTones.Woods, Translations.T("Woods"));
            Swatch(MapPictureTones.Heath, Translations.T("Heath and scrub"));
            Swatch(MapPictureTones.Wetland, Translations.T("Marsh and bog"));
            // TRANSLATORS: mouse-over of a colour in the key of a generated map's picture: ground of rock where nothing grows.
            Swatch(MapPictureTones.Rock, Translations.T("Bare rock"));
            Swatch(MapPictureTones.Reserve, Translations.T("Nature reserves"));
            // TRANSLATORS: mouse-over of a colour in the key of a generated map's picture: rivers with water in them.
            Swatch(MapPictureTones.River, Translations.T("Rivers"));
            Swatch(MapPictureTones.DryRiver, Translations.T("Dry river beds"));
            Swatch(MapPictureTones.Road, Translations.T("The main road out of the map"));
            backdrop.Add(Ui.Box("os-panel", "os-map-panel").With(m_Enlarged, legend));
            backdrop.RegisterCallback<ClickEvent>(_ => ClosePicture());
            m_EnlargedPanel = backdrop;
            host.Add(backdrop);
        }

        /// <summary>Closes the enlarged picture; false when it was not open.</summary>
        public bool ClosePicture()
        {
            if (m_EnlargedPanel == null) return false;
            VisualElement panel = m_EnlargedPanel;
            m_EnlargedPanel = null;
            m_Enlarged = null;
            panel.RemoveFromHierarchy();
            return true;
        }
    }
}
