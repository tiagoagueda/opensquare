using System.Collections;
using System.Globalization;
using System.IO;
using OpenSquare.Core.Cameras;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Debugging;
using UnityEngine;

namespace OpenSquare.Presentation.Cameras
{
    /// <summary>
    /// <c>-oscinematic file</c> (issues #851, #850): once a city is open, loads a camera path written
    /// as text (<see cref="CinematicScript"/>) into the cinematic camera and plays it, so a trailer
    /// shot is made again by the same command and recorded with any screen recorder. Other switches:
    /// <c>-oscinematicat</c> (keys in map coordinates, not from the start point), <c>-oscinematicdelay seconds</c> waits first (default 3, for the city to settle),
    /// <c>-oscinematicquit</c> quits when the path ends (a looping path never ends). A file that
    /// cannot be read, or has a bad line, is logged with its reasons and nothing plays.
    /// See docs/CAMERA.md, "Camera paths from a file".
    /// </summary>
    public sealed class CinematicScriptRunner : MonoBehaviour
    {
        const string LogPrefix = "OpenSquare: cinematic script: ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string file = DevCommandLine.Value("-oscinematic");
            if (file == null)
            {
                return;
            }

            var host = new GameObject("CinematicScriptRunner");
            DontDestroyOnLoad(host);
            CinematicScriptRunner runner = host.AddComponent<CinematicScriptRunner>();
            runner.StartCoroutine(runner.Run(file));
        }

        IEnumerator Run(string file)
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"{LogPrefix}cannot read {file}: {e.Message}");
                yield break;
            }

            CinematicScript script = CinematicScript.Parse(text);
            if (script.Errors.Count > 0)
            {
                foreach (string error in script.Errors)
                {
                    Debug.LogWarning($"{LogPrefix}{file}: {error}");
                }

                yield break;
            }

            // The camera exists once a city is open; its Start clears a new city's path, so wait a couple of frames.
            while (CinematicCamera.Instance == null || MapSession.Current == null)
            {
                yield return null;
            }

            yield return null;
            yield return null;
            float delay = float.TryParse(DevCommandLine.Value("-oscinematicdelay"), NumberStyles.Float, CultureInfo.InvariantCulture, out float d) ? d : 3f;
            yield return new WaitForSecondsRealtime(delay);

            // Relative to the start point, as -oscamera is, so the same file works on any map; -oscinematicat gives map coordinates.
            Unity.Mathematics.float3 origin = DevCommandLine.Has("-oscinematicat") ? default : MapBootstrap.StartPoint;
            script.FillPath(CinematicCamera.Path, MapSession.GroundHeight, origin.x, origin.z);
            CinematicPath path = CinematicCamera.Path;
            CinematicCamera.CityRuns = script.CityRuns;
            if (!CinematicCamera.Play())
            {
                Debug.LogWarning($"{LogPrefix}the path could not play");
                yield break;
            }

            Debug.Log($"{LogPrefix}playing {file}: {path.Count} keys, {script.Duration.ToString("0.#", CultureInfo.InvariantCulture)} s{(script.Loop ? ", looping" : string.Empty)}");
            if (!DevCommandLine.Has("-oscinematicquit") || script.Loop)
            {
                yield break;
            }

            while (CinematicCamera.IsPlaying)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }
    }
}
