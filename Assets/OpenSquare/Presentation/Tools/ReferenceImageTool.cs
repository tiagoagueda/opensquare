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
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The reference pictures under the city (issue #700, <see cref="ReferenceImages"/>): draws
    /// the visible ones draped over the ground, and, armed, drags the unlocked ones about with the
    /// left button and takes the two points that set one to real size. Nothing else is touched:
    /// the pictures are this computer's own, so there are no commands. Other tools take the
    /// clicks while they are in hand; the pictures stay drawn.
    /// </summary>
    public sealed class ReferenceImageTool : MonoBehaviour
    {
        /// <summary>Where the player's pictures are picked from.</summary>
        public static string Folder => Path.Combine(Application.persistentDataPath, "ReferenceImages");

        /// <summary>Metres above the ground (or the sea) the picture lies.</summary>
        const float Lift = 0.05f;

        /// <summary>The longest side of a mesh cell, metres, and the most cells a side.</summary>
        const float CellMetres = 4f;

        const int MaxCells = 128;

        /// <summary>Seconds between drapes again, for ground that has been reshaped.</summary>
        const float RedrapeSeconds = 2f;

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
            public Material Material;
            public Mesh Mesh;
            public (float, float, float, float) Placement;
            public float DrapedAt = float.MinValue;
        }

        readonly Dictionary<ReferenceImage, Drawn> m_Drawn = new Dictionary<ReferenceImage, Drawn>();
        readonly List<ReferenceImage> m_Gone = new List<ReferenceImage>();
        readonly UtilityMeshBuilder m_Marks = new UtilityMeshBuilder(1);
        Mesh m_MarkMesh;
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
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            if (mouse.leftButton.wasPressedThisFrame) Press(hit.xz);
            else if (m_Dragging)
            {
                ReferenceImage r = SelectedImage;
                if (r == null || r.Locked || math.all(hit.xz == m_DragFrom)) return;
                r.MoveTo(r.CentreX + hit.x - m_DragFrom.x, r.CentreZ + hit.z - m_DragFrom.y);
                m_DragFrom = hit.xz;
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
                var placement = (r.CentreX, r.CentreZ, r.Width, r.Rotation);
                if (!d.Placement.Equals(placement) || Time.unscaledTime - d.DrapedAt > RedrapeSeconds)
                {
                    Drape(r, d.Mesh);
                    d.Placement = placement;
                    d.DrapedAt = Time.unscaledTime;
                }

                d.Material.SetFloat("_Opacity", r.Opacity);
                d.Material.renderQueue = (int)RenderQueue.Transparent - 20 + order; // a later picture lies over an earlier one
                var rp = new RenderParams(d.Material) { shadowCastingMode = ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, d.Mesh, 0, Matrix4x4.identity);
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
                d.Material = new Material(m_Shader) { name = "Reference picture" };
                d.Material.SetTexture("_BaseMap", texture);
                d.Mesh = new Mesh { name = "Reference picture" };
                d.Mesh.MarkDynamic();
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
            if (d.Material != null) Destroy(d.Material);
            if (d.Mesh != null) Destroy(d.Mesh);
        }

        static float Ground(float x, float z) => math.max(MapSession.GroundHeight(x, z), MapSession.Current.Definition.SeaLevel);

        static void Drape(ReferenceImage r, Mesh mesh)
        {
            int nx = math.clamp((int)math.ceil(r.Width / CellMetres), 1, MaxCells);
            int nz = math.clamp((int)math.ceil(r.Height / CellMetres), 1, MaxCells);
            var vertices = new Vector3[(nx + 1) * (nz + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[nx * nz * 6];
            for (int j = 0; j <= nz; j++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    float u = (float)i / nx, v = (float)j / nz;
                    r.ToWorld(u, v, out float x, out float z);
                    int k = j * (nx + 1) + i;
                    vertices[k] = new Vector3(x, Ground(x, z) + Lift, z);
                    uv[k] = new Vector2(u, v);
                }
            }

            int t = 0;
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int a = j * (nx + 1) + i, b = a + nx + 1;
                    triangles[t++] = a;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b + 1;
                }
            }

            mesh.Clear();
            mesh.indexFormat = vertices.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        /// <summary>The selected picture's edge while the tool is in hand, and the points being matched.</summary>
        void DrawMarks()
        {
            ReferenceImage r = SelectedImage;
            if (!Armed || r == null || !r.Visible) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            float away = math.distance((float3)camera.transform.position, new float3(r.CentreX, Ground(r.CentreX, r.CentreZ), r.CentreZ));
            float half = math.clamp(away * 0.0015f, 0.3f, 8f);
            m_Marks.Clear();
            Edge(r, 0f, 0f, 1f, 0f, half);
            Edge(r, 1f, 0f, 1f, 1f, half);
            Edge(r, 1f, 1f, 0f, 1f, half);
            Edge(r, 0f, 1f, 0f, 0f, half);
            if (MatchStep >= 2) m_Marks.AddDisc(0, new float3(m_MatchA.x, 0f, m_MatchA.y), half * 4f, 0.4f);
            if (MatchStep >= 3) m_Marks.AddDisc(0, new float3(m_MatchB.x, 0f, m_MatchB.y), half * 4f, 0.4f);
            m_Marks.ToMesh(m_MarkMesh);
            var rp = new RenderParams(m_MarkMaterial) { shadowCastingMode = ShadowCastingMode.Off };
            Graphics.RenderMesh(rp, m_MarkMesh, 0, Matrix4x4.identity);
        }

        void Edge(ReferenceImage r, float u0, float v0, float u1, float v1, float half)
        {
            const int pieces = 32;
            r.ToWorld(u0, v0, out float px, out float pz);
            for (int i = 1; i <= pieces; i++)
            {
                float t = (float)i / pieces;
                r.ToWorld(math.lerp(u0, u1, t), math.lerp(v0, v1, t), out float x, out float z);
                m_Marks.AddRibbon(0, new float3(px, Ground(px, pz), pz), new float3(x, Ground(x, z), z), half, 0.3f);
                px = x;
                pz = z;
            }
        }
    }
}
