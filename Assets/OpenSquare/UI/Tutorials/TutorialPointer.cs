using System;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Where a tutorial step points on the map (issue #642, docs/TUTORIALS.md
    /// "Places"): a gold ring on the ground with an arrow bobbing over it, and
    /// while the place is off screen, an arrow at the screen's edge pointing
    /// its way. Clicking either flies the camera there. A layer like the city
    /// markers: a HUD panel (photo mode hides it), under the panels, taking no
    /// clicks but the ring and the arrows. One world-to-screen projection a
    /// frame while a step points somewhere; nothing otherwise.
    /// </summary>
    public sealed class TutorialPointer
    {
        public const string PanelId = "tutorial.pointer";

        /// <summary>Distance from the screen's edge to the edge arrow's centre, interface units.</summary>
        const float EdgeMargin = 44f;
        const float RingWidth = 64f;
        const float RingHeight = 32f;
        const float ArrowSize = 32f;
        const float BobPixels = 6f;
        const float BobPerSecond = 2.4f;

        readonly VisualElement m_Ring;
        readonly VisualElement m_Arrow;
        readonly VisualElement m_Edge;
        readonly Action<float3> m_Fly;
        float3? m_At;

        /// <summary>The layer, hosted by the HUD as a panel.</summary>
        public VisualElement Layer { get; }

        /// <param name="fly">Moves the camera to a point (the ring's or an arrow's click).</param>
        public TutorialPointer(Action<float3> fly)
        {
            m_Fly = fly;
            Layer = Ui.Box("os-fill", "os-tutorial-pointer");
            Layer.pickingMode = PickingMode.Ignore;
            // Under the toolbar and the panels.
            Layer.RegisterCallback<AttachToPanelEvent>(_ => Layer.schedule.Execute(() => Layer.SendToBack()));

            m_Ring = Ui.Box("os-tutorial-ring");
            m_Arrow = Ui.Box("os-tutorial-arrow").With(new Icon("move-down").Classes("os-icon-md"));
            m_Edge = Ui.Box("os-tutorial-edge").With(new Icon("arrow-big-up").Classes("os-icon-md"));
            foreach (VisualElement e in new[] { m_Ring, m_Arrow, m_Edge })
            {
                e.usageHints = UsageHints.DynamicTransform;
                e.style.position = Position.Absolute;
                e.style.left = 0;
                e.style.top = 0;
                e.RegisterCallback<ClickEvent>(_ => FlyThere());
                // TRANSLATORS: A tooltip in the tutorial pointer. Short text: keep the translation short too
                Ui.LocaliseTooltip(e, "Show me");
                Layer.Add(e);
            }

            HideAll();
        }

        /// <summary>Points at <paramref name="at"/> (a world point on the ground), or at nothing.</summary>
        public void Show(float3? at)
        {
            m_At = at;
            if (at == null)
            {
                HideAll();
            }
        }

        /// <summary>True while it points somewhere.</summary>
        public bool Pointing => m_At.HasValue;

        public void FlyThere()
        {
            if (m_At.HasValue)
            {
                m_Fly?.Invoke(m_At.Value);
            }
        }

        /// <summary>Moves the ring and arrows for this frame; <paramref name="shown"/> false hides them (the card closed, photo mode).</summary>
        public void Update(Camera camera, bool shown)
        {
            if (!shown || m_At == null || camera == null || Layer.panel == null || !MapSession.HasMap)
            {
                HideAll();
                return;
            }

            float3 at = m_At.Value;
            Vector3 viewport = camera.WorldToViewportPoint(at);
            bool onScreen = viewport.z > 0f && viewport.x >= 0.02f && viewport.x <= 0.98f && viewport.y >= 0.02f && viewport.y <= 0.98f;
            if (onScreen)
            {
                Vector2 p = Layer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(Layer.panel, at, camera));
                float bob = MotionComfort.Reduced ? 0f : BobPixels * Mathf.Sin(Time.unscaledTime * BobPerSecond * Mathf.PI);
                m_Ring.style.translate = new Translate(p.x - RingWidth * 0.5f, p.y - RingHeight * 0.5f);
                m_Arrow.style.translate = new Translate(p.x - ArrowSize * 0.5f, p.y - RingHeight * 0.5f - ArrowSize - 4f + bob);
                m_Ring.SetShown(true);
                m_Arrow.SetShown(true);
                m_Edge.SetShown(false);
                return;
            }

            // Off screen: an arrow at the edge, on the line from the middle of the screen towards the place.
            Rect box = Layer.contentRect;
            if (box.width <= 2f * EdgeMargin || box.height <= 2f * EdgeMargin)
            {
                HideAll();
                return;
            }

            float vx = viewport.x - 0.5f, vy = viewport.y - 0.5f;
            if (viewport.z < 0f)
            {
                // Behind the camera the projection mirrors.
                vx = -vx;
                vy = -vy;
            }

            float dx = vx * box.width, dy = -vy * box.height; // the interface's y runs down
            if (Mathf.Abs(dx) < 1e-3f && Mathf.Abs(dy) < 1e-3f)
            {
                dy = box.height;
            }

            float halfW = box.width * 0.5f - EdgeMargin, halfH = box.height * 0.5f - EdgeMargin;
            float scale = Mathf.Min(Mathf.Abs(dx) > 1e-3f ? halfW / Mathf.Abs(dx) : float.MaxValue, Mathf.Abs(dy) > 1e-3f ? halfH / Mathf.Abs(dy) : float.MaxValue);
            float ex = box.width * 0.5f + dx * scale, ey = box.height * 0.5f + dy * scale;
            float degrees = Mathf.Atan2(dx, -dy) * Mathf.Rad2Deg; // the glyph points up
            m_Edge.style.translate = new Translate(ex - ArrowSize * 0.5f, ey - ArrowSize * 0.5f);
            m_Edge.style.rotate = new Rotate(new Angle(degrees, AngleUnit.Degree));
            m_Edge.SetShown(true);
            m_Ring.SetShown(false);
            m_Arrow.SetShown(false);
        }

        void HideAll()
        {
            m_Ring.SetShown(false);
            m_Arrow.SetShown(false);
            m_Edge.SetShown(false);
        }
    }
}
