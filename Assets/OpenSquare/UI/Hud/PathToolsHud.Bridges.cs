using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The bridges of lines that are not roads or tracks (#1765): the same rows as the roads menu's, for the monorail or
    /// funicular in hand. Pictures only; names, spans, prices and why a design cannot be had are on mouse-over.
    /// </summary>
    public static partial class PathToolsHud
    {
        /// <summary>The design and piers of the next line's bridges.</summary>
        static BridgeAsk s_LineBridge;

        /// <summary>The bridges of the line being drawn, as last planned.</summary>
        static LineBridgePlan s_LineBridges;

        static readonly Hud.BridgeMenu s_LineBridgeMenu = new Hud.BridgeMenu();

        /// <summary>What to ask for this monorail's bridges: nothing for one that hangs under its beam.</summary>
        static BridgeAsk LineBridgeAsk(MonorailType type) => type == null || type.Suspended ? default : s_LineBridge;

        /// <summary>What a line's bridges add to the sentence with its price; where a design was chosen and there is none, that.</summary>
        static string BridgeQuote(LineBridgePlan plan)
        {
            // TRANSLATORS: Added to the price of a monorail or funicular where the player chose a design of bridge and the line crosses nothing that needs one
            if (plan == null || plan.Pieces.Count == 0) return s_LineBridge.Chosen ? " " + Translations.T("It needs no bridge here.") : string.Empty;
            BridgeSpan main = plan.Main;
            bool beamsOnly = !plan.Pieces.Exists(p => !p.TrackBeam);
            return " " + (beamsOnly
                // TRANSLATORS: Added to the price of a monorail that crosses something on longer, deeper steel beams. {0} is their length together; {1} the longest one; {2} an amount of money, part of the price before
                ? Translations.T("{0} of it on steel beams up to {1} long, for {2}.", DisplayUnits.Length(plan.Length), DisplayUnits.Length(main.Length), Money(plan.CostCents))
                // TRANSLATORS: Added to the price of a monorail or funicular that crosses something on bridges. {0} is their length together; {1} the design with the longest span, such as "Arch"; {2} that span, a length; {3} an amount of money, part of the price before
                : Translations.T("{0} of it on bridges ({1}, spans up to {2}), for {3}.", DisplayUnits.Length(plan.Length), BuildProblemText.BridgeFormName(main.Type, main.Form), DisplayUnits.Length(main.Length),
                    Money(plan.CostCents)));
        }

        static void LineBridgeOptions(string group, PathTool tool)
        {
            FunicularType Funicular() => tool.Spec == null ? null : Funiculars.Type(LineType(tool));
            MonorailType Monorail() => tool.Spec == null ? null : MonorailCatalog.Type(LineType(tool));
            bool Shown() => Funicular() is FunicularType f ? !f.Street : Monorail() is MonorailType m && !m.Suspended;
            Hud.BridgeMenu Menu()
            {
                if (!tool.Begun) s_LineBridges = null;   // the last line's bridges say nothing of the next
                float gap = s_LineBridges?.LongestGap ?? 0f;
                bool straight = s_LineBridges?.GapStraight ?? true;
                return Funicular() is FunicularType f ? s_LineBridgeMenu.Fresh(BridgeLoads.Funicular, Funiculars.BridgeWidth(f), gap, straight)
                    : s_LineBridgeMenu.Fresh(BridgeLoads.Monorail, Monorail() is MonorailType m ? MonorailBridges.DeckWidth(m) : 0f, gap, straight);
            }

            BridgeOptions(group, "transport.line.", "line-bridge", 404, Shown, Menu, () => s_LineBridge, ask => s_LineBridge = ask);
        }

        /// <summary>
        /// The rows of a tool that asks for bridges with <see cref="BridgeAsk"/>: the families, the designs of the one in
        /// hand, and their piers.
        /// </summary>
        internal static void BridgeOptions(string group, string prefix, string row, int order, Func<bool> shown, Func<Hud.BridgeMenu> menu, Func<BridgeAsk> get, Action<BridgeAsk> set)
        {
            BridgeFormSpec InHand() => get().Style.Type() is BridgeType type ? BridgeRules.Current.FormOf(type, get().Form) : null;
            void Choose(BridgeFormSpec form) => set(form == null ? new BridgeAsk(BridgeStyle.Auto, BridgeForm.Standard, get().Pier) : new BridgeAsk(form.Family.Style(), form.Form, get().Pier));
            HudRegistry.Register(new HudMenuOption
            {
                Id = prefix + "bridge.auto", Group = group, Row = row, Order = order, LucideIcon = GameIcons.BridgeAuto,
                Name = "Bridge type chosen by span", Tooltip = () => menu().AutoText,
                IsSelected = () => !get().Chosen, Select = () => Choose(null), Shown = shown,
            });
            foreach (BridgeGroup family in (BridgeGroup[])Enum.GetValues(typeof(BridgeGroup)))
            {
                BridgeGroup g = family;
                if (Hud.BridgeMenu.Count(g) == 0) continue;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge.family." + Hud.BridgeMenu.Word(g), Group = group, Row = row, Order = order, LucideIcon = Hud.BridgeMenu.First(g).Glyph,
                    Name = Hud.BridgeMenu.Name(g), Tooltip = () => menu().FamilyText[(int)g],
                    IsSelected = () => InHand() is BridgeFormSpec form && form.Group == g,
                    Refusal = () => menu().FamilyRefusal[(int)g],
                    Select = () => Choose(menu().Pick(g, InHand())), Shown = shown,
                });
            }

            IReadOnlyList<BridgeFormSpec> forms = BridgeRules.Current.Forms;
            for (int i = 0; i < forms.Count; i++)
            {
                int at = i; // the rules change a design's figures, never which designs there are
                BridgeFormSpec form = forms[i];
                if (!form.Offered) continue;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge." + form.Key.Replace('_', '-'), Group = group, Row = row + "-form", Order = order + 1, LucideIcon = form.Glyph,
                    Name = Hud.BridgeMenu.Name(form.Group), Tooltip = () => menu().FormText[at], Price = () => menu().FormPrice[at],
                    IsSelected = () => InHand() is BridgeFormSpec now && now.Family == form.Family && now.Form == form.Form,
                    Refusal = () => menu().FormRefusal[at], Select = () => Choose(form),
                    Shown = () => shown() && InHand() is BridgeFormSpec now && now.Group == form.Group && Hud.BridgeMenu.Count(form.Group) > 1,
                });
            }

            foreach (BridgePierForm pier in (BridgePierForm[])Enum.GetValues(typeof(BridgePierForm)))
            {
                BridgePierForm p = pier;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge.piers." + Hud.BridgeMenu.Word(p), Group = group, Row = row + "-piers", Order = order + 2,
                    LucideIcon = p == BridgePierForm.Auto ? "sparkles" : "os-pier-" + Hud.BridgeMenu.Word(p),
                    Name = "Piers of new bridges", Tooltip = () => menu().PierText[(int)p],
                    IsSelected = () => get().Pier == p,
                    Select = () => set(new BridgeAsk(get().Style, get().Form, p)), Shown = shown,
                });
            }
        }
    }
}
