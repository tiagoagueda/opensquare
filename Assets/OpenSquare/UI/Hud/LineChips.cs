using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>A line's chip and a stop's name, as the journey planner's card and the network diagram show them (issues #717, #675).</summary>
    public static class LineChips
    {
        /// <summary>A chip in the line's colour with its badge; its name on mouse-over, its card on a click. Null looks (a line gone since) give the bare number.</summary>
        public static Button Of(LineLook look, int id)
        {
            Button chip = Ui.Plain(new Button(() =>
            {
                if (look != null) PickTool.OpenLine?.Invoke(look.Kind, look.Number);
            }));
            chip.text = string.Empty;
            chip.AddToClassList("os-line-chip");
            int colour = look?.Colour ?? LineColours.ByNumber(id);
            chip.style.backgroundColor = UiColours.FromRgb(colour);
            Label number = Ui.Raw(look?.Badge ?? id.ToString(Translations.Culture), "os-line-chip-number");
            number.style.color = UiColours.OnGround(LineColours.Dark(colour));
            chip.Add(number);
            // TRANSLATORS: Mouse-over text of a public transport line's chip. {0} is the kind of line (bus, metro), {1} its number and name
            if (look != null) chip.tooltip = Translations.T("{0} {1}: open the line", Translations.T(TransitSystems.Of(look.Mode).Name), look.Label);
            return chip;
        }

        /// <summary>A stop's name: its hub's, else the address nearest it; null when neither is known.</summary>
        public static string StopName(World world, int hub, float x, float z)
        {
            string name = hub != 0 && world != null && world.IsCreated ? TransitHubSystem.Of(world)?.Hubs.Get(hub)?.DisplayName : null;
            return name ?? Addresses.Near(new float3(x, 0f, z));
        }
    }
}
