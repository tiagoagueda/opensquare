using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The bridge rows of the roads and tracks menus (#1765): the families, the designs of the one in hand, their piers and
    /// the height of new ends. Pictures only; the name, the longest span and the price of a kilometre of deck are on
    /// mouse-over, and a design this road, this year or the gap being drawn cannot have is greyed with the reason.
    /// </summary>
    public sealed partial class Hud
    {
        static readonly BridgeMenu s_Bridges = new BridgeMenu();

        static void RegisterBridgeRows(RoadTool road, string group, string prefix, int order, Func<bool> inHand, Action takeUp)
        {
            bool Shown(string row) => inHand() && RoadRowShown(row, road.CurrentMode, RoadTool.Vertical, deckInHand: false);
            // A guideway and a tube stand on piers of their own.
            bool OwnPiers() => (BridgeTraffic.Of(RoadTool.Section) & (BridgeLoads.Maglev | BridgeLoads.Tube)) != 0;
            void Choose(BridgeFormSpec form)
            {
                takeUp();
                if (form == null) RoadTool.ChooseBridge(BridgeStyle.Auto);
                else RoadTool.ChooseBridge(form.Family.Style(), form.Form);
                if (!RoadTool.Vertical.Elevates()) RoadTool.SetVertical(RoadVerticalMode.ConstantSlopeElevated);
                if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad) road.SetMode(RoadTool.Mode.StraightRoad);
            }

            HudRegistry.Register(new HudMenuOption
            {
                Id = prefix + "bridge.auto", Group = group, Row = "bridge", Order = order, LucideIcon = GameIcons.BridgeAuto,
                Name = "Bridge type chosen by span", Tooltip = () => s_Bridges.Fresh(road).AutoText,
                IsSelected = () => RoadTool.Bridge == BridgeStyle.Auto, Select = () => Choose(null), Shown = () => Shown("bridge"),
            });
            foreach (BridgeGroup family in (BridgeGroup[])Enum.GetValues(typeof(BridgeGroup)))
            {
                BridgeGroup g = family;
                if (BridgeMenu.Count(g) == 0) continue;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge.family." + BridgeMenu.Word(g), Group = group, Row = "bridge", Order = order, LucideIcon = BridgeMenu.First(g).Glyph,
                    Name = BridgeMenu.Name(g), Tooltip = () => s_Bridges.Fresh(road).FamilyText[(int)g],
                    IsSelected = () => BridgeMenu.InHand() is BridgeFormSpec form && form.Group == g,
                    Refusal = () => s_Bridges.Fresh(road).FamilyRefusal[(int)g],
                    Select = () => Choose(s_Bridges.Fresh(road).Pick(g)), Shown = () => Shown("bridge"),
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
                    Id = prefix + "bridge." + form.Key.Replace('_', '-'), Group = group, Row = "bridge-form", Order = order + 1, LucideIcon = form.Glyph,
                    Name = BridgeMenu.Name(form.Group), Tooltip = () => s_Bridges.Fresh(road).FormText[at],
                    Price = () => s_Bridges.Fresh(road).FormPrice[at],
                    IsSelected = () => BridgeMenu.InHand() is BridgeFormSpec now && now.Family == form.Family && now.Form == form.Form,
                    Refusal = () => s_Bridges.Fresh(road).FormRefusal[at],
                    Select = () => Choose(form),
                    Shown = () => Shown("bridge-form") && BridgeMenu.InHand() is BridgeFormSpec now && now.Group == form.Group && BridgeMenu.Count(form.Group) > 1,
                });
            }

            foreach (BridgePierForm pier in (BridgePierForm[])Enum.GetValues(typeof(BridgePierForm)))
            {
                BridgePierForm p = pier;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge.piers." + BridgeMenu.Word(p), Group = group, Row = "bridge-piers", Order = order + 2,
                    LucideIcon = p == BridgePierForm.Auto ? "sparkles" : "os-pier-" + BridgeMenu.Word(p),
                    Name = "Piers of new bridges", Tooltip = () => s_Bridges.Fresh(road).PierText[(int)p],
                    IsSelected = () => RoadTool.Piers == p, Select = () => RoadTool.Piers = p, Shown = () => Shown("bridge-piers") && !OwnPiers(),
                });
            }

            RegisterBridgeLines(group, prefix, order + 3, () => Shown("bridge-lines"));

            // How steep the ramps up to it are: one choice with a tunnel's, which has a row of its own.
            void Ramps(string id, [Localised] string name, string icon, RampSlope slope) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge.ramps." + id, Group = group, Row = "bridge-ramps", Order = order + 3, LucideIcon = icon, Name = name,
                    // no short ramp of a bridge may be steeper, so a tunnel's steep is the normal one here
                    IsSelected = () => (RoadTool.Tunnel.Ramps == RampSlope.Steep ? RampSlope.Normal : RoadTool.Tunnel.Ramps) == slope,
                    Select = () =>
                    {
                        TunnelWish wish = RoadTool.Tunnel;
                        wish.Ramps = slope;
                        RoadTool.Tunnel = wish;
                    },
                    Shown = () => Shown("bridge-ramps"),
                });
            // TRANSLATORS: A choice of the road tool for a new bridge, shown on mouse-over: the road climbs evenly from one end to the other
            Ramps("auto", "Bridge ramps: one even slope, as drawn", "sparkles", RampSlope.Auto);
            // TRANSLATORS: A choice of the road tool for a new bridge, shown on mouse-over
            Ramps("gentle", "Bridge ramps: gentle and long, easy for bicycles, wheelchairs and heavy vehicles", GameIcons.RampGentle, RampSlope.Gentle);
            // TRANSLATORS: A choice of the road tool for a new bridge, shown on mouse-over
            Ramps("normal", "Bridge ramps: as short and steep as allowed", GameIcons.RampNormal, RampSlope.Normal);

            // Height of new ends above the ground (constant slopes): [ and ] while drawing.
            HudRegistry.Register(new HudMenuOption
            {
                Id = prefix + "height.lower", Group = group, Row = "height", Order = order + 4, Shown = () => Shown("height"),
                Name = "Lower new road ends ([)", LucideIcon = "arrow-down-to-line", Select = () => RoadTool.Elevation -= 1f,
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = prefix + "height.value", Group = group, Row = "height", Order = order + 4, Shown = () => Shown("height"),
                Name = "Height of new road ends above the ground (below it, negative, in tunnel mode)", LucideIcon = GameIcons.RoadHeight, Value = () => DisplayUnits.Length(RoadTool.Elevation),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = prefix + "height.raise", Group = group, Row = "height", Order = order + 4, Shown = () => Shown("height"),
                Name = "Raise new road ends (])", LucideIcon = "arrow-up-from-line", Select = () => RoadTool.Elevation += 1f,
            });
        }

        /// <summary>The texts, prices and refusals of the bridge rows, written again only when what they hang on changes.</summary>
        internal sealed class BridgeMenu
        {
            public string AutoText;
            public readonly string[] FamilyText = new string[Enum.GetValues(typeof(BridgeGroup)).Length], FamilyRefusal = new string[Enum.GetValues(typeof(BridgeGroup)).Length];
            public readonly string[] PierText = new string[Enum.GetValues(typeof(BridgePierForm)).Length];
            public string[] FormText = Array.Empty<string>(), FormRefusal = Array.Empty<string>();
            public HudPrice[] FormPrice = Array.Empty<HudPrice>();

            int m_Frame = -1;
            (BridgeRules rules, Core.Roads.Lanes.CrossSection section, int gap, bool straight, int year, string language, string key, UnitSystem units, BridgeType type, BridgeForm form, BridgeWhy why) m_For;

            /// <summary>This, up to date: looked at once a frame however many options ask.</summary>
            public BridgeMenu Fresh(RoadTool road)
            {
                if (m_Frame == UnityEngine.Time.frameCount) return this;
                m_Frame = UnityEngine.Time.frameCount;
                World world = World.DefaultGameObjectInjectionWorld;
                int year = GameSession.TerraformContext == TerraformContext.Game && world != null && world.IsCreated ? UtilityEditor.GameYear(world.EntityManager) ?? 0 : 0;
                (float gap, bool straight) = road.BridgeGap();
                BridgeSpan picked = road.PickedSpan();
                var now = (BridgeRules.Current, RoadTool.Section, (int)Math.Ceiling(gap), straight, year, Translations.Language, KeyInput.Display(KeyIds.RoadBridge), DisplayUnits.System,
                    picked.Type, picked.Form, picked.Why);
                if (now.Equals(m_For) && AutoText != null) return this;
                m_For = now;
                string auto = picked.Why == BridgeWhy.Asked ? Translations.T("Bridge type chosen by span") : BuildProblemText.BridgePickText(picked.Type, picked.Form, picked.Why);
                Write(BridgeTraffic.Of(RoadTool.Section), RoadTool.Section == null ? 0f : RoadTool.Section.HalfWidth * 2f, gap, straight, year,
                    RoadTool.Section != null && RoadTool.Section.Network != TrackNetwork.Road, KeyInput.Display(KeyIds.RoadBridge), auto);
                return this;
            }

            (BridgeRules rules, BridgeLoads loads, float width, int gap, bool straight, int year, string language, UnitSystem units) m_ForLine;

            /// <summary>The same for a line that is not a road or track, or a drawn path: what it carries, how wide its deck is and the gap it crosses.</summary>
            public BridgeMenu Fresh(BridgeLoads loads, float width, float gap, bool straight)
            {
                if (m_Frame == UnityEngine.Time.frameCount) return this;
                m_Frame = UnityEngine.Time.frameCount;
                World world = World.DefaultGameObjectInjectionWorld;
                int year = GameSession.TerraformContext == TerraformContext.Game && world != null && world.IsCreated ? UtilityEditor.GameYear(world.EntityManager) ?? 0 : 0;
                var now = (BridgeRules.Current, loads, width, (int)Math.Ceiling(gap), straight, year, Translations.Language, DisplayUnits.System);
                if (now.Equals(m_ForLine) && AutoText != null) return this;
                m_ForLine = now;
                Write(loads, width, gap, straight, year, (loads & (BridgeLoads.Foot | BridgeLoads.Road)) == 0, null, Translations.T("Bridge type chosen by span"));
                return this;
            }

            void Write(BridgeLoads loads, float width, float gap, bool straight, int year, bool track, string key, string auto)
            {
                BridgeRules rules = BridgeRules.Current;
                int count = rules.Forms.Length;
                if (FormText.Length != count) (FormText, FormRefusal, FormPrice) = (new string[count], new string[count], new HudPrice[count]);
                AutoText = WithKey(auto, key);
                for (int i = 0; i < PierText.Length; i++) PierText[i] = BuildProblemText.BridgePierName((BridgePierForm)i);
                for (int i = 0; i < count; i++)
                {
                    BridgeFormSpec form = rules.Forms[i];
                    // TRANSLATORS: a bridge design in the bridge menu, on mouse-over. {0} is its name (Viaduct, Arch, Bascule), {1} the longest span it can have, a length
                    FormText[i] = Translations.T("{0}, spans up to {1}", BuildProblemText.BridgeFormName(form.Family, form.Form), DisplayUnits.Length(form.MaxSpan));
                    FormPrice[i] = width <= 0f ? HudPrice.None : HudPrice.PerKm((long)Math.Round(rules.CostOf(form) * rules.LoadFactor(form, loads) * width * 1000.0 * 100.0));
                    FormRefusal[i] = BridgeChoice.Refusal(form, gap, loads, year, gap > 0f ? straight : !form.BentOnly, width) is BridgeIssue issue ? BuildProblemText.BridgeSentence(issue, track, null) : null;
                }

                for (int g = 0; g < FamilyText.Length; g++)
                {
                    FamilyText[g] = WithKey(BuildProblemText.BridgeGroupName((BridgeGroup)g), key);
                    string why = null;
                    bool any = false;
                    for (int i = 0; i < count && !any; i++)
                    {
                        if ((int)rules.Forms[i].Group != g || !rules.Forms[i].Offered) continue;
                        any = FormRefusal[i] == null;
                        why ??= FormRefusal[i];
                    }

                    FamilyRefusal[g] = any ? null : why;
                }
            }

            static string WithKey(string text, string key) => key == null ? text : Ui.WithKey(text, key);

            /// <summary>The design a click on a family takes: the one in hand where it is of that family, else its first that can be had.</summary>
            public BridgeFormSpec Pick(BridgeGroup group) => Pick(group, InHand());

            public BridgeFormSpec Pick(BridgeGroup group, BridgeFormSpec inHand)
            {
                if (inHand != null && inHand.Group == group) return inHand;
                IReadOnlyList<BridgeFormSpec> forms = BridgeRules.Current.Forms;
                for (int i = 0; i < forms.Count; i++)
                {
                    if (forms[i].Group == group && forms[i].Offered && FormRefusal[i] == null) return forms[i];
                }

                return First(group);
            }

            /// <summary>The design the road tool has in hand; null where the game picks.</summary>
            public static BridgeFormSpec InHand() => RoadTool.Bridge.Type() is BridgeType type ? BridgeRules.Current.FormOf(type, RoadTool.BridgeForm) : null;

            public static BridgeFormSpec First(BridgeGroup group)
            {
                foreach (BridgeFormSpec f in BridgeRules.Current.Forms)
                {
                    if (f.Group == group && f.Offered) return f;
                }

                return BridgeRules.Current.Forms[0];
            }

            public static int Count(BridgeGroup group)
            {
                int n = 0;
                foreach (BridgeFormSpec f in BridgeRules.Current.Forms) n += f.Group == group && f.Offered ? 1 : 0;
                return n;
            }

            /// <summary>The family's name for the tool search, in English.</summary>
            public static string Name(BridgeGroup group) => group switch
            {
                BridgeGroup.Truss => Translations.Mark("Truss bridges"),
                BridgeGroup.Arch => Translations.Mark("Arch bridges"),
                BridgeGroup.CableStayed => Translations.Mark("Cable-stayed bridges"),
                BridgeGroup.Suspension => Translations.Mark("Suspension bridges"),
                BridgeGroup.Movable => Translations.Mark("Bridges that open for boats"),
                _ => Translations.Mark("Beam bridges: viaducts and girders"),
            };

            public static string Word(BridgeGroup group) => group switch
            {
                BridgeGroup.Truss => "truss", BridgeGroup.Arch => "arch", BridgeGroup.CableStayed => "cable-stayed", BridgeGroup.Suspension => "suspension", BridgeGroup.Movable => "movable", _ => "beam",
            };

            public static string Word(BridgePierForm form) => BridgePiers.Word(form);
        }
    }
}
