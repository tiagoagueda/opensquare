using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>atc</c> and <c>airspace</c> console commands (issue #1418): the air
    /// traffic control of the airport where the camera looks, and the restricted
    /// areas over the map (see docs/COMMANDS.md and docs/AVIATION.md "Air traffic control").
    /// </summary>
    static class AtcConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "atc",
                Usage = "[contract on|off | mitigate | kit rnav|cat1|cat2|cat3 [radar]]",
                Help = "Shows the air traffic control of the airport where the camera looks (its tier, rate, each runway end's approach and minima, the arrival gap, the weather, what the city round it does), sets whether the city runs a contract tower, buys the radar's wind-turbine mitigation, or adds a navigation kit.",
                Run = RunAtc,
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "airspace",
                Usage = "[add prohibited|restricted|danger <radius> [ceiling] [name] | remove <number>]",
                Help = "Lists the control zones, terminal areas and restricted areas over the map, draws a restricted area round where the camera looks (a radius and a ceiling in metres), or takes one away.",
                Run = RunAirspace,
            });
        }

        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        static bool Open() => World.DefaultGameObjectInjectionWorld != null && World.DefaultGameObjectInjectionWorld.IsCreated;

        static string RunAtc(string[] args)
        {
            if (!Open()) return Translations.T("No city is open.");
            float3 at = ViewCentre();
            Airport a = AirportEditor.Book(Em).FindAt(at.x, at.z);
            if (a == null) return Translations.T("No airport where the camera looks.");
            if (a.IsLegacy) return Translations.T("This airport has the old fixed layout: airport convert turns it into parts.");
            string word = args.Length > 0 ? args[0].ToLowerInvariant() : null;
            switch (word)
            {
                case null:
                    return Status(a);
                case "contract":
                {
                    string how = args.Length > 1 ? args[1].ToLowerInvariant() : "";
                    if (how != "on" && how != "off") return Translations.T("Use: atc contract on|off.");
                    CommandQueue.Enqueue(new SetAirportContractTowerCommand(a.Number, how == "on"));
                    return how == "on"
                        // TRANSLATORS: Console output of the atc command. {0} is the airport's number
                        ? Translations.T("The city pays the tower's staff at airport {0}.", a.Number)
                        // TRANSLATORS: Console output of the atc command. {0} is the airport's number
                        : Translations.T("The state's air navigation service runs the tower at airport {0}.", a.Number);
                }

                case "mitigate":
                {
                    int n = 0;
                    foreach (AirportPart p in a.Plan.Of(AirportPartKind.SurveillanceRadar))
                    {
                        if (p.Has(AtcParts.Mitigated)) continue;
                        CommandQueue.Enqueue(new MitigateAirportRadarCommand(a.Number, p.Id));
                        n++;
                    }

                    // TRANSLATORS: Console output of the atc command. {0} is how many radars
                    return n == 0 ? Translations.T("No radar here needs the mitigation.") : Translations.T("Buying the wind-turbine mitigation for {0} radars.", n);
                }

                case "kit":
                    return Kit(a, args);
                default:
                    return Translations.T("Use: atc, atc contract on|off, atc mitigate, or atc kit rnav|cat1|cat2|cat3 [radar].");
            }
        }

        static string Status(Airport a)
        {
            AtcStatus s = a.Atc;
            AtcGate gate = AirportSystem.Of(World.DefaultGameObjectInjectionWorld)?.Gate;
            AtcWeather w = gate?.Weather ?? AtcWeather.Fine;
            var sb = new StringBuilder();
            // TRANSLATORS: Console output of the atc command. {0} is the tier (windsock, AFIS, tower, remote tower); {1} movements an hour; {2} the share of the tower's posts filled, percent
            sb.Append(Translations.T("{0}: {1} movements an hour, staff {2:0}%.", TierName(s.Tier), a.Capacity.RunwayMovementsPerHour, a.AtcStaffing * 100)).Append('\n');
            // TRANSLATORS: Console output of the atc command: what the airport's control can do. {0} and {1} are yes or no
            sb.Append(Translations.T("Instrument approaches: {0}; at night: {1}.", YesNo(s.Instrument), YesNo(s.Night))).Append('\n');
            foreach (RunwayEndAtc e in s.Ends)
            {
                // TRANSLATORS: Console output of the atc command. {0} is the runway part; {1} the end (A or B); {2} the approach category; {3} the decision height; {4} the visibility needed; {5} the take-off visibility
                sb.Append(Translations.T("Runway {0} end {1}: {2}, minima {3} and {4}, take-off {5}.", e.RunwayId, e.End == 0 ? "A" : "B", CategoryName(e.Category),
                    Core.Setup.DisplayUnits.Height(e.DecisionHeightM), Core.Setup.DisplayUnits.Length(e.VisibilityM), Core.Setup.DisplayUnits.Length(e.TakeOffVisibilityM)));
                if (e.Missing.Length > 0) sb.Append(" ").Append(Translations.T(e.Missing));
                RunwayWeather now = s.Weather(e.RunwayId, e.End, w, gate?.IsNight ?? false);
                // TRANSLATORS: Console output of the atc command. {0} is whether it is open now; {1} the gap between arrivals, seconds
                sb.Append(' ').Append(Translations.T("Now {0}, arrivals {1:0} s apart.", WeatherName(now), s.GapS(e.RunwayId, e.End, w))).Append('\n');
            }

            if (a.AtcSurvey != null)
            {
                foreach (AirportFinding f in a.AtcSurvey.Findings)
                {
                    sb.Append("! ").Append(Translations.T(f.Message, f.Args));
                    // TRANSLATORS: Console output in the airport console commands. {0} is a part's number
                    if (f.PartId != 0) sb.Append(Translations.T(" (part {0})", f.PartId));
                    sb.Append('\n');
                }
            }

            // TRANSLATORS: Console output of the atc command. {0} is the weather (visibility and ceiling, in English); {1} the planes diverted so far
            sb.Append(Translations.T("Weather: {0}. Diversions so far: {1}.", w.ToString(), AirTrafficSession.Traffic.Diversions));
            return sb.ToString();
        }

        /// <summary>Adds a navigation kit's parts to the airport (each paid for as a part).</summary>
        static string Kit(Airport a, string[] args)
        {
            string level = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            AtcKitLevel kit = level switch
            {
                "rnav" => AtcKitLevel.Rnav,
                "cat1" => AtcKitLevel.Cat1,
                "cat2" => AtcKitLevel.Cat2,
                "cat3" => AtcKitLevel.Cat3,
                _ => AtcKitLevel.None,
            };
            if (kit == AtcKitLevel.None) return Translations.T("Use: atc kit rnav|cat1|cat2|cat3 [radar].");
            bool radar = args.Length > 2 && args[2].ToLowerInvariant() == "radar";
            AirportPart runway = a.Plan.First(AirportPartKind.Runway);
            AirportPart tower = AtcSiting.ViewPoint(a.Plan);
            (float x, float z) groundRadar = tower != null ? (tower.At.x + 30f, tower.At.z) : (a.Runway.CentreX, a.Runway.CentreZ);
            var parts = new List<AirportPart>();
            AtcParts.AddKit(kit, radar, a.Runway, runway, a.Side, groundRadar, p =>
            {
                parts.Add(p);
                return p;
            });
            foreach (AirportPart p in parts) CommandQueue.Enqueue(new AddAirportPartCommand(a.Number, p));
            // TRANSLATORS: Console output of the atc command. {0} is how many parts; {1} the airport's number
            return Translations.T("Adding {0} navigation parts to airport {1}.", parts.Count, a.Number);
        }

        static string RunAirspace(string[] args)
        {
            if (!Open()) return Translations.T("No city is open.");
            AirportSystem system = AirportSystem.Of(World.DefaultGameObjectInjectionWorld);
            if (system == null) return Translations.T("No city is open.");
            string word = args.Length > 0 ? args[0].ToLowerInvariant() : null;
            switch (word)
            {
                case null:
                case "list":
                {
                    var sb = new StringBuilder();
                    List<AirspaceShape> shapes = AtcAirspace.Overlay(system.AirspaceSites(), AirTrafficSession.AirspaceIn(World.DefaultGameObjectInjectionWorld), system.Restricted);
                    int zones = 0, terminal = 0;
                    foreach (AirspaceShape s in shapes)
                    {
                        if (s.Kind == AirspaceShapeKind.ControlZone) zones++;
                        else if (s.Kind == AirspaceShapeKind.TerminalArea) terminal++;
                    }

                    // TRANSLATORS: Console output of the airspace command. {0} is how many control zone shapes; {1} how many terminal area ribbons
                    sb.Append(Translations.T("{0} control zone shapes, {1} terminal area ribbons.", zones, terminal)).Append('\n');
                    foreach (RestrictedArea r in system.Restricted.All)
                    {
                        // TRANSLATORS: Console output of the airspace command. {0} is the area's number; {1} its kind; {2} its name; {3} its radius; {4} its floor; {5} its ceiling
                        sb.Append(Translations.T("{0}: {1} {2}, radius {3}, from {4} to {5}.", r.Number, KindName(r.Kind), r.Name, Core.Setup.DisplayUnits.Length(r.RadiusM),
                            Core.Setup.DisplayUnits.Height(r.FloorM), Core.Setup.DisplayUnits.Height(r.CeilingM))).Append('\n');
                    }

                    return sb.ToString().TrimEnd();
                }

                case "add":
                {
                    RestrictedAreaKind? kind = args.Length > 1 ? args[1].ToLowerInvariant() switch
                    {
                        "prohibited" => RestrictedAreaKind.Prohibited,
                        "restricted" => RestrictedAreaKind.Restricted,
                        "danger" => RestrictedAreaKind.Danger,
                        _ => (RestrictedAreaKind?)null,
                    } : null;
                    if (kind == null || args.Length < 3 || !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float radius))
                    {
                        return Translations.T("Use: airspace add prohibited|restricted|danger <radius> [ceiling] [name].");
                    }

                    float ceiling = 3000f;
                    int nameFrom = 3;
                    if (args.Length > 3 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float c))
                    {
                        ceiling = c;
                        nameFrom = 4;
                    }

                    string name = args.Length > nameFrom ? string.Join(" ", args, nameFrom, args.Length - nameFrom) : string.Empty;
                    float3 at = ViewCentre();
                    CommandQueue.Enqueue(new AddRestrictedAreaCommand(kind.Value, at.x, at.z, radius, 0f, ceiling, name));
                    // TRANSLATORS: Console output of the airspace command. {0} is the area's kind
                    return Translations.T("Drawing a {0} area where the camera looks.", KindName(kind.Value));
                }

                case "remove":
                {
                    if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                    {
                        return Translations.T("Use: airspace remove <number>.");
                    }

                    CommandQueue.Enqueue(new RemoveRestrictedAreaCommand(n));
                    // TRANSLATORS: Console output of the airspace command. {0} is the area's number
                    return Translations.T("Taking restricted area {0} away.", n);
                }

                default:
                    return Translations.T("Use: airspace, airspace add prohibited|restricted|danger <radius> [ceiling] [name], or airspace remove <number>.");
            }
        }

        static string YesNo(bool b) => b ? Translations.T("yes") : Translations.T("no");

        static string TierName(AtcTier t) => t switch
        {
            // TRANSLATORS: An airport's air traffic control: only a windsock, nobody in charge. Short text: keep the translation short too
            AtcTier.Windsock => Translations.T("Windsock only"),
            // TRANSLATORS: An airport's air traffic control: an aerodrome flight information service. Short text: keep the translation short too
            AtcTier.Afis => Translations.T("AFIS"),
            // TRANSLATORS: An airport's air traffic control: a remote tower, watched by cameras on a mast. Short text: keep the translation short too
            AtcTier.RemoteTower => Translations.T("Remote tower"),
            // TRANSLATORS: An airport's air traffic control. Short text: keep the translation short too
            _ => Translations.T("Control tower"),
        };

        static string CategoryName(ApproachCategory c) => c switch
        {
            // TRANSLATORS: A runway end's approach. Short text: keep the translation short too
            ApproachCategory.NonPrecision => Translations.T("non-precision"),
            // TRANSLATORS: A runway end's approach: ILS category I. Short text: keep the translation short too
            ApproachCategory.CatI => Translations.T("CAT I"),
            // TRANSLATORS: A runway end's approach: ILS category II. Short text: keep the translation short too
            ApproachCategory.CatII => Translations.T("CAT II"),
            // TRANSLATORS: A runway end's approach: ILS category III. Short text: keep the translation short too
            ApproachCategory.CatIII => Translations.T("CAT III"),
            // TRANSLATORS: A runway end's approach: by sight only. Short text: keep the translation short too
            _ => Translations.T("visual"),
        };

        static string WeatherName(RunwayWeather w) => w switch
        {
            // TRANSLATORS: A runway end now: the weather is below its landing minima. Short text: keep the translation short too
            RunwayWeather.BelowLanding => Translations.T("below the landing minima"),
            // TRANSLATORS: A runway end now: the weather is below its take-off minima. Short text: keep the translation short too
            RunwayWeather.BelowTakeOff => Translations.T("below the take-off minima"),
            // TRANSLATORS: A runway end now: closed for the night. Short text: keep the translation short too
            RunwayWeather.Night => Translations.T("closed for the night"),
            // TRANSLATORS: A runway end now: open. Short text: keep the translation short too
            _ => Translations.T("open"),
        };

        static string KindName(RestrictedAreaKind k) => k switch
        {
            // TRANSLATORS: A kind of airspace no aircraft may enter. Short text: keep the translation short too
            RestrictedAreaKind.Prohibited => Translations.T("prohibited"),
            // TRANSLATORS: A kind of airspace aircraft may enter only with leave. Short text: keep the translation short too
            RestrictedAreaKind.Restricted => Translations.T("restricted"),
            // TRANSLATORS: A kind of airspace with danger to aircraft (firing ranges). Short text: keep the translation short too
            _ => Translations.T("danger"),
        };

        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null) return float3.zero;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (MapSession.HasMap && MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return new float3(hit.x, 0f, hit.z);
            var ground = new Plane(Vector3.up, Vector3.zero);
            return ground.Raycast(ray, out float distance) ? (float3)ray.GetPoint(distance) : new float3(camera.transform.position.x, 0f, camera.transform.position.z);
        }
    }
}
