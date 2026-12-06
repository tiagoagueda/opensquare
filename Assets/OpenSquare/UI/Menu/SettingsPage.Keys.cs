using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Keys ----------

        /// <summary>A placeholder until the key map and rebinding arrive (issues #485, #486).</summary>
        static void BuildKeys(VisualElement scroll)
        {
            scroll.Add(Ui.Text("KEYS", "os-h3"));
            scroll.Add(Ui.Text("Changing the keys is coming. Until then every button's tooltip names its key, and Accessibility can show the key beside each button.", "os-note"));
        }
    }
}
