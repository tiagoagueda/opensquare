using System;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Console commands for roads: pick the preset the road tool builds and
    /// compose its cross-section, and look at the lane network. Choosing a
    /// cross-section is local to this computer; building with it goes through
    /// the command queue like any road.
    /// </summary>
    static class RoadConsoleCommands
    {
        public static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "road",
                Usage = "[list | cost [metres] | <preset> | parking|bikes|sidewalks|median|narrow on|off | <supplement> on|off | parking parallel|angled|perpendicular | bays disabled|ev|loading|taxi|police|ambulance|motorcycle <per 100 m> | charger ac|ac22|dc|dc150 | surface <lane> <surface> | tram <surface> | utility <kind> on|off | gauge standard|metre|<mm> | speed <km/h> | slope [terrain|adapt|elevated|tunnel] | bridge [auto|viaduct|girder|arch|cable|suspension|bascule|swing|lift] | height [<m>] | dig [auto|cut|tbm|blast|immersed|floating] | bores [auto|one|twin] | form [auto|plain|service|decks|arch] | mooring [auto|cables|floats] | fittings [none|ducts|cooling|shuttles] | ramps [auto|gentle|normal|steep] | tunnel-sidewalks [road|none] | tunnel-overhead [auto|rail|catenary|wire] | mouths [auto|cutting|straight [<end>]] | portals [<start> [<end>]] | services [road|own|utilities|energy|all] | lines [<line> on|off | none] | roundabout [compact|single|two-lane|turbo|signalised] [here [depth]]]",
                Help = "Chooses and composes the cross-section the road tool builds, how it meets the ground (slope), the bridge type of elevated roads, and how high new road ends stand; roundabout picks the roundabout size, or places one where the camera looks (here). cost prices it (default 100 m) and shows the network's upkeep. Supplements: water, gas, fibre, lv, mv, sewer, storm, heating, bus, wide, narrow-pavements, trees, tram, trolleybus. Without arguments, shows it.",
                Run = Road,
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "junction",
                Usage = "[auto | none | priority | stop | lights | toll <euros> | gantry <euros> | green <s> | offset <s|auto> | arm <n> major|yield|stop|auto | crossing <n> marked|unmarked|none|auto | reset]",
                Help = "Shows or sets how the junction where the camera looks is controlled, and each road's sign and crossing (roads numbered as shown). toll and gantry along a road make a node there.",
                Run = Junction,
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "structure",
                Usage = "[add <preset> right|left|below|above]",
                Help = "Shows what the bridge or tunnel where the camera looks carries, or adds a deck to it (issue #34): a railway or road beside its own deck (right or left, a barrier between; in a tunnel, a second cell), or on a second level below or above it (bridges only). The new deck has its own ends: lay its approaches with the road tool.",
                Run = Structure,
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "lanes",
                Help = "Counts the lanes, turns and junctions of the lane network, by how junctions are controlled.",
                Run = _ => Lanes(),
            });
        }

        static string Describe(CrossSection section)
        {
            var text = new StringBuilder();
            text.Append($"{Translations.T(section.Name ?? section.Id)} · {section.TotalWidth:0.##} m · {section.SpeedLimit * 3.6f:0} km/h\n");
            text.Append(section.ToString());
            if (section.Modules.Count > 0)
            {
                text.Append("\n" + string.Join(", ", section.Modules.Select(m => m.ToString())));
            }

            return text.ToString();
        }

        /// <summary>The price of a length of the chosen road by item, its upkeep, its owner, and the whole network's upkeep.</summary>
        static string Cost(CrossSection section, float metres)
        {
            var text = new StringBuilder();
            RoadCostEstimate build = RoadCosts.Build(section, metres);
            RoadCostEstimate upkeep = RoadCosts.UpkeepPerYear(section, metres);
            // TRANSLATORS: Console output in the road console commands. {0} is a length; {1} is the t; {2} is an amount of money; {3} is an amount of money
            text.Append(Translations.T("{0} of {1}: {2} to build, {3} a year to keep.", DisplayUnits.Length(metres),
                Translations.T(section.Name ?? section.Id), DisplayUnits.Money(build.Total / 100.0), DisplayUnits.Money(upkeep.Total / 100.0)));
            foreach (RoadCostItem item in RoadCostEstimate.Items)
            {
                if (build[item] > 0)
                {
                    text.Append($"\n  {Translations.T(RoadCostEstimate.Name(item))}: {DisplayUnits.Money(build[item] / 100.0)} · {DisplayUnits.Money(upkeep[item] / 100.0)}");
                }
            }

            text.Append("\n" + (RoadCosts.IsState(section)
                ? Translations.T("The state's road: only the central government (god mode) builds, changes or removes it, and pays for it.")
                : Translations.T("The municipality's road.")));
            RoadTotals totals = RoadCosts.Totals;
            // TRANSLATORS: Console output in the road console commands. {0} is a length; {1} is an amount of money; {2} is a length; {3} is an amount of money
            text.Append("\n" + Translations.T("Network: the city's {0}, {1} a year; the state's and others' {2}, {3} a year.",
                DisplayUnits.Length(totals.MunicipalMetres), DisplayUnits.Money(Difficulty.Upkeep(totals.MunicipalUpkeepPerYearCents) / 100.0),
                DisplayUnits.Length(totals.OtherMetres), DisplayUnits.Money(totals.OtherUpkeepPerYearCents / 100.0)));
            return text.ToString();
        }

        static string Road(string[] args)
        {
            if (args.Length == 0)
            {
                return Describe(RoadTool.Section);
            }

            string word = args[0].ToLowerInvariant();
            if (word == "slope")
            {
                return Slope(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            if (word == "roundabout")
            {
                return Roundabout(args.Skip(1).Select(a => a.ToLowerInvariant()).ToArray());
            }

            if (word == "cost")
            {
                float metres = 100f;
                if (args.Length > 1 && !float.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out metres))
                {
                    return Translations.T("Usage: road cost [metres]");
                }

                return Cost(RoadTool.Section, Mathf.Max(1f, metres));
            }

            if (word == "piers")
            {
                return Piers(args.Length > 1 ? args[1].ToLowerInvariant().Replace('_', '-') : null);
            }

            if (word == "bridge")
            {
                return Bridge(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            if (word == "height")
            {
                return Height(args.Length > 1 ? args[1] : null);
            }

            // Retaining walls instead of slopes (#571).
            if (word == "walls")
            {
                string arg = args.Length > 1 ? args[1].ToLowerInvariant() : null;
                if (arg == "on" || arg == "yes") RoadTool.Walls = true;
                else if (arg == "off" || arg == "no") RoadTool.Walls = false;
                else if (arg != null) return Translations.T("Usage: road walls [on|off]");
                return RoadTool.Walls
                    ? Translations.T("New roads hold their cuttings and embankments with retaining walls.")
                    : Translations.T("New roads have sloped cuttings and embankments.");
            }

            if (word == "services")
            {
                return Services(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            if (word == "lines")
            {
                return Lines(args.Skip(1).Select(a => a.ToLowerInvariant()).ToArray());
            }

            if (word == "bores")
            {
                return Bores(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            if (word == "dig")
            {
                return Dig(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            // The tunnels' form, mooring, extra equipment and entrances (#1679).
            if (word is "form" or "mooring")
            {
                string arg = args.Length > 1 ? args[1].ToLowerInvariant() : null;
                return word == "form" ? Form(arg) : Mooring(arg);
            }

            if (word == "ramps")
            {
                return Ramps(args.Length > 1 ? args[1].ToLowerInvariant() : null);   // #1763
            }

            if (word == "tunnel-sidewalks")
            {
                return TunnelSidewalks(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            if (word == "tunnel-overhead")
            {
                return TunnelOverhead(args.Length > 1 ? args[1].ToLowerInvariant() : null);
            }

            if (word == "mouths")
            {
                return Mouths(args.Skip(1).Select(a => a.ToLowerInvariant()).ToArray());
            }

            if (word is "fittings" or "portals")
            {
                string[] rest = args.Skip(1).Select(a => a.ToLowerInvariant()).ToArray();
                return word == "fittings" ? Fittings(rest) : Portals(rest);
            }

            if (word == "list")
            {
                return string.Join("\n", RoadPresets.Ids.Select(id => $"{id} · {RoadPresets.Get(id).TotalWidth:0.##} m"));
            }

            CrossSection current = RoadTool.Section;
            bool? on = args.Length > 1 ? args[1].ToLowerInvariant() switch
            {
                "on" or "yes" or "1" => true,
                "off" or "no" or "0" => false,
                _ => (bool?)null,
            } : null;

            CrossSection next = null;
            switch (word)
            {
                case "parking" when on.HasValue:
                    next = current.WithParking(RoadSide.Both, on.Value);
                    break;
                case "parking" when args.Length > 1 && KerbParkingChoices.TryParseLayout(args[1], out ParkingLayout layout):
                    next = KerbParkingChoices.SetLayout(current, layout);
                    break;
                case "bays" when args.Length > 2 && KerbParkingChoices.TryParseUse(args[1], out BayUse use) && int.TryParse(args[2], out int perHundred):
                    next = KerbParkingChoices.SetReserved(current, use, perHundred);
                    break;
                case "charger" when args.Length > 1 && KerbParkingChoices.TryParseCharger(args[1], out ChargerKind charger):
                    next = KerbParkingChoices.SetCharger(current, charger);
                    break;
                case "bikes" when on.HasValue:
                    next = current.WithBikeLanes(RoadSide.Both, on.Value);
                    break;
                case "sidewalks" when on.HasValue:
                    next = current.WithSidewalks(RoadSide.Both, on.Value);
                    break;
                case "median" when on.HasValue:
                    next = current.WithMedian(on.Value);
                    break;
                case "narrow" when on.HasValue:
                    next = current.Narrow(on.Value);
                    break;
                case "surface" when args.Length > 2 &&
                    Enum.TryParse(args[1], true, out LaneType laneType) && Enum.TryParse(args[2], true, out Surface surface):
                    next = current.SetSurface(laneType, surface);
                    break;
                case "tram" when !on.HasValue && args.Length > 1 && Enum.TryParse(args[1], true, out Surface tramSurface) &&
                    Enum.IsDefined(typeof(Surface), tramSurface):
                    next = RoadSupplements.PaveTramCorridor(current, tramSurface); // the whole corridor, or tracks laid in it (#1134)
                    break;
                case "utility" when args.Length > 2 && Enum.TryParse(args[1], true, out UtilityKind kind):
                    bool lay = args[2].ToLowerInvariant() is "on" or "yes" or "1";
                    next = current.WithModule(kind, lay, DefaultRating(kind));
                    break;
                case "gauge" when args.Length > 1 && TryGauge(args[1], out int gaugeMm):
                    next = current.WithTrackGauge(gaugeMm);
                    break;
                case "speed" when args.Length > 1 && float.TryParse(args[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float kmh) && kmh > 0f:
                    next = current.WithSpeedLimit(kmh / 3.6f);
                    break;
            }

            if (next == null && on.HasValue && RoadSupplements.TryParse(word, out RoadSupplement supplement))
            {
                next = RoadSupplements.Apply(current, supplement, on.Value);
            }

            if (next == null)
            {
                string id = args[0].Contains('.') ? args[0] : "core." + args[0];
                CrossSection preset = RoadPresets.Get(id, GameSetup.Current.TrafficSides);
                if (preset == null)
                {
                    return Translations.T("No such preset or change. Try: road list");
                }

                next = preset;
            }

            var problems = next.Validate();
            if (problems.Count > 0)
            {
                return string.Join("\n", problems);
            }

            RoadTool.Section = next;
            return Describe(next);
        }

        /// <summary>A track gauge from a name (standard, metre, iberian) or millimetres; 0 is the central guide rail, as "central" (#1307).</summary>
        static bool TryGauge(string word, out int gaugeMm)
        {
            switch (word.ToLowerInvariant())
            {
                case "standard": gaugeMm = Core.Rail.RailRules.StandardGaugeMm; return true;
                case "metre" or "meter": gaugeMm = 1000; return true;
                case "iberian": gaugeMm = 1668; return true;
                case Core.Rail.CentralRail.Word or "central-rail" or "guided" or "0": gaugeMm = Core.Rail.CentralRail.GaugeMm; return true; // no gauge: a central guide rail (#1261)
            }

            return int.TryParse(word, out gaugeMm) && gaugeMm >= 600 && gaugeMm <= 1700;
        }

        /// <summary>Shows or sets how the road tool's roads meet the ground.</summary>
        static string Slope(string word)
        {
            RoadVerticalMode? mode = word switch
            {
                null => RoadTool.Vertical,
                "terrain" or "follow" => RoadVerticalMode.FollowTerrain,
                "adapt" or "cut" or "fill" or "graded" => RoadVerticalMode.ConstantSlopeGraded,
                "elevated" or "viaduct" or "bridge" => RoadVerticalMode.ConstantSlopeElevated,
                "tunnel" => RoadVerticalMode.ConstantSlopeTunnel,
                _ => null,
            };

            if (mode == null)
            {
                return Translations.T("Slopes: terrain, adapt, elevated, tunnel.");
            }

            RoadTool.SetVertical(mode.Value);
            return RoadTool.VerticalName(mode.Value);
        }

        /// <summary>Shows or picks the roundabout size; with "here", places one where the camera looks.</summary>
        static string Roundabout(string[] args)
        {
            bool here = args.Contains("here");
            float depth = 0f; // metres below the ground (#1679)
            string depthWord = args.FirstOrDefault(a => a.Length > 0 && (char.IsDigit(a[0]) || a[0] == '-'));
            if (depthWord != null && (!float.TryParse(depthWord, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out depth)
                || !(math.abs(depth) <= BuildRoundaboutCommand.MaxDepth)))
            {
                // TRANSLATORS: Console output of "road roundabout": the depth typed is no number, or too deep. {0} is the deepest in metres
                return Translations.T("Give the depth below the ground in metres, up to {0}.", (int)BuildRoundaboutCommand.MaxDepth);
            }

            depth = math.abs(depth);
            string sizeWord = args.FirstOrDefault(a => a != "here" && a != depthWord);
            if (sizeWord != null)
            {
                if (!RoundaboutDesign.TryParse(sizeWord, out RoundaboutSize size))
                {
                    return Translations.T("Roundabouts: compact, single, two-lane, turbo, signalised.");
                }

                RoadTool.RoundaboutSize = size;
            }

            RoundaboutSpec spec = RoundaboutDesign.Spec(RoadTool.RoundaboutSize);
            // TRANSLATORS: Console output in the road console commands. {0} is the t; {1} is a length
            string what = Translations.T("{0}, {1} across.", Translations.T(RoundaboutDesign.Name(spec.Size)), DisplayUnits.Length(spec.InscribedDiameter));
            if (!here)
            {
                return what;
            }

            CommandQueue.Enqueue(new BuildRoundaboutCommand(ViewCentre(), spec.Size, Core.GameSession.TerraformContext, depth)
            {
                AsState = Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid),
            });
            return what + " " + Translations.T("Placing it where the camera looks.");
        }

        /// <summary>Shows or sets the bridge type the road tool's elevated roads are built with.</summary>
        static string Bridge(string word)
        {
            if (word == null) return RoadTool.BridgeName(RoadTool.Bridge, RoadTool.BridgeForm);
            if (!TryDesign(word, out BridgeStyle style, out BridgeForm form))
            {
                // TRANSLATORS: a console answer: the words "road bridge" takes. {0} is a list of them, which stay as they are.
                return Translations.T("Bridges: {0}.", "auto, " + DesignWords());
            }

            RoadTool.ChooseBridge(style, form);
            return RoadTool.BridgeName(style, form);
        }

        /// <summary>The words of every bridge design, as <see cref="TryDesign"/> takes them.</summary>
        internal static string DesignWords() => string.Join(", ", System.Linq.Enumerable.Select(BridgeRules.Current.Forms, f => f.Key.Replace('_', '-')));

        /// <summary>A bridge design by its name in the ruleset (#1765), with dashes or underscores, or a type by a short name.</summary>
        internal static bool TryDesign(string word, out BridgeStyle style, out BridgeForm form)
        {
            (style, form) = (BridgeStyle.Auto, BridgeForm.Standard);
            if (word == null) return false;
            if (BridgeRules.Current.FormByKey(word.Replace('-', '_')) is BridgeFormSpec design)
            {
                (style, form) = (design.Family.Style(), design.Form);
                return true;
            }

            style = word switch
            {
                "beam" => BridgeStyle.Viaduct,
                "box" => BridgeStyle.Girder,
                "cable" or "stayed" => BridgeStyle.CableStayed,
                "lift" => BridgeStyle.VerticalLift,
                _ => BridgeStyle.Auto,
            };
            return style != BridgeStyle.Auto || word == "auto";
        }

        /// <summary>Shows or sets the form of new bridges' piers (#1765).</summary>
        static string Piers(string word)
        {
            var forms = (BridgePierForm[])Enum.GetValues(typeof(BridgePierForm));
            if (word != null)
            {
                int at = PierForm(word);
                // TRANSLATORS: a console answer: the words "road piers" takes. {0} is a list of them, which stay as they are.
                if (at < 0) return Translations.T("Piers: {0}.", string.Join(", ", System.Linq.Enumerable.Select(forms, BridgePiers.Word)));
                RoadTool.Piers = forms[at];
            }

            return BuildProblemText.BridgePierName(RoadTool.Piers);
        }

        /// <summary>The form of piers a word names; below 0 where none.</summary>
        internal static int PierForm(string word) => Array.FindIndex((BridgePierForm[])Enum.GetValues(typeof(BridgePierForm)), f => BridgePiers.Word(f) == word);

        /// <summary>Shows or sets how high above the ground new road ends stand (constant slopes only).</summary>
        static string Height(string word)
        {
            if (word != null)
            {
                if (!float.TryParse(word, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float metres))
                {
                    // TRANSLATORS: Console output in the road console commands. {0} is the max elevation; {1} is the max depth
                    return Translations.T("Height in metres above the ground, 0 to {0}; in tunnel mode down to -{1}, below the ground.", RoadShape.MaxElevation, RoadShape.MaxDepth);
                }

                RoadTool.Elevation = metres;
            }

            return RoadTool.ElevationText();
        }

        /// <summary>Shows or sets how the road tool's tunnels are dug.</summary>
        static string Dig(string word)
        {
            switch (word)
            {
                case null:
                    return RoadTool.DigName(RoadTool.Dig);
                case "auto":
                    RoadTool.Dig = null;
                    break;
                case "cut":
                    RoadTool.Dig = Core.Underground.DigMethod.CutAndCover;
                    break;
                case "tbm" or "bore":
                    RoadTool.Dig = Core.Underground.DigMethod.TunnelBoring;
                    break;
                case "blast":
                    RoadTool.Dig = Core.Underground.DigMethod.DrillAndBlast;
                    break;
                case "immersed" or "tube":
                    RoadTool.Dig = Core.Underground.DigMethod.ImmersedTube;
                    break;
                case "floating" or "float":
                    RoadTool.Dig = Core.Underground.DigMethod.Floating;
                    return RoadTool.DigName(RoadTool.Dig) + ". " + Translations.T(Core.Underground.TunnelForms.NeverBuilt);
                default:
                    // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                    return Translations.T("Dig methods: auto, cut, tbm, blast, immersed, floating.");
            }

            return RoadTool.DigName(RoadTool.Dig);
        }

        /// <summary>Shows or sets the form of the road tool's tunnels (#1679).</summary>
        static string Form(string word)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            Core.Underground.TunnelForm? form = word switch
            {
                null => wish.Form,
                "auto" => Core.Underground.TunnelForm.Auto,
                "plain" => Core.Underground.TunnelForm.Plain,
                "service" => Core.Underground.TunnelForm.ServiceBore,
                "decks" or "double" => Core.Underground.TunnelForm.DoubleDeck,
                "arch" or "flat" => Core.Underground.TunnelForm.FlatArch,
                _ => null,
            };
            if (form == null)
            {
                // TRANSLATORS: Console output: the words after the first colon are typed as they are, do not translate them. "structure add" is a command
                return Translations.T("Tunnel forms: auto, plain, service, decks, arch. For a shared box use: structure add");
            }

            wish.Form = form.Value;
            RoadTool.Tunnel = wish;
            // A form the road or track in hand cannot have is not built (#1763): say why.
            return Simulation.Underground.UndergroundTunnels.FormRefusal(RoadTool.Section, wish.Form, RoadTool.Dig, RoadTool.Layout, wish) is string why
                ? Translations.T(Core.Underground.TunnelForms.Name(wish.Form)) + ". " + Translations.T(why)
                : Translations.T(Core.Underground.TunnelForms.Name(RoadTool.Tunnel.Form));
        }

        /// <summary>Shows or sets how steep the ramps of the road tool's tunnels are (#1763), with the slopes for the road or track in hand.</summary>
        static string Ramps(string word)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            Core.Underground.RampSlope? slope = word switch
            {
                null => wish.Ramps,
                "auto" => Core.Underground.RampSlope.Auto,
                "gentle" => Core.Underground.RampSlope.Gentle,
                "normal" => Core.Underground.RampSlope.Normal,
                "steep" => Core.Underground.RampSlope.Steep,
                _ => null,
            };
            if (slope == null)
            {
                // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                return Translations.T("Tunnel ramps: auto, gentle, normal, steep.");
            }

            wish.Ramps = slope.Value;
            RoadTool.Tunnel = wish;
            string shown = wish.Ramps.ToString().ToLowerInvariant();
            if (RoadTool.Section == null) return shown;
            Core.Underground.GradeLimits limits = Simulation.Underground.UndergroundTunnels.GradesOf(RoadTool.Section);
            return shown + ". " + Core.Roads.BuildProblemText.InsideLimits(limits.Normal, limits.Short, limits.ShortLength);
        }

        /// <summary>Shows or sets whether the road tool's tunnels have their road's sidewalks (#1744).</summary>
        static string TunnelSidewalks(string word)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            if (word != null && word != "road" && word != "none")
            {
                // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                return Translations.T("Sidewalks in new tunnels: road, none.");
            }

            if (word != null)
            {
                wish.NoSidewalks = word == "none";
                RoadTool.Tunnel = wish;
            }

            return Translations.T(Core.Underground.TunnelSidewalkRules.Name(!wish.NoSidewalks));
        }

        /// <summary>Shows or sets how the road tool's tunnels fix their overhead line to the roof (#1757).</summary>
        static string TunnelOverhead(string word)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            Core.Underground.TunnelOverhead? design = word switch
            {
                null => wish.Overhead,
                "auto" => Core.Underground.TunnelOverhead.Unchosen,
                "rail" => Core.Underground.TunnelOverhead.ConductorRail,
                "catenary" => Core.Underground.TunnelOverhead.Catenary,
                "wire" => Core.Underground.TunnelOverhead.SingleWire,
                _ => null,
            };
            if (design == null)
            {
                // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                return Translations.T("Overhead line in new tunnels: auto, rail, catenary, wire.");
            }

            wish.Overhead = design.Value;
            RoadTool.Tunnel = wish;
            string name = Translations.T(Core.Underground.TunnelOverheads.Name(wish.Overhead));
            if (RoadTool.Section == null) return name;
            // What the line in hand gets: a design it cannot have is built as the game's pick.
            Core.Underground.OverheadLine line = Core.Underground.TunnelOverheads.Line(RoadTool.Section);
            if (!line.Wired) return name + ". " + Translations.T("This line has no overhead wires.");
            Core.Underground.TunnelOverhead built = Core.Underground.TunnelOverheads.Built(wish.Overhead, line);
            if (wish.Overhead != Core.Underground.TunnelOverhead.Unchosen && built != wish.Overhead)
            {
                name += ". " + Translations.T(Core.Underground.TunnelOverheads.Problem(wish.Overhead, line));
            }

            if (built != wish.Overhead) name += " " + Translations.T(Core.Underground.TunnelOverheads.Name(built)) + ".";
            float slows = Core.Underground.TunnelOverheads.Slows(built, line.Kmh);
            return slows > 0f
                ? name + " " + Translations.T(Core.Underground.TunnelOverheads.SlowsText, Translations.T(Core.Underground.TunnelOverheads.Name(built)), DisplayUnits.Speed(slows))
                : name;
        }

        /// <summary>Shows or sets what holds the road tool's floating tunnels (#1679).</summary>
        static string Mooring(string word)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            Core.Underground.TunnelMooring? mooring = word switch
            {
                null => wish.Mooring,
                "auto" => Core.Underground.TunnelMooring.None,
                "cables" or "tethers" => Core.Underground.TunnelMooring.Tethers,
                "floats" or "pontoons" => Core.Underground.TunnelMooring.Pontoons,
                _ => null,
            };
            if (mooring == null)
            {
                // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                return Translations.T("Floating tunnels are held by: auto, cables, floats.");
            }

            wish.Mooring = mooring.Value;
            RoadTool.Tunnel = wish;
            return Translations.T(Core.Underground.TunnelForms.Name(wish.Mooring));
        }

        /// <summary>Shows or sets the extra equipment of the road tool's railway tunnels (#1679).</summary>
        static string Fittings(string[] words)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            if (words.Length > 0)
            {
                wish.Fittings = Core.Underground.TunnelFittings.None;
                foreach (string word in words)
                {
                    switch (word)
                    {
                        case "none": break;
                        case "ducts": wish.Fittings |= Core.Underground.TunnelFittings.ReliefDucts; break;
                        case "cooling": wish.Fittings |= Core.Underground.TunnelFittings.Cooling; break;
                        case "shuttles": wish.Fittings |= Core.Underground.TunnelFittings.WideShuttles; break;
                        default:
                            // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                            return Translations.T("Extra tunnel equipment: none, ducts, cooling, shuttles.");
                    }
                }

                RoadTool.Tunnel = wish;
            }

            // What the line in hand gets of it (#1763): ducts need twin bores, and shuttles a main line.
            return RoadTool.Tunnel.Fittings.ToString();
        }

        /// <summary>Shows or sets how new roads come to their tunnels' mouths, one way for both ends or one for each (#1763).</summary>
        static string Mouths(string[] words)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            if (words.Length > 0)
            {
                if (!Approach(words[0], out Core.Underground.MouthApproach start) || !Approach(words[words.Length > 1 ? 1 : 0], out Core.Underground.MouthApproach end))
                {
                    // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                    return Translations.T("Ways to a tunnel's entrances, one for both ends or one for each: auto, cutting, straight.");
                }

                (wish.ApproachStart, wish.ApproachEnd) = (start, end);
                RoadTool.Tunnel = wish;
            }

            return $"{wish.ApproachStart} · {wish.ApproachEnd}";
        }

        static bool Approach(string word, out Core.Underground.MouthApproach approach) =>
            Enum.TryParse(word, true, out approach) && Enum.IsDefined(typeof(Core.Underground.MouthApproach), approach);

        /// <summary>Shows or sets the entrances of the road tool's tunnels, where the road starts and ends, each with a hood's length if wanted (#1679).</summary>
        static string Portals(string[] words)
        {
            Core.Underground.TunnelWish wish = RoadTool.Tunnel;
            if (words.Length > 0)
            {
                if (!Entrance(words[0], out Core.Underground.TunnelPortalKind start, out float startHood) ||
                    !Entrance(words[words.Length > 1 ? 1 : 0], out Core.Underground.TunnelPortalKind end, out float endHood))
                {
                    // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them. {0} is a list of them
                    return Translations.T("Entrances, one for both ends or one for each, a hood with its metres as hood:40: {0}",
                        string.Join(", ", Enum.GetNames(typeof(Core.Underground.TunnelPortalKind)).Select(n => n.ToLowerInvariant())));
                }

                wish.PortalStart = start;
                wish.HoodStart = startHood;
                wish.PortalEnd = end;
                wish.HoodEnd = endHood;
                RoadTool.Tunnel = wish;
            }

            return $"{wish.PortalStart} {wish.HoodStart:0} m · {wish.PortalEnd} {wish.HoodEnd:0} m";
        }

        static bool Entrance(string word, out Core.Underground.TunnelPortalKind kind, out float hood)
        {
            string[] parts = word.Split(':');
            hood = 0f;
            return Enum.TryParse(parts[0], true, out kind) && Enum.IsDefined(typeof(Core.Underground.TunnelPortalKind), kind)
                && (parts.Length == 1 || (float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hood)
                    && hood >= 0f && hood <= Core.Underground.PressureWave.MaxHood));
        }

        /// <summary>Shows or sets how the bores of the road tool's tunnels are laid out.</summary>
        static string Bores(string word)
        {
            switch (word)
            {
                case null:
                    break;
                case "auto":
                    RoadTool.Layout = Core.Underground.TunnelLayout.Auto;
                    break;
                case "one" or "single":
                    RoadTool.Layout = Core.Underground.TunnelLayout.SingleBore;
                    break;
                case "twin" or "two":
                    RoadTool.Layout = Core.Underground.TunnelLayout.TwinBore;
                    break;
                default:
                    return Translations.T("Bore layouts: auto, one, twin.");
            }

            return RoadTool.LayoutName(RoadTool.Layout);
        }

        /// <summary>Shows or sets the utility lines the road tool's tunnels carry.</summary>
        static string Services(string word)
        {
            switch (word)
            {
                case null:
                    break;
                case "road" or "none":
                    RoadTool.Services = TunnelServices.AsTheRoad;
                    break;
                case "own":
                    RoadTool.Services = TunnelServices.Own;
                    break;
                case "utilities":
                    RoadTool.Services = TunnelServices.Utilities;
                    break;
                case "energy":
                    RoadTool.Services = TunnelServices.Energy;
                    break;
                case "all":
                    RoadTool.Services = TunnelServices.All;
                    break;
                default:
                    return Translations.T("Tunnel services: road, own, utilities, energy, all.");
            }

            return RoadTool.Services == TunnelServicePresets.Mixed ? LinesNow() : TunnelServicePresets.Name(RoadTool.Services) + ".";
        }

        /// <summary>Shows or sets, one by one, the utility lines the road tool's tunnels carry (#1745).</summary>
        static string Lines(string[] args)
        {
            if (args.Length == 1 && args[0] == "none")
            {
                RoadTool.Lines = Core.Underground.BoreLineSet.None;
            }
            else if (args.Length == 2 && Core.Underground.BoreLines.TryParse(args[0], out Core.Underground.BoreLine line) && (args[1] == "on" || args[1] == "off"))
            {
                RoadTool.Lines = Core.Underground.BoreLines.With(RoadTool.Lines, line, args[1] == "on");
            }
            else if (args.Length > 0)
            {
                // TRANSLATORS: Console output: how to use "road lines". The words in the list are typed as they are: do not translate them
                return Translations.T("Usage: road lines [<line> on|off | none]. Lines: water, sewer, storm, lv, mv, hv, transmission, gas, heating, fibre, telephone, cable-tv.");
            }

            return LinesNow();
        }

        /// <summary>The lines the road tool's tunnels and bridges carry besides the road's own, in a sentence.</summary>
        static string LinesNow()
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (Core.Underground.BoreLine each in Core.Underground.BoreLines.In(RoadTool.Lines))
            {
                names.Add(Translations.T(Core.Underground.BoreLines.Name(each)));
            }

            return names.Count == 0
                ? TunnelServicePresets.Name(TunnelServices.AsTheRoad) + "."
                // TRANSLATORS: Console output of "road lines" and "road services". {0} is a list of utility lines, such as "Water main, Fibre"
                : Translations.T("Tunnels and bridges carry: {0}.", string.Join(", ", names));
        }

        static ushort DefaultRating(UtilityKind kind) => kind switch
        {
            UtilityKind.Water => 150,   // 150 mm main
            UtilityKind.Power => 4,     // 400 V low voltage
            UtilityKind.Sewage => 300,
            _ => 0,
        };

        // ------------------------------------------------------------ junctions

        static EntityManager? Em
        {
            get
            {
                World world = World.DefaultGameObjectInjectionWorld;
                return world != null && world.IsCreated ? world.EntityManager : (EntityManager?)null;
            }
        }

        /// <summary>Where the camera looks, on the ground.</summary>
        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return float3.zero;
            }

            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (Core.Terrain.MapSession.HasMap && Core.Terrain.MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                return new float3(hit.x, 0f, hit.z);
            }

            var ground = new Plane(Vector3.up, Vector3.zero);
            return ground.Raycast(ray, out float distance) ? (float3)ray.GetPoint(distance) : new float3(camera.transform.position.x, 0f, camera.transform.position.z);
        }

        /// <summary>What the structure where the camera looks carries, or a deck added to it (#34).</summary>
        static string Structure(string[] args)
        {
            if (Em == null)
            {
                return Translations.T("No city is open.");
            }

            EntityManager em = Em.Value;
            float3 view = ViewCentre();
            Entity segment = RoadNetworkEditor.FindSegment(em, view, RoadSpec.SnapRadius, out _);
            if (segment == Entity.Null)
            {
                return Translations.T("No road or railway where the camera looks.");
            }

            if (args.Length == 0)
            {
                Entity host = RoadNetworkEditor.IsCarriedDeck(em, segment, out SharedStructure carried) ? carried.Host : segment;
                if (!RoadNetworkEditor.StructureRange(em, host, out _, out _, out bool tunnel) && host == segment)
                {
                    return Translations.T("There is no bridge or tunnel there to carry it.");
                }

                var text = new StringBuilder();
                // TRANSLATORS: "Tunnel carrying:": Console output in the road console commands. Short text: keep the translation short too | "Bridge carrying:": Console output in the road console commands. Short text: keep the translation short too
                text.Append(tunnel ? Translations.T("Tunnel carrying:") : Translations.T("Bridge carrying:"));
                text.Append($"\n  {Translations.T(SegmentCrossSection.Read(em, host).Name ?? "")}");
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>());
                using Unity.Collections.NativeArray<Entity> decks = query.ToEntityArray(Unity.Collections.Allocator.Temp);
                foreach (Entity deck in decks)
                {
                    SharedStructure share = em.GetComponentData<SharedStructure>(deck);
                    if (share.Host != host) continue;
                    string where = share.Level switch
                    {
                        // TRANSLATORS: Console output in the road console commands. {0} is a length
                        StructureLevel.Below => Translations.T("below, {0} lower", DisplayUnits.Length(-share.Offset)),
                        // TRANSLATORS: Console output in the road console commands. {0} is a length
                        StructureLevel.Above => Translations.T("above, {0} higher", DisplayUnits.Length(share.Offset)),
                        _ => share.Offset < 0f ? Translations.T("beside, on the left") : Translations.T("beside, on the right"),
                    };
                    text.Append($"\n  {Translations.T(SegmentCrossSection.Read(em, deck).Name ?? "")} · {where}");
                }

                return text.ToString();
            }

            if (args[0].ToLowerInvariant() != "add" || args.Length < 3)
            {
                return Translations.T("Usage: structure [add <preset> right|left|below|above]");
            }

            CrossSection section = RoadPresets.Get(args[1], GameSetup.Current.TrafficSides);
            if (section == null)
            {
                // TRANSLATORS: Console output in the road console commands. {0} is the args
                return Translations.T("No preset called {0}.", args[1]);
            }

            StructureLevel level;
            bool left = false;
            switch (args[2].ToLowerInvariant())
            {
                case "right": level = StructureLevel.Beside; break;
                case "left": level = StructureLevel.Beside; left = true; break;
                case "below": level = StructureLevel.Below; break;
                case "above": level = StructureLevel.Above; break;
                default: return Translations.T("Usage: structure [add <preset> right|left|below|above]");
            }

            CommandQueue.Enqueue(new AddStructureDeckCommand(view, section, level, left));
            return Translations.T("Adding a deck to the structure where the camera looks.");
        }

        static string Junction(string[] args)
        {
            if (Em == null)
            {
                return Translations.T("No city is open.");
            }

            EntityManager em = Em.Value;
            float3 view = ViewCentre();
            Entity node = RoadNetworkEditor.FindNode(em, view, SetJunctionCommand.Radius);
            string word = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;

            // Tolls may go along a road, where there is no node yet.
            if ((word == "toll" || word == "gantry") && args.Length > 1 && TryNumber(args[1], out float euros))
            {
                JunctionSettings toll = JunctionSettings.Of(word == "toll" ? IntersectionControl.TollBarrier : IntersectionControl.TollGantry);
                toll.TollCents = (int)math.round(euros * 100f);
                CommandQueue.Enqueue(new SetJunctionCommand(view, toll, alongRoad: true));
                return Translations.T("Putting a toll where the camera looks.");
            }

            if (node == Entity.Null)
            {
                return Translations.T("No junction where the camera looks.");
            }

            float3 at = em.GetComponentData<RoadNode>(node).Position;
            JunctionSettings settings = JunctionEditor.Get(em, node);
            DynamicBuffer<NodeSegment> links = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            var roads = new Entity[links.Length];
            for (int i = 0; i < roads.Length; i++)
            {
                roads[i] = links[i].Segment;
            }

            switch (word)
            {
                case "":
                    return DescribeJunction(em, node, settings, roads);
                case "reset":
                    CommandQueue.Enqueue(new ResetJunctionCommand(at));
                    return Translations.T("Back to the game's choice.");
                case "auto":
                    settings.Override = false;
                    break;
                case "none":
                case "priority":
                case "stop":
                case "lights":
                    settings.Override = true;
                    settings.Control = word switch
                    {
                        "none" => IntersectionControl.Uncontrolled,
                        "priority" => IntersectionControl.Priority,
                        "stop" => IntersectionControl.AllWayStop,
                        _ => IntersectionControl.Signal,
                    };
                    break;
                case "green" when args.Length > 1 && TryNumber(args[1], out float green):
                    settings.GreenMs = (int)math.round(green * 1000f);
                    break;
                case "fixed":
                case "actuated":
                case "adaptive":
                    // Issue #162: how the lights time their stages.
                    settings.Mode = word == "actuated" ? Core.Traffic.SignalMode.Actuated
                        : word == "adaptive" ? Core.Traffic.SignalMode.Adaptive
                        : Core.Traffic.SignalMode.FixedTime;
                    break;
                case "offset" when args.Length > 1:
                    settings.OffsetMs = TryNumber(args[1], out float offset) ? (int)math.round(offset * 1000f) : -1;
                    break;
                case "arm":
                case "crossing":
                {
                    if (args.Length < 3 || !int.TryParse(args[1], out int armNumber) || armNumber < 1 || armNumber > roads.Length)
                    {
                        // TRANSLATORS: Console output in the road console commands. {0} is the length
                        return Translations.T("Give a road number from 1 to {0}; type junction to see them.", roads.Length);
                    }

                    Entity segment = roads[armNumber - 1];
                    ArmSettings arm = JunctionEditor.GetArm(em, node, segment);
                    string value = args[2].ToLowerInvariant();
                    if (word == "arm")
                    {
                        arm.OverrideRule = value != "auto";
                        arm.Rule = value switch { "major" => ApproachRule.Major, "stop" => ApproachRule.Stop, _ => ApproachRule.Yield };
                    }
                    else
                    {
                        arm.Crossing = value switch
                        {
                            "marked" => CrossingRule.Marked,
                            "unmarked" => CrossingRule.Unmarked,
                            "none" => CrossingRule.None,
                            _ => CrossingRule.Auto,
                        };
                    }

                    RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                    float3 towards = at + math.normalizesafe(RoadGeometry.ArmDirection(data.Curve, data.Start == node)) * 20f;
                    CommandQueue.Enqueue(new SetJunctionArmCommand(at, towards, arm));
                    // TRANSLATORS: Console output in the road console commands. {0} is the arm number; {1} is the to string
                    return Translations.T("Road {0}: {1}.", armNumber, arm.ToString());
                }

                default:
                    return Translations.T("Use: junction, junction auto|none|priority|stop|lights, fixed|actuated|adaptive, green <s>, offset <s|auto>, arm <n> major|yield|stop|auto, crossing <n> marked|unmarked|none|auto, toll <euros>, gantry <euros>, reset.");
            }

            if (settings.Override && !JunctionSettings.Allowed(settings.Control, JunctionArms.VehicleArms(em, node)))
            {
                // TRANSLATORS: Console output in the road console commands. {0} is the vehicle arms
                return Translations.T("That does not fit a junction of {0} roads.", JunctionArms.VehicleArms(em, node));
            }

            CommandQueue.Enqueue(new SetJunctionCommand(at, settings));
            return settings.ToString();
        }

        static string DescribeJunction(EntityManager em, Entity node, JunctionSettings settings, Entity[] roads)
        {
            var text = new StringBuilder();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            int j = lanes?.Nodes == null ? -1 : System.Array.IndexOf(lanes.Nodes, node);
            string inForce = j >= 0 && j < lanes.Network.Junctions.Length ? lanes.Network.Junctions[j].Control.ToString() : "?";
            text.Append(settings.Override ? $"{settings} (set)" : $"{inForce} (auto)");
            for (int i = 0; i < roads.Length; i++)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(roads[i]);
                float3 d = RoadGeometry.ArmDirection(data.Curve, data.Start == node);
                float heading = (math.degrees(math.atan2(d.x, d.z)) + 360f) % 360f;
                text.Append($"\n{i + 1}: {heading:0}° · {SegmentCrossSection.Read(em, roads[i]).Name} · {JunctionEditor.GetArm(em, node, roads[i])}");
            }

            return text.ToString();
        }

        static bool TryNumber(string text, out float value) =>
            float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);

        static string Lanes()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            LaneNetworkSingleton singleton = world == null ? null : LaneNetworkSystem.Get(world.EntityManager);
            if (singleton == null)
            {
                return Translations.T("No roads yet.");
            }

            LaneNetwork network = singleton.Network;
            var byControl = network.Junctions.GroupBy(j => j.Control).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
            return $"{network.Lanes.Length} lanes · {network.Turns.Length} turns · {network.Conflicts.Length / 2} conflicts\n" +
                   $"{network.Junctions.Length} junctions: {string.Join(", ", byControl)}";
        }
    }
}
