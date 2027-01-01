using System;
using System.Linq;
using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Audio;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>Console commands for sound and music (documented in docs/COMMANDS.md).</summary>
    static class AudioConsole
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "music", Usage = "[next|previous|pause|play <number>|list|rescan|source [game|system|auto]]",
                Help = "Controls the music player, or another app's music; without an argument, says what is playing.",
                Run = Music,
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "sound", Usage = "[list [prefix]|play <id>|ambience|voices|reload]",
                Help = "Lists or plays the loaded sounds, shows the ambience levels or the voices in use, or reloads the sound packages.",
                Run = Sound,
            });
        }

        static string Music(string[] args)
        {
            MusicPlayer player = MusicPlayer.Instance;
            string what = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
            switch (what)
            {
                case "":
                    if (SystemMedia.Controlling) return SystemMediaNow();
                    if (!MusicPlayer.Enabled) return Translations.T("Music is off (settings, Music tab).");
                    return player.NowPlaying == null
                        // TRANSLATORS: Console output in the audio console. {0} is the count
                        ? Translations.N(player.Tracks.Count(MusicPlayer.IsIncluded), "Nothing playing; {0} track in the playlist.", "Nothing playing; {0} tracks in the playlist.")
                        // TRANSLATORS: "Paused: {0}": Console output in the audio console. {0} is the now playing | "Now playing: {0}": Console output in the audio console. {0} is the now playing
                        : player.Paused ? Translations.T("Paused: {0}", player.NowPlaying) : Translations.T("Now playing: {0}", player.NowPlaying);
                case "next":
                    MusicControls.Next();
                    // TRANSLATORS: Console output in the audio console. Short text: keep the translation short too
                    return Translations.T("Next track.");
                case "previous":
                case "prev":
                    MusicControls.Previous();
                    // TRANSLATORS: Console output in the audio console. Short text: keep the translation short too
                    return Translations.T("Previous track.");
                case "pause":
                    if (SystemMedia.Controlling)
                    {
                        SystemMedia.PlayPause();
                        // TRANSLATORS: "Play or pause sent to {0}.": Console output in the audio console. {0} is the app name | "the system": Console output in the audio console. Short text: keep the translation short too
                        return Translations.T("Play or pause sent to {0}.", SystemMedia.Info.AppName ?? Translations.T("the system"));
                    }

                    player.TogglePause();
                    // TRANSLATORS: "Music paused.": Console output in the audio console. Short text: keep the translation short too | "Music playing.": Console output in the audio console. Short text: keep the translation short too
                    return player.Paused ? Translations.T("Music paused.") : Translations.T("Music playing.");
                case "source":
                    return Source(args);
                case "list":
                {
                    var text = new StringBuilder();
                    for (int i = 0; i < player.Tracks.Count; i++)
                    {
                        MusicTrack t = player.Tracks[i];
                        text.Append(t == player.Current ? "▶ " : "  ").Append(i + 1).Append(". ").Append(t.Title)
                            // TRANSLATORS: Console output in the audio console. Short text: keep the translation short too
                            .Append(MusicPlayer.IsIncluded(t) ? string.Empty : "  " + Translations.T("(left out)"))
                            .Append("  [").Append(t.Key).Append("]\n");
                    }

                    // TRANSLATORS: Console output in the audio console. Short text: keep the translation short too
                    return text.Length == 0 ? Translations.T("No music.") : text.ToString().TrimEnd();
                }
                case "play":
                    if (args.Length < 2 || !int.TryParse(args[1], out int n) || n < 1 || n > player.Tracks.Count)
                    {
                        return Translations.T("Use: music play <number>, with a number from music list.");
                    }

                    player.Play(player.Tracks[n - 1]);
                    // TRANSLATORS: Console output in the audio console. {0} is the title
                    return Translations.T("Now playing: {0}", player.Tracks[n - 1].Title);
                case "rescan":
                    AudioPackages.LookAgain();
                    // TRANSLATORS: Console output in the audio console. {0} is the count
                    return Translations.N(player.Tracks.Count, "{0} track.", "{0} tracks.");
                default:
                    return Translations.T("Use: music, music next, music previous, music pause, music list, music play <number>, music rescan or music source [game|system|auto].");
            }
        }

        /// <summary><c>music source</c>: shows or sets what the controls play, and what the system integration found.</summary>
        static string Source(string[] args)
        {
            UserSettings settings = UserSettings.Current;
            if (args.Length >= 2)
            {
                MusicSource? chosen = args[1].ToLowerInvariant() switch
                {
                    "game" => MusicSource.Game,
                    "system" => MusicSource.System,
                    "auto" or "automatic" => MusicSource.Automatic,
                    _ => null,
                };
                if (chosen == null) return Translations.T("Use: music source game, music source system or music source auto.");
                settings.MusicSource = chosen.Value;
                settings.Apply();
                settings.Save();
            }

            var text = new StringBuilder();
            text.Append(MusicControls.SourceName(settings.MusicSource)).Append('\n');
            // TRANSLATORS: Console output in the audio console. {0} is the status
            text.Append(Translations.T("System media: {0}", SystemMedia.Status));
            if (SystemMedia.Controlling) text.Append('\n').Append(SystemMediaNow());
            return text.ToString();
        }

        static string SystemMediaNow()
        {
            ExternalMediaInfo info = SystemMedia.Info;
            if (!SystemMedia.KnowsWhatIsPlaying) return Translations.T("The controls send media keys; the system does not say what plays.");
            if (!info.HasSession) return Translations.T("No app is playing music.");
            string what = MusicControls.SystemMediaTooltip(info);
            // TRANSLATORS: Console output in the audio console. {0} is the what
            return info.Playback == ExternalPlayback.Playing ? what : Translations.T("Paused. {0}", what);
        }

        /// <summary><c>sound voices</c>: how many sounds play, how many had to give way, and what they are, the most urgent first.</summary>
        static string Voices()
        {
            AudioSource[] playing = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                .Where(s => s.isPlaying && s.clip != null)
                .OrderBy(s => s.priority).ThenBy(s => s.clip.name, StringComparer.Ordinal).ToArray();
            int waiting = playing.Count(s => s.isVirtual);
            var text = new StringBuilder();
            // TRANSLATORS: Console output in the audio console: how many sounds are heard at this moment, and how many at most. {0} and {1} are counts
            text.Append(Translations.T("Sounds heard now: {0} of at most {1}.", playing.Length - waiting, AudioSettings.GetConfiguration().numRealVoices)).Append('\n');
            // TRANSLATORS: Console output in the audio console: sounds that are playing but silent, because too many play at once. {0} is the count
            if (waiting > 0) text.Append(Translations.N(waiting, "{0} sound has to wait.", "{0} sounds have to wait.")).Append('\n');
            foreach (AudioSource s in playing)
            {
                text.Append(s.isVirtual ? "- " : "▶ ").Append(s.priority.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(3)).Append("  ")
                    .Append((s.volume * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append("%  ").Append(s.clip.name).Append('\n');
            }

            return text.ToString().TrimEnd();
        }

        static string Sound(string[] args)
        {
            string what = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            switch (what)
            {
                case "list":
                {
                    string prefix = args.Length > 1 ? args[1] : string.Empty;
                    var text = new StringBuilder();
                    foreach (SoundDefinition s in AudioSystem.Catalog.Sounds.Values
                                 .Where(s => s.Id.StartsWith(prefix, StringComparison.Ordinal))
                                 .OrderBy(s => s.Id, StringComparer.Ordinal))
                    {
                        text.Append(s.Id).Append("  ×").Append(s.Variants.Count).Append("  ").Append(s.From);
                        if (Math.Abs(s.Gain - 1f) > 0.001f) text.Append("  gain ").Append(s.Gain.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                        text.Append('\n');
                    }

                    foreach (string e in AudioSystem.Errors)
                    {
                        text.Append("! ").Append(e).Append('\n');
                    }

                    return text.Length == 0 ? Translations.T("No sounds loaded.") : text.ToString().TrimEnd();
                }
                case "play":
                    if (args.Length < 2) return Translations.T("Use: sound play <id>, with an id from sound list.");
                    // TRANSLATORS: "Playing {0}.": Console output in the audio console. {0} is the args | "No sound '{0}'.": Console output in the audio console. {0} is the args
                    return GameSounds.Play(args[1]) ? Translations.T("Playing {0}.", args[1]) : Translations.T("No sound '{0}'.", args[1]);
                case "ambience":
                {
                    var text = new StringBuilder();
                    foreach (AmbienceLayer layer in Enum.GetValues(typeof(AmbienceLayer)))
                    {
                        float v = AmbiencePlayer.Playing[(int)layer];
                        text.Append(layer.ToString().PadRight(9)).Append(' ')
                            .Append(new string('█', (int)Math.Round(v * 20))).Append(' ')
                            .Append((v * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append("%\n");
                    }

                    return text.ToString().TrimEnd();
                }
                case "voices":
                    return Voices();
                case "reload":
                    AudioPackages.LookAgain();
                    // TRANSLATORS: Console output in the audio console. {0} is the count; {1} is the count; {2} is the count
                    return Translations.T("Sounds: {0}. Music tracks: {1}. Packages: {2}.",
                        AudioSystem.Catalog.Sounds.Count, AudioSystem.Catalog.Music.Count, AudioSystem.Catalog.Packages.Count);
                default:
                    return Translations.T("Use: sound list, sound play <id>, sound ambience, sound voices or sound reload.");
            }
        }
    }
}
