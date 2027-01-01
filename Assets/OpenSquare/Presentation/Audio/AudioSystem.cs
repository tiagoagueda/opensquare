using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Underground;
using OpenSquare.Simulation;
using UnityEngine;
using UnityEngine.Networking;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// Plays the game's sounds. Lives for the whole session on the "Audio"
    /// object, across the menu and the city. It reads the sounds of the loaded
    /// packages (<see cref="AudioCatalog"/>), loads their files on demand,
    /// plays one-shot sounds (<see cref="Play"/>) on a small pool of sources per
    /// channel, plays a sound for player commands listed in <c>[commands]</c>,
    /// muffles the city while the game is paused or under a menu, and silences
    /// everything while the window is in the background (if the player wants).
    ///
    /// Use <see cref="GameSounds.Play"/> from game code; it does nothing in
    /// tests or before the system exists.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class AudioSystem : MonoBehaviour
    {
        const int VoicesPerChannel = 10;

        /// <summary>A sound that took longer than this to load is not played: it would come too late.</summary>
        const float MaxLateness = 0.35f;

        /// <summary>The same sound is not started twice within this time.</summary>
        const float RepeatGap = 0.045f;

        /// <summary>The same command sound is not started twice within this time.</summary>
        const float CommandGap = 0.35f;

        static AudioSystem s_Instance;

        /// <summary>What is loaded now (<see cref="AudioCatalog.Fingerprint"/>).</summary>
        static string s_Loaded;

        readonly Dictionary<string, AudioClip> m_Clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        readonly Dictionary<string, List<Action<AudioClip>>> m_Loading = new Dictionary<string, List<Action<AudioClip>>>(StringComparer.Ordinal);
        readonly HashSet<string> m_Failed = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, float> m_LastPlayed = new Dictionary<string, float>(StringComparer.Ordinal);
        readonly List<AudioSource>[] m_Voices = { new List<AudioSource>(), new List<AudioSource>(), new List<AudioSource>(), new List<AudioSource>() };
        readonly System.Random m_Random = new System.Random();
        int m_CommandsSeen;
        int m_Reloads; // what was being loaded at an earlier count is no longer wanted

        public static AudioSystem Instance => s_Instance;

        /// <summary>The sounds and music of the loaded packages.</summary>
        public static AudioCatalog Catalog { get; private set; } = AudioCatalog.Empty;

        /// <summary>Problems found reading the packages' audio.</summary>
        public static readonly List<string> Errors = new List<string>();

        /// <summary>Raised after the catalog is (re)loaded.</summary>
        public static event Action CatalogChanged;

        /// <summary>Set by the UI while a full-screen menu covers the city: the city is muffled more.</summary>
        public static bool CoveredByMenu { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            if (s_Instance != null || !Application.isPlaying)
            {
                return;
            }

            var go = new GameObject("Audio");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<AudioSystem>();
        }

        void Awake()
        {
            s_Instance = this;
            _ = GameAudio.Mixer;
            if (Catalog == AudioCatalog.Empty)
            {
                UseInstalled(GameSetup.Current?.EnabledMods); // the UI says which packages once it runs (AudioPackages)
            }

            gameObject.AddComponent<AmbiencePlayer>();
            gameObject.AddComponent<VehicleSoundPlayer>();
            gameObject.AddComponent<AlertSoundPlayer>();
            m_CommandsSeen = CommandQueue.History.Count;
        }

        // ------------------------------------------------------------------ catalog

        /// <summary>
        /// Uses the audio of the game's own packages and of those switched on
        /// (the newest compatible versions, as a new game), never of one that is
        /// only installed. If they conflict, only the game's own are used.
        /// Returns whether anything changed, as <see cref="Use"/>.
        /// </summary>
        public static bool UseInstalled(IEnumerable<string> enabled, IReadOnlyList<string> loadLast = null)
        {
            var errors = new List<string>();
            List<ModPackage> installed = InstalledPackages.Open(errors); // the set the menu and games use, not a copy of its own (#1011)
            return Use(SoundPackages.SwitchedOn(installed, enabled, loadLast, errors), errors);
        }

        /// <summary>
        /// Uses the audio of these packages (in load order), for example those of
        /// a running game, without any whose signature is broken. Does nothing,
        /// and returns false, when their sounds are the ones loaded already, so no
        /// sound or loop is cut for nothing (#1935).
        /// </summary>
        public static bool Use(IEnumerable<ModPackage> loadOrder, List<string> earlierErrors = null)
        {
            var errors = new List<string>(earlierErrors ?? new List<string>());
            AudioCatalog catalog = AudioCatalog.Build(ModSigning.DropInvalid(loadOrder.ToList(), ModTrust.Current, errors), errors);
            string fingerprint = catalog.Fingerprint();
            if (fingerprint != s_Loaded)
            {
                Put(catalog, fingerprint, errors);
                return true;
            }

            Report(errors);
            if (s_Instance != null) s_Instance.m_Failed.Clear(); // one that was locked may be read now
            return false;
        }

        /// <summary>Reads the audio of these packages (in load order) as they are, even if nothing changed.</summary>
        public static void Load(IEnumerable<ModPackage> loadOrder)
        {
            var errors = new List<string>();
            AudioCatalog catalog = AudioCatalog.Build(loadOrder, errors);
            Put(catalog, catalog.Fingerprint(), errors);
        }

        /// <summary>Keeps the problems for the console, and logs those not said before.</summary>
        static void Report(List<string> errors)
        {
            foreach (string e in errors.Except(Errors).ToList())
            {
                Debug.LogWarning("OpenSquare audio: " + e);
            }

            Errors.Clear();
            Errors.AddRange(errors);
        }

        static void Put(AudioCatalog catalog, string fingerprint, List<string> errors)
        {
            Report(errors);
            Catalog = catalog;
            s_Loaded = fingerprint;

            if (s_Instance != null)
            {
                s_Instance.ForgetClips();
                s_Instance.Preload("ui.");
                s_Instance.Preload("city."); // build actions: the first one is heard too
            }

            CatalogChanged?.Invoke();
        }

        void ForgetClips()
        {
            m_Reloads++; // files still loading end by themselves and are thrown away
            foreach (List<AudioSource> voices in m_Voices)
            {
                voices.ForEach(v => { v.Stop(); v.clip = null; });
            }

            foreach (AudioClip clip in m_Clips.Values)
            {
                if (clip != null) Destroy(clip);
            }

            m_Clips.Clear();
            m_Loading.Clear();
            m_Failed.Clear();
        }

        /// <summary>Loads every sound whose id starts with <paramref name="prefix"/>, so the first use is instant.</summary>
        public void Preload(string prefix)
        {
            foreach (SoundDefinition sound in Catalog.Sounds.Values.Where(s => s.Id.StartsWith(prefix, StringComparison.Ordinal)))
            {
                foreach (SoundFile file in sound.Variants)
                {
                    GetClip(file, false, null);
                }
            }
        }

        // ------------------------------------------------------------------ clips

        /// <summary>
        /// Gets the clip of a file, loading it if needed; <paramref name="done"/>
        /// runs with the clip (null if it cannot be read), at once when it is
        /// already loaded. Long sounds (music, ambience loops) should keep
        /// <paramref name="compressed"/> to save memory.
        /// </summary>
        public void GetClip(SoundFile file, bool compressed, Action<AudioClip> done)
        {
            string key = file.Key;
            if (m_Clips.TryGetValue(key, out AudioClip clip))
            {
                done?.Invoke(clip);
                return;
            }

            if (m_Failed.Contains(key))
            {
                done?.Invoke(null);
                return;
            }

            if (m_Loading.TryGetValue(key, out List<Action<AudioClip>> waiting))
            {
                if (done != null) waiting.Add(done);
                return;
            }

            m_Loading[key] = done != null ? new List<Action<AudioClip>> { done } : new List<Action<AudioClip>>();
            StartCoroutine(LoadClip(file, compressed));
        }

        IEnumerator LoadClip(SoundFile file, bool compressed)
        {
            string key = file.Key;
            int reloads = m_Reloads;
            AudioClip clip = null;
            string path = null;
            try
            {
                path = LocalPath(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is ModException)
            {
                Debug.LogWarning($"OpenSquare audio: cannot read {file}: {e.Message}");
            }

            if (path != null)
            {
                using UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, TypeOf(path));
                var handler = (DownloadHandlerAudioClip)request.downloadHandler;
                handler.compressed = compressed;
                handler.streamAudio = false;
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip != null) clip.name = file.ToString();
                }
                else
                {
                    Debug.LogWarning($"OpenSquare audio: cannot play {file} ({request.error})");
                }
            }

            if (reloads != m_Reloads)
            {
                // The sounds were read again meanwhile: whoever still wants this one has asked for it anew.
                if (clip != null) Destroy(clip);
                yield break;
            }

            if (clip != null) m_Clips[key] = clip;
            else m_Failed.Add(key);

            if (m_Loading.Remove(key, out List<Action<AudioClip>> waiting))
            {
                foreach (Action<AudioClip> callback in waiting)
                {
                    callback(clip);
                }
            }
        }

        /// <summary>
        /// A file the audio loader can open: the file itself for a package
        /// folder, otherwise a copy in the cache folder (Unity decodes audio
        /// only from files, not from inside a packed .osmod). A signed folder
        /// plays what was read when its signature was checked, not what the
        /// folder holds since.
        /// </summary>
        public static string LocalPath(SoundFile file)
        {
            string onDisk = file.Package.FileOnDisk(file.Path);
            if (onDisk != null) return onDisk;

            // Never outside the cache folder, whatever the package calls its file (#1063).
            string cached = ModPaths.Under(Path.Combine(Application.temporaryCachePath, "Audio", $"{file.Package.Id}-{file.Package.Version}"), file.Path);
            return SoundFileCache.Put(cached, file.Package.ReadBytes(file.Path));
        }

        public static AudioType TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".ogg" => AudioType.OGGVORBIS,
            ".mp3" => AudioType.MPEG,
            _ => AudioType.WAV,
        };

        // ------------------------------------------------------------------ one-shots

        /// <summary>
        /// Plays a sound of the catalog once: a random variant, at its gain times
        /// <paramref name="volume"/>, panned left (-1) to right (1). Unknown ids
        /// play nothing. Returns whether the sound exists.
        /// </summary>
        public bool Play(string id, float volume = 1f, float pan = 0f, float pitch = 1f, float minGap = RepeatGap)
        {
            if (!Catalog.TryGet(id, out SoundDefinition sound))
            {
                return false;
            }

            float now = Time.unscaledTime;
            if (m_LastPlayed.TryGetValue(id, out float last) && now - last < minGap)
            {
                return true;
            }

            m_LastPlayed[id] = now;
            SoundFile file = sound.Variants[m_Random.Next(sound.Variants.Count)];
            AudioChannel channel = sound.Channel;
            float gain = sound.Gain * volume;
            GetClip(file, false, clip =>
            {
                if (clip != null && Time.unscaledTime - now <= MaxLateness)
                {
                    StartVoice(channel, clip, gain, pan, pitch);
                }
            });
            return true;
        }

        void StartVoice(AudioChannel channel, AudioClip clip, float gain, float pan, float pitch)
        {
            List<AudioSource> voices = m_Voices[(int)channel];
            AudioSource voice = voices.FirstOrDefault(v => !v.isPlaying);
            if (voice == null)
            {
                if (voices.Count < VoicesPerChannel)
                {
                    voice = gameObject.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    voice.spatialBlend = 0f;
                    voice.ignoreListenerPause = false;
                    GameAudio.Route(voice, channel, GameAudio.OneShotPriorityOf(channel));
                    voices.Add(voice);
                }
                else
                {
                    // Steal the voice closest to its end.
                    voice = voices.OrderByDescending(v => v.clip == null ? 1f : v.time / Mathf.Max(0.01f, v.clip.length)).First();
                }
            }

            voice.Stop();
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(gain * GameAudio.SourceGain(channel));
            voice.panStereo = Mathf.Clamp(pan, -1f, 1f);
            voice.pitch = pitch;
            voice.Play();
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            PlayCommandSounds();

            // In the underground view the city is heard through the ground (#1932).
            bool under = UndergroundView.Mode != UndergroundViewMode.Off && !TunnelPresenter.CameraInside;
            float muffle = CoveredByMenu ? 0.85f : under ? 0.7f : GameSpeed.Paused ? 0.5f : 0f;
            GameAudio.Muffle = AudioMath.Approach(GameAudio.Muffle, muffle, 6f, Time.unscaledDeltaTime);
        }

        void PlayCommandSounds()
        {
            IReadOnlyList<CommandQueue.Entry> history = CommandQueue.History;
            if (history.Count < m_CommandsSeen)
            {
                m_CommandsSeen = 0; // cleared: a new game
            }

            for (int i = System.Math.Max(m_CommandsSeen, CommandQueue.HistoryStart); i < history.Count; i++)
            {
                // A refused command is in the history too: it must not sound like a finished one (#1931).
                if (Catalog.CommandSounds.TryGetValue(history[i].Command.GetType().Name, out string id)
                    && RefusalSoundRules.CommandSounds(history[i].Command))
                {
                    // Brushes send a command every few frames: one sound per stroke is enough.
                    Play(id, minGap: CommandGap);
                }
            }

            m_CommandsSeen = history.Count;
        }

        void OnApplicationFocus(bool focused)
        {
            AudioListener.pause = !focused && GameAudio.MuteInBackground;
        }

        void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            s_Loaded = null;
            Catalog = AudioCatalog.Empty;
            CatalogChanged = null;
            CoveredByMenu = false;
            Errors.Clear();
        }
    }

    /// <summary>Plays sounds by name from anywhere; quiet when there is no audio system (tests, batch tools).</summary>
    public static class GameSounds
    {
        /// <summary>See <see cref="AudioSystem.Play"/>.</summary>
        public static bool Play(string id, float volume = 1f, float pan = 0f, float pitch = 1f) =>
            AudioSystem.Instance != null && AudioSystem.Instance.Play(id, volume, pan, pitch);

        /// <summary>Whether the loaded packages define a sound with this id.</summary>
        public static bool Exists(string id) => AudioSystem.Catalog.TryGet(id, out _);
    }
}
