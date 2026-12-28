using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The road presets that ship with the game, written for right-hand traffic.
    /// They are content: the core.roads package defines them as data, and these
    /// built-in copies are the fallback when no package is loaded (tests, an
    /// empty content folder). Mods add more through their own packages.
    /// </summary>
    public static class RoadPresets
    {
        public const string LocalStreet = "core.local-street";
        public const string LocalStreetParking = "core.local-street-parking";
        public const string OneWayStreet = "core.one-way-street";
        public const string Collector = "core.collector";
        public const string Avenue = "core.avenue";
        public const string RuralRoad = "core.rural-road";
        public const string CountryLane = "core.country-lane";
        public const string Motorway = "core.motorway";
        public const string PedestrianStreet = "core.pedestrian-street";
        public const string NarrowStreet = "core.narrow-street";
        public const string ServicedStreet = "core.serviced-street";
        public const string WideStreet = "core.wide-street";
        public const string TramStreet = "core.tram-street";

        /// <summary>Two lanes each way with a tram's own two tracks down the middle, kerbed off from the traffic.</summary>
        public const string TramAvenue = "core.tram-avenue";

        /// <summary>Tram track on its own right of way, on grass: the tram network away from the streets.</summary>
        public const string TramTrack = "core.tram-track";

        /// <summary>Tram track on its own right of way, on ballast, for faster suburban stretches.</summary>
        public const string TramTrackBallast = "core.tram-track-ballast";

        /// <summary>One tram track on its own right of way, on grass, worked both ways (#1263): passing loops are short stretches of double track.</summary>
        public const string TramSingleTrack = Rail.TramForms.SingleTrackOnGrass;

        /// <summary>A narrow street with gauntlet (interlaced) tram track beside a one-way lane (#1263): both directions in the room of one track, one tram at a time.</summary>
        public const string TramGauntletStreet = Rail.TramForms.GauntletStreet;
        public const string TrolleybusAvenue = "core.trolleybus-avenue";

        /// <summary>An avenue with a busway down the middle, kerbed off from the traffic (bus rapid transit, #421).</summary>
        public const string BusRapidTransitAvenue = "core.brt-avenue";

        /// <summary>A road of its own for buses (#1763): one 3.5 m concrete lane each way and no other traffic.</summary>
        public const string Busway = "core.busway";

        /// <summary>The busway at its stops (#1763): a platform beside a stopping lane, and a second lane each way to pass the buses that stand.</summary>
        public const string BuswayPassing = "core.busway-passing";
        public const string TrunkRoad = "core.trunk-road";
        public const string Expressway = "core.expressway";

        /// <summary>
        /// A motorway on a long viaduct's narrow deck (issue #946): three lanes each way, a hard shoulder on the
        /// right for stopping in an emergency and a narrow strip by the central barrier, as on the Ponte Vasco da Gama.
        /// </summary>
        public const string MotorwayViaduct = "core.motorway-viaduct";

        /// <summary>
        /// A motorway's slip road (#1763), one lane or two, one way: it may climb and curve as the ruleset lets its class's
        /// slip roads (<see cref="CrossSection.Link"/>), steeper and slower than the motorway.
        /// </summary>
        public const string SlipRoad = "core.slip-road", SlipRoadTwoLanes = "core.slip-road-two-lanes";
        public const string GravelRoad = "core.gravel-road";
        public const string DirtTrack = "core.dirt-track";
        public const string CycleTrack = "core.cycle-track";
        public const string Footpath = "core.footpath";

        /// <summary>A paved path shared by people walking and cycling: a walk beside a two-way cycle lane.</summary>
        public const string SharedPath = "core.shared-path";

        /// <summary>A beaten-earth footpath, 2.4 m, 5 km/h; mud in the rain (#1138).</summary>
        public const string Trail = "core.trail";

        /// <summary>A two-way cycle route in gravel, 3 m, 25 km/h (#1138).</summary>
        public const string GravelRoute = "core.gravel-route";

        /// <summary>Outdoor stairs (#701): 2.4 m of stone steps for walking, up to 60 % steep (<see cref="StairRules"/>).</summary>
        public const string Stairs = "core.steps";

        /// <summary>An airport's apron service road (issue #1417 follow-up, AG3): two 3.5 m concrete lanes at 25 km/h, the ground vehicles' way to the stands.</summary>
        public const string ApronServiceRoad = "core.apron-service-road";

        /// <summary>The preset the road tool starts with.</summary>
        public const string Default = LocalStreet;

        const float Kmh = 1f / 3.6f;

        static readonly Dictionary<string, CrossSection> s_Registered = new Dictionary<string, CrossSection>();
        static readonly List<string> s_Order = new List<string>();
        static readonly Dictionary<string, RoadSupplement[]> s_Starter = new Dictionary<string, RoadSupplement[]>();

        static RoadPresets() => ResetToBuiltIn();

        // M13 w2 B3: the package each preset came from, for the custom mark on its tile.
        static readonly Dictionary<string, string> s_Package = new Dictionary<string, string>();

        /// <summary>
        /// The package that registered the preset <paramref name="id"/> (road or railway; the last one, when a later
        /// package replaced it), or null for the built-in ones and unknown ids (<see cref="Modding.ContentOrigin"/>).
        /// </summary>
        public static string PackageOf(string id) => id != null && s_Package.TryGetValue(id, out string package) ? package : null;

        /// <summary>Records that <paramref name="packageId"/> registered the preset <paramref name="id"/> (<see cref="RoadPresetLoader"/>).</summary>
        public static void NotePackage(string id, string packageId)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (string.IsNullOrEmpty(packageId)) s_Package.Remove(id);
            else s_Package[id] = packageId;
        }

        /// <summary>Preset ids in the order they were registered (built-in first, then packages in load order).</summary>
        public static IReadOnlyList<string> Ids => s_Order;

        /// <summary>
        /// A copy of a preset for right-hand traffic, or null if no preset has
        /// that id. Railway presets (<see cref="Rail.RailPresets"/>) are found
        /// here too, as cross-sections of railway track (<see cref="RailSections"/>).
        /// A road preset signed at its kind's usual limit takes the ruleset's
        /// limit for that kind (<see cref="RoadSpeedRules"/>), so new roads get it.
        /// </summary>
        public static CrossSection Get(string id)
        {
            if (id != null && s_Registered.TryGetValue(id, out CrossSection section)) return WithRulesetLamps(WithRulesetSpeed(section.Clone()));
            if (Rail.GaugeChangers.IsChanger(id)) return RailSections.GaugeChangerById(id);
            Rail.RailCrossSection rail = id == null ? null : Rail.RailPresets.Get(id);
            return rail == null ? null : RailSections.FromRail(rail);
        }

        /// <summary>The ruleset's limit for the preset's kind of road; tram track on its own right of way keeps its own.</summary>
        static CrossSection WithRulesetSpeed(CrossSection section)
        {
            RoadSpeedRules rules = RoadSpeedRules.Current;
            if (rules != null && section.Network == TrackNetwork.Road)
            {
                section.SpeedLimit = rules.LimitFor(section.Class, section.SpeedLimit);
            }

            return section;
        }

        /// <summary>
        /// The ruleset's street lamps for the preset's kind of road (issue #1146, <see cref="LampRules"/>):
        /// automatic between towns, lit in town, unless a preset turned its lamps off.
        /// </summary>
        static CrossSection WithRulesetLamps(CrossSection section)
        {
            if (section.Network == TrackNetwork.Road && section.Lamps == LampChoice.Lit)
            {
                section.Lamps = LampRules.DefaultFor(section.Class);
            }

            return section;
        }

        /// <summary>A copy of a preset laid out for the given traffic side.</summary>
        public static CrossSection Get(string id, TrafficSide side)
        {
            CrossSection section = Get(id);
            return section == null || side == TrafficSide.Right ? section : section.Mirrored();
        }

        /// <summary>
        /// A copy of a preset laid out for the game's traffic sides, each network
        /// keeping its own: a railway its kind's side (heavy and commuter rail the
        /// heavy-rail side, light rail and metro theirs), so heavy rail runs on the
        /// left track by default while cars keep right. Roads and tram track are
        /// laid out for the road side; the lane network then turns tram tracks to
        /// the trams' own side (<see cref="LaneNetworkBuilder"/>), so they are not
        /// mirrored for it here as well.
        /// </summary>
        public static CrossSection Get(string id, TrafficSides sides)
        {
            if (id == null) return null;
            if (s_Registered.ContainsKey(id))
            {
                return Get(id, sides.Road);
            }

            // The gauge changer joins main lines: it runs on the heavy-rail side.
            if (Rail.GaugeChangers.IsChanger(id)) return Get(id, sides.HeavyRail);
            Rail.RailCrossSection rail = Rail.RailPresets.Get(id, sides);
            return rail == null ? null : RailSections.FromRail(rail);
        }

        /// <summary>What the preset <paramref name="id"/> says about bus stops (<see cref="Transport.BusStopRules"/>); by class when it says nothing or is unknown.</summary>
        public static Transport.BusStoppingRule StoppingOf(string id) =>
            id != null && s_Registered.TryGetValue(id, out CrossSection section) ? section.BusStops : Transport.BusStoppingRule.ByClass;

        static readonly RoadSupplement[] NoStarter = new RoadSupplement[0];

        /// <summary>
        /// The utility lines the road tool adds when a player picks a preset
        /// (issue #638), from the preset file's <c>starter</c> key; empty for most.
        /// They are not part of the preset: <see cref="Get(string)"/> stays bare, so
        /// older saves, imported streets and test cities gain nothing.
        /// </summary>
        public static IReadOnlyList<RoadSupplement> StarterLines(string id) =>
            id != null && s_Starter.TryGetValue(id, out RoadSupplement[] lines) ? lines : NoStarter;

        /// <summary>
        /// A copy of the cross-section with its preset's starter lines laid, those
        /// <paramref name="mayLay"/> allows (null allows all): the road tool leaves
        /// out a utility a scenario locks or another level owns.
        /// </summary>
        public static CrossSection WithStarterLines(CrossSection section, System.Func<RoadSupplement, bool> mayLay = null)
        {
            CrossSection result = section.Clone();
            foreach (RoadSupplement line in StarterLines(section.Id))
            {
                if (!RoadSupplements.Has(result, line) && (mayLay == null || mayLay(line)))
                {
                    result = RoadSupplements.Apply(result, line, true);
                }
            }

            return result;
        }

        /// <summary>A copy of the cross-section without its preset's starter lines: the bare street.</summary>
        public static CrossSection WithoutStarterLines(CrossSection section)
        {
            CrossSection result = section.Clone();
            foreach (RoadSupplement line in StarterLines(section.Id))
            {
                if (RoadSupplements.Has(result, line))
                {
                    result = RoadSupplements.Apply(result, line, false);
                }
            }

            return result;
        }

        /// <summary>What stops <see cref="Register"/> from taking a cross-section as a preset; empty when nothing does.</summary>
        public static List<string> ProblemsOf(CrossSection section)
        {
            List<string> problems = section.Validate();
            if (string.IsNullOrEmpty(section.Id))
            {
                problems.Add("a preset needs an id");
            }

            return problems;
        }

        /// <summary>
        /// Adds or replaces a preset (packages loaded later win), with the starter
        /// lines it comes with (none when not given). Returns the problems that stopped it, if any.
        /// </summary>
        public static List<string> Register(CrossSection section, IReadOnlyList<RoadSupplement> starter = null)
        {
            List<string> problems = ProblemsOf(section);
            if (problems.Count > 0)
            {
                return problems;
            }

            if (!s_Registered.ContainsKey(section.Id))
            {
                s_Order.Add(section.Id);
            }

            s_Registered[section.Id] = section.Clone();
            s_Starter[section.Id] = starter == null ? NoStarter : System.Linq.Enumerable.ToArray(starter);
            return problems;
        }

        /// <summary>Forgets presets from packages and keeps only the built-in ones.</summary>
        public static void ResetToBuiltIn()
        {
            s_Registered.Clear();
            s_Order.Clear();
            s_Starter.Clear();
            s_Package.Clear();
            foreach (CrossSection section in BuiltIn())
            {
                Register(section, BuiltInStarter(section.Id));
            }
        }

        /// <summary>The built-in starter lines: the plain town streets come with water and low-voltage power.</summary>
        public static IReadOnlyList<RoadSupplement> BuiltInStarter(string id) =>
            id is LocalStreet or LocalStreetParking or OneWayStreet or NarrowStreet
                ? new[] { RoadSupplement.WaterMain, RoadSupplement.LowVoltage }
                : NoStarter;

        static LaneSpec L(LaneType type, LaneDirection direction, float width, Surface? surface = null) =>
            new LaneSpec(type, direction, width, surface);

        const LaneDirection F = LaneDirection.Forward;
        const LaneDirection B = LaneDirection.Backward;
        const LaneDirection Both = LaneDirection.Both;

        /// <summary>The built-in presets, right-hand traffic, left to right looking forward.</summary>
        public static IEnumerable<CrossSection> BuiltIn()
        {
            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // 12 m: the dimensions of the original single road type (RoadSpec).
            yield return new CrossSection(LocalStreet, Translations.Mark("Local street"), RoadClass.Local, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 2.5f),
            });

            yield return new CrossSection(LocalStreetParking, Translations.Mark("Local street with parking"), RoadClass.Local, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Parking, B, 2.2f), L(LaneType.Driving, B, 3.25f),
                L(LaneType.Driving, F, 3.25f), L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 2.5f),
            });

            yield return new CrossSection(OneWayStreet, Translations.Mark("One-way street"), RoadClass.Local, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 2.5f),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(Collector, Translations.Mark("Collector road"), RoadClass.Collector, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Biking, B, 1.6f), L(LaneType.Driving, B, 3.5f),
                L(LaneType.SharedLeftTurn, Both, 3f),
                L(LaneType.Driving, F, 3.5f), L(LaneType.Biking, F, 1.6f), L(LaneType.Sidewalk, Both, 3f),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(Avenue, Translations.Mark("Avenue"), RoadClass.Arterial, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 4f, Surface.Calcada), L(LaneType.Planting, Both, 1.5f), L(LaneType.Biking, B, 1.8f),
                L(LaneType.Buffer, Both, 0.6f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f),
                L(LaneType.Median, Both, 3f),
                L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Buffer, Both, 0.6f),
                L(LaneType.Biking, F, 1.8f), L(LaneType.Planting, Both, 1.5f), L(LaneType.Sidewalk, Both, 4f, Surface.Calcada),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(RuralRoad, Translations.Mark("Rural road"), RoadClass.Rural, 90f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 1f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Shoulder, Both, 1f),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(CountryLane, Translations.Mark("Country lane"), RoadClass.Rural, 50f * Kmh, new[]
            {
                L(LaneType.Driving, B, 2.75f, Surface.Gravel), L(LaneType.Driving, F, 2.75f, Surface.Gravel),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(Motorway, Translations.Mark("Motorway"), RoadClass.Motorway, 120f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 3f), L(LaneType.Driving, B, 3.75f), L(LaneType.Driving, B, 3.75f), L(LaneType.Shoulder, Both, 1f),
                L(LaneType.Median, Both, 3f, Surface.Concrete),
                L(LaneType.Shoulder, Both, 1f), L(LaneType.Driving, F, 3.75f), L(LaneType.Driving, F, 3.75f), L(LaneType.Shoulder, Both, 3f),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // 29 m between the parapets of a long viaduct: three 3.5 m lanes each way, a 2.2 m hard shoulder, a 0.5 m
            // strip by the central barrier and its 2.6 m (issue #946, the Ponte Vasco da Gama's deck).
            yield return new CrossSection(MotorwayViaduct, Translations.Mark("Motorway viaduct"), RoadClass.Motorway, 120f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 2.2f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f),
                L(LaneType.Shoulder, Both, 0.5f), L(LaneType.Median, Both, 2.6f, Surface.Concrete), L(LaneType.Shoulder, Both, 0.5f),
                L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Shoulder, Both, 2.2f),
            });

            // A motorway's slip roads (#1763): a lane, or two, with a hard shoulder on the right.
            // TRANSLATORS: The name of a road preset: a one-lane ramp on to or off a motorway. Short text: keep the translation short too
            yield return new CrossSection(SlipRoad, Translations.Mark("Slip road"), RoadClass.Motorway, 60f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 1f), L(LaneType.Driving, F, 4f), L(LaneType.Shoulder, Both, 2.5f),
            }) { Link = true };
            // TRANSLATORS: The name of a road preset: a two-lane ramp on to or off a motorway. Short text: keep the translation short too
            yield return new CrossSection(SlipRoadTwoLanes, Translations.Mark("Slip road, two lanes"), RoadClass.Motorway, 60f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 1f), L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Shoulder, Both, 2.5f),
            }) { Link = true };

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(PedestrianStreet, Translations.Mark("Pedestrian street"), RoadClass.Footway, 10f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f, Surface.Calcada), L(LaneType.Sidewalk, Both, 3f, Surface.Calcada),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // 9 m: an old-town street, 30 km/h, setts.
            yield return new CrossSection(NarrowStreet, Translations.Mark("Narrow street"), RoadClass.Local, 30f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 1.5f), L(LaneType.Driving, B, 3f, Surface.Setts), L(LaneType.Driving, F, 3f, Surface.Setts),
                L(LaneType.Sidewalk, Both, 1.5f),
            });

            // The local street with what a new urban street is usually built with underneath.
            CrossSection serviced = new CrossSection(ServicedStreet, Translations.Mark("Local street with services"), RoadClass.Local, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 2.5f),
            });
            foreach (RoadSupplement s in new[] { RoadSupplement.WaterMain, RoadSupplement.Sewer, RoadSupplement.StormDrain, RoadSupplement.LowVoltage, RoadSupplement.Fibre })
            {
                serviced = RoadSupplements.Apply(serviced, s, true);
            }

            yield return serviced;

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // 24.4 m: two lanes each way and parking, no median.
            yield return new CrossSection(WideStreet, Translations.Mark("Wide street"), RoadClass.Arterial, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Parking, B, 2.2f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f),
                L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 3f),
            });

            CrossSection tram = new CrossSection(TramStreet, Translations.Mark("Street with tram"), RoadClass.Collector, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
            }).WithTramTracks(true);
            yield return tram;

            // 26.6 m: the tram's own two tracks down the middle of an avenue, kerbed off from two lanes each way.
            yield return new CrossSection(TramAvenue, Translations.Mark("Avenue with tram"), RoadClass.Arterial, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f), L(LaneType.Buffer, Both, 0.6f),
                L(LaneType.LightRail, B, 3.2f), L(LaneType.LightRail, F, 3.2f),
                L(LaneType.Buffer, Both, 0.6f), L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
            }).WithOverhead(OverheadWires.TramCatenary, true);

            CrossSection trolleybus = new CrossSection(TrolleybusAvenue, Translations.Mark("Avenue with trolleybus"), RoadClass.Arterial, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3.5f), L(LaneType.Planting, Both, 1.5f), L(LaneType.Bus, B, 3.5f), L(LaneType.Driving, B, 3.25f),
                L(LaneType.Median, Both, 2f),
                L(LaneType.Driving, F, 3.25f), L(LaneType.Bus, F, 3.5f), L(LaneType.Planting, Both, 1.5f), L(LaneType.Sidewalk, Both, 3.5f),
            }).WithOverhead(OverheadWires.Trolleybus, true);
            yield return trolleybus;

            // Bus rapid transit (#421): a busway in the middle, kerbed off from the traffic either side, on concrete.
            yield return new CrossSection(BusRapidTransitAvenue, Translations.Mark("Avenue with a median busway"), RoadClass.Arterial, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, B, 3.25f), L(LaneType.Buffer, Both, 0.6f),
                L(LaneType.Bus, B, 3.5f, Surface.Concrete), L(LaneType.Median, Both, 2f), L(LaneType.Bus, F, 3.5f, Surface.Concrete),
                L(LaneType.Buffer, Both, 0.6f), L(LaneType.Driving, F, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
            });

            // Roads for buses alone (#1763): 8 m for the way between stops, 22 m where buses stop and others pass them.
            // TRANSLATORS: The name of a road preset: a road that only buses use, one lane each way (#1763). Short text: keep the translation short too
            yield return new CrossSection(Busway, Translations.Mark("Busway"), RoadClass.Arterial, 70f * Kmh, new[]
            {
                L(LaneType.Buffer, Both, 0.5f), L(LaneType.Bus, B, 3.5f, Surface.Concrete), L(LaneType.Bus, F, 3.5f, Surface.Concrete), L(LaneType.Buffer, Both, 0.5f),
            });
            // TRANSLATORS: The name of a road preset: a road that only buses use, with a second lane each way to pass buses at stops (#1763). Short text: keep the translation short too
            yield return new CrossSection(BuswayPassing, Translations.Mark("Busway with passing lanes"), RoadClass.Arterial, 50f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Bus, B, 3.5f, Surface.Concrete), L(LaneType.Bus, B, 3.5f, Surface.Concrete),
                L(LaneType.Median, Both, 2f),
                L(LaneType.Bus, F, 3.5f, Surface.Concrete), L(LaneType.Bus, F, 3.5f, Surface.Concrete), L(LaneType.Sidewalk, Both, 3f),
            });

            // Tram track away from the streets: a reserved right of way, on grass in town, on ballast beyond.
            yield return new CrossSection(TramTrack, Translations.Mark("Tram track on grass"), RoadClass.Local, 50f * Kmh, new[]
            {
                L(LaneType.Planting, Both, 0.8f), L(LaneType.LightRail, B, 3.2f, Surface.Grass), L(LaneType.LightRail, F, 3.2f, Surface.Grass),
                L(LaneType.Planting, Both, 0.8f),
            }).WithOverhead(OverheadWires.TramCatenary, true);
            yield return new CrossSection(TramTrackBallast, Translations.Mark("Tram track on ballast"), RoadClass.Local, 70f * Kmh, new[]
            {
                L(LaneType.Buffer, Both, 0.8f, Surface.Ballast), L(LaneType.LightRail, B, 3.3f, Surface.Ballast), L(LaneType.LightRail, F, 3.3f, Surface.Ballast),
                L(LaneType.Buffer, Both, 0.8f, Surface.Ballast),
            }).WithOverhead(OverheadWires.TramCatenary, true);

            // Single and gauntlet tram track (#1263): one strip trams run both ways, one tram in at a time.
            yield return new CrossSection(TramSingleTrack, Translations.Mark("Single tram track on grass"), RoadClass.Local, 50f * Kmh, new[]
            {
                L(LaneType.Planting, Both, 0.8f), L(LaneType.LightRail, Both, 3.2f, Surface.Grass), L(LaneType.Planting, Both, 0.8f),
            }).WithOverhead(OverheadWires.TramCatenary, true);
            yield return new CrossSection(TramGauntletStreet, Translations.Mark("Narrow street with gauntlet tram track"), RoadClass.Local, 30f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 1.5f), L(LaneType.LightRail, Both, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3f, Surface.Setts),
                L(LaneType.Sidewalk, Both, 1.5f),
            }).WithOverhead(OverheadWires.TramCatenary, true);

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // A national road between towns (Portugal's estrada nacional): wide lanes and paved shoulders.
            yield return new CrossSection(TrunkRoad, Translations.Mark("Trunk road"), RoadClass.Trunk, 90f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 2.5f), L(LaneType.Driving, B, 3.75f), L(LaneType.Driving, F, 3.75f), L(LaneType.Shoulder, Both, 2.5f),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // A dual-carriageway trunk road (itinerário complementar), 100 km/h.
            yield return new CrossSection(Expressway, Translations.Mark("Expressway"), RoadClass.Trunk, 100f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 2.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.Shoulder, Both, 0.75f),
                L(LaneType.Median, Both, 2f, Surface.Concrete),
                L(LaneType.Shoulder, Both, 0.75f), L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Shoulder, Both, 2.5f),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            yield return new CrossSection(GravelRoad, Translations.Mark("Gravel road"), RoadClass.Rural, 60f * Kmh, new[]
            {
                L(LaneType.Shoulder, Both, 0.75f, Surface.Gravel), L(LaneType.Driving, B, 3f, Surface.Gravel),
                L(LaneType.Driving, F, 3f, Surface.Gravel), L(LaneType.Shoulder, Both, 0.75f, Surface.Gravel),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // Unpaved: earth, 30 km/h, just wide enough for two cars to pass slowly.
            yield return new CrossSection(DirtTrack, Translations.Mark("Unpaved track"), RoadClass.Rural, 30f * Kmh, new[]
            {
                L(LaneType.Driving, B, 2.75f, Surface.Dirt), L(LaneType.Driving, F, 2.75f, Surface.Dirt),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // A two-way cycle track on its own alignment, 3 m: the parallel tool lays it beside streets.
            yield return new CrossSection(CycleTrack, Translations.Mark("Cycle track"), RoadClass.Footway, 30f * Kmh, new[]
            {
                L(LaneType.Biking, B, 1.5f), L(LaneType.Biking, F, 1.5f),
            });

            // A 2.4 m footpath, wide enough for two people to pass.
            yield return new CrossSection(Footpath, Translations.Mark("Footpath"), RoadClass.Footway, 6f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 1.2f, Surface.Gravel), L(LaneType.Sidewalk, Both, 1.2f, Surface.Gravel),
            });

            // TRANSLATORS: A name or label in the road presets. Short text: keep the translation short too
            // A 5 m path shared by people walking and cycling, paved: a 2 m walk beside a two-way cycle lane.
            yield return new CrossSection(SharedPath, Translations.Mark("Shared path"), RoadClass.Footway, 20f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 2f), L(LaneType.Biking, B, 1.5f), L(LaneType.Biking, F, 1.5f),
            });

            // A 2.4 m dirt footpath through woods and fields: no step-free access, and mud in the rain (#1138).
            // TRANSLATORS: The name of a road preset: a dirt footpath across country (#1138). Short text: keep the translation short too
            yield return new CrossSection(Trail, Translations.Mark("Trail"), RoadClass.Footway, 5f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 1.2f, Surface.Dirt), L(LaneType.Sidewalk, Both, 1.2f, Surface.Dirt),
            });

            // A two-way gravel cycle route on its own alignment, 3 m (#1138).
            yield return new CrossSection(GravelRoute, Translations.Mark("Gravel cycle route"), RoadClass.Footway, 25f * Kmh, new[]
            {
                L(LaneType.Biking, B, 1.5f, Surface.Gravel), L(LaneType.Biking, F, 1.5f, Surface.Gravel),
            });

            // TRANSLATORS: The name of a road preset: the road on an airport's apron that the ground vehicles drive to the stands (#1417). Short text: keep the translation short too
            yield return new CrossSection(ApronServiceRoad, Translations.Mark("Apron service road"), RoadClass.Local, 25f * Kmh, new[]
            {
                L(LaneType.Driving, B, 3.5f, Surface.Concrete), L(LaneType.Driving, F, 3.5f, Surface.Concrete),
            });

            // Outdoor stairs of stone, 2.4 m, for walking only (#701): they climb where no street can.
            // TRANSLATORS: The name of a road preset: a flight of outdoor steps for walkers (#701). Short text: keep the translation short too
            yield return new CrossSection(Stairs, Translations.Mark("Stairs"), RoadClass.Footway, 5f * Kmh, new[]
            {
                L(LaneType.Sidewalk, Both, 1.2f, Surface.Setts), L(LaneType.Sidewalk, Both, 1.2f, Surface.Setts),
            }) { Steps = true };
        }
    }
}
