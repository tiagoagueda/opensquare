using System;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The custom mark (M13 w2 B3): content from a package that is not one of the game's own (the player's own, or
    /// installed from a folder, a repository or git) sits in the HUD's normal menus, tabs and rows, with a small
    /// package glyph in its tile's corner. Which package it is from shows on mouse-over only. Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        const string CustomMarkClass = "os-custom-mark";

        /// <summary>
        /// Marks a tile, button or row whose content is custom, and gives it its tooltip's extra line: <paramref name="extra"/>
        /// (a tile's price) and, when custom, the package it is from. The package is <paramref name="declared"/>, or
        /// found from <paramref name="id"/> (<see cref="ContentOrigin.PackageOfTile"/>).
        /// </summary>
        static void MarkCustom(VisualElement element, string id, string declared, Func<string> extra = null)
        {
            string package = string.IsNullOrEmpty(declared)
                ? ContentOrigin.PackageOfTile(id, Core.Roads.Lanes.RoadPresets.PackageOf, Core.Transport.TransportContent.Current.PackageOf)
                : declared;
            if (!ContentOrigin.IsCustom(package))
            {
                if (extra != null) Tooltips.SetExtra(element, extra);
                return;
            }

            if (element.Q(className: CustomMarkClass) == null)
            {
                var mark = Ui.Box(CustomMarkClass);
                mark.pickingMode = PickingMode.Ignore;
                var icon = new Icon("package");
                icon.pickingMode = PickingMode.Ignore;
                mark.Add(icon);
                element.Add(mark);
            }

            element.AddToClassList("os-custom");
            // TRANSLATORS: A text in the hud. {0} is the package name
            string from = Translations.T("Custom, from {0}", PackageName(package));
            Tooltips.SetExtra(element, () =>
            {
                string first = extra?.Invoke();
                return string.IsNullOrEmpty(first) ? from : first + "\n" + from;
            });
        }

        /// <summary>
        /// The custom mark on a vehicle model's card, button or row in the lines panel (M13 w3 B4): the same badge as the
        /// dock's tiles, found from the model's id (<see cref="ContentOrigin.PackageOfTile"/>, "transport.&lt;type&gt;").
        /// </summary>
        internal static void MarkCustomVehicle(VisualElement element, string typeId) => MarkCustom(element, "transport." + typeId, null);

        /// <summary>A package's name as the player knows it: its manifest's name, translated; its id when it is not loaded.</summary>
        internal static string PackageName(string packageId)
        {
            ModPackage loaded = Scripting.GameContent.Loaded?.LoadOrder.FirstOrDefault(p => p.Id == packageId);
            if (loaded != null && !string.IsNullOrEmpty(loaded.Manifest.Name)) return Translations.TP(packageId, loaded.Manifest.Name);
            if (PlayerContent.IsOwnPackage(packageId)) return Translations.T(PlayerContent.EnglishName);
            return packageId;
        }
    }
}
