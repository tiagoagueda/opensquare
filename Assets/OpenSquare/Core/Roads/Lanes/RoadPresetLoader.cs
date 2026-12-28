using System.Collections.Generic;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Registers the road and railway presets of every package of a game, in
    /// load order (a later package replaces a preset with the same id), from
    /// the files its manifest lists under <c>roads</c>
    /// (<see cref="RoadPresetFile"/>). The base game's road presets are the
    /// package <c>core.roads</c>; <see cref="RoadPresets.BuiltIn"/> keeps the
    /// same presets for when no package is loaded (tests, an empty content
    /// folder). Railway presets are composed from the ruleset in force
    /// (<see cref="RailPresets"/>); packages add their own after them.
    /// </summary>
    public static class RoadPresetLoader
    {
        /// <summary>
        /// Forgets presets of earlier games, then registers every package's.
        /// A broken preset is left out and reported in <paramref name="errors"/>,
        /// not the package. Returns how many presets were registered.
        /// </summary>
        public static int Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            RoadPresets.ResetToBuiltIn();
            RailPresets.ResetToBuiltIn();
            int count = 0;
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.Manifest.Roads)
                {
                    string where = $"{package.Id}: {path}";
                    string text;
                    try
                    {
                        if (!package.Exists(path))
                        {
                            errors.Add($"{where} is listed under roads but is not in the package");
                            continue;
                        }

                        text = package.ReadText(path);
                    }
                    catch (ModException e)
                    {
                        errors.Add($"{where}: {e.Message}");
                        continue;
                    }

                    count += Register(where, text, errors, package.Id);
                }
            }

            return count;
        }

        /// <summary>Registers the presets of one file's text; returns how many were.</summary>
        public static int Register(string where, string text, List<string> errors) => Register(where, text, errors, null);

        /// <summary>
        /// Registers the presets of one file's text from the package <paramref name="packageId"/> (null: none), noting
        /// it as each preset's package (<see cref="RoadPresets.PackageOf"/>); returns how many were.
        /// </summary>
        public static int Register(string where, string text, List<string> errors, string packageId)
        {
            var roads = new List<RoadPresetData>();
            var rails = new List<RailCrossSection>();
            RoadPresetFile.Parse(where, text, roads, rails, errors);
            int count = 0;
            foreach (RoadPresetData data in roads)
            {
                data.Id = Unclashed(data.Id, packageId);
                var problems = new List<string>();
                CrossSection section = Build(data, problems, out List<RoadSupplement> starter);
                if (problems.Count == 0)
                {
                    RoadPresets.Register(section, starter);
                    RoadPresets.NotePackage(data.Id, packageId);
                }

                Report(where, data.Id, problems, errors, ref count);
            }

            foreach (RailCrossSection rail in rails)
            {
                List<string> problems = RailPresets.Register(rail);
                if (problems.Count == 0) RoadPresets.NotePackage(rail.Id, packageId);
                Report(where, rail.Id, problems, errors, ref count);
            }

            return count;
        }

        /// <summary>The cross-section and starter lines of a preset, with everything that stops the game from taking it in <paramref name="problems"/>.</summary>
        static CrossSection Build(RoadPresetData data, List<string> problems, out List<RoadSupplement> starter)
        {
            CrossSection section = ToCrossSection(data, problems);
            starter = ToStarter(data, problems);
            if (section != null && starter != null) problems.AddRange(RoadPresets.ProblemsOf(section));
            return section;
        }

        /// <summary>
        /// Reads a package's preset files as <see cref="Load"/> does, but registers nothing, so it may run on any
        /// thread (package verification, issue #1681). What the game would refuse goes to <paramref name="errors"/>
        /// in the loader's words; a railway only the ruleset in force refuses goes to <paramref name="warnings"/>,
        /// as another ruleset may take it. A listed file that is missing is left to the caller.
        /// </summary>
        public static void Check(ModPackage package, List<string> errors, List<string> warnings)
        {
            foreach (string path in package.Manifest.Roads)
            {
                string where = $"{package.Id}: {path}";
                var roads = new List<RoadPresetData>();
                var rails = new List<RailCrossSection>();
                try
                {
                    if (!package.Exists(path)) continue;
                    RoadPresetFile.Parse(where, package.ReadText(path), roads, rails, errors);
                }
                catch (ModException e)
                {
                    errors.Add($"{where}: {e.Message}");
                    continue;
                }

                int sound = 0;
                foreach (RoadPresetData data in roads)
                {
                    var problems = new List<string>();
                    Build(data, problems, out _);
                    Report(where, data.Id, problems, errors, ref sound);
                }

                foreach (RailCrossSection rail in rails)
                {
                    List<string> problems = rail.Validate();
                    Report(where, rail.Id, problems, errors, ref sound);
                    if (problems.Count == 0) Report(where, rail.Id, rail.Validate(RailRules.Current), warnings, ref sound);
                }
            }
        }

        /// <summary>
        /// The one road of a cross-section written as preset text, as a blueprint keeps it (<c>section</c>), laid out for
        /// right-hand traffic; null when the text is not one sound road.
        /// </summary>
        public static CrossSection FromText(string text)
        {
            var roads = new List<RoadPresetData>();
            var problems = new List<string>();
            RoadPresetFile.Parse("blueprint", text, roads, new List<RailCrossSection>(), problems);
            if (problems.Count > 0 || roads.Count != 1) return null;
            CrossSection made = ToCrossSection(roads[0], problems);
            return problems.Count == 0 ? made : null;
        }

        /// <summary>
        /// M13 w3 B4: ids under the players' own prefix ("player.", <see cref="RoadPresetExport.IdPrefix"/>) are made by each
        /// player, so two players' packages can use the same one. When another package registered it already, this
        /// package's preset takes "&lt;package&gt;.&lt;id&gt;" instead of replacing the other player's road. Every other id
        /// keeps its replace-by-load-order rule, and an id nobody else has stays as it is, so old saves still find it.
        /// </summary>
        public static string Unclashed(string id, string packageId)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(packageId)) return id;
            if (!id.StartsWith(RoadPresetExport.IdPrefix, System.StringComparison.Ordinal)) return id;
            string other = RoadPresets.PackageOf(id);
            if (other == null || other == packageId) return id;
            return packageId + "." + id;
        }

        static void Report(string where, string id, List<string> problems, List<string> errors, ref int count)
        {
            if (problems.Count == 0)
            {
                count++;
                return;
            }

            errors.Add($"{where}: {id}: {string.Join("; ", problems)}");
        }

        /// <summary>The preset's starter lines (issue #638), or null (with the problem) for a word that names no utility line.</summary>
        public static List<RoadSupplement> ToStarter(RoadPresetData data, List<string> problems)
        {
            var starter = new List<RoadSupplement>();
            foreach (string word in data.Starter)
            {
                if (!RoadSupplements.TryParse(word, out RoadSupplement line) || RoadSupplements.Module(line).kind == Networks.UtilityKind.None)
                {
                    problems.Add($"starter '{word}' is not a utility line");
                    return null;
                }

                if (!starter.Contains(line)) starter.Add(line);
            }

            return starter;
        }

        /// <summary>The cross-section a preset file describes, or null (with the problems) when a supplement or wire is unknown.</summary>
        public static CrossSection ToCrossSection(RoadPresetData data, List<string> problems)
        {
            var lanes = new List<LaneSpec>();
            foreach (PresetLane lane in data.Lanes)
            {
                lanes.Add(new LaneSpec(lane.Type, lane.Direction, lane.Width, lane.Surface, lane.Turns)
                {
                    SpeedLimit = lane.SpeedLimitKmh / 3.6f, // its own limit (issue #923), 0 for the road's
                    Vehicles = lane.Vehicles, // who may use it (issue #926)
                    TramForm = lane.Gauntlet ? TramStripForm.Gauntlet : TramStripForm.AsPreset, // #1280
                });
            }

            // The kerb layout first: the "parking" supplement lays its strips out as deep as the layout needs.
            var section = new CrossSection(data.Id, data.Name, data.Class, data.SpeedLimit, lanes)
            {
                TrackGaugeMm = data.TrackGaugeMm, Kerb = data.Kerb, BusStops = data.BusStops, Steps = data.Steps, Link = data.Link,
                KerbPerSide = data.KerbPerSide, LeftKerb = data.KerbPerSide ? data.LeftKerb : default,
            };
            foreach (string word in data.Supplements)
            {
                if (!RoadSupplements.TryParse(word, out RoadSupplement supplement))
                {
                    problems.Add($"supplement '{word}' is unknown");
                    return null;
                }

                if (!RoadSupplements.AppliesTo(section, supplement))
                {
                    problems.Add($"supplement '{word}' does not apply to this road");
                    return null;
                }

                section = RoadSupplements.Apply(section, supplement, true);
            }

            foreach (string word in data.Overhead)
            {
                section.Overhead |= word switch
                {
                    "trolleybus" => OverheadWires.Trolleybus,
                    "tram" => OverheadWires.TramCatenary,
                    "rail" => OverheadWires.RailCatenary,
                    "third-rail" => OverheadWires.ThirdRail,
                    _ => OverheadWires.None,
                };
            }

            return section;
        }
    }
}
