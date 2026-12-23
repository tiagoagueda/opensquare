using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Two blocks of the lane editor (#585), for new roads and built ones alike:
    /// <list type="bullet">
    /// <item>With a parking strip selected, the kerb it is on: its bay layout,
    /// its reserved bays and its charger, for that side only (each kerb of a
    /// road can have its own), and one button that gives the other kerb the
    /// same.</item>
    /// <item>Always, a button that saves the road into the player's own
    /// package, <c>player.&lt;player&gt;.my-content</c> (<see cref="PlayerContent"/>, M13 w2 B3):
    /// a git repository in the content folder, made on the first save, where
    /// each road saved is a commit. The road joins the Roads menu at once, in
    /// the presets row with the custom mark, and is copied as a preset file.</item>
    /// </list>
    /// </summary>
    public static class LaneEditorKerbs
    {
        const string KerbId = "kerbs.side", ExportId = "kerbs.export";

        static IGitLocal s_Git;
        static bool s_GitAsked;

        /// <summary>The game's git client for local work (the shipped one), asked once; null when it cannot start.</summary>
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = KerbId, Order = 100, Build = KerbBlock });
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = ExportId, Order = 900, Build = ExportBlock });
        }

        /// <summary>The selected parking strip's kerb; null when no parking strip is selected.</summary>
        static VisualElement KerbBlock(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            if (section == null || context.Selected < 0 || context.Selected >= section.Lanes.Count ||
                section.Lanes[context.Selected].Type != LaneType.Parking)
            {
                return null;
            }

            bool right = section.IsRightOfMiddle(context.Selected);
            RoadSide side = right ? RoadSide.Right : RoadSide.Left;
            KerbParking kerb = section.KerbOn(right);
            var block = Ui.Box("os-col");

            // This kerb's layout, and the other kerb made the same.
            var layouts = Ui.Box("os-row", "os-lane-row");
            layouts.Add(new Icon(right ? "chevron-right" : "chevron-left").Classes("os-lead"));
            if (right) Ui.LocaliseTooltip(layouts, "The right kerb: its own bays");
            else Ui.LocaliseTooltip(layouts, "The left kerb: its own bays");
            foreach (ParkingLayout layout in KerbParkingChoices.Layouts)
            {
                layouts.Add(LaneEditorHud.LaneButton(KerbParkingChoices.LayoutIcon(layout), KerbParkingChoices.LayoutName(layout),
                    kerb.Layout == layout, true, () => context.Edit(s => KerbParkingChoices.SetLayout(s, layout, side))));
            }

            layouts.Add(Ui.Box("os-lane-gap"));
            bool hasOther = HasParkingOn(section, !right);
            layouts.Add(LaneEditorHud.LaneButton("equal", Translations.Mark("The same bays on the other kerb"),
                false, hasOther && section.KerbPerSide, () => context.Edit(s => KerbParkingChoices.MatchKerbs(s, side))));
            block.Add(layouts);

            // Bays kept for some drivers, on this kerb.
            var uses = Ui.Box("os-row", "os-lane-row");
            foreach (BayUse use in KerbParkingChoices.Uses)
            {
                uses.Add(LaneEditorHud.LaneButton(KerbParkingChoices.UseIcon(use), KerbParkingChoices.UseName(use),
                    kerb.PerHundred(use) > 0, true, () => context.Edit(s => KerbParkingChoices.ToggleReserved(s, use, side))));
            }

            block.Add(uses);

            // The charger at this kerb's charging bays.
            if (kerb.EvCharging > 0)
            {
                var chargers = Ui.Box("os-row", "os-lane-row");
                foreach (ChargerKind charger in Chargers.All)
                {
                    chargers.Add(LaneEditorHud.LaneButton(Chargers.Icon(charger), KerbParkingChoices.ChargerName(charger),
                        kerb.Charger == charger, true, () => context.Edit(s => KerbParkingChoices.SetCharger(s, charger, side))));
                }

                block.Add(chargers);
            }

            return block;
        }

        static bool HasParkingOn(CrossSection section, bool right)
        {
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.Parking && section.IsRightOfMiddle(i) == right)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The button that saves the road into the player's own package.</summary>
        static VisualElement ExportBlock(LaneEditorContext context)
        {
            if (context.Section == null || context.Section.Network != TrackNetwork.Road)
            {
                return null;
            }

            var row = Ui.Box("os-row", "os-lane-row");
            row.Add(Ui.Box("os-grow"));
            CrossSection section = context.Section;
            row.Add(LaneEditorHud.LaneButton("file-up", Translations.Mark("Save this road to My content: it joins the road menu, ready to share"),
                false, true, () => Export(section)));
            return row;
        }

        /// <summary>
        /// Saves the road into <c>player.&lt;player&gt;.my-content</c> and commits it, puts it in the Roads menu at once and copies it
        /// as a preset file; or says why it could not.
        /// </summary>
        static void Export(CrossSection section)
        {
            // The first save asks what to call the player's content, which is shared with whatever they share.
            if (PlayerContent.IsNamed(ModPaths.UserModsFolder)) ExportAs(section, null);
            else ContentNameDialog.Open(name => ExportAs(section, name));
        }

        static void ExportAs(CrossSection section, string playerName)
        {
            // TRANSLATORS: A text in the lane editor kerbs. Short text: keep the translation short too
            string name = string.IsNullOrEmpty(section.Name) ? Translations.T("Custom road") : Translations.T(section.Name);
            TrafficSide side = GameSetup.Current.TrafficSides.Road;
            var problems = new List<string>();

            // Checked as a package's preset would be before anything is written.
            if (RoadPresetExport.ToFile(section, name, side, problems) == null)
            {
                Refuse(problems);
                return;
            }

            var content = new PlayerContent(ModPaths.UserModsFolder, Git, playerName);
            SavedRoad saved = content.SaveRoad(RoadPresetExport.ToData(section, name, side), problems);
            if (saved == null)
            {
                Refuse(problems);
                return;
            }

            GUIUtility.systemCopyBuffer = saved.PresetText;
            string where = Translations.T(PlayerContent.EnglishName);
            if (saved.AlreadySaved)
            {
                // TRANSLATORS: A text in the lane editor kerbs. {0} is the where; {1} is the t
                Toasts.Show(Translations.T("Already in {0}: {1}", where, Translations.T(saved.Name)));
                return;
            }

            if (saved.Created) SwitchOn(content.Id);
            LoadNow(content.Id, saved);
            if (saved.GitProblem != null)
            {
                Debug.LogWarning("Road saved to " + content.Id + " but not committed: " + saved.GitProblem);
                // TRANSLATORS: A text in the lane editor kerbs. {0} is the where; {1} is the git problem
                Toasts.Show(Translations.T("Saved to {0}, not committed: {1}", where, saved.GitProblem), detail: saved.Id);
                return;
            }

            // TRANSLATORS: A text in the lane editor kerbs. {0} is the where; {1} is the t
            Toasts.Show(Translations.T("Saved to {0}: {1}", where, Translations.T(saved.Name)), detail: saved.Id);
        }

        static void Refuse(List<string> problems)
        {
            Debug.LogWarning("Road not saved: " + string.Join("; ", problems));
            // TRANSLATORS: A text in the lane editor kerbs. {0} is the count
            Toasts.Show(Translations.T("This road cannot be saved: {0}", problems.Count > 0 ? problems[0] : string.Empty));
        }

        /// <summary>The road joins this game's presets at once, and the Roads menu's presets row with them.</summary>
        static void LoadNow(string packageId, SavedRoad saved)
        {
            var errors = new List<string>();
            RoadPresetLoader.Register(packageId + ": " + PlayerContent.RoadsPath, saved.PresetText, errors, packageId);
            foreach (string error in errors) Debug.LogWarning(error);
            RoadTool road = UnityEngine.Object.FindAnyObjectByType<RoadTool>();
            if (road != null) Hud.RegisterRoadPresets(road);
            SurfacesHud.RegisterPaths(UnityEngine.Object.FindAnyObjectByType<FreePathTool>()); // a path of one's own is drawn freehand too (#701)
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
    }
}
