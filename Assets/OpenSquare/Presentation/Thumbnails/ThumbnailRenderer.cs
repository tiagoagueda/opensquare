using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>One mesh piece to put in a picture: a submesh with its material, placed in the picture's space (metres, +Y up, the front facing +Z).</summary>
    public readonly struct ThumbnailPart
    {
        public readonly Mesh Mesh;
        public readonly int SubMesh;
        public readonly Material Material;
        public readonly Matrix4x4 Matrix;

        public ThumbnailPart(Mesh mesh, int subMesh, Material material, Matrix4x4 matrix)
        {
            Mesh = mesh;
            SubMesh = subMesh;
            Material = material;
            Matrix = matrix;
        }
    }

    /// <summary>
    /// Renders meshes off-screen into a small square picture (issue #466),
    /// always the same way: a three-quarter view of the front from the right
    /// (as the asset editor's package thumbnail), framed to fit, one sun from
    /// the front left, a fixed daylight ambient, no fog, sky or post effects,
    /// and a transparent background. The city's own lights, ambient and fog
    /// are put aside for the moment of the render and given back, so time of
    /// day and weather never show in a picture. Change the look and
    /// <see cref="OpenSquare.Core.Assets.PictureCacheNames.Version"/> must go
    /// up, so cached pictures are made again.
    /// </summary>
    public sealed class ThumbnailRenderer
    {
        /// <summary>The layer pictures are drawn on; nothing else in the game uses it.</summary>
        public const int Layer = 31;

        /// <summary>Camera heading and tilt, degrees: the asset editor's thumbnail view (glTF models face +Z).</summary>
        public const float Yaw = 215f, Pitch = 24f;

        /// <summary>A narrow lens, so tall buildings are not distorted.</summary>
        public const float FieldOfView = 20f;

        /// <summary>Room around the model, as a share of the picture.</summary>
        public const float Margin = 1.08f;

        const int Samples = 4;

        static readonly Quaternion SunRotation = Quaternion.Euler(45f, 160f, 0f);
        static readonly Color SunColour = new Color(1f, 0.96f, 0.9f);
        const float SunIntensity = 1.3f;
        static readonly Color AmbientSky = new Color(0.62f, 0.68f, 0.78f);
        static readonly Color AmbientEquator = new Color(0.55f, 0.56f, 0.56f);
        static readonly Color AmbientGround = new Color(0.32f, 0.3f, 0.27f);

        GameObject m_Root;
        Camera m_Camera;
        Light m_Sun;
        readonly List<Light> m_PutAside = new List<Light>();

        /// <summary>Whether pictures can be rendered: false without a GPU (a dedicated server, -nographics).</summary>
        public static bool Available => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>The box around the parts, in the picture's space; size zero when there is nothing to draw.</summary>
        public static Bounds BoundsOf(IReadOnlyList<ThumbnailPart> parts)
        {
            bool any = false;
            var b = new Bounds();
            for (int i = 0; i < parts.Count; i++)
            {
                ThumbnailPart p = parts[i];
                if (p.Mesh == null) continue;
                Bounds local = p.Mesh.bounds;
                Vector3 min = local.min, max = local.max;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = new Vector3((c & 1) == 0 ? min.x : max.x, (c & 2) == 0 ? min.y : max.y, (c & 4) == 0 ? min.z : max.z);
                    Vector3 w = p.Matrix.MultiplyPoint3x4(corner);
                    if (!any)
                    {
                        b = new Bounds(w, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        b.Encapsulate(w);
                    }
                }
            }

            return b;
        }

        /// <summary>
        /// Renders the parts into a new <paramref name="size"/>-pixel square
        /// picture with a transparent background, readable and not mipmapped.
        /// Null when there is nothing to draw or no GPU. The caller owns the
        /// texture (Object.Destroy it when done).
        /// </summary>
        public Texture2D Render(IReadOnlyList<ThumbnailPart> parts, int size)
        {
            if (!Available || parts == null || parts.Count == 0 || size <= 0) return null;
            Bounds bounds = BoundsOf(parts);
            if (bounds.size == Vector3.zero) return null;

            EnsureObjects();
            Frame(bounds);

            RenderTexture msaa = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, Samples);
            RenderTexture resolved = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
            RenderTexture previousActive = RenderTexture.active;
            var lighting = new SavedLighting();
            Texture2D picture = null;
            try
            {
                lighting.Save();
                PutLightsAside();
                m_Sun.enabled = true;
                RenderSettings.sun = m_Sun;
                RenderSettings.fog = false;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = AmbientSky;
                RenderSettings.ambientEquatorColor = AmbientEquator;
                RenderSettings.ambientGroundColor = AmbientGround;
                var probe = new SphericalHarmonicsL2();
                probe.AddAmbientLight(AmbientEquator);
                probe.AddDirectionalLight(Vector3.up, (AmbientSky - AmbientEquator) * 1.2f, 1f);
                probe.AddDirectionalLight(Vector3.down, (AmbientGround - AmbientEquator) * 1.2f, 1f);
                RenderSettings.ambientProbe = probe;

                // Drawn for this camera only, on a layer only it sees: the city's draws and objects stay out.
                for (int i = 0; i < parts.Count; i++)
                {
                    ThumbnailPart p = parts[i];
                    if (p.Mesh == null || p.Material == null || p.SubMesh < 0 || p.SubMesh >= p.Mesh.subMeshCount) continue;
                    var rp = new RenderParams(p.Material)
                    {
                        camera = m_Camera,
                        layer = Layer,
                        shadowCastingMode = ShadowCastingMode.On,
                        receiveShadows = true,
                    };
                    Graphics.RenderMesh(rp, p.Mesh, p.SubMesh, p.Matrix);
                }

                m_Camera.targetTexture = msaa;
                m_Camera.Render();
                Graphics.Blit(msaa, resolved);
                RenderTexture.active = resolved;
                picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Thumbnail", wrapMode = TextureWrapMode.Clamp };
                picture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                picture.Apply(false, false);
                return picture;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"OpenSquare: a thumbnail could not be rendered ({e.Message})");
                if (picture != null) Object.Destroy(picture);
                return null;
            }
            finally
            {
                m_Camera.targetTexture = null;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(msaa);
                RenderTexture.ReleaseTemporary(resolved);
                m_Sun.enabled = false;
                BringLightsBack();
                lighting.Restore();
            }
        }

        /// <summary>Points the camera at the box, close enough that all of it fits.</summary>
        void Frame(Bounds b)
        {
            Quaternion rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            Quaternion inverse = Quaternion.Inverse(rotation);
            float tan = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            float distance = 0f;
            Vector3 min = b.min, max = b.max;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = new Vector3((c & 1) == 0 ? min.x : max.x, (c & 2) == 0 ? min.y : max.y, (c & 4) == 0 ? min.z : max.z);
                Vector3 v = inverse * (corner - b.center);
                // In the camera's frame (looking along +z from z = -distance) a corner is distance + z deep: |x| and |y| over that stay within the lens.
                distance = Mathf.Max(distance, Mathf.Abs(v.x) * Margin / tan - v.z, Mathf.Abs(v.y) * Margin / tan - v.z);
            }

            float radius = b.extents.magnitude;
            distance = Mathf.Max(distance, 0.5f);
            m_Camera.transform.SetPositionAndRotation(b.center - rotation * Vector3.forward * distance, rotation);
            m_Camera.nearClipPlane = Mathf.Max(0.05f, (distance - radius) * 0.5f);
            m_Camera.farClipPlane = distance + radius * 2f + 1f;
        }

        void EnsureObjects()
        {
            if (m_Root != null) return;
            m_Root = new GameObject("Thumbnail renderer") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(m_Root);

            var cameraObject = new GameObject("Thumbnail camera") { hideFlags = HideFlags.HideAndDontSave };
            cameraObject.transform.SetParent(m_Root.transform, false);
            m_Camera = cameraObject.AddComponent<Camera>();
            m_Camera.enabled = false;
            m_Camera.cullingMask = 1 << Layer;
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            m_Camera.fieldOfView = FieldOfView;
            m_Camera.aspect = 1f;
            m_Camera.allowHDR = false;
            m_Camera.allowMSAA = true;
            m_Camera.useOcclusionCulling = false;
            UniversalAdditionalCameraData data = m_Camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = true;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;

            var sunObject = new GameObject("Thumbnail sun") { hideFlags = HideFlags.HideAndDontSave };
            sunObject.transform.SetParent(m_Root.transform, false);
            sunObject.transform.rotation = SunRotation;
            m_Sun = sunObject.AddComponent<Light>();
            m_Sun.type = LightType.Directional;
            m_Sun.color = SunColour;
            m_Sun.intensity = SunIntensity;
            m_Sun.shadows = LightShadows.Soft;
            m_Sun.shadowStrength = 0.6f;
            m_Sun.enabled = false;
        }

        /// <summary>The city's lights go dark for the moment of the render.</summary>
        void PutLightsAside()
        {
            m_PutAside.Clear();
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light == m_Sun || !light.enabled) continue;
                light.enabled = false;
                m_PutAside.Add(light);
            }
        }

        void BringLightsBack()
        {
            foreach (Light light in m_PutAside)
            {
                if (light != null) light.enabled = true;
            }

            m_PutAside.Clear();
        }

        /// <summary>Throws the camera and light away (the game is closing, or tests).</summary>
        public void Dispose()
        {
            if (m_Root != null) Object.Destroy(m_Root);
            m_Root = null;
            m_Camera = null;
            m_Sun = null;
        }

        /// <summary>The scene's lighting settings that a render changes, to give back.</summary>
        struct SavedLighting
        {
            Light m_SceneSun;
            bool m_Fog;
            AmbientMode m_Mode;
            Color m_Sky, m_Equator, m_Ground;
            SphericalHarmonicsL2 m_Probe;

            public void Save()
            {
                m_SceneSun = RenderSettings.sun;
                m_Fog = RenderSettings.fog;
                m_Mode = RenderSettings.ambientMode;
                m_Sky = RenderSettings.ambientSkyColor;
                m_Equator = RenderSettings.ambientEquatorColor;
                m_Ground = RenderSettings.ambientGroundColor;
                m_Probe = RenderSettings.ambientProbe;
            }

            public void Restore()
            {
                RenderSettings.sun = m_SceneSun;
                RenderSettings.fog = m_Fog;
                RenderSettings.ambientMode = m_Mode;
                RenderSettings.ambientSkyColor = m_Sky;
                RenderSettings.ambientEquatorColor = m_Equator;
                RenderSettings.ambientGroundColor = m_Ground;
                RenderSettings.ambientProbe = m_Probe;
            }
        }
    }
}
