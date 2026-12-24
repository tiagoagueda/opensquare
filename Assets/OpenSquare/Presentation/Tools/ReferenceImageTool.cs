using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Planning;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The reference pictures under the city (issue #700, <see cref="ReferenceImages"/>): has
    /// the terrain draw the visible ones on the ground and its water, and, armed, drags the unlocked ones about with the
    /// left button and takes the two points that set one to real size. Nothing else is touched:
    /// the pictures are this computer's own, so there are no commands. Other tools take the
    /// clicks while they are in hand; the pictures stay drawn.
    /// </summary>
    public sealed class ReferenceImageTool : MonoBehaviour
    {
        /// <summary>Where the player's pictures are picked from.</summary>
        public static string Folder => Path.Combine(Application.persistentDataPath, "ReferenceImages");

        static readonly int CentreId = Shader.PropertyToID("_Centre"), SidesId = Shader.PropertyToID("_Sides"), OpacityId = Shader.PropertyToID("_Opacity");

        public bool Armed { get; private set; }

        /// <summary>Raised when what the interface shows may have changed.</summary>
        public event Action Changed;

        /// <summary>The picture the panel edits, or -1.</summary>
        public int Selected
        {
            get
            {
                int count = ReferenceImages.Current.Images.Count;
                return count == 0 ? -1 : Mathf.Clamp(m_Selected, 0, count - 1);
            }
        }

        public ReferenceImage SelectedImage => Selected >= 0 ? ReferenceImages.Current.Images[Selected] : null;

        /// <summary>0 not matching; 1 the first point is next; 2 the second; 3 the real distance.</summary>
        public int MatchStep { get; private set; }

        /// <summary>Why the last action did nothing (English, translatable), or null.</summary>
        public string Refusal { get; private set; }

        int m_Selected;
        float2 m_MatchA, m_MatchB;
        bool m_Dragging;
        float2 m_DragFrom;

        sealed class Drawn
        {
            public Texture2D Texture;
            public Material Ground, Water;
        }

        readonly Dictionary<ReferenceImage, Drawn> m_Drawn = new Dictionary<ReferenceImage, Drawn>();
        readonly List<ReferenceImage> m_Gone = new List<ReferenceImage>();
        readonly UtilityMeshBuilder m_Marks = new UtilityMeshBuilder(1);
        Mesh m_MarkMesh;
        (ReferenceImage, float, float, float, float, float, int) m_Marked;
        float m_MarkedAt = float.MinValue;

        /// <summary>Seconds after which unchanged marks are built again, for ground reshaped and the tide.</summary>
        const float MarkSeconds = 2f;

        Material m_MarkMaterial;
        Shader m_Shader;

        void Awake()
        {
            m_Shader = Resources.Load<Shader>("Shaders/ReferenceImage");
            m_MarkMesh = new Mesh { name = "Reference picture marks" };
            m_MarkMesh.MarkDynamic();
            m_MarkMaterial = ViewColours.Unlit(ViewTone.Mark);
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            ToolCoordinator.Activated -= OnToolActivated;
            TerrainRenderer.GroundPictures.Clear();
            Arm(false);
        }

        void OnDestroy()
        {
            foreach (Drawn d in m_Drawn.Values) Release(d);
            m_Drawn.Clear();
            Destroy(m_MarkMesh);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this) Arm(false);
        }

        public void Arm(bool on)
        {
            if (Armed == on) return;
            Armed = on;
            m_Dragging = false;
            MatchStep = 0;
            Refusal = null;
            if (on) ToolCoordinator.Activate(this);
            Changed?.Invoke();
        }

        bool StepBack()
        {
            if (!Armed) return false;
            if (MatchStep > 0)
            {
                MatchStep = 0;
                Changed?.Invoke();
            }
            else Arm(false);

            return true;
        }

        /// <summary>One line telling the player what to do, translated; null when the tool is off.</summary>
        public string Hint() => !Armed ? null
            : MatchStep == 1 ? Translations.T("Click a point on the picture whose real place you know.")
            : MatchStep == 2 ? Translations.T("Click a second point on the picture.")
            : MatchStep == 3 ? Translations.T("Type how far apart the two points really are.")
            : Translations.T("Drag a picture to move it. Esc stops.");

        /// <summary>The picture of a reference picture, for its thumbnail; null when it cannot be decoded.</summary>
        public Texture2D TextureOf(ReferenceImage image) => m_Shader != null ? Of(image).Texture : null;

        // ------------------------------------------------------------ actions (panel and console)

        /// <summary>The PNG and JPEG files in <see cref="Folder"/>, by name.</summary>
        public static List<string> Files()
        {
            var files = new List<string>();
            try
            {
                Directory.CreateDirectory(Folder);
                foreach (string file in Directory.GetFiles(Folder))
                {
                    if (IsPicture(file)) files.Add(Path.GetFileName(file));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("OpenSquare: " + e.Message);
            }

            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        static bool IsPicture(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) || extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Lays a picture in the middle of the view: a file's name in <see cref="Folder"/>, or a whole
        /// path (as pasted). Returns why not (English, translatable), or null.
        /// </summary>
        public string AddFile(string path, float width = 0f)
        {
            string problem = Load(path, out string name, out byte[] data);
            if (problem == null)
            {
                var camera = FindAnyObjectByType<RtsCameraController>();
                float3 at = camera != null ? camera.Focus : float3.zero;
                if (!(width > 0f))
                {
                    Camera view = Camera.main;
                    float away = view != null ? math.distance((float3)view.transform.position, at) : 600f;
                    width = math.clamp(away * 0.8f, 100f, 2000f);
                }

                problem = ReferenceImages.Current.Add(name, data, at.x, at.z, width, out ReferenceImage added);
                if (added != null)
                {
                    m_Selected = ReferenceImages.Current.Images.Count - 1;
                    MatchStep = 0;
                    ReferenceImages.Changed();
                }
            }

            Refusal = problem;
            Changed?.Invoke();
            return problem;
        }

        static string Load(string path, out string name, out byte[] data)
        {
            name = null;
            data = null;
            path = (path ?? string.Empty).Trim().Trim('"');
            if (path.Length == 0) return Translations.Mark("There is no file path to read.");
            try
            {
                if (!Path.IsPathRooted(path)) path = Path.Combine(Folder, path);
                var file = new FileInfo(path);
                if (!IsPicture(path) || !file.Exists) return Translations.Mark("There is no PNG or JPEG picture at that path.");
                if (file.Length > ReferenceImageSet.MaxBytes) return Translations.Mark("The picture file is larger than 16 MB.");
                name = file.Name;
                data = File.ReadAllBytes(path);
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return Translations.Mark("The picture file could not be read.");
            }
        }

        public void Select(int index)
        {
            if (index < 0 || index >= ReferenceImages.Current.Images.Count) return;
            m_Selected = index;
            MatchStep = 0;
            Refusal = null;
            Changed?.Invoke();
        }

        /// <summary>Applies an edit to the selected picture.</summary>
        public void Edit(Action<ReferenceImage> edit)
        {
            ReferenceImage r = SelectedImage;
            if (r == null) return;
            edit(r);
            ReferenceImages.Changed();
            Changed?.Invoke();
        }

        public void RemoveSelected()
        {
            if (!ReferenceImages.Current.Remove(Selected)) return;
            MatchStep = 0;
            ReferenceImages.Changed();
            Changed?.Invoke();
        }

        /// <summary>Hides every picture when any shows, else shows them all.</summary>
        public void ToggleAll()
        {
            bool any = false;
            foreach (ReferenceImage r in ReferenceImages.Current.Images) any |= r.Visible;
            foreach (ReferenceImage r in ReferenceImages.Current.Images) r.Visible = !any;
            ReferenceImages.Changed();
            Changed?.Invoke();
        }

        public void StartMatch()
        {
            if (SelectedImage == null) return;
            if (!Armed) Arm(true);
            MatchStep = MatchStep > 0 ? 0 : 1;
            Refusal = null;
            Changed?.Invoke();
        }

        /// <summary>Sets the selected picture to real size: the two clicked points are <paramref name="metres"/> apart.</summary>
        public void ApplyMatch(float metres)
        {
            if (MatchStep != 3 || SelectedImage == null) return;
            Refusal = SelectedImage.Match(m_MatchA.x, m_MatchA.y, m_MatchB.x, m_MatchB.y, metres);
            if (Refusal == null)
            {
                MatchStep = 0;
                ReferenceImages.Changed();
            }

            Changed?.Invoke();
        }

        // ------------------------------------------------------------ the pointer

        void Update()
        {
            if (!MapSession.HasMap) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && !ToolCoordinator.TextInputActive && KeyInput.Pressed(KeyIds.ReferenceShow, keyboard)) ToggleAll();
            if (!Armed) return;
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;
            if (mouse == null || camera == null) return;
            if (!mouse.leftButton.isPressed) m_Dragging = false;
            Vector2 pointer = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!Pick(ray, camera.farClipPlane, out float2 at)) return;
            if (mouse.leftButton.wasPressedThisFrame) Press(at);
            else if (m_Dragging)
            {
                ReferenceImage r = SelectedImage;
                if (r == null || r.Locked || math.all(at == m_DragFrom)) return;
                r.MoveTo(r.CentreX + at.x - m_DragFrom.x, r.CentreZ + at.y - m_DragFrom.y);
                m_DragFrom = at;
                ReferenceImages.Changed();
            }
        }

        void Press(float2 at)
        {
            if (MatchStep == 1)
            {
                m_MatchA = at;
                MatchStep = 2;
                Changed?.Invoke();
                return;
            }

            if (MatchStep == 2)
            {
                m_MatchB = at;
                MatchStep = 3;
                Changed?.Invoke();
                return;
            }

            if (MatchStep == 3) return;
            // The selected picture keeps the drag where pictures overlap.
            ReferenceImage selected = SelectedImage;
            int hit = selected != null && selected.Visible && !selected.Locked && selected.TryToImage(at.x, at.y, out _, out _)
                ? Selected
                : ReferenceImages.Current.At(at.x, at.y, locked: false);
            if (hit < 0) return;
            Select(hit);
            m_Dragging = true;
            m_DragFrom = at;
        }

        // ------------------------------------------------------------ drawing

        void LateUpdate()
        {
            // The terrain draws them, on its own ground and water (TerrainRenderer.GroundPictures).
            TerrainRenderer.GroundPictures.Clear();
            if (!MapSession.HasMap || m_Shader == null) return;
            ReferenceImageSet set = ReferenceImages.Current;
            Forget(set);
            int order = 0;
            foreach (ReferenceImage r in set.Images)
            {
                order++;
                if (!r.Visible) continue;
                Drawn d = Of(r);
                if (d.Texture == null) continue;
                float4 area = Place(r, d);
                d.Ground.SetFloat(OpacityId, r.Opacity);
                d.Water.SetFloat(OpacityId, r.Opacity);
                // A later picture lies over an earlier one; on water, over the water's own surface.
                d.Ground.renderQueue = (int)RenderQueue.Transparent - 50 + order;
                d.Water.renderQueue = (int)RenderQueue.Transparent + order;
                TerrainRenderer.GroundPictures.Add(new TerrainRenderer.GroundPicture { Ground = d.Ground, Water = d.Water, Bounds = area });
            }

            DrawMarks();
        }

        void Forget(ReferenceImageSet set)
        {
            m_Gone.Clear();
            foreach (ReferenceImage r in m_Drawn.Keys)
            {
                bool there = false;
                foreach (ReferenceImage s in set.Images) there |= ReferenceEquals(r, s);
                if (!there) m_Gone.Add(r);
            }

            foreach (ReferenceImage r in m_Gone)
            {
                Release(m_Drawn[r]);
                m_Drawn.Remove(r);
            }
        }

        Drawn Of(ReferenceImage r)
        {
            if (m_Drawn.TryGetValue(r, out Drawn d)) return d;
            d = new Drawn();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = r.Name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            if (ImageConversion.LoadImage(texture, r.Data, true))
            {
                d.Texture = texture;
                d.Ground = new Material(m_Shader) { name = "Reference picture" };
                d.Ground.SetTexture("_BaseMap", texture);
                d.Water = new Material(m_Shader) { name = "Reference picture on water" };
                d.Water.SetTexture("_BaseMap", texture);
                d.Water.SetFloat("_OnWater", 1f);
            }
            else
            {
                Destroy(texture);
                Debug.LogWarning($"OpenSquare: the reference picture {r.Name} could not be decoded");
            }

            m_Drawn[r] = d;
            return d;
        }

        static void Release(Drawn d)
        {
            if (d.Texture != null) Destroy(d.Texture);
            if (d.Ground != null) Destroy(d.Ground);
            if (d.Water != null) Destroy(d.Water);
        }

        /// <summary>Tells the shader where the picture lies, and returns the area it covers.</summary>
        static float4 Place(ReferenceImage r, Drawn d)
        {
            var area = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int k = 0; k < 4; k++)
            {
                r.ToWorld(k & 1, k >> 1, out float x, out float z);
                area.xy = math.min(area.xy, new float2(x, z));
                area.zw = math.max(area.zw, new float2(x, z));
            }

            r.Sides(out float acrossX, out float acrossZ, out float upX, out float upZ);
            var centre = new Vector4(r.CentreX, r.CentreZ, 0f, 0f);
            var sides = new Vector4(acrossX, acrossZ, upX, upZ);
            foreach (Material m in new[] { d.Ground, d.Water })
            {
                m.SetVector(CentreId, centre);
                m.SetVector(SidesId, sides);
            }

            return area;
        }

        /// <summary>The height of the water at a place, or NaN where it is dry or the water is hidden.</summary>
        static float WaterAt(float2 at)
        {
            TerrainMap map = MapSession.Current;
            if (!WaterView.Draws(WaterSurfaceKind.Grid)) return float.NaN;
            float surface = map.WaterSurfaceAt(at);
            if (map.Definition.IsTidal(surface)) surface = TideClock.SeaLevelNow(map.Definition);
            return surface > map.HeightAt(at) ? surface : float.NaN;
        }

        static float Surface(float x, float z)
        {
            float water = WaterAt(new float2(x, z));
            return float.IsNaN(water) ? MapSession.GroundHeight(x, z) : water;
        }

        /// <summary>Where a ray meets what the picture is seen on: the ground, or the water over it.</summary>
        static bool Pick(Ray ray, float farthest, out float2 at)
        {
            at = default;
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, farthest, out float3 hit)) return false;
            at = hit.xz;
            float water = WaterAt(at);
            if (!float.IsNaN(water) && ray.direction.y < -1e-4f && ray.origin.y > water)
            {
                float2 over = ((float3)(ray.origin + ray.direction * ((water - ray.origin.y) / ray.direction.y))).xz;
                if (!float.IsNaN(WaterAt(over))) at = over;
            }

            return true;
        }

        /// <summary>The selected picture's edge while the tool is in hand, and the points being matched.</summary>
        void DrawMarks()
        {
            ReferenceImage r = SelectedImage;
            if (!Armed || r == null || !r.Visible) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            float away = math.distance((float3)camera.transform.position, new float3(r.CentreX, Surface(r.CentreX, r.CentreZ), r.CentreZ));
            float half = math.clamp(away * 0.0015f, 0.3f, 8f);
            // In steps of a fifth, so the marks are built again when something changed, not every frame of a zoom.
            half = math.pow(1.2f, math.round(math.log(half) / math.log(1.2f)));
            var marked = (r, r.CentreX, r.CentreZ, r.Width, r.Rotation, half, MatchStep);
            if (!marked.Equals(m_Marked) || Time.unscaledTime - m_MarkedAt > MarkSeconds)
            {
                m_Marked = marked;
                m_MarkedAt = Time.unscaledTime;
                BuildMarks(r, half);
            }

            var rp = new RenderParams(m_MarkMaterial) { shadowCastingMode = ShadowCastingMode.Off };
            Graphics.RenderMesh(rp, m_MarkMesh, 0, Matrix4x4.identity);
        }

        void BuildMarks(ReferenceImage r, float half)
        {
            m_Marks.Clear();
            Edge(r, 0f, 0f, 1f, 0f, half);
            Edge(r, 1f, 0f, 1f, 1f, half);
            Edge(r, 1f, 1f, 0f, 1f, half);
            Edge(r, 0f, 1f, 0f, 0f, half);
            if (MatchStep >= 2) m_Marks.AddDisc(0, new float3(m_MatchA.x, 0f, m_MatchA.y), half * 4f, 0.4f);
            if (MatchStep >= 3) m_Marks.AddDisc(0, new float3(m_MatchB.x, 0f, m_MatchB.y), half * 4f, 0.4f);
            m_Marks.ToMesh(m_MarkMesh);
        }

        void Edge(ReferenceImage r, float u0, float v0, float u1, float v1, float half)
        {
            const int pieces = 32;
            r.ToWorld(u0, v0, out float px, out float pz);
            for (int i = 1; i <= pieces; i++)
            {
                float t = (float)i / pieces;
                r.ToWorld(math.lerp(u0, u1, t), math.lerp(v0, v1, t), out float x, out float z);
                float from = WaterAt(new float2(px, pz)), to = WaterAt(new float2(x, z));
                if (float.IsNaN(from) || float.IsNaN(to)) m_Marks.AddRibbon(0, new float3(px, 0f, pz), new float3(x, 0f, z), half, 0.3f);
                else m_Marks.AddSpan(0, new float3(px, from + 0.3f, pz), new float3(x, to + 0.3f, z), half, crossed: false);
                px = x;
                pz = z;
            }
        }
    }
}
