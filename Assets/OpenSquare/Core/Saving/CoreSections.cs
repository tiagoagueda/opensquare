using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// Both clocks. The random streams have no state of their own: every
    /// stream is derived from the world seed, a stream id and the tick
    /// (<see cref="SimRandom"/>, and the Lua sandbox's math.random), so the seed
    /// and the tick saved here are the whole random state. From version 2,
    /// the simulation detail (<see cref="SimClock.Detail"/>, #816; older
    /// saves are at full detail).
    /// </summary>
    [SaveSection]
    public sealed class ClockSaveSection : SaveSection
    {
        public override string Id => "core.clock";
        public override int Version => 2;
        public override int Order => 10;

        public override void Write(SaveWriter w)
        {
            using EntityQuery query = w.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            SimClock clock = query.TryGetSingleton(out SimClock c) ? c : SimClock.Create(0, GameCalendar.DefaultStartMs);
            w.Out.Write(clock.Tick);
            w.Out.Write(clock.WorldSeed);
            w.Out.Write(clock.CalendarMs);
            w.Out.Write(clock.PreviousCalendarMs);
            w.Out.Write((byte)clock.Pace);
            w.Out.Write((byte)clock.Detail);
        }

        public override void Read(SaveReader r)
        {
            var clock = new SimClock
            {
                Tick = r.In.ReadUInt64(),
                WorldSeed = r.In.ReadUInt32(),
                CalendarMs = r.In.ReadInt64(),
                PreviousCalendarMs = r.In.ReadInt64(),
                Pace = (CalendarPace)r.In.ReadByte(),
            };

            // Version 2: the simulation detail (#816). Older games ran every trip their pace sampled.
            if (r.Version >= 2)
            {
                var detail = (SimulationDetail)r.In.ReadByte();
                if (!SimulationDetails.IsValid(detail)) throw new InvalidDataException($"Unknown simulation detail {(byte)detail}");
                clock.Detail = detail;
            }

            Set(r.EntityManager, clock);
        }

        public static void Set(EntityManager em, SimClock clock)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<SimClock>());
            if (!query.TryGetSingletonEntity<SimClock>(out Entity entity))
            {
                entity = em.CreateEntity(typeof(SimClock));
                em.SetName(entity, "SimClock");
            }

            em.SetComponentData(entity, clock);
        }
    }

    /// <summary>
    /// The game's setup (mode, cheats, pace, traffic sides, disasters, seed,
    /// ruleset, mods the player switched on) and the session state that is
    /// not yet in the ECS world (editor or game, terraforming spent); from
    /// version 2, the achievements whose unlocks the game has
    /// (<see cref="GameSetup.Achievements"/>; a version 1 save takes the local
    /// player's profile); from version 3, the disaster kinds' choices
    /// (<see cref="GameSetup.DisasterKinds"/>, #765) and whether ruins are
    /// cleared on their own (<see cref="GameSetup.ClearRuins"/>, #690; an
    /// older save has every kind as usual and leaves ruins standing); from
    /// version 4, the construction speed
    /// (<see cref="GameSetup.ConstructionSpeed"/>, #633; older saves are
    /// realistic); from version 5, the city's own name
    /// (<see cref="GameSetup.CityName"/>, #626; older saves go by the map's name);
    /// from version 6, the difficulty's percentages
    /// (<see cref="GameSetup.StartMoneyPercent"/>, <see cref="GameSetup.DemandPercent"/>,
    /// <see cref="GameSetup.UpkeepPercent"/>, #645; older saves are 100);
    /// from version 7, whether state challenges are on
    /// (<see cref="GameSetup.Challenges"/>, #651; older saves have them unless they are scenarios);
    /// from version 10, whether the scenario editor was used (<see cref="GameSetup.UsedScenarioEditor"/>, #1809);
    /// from version 9, whether a console tool that changes the game was used (<see cref="GameSetup.UsedConsoleTools"/>, #894);
    /// from version 8, the country whose railway gauges it builds to
    /// (<see cref="GameSetup.RailCountry"/>, #1151; older saves have none and keep the rules' gauges).
    /// </summary>
    [SaveSection]
    public sealed class GameSaveSection : SaveSection
    {
        public override string Id => "core.game";
        public override int Version => 10;
        public override int Order => 20;

        /// <summary>Most mods or achievements a save may list (#444).</summary>
        const int MaxNames = 65536;

        public override void Write(SaveWriter w)
        {
            GameSetup s = GameSetup.Current;
            BinaryWriter o = w.Out;
            o.Write((byte)s.Mode);
            o.Write(s.ScenarioId ?? string.Empty);
            o.Write((uint)s.Cheats);
            o.Write((byte)s.Pace);
            o.Write((byte)s.TrafficSides.Road);
            o.Write((byte)s.TrafficSides.HeavyRail);
            o.Write((byte)s.TrafficSides.LightRail);
            o.Write((byte)s.TrafficSides.Tram);
            o.Write((byte)s.TrafficSides.Metro);
            o.Write((byte)s.Disasters);
            o.Write(s.DisasterFrequency);
            o.Write(s.Seed);
            o.Write(s.StartCalendarMs);
            o.Write(s.RulesetId ?? string.Empty);
            string[] mods = s.EnabledMods ?? Array.Empty<string>();
            o.Write(mods.Length);
            foreach (string m in mods) o.Write(m ?? string.Empty);

            o.Write(GameSession.IsScenarioEditor);
            o.Write(GameSession.TerraformSpent);

            string[] achievements = s.Achievements ?? Array.Empty<string>();
            o.Write(achievements.Length);
            foreach (string a in achievements) o.Write(a ?? string.Empty);

            string[] kinds = s.DisasterKinds ?? Array.Empty<string>();
            o.Write(kinds.Length);
            foreach (string k in kinds) o.Write(k ?? string.Empty);
            o.Write(s.ClearRuins);
            o.Write((byte)s.ConstructionSpeed);
            o.Write(s.CityName ?? string.Empty);
            o.Write(s.StartMoneyPercent);
            o.Write(s.DemandPercent);
            o.Write(s.UpkeepPercent);
            o.Write(s.Challenges);
            o.Write(global::OpenSquare.Core.Rail.RailRules.CleanCountry(s.RailCountry));
            o.Write(s.UsedConsoleTools);
            o.Write(s.UsedScenarioEditor);
        }

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            var s = new GameSetup
            {
                Mode = (GameMode)i.ReadByte(),
                ScenarioId = i.ReadString(),
                Cheats = (Cheats)i.ReadUInt32(),
                Pace = (CalendarPace)i.ReadByte(),
                TrafficSides = new TrafficSides
                {
                    Road = (TrafficSide)i.ReadByte(),
                    HeavyRail = (TrafficSide)i.ReadByte(),
                    LightRail = (TrafficSide)i.ReadByte(),
                    Tram = (TrafficSide)i.ReadByte(),
                    Metro = (TrafficSide)i.ReadByte(),
                },
                Disasters = (DisasterSetting)i.ReadByte(),
                DisasterFrequency = i.ReadSingle(),
                Seed = i.ReadUInt32(),
                StartCalendarMs = i.ReadInt64(),
                RulesetId = i.ReadString(),
            };
            var mods = new string[r.ReadCount(1, MaxNames, "the mod list")];
            for (int k = 0; k < mods.Length; k++) mods[k] = i.ReadString();
            s.EnabledMods = mods;
            GameSetup.Current = s;
            GovernmentGodMode.Follow(s); // before the first tick sets up politics and the government (issue #1676)

            GameSession.IsScenarioEditor = i.ReadBoolean();
            GameSession.TerraformSpent = i.ReadDouble();

            if (r.Version >= 2)
            {
                var achievements = new string[r.ReadCount(1, MaxNames, "the achievement list")];
                for (int k = 0; k < achievements.Length; k++) achievements[k] = i.ReadString();
                s.Achievements = achievements;
            }
            else
            {
                // Before achievement unlocks: the game gets the player's, as a new game would.
                s.Achievements = global::OpenSquare.Core.Achievements.AchievementContent.With(null, global::OpenSquare.Core.Achievements.AchievementProfile.Local.All.Select(u => u.FullId));
            }

            if (r.Version >= 3)
            {
                var kinds = new string[r.ReadCount(1, MaxNames, "the disaster choices")];
                for (int k = 0; k < kinds.Length; k++) kinds[k] = i.ReadString();
                s.DisasterKinds = kinds;
                s.ClearRuins = i.ReadBoolean();
            }

            // Version 4: the construction speed (#633). Games before it built in realistic time, the setup's default.
            if (r.Version >= 4)
            {
                var speed = (ConstructionSpeed)i.ReadByte();
                if (!ConstructionSpeeds.IsValid(speed)) throw new InvalidDataException($"Unknown construction speed {(byte)speed}");
                s.ConstructionSpeed = speed;
            }

            // Version 5: the city's own name (#626). Older games have none and go by the map's name.
            if (r.Version >= 5)
            {
                s.CityName = Naming.CityNameCatalog.Clean(i.ReadString());
            }

            // Version 6: the difficulty (#645). Older games played at the usual 100, the setup's default.
            if (r.Version >= 6)
            {
                s.StartMoneyPercent = Difficulty.Clamp(i.ReadInt32(), Difficulty.MinStartMoney, Difficulty.MaxStartMoney);
                s.DemandPercent = Difficulty.Clamp(i.ReadInt32(), Difficulty.MinDemand, Difficulty.MaxDemand);
                s.UpkeepPercent = Difficulty.Clamp(i.ReadInt32(), Difficulty.MinUpkeep, Difficulty.MaxUpkeep);
            }

            // Version 7: state challenges (#651). Older games have them, except scenarios, which keep their own story.
            s.Challenges = r.Version >= 7 ? i.ReadBoolean() : s.Mode != GameMode.Scenario;

            // Version 8: the country whose railway gauges the game builds to (#1151). Older games have none.
            s.RailCountry = r.Version >= 8 ? global::OpenSquare.Core.Rail.RailRules.CleanCountry(i.ReadString()) : string.Empty;

            // Version 9: a console tool was used (#894), which turns off achievements. Older games have not.
            s.UsedConsoleTools = r.Version >= 9 && i.ReadBoolean();

            // Version 10: the scenario editor was used (#1809). A game still in the editor is marked too, an older save's as well.
            s.UsedScenarioEditor = r.Version >= 10 && i.ReadBoolean() || GameSession.IsScenarioEditor;
        }

        /// <summary>A save without a setup plays with the defaults, not with the setup and cheats of the game before it (issue #1676).</summary>
        public override void ReadMissing(SaveReader r)
        {
            GameSetup.Current = new GameSetup();
            GovernmentGodMode.Follow(GameSetup.Current);
        }
    }

    /// <summary>
    /// The ground. Layer 0 is referenced, never copied: the save keeps the
    /// map's <c>map.json</c> text (which says where layer 0 comes from: tiles
    /// in the map's folder, or a generator and its seed) and the folder it was
    /// opened from. Layer 1 (terraforming) and the changes to the category
    /// layers (the land-use plan...) are stored as sparse deltas: only the
    /// tiles that differ from the original map. From version 2, the terrain
    /// detail layer (issue #127) follows, its 4, 2 and 1 m tiles; a version 1
    /// save has none.
    /// </summary>
    [SaveSection]
    public sealed class MapSaveSection : SaveSection
    {
        public override string Id => "core.map";
        public override int Version => 2;
        public override int Order => 0;

        /// <summary>Where a save's map is, once found.</summary>
        public sealed class Reference
        {
            public string Name;
            public string Folder;
            public string Description;
            public ulong Fingerprint;

            /// <summary>Opens the map: from its folder, or from its description for maps that need no files.</summary>
            public TerrainMap Open(out string name) => MapStorage.FromDescription(Description, Folder, out name);
        }

        public override void Write(SaveWriter w)
        {
            if (!MapSession.HasMap)
            {
                w.Out.Write(false);
                return;
            }

            TerrainMap map = MapSession.Current;
            string description = DescriptionOf(map, MapSession.Name, MapSession.Folder);
            if (description == null)
            {
                throw new InvalidOperationException($"The map '{MapSession.Name}' has no folder, so a save cannot refer to it.");
            }

            w.Out.Write(true);
            w.Out.Write(MapSession.Name ?? string.Empty);
            w.WriteNullable(MapSession.Folder);
            w.Out.Write(description);
            w.Out.Write(Fingerprint(description));

            MapStorage.WriteLayer1(map, w.Out);

            List<CategoryLayer> changed = map.AllLayers.Where(l => l.OverrideTileCount > 0).OrderBy(l => l.Name, StringComparer.Ordinal).ToList();
            w.Out.Write(changed.Count);
            foreach (CategoryLayer layer in changed)
            {
                MapStorage.WriteLayerChanges(layer, w.Out);
            }

            MapStorage.WriteDetail(map, w.Out);
        }

        public override void Read(SaveReader r)
        {
            Reference saved = ReadReference(r.In);
            if (saved == null)
            {
                return;
            }

            // The map is normally opened by whoever loads the save (before the
            // city scene); open it here when it is not, or not this one.
            if (!MapSession.HasMap || Fingerprint(DescriptionOf(MapSession.Current, MapSession.Name, MapSession.Folder)) != saved.Fingerprint ||
                MapSession.Current.AllLayers.Any(l => l.OverrideTileCount > 0))
            {
                var errors = new List<string>();
                Reference found = Resolve(saved, errors) ?? throw new InvalidDataException(string.Join(" ", errors));
                // A real place built again since (#1819) is open already, when the loader found it so: not a second time.
                bool open = MapSession.HasMap && found.Folder != null && string.Equals(found.Folder, MapSession.Folder, PathComparison) &&
                            Fingerprint(found.Description) == Fingerprint(DescriptionOf(MapSession.Current, MapSession.Name, MapSession.Folder)) &&
                            !MapSession.Current.AllLayers.Any(l => l.OverrideTileCount > 0);
                if (!open) MapSession.Open(found.Open(out string name), name, found.Folder);
            }

            MapStorage.ReadLayer1(MapSession.Current, r.In);
            int layers = r.ReadCount(4, 4096, "the changed map layers");
            for (int i = 0; i < layers; i++)
            {
                MapStorage.ReadLayerChanges(MapSession.Current, r.In);
            }

            // Version 2: the terrain detail layer (issue #127); older saves had none,
            // nor has a chunk MapChunk.Rebase rewrote from one without a map.
            if (r.Version >= 2 && !r.AtEnd) MapStorage.ReadDetail(MapSession.Current, r.In);
            else MapStorage.ClearDetail(MapSession.Current);
        }

        public override void ReadMissing(SaveReader reader) => MapSession.Close();

        /// <summary>
        /// Finds the map a save was made on: in the folder it was opened from,
        /// else any map folder under the maps folder with the same
        /// <c>map.json</c> (the map was moved), else from the description alone
        /// when the map needs no files. Null, with a reason, when it is missing.
        /// A real place built again since has the same ground but perhaps other rivers, land use or climate
        /// (<see cref="BuiltData"/>): one's own game opens on it, a <paramref name="shared"/> one, sent by
        /// another player, does not, as the two machines would part (issue #1819).
        /// </summary>
        public static Reference Resolve(SaveFile file, List<string> errors, bool shared = false)
        {
            SaveChunk chunk = file.Find("core.map");
            if (chunk == null)
            {
                errors.Add("The save has no map.");
                return null;
            }

            try
            {
                Reference saved = ReadReference(new BoundedBinaryReader(new MemoryStream(chunk.Data)));
                if (saved == null)
                {
                    errors.Add("The save has no map.");
                    return null;
                }

                return Resolve(saved, errors, shared);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ArgumentException
                                      || e is NotSupportedException || e is System.Security.SecurityException)
            {
                // A map.json that is locked or unreadable, a folder that cannot be listed, a damaged reference:
                // the load is refused with the reason, before the running game is touched (#1038).
                errors.Add($"The map this game was played on could not be checked ({e.Message}).");
                return null;
            }
        }

        static Reference Resolve(Reference saved, List<string> errors, bool shared = false)
        {
            // The stored folder is a hint (#1043): whoever made the file chose it, so it is read only
            // when it lies in the game's own folders, or is the folder of the map open now.
            if (saved.Folder != null && IsTrustedFolder(saved.Folder, FolderRoots()) && Matches(saved.Folder, saved.Fingerprint))
            {
                return saved;
            }

            string maps = MapStorage.DefaultMapsFolder, rebuilt = null;
            if (Directory.Exists(maps))
            {
                foreach (string folder in Directory.GetDirectories(maps).OrderBy(f => f, StringComparer.Ordinal))
                {
                    if (Matches(folder, saved.Fingerprint))
                    {
                        return new Reference { Name = saved.Name, Folder = folder, Description = saved.Description, Fingerprint = saved.Fingerprint };
                    }

                    string path = Path.Combine(folder, MapStorage.MapFileName);
                    if (rebuilt == null && File.Exists(path) && BuiltData.DiffersInDataOnly(File.ReadAllText(path), saved.Description)) rebuilt = folder;
                }
            }

            if (rebuilt != null && shared)
            {
                // TRANSLATORS: Why a player cannot join a multiplayer game. {0} is the name of the map. The host is the player whose game it is; the maps folder is where the game keeps its maps on disk.
                errors.Add(Translations.T("Your copy of the map {0} is not the same as the host's: its rivers, land use, boundaries or climate differ, because it was built on another day or by another version of the game. Ask the host for their map's folder and put it in your maps folder in place of yours.", saved.Name));
                return null;
            }

            if (rebuilt != null)
            {
                UnityEngine.Debug.LogWarning($"OpenSquare: the map '{saved.Name}' was built again since this game was saved; its rivers, land use or climate may differ.");
                return new Reference { Name = saved.Name, Folder = rebuilt, Description = File.ReadAllText(Path.Combine(rebuilt, MapStorage.MapFileName)), Fingerprint = saved.Fingerprint };
            }

            if (!MapStorage.NeedsFolder(saved.Description))
            {
                return new Reference { Name = saved.Name, Folder = null, Description = saved.Description, Fingerprint = saved.Fingerprint };
            }

            errors.Add($"The map '{saved.Name}' this game was played on is missing" +
                       (saved.Folder != null ? $" (it was in {saved.Folder})." : "."));
            return null;
        }

        static Reference ReadReference(BinaryReader r)
        {
            if (!r.ReadBoolean())
            {
                return null;
            }

            return new Reference
            {
                Name = r.ReadString(),
                Folder = r.ReadBoolean() ? r.ReadString() : null,
                Description = r.ReadString(),
                Fingerprint = r.ReadUInt64(),
            };
        }

        /// <summary>
        /// The folders a save's map folder may lie in: the game's data folder (maps, content, cache,
        /// scenarios) and its shipped content, plus the folder of the map open now (the player's own).
        /// </summary>
        static IEnumerable<string> FolderRoots()
        {
            yield return UnityEngine.Application.persistentDataPath;
            yield return UnityEngine.Application.streamingAssetsPath;
            if (MapSession.HasMap && MapSession.Folder != null) yield return MapSession.Folder;
        }

        static readonly StringComparison PathComparison =
            Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        /// <summary>
        /// Whether a map folder read from a save may be opened (#1043): an absolute path on this
        /// machine that, made full, is one of <paramref name="roots"/> or lies under one. Never a
        /// network share or device path (<c>\\host\share</c>, <c>//host</c>, <c>\\?\</c>, <c>\\.\</c>),
        /// a relative path, or one that climbs out of a root with "..".
        /// </summary>
        public static bool IsTrustedFolder(string folder, IEnumerable<string> roots)
        {
            if (string.IsNullOrWhiteSpace(folder) || folder.Length > 1024 || roots == null) return false;
            if (folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || IsShareOrDevice(folder) || !Path.IsPathRooted(folder)) return false;
            if (Path.DirectorySeparatorChar == '\\' && (folder.Length < 3 || folder[1] != ':' || (folder[2] != '\\' && folder[2] != '/'))) return false; // a drive, fully given
            string full = FullFolder(folder);
            if (full == null || IsShareOrDevice(full)) return false;
            foreach (string root in roots)
            {
                string r = string.IsNullOrEmpty(root) || IsShareOrDevice(root) ? null : FullFolder(root);
                if (r == null) continue;
                if (string.Equals(full, r, PathComparison) || full.StartsWith(r + Path.DirectorySeparatorChar, PathComparison)) return true;
            }

            return false;
        }

        static bool IsShareOrDevice(string path) =>
            path.Length >= 2 && (path[0] == '\\' || path[0] == '/') && (path[1] == '\\' || path[1] == '/');

        static string FullFolder(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException || e is System.Security.SecurityException || e is IOException)
            {
                return null;
            }
        }

        static bool Matches(string folder, ulong fingerprint)
        {
            string path = Path.Combine(folder, MapStorage.MapFileName);
            return File.Exists(path) && Fingerprint(File.ReadAllText(path)) == fingerprint;
        }

        static string DescriptionOf(TerrainMap map, string name, string folder)
        {
            if (folder != null)
            {
                string path = Path.Combine(folder, MapStorage.MapFileName);
                if (File.Exists(path))
                {
                    return File.ReadAllText(path);
                }
            }

            return MapStorage.Describe(map, name);
        }

        /// <summary>Hash of a map.json text, ignoring line endings.</summary>
        public static ulong Fingerprint(string description) => MapChunk.Fingerprint(description);
    }
}
