using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Pictures with no window (issue #908). A player started with <c>-batchmode</c> (and
    /// not <c>-nographics</c>) for a scripted run (<c>-osuiscript</c>) or a menu picture
    /// (<c>-osuishot</c>) has a graphics device but nothing on screen: CI runners in
    /// session 0, with nobody signed in, run it so. Then the HUD draws into a texture
    /// of the picture's size (<c>-osshotwidth</c> and <c>-osshotheight</c>, else <c>-screen-width</c>
    /// and <c>-screen-height</c>, 1920 x 1080 by default), and each picture is the city camera rendered into another, with the
    /// HUD laid over it (<see cref="OffscreenPicture"/>), saved as a PNG.
    ///
    /// <c>-osgraphicsprobe file</c> writes which graphics device the player got ("ok ..."
    /// or "none ...") to the file and quits at once (exit 3 when there is none): the
    /// screenshot script asks it first, and skips the pictures when no device starts.
    /// Every stage is logged to the player log with the prefix "OpenSquare: offscreen".
    /// </summary>
    /// <remarks>
    /// The city is drawn from <see cref="LateUpdate"/>, after every presenter's. The terrain, trees, buildings, props
    /// and vehicles are queued each frame with <c>Graphics.RenderMesh</c> and its kin, and a player drops what is
    /// queued at the end of that frame: a camera rendered from a coroutine, before this frame's LateUpdate, sees
    /// only the sky and the roads, which are game objects (#1703).
    /// </remarks>
    [DefaultExecutionOrder(32000)]
    public sealed class OffscreenShots : MonoBehaviour
    {
        const string LogPrefix = "OpenSquare: offscreen: ";
        static OffscreenShots s_Instance;

        RenderTexture m_Hud;
        int m_Width;
        int m_Height;
        bool m_RepaintTried;
        string m_File;   // the picture this frame's LateUpdate is to take; null for none
        string m_Detail;
        string m_Error;

        /// <summary>Whether pictures are taken offscreen: a batch-mode run with a graphics device.</summary>
        public static bool Active => s_Instance != null && s_Instance.m_Hud != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string probe = DevCommandLine.Value("-osgraphicsprobe");
            bool wanted = Application.isBatchMode && (DevCommandLine.Has("-osuiscript") || DevCommandLine.Has("-osuishot") || DevCommandLine.Has("-osnetaudit"));
            if (probe == null && !wanted)
            {
                return;
            }

            bool none = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
            string device = none
                ? "no graphics device (Null), so nothing can be drawn"
                : string.Format(CultureInfo.InvariantCulture, "graphics {0}, {1}, {2} MB, shader model {3:0.0}; batch mode {4}; screen {5}x{6}",
                    SystemInfo.graphicsDeviceType, SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize,
                    SystemInfo.graphicsShaderLevel / 10f, Application.isBatchMode, Screen.width, Screen.height);
            if (probe != null)
            {
                Debug.Log(LogPrefix + "probe: " + device);
                try
                {
                    File.WriteAllText(probe, (none ? "none " : "ok ") + device + Environment.NewLine);
                }
                catch (Exception e)
                {
                    Debug.LogWarning(LogPrefix + $"probe cannot write {probe}: {e.Message}");
                }

                Application.Quit(none ? 3 : 0);
                return;
            }

            if (none)
            {
                Debug.LogWarning(LogPrefix + device + ": no pictures will be taken.");
                return;
            }

            int width = Size("-osshotwidth", Size("-screen-width", 1920)), height = Size("-osshotheight", Size("-screen-height", 1080));
            var go = new GameObject("OffscreenShots");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<OffscreenShots>();
            s_Instance.m_Width = width;
            s_Instance.m_Height = height;
            try
            {
                // Depth and stencil: the HUD masks rounded and scrolled boxes with the stencil.
                s_Instance.m_Hud = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "OpenSquare HUD (offscreen)",
                };
                s_Instance.m_Hud.Create();
            }
            catch (Exception e)
            {
                Debug.LogWarning(LogPrefix + $"no texture for the HUD ({e.Message}): no pictures will be taken.");
                s_Instance.m_Hud = null;
                return;
            }

            // No Screen.SetResolution: with no desktop (a runner in session 0) a change of screen
            // size fails and the player hangs (main run 355, #908). The pictures keep their own size.
            Debug.Log(LogPrefix + device + $"; pictures {width}x{height}");
        }

        static int Size(string flag, int fallback) =>
            int.TryParse(DevCommandLine.Value(flag), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 64 && v <= 8192 ? v : fallback;

        void LateUpdate()
        {
            Attach();
            if (m_File == null) return;
            string file = m_File;
            m_File = null;
            m_Error = null;
            try
            {
                m_Detail = Write(file);
            }
            catch (Exception e)
            {
                m_Error = e.GetType().Name + ": " + e.Message;
            }
        }

        void OnDestroy()
        {
            if (m_Hud != null)
            {
                m_Hud.Release();
                Destroy(m_Hud);
            }
        }

        /// <summary>Points the shared panel at the HUD's texture; true when it was not yet (it draws from the next frame).</summary>
        bool Attach()
        {
            PanelSettings panel = Ui.Panel;
            if (panel == null || m_Hud == null || panel.targetTexture == m_Hud)
            {
                return false;
            }

            panel.targetTexture = m_Hud;
            panel.clearColor = true;
            panel.colorClearValue = Color.clear;
            Debug.Log(LogPrefix + $"the HUD draws into a {m_Width}x{m_Height} texture.");
            return true;
        }

        /// <summary>
        /// Saves a picture of the city and the HUD to <paramref name="file"/>, then calls
        /// <paramref name="done"/> with true and a description, or false and why not.
        /// </summary>
        public static IEnumerator TakePicture(string file, Action<bool, string> done)
        {
            if (!Active)
            {
                Debug.LogWarning(LogPrefix + $"no picture {file}: no graphics device.");
                done(false, "no graphics device: no picture");
                yield break;
            }

            OffscreenShots shots = s_Instance;
            if (shots.Attach())
            {
                for (int f = 0; f < 3; f++) yield return null;
            }

            // The view is culled for the picture's shape, not the hidden screen's, from the next frame on.
            Camera eye = Eye();
            if (eye != null) eye.aspect = shots.m_Width / (float)shots.m_Height;

            // The frame's layout and the HUD's drawing are done by the next frame, and its LateUpdate takes the picture.
            yield return null;
            shots.m_Error = "the frame ended with no picture taken";
            shots.m_File = file;
            yield return null;
            shots.m_File = null;
            if (eye != null) eye.ResetAspect();
            string detail = shots.m_Detail, error = shots.m_Error;

            if (error == null)
            {
                Debug.Log(LogPrefix + "picture " + detail);
                done(true, detail);
            }
            else
            {
                Debug.LogWarning(LogPrefix + $"no picture {file}: {error}");
                done(false, error);
            }
        }

        string Write(string file)
        {
            int width = m_Width, height = m_Height;
            Color32[] hud = Read(m_Hud, width, height);
            float cover = OffscreenPicture.Cover(hud);
            if (cover <= 0f && !m_RepaintTried)
            {
                // The player loop may not draw a panel's texture in batch mode: ask UI Toolkit once, by its internal call.
                m_RepaintTried = true;
                Debug.Log(LogPrefix + "the HUD's texture is empty; " + RepaintPanels());
                hud = Read(m_Hud, width, height);
                cover = OffscreenPicture.Cover(hud);
            }

            Color32[] city = City(width, height, out string view);
            Color32[] picture = OffscreenPicture.Over(hud, city, QualitySettings.activeColorSpace == ColorSpace.Linear);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            byte[] png;
            try
            {
                texture.SetPixels32(picture);
                texture.Apply(false);
                png = texture.EncodeToPNG();
            }
            finally
            {
                Destroy(texture);
            }

            string folder = Path.GetDirectoryName(Path.GetFullPath(file));
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            File.WriteAllBytes(file, png);
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1}x{2}, {3}, the HUD covers {4:0}%)", file, width, height, view, cover * 100f);
        }

        /// <summary>The city camera, or the menus' one; null when there is none.</summary>
        static Camera Eye()
        {
            var controller = FindAnyObjectByType<RtsCameraController>();
            return controller != null && controller.Camera != null ? controller.Camera : Camera.main;
        }

        /// <summary>What the city camera sees, at the picture's size; black when there is no camera (the menus).</summary>
        static Color32[] City(int width, int height, out string view)
        {
            Camera eye = Eye();
            RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                if (eye != null)
                {
                    RenderTexture previousTarget = eye.targetTexture;
                    try
                    {
                        eye.targetTexture = target;
                        eye.Render();
                    }
                    finally
                    {
                        eye.targetTexture = previousTarget;
                    }

                    view = "camera " + eye.name;
                }
                else
                {
                    RenderTexture.active = target;
                    GL.Clear(true, true, Color.clear); // black once the HUD is laid over it: the picture is opaque
                    view = "no camera";
                }

                return Read(target, width, height);
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        static Color32[] Read(RenderTexture source, int width, int height)
        {
            RenderTexture previous = RenderTexture.active;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = source;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                return texture.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                Destroy(texture);
            }
        }

        /// <summary>Asks UI Toolkit to draw the panels that have a target texture now; says what it did.</summary>
        static string RepaintPanels()
        {
            try
            {
                Type utility = typeof(PanelSettings).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility");
                MethodInfo repaint = utility?.GetMethod("RepaintOffscreenPanels", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                if (repaint == null)
                {
                    return "UI Toolkit has no RepaintOffscreenPanels here, so the picture may have no HUD.";
                }

                repaint.Invoke(null, null);
                return "asked UI Toolkit to draw it (RepaintOffscreenPanels).";
            }
            catch (Exception e)
            {
                return "asking UI Toolkit to draw it failed: " + (e.InnerException ?? e).Message;
            }
        }
    }
}
