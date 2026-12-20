using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Collects the frame timings each frame (<see cref="FrameTimingManager"/>, switched on by the player setting
    /// Frame Timing Stats; the frame itself is <c>unscaledDeltaTime</c>) into <see cref="FrameTimings"/>, and draws
    /// the "Show frame rate" overlay (#1268) in a corner of the screen, in the HUD and in the menus: a small
    /// UI Toolkit label that ignores the pointer, refreshed four times a second. The timings also go with a bug
    /// report (<see cref="ReportForm"/>). GPU time is 0 where the graphics API or the editor does not give it, and
    /// then shows as a dash.
    /// </summary>
    public sealed class PerfOverlay : MonoBehaviour
    {
        /// <summary>Overlay modes, as saved in <see cref="UserSettings.PerfOverlay"/>.</summary>
        public const int Off = 0, FpsOnly = 1, Detailed = 2;

        const float RefreshSeconds = 0.25f;

        /// <summary>The last seconds of timings; read by the bug report form.</summary>
        public static readonly FrameTimings Timings = new FrameTimings();

        static PerfOverlay s_Instance;

        readonly FrameTiming[] m_Latest = new FrameTiming[1];
        VisualElement m_Root;
        Label m_Label;
        float m_Next;
        bool m_TimingsOn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            Timings.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode || s_Instance != null) return;
            var go = new GameObject("Performance overlay") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<PerfOverlay>();
        }

        void Start()
        {
            m_TimingsOn = FrameTimingManager.IsFeatureEnabled();
        }

        void Update()
        {
            double frameMs = Time.unscaledDeltaTime * 1000.0;
            double main = 0, render = 0, gpu = 0;
            if (m_TimingsOn)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, m_Latest) > 0)
                {
                    main = m_Latest[0].cpuMainThreadFrameTime;
                    render = m_Latest[0].cpuRenderThreadFrameTime;
                    gpu = m_Latest[0].gpuFrameTime;
                }
            }

            Timings.Add(frameMs, main, render, gpu);

            int mode = UserSettings.Current.PerfOverlay;
            if (mode == Off)
            {
                if (m_Root != null) m_Root.style.display = DisplayStyle.None;
                return;
            }

            if (m_Root == null) Build();
            m_Root.style.display = DisplayStyle.Flex;
            if (Time.unscaledTime < m_Next) return;
            m_Next = Time.unscaledTime + RefreshSeconds;
            m_Label.text = string.Join("\n", FrameTimings.Lines(Timings.Current(), mode >= Detailed));
        }

        void Build()
        {
            m_Root = Ui.CreateDocument(gameObject, HudLayers.Notices);
            m_Root.pickingMode = PickingMode.Ignore;
            m_Label = Ui.Raw("", "os-tiny");
            m_Label.enableRichText = false;
            m_Label.pickingMode = PickingMode.Ignore;
            IStyle style = m_Label.style;
            style.position = Position.Absolute;
            style.right = 6;
            style.top = 56; // under the top bar on the right, clear of the tutorial panel at the bottom left
            style.paddingLeft = style.paddingRight = 4;
            style.paddingTop = style.paddingBottom = 2;
            style.backgroundColor = UiColours.Tone(UiTone.Ground, 0.75f);
            style.color = UiColours.Tone(UiTone.Text);
            style.unityTextAlign = TextAnchor.UpperLeft;
            style.whiteSpace = WhiteSpace.NoWrap;
            m_Root.Add(m_Label);
        }
    }
}
