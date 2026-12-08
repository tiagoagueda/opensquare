using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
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
    /// <item>Always, a button that saves the road as a road preset file
    /// (<see cref="RoadPresetExport"/>) in the player's RoadPresets folder,
    /// ready to put in a package.</item>
    /// </list>
    /// </summary>
    public static class LaneEditorKerbs
    {
        const string KerbId = "kerbs.side", ExportId = "kerbs.export";

        /// <summary>Where saved road presets go: one TOML file each.</summary>
        public static string Folder => Path.Combine(Application.persistentDataPath, "RoadPresets");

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

        /// <summary>The button that saves the road as a preset file.</summary>
        static VisualElement ExportBlock(LaneEditorContext context)
        {
            if (context.Section == null || context.Section.Network != TrackNetwork.Road)
            {
                return null;
            }

            var row = Ui.Box("os-row", "os-lane-row");
            row.Add(Ui.Box("os-grow"));
            CrossSection section = context.Section;
            row.Add(LaneEditorHud.LaneButton("file-up", Translations.Mark("Save this road as a preset file, to share it in a package"),
                false, true, () => Export(section)));
            return row;
        }

        /// <summary>Writes the road's preset file and says where, or why it could not.</summary>
        static void Export(CrossSection section)
        {
            string name = string.IsNullOrEmpty(section.Name) ? Translations.T("Custom road") : Translations.T(section.Name);
            string id = RoadPresetExport.IdFor(name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var problems = new List<string>();
            string text = RoadPresetExport.ToFile(section, name, GameSetup.Current.TrafficSides.Road, problems, id);
            if (text == null)
            {
                Debug.LogWarning("Road preset not saved: " + string.Join("; ", problems));
                Toasts.Show(Translations.T("This road cannot be saved as a preset: {0}", problems.Count > 0 ? problems[0] : string.Empty));
                return;
            }

            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, id.Substring(RoadPresetExport.IdPrefix.Length) + ".toml");
                File.WriteAllText(path, text);
                GUIUtility.systemCopyBuffer = text;
                Toasts.Show(Translations.T("Saved as a road preset, and copied: {0}", path));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Toasts.Show(Translations.T("The preset file could not be written: {0}", e.Message));
            }
        }
    }
}
