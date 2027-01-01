using OpenSquare.Commands;
using OpenSquare.Core.Notifications;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Shows why the game refused what the player just did, by the pointer,
    /// for a few seconds (issue #632; docs/UI.md, "Refusals at the pointer").
    /// It listens to <see cref="SentCommands.RefusalRaised"/>, so no tool does
    /// anything of its own: a command with a reason is enough. It lies over
    /// the other panels and never takes a click.
    /// </summary>
    public sealed class CursorRefusalHud : MonoBehaviour
    {
        const float OffsetX = 18f, OffsetY = 22f;

        readonly CursorMessage m_Message = new CursorMessage();
        readonly RefusalSoundRules m_Sound = new RefusalSoundRules();
        VisualElement m_Root;
        int m_Press; // the frame the left button or a key last went down in
        Label m_Label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<CursorRefusalHud>() != null)
            {
                return;
            }

            new GameObject("Refusal at the pointer").AddComponent<CursorRefusalHud>();
        }

        void Start()
        {
            m_Root = Ui.CreateDocument(gameObject, sortingOrder: 100);
            m_Label = Ui.Raw(string.Empty, "os-cursor-refusal", "os-hidden");
            m_Label.pickingMode = PickingMode.Ignore;
            m_Root.Add(m_Label);
        }

        static System.Action<string> s_Said;

        /// <summary>Says something the interface itself refuses (already translated) by the pointer, as a command's refusal.</summary>
        public static void Say(string translated) => s_Said?.Invoke(translated);

        void OnEnable()
        {
            SentCommands.RefusalRaised += OnRefusal;
            s_Said = OnRefusal;
        }

        void OnDisable()
        {
            SentCommands.RefusalRaised -= OnRefusal;
            s_Said = null;
        }

        /// <summary>Raised with each refusal shown by the pointer (translated): the ways out of one for money follow it (<see cref="WaysOutHud"/>, issue #882).</summary>
        internal static event System.Action<string> Shown;

        void OnRefusal(string text)
        {
            m_Message.Show(text, Time.unscaledTimeAsDouble);
            SeePress(); // a tool may refuse before this frame's Update here
            if (!SentCommands.DoneInPart && m_Sound.Sounds(text, Time.unscaledTimeAsDouble, m_Press))
            {
                UiSounds.Play("ui.error"); // #1931
            }

            try
            {
                Shown?.Invoke(text);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e); // a refusal never stops the tick
            }
        }

        void Update() => SeePress();

        /// <summary>Notes a new press, so a second click on a refused place is heard and a held brush is not (#1931).</summary>
        void SeePress()
        {
            Mouse mouse = Mouse.current;
            if (RefusalSoundRules.NewPress(mouse != null && mouse.leftButton.wasPressedThisFrame, mouse != null && mouse.leftButton.isPressed, KeyPressed()))
            {
                m_Press = Time.frameCount;
            }
        }

        /// <summary>Whether any key went down this frame; <c>anyKey</c> misses one pressed while another (Ctrl) is held.</summary>
        static bool KeyPressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.wasUpdatedThisFrame) return false;
            var keys = keyboard.allKeys;
            for (int i = 0; i < keys.Count; i++)
            {
                KeyControl key = keys[i];
                if (key != null && key.wasPressedThisFrame) return true;
            }

            return false;
        }

        void LateUpdate()
        {
            if (m_Label == null) return;
            string text = m_Message.TextAt(Time.unscaledTimeAsDouble);
            m_Label.SetShown(text != null);
            if (text == null) return;
            m_Label.text = text;

            Mouse mouse = Mouse.current;
            if (mouse == null || m_Root.panel == null) return;
            Vector2 screen = mouse.position.ReadValue();
            Vector2 at = RuntimePanelUtils.ScreenToPanel(m_Root.panel, new Vector2(screen.x, Screen.height - screen.y));
            // Below and right of the pointer, kept on the screen: above or left of it near an edge.
            float width = Measured(m_Label.resolvedStyle.width, 240f), height = Measured(m_Label.resolvedStyle.height, 30f);
            float screenWidth = Measured(m_Root.resolvedStyle.width, Ui.ReferenceResolution.x);
            float screenHeight = Measured(m_Root.resolvedStyle.height, Ui.ReferenceResolution.y);
            float x = at.x + OffsetX + width > screenWidth ? at.x - OffsetX - width : at.x + OffsetX;
            float y = at.y + OffsetY + height > screenHeight ? at.y - OffsetY - height : at.y + OffsetY;
            m_Label.style.left = Mathf.Max(0f, x);
            m_Label.style.top = Mathf.Max(0f, y);
        }

        // Before the first layout a size is NaN.
        static float Measured(float size, float otherwise) => float.IsNaN(size) || size <= 0f ? otherwise : size;
    }
}
