using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Terrain;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The heights written on the major contour lines while the contour layer is on (issue #413): a few small
    /// labels spread over the screen, each on its line. Under water a label adds the depth below the surface,
    /// in the bed's colour. The places are found again a few times a second, not every frame
    /// (<see cref="ContourLabelPlaces"/>); the labels follow the camera every frame. Reads only.
    /// </summary>
    public static class ContourLabels
    {
        /// <summary>Seeds across and down the screen; each can give one label.</summary>
        const int Across = 5, Down = 4;

        /// <summary>Labels closer than this on screen, in panel pixels, are left out.</summary>
        const float ApartPixels = 110f;

        const float RefreshSeconds = 0.4f;

        /// <summary>Water shallower than this over a label is not counted.</summary>
        const float MinDepth = 0.05f;

        static VisualElement s_Layer;
        static float s_RefreshAt;
        static Vector3 s_CameraAt;
        static Quaternion s_CameraTurn;
        static float s_Minor;
        static readonly List<(Label label, Vector3 at)> s_Labels = new List<(Label, Vector3)>();
        static readonly List<(float x, float z)> s_Placed = new List<(float, float)>();

        public static void Register()
        {
            if (s_Layer == null)
            {
                s_Layer = Ui.Box("os-contour-labels");
                s_Layer.pickingMode = PickingMode.Ignore;
                s_Layer.style.position = Position.Absolute;
                s_Layer.style.left = s_Layer.style.top = s_Layer.style.right = s_Layer.style.bottom = 0;
                // Under the toolbar and the panels.
                s_Layer.RegisterCallback<AttachToPanelEvent>(_ => s_Layer.schedule.Execute(() => s_Layer.SendToBack()));
                s_Layer.schedule.Execute(Place).Every(0);
            }

            s_RefreshAt = 0f;
            HudRegistry.Register(new HudPanel { Id = "contours.labels", Root = s_Layer });
        }

        static bool Shown => TerrainContours.Enabled && TerrainContours.Labels && TerrainContours.CurrentMinor > 0f && MapSession.HasMap;

        static void Place()
        {
            Camera camera = Camera.main;
            if (!Shown || camera == null || s_Layer.panel == null || OpenSquare.Presentation.Underground.TunnelPresenter.CameraInside)   // not from inside a tunnel (#1679)
            {
                if (s_Labels.Count > 0) Clear();
                return;
            }

            Transform view = camera.transform;
            bool moved = view.position != s_CameraAt || view.rotation != s_CameraTurn || TerrainContours.CurrentMinor != s_Minor;
            if (Time.unscaledTime >= s_RefreshAt && (moved || s_Labels.Count == 0))
            {
                s_RefreshAt = Time.unscaledTime + RefreshSeconds;
                s_CameraAt = view.position;
                s_CameraTurn = view.rotation;
                s_Minor = TerrainContours.CurrentMinor;
                Refresh(camera);
            }

            foreach ((Label label, Vector3 at) in s_Labels)
            {
                Vector3 viewport = camera.WorldToViewportPoint(at);
                bool visible = viewport.z > 0f && viewport.x > -0.05f && viewport.x < 1.05f && viewport.y > -0.05f && viewport.y < 1.05f;
                label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Vector2 local = s_Layer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(s_Layer.panel, at, camera));
                float width = label.resolvedStyle.width;
                float height = label.resolvedStyle.height;
                label.style.left = local.x - (float.IsNaN(width) ? 0f : width * 0.5f);
                label.style.top = local.y - (float.IsNaN(height) ? 0f : height * 0.5f);
            }
        }

        static void Refresh(Camera camera)
        {
            Clear();
            TerrainMap map = MapSession.Current;
            float sea = map.Definition.SeaLevel;
            float major = ContourLabelPlaces.Major(TerrainContours.CurrentMinor);
            Vector3 eye = camera.transform.position;
            // Far enough to cross a line on gentle ground, near enough that the label stays by its seed.
            float reach = Mathf.Clamp((eye.y - MapSession.GroundHeight(eye.x, eye.z)) * 0.6f, 20f, 4000f);

            for (int j = 0; j < Down; j++)
            {
                for (int i = 0; i < Across; i++)
                {
                    // Staggered rows, so the labels do not line up in columns.
                    float u = (i + 0.5f + (j % 2 == 0 ? -0.25f : 0.25f)) / Across;
                    float v = (j + 0.5f) / Down;
                    Ray ray = camera.ViewportPointToRay(new Vector3(u, v, 0f));
                    if (!map.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) continue;
                    if (!ContourLabelPlaces.TryFind((x, z) => MapSession.GroundHeight(x, z) - sea, hit.x, hit.z, major, reach,
                            out float atX, out float atZ, out float value)) continue;

                    var at = new Vector3(atX, value + sea, atZ);
                    Vector3 viewport = camera.WorldToViewportPoint(at);
                    if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) continue;
                    Vector2 panel = RuntimePanelUtils.CameraTransformWorldToPanel(s_Layer.panel, at, camera);
                    if (!ContourLabelPlaces.FarFromAll(s_Placed, panel.x, panel.y, ApartPixels)) continue;
                    s_Placed.Add((panel.x, panel.y));
                    Add(map, at, value);
                }
            }
        }

        static void Add(TerrainMap map, Vector3 at, float value)
        {
            float surface = map.WaterSurfaceAt(new float2(at.x, at.z));
            float depth = float.IsNaN(surface) ? 0f : surface - at.y;
            bool bed = depth > MinDepth;
            string text = bed
                // TRANSLATORS: A text in the contour labels. {0} is a height; {1} is a height
                ? Translations.T("{0} · {1} deep", DisplayUnits.Height(value), DisplayUnits.Height(depth))
                : DisplayUnits.Height(value);
            Label label = Ui.Raw(text, "os-contour-label");
            label.EnableInClassList("os-contour-bed", bed);
            label.pickingMode = PickingMode.Ignore;
            label.style.position = Position.Absolute;
            s_Layer.Add(label);
            s_Labels.Add((label, at));
        }

        static void Clear()
        {
            s_Layer?.Clear();
            s_Labels.Clear();
            s_Placed.Clear();
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Layer = null;
            s_Labels.Clear();
            s_Placed.Clear();
            s_Minor = 0f;
        }
    }
}
