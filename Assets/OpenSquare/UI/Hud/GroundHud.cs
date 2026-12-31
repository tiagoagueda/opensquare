using System;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Tools;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The two terraforming tools beside the brushes (issue #699): an even
    /// slope between two clicks, and levelling to a typed height
    /// (<see cref="LevelHeightBox"/>).
    /// </summary>
    public static class GroundHud
    {
        public static void Register(TerraformTool terraform)
        {
            void Tool(string id, [Localised] string name, string lucide, TerraformTool.GroundMode mode, Action select, Func<string> hint) =>
                HudRegistry.Register(new HudTool
                {
                    Id = id, Group = "Terrain", Order = 10, Name = name, Icon = IconKind.Flatten, LucideIcon = lucide, Feature = Features.Terraform,
                    IsActive = () => terraform != null && terraform.IsActive && terraform.Mode == mode,
                    Toggle = () =>
                    {
                        if (terraform.IsActive && terraform.Mode == mode) terraform.Deactivate();
                        else select();
                    },
                    Hint = hint,
                });

            Tool("terrain.slope", "Even slope between two clicks", "trending-up", TerraformTool.GroundMode.Slope,
                () => terraform.SelectSlope(), () => SlopeHint(terraform));
            Tool("terrain.level", "Level to a typed height", "ruler", TerraformTool.GroundMode.Level,
                () => terraform.SelectLevel(), () => LevelHint(terraform));
        }

        static string SlopeHint(TerraformTool terraform)
        {
            if (terraform.SlopeStart is not float2 start || !MapSession.HasMap)
            {
                string first = Translations.T("Click where the slope starts. [ and ] change its width.");
                return terraform.HasHover ? first + "\n" + Ground(terraform) : first;
            }

            string how = GameSession.IsScenarioEditor
                ? Translations.T("Click where the slope ends; the right button starts again. Free in the scenario editor.")
                : Translations.T("Click where the slope ends; the right button starts again. Moving earth costs money in a game.");
            if (!terraform.HasHover) return how;

            float2 end = terraform.Hover.xz;
            float length = math.distance(start, end);
            if (length > SlopeRun.MaxLength)
            {
                // TRANSLATORS: A text in the ground hud. {0} is a length
                return how + "\n" + Translations.T("Too long: at most {0}.", DisplayUnits.Length(SlopeRun.MaxLength));
            }

            double rise = terraform.Hover.y - MapSession.Current.HeightAt(start);
            // TRANSLATORS: A text in the ground hud. {0} is a length; {1} is a length; {2} is the elevation; {3} is the elevation; {4} is a number
            return how + "\n" + Translations.T("{0} long, {1} wide, from {2} to {3}: a grade of {4}%.",
                       DisplayUnits.Length(length), DisplayUnits.Length(terraform.Radius * 2f),
                       DisplayUnits.Elevation(terraform.Hover.y - rise), DisplayUnits.Elevation(terraform.Hover.y),
                       DisplayUnits.Number(SlopeRun.Percent(rise, length), "+0.#;-0.#;0"))
                   // TRANSLATORS: A text in the ground hud. {0} is a volume of earth; {1} is a volume of earth; {2} is an amount of money
                   + " " + Translations.T("Digs {0} and fills {1} for {2}.",
                       DisplayUnits.Volume(terraform.Estimate.Cut), DisplayUnits.Volume(terraform.Estimate.Fill), DisplayUnits.Money(terraform.Estimate.Cost))
                   + Relay(terraform) + Refusal(terraform);
        }

        static string LevelHint(TerraformTool terraform)
        {
            string how = terraform.LevelHeight is null
                ? Translations.T("Type the height to level to.")
                : GameSession.IsScenarioEditor
                    ? Translations.T("Hold the left button on the ground. [ and ] change the brush. Free in the scenario editor.")
                    : Translations.T("Hold the left button on the ground. [ and ] change the brush. Moving earth costs money in a game.");
            if (!terraform.HasHover) return how;
            string ground = Ground(terraform);
            if (terraform.LevelHeight is float)
            {
                ground += " " + Step(terraform) + Stroke(terraform) + Refusal(terraform);
            }

            return how + "\n" + ground;
        }

        /// <summary>What one step of the brush digs, fills and costs, and a second of holding the button (issue #1810).</summary>
        public static string Step(TerraformTool terraform) =>
            // TRANSLATORS: A text in the ground hud, for a tool that works in steps while the mouse button is held. {0} is a length; {1} and {2} are volumes of earth; {3} and {4} are amounts of money
            Translations.T("Brush {0}: a step digs {1} and fills {2} for {3}, a second costs {4}.",
                DisplayUnits.Length(terraform.Radius), DisplayUnits.Volume(terraform.Estimate.Cut), DisplayUnits.Volume(terraform.Estimate.Fill),
                DisplayUnits.Money(terraform.Estimate.Cost), DisplayUnits.Money(terraform.CostPerSecond)) + Relay(terraform);

        /// <summary>That the price has the relaying of what goes along in it, or nothing (issue #1808).</summary>
        static string Relay(TerraformTool terraform) => !(terraform.Estimate.Relay > 0.0) ? string.Empty
            // TRANSLATORS: After the price of works that move the ground. {0} is an amount of money
            : " " + Translations.T("{0} of it relays roads, tracks and poles.", DisplayUnits.Money(terraform.Estimate.Relay));

        /// <summary>What the stroke has come to so far, on a line of its own; empty before the first.</summary>
        public static string Stroke(TerraformTool terraform) => !terraform.Stroke.Any ? string.Empty
            // TRANSLATORS: A text in the ground hud: the earth moved since the mouse button went down. {0} and {1} are volumes of earth; {2} is an amount of money
            : "\n" + Translations.T("This stroke: {0} dug, {1} filled, {2}.",
                DisplayUnits.Volume(terraform.Stroke.Cut), DisplayUnits.Volume(terraform.Stroke.Fill), DisplayUnits.Money(terraform.Stroke.Cost));

        /// <summary>Why the ground here may not be moved, on a line of its own; else that the brush works around plots there, or nothing (issue #1808).</summary>
        public static string Refusal(TerraformTool terraform) => terraform.Refusal is string reason ? "\n" + Translations.T(reason)
            // TRANSLATORS: A text in the ground hud, while the ground around buildings is shaped. Short
            : terraform.Around ? "\n" + Translations.T("The plots here keep their ground.") : string.Empty;

        static string Ground(TerraformTool terraform) =>
            // TRANSLATORS: A text in the ground hud. {0} is the elevation
            Translations.T("Ground here: {0}.", DisplayUnits.Elevation(terraform.Hover.y));
    }
}
