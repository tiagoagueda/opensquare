using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Draws what the wind map mode (<see cref="WindOverlay"/>) puts over its colours while it is shown: arrows for the
    /// direction the wind blows (longer where it is stronger), the wake behind each turbine, a ring round each turbine
    /// showing how close another cannot stand, a ring on turbines not yet cabled to a substation, and the wake of the
    /// turbine in hand where the cursor is.
    /// </summary>
    public sealed class WindView : MonoBehaviour
    {
        internal const int ArrowBucket = 0, WakeBucket = 1, TooCloseBucket = 2, UncabledBucket = 3, PreviewBucket = 4;

        // The buckets' colours, also the legend's: arrows, wake, too close, not yet cabled, the preview. From the palette in force (#487).
        static Color[] s_Colours;
        static ColourPalette s_ColoursFor;

        internal static Color[] Colours
        {
            get
            {
                if (s_Colours == null || s_ColoursFor != ColourPalettes.Current)
                {
                    s_ColoursFor = ColourPalettes.Current;
                    s_Colours = new[]
                    {
                        UiColours.Tone(UiTone.OnDark), UiColours.Shade(UiColours.Tone(UiTone.Info), 0.3f), UiColours.Tone(UiTone.Bad),
                        UiColours.Tone(UiTone.Warn), UiColours.Tint(UiColours.Tone(UiTone.Warn), 0.6f),
                    };
                }

                return s_Colours;
            }
        }

        /// <summary>Metres between arrows, and how many each way from the middle of the view.</summary>
        const float ArrowSpacing = 400f;
        const int ArrowsEachWay = 5;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(5);
        Mesh m_Mesh;
        Material[] m_Materials;
        long m_Signature = long.MinValue;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Wind" };
            m_Mesh.MarkDynamic();
            m_Materials = new Material[Colours.Length];
            for (int i = 0; i < m_Materials.Length; i++) m_Materials[i] = CityMaterials.Unlit(Colours[i]);
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            if (!WindOverlay.Shown || !MapSession.HasMap) return;

            WeatherState w = WindOverlay.Wind;
            float2 centre = ViewCentre();
            FacilityType model = WindOverlay.ModelInHand();
            bool aimed = model != null && WindOverlay.Cursor(out _);
            float2 cursor = default;
            if (aimed) WindOverlay.Cursor(out cursor);

            long signature = Signature(w, centre, model, aimed ? cursor : float2.zero);
            if (signature != m_Signature)
            {
                m_Signature = signature;
                Build(w, centre, model, aimed ? cursor : (float2?)null);
            }

            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (i >= m_Mesh.subMeshCount || m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        static float2 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null) return float2.zero;
            if (MapSession.Current.Raycast(camera.transform.position, camera.transform.forward, camera.farClipPlane, out float3 hit)) return hit.xz;
            return new float2(camera.transform.position.x, camera.transform.position.z);
        }

        /// <summary>A number that changes when anything the mesh shows changes.</summary>
        static long Signature(in WeatherState w, float2 centre, FacilityType model, float2 cursor)
        {
            unchecked
            {
                long h = 17;
                h = h * 31 + (long)math.round(w.WindFrom * 2f);
                h = h * 31 + (long)math.round(w.WindSpeed * 4f);
                h = h * 31 + (long)math.floor(centre.x / ArrowSpacing);
                h = h * 31 + (long)math.floor(centre.y / ArrowSpacing);
                h = h * 31 + (model == null ? 0 : model.Id.GetHashCode());
                h = h * 31 + (long)math.round(cursor.x / 8f);
                h = h * 31 + (long)math.round(cursor.y / 8f);
                foreach (WindOverlay.Turbine t in WindOverlay.Turbines)
                {
                    h = h * 31 + (long)math.round(t.X);
                    h = h * 31 + (long)math.round(t.Z);
                    h = h * 31 + (t.Uncabled ? 1 : 0);
                }

                return h;
            }
        }

        void Build(in WeatherState w, float2 centre, FacilityType model, float2? cursor)
        {
            m_Builder.Clear();
            WindMap.Downwind(w.WindFrom, out float dx, out float dz);
            var down = new float2(dx, dz);

            // Arrows on a grid fixed to the map, round the middle of the view, those on the map only.
            MapDefinition def = MapSession.Current.Definition;
            float length = 60f + 12f * math.min(w.WindSpeed, 25f);
            float cx = math.floor(centre.x / ArrowSpacing) * ArrowSpacing, cz = math.floor(centre.y / ArrowSpacing) * ArrowSpacing;
            for (int j = -ArrowsEachWay; j <= ArrowsEachWay; j++)
            {
                for (int i = -ArrowsEachWay; i <= ArrowsEachWay; i++)
                {
                    float2 at = new float2(cx + i * ArrowSpacing, cz + j * ArrowSpacing);
                    if (!def.Contains(at)) continue;
                    Arrow(at - down * (length * 0.5f), down, length);
                }
            }

            foreach (WindOverlay.Turbine t in WindOverlay.Turbines)
            {
                var at = new float2(t.X, t.Z);
                bool sea = WindFarms.IsOffshore(t.Type);
                Wake(WakeBucket, at, down, t.Type.RotorDiameterM, sea);
                m_Builder.AddRing(TooCloseBucket, at, WindFarms.SpacingRotors * t.Type.RotorDiameterM, 1.5f, 0.6f);
                if (t.Uncabled) m_Builder.AddRing(UncabledBucket, at, t.Type.RotorDiameterM * 0.6f, 2.5f, 0.8f);
            }

            if (cursor.HasValue && model != null)
            {
                Wake(PreviewBucket, cursor.Value, down, model.RotorDiameterM, WindFarms.IsOffshore(model));
            }

            m_Builder.ToMesh(m_Mesh);
        }

        /// <summary>An arrow from <paramref name="tail"/> along <paramref name="dir"/>, its head two strokes folded back.</summary>
        void Arrow(float2 tail, float2 dir, float length)
        {
            float2 tip = tail + dir * length;
            m_Builder.AddRibbon(ArrowBucket, new float3(tail.x, 0f, tail.y), new float3(tip.x, 0f, tip.y), 3f, 1.2f);
            float head = math.min(30f, length * 0.4f);
            for (int side = -1; side <= 1; side += 2)
            {
                // Back from the tip, 30 degrees either side of the shaft.
                math.sincos(math.radians(30f) * side, out float s, out float c);
                float2 back = -dir;
                var turned = new float2(back.x * c - back.y * s, back.x * s + back.y * c);
                float2 end = tip + turned * head;
                m_Builder.AddRibbon(ArrowBucket, new float3(tip.x, 0f, tip.y), new float3(end.x, 0f, end.y), 3f, 1.2f);
            }
        }

        /// <summary>The wake behind a turbine: four bands that widen downwind, as far as <see cref="WindMap.WakeLength"/>.</summary>
        void Wake(int bucket, float2 at, float2 down, float rotor, bool offshore)
        {
            float total = WindMap.WakeLength(rotor);
            const int steps = 4;
            for (int k = 0; k < steps; k++)
            {
                float d0 = total * k / steps, d1 = total * (k + 1) / steps;
                float2 a = at + down * d0, b = at + down * d1;
                m_Builder.AddRibbon(bucket, new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y), WindMap.WakeHalfWidth(rotor, (d0 + d1) * 0.5f, offshore), 0.4f + 0.05f * bucket);
            }
        }
    }
}
