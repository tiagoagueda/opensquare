using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Sound ----------

        static void BuildSound(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("VOLUME", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Volume("Master", () => s.MasterVolume, v => s.MasterVolume = v, () => GameAudio.Master = s.MasterVolume));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Volume("City sounds", () => s.EffectsVolume, v => s.EffectsVolume = v, () => GameAudio.SetVolume(AudioChannel.Effects, s.EffectsVolume)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Volume("Ambience", () => s.AmbienceVolume, v => s.AmbienceVolume = v, () => GameAudio.SetVolume(AudioChannel.Ambience, s.AmbienceVolume)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Volume("Interface", () => s.InterfaceVolume, v => s.InterfaceVolume = v, () => GameAudio.SetVolume(AudioChannel.Interface, s.InterfaceVolume)));
            // TRANSLATORS: A checkbox under the volumes: music and city sounds get quieter while a critical alert or a disaster siren sounds. Keep it short
            scroll.Add(Ui.Field("Lower other sounds for warnings", Check(() => s.LowerSoundsForWarnings, v => s.LowerSoundsForWarnings = v)));
            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("BACKGROUND", "os-h3"));
            scroll.Add(Ui.Field("Mute in the background", Check(() => s.MuteInBackground, v => s.MuteInBackground = v)));
            scroll.Add(Ui.Text("City sounds are traffic, industry and building work; ambience is wind, water, birds and crowds. Both follow what the camera sees, and the city is muffled while the game is paused. Music has its own tab.", "os-note"));

            if (AudioSystem.Errors.Count > 0)
            {
                scroll.Add(Ui.Text("PROBLEMS WITH SOUND PACKAGES", "os-h3"));
                foreach (string error in AudioSystem.Errors.Take(12))
                {
                    scroll.Add(Ui.Raw(error, "os-note"));
                }
            }
        }

        // ---------- Music ----------

        static void BuildMusic(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            MusicPlayer player = MusicPlayer.Instance;
            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("MUSIC", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Play music", Check(() => s.MusicEnabled, v => s.MusicEnabled = v)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Volume("Music volume", () => s.MusicVolume, v => s.MusicVolume = v, () => GameAudio.SetVolume(AudioChannel.Music, s.MusicVolume)));
            // TRANSLATORS: "Order": A text in the settings page. Short text: keep the translation short too | "Shuffle": A text in the settings page. Short text: keep the translation short too | "In order": A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Order", Ui.Segmented(new List<(bool, string)> { (true, "Shuffle"), (false, "In order") },
                () => s.MusicShuffle, v => { s.MusicShuffle = v; Changed(); })));
            BuildMusicSource(scroll);

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("PLAYLIST", "os-h3"));
            var nowPlaying = Ui.Raw(string.Empty, "os-grow");
            var progress = Ui.Raw(string.Empty, "os-dim");
            var playIcon = new Icon(IconKind.Pause);
            var play = new Button(player.TogglePause);
            play.AddToClassList("os-icon-button");
            play.Add(playIcon);
            var controls = Ui.Box("os-row").With(
                // TRANSLATORS: A button label in the settings page, beside the previous icon. Short text: keep the translation short too
                Ui.IconButton(IconKind.Previous, "Previous track", player.Previous),
                play,
                // TRANSLATORS: A button label in the settings page, beside the previous icon. Short text: keep the translation short too
                Ui.IconButton(IconKind.Next, "Next track", player.Next),
                nowPlaying,
                progress);
            var list = Ui.Box("os-col");

            static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

            void Tick()
            {
                progress.text = player.Length > 0f ? $"{Clock(player.Position)} / {Clock(player.Length)}" : string.Empty;
            }

            void Fill()
            {
                if (list.panel == null && list.parent == null)
                {
                    return;
                }

                string playing = player.NowPlaying;
                // TRANSLATORS: "Nothing playing.": A label in the settings page. Short text: keep the translation short too | "Now playing: {0}": A label in the settings page. {0} is the playing
                nowPlaying.text = playing == null ? Translations.T("Nothing playing.") : Translations.T("Now playing: {0}", playing);
                playIcon.Kind = player.Paused ? IconKind.Play : IconKind.Pause;
                // TRANSLATORS: "Play music": A tooltip in the settings page. Short text: keep the translation short too | "Pause music": A tooltip in the settings page. Short text: keep the translation short too
                play.tooltip = player.Paused ? Translations.T("Play music") : Translations.T("Pause music");
                Tick();
                list.Clear();
                if (player.Tracks.Count == 0)
                {
                    list.Add(Ui.Text("No music yet. Put .ogg, .mp3 or .wav files in the Music folder of the game's data folder, or install a music package.", "os-note"));
                }

                foreach (MusicTrack track in player.Tracks)
                {
                    var item = Ui.Box("os-list-item");
                    var include = Ui.Checkbox(value: MusicPlayer.IsIncluded(track));
                    Ui.LocaliseTooltip(include, "In the playlist");
                    include.RegisterValueChangedCallback(e =>
                    {
                        player.SetIncluded(track, e.newValue);
                        s.ExcludedMusic = MusicPlayer.Excluded.OrderBy(k => k, StringComparer.Ordinal).ToArray();
                        s.Save();
                    });
                    item.Add(include);
                    var title = Ui.Raw(track.Title, "os-grow");
                    title.tooltip = track.File != null ? track.File.Package.Manifest.Name : Translations.T("Your Music folder");
                    item.Add(title);
                    item.SetSelected(player.Current == track && playing != null);
                    item.RegisterCallback<ClickEvent>(e =>
                    {
                        if (!(e.target is VisualElement v && v.GetFirstAncestorOfType<Toggle>() != null) && !(e.target is Toggle))
                        {
                            player.Play(track);
                        }
                    });
                    Ui.LocaliseTooltip(item, "Click to play");
                    list.Add(item);
                }
            }

            MusicPlayer.Changed += Fill;
            list.RegisterCallback<DetachFromPanelEvent>(_ => MusicPlayer.Changed -= Fill);
            list.schedule.Execute(Tick).Every(500);
            scroll.Add(controls);
            scroll.Add(list);
            scroll.Add(Ui.Box("os-row").With(
                Ui.Button("Look for new tracks", AudioPackages.LookAgain),
                Ui.Button("Open the music folder", () =>
                {
                    Directory.CreateDirectory(MusicPlayer.UserFolder);
                    Application.OpenURL("file:///" + MusicPlayer.UserFolder.Replace('\\', '/'));
                })));
            Fill();
        }

        /// <summary>
        /// What the music controls play: the game's music, another app's
        /// (through the system), or whichever plays. Pictograms, names in the
        /// tooltips, and a line saying what the system integration found.
        /// </summary>
        static void BuildMusicSource(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            var row = Ui.Box("os-segmented");
            var buttons = new List<(Button button, MusicSource source)>();
            var status = Ui.Raw(string.Empty, "os-note");

            void Refresh()
            {
                foreach ((Button button, MusicSource source) in buttons)
                {
                    button.SetSelected(s.MusicSource == source);
                }

                if (s.MusicSource == MusicSource.Game)
                {
                    status.text = Translations.T("The controls play the game's music. With System media they pause and skip the music another app is playing (Spotify, a browser...), and Automatic does so while that music plays.");
                }
                else
                {
                    ExternalMediaInfo info = SystemMedia.Info;
                    string now = SystemMedia.Controlling ? MusicControls.SystemMediaTooltip(info) : Translations.T("The game's music for now.");
                    status.text = SystemMedia.Status + " " + now;
                }
            }

            foreach ((MusicSource source, IconKind icon) in new[]
                     {
                         (MusicSource.Game, IconKind.Music),
                         (MusicSource.System, IconKind.SystemMedia),
                         (MusicSource.Automatic, IconKind.Automatic),
                     })
            {
                MusicSource value = source;
                Button button = Ui.IconButton(icon, null, () =>
                {
                    s.MusicSource = value;
                    Changed();
                    Refresh();
                });
                button.tooltip = MusicControls.SourceName(value);
                buttons.Add((button, value));
                row.Add(button);
            }

            SystemMedia.Changed += Refresh;
            row.RegisterCallback<DetachFromPanelEvent>(_ => SystemMedia.Changed -= Refresh);
            row.schedule.Execute(Refresh).Every(500);
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Music source", row));
            scroll.Add(status);
            Refresh();
        }
    }
}
