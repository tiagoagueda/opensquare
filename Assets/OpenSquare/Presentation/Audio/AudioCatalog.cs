using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Modding;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>A sound file inside a package.</summary>
    public sealed class SoundFile
    {
        public readonly ModPackage Package;

        /// <summary>Canonical path inside the package.</summary>
        public readonly string Path;

        public SoundFile(ModPackage package, string path)
        {
            Package = package;
            Path = path;
        }

        /// <summary>Unique name of this file in this package version, for caches.</summary>
        public string Key => $"{Package.Id}-{Package.Version}/{Path}";

        public override string ToString() => $"{Package.Id}:{Path}";
    }

    /// <summary>A named sound: one or more variants (one is picked at random each time) and a gain.</summary>
    public sealed class SoundDefinition
    {
        public readonly string Id;
        public readonly List<SoundFile> Variants = new List<SoundFile>();
        public float Gain = 1f;

        /// <summary>Package that last set this sound.</summary>
        public string From;

        public SoundDefinition(string id) => Id = id;

        /// <summary>Mixer channel a sound plays on, from its name: ui.* is the interface, ambience.* the ambience, anything else the city.</summary>
        public AudioChannel Channel => AudioCatalog.ChannelOf(Id);
    }

    /// <summary>A track of the music playlist.</summary>
    public sealed class MusicTrack
    {
        /// <summary>Stable identity for the player's choices: <c>package:path</c>, or <c>file:name</c> for the player's own files.</summary>
        public readonly string Key;
        public readonly string Title;

        /// <summary>The file inside a package, or null for a loose file.</summary>
        public readonly SoundFile File;

        /// <summary>Full path of a loose file (the Music folders), or null.</summary>
        public readonly string LoosePath;

        /// <summary>Level set by the package's [gain] (1 for the player's own files).</summary>
        public float Gain = 1f;

        public MusicTrack(SoundFile file, string title)
        {
            File = file;
            Title = string.IsNullOrWhiteSpace(title) ? System.IO.Path.GetFileNameWithoutExtension(file.Path) : title.Trim();
            Key = file.ToString();
        }

        public MusicTrack(string loosePath)
        {
            LoosePath = loosePath;
            Title = System.IO.Path.GetFileNameWithoutExtension(loosePath);
            Key = "file:" + System.IO.Path.GetFileName(loosePath);
        }

        public override string ToString() => Title;
    }

    /// <summary>
    /// Every sound and music track the loaded packages provide. A package adds
    /// sounds with an <c>audio.toml</c> at its root:
    ///
    /// <code>
    /// [sounds]                # id = file, or a list of files to pick from at random
    /// "ui.click" = ["sounds/ui/click-1.ogg", "sounds/ui/click-2.ogg"]
    /// "ambience.sea" = "ambience/sea.ogg"
    ///
    /// [gain]                  # optional, 0 to 1 (default 1): a sound id or a music file
    /// "ui.click" = 0.6
    /// "music/harbour-morning.ogg" = 0.8
    ///
    /// [music]                 # file = title
    /// "music/harbour-morning.ogg" = "Harbour morning"
    ///
    /// [playlist]
    /// replace = false         # true: drop the music of packages loaded earlier
    ///
    /// [commands]              # a sound when a player command is applied
    /// BuildRoadCommand = "city.road.build"
    /// </code>
    ///
    /// Packages are read in load order, so a later package replaces a sound of
    /// an earlier one by giving the same id (an empty list silences it), and
    /// adds music to the playlist. The base game's sounds are the package
    /// <c>core.audio</c>, exactly like a mod.
    /// </summary>
    public sealed class AudioCatalog
    {
        public const string FileName = "audio.toml";

        public static readonly string[] Extensions = { ".ogg", ".wav", ".mp3" };

        /// <summary>
        /// Highest gain a package may set. The players cannot play a file louder
        /// than it is, so a higher value is taken as this (#1933).
        /// </summary>
        public const float MaxGain = 1f;

        /// <summary>Where a package with sounds says where they come from.</summary>
        public const string CreditsName = "CREDITS.md";

        readonly Dictionary<string, SoundDefinition> m_Sounds = new Dictionary<string, SoundDefinition>(StringComparer.Ordinal);
        readonly List<MusicTrack> m_Music = new List<MusicTrack>();
        readonly Dictionary<string, string> m_Commands = new Dictionary<string, string>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, SoundDefinition> Sounds => m_Sounds;
        public IReadOnlyList<MusicTrack> Music => m_Music;

        /// <summary>Sound id to play when a command of this type (class name) is applied.</summary>
        public IReadOnlyDictionary<string, string> CommandSounds => m_Commands;

        /// <summary>Packages that provided audio, in load order.</summary>
        public readonly List<ModPackage> Packages = new List<ModPackage>();

        public static readonly AudioCatalog Empty = new AudioCatalog();

        public bool TryGet(string id, out SoundDefinition sound) =>
            m_Sounds.TryGetValue(id, out sound) && sound.Variants.Count > 0;

        public static AudioChannel ChannelOf(string soundId)
        {
            if (soundId.StartsWith("ui.", StringComparison.Ordinal)) return AudioChannel.Interface;
            if (soundId.StartsWith("ambience.", StringComparison.Ordinal)) return AudioChannel.Ambience;
            return AudioChannel.Effects;
        }

        /// <summary>
        /// Reads the <c>audio.toml</c> of every package, in load order. Problems
        /// (a missing file, a bad value) are added to <paramref name="errors"/>
        /// and skip only the entry concerned.
        /// </summary>
        public static AudioCatalog Build(IEnumerable<ModPackage> loadOrder, List<string> errors = null)
        {
            var catalog = new AudioCatalog();
            foreach (ModPackage package in loadOrder)
            {
                Dictionary<string, object> toml;
                try
                {
                    // Looking for a file lists a folder, which may have been deleted while the city runs (#1935).
                    if (!package.Exists(FileName)) continue;
                    toml = TomlLite.Parse(package.ReadText(FileName));
                }
                catch (TomlLite.ParseException e)
                {
                    errors?.Add($"{package.Id}: {FileName} {e.Message}");
                    continue;
                }
                catch (Exception e) when (e is ModException || e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
                {
                    errors?.Add($"{package.Id}: {FileName} could not be read: {e.Message}"); // a damaged package: the others still sound (#1935)
                    continue;
                }

                catalog.Packages.Add(package);
                if (!package.Exists(CreditsName))
                {
                    errors?.Add($"{package.Id}: no {CreditsName} to say where its sounds and music come from"); // #1934; they play all the same
                }

                catalog.Read(package, toml, errors ?? new List<string>());
            }

            return catalog;
        }

        /// <summary>A text that is the same for two catalogs that sound the same: their packages, in order, and every file as it is on disk (#1935).</summary>
        public string Fingerprint() => SoundPackages.Fingerprint(
            Packages.Select(p => (p, FileName))
                .Concat(m_Sounds.Values.SelectMany(s => s.Variants).Concat(m_Music.Select(t => t.File)).Select(f => (f.Package, f.Path))));

        void Read(ModPackage package, Dictionary<string, object> toml, List<string> errors)
        {
            string where = $"{package.Id}: {FileName}";
            foreach (string key in toml.Keys)
            {
                if (!(toml[key] is Dictionary<string, object>) || !(key is "sounds" or "gain" or "music" or "playlist" or "commands"))
                {
                    errors.Add($"{where}: unknown entry '{key}' (expected the tables [sounds], [gain], [music], [playlist], [commands])");
                }
            }

            if (Table(toml, "sounds") is { } sounds)
            {
                foreach (KeyValuePair<string, object> pair in sounds)
                {
                    List<string> paths = pair.Value switch
                    {
                        string one => new List<string> { one },
                        List<object> many when many.All(v => v is string) => many.Cast<string>().ToList(),
                        _ => null,
                    };
                    if (paths == null)
                    {
                        errors.Add($"{where}: sound '{pair.Key}' must be a file or a list of files");
                        continue;
                    }

                    var definition = new SoundDefinition(pair.Key) { From = package.Id };
                    foreach (string path in paths)
                    {
                        if (CheckFile(package, path, $"sound '{pair.Key}'", where, errors) is { } file)
                        {
                            definition.Variants.Add(file);
                        }
                    }

                    if (definition.Variants.Count > 0 || paths.Count == 0)
                    {
                        m_Sounds[pair.Key] = definition;
                    }
                }
            }

            if (Table(toml, "playlist") is { } playlist && playlist.TryGetValue("replace", out object replace))
            {
                if (replace is bool r)
                {
                    if (r) m_Music.Clear();
                }
                else
                {
                    errors.Add($"{where}: playlist replace must be true or false");
                }
            }

            if (Table(toml, "music") is { } music)
            {
                foreach (KeyValuePair<string, object> pair in music.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (!(pair.Value is string title))
                    {
                        errors.Add($"{where}: music '{pair.Key}' must be given a title in quotes");
                        continue;
                    }

                    if (CheckFile(package, pair.Key, "music", where, errors) is { } file)
                    {
                        var track = new MusicTrack(file, title);
                        m_Music.RemoveAll(t => t.Key == track.Key);
                        m_Music.Add(track);
                    }
                }
            }

            if (Table(toml, "gain") is { } gains) // after [music]: it may name a track
            {
                foreach (KeyValuePair<string, object> pair in gains)
                {
                    double? value = pair.Value switch { double d => d, long l => l, _ => null };
                    if (value == null || !(value >= 0))
                    {
                        errors.Add($"{where}: gain of '{pair.Key}' must be a number from 0 to {MaxGain}");
                        continue;
                    }

                    if (value > MaxGain)
                    {
                        errors.Add($"{where}: gain of '{pair.Key}' is above {MaxGain} and is taken as {MaxGain}: make the file itself louder");
                        value = MaxGain;
                    }

                    if (m_Sounds.TryGetValue(pair.Key, out SoundDefinition sound))
                    {
                        sound.Gain = (float)value.Value;
                    }
                    else if (TrackOf(package, pair.Key) is { } track)
                    {
                        track.Gain = (float)value.Value;
                    }
                    else
                    {
                        errors.Add($"{where}: gain for '{pair.Key}', which is no sound and no music file of this package");
                    }
                }
            }

            if (Table(toml, "commands") is { } commands)
            {
                foreach (KeyValuePair<string, object> pair in commands)
                {
                    if (pair.Value is string id)
                    {
                        m_Commands[pair.Key] = id;
                    }
                    else
                    {
                        errors.Add($"{where}: command '{pair.Key}' must name a sound id");
                    }
                }
            }
        }

        /// <summary>The track a package's [music] lists under this path, or null.</summary>
        MusicTrack TrackOf(ModPackage package, string path) =>
            m_Music.Find(t => t.File.Package == package && string.Equals(t.File.Path, path, StringComparison.Ordinal));

        static Dictionary<string, object> Table(Dictionary<string, object> toml, string name) =>
            toml.TryGetValue(name, out object value) ? value as Dictionary<string, object> : null;

        static SoundFile CheckFile(ModPackage package, string path, string what, string where, List<string> errors)
        {
            string canonical;
            try
            {
                canonical = ModPaths.Normalise(path);
            }
            catch (ModException e)
            {
                errors.Add($"{where}: {what}: {e.Message}");
                return null;
            }

            if (!Extensions.Contains(Path.GetExtension(canonical).ToLowerInvariant()))
            {
                errors.Add($"{where}: {what}: '{canonical}' is not .ogg, .wav or .mp3");
                return null;
            }

            if (!package.Exists(canonical))
            {
                errors.Add($"{where}: {what}: no file '{canonical}' in the package");
                return null;
            }

            return new SoundFile(package, canonical);
        }
    }
}
