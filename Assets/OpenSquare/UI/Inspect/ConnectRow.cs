using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Utilities;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The "Connect" row of a building's utilities (issue #697): when electricity, water or sewers
    /// do not reach it at all, one button lays what is missing, street by street, to the nearest
    /// street that has it (<see cref="ConnectToNetworkCommand"/>). If the game refuses, the reason
    /// shows by the pointer, as for any command.
    /// </summary>
    public static class ConnectRow
    {
        /// <summary>Adds the row for a building whose service connections start at <paramref name="at"/>; nothing when none is missing.</summary>
        internal static void Add(InspectView view, Unity.Mathematics.float3 at, List<UtilityKind> missing)
        {
            if (missing.Count == 0)
            {
                return;
            }

            UtilityKind[] kinds = missing.ToArray();
            VisualElement row = view.Row(IconKind.Cable, Translations.T("Connect to the nearest network"),
                Translations.T("Lays what is missing under the streets from here to the nearest street that has it"));
            row.Add(Ui.Box("os-grow"));
            // TRANSLATORS: Button on a building's utilities row: connects the building to the nearby electricity, water or sewer network. A verb.
            row.Add(Ui.Plain(new Button(() => SentCommands.Send(new ConnectToNetworkCommand(at, kinds))) { text = Translations.T("Connect") }));
        }
    }
}
