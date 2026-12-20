using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Scripting;

namespace OpenSquare.UI
{
    /// <summary>
    /// The player's role, for the top bar: "God" in god mode, else the office
    /// they hold (the head of government's first, so a mayor reads "Mayor"),
    /// or "Acting …" for one they only run until someone is appointed. Null
    /// when they hold none.
    /// </summary>
    public static class PlayerRole
    {
        public static string Describe(out bool god)
        {
            god = Rules.GodMode;
            if (god)
            {
                // TRANSLATORS: A text in the player role. Short text: keep the translation short too
                return Translations.T("God");
            }

            GovernanceState state = GovernanceSession.Local;   // the local player's municipality's (issue #442)
            if (state == null)
            {
                return null;
            }

            int player = GovernanceSession.LocalPlayer;
            OfficeDefinition held = state.OfficesOf(player).OrderBy(o => o.Id == state.Definition.HeadOffice ? 0 : 1).FirstOrDefault();
            if (held != null)
            {
                return held.Name;
            }

            OfficeDefinition acting = state.ActingFor(player).FirstOrDefault();
            // TRANSLATORS: A text in the player role. {0} is a name (of the acting)
            return acting == null ? null : Translations.T("Acting {0}", acting.Name);
        }
    }
}
